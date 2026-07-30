/// Static configuration for the physical-verification app.
///
/// Everything here is compile-time, supplied with `--dart-define`, so a build
/// carries its target with it. A settings screen that lets an auditor retype the
/// server address in the field is a phishing surface, not a feature.
abstract final class AppConfig {
  /// Base address of `AMS.Api`.
  ///
  /// Defaults to the development host — `docs/ARCHITECTURE.md` §1 fixes the API
  /// on 1600/1601 so this repository and PTS can run side by side. Override for
  /// a device or store build:
  ///
  /// ```
  /// flutter build apk --dart-define=AMS_API_BASE_URL=https://ams.example.com
  /// ```
  static const String apiBaseUrl = String.fromEnvironment(
    'AMS_API_BASE_URL',
    defaultValue: 'http://localhost:1600',
  );

  /// Per-request ceiling. Physical verification happens in stock rooms and
  /// basements, so a stalled request has to fail fast enough to fall back to the
  /// offline queue while the auditor is still standing in front of the asset.
  static const Duration requestTimeout = Duration(seconds: 20);

  /// `PhysicalVerifications.GpsLatitude/GpsLongitude` are `DECIMAL(9,6)`.
  ///
  /// Coordinates are captured, stored and transmitted as strings at exactly this
  /// precision. Sending a full double would have the server round it, which
  /// makes the number the auditor saw differ from the number the audit shows —
  /// and the whole point of the GPS capture is that it is evidence.
  static const int gpsDecimalPlaces = 6;

  /// How long to wait for a position fix before offering the manual retry.
  static const Duration locationTimeout = Duration(seconds: 15);

  /// Longest edge of the captured photo, in pixels.
  ///
  /// A verification photo has to show the asset and its label, not archive it.
  /// Full-resolution phone captures are several megabytes each and an auditor
  /// with 200 assets queued on hotel wifi never finishes syncing.
  static const double photoMaxEdge = 1600;

  /// JPEG quality for the captured photo.
  static const int photoQuality = 80;
}
