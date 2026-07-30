import 'working_condition.dart';

/// Where a queued capture has got to.
enum CaptureStatus {
  /// Waiting for connectivity. The only status the sync loop picks up.
  pending('pending'),

  /// The server accepted it.
  synced('synced'),

  /// The server already holds a verification for this asset in this cycle.
  ///
  /// A terminal, successful outcome — not a failure to retry. `UQ_PV` did its
  /// job; another device, or this one before a reinstall, got there first.
  alreadyVerified('alreadyVerified'),

  /// The server rejected it for a reason retrying will not fix.
  ///
  /// Kept on the device rather than dropped: a rejected capture is still the
  /// only record that the auditor stood in front of that asset.
  rejected('rejected');

  const CaptureStatus(this.wireValue);

  /// Value stored in the `Status` column.
  final String wireValue;

  /// Parses a stored value; unknown input is treated as still pending.
  static CaptureStatus parse(String? value) => CaptureStatus.values.firstWhere(
    (CaptureStatus s) => s.wireValue == value,
    orElse: () => CaptureStatus.pending,
  );
}

/// One physical verification captured on the device.
///
/// Coordinates are held as **strings**, not doubles. `GpsLatitude` and
/// `GpsLongitude` are `DECIMAL(9,6)`, and a double round-tripped through SQLite
/// and JSON is not guaranteed to render the same six decimal places it was
/// captured with. The reading is evidence, so the digits the auditor saw are the
/// digits that get stored and the digits that get sent.
class PendingCapture {
  /// Creates a capture.
  const PendingCapture({
    required this.clientCaptureId,
    required this.cycleId,
    required this.assetId,
    required this.assetNumber,
    required this.assetName,
    required this.scannedQrValue,
    required this.workingCondition,
    required this.serialVerified,
    required this.capturedOnUtc,
    this.id,
    this.expectedQrValue,
    this.gpsLatitude,
    this.gpsLongitude,
    this.photoPath,
    this.remarks,
    this.status = CaptureStatus.pending,
    this.attemptCount = 0,
    this.lastMessage,
  });

  /// Reads a row from the `PendingCapture` table.
  factory PendingCapture.fromRow(Map<String, Object?> row) => PendingCapture(
    id: row['Id'] as int?,
    clientCaptureId: row['ClientCaptureId'] as String? ?? '',
    cycleId: row['CycleId'] as int? ?? 0,
    assetId: row['AssetId'] as int? ?? 0,
    assetNumber: row['AssetNumber'] as String? ?? '',
    assetName: row['AssetName'] as String? ?? '',
    scannedQrValue: row['ScannedQrValue'] as String? ?? '',
    expectedQrValue: row['ExpectedQrValue'] as String?,
    gpsLatitude: row['GpsLatitude'] as String?,
    gpsLongitude: row['GpsLongitude'] as String?,
    photoPath: row['PhotoPath'] as String?,
    workingCondition: WorkingCondition.parse(row['WorkingCondition'] as String?),
    serialVerified: (row['SerialVerified'] as int? ?? 0) == 1,
    remarks: row['Remarks'] as String?,
    capturedOnUtc:
        DateTime.tryParse(row['CapturedOnUtc'] as String? ?? '')?.toUtc() ??
        DateTime.fromMillisecondsSinceEpoch(0, isUtc: true),
    status: CaptureStatus.parse(row['Status'] as String?),
    attemptCount: row['AttemptCount'] as int? ?? 0,
    lastMessage: row['LastMessage'] as String?,
  );

  /// SQLite rowid, null until inserted.
  final int? id;

  /// Client-generated UUID, sent with the capture as an idempotency key.
  ///
  /// Covers the case the unique index cannot: a post that reached the server and
  /// committed, whose response was lost on the way back. Without it the retry is
  /// indistinguishable from a genuine duplicate.
  final String clientCaptureId;

  /// `PhysicalVerifications.CycleId`.
  final int cycleId;

  /// `PhysicalVerifications.AssetId`.
  final int assetId;

  /// Asset number, denormalised so the queue reads sensibly offline.
  final String assetNumber;

  /// Asset name, denormalised for the same reason.
  final String assetName;

  /// `ScannedQRValue` — the raw string the scanner read, stored verbatim.
  final String scannedQrValue;

