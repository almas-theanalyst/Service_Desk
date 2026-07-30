import 'package:flutter/material.dart';
import 'package:google_fonts/google_fonts.dart';

/// The AMS palette, matching `SKILL.md` §7 so the app and the web client are
/// recognisably the same product.
abstract final class AppColors {
  /// Brand red. Chrome only — app bar, primary action, focus, selection.
  ///
  /// Never used to mean "bad". Condition colours below carry that job, because a
  /// screen where the brand and the failure state are the same red teaches the
  /// auditor to stop reading it.
  static const Color brand = Color(0xFFC8102E);

  /// Primary text.
  static const Color ink = Color(0xFF191817);

  /// Secondary text and captions.
  static const Color muted = Color(0xFF8B857D);

  /// Hairlines and dividers.
  static const Color line = Color(0xFFEBE8E3);

  /// Page background.
  static const Color surface = Color(0xFFF7F5F2);

  /// Card and sheet background.
  static const Color card = Color(0xFFFFFFFF);

  /// Condition: Good, and every "synced" confirmation.
  static const Color good = Color(0xFF2E7D50);

  /// Condition: Repair, and every "needs attention" warning such as a QR mismatch.
  static const Color repair = Color(0xFFB4690E);

  /// Condition: Scrap.
  static const Color scrap = Color(0xFF6B5B95);

  /// Condition: Missing — the one place a hard red is data rather than chrome.
  static const Color missing = Color(0xFFA61B29);
}

/// Builds the single app theme.
abstract final class AppTheme {
  /// IBM Plex Sans for body text and IBM Plex Mono for asset numbers, serials and
  /// coordinates — the strings an auditor reads off a label character by
  /// character, where a proportional font makes 1/l and 0/O ambiguous.
  static ThemeData build() {
    final ColorScheme scheme =
        ColorScheme.fromSeed(
          seedColor: AppColors.brand,
          brightness: Brightness.light,
        ).copyWith(
          primary: AppColors.brand,
          onPrimary: Colors.white,
          surface: AppColors.card,
          onSurface: AppColors.ink,
          error: AppColors.missing,
        );

    final TextTheme text = GoogleFonts.ibmPlexSansTextTheme(
      ThemeData.light().textTheme,
    ).apply(bodyColor: AppColors.ink, displayColor: AppColors.ink);

    return ThemeData(
      useMaterial3: true,
      colorScheme: scheme,
      scaffoldBackgroundColor: AppColors.surface,
      textTheme: text,
      appBarTheme: AppBarTheme(
        backgroundColor: AppColors.brand,
        foregroundColor: Colors.white,
        elevation: 0,
        centerTitle: false,
        titleTextStyle: GoogleFonts.ibmPlexSans(
          fontSize: 18,
          fontWeight: FontWeight.w600,
          color: Colors.white,
        ),
      ),
      cardTheme: CardThemeData(
        color: AppColors.card,
        elevation: 0,
        margin: EdgeInsets.zero,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(12),
          side: const BorderSide(color: AppColors.line),
        ),
      ),
      dividerTheme: const DividerThemeData(
        color: AppColors.line,
        thickness: 1,
        space: 1,
      ),
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: AppColors.card,
        contentPadding: const EdgeInsets.symmetric(
          horizontal: 14,
          vertical: 14,
        ),
        border: _inputBorder(AppColors.line),
        enabledBorder: _inputBorder(AppColors.line),
        focusedBorder: _inputBorder(AppColors.brand, width: 2),
        errorBorder: _inputBorder(AppColors.missing),
        focusedErrorBorder: _inputBorder(AppColors.missing, width: 2),
        labelStyle: const TextStyle(color: AppColors.muted),
      ),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(
          backgroundColor: AppColors.brand,
          foregroundColor: Colors.white,
          minimumSize: const Size.fromHeight(52),
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(10),
          ),
          textStyle: GoogleFonts.ibmPlexSans(
            fontSize: 16,
            fontWeight: FontWeight.w600,
          ),
        ),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(
          foregroundColor: AppColors.ink,
          minimumSize: const Size.fromHeight(52),
          side: const BorderSide(color: AppColors.line),
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(10),
          ),
        ),
      ),
      snackBarTheme: const SnackBarThemeData(
        behavior: SnackBarBehavior.floating,
        backgroundColor: AppColors.ink,
      ),
    );
  }

  /// Monospaced style for asset numbers, serials, QR payloads and coordinates.
  static TextStyle mono({
    double size = 14,
    FontWeight weight = FontWeight.w500,
    Color color = AppColors.ink,
  }) => GoogleFonts.ibmPlexMono(
    fontSize: size,
    fontWeight: weight,
    color: color,
  );

  static OutlineInputBorder _inputBorder(Color color, {double width = 1}) =>
      OutlineInputBorder(
        borderRadius: BorderRadius.circular(10),
        borderSide: BorderSide(color: color, width: width),
      );
}
