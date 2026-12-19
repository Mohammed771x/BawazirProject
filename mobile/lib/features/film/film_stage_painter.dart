import 'dart:math' as math;

import 'package:flutter/material.dart';

import '../../core/models/models.dart';
import '../../core/theme/film_art_tokens.dart';

/// What one person on stage is doing in this frame.
class ActorPose {
  const ActorPose({
    required this.member,
    required this.mood,
    required this.action,
    required this.mouth,
    required this.speaking,
    required this.actionSeconds,
  });

  final FilmCastMember member;
  final String mood;
  final String action;

  /// 0 closed … 1 wide open.
  final double mouth;
  final bool speaking;

  /// Seconds since this pose began, so a wave waves and a nod nods.
  final double actionSeconds;
}

/// Draws one frame of the film: the place, then the people.
///
/// The film's whole visual vocabulary lives here: the server names a place,
/// a role, a mood and a gesture, and this turns the names into shapes. No
/// image is generated or downloaded — a new place is a new `_draw…` method.
class FilmStagePainter extends CustomPainter {
  FilmStagePainter({
    required this.place,
    required this.time,
    required this.actors,
    required this.clock,
    required this.cameraX,
    required this.zoom,
  });

  final String place;
  final String time;
  final List<ActorPose> actors;

  /// Seconds since the film started — clouds drift and people breathe.
  final double clock;

  /// Where the camera looks, 0 … 1 across the stage.
  final double cameraX;
  final double zoom;

  /// The stage is drawn on a fixed 1600 × 1000 board and scaled to fit.
  static const double boardW = 1600;
  static const double boardH = 1000;
  static const double floorY = 800;

  @override
  void paint(Canvas canvas, Size size) {
    final scale = size.width / boardW;
    canvas.save();
    canvas.clipRect(Offset.zero & size);
    canvas.scale(scale);

    // The camera: a gentle push toward whoever is speaking.
    final focusX = cameraX * boardW;
    canvas.translate(focusX, boardH * 0.55);
    canvas.scale(zoom);
    canvas.translate(-focusX, -boardH * 0.55);

    _drawPlace(canvas);

    final count = actors.length;
    for (var i = 0; i < count; i++) {
      final x = boardW * (i + 1) / (count + 1);
      // Toward the others: the leftmost points right, the rightmost left.
      final toward = count == 1 ? 1.0 : (i < (count - 1) / 2 ? 1.0 : -1.0);
      _Actor(actors[i], x, floorY + 20, clock, toward).paint(canvas);
    }

    if (time == 'night' && _indoors) {
      canvas.drawRect(const Rect.fromLTWH(-200, -200, boardW + 400, boardH + 400),
          Paint()..color = FilmArt.nightTint);
    } else if (time == 'evening' && _indoors) {
      canvas.drawRect(const Rect.fromLTWH(-200, -200, boardW + 400, boardH + 400),
          Paint()..color = FilmArt.eveningTint);
    }
    canvas.restore();
  }

  bool get _indoors => !const {'garden', 'park', 'street'}.contains(place);

  // ── Places ────────────────────────────────────────────────────────────────

  void _drawPlace(Canvas canvas) {
    switch (place) {
      case 'kitchen':
        _kitchen(canvas);
      case 'garden':
        _garden(canvas);
      case 'park':
        _park(canvas);
      case 'classroom':
        _classroom(canvas);
      case 'clinic':
        _clinic(canvas);
      case 'street':
        _street(canvas);
      case 'cafe':
        _cafe(canvas);
      default:
        _livingRoom(canvas);
    }
  }

  static const _wide = Rect.fromLTWH(-200, -200, boardW + 400, boardH + 400);

  void _sky(Canvas canvas, Rect area) {
    final colors = switch (time) {
      'evening' => FilmArt.skyEvening,
      'night' => FilmArt.skyNight,
      _ => FilmArt.skyDay,
    };
    canvas.drawRect(
      area,
      Paint()
        ..shader = LinearGradient(
          begin: Alignment.topCenter,
          end: Alignment.bottomCenter,
          colors: colors,
        ).createShader(area),
    );
    if (time == 'night') {
      final star = Paint()..color = FilmArt.star;
      final r = math.Random(7);
      for (var i = 0; i < 40; i++) {
        final p = Offset(area.left + r.nextDouble() * area.width,
            area.top + r.nextDouble() * area.height * 0.7);
        final twinkle = 1.2 + math.sin(clock * 2 + i) * 0.8;
        canvas.drawCircle(p, twinkle, star);
      }
      canvas.drawCircle(Offset(area.left + area.width * 0.8, area.top + 150), 55,
          Paint()..color = FilmArt.moon);
    } else {
      canvas.drawCircle(
          Offset(area.left + area.width * 0.82, area.top + (time == 'evening' ? 330 : 160)),
          70,
          Paint()..color = FilmArt.sun);
      final cloud = Paint()..color = FilmArt.cloud.withValues(alpha: 0.9);
      for (var i = 0; i < 3; i++) {
        final x = (area.left + ((clock * 12 + i * 620) % (area.width + 400))) - 200;
        final y = area.top + 120 + i * 70.0;
        canvas.drawCircle(Offset(x, y), 38, cloud);
        canvas.drawCircle(Offset(x + 45, y - 15), 48, cloud);
        canvas.drawCircle(Offset(x + 95, y), 36, cloud);
        canvas.drawRRect(
            RRect.fromRectAndRadius(Rect.fromLTWH(x - 20, y, 150, 34), const Radius.circular(17)),
            cloud);
      }
    }
  }

