import 'dart:io';

import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/device/location_service.dart';
import '../../../core/device/photo_service.dart';
import '../../../shared/theme/app_theme.dart';
import '../../../shared/widgets/detail_row.dart';
import '../../../shared/widgets/error_notice.dart';
import '../../../shared/widgets/status_chip.dart';
import '../application/verification_controller.dart';
import '../domain/pending_capture.dart';
import '../domain/verification_asset.dart';
import '../domain/working_condition.dart';

/// Records one verification: condition, GPS, photo, serial check, remark.
///
/// Only the condition is mandatory. GPS and the photo are attempted immediately
/// and can fail — indoors, in a lift, with location switched off at the OS level
/// — and blocking the capture on them would mean the asset in front of the
/// auditor goes unrecorded because of a satellite. The capture is saved with
/// whatever evidence was obtainable and the gaps stay visible.
class CaptureScreen extends StatefulWidget {
  /// Creates the screen for a resolved scan.
  const CaptureScreen({
    required this.asset,
    required this.scannedValue,
    super.key,
  });

  /// The asset the capture is recorded against.
  final VerificationAsset asset;

  /// The raw scanned string, stored as `ScannedQrValue`.
  final String scannedValue;

  @override
  State<CaptureScreen> createState() => _CaptureScreenState();
}

class _CaptureScreenState extends State<CaptureScreen> {
  final TextEditingController _remarks = TextEditingController();

  WorkingCondition _condition = WorkingCondition.good;
  bool _serialVerified = false;
  bool _saving = false;
  bool _locating = true;

  GpsFix? _fix;
  String? _locationError;
  String? _photoPath;
  String? _error;

  @override
  void initState() {
    super.initState();
    // Started on entry rather than on save: a fix takes seconds and the auditor
    // spends those seconds reading the asset anyway.
    _takeFix();
  }

  @override
  void dispose() {
    _remarks.dispose();
    super.dispose();
  }

  Future<void> _takeFix() async {
    setState(() {
      _locating = true;
      _locationError = null;
    });

    try {
      // Read from the provider, like PhotoService above it. Both are device
      // capabilities that have to be substitutable — a screen that constructs
      // its own cannot be exercised anywhere without a real handset.
      final GpsFix fix = await context.read<LocationService>().current();

      if (!mounted) {
        return;
      }

      setState(() {
        _fix = fix;
        _locating = false;
      });
    } on LocationException catch (error) {
      if (!mounted) {
        return;
      }

      setState(() {
        _locationError = error.message;
        _locating = false;
      });
    }
  }

  Future<void> _takePhoto() async {
    final PhotoService photos = context.read<PhotoService>();

    try {
      final String? path = await photos.capture();

      if (!mounted || path == null) {
        return;
      }

      setState(() => _photoPath = path);
    } on Exception catch (error) {
      if (!mounted) {
        return;
      }

      setState(() => _error = 'The camera could not be used: $error');
    }
  }

