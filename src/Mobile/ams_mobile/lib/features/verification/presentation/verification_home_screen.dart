import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/auth/auth_service.dart';
import '../../../core/auth/session.dart';
import '../../../shared/theme/app_theme.dart';
import '../../../shared/widgets/empty_state.dart';
import '../../../shared/widgets/offline_banner.dart';
import '../../../shared/widgets/status_chip.dart';
import '../application/verification_controller.dart';
import '../domain/pending_capture.dart';
import '../domain/verification_asset.dart';
import '../domain/verification_cycle.dart';
import 'asset_picker_screen.dart';
import 'capture_screen.dart';
import 'queue_screen.dart';
import 'scan_screen.dart';

/// The landing screen: which cycle is running, what is queued, and Scan.
class VerificationHomeScreen extends StatefulWidget {
  /// Creates the screen.
  const VerificationHomeScreen({super.key});

  @override
  State<VerificationHomeScreen> createState() => _VerificationHomeScreenState();
}

class _VerificationHomeScreenState extends State<VerificationHomeScreen> {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      context.read<VerificationController>().start();
    });
  }

  Future<void> _scan() async {
    final NavigatorState navigator = Navigator.of(context);
    final ScaffoldMessengerState messenger = ScaffoldMessenger.of(context);
    final VerificationController controller = context
        .read<VerificationController>();

    final String? scanned = await navigator.push<String>(
      MaterialPageRoute<String>(builder: (_) => const ScanScreen()),
    );

    if (scanned == null || !mounted) {
      return;
    }

    final ScanResolution resolution = await controller.resolve(scanned);

    if (!mounted) {
      return;
    }

    switch (resolution) {
      case ScanUnavailable(:final String message):
        messenger.showSnackBar(SnackBar(content: Text(message)));

      // A second scan of an asset this device already captured shows the earlier
      // capture instead of collecting it twice — the local mirror of UQ_PV.
      case ScanMatched(alreadyCaptured: final PendingCapture existing?):
        await showModalBottomSheet<void>(
          context: context,
          showDragHandle: true,
          builder: (_) => AlreadyCapturedSheet(capture: existing),
        );

      case ScanMatched(:final VerificationAsset asset, :final String scannedValue):
        await _capture(navigator, asset, scannedValue);

      case ScanUnmatched(:final String scannedValue):
        final VerificationAsset? picked = await navigator
            .push<VerificationAsset>(
              MaterialPageRoute<VerificationAsset>(
                builder: (_) => AssetPickerScreen(scannedValue: scannedValue),
              ),
            );

        if (picked != null) {
          await _capture(navigator, picked, scannedValue);
        }
    }
  }

  Future<void> _capture(
    NavigatorState navigator,
    VerificationAsset asset,
    String scannedValue,
  ) => navigator.push<bool>(
    MaterialPageRoute<bool>(
      builder: (_) => CaptureScreen(asset: asset, scannedValue: scannedValue),
    ),
  );

  @override
  Widget build(BuildContext context) {
    final Session? session = context.watch<AuthService>().session;
    final VerificationController controller = context
        .watch<VerificationController>();

    final bool canRecord =
        session?.can(Capabilities.verificationRecord) ?? false;

    return Scaffold(
      appBar: AppBar(
        title: const Text('Physical Verification'),
        actions: <Widget>[
          IconButton(
            onPressed: controller.isSyncing ? null : controller.sync,
            icon: controller.isSyncing
                ? const SizedBox(
                    height: 18,
                    width: 18,
                    child: CircularProgressIndicator(
                      strokeWidth: 2,
                      color: Colors.white,
                    ),
                  )
                : const Icon(Icons.sync),
            tooltip: 'Sync now',
          ),
          IconButton(
            onPressed: () => context.read<AuthService>().signOut(),
            icon: const Icon(Icons.logout),
            tooltip: 'Sign out',
          ),
        ],
      ),
      body: Column(
        children: <Widget>[
          if (!controller.isOnline)
            OfflineBanner(pendingCount: controller.pendingCount),
          Expanded(
            child: RefreshIndicator(
              onRefresh: controller.refresh,
              child: ListView(
                padding: const EdgeInsets.all(16),
                children: <Widget>[
                  _CycleCard(controller: controller, user: session?.displayName),
                  const SizedBox(height: 16),
                  _QueueCard(controller: controller),
                  if (controller.statusMessage != null) ...<Widget>[
                    const SizedBox(height: 16),
                    Text(
                      controller.statusMessage!,
                      style: Theme.of(
                        context,
                      ).textTheme.bodySmall?.copyWith(color: AppColors.muted),
                    ),
                  ],
                  if (!canRecord) ...<Widget>[
                    const SizedBox(height: 24),
                    const EmptyState(
                      icon: Icons.lock_outline,
                      title: 'Recording is not enabled for you',
                      message:
                          'Your account does not hold verification.record. '
                          'Ask an administrator to grant it.',
                    ),
                  ],
                ],
              ),
            ),
          ),
        ],
      ),
      floatingActionButton: (canRecord && controller.cycle != null)
          ? FloatingActionButton.extended(
              onPressed: _scan,
              backgroundColor: AppColors.brand,
              foregroundColor: Colors.white,
              icon: const Icon(Icons.qr_code_scanner),
              label: const Text('Scan asset'),
            )
          : null,
    );
  }
}