  void _window(Canvas canvas, Rect r) {
    canvas.save();
    canvas.clipRRect(RRect.fromRectAndRadius(r, const Radius.circular(8)));
    _sky(canvas, r);
    canvas.restore();
    final frame = Paint()
      ..color = FilmArt.fence
      ..style = PaintingStyle.stroke
      ..strokeWidth = 14;
    canvas.drawRRect(RRect.fromRectAndRadius(r, const Radius.circular(8)), frame);
    canvas.drawLine(r.topCenter, r.bottomCenter, frame..strokeWidth = 8);
    canvas.drawLine(r.centerLeft, r.centerRight, frame);
  }

  void _floor(Canvas canvas, Color a, Color b) {
    canvas.drawRect(Rect.fromLTWH(-200, floorY - 60, boardW + 400, 600), Paint()..color = a);
    final line = Paint()
      ..color = b
      ..strokeWidth = 4;
    for (var x = -200.0; x < boardW + 200; x += 160) {
      canvas.drawLine(Offset(x, floorY - 60), Offset(x - 120, boardH + 200), line);
    }
  }

  void _kitchen(Canvas canvas) {
    canvas.drawRect(_wide, Paint()..color = FilmArt.kitchenWall);
    final tile = Paint()..color = FilmArt.tile;
    for (var x = 0.0; x < boardW; x += 70) {
      for (var y = 380.0; y < 540; y += 70) {
        if (((x + y) ~/ 70).isEven) canvas.drawRect(Rect.fromLTWH(x, y, 70, 70), tile);
      }
    }
    _window(canvas, const Rect.fromLTWH(620, 120, 360, 240));
    // Upper cabinets.
    final cab = Paint()..color = FilmArt.cabinet;
    for (final x in [120.0, 300.0, 1080.0, 1260.0]) {
      canvas.drawRRect(RRect.fromRectAndRadius(Rect.fromLTWH(x, 110, 160, 230), const Radius.circular(10)), cab);
      canvas.drawCircle(Offset(x + 140, 290), 7, Paint()..color = FilmArt.counter);
    }
    // Counter and fridge.
    canvas.drawRect(const Rect.fromLTWH(0, 540, 1450, 200), Paint()..color = FilmArt.counter);
    canvas.drawRect(const Rect.fromLTWH(0, 530, 1450, 24), Paint()..color = FilmArt.counterTop);
    canvas.drawRRect(RRect.fromRectAndRadius(const Rect.fromLTWH(1440, 260, 180, 480), const Radius.circular(16)),
        Paint()..color = FilmArt.fridge);
    canvas.drawLine(const Offset(1440, 430), const Offset(1620, 430), Paint()..color = FilmArt.coatShade..strokeWidth = 5);
    // A kettle and a plant on the counter.
    canvas.drawRRect(RRect.fromRectAndRadius(const Rect.fromLTWH(200, 470, 90, 62), const Radius.circular(22)),
        Paint()..color = FilmArt.shirts[1]);
    canvas.drawRect(const Rect.fromLTWH(1180, 480, 60, 52), Paint()..color = FilmArt.pot);
    canvas.drawCircle(const Offset(1210, 462), 40, Paint()..color = FilmArt.plant);
    _floor(canvas, FilmArt.floorWood, FilmArt.floorWoodDark);
  }

