import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:ams_mobile/core/api/api_client.dart';
import 'package:ams_mobile/core/api/api_exception.dart';
import 'package:ams_mobile/features/verification/data/verification_api.dart';
import 'package:ams_mobile/features/verification/domain/pending_capture.dart';
import 'package:ams_mobile/features/verification/domain/verification_asset.dart';
import 'package:ams_mobile/features/verification/domain/working_condition.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

/// The one place a status code becomes a decision.
///
/// The sync loop switches on the exception type and treats "no signal" (queue
/// it, try later), "already verified" (stop, this is done) and "the server
/// refused it" (stop, a human must look) completely differently. Map a status
/// code to the wrong one of those and a capture is either dropped, or retried
/// forever against a server that will never accept it.
///
/// Everything here goes through a scripted [http.Client], so the mapping is
/// exercised rather than described.
void main() {
  ApiClient clientReturning(
    String body, {
    int status = 200,
    String? token,
    void Function(http.Request request)? inspect,
  }) => ApiClient(
    tokenProvider: () => token,
    httpClient: MockClient((http.Request request) async {
      inspect?.call(request);
      return http.Response(body, status, headers: <String, String>{
        'content-type': 'application/json',
      });
    }),
  );

  ApiClient clientThrowing(Object error) => ApiClient(
    tokenProvider: () => 'a-token',
    httpClient: MockClient((http.Request _) async => throw error),
  );

  group('authentication', () {
    test('attaches the bearer token', () async {
      http.Request? seen;

      await clientReturning(
        '{}',
        token: 'a-token',
        inspect: (http.Request request) => seen = request,
      ).getJson('/api/verification/cycle');

      expect(seen?.headers['Authorization'], 'Bearer a-token');
    });

    test('sends no header when signed out', () async {
      http.Request? seen;

      await clientReturning(
        '{}',
        inspect: (http.Request request) => seen = request,
      ).getJson('/api/verification/cycle');

      // The sign-in call itself goes out unauthenticated, and so does anything
      // fired before a session exists.
      expect(seen?.headers.containsKey('Authorization'), isFalse);
    });

    test('sends no header on a call that asked not to be authenticated', () async {
      http.Request? seen;

      await clientReturning(
        '{}',
        token: 'a-token',
        inspect: (http.Request request) => seen = request,
      ).postJson('/api/identity/login', authenticated: false, body: <String, String>{});

      expect(seen?.headers.containsKey('Authorization'), isFalse);
    });

    test('sends no header for an empty token rather than "Bearer "', () async {
      http.Request? seen;

      await clientReturning(
        '{}',
        token: '',
        inspect: (http.Request request) => seen = request,
      ).getJson('/api/verification/cycle');

      // "Bearer " with nothing after it is a malformed header the server
      // rejects differently from no header at all.
      expect(seen?.headers.containsKey('Authorization'), isFalse);
    });
  });

  group('urls', () {
    test('joins the base and the path without doubling the separator', () async {
      http.Request? seen;

      await clientReturning(
        '{}',
        inspect: (http.Request request) => seen = request,
      ).getJson('/api/verification/cycle');

      expect(seen?.url.path, '/api/verification/cycle');
    });

    test('accepts a path given without a leading slash', () async {
      http.Request? seen;

      await clientReturning(
        '{}',
        inspect: (http.Request request) => seen = request,
      ).getJson('api/verification/cycle');

      expect(seen?.url.path, '/api/verification/cycle');
    });

    test('puts query values on the url', () async {
      http.Request? seen;

      await clientReturning(
        '{}',
        inspect: (http.Request request) => seen = request,
      ).getJson(
        '/api/verification/assets',
        query: <String, String>{'cycleId': '4'},
      );

      expect(seen?.url.queryParameters['cycleId'], '4');
    });

    test('omits the query string entirely when there is nothing to send', () async {
      http.Request? seen;

      await clientReturning(
        '{}',
        inspect: (http.Request request) => seen = request,
      ).getJson('/api/verification/assets', query: const <String, String>{});

      expect(seen?.url.hasQuery, isFalse);
    });
  });

  group('bodies', () {
    test('posts JSON and says so', () async {
      http.Request? seen;

      await clientReturning(
        '{}',
        inspect: (http.Request request) => seen = request,
      ).postJson('/api/verification', body: <String, Object>{'assetId': 7});

      expect(seen?.headers['Content-Type'], contains('application/json'));
      expect(jsonDecode(seen!.body), <String, Object>{'assetId': 7});
    });

    test('posts an empty object rather than nothing when given no body', () async {
      http.Request? seen;

      await clientReturning(
        '{}',
        inspect: (http.Request request) => seen = request,
      ).postJson('/api/verification/ping');

      // An empty body on a JSON endpoint is a 400 from model binding, which
      // would surface as a validation error nobody caused.
      expect(seen?.body, '{}');
    });

    test('wraps a bare array so every response reaching a caller is a map', () async {
      final Map<String, dynamic> body =
          await clientReturning('[{"assetId":7}]').getJson('/api/verification/assets');

      // The assets endpoint returns a bare array. Wrapping it here means callers
      // never have to ask which shape they got.
      expect(body['value'], isA<List<dynamic>>());
    });

    test('reads an empty 204 body as an empty map', () async {
      final Map<String, dynamic> body =
          await clientReturning('', status: 204).postJson('/api/verification');

      // Recording a verification answers 201 or 204 with no body, and decoding
      // "" as JSON throws.
      expect(body, isEmpty);
    });

    test('keeps an unparseable body as detail rather than throwing', () async {
      // An IIS or proxy error page is HTML, not problem details. Throwing a
      // FormatException here would hide the status code the caller needs.
      await expectLater(
        clientReturning('<html>502 Bad Gateway</html>', status: 502)
            .getJson('/api/verification/cycle'),
        throwsA(
          isA<ServerException>()
              .having((ServerException e) => e.statusCode, 'statusCode', 502)
              .having((ServerException e) => e.message, 'message', contains('502')),
        ),
      );
    });
  });

  group('status mapping', () {
    test('400 is a bad request', () async {
      await expectLater(
        clientReturning('{"detail":"Condition is required."}', status: 400)
            .postJson('/api/verification'),
        throwsA(isA<BadRequestException>()),
      );
    });

    test('422 is a bad request too', () async {
      await expectLater(
        clientReturning('{"detail":"Condition is required."}', status: 422)
            .postJson('/api/verification'),
        throwsA(isA<BadRequestException>()),
      );
    });

    test('401 asks the auditor to sign in again', () async {
      await expectLater(
        clientReturning('{}', status: 401).getJson('/api/verification/cycle'),
        throwsA(isA<UnauthorizedException>()),
      );
    });

    test('403 is the same outcome as 401 for this app', () async {
      // The app has exactly one job and one capability behind it. A 403 means
      // this account cannot do verification at all, and re-authenticating is
      // the only move available on a phone.
      await expectLater(
        clientReturning('{}', status: 403).getJson('/api/verification/cycle'),
        throwsA(isA<UnauthorizedException>()),
      );
    });

    test('404 is not found', () async {
      await expectLater(
        clientReturning('{}', status: 404).getJson('/api/verification/cycle'),
        throwsA(isA<NotFoundException>()),
      );
    });

    test('409 carries the body, which is how a duplicate is told from a closed cycle', () async {
      await expectLater(
        clientReturning(
          '{"detail":"That asset has already been verified in this cycle."}',
          status: 409,
        ).postJson('/api/verification'),
        throwsA(
          isA<ConflictException>()
              .having((ConflictException e) => e.message, 'message', contains('already been verified'))
              .having((ConflictException e) => e.body, 'body', isNotNull),
        ),
      );
    });

    test('500 keeps its status code for the log', () async {
      await expectLater(
        clientReturning('{}', status: 500).getJson('/api/verification/cycle'),
        throwsA(
          isA<ServerException>()
              .having((ServerException e) => e.statusCode, 'statusCode', 500),
        ),
      );
    });

    test('201 is a success, not a fall-through to the error switch', () async {
      // The record endpoint answers 201. Treating anything outside 200 as a
      // failure would reject every capture the server accepted.
      expect(await clientReturning('{}', status: 201).postJson('/api/verification'), isEmpty);
    });

    test('299 is still a success', () async {
      expect(await clientReturning('{}', status: 299).getJson('/api/verification/cycle'), isEmpty);
    });
  });

  group('problem details', () {
    test('prefers detail, which is the sentence worth showing', () async {
      await expectLater(
        clientReturning(
          '{"title":"Conflict","detail":"That asset has already been verified."}',
          status: 409,
        ).postJson('/api/verification'),
        throwsA(
          isA<ConflictException>().having(
            (ConflictException e) => e.message,
            'message',
            'That asset has already been verified.',
          ),
        ),
      );
    });

    test('falls back to title when there is no detail', () async {
      await expectLater(
        clientReturning('{"title":"Conflict"}', status: 409).postJson('/api/verification'),
        throwsA(
          isA<ConflictException>()
              .having((ConflictException e) => e.message, 'message', 'Conflict'),
        ),
      );
    });

    test('falls back to the status code when the body says nothing useful', () async {
      await expectLater(
        clientReturning('{"detail":"   "}', status: 409).postJson('/api/verification'),
        throwsA(
          isA<ConflictException>()
              .having((ConflictException e) => e.message, 'message', contains('409')),
        ),
      );
    });
  });

  group('transport failures', () {
    test('a socket failure is "try again later", not "something is wrong"', () async {
      // The distinction the whole queue rests on: this is the one failure that
      // leaves a capture pending instead of flagging it for a human.
      await expectLater(
        clientThrowing(const SocketException('Network is unreachable'))
            .getJson('/api/verification/cycle'),
        throwsA(isA<NetworkUnavailableException>()),
      );
    });

    test('a client exception is treated the same way', () async {
      await expectLater(
        clientThrowing(http.ClientException('Connection closed'))
            .getJson('/api/verification/cycle'),
        throwsA(isA<NetworkUnavailableException>()),
      );
    });

    test('a TLS handshake failure says to check the site network', () async {
      // Captive-portal wifi in a hotel or a warehouse intercepts TLS. That is
      // not a broken app and the message should not suggest it is.
      await expectLater(
        clientThrowing(const HandshakeException('bad certificate'))
            .getJson('/api/verification/cycle'),
        throwsA(
          isA<NetworkUnavailableException>().having(
            (NetworkUnavailableException e) => e.message,
            'message',
            contains('site network'),
          ),
        ),
      );
    });

    test('a stalled request gives up rather than hanging on the auditor', () async {
      final ApiClient client = ApiClient(
        tokenProvider: () => null,
        httpClient: MockClient((http.Request _) async => throw TimeoutException('too slow')),
      );

      await expectLater(
        client.getJson('/api/verification/cycle'),
        throwsA(
          isA<NetworkUnavailableException>().having(
            (NetworkUnavailableException e) => e.message,
            'message',
            contains('did not respond'),
          ),
        ),
      );
    });

    test('an offline message says the capture is safe on the device', () async {
      // The sentence an auditor reads at the moment they lose signal. If it does
      // not say the work is saved, they will assume it is lost and redo it.
      await expectLater(
        clientThrowing(const SocketException('no route to host'))
            .getJson('/api/verification/cycle'),
        throwsA(
          isA<NetworkUnavailableException>().having(
            (NetworkUnavailableException e) => e.message,
            'message',
            contains('saved on this device'),
          ),
        ),
      );
    });
  });

  group('VerificationApi', () {
    test('reads the active cycle from the cycle route', () async {
      http.Request? seen;

      final VerificationApi api = VerificationApi(
        clientReturning(
          '{"cycleId":4,"cycleName":"Annual PV FY26","verifiedCount":12,"totalCount":40}',
          inspect: (http.Request request) => seen = request,
        ),
      );

      final cycle = await api.activeCycle();

      expect(seen?.url.path, '/api/verification/cycle');
      expect(cycle.cycleId, 4);
      expect(cycle.progress, closeTo(0.3, 0.0001));
    });

    test('reads the roster as a bare array', () async {
      final VerificationApi api = VerificationApi(
        clientReturning(
          '[{"assetId":7,"assetNumber":"AMS-000123","assetName":"ThinkPad T14"}]',
        ),
      );

      final List<VerificationAsset> assets = await api.cycleAssets();

      expect(assets, hasLength(1));
      expect(assets.single.assetNumber, 'AMS-000123');
    });

    test('asks for a specific cycle when told which one', () async {
      http.Request? seen;

      final VerificationApi api = VerificationApi(
        clientReturning('[]', inspect: (http.Request request) => seen = request),
      );

      await api.cycleAssets(cycleId: 4);

      expect(seen?.url.queryParameters['cycleId'], '4');
    });

    test('survives a roster response that is not a list', () async {
      final VerificationApi api = VerificationApi(clientReturning('{"detail":"nothing"}'));

      // A proxy or an error page can put anything here. An empty roster is a
      // recoverable state; a type error on startup is not.
      expect(await api.cycleAssets(), isEmpty);
    });

    test('posts a capture to the record route in the shape the server binds', () async {
      http.Request? seen;

      final VerificationApi api = VerificationApi(
        clientReturning('', status: 201, inspect: (http.Request request) => seen = request),
      );

      await api.record(
        PendingCapture(
          clientCaptureId: 'c-1',
          cycleId: 4,
          assetId: 7,
          assetNumber: 'AMS-000123',
          assetName: 'ThinkPad T14',
          scannedQrValue: 'AMS-000123',
          workingCondition: WorkingCondition.repair,
          serialVerified: true,
          capturedOnUtc: DateTime.utc(2026, 7, 30, 9),
        ),
      );

      final Map<String, dynamic> body =
          jsonDecode(seen!.body) as Map<String, dynamic>;

      expect(seen?.url.path, '/api/verification');

      // The condition binds by name on the server, so the wire value has to be
      // the name and not the label an auditor reads on the button — "Repair",
      // not "Needs repair".
      expect(body['condition'], 'Repair');
      expect(body['assetId'], 7);
      expect(body['cycleId'], 4);
    });
  });
}
