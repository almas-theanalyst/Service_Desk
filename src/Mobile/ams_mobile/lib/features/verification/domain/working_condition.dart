import 'package:flutter/material.dart';

import '../../../shared/theme/app_theme.dart';

/// The four conditions `CK_PV_Condition` allows on `PhysicalVerifications`.
///
/// An enum rather than free text because the check constraint is the real rule
/// and a fifth value invented on the phone fails at sync, hours later, when the
/// asset is no longer in front of anyone.
enum WorkingCondition {
  /// Present and working.
  good('Good', 'Good', Icons.check_circle_outline, AppColors.good),

  /// Present but needs repair.
  repair('Repair', 'Needs repair', Icons.build_outlined, AppColors.repair),

  /// Present, beyond economic repair.
  scrap('Scrap', 'For scrap', Icons.delete_outline, AppColors.scrap),

  /// Not found at the expected location.
  missing('Missing', 'Missing', Icons.help_outline, AppColors.missing);

  const WorkingCondition(this.wireValue, this.label, this.icon, this.color);

  /// The exact string the server stores, and the value that crosses the wire.
  ///
  /// The API registers a `JsonStringEnumConverter`, so `WorkingCondition` binds
  /// by **name**. That is also what the column holds — the enum is persisted
  /// through `HasConversion<string>()` and constrained by `CK_PV_Condition` — so
  /// one spelling now serves the wire, the database and the screen.
  ///
  /// Names rather than ordinals matter here beyond tidiness. Inserting a member
  /// into the server's enum shifts every ordinal after it and nothing fails: the
  /// app keeps sending the same number, the server keeps accepting it, and it
  /// quietly means a different condition. A name either matches or is rejected.
  final String wireValue;

  /// What the auditor reads on the button.
  final String label;

  /// Glyph on the button.
  final IconData icon;

  /// Chip and button colour. Data, not brand.
  final Color color;

  /// True when choosing this condition should also prompt for a remark.
  ///
  /// "Missing" and "Scrap" both end up on an exception report that somebody has
  /// to act on, and a row that says only "Missing" tells them nothing they can
  /// use — where it was last seen, who was asked, what the store said.
  bool get requiresRemark =>
      this == WorkingCondition.missing || this == WorkingCondition.scrap;

  /// Parses a stored or server value; defaults to [good] for unknown input.
  static WorkingCondition parse(String? value) => WorkingCondition.values
      .firstWhere(
        (WorkingCondition c) =>
            c.wireValue.toLowerCase() == (value ?? '').toLowerCase(),
        orElse: () => WorkingCondition.good,
      );
}