  Future<void> _save() async {
    if (_condition.requiresRemark && _remarks.text.trim().isEmpty) {
      setState(
        () => _error =
            'Add a remark explaining why this asset is ${_condition.label.toLowerCase()}.',
      );
      return;
    }

    setState(() {
      _saving = true;
      _error = null;
    });

    final NavigatorState navigator = Navigator.of(context);
    final ScaffoldMessengerState messenger = ScaffoldMessenger.of(context);
    final VerificationController controller = context
        .read<VerificationController>();

    try {
      await controller.capture(
        asset: widget.asset,
        scannedValue: widget.scannedValue,
        condition: _condition,
        serialVerified: _serialVerified,
        latitude: _fix?.latitude,
        longitude: _fix?.longitude,
        photoPath: _photoPath,
        remarks: _remarks.text,
      );

      if (!mounted) {
        return;
      }

      messenger.showSnackBar(
        SnackBar(
          content: Text(
            controller.isOnline
                ? '${widget.asset.assetNumber} verified.'
                : '${widget.asset.assetNumber} saved on this device. It will sync when you are back online.',
          ),
        ),
      );

      navigator.pop(true);
    } on Exception catch (error) {
      if (!mounted) {
        return;
      }

      setState(() {
        _saving = false;
        _error = '$error';
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final bool mismatch = !widget.asset.matchesScan(widget.scannedValue);

    return Scaffold(
      appBar: AppBar(title: Text(widget.asset.assetNumber)),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: <Widget>[
            _AssetCard(asset: widget.asset, scanned: widget.scannedValue),
            if (mismatch) ...<Widget>[
              const SizedBox(height: 12),
              _QrMismatchNotice(
                scanned: widget.scannedValue,
                expected: widget.asset.expectedScanValue,
              ),
            ],
            if (widget.asset.isVerified) ...<Widget>[
              const SizedBox(height: 12),
              const ErrorNotice(
                'The server already holds a verification for this asset in this '
                'cycle. Saving will queue it, and the sync will report it as '
                'already verified.',
                icon: Icons.info_outline,
              ),
            ],
            const SizedBox(height: 20),
            const _SectionLabel('Working condition'),
            const SizedBox(height: 10),
            _ConditionPicker(
              selected: _condition,
              onChanged: (WorkingCondition value) =>
                  setState(() => _condition = value),
            ),
            const SizedBox(height: 20),
            const _SectionLabel('Evidence'),
            const SizedBox(height: 10),
            _LocationTile(
              fix: _fix,
              isLocating: _locating,
              error: _locationError,
              onRetry: _takeFix,
            ),
            const SizedBox(height: 10),
            _PhotoTile(
              path: _photoPath,
              onCapture: _takePhoto,
              onRemove: () => setState(() => _photoPath = null),
            ),
            const SizedBox(height: 10),
            Card(
              child: SwitchListTile.adaptive(
                value: _serialVerified,
                onChanged: (bool value) =>
                    setState(() => _serialVerified = value),
                activeThumbColor: AppColors.brand,
                title: const Text('Serial number verified'),
                subtitle: const Text(
                  'Confirm the serial on the physical plate matches the register.',
                  style: TextStyle(color: AppColors.muted),
                ),
              ),
            ),
            const SizedBox(height: 20),
            const _SectionLabel('Remarks'),
            const SizedBox(height: 10),
            TextField(
              controller: _remarks,
              maxLines: 3,
              maxLength: 500,
              textCapitalization: TextCapitalization.sentences,
              decoration: InputDecoration(
                hintText: _condition.requiresRemark
                    ? 'Required — where was it last seen, who was asked?'
                    : 'Optional',
              ),
            ),
            if (_error != null) ...<Widget>[
              const SizedBox(height: 8),
              ErrorNotice(_error!),
            ],
            const SizedBox(height: 20),
            FilledButton.icon(
              onPressed: _saving ? null : _save,
              icon: _saving
                  ? const SizedBox(
                      height: 18,
                      width: 18,
                      child: CircularProgressIndicator(
                        strokeWidth: 2,
                        color: Colors.white,
                      ),
                    )
                  : const Icon(Icons.check),
              label: Text(_saving ? 'Saving' : 'Save verification'),
            ),
            const SizedBox(height: 24),
          ],
        ),
      ),
    );
  }
}

class _SectionLabel extends StatelessWidget {
  const _SectionLabel(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Text(
    text.toUpperCase(),
    style: Theme.of(context).textTheme.labelSmall?.copyWith(
      color: AppColors.muted,
      letterSpacing: 0.8,
      fontWeight: FontWeight.w600,
    ),
  );
}

class _AssetCard extends StatelessWidget {
  const _AssetCard({required this.asset, required this.scanned});

  final VerificationAsset asset;
  final String scanned;

  @override
  Widget build(BuildContext context) => Card(
    child: Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Text(
            asset.assetName,
            style: Theme.of(
              context,
            ).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w700),
          ),
          const SizedBox(height: 12),
          DetailRow(label: 'Asset number', value: asset.assetNumber, mono: true),
          DetailRow(label: 'Location', value: asset.locationName),
          DetailRow(label: 'Held by', value: asset.holderName),
          const Divider(height: 24),
          DetailRow(label: 'Scanned', value: scanned, mono: true),
        ],
      ),
    ),
  );
}

