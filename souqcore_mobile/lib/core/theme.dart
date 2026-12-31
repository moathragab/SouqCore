import 'package:material_ui/material_ui.dart';

class SouqColors {
  static const bgCanvas = Color(0xFFF7F5F0);
  static const bgSurface = Color(0xFFFFFFFF);
  static const bgSurfaceAlt = Color(0xFFF1EDE4);
  static const bgSand = Color(0xFFF3EFE8);
  static const inkPrimary = Color(0xFF171513);
  static const inkSecondary = Color(0xFF5C564E);
  static const inkMuted = Color(0xFF847D73);
  static const borderSubtle = Color(0xFFE5DFD3);
  static const borderStrong = Color(0xFFCFC6B6);
  static const brandPrimary = Color(0xFF144535);
  static const brandPrimaryHover = Color(0xFF0E3327);
  static const brandPrimarySoft = Color(0xFFE6F0EC);
  static const accentTerracotta = Color(0xFFD44720);
  static const accentTerracottaSoft = Color(0xFFFCECE7);
  static const statusSuccess = Color(0xFF157347);
  static const statusSuccessSoft = Color(0xFFE7F5EE);
  static const statusWarning = Color(0xFFA15C07);
  static const statusWarningSoft = Color(0xFFFEF4E6);
  static const statusDanger = Color(0xFFB42318);
  static const statusDangerSoft = Color(0xFFFEF0EF);
}

ThemeData buildSouqCoreTheme() {
  final base = ThemeData(
    useMaterial3: true,
    brightness: Brightness.light,
    scaffoldBackgroundColor: SouqColors.bgCanvas,
    colorScheme: const ColorScheme.light(
      primary: SouqColors.brandPrimary,
      onPrimary: Colors.white,
      secondary: SouqColors.accentTerracotta,
      onSecondary: Colors.white,
      surface: SouqColors.bgSurface,
      onSurface: SouqColors.inkPrimary,
      error: SouqColors.statusDanger,
      onError: Colors.white,
      outline: SouqColors.borderStrong,
    ),
  );

  return base.copyWith(
    appBarTheme: const AppBarTheme(
      backgroundColor: SouqColors.bgCanvas,
      foregroundColor: SouqColors.inkPrimary,
      elevation: 0,
      scrolledUnderElevation: 0.5,
      surfaceTintColor: Colors.transparent,
      centerTitle: false,
    ),
    cardTheme: CardThemeData(
      color: SouqColors.bgSurface,
      elevation: 0,
      margin: EdgeInsets.zero,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(16),
        side: const BorderSide(color: SouqColors.borderSubtle),
      ),
    ),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: SouqColors.bgSurface,
      contentPadding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
      border: OutlineInputBorder(
        borderRadius: BorderRadius.circular(10),
        borderSide: const BorderSide(color: SouqColors.borderStrong),
      ),
      enabledBorder: OutlineInputBorder(
        borderRadius: BorderRadius.circular(10),
        borderSide: const BorderSide(color: SouqColors.borderStrong),
      ),
      focusedBorder: OutlineInputBorder(
        borderRadius: BorderRadius.circular(10),
        borderSide: const BorderSide(color: SouqColors.brandPrimary, width: 1.5),
      ),
    ),
    elevatedButtonTheme: ElevatedButtonThemeData(
      style: ElevatedButton.styleFrom(
        backgroundColor: SouqColors.brandPrimary,
        foregroundColor: Colors.white,
        elevation: 0,
        padding: const EdgeInsets.symmetric(horizontal: 18, vertical: 12),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(999)),
        textStyle: const TextStyle(fontWeight: FontWeight.w600, fontSize: 14),
      ),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(
        foregroundColor: SouqColors.inkPrimary,
        backgroundColor: SouqColors.bgSurface,
        side: const BorderSide(color: SouqColors.borderStrong),
        padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 11),
        shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(999)),
        textStyle: const TextStyle(fontWeight: FontWeight.w600, fontSize: 14),
      ),
    ),
    navigationBarTheme: NavigationBarThemeData(
      backgroundColor: SouqColors.bgSurface,
      indicatorColor: SouqColors.brandPrimarySoft,
      iconTheme: WidgetStateProperty.resolveWith((states) {
        final selected = states.contains(WidgetState.selected);
        return IconThemeData(
          size: 22,
          color: selected ? SouqColors.brandPrimary : SouqColors.inkSecondary,
        );
      }),
      labelTextStyle: WidgetStateProperty.resolveWith((states) {
        final selected = states.contains(WidgetState.selected);
        return TextStyle(
          fontSize: 11.5,
          fontWeight: selected ? FontWeight.w700 : FontWeight.w500,
          color: selected ? SouqColors.brandPrimary : SouqColors.inkSecondary,
        );
      }),
    ),
    dividerTheme: const DividerThemeData(color: SouqColors.borderSubtle, thickness: 1),
    snackBarTheme: SnackBarThemeData(
      behavior: SnackBarBehavior.floating,
      backgroundColor: SouqColors.bgSurface,
      elevation: 4,
      insetPadding: const EdgeInsets.fromLTRB(16, 0, 16, 14),
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(14),
        side: const BorderSide(color: SouqColors.borderStrong),
      ),
      contentTextStyle: const TextStyle(
        color: SouqColors.inkPrimary,
        fontSize: 13.5,
        fontWeight: FontWeight.w600,
      ),
    ),
  );
}
