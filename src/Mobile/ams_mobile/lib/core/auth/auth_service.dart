import 'package:flutter/foundation.dart';

import '../api/api_client.dart';
import '../api/api_exception.dart';
import 'session.dart';
import 'token_store.dart';

/// What came back from a sign-in attempt.
///
/// Sealed because the MFA branch is not an error and must not be handled as one:
/// after a correct password the server answers 200 with `mfaRequired: true`, and
/// a client that treats anything other than a token as failure locks out every
/// enrolled user (`Features/SignIn/SignInEndpoint.cs`).
sealed class SignInOutcome {
  const SignInOutcome();
}

/// Both factors satisfied; the session is live.
final class SignedIn extends SignInOutcome {
  /// Creates a successful outcome.
  const SignedIn(this.session);

  /// The established session.
  final Session session;
}

/// The password was accepted and a second factor is outstanding.
final class MfaRequired extends SignInOutcome {
  /// Creates an MFA-pending outcome.
  const MfaRequired(this.challengeToken);

  /// Short-lived token, audience `ams-mfa-challenge`, valid only at
  /// `/api/identity/mfa/verify`.
  ///
  /// Held in memory for the seconds it takes to type a code and never written to
  /// disk — see [TokenStore].
  final String challengeToken;
}

/// The attempt failed, with a message fit to show the user.
final class SignInFailed extends SignInOutcome {
  /// Creates a failed outcome.
  const SignInFailed(this.message);

  /// Why it failed.
  final String message;
}

/// Owns the signed-in session and the two-step sign-in flow.
class AuthService extends ChangeNotifier {
  /// Creates the service over [tokens]; [client] is injected after construction
  /// so the client can read the token this service holds.
  AuthService({required this._tokens});

  static const String _loginPath = '/api/identity/login';
  static const String _mfaVerifyPath = '/api/identity/mfa/verify';

  final TokenStore _tokens;

  ApiClient? _client;
  Session? _session;
  bool _restored = false;

  /// The live session, or null when signed out.
  Session? get session => _session;

  /// True once [restore] has run, so the app can hold the splash until then.
  bool get isRestored => _restored;

  /// True when there is a usable session.
  bool get isSignedIn => _session != null;

  /// The bearer token for [ApiClient], or null when signed out.
  String? get token => _session?.token;

  /// Supplies the client used for sign-in calls.
  ///
  /// Set once at startup. The dependency runs both ways — the client needs this
  /// service's token, this service needs the client — and a setter is a smaller
  /// price than a service locator.
  set client(ApiClient client) => _client = client;

  /// Loads any stored session, discarding one whose token has already expired.
  Future<void> restore() async {
    final Session? stored = await _tokens.read();

    if (stored != null && !stored.isExpired) {
      _session = stored;
    } else if (stored != null) {
      await _tokens.clear();
    }

    _restored = true;
    notifyListeners();
  }

  /// Exchanges credentials at `POST /api/identity/login`.
  Future<SignInOutcome> signIn(String username, String password) async {
    try {
      final Map<String, dynamic> body = await _require().postJson(
        _loginPath,
        authenticated: false,
        body: <String, dynamic>{'username': username, 'password': password},
      );

      if (body['mfaRequired'] == true) {
        final String challenge = body['challengeToken'] as String? ?? '';

        return challenge.isEmpty
            ? const SignInFailed('The server did not issue an MFA challenge.')
            : MfaRequired(challenge);
      }

      return SignedIn(await _establish(body));
    } on ApiException catch (error) {
      return SignInFailed(error.message);
    }
  }

  /// Completes the second factor at `POST /api/identity/mfa/verify`.
  ///
  /// [code] is either a six-digit authenticator code or a recovery code; the
  /// server decides which, and the client must not try to tell them apart —
  /// guessing wrong would reject a valid recovery code at the one moment the
  /// user has nothing else to sign in with.
  Future<SignInOutcome> verifyMfa(String challengeToken, String code) async {
    try {
      final Map<String, dynamic> body = await _require().postJson(
        _mfaVerifyPath,
        authenticated: false,
        body: <String, dynamic>{
          'challengeToken': challengeToken,
          'code': code.trim(),
        },
      );

      return SignedIn(await _establish(body));
    } on ApiException catch (error) {
      return SignInFailed(error.message);
    }
  }

  /// Drops the session locally.
  ///
  /// Queued captures are deliberately left on the device: they are the auditor's
  /// unsynced work, they carry the verifier id the server stamps at sync, and
  /// discarding them on sign-out would lose a day's walking to a mis-tap.
  Future<void> signOut() async {
    _session = null;
    await _tokens.clear();
    notifyListeners();
  }

  Future<Session> _establish(Map<String, dynamic> body) async {
    final Session session = Session.fromJson(body);

    _session = session;
    await _tokens.write(session);
    notifyListeners();

    return session;
  }

  ApiClient _require() =>
      _client ?? (throw StateError('AuthService.client was never assigned.'));
}
