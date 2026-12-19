/// A canned weekly film for the mock backend (ADR-146).
///
/// Written by the real screenplay endpoint from the local demo learner's
/// words, then copied here. No audio: the player shows each line for its
/// estimated length, which is what it does with any line no voice could say.
Map<String, dynamic> mockWeeklyFilmJson() {
  Map<String, dynamic> line(String speaker, String mood, String action,
      String text, List<String> words) {
    final highlights = <Map<String, dynamic>>[];
    final lower = text.toLowerCase();
    for (final w in words) {
      final at = lower.indexOf(w.toLowerCase());
      if (at >= 0) {
        highlights.add({'charStart': at, 'charEnd': at + w.length, 'word': w});
      }
    }
    return {
      'speaker': speaker,
      'mood': mood,
      'action': action,
      'text': text,
      'highlights': highlights,
      'audio': null,
      'durationMs': 600 + text.split(' ').length * 380,
      'words': const [],
    };
  }

  return {
    'id': 'mock-film',
    'title': 'The Lost Garden Key',
    'titleAr': 'مفتاح الحديقة الضائع',
    'premiseAr': 'عائلة تبحث عن مفتاح الحديقة الضائع وتتعلم الصبر.',
    'level': 'B1',
    'words': [
      for (final w in const [
        ['path', 'طريق', true],
        ['tranquil', 'ساكن', true],
        ['serene', 'هادئ', true],
        ['waiting', 'انتظار', true],
        ['disciplined', 'منضبط', true],
        ['exhausting', 'مُرهق', true],
        ['unwavering', 'ثابت', true],
        ['depend', 'اعْتَمَدَ على', true],
        ['relentless', 'لا يلين', false],
      ])
        {'text': w[0], 'meaning': w[1], 'partOfSpeech': '', 'used': w[2]},
    ],
    'cast': [
      {'id': 'c1', 'role': 'father', 'name': 'John', 'variant': 0},
      {'id': 'c2', 'role': 'daughter', 'name': 'Lila', 'variant': 1},
      {'id': 'c3', 'role': 'boy', 'name': 'Mike', 'variant': 2},
    ],
    'scenes': [
      {
        'place': 'garden',
        'time': 'day',
        'cast': ['c1', 'c2', 'c3'],
        'lines': [
          line('c1', 'thinking', 'point', 'Let\'s follow the stone path to the roses.', ['path']),
          line('c2', 'happy', 'nod', 'It\'s so tranquil here this morning.', ['tranquil']),
          line('c1', 'worried', 'think', 'But where did we leave the garden key?', []),
          line('c3', 'thinking', 'shrug', 'I keep waiting for a clue, but nothing.', ['waiting']),
          line('c1', 'excited', 'hands_up', 'We must stay disciplined and keep looking.', ['disciplined']),
          line('c2', 'sad', 'arms_crossed', 'Searching everywhere is exhausting!', ['exhausting']),
        ],
      },
      {
        'place': 'living_room',
        'time': 'night',
        'cast': ['c1', 'c2', 'c3'],
        'lines': [
          line('c3', 'surprised', 'point', 'Look! The key was under the cushion!', []),
          line('c2', 'happy', 'wave', 'Your hope was unwavering, Mike.', ['unwavering']),
          line('c1', 'happy', 'nod', 'We depend on each other. Goodnight, serene garden.', ['depend', 'serene']),
        ],
      },
    ],
  };
}
