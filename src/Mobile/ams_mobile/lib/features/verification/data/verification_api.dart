import '../../../core/api/api_client.dart';
import '../domain/pending_capture.dart';
import '../domain/verification_asset.dart';
import '../domain/verification_cycle.dart';

/// The Verification module's endpoints, as `VerificationModule` maps them.
class VerificationApi {
  /// Creates the API over [client].
  const VerificationApi(this._client);

  static const String _cyclePath = '/api/verification/cycle';
  static const String _assetsPath = '/api/verification/assets';
  static const String _recordPath = '/api/verification';

  final ApiClient _client;

  /// The active cycle and how far through it the caller's branches are.
  ///
  /// Answers 404 when no cycle is open, which is a real state rather than an
  /// error: captures cannot be recorded outside a campaign.
  Future<VerificationCycle> activeCycle() async =>
      VerificationCycle.fromJson(await _client.getJson(_cyclePath));

  /// Every asset in scope for the cycle, verified or not.
  ///
  /// Fetched whole and cached, because it is what lets the device resolve a scan
  /// without a network round trip.
  Future<List<VerificationAsset>> cycleAssets({int? cycleId}) async {
    final Map<String, dynamic> body = await _client.getJson(
      _assetsPath,
      query: cycleId == null
          ? null
          : <String, String>{'cycleId': '$cycleId'},
    );

    // The endpoint returns a bare JSON array; ApiClient wraps a non-object body
    // under 'value' so every response reaching a caller has the same shape.
    final Object? rows = body['value'];

    return <VerificationAsset>[
      ...?(rows as List<dynamic>?)
          ?.whereType<Map<String, dynamic>>()
          .map(VerificationAsset.fromJson),
    ];
  }

  /// Records one verification.
  ///
  /// Answers 201 with no body on success, and 409 when the unique index on
  /// (cycle, asset) rejects it — the case the offline queue must treat as done
  /// rather than as something to retry.
  Future<void> record(PendingCapture capture) =>
      _client.postJson(_recordPath, body: capture.toJson());
}
