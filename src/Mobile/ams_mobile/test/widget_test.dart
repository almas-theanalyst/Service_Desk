import 'package:ams_mobile/core/auth/session.dart';
import 'package:ams_mobile/features/verification/domain/pending_capture.dart';
import 'package:ams_mobile/features/verification/domain/verification_asset.dart';
import 'package:ams_mobile/features/verification/domain/working_condition.dart';
import 'package:flutter_test/flutter_test.dart';

/// The rules worth testing here are the ones that fail silently: a tag mismatch
/// that goes unnoticed, a condition that binds to the wrong enum member on the
/// server, and a coordinate that loses a decimal place on the way to a
/// `DECIMAL(9,6)` column.
void main() {
  group('VerificationAsset.matchesScan', () {
    // The common case: a tag has been issued and it is a GUID, nothing like the
    // asset number. Matching on the number would flag this asset as mismatched
    // on every correct scan.
    const VerificationAsset tagged = VerificationAsset(
      assetId: 7,
      assetNumber: 'AMS-000123',
      assetName: 'ThinkPad T14',
      qrCodeValue: '8f14e45f-ceea-467a-9575-27b0f1a1c3d2',
    );

    // No tag issued yet, so the asset number is the best available expectation —
    // the same fallback the server applies.
    const VerificationAsset untagged = VerificationAsset(
      assetId: 8,
      assetNumber: 'AMS-000124',
      assetName: 'Dock',
    );

    test('matches the registered QR value, not the asset number', () {
      expect(tagged.matchesScan('8f14e45f-ceea-467a-9575-27b0f1a1c3d2'), isTrue);
      expect(tagged.matchesScan('AMS-000123'), isFalse);
    });

    test('expects the QR value when one has been issued', () {
      expect(tagged.expectedScanValue, '8f14e45f-ceea-467a-9575-27b0f1a1c3d2');
    });

    test('falls back to the asset number when no tag has been issued', () {
      expect(untagged.expectedScanValue, 'AMS-000124');
      expect(untagged.matchesScan('AMS-000124'), isTrue);
    });

    test('treats a blank QR value as no tag at all', () {
      const VerificationAsset blank = VerificationAsset(
        assetId: 9,
        assetNumber: 'AMS-000125',
        assetName: 'Monitor',
        qrCodeValue: '   ',
      );

      expect(blank.expectedScanValue, 'AMS-000125');
    });

    test('ignores surrounding whitespace from the scanner', () {
      expect(untagged.matchesScan('  AMS-000124 '), isTrue);
    });

    test('ignores case, which label printers and scanners disagree about', () {
      expect(tagged.matchesScan('8F14E45F-CEEA-467A-9575-27B0F1A1C3D2'), isTrue);
    });

    test('does not match a different tag', () {
      expect(tagged.matchesScan('AMS-999999'), isFalse);
    });
  });

  group('WorkingCondition', () {
    test('wire values match CK_PV_Condition exactly', () {
      expect(
        WorkingCondition.values.map((WorkingCondition c) => c.wireValue),
        <String>['Good', 'Repair', 'Scrap', 'Missing'],
      );
    });

    test('names match the API enum, which binds by name via the converter', () {
      // The API registers a JsonStringEnumConverter, so the wire form is the
      // member name — and the same spelling is what CK_PV_Condition allows in
      // the column. This assertion caught the change from ordinals to names and
      // is what would catch a rename in either direction.
      expect(WorkingCondition.good.wireValue, 'Good');
      expect(WorkingCondition.repair.wireValue, 'Repair');
      expect(WorkingCondition.scrap.wireValue, 'Scrap');
      expect(WorkingCondition.missing.wireValue, 'Missing');
    });

    test('parses stored values case-insensitively', () {
      expect(WorkingCondition.parse('missing'), WorkingCondition.missing);
    });

    test('falls back to Good for unknown input', () {
      expect(WorkingCondition.parse('Rusty'), WorkingCondition.good);
    });

    test('demands a remark for the conditions that raise exceptions', () {
      expect(WorkingCondition.missing.requiresRemark, isTrue);
      expect(WorkingCondition.scrap.requiresRemark, isTrue);
      expect(WorkingCondition.good.requiresRemark, isFalse);
    });
  });

  group('PendingCapture', () {
    PendingCapture build({String? latitude, String? longitude}) =>
        PendingCapture(
          clientCaptureId: 'c1',
          cycleId: 3,
          assetId: 7,
          assetNumber: 'AMS-000123',
          assetName: 'ThinkPad T14',
          scannedQrValue: '8f14e45f-ceea-467a-9575-27b0f1a1c3d2',
          expectedQrValue: '8f14e45f-ceea-467a-9575-27b0f1a1c3d2',
          gpsLatitude: latitude,
          gpsLongitude: longitude,
          workingCondition: WorkingCondition.repair,
          serialVerified: true,
          capturedOnUtc: DateTime.utc(2026, 7, 30, 9, 15),
        );

    test('sends the condition as the name the API binds to', () {
      expect(build().toJson()['condition'], 'Repair');
    });

    test('sends coordinates at their captured precision, untouched', () {
      final Map<String, dynamic> body = build(
        latitude: '13.082680',
        longitude: '80.270721',
      ).toJson();

      expect(body['gpsLatitude'], '13.082680');
      expect(body['gpsLongitude'], '80.270721');
    });

    test('sends null coordinates when no fix was obtained', () {
      final Map<String, dynamic> body = build().toJson();

      expect(body['gpsLatitude'], isNull);
      expect(body['gpsLongitude'], isNull);
    });

    test('sends the raw scan so the server can flag a mismatch', () {
      expect(
        build().toJson()['scannedQrValue'],
        '8f14e45f-ceea-467a-9575-27b0f1a1c3d2',
      );
    });

    test('round-trips through the SQLite row shape', () {
      final PendingCapture original = build(
        latitude: '13.082680',
        longitude: '80.270721',
      );
      final PendingCapture restored = PendingCapture.fromRow(original.toRow());

      expect(restored.gpsLatitude, '13.082680');
      expect(restored.workingCondition, WorkingCondition.repair);
      expect(restored.serialVerified, isTrue);
      expect(restored.capturedOnUtc, original.capturedOnUtc);
      expect(restored.status, CaptureStatus.pending);
    });

    test('flags a capture recorded against a tag that was not its own', () {
      final PendingCapture mismatched = PendingCapture(
        clientCaptureId: 'c2',
        cycleId: 3,
        assetId: 7,
        assetNumber: 'AMS-000123',
        assetName: 'ThinkPad T14',
        scannedQrValue: 'a11ce55f-0000-4000-8000-000000000000',
        expectedQrValue: '8f14e45f-ceea-467a-9575-27b0f1a1c3d2',
        workingCondition: WorkingCondition.good,
        serialVerified: false,
        capturedOnUtc: DateTime.utc(2026, 7, 30),
      );

      expect(mismatched.hasQrMismatch, isTrue);
    });

    test('does not flag a GUID tag that matches the registered QR value', () {
      // The regression the server-side fix was about: expectedQrValue is the
      // registered QR value, not the asset number, so a correct GUID scan is
      // clean rather than a mismatch on every single asset.
      expect(build().hasQrMismatch, isFalse);
    });
  });

  group('VerificationAsset serialization', () {
    test('round-trips the QR value through the cached roster row', () {
      const VerificationAsset asset = VerificationAsset(
        assetId: 7,
        assetNumber: 'AMS-000123',
        assetName: 'ThinkPad T14',
        qrCodeValue: '8f14e45f-ceea-467a-9575-27b0f1a1c3d2',
        locationName: 'Chennai',
      );

      final VerificationAsset restored = VerificationAsset.fromRow(
        asset.toRow(3),
      );

      expect(restored.qrCodeValue, '8f14e45f-ceea-467a-9575-27b0f1a1c3d2');
      expect(restored.expectedScanValue, asset.expectedScanValue);
    });

    test('reads the QR value from the VerificationRow response', () {
      final VerificationAsset asset = VerificationAsset.fromJson(
        <String, dynamic>{
          'assetId': 7,
          'assetNumber': 'AMS-000123',
          'assetName': 'ThinkPad T14',
          'qrCodeValue': '8f14e45f-ceea-467a-9575-27b0f1a1c3d2',
          'isVerified': false,
        },
      );

      expect(asset.matchesScan('8f14e45f-ceea-467a-9575-27b0f1a1c3d2'), isTrue);
    });

    test('tolerates a response with no QR value and falls back safely', () {
      final VerificationAsset asset = VerificationAsset.fromJson(
        <String, dynamic>{
          'assetId': 8,
          'assetNumber': 'AMS-000124',
          'assetName': 'Dock',
        },
      );

      expect(asset.qrCodeValue, isNull);
      expect(asset.matchesScan('AMS-000124'), isTrue);
    });
  });

  group('Session', () {
    test('reads the SignInResponse shape', () {
      final Session session = Session.fromJson(<String, dynamic>{
        'token': 'jwt',
        'expiresOnUtc': '2099-01-01T00:00:00Z',
        'displayName': 'Arun Prakash',
        'roles': <String>['Technician'],
        'capabilities': <String>['verification.record'],
        'branchIds': <int>[2, 5],
        'hasAllBranches': false,
        'mustChangePassword': false,
      });

      expect(session.can(Capabilities.verificationRecord), isTrue);
      expect(session.can(Capabilities.verificationView), isFalse);
      expect(session.branchIds, <int>[2, 5]);
      expect(session.isExpired, isFalse);
    });

    test('treats a token past its expiry as expired', () {
      final Session session = Session.fromJson(<String, dynamic>{
        'token': 'jwt',
        'expiresOnUtc': '2020-01-01T00:00:00Z',
      });

      expect(session.isExpired, isTrue);
    });

    test('survives a response missing optional collections', () {
      final Session session = Session.fromJson(<String, dynamic>{
        'token': 'jwt',
      });

      expect(session.roles, isEmpty);
      expect(session.capabilities, isEmpty);
      expect(session.hasAllBranches, isFalse);
    });
  });
}
