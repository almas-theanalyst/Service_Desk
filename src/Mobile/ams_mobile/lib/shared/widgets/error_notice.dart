import 'package:flutter/material.dart';

import '../theme/app_theme.dart';

/// An inline failure message.
///
/// Inline rather than a snack bar for anything the user has to act on: a toast
/// that has already faded is indistinguishable from a form that silently did
/// nothing, and on a scan screen the user is usually looking at the asset rather
/// than the phone.
class ErrorNotice extends StatelessWidget {
  /// Creates the notice.
  const ErrorNotice(this.message, {this.icon = Icons.error_outline, super.key});

  /// What went wrong, in words the user can act on.
  final String message;

  /// Leading glyph.
  final IconData icon;

  @override
  Widget build(BuildContext context) => Container(
    padding: const EdgeInsets.all(12),
    decoration: BoxDecoration(
      color: AppColors.missing.withValues(alpha: 0.08),
      borderRadius: BorderRadius.circular(10),
      border: Border.all(color: AppColors.missing.withValues(alpha: 0.3)),
    ),
    child: Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: <Widget>[
        Icon(icon, size: 18, color: AppColors.missing),
        const SizedBox(width: 10),
        Expanded(
          child: Text(
            message,
            style: Theme.of(
              context,
            ).textTheme.bodySmall?.copyWith(color: AppColors.missing),
          ),
        ),
      ],
    ),
  );
}
