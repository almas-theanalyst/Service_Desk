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
    const VerificationAsset asset = VerificationAsset(
      assetId: 7,
      assetNumber: 'AMS-000123',
      assetName: 'ThinkPad T14',
    );

    test('matches its own tag', () {
      expect(asset.matchesScan('AMS-000123'), isTrue);
    });

    test('ignores surrounding whitespace from the scanner', () {
      expect(asset.matchesScan('  AMS-000123 '), isTrue);
    });

    test('ignores case, which label printers and scanners disagree about', () {
      expect(asset.matchesScan('ams-000123'), isTrue);
    });

    test('does not match a different tag', () {
      expect(asset.matchesScan('AMS-999999'), isFalse);
    });
  });

  group('WorkingCondition', () {
    test('wire values match CK_PV_Condition exactly', () {
      expect(
        WorkingCondition.values.map((WorkingCondition c) => c.wireValue),
        <String>['Good', 'Repair', 'Scrap', 'Missing'],
      );
    });

    test('ordinals match the API enum, which binds by number not by name', () {
      // Modules/Verification/Domain: Good = 0, Repair = 1, Scrap = 2, Missing = 3.
      // Reordering this enum would silently record every asset under the wrong
      // condition, which is the point of pinning it here.
      expect(WorkingCondition.good.ordinal, 0);
      expect(WorkingCondition.repair.ordinal, 1);
      expect(WorkingCondition.scrap.ordinal, 2);
      expect(WorkingCondition.missing.ordinal, 3);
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
          scannedQrValue: 'AMS-000123',
          expectedQrValue: 'AMS-000123',
          gpsLatitude: latitude,
          gpsLongitude: longitude,
          workingCondition: WorkingCondition.repair,
          serialVerified: true,
          capturedOnUtc: DateTime.utc(2026, 7, 30, 9, 15),
        );

    test('sends the condition as the ordinal the API binds to', () {
      expect(build().toJson()['condition'], 1);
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
      expect(build().toJson()['scannedQrValue'], 'AMS-000123');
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
        scannedQrValue: 'AMS-999999',
        expectedQrValue: 'AMS-000123',
        workingCondition: WorkingCondition.good,
        serialVerified: false,
        capturedOnUtc: DateTime.utc(2026, 7, 30),
      );

      expect(mismatched.hasQrMismatch, isTrue);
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
