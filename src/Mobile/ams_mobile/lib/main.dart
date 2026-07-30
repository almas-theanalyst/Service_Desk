import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import 'app.dart';

/// Entry point for the AMS physical-verification app.
void main() {
  WidgetsFlutterBinding.ensureInitialized();

  // Portrait only. The scan frame, the condition picker and the capture form are
  // all one-handed targets, and an auditor holding a phone at an asset with a
  // clipboard in the other hand does not rotate it.
  SystemChrome.setPreferredOrientations(<DeviceOrientation>[
    DeviceOrientation.portraitUp,
  ]);

  runApp(const AmsMobileApp());
}
