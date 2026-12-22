import 'dart:math' as math;

import 'package:flutter/material.dart';

import '../../core/theme/journey_art_tokens.dart';

/// A shield, at one of five looks (ADR-151): richer with each rank, and tinted
/// the colour the server gives it.
///
///  1. plain  2. a star  3. laurels  4. a crown over them  5. set with gems
class ShieldPainter extends CustomPainter {
  const ShieldPainter({
    required this.look,
    required this.color,
    this.locked = false,
    this.shine = 0,
    this.dark = false,
  });

  final int look;
  final Color color;
  final bool locked;

  /// Where the light passing over it is, 0 to 1. Nothing at either end.
  final double shine;
  final bool dark;

  static const double _board = 200;

  Color _tone(double lightness) {
    final base = locked
        ? (dark ? JourneyArt.lockedDark : JourneyArt.lockedLight)
        : color;
    return lightness >= 0
        ? Color.lerp(base, JourneyArt.emblem, lightness)!
        : Color.lerp(base, JourneyArt.line, -lightness)!;
  }

  static Path _shield(double inset) {
    final i = inset;
    return Path()
      ..moveTo(100, 34 + i)
      ..cubicTo(116, 44 + i * 0.8, 134, 49 + i * 0.7, 152 - i, 50 + i * 0.7)
      ..cubicTo(155 - i, 98, 144 - i, 142 - i * 0.6, 100, 172 - i * 1.2)
      ..cubicTo(56 + i, 142 - i * 0.6, 45 + i, 98, 48 + i, 50 + i * 0.7)
      ..cubicTo(66, 49 + i * 0.7, 84, 44 + i * 0.8, 100, 34 + i)
      ..close();
  }

  @override
  void paint(Canvas canvas, Size size) {
    final scale = size.shortestSide / _board;
    canvas.save();
    canvas.translate(
      (size.width - _board * scale) / 2,
      (size.height - _board * scale) / 2,
    );
    canvas.scale(scale);

    if (look >= 3) _laurels(canvas);
    final outer = _shield(0);
    canvas.drawPath(
      outer.shift(const Offset(0, 4)),
      Paint()..color = JourneyArt.shadow,
    );
    canvas.drawPath(
      outer,
      Paint()
        ..shader = LinearGradient(
          begin: Alignment.topLeft,
          end: Alignment.bottomRight,
          colors: [_tone(0.55), _tone(-0.1), _tone(-0.4)],
        ).createShader(outer.getBounds()),
    );
    final inner = _shield(10);
    canvas.drawPath(
      inner,
      Paint()
        ..shader = LinearGradient(
          begin: Alignment.topCenter,
          end: Alignment.bottomCenter,
          colors: [_tone(0.18), _tone(-0.22)],
        ).createShader(inner.getBounds()),
    );
    // One half in the light, so it reads as metal and not as a sticker.
    canvas.save();
    canvas.clipPath(inner);
    canvas.drawRect(
      const Rect.fromLTWH(0, 0, 100, 200),
      Paint()..color = JourneyArt.emblem.withValues(alpha: 0.12),
    );
    canvas.restore();

    _emblem(canvas);
    if (look == 2) _star(canvas, const Offset(100, 66), 8);
    if (look >= 3) {
      _star(canvas, const Offset(100, 62), 8);
      _star(canvas, const Offset(78, 68), 5.5);
      _star(canvas, const Offset(122, 68), 5.5);
    }
    if (look >= 4) _crown(canvas);
    if (look >= 5) _gems(canvas);

    if (shine > 0 && shine < 1 && !locked) {
      canvas.save();
      canvas.clipPath(outer);
      final x = -40 + shine * 280;
      canvas.drawPath(
        Path()
          ..moveTo(x, 20)
          ..lineTo(x + 26, 20)
          ..lineTo(x - 30, 190)
          ..lineTo(x - 56, 190)
          ..close(),
        Paint()..color = JourneyArt.shine,
      );
      canvas.restore();
    }
    canvas.restore();
  }

