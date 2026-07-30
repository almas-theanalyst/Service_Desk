import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../shared/theme/app_theme.dart';
import '../../../shared/widgets/detail_row.dart';
import '../../../shared/widgets/empty_state.dart';
import '../../../shared/widgets/status_chip.dart';
import '../application/verification_controller.dart';
import '../domain/pending_capture.dart';

/// Everything captured on this device and what became of it.
///
/// Visible on purpose. The offline queue is the auditor's unsynced work, and a
/// queue they cannot inspect is one they do not trust — which ends with the same
/// assets scanned twice "to be safe".
class QueueScreen extends StatelessWidget {
  /// Creates the screen.
  const QueueScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final VerificationController controller = context
        .watch<VerificationController>();
    final List<PendingCapture> captures = controller.captures;

    final bool hasCompleted = captures.any(
      (PendingCapture c) =>
          c.status == CaptureStatus.synced ||
          c.status == CaptureStatus.alreadyVerified,
    );

    return Scaffold(
      appBar: AppBar(
        title: const Text('Captures on this device'),
        actions: <Widget>[
          if (hasCompleted)
            IconButton(
              onPressed: controller.clearCompleted,
              icon: const Icon(Icons.cleaning_services_outlined),
              tooltip: 'Clear completed',
            ),
        ],
      ),
      body: captures.isEmpty
          ? const EmptyState(
              icon: Icons.inbox_outlined,
              title: 'Nothing captured yet',
              message: 'Scan an asset tag to record your first verification.',
            )
          : RefreshIndicator(
              onRefresh: controller.sync,
              child: ListView.separated(
                padding: const EdgeInsets.all(16),
                itemCount: captures.length,
                separatorBuilder: (_, _) => const SizedBox(height: 10),
                itemBuilder: (BuildContext context, int index) =>
                    _CaptureTile(capture: captures[index]),
              ),
            ),
    );
  }
}

class _CaptureTile extends StatelessWidget {
  const _CaptureTile({required this.capture});

  final PendingCapture capture;

  @override
  Widget build(BuildContext context) => Card(
    child: Padding(
      padding: const EdgeInsets.all(14),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          Row(
            children: <Widget>[
              Expanded(
                child: Text(
                  capture.assetNumber,
                  style: AppTheme.mono(size: 15, weight: FontWeight.w700),
                ),
              ),
              StatusChip(
                label: _statusLabel(capture.status),
                color: _statusColor(capture.status),
                icon: _statusIcon(capture.status),
              ),
            ],
          ),
          const SizedBox(height: 4),
          Text(
            capture.assetName,
            style: Theme.of(
              context,
            ).textTheme.bodySmall?.copyWith(color: AppColors.muted),
          ),
          const SizedBox(height: 10),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: <Widget>[
              StatusChip(
                label: capture.workingCondition.label,
                color: capture.workingCondition.color,
                icon: capture.workingCondition.icon,
              ),
              if (capture.serialVerified)
                const StatusChip(
                  label: 'Serial checked',
                  color: AppColors.good,
                  icon: Icons.fingerprint,
                ),
              if (capture.hasLocation)
                const StatusChip(
                  label: 'GPS',
                  color: AppColors.muted,
                  icon: Icons.location_on_outlined,
                ),
              if (capture.photoPath != null)
                const StatusChip(
                  label: 'Photo',
                  color: AppColors.muted,
                  icon: Icons.photo_camera_outlined,
                ),
              if (capture.hasQrMismatch)
                const StatusChip(
                  label: 'Tag mismatch',
                  color: AppColors.repair,
                  icon: Icons.warning_amber_rounded,
                ),
            ],
          ),
          const SizedBox(height: 8),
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
            DetailRow(
              label: 'Last result',
              value: capture.lastMessage,
              valueColor: capture.status == CaptureStatus.rejected
                  ? AppColors.missing
                  : null,
            ),
        ],
      ),
    ),
  );

  static String _statusLabel(CaptureStatus status) => switch (status) {
    CaptureStatus.pending => 'Waiting',
    CaptureStatus.synced => 'Synced',
    CaptureStatus.alreadyVerified => 'Already verified',
    CaptureStatus.rejected => 'Rejected',
  };

  static Color _statusColor(CaptureStatus status) => switch (status) {
    CaptureStatus.pending => AppColors.repair,
    CaptureStatus.synced => AppColors.good,
    // Not a failure: UQ_PV did its job and somebody got there first.
    CaptureStatus.alreadyVerified => AppColors.good,
    CaptureStatus.rejected => AppColors.missing,
  };

  static IconData _statusIcon(CaptureStatus status) => switch (status) {
    CaptureStatus.pending => Icons.schedule,
    CaptureStatus.synced => Icons.cloud_done_outlined,
    CaptureStatus.alreadyVerified => Icons.done_all,
    CaptureStatus.rejected => Icons.error_outline,
  };
}
