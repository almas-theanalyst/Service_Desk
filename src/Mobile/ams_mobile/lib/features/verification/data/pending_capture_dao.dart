import 'package:sqflite/sqflite.dart';

import '../../../core/storage/local_database.dart';
import '../domain/pending_capture.dart';

/// Reads and writes the on-device capture queue.
class PendingCaptureDao {
  /// Creates the DAO over [database].
  PendingCaptureDao(this._database);

  final LocalDatabase _database;

  /// Inserts a capture and returns it with its assigned rowid.
  ///
  /// Throws [DuplicateCaptureException] when this device already holds a capture
  /// for the same asset in the same cycle — the local mirror of `UQ_PV`.
  Future<PendingCapture> insert(PendingCapture capture) async {
    final Database db = await _database.open();

    final int id;

    try {
      id = await db.insert(
        LocalDatabase.pendingCaptureTable,
        capture.toRow()..remove('Id'),
      );
    } on DatabaseException catch (error) {
      if (error.isUniqueConstraintError()) {
        throw DuplicateCaptureException(capture.assetNumber);
      }
      rethrow;
    }

    return capture.copyWith(id: id);
  }

  /// Every capture, newest first — what the queue screen shows.
  Future<List<PendingCapture>> listAll() async {
    final Database db = await _database.open();

    final List<Map<String, Object?>> rows = await db.query(
      LocalDatabase.pendingCaptureTable,
      orderBy: 'Id DESC',
    );

    return rows.map(PendingCapture.fromRow).toList();
  }

  /// Captures still waiting to reach the server, oldest first.
  ///
  /// Oldest first so the queue drains in the order the auditor walked the site;
  /// if connectivity dies again mid-drain, what got through is a prefix of the
  /// route rather than a scatter.
  Future<List<PendingCapture>> listPending() async {
    final Database db = await _database.open();

    final List<Map<String, Object?>> rows = await db.query(
      LocalDatabase.pendingCaptureTable,
      where: 'Status = ?',
      whereArgs: <Object?>[CaptureStatus.pending.wireValue],
      orderBy: 'Id ASC',
    );

    return rows.map(PendingCapture.fromRow).toList();
  }

  /// How many captures are still waiting — drives the badge.
  Future<int> countPending() async {
    final Database db = await _database.open();

    final List<Map<String, Object?>> rows = await db.rawQuery(
      'SELECT COUNT(*) AS Total FROM ${LocalDatabase.pendingCaptureTable} '
      'WHERE Status = ?',
      <Object?>[CaptureStatus.pending.wireValue],
    );

    return (rows.first['Total'] as int?) ?? 0;
  }

  /// Finds an existing capture for [assetId] in [cycleId], if this device holds one.
  ///
  /// Called before the capture form opens, so a second scan of an asset already
  /// done shows the earlier capture instead of collecting it twice.
  Future<PendingCapture?> findForAsset(int cycleId, int assetId) async {
    final Database db = await _database.open();

    final List<Map<String, Object?>> rows = await db.query(
      LocalDatabase.pendingCaptureTable,
      where: 'CycleId = ? AND AssetId = ?',
      whereArgs: <Object?>[cycleId, assetId],
      limit: 1,
    );

    return rows.isEmpty ? null : PendingCapture.fromRow(rows.first);
  }

  /// Records the outcome of a sync attempt.
  Future<void> updateOutcome(PendingCapture capture) async {
    final Database db = await _database.open();

    await db.update(
      LocalDatabase.pendingCaptureTable,
      <String, Object?>{
        'Status': capture.status.wireValue,
        'AttemptCount': capture.attemptCount,
        'LastMessage': capture.lastMessage,
        'PhotoPath': capture.photoPath,
      },
      where: 'Id = ?',
      whereArgs: <Object?>[capture.id],
    );
  }

  /// Removes captures that have reached a terminal, successful state.
  ///
  /// Only `synced` and `alreadyVerified` are cleared. A rejected capture stays:
  /// it is the only record that somebody walked to that asset, and deleting it
  /// makes the failure invisible to the person who has to resolve it.
  Future<int> clearCompleted() async {
    final Database db = await _database.open();

    return db.delete(
      LocalDatabase.pendingCaptureTable,
      where: 'Status IN (?, ?)',
      whereArgs: <Object?>[
        CaptureStatus.synced.wireValue,
        CaptureStatus.alreadyVerified.wireValue,
      ],
    );
  }
}

/// Raised when this device already holds a capture for the asset in this cycle.
class DuplicateCaptureException implements Exception {
  /// Creates the exception for [assetNumber].
  const DuplicateCaptureException(this.assetNumber);

  /// The asset already captured.
  final String assetNumber;

  @override
  String toString() => '$assetNumber is already captured in this cycle.';
}
