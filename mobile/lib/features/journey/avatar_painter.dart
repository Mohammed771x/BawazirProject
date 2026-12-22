import 'dart:math' as math;

import 'package:flutter/material.dart';

import '../../core/theme/journey_art_tokens.dart';

/// The learner's falcon (ADR-151), at one of its five looks.
///
/// Drawn and not a picture: it is sharp at every size, weighs nothing, and a
/// stage can blink, breathe and cross into the next one. The same bird each
/// time — the eyes, the face and the stance never change, so it is recognised
/// as it grows. What changes is its feathers and what it has earned:
///
///  1. a chick, still in its egg
///  2. a fledgling with a scarf and a satchel
///  3. a reader: glasses and an open book
///  4. a graduate: cap, cape and medal, wings opening
///  5. a crowned master with wings spread and letters around it
class AvatarPainter extends CustomPainter {
  const AvatarPainter({
    required this.look,
    required this.color,
    this.clock = 0,
    this.locked = false,
    this.backdrop = true,
  });

  final int look;

  /// The stage's own colour, for the light behind it.
  final Color color;

  /// Seconds. At 0 it stands still with its eyes open.
  final double clock;

  /// A stage still ahead is a shape, and not a spoiler.
  final bool locked;
  final bool backdrop;

  static const double _board = 200;

  (Color, Color, Color) get _coat => JourneyArt.feathers[look - 1];

  @override
  void paint(Canvas canvas, Size size) {
    final scale = size.shortestSide / _board;
    canvas.save();
    canvas.translate(
      (size.width - _board * scale) / 2,
      (size.height - _board * scale) / 2,
    );
    canvas.scale(scale);

    if (backdrop) _backdrop(canvas);
    if (locked) {
      // The bird alone, flattened to one tone.
      canvas.saveLayer(
        const Rect.fromLTWH(0, 0, _board, _board),
        Paint()
          ..colorFilter = ColorFilter.mode(
            color.withValues(alpha: 0.35),
            BlendMode.srcIn,
          ),
      );
      _bird(canvas);
      canvas.restore();
    } else {
      _bird(canvas);
      if (look == 5) _letters(canvas);
    }
    canvas.restore();
  }

  // ── Behind it ──────────────────────────────────────────────────────────────

  void _backdrop(Canvas canvas) {
    const c = Offset(100, 100);
    canvas.drawCircle(
      c,
      98,
      Paint()
        ..shader = RadialGradient(
          colors: [
            color.withValues(alpha: locked ? 0.10 : 0.42),
            color.withValues(alpha: locked ? 0.06 : 0.12),
          ],
        ).createShader(Rect.fromCircle(center: c, radius: 98)),
    );
    if (locked) return;

    if (look >= 4) {
      final rays = look == 5 ? 14 : 10;
      final ray = Paint()
        ..color = (look == 5 ? JourneyArt.gold : color).withValues(
          alpha: look == 5 ? 0.30 : 0.18,
        );
      canvas.save();
      canvas.clipPath(Path()..addOval(Rect.fromCircle(center: c, radius: 98)));
      canvas.translate(c.dx, c.dy);
      canvas.rotate(clock * 0.12);
      for (var i = 0; i < rays; i++) {
        canvas.rotate(2 * math.pi / rays);
        canvas.drawPath(
          Path()
            ..moveTo(0, 0)
            ..lineTo(-9, -110)
            ..lineTo(9, -110)
            ..close(),
          ray,
        );
      }
      canvas.restore();
    }

    if (look >= 3) {
      canvas.drawCircle(
        c,
        94,
        Paint()
          ..style = PaintingStyle.stroke
          ..strokeWidth = look == 5 ? 3 : 2
          ..color = (look == 5 ? JourneyArt.gold : color).withValues(
            alpha: 0.65,
          ),
      );
    }

    // More light with each stage.
    const spots = [
      Offset(34, 58),
      Offset(168, 74),
      Offset(156, 34),
      Offset(24, 112),
      Offset(178, 124),
      Offset(48, 26),
    ];
    for (var i = 0; i < math.min(spots.length, look + 1); i++) {
      final pulse = 0.75 + 0.25 * math.sin(clock * 2.2 + i * 1.7);
      _star(
        canvas,
        spots[i],
        (3.5 + (i.isEven ? 1.6 : 0)) * pulse,
        look == 1 ? color.withValues(alpha: 0.5) : JourneyArt.spark,
      );
    }
  }

