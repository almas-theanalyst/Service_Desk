import 'package:path/path.dart' as p;
import 'package:sqflite/sqflite.dart';

/// Opens and migrates the on-device SQLite database.
///
/// sqflite rather than a key-value store because the offline queue is a table
/// that gets queried: pending count for the badge, ordered drain for the sync
/// loop, and a lookup by asset so a second scan of the same asset finds the
/// capture already sitting in the queue.
///
/// Column names follow the server's PascalCase convention (`SKILL.md` §5) so a
/// queued row and the `PhysicalVerifications` row it becomes read the same.
class LocalDatabase {
  /// Creates the opener.
  LocalDatabase();

  /// Bump with every schema change and add an `if (oldVersion < n)` step.
  static const int _schemaVersion = 1;

  static const String _fileName = 'ams_verification.db';

  /// Table holding captures that have not reached the server yet.
  static const String pendingCaptureTable = 'PendingCapture';

  /// Cached roster of the assets in scope for the active cycle.
  ///
  /// This is what makes a scan resolvable with no signal. Without it every scan
  /// would need a round trip, in exactly the stock rooms and plant rooms where
  /// verification happens and coverage does not.
  static const String cycleAssetTable = 'CycleAsset';

  /// Key/value table for small pieces of state that must survive being offline —
  /// currently the active cycle, so an auditor can start scanning in a basement
  /// without first asking the server which campaign they are on.
  static const String settingTable = 'Setting';

  Database? _database;

  /// Returns the open database, opening it on first use.
  Future<Database> open() async {
    final Database? existing = _database;

    if (existing != null) {
      return existing;
    }

    final String path = p.join(await getDatabasesPath(), _fileName);

    final Database database = await openDatabase(
      path,
      version: _schemaVersion,
      onConfigure: (Database db) => db.execute('PRAGMA foreign_keys = ON'),
      onCreate: (Database db, int version) async {
        await db.execute('''
CREATE TABLE $pendingCaptureTable (
  Id                INTEGER PRIMARY KEY AUTOINCREMENT,
  ClientCaptureId   TEXT    NOT NULL UNIQUE,
  CycleId           INTEGER NOT NULL,
  AssetId           INTEGER NOT NULL,
  AssetNumber       TEXT    NOT NULL,
  AssetName         TEXT    NOT NULL,
  ScannedQrValue    TEXT    NOT NULL,
  ExpectedQrValue   TEXT,
  GpsLatitude       TEXT,
  GpsLongitude      TEXT,
  PhotoPath         TEXT,
  WorkingCondition  TEXT    NOT NULL,
  SerialVerified    INTEGER NOT NULL DEFAULT 0,
  Remarks           TEXT,
  CapturedOnUtc     TEXT    NOT NULL,
  Status            TEXT    NOT NULL DEFAULT 'pending',
  AttemptCount      INTEGER NOT NULL DEFAULT 0,
  LastMessage       TEXT
)
''');

        // The server holds the real rule — UQ_PV (CycleId, AssetId), one
        // verification per asset per cycle. Mirroring it here stops the same
        // asset being queued twice on one device, which would otherwise cost a
        // guaranteed 409 at sync time and an auditor's second walk to the asset.
        await db.execute(
          'CREATE UNIQUE INDEX UX_PendingCapture_OnePerAssetPerCycle '
          'ON $pendingCaptureTable (CycleId, AssetId)',
        );

        await db.execute(
          'CREATE INDEX IX_PendingCapture_Status '
          'ON $pendingCaptureTable (Status, Id)',
        );

        await db.execute('''
CREATE TABLE $cycleAssetTable (
  CycleId       INTEGER NOT NULL,
  AssetId       INTEGER NOT NULL,
  AssetNumber   TEXT    NOT NULL,
  AssetName     TEXT    NOT NULL,
  QrCodeValue   TEXT,
  HolderName    TEXT,
  LocationName  TEXT,
  IsVerified    INTEGER NOT NULL DEFAULT 0,
  Condition     TEXT,
  VerifiedOnUtc TEXT,
  PRIMARY KEY (CycleId, AssetId)
)
''');

        // A scan is matched against the registered QR value first and the asset
        // number second, so both columns need an index — the lookup runs once
        // per scan with the auditor standing there waiting for it.
        await db.execute(
          'CREATE INDEX IX_CycleAsset_QrCodeValue ON $cycleAssetTable (QrCodeValue)',
        );

        await db.execute(
          'CREATE INDEX IX_CycleAsset_Number ON $cycleAssetTable (AssetNumber)',
        );

        await db.execute('''
CREATE TABLE $settingTable (
  Name  TEXT PRIMARY KEY,
  Value TEXT NOT NULL
)
''');
      },
    );

    _database = database;
    return database;
  }

  /// Closes the database, if it was opened.
  Future<void> close() async {
    await _database?.close();
    _database = null;
  }
}