  void _livingRoom(Canvas canvas) {
    canvas.drawRect(_wide, Paint()..color = FilmArt.livingWall);
    _window(canvas, const Rect.fromLTWH(1080, 130, 340, 260));
    // A picture on the wall.
    canvas.drawRect(const Rect.fromLTWH(300, 150, 260, 180), Paint()..color = FilmArt.frame);
    canvas.drawRect(const Rect.fromLTWH(318, 168, 224, 144), Paint()..color = FilmArt.picture);
    final hill = Path()
      ..moveTo(318, 312)
      ..quadraticBezierTo(400, 230, 470, 290)
      ..quadraticBezierTo(510, 260, 542, 280)
      ..lineTo(542, 312)
      ..close();
    canvas.drawPath(hill, Paint()..color = FilmArt.leaves);
    // Sofa.
    canvas.drawRRect(RRect.fromRectAndRadius(const Rect.fromLTWH(180, 470, 640, 200), const Radius.circular(40)),
        Paint()..color = FilmArt.sofaDark);
    canvas.drawRRect(RRect.fromRectAndRadius(const Rect.fromLTWH(220, 560, 560, 120), const Radius.circular(30)),
        Paint()..color = FilmArt.sofa);
    // Lamp.
    canvas.drawRect(const Rect.fromLTWH(950, 420, 14, 320), Paint()..color = FilmArt.lampPost);
    final shade = Path()
      ..moveTo(900, 430)
      ..lineTo(1014, 430)
      ..lineTo(985, 340)
      ..lineTo(929, 340)
      ..close();
    canvas.drawPath(shade, Paint()..color = FilmArt.lamp);
    if (time != 'day') {
      canvas.drawCircle(const Offset(957, 430), 180,
          Paint()..color = FilmArt.lamp.withValues(alpha: 0.18));
    }
    _floor(canvas, FilmArt.floorWood, FilmArt.floorWoodDark);
    canvas.drawOval(const Rect.fromLTWH(380, 780, 840, 120), Paint()..color = FilmArt.rug);
  }

  void _garden(Canvas canvas) {
    _sky(canvas, const Rect.fromLTWH(-200, -200, boardW + 400, 900));
    canvas.drawRect(Rect.fromLTWH(-200, 560, boardW + 400, 700), Paint()..color = FilmArt.grass);
    // Fence.
    final fence = Paint()..color = FilmArt.fence;
    for (var x = -100.0; x < boardW + 100; x += 70) {
      final post = Path()
        ..moveTo(x, 640)
        ..lineTo(x, 470)
        ..lineTo(x + 22, 445)
        ..lineTo(x + 44, 470)
        ..lineTo(x + 44, 640)
        ..close();
      canvas.drawPath(post, fence);
    }
    canvas.drawRect(Rect.fromLTWH(-200, 500, boardW + 400, 22), fence);
    canvas.drawRect(Rect.fromLTWH(-200, 590, boardW + 400, 22), fence);
    _tree(canvas, 140, 640, 1.2);
    _tree(canvas, 1460, 650, 1.0);
    // Flower beds.
    final r = math.Random(3);
    for (var i = 0; i < 60; i++) {
      final x = r.nextDouble() * boardW;
      final y = 650 + r.nextDouble() * 110;
      final c = FilmArt.flowerColors[i % FilmArt.flowerColors.length];
      canvas.drawLine(Offset(x, y), Offset(x, y + 22), Paint()..color = FilmArt.grassDark..strokeWidth = 3);
      canvas.drawCircle(Offset(x, y), 9, Paint()..color = c);
    }
    // A stone path.
    final path = Paint()..color = FilmArt.path;
    for (var i = 0; i < 6; i++) {
      canvas.drawOval(Rect.fromCenter(center: Offset(800 + (i - 2.5) * 30, 820 + i * 34.0),
          width: 150 + i * 20.0, height: 36 + i * 4.0), path);
    }
  }

  void _park(Canvas canvas) {
    _sky(canvas, const Rect.fromLTWH(-200, -200, boardW + 400, 900));
    // Hills.
    final hills = Path()
      ..moveTo(-200, 600)
      ..quadraticBezierTo(300, 420, 800, 560)
      ..quadraticBezierTo(1250, 440, 1800, 580)
      ..lineTo(1800, 1200)
      ..lineTo(-200, 1200)
      ..close();
    canvas.drawPath(hills, Paint()..color = FilmArt.grassDark);
    canvas.drawRect(Rect.fromLTWH(-200, 640, boardW + 400, 700), Paint()..color = FilmArt.grass);
    _tree(canvas, 250, 650, 1.3);
    _tree(canvas, 1150, 610, 0.8);
    _tree(canvas, 1450, 660, 1.2);
    canvas.drawOval(const Rect.fromLTWH(500, 600, 420, 70), Paint()..color = FilmArt.pond);
    // Bench.
    final bench = Paint()..color = FilmArt.bench;
    canvas.drawRect(const Rect.fromLTWH(1180, 650, 260, 20), bench);
    canvas.drawRect(const Rect.fromLTWH(1180, 610, 260, 16), bench);
    canvas.drawRect(const Rect.fromLTWH(1195, 670, 14, 50), bench);
    canvas.drawRect(const Rect.fromLTWH(1410, 670, 14, 50), bench);
    final path = Path()
      ..moveTo(700, 700)
      ..quadraticBezierTo(780, 820, 600, 1000)
      ..lineTo(1000, 1000)
      ..quadraticBezierTo(960, 820, 900, 700)
      ..close();
    canvas.drawPath(path, Paint()..color = FilmArt.path);
  }