  void _star(Canvas canvas, Offset at, double r, Color fill) {
    final p = Path()..moveTo(at.dx, at.dy - r * 1.7);
    for (var i = 1; i < 8; i++) {
      final a = -math.pi / 2 + i * math.pi / 4;
      final d = i.isEven ? r * 1.7 : r * 0.5;
      p.lineTo(at.dx + d * math.cos(a), at.dy + d * math.sin(a));
    }
    canvas.drawPath(p..close(), Paint()..color = fill);
  }

  void _letters(Canvas canvas) {
    const letters = ['A', 'W', 'B', 'S'];
    const colors = [
      JourneyArt.ruby,
      JourneyArt.sapphire,
      JourneyArt.emerald,
      JourneyArt.royal,
    ];
    for (var i = 0; i < letters.length; i++) {
      final a = clock * 0.5 - math.pi * 0.86 + i * math.pi * 0.24 * 2;
      final at = Offset(100 + 84 * math.cos(a), 104 + 80 * math.sin(a));
      canvas.drawCircle(
        at,
        11,
        Paint()..color = JourneyArt.page.withValues(alpha: 0.95),
      );
      canvas.drawCircle(
        at,
        11,
        Paint()
          ..style = PaintingStyle.stroke
          ..strokeWidth = 1.6
          ..color = colors[i],
      );
      final text = TextPainter(
        text: TextSpan(
          text: letters[i],
          style: TextStyle(
            color: colors[i],
            fontSize: 13,
            fontWeight: FontWeight.w900,
            height: 1,
          ),
        ),
        textDirection: TextDirection.ltr,
      )..layout();
      text.paint(canvas, at - Offset(text.width / 2, text.height / 2));
      text.dispose();
    }
  }

  // ── The bird ───────────────────────────────────────────────────────────────

  void _bird(Canvas canvas) {
    final breath = math.sin(clock * 2.4);
    if (look == 1) {
      _chick(canvas, breath);
      return;
    }

    canvas.drawOval(
      Rect.fromCenter(center: const Offset(100, 181), width: 84, height: 10),
      Paint()..color = JourneyArt.shadow,
    );
    _tail(canvas);
    if (look == 4) _cape(canvas, JourneyArt.cape, JourneyArt.capeDark, breath);
    if (look == 5) _cape(canvas, JourneyArt.royal, JourneyArt.royalDark, breath);
    _wings(canvas, breath);
    _feet(canvas);
    _body(canvas);
    if (look == 2) _satchel(canvas);
    if (look == 5) _collar(canvas);
    canvas.save();
    canvas.translate(0, breath * 1.1);
    _head(canvas, const Offset(100, 76), 38);
    if (look == 3) _glasses(canvas);
    if (look == 4) _graduationCap(canvas);
    if (look == 5) _crown(canvas);
    canvas.restore();
    if (look == 2) _scarf(canvas, breath);
    if (look == 3) _openBook(canvas, breath);
    if (look == 4) _medal(canvas);
  }

  Paint _fill(Color color) => Paint()..color = color;
  Paint _stroke(Color color, double width) => Paint()
    ..color = color
    ..style = PaintingStyle.stroke
    ..strokeWidth = width
    ..strokeCap = StrokeCap.round
    ..strokeJoin = StrokeJoin.round;

  void _tail(Canvas canvas) {
    final back = _coat.$1;
    canvas.drawPath(
      Path()
        ..moveTo(84, 156)
        ..lineTo(84, 190)
        ..lineTo(100, 194)
        ..lineTo(116, 190)
        ..lineTo(116, 156)
        ..close(),
      _fill(Color.lerp(back, JourneyArt.line, 0.25)!),
    );
  }

