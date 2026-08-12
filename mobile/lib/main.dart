import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

/// The audit app does one job: somebody stands in front of an asset and
/// confirms it is there. See docs/05FLUTTERMOBILEAUDIT.md.
void main() {
  runApp(const ProviderScope(child: AmsAuditApp()));
}

/// Fujitec red, sampled from the brand mark in `assets/images/fujitec-logo.png`.
const Color fujitecRed = Color(0xFFCA0012);

class AmsAuditApp extends StatelessWidget {
  const AmsAuditApp({super.key});

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'AMS Audit',
      debugShowCheckedModeBanner: false,
      theme: ThemeData(
        colorScheme: ColorScheme.fromSeed(seedColor: fujitecRed),
        useMaterial3: true,
      ),
      home: const _NotBuiltYetPage(),
    );
  }
}

/// Placeholder home. Two screens ship — Scan & Verify and Offline Queue — and
/// neither can be written before the local database and the outbox exist
/// (§3, §4). This page is replaced by the router when they do.
class _NotBuiltYetPage extends StatelessWidget {
  const _NotBuiltYetPage();

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: Center(
        child: Padding(
          padding: const EdgeInsets.all(32),
          child: Column(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              Image.asset('assets/images/fujitec-logo.png', width: 220),
              const SizedBox(height: 32),
              Text(
                'AMS Audit',
                style: Theme.of(context).textTheme.headlineSmall,
              ),
              const SizedBox(height: 8),
              Text(
                'Scan & Verify and Offline Queue are not built yet.',
                textAlign: TextAlign.center,
                style: Theme.of(context).textTheme.bodyMedium,
              ),
            ],
          ),
        ),
      ),
    );
  }
}
