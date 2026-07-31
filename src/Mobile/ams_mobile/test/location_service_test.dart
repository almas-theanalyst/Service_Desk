import 'package:ams_mobile/core/device/location_service.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:geolocator_platform_interface/geolocator_platform_interface.dart';
import 'package:plugin_platform_interface/plugin_platform_interface.dart';

/// Where the auditor was standing, which is the anti-fraud evidence.
///
/// It is what distinguishes an asset seen in a stock room from an asset ticked
/// off in a car park, so the reading is rounded once — here — to the six decimal
/// places `DECIMAL(9,6)` holds, and carried as text from that point on so
/// nothing downstream can re-round it.
///
/// The failure paths matter as much. Location switched off, permission declined,
/// permission blocked and no fix before the timeout are four different problems
/// with four different remedies, and telling an auditor the wrong one sends them
/// into the wrong settings screen while they stand in front of the asset.
void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  late _FakeGeolocator platform;

  setUp(() {
    platform = _FakeGeolocator();
    GeolocatorPlatform.instance = platform;
  });

  const LocationService service = LocationService();

  group('a successful fix', () {
    test('rounds to the six places the column holds', () async {
      platform.position = _position(latitude: 12.9715987654, longitude: 77.5945663210);

      final GpsFix fix = await service.current();

      // Sending the full double would have the server round it, which makes the
      // number the auditor saw differ from the number the audit shows.
      expect(fix.latitude, '12.971599');
      expect(fix.longitude, '77.594566');
    });

    test('pads a short reading to the same six places', () async {
      platform.position = _position(latitude: 12.5, longitude: -77.0);

      // A consistent width is what makes two readings comparable at a glance,
      // and the column stores the scale either way.
      final GpsFix fix = await service.current();

      expect(fix.latitude, '12.500000');
      expect(fix.longitude, '-77.000000');
    });

    test('keeps a southern or western reading negative', () async {
      platform.position = _position(latitude: -33.868820, longitude: -151.209290);

      final GpsFix fix = await service.current();

      // A dropped sign puts the asset in the wrong hemisphere, and the number
      // still looks entirely plausible.
      expect(fix.latitude.startsWith('-'), isTrue);
      expect(fix.longitude.startsWith('-'), isTrue);
    });

    test('reports accuracy as whole metres for the auditor to judge', () async {
      platform.position = _position(latitude: 12.5, longitude: 77.5, accuracy: 8.7);

      // A fix good to 400 metres is not evidence of anything, and the auditor is
      // the only person in a position to notice at the time.
      expect((await service.current()).accuracyMetres, 9);
    });

    test('asks for high accuracy and gives up before the auditor does', () async {
      platform.position = _position(latitude: 12.5, longitude: 77.5);

      await service.current();

      // A stalled request has to fail fast enough to fall back to the offline
      // queue while they are still standing in front of the asset.
      expect(platform.requestedSettings?.accuracy, LocationAccuracy.high);
      expect(platform.requestedSettings?.timeLimit, isNotNull);
    });
  });

  group('failures', () {
    test('says location is switched off, which is a device setting', () async {
      platform.serviceEnabled = false;

      await expectLater(
        service.current(),
        throwsA(
          isA<LocationException>()
              .having((LocationException e) => e.failure, 'failure',
                  LocationFailure.serviceDisabled)
              .having((LocationException e) => e.message, 'message',
                  contains('switched off')),
        ),
      );
    });

    test('does not ask for permission when the service is off', () async {
      platform.serviceEnabled = false;

      await expectLater(service.current(), throwsA(isA<LocationException>()));

      // A permission prompt that appears while location is disabled grants
      // something that still cannot produce a fix.
      expect(platform.permissionRequests, 0);
    });

    test('asks once when permission has not been decided', () async {
      platform.permission = LocationPermission.denied;
      platform.permissionOnRequest = LocationPermission.whileInUse;
      platform.position = _position(latitude: 12.5, longitude: 77.5);

      await service.current();

      expect(platform.permissionRequests, 1);
    });

    test('does not re-ask when permission is already granted', () async {
      platform.permission = LocationPermission.always;
      platform.position = _position(latitude: 12.5, longitude: 77.5);

      await service.current();

      // The OS stops showing the prompt after a couple of refusals, so asking
      // when it is not needed spends a limited budget.
      expect(platform.permissionRequests, 0);
    });

    test('sends the auditor to Settings when permission is blocked', () async {
      platform.permission = LocationPermission.deniedForever;

      await expectLater(
        service.current(),
        throwsA(
          isA<LocationException>()
              .having((LocationException e) => e.failure, 'failure',
                  LocationFailure.deniedForever)
              // Only Settings can restore it. "Try again" would be a button that
              // can never work.
              .having((LocationException e) => e.message, 'message',
                  contains('Settings')),
        ),
      );
    });

    test('distinguishes a refusal this time from a permanent one', () async {
      platform.permission = LocationPermission.denied;
      platform.permissionOnRequest = LocationPermission.denied;

      await expectLater(
        service.current(),
        throwsA(
          isA<LocationException>().having(
            (LocationException e) => e.failure,
            'failure',
            LocationFailure.denied,
          ),
        ),
      );
    });

    test('suggests moving when no fix arrived', () async {
      platform.positionFailure = Exception('timeout');

      await expectLater(
        service.current(),
        throwsA(
          isA<LocationException>()
              .having((LocationException e) => e.failure, 'failure',
                  LocationFailure.timedOut)
              // Indoors, in a basement, in a lift. Nothing is wrong with the
              // device and the remedy is three metres of walking.
              .having((LocationException e) => e.message, 'message',
                  contains('window')),
        ),
      );
    });

    test('reports every failure as a LocationException the screen can read', () async {
      platform.positionFailure = StateError('something from the plugin');

      // The capture screen catches exactly one type. Anything escaping it would
      // go unhandled from an async gap and take the screen down.
      await expectLater(service.current(), throwsA(isA<LocationException>()));
    });
  });
}

Position _position({
  required double latitude,
  required double longitude,
  double accuracy = 5,
}) => Position(
  latitude: latitude,
  longitude: longitude,
  timestamp: DateTime.utc(2026, 7, 30, 9),
  accuracy: accuracy,
  altitude: 0,
  altitudeAccuracy: 0,
  heading: 0,
  headingAccuracy: 0,
  speed: 0,
  speedAccuracy: 0,
);

/// A [GeolocatorPlatform] whose answers the test decides.
class _FakeGeolocator extends GeolocatorPlatform with MockPlatformInterfaceMixin {
  bool serviceEnabled = true;
  LocationPermission permission = LocationPermission.whileInUse;
  LocationPermission permissionOnRequest = LocationPermission.whileInUse;

  Position? position;
  Object? positionFailure;

  int permissionRequests = 0;
  LocationSettings? requestedSettings;

  @override
  Future<bool> isLocationServiceEnabled() async => serviceEnabled;

  @override
  Future<LocationPermission> checkPermission() async => permission;

  @override
  Future<LocationPermission> requestPermission() async {
    permissionRequests++;
    return permissionOnRequest;
  }

  @override
  Future<Position> getCurrentPosition({LocationSettings? locationSettings}) async {
    requestedSettings = locationSettings;

    if (positionFailure case final Object failure) {
      throw failure;
    }

    return position!;
  }
}