  void _wings(Canvas canvas, double breath) {
    // Folded, then half open, then spread: the older, the wider.
    final open = switch (look) {
      2 || 3 => 0.0,
      4 => 0.5,
      _ => 1.0,
    };
    final lift = open * breath * 0.04;
    for (final side in [-1.0, 1.0]) {
      canvas.save();
      canvas.translate(100 + side * 34, 112);
      canvas.scale(side, 1);
      canvas.rotate(-open * 0.95 - lift);
      final length = 50 + open * 14;
      final wing = Path()
        ..moveTo(-8, -8)
        ..cubicTo(14, -14, 24, 8, 20, length * 0.55)
        ..cubicTo(18, length * 0.8, 12, length * 0.95, 4, length)
        ..cubicTo(-4, length * 0.7, -10, length * 0.4, -8, -8)
        ..close();
      canvas.drawPath(wing, _fill(_coat.$1));
      final dark = Color.lerp(_coat.$1, JourneyArt.line, 0.28)!;
      for (var i = 0; i < 3; i++) {
        final y = length * (0.42 + i * 0.16);
        canvas.drawPath(
          Path()
            ..moveTo(2 - i * 1.0, y)
            ..quadraticBezierTo(10, y + 7, 18 - i * 3.0, y - 1),
          _stroke(look == 5 ? JourneyArt.gold : dark, 2.2),
        );
      }
      canvas.restore();
    }
  }

  void _feet(Canvas canvas) {
    for (final x in [86.0, 114.0]) {
      canvas.drawLine(
        Offset(x, 168),
        Offset(x, 178),
        _stroke(JourneyArt.feet, 5),
      );
      for (final toe in [-6.0, 0.0, 6.0]) {
        canvas.drawLine(
          Offset(x, 177),
          Offset(x + toe, 182),
          _stroke(JourneyArt.feet, 4),
        );
      }
    }
  }

  void _body(Canvas canvas) {
    canvas.drawOval(
      Rect.fromCenter(center: const Offset(100, 134), width: 82, height: 84),
      _fill(_coat.$1),
    );
    canvas.drawOval(
      Rect.fromCenter(center: const Offset(100, 140), width: 58, height: 68),
      _fill(_coat.$2),
    );
    final speck = _stroke(_coat.$3, 2.4);
    for (final (x, y) in [
      (88.0, 134.0),
      (100.0, 140.0),
      (112.0, 134.0),
      (92.0, 150.0),
      (108.0, 150.0),
      (100.0, 160.0),
    ]) {
      canvas.drawPath(
        Path()
          ..moveTo(x - 3.5, y - 2)
          ..quadraticBezierTo(x, y + 3.5, x + 3.5, y - 2),
        speck,
      );
    }
  }

