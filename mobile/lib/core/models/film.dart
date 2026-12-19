import 'dart:convert';
import 'dart:typed_data';

import 'speech.dart';

/// The weekly film (ADR-146), `GET /api/daily-mission/film`.
///
/// Everything here is decided on the server (R1): which words, which places,
/// who says what, where each learner word sits in a line and when each word
/// is heard. The app only draws the symbols it is given and plays the audio.
class WeeklyFilm {
  const WeeklyFilm({
    required this.id,
    required this.title,
    required this.titleAr,
    required this.premiseAr,
    required this.level,
    required this.words,
    required this.cast,
    required this.scenes,
  });

  factory WeeklyFilm.fromJson(Map<String, dynamic> json) => WeeklyFilm(
      id: json['id'] as String? ?? '',
      title: json['title'] as String? ?? '',
      titleAr: json['titleAr'] as String? ?? '',
      premiseAr: json['premiseAr'] as String? ?? '',
      level: json['level'] as String? ?? '',
      words: _list(json['words']).map(FilmWord.fromJson).toList(),
      cast: _list(json['cast']).map(FilmCastMember.fromJson).toList(),
      scenes: _list(json['scenes']).map(FilmScene.fromJson).toList(),
    );

  final String id;
  final String title;
  final String titleAr;
  final String premiseAr;
  final String level;
  final List<FilmWord> words;
  final List<FilmCastMember> cast;
  final List<FilmScene> scenes;

  int get usedCount => words.where((w) => w.used).length;

  FilmCastMember? member(String id) {
    for (final c in cast) {
      if (c.id == id) return c;
    }
    return null;
  }

  FilmWord? word(String text) {
    final key = text.toLowerCase();
    for (final w in words) {
      if (w.text.toLowerCase() == key) return w;
    }
    return null;
  }
}

class FilmWord {
  const FilmWord({
    required this.text,
    required this.meaning,
    required this.partOfSpeech,
    required this.used,
  });

  factory FilmWord.fromJson(Map<String, dynamic> json) => FilmWord(
        text: json['text'] as String? ?? '',
        meaning: json['meaning'] as String? ?? '',
        partOfSpeech: json['partOfSpeech'] as String? ?? '',
        used: json['used'] as bool? ?? false,
      );

  final String text;
  final String meaning;
  final String partOfSpeech;

  /// Found in the dialogue by the server.
  final bool used;
}

class FilmCastMember {
  const FilmCastMember({
    required this.id,
    required this.role,
    required this.name,
    required this.variant,
  });

  factory FilmCastMember.fromJson(Map<String, dynamic> json) => FilmCastMember(
        id: json['id'] as String? ?? '',
        role: json['role'] as String? ?? 'boy',
        name: json['name'] as String? ?? '',
        variant: (json['variant'] as num?)?.toInt() ?? 0,
      );

  final String id;

  /// One of the drawable roles: father, mother, son, daughter, grandpa,
  /// grandma, boy, girl, doctor, teacher.
  final String role;
  final String name;

  /// Which of the role's colourings to draw, so two people never look alike.
  final int variant;
}

class FilmScene {
  const FilmScene({
    required this.place,
    required this.time,
    required this.castIds,
    required this.lines,
  });

  factory FilmScene.fromJson(Map<String, dynamic> json) => FilmScene(
        place: json['place'] as String? ?? 'living_room',
        time: json['time'] as String? ?? 'day',
        castIds: ((json['cast'] as List?) ?? const []).whereType<String>().toList(),
        lines: _list(json['lines']).map(FilmLine.fromJson).toList(),
      );

  final String place;

  /// day, evening or night.
  final String time;

  /// Who is on stage, in the order they stand.
  final List<String> castIds;
  final List<FilmLine> lines;
}

class FilmLine {
  const FilmLine({
    required this.speaker,
    required this.mood,
    required this.action,
    required this.text,
    required this.highlights,
    required this.audio,
    required this.durationMs,
    required this.words,
  });

  factory FilmLine.fromJson(Map<String, dynamic> json) {
    final audio = json['audio'] as String?;
    return FilmLine(
      speaker: json['speaker'] as String? ?? '',
      mood: json['mood'] as String? ?? 'neutral',
      action: json['action'] as String? ?? 'idle',
      text: json['text'] as String? ?? '',
      highlights: _list(json['highlights']).map(FilmHighlight.fromJson).toList(),
      audio: audio == null || audio.isEmpty ? null : base64Decode(audio),
      durationMs: (json['durationMs'] as num?)?.toInt() ?? 2000,
      words: _list(json['words']).map(SpokenWord.fromJson).toList(),
    );
  }

  final String speaker;
  final String mood;
  final String action;
  final String text;

  /// Where the learner's words are in [text].
  final List<FilmHighlight> highlights;

  /// MP3 in the character's voice, or null when no voice could say it — the
  /// line is then shown for [durationMs] in silence.
  final Uint8List? audio;
  final int durationMs;

  /// When each word of [text] is heard; empty without audio.
  final List<SpokenWord> words;
}

class FilmHighlight {
  const FilmHighlight({
    required this.charStart,
    required this.charEnd,
    required this.word,
  });

  factory FilmHighlight.fromJson(Map<String, dynamic> json) => FilmHighlight(
        charStart: (json['charStart'] as num?)?.toInt() ?? 0,
        charEnd: (json['charEnd'] as num?)?.toInt() ?? 0,
        word: json['word'] as String? ?? '',
      );

  final int charStart;
  final int charEnd;

  /// The learner's word as they added it, not as inflected in the line.
  final String word;
}

List<Map<String, dynamic>> _list(Object? value) => ((value as List?) ?? const [])
    .whereType<Map>()
    .map((e) => e.cast<String, dynamic>())
    .toList();
