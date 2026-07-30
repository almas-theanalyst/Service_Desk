import 'package:flutter/material.dart';

import '../theme/app_theme.dart';

/// A strip stating that the device is offline and that work is still being kept.
///
/// The reassurance is the point. Auditors who cannot tell whether an offline
/// capture was saved re-scan assets "to be safe", and every one of those becomes
/// a `UQ_PV` conflict somebody has to reconcile.
class OfflineBanner extends StatelessWidget {
  /// Creates the banner.
  const OfflineBanner({required this.pendingCount, super.key});

  /// How many captures are waiting on the device.
  final int pendingCount;

  @override
  Widget build(BuildContext context) => Material(
    color: AppColors.repair.withValues(alpha: 0.12),
    child: Padding(
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 10),
      child: Row(
        children: <Widget>[
          const Icon(Icons.cloud_off_outlined, size: 18, color: AppColors.repair),
          const SizedBox(width: 10),
          Expanded(
            child: Text(
              pendingCount == 0
                  ? 'Offline. Captures are saved on this device and sent when the connection returns.'
                  : 'Offline. $pendingCount capture(s) saved on this device, waiting to sync.',
              style: Theme.of(context).textTheme.bodySmall?.copyWith(
                color: AppColors.ink,
                fontWeight: FontWeight.w500,
              ),
            ),
          ),
        ],
      ),
    ),
  );
}