/// Says plainly that the tag does not match the register.
///
/// Shown rather than blocked. A mismatch is a finding — a duplicated sticker, a
/// label moved between machines, a re-tag that never reached the register — and
/// refusing the capture would throw away the observation along with the problem.
/// The server reaches the same conclusion independently from the raw scan and
/// sets `HasQrMismatch`; this notice exists so the auditor knows it at the time
/// rather than reading about it in a report weeks later. "On record" is therefore
/// the asset's registered QR value — the same thing the server compares against —
/// and not its asset number, which is a different column and usually differs.
class _QrMismatchNotice extends StatelessWidget {
  const _QrMismatchNotice({required this.scanned, required this.expected});

  final String scanned;
  final String expected;

  @override
  Widget build(BuildContext context) => Container(
    padding: const EdgeInsets.all(14),
    decoration: BoxDecoration(
      color: AppColors.repair.withValues(alpha: 0.1),
      borderRadius: BorderRadius.circular(12),
      border: Border.all(color: AppColors.repair.withValues(alpha: 0.4)),
    ),
    child: Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: <Widget>[
        Row(
          children: <Widget>[
            const Icon(Icons.warning_amber_rounded, color: AppColors.repair),
            const SizedBox(width: 8),
            Expanded(
              child: Text(
                'Tag does not match the register',
                style: Theme.of(context).textTheme.titleSmall?.copyWith(
                  fontWeight: FontWeight.w700,
                  color: AppColors.repair,
                ),
              ),
            ),
          ],
        ),
        const SizedBox(height: 10),
        Text(
          'The asset was still found, so record the verification. '
          'Both values are sent and the mismatch is raised for review.',
          style: Theme.of(context).textTheme.bodySmall,
        ),
        const SizedBox(height: 10),
        DetailRow(
          label: 'Scanned',
          value: scanned,
          mono: true,
          valueColor: AppColors.repair,
        ),
        DetailRow(label: 'On record', value: expected, mono: true),
      ],
    ),
  );
}

class _ConditionPicker extends StatelessWidget {
  const _ConditionPicker({required this.selected, required this.onChanged});

  final WorkingCondition selected;
  final ValueChanged<WorkingCondition> onChanged;

  @override
  Widget build(BuildContext context) => Column(
    children: <Widget>[
      for (final WorkingCondition condition in WorkingCondition.values)
        Padding(
          padding: const EdgeInsets.only(bottom: 8),
          child: InkWell(
            borderRadius: BorderRadius.circular(12),
            onTap: () => onChanged(condition),
            child: Container(
              padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 14),
              decoration: BoxDecoration(
                color: condition == selected
                    ? condition.color.withValues(alpha: 0.1)
                    : AppColors.card,
                borderRadius: BorderRadius.circular(12),
                border: Border.all(
                  color: condition == selected
                      ? condition.color
                      : AppColors.line,
                  width: condition == selected ? 2 : 1,
                ),
              ),
              child: Row(
                children: <Widget>[
                  Icon(condition.icon, color: condition.color),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Text(
                      condition.label,
                      style: Theme.of(context).textTheme.bodyLarge?.copyWith(
                        fontWeight: condition == selected
                            ? FontWeight.w700
                            : FontWeight.w500,
                      ),
                    ),
                  ),
                  if (condition == selected)
                    Icon(Icons.check_circle, color: condition.color, size: 20),
                ],
              ),
            ),
          ),
        ),
    ],
  );
}

class _LocationTile extends StatelessWidget {
  const _LocationTile({
    required this.fix,
    required this.isLocating,
    required this.error,
    required this.onRetry,
  });

