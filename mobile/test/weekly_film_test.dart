import 'package:flutter_test/flutter_test.dart';
import 'package:wordos/core/models/models.dart';
import 'package:wordos/mock_backend/mock_film.dart';

/// The film document as the app reads it (ADR-146). The player is driven from
/// the mission in `daily_mission_test.dart`.
void main() {
  test('a film reads its words, its cast and its lines', () {
    final film = WeeklyFilm.fromJson(mockWeeklyFilmJson());
    expect(film.usedCount, 8);
    expect(film.words, hasLength(9));
    expect(film.word('PATH')?.meaning, 'طريق');
    for (final line in film.scenes.expand((s) => s.lines)) {
      expect(film.member(line.speaker), isNotNull);
      for (final h in line.highlights) {
        expect(h.charEnd, lessThanOrEqualTo(line.text.length));
        expect(film.word(h.word), isNotNull);
      }
    }
  });

  test('a line no voice could say is still a line', () {
    final line = FilmLine.fromJson(
        const {'speaker': 'c1', 'text': 'Hello.', 'durationMs': 900});
    expect(line.audio, isNull);
    expect(line.durationMs, 900);
    expect(line.words, isEmpty);
  });
}
