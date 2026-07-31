import 'dart:convert';

import 'package:ams_mobile/core/api/api_client.dart';
import 'package:ams_mobile/core/api/api_exception.dart';
import 'package:ams_mobile/core/auth/auth_service.dart';
import 'package:ams_mobile/core/auth/session.dart';
import 'package:ams_mobile/features/verification/application/verification_controller.dart';
import 'package:ams_mobile/features/verification/domain/pending_capture.dart';
import 'package:ams_mobile/features/verification/domain/verification_asset.dart';
import 'package:ams_mobile/features/verification/domain/verification_cycle.dart';
import 'package:ams_mobile/features/verification/domain/working_condition.dart';
import 'package:ams_mobile/features/verification/presentation/queue_screen.dart';
import 'package:ams_mobile/features/verification/presentation/verification_home_screen.dart';
import 'package:ams_mobile/shared/widgets/empty_state.dart';
import 'package:ams_mobile/shared/widgets/error_notice.dart';
import 'package:ams_mobile/shared/widgets/offline_banner.dart';
import 'package:ams_mobile/shared/widgets/status_chip.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:provider/provider.dart';

import 'support/fakes.dart';

/// What the auditor actually sees.
///
/// Driven by a real [VerificationController] over the same fakes the controller
/// tests use, so these exercise the wiring between the screen and the state
/// rather than a screen against a second stand-in that would only agree with
/// itself.
///
/// The questions are the ones an auditor's morning turns on: does the offline
/// banner say the work is safe, does a rejected capture look different from a
/// duplicate, and is the scan button hidden when there is nothing it could
/// record against.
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

  setUp(() {
    api = FakeApi(cycle: cycle, assets: <VerificationAsset>[asset]);
    captures = FakeCaptureDao();
    roster = FakeRosterDao(<VerificationAsset>[asset]);
    settings = FakeSettings();
    connectivity = FakeConnectivity();
    photos = FakePhotos();
  });

  PendingCapture capture({
    String id = 'c-1',
    int assetId = 7,
    CaptureStatus status = CaptureStatus.pending,
    WorkingCondition condition = WorkingCondition.good,
    bool serialVerified = false,
    String? latitude,
    String? longitude,
    String? photoPath,
    String? scanned,
    String? expected,
    String? lastMessage,
  }) => PendingCapture(
    clientCaptureId: id,
    cycleId: 4,
    assetId: assetId,
    assetNumber: 'AMS-000123',
    assetName: 'ThinkPad T14',
    scannedQrValue: scanned ?? 'TAG-A',
    expectedQrValue: expected ?? 'TAG-A',
    gpsLatitude: latitude,
    gpsLongitude: longitude,
    photoPath: photoPath,
    workingCondition: condition,
    serialVerified: serialVerified,
    capturedOnUtc: DateTime.utc(2026, 7, 30, 9),
    status: status,
    lastMessage: lastMessage,
  );

  VerificationController controller() => VerificationController(
    api: api,
    captures: captures,
    roster: roster,
    settings: settings,
    connectivity: connectivity,
    photos: photos,
  );

  AuthService authWith(List<String> capabilities) {
    final AuthService service = AuthService(tokens: FakeTokenStore());

    service.client = ApiClient(
      tokenProvider: () => service.token,
      httpClient: MockClient(
        (http.Request _) async => http.Response(
          jsonEncode(<String, dynamic>{
            'token': 'a-token',
            'expiresOnUtc':
                DateTime.now().toUtc().add(const Duration(hours: 8)).toIso8601String(),
            'displayName': 'Suresh Kumar',
            'roles': <String>['Auditor'],
            'capabilities': capabilities,
            'branchIds': <int>[1],
            'hasAllBranches': false,
            'mustChangePassword': false,
          }),
          200,
          headers: <String, String>{'content-type': 'application/json'},
        ),
      ),
    );

    return service;
  }

  Future<VerificationController> pumpScreen(
    WidgetTester tester,
    Widget screen, {
    List<String> capabilities = const <String>[Capabilities.verificationRecord],
  }) async {
    final AuthService auth = authWith(capabilities);

    await auth.signIn('suresh', 'pw');

    final VerificationController state = controller();

    // The home screen loads itself from initState; a screen pushed onto it
    // inherits a controller that has already run. Loading here puts both in the
    // state the app would have them in.
    await state.refresh();

    await tester.pumpWidget(
      MultiProvider(
        providers: [
          ChangeNotifierProvider<AuthService>.value(value: auth),
          ChangeNotifierProvider<VerificationController>.value(value: state),
        ],
        child: MaterialApp(home: screen),
      ),
    );

    await tester.pumpAndSettle();

    return state;
  }

  group('VerificationHomeScreen', () {
    testWidgets('shows the cycle and how far through it the branch is', (
      WidgetTester tester,
    ) async {
      await pumpScreen(tester, const VerificationHomeScreen());

      expect(find.text('Annual PV FY26'), findsOneWidget);
      expect(find.text('12 / 40'), findsOneWidget);
    });

    testWidgets('says how many assets are available offline', (WidgetTester tester) async {
      await pumpScreen(tester, const VerificationHomeScreen());

      // The number that tells an auditor whether they can walk away from signal.
      // Without it they find out by scanning something and getting nothing.
      expect(find.textContaining('1 asset(s) available offline'), findsOneWidget);
    });

    testWidgets('offers Scan when there is a cycle to record against', (
      WidgetTester tester,
    ) async {
      await pumpScreen(tester, const VerificationHomeScreen());

      expect(find.text('Scan asset'), findsOneWidget);
    });

    testWidgets('hides Scan when no cycle is open', (WidgetTester tester) async {
      api.cycleFailure = const NotFoundException();

      await pumpScreen(tester, const VerificationHomeScreen());

      // A scan with no cycle has nowhere to go. Offering the button and failing
      // afterwards wastes a walk to the asset.
      expect(find.text('Scan asset'), findsNothing);
      expect(find.text('No active cycle'), findsOneWidget);
    });

    testWidgets('hides Scan from an account without verification.record', (
      WidgetTester tester,
    ) async {
      await pumpScreen(
        tester,
        const VerificationHomeScreen(),
        capabilities: <String>[Capabilities.verificationView],
      );

      // The same capability the server checks. Letting them capture forty
      // assets and rejecting every one at sync is the worst possible order to
      // find out in.
      expect(find.text('Scan asset'), findsNothing);
      expect(find.text('Recording is not enabled for you'), findsOneWidget);
    });

    testWidgets('names the capability an administrator has to grant', (
      WidgetTester tester,
    ) async {
      await pumpScreen(
        tester,
        const VerificationHomeScreen(),
        capabilities: <String>[],
      );

      // "Not enabled" without naming it leaves the auditor and the administrator
      // guessing at each other.
      expect(find.textContaining('verification.record'), findsOneWidget);
    });

    testWidgets('shows the offline banner only while offline', (WidgetTester tester) async {
      await pumpScreen(tester, const VerificationHomeScreen());

      expect(find.byType(OfflineBanner), findsNothing);

      connectivity.online = false;

      await pumpScreen(tester, const VerificationHomeScreen());

      expect(find.byType(OfflineBanner), findsOneWidget);
    });

    testWidgets('the queue card reports what is waiting', (WidgetTester tester) async {
      captures.rows.add(capture());
      connectivity.online = false;

      await pumpScreen(tester, const VerificationHomeScreen());

      expect(find.text('1 waiting to sync'), findsOneWidget);
      expect(find.text('1 capture(s) on this device'), findsOneWidget);
    });

    testWidgets('the queue card says so when nothing is waiting', (
      WidgetTester tester,
    ) async {
      await pumpScreen(tester, const VerificationHomeScreen());

      // Distinct from "1 waiting": an auditor about to leave site needs to know
      // which of the two they are looking at.
      expect(find.text('Everything is synced'), findsOneWidget);
    });
  });

  group('QueueScreen', () {
    // Offline throughout. Inspecting the queue is something an auditor does
    // because they are offline, and a pending capture would otherwise be sent
    // by the sync a refresh kicks off before the screen ever rendered.
    setUp(() => connectivity.online = false);

    testWidgets('says what to do when nothing has been captured', (
      WidgetTester tester,
    ) async {
      await pumpScreen(tester, const QueueScreen());

      // An empty screen with no instruction reads as a broken app to somebody
      // standing in a warehouse.
      expect(find.byType(EmptyState), findsOneWidget);
      expect(find.textContaining('Scan an asset tag'), findsOneWidget);
    });

    testWidgets('labels each status distinctly', (WidgetTester tester) async {
      captures.rows.addAll(<PendingCapture>[
        capture(id: 'a', assetId: 1),
        capture(id: 'b', assetId: 2, status: CaptureStatus.synced),
        capture(id: 'c', assetId: 3, status: CaptureStatus.alreadyVerified),
        capture(id: 'd', assetId: 4, status: CaptureStatus.rejected),
      ]);

      await pumpScreen(tester, const QueueScreen());

      // "Already verified" is not a failure — UQ_PV did its job and somebody got
      // there first — and showing it as one sends the auditor back to an asset
      // that is already done.
      expect(find.text('Waiting'), findsOneWidget);
      expect(find.text('Synced'), findsOneWidget);
      expect(find.text('Already verified'), findsOneWidget);
      expect(find.text('Rejected'), findsOneWidget);
    });

    testWidgets('flags a capture recorded against the wrong tag', (
      WidgetTester tester,
    ) async {
      captures.rows.add(capture(scanned: 'TAG-B', expected: 'TAG-A'));

      await pumpScreen(tester, const QueueScreen());

      // The finding the whole scan-verbatim design exists to preserve: the tag
      // on the asset is not the tag the register expects.
      expect(find.text('Tag mismatch'), findsOneWidget);
    });

    testWidgets('does not flag a capture whose tag matched', (WidgetTester tester) async {
      captures.rows.add(capture());

      await pumpScreen(tester, const QueueScreen());

      expect(find.text('Tag mismatch'), findsNothing);
    });

    testWidgets('shows the evidence each capture carries', (WidgetTester tester) async {
      captures.rows.add(
        capture(
          serialVerified: true,
          latitude: '12.971599',
          longitude: '77.594566',
          photoPath: '/photos/a.jpg',
        ),
      );

      await pumpScreen(tester, const QueueScreen());

      expect(find.text('Serial checked'), findsOneWidget);
      expect(find.text('GPS'), findsOneWidget);
      expect(find.text('Photo'), findsOneWidget);

      // At full precision. A rounded reading on screen would not match the one
      // in the audit, and the auditor is the person who has to explain it.
      expect(find.text('12.971599, 77.594566'), findsOneWidget);
    });

    testWidgets('shows no evidence chips for a capture that carries none', (
      WidgetTester tester,
    ) async {
      captures.rows.add(capture());

      await pumpScreen(tester, const QueueScreen());

      // A GPS chip on a capture with no fix would be a claim the record does
      // not support.
      expect(find.text('GPS'), findsNothing);
      expect(find.text('Photo'), findsNothing);
      expect(find.text('Serial checked'), findsNothing);
    });

    testWidgets('shows the server reason on a rejected capture', (
      WidgetTester tester,
    ) async {
      captures.rows.add(
        capture(status: CaptureStatus.rejected, lastMessage: 'That cycle is closed.'),
      );

      await pumpScreen(tester, const QueueScreen());

      // Without it the auditor knows only that something failed, which is not
      // enough to decide whether to walk back to the asset.
      expect(find.text('That cycle is closed.'), findsOneWidget);
    });

    testWidgets('offers Clear completed only when something has completed', (
      WidgetTester tester,
    ) async {
      captures.rows.add(capture());

      await pumpScreen(tester, const QueueScreen());

      expect(find.byTooltip('Clear completed'), findsNothing);

      captures.rows.add(capture(id: 'b', assetId: 2, status: CaptureStatus.synced));

      await pumpScreen(tester, const QueueScreen());

      // A clear button with nothing to clear invites a tap that appears to do
      // nothing, on the one screen an auditor is checking for reassurance.
      expect(find.byTooltip('Clear completed'), findsOneWidget);
    });

    testWidgets('clearing removes the completed and keeps the rest', (
      WidgetTester tester,
    ) async {
      captures.rows.addAll(<PendingCapture>[
        capture(id: 'a', assetId: 1, status: CaptureStatus.synced),
        capture(id: 'b', assetId: 2, status: CaptureStatus.rejected),
      ]);

      await pumpScreen(tester, const QueueScreen());

      await tester.tap(find.byTooltip('Clear completed'));
      await tester.pumpAndSettle();

      expect(find.text('Synced'), findsNothing);
      expect(find.text('Rejected'), findsOneWidget);
    });
  });

  group('shared widgets', () {
    testWidgets('the offline banner promises the work is kept', (
      WidgetTester tester,
    ) async {
      await tester.pumpWidget(
        const MaterialApp(home: Scaffold(body: OfflineBanner(pendingCount: 0))),
      );

      // The reassurance is the point. An auditor who cannot tell whether an
      // offline capture was saved re-scans assets "to be safe", and every one of
      // those becomes a conflict somebody has to reconcile.
      expect(find.textContaining('saved on this device'), findsOneWidget);
    });

    testWidgets('the offline banner counts what is waiting once there is any', (
      WidgetTester tester,
    ) async {
      await tester.pumpWidget(
        const MaterialApp(home: Scaffold(body: OfflineBanner(pendingCount: 3))),
      );

      expect(find.textContaining('3 capture(s)'), findsOneWidget);
    });

    testWidgets('an empty state names the next action', (WidgetTester tester) async {
      await tester.pumpWidget(
        const MaterialApp(
          home: Scaffold(
            body: EmptyState(
              icon: Icons.inbox_outlined,
              title: 'Nothing captured yet',
              message: 'Scan an asset tag to record your first verification.',
            ),
          ),
        ),
      );

      expect(find.text('Nothing captured yet'), findsOneWidget);
      expect(find.textContaining('Scan an asset tag'), findsOneWidget);
    });

    testWidgets('an error notice stays on screen rather than fading', (
      WidgetTester tester,
    ) async {
      await tester.pumpWidget(
        const MaterialApp(
          home: Scaffold(body: ErrorNotice('That code did not match any asset.')),
        ),
      );

      await tester.pump(const Duration(seconds: 10));

      // Inline rather than a snack bar: a toast that has already faded is
      // indistinguishable from a form that silently did nothing, and on a scan
      // screen the user is looking at the asset rather than the phone.
      expect(find.text('That code did not match any asset.'), findsOneWidget);
    });

    testWidgets('a status chip shows its label and its glyph', (
      WidgetTester tester,
    ) async {
      await tester.pumpWidget(
        const MaterialApp(
          home: Scaffold(
            body: StatusChip(
              label: 'Needs repair',
              color: Colors.orange,
              icon: Icons.build_outlined,
            ),
          ),
        ),
      );

      // Colour alone is not a label. Some auditors cannot tell two tints apart,
      // and the chip is the only place this app shows state.
      expect(find.text('Needs repair'), findsOneWidget);
      expect(find.byIcon(Icons.build_outlined), findsOneWidget);
    });

    testWidgets('a status chip without a glyph still reads', (
      WidgetTester tester,
    ) async {
      await tester.pumpWidget(
        const MaterialApp(
          home: Scaffold(body: StatusChip(label: '12 / 40', color: Colors.green)),
        ),
      );

      expect(find.text('12 / 40'), findsOneWidget);
    });
  });
}