class _CycleCard extends StatelessWidget {
  const _CycleCard({required this.controller, required this.user});

  final VerificationController controller;
  final String? user;

  @override
  Widget build(BuildContext context) {
    if (controller.isLoading && controller.cycle == null) {
      return const Card(
        child: Padding(
          padding: EdgeInsets.all(32),
          child: Center(child: CircularProgressIndicator()),
        ),
      );
    }

    final VerificationCycle? cycle = controller.cycle;

    if (cycle == null) {
      return const Card(
        child: Padding(
          padding: EdgeInsets.all(24),
          child: EmptyState(
            icon: Icons.event_busy_outlined,
            title: 'No active cycle',
            message:
                'Verification captures belong to a campaign. '
                'Ask an administrator to start one, then pull down to refresh.',
          ),
        ),
      );
    }

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: <Widget>[
            Row(
              children: <Widget>[
                Expanded(
                  child: Text(
                    cycle.cycleName,
                    style: Theme.of(context).textTheme.titleMedium?.copyWith(
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
                StatusChip(
                  label: '${cycle.verifiedCount} / ${cycle.totalCount}',
                  color: AppColors.good,
                ),
              ],
            ),
            const SizedBox(height: 12),
            ClipRRect(
              borderRadius: BorderRadius.circular(999),
              child: LinearProgressIndicator(
                value: cycle.progress,
                minHeight: 6,
                backgroundColor: AppColors.line,
                valueColor: const AlwaysStoppedAnimation<Color>(AppColors.good),
              ),
            ),
            const SizedBox(height: 12),
            Text(
              <String>[
                if (user != null) 'Verifying as $user',
                '${controller.assets.length} asset(s) available offline',
              ].join(' · '),
              style: Theme.of(
                context,
              ).textTheme.bodySmall?.copyWith(color: AppColors.muted),
            ),
          ],
        ),
      ),
    );
  }
}

class _QueueCard extends StatelessWidget {
  const _QueueCard({required this.controller});

  final VerificationController controller;

  @override
  Widget build(BuildContext context) {
    final int total = controller.captures.length;
    final int pending = controller.pendingCount;

    return Card(
      child: InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: () => Navigator.of(context).push(
          MaterialPageRoute<void>(builder: (_) => const QueueScreen()),
        ),
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Row(
            children: <Widget>[
              Icon(
                pending > 0
                    ? Icons.cloud_upload_outlined
                    : Icons.check_circle_outline,
                color: pending > 0 ? AppColors.repair : AppColors.good,
              ),
              const SizedBox(width: 14),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: <Widget>[
                    Text(
                      pending > 0
                          ? '$pending waiting to sync'
                          : 'Everything is synced',
                      style: Theme.of(context).textTheme.titleSmall?.copyWith(
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      '$total capture(s) on this device',
                      style: Theme.of(
                        context,
                      ).textTheme.bodySmall?.copyWith(color: AppColors.muted),
                    ),
                  ],
                ),
              ),
              const Icon(Icons.chevron_right, color: AppColors.muted),
            ],
          ),
        ),
      ),
    );
  }
}
