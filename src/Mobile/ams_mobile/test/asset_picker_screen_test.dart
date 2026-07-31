import 'package:ams_mobile/features/verification/application/verification_controller.dart';
import 'package:ams_mobile/features/verification/domain/verification_asset.dart';
import 'package:ams_mobile/features/verification/domain/verification_cycle.dart';
import 'package:ams_mobile/features/verification/presentation/asset_picker_screen.dart';
import 'package:ams_mobile/shared/widgets/empty_state.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'support/fakes.dart';

/// The escape hatch that keeps a bad label from costing a verification.
///
/// A tag can be damaged, printed for a different asset, or missing altogether.
/// The asset itself is still standing in front of the auditor and still has to
/// be recorded, so the scan that matched nothing leads here rather than to a
/// dead end. What the picker returns is the asset; what travels with it is the
/// original scan, so the server still sees the discrepancy.
void main() {
  const VerificationCycle cycle = VerificationCycle(
    cycleId: 4,
    cycleName: 'Annual PV FY26',
    verifiedCount: 12,
    totalCount: 40,
  );

  const List<VerificationAsset> roster = <VerificationAsset>[
    VerificationAsset(
      assetId: 7,
      assetNumber: 'AMS-000123',
      assetName: 'ThinkPad T14',
      qrCodeValue: 'TAG-A',
      locationName: 'Bengaluru',
      holderName: 'Suresh Kumar',
    ),
    VerificationAsset(
      assetId: 8,
      assetNumber: 'AMS-000456',
      assetName: 'Dell Latitude 5440',
      qrCodeValue: 'TAG-B',
      locationName: 'Chennai',
    ),
    VerificationAsset(
      assetId: 9,
      assetNumber: 'AMS-000789',
      assetName: 'HP LaserJet',
      isVerified: true,
    ),
  ];

  late FakeApi api;
  late FakeRosterDao rosterDao;
  late FakeConnectivity connectivity;

  setUp(() {
    api = FakeApi(cycle: cycle, assets: roster);
    rosterDao = FakeRosterDao(<VerificationAsset>[...roster]);
    connectivity = FakeConnectivity();
  });

  /// Pumps the picker on a host route and reports what it popped.
  Future<List<VerificationAsset?>> pumpPicker(
    WidgetTester tester, {
    String scanned = 'UNKNOWN-TAG',
  }) async {
    tester.view.physicalSize = const Size(1200, 2400);
    tester.view.devicePixelRatio = 1;

    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    final List<VerificationAsset?> picked = <VerificationAsset?>[];

    final VerificationController controller = VerificationController(
      api: api,
      captures: FakeCaptureDao(),
      roster: rosterDao,
      settings: FakeSettings(),
      connectivity: connectivity,
      photos: FakePhotos(),
    );

    await controller.refresh();

    await tester.pumpWidget(
      ChangeNotifierProvider<VerificationController>.value(
        value: controller,
        child: MaterialApp(
          home: Builder(
            builder: (BuildContext context) => Scaffold(
              body: Center(
                child: ElevatedButton(
                  onPressed: () async => picked.add(
                    await Navigator.of(context).push<VerificationAsset>(
                      MaterialPageRoute<VerificationAsset>(
                        builder: (_) => AssetPickerScreen(scannedValue: scanned),
                      ),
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

    return picked;
  }

  testWidgets('shows the scan that matched nothing, so it can be compared', (
    WidgetTester tester,
  ) async {
    await pumpPicker(tester, scanned: 'DAMAGED-TAG-99');

    // The auditor is looking at a physical label. Showing what the scanner
    // actually read is what lets them tell a misprint from a wrong asset.
    expect(find.text('That tag is not in this cycle'), findsOneWidget);
    expect(find.text('DAMAGED-TAG-99'), findsOneWidget);
  });

  testWidgets('says the scan is kept rather than discarded', (
    WidgetTester tester,
  ) async {
    await pumpPicker(tester);

    // Somebody picking a different asset from the one they scanned needs to
    // know they are not covering something up — the mismatch is still raised.
    expect(find.textContaining('raised as a mismatch'), findsOneWidget);
  });

  testWidgets('offers the whole cycle roster to begin with', (
    WidgetTester tester,
  ) async {
    await pumpPicker(tester);

    expect(find.text('AMS-000123'), findsOneWidget);
    expect(find.text('AMS-000456'), findsOneWidget);
    expect(find.text('AMS-000789'), findsOneWidget);
  });

  testWidgets('narrows by asset number', (WidgetTester tester) async {
    await pumpPicker(tester);

    await tester.enterText(find.byType(TextField), '000456');
    await tester.pumpAndSettle();

    expect(find.text('AMS-000456'), findsOneWidget);
    expect(find.text('AMS-000123'), findsNothing);
  });

  testWidgets('narrows by name, which is what somebody holding it can read', (
    WidgetTester tester,
  ) async {
    await pumpPicker(tester);

    await tester.enterText(find.byType(TextField), 'thinkpad');

    await tester.pumpAndSettle();

    // Case-insensitive on purpose. The auditor is typing what is printed on the
    // lid, not what is in the register.
    expect(find.text('AMS-000123'), findsOneWidget);
    expect(find.text('AMS-000456'), findsNothing);
  });

  testWidgets('matches a fragment rather than requiring the whole value', (
    WidgetTester tester,
  ) async {
    await pumpPicker(tester);

    await tester.enterText(find.byType(TextField), 'laser');
    await tester.pumpAndSettle();

    // Typing a full asset number on a phone, in a stock room, is not something
    // anybody does twice.
    expect(find.text('AMS-000789'), findsOneWidget);
  });

  testWidgets('says why nothing matched instead of showing a blank list', (
    WidgetTester tester,
  ) async {
    await pumpPicker(tester);

    await tester.enterText(find.byType(TextField), 'nothing-like-this');
    await tester.pumpAndSettle();

    // "The asset may sit outside your branches" is the actual explanation most
    // of the time, and an empty list says none of it.
    expect(find.byType(EmptyState), findsOneWidget);
    expect(find.textContaining('outside your branches'), findsOneWidget);
  });

  testWidgets('clearing the search brings the roster back', (
    WidgetTester tester,
  ) async {
    await pumpPicker(tester);

    await tester.enterText(find.byType(TextField), 'thinkpad');
    await tester.pumpAndSettle();

    await tester.enterText(find.byType(TextField), '');
    await tester.pumpAndSettle();

    expect(find.text('AMS-000456'), findsOneWidget);
  });

  testWidgets('shows where an asset is and who holds it', (
    WidgetTester tester,
  ) async {
    await pumpPicker(tester);

    // Two ThinkPads in one cycle are told apart by branch and holder, not by
    // model. Picking the wrong one files the verification against the wrong
    // machine.
    expect(find.text('Bengaluru · Suresh Kumar'), findsOneWidget);
    expect(find.text('Chennai'), findsOneWidget);
  });

  testWidgets('marks an asset already verified in this cycle', (
    WidgetTester tester,
  ) async {
    await pumpPicker(tester);

    // Not hidden — it may genuinely be the asset in front of them, and the
    // server decides. But picking it unknowingly wastes the walk.
    expect(find.text('Verified'), findsOneWidget);
  });

  testWidgets('returns the asset the auditor picked', (WidgetTester tester) async {
    final List<VerificationAsset?> picked = await pumpPicker(tester);

    await tester.tap(find.text('AMS-000456'));
    await tester.pumpAndSettle();

    expect(picked, hasLength(1));
    expect(picked.single?.assetId, 8);
  });

  testWidgets('returns nothing when the auditor backs out', (
    WidgetTester tester,
  ) async {
    final List<VerificationAsset?> picked = await pumpPicker(tester);

    await tester.pageBack();
    await tester.pumpAndSettle();

    // Backing out has to mean "no capture", not "capture against whatever was
    // at the top of the list".
    expect(picked, hasLength(1));
    expect(picked.single, isNull);
  });

  testWidgets('offers nothing to pick when no roster was downloaded', (
    WidgetTester tester,
  ) async {
    rosterDao = FakeRosterDao(<VerificationAsset>[]);
    api = FakeApi(cycle: cycle, assets: <VerificationAsset>[]);

    await pumpPicker(tester);

    // A device that has never been online has no roster, and an empty picker
    // has to say so rather than look like a search that found nothing.
    expect(find.byType(EmptyState), findsOneWidget);
  });
}
