import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:uuid/uuid.dart';

import '../../../core/api/api_exception.dart';
import '../../../core/connectivity/connectivity_service.dart';
import '../../../core/device/photo_service.dart';
import '../../../core/storage/setting_store.dart';
import '../data/cycle_asset_dao.dart';
import '../data/pending_capture_dao.dart';
import '../data/verification_api.dart';
import '../domain/pending_capture.dart';
import '../domain/verification_asset.dart';
import '../domain/verification_cycle.dart';
import '../domain/working_condition.dart';

/// Result of resolving a scanned code against the cached cycle roster.
sealed class ScanResolution {
  const ScanResolution();
}

/// The scan matched an asset's number.
final class ScanMatched extends ScanResolution {
  /// Creates a matched outcome.
  const ScanMatched(this.asset, this.scannedValue, {this.alreadyCaptured});

  /// The asset whose number the scan equals.
  final VerificationAsset asset;

  /// The raw string the scanner read, kept verbatim for `ScannedQrValue`.
  final String scannedValue;

  /// A capture this device already holds for the asset, if any.
  final PendingCapture? alreadyCaptured;
}

/// The scan resolved to nothing in the cycle.
///
/// Not a dead end. The auditor is holding an asset that exists, so the app
/// offers the roster to pick from and the raw scan travels with the capture — at
/// which point the server flags the mismatch. Refusing here would lose the
/// finding *and* the verification.
final class ScanUnmatched extends ScanResolution {
  /// Creates an unmatched outcome.
  const ScanUnmatched(this.scannedValue);

  /// What the scanner read.
  final String scannedValue;
}

/// Nothing could be done with the scan at all.
final class ScanUnavailable extends ScanResolution {
  /// Creates an unavailable outcome.
  const ScanUnavailable(this.message);

  /// Why.
  final String message;
}

/// What happened to one capture during a sync pass.
enum SyncOutcome {
  /// Accepted by the server.
  accepted,

  /// The server already had a verification for this asset in this cycle.
  alreadyVerified,

  /// Still no connection; the capture stays queued.
  stillOffline,

  /// The server refused it for good.
  rejected,
}

/// Holds the active cycle, the cached roster and the offline capture queue.
///
/// Offline-first is the whole design, not a fallback (`ARCHITECTURE.md` §1: the
/// mobile client exists because physical verification needs camera, GPS and an
/// offline queue). Two consequences run through everything below: a scan is
/// resolved from the cached roster rather than a round trip, and a capture is
/// written to SQLite and is *then* recorded — the network is a background detail
/// from that point on.
class VerificationController extends ChangeNotifier {
  /// Creates the controller.
  VerificationController({
    required this._api,
    required this._captures,
    required this._roster,
    required this._settings,
    required this._connectivity,
    required this._photos,
    Uuid? uuid,
  }) : _uuid = uuid ?? const Uuid();

  static const String _cycleSettingName = 'verification.activeCycle';

  /// Text the API uses for the one 409 that means "done", as opposed to the one
  /// that means "the cycle is closed".
  ///
  /// Matching on the message is not something to be proud of. The endpoint
  /// returns problem details with no machine-readable code, and the two
  /// conflicts need opposite handling — one is a terminal success, the other is
  /// a refusal. Anything unrecognised is treated as a refusal, so a wording
  /// change costs a capture flagged for a human rather than one silently
  /// swallowed.
  static const String _alreadyVerifiedMarker = 'already been verified';

  final VerificationApi _api;
  final PendingCaptureDao _captures;
  final CycleAssetDao _roster;
  final SettingStore _settings;
  final ConnectivityService _connectivity;
  final PhotoService _photos;
  final Uuid _uuid;

  StreamSubscription<void>? _restoredSubscription;

  VerificationCycle? _cycle;
  List<PendingCapture> _queue = <PendingCapture>[];
  List<VerificationAsset> _assets = <VerificationAsset>[];
  bool _isSyncing = false;
  bool _isLoading = false;
  String? _statusMessage;

  /// The cycle captures are being recorded against, from the server or the cache.
  VerificationCycle? get cycle => _cycle;

  /// Everything in the on-device queue, newest first.
  List<PendingCapture> get captures => List<PendingCapture>.unmodifiable(_queue);

  /// The cached roster for the active cycle.
  List<VerificationAsset> get assets =>
      List<VerificationAsset>.unmodifiable(_assets);

  /// How many captures are still waiting to reach the server.
  int get pendingCount =>
      _queue.where((PendingCapture c) => c.status == CaptureStatus.pending).length;

  /// True while a sync pass is running.
  bool get isSyncing => _isSyncing;

  /// True while the cycle is being fetched.
  bool get isLoading => _isLoading;

  /// Last thing worth telling the user, or null.
  String? get statusMessage => _statusMessage;

  /// True when the device believes it has a network interface.
  bool get isOnline => _connectivity.isOnline;

