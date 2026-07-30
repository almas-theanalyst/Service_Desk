/// The active physical-verification campaign and how far through it the
/// caller's branches are — the `CycleProgress` returned by
/// `GET /api/verification/cycle`.
///
/// Cached on the device after every successful fetch. An auditor who walks into
/// a warehouse with no signal still has to be able to start scanning, and "which
/// campaign is this?" is not a question they can answer from the floor.
class VerificationCycle {
  /// Creates a cycle.
  const VerificationCycle({
    required this.cycleId,
    required this.cycleName,
    this.verifiedCount = 0,
    this.totalCount = 0,
  });

  /// Reads the `CycleProgress` response, or the same shape from the cache.
  factory VerificationCycle.fromJson(Map<String, dynamic> json) =>
      VerificationCycle(
        cycleId: (json['cycleId'] as num?)?.toInt() ?? 0,
        cycleName: json['cycleName'] as String? ?? '',
        verifiedCount: (json['verifiedCount'] as num?)?.toInt() ?? 0,
        totalCount: (json['totalCount'] as num?)?.toInt() ?? 0,
      );

  /// `PhysicalVerificationCycles.Id`.
  final int cycleId;

  /// `CycleName`, e.g. "Annual PV FY26".
  final String cycleName;

  /// Assets already verified in the caller's branches.
  final int verifiedCount;

  /// Assets in scope for the caller's branches.
  final int totalCount;

  /// Fraction complete, 0–1. Zero rather than NaN when the cycle covers nothing.
  double get progress => totalCount == 0 ? 0 : verifiedCount / totalCount;

  /// Serializes for the on-device cache.
  Map<String, dynamic> toJson() => <String, dynamic>{
    'cycleId': cycleId,
    'cycleName': cycleName,
    'verifiedCount': verifiedCount,
    'totalCount': totalCount,
  };
}
