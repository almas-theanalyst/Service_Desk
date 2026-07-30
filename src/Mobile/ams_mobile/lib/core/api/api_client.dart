import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:http/http.dart' as http;

import '../config/app_config.dart';
import 'api_exception.dart';

/// Supplies the current bearer token, or null when signed out.
///
/// A callback rather than a session object so the client does not depend on the
/// auth service that depends on it.
typedef TokenProvider = String? Function();

/// The single HTTP entry point to `AMS.Api`.
///
/// Two responsibilities, both of which are worth having in exactly one place:
/// attaching the bearer token, and turning transport and status-code failures
/// into the closed [ApiException] set so callers can `switch` on the outcome.
class ApiClient {
  /// Creates a client. [httpClient] is injectable for tests.
  ApiClient({required this._tokenProvider, http.Client? httpClient})
    : _http = httpClient ?? http.Client();

  final TokenProvider _tokenProvider;
  final http.Client _http;

  /// GETs [path] and decodes a JSON object.
  Future<Map<String, dynamic>> getJson(
    String path, {
    Map<String, String>? query,
    bool authenticated = true,
  }) => _send(
    () => _http.get(_uri(path, query), headers: _headers(authenticated)),
  );

  /// POSTs [body] as JSON to [path] and decodes the JSON object returned.
  Future<Map<String, dynamic>> postJson(
    String path, {
    Object? body,
    bool authenticated = true,
  }) => _send(
    () => _http.post(
      _uri(path),
      headers: <String, String>{
        ..._headers(authenticated),
        'Content-Type': 'application/json',
      },
      body: jsonEncode(body ?? const <String, dynamic>{}),
    ),
  );

  /// Releases the underlying connection pool.
  void dispose() => _http.close();

  Uri _uri(String path, [Map<String, String>? query]) {
    final Uri base = Uri.parse(AppConfig.apiBaseUrl);

    return base.replace(
      path: '${base.path}/${path.startsWith('/') ? path.substring(1) : path}'
          .replaceAll('//', '/'),
      queryParameters: (query == null || query.isEmpty) ? null : query,
    );
  }

  Map<String, String> _headers(bool authenticated) {
    final String? token = authenticated ? _tokenProvider() : null;

    return <String, String>{
      'Accept': 'application/json',
      if (token != null && token.isNotEmpty) 'Authorization': 'Bearer $token',
    };
  }

  Future<Map<String, dynamic>> _send(
    Future<http.Response> Function() request,
  ) async {
    final http.Response response;

    try {
      response = await request().timeout(AppConfig.requestTimeout);
    } on SocketException catch (error) {
      throw NetworkUnavailableException(_offlineMessage(error.message));
    } on http.ClientException catch (error) {
      throw NetworkUnavailableException(_offlineMessage(error.message));
    } on HandshakeException {
      throw const NetworkUnavailableException(
        'The AMS server could not be verified. Check the site network.',
      );
    } on TimeoutException {
      throw const NetworkUnavailableException(
        'The AMS server did not respond in time.',
      );
    }

    final Map<String, dynamic> body = _decode(response.body);

    if (response.statusCode >= 200 && response.statusCode < 300) {
      return body;
    }

    final String detail = _detail(body, response.statusCode);

    switch (response.statusCode) {
      case 400:
      case 422:
        throw BadRequestException(detail);
      case 401:
      case 403:
        throw UnauthorizedException(detail);
      case 404:
        throw NotFoundException(detail);
      case 409:
        throw ConflictException(detail, body: body);
      default:
        throw ServerException(response.statusCode, detail);
    }
  }

  static Map<String, dynamic> _decode(String body) {
    if (body.isEmpty) {
      return const <String, dynamic>{};
    }

    try {
      final dynamic decoded = jsonDecode(body);
      return decoded is Map<String, dynamic>
          ? decoded
          : <String, dynamic>{'value': decoded};
    } on FormatException {
      return <String, dynamic>{'detail': body};
    }
  }

  /// Problem details put the useful sentence in `detail`; `title` is generic.
  static String _detail(Map<String, dynamic> body, int statusCode) {
    final Object? detail = body['detail'] ?? body['title'];

    return (detail is String && detail.trim().isNotEmpty)
        ? detail
        : 'The AMS server returned $statusCode.';
  }

  static String _offlineMessage(String reason) =>
      'No connection to the AMS server. Captures are saved on this device. ($reason)';
}
