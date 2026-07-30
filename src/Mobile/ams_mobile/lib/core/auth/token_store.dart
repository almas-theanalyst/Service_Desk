import 'dart:convert';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import 'session.dart';

/// Persists the signed-in session in platform-encrypted storage.
///
/// The Keystore/Keychain rather than shared preferences: a verification device is
/// carried around a site all day and is exactly the kind of phone that gets left
/// on a bench. A bearer token in plain preferences is readable by anything with
/// file access on a rooted handset.
///
/// The MFA challenge token is deliberately never persisted. It is valid for five
/// minutes at one endpoint (`ARCHITECTURE.md` §4) and writing it to disk would
/// give it a lifetime the design does not intend.
class TokenStore {
  /// Creates a store, optionally over a supplied [storage] for tests.
  TokenStore({FlutterSecureStorage? storage})
    : _storage = storage ?? const FlutterSecureStorage();

  static const String _sessionKey = 'ams.session';

  final FlutterSecureStorage _storage;

  /// Reads the stored session, or null when there is none or it cannot be parsed.
  Future<Session?> read() async {
    final String? raw = await _storage.read(key: _sessionKey);

    if (raw == null || raw.isEmpty) {
      return null;
    }

    try {
      return Session.fromJson(jsonDecode(raw) as Map<String, dynamic>);
    } on FormatException {
      // A session written by an older build is not worth migrating — signing in
      // again costs seconds, and a half-parsed token fails later and less clearly.
      await clear();
      return null;
    }
  }

  /// Replaces the stored session.
  Future<void> write(Session session) =>
      _storage.write(key: _sessionKey, value: jsonEncode(session.toJson()));

  /// Removes the stored session.
  Future<void> clear() => _storage.delete(key: _sessionKey);
}
