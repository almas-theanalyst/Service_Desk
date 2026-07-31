import 'package:ams_mobile/core/storage/local_database.dart';
import 'package:ams_mobile/core/storage/setting_store.dart';
import 'package:ams_mobile/features/verification/data/cycle_asset_dao.dart';
import 'package:ams_mobile/features/verification/data/pending_capture_dao.dart';
import 'package:ams_mobile/features/verification/domain/pending_capture.dart';
import 'package:ams_mobile/features/verification/domain/verification_asset.dart';
import 'package:ams_mobile/features/verification/domain/working_condition.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:sqflite_common_ffi/sqflite_ffi.dart';

/// The on-device tables, against a real SQLite engine.
///
/// Not fakes. Everything worth testing here is what SQLite itself enforces or
/// orders: the unique index that stops one asset being queued twice, the
/// collation that decides whether a lower-case scan matches an upper-case tag,
/// the ordering the drain relies on, and the transaction that swaps a roster
/// without leaving a half-empty one behind. A hand-written stand-in would agree
/// with whatever the test expected and prove none of it.
///
/// `sqflite_common_ffi` supplies the engine so these run in the Dart VM. The
/// schema, the indexes and the SQL are the app's own.
void main() {
  sqfliteFfiInit();
  databaseFactory = databaseFactoryFfi;

  late LocalDatabase database;
  late PendingCaptureDao captures;
  late CycleAssetDao roster;
  late SettingStore settings;

  PendingCapture capture({
    required int assetId,
    String id = 'c-1',
    String number = 'AMS-000123',
    String? qr,
    CaptureStatus status = CaptureStatus.pending,
    String? photoPath,
  }) => PendingCapture(
    clientCaptureId: id,
    cycleId: 4,
    assetId: assetId,
    assetNumber: number,
    assetName: 'ThinkPad T14',
    scannedQrValue: qr ?? number,
    expectedQrValue: qr,
    gpsLatitude: '12.971599',
    gpsLongitude: '77.594566',
    photoPath: photoPath,
    workingCondition: WorkingCondition.good,
    serialVerified: true,
    remarks: 'Fine',
    capturedOnUtc: DateTime.utc(2026, 7, 30, 9),
    status: status,
  );

  setUp(() async {
    // A fresh file per test: these assert on a unique index and on row order,
    // and both would read differently against whatever the last test left.
    await databaseFactory.deleteDatabase(inMemoryDatabasePath);

    database = LocalDatabase();

    // The app opens by name under the platform's database directory; in the VM
    // that resolves to a real file, so it is removed first.
    await deleteDatabase('ams_verification.db');

    captures = PendingCaptureDao(database);
    roster = CycleAssetDao(database);
    settings = SettingStore(database);
  });

  tearDown(() async {
    await database.close();
    await deleteDatabase('ams_verification.db');
  });

  group('PendingCaptureDao', () {
    test('assigns a rowid so the outcome can be written back later', () async {
      final PendingCapture stored = await captures.insert(capture(assetId: 7));

      // Without it, updateOutcome has nothing to match on and every sync result
      // would be written to no rows at all — silently.
      expect(stored.id, isNotNull);
    });

    test('round-trips every field through the table', () async {
      await captures.insert(capture(assetId: 7, qr: 'TAG-A'));

      final PendingCapture read = (await captures.listAll()).single;

      expect(read.assetNumber, 'AMS-000123');
      expect(read.scannedQrValue, 'TAG-A');
      expect(read.expectedQrValue, 'TAG-A');
      expect(read.workingCondition, WorkingCondition.good);
      expect(read.serialVerified, isTrue);
      expect(read.remarks, 'Fine');

      // Six decimal places, stored as text. A float column would round these,
      // and the whole point of the GPS capture is that it is evidence.
      expect(read.gpsLatitude, '12.971599');
      expect(read.gpsLongitude, '77.594566');
      expect(read.capturedOnUtc, DateTime.utc(2026, 7, 30, 9));
    });

    test('refuses a second capture of the same asset in the same cycle', () async {
      await captures.insert(capture(assetId: 7, id: 'c-1'));

      // The local mirror of UQ_PV. Without it the auditor walks to the asset
      // twice and the second capture is a guaranteed 409 at sync time.
      await expectLater(
        captures.insert(capture(assetId: 7, id: 'c-2')),
        throwsA(isA<DuplicateCaptureException>()),
      );
    });

    test('names the asset in the duplicate it refuses', () async {
      await captures.insert(capture(assetId: 7, number: 'AMS-000999'));

      try {
        await captures.insert(capture(assetId: 7, id: 'c-2', number: 'AMS-000999'));
        fail('expected a duplicate');
      } on DuplicateCaptureException catch (error) {
        // "Already captured" without saying which asset is a message an auditor
        // holding four devices cannot act on.
        expect(error.toString(), contains('AMS-000999'));
      }
    });

    test('allows the same asset in a different cycle', () async {
      await captures.insert(capture(assetId: 7));

      final PendingCapture nextCycle = PendingCapture(
        clientCaptureId: 'c-2',
        cycleId: 5,
        assetId: 7,
        assetNumber: 'AMS-000123',
        assetName: 'ThinkPad T14',
        scannedQrValue: 'AMS-000123',
        workingCondition: WorkingCondition.good,
        serialVerified: true,
        capturedOnUtc: DateTime.utc(2026, 7, 30, 9),
      );

      // The constraint is per cycle. Every asset is verified again next
      // campaign, and a device-wide block would make the app useless in it.
      await captures.insert(nextCycle);

      expect(await captures.listAll(), hasLength(2));
    });

    test('lists newest first, which is what the queue screen shows', () async {
      await captures.insert(capture(assetId: 1, id: 'a'));
      await captures.insert(capture(assetId: 2, id: 'b'));

      // The auditor's last scan is the one they are still thinking about.
      expect((await captures.listAll()).first.assetId, 2);
    });

    test('drains oldest first, in the order the site was walked', () async {
      await captures.insert(capture(assetId: 1, id: 'a'));
      await captures.insert(capture(assetId: 2, id: 'b'));
      await captures.insert(capture(assetId: 3, id: 'c'));

      // If connectivity dies mid-drain, what got through is a prefix of the
      // route rather than a scatter across the building.
      expect(
        (await captures.listPending()).map((PendingCapture c) => c.assetId),
        <int>[1, 2, 3],
      );
    });

    test('counts only what is still waiting', () async {
      await captures.insert(capture(assetId: 1, id: 'a'));
      await captures.insert(capture(assetId: 2, id: 'b', status: CaptureStatus.synced));
      await captures.insert(
        capture(assetId: 3, id: 'c', status: CaptureStatus.alreadyVerified),
      );
      await captures.insert(capture(assetId: 4, id: 'd', status: CaptureStatus.rejected));

      // This drives the badge. Counting a rejected capture would leave a number
      // on screen that no amount of syncing can clear.
      expect(await captures.countPending(), 1);
      expect(await captures.listPending(), hasLength(1));
    });

    test('finds an existing capture before the form collects it twice', () async {
      await captures.insert(capture(assetId: 7));

      expect(await captures.findForAsset(4, 7), isNotNull);
      expect(await captures.findForAsset(4, 8), isNull);
      expect(await captures.findForAsset(5, 7), isNull);
    });

    test('writes back the outcome of a sync attempt', () async {
      final PendingCapture stored = await captures.insert(capture(assetId: 7));

      await captures.updateOutcome(
        stored.copyWith(
          status: CaptureStatus.rejected,
          attemptCount: 3,
          lastMessage: 'That cycle is closed.',
        ),
      );

      final PendingCapture read = (await captures.listAll()).single;

      expect(read.status, CaptureStatus.rejected);
      expect(read.attemptCount, 3);
      expect(read.lastMessage, 'That cycle is closed.');
    });

    test('clears the confirmed and keeps everything else', () async {
      await captures.insert(capture(assetId: 1, id: 'a', status: CaptureStatus.synced));
      await captures.insert(
        capture(assetId: 2, id: 'b', status: CaptureStatus.alreadyVerified),
      );
      await captures.insert(capture(assetId: 3, id: 'c', status: CaptureStatus.rejected));
      await captures.insert(capture(assetId: 4, id: 'd'));

      expect(await captures.clearCompleted(), 2);

      final List<CaptureStatus> left =
          (await captures.listAll()).map((PendingCapture c) => c.status).toList();

      // A rejected capture is the only record that somebody walked to that
      // asset, and deleting it makes the failure invisible to whoever has to
      // resolve it.
      expect(left, containsAll(<CaptureStatus>[
        CaptureStatus.rejected,
        CaptureStatus.pending,
      ]));
      expect(left, hasLength(2));
    });
  });

  group('CycleAssetDao', () {
    VerificationAsset asset(int id, String number, {String? qr}) =>
        VerificationAsset(
          assetId: id,
          assetNumber: number,
          assetName: 'ThinkPad T14',
          qrCodeValue: qr,
        );

    test('matches a scan on the registered tag first', () async {
      await roster.replace(4, <VerificationAsset>[
        asset(7, 'AMS-000123', qr: '8f14e45f-ceea-467a-9575-27b0f1a1c3d2'),
      ]);

      final VerificationAsset? found =
          await roster.findByScan(4, '8f14e45f-ceea-467a-9575-27b0f1a1c3d2');

      // The tag is usually a GUID, nothing like the asset number. Matching on
      // the number alone would send the auditor to the manual picker for every
      // correctly-labelled asset.
      expect(found?.assetId, 7);
    });

    test('falls back to the asset number for an untagged asset', () async {
      await roster.replace(4, <VerificationAsset>[asset(7, 'AMS-000123')]);

      expect((await roster.findByScan(4, 'AMS-000123'))?.assetId, 7);
    });

    test('prefers the asset whose tag was scanned over one whose number collides', () async {
      await roster.replace(4, <VerificationAsset>[
        asset(7, 'SHARED-VALUE'),
        asset(8, 'AMS-000456', qr: 'SHARED-VALUE'),
      ]);

      final VerificationAsset? found = await roster.findByScan(4, 'SHARED-VALUE');

      // The two columns can disagree. Tag wins, because a tag is what was
      // physically scanned off the asset in front of the auditor.
      expect(found?.assetId, 8);
    });

    test('matches regardless of case', () async {
      await roster.replace(4, <VerificationAsset>[asset(7, 'AMS-000123')]);

      // Label printers and scanners disagree about case often enough that a
      // case-sensitive miss would reject correct tags.
      expect((await roster.findByScan(4, 'ams-000123'))?.assetId, 7);
    });

    test('ignores whitespace a scanner appends', () async {
      await roster.replace(4, <VerificationAsset>[asset(7, 'AMS-000123')]);

      expect((await roster.findByScan(4, '  AMS-000123 '))?.assetId, 7);
    });

    test('does not match an asset from another cycle', () async {
      await roster.replace(4, <VerificationAsset>[asset(7, 'AMS-000123')]);

      expect(await roster.findByScan(5, 'AMS-000123'), isNull);
    });

    test('answers null for a scan that matches nothing', () async {
      await roster.replace(4, <VerificationAsset>[asset(7, 'AMS-000123')]);

      expect(await roster.findByScan(4, 'SOMETHING-ELSE'), isNull);
    });

    test('replaces rather than merges, so an asset out of scope leaves the device', () async {
      await roster.replace(4, <VerificationAsset>[
        asset(7, 'AMS-000123'),
        asset(8, 'AMS-000456'),
      ]);

      await roster.replace(4, <VerificationAsset>[asset(7, 'AMS-000123')]);

      // A roster that only grows would keep offering assets the auditor is no
      // longer allowed to see, and the refusal would only surface at sync.
      expect(await roster.list(4), hasLength(1));
      expect(await roster.findByScan(4, 'AMS-000456'), isNull);
    });

    test('leaves another cycle alone when one is replaced', () async {
      await roster.replace(4, <VerificationAsset>[asset(7, 'AMS-000123')]);
      await roster.replace(5, <VerificationAsset>[asset(9, 'AMS-000789')]);

      expect(await roster.list(4), hasLength(1));
      expect(await roster.list(5), hasLength(1));
    });

    test('orders by asset number, which is how a roster is read on paper', () async {
      await roster.replace(4, <VerificationAsset>[
        asset(3, 'AMS-000300'),
        asset(1, 'AMS-000100'),
        asset(2, 'AMS-000200'),
      ]);

      expect(
        (await roster.list(4)).map((VerificationAsset a) => a.assetNumber),
        <String>['AMS-000100', 'AMS-000200', 'AMS-000300'],
      );
    });

    test('an empty roster clears the cycle instead of failing', () async {
      await roster.replace(4, <VerificationAsset>[asset(7, 'AMS-000123')]);
      await roster.replace(4, <VerificationAsset>[]);

      expect(await roster.list(4), isEmpty);
    });
  });

  group('SettingStore', () {
    test('round-trips the cached cycle', () async {
      await settings.writeJson('verification.activeCycle', <String, dynamic>{
        'cycleId': 4,
        'cycleName': 'Annual PV FY26',
      });

      final Map<String, dynamic>? read =
          await settings.readJson('verification.activeCycle');

      expect(read?['cycleId'], 4);
      expect(read?['cycleName'], 'Annual PV FY26');
    });

    test('answers null for a name never written', () async {
      expect(await settings.readJson('nothing.here'), isNull);
    });

    test('replaces rather than accumulating rows for one name', () async {
      await settings.writeJson('k', <String, dynamic>{'v': 1});
      await settings.writeJson('k', <String, dynamic>{'v': 2});

      // The primary key does the work. A second row would make which cycle the
      // device believes it is on depend on row order.
      expect((await settings.readJson('k'))?['v'], 2);
    });

    test('answers null rather than throwing on a corrupted value', () async {
      final Database db = await database.open();

      await db.insert(LocalDatabase.settingTable, <String, Object?>{
        'Name': 'verification.activeCycle',
        'Value': 'not json',
      });

      // A half-written row from a process killed mid-write must not stop the
      // app starting — it just means there is no cached cycle.
      expect(await settings.readJson('verification.activeCycle'), isNull);
    });
  });

  group('LocalDatabase', () {
    test('hands back the same connection rather than opening one per call', () async {
      final Database first = await database.open();
      final Database second = await database.open();

      expect(identical(first, second), isTrue);
    });

    test('reopens after being closed', () async {
      await database.open();
      await database.close();

      // The app closes it on sign-out. Failing to reopen would leave the next
      // auditor on the same device with a dead queue.
      expect((await database.open()).isOpen, isTrue);
    });
  });
}
