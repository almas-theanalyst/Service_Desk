import 'dart:io';

import 'package:image_picker/image_picker.dart';
import 'package:path/path.dart' as p;
import 'package:path_provider/path_provider.dart';

import '../config/app_config.dart';

/// Takes the verification photo and keeps it somewhere the sync loop can find it.
///
/// The picker's temporary file is deliberately copied into the app's own
/// documents directory. A queued capture may sit on the device for days while an
/// auditor works through a site with no signal, and the OS clears its cache
/// whenever it likes — a queue full of paths to deleted files is worse than no
/// photos, because it looks complete right up until the sync.
class PhotoService {
  /// Creates the service, optionally over an injected [picker] for tests.
  PhotoService({ImagePicker? picker}) : _picker = picker ?? ImagePicker();

  static const String _folder = 'verification-photos';

  final ImagePicker _picker;

  /// Opens the camera and returns the stored file path, or null if cancelled.
  Future<String?> capture() async {
    final XFile? shot = await _picker.pickImage(
      source: ImageSource.camera,
      maxWidth: AppConfig.photoMaxEdge,
      maxHeight: AppConfig.photoMaxEdge,
      imageQuality: AppConfig.photoQuality,
      preferredCameraDevice: CameraDevice.rear,
    );

    if (shot == null) {
      return null;
    }

    final Directory root = await getApplicationDocumentsDirectory();
    final Directory folder = Directory(p.join(root.path, _folder));

    if (!folder.existsSync()) {
      await folder.create(recursive: true);
    }

    final String name =
        'pv-${DateTime.now().toUtc().millisecondsSinceEpoch}${p.extension(shot.path)}';
    final String destination = p.join(folder.path, name);

    await File(shot.path).copy(destination);

    return destination;
  }

  /// Deletes a stored photo once its capture has reached the server.
  ///
  /// Verification photos are evidence on the server, not on the phone. Leaving
  /// them behind fills a shared device over a cycle and leaves site imagery on a
  /// handset that goes home in somebody's pocket.
  Future<void> discard(String? path) async {
    if (path == null) {
      return;
    }

    final File file = File(path);

    if (file.existsSync()) {
      await file.delete();
    }
  }
}
