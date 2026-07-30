import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../shared/theme/app_theme.dart';
import '../../../shared/widgets/empty_state.dart';
import '../../../shared/widgets/status_chip.dart';
import '../application/verification_controller.dart';
import '../domain/verification_asset.dart';

/// Pick an asset from the cycle roster when a scan matched nothing.
///
/// The escape hatch that keeps a bad label from costing a verification. The tag
/// may be damaged, printed for a different asset, or missing entirely — the
/// asset itself is still standing in front of the auditor, and it still has to
/// be recorded. The raw scan travels with whatever they pick, so the server sees
/// the discrepancy and flags it.
class AssetPickerScreen extends StatefulWidget {
  /// Creates the picker for [scannedValue].
  const AssetPickerScreen({required this.scannedValue, super.key});

  /// What the scanner read, shown at the top so the auditor can compare.
  final String scannedValue;

  @override
  State<AssetPickerScreen> createState() => _AssetPickerScreenState();
}

class _AssetPickerScreenState extends State<AssetPickerScreen> {
  final TextEditingController _search = TextEditingController();

  String _query = '';

  @override
  void dispose() {
    _search.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final List<VerificationAsset> assets = context
        .watch<VerificationController>()
        .assets
        .where((VerificationAsset asset) => asset.matchesSearch(_query))
        .toList();

    return Scaffold(
      appBar: AppBar(title: const Text('Which asset is this?')),
      body: SafeArea(
        child: Column(
          children: <Widget>[
            Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: <Widget>[
                  Container(
                    width: double.infinity,
                    padding: const EdgeInsets.all(12),
                    decoration: BoxDecoration(
                      color: AppColors.repair.withValues(alpha: 0.1),
                      borderRadius: BorderRadius.circular(10),
                      border: Border.all(
                        color: AppColors.repair.withValues(alpha: 0.35),
                      ),
                    ),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: <Widget>[
                        Text(
                          'That tag is not in this cycle',
                          style: Theme.of(context).textTheme.titleSmall
                              ?.copyWith(
                                fontWeight: FontWeight.w700,
                                color: AppColors.repair,
                              ),
                        ),
                        const SizedBox(height: 6),
                        Text(
                          widget.scannedValue,
                          style: AppTheme.mono(
                            size: 13,
                            color: AppColors.repair,
                          ),
                        ),
                        const SizedBox(height: 6),
                        Text(
                          'Pick the asset you are standing at. The scan is kept '
                          'with the verification and raised as a mismatch.',
                          style: Theme.of(context).textTheme.bodySmall,
                        ),
                      ],
                    ),
                  ),
                  const SizedBox(height: 14),
                  TextField(
                    controller: _search,
                    onChanged: (String value) => setState(() => _query = value),
                    decoration: const InputDecoration(
                      labelText: 'Search by number or name',
                      prefixIcon: Icon(Icons.search),
                    ),
                  ),
                ],
              ),
            ),
            Expanded(
              child: assets.isEmpty
                  ? const EmptyState(
                      icon: Icons.search_off,
                      title: 'No matching asset',
                      message:
                          'Nothing in this cycle matches that search. '
                          'The asset may sit outside your branches.',
                    )
                  : ListView.separated(
                      padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
                      itemCount: assets.length,
                      separatorBuilder: (_, _) => const SizedBox(height: 8),
                      itemBuilder: (BuildContext context, int index) =>
                          _AssetTile(
                            asset: assets[index],
                            onTap: () =>
                                Navigator.of(context).pop(assets[index]),
                          ),
                    ),
            ),
          ],
        ),
      ),
    );
  }
}

class _AssetTile extends StatelessWidget {
  const _AssetTile({required this.asset, required this.onTap});

  final VerificationAsset asset;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Card(
    child: InkWell(
      borderRadius: BorderRadius.circular(12),
      onTap: onTap,
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Row(
          children: <Widget>[
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: <Widget>[
                  Text(
                    asset.assetNumber,
                    style: AppTheme.mono(size: 14, weight: FontWeight.w700),
                  ),
                  const SizedBox(height: 2),
                  Text(
                    asset.assetName,
                    style: Theme.of(context).textTheme.bodyMedium,
                  ),
                  if (asset.locationName != null || asset.holderName != null)
                    Text(
                      <String>[
                        ?asset.locationName,
                        ?asset.holderName,
                      ].join(' · '),
                      style: Theme.of(
                        context,
                      ).textTheme.bodySmall?.copyWith(color: AppColors.muted),
                    ),
                ],
              ),
            ),
            if (asset.isVerified)
              const StatusChip(
                label: 'Verified',
                color: AppColors.good,
                icon: Icons.done_all,
              ),
          ],
        ),
      ),
    ),
  );
}
