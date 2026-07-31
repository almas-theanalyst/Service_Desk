import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import 'core/api/api_client.dart';
import 'core/auth/auth_service.dart';
import 'core/auth/token_store.dart';
import 'core/connectivity/connectivity_service.dart';
import 'core/device/location_service.dart';
import 'core/device/photo_service.dart';
import 'core/storage/local_database.dart';
import 'core/storage/setting_store.dart';
import 'features/auth/presentation/sign_in_screen.dart';
import 'features/verification/application/verification_controller.dart';
import 'features/verification/data/cycle_asset_dao.dart';
import 'features/verification/data/pending_capture_dao.dart';
import 'features/verification/data/verification_api.dart';
import 'features/verification/presentation/verification_home_screen.dart';
import 'shared/theme/app_theme.dart';

/// Root of the physical-verification app.
///
/// Composition happens here, once. Every dependency is constructed at this level
/// and passed down — there is no service locator, so what a screen needs is
/// visible in its constructor rather than discoverable only at runtime.
class AmsMobileApp extends StatefulWidget {
  /// Creates the app.
  const AmsMobileApp({super.key});

  @override
  State<AmsMobileApp> createState() => _AmsMobileAppState();
}

class _AmsMobileAppState extends State<AmsMobileApp> {
  late final LocalDatabase _database;
  late final ConnectivityService _connectivity;
  late final AuthService _auth;
  late final ApiClient _client;
  late final PhotoService _photos;
  late final LocationService _location;
  late final VerificationController _verification;

  @override
  void initState() {
    super.initState();

    _database = LocalDatabase();
    _connectivity = ConnectivityService();
    _photos = PhotoService();
    _location = const LocationService();
    _auth = AuthService(tokens: TokenStore());

    // The client reads the token through a callback rather than holding the
    // session, so a sign-in or sign-out takes effect on the next request without
    // anything having to rebuild the client.
    _client = ApiClient(tokenProvider: () => _auth.token);
    _auth.client = _client;

    _verification = VerificationController(
      api: VerificationApi(_client),
      captures: PendingCaptureDao(_database),
      roster: CycleAssetDao(_database),
      settings: SettingStore(_database),
      connectivity: _connectivity,
      photos: _photos,
    );

    _bootstrap();
  }

  Future<void> _bootstrap() async {
    await _connectivity.start();
    await _auth.restore();
  }

  @override
  void dispose() {
    _verification.dispose();
    _connectivity.dispose();
    _auth.dispose();
    _client.dispose();
    _database.close();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => MultiProvider(
    // Untyped literal on purpose: the element type MultiProvider wants,
    // SingleChildWidget, comes from `nested` and provider does not re-export it,
    // so naming it here would mean taking a direct dependency on a package this
    // app has no other use for. Inference gets it right.
    providers: [
      ChangeNotifierProvider<AuthService>.value(value: _auth),
      ChangeNotifierProvider<ConnectivityService>.value(value: _connectivity),
      ChangeNotifierProvider<VerificationController>.value(value: _verification),
      Provider<PhotoService>.value(value: _photos),
      Provider<LocationService>.value(value: _location),
    ],
    child: MaterialApp(
      title: 'AMS Physical Verification',
      debugShowCheckedModeBanner: false,
      theme: AppTheme.build(),
      home: const _RootRouter(),
    ),
  );
}

/// Chooses between the sign-in screen and the app, from the session alone.
///
/// Routing on state rather than navigating on success means an expired token or
/// a sign-out lands the user on the sign-in screen from wherever they were, with
/// no screen left behind it that assumes a session.
class _RootRouter extends StatelessWidget {
  const _RootRouter();

  @override
  Widget build(BuildContext context) {
    final AuthService auth = context.watch<AuthService>();

    if (!auth.isRestored) {
      return const Scaffold(body: Center(child: CircularProgressIndicator()));
    }

    return auth.isSignedIn
        ? const VerificationHomeScreen()
        : const SignInScreen();
  }
}