  void _street(Canvas canvas) {
    _sky(canvas, const Rect.fromLTWH(-200, -200, boardW + 400, 900));
    var x = -150.0;
    var i = 0;
    while (x < boardW + 150) {
      final w = 220.0 + (i % 3) * 40;
      final h = 340.0 + (i * 97 % 220);
      canvas.drawRect(Rect.fromLTWH(x, 640 - h, w, h),
          Paint()..color = FilmArt.buildings[i % FilmArt.buildings.length]);
      for (var wy = 640 - h + 40; wy < 600; wy += 80) {
        for (var wx = x + 30; wx < x + w - 50; wx += 70) {
          final lit = time != 'day' && ((wx + wy) ~/ 70) % 3 != 0;
          canvas.drawRect(Rect.fromLTWH(wx, wy, 40, 50),
              Paint()..color = lit ? FilmArt.windowLit : FilmArt.windowDark);
        }
      }
      x += w + 10;
      i++;
    }
    canvas.drawRect(Rect.fromLTWH(-200, 640, boardW + 400, 120), Paint()..color = FilmArt.pavement);
    canvas.drawRect(Rect.fromLTWH(-200, 760, boardW + 400, 500), Paint()..color = FilmArt.road);
    final dash = Paint()..color = FilmArt.roadLine;
    for (var d = -200.0; d < boardW + 200; d += 180) {
      canvas.drawRect(Rect.fromLTWH(d, 900, 100, 14), dash);
    }
    for (final lx in [200.0, 1400.0]) {
      canvas.drawRect(Rect.fromLTWH(lx, 360, 16, 330), Paint()..color = FilmArt.lampPost);
      canvas.drawCircle(Offset(lx + 8, 350), 26, Paint()..color = FilmArt.lamp);
      if (time != 'day') {
        canvas.drawCircle(Offset(lx + 8, 350), 120, Paint()..color = FilmArt.lamp.withValues(alpha: 0.2));
      }
    }
  }

  void _classroom(Canvas canvas) {
    canvas.drawRect(_wide, Paint()..color = FilmArt.classWall);
    canvas.drawRRect(RRect.fromRectAndRadius(const Rect.fromLTWH(330, 110, 940, 380), const Radius.circular(10)),
        Paint()..color = FilmArt.boardFrame);
    canvas.drawRect(const Rect.fromLTWH(350, 130, 900, 340), Paint()..color = FilmArt.board);
    final chalk = Paint()
      ..color = FilmArt.chalk
      ..strokeWidth = 5
      ..strokeCap = StrokeCap.round;
    canvas.drawLine(const Offset(420, 200), const Offset(760, 200), chalk);
    canvas.drawLine(const Offset(420, 260), const Offset(900, 260), chalk);
    canvas.drawLine(const Offset(420, 320), const Offset(680, 320), chalk);
    canvas.drawCircle(const Offset(1080, 270), 70, chalk..style = PaintingStyle.stroke);
    _window(canvas, const Rect.fromLTWH(1350, 150, 220, 300));
    _floor(canvas, FilmArt.floorWood, FilmArt.floorWoodDark);
    final desk = Paint()..color = FilmArt.desk;
    for (final x in [60.0, 1320.0]) {
      canvas.drawRect(Rect.fromLTWH(x, 620, 240, 26), desk);
      canvas.drawRect(Rect.fromLTWH(x + 20, 646, 18, 110), desk);
      canvas.drawRect(Rect.fromLTWH(x + 202, 646, 18, 110), desk);
    }
  }

  void _clinic(Canvas canvas) {
    canvas.drawRect(_wide, Paint()..color = FilmArt.clinicWall);
    _floor(canvas, FilmArt.clinicFloor, FilmArt.coatShade);
    // The sign of a clinic.
    final cross = Paint()..color = FilmArt.clinicCross;
    canvas.drawRect(const Rect.fromLTWH(760, 130, 80, 220), cross);
    canvas.drawRect(const Rect.fromLTWH(690, 200, 220, 80), cross);
    // Bed.
    canvas.drawRect(const Rect.fromLTWH(1080, 560, 480, 40), Paint()..color = FilmArt.bedFrame);
    canvas.drawRRect(RRect.fromRectAndRadius(const Rect.fromLTWH(1080, 520, 480, 50), const Radius.circular(14)),
        Paint()..color = FilmArt.bed);
    canvas.drawRect(const Rect.fromLTWH(1090, 600, 16, 150), Paint()..color = FilmArt.bedFrame);
    canvas.drawRect(const Rect.fromLTWH(1534, 600, 16, 150), Paint()..color = FilmArt.bedFrame);
    // Cabinet with jars.
    canvas.drawRect(const Rect.fromLTWH(80, 380, 260, 380), Paint()..color = FilmArt.coatShade);
    for (var i = 0; i < 3; i++) {
      canvas.drawRect(Rect.fromLTWH(100 + i * 80.0, 410, 50, 70),
          Paint()..color = FilmArt.shirts[i].withValues(alpha: 0.7));
    }
  }