  void _head(Canvas canvas, Offset c, double r) {
    canvas.save();
    canvas.translate(c.dx, c.dy);
    canvas.scale(r / 38);
    final back = _coat.$1;

    canvas.drawPath(
      // Flatter on top than a circle, fuller at the cheeks, and no tuft: a tuft
      // would make an owl of it.
      Path()
        ..moveTo(0, -36)
        ..cubicTo(26, -37, 40, -18, 40, 2)
        ..cubicTo(40, 26, 24, 37, 0, 37)
        ..cubicTo(-24, 37, -40, 26, -40, 2)
        ..cubicTo(-40, -18, -26, -37, 0, -36)
        ..close(),
      _fill(back),
    );
    // Pale from the eyes down: the dark cap above them, and the stripe that
    // falls from each, are what make it a falcon.
    canvas.drawPath(
      Path()
        ..moveTo(0, 0)
        ..cubicTo(-8, -7, -28, -4, -35, 5)
        ..cubicTo(-35, 24, -18, 34, 0, 34)
        ..cubicTo(18, 34, 35, 24, 35, 5)
        ..cubicTo(28, -4, 8, -7, 0, 0)
        ..close(),
      _fill(JourneyArt.face),
    );
    final stripe = look == 1
        ? _coat.$3
        : Color.lerp(back, JourneyArt.line, 0.45)!;
    for (final side in [-1.0, 1.0]) {
      canvas.drawPath(
        Path()
          ..moveTo(side * 12, 4)
          ..cubicTo(side * 13, 14, side * 14, 22, side * 19, 28)
          ..cubicTo(side * 24, 22, side * 26, 12, side * 26, 2)
          ..close(),
        _fill(stripe),
      );
      canvas.drawOval(
        Rect.fromCenter(center: Offset(side * 31, 14), width: 8, height: 6),
        _fill(JourneyArt.cheek),
      );
    }

    // One blink every four seconds or so.
    final beat = clock % 4.1;
    final lid = beat > 3.85 ? ((beat - 3.975).abs() / 0.125).clamp(0.1, 1.0) : 1.0;
    for (final side in [-1.0, 1.0]) {
      canvas.save();
      canvas.translate(side * 18, -2);
      canvas.scale(1, lid);
      canvas.drawOval(
        Rect.fromCenter(center: Offset.zero, width: 21, height: 22),
        _fill(JourneyArt.eyeRing),
      );
      canvas.drawOval(
        Rect.fromCenter(center: Offset.zero, width: 17.5, height: 18.5),
        _fill(JourneyArt.eye),
      );
      canvas.drawCircle(const Offset(-2.6, -3.4), 3.4, _fill(JourneyArt.eyeLight));
      canvas.drawCircle(
        const Offset(3, 3),
        1.6,
        _fill(JourneyArt.eyeLight.withValues(alpha: 0.8)),
      );
      canvas.restore();
      if (look > 1) {
        // The brow: keen, and still friendly.
        canvas.drawPath(
          Path()
            ..moveTo(side * 6, -8)
            ..quadraticBezierTo(side * 18, -19, side * 33, -13)
            ..quadraticBezierTo(side * 20, -13, side * 6, -8)
            ..close(),
          _fill(Color.lerp(back, JourneyArt.line, 0.45)!),
        );
      }
    }

    // The hooked beak, with its yellow base.
    final small = look == 1 ? 0.75 : 1.0;
    canvas.save();
    canvas.translate(0, 4);
    canvas.scale(small);
    canvas.drawPath(
      Path()
        ..moveTo(-10, 3)
        ..cubicTo(-7, -7, 7, -7, 10, 3)
        ..cubicTo(10, 12, 5, 17, 1, 25)
        ..quadraticBezierTo(-1, 26, -2, 23)
        ..cubicTo(-5, 17, -10, 12, -10, 3)
        ..close(),
      _fill(JourneyArt.beak),
    );
    canvas.drawPath(
      Path()
        ..moveTo(-10, 3)
        ..cubicTo(-7, -7, 7, -7, 10, 3)
        ..quadraticBezierTo(5, 7, 0, 6)
        ..quadraticBezierTo(-5, 7, -10, 3)
        ..close(),
      _fill(JourneyArt.cere),
    );
    for (final side in [-1.0, 1.0]) {
      canvas.drawCircle(Offset(side * 3.6, 1), 1.1, _fill(JourneyArt.goldDark));
    }
    canvas.restore();
    canvas.restore();
  }

  // ── 1 · In the egg ─────────────────────────────────────────────────────────

