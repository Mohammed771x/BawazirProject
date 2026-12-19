// Renders a few film frames to PNG for looking at the drawings — DEMO tool.
//   cd mobile && flutter test tool/render_film_frames.dart
// Writes ../.logs/film-frames/*.png. Not part of `flutter test` (tool/, ADR-057).
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:wordos/core/models/models.dart';
import 'package:wordos/features/film/film_stage_painter.dart';

Future<void> _render(String name, FilmStagePainter painter) async {
  final recorder = ui.PictureRecorder();
  final canvas = Canvas(recorder);
  const size = Size(800, 500);
  painter.paint(canvas, size);
  final image = await recorder.endRecording().toImage(800, 500);
  final bytes = await image.toByteData(format: ui.ImageByteFormat.png);
  final dir = Directory('../.logs/film-frames')..createSync(recursive: true);
  File('${dir.path}/$name.png').writeAsBytesSync(bytes!.buffer.asUint8List());
}

void main() {
  test('render', () async {
    const roles = [
      ['father', 'daughter', 'boy'],
      ['mother', 'son', 'grandma'],
      ['grandpa', 'doctor', 'girl'],
      ['teacher', 'boy', 'daughter'],
    ];
    const places = ['garden', 'kitchen', 'living_room', 'park', 'classroom', 'clinic', 'street', 'cafe'];
    const times = ['day', 'evening', 'night', 'day', 'day', 'day', 'evening', 'night'];
    const actions = ['wave', 'point', 'think', 'shrug', 'hands_up', 'arms_crossed', 'nod', 'idle'];
    const moods = ['happy', 'surprised', 'thinking', 'worried', 'excited', 'angry', 'sad', 'neutral'];
    for (var i = 0; i < places.length; i++) {
      final cast = roles[i % roles.length];
      await _render(
        '${i}_${places[i]}_${actions[i]}',
        FilmStagePainter(
          place: places[i],
          time: times[i],
          clock: 3.3 + i,
          cameraX: 0.5,
          zoom: 1,
          actors: [
            for (var j = 0; j < cast.length; j++)
              ActorPose(
                member: FilmCastMember(id: '$j', role: cast[j], name: '', variant: j),
                mood: j == 1 ? moods[i] : 'neutral',
                action: j == 1 ? actions[i] : 'idle',
                mouth: j == 1 ? 0.8 : 0,
                speaking: j == 1,
                actionSeconds: 1.2,
              ),
          ],
        ),
      );
    }
  });
}
