import 'dart:io';

import 'package:ams_mobile/core/config/app_config.dart';
import 'package:ams_mobile/core/device/photo_service.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:image_picker/image_picker.dart';
import 'package:image_picker_platform_interface/image_picker_platform_interface.dart';
import 'package:path/path.dart' as p;
import 'package:path_provider_platform_interface/path_provider_platform_interface.dart';
import 'package:plugin_platform_interface/plugin_platform_interface.dart';

/// The verification photo, and where it is put.
///
/// The picker hands back a file in the OS cache, and the OS clears that whenever
/// it likes. A capture may sit queued for days while an auditor works a site
/// with no signal, so the photo is copied into the app's own documents directory
/// straight away. A queue full of paths to deleted files is worse than a queue
/// with no photos, because it looks complete right up until the sync.
void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  late Directory documents;
  late Directory cache;
  late _FakePicker picker;

  setUp(() async {
    documents = await Directory.systemTemp.createTemp('ams-docs');
    cache = await Directory.systemTemp.createTemp('ams-cache');

    PathProviderPlatform.instance = _FakePathProvider(documents.path);

    picker = _FakePicker();
    ImagePickerPlatform.instance = picker;
  });

  tearDown(() async {
    for (final Directory directory in <Directory>[documents, cache]) {
      if (directory.existsSync()) {
        await directory.delete(recursive: true);
      }
    }
  });

  /// Writes a file where the picker would have left one.
  File shot(String name) => File(p.join(cache.path, name))
    ..writeAsBytesSync(<int>[0xFF, 0xD8, 0xFF, 0xE0]);

  PhotoService service() => PhotoService(picker: ImagePicker());

  group('capture', () {
    test('copies the shot out of the cache the OS may clear', () async {
      picker.next = shot('tmp-1.jpg');

      final String? stored = await service().capture();

      expect(stored, isNotNull);

      // Inside the app's own documents directory, not where the picker left it.
      expect(p.isWithin(documents.path, stored!), isTrue);
      expect(File(stored).existsSync(), isTrue);
    });

    test('leaves the original alone rather than moving it', () async {
      final File original = shot('tmp-1.jpg');

      picker.next = original;

      await service().capture();

      // A copy, not a move: the picker owns that file and a plugin that expects
      // to clean up its own temp directory should find it there.
      expect(original.existsSync(), isTrue);
    });

    test('keeps the file extension, so the server can tell what it is', () async {
      picker.next = shot('tmp-1.png');

      final String? stored = await service().capture();

      expect(p.extension(stored!), '.png');
    });

    test('creates the folder on the first photo of a cycle', () async {
      final Directory folder = Directory(p.join(documents.path, 'verification-photos'));

      expect(folder.existsSync(), isFalse);

      picker.next = shot('tmp-1.jpg');

      await service().capture();

      // A fresh install has no such folder, and the first capture of a campaign
      // must not be the one that fails.
      expect(folder.existsSync(), isTrue);
    });

    test('gives every photo its own name', () async {
      picker.next = shot('tmp-1.jpg');
      final String? first = await service().capture();

      await Future<void>.delayed(const Duration(milliseconds: 5));

      picker.next = shot('tmp-2.jpg');
      final String? second = await service().capture();

      // Two captures a minute apart on one device must not overwrite each
      // other — the second asset's evidence would replace the first's.
      expect(first, isNot(second));
      expect(File(first!).existsSync(), isTrue);
      expect(File(second!).existsSync(), isTrue);
    });

    test('returns null when the auditor backs out of the camera', () async {
      picker.next = null;

      // Cancelling is normal — a photo is optional evidence. It must not read as
      // a failure, and nothing should be written.
      expect(await service().capture(), isNull);
      expect(
        Directory(p.join(documents.path, 'verification-photos')).existsSync(),
        isFalse,
      );
    });

    test('asks for a bounded, compressed image from the rear camera', () async {
      picker.next = shot('tmp-1.jpg');

      await service().capture();

      // A verification photo shows the asset and its label; it does not archive
      // it. Full-resolution captures are several megabytes each and an auditor
      // with 200 queued on hotel wifi never finishes syncing.
      expect(picker.options?.maxWidth, AppConfig.photoMaxEdge);
      expect(picker.options?.maxHeight, AppConfig.photoMaxEdge);
      expect(picker.options?.imageQuality, AppConfig.photoQuality);
      expect(picker.options?.preferredCameraDevice, CameraDevice.rear);
      expect(picker.source, ImageSource.camera);
    });
  });

  group('discard', () {
    test('deletes a photo whose capture reached the server', () async {
      picker.next = shot('tmp-1.jpg');

      final String? stored = await service().capture();

      await service().discard(stored);

      // Photos are evidence on the server, not on the phone. Left behind they
      // fill a shared device over a cycle and leave site imagery on a handset
      // that goes home in somebody's pocket.
      expect(File(stored!).existsSync(), isFalse);
    });

    test('does nothing for a capture that never had a photo', () async {
      // Most captures. Treating null as an error would make the ordinary path
      // the noisy one.
      await expectLater(service().discard(null), completes);
    });

    test('does not throw when the file is already gone', () async {
      final String missing = p.join(documents.path, 'verification-photos', 'gone.jpg');

      // The OS may have cleared it, or a previous clear-completed may have run.
      // Either way, tidying up is not something to fail on.
      await expectLater(service().discard(missing), completes);
    });
  });
}

/// An [ImagePickerPlatform] that hands back whatever the test staged.
class _FakePicker extends ImagePickerPlatform with MockPlatformInterfaceMixin {
  File? next;

  ImageSource? source;
  ImagePickerOptions? options;

  @override
  Future<XFile?> getImageFromSource({
    required ImageSource source,
    ImagePickerOptions options = const ImagePickerOptions(),
  }) async {
    this.source = source;
    this.options = options;

    final File? staged = next;

    return staged == null ? null : XFile(staged.path);
  }
}

/// A [PathProviderPlatform] pointing at a real temporary directory.
class _FakePathProvider extends PathProviderPlatform with MockPlatformInterfaceMixin {
  _FakePathProvider(this.documentsPath);

  final String documentsPath;

  @override
  Future<String?> getApplicationDocumentsPath() async => documentsPath;
}