  void _chick(Canvas canvas, double breath) {
    canvas.drawOval(
      Rect.fromCenter(center: const Offset(100, 178), width: 92, height: 10),
      _fill(JourneyArt.shadow),
    );
    canvas.save();
    canvas.translate(0, breath * 1.6);
    canvas.drawOval(
      Rect.fromCenter(center: const Offset(100, 132), width: 66, height: 60),
      _fill(_coat.$1),
    );
    // Down, not feathers.
    for (var i = 0; i < 11; i++) {
      final a = math.pi + i * math.pi / 10;
      canvas.drawCircle(
        Offset(100 + 36 * math.cos(a), 92 + 33 * math.sin(a)),
        7,
        _fill(_coat.$1),
      );
    }
    _head(canvas, const Offset(100, 92), 38);
    // A piece of the shell it has not noticed.
    canvas.save();
    canvas.translate(110, 54);
    canvas.rotate(0.22);
    canvas.drawPath(
      Path()
        ..moveTo(-22, 6)
        ..cubicTo(-20, -18, 18, -20, 22, 4)
        ..lineTo(14, 10)
        ..lineTo(7, 3)
        ..lineTo(0, 10)
        ..lineTo(-8, 4)
        ..lineTo(-14, 11)
        ..close(),
      _fill(JourneyArt.shell),
    );
    canvas.drawCircle(const Offset(-6, -5), 3, _fill(JourneyArt.shellSpot));
    canvas.drawCircle(const Offset(8, -3), 2.2, _fill(JourneyArt.shellSpot));
    canvas.restore();
    canvas.restore();

    final egg = Path()
      ..moveTo(54, 134)
      ..lineTo(64, 126)
      ..lineTo(74, 138)
      ..lineTo(86, 127)
      ..lineTo(98, 140)
      ..lineTo(110, 127)
      ..lineTo(122, 138)
      ..lineTo(134, 126)
      ..lineTo(146, 134)
      ..cubicTo(148, 164, 128, 180, 100, 180)
      ..cubicTo(72, 180, 52, 164, 54, 134)
      ..close();
    canvas.drawPath(egg, _fill(JourneyArt.shell));
    canvas.save();
    canvas.clipPath(egg);
    canvas.drawOval(
      const Rect.fromLTWH(96, 118, 90, 84),
      _fill(JourneyArt.shellShade.withValues(alpha: 0.55)),
    );
    canvas.drawPath(egg, _fill(JourneyArt.shell.withValues(alpha: 0.2)));
    for (final (x, y, r) in [
      (74.0, 154.0, 6.0),
      (96.0, 166.0, 4.0),
      (118.0, 154.0, 5.0),
      (132.0, 146.0, 3.0),
      (88.0, 148.0, 3.0),
    ]) {
      canvas.drawCircle(Offset(x, y), r, _fill(JourneyArt.shellSpot));
    }
    canvas.restore();
  }

  // ── 2 · Scarf and satchel ──────────────────────────────────────────────────

  void _satchel(Canvas canvas) {
    canvas.drawPath(
      Path()
        ..moveTo(70, 112)
        ..quadraticBezierTo(98, 138, 128, 152),
      _stroke(JourneyArt.strap, 5),
    );
    final bag = RRect.fromRectAndRadius(
      const Rect.fromLTWH(116, 142, 34, 28),
      const Radius.circular(6),
    );
    canvas.drawRRect(bag, _fill(JourneyArt.strap));
    canvas.drawRRect(
      RRect.fromRectAndRadius(
        const Rect.fromLTWH(116, 142, 34, 14),
        const Radius.circular(6),
      ),
      _fill(Color.lerp(JourneyArt.strap, JourneyArt.eyeLight, 0.2)!),
    );
    canvas.drawCircle(const Offset(133, 156), 3, _fill(JourneyArt.gold));
  }

  void _scarf(Canvas canvas, double breath) {
    canvas.drawPath(
      Path()
        ..moveTo(78, 112)
        ..quadraticBezierTo(70 - breath, 128, 74 - breath * 2, 142)
        ..lineTo(88 - breath * 2, 140)
        ..quadraticBezierTo(86, 126, 92, 114)
        ..close(),
      _fill(JourneyArt.scarfDark),
    );
    canvas.drawPath(
      Path()
        ..moveTo(66, 102)
        ..quadraticBezierTo(100, 122, 134, 102)
        ..quadraticBezierTo(138, 112, 130, 116)
        ..quadraticBezierTo(100, 130, 70, 116)
        ..quadraticBezierTo(62, 110, 66, 102)
        ..close(),
      _fill(JourneyArt.scarf),
    );
  }

