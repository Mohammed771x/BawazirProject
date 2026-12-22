import 'package:flutter/material.dart';

/// The colours the falcon, the shields and the badges are drawn with
/// (ADR-151).
///
/// An illustration's own colours, the same in both themes, like the film's
/// (`FilmArt`). What a rank is *tinted* comes from the server.
class JourneyArt {
  const JourneyArt._();

  // ── The falcon ───────────────────────────────────────────────────────────
  static const line = Color(0xFF2B2A3A);
  static const eye = Color(0xFF211F2E);
  static const eyeRing = Color(0xFFF7C948);
  static const eyeLight = Color(0xFFFFFFFF);
  static const beak = Color(0xFF66728A);
  static const cere = Color(0xFFF7C948);
  static const feet = Color(0xFFF2A93B);
  static const cheek = Color(0x55FF8A7A);
  static const face = Color(0xFFFFFaf2);
  static const shadow = Color(0x22000000);

  /// Feathers of each look: back, belly, speckles.
  static const feathers = [
    (Color(0xFFE6DCCB), Color(0xFFFFF9EE), Color(0xFFE0D3BD)),
    (Color(0xFFB98A5E), Color(0xFFF8E8D0), Color(0xFFCFA67C)),
    (Color(0xFF5E7FA3), Color(0xFFF1F4F8), Color(0xFF93A9C2)),
    (Color(0xFF3B5586), Color(0xFFF3F1EA), Color(0xFF8C9BBB)),
    (Color(0xFF3A3A84), Color(0xFFFFF6DF), Color(0xFFD9B45A)),
  ];

  static const shell = Color(0xFFFFFDF7);
  static const shellShade = Color(0xFFE7DFCF);
  static const shellSpot = Color(0xFFCDE3DE);
  static const scarf = Color(0xFF1FA187);
  static const scarfDark = Color(0xFF167A66);
  static const strap = Color(0xFF8A5A3B);
  static const glasses = Color(0xFF3A2D55);
  static const lens = Color(0x33BFE6FF);
  static const book = Color(0xFFE4574F);
  static const bookDark = Color(0xFFB93F3A);
  static const page = Color(0xFFFFFFFF);
  static const pageLine = Color(0xFFB9C2D4);
  static const cap = Color(0xFF26263D);
  static const capTop = Color(0xFF3A3A5C);
  static const cape = Color(0xFFB03A5B);
  static const capeDark = Color(0xFF842844);
  static const royal = Color(0xFF7B3FC4);
  static const royalDark = Color(0xFF572A91);
  static const gold = Color(0xFFF6C343);
  static const goldDark = Color(0xFFD0941C);
  static const goldLight = Color(0xFFFFE9A6);
  static const ruby = Color(0xFFE5484D);
  static const sapphire = Color(0xFF3B82F6);
  static const emerald = Color(0xFF22B07D);
  static const spark = Color(0xFFFFF3C4);

  // ── Shields and badges ───────────────────────────────────────────────────
  static const lockedLight = Color(0xFFC9CDD8);
  static const lockedDark = Color(0xFF4A4F60);
  static const emblem = Color(0xFFFFFFFF);
  static const shine = Color(0x66FFFFFF);

  static const confetti = [
    Color(0xFF8A7CF0),
    Color(0xFF3B9EDB),
    Color(0xFF1FA187),
    Color(0xFFF6C343),
    Color(0xFFF43F5E),
  ];
}
