/// Every failure the API layer surfaces, as a closed set.
///
/// Sealed so a `switch` over an outcome is exhaustive: the sync loop has to treat
/// "no signal" (retry later), "already verified" (stop, this is done) and "the
/// server rejected it" (stop, a human must look) completely differently, and a
/// bare `Exception` invites all three to be handled as one generic error.
sealed class ApiException implements Exception {
  /// Creates an exception carrying a message fit to show a user.
  const ApiException(this.message);

  /// Human-readable detail, taken from the server's problem details where present.
  final String message;

  @override
  String toString() => message;
}

/// The device could not reach the server: no signal, DNS failure, or a timeout.
///
/// The one failure that means "try again later" rather than "something is wrong".
final class NetworkUnavailableException extends ApiException {
  /// Creates a network-unavailable failure.
  const NetworkUnavailableException([
    super.message = 'No connection to the AMS server.',
  ]);
}

/// The session is missing, expired or rejected. The user must sign in again.
final class UnauthorizedException extends ApiException {
  /// Creates an unauthorized failure.
  const UnauthorizedException([super.message = 'Sign in again to continue.']);
}

/// Nothing matched — or the caller is not allowed to see what matched.
///
/// The API deliberately returns the same response for both (`SKILL.md` §4):
/// whether a record exists at a branch the caller cannot see is itself
/// information. The client must not try to distinguish them either.
final class NotFoundException extends ApiException {
  /// Creates a not-found failure.
  const NotFoundException([super.message = 'Not found.']);
}

/// The server refused because the state already moved on.
///
/// For physical verification this is `UQ_PV (CycleId, AssetId)` — one verification
/// per asset per cycle. It is an outcome, not an error: the asset has been
/// verified, and the right response is to show the existing record.
final class ConflictException extends ApiException {
  /// Creates a conflict failure, optionally carrying the server's response body.
  const ConflictException(super.message, {this.body});

  /// Parsed problem-details body, when the server sent one.
  final Map<String, dynamic>? body;
}

/// The request was malformed or failed validation.
final class BadRequestException extends ApiException {
  /// Creates a bad-request failure.
  const BadRequestException(super.message);
}

/// Anything else the server returned, kept with its status code for the log.
final class ServerException extends ApiException {
  /// Creates a server failure for [statusCode].
  const ServerException(this.statusCode, super.message);

  /// HTTP status code the server returned.
  final int statusCode;

  @override
  String toString() => 'HTTP $statusCode: $message';
}
