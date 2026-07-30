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

  /// Finds the asset a scan of [scanned] belongs to, case-insensitively.
  ///
  /// The registered QR value is tried first and the asset number second, which is
  /// the rule the server applies when it decides whether to flag a mismatch.
  /// `QrCodeValue` is a separate column from `AssetNumber` and is frequently a
  /// GUID, so matching on the number alone would miss every correctly-labelled
  /// asset and send the auditor to the manual picker for tags that are fine.
  ///
  /// Ordered rather than a single `OR`, because the two columns can disagree: an
  /// asset whose *number* happens to equal another asset's *tag* must resolve to
  /// the one whose tag was actually scanned.
  ///
  /// Case-insensitive because label printers and scanners disagree about case
  /// often enough that a case-sensitive miss would reject correct tags.
  Future<VerificationAsset?> findByScan(int cycleId, String scanned) async {
    final Database db = await _database.open();
    final String needle = scanned.trim();

    Future<VerificationAsset?> matchOn(String column) async {
      final List<Map<String, Object?>> rows = await db.query(
        LocalDatabase.cycleAssetTable,
        where: 'CycleId = ? AND $column = ? COLLATE NOCASE',
        whereArgs: <Object?>[cycleId, needle],
        limit: 1,
      );

      return rows.isEmpty ? null : VerificationAsset.fromRow(rows.first);
    }

    return await matchOn('QrCodeValue') ?? await matchOn('AssetNumber');
  }
}
