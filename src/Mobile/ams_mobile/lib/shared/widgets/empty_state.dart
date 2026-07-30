import 'package:flutter/material.dart';

import '../theme/app_theme.dart';

/// What a screen shows when it has nothing to show.
///
/// Always names the next action. An empty screen with no instruction reads as a
/// failure, and an auditor standing in a warehouse cannot tell the difference
/// between "nothing here yet" and "this app is broken".
class EmptyState extends StatelessWidget {
  /// Creates an empty state.
  const EmptyState({
    required this.icon,
    required this.title,
    required this.message,
    this.action,
    super.key,
  });

  /// Large muted glyph.
  final IconData icon;

  /// One-line headline.
  final String title;

  /// Sentence explaining what to do next.
  final String message;

  /// Optional primary action.
  final Widget? action;

  @override
  Widget build(BuildContext context) => Center(
    child: Padding(
      padding: const EdgeInsets.all(32),
      child: Column(
        mainAxisAlignment: MainAxisAlignment.center,
        children: <Widget>[
          Icon(icon, size: 56, color: AppColors.muted),
          const SizedBox(height: 16),
          Text(
            title,
            textAlign: TextAlign.center,
            style: Theme.of(
              context,
            ).textTheme.titleMedium?.copyWith(fontWeight: FontWeight.w600),
          ),
          const SizedBox(height: 8),
          Text(
            message,
            textAlign: TextAlign.center,
            style: Theme.of(
              context,
            ).textTheme.bodyMedium?.copyWith(color: AppColors.muted),
          ),
          if (action != null) ...<Widget>[const SizedBox(height: 24), action!],
        ],
      ),
    ),
  );
}
