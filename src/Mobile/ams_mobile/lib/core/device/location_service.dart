import 'package:geolocator/geolocator.dart';

import '../config/app_config.dart';

/// A GPS fix, already rounded to the precision the database stores.
class GpsFix {
  /// Creates a fix.
  const GpsFix({
    required this.latitude,
    required this.longitude,
    required this.accuracyMetres,
  });

  /// Latitude, six decimal places, as text.
  final String latitude;

  /// Longitude, six decimal places, as text.
  final String longitude;

  /// Reported horizontal accuracy in metres, for the auditor to judge the fix.
  final int accuracyMetres;
}

/// Why a fix could not be taken.
enum LocationFailure {
  /// Location services are switched off on the device.
  serviceDisabled,

  /// The user declined the permission this time.
  denied,

  /// The user declined permanently; only Settings can restore it.
  deniedForever,

  /// No fix arrived before the timeout — indoors, in a basement, in a lift.
  timedOut,
}

/// Raised when a position could not be obtained.
class LocationException implements Exception {
  /// Creates the exception.
  const LocationException(this.failure, this.message);

  /// Which kind of failure.
  final LocationFailure failure;

  /// Message fit to show the auditor.
  final String message;

  @override
  String toString() => message;
}

/// Captures the coordinates recorded with a verification.
///
/// The GPS reading is anti-fraud evidence (Module 14): it is what distinguishes
/// an asset seen in a stock room from an asset ticked off in a car park. It is
/// therefore rounded once, here, to the six decimal places `DECIMAL(9,6)` holds,
/// and carried as text from this point on so nothing downstream can re-round it.
class LocationService {
  /// Creates the service.
  const LocationService();

  /// Takes a fix, requesting permission if it has not been granted yet.
  Future<GpsFix> current() async {
    if (!await Geolocator.isLocationServiceEnabled()) {
      throw const LocationException(
        LocationFailure.serviceDisabled,
        'Location is switched off. Turn it on to record where this asset was verified.',
      );
    }

    LocationPermission permission = await Geolocator.checkPermission();

    if (permission == LocationPermission.denied) {
      permission = await Geolocator.requestPermission();
    }

    if (permission == LocationPermission.deniedForever) {
      throw const LocationException(
        LocationFailure.deniedForever,
        'Location permission is blocked for this app. Enable it in Settings.',
      );
    }

    if (permission == LocationPermission.denied) {
      throw const LocationException(
        LocationFailure.denied,
        'Location permission is needed to record where this asset was verified.',
      );
    }

    final Position position;

    try {
      position = await Geolocator.getCurrentPosition(
        locationSettings: const LocationSettings(
          accuracy: LocationAccuracy.high,
          timeLimit: AppConfig.locationTimeout,
        ),
      );
    } catch (_) {
      // Deliberately everything, not just Exception. This method's contract is
      // that it returns a fix or throws LocationException, and the capture
      // screen catches exactly that one type — anything else escapes an async
      // gap unhandled and takes down the screen the auditor is standing at.
      // A GPS reading is best-effort evidence; it must never cost the capture.
      throw const LocationException(
        LocationFailure.timedOut,
        'No GPS fix yet. Move towards a window or try again.',
      );
    }

    return GpsFix(
      latitude: position.latitude.toStringAsFixed(AppConfig.gpsDecimalPlaces),
      longitude: position.longitude.toStringAsFixed(AppConfig.gpsDecimalPlaces),
      accuracyMetres: position.accuracy.round(),
    );
  }
}