  void _cafe(Canvas canvas) {
    canvas.drawRect(_wide, Paint()..color = FilmArt.cafeWall);
    canvas.drawRect(const Rect.fromLTWH(-200, 380, boardW + 400, 400), Paint()..color = FilmArt.cafeWallLight);
    _window(canvas, const Rect.fromLTWH(160, 120, 420, 240));
    // Hanging lamps.
    for (final x in [800.0, 1100.0, 1400.0]) {
      canvas.drawLine(Offset(x, -10), Offset(x, 180), Paint()..color = FilmArt.lampPost..strokeWidth = 4);
      final shade = Path()
        ..moveTo(x - 50, 230)
        ..lineTo(x + 50, 230)
        ..lineTo(x + 22, 180)
        ..lineTo(x - 22, 180)
        ..close();
      canvas.drawPath(shade, Paint()..color = FilmArt.lamp);
      canvas.drawCircle(Offset(x, 240), 110, Paint()..color = FilmArt.lamp.withValues(alpha: 0.12));
    }
    // Counter with cups.
    canvas.drawRect(const Rect.fromLTWH(950, 520, 700, 240), Paint()..color = FilmArt.cafeCounter);
    for (var i = 0; i < 4; i++) {
      canvas.drawRRect(RRect.fromRectAndRadius(Rect.fromLTWH(1000 + i * 120.0, 480, 54, 40), const Radius.circular(8)),
          Paint()..color = FilmArt.cup);
    }
    _floor(canvas, FilmArt.floorWoodDark, FilmArt.counter);
    final table = Paint()..color = FilmArt.cafeTable;
    canvas.drawOval(const Rect.fromLTWH(150, 600, 300, 50), table);
    canvas.drawRect(const Rect.fromLTWH(290, 640, 20, 120), table);
  }

  void _tree(Canvas canvas, double x, double ground, double s) {
    canvas.drawRect(Rect.fromLTWH(x - 18 * s, ground - 220 * s, 36 * s, 220 * s), Paint()..color = FilmArt.trunk);
    final sway = math.sin(clock * 0.8 + x) * 4;
    canvas.drawCircle(Offset(x + sway, ground - 300 * s), 120 * s, Paint()..color = FilmArt.leaves);
    canvas.drawCircle(Offset(x - 80 * s + sway, ground - 230 * s), 85 * s, Paint()..color = FilmArt.leaves);
    canvas.drawCircle(Offset(x + 85 * s + sway, ground - 240 * s), 80 * s, Paint()..color = FilmArt.leavesLight);
  }

  @override
  bool shouldRepaint(covariant FilmStagePainter old) => true;
}

// ── People ──────────────────────────────────────────────────────────────────

class _Actor {
  _Actor(this.pose, this.x, this.ground, this.clock, this.toward);

  final ActorPose pose;
  final double x;
  final double ground;
  final double clock;

  /// +1 when the others stand to the right, −1 when to the left.
  final double toward;

  String get role => pose.member.role;
  int get v => pose.member.variant + role.hashCode.abs();
  bool get child => const {'son', 'daughter', 'boy', 'girl'}.contains(role);
  bool get female => const {'mother', 'daughter', 'girl', 'grandma', 'teacher'}.contains(role);
  bool get old => role == 'grandpa' || role == 'grandma';

  Color get skin => FilmArt.skins[v % FilmArt.skins.length];
  Color get hair => old ? FilmArt.greyHair : FilmArt.hairs[(v ~/ 2) % FilmArt.hairs.length];
  /// By the cast position the server gave, so no two people in a film share
  /// a colour.
  Color get shirt => FilmArt.shirts[(pose.member.variant * 2 + 1) % FilmArt.shirts.length];
  Color get trousers => FilmArt.trousers[v % FilmArt.trousers.length];

  double get t => pose.actionSeconds;