  /// An open book under the W of WordOS.
  void _emblem(Canvas canvas) {
    final ink = Paint()
      ..color = JourneyArt.emblem.withValues(alpha: locked ? 0.55 : 0.95)
      ..style = PaintingStyle.stroke
      ..strokeWidth = 9
      ..strokeCap = StrokeCap.round
      ..strokeJoin = StrokeJoin.round;
    canvas.drawPath(
      Path()
        ..moveTo(76, 88)
        ..lineTo(87, 120)
        ..lineTo(100, 96)
        ..lineTo(113, 120)
        ..lineTo(124, 88),
      ink,
    );
    canvas.drawPath(
      Path()
        ..moveTo(80, 136)
        ..quadraticBezierTo(91, 132, 100, 139)
        ..quadraticBezierTo(109, 132, 120, 136),
      ink..strokeWidth = 5,
    );
  }

  void _star(Canvas canvas, Offset at, double r) {
    final p = Path();
    for (var i = 0; i < 10; i++) {
      final a = -math.pi / 2 + i * math.pi / 5;
      final d = i.isEven ? r : r * 0.45;
      final point = Offset(at.dx + d * math.cos(a), at.dy + d * math.sin(a));
      i == 0 ? p.moveTo(point.dx, point.dy) : p.lineTo(point.dx, point.dy);
    }
    canvas.drawPath(
      p..close(),
      Paint()..color = locked ? _tone(0.4) : JourneyArt.goldLight,
    );
  }

  void _laurels(Canvas canvas) {
    final leaf = Paint()..color = locked ? _tone(-0.1) : JourneyArt.goldDark;
    final light = Paint()..color = locked ? _tone(0.1) : JourneyArt.gold;
    for (final side in [-1.0, 1.0]) {
      canvas.save();
      canvas.translate(100, 108);
      canvas.scale(side, 1);
      for (var i = 0; i < 7; i++) {
        final a = 1.25 - i * 0.29;
        canvas.save();
        canvas.translate(70 * math.cos(a), 68 * math.sin(a));
        canvas.rotate(a - 0.9);
        canvas.drawOval(
          Rect.fromCenter(
            center: const Offset(5, 0),
            width: 12,
            height: 27 - i * 1.4,
          ),
          i.isEven ? leaf : light,
        );
        canvas.restore();
      }
      canvas.restore();
    }
  }

  void _crown(Canvas canvas) {
    final crown = Path()
      ..moveTo(78, 34)
      ..lineTo(72, 10)
      ..lineTo(87, 20)
      ..lineTo(100, 4)
      ..lineTo(113, 20)
      ..lineTo(128, 10)
      ..lineTo(122, 34)
      ..quadraticBezierTo(100, 40, 78, 34)
      ..close();
    canvas.drawPath(
      crown,
      Paint()..color = locked ? _tone(0.2) : JourneyArt.gold,
    );
    canvas.drawPath(
      crown,
      Paint()
        ..style = PaintingStyle.stroke
        ..strokeWidth = 2
        ..strokeJoin = StrokeJoin.round
        ..color = locked ? _tone(-0.2) : JourneyArt.goldDark,
    );
    if (locked) return;
    canvas.drawCircle(const Offset(100, 27), 4, Paint()..color = JourneyArt.ruby);
  }

  void _gems(Canvas canvas) {
    if (locked) return;
    for (final (x, y, c) in [
      (56.0, 60.0, JourneyArt.sapphire),
      (144.0, 60.0, JourneyArt.emerald),
      (100.0, 160.0, JourneyArt.ruby),
    ]) {
      canvas.drawPath(
        Path()
          ..moveTo(x, y - 8)
          ..lineTo(x + 7, y)
          ..lineTo(x, y + 8)
          ..lineTo(x - 7, y)
          ..close(),
        Paint()..color = c,
      );
    }
  }

  @override
  bool shouldRepaint(ShieldPainter old) =>
      old.look != look ||
      old.color != color ||
      old.locked != locked ||
      old.shine != shine ||
      old.dark != dark;
}
