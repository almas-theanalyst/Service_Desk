import 'dart:async';

import 'package:connectivity_plus/connectivity_plus.dart';
import 'package:flutter/foundation.dart';

/// Tracks whether the device has a network interface, and announces the moment
/// one comes back.
///
/// Deliberately reports *interface* state, not reachability. Site wifi that
/// resolves nothing still counts as online here, and that is fine: the sync loop
/// treats a failed post as "still offline" and leaves the capture queued. The
/// signal this class exists to give is the transition — the instant an auditor
/// walks out of a basement is when the queue should start draining, and polling
/// for it would drain the battery instead.
class ConnectivityService extends ChangeNotifier {
  /// Creates the service, optionally over an injected [connectivity] for tests.
  ConnectivityService({Connectivity? connectivity})
    : _connectivity = connectivity ?? Connectivity();

  final Connectivity _connectivity;
  final StreamController<void> _restored = StreamController<void>.broadcast();

  StreamSubscription<List<ConnectivityResult>>? _subscription;
  bool _isOnline = true;

  /// True when the device has at least one usable network interface.
  bool get isOnline => _isOnline;

  /// Fires each time connectivity returns after having been lost.
  Stream<void> get onRestored => _restored.stream;

  /// Reads the current state and subscribes to changes.
  Future<void> start() async {
    _apply(await _connectivity.checkConnectivity());
    _subscription = _connectivity.onConnectivityChanged.listen(_apply);
  }

  void _apply(List<ConnectivityResult> results) {
    final bool online =
        results.isNotEmpty &&
        results.any((ConnectivityResult r) => r != ConnectivityResult.none);

    if (online == _isOnline) {
      return;
    }

    _isOnline = online;
    notifyListeners();

    if (online && !_restored.isClosed) {
      _restored.add(null);
    }
  }

  @override
  void dispose() {
    unawaited(_subscription?.cancel());
    unawaited(_restored.close());
    super.dispose();
  }
}