  /// Loads the cycle, roster and queue, then drains on every reconnect.
  ///
  /// The subscription is why the queue empties without anybody pressing
  /// anything. An auditor who walks out of a basement should not have to
  /// remember to sync — the one who forgets is the one whose phone is wiped
  /// before anybody notices.
  Future<void> start() async {
    _restoredSubscription ??= _connectivity.onRestored.listen((_) {
      unawaited(sync());
    });

    await refresh();
  }

  /// Re-reads local state and re-fetches the cycle and roster when online.
  Future<void> refresh() async {
    _isLoading = true;
    notifyListeners();

    _queue = await _captures.listAll();
    await _loadCycle();

    final VerificationCycle? cycle = _cycle;

    if (cycle != null) {
      await _loadRoster(cycle.cycleId);
    }

    _isLoading = false;
    notifyListeners();

    if (_connectivity.isOnline && pendingCount > 0) {
      unawaited(sync());
    }
  }

  /// Resolves a scan against the cached roster. No network call.
  Future<ScanResolution> resolve(String scannedValue) async {
    final String scanned = scannedValue.trim();

    if (scanned.isEmpty) {
      return const ScanUnavailable('That code was empty.');
    }

    final VerificationCycle? cycle = _cycle;

    if (cycle == null) {
      return const ScanUnavailable(
        'No verification cycle is loaded. Connect once to download the cycle.',
      );
    }

    if (_assets.isEmpty) {
      return const ScanUnavailable(
        'No assets have been downloaded for this cycle yet. Connect and pull to refresh.',
      );
    }

    final VerificationAsset? match = await _roster.findByScan(
      cycle.cycleId,
      scanned,
    );

    if (match == null) {
      return ScanUnmatched(scanned);
    }

    return ScanMatched(
      match,
      scanned,
      alreadyCaptured: await _captures.findForAsset(cycle.cycleId, match.assetId),
    );
  }

  /// Records a capture on the device, then tries to send it.
  ///
  /// Returns the stored capture. It is saved before any network call, so the
  /// auditor's work is safe the moment they tap save.
  Future<PendingCapture> capture({
    required VerificationAsset asset,
    required String scannedValue,
    required WorkingCondition condition,
    required bool serialVerified,
    String? latitude,
    String? longitude,
    String? photoPath,
    String? remarks,
  }) async {
    final VerificationCycle? cycle = _cycle;

    if (cycle == null) {
      throw StateError('No verification cycle is active.');
    }

    final PendingCapture stored = await _captures.insert(
      PendingCapture(
        clientCaptureId: _uuid.v4(),
        cycleId: cycle.cycleId,
        assetId: asset.assetId,
        assetNumber: asset.assetNumber,
        assetName: asset.assetName,
        scannedQrValue: scannedValue,
        expectedQrValue: asset.expectedScanValue,
        gpsLatitude: latitude,
        gpsLongitude: longitude,
        photoPath: photoPath,
        workingCondition: condition,
        serialVerified: serialVerified,
        remarks: remarks,
        capturedOnUtc: DateTime.now().toUtc(),
      ),
    );

    _queue = await _captures.listAll();
    notifyListeners();

    if (_connectivity.isOnline) {
      unawaited(sync());
    }

    return stored;
  }

  /// Sends every pending capture, oldest first.
  ///
  /// Stops at the first capture that cannot reach the server: if one post failed
  /// on connectivity the next twenty will too, and hammering them turns a dead
  /// spot into a flat battery.
  Future<void> sync() async {
    if (_isSyncing) {
      return;
    }

    _isSyncing = true;
    _statusMessage = null;
    notifyListeners();

    int sent = 0;
    int alreadyVerified = 0;
    int rejected = 0;

    try {
      for (final PendingCapture capture in await _captures.listPending()) {
        final SyncOutcome outcome = await _send(capture);

        switch (outcome) {
          case SyncOutcome.accepted:
            sent++;
          case SyncOutcome.alreadyVerified:
            alreadyVerified++;
          case SyncOutcome.rejected:
            rejected++;
          case SyncOutcome.stillOffline:
            _statusMessage =
                'Still offline. ${await _captures.countPending()} capture(s) waiting.';
            return;
        }
      }

      _statusMessage = _summarise(sent, alreadyVerified, rejected);
    } finally {
      _queue = await _captures.listAll();
      _isSyncing = false;
      notifyListeners();
    }
  }

  /// Removes captures the server has confirmed, and their photos.
  Future<void> clearCompleted() async {
    for (final PendingCapture capture in _queue) {
      if (capture.status == CaptureStatus.synced ||
          capture.status == CaptureStatus.alreadyVerified) {
        await _photos.discard(capture.photoPath);
      }
    }

    await _captures.clearCompleted();
    _queue = await _captures.listAll();
    notifyListeners();
  }

