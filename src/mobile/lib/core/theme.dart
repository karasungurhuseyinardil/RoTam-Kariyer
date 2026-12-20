import 'package:flutter/material.dart';

abstract final class RoTamTheme {
  static const navy = Color(0xFF14243A);
  static const blue = Color(0xFF356AE6);
  static const teal = Color(0xFF24A89A);
  static const background = Color(0xFFF6F8FC);
  static ThemeData get light => ThemeData(
    useMaterial3: true,
    colorScheme: ColorScheme.fromSeed(seedColor: blue, primary: blue, secondary: teal),
    scaffoldBackgroundColor: background,
    appBarTheme: const AppBarTheme(backgroundColor: background, foregroundColor: navy),
    inputDecorationTheme: InputDecorationTheme(
      filled: true, fillColor: Colors.white,
      border: OutlineInputBorder(borderRadius: BorderRadius.circular(14)),
    ),
    cardTheme: CardThemeData(
      color: Colors.white, elevation: 0,
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(18),
        side: const BorderSide(color: Color(0xFFE5EAF1))),
    ),
  );
  static ThemeData get dark => ThemeData(useMaterial3: true,
    colorScheme: ColorScheme.fromSeed(seedColor: blue, brightness: Brightness.dark));
}