  void paint(Canvas canvas) {
    final s = child ? 0.74 : (old ? 0.95 : 1.0);
    canvas.save();
    // The speaker rises a little with the rhythm of speech; everyone breathes.
    final bob = pose.speaking ? -math.sin(clock * 9) .abs() * 6 * pose.mouth : 0.0;
    final breathe = math.sin(clock * 1.6 + x) * 2;
    canvas.translate(x, ground + bob);
    canvas.scale(s);

    canvas.drawOval(Rect.fromCenter(center: const Offset(0, 0), width: 220, height: 34),
        Paint()..color = FilmArt.shadow);

    const hipY = -230.0;
    final shoulderY = -440.0 + breathe + (pose.action == 'shrug' ? -12 * _ease(t * 3) : 0);
    const shoulderX = 74.0;

    // Legs and shoes.
    final legPaint = Paint()..color = female ? skin : trousers;
    canvas.drawRRect(RRect.fromRectAndRadius(const Rect.fromLTWH(-56, hipY, 46, 222), const Radius.circular(14)), legPaint);
    canvas.drawRRect(RRect.fromRectAndRadius(const Rect.fromLTWH(10, hipY, 46, 222), const Radius.circular(14)), legPaint);
    final shoe = Paint()..color = FilmArt.shoe;
    canvas.drawOval(const Rect.fromLTWH(-70, -22, 70, 30), shoe);
    canvas.drawOval(const Rect.fromLTWH(0, -22, 70, 30), shoe);

    // Torso: a shirt, a dress, or a doctor's coat.
    final torso = Path();
    if (female) {
      torso
        ..moveTo(-shoulderX + 6, shoulderY)
        ..lineTo(shoulderX - 6, shoulderY)
        ..lineTo(shoulderX + 34, hipY + 70)
        ..lineTo(-shoulderX - 34, hipY + 70)
        ..close();
    } else {
      torso.addRRect(RRect.fromRectAndRadius(
          Rect.fromLTRB(-shoulderX, shoulderY, shoulderX, hipY + 10), const Radius.circular(36)));
    }
    canvas.drawPath(torso, Paint()..color = role == 'doctor' ? FilmArt.coat : shirt);
    if (role == 'doctor') {
      canvas.drawPath(
          Path()
            ..moveTo(-26, shoulderY)
            ..lineTo(0, shoulderY + 90)
            ..lineTo(26, shoulderY)
            ..close(),
          Paint()..color = shirt);
      final stetho = Paint()
        ..color = FilmArt.stethoscope
        ..style = PaintingStyle.stroke
        ..strokeWidth = 6;
      canvas.drawArc(Rect.fromCenter(center: Offset(0, shoulderY + 50), width: 90, height: 110), 0.2, 2.7, false, stetho);
      canvas.drawCircle(Offset(30, shoulderY + 112), 10, Paint()..color = FilmArt.stethoscope);
      canvas.drawLine(Offset(0, shoulderY), Offset(0, hipY + 10), Paint()..color = FilmArt.coatShade..strokeWidth = 4);
    }

    // Arms, behind or in front of the body depending on the gesture.
    final (left, right) = _arms();
    final crossed = pose.action == 'arms_crossed';
    if (!crossed) {
      _arm(canvas, Offset(-shoulderX + 10, shoulderY + 22), -1, left.$1, left.$2);
      _arm(canvas, Offset(shoulderX - 10, shoulderY + 22), 1, right.$1, right.$2);
    }

    _head(canvas, Offset(0, shoulderY - 78));

    if (crossed) {
      _arm(canvas, Offset(-shoulderX + 10, shoulderY + 22), -1, left.$1, left.$2);
      _arm(canvas, Offset(shoulderX - 10, shoulderY + 22), 1, right.$1, right.$2);
    }
    canvas.restore();
  }

  /// (upper, fore) angles for the left and right arms, in degrees from
  /// straight down, positive outward.
  ((double, double), (double, double)) _arms() {
    final idleSway = math.sin(clock * 1.4 + x) * 3;
    final idle = (8.0 + idleSway, 4.0 + idleSway);
    final e = _ease(t * 3.5);
    // The arm that points or waves is the one toward the others.
    final towardRight = toward > 0;
    (double, double) lerp((double, double) a, (double, double) b) =>
        (a.$1 + (b.$1 - a.$1) * e, a.$2 + (b.$2 - a.$2) * e);

    switch (pose.action) {
      case 'wave':
        final wave = (150.0, 130.0 + math.sin(t * 10) * 28);
        return towardRight ? (idle, lerp(idle, wave)) : (lerp(idle, wave), idle);
      case 'point':
        final point = (82.0, 92.0);
        return towardRight ? (idle, lerp(idle, point)) : (lerp(idle, point), idle);
      case 'think':
        final think = (-22.0, -172.0);
        return (idle, lerp(idle, think));
      case 'shrug':
        final shrug = (55.0, 140.0);
        return (lerp(idle, shrug), lerp(idle, shrug));
      case 'hands_up':
        final up = (155.0 + math.sin(t * 8) * 6, 170.0);
        return (lerp(idle, up), lerp(idle, up));
      case 'arms_crossed':
        final cross = (-12.0, -96.0);
        return (lerp(idle, cross), lerp(idle, cross));
      default:
        return (idle, idle);
    }
  }