  // ── 3 · Glasses and a book ─────────────────────────────────────────────────

  void _glasses(Canvas canvas) {
    final rim = _stroke(JourneyArt.glasses, 3.4);
    for (final x in [82.0, 118.0]) {
      canvas.drawCircle(Offset(x, 74), 15, _fill(JourneyArt.lens));
      canvas.drawCircle(Offset(x, 74), 15, rim);
    }
    canvas.drawPath(
      Path()
        ..moveTo(97, 73)
        ..quadraticBezierTo(100, 69, 103, 73),
      rim,
    );
    canvas.drawLine(const Offset(67, 72), const Offset(61, 68), rim);
    canvas.drawLine(const Offset(133, 72), const Offset(139, 68), rim);
  }

  void _openBook(Canvas canvas, double breath) {
    canvas.save();
    canvas.translate(100, 146 + breath * 0.8);
    Path cover(double grow) => Path()
      ..moveTo(0, 6 + grow)
      ..quadraticBezierTo(-18, -4, -38 - grow, 2)
      ..lineTo(-38 - grow, -22 - grow)
      ..quadraticBezierTo(-18, -28 - grow, 0, -18 - grow)
      ..quadraticBezierTo(18, -28 - grow, 38 + grow, -22 - grow)
      ..lineTo(38 + grow, 2)
      ..quadraticBezierTo(18, -4, 0, 6 + grow)
      ..close();
    canvas.drawPath(cover(4), _fill(JourneyArt.book));
    canvas.drawPath(cover(0), _fill(JourneyArt.page));
    canvas.drawLine(
      const Offset(0, -18),
      const Offset(0, 8),
      _stroke(JourneyArt.bookDark, 2),
    );
    for (final side in [-1.0, 1.0]) {
      for (var i = 0; i < 3; i++) {
        canvas.drawLine(
          Offset(side * 7, -13.0 + i * 5.5),
          Offset(side * (i == 2 ? 22 : 31), -16.0 + i * 5.5),
          _stroke(JourneyArt.pageLine, 1.8),
        );
      }
      // The wings hold it.
      canvas.drawOval(
        Rect.fromCenter(center: Offset(side * 39, -4), width: 15, height: 20),
        _fill(_coat.$1),
      );
    }
    canvas.restore();
  }

  // ── 4 · The graduate ───────────────────────────────────────────────────────

  void _cape(Canvas canvas, Color color, Color dark, double breath) {
    final sway = breath * 2;
    canvas.drawPath(
      Path()
        ..moveTo(70, 102)
        ..cubicTo(52, 130, 46 - sway, 160, 44 - sway, 184)
        ..quadraticBezierTo(72, 176, 100, 186)
        ..quadraticBezierTo(128, 176, 156 + sway, 184)
        ..cubicTo(154 + sway, 160, 148, 130, 130, 102)
        ..close(),
      _fill(dark),
    );
    canvas.drawPath(
      Path()
        ..moveTo(72, 102)
        ..cubicTo(56, 130, 52 - sway, 156, 50 - sway, 178)
        ..quadraticBezierTo(74, 170, 100, 180)
        ..quadraticBezierTo(126, 170, 150 + sway, 178)
        ..cubicTo(148 + sway, 156, 144, 130, 128, 102)
        ..close(),
      _fill(color),
    );
  }