  @override
  void dispose() {
    unawaited(_restoredSubscription?.cancel());
    super.dispose();
  }

  Future<SyncOutcome> _send(PendingCapture capture) async {
    final int attempt = capture.attemptCount + 1;

    try {
      await _api.record(capture);

      await _captures.updateOutcome(
        capture.copyWith(
          status: CaptureStatus.synced,
          attemptCount: attempt,
          lastMessage: 'Recorded on the server.',
        ),
      );

      return SyncOutcome.accepted;
    } on ConflictException catch (error) {
      final bool duplicate = error.message.toLowerCase().contains(
        _alreadyVerifiedMarker,
      );

      if (!duplicate) {
        // The other 409: the cycle is not open. Retrying will not reopen it.
        await _captures.updateOutcome(
          capture.copyWith(
            status: CaptureStatus.rejected,
            attemptCount: attempt,
            lastMessage: error.message,
          ),
        );

        return SyncOutcome.rejected;
      }

      // The unique index on (cycle, asset) did its job. This is the expected end
      // state for an asset somebody else already verified, so it is recorded as
      // done and never retried — a queue that retries a permanent 409 never
      // empties, and a badge that never clears is one people stop reading.
      await _captures.updateOutcome(
        capture.copyWith(
          status: CaptureStatus.alreadyVerified,
          attemptCount: attempt,
          lastMessage: await _describeExisting(capture, error),
        ),
      );

      return SyncOutcome.alreadyVerified;
    } on NetworkUnavailableException {
      await _captures.updateOutcome(
        capture.copyWith(
          attemptCount: attempt,
          lastMessage: 'Waiting for a connection.',
        ),
      );

      return SyncOutcome.stillOffline;
    } on UnauthorizedException catch (error) {
      // The session expired while the capture sat in the queue. Left pending: it
      // goes out on the next pass, after the auditor signs in again.
      await _captures.updateOutcome(
        capture.copyWith(attemptCount: attempt, lastMessage: error.message),
      );

      return SyncOutcome.stillOffline;
    } on ApiException catch (error) {
      await _captures.updateOutcome(
        capture.copyWith(
          status: CaptureStatus.rejected,
          attemptCount: attempt,
          lastMessage: error.message,
        ),
      );

      return SyncOutcome.rejected;
    }
  }

  /// Turns a duplicate 409 into something an auditor can act on.
  ///
  /// The roster carries the existing verification's condition and timestamp, so
  /// a refresh answers "who got there first" without a dedicated endpoint.
  Future<String> _describeExisting(
    PendingCapture capture,
    ConflictException error,
  ) async {
    try {
      final List<VerificationAsset> rows = await _api.cycleAssets(
        cycleId: capture.cycleId,
      );

      final VerificationAsset? existing = rows
          .where((VerificationAsset row) => row.assetId == capture.assetId)
          .firstOrNull;

      if (existing?.verifiedOnUtc case final DateTime verifiedOn) {
        final DateTime local = verifiedOn.toLocal();

        return 'Already verified in this cycle as '
            '${existing?.condition ?? 'recorded'} on '
            '${local.day.toString().padLeft(2, '0')}/'
            '${local.month.toString().padLeft(2, '0')}/${local.year}.';
      }

      return error.message;
    } on ApiException {
      // The detail is a nicety; the conflict itself is the answer.
      return error.message;
    }
  }

  Future<void> _loadCycle() async {
    try {
      final VerificationCycle fetched = await _api.activeCycle();

      _cycle = fetched;
      await _settings.writeJson(_cycleSettingName, fetched.toJson());
      return;
    } on NetworkUnavailableException {
      // Expected on site. Fall through to the cache.
    } on NotFoundException {
      _statusMessage = 'No verification cycle is active.';
    } on ApiException catch (error) {
      _statusMessage = error.message;
    }

    final Map<String, dynamic>? cached = await _settings.readJson(
      _cycleSettingName,
    );

    if (cached != null) {
      _cycle = VerificationCycle.fromJson(cached);
    }
  }

  Future<void> _loadRoster(int cycleId) async {
    try {
      final List<VerificationAsset> fetched = await _api.cycleAssets(
        cycleId: cycleId,
      );

      await _roster.replace(cycleId, fetched);
    } on ApiException {
      // Offline, or the roster read failed. The cached copy is what scanning
      // needs, and it is better than nothing by a wide margin.
    }

    _assets = await _roster.list(cycleId);
  }

  static String _summarise(int sent, int alreadyVerified, int rejected) {
    if (sent == 0 && alreadyVerified == 0 && rejected == 0) {
      return 'Nothing to sync.';
    }

    final List<String> parts = <String>[
      if (sent > 0) '$sent synced',
      if (alreadyVerified > 0) '$alreadyVerified already verified',
      if (rejected > 0) '$rejected rejected',
    ];

    return parts.join(', ');
  }
}
