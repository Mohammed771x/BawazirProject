import 'dart:async';
import 'dart:io';
import 'dart:math' as math;

import 'package:flutter/foundation.dart';
import 'package:just_audio/just_audio.dart';
import 'package:path_provider/path_provider.dart';

import '../../core/models/models.dart';

/// Where the film is.
enum FilmPhase { ready, title, playing, ended }

/// Plays a [WeeklyFilm]: one line after another, each in its own voice, with
/// the scene's title card between places.
///
/// There is no rule here, only timing — which line follows which, and how
/// long a pause is, were decided by the server's screenplay (R1). Pausing
/// stops the line; resuming says that line again from its start, which is
/// also what a learner who paused to think wants.
class FilmPlayerController extends ChangeNotifier {
  FilmPlayerController(this.film, {AudioPlayer? player, this.silent = false})
      : _player = silent ? null : (player ?? AudioPlayer()) {
    for (var s = 0; s < film.scenes.length; s++) {
      for (var l = 0; l < film.scenes[s].lines.length; l++) {
        _index.add((s, l));
      }
    }
  }

  final WeeklyFilm film;

  /// No audio at all — the widget tests, which have no audio plugin.
  final bool silent;
  final AudioPlayer? _player;

  /// (scene, line) for every line in order.
  final List<(int, int)> _index = [];
  final Map<int, String> _files = {};

  static const Duration titleCard = Duration(milliseconds: 1600);
  static const Duration gap = Duration(milliseconds: 380);

  FilmPhase phase = FilmPhase.ready;
  int position = 0;
  bool paused = false;
  bool _disposed = false;
  int _run = 0;
  final Stopwatch _lineClock = Stopwatch();
  final Stopwatch _filmClock = Stopwatch();

  int get lineCount => _index.length;
  FilmScene get scene => film.scenes[_index[position].$1];
  int get sceneIndex => _index[position].$1;
  FilmLine get line => scene.lines[_index[position].$2];

  /// Milliseconds into the current line, from the audio when there is some.
  int get lineMs {
    final p = _player;
    if (p != null && _files.containsKey(position) && p.playing) {
      return p.position.inMilliseconds;
    }
    return _lineClock.elapsedMilliseconds;
  }

  /// Seconds since the film began — for drifting clouds and breathing.
  double get clock => _filmClock.elapsedMilliseconds / 1000;

  /// Whether the line has started being said (not still on the title card).
  bool get speaking => phase == FilmPhase.playing && !paused;

  /// 0 … 1 across the whole film, for the progress bar.
  double get progress {
    if (lineCount == 0) return 0;
    if (phase == FilmPhase.ended) return 1;
    final within = phase == FilmPhase.playing
        ? (lineMs / math.max(1, line.durationMs)).clamp(0.0, 1.0)
        : 0.0;
    return ((position + within) / lineCount).clamp(0.0, 1.0);
  }

  /// How open the speaker's mouth is right now: shut between words, and a
  /// flap of roughly one syllable inside each — from the times the server
  /// measured in the audio.
  double get mouth {
    if (!speaking) return 0;
    final ms = lineMs;
    final words = line.words;
    if (words.isEmpty) {
      // No timings: a steady chatter for as long as the line lasts.
      if (ms > line.durationMs - 200) return 0;
      return 0.35 + 0.65 * math.sin(ms / 85).abs();
    }
    for (final w in words) {
      if (ms >= w.startMs && ms <= w.endMs) {
        final syllable = 170.0;
        final into = (ms - w.startMs) / syllable;
        return 0.25 + 0.75 * math.sin(into * math.pi).abs();
      }
    }
    return 0;
  }

  /// The character offset of the word being said, or -1.
  int get spokenTo {
    if (phase != FilmPhase.playing) return -1;
    final ms = lineMs;
    final words = line.words;
    if (words.isEmpty) {
      return (line.text.length * (ms / math.max(1, line.durationMs))).round().clamp(0, line.text.length);
    }
    var to = -1;
    for (final w in words) {
      if (w.startMs <= ms) to = w.charEnd;
    }
    return to;
  }

  /// Writes every line's audio to a file, so playing never waits on it.
  Future<void> prepare() async {
    if (silent) return;
    final dir = Directory('${(await getTemporaryDirectory()).path}/film/${film.id}');
    await dir.create(recursive: true);
    for (var i = 0; i < _index.length; i++) {
      final (s, l) = _index[i];
      final audio = film.scenes[s].lines[l].audio;
      if (audio == null) continue;
      final file = File('${dir.path}/$i.mp3');
      if (!await file.exists()) await file.writeAsBytes(audio, flush: true);
      _files[i] = file.path;
    }
  }

  void play() {
    if (phase == FilmPhase.ended) position = 0;
    paused = false;
    _filmClock.start();
    _playFrom(position, showTitle: phase == FilmPhase.ready || phase == FilmPhase.ended);
  }

  void pause() {
    _run++;
    paused = true;
    _player?.pause();
    _lineClock.stop();
    _notify();
  }

  void restart() {
    position = 0;
    phase = FilmPhase.ready;
    play();
  }

  void seekLine(int index) {
    position = index.clamp(0, lineCount - 1);
    paused = false;
    _playFrom(position, showTitle: false);
  }

  Future<void> _playFrom(int from, {required bool showTitle}) async {
    final run = ++_run;
    bool live() => run == _run && !_disposed;

    for (var i = from; i < _index.length; i++) {
      if (!live()) return;
      position = i;
      final sceneChanged = i > 0 && _index[i].$1 != _index[i - 1].$1;
      if ((i == from && showTitle) || (i != from && sceneChanged)) {
        phase = FilmPhase.title;
        _lineClock
          ..reset()
          ..start();
        _notify();
        await Future<void>.delayed(titleCard);
        if (!live()) return;
      }

      phase = FilmPhase.playing;
      _lineClock
        ..reset()
        ..start();
      _notify();

      final path = _files[i];
      final p = _player;
      if (p != null && path != null) {
        try {
          await p.setFilePath(path);
          if (!live()) return;
          final done = p.playerStateStream
              .firstWhere((s) => s.processingState == ProcessingState.completed);
          unawaited(p.play());
          await Future.any([
            done,
            Future<void>.delayed(Duration(milliseconds: line.durationMs + 1500)),
          ]);
        } catch (_) {
          await Future<void>.delayed(Duration(milliseconds: line.durationMs));
        }
      } else {
        await Future<void>.delayed(Duration(milliseconds: line.durationMs));
      }
      if (!live()) return;
      _lineClock.stop();
      await Future<void>.delayed(gap);
    }
    if (!live()) return;
    phase = FilmPhase.ended;
    _filmClock.stop();
    _notify();
  }

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    _run++;
    _player?.dispose();
    super.dispose();
  }
}
