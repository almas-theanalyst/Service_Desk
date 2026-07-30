import 'dart:async';

import 'package:flutter/material.dart';
import 'package:mobile_scanner/mobile_scanner.dart';

import '../../../shared/theme/app_theme.dart';

/// The camera scanner. Returns the raw string it read, or null if cancelled.
///
/// It returns the payload **verbatim** — no trimming beyond surrounding
/// whitespace, no normalising of case, no stripping of a URL prefix. Whatever
/// the label actually encodes is what goes into `ScannedQRValue`, because the
/// whole value of storing the raw scan is that it can disagree with
/// `Assets.QRCodeValue`, and a client that tidies it up first destroys exactly
/// the evidence the column exists for.
class ScanScreen extends StatefulWidget {
  /// Creates the scanner.
  const ScanScreen({super.key});

  @override
  State<ScanScreen> createState() => _ScanScreenState();
}

class _ScanScreenState extends State<ScanScreen> {
  final MobileScannerController _controller = MobileScannerController(
    detectionSpeed: DetectionSpeed.noDuplicates,
    formats: const <BarcodeFormat>[BarcodeFormat.qrCode, BarcodeFormat.code128],
  );

  bool _handled = false;

  @override
  void dispose() {
    unawaited(_controller.dispose());
    super.dispose();
  }

  void _onDetect(BarcodeCapture capture) {
    if (_handled) {
      return;
    }

    final String? raw = capture.barcodes
        .map((Barcode b) => b.rawValue)
        .firstWhere((String? value) => value != null && value.trim().isNotEmpty,
            orElse: () => null);

    if (raw == null) {
      return;
    }

    // One result per screen. Without this the detector fires several times
    // before the route pops and the capture form opens twice.
    _handled = true;
    Navigator.of(context).pop(raw.trim());
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    backgroundColor: Colors.black,
    appBar: AppBar(
      title: const Text('Scan asset tag'),
      actions: <Widget>[
        IconButton(
          onPressed: () => _controller.toggleTorch(),
          icon: const Icon(Icons.flashlight_on_outlined),
          tooltip: 'Torch',
        ),
      ],
    ),
    body: Stack(
      fit: StackFit.expand,
      children: <Widget>[
        MobileScanner(controller: _controller, onDetect: _onDetect),
        IgnorePointer(
          child: Center(
            child: Container(
              width: 260,
              height: 260,
              decoration: BoxDecoration(
                border: Border.all(color: AppColors.brand, width: 3),
                borderRadius: BorderRadius.circular(16),
              ),
            ),
          ),
        ),
        Positioned(
          left: 0,
          right: 0,
          bottom: 0,
          child: Container(
            color: Colors.black.withValues(alpha: 0.6),
            padding: const EdgeInsets.fromLTRB(24, 16, 24, 32),
            child: Text(
              'Hold the asset label inside the frame.',
              textAlign: TextAlign.center,
              style: Theme.of(
                context,
              ).textTheme.bodyMedium?.copyWith(color: Colors.white),
            ),
          ),
        ),
      ],
    ),
  );
}