  void _graduationCap(Canvas canvas) {
    canvas.drawPath(
      Path()
        ..moveTo(74, 44)
        ..lineTo(74, 57)
        ..quadraticBezierTo(100, 66, 126, 57)
        ..lineTo(126, 44)
        ..close(),
      _fill(JourneyArt.cap),
    );
    canvas.drawPath(
      Path()
        ..moveTo(100, 22)
        ..lineTo(150, 40)
        ..lineTo(100, 58)
        ..lineTo(50, 40)
        ..close(),
      _fill(JourneyArt.capTop),
    );
    final swing = math.sin(clock * 1.8) * 3;
    canvas.drawPath(
      Path()
        ..moveTo(100, 40)
        ..lineTo(138, 44)
        ..quadraticBezierTo(140 + swing / 2, 54, 139 + swing, 64),
      _stroke(JourneyArt.gold, 2.4),
    );
    canvas.drawPath(
      Path()
        ..moveTo(136 + swing, 63)
        ..lineTo(142 + swing, 63)
        ..lineTo(144 + swing, 76)
        ..lineTo(134 + swing, 76)
        ..close(),
      _fill(JourneyArt.gold),
    );
    canvas.drawCircle(const Offset(100, 40), 3.4, _fill(JourneyArt.gold));
  }

  void _medal(Canvas canvas) {
    canvas.drawPath(
      Path()
        ..moveTo(82, 112)
        ..lineTo(100, 138)
        ..lineTo(118, 112),
      _stroke(JourneyArt.ruby, 5),
    );
    canvas.drawCircle(const Offset(100, 144), 12, _fill(JourneyArt.goldDark));
    canvas.drawCircle(const Offset(100, 144), 9.5, _fill(JourneyArt.gold));
    _star(canvas, const Offset(100, 144), 4.2, JourneyArt.goldLight);
  }

  // ── 5 · The master ─────────────────────────────────────────────────────────

  void _collar(Canvas canvas) {
    canvas.drawPath(
      Path()
        ..moveTo(66, 104)
        ..quadraticBezierTo(100, 126, 134, 104)
        ..quadraticBezierTo(134, 116, 126, 119)
        ..quadraticBezierTo(100, 134, 74, 119)
        ..quadraticBezierTo(66, 116, 66, 104)
        ..close(),
      _fill(JourneyArt.gold),
    );
    canvas.drawCircle(const Offset(100, 124), 7, _fill(JourneyArt.goldDark));
    canvas.drawCircle(const Offset(100, 124), 5, _fill(JourneyArt.ruby));
  }

  void _crown(Canvas canvas) {
    final crown = Path()
      ..moveTo(70, 52)
      ..lineTo(64, 24)
      ..lineTo(82, 36)
      ..lineTo(100, 14)
      ..lineTo(118, 36)
      ..lineTo(136, 24)
      ..lineTo(130, 52)
      ..quadraticBezierTo(100, 60, 70, 52)
      ..close();
    canvas.drawPath(crown, _fill(JourneyArt.gold));
    canvas.save();
    canvas.clipPath(crown);
    canvas.drawPath(
      Path()
        ..moveTo(66, 44)
        ..quadraticBezierTo(100, 52, 134, 44)
        ..lineTo(134, 62)
        ..lineTo(66, 62)
        ..close(),
      _fill(JourneyArt.goldDark),
    );
    canvas.restore();
    for (final (x, y, c) in [
      (64.0, 23.0, JourneyArt.sapphire),
      (100.0, 13.0, JourneyArt.ruby),
      (136.0, 23.0, JourneyArt.emerald),
    ]) {
      canvas.drawCircle(Offset(x, y), 4.6, _fill(c));
      canvas.drawCircle(
        Offset(x - 1.4, y - 1.4),
        1.4,
        _fill(JourneyArt.eyeLight.withValues(alpha: 0.8)),
      );
    }
    canvas.drawCircle(const Offset(100, 51), 3.6, _fill(JourneyArt.sapphire));
    canvas.drawCircle(const Offset(84, 49), 2.6, _fill(JourneyArt.ruby));
    canvas.drawCircle(const Offset(116, 49), 2.6, _fill(JourneyArt.emerald));
  }

  @override
  bool shouldRepaint(AvatarPainter old) =>
      old.look != look ||
      old.color != color ||
      old.clock != clock ||
      old.locked != locked ||
      old.backdrop != backdrop;
}