  void _arm(Canvas canvas, Offset shoulder, double side, double upper, double fore) {
    Offset dir(double deg) {
      final r = deg * math.pi / 180;
      return Offset(side * math.sin(r), math.cos(r));
    }

    const len = 100.0;
    final elbow = shoulder + dir(upper) * len;
    final hand = elbow + dir(fore) * len;
    final sleeve = Paint()
      ..color = role == 'doctor' ? FilmArt.coat : (female ? skin : shirt)
      ..strokeWidth = 38
      ..strokeCap = StrokeCap.round;
    final forearm = Paint()
      ..color = skin
      ..strokeWidth = 32
      ..strokeCap = StrokeCap.round;
    canvas.drawLine(shoulder, elbow, sleeve);
    canvas.drawLine(elbow, hand, female || role == 'doctor' ? (forearm..color = role == 'doctor' ? FilmArt.coat : skin) : forearm);
    canvas.drawCircle(hand, 20, Paint()..color = skin);
  }

  void _head(Canvas canvas, Offset c) {
    canvas.save();
    // A nod is the head moving; thinking tilts it.
    var dy = 0.0;
    var tilt = 0.0;
    if (pose.action == 'nod') dy = math.sin(t * 9).abs() * 12 * (1 - _ease(t / 2.5));
    if (pose.action == 'think') tilt = -0.12 * _ease(t * 2);
    if (pose.mood == 'surprised') dy -= 6;
    canvas.translate(c.dx, c.dy + dy);
    canvas.rotate(tilt * toward);

    const r = 70.0;
    // Hair behind the head.
    final hairPaint = Paint()..color = hair;
    if (role == 'mother' || role == 'teacher') {
      canvas.drawRRect(RRect.fromRectAndRadius(const Rect.fromLTWH(-r - 8, -r + 10, 2 * r + 16, 150), const Radius.circular(50)), hairPaint);
    }
    if (role == 'daughter' || role == 'girl') {
      final swing = math.sin(clock * 2.2 + x) * 5;
      canvas.drawCircle(Offset(-r - 16, 10 + swing), 30, hairPaint);
      canvas.drawCircle(Offset(r + 16, 10 - swing), 30, hairPaint);
    }
    if (role == 'grandma') canvas.drawCircle(const Offset(0, -r - 14), 32, hairPaint);

    canvas.drawCircle(Offset.zero, r, Paint()..color = skin);
    // Ears.
    canvas.drawCircle(const Offset(-r + 2, 6), 14, Paint()..color = skin);
    canvas.drawCircle(const Offset(r - 2, 6), 14, Paint()..color = skin);

    // Hair on top.
    switch (role) {
      case 'grandpa':
        canvas.drawArc(const Rect.fromLTWH(-r - 4, -r + 6, 40, 70), 1.6, 2.6, false, hairPaint..style = PaintingStyle.stroke..strokeWidth = 16);
        canvas.drawArc(const Rect.fromLTWH(r - 36, -r + 6, 40, 70), -1.0, 2.6, false, hairPaint);
        hairPaint.style = PaintingStyle.fill;
      case 'son':
      case 'boy':
        // A cap of hair with a few tufts standing up from it.
        canvas.drawArc(Rect.fromCircle(center: const Offset(0, -10), radius: r + 2), math.pi, math.pi, true, hairPaint);
        for (var i = 0; i < 5; i++) {
          final px = -40.0 + i * 20;
          final tuft = Path()
            ..moveTo(px - 14, -r + 6)
            ..lineTo(px + 4, -r - 18 + (i.isOdd ? 6 : 0))
            ..lineTo(px + 14, -r + 6)
            ..close();
          canvas.drawPath(tuft, hairPaint);
        }
      default:
        canvas.drawArc(Rect.fromCircle(center: const Offset(0, -6), radius: r + 4), math.pi, math.pi, true, hairPaint);
        if (female) {
          canvas.drawOval(const Rect.fromLTWH(-r + 4, -r + 6, 80, 46), hairPaint);
        }
    }

    _face(canvas, r);
    canvas.restore();
  }

