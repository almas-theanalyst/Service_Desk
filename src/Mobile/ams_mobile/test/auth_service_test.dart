import 'dart:async';
import 'dart:convert';

import 'package:ams_mobile/core/api/api_client.dart';
import 'package:ams_mobile/core/auth/auth_service.dart';
import 'package:ams_mobile/core/auth/session.dart';
import 'package:ams_mobile/core/auth/token_store.dart';
import 'package:ams_mobile/core/connectivity/connectivity_service.dart';
import 'package:connectivity_plus/connectivity_plus.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';

/// Signing in, which has a branch that is not a failure.
///
/// After a correct password the server answers 200 with `mfaRequired: true` and
/// no token. A client that treats "no token" as failure locks out every enrolled
/// user — they type the right password and are told it is wrong, with no way
/// forward. That branch is the reason the outcome is a sealed type rather than a
/// nullable session, and it is the first thing tested here.
void main() {
  String sessionJson({
    String token = 'a-token',
    Duration validFor = const Duration(hours: 8),
  }) => jsonEncode(<String, dynamic>{
    'token': token,
    'expiresOnUtc': DateTime.now().toUtc().add(validFor).toIso8601String(),
    'displayName': 'Suresh Kumar',
    'roles': <String>['Auditor'],
    'capabilities': <String>['verification.record'],
    'branchIds': <int>[1],
    'hasAllBranches': false,
    'mustChangePassword': false,
  });

  AuthService serviceReturning(
    String body, {
    int status = 200,
    _FakeTokenStore? tokens,
    void Function(http.Request request)? inspect,
  }) {
    final AuthService service = AuthService(tokens: tokens ?? _FakeTokenStore());

    service.client = ApiClient(
      tokenProvider: () => service.token,
      httpClient: MockClient((http.Request request) async {
        inspect?.call(request);
        return http.Response(body, status, headers: <String, String>{
          'content-type': 'application/json',
        });
      }),
    );

    return service;
  }

  group('signIn', () {
    test('establishes a session when both factors are satisfied', () async {
      final _FakeTokenStore tokens = _FakeTokenStore();

      final SignInOutcome outcome =
          await serviceReturning(sessionJson(), tokens: tokens).signIn('suresh', 'pw');

      expect(outcome, isA<SignedIn>());
      expect((outcome as SignedIn).session.displayName, 'Suresh Kumar');

      // Written to the keystore, so an auditor who closes the app on a site with
      // no signal is not locked out of their own queue.
      expect(tokens.stored, isNotNull);
    });

    test('reports an outstanding second factor rather than a failure', () async {
      final SignInOutcome outcome = await serviceReturning(
        '{"mfaRequired":true,"challengeToken":"challenge-abc"}',
      ).signIn('suresh', 'pw');

      // The whole reason for the sealed type. Reading this as a failure tells
      // somebody their correct password was wrong.
      expect(outcome, isA<MfaRequired>());
      expect((outcome as MfaRequired).challengeToken, 'challenge-abc');
    });

    test('does not establish a session on the MFA branch', () async {
      final _FakeTokenStore tokens = _FakeTokenStore();

      final AuthService service = serviceReturning(
        '{"mfaRequired":true,"challengeToken":"challenge-abc"}',
        tokens: tokens,
      );

      await service.signIn('suresh', 'pw');

      // One factor is not a session. Anything written here would be a bearer
      // token issued before the second factor was checked.
      expect(service.isSignedIn, isFalse);
      expect(tokens.stored, isNull);
    });

    test('never persists the challenge token', () async {
      final _FakeTokenStore tokens = _FakeTokenStore();

      await serviceReturning(
        '{"mfaRequired":true,"challengeToken":"challenge-abc"}',
        tokens: tokens,
      ).signIn('suresh', 'pw');

      // Valid five minutes at one endpoint. Writing it to disk would give it a
      // lifetime the design does not intend.
      expect(tokens.writes, isEmpty);
    });

    test('fails when the server says MFA is required but issues no challenge', () async {
      final SignInOutcome outcome =
          await serviceReturning('{"mfaRequired":true}').signIn('suresh', 'pw');

      // Nothing to type a code against. Showing the code screen anyway would be
      // a dead end with no way back.
      expect(outcome, isA<SignInFailed>());
    });

    test('turns a rejected password into a message rather than an exception', () async {
      final SignInOutcome outcome = await serviceReturning(
        '{"detail":"That username or password is not recognised."}',
        status: 401,
      ).signIn('suresh', 'wrong');

      expect(outcome, isA<SignInFailed>());
      expect(
        (outcome as SignInFailed).message,
        'That username or password is not recognised.',
      );
    });

    test('says the device is offline rather than blaming the password', () async {
      final AuthService service = AuthService(tokens: _FakeTokenStore());

      service.client = ApiClient(
        tokenProvider: () => null,
        httpClient: MockClient(
          (http.Request _) async => throw http.ClientException('Connection failed'),
        ),
      );

      final SignInOutcome outcome = await service.signIn('suresh', 'pw');

      // An auditor at a site gate with no signal must not be told their
      // credentials are wrong — they will retype them until they are locked out.
      expect(outcome, isA<SignInFailed>());
      expect((outcome as SignInFailed).message, contains('No connection'));
    });

    test('sends the credentials unauthenticated', () async {
      http.Request? seen;

      await serviceReturning(
        sessionJson(),
        inspect: (http.Request request) => seen = request,
      ).signIn('suresh', 'pw');

      expect(seen?.url.path, '/api/identity/login');
      expect(seen?.headers.containsKey('Authorization'), isFalse);
      expect(jsonDecode(seen!.body), <String, String>{
        'username': 'suresh',
        'password': 'pw',
      });
    });

    test('refuses to run before a client was assigned', () async {
      final AuthService service = AuthService(tokens: _FakeTokenStore());

      // A clearer failure than a null dereference at the one moment somebody is
      // trying to get into the app.
      expect(() => service.signIn('suresh', 'pw'), throwsStateError);
    });
  });

  group('verifyMfa', () {
    test('establishes the session once the code is accepted', () async {
      final AuthService service = serviceReturning(sessionJson());

      final SignInOutcome outcome = await service.verifyMfa('challenge-abc', '123456');

      expect(outcome, isA<SignedIn>());
      expect(service.isSignedIn, isTrue);
    });

    test('sends the code as typed, trimmed, without judging its shape', () async {
      http.Request? seen;

      await serviceReturning(
        sessionJson(),
        inspect: (http.Request request) => seen = request,
      ).verifyMfa('challenge-abc', '  ABCD-EFGH-IJKL  ');

      final Map<String, dynamic> body = jsonDecode(seen!.body) as Map<String, dynamic>;

      // Either a six-digit authenticator code or a recovery code, and the server
      // decides which. Rejecting a non-numeric one here would refuse a valid
      // recovery code at the one moment the user has nothing else to sign in
      // with.
      expect(seen?.url.path, '/api/identity/mfa/verify');
      expect(body['code'], 'ABCD-EFGH-IJKL');
      expect(body['challengeToken'], 'challenge-abc');
    });

    test('returns the server wording on a wrong code', () async {
      final SignInOutcome outcome = await serviceReturning(
        '{"detail":"That code has expired. Sign in again."}',
        status: 401,
      ).verifyMfa('challenge-abc', '000000');

      expect(outcome, isA<SignInFailed>());
      expect((outcome as SignInFailed).message, contains('expired'));
    });
  });

  group('restore', () {
    test('brings back a session that is still valid', () async {
      final _FakeTokenStore tokens = _FakeTokenStore()
        ..stored = Session.fromJson(jsonDecode(sessionJson()) as Map<String, dynamic>);

      final AuthService service = AuthService(tokens: tokens);

      await service.restore();

      // Signing in daily on a device carried round a site all week is friction
      // for no security gain — the token has its own expiry.
      expect(service.isSignedIn, isTrue);
      expect(service.isRestored, isTrue);
    });

    test('discards an expired session and clears the store', () async {
      final _FakeTokenStore tokens = _FakeTokenStore()
        ..stored = Session.fromJson(
          jsonDecode(sessionJson(validFor: const Duration(hours: -1)))
              as Map<String, dynamic>,
        );

      final AuthService service = AuthService(tokens: tokens);

      await service.restore();

      // Keeping it would send every call out with a token the server rejects,
      // which reads as the app being broken rather than as a sign-in prompt.
      expect(service.isSignedIn, isFalse);
      expect(tokens.cleared, isTrue);
    });

    test('finishes even when nothing was stored', () async {
      final AuthService service = AuthService(tokens: _FakeTokenStore());

      await service.restore();

      // The splash waits on this flag. Leaving it false on a fresh install would
      // hold the app on the splash forever.
      expect(service.isRestored, isTrue);
      expect(service.isSignedIn, isFalse);
    });
  });

  group('signOut', () {
    test('drops the session and the stored token', () async {
      final _FakeTokenStore tokens = _FakeTokenStore();

      final AuthService service = serviceReturning(sessionJson(), tokens: tokens);

      await service.signIn('suresh', 'pw');
      await service.signOut();

      expect(service.isSignedIn, isFalse);
      expect(service.token, isNull);
      expect(tokens.cleared, isTrue);
    });

    test('tells its listeners, so the app leaves the signed-in screens', () async {
      final AuthService service = AuthService(tokens: _FakeTokenStore());

      int notifications = 0;

      service.addListener(() => notifications++);

      await service.signOut();

      expect(notifications, 1);
    });
  });

  group('ConnectivityService', () {
    test('announces the transition, not every event', () async {
      final _FakeConnectivity platform = _FakeConnectivity();
      final ConnectivityService service = ConnectivityService(connectivity: platform);

      await service.start();

      final List<void> restored = <void>[];
      service.onRestored.listen(restored.add);

      platform.emit(<ConnectivityResult>[ConnectivityResult.none]);
      await pumpEventQueue();

      expect(service.isOnline, isFalse);

      platform.emit(<ConnectivityResult>[ConnectivityResult.wifi]);
      platform.emit(<ConnectivityResult>[ConnectivityResult.mobile]);
      await pumpEventQueue();

      // Two "online" events, one transition. Firing on each would start a sync
      // pass per event as a phone hops between wifi and mobile in a car park.
      expect(service.isOnline, isTrue);
      expect(restored, hasLength(1));

      service.dispose();
    });

    test('treats an empty result list as offline', () async {
      final _FakeConnectivity platform = _FakeConnectivity();
      final ConnectivityService service = ConnectivityService(connectivity: platform);

      await service.start();

      platform.emit(<ConnectivityResult>[]);
      await pumpEventQueue();

      expect(service.isOnline, isFalse);

      service.dispose();
    });

    test('reads the current state at startup rather than assuming online', () async {
      final _FakeConnectivity platform = _FakeConnectivity(
        initial: <ConnectivityResult>[ConnectivityResult.none],
      );

      final ConnectivityService service = ConnectivityService(connectivity: platform);

      await service.start();

      // An app opened in a basement is offline from the first frame, and a queue
      // that assumed otherwise would post into a void before finding out.
      expect(service.isOnline, isFalse);

      service.dispose();
    });
  });
}

/// A [TokenStore] that keeps the session in memory.
class _FakeTokenStore implements TokenStore {
  Session? stored;
  bool cleared = false;

  final List<Session> writes = <Session>[];

  @override
  Future<Session?> read() async => stored;

  @override
  Future<void> write(Session session) async {
    stored = session;
    writes.add(session);
  }

  @override
  Future<void> clear() async {
    stored = null;
    cleared = true;
  }
}

/// A [Connectivity] whose results the test drives.
class _FakeConnectivity implements Connectivity {
  _FakeConnectivity({
    this.initial = const <ConnectivityResult>[ConnectivityResult.wifi],
  });

  final List<ConnectivityResult> initial;

  final StreamController<List<ConnectivityResult>> _controller =
      StreamController<List<ConnectivityResult>>.broadcast();

  void emit(List<ConnectivityResult> results) => _controller.add(results);

  @override
  Future<List<ConnectivityResult>> checkConnectivity() async => initial;

  @override
  Stream<List<ConnectivityResult>> get onConnectivityChanged => _controller.stream;
}
