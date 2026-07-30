/// One asset in scope for the active cycle — the `VerificationRow` returned by
/// `GET /api/verification/assets`.
///
/// The roster is fetched whenever there is a connection and cached on the
/// device, because it is what makes a scan resolvable offline. Asking the server
/// to identify every scan would put the one unavoidable network call in the
/// middle of the flow, in the exact places — stock rooms, basements, plant rooms
/// — where verification actually happens.
class VerificationAsset {
  /// Creates a row.
  const VerificationAsset({
    required this.assetId,
    required this.assetNumber,
    required this.assetName,
    this.qrCodeValue,
    this.holderName,
    this.locationName,
    this.isVerified = false,
    this.condition,
    this.verifiedOnUtc,
  });

  /// Reads the API's `VerificationRow`.
  factory VerificationAsset.fromJson(Map<String, dynamic> json) =>
      VerificationAsset(
        assetId: (json['assetId'] as num?)?.toInt() ?? 0,
        assetNumber: json['assetNumber'] as String? ?? '',
        assetName: json['assetName'] as String? ?? '',
        qrCodeValue: json['qrCodeValue'] as String?,
        holderName: json['holderName'] as String?,
        locationName: json['locationName'] as String?,
        isVerified: json['isVerified'] as bool? ?? false,
        condition: json['condition'] as String?,
        verifiedOnUtc: DateTime.tryParse(
          json['verifiedOnUtc'] as String? ?? '',
        )?.toUtc(),
      );

  /// Reads a cached row.
  factory VerificationAsset.fromRow(Map<String, Object?> row) =>
      VerificationAsset(
        assetId: row['AssetId'] as int? ?? 0,
        assetNumber: row['AssetNumber'] as String? ?? '',
        assetName: row['AssetName'] as String? ?? '',
        qrCodeValue: row['QrCodeValue'] as String?,
        holderName: row['HolderName'] as String?,
        locationName: row['LocationName'] as String?,
        isVerified: (row['IsVerified'] as int? ?? 0) == 1,
        condition: row['Condition'] as String?,
        verifiedOnUtc: DateTime.tryParse(
          row['VerifiedOnUtc'] as String? ?? '',
        )?.toUtc(),
      );

  /// `Assets.Id`.
  final int assetId;

  /// `Assets.AssetNumber` — the one canonical number.
  final String assetNumber;

  /// `Assets.AssetName`.
  final String assetName;

  /// `Assets.QRCodeValue` — what the printed label actually encodes.
  ///
  /// A separate column from [assetNumber] and frequently a GUID, which is the
  /// whole reason it is carried. Null where no tag has been issued.
  final String? qrCodeValue;

  /// Current holder, so the auditor can ask the right person.
  final String? holderName;

  /// Current location.
  final String? locationName;

  /// True when the server already holds a verification for this cycle.
  final bool isVerified;

  /// Condition recorded on the existing verification, if any.
  final String? condition;

  /// When the existing verification was recorded.
  final DateTime? verifiedOnUtc;

  /// The value a scan of this asset's own label is expected to produce.
  ///
  /// The registered QR value, falling back to the asset number only where no tag
  /// has been issued — deliberately the same rule the server applies when it sets
  /// `HasQrMismatch`. Matching on the asset number alone would flag every
  /// correctly-labelled asset carrying a GUID tag, turning the one signal
  /// physical verification exists to produce into noise.
  String get expectedScanValue {
    final String qr = qrCodeValue?.trim() ?? '';
    return qr.isEmpty ? assetNumber : qr;
  }

  /// True when [scanned] is this asset's own tag.
  bool matchesScan(String scanned) =>
      expectedScanValue.trim().toLowerCase() == scanned.trim().toLowerCase();

  /// True when [text] appears in the number or the name — the picker's filter.
  bool matchesSearch(String text) {
    final String needle = text.trim().toLowerCase();

    return needle.isEmpty ||
        assetNumber.toLowerCase().contains(needle) ||
        assetName.toLowerCase().contains(needle);
  }

  /// Writes a row for the cached roster.
  Map<String, Object?> toRow(int cycleId) => <String, Object?>{
    'CycleId': cycleId,
    'AssetId': assetId,
    'AssetNumber': assetNumber,
    'AssetName': assetName,
    'QrCodeValue': qrCodeValue,
    'HolderName': holderName,
    'LocationName': locationName,
    'IsVerified': isVerified ? 1 : 0,
    'Condition': condition,
    'VerifiedOnUtc': verifiedOnUtc?.toIso8601String(),
  };
}