  void _face(Canvas canvas, double r) {
    final mood = pose.mood;
    final eye = Paint()..color = FilmArt.eye;
    // A blink every few seconds, at a different moment for each person.
    final phase = (clock + (v % 7) * 0.37) % 3.6;
    final blink = phase < 0.12 ? 0.15 : 1.0;
    final eyeH = (mood == 'surprised' ? 20.0 : 15.0) * blink;
    final look = toward * 4;
    canvas.drawOval(Rect.fromCenter(center: Offset(-25 + look, 2), width: 14, height: eyeH), eye);
    canvas.drawOval(Rect.fromCenter(center: Offset(25 + look, 2), width: 14, height: eyeH), eye);

    // Eyebrows carry most of the mood.
    final brow = Paint()
      ..color = old ? FilmArt.greyHair : FilmArt.hairs[(v ~/ 2) % FilmArt.hairs.length]
      ..strokeWidth = 6
      ..strokeCap = StrokeCap.round;
    final (inner, outer, lift) = switch (mood) {
      'angry' => (8.0, -6.0, 0.0),
      'sad' || 'worried' => (-8.0, 4.0, 0.0),
      'surprised' => (0.0, 0.0, -12.0),
      'excited' || 'happy' => (-2.0, 0.0, -4.0),
      _ => (0.0, 0.0, 0.0),
    };
    canvas.drawLine(Offset(-38, -22 + outer + lift), Offset(-14, -22 + inner + lift), brow);
    final rightLift = mood == 'thinking' ? -10.0 : 0.0;
    canvas.drawLine(Offset(14, -22 + inner + lift + rightLift), Offset(38, -22 + outer + lift + rightLift), brow);

    if (child || mood == 'happy' || mood == 'excited') {
      canvas.drawCircle(const Offset(-42, 26), 12, Paint()..color = FilmArt.cheek);
      canvas.drawCircle(const Offset(42, 26), 12, Paint()..color = FilmArt.cheek);
    }

    if (role == 'grandpa' || role == 'grandma' || role == 'teacher') {
      final g = Paint()
        ..color = FilmArt.glasses
        ..style = PaintingStyle.stroke
        ..strokeWidth = 4;
      canvas.drawCircle(const Offset(-25, 2), 18, g);
      canvas.drawCircle(const Offset(25, 2), 18, g);
      canvas.drawLine(const Offset(-7, 0), const Offset(7, 0), g);
    }

    final mouthPaint = Paint()..color = FilmArt.mouth;
    const my = 34.0;
    if (pose.speaking && pose.mouth > 0.05) {
      // Speaking: an open mouth, wider when the mood is bright.
      final w = (mood == 'happy' || mood == 'excited') ? 34.0 : 28.0;
      final h = 6 + 24 * pose.mouth;
      final rect = Rect.fromCenter(center: Offset(0, my + h / 4), width: w, height: h);
      canvas.drawOval(rect, mouthPaint);
      if (h > 16) {
        canvas.drawOval(Rect.fromCenter(center: Offset(0, rect.bottom - h * 0.22), width: w * 0.55, height: h * 0.3),
            Paint()..color = FilmArt.tongue);
      }
    } else {
      final line = Paint()
        ..color = FilmArt.mouth
        ..style = PaintingStyle.stroke
        ..strokeWidth = 6
        ..strokeCap = StrokeCap.round;
      switch (mood) {
        case 'happy' || 'excited':
          canvas.drawArc(Rect.fromCenter(center: const Offset(0, my - 8), width: 44, height: 30), 0.2, math.pi - 0.4, false, line);
        case 'sad':
          canvas.drawArc(Rect.fromCenter(center: const Offset(0, my + 12), width: 38, height: 24), math.pi + 0.3, math.pi - 0.6, false, line);
        case 'surprised':
          canvas.drawOval(Rect.fromCenter(center: const Offset(0, my + 2), width: 18, height: 22), mouthPaint);
        case 'angry':
          canvas.drawLine(const Offset(-16, my + 4), const Offset(16, my + 2), line);
        case 'worried':
          final p = Path()
            ..moveTo(-16, my + 4)
            ..quadraticBezierTo(-8, my - 2, 0, my + 4)
            ..quadraticBezierTo(8, my + 10, 16, my + 2);
          canvas.drawPath(p, line);
        case 'thinking':
          canvas.drawLine(Offset(-6 * toward, my + 4), Offset(16 * toward, my), line);
        default:
          canvas.drawArc(Rect.fromCenter(center: const Offset(0, my - 2), width: 32, height: 16), 0.3, math.pi - 0.6, false, line);
      }
    }
    if (role == 'grandpa') {
      canvas.drawOval(Rect.fromCenter(center: const Offset(0, my - 12), width: 56, height: 16), Paint()..color = FilmArt.greyHair);
    }
  }

  static double _ease(double t) {
    final c = t.clamp(0.0, 1.0);
    return 1 - math.pow(1 - c, 3).toDouble();
  }
}
