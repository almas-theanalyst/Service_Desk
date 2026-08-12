import 'package:flutter_test/flutter_test.dart';

import 'package:ams_audit/main.dart';

void main() {
  testWidgets('app boots', (WidgetTester tester) async {
    await tester.pumpWidget(const AmsAuditApp());
    expect(find.text('AMS Audit'), findsOneWidget);
  });
}
