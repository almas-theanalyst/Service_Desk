import 'dart:async';

import 'package:ams_mobile/core/auth/session.dart';
import 'package:ams_mobile/core/auth/token_store.dart';
import 'package:ams_mobile/core/connectivity/connectivity_service.dart';
import 'package:ams_mobile/core/device/photo_service.dart';
import 'package:ams_mobile/core/storage/setting_store.dart';
import 'package:ams_mobile/features/verification/data/cycle_asset_dao.dart';
import 'package:ams_mobile/features/verification/data/pending_capture_dao.dart';
import 'package:ams_mobile/features/verification/data/verification_api.dart';
import 'package:ams_mobile/features/verification/domain/pending_capture.dart';
import 'package:ams_mobile/features/verification/domain/verification_asset.dart';
import 'package:ams_mobile/features/verification/domain/verification_cycle.dart';
import 'package:flutter/foundation.dart';

/// In-memory stand-ins for everything VerificationController talks to.
///
/// Shared between the controller tests and the widget tests, which need the same
/// collaborators: a screen driven by a real controller over these fakes
/// exercises the wiring between the two, where a second set written for the
/// widget tests would only ever agree with itself.

/// A [VerificationApi] whose every call is scripted.
class FakeApi implements VerificationApi {
  FakeApi({required this.cycle, required this.assets});

  final VerificationCycle cycle;
  final List<VerificationAsset> assets;

  Object? cycleFailure;
  Object? assetsFailure;
  Object? recordFailure;

  /// Failures keyed by asset id, for asserting a mixed pass.
  Map<int, Object> failureFor = <int, Object>{};

  /// Lets a test hold a post open, to prove two passes cannot overlap.
  Future<void> Function()? beforeRecord;

  final List<PendingCapture> recorded = <PendingCapture>[];
  int assetCalls = 0;
  int attempts = 0;

  @override
  Future<VerificationCycle> activeCycle() async {
    if (cycleFailure case final Object failure) {
      throw failure;
    }

    return cycle;
  }

  @override
  Future<List<VerificationAsset>> cycleAssets({int? cycleId}) async {
    assetCalls++;

    if (assetsFailure case final Object failure) {
      throw failure;
    }

    return assets;
  }

  @override
  Future<void> record(PendingCapture capture) async {
    attempts++;

    if (beforeRecord case final Future<void> Function() hold) {
      await hold();
    }

    if (failureFor[capture.assetId] case final Object failure) {
      throw failure;
    }

    if (recordFailure case final Object failure) {
      throw failure;
    }

    recorded.add(capture);
  }
}

/// An in-memory stand-in for the SQLite capture table.
class FakeCaptureDao implements PendingCaptureDao {
  final List<PendingCapture> rows = <PendingCapture>[];

  /// Set to make the next insert fail the way the unique index does.
  Object? insertFailure;

  @override
  Future<PendingCapture> insert(PendingCapture capture) async {
    if (insertFailure case final Object failure) {
      throw failure;
    }

    rows.add(capture);
    return capture;
  }

  @override
  Future<List<PendingCapture>> listAll() async => List<PendingCapture>.from(rows);

  @override
  Future<List<PendingCapture>> listPending() async => rows
      .where((PendingCapture row) => row.status == CaptureStatus.pending)
      .toList();

  @override
  Future<int> countPending() async => (await listPending()).length;

  @override
  Future<PendingCapture?> findForAsset(int cycleId, int assetId) async => rows
      .where(
        (PendingCapture row) => row.cycleId == cycleId && row.assetId == assetId,
      )
      .firstOrNull;

  @override
  Future<void> updateOutcome(PendingCapture capture) async {
    final int index = rows.indexWhere(
      (PendingCapture row) => row.clientCaptureId == capture.clientCaptureId,
    );

    if (index >= 0) {
      rows[index] = capture;
    }
  }

  @override
  Future<int> clearCompleted() async {
    final int before = rows.length;

    rows.removeWhere(
      (PendingCapture row) =>
          row.status == CaptureStatus.synced ||
          row.status == CaptureStatus.alreadyVerified,
    );

    return before - rows.length;
  }
}

/// An in-memory stand-in for the cached roster table.
class FakeRosterDao implements CycleAssetDao {
  FakeRosterDao(this.rows);

  List<VerificationAsset> rows;

  final List<VerificationAsset> replaced = <VerificationAsset>[];

  @override
  Future<void> replace(int cycleId, List<VerificationAsset> assets) async {
    replaced
      ..clear()
      ..addAll(assets);

    rows = assets;
  }

  @override
  Future<List<VerificationAsset>> list(int cycleId) async => rows;

  @override
  Future<VerificationAsset?> findByScan(int cycleId, String scanned) async => rows
      .where((VerificationAsset row) => row.matchesScan(scanned))
      .firstOrNull;
}

class FakeSettings implements SettingStore {
  final Map<String, Map<String, dynamic>> stored = <String, Map<String, dynamic>>{};
  final Map<String, Map<String, dynamic>> written = <String, Map<String, dynamic>>{};

  @override
  Future<Map<String, dynamic>?> readJson(String name) async => stored[name];

  @override
  Future<void> writeJson(String name, Map<String, dynamic> value) async {
    stored[name] = value;
    written[name] = value;
  }
}

class FakeConnectivity extends ChangeNotifier implements ConnectivityService {
  final StreamController<void> _restored = StreamController<void>.broadcast();

  bool online = true;

  @override
  bool get isOnline => online;

  @override
  Stream<void> get onRestored => _restored.stream;

  @override
  Future<void> start() async {}

  /// Fires the transition the controller subscribes to.
  void announceRestored() => _restored.add(null);

  @override
  void dispose() {
    unawaited(_restored.close());
    super.dispose();
  }
}

class FakePhotos implements PhotoService {
  final List<String> discarded = <String>[];

  /// What the camera returns; null stands for the auditor cancelling.
  String? nextPath;

  @override
  Future<String?> capture() async => nextPath;

  @override
  Future<void> discard(String? path) async {
    if (path != null) {
      discarded.add(path);
    }
  }
}

/// A [TokenStore] that keeps the session in memory.
class FakeTokenStore implements TokenStore {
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
