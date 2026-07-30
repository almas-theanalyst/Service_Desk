import 'dart:convert';

import 'package:sqflite/sqflite.dart';

import 'local_database.dart';

/// Small key/value store for state that has to survive being offline.
///
/// Not for secrets — those live in the platform keystore behind `TokenStore`.
class SettingStore {
  /// Creates the store over [database].
  SettingStore(this._database);

  final LocalDatabase _database;

  /// Reads a JSON object previously written under [name], or null.
  Future<Map<String, dynamic>?> readJson(String name) async {
    final Database db = await _database.open();

    final List<Map<String, Object?>> rows = await db.query(
      LocalDatabase.settingTable,
      where: 'Name = ?',
      whereArgs: <Object?>[name],
      limit: 1,
    );

    if (rows.isEmpty) {
      return null;
    }

    try {
      return jsonDecode(rows.first['Value'] as String? ?? '')
          as Map<String, dynamic>;
    } on FormatException {
      return null;
    }
  }

  /// Writes [value] under [name], replacing anything already there.
  Future<void> writeJson(String name, Map<String, dynamic> value) async {
    final Database db = await _database.open();

    await db.insert(LocalDatabase.settingTable, <String, Object?>{
      'Name': name,
      'Value': jsonEncode(value),
    }, conflictAlgorithm: ConflictAlgorithm.replace);
  }
}