  final GpsFix? fix;
  final bool isLocating;
  final String? error;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    final GpsFix? current = fix;

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Row(
          children: <Widget>[
            const Icon(Icons.location_on_outlined, color: AppColors.muted),
            const SizedBox(width: 12),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: <Widget>[
                  const Text(
                    'GPS position',
                    style: TextStyle(fontWeight: FontWeight.w600),
                  ),
                  const SizedBox(height: 4),
                  if (isLocating)
                    const Text(
                      'Getting a fix…',
                      style: TextStyle(color: AppColors.muted, fontSize: 12),
                    )
                  else if (current != null)
                    Text(
                      '${current.latitude}, ${current.longitude}  ±${current.accuracyMetres} m',
                      style: AppTheme.mono(size: 12, color: AppColors.muted),
                    )
                  else
                    Text(
                      error ?? 'No fix.',
                      style: const TextStyle(
                        color: AppColors.repair,
                        fontSize: 12,
                      ),
                    ),
                ],
              ),
            ),
            if (isLocating)
              const SizedBox(
                height: 18,
                width: 18,
                child: CircularProgressIndicator(strokeWidth: 2),
              )
            else
              IconButton(
                onPressed: onRetry,
                icon: const Icon(Icons.refresh),
                tooltip: 'Try again',
              ),
          ],
        ),
      ),
    );
  }
}

class _PhotoTile extends StatelessWidget {
  const _PhotoTile({
    required this.path,
    required this.onCapture,
    required this.onRemove,
  });

  final String? path;
  final VoidCallback onCapture;
  final VoidCallback onRemove;

  @override
  Widget build(BuildContext context) {
    final String? current = path;

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Row(
          children: <Widget>[
            if (current == null)
              const Icon(Icons.photo_camera_outlined, color: AppColors.muted)
            else
              ClipRRect(
                borderRadius: BorderRadius.circular(8),
                child: Image.file(
                  File(current),
                  height: 52,
                  width: 52,
                  fit: BoxFit.cover,
                ),
              ),
            const SizedBox(width: 12),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: <Widget>[
                  const Text(
                    'Photo',
                    style: TextStyle(fontWeight: FontWeight.w600),
                  ),
                  const SizedBox(height: 4),
                  Text(
                    current == null
                        ? 'Capture the asset and its label.'
                        : 'Attached. Kept on this device until an upload endpoint exists.',
                    style: const TextStyle(color: AppColors.muted, fontSize: 12),
                  ),
                ],
              ),
            ),
            if (current != null)
              IconButton(
                onPressed: onRemove,
                icon: const Icon(Icons.delete_outline),
                tooltip: 'Remove photo',
              ),
            IconButton.filled(
              onPressed: onCapture,
              icon: const Icon(Icons.photo_camera),
              tooltip: current == null ? 'Take photo' : 'Retake photo',
            ),
          ],
        ),
      ),
    );
  }
}

/// Shown when this device already holds a capture for the scanned asset.
class AlreadyCapturedSheet extends StatelessWidget {
  /// Creates the sheet for [capture].
  const AlreadyCapturedSheet({required this.capture, super.key});

  /// The capture already on the device.
  final PendingCapture capture;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.all(24),
    child: Column(
      mainAxisSize: MainAxisSize.min,
      crossAxisAlignment: CrossAxisAlignment.start,
      children: <Widget>[
        Row(
          children: <Widget>[
            Expanded(
              child: Text(
                'Already captured this cycle',
                style: Theme.of(
                  context,
                ).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700),
              ),
            ),
            StatusChip(
              label: capture.status == CaptureStatus.pending
                  ? 'Waiting to sync'
                  : 'Recorded',
              color: capture.status == CaptureStatus.pending
                  ? AppColors.repair
                  : AppColors.good,
            ),
          ],
        ),
        const SizedBox(height: 16),
        DetailRow(label: 'Asset', value: capture.assetNumber, mono: true),
        DetailRow(label: 'Condition', value: capture.workingCondition.label),
        DetailRow(
          label: 'Captured',
          value: capture.capturedOnUtc.toLocal().toString().split('.').first,
        ),
        if (capture.hasLocation)
          DetailRow(
            label: 'Position',
            value: '${capture.gpsLatitude}, ${capture.gpsLongitude}',
            mono: true,
          ),
        if (capture.lastMessage != null)
          DetailRow(label: 'Status', value: capture.lastMessage),
        const SizedBox(height: 20),
        FilledButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text('Close'),
        ),
      ],
    ),
  );
}
