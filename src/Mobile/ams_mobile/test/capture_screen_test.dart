import 'package:ams_mobile/core/device/location_service.dart';
import 'package:ams_mobile/core/device/photo_service.dart';
import 'package:ams_mobile/features/verification/application/verification_controller.dart';
import 'package:ams_mobile/features/verification/domain/verification_asset.dart';
import 'package:ams_mobile/features/verification/domain/verification_cycle.dart';
import 'package:ams_mobile/features/verification/domain/working_condition.dart';
import 'package:ams_mobile/features/verification/presentation/capture_screen.dart';
import 'package:ams_mobile/shared/widgets/error_notice.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'support/fakes.dart';

/// The one screen that writes.
///
/// Everything an auditor records happens here, and the shape of the form is a
/// series of decisions about what may block a capture. Only the condition is
/// mandatory: GPS and the photo are attempted and allowed to fail — indoors, in
/// a lift, with location switched off at the OS level — because blocking on them
/// would mean the asset standing in front of the auditor goes unrecorded on
/// account of a satellite.
///
/// The exception is a remark on a condition that raises an exception. "Missing"
/// with no explanation is a row somebody has to chase the auditor about weeks
/// later, when they no longer remember.
void main() {
  const VerificationCycle cycle = VerificationCycle(
    cycleId: 4,
    cycleName: 'Annual PV FY26',
    verifiedCount: 12,
    totalCount: 40,
  );

  const VerificationAsset asset = VerificationAsset(
    assetId: 7,
    assetNumber: 'AMS-000123',
    assetName: 'ThinkPad T14',
    qrCodeValue: 'TAG-A',
  );

  late FakeApi api;
  late FakeCaptureDao captures;
  late FakeRosterDao roster;
  late FakeSettings settings;
  late FakeConnectivity connectivity;
  late FakePhotos photos;
  late _FakeLocation location;

  setUp(() {
    api = FakeApi(cycle: cycle, assets: <VerificationAsset>[asset]);
    captures = FakeCaptureDao();
    roster = FakeRosterDao(<VerificationAsset>[asset]);
    settings = FakeSettings();
    connectivity = FakeConnectivity();
    photos = FakePhotos();
    location = _FakeLocation();
  });

  Future<VerificationController> pumpCapture(
    WidgetTester tester, {
    VerificationAsset target = asset,
    String scanned = 'TAG-A',
  }) async {
    // A tall surface. The form is a ListView and Flutter builds only what fits,
    // so on a default 800x600 test window the save button, the condition chips
    // and the GPS tile are all simply absent from the tree — which reads as a
    // missing widget rather than as one below the fold.
    tester.view.physicalSize = const Size(1200, 3200);
    tester.view.devicePixelRatio = 1;

    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    final VerificationController controller = VerificationController(
      api: api,
      captures: captures,
      roster: roster,
      settings: settings,
      connectivity: connectivity,
      photos: photos,
    );

    await controller.refresh();

    await tester.pumpWidget(
      MultiProvider(
        providers: [
          ChangeNotifierProvider<VerificationController>.value(value: controller),
          Provider<PhotoService>.value(value: photos),
          Provider<LocationService>.value(value: location),
        ],
        // Pushed onto a host route rather than used as `home`, because saving
        // pops and a pop of the only route does nothing — which would hide
        // whether the screen leaves at all.
        child: MaterialApp(
          home: Builder(
            builder: (BuildContext context) => Scaffold(
              body: Center(
                child: ElevatedButton(
                  onPressed: () => Navigator.of(context).push(
                    MaterialPageRoute<bool>(
                      builder: (_) =>
                          CaptureScreen(asset: target, scannedValue: scanned),
                    ),
                  ),
                  child: const Text('open'),
                ),
              ),
            ),
          ),
        ),
      ),
    );

    await tester.pumpAndSettle();

    await tester.tap(find.text('open'));
    await tester.pumpAndSettle();

    return controller;
  }

  group('what it shows', () {
    testWidgets('names the asset and what was actually scanned', (
      WidgetTester tester,
    ) async {
      await pumpCapture(tester);

      expect(find.text('ThinkPad T14'), findsOneWidget);
      expect(find.text('AMS-000123'), findsWidgets);
      expect(find.text('TAG-A'), findsOneWidget);
    });

    testWidgets('warns when the tag does not match the register', (
      WidgetTester tester,
    ) async {
      await pumpCapture(tester, scanned: 'TAG-B');

      // Shown rather than blocked: a mismatch is a finding — a duplicated
      // sticker, a label moved between machines — and refusing the capture
      // would throw away the observation along with the problem.
      expect(find.text('Tag does not match the register'), findsOneWidget);
      expect(find.textContaining('record the verification'), findsOneWidget);
    });

    testWidgets('does not warn when the tag matches', (WidgetTester tester) async {
      await pumpCapture(tester);

      expect(find.text('Tag does not match the register'), findsNothing);
    });

    testWidgets('says when the server already holds a verification', (
      WidgetTester tester,
    ) async {
      const VerificationAsset done = VerificationAsset(
        assetId: 7,
        assetNumber: 'AMS-000123',
        assetName: 'ThinkPad T14',
        qrCodeValue: 'TAG-A',
        isVerified: true,
      );

      await pumpCapture(tester, target: done);

      // Warned, not blocked. The auditor is standing in front of the asset and
      // their observation is worth queueing even if the sync reports it as
      // already verified.
      expect(find.textContaining('already holds a verification'), findsOneWidget);
    });
  });

  group('evidence', () {
    testWidgets('takes a fix on entry rather than waiting for save', (
      WidgetTester tester,
    ) async {
      await pumpCapture(tester);

      // A fix takes seconds and the auditor spends those seconds reading the
      // asset anyway. Asking for it at save would add that wait to every one.
      expect(location.calls, 1);
      expect(find.textContaining('12.971599'), findsOneWidget);
    });

    testWidgets('saves without a fix when location is switched off', (
      WidgetTester tester,
    ) async {
      location.failure = const LocationException(
        LocationFailure.serviceDisabled,
        'Location is switched off. Turn it on to record where this asset was verified.',
      );

      await pumpCapture(tester);

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      // The capture is the point; the coordinates are evidence that improves it.
      // Refusing without them loses the verification entirely.
      expect(captures.rows, hasLength(1));
      expect(captures.rows.single.gpsLatitude, isNull);
    });

    testWidgets('offers a retry when the fix failed', (WidgetTester tester) async {
      location.failure = const LocationException(
        LocationFailure.timedOut,
        'No GPS fix yet. Move towards a window or try again.',
      );

      await pumpCapture(tester);

      expect(find.textContaining('Move towards a window'), findsOneWidget);

      location.failure = null;

      await tester.tap(find.byIcon(Icons.refresh));
      await tester.pumpAndSettle();

      // Walking three metres towards a window is often all it takes, and an
      // auditor who cannot retry either leaves the evidence off or leaves the
      // screen and loses the form.
      expect(location.calls, 2);
      expect(find.textContaining('12.971599'), findsOneWidget);
    });

    testWidgets('carries the coordinates through at full precision', (
      WidgetTester tester,
    ) async {
      await pumpCapture(tester);

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      // Six places, as text, all the way to the row. Anything that re-rounds
      // them moves the reading by up to a hundred metres.
      expect(captures.rows.single.gpsLatitude, '12.971599');
      expect(captures.rows.single.gpsLongitude, '77.594566');
    });

    testWidgets('records the photo the camera returned', (WidgetTester tester) async {
      photos.nextPath = '/photos/a.jpg';

      await pumpCapture(tester);

      await tester.tap(find.byIcon(Icons.photo_camera));
      await tester.pumpAndSettle();

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      expect(captures.rows.single.photoPath, '/photos/a.jpg');
    });

    testWidgets('saves without a photo, which is the common case', (
      WidgetTester tester,
    ) async {
      await pumpCapture(tester);

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      expect(captures.rows.single.photoPath, isNull);
    });
  });

  group('condition', () {
    testWidgets('defaults to Good, which most assets are', (
      WidgetTester tester,
    ) async {
      await pumpCapture(tester);

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      // Forty taps saved per campaign. The auditor changes it for the exceptions.
      expect(captures.rows.single.workingCondition, WorkingCondition.good);
    });

    testWidgets('records the condition the auditor chose', (WidgetTester tester) async {
      await pumpCapture(tester);

      await tester.tap(find.text('For scrap'));
      await tester.pumpAndSettle();

      await tester.enterText(find.byType(TextField), 'Screen shattered');
      await tester.pumpAndSettle();

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      expect(captures.rows.single.workingCondition, WorkingCondition.scrap);
      expect(captures.rows.single.remarks, 'Screen shattered');
    });

    testWidgets('refuses an exception condition with no explanation', (
      WidgetTester tester,
    ) async {
      await pumpCapture(tester);

      await tester.tap(find.text('Missing'));
      await tester.pumpAndSettle();

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      // "Missing" with no words is a row somebody has to chase the auditor
      // about weeks later, when they no longer remember.
      expect(captures.rows, isEmpty);
      expect(find.textContaining('Add a remark'), findsOneWidget);
    });

    testWidgets('names the condition it is asking about', (WidgetTester tester) async {
      await pumpCapture(tester);

      await tester.tap(find.text('Missing'));
      await tester.pumpAndSettle();

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      expect(find.textContaining('missing'), findsWidgets);
    });

    testWidgets('accepts an exception condition once explained', (
      WidgetTester tester,
    ) async {
      await pumpCapture(tester);

      await tester.tap(find.text('Missing'));
      await tester.pumpAndSettle();

      await tester.enterText(find.byType(TextField), 'Not at the desk; asked the team.');
      await tester.pumpAndSettle();

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      expect(captures.rows, hasLength(1));
      expect(captures.rows.single.workingCondition, WorkingCondition.missing);
    });

    testWidgets('needs no remark for Good', (WidgetTester tester) async {
      await pumpCapture(tester);

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      // Requiring words on the ordinary case would get "ok" typed forty times
      // and teach everybody the field means nothing.
      expect(captures.rows, hasLength(1));
    });
  });

  group('serial check', () {
    testWidgets('is off until the auditor says otherwise', (
      WidgetTester tester,
    ) async {
      await pumpCapture(tester);

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      // It asserts somebody read a plate. Defaulting it on would put that claim
      // on every row without anybody making it.
      expect(captures.rows.single.serialVerified, isFalse);
    });

    testWidgets('records the check once made', (WidgetTester tester) async {
      await pumpCapture(tester);

      await tester.tap(find.byType(SwitchListTile));
      await tester.pumpAndSettle();

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      expect(captures.rows.single.serialVerified, isTrue);
    });
  });

  group('saving', () {
    testWidgets('sends the raw scan, not the registered tag', (
      WidgetTester tester,
    ) async {
      await pumpCapture(tester, scanned: 'TAG-B');

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      // The server reaches its own conclusion about the mismatch from this
      // value. Sending the expected one instead would erase the finding.
      expect(captures.rows.single.scannedQrValue, 'TAG-B');
      expect(captures.rows.single.expectedQrValue, 'TAG-A');
    });

    testWidgets('tells the auditor the work is on the device when offline', (
      WidgetTester tester,
    ) async {
      connectivity.online = false;

      await pumpCapture(tester);

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      // The sentence that stops somebody re-scanning "to be safe", and every one
      // of those becomes a conflict a human reconciles.
      expect(find.textContaining('saved on this device'), findsOneWidget);
    });

    testWidgets('confirms plainly when it went straight to the server', (
      WidgetTester tester,
    ) async {
      await pumpCapture(tester);

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      expect(find.textContaining('verified.'), findsOneWidget);
    });

    testWidgets('stays on the form and says why when the device refuses', (
      WidgetTester tester,
    ) async {
      captures.insertFailure = const DuplicateCapture('AMS-000123');

      await pumpCapture(tester);

      await tester.tap(find.text('Save verification'));
      await tester.pumpAndSettle();

      // Closing the form would discard the condition, the remark and the photo
      // the auditor just collected.
      expect(find.text('Save verification'), findsOneWidget);
      expect(find.byType(ErrorNotice), findsOneWidget);
    });
  });
}

/// A [LocationService] whose fix — or failure — the test decides.
class _FakeLocation implements LocationService {
  int calls = 0;
  LocationException? failure;

  @override
  Future<GpsFix> current() async {
    calls++;

    if (failure case final LocationException error) {
      throw error;
    }

    return const GpsFix(
      latitude: '12.971599',
      longitude: '77.594566',
      accuracyMetres: 8,
    );
  }
}

/// Stands in for the duplicate the capture table refuses.
class DuplicateCapture implements Exception {
  const DuplicateCapture(this.assetNumber);

  final String assetNumber;

  @override
  String toString() => '$assetNumber is already captured in this cycle.';
}
