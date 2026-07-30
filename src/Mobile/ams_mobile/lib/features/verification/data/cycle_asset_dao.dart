import 'package:sqflite/sqflite.dart';

import '../../../core/storage/local_database.dart';
import '../domain/verification_asset.dart';

/// Stores and queries the cached roster of assets in the active cycle.
class CycleAssetDao {
  /// Creates the DAO over [database].
  CycleAssetDao(this._database);

  final LocalDatabase _database;

  /// Replaces the roster for [cycleId] in one transaction.
  ///
  /// Replace rather than merge: the server's list *is* the caller's branch scope
  /// for this cycle, and an asset that has left it must leave the device too. A
  /// roster that only ever grows would keep offering assets the auditor is no
  /// longer allowed to see, and the refusal would only surface at sync.
  Future<void> replace(int cycleId, List<VerificationAsset> assets) async {
    final Database db = await _database.open();

    await db.transaction((Transaction txn) async {
      await txn.delete(
        LocalDatabase.cycleAssetTable,
        where: 'CycleId = ?',
        whereArgs: <Object?>[cycleId],
      );

      final Batch batch = txn.batch();

      for (final VerificationAsset asset in assets) {
        batch.insert(
          LocalDatabase.cycleAssetTable,
          asset.toRow(cycleId),
          conflictAlgorithm: ConflictAlgorithm.replace,
        );
      }

      await batch.commit(noResult: true);
    });
  }

  /// The whole roster for [cycleId], ordered by asset number.
  Future<List<VerificationAsset>> list(int cycleId) async {
    final Database db = await _database.open();

    final List<Map<String, Object?>> rows = await db.query(
      LocalDatabase.cycleAssetTable,
      where: 'CycleId = ?',
      whereArgs: <Object?>[cycleId],
      orderBy: 'AssetNumber ASC',
    );

    return rows.map(VerificationAsset.fromRow).toList();
  }

  /// Finds the asset whose number equals [scanned], case-insensitively.
  ///
  /// Case-insensitive because label printers and scanners disagree about case
  /// often enough that a case-sensitive miss would send auditors to the manual
  /// picker for tags that are, in fact, correct.
  Future<VerificationAsset?> findByNumber(int cycleId, String scanned) async {
    final Database db = await _database.open();

    final List<Map<String, Object?>> rows = await db.query(
      LocalDatabase.cycleAssetTable,
      where: 'CycleId = ? AND AssetNumber = ? COLLATE NOCASE',
      whereArgs: <Object?>[cycleId, scanned.trim()],
      limit: 1,
    );

    return rows.isEmpty ? null : VerificationAsset.fromRow(rows.first);
  }
}
