import 'dart:convert';

import 'package:ams_mobile/core/auth/session.dart';
import 'package:ams_mobile/core/auth/token_store.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';

/// The session, and where it is kept between launches.
///
/// A verification device is carried round a site all day and is exactly the kind
/// of phone that gets left on a bench, which is why the token lives in the
/// platform keystore rather than in preferences. What matters here is smaller
/// than that and easier to get wrong: a stored session that cannot be read must
/// leave the app on the sign-in screen, not stop it starting.
void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  Session session({
    String token = 'a-token',
    Duration validFor = const Duration(hours: 8),
    List<String> capabilities = const <String>['verification.record'],
  }) => Session.fromJson(<String, dynamic>{
    'token': token,
    'expiresOnUtc': DateTime.now().toUtc().add(validFor).toIso8601String(),
    'displayName': 'Suresh Kumar',
    'roles': <String>['Auditor'],
    'capabilities': capabilities,
    'branchIds': <int>[1, 2],
    'hasAllBranches': false,
    'mustChangePassword': false,
  });

  group('Session', () {
    test('holds a capability it was granted', () {
      // The same list the server resolved at sign-in. The app checks it to
      // decide what to offer; the server checks it again on every request.
      expect(session().can('verification.record'), isTrue);
    });

    test('does not hold one it was not', () {
      expect(session().can('sap.manage'), isFalse);
    });

    test('holds nothing when the list came back empty', () {
      expect(session(capabilities: <String>[]).can('verification.record'), isFalse);
    });

    test('is expired once its own expiry has passed', () {
      // Checked before a stored session is restored, so the app opens on sign-in
      // rather than on a scan screen that 401s at the first submit — which,
      // offline, would be discovered hours later at sync.
      expect(session(validFor: const Duration(seconds: -1)).isExpired, isTrue);
    });

    test('is not expired while the token still has time on it', () {
      expect(session().isExpired, isFalse);
    });

    test('round-trips through the shape it is stored in', () {
      final Session original = session();
      final Session restored = Session.fromJson(
        jsonDecode(jsonEncode(original.toJson())) as Map<String, dynamic>,
      );

      expect(restored.token, original.token);
      expect(restored.displayName, original.displayName);
      expect(restored.capabilities, original.capabilities);
      expect(restored.branchIds, <int>[1, 2]);
      expect(restored.hasAllBranches, isFalse);

      // To the second. A serialisation that lost the timezone would make a live
      // session look expired, or an expired one look live.
      expect(
        restored.expiresOnUtc.toIso8601String(),
        original.expiresOnUtc.toIso8601String(),
      );
    });

    test('reads a response with a mixed-type list without choking', () {
      final Session parsed = Session.fromJson(<String, dynamic>{
        'token': 'a-token',
        'expiresOnUtc': DateTime.now().toUtc().toIso8601String(),
        'displayName': 'Suresh Kumar',
        'capabilities': <dynamic>['verification.record', 42, null],
        'branchIds': <dynamic>[1, 'two', null],
      });

      // Defensive because the alternative is a crash at sign-in against a server
      // one version ahead. Non-strings and non-ints are dropped, not fatal.
      expect(parsed.capabilities, <String>['verification.record']);
      expect(parsed.branchIds, <int>[1]);
    });

    test('treats an unreadable expiry as already expired', () {
      final Session parsed = Session.fromJson(<String, dynamic>{
        'token': 'a-token',
        'expiresOnUtc': 'not a date',
      });

      // The safe direction. Defaulting to "valid" would hand out a token the
      // server has no reason to accept.
      expect(parsed.isExpired, isTrue);
    });
  });

  group('TokenStore', () {
    test('writes a session and reads it back', () async {
      FlutterSecureStorage.setMockInitialValues(<String, String>{});

      final TokenStore store = TokenStore();
      final Session original = session();

      await store.write(original);

      final Session? restored = await store.read();

      expect(restored?.token, 'a-token');
      expect(restored?.displayName, 'Suresh Kumar');
      expect(restored?.can('verification.record'), isTrue);
    });

    test('answers null when nothing was ever stored', () async {
      FlutterSecureStorage.setMockInitialValues(<String, String>{});

      expect(await TokenStore().read(), isNull);
    });

    test('answers null for an empty entry rather than parsing it', () async {
      FlutterSecureStorage.setMockInitialValues(<String, String>{'ams.session': ''});

      // An empty string decodes as a FormatException; treating it as "no
      // session" is the same outcome with none of the noise.
      expect(await TokenStore().read(), isNull);
    });

    test('discards an entry it cannot parse instead of failing to start', () async {
      FlutterSecureStorage.setMockInitialValues(<String, String>{
        'ams.session': 'not json at all',
      });

      final TokenStore store = TokenStore();

      // A session written by an older build is not worth migrating: signing in
      // again costs seconds, and a half-parsed token fails later and less
      // clearly. What must not happen is the app refusing to open.
      expect(await store.read(), isNull);

      // And it is gone, so the next launch does not retry the same bad entry.
      expect(await store.read(), isNull);
    });

    test('replaces rather than accumulating on a second sign-in', () async {
      FlutterSecureStorage.setMockInitialValues(<String, String>{});

      final TokenStore store = TokenStore();

      await store.write(session());
      await store.write(session(token: 'a-newer-token'));

      expect((await store.read())?.token, 'a-newer-token');
    });

    test('clears on sign-out', () async {
      FlutterSecureStorage.setMockInitialValues(<String, String>{});

      final TokenStore store = TokenStore();

      await store.write(session());
      await store.clear();

      // The device is shared between auditors on some sites. A token left
      // behind is the next person's session.
      expect(await store.read(), isNull);
    });

    test('stores an expired session rather than silently dropping it', () async {
      FlutterSecureStorage.setMockInitialValues(<String, String>{});

      final TokenStore store = TokenStore();

      await store.write(session(validFor: const Duration(hours: -1)));

      final Session? restored = await store.read();

      // Deciding what to do about expiry is AuthService's job, not the store's.
      // Two places making that call is how they end up disagreeing.
      expect(restored, isNotNull);
      expect(restored?.isExpired, isTrue);
    });
  });
}
