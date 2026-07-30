import 'package:flutter/material.dart';

import '../theme/app_theme.dart';

/// A label and a value, side by side.
///
/// [mono] switches the value to IBM Plex Mono. Use it for anything the auditor
/// reads off a physical label — asset numbers, serials, QR payloads, coordinates
/// — where a proportional font makes 1/l and 0/O indistinguishable at the exact
/// moment somebody is checking two strings match.
class DetailRow extends StatelessWidget {
  /// Creates a row.
  const DetailRow({
    required this.label,
    required this.value,
    this.mono = false,
    this.valueColor,
    super.key,
  });

  /// Left-hand caption.
  final String label;

  /// Right-hand value; an em dash is shown when it is null or blank.
  final String? value;

  /// True to render the value monospaced.
  final bool mono;

  /// Overrides the value colour, e.g. to flag a mismatch.
  final Color? valueColor;

  @override
  Widget build(BuildContext context) {
    final String text = (value == null || value!.trim().isEmpty)
        ? '—'
        : value!.trim();

    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 6),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: <Widget>[
          SizedBox(
            width: 120,
            child: Text(
              label,
              style: Theme.of(
                context,
              ).textTheme.bodySmall?.copyWith(color: AppColors.muted),
            ),
          ),
          Expanded(
            child: Text(
              text,
              style: mono
                  ? AppTheme.mono(color: valueColor ?? AppColors.ink)
                  : Theme.of(context).textTheme.bodyMedium?.copyWith(
                      color: valueColor ?? AppColors.ink,
                      fontWeight: FontWeight.w500,
                    ),
            ),
          ),
        ],
      ),
    );
  }
}
