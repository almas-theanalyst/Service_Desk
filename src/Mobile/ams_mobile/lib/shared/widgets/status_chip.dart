import 'package:flutter/material.dart';

/// A small tinted label. The one way this app shows state.
///
/// Colour comes from the caller because the palette entry *is* the meaning:
/// condition colours are data, and the brand red is chrome. A chip that picked
/// its own colour from the theme would quietly make "Missing" look like a button.
class StatusChip extends StatelessWidget {
  /// Creates a chip.
  const StatusChip({required this.label, required this.color, this.icon, super.key});

  /// Text inside the chip.
  final String label;

  /// Tint. Also the text colour, at full strength against a 12% fill.
  final Color color;

  /// Optional leading glyph.
  final IconData? icon;

  @override
  Widget build(BuildContext context) => Container(
    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
    decoration: BoxDecoration(
      color: color.withValues(alpha: 0.12),
      borderRadius: BorderRadius.circular(999),
      border: Border.all(color: color.withValues(alpha: 0.35)),
    ),
    child: Row(
      mainAxisSize: MainAxisSize.min,
      children: <Widget>[
        if (icon != null) ...<Widget>[
          Icon(icon, size: 14, color: color),
          const SizedBox(width: 5),
        ],
        Text(
          label,
          style: TextStyle(
            color: color,
            fontSize: 12,
            fontWeight: FontWeight.w600,
          ),
        ),
      ],
    ),
  );
}
