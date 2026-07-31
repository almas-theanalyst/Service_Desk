import 'dart:async';

import 'package:ams_mobile/core/api/api_exception.dart';
import 'package:ams_mobile/core/connectivity/connectivity_service.dart';
import 'package:ams_mobile/core/device/photo_service.dart';
import 'package:ams_mobile/core/storage/setting_store.dart';
import 'package:ams_mobile/features/verification/application/verification_controller.dart';
import 'package:ams_mobile/features/verification/data/cycle_asset_dao.dart';
import 'package:ams_mobile/features/verification/data/pending_capture_dao.dart';
import 'package:ams_mobile/features/verification/data/verification_api.dart';
import 'package:ams_mobile/features/verification/domain/pending_capture.dart';
import 'package:ams_mobile/features/verification/domain/verification_asset.dart';
import 'package:ams_mobile/features/verification/domain/verification_cycle.dart';
import 'package:ams_mobile/features/verification/domain/working_condition.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:uuid/uuid.dart';

/// The offline queue, which is the reason this app exists.
///
/// An auditor walks into a basement with no signal, scans forty assets and walks
/// out. Everything that matters happens in [VerificationController]: a capture
/// is written to SQLite *before* any network call, the queue drains itself on
/// reconnect without anybody pressing anything, and the two 409s the server can
/// return mean opposite things — one is a terminal success, the other is a
/// refusal a human has to look at.
///
/// None of that could be verified by reading it, and all of it fails quietly.
/// A capture that is dropped leaves no trace; a queue that retries a permanent
/// conflict never empties; a badge that never clears is one people stop reading.
void main() {
  const VerificationCycle cycle = VerificationCycle(
    cycleId: 4,
    cycleName: 'Annual PV FY26',
    verifiedCount: 12,
    totalCount: 40,
  );

  const VerificationAsset asset = VerificationAsset(
    assetId: 7,
    assetNumber: 'AMS-000123',
    assetName: 'ThinkPad T14',
    qrCodeValue: '8f14e45f-ceea-467a-9575-27b0f1a1c3d2',
  );

  late _FakeApi api;
  late _FakeCaptureDao captures;
  late _FakeRosterDao roster;
  late _FakeSettings settings;
  late _FakeConnectivity connectivity;
  late _FakePhotos photos;

  VerificationController build() => VerificationController(
    api: api,
    captures: captures,
    roster: roster,
    settings: settings,
    connectivity: connectivity,
    photos: photos,
    uuid: const Uuid(),
  );

  setUp(() {
    api = _FakeApi(cycle: cycle, assets: <VerificationAsset>[asset]);
    captures = _FakeCaptureDao();
    roster = _FakeRosterDao(<VerificationAsset>[asset]);
    settings = _FakeSettings();
    connectivity = _FakeConnectivity();
    photos = _FakePhotos();
  });

  PendingCapture pending({
    int assetId = 7,
    String id = 'capture-1',
    CaptureStatus status = CaptureStatus.pending,
    String? photoPath,
  }) => PendingCapture(
    clientCaptureId: id,
    cycleId: 4,
    assetId: assetId,
    assetNumber: 'AMS-000123',
    assetName: 'ThinkPad T14',
    scannedQrValue: asset.qrCodeValue!,
    expectedQrValue: asset.qrCodeValue,
    workingCondition: WorkingCondition.good,
    serialVerified: true,
    capturedOnUtc: DateTime.utc(2026, 7, 30, 9),
    status: status,
    photoPath: photoPath,
  );

  group('refresh', () {
    test('caches the cycle so the next basement visit still knows which one it is', () async {
      final VerificationController controller = build();

      await controller.refresh();

      expect(controller.cycle?.cycleId, 4);

      // Written on every successful fetch. "Which campaign is this?" is not a
      // question an auditor can answer from a warehouse floor.
      expect(settings.written['verification.activeCycle'], isNotNull);
    });

    test('falls back to the cached cycle when the fetch cannot reach the server', () async {
      settings.stored['verification.activeCycle'] = cycle.toJson();
      api.cycleFailure = const NetworkUnavailableException();

      final VerificationController controller = build();

      await controller.refresh();

      // The expected case on site, not an error. Refusing to start because the
      // server is unreachable would make the app useless exactly where it is
      // needed.
      expect(controller.cycle?.cycleName, 'Annual PV FY26');
      expect(controller.statusMessage, isNull);
    });

    test('says so plainly when no cycle is open', () async {
      api.cycleFailure = const NotFoundException();

      final VerificationController controller = build();

      await controller.refresh();

      // A real state rather than a failure: captures cannot be recorded outside
      // a campaign, and the auditor needs to know that before they start.
      expect(controller.statusMessage, contains('No verification cycle'));
    });

    test('keeps the cached roster when the roster fetch fails', () async {
      api.assetsFailure = const NetworkUnavailableException();

      final VerificationController controller = build();

      await controller.refresh();

      // Scanning resolves against this list. A stale roster beats no roster by
      // a wide margin — the alternative is an auditor who cannot scan anything.
      expect(controller.assets, hasLength(1));
      expect(roster.replaced, isEmpty);
    });

    test('drains the queue on its own when there is a connection and work waiting', () async {
      captures.rows.add(pending());

      final VerificationController controller = build();

      await controller.refresh();
      await pumpEventQueue();

      expect(api.recorded, hasLength(1));
    });

    test('does not try to sync while offline', () async {
      captures.rows.add(pending());
      connectivity.online = false;

      final VerificationController controller = build();

      await controller.refresh();
      await pumpEventQueue();

      expect(api.recorded, isEmpty);
    });
  });

  group('resolve', () {
    test('matches a scan against the cached roster without a network call', () async {
      final VerificationController controller = build();

      await controller.refresh();

      api.recorded.clear();

      final ScanResolution outcome = await controller.resolve(asset.qrCodeValue!);

      expect(outcome, isA<ScanMatched>());
      expect((outcome as ScanMatched).asset.assetNumber, 'AMS-000123');

      // The whole point of caching the roster: a scan in a basement resolves
      // instantly, and a round trip here would make the app unusable on site.
      expect(api.assetCalls, 1);
    });

    test('keeps the raw scan verbatim so the server can flag a mismatch', () async {
      final VerificationController controller = build();

      await controller.refresh();

      final ScanMatched matched =
          await controller.resolve('  ${asset.qrCodeValue!}  ') as ScanMatched;

      // Trimmed of the whitespace a scanner adds, but not otherwise touched —
      // the value travels with the capture and is what the server compares.
      expect(matched.scannedValue, asset.qrCodeValue);
    });

    test('reports an existing capture rather than letting the same asset be recorded twice', () async {
      captures.rows.add(pending());

      final VerificationController controller = build();

      await controller.refresh();

      final ScanMatched matched =
          await controller.resolve(asset.qrCodeValue!) as ScanMatched;

      expect(matched.alreadyCaptured, isNotNull);
    });

    test('does not refuse a scan that matches nothing in the cycle', () async {
      final VerificationController controller = build();

      await controller.refresh();

      final ScanResolution outcome = await controller.resolve('SOMETHING-ELSE');

      // Not a dead end. The auditor is holding a real asset, so the app offers
      // the roster to pick from and the raw scan travels with the capture.
      // Refusing here would lose the finding *and* the verification.
      expect(outcome, isA<ScanUnmatched>());
      expect((outcome as ScanUnmatched).scannedValue, 'SOMETHING-ELSE');
    });

    test('rejects an empty code', () async {
      final VerificationController controller = build();

      await controller.refresh();

      expect(await controller.resolve('   '), isA<ScanUnavailable>());
    });

    test('explains itself when no cycle has ever been downloaded', () async {
      api.cycleFailure = const NetworkUnavailableException();

      final VerificationController controller = build();

      await controller.refresh();

      final ScanResolution outcome = await controller.resolve('ANYTHING');

      // "Nothing happened" is the worst answer here. The auditor needs to know
      // they must connect once before the campaign will work at all.
      expect(outcome, isA<ScanUnavailable>());
      expect((outcome as ScanUnavailable).message, contains('Connect once'));
    });

    test('explains itself when the cycle loaded but the roster did not', () async {
      roster.rows = <VerificationAsset>[];
      api.assetsFailure = const NetworkUnavailableException();

      final VerificationController controller = build();

      await controller.refresh();

      final ScanResolution outcome = await controller.resolve('ANYTHING');

      // A different dead end from "no cycle", and it needs a different sentence:
      // the campaign is known, the assets are not, and pulling once fixes it.
      expect(outcome, isA<ScanUnavailable>());
      expect(
        (outcome as ScanUnavailable).message,
        contains('No assets have been downloaded'),
      );
    });
  });

  group('capture', () {
    test('writes to the device before it tries the network', () async {
      api.recordFailure = const NetworkUnavailableException();

      final VerificationController controller = build();

      await controller.refresh();

      await controller.capture(
        asset: asset,
        scannedValue: asset.qrCodeValue!,
        condition: WorkingCondition.good,
        serialVerified: true,
      );

      await pumpEventQueue();

      // The auditor's work is safe the moment they tap save. A capture that
      // depended on the post succeeding would vanish in the one place this app
      // is designed to be used.
      expect(captures.rows, hasLength(1));
      expect(controller.pendingCount, 1);
    });

    test('refuses to record against no cycle rather than inventing one', () async {
      api.cycleFailure = const NotFoundException();

      final VerificationController controller = build();

      await controller.refresh();

      // A capture with a guessed cycle id is worse than no capture: it would be
      // filed against the wrong campaign and counted in its progress.
      expect(
        () => controller.capture(
          asset: asset,
          scannedValue: 'X',
          condition: WorkingCondition.good,
          serialVerified: true,
        ),
        throwsStateError,
      );
    });

    test('carries the coordinates and photo it was given', () async {
      final VerificationController controller = build();

      await controller.refresh();

      await controller.capture(
        asset: asset,
        scannedValue: asset.qrCodeValue!,
        condition: WorkingCondition.repair,
        serialVerified: false,
        latitude: '12.971599',
        longitude: '77.594566',
        photoPath: '/photos/a.jpg',
        remarks: 'Casing cracked',
      );

      final PendingCapture stored = captures.rows.single;

      // Six decimal places is what DECIMAL(9,6) holds. Rounding on the way
      // through would move the reading by up to a hundred metres.
      expect(stored.gpsLatitude, '12.971599');
      expect(stored.gpsLongitude, '77.594566');
      expect(stored.photoPath, '/photos/a.jpg');
      expect(stored.remarks, 'Casing cracked');
      expect(stored.workingCondition, WorkingCondition.repair);
    });
  });

  group('sync', () {
    test('marks an accepted capture synced', () async {
      captures.rows.add(pending());

      final VerificationController controller = build();

      await controller.sync();

      expect(captures.rows.single.status, CaptureStatus.synced);
      expect(controller.statusMessage, contains('1 synced'));
    });

    test('treats "already been verified" as done rather than as something to retry', () async {
      captures.rows.add(pending());
      api.recordFailure = const ConflictException(
        'That asset has already been verified in this cycle.',
      );

      final VerificationController controller = build();

      await controller.sync();

      // UQ_PV (CycleId, AssetId) did its job — another device got there first.
      // A queue that retries a permanent 409 never empties.
      expect(captures.rows.single.status, CaptureStatus.alreadyVerified);
      expect(controller.pendingCount, 0);
    });

    test('treats any other conflict as a refusal a human must look at', () async {
      captures.rows.add(pending());
      api.recordFailure = const ConflictException('That cycle is closed.');

      final VerificationController controller = build();

      await controller.sync();

      // The other 409. Retrying will not reopen the cycle, and silently
      // swallowing it would lose the fact that the auditor stood there.
      expect(captures.rows.single.status, CaptureStatus.rejected);
      expect(controller.statusMessage, contains('1 rejected'));
    });

    test('treats an unrecognised conflict wording as a refusal, not as success', () async {
      captures.rows.add(pending());
      api.recordFailure = const ConflictException('Duplicate entry.');

      final VerificationController controller = build();

      await controller.sync();

      // Matching on message text is not something to be proud of, but the
      // direction of the guess matters: a wording change costs a capture
      // flagged for a human rather than one silently dropped.
      expect(captures.rows.single.status, CaptureStatus.rejected);
    });

    test('leaves a capture pending when there is still no connection', () async {
      captures.rows.add(pending());
      api.recordFailure = const NetworkUnavailableException();

      final VerificationController controller = build();

      await controller.sync();

      expect(captures.rows.single.status, CaptureStatus.pending);
      expect(controller.statusMessage, contains('Still offline'));
    });

    test('stops at the first capture that cannot reach the server', () async {
      captures.rows.addAll(<PendingCapture>[
        pending(id: 'a', assetId: 1),
        pending(id: 'b', assetId: 2),
        pending(id: 'c', assetId: 3),
      ]);

      api.recordFailure = const NetworkUnavailableException();

      final VerificationController controller = build();

      await controller.sync();

      // If one post failed on connectivity the next twenty will too, and
      // hammering them turns a dead spot into a flat battery.
      expect(api.attempts, 1);
    });

    test('leaves a capture pending when the session expired while it waited', () async {
      captures.rows.add(pending());
      api.recordFailure = const UnauthorizedException('Sign in again to continue.');

      final VerificationController controller = build();

      await controller.sync();

      // Not rejected: the capture is fine, the token is not. It goes out on the
      // next pass once the auditor signs in again.
      expect(captures.rows.single.status, CaptureStatus.pending);
      expect(controller.pendingCount, 1);
    });

    test('rejects a capture the server refused outright', () async {
      captures.rows.add(pending());
      api.recordFailure = const BadRequestException('Condition is required.');

      final VerificationController controller = build();

      await controller.sync();

      expect(captures.rows.single.status, CaptureStatus.rejected);
      expect(captures.rows.single.lastMessage, 'Condition is required.');
    });

    test('counts every attempt, so a capture stuck in a loop is visible', () async {
      captures.rows.add(pending());
      api.recordFailure = const NetworkUnavailableException();

      final VerificationController controller = build();

      await controller.sync();
      await controller.sync();

      expect(captures.rows.single.attemptCount, 2);
    });

    test('says nothing to sync when the queue is empty', () async {
      final VerificationController controller = build();

      await controller.sync();

      expect(controller.statusMessage, 'Nothing to sync.');
    });

    test('does not start a second pass while one is running', () async {
      captures.rows.add(pending());

      final Completer<void> blocked = Completer<void>();

      api.beforeRecord = () => blocked.future;

      final VerificationController controller = build();

      final Future<void> first = controller.sync();

      await pumpEventQueue();

      await controller.sync();

      blocked.complete();
      await first;

      // Two passes over one queue would post the same capture twice, and the
      // second would come back as a conflict against the first.
      expect(api.attempts, 1);
    });

    test('clears the syncing flag even when a pass throws', () async {
      captures.rows.add(pending());
      api.recordFailure = StateError('something unexpected');

      final VerificationController controller = build();

      await expectLater(controller.sync(), throwsStateError);

      // Left true, the button stays disabled forever and the queue can never be
      // drained again without restarting the app.
      expect(controller.isSyncing, isFalse);
    });

    test('summarises a mixed pass', () async {
      captures.rows.addAll(<PendingCapture>[
        pending(id: 'a', assetId: 1),
        pending(id: 'b', assetId: 2),
      ]);

      api.failureFor = <int, Object>{
        2: const ConflictException('It has already been verified in this cycle.'),
      };

      final VerificationController controller = build();

      await controller.sync();

      expect(controller.statusMessage, '1 synced, 1 already verified');
    });
  });

  group('reconnect', () {
    test('drains the queue the moment connectivity returns', () async {
      captures.rows.add(pending());
      connectivity.online = false;

      final VerificationController controller = build();

      await controller.start();
      await pumpEventQueue();

      expect(api.recorded, isEmpty);

      connectivity.online = true;
      connectivity.announceRestored();

      await pumpEventQueue();

      // The reason the queue empties without anybody pressing anything. An
      // auditor who walks out of a basement should not have to remember to
      // sync — the one who forgets is the one whose phone is wiped before
      // anybody notices.
      expect(api.recorded, hasLength(1));
    });

    test('stops listening once disposed', () async {
      final VerificationController controller = build();

      await controller.start();

      controller.dispose();

      captures.rows.add(pending());
      connectivity.announceRestored();

      await pumpEventQueue();

      // Notifying a disposed ChangeNotifier throws, and it would throw from a
      // stream callback with nothing to catch it.
      expect(api.recorded, isEmpty);
    });
  });

  group('clearCompleted', () {
    test('deletes the photos of captures the server has confirmed', () async {
      captures.rows.addAll(<PendingCapture>[
        pending(id: 'a', assetId: 1, status: CaptureStatus.synced, photoPath: '/photos/a.jpg'),
        pending(
          id: 'b',
          assetId: 2,
          status: CaptureStatus.alreadyVerified,
          photoPath: '/photos/b.jpg',
        ),
      ]);

      final VerificationController controller = build();

      await controller.refresh();
      await controller.clearCompleted();

      // The rows go, so the files have to go with them, or a phone fills up
      // with photos of assets nobody can find a record of.
      expect(photos.discarded, containsAll(<String>['/photos/a.jpg', '/photos/b.jpg']));
    });

    test('keeps a rejected capture and its photo', () async {
      captures.rows.add(
        pending(status: CaptureStatus.rejected, photoPath: '/photos/c.jpg'),
      );

      final VerificationController controller = build();

      await controller.refresh();
      await controller.clearCompleted();

      // A rejected capture is still the only record that the auditor stood in
      // front of that asset, and the photo is the evidence.
      expect(photos.discarded, isEmpty);
      expect(captures.rows, hasLength(1));
    });

    test('keeps a capture that has not been sent yet', () async {
      captures.rows.add(pending(photoPath: '/photos/d.jpg'));

      final VerificationController controller = build();

      await controller.refresh();
      await controller.clearCompleted();

      expect(photos.discarded, isEmpty);
      expect(captures.rows, hasLength(1));
    });
  });
}

/// A [VerificationApi] whose every call is scripted.
class _FakeApi implements VerificationApi {
  _FakeApi({required this.cycle, required this.assets});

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
class _FakeCaptureDao implements PendingCaptureDao {
  final List<PendingCapture> rows = <PendingCapture>[];

  @override
  Future<PendingCapture> insert(PendingCapture capture) async {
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
class _FakeRosterDao implements CycleAssetDao {
  _FakeRosterDao(this.rows);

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

class _FakeSettings implements SettingStore {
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

class _FakeConnectivity extends ChangeNotifier implements ConnectivityService {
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

class _FakePhotos implements PhotoService {
  final List<String> discarded = <String>[];

  @override
  Future<String?> capture() async => null;

  @override
  Future<void> discard(String? path) async {
    if (path != null) {
      discarded.add(path);
    }
  }
}