  /// `Assets.QRCodeValue` at resolve time, kept so a mismatch stays visible on
  /// the device even before the capture syncs.
  final String? expectedQrValue;

  /// Latitude at six decimal places, as text.
  final String? gpsLatitude;

  /// Longitude at six decimal places, as text.
  final String? gpsLongitude;

  /// Absolute path to the captured photo on this device.
  final String? photoPath;

  /// Good / Repair / Scrap / Missing.
  final WorkingCondition workingCondition;

  /// `SerialVerified` — the auditor confirmed the physical plate.
  final bool serialVerified;

  /// Free-text note.
  final String? remarks;

  /// When the capture was taken, UTC.
  final DateTime capturedOnUtc;

  /// Queue state.
  final CaptureStatus status;

  /// How many sync attempts this capture has survived.
  final int attemptCount;

  /// Last message from the server or the transport.
  final String? lastMessage;

  /// True when the scan did not match the asset's registered QR value.
  bool get hasQrMismatch {
    final String expected = expectedQrValue?.trim() ?? '';
    return expected.isNotEmpty && expected != scannedQrValue.trim();
  }

  /// True when a GPS fix was obtained.
  bool get hasLocation => gpsLatitude != null && gpsLongitude != null;

  /// Writes a row for the `PendingCapture` table.
  Map<String, Object?> toRow() => <String, Object?>{
    if (id != null) 'Id': id,
    'ClientCaptureId': clientCaptureId,
    'CycleId': cycleId,
    'AssetId': assetId,
    'AssetNumber': assetNumber,
    'AssetName': assetName,
    'ScannedQrValue': scannedQrValue,
    'ExpectedQrValue': expectedQrValue,
    'GpsLatitude': gpsLatitude,
    'GpsLongitude': gpsLongitude,
    'PhotoPath': photoPath,
    'WorkingCondition': workingCondition.wireValue,
    'SerialVerified': serialVerified ? 1 : 0,
    'Remarks': remarks,
    'CapturedOnUtc': capturedOnUtc.toIso8601String(),
    'Status': status.wireValue,
    'AttemptCount': attemptCount,
    'LastMessage': lastMessage,
  };

  /// The `RecordVerificationRequest` body for `POST /api/verification`.
  ///
  /// Two details are dictated by how the server deserializes, not by taste:
  ///
  /// `condition` goes as its **ordinal**. `WorkingCondition` is a plain C# enum
  /// and the API configures no string-enum converter, so under
  /// `JsonSerializerDefaults.Web` a string is rejected outright while the number
  /// always binds. [WorkingCondition.wireValue] stays the human-readable form
  /// used on screen and in the local database.
  ///
  /// Coordinates go as **strings**, still at their captured six decimal places.
  /// The web defaults include `AllowReadingFromString`, so a quoted decimal binds
  /// to `decimal?` exactly — and sending text means the value is never routed
  /// through a JavaScript double on the way out, which is the one step that
  /// could quietly change the sixth decimal place of a reading kept as evidence.
  Map<String, dynamic> toJson() => <String, dynamic>{
    'assetId': assetId,
    'cycleId': cycleId,
    'condition': workingCondition.ordinal,
    'scannedQrValue': scannedQrValue,
    'gpsLatitude': gpsLatitude,
    'gpsLongitude': gpsLongitude,
    'photoPath': photoPath,
    'serialVerified': serialVerified,
    'remarks': (remarks == null || remarks!.trim().isEmpty)
        ? null
        : remarks!.trim(),
  };

  /// Returns a copy with the queue fields replaced.
  PendingCapture copyWith({
    int? id,
    CaptureStatus? status,
    int? attemptCount,
    String? lastMessage,
  }) => PendingCapture(
    id: id ?? this.id,
    clientCaptureId: clientCaptureId,
    cycleId: cycleId,
    assetId: assetId,
    assetNumber: assetNumber,
    assetName: assetName,
    scannedQrValue: scannedQrValue,
    expectedQrValue: expectedQrValue,
    gpsLatitude: gpsLatitude,
    gpsLongitude: gpsLongitude,
    photoPath: photoPath,
    workingCondition: workingCondition,
    serialVerified: serialVerified,
    remarks: remarks,
    capturedOnUtc: capturedOnUtc,
    status: status ?? this.status,
    attemptCount: attemptCount ?? this.attemptCount,
    lastMessage: lastMessage ?? this.lastMessage,
  );
}
