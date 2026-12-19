import 'package:flutter/painting.dart';

/// The weekly film's illustration colours — DEMO.
///
/// Kept apart from `app_tokens.dart` because these are paint for drawings,
/// not interface colours: a sofa and a sky have no place in the theme. Every
/// colour the film's painter uses is here, so the look is changed in one file.
class FilmArt {
  const FilmArt._();

  // ── People ───────────────────────────────────────────────────────────────
  static const skins = [
    Color(0xFFE8B48F),
    Color(0xFFC68A5E),
    Color(0xFF8D5A3B),
    Color(0xFFF1C9A5),
  ];
  static const hairs = [
    Color(0xFF2B1D16),
    Color(0xFF6B3E22),
    Color(0xFF1A1A1A),
    Color(0xFFB0702E),
  ];
  static const greyHair = Color(0xFFD8D8D8);
  static const shirts = [
    Color(0xFF3E7CB1),
    Color(0xFFE0645C),
    Color(0xFF4FA477),
    Color(0xFFF2B84B),
    Color(0xFF8C6BC8),
  ];
  static const trousers = [
    Color(0xFF34405A),
    Color(0xFF5A4636),
    Color(0xFF2F4F4F),
  ];
  static const shoe = Color(0xFF2A2A2A);
  static const coat = Color(0xFFF7F7F7);
  static const coatShade = Color(0xFFD9DEE3);
  static const eye = Color(0xFF1E1E1E);
  static const mouth = Color(0xFF7A2A2A);
  static const tongue = Color(0xFFD9686A);
  static const cheek = Color(0x55FF7A7A);
  static const glasses = Color(0xFF333333);
  static const shadow = Color(0x33000000);
  static const stethoscope = Color(0xFF3B3B3B);

  // ── Skies ────────────────────────────────────────────────────────────────
  static const skyDay = [Color(0xFF8FD3F4), Color(0xFFD6F0FF)];
  static const skyEvening = [Color(0xFFF4A261), Color(0xFFFFD6A5)];
  static const skyNight = [Color(0xFF14213D), Color(0xFF3A4E7A)];
  static const sun = Color(0xFFFFE08A);
  static const moon = Color(0xFFF5F3CE);
  static const star = Color(0xFFFFFFFF);
  static const cloud = Color(0xFFFFFFFF);

  /// Laid over a whole indoor scene at night or in the evening.
  static const eveningTint = Color(0x22FF8A3D);
  static const nightTint = Color(0x30101A3A);

  // ── Outdoors ─────────────────────────────────────────────────────────────
  static const grass = Color(0xFF7CC47F);
  static const grassDark = Color(0xFF5DA862);
  static const trunk = Color(0xFF7A5230);
  static const leaves = Color(0xFF3F9E5A);
  static const leavesLight = Color(0xFF5BBF73);
  static const fence = Color(0xFFF3E6D0);
  static const flowerColors = [
    Color(0xFFE85D75),
    Color(0xFFF7C948),
    Color(0xFFB57EDC),
    Color(0xFFFFFFFF),
  ];
  static const path = Color(0xFFD9C7A3);
  static const bench = Color(0xFF9A6B43);
  static const pond = Color(0xFF6FB7D9);
  static const road = Color(0xFF5B5F66);
  static const roadLine = Color(0xFFF2F2F2);
  static const pavement = Color(0xFFBFC3C9);
  static const buildings = [
    Color(0xFFE9C46A),
    Color(0xFFE76F51),
    Color(0xFF8AB17D),
    Color(0xFF7B9ACC),
  ];
  static const windowLit = Color(0xFFFFE9A8);
  static const windowDark = Color(0xFF5E7591);
  static const lampPost = Color(0xFF3D3D3D);

  // ── Indoors ──────────────────────────────────────────────────────────────
  static const kitchenWall = Color(0xFFFCEBD5);
  static const tile = Color(0xFFF4D9B8);
  static const counter = Color(0xFFB9825A);
  static const counterTop = Color(0xFFE8E2D6);
  static const cabinet = Color(0xFFD49A6A);
  static const fridge = Color(0xFFE6EEF2);
  static const livingWall = Color(0xFFE3EEDC);
  static const floorWood = Color(0xFFC79A6B);
  static const floorWoodDark = Color(0xFFB4865A);
  static const sofa = Color(0xFF5F7FB8);
  static const sofaDark = Color(0xFF4C6699);
  static const rug = Color(0xFFD96C6C);
  static const lamp = Color(0xFFF6D365);
  static const frame = Color(0xFF8A5A3B);
  static const picture = Color(0xFFA8D5BA);
  static const classWall = Color(0xFFF6F1DE);
  static const board = Color(0xFF2F5D50);
  static const boardFrame = Color(0xFF8B5E3C);
  static const chalk = Color(0xCCFFFFFF);
  static const desk = Color(0xFFC08A55);
  static const clinicWall = Color(0xFFE8F4F8);
  static const clinicFloor = Color(0xFFCFDDE3);
  static const clinicCross = Color(0xFFE05555);
  static const bed = Color(0xFFFFFFFF);
  static const bedFrame = Color(0xFF8FA9B6);
  static const cafeWall = Color(0xFF6D4C41);
  static const cafeWallLight = Color(0xFF8D6E63);
  static const cafeCounter = Color(0xFF3E2723);
  static const cafeTable = Color(0xFFD7B899);
  static const cup = Color(0xFFFFFFFF);
  static const plant = Color(0xFF4CAF50);
  static const pot = Color(0xFFC0694E);
}
