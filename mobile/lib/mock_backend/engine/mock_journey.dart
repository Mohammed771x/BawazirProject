import '../../core/models/models.dart';
import 'mock_engine.dart';

/// ⚠️ DISPOSABLE — enough of `RewardService` to draw the journey with
/// (ADR-151). What earns what, once and only once, is the server's and is
/// tested there. This reads the mock's words, prices a few things and never
/// celebrates: a test that wants a celebration brings its own.
Journey mockJourney(MockUser user, StudentProgress progress) {
  final v = progress.vocabulary;
  final active = v.active + v.archived;
  final skills = progress.skills.fold(0, (n, s) => n + s.completed);
  final days = progress.totals.learningDays;
  final values = {
    'WORDS_ADDED': v.added,
    'ACTIVE_WORDS': active,
    'SKILLS_COMPLETED': skills,
    'LEARNING_DAYS': days,
    'CONSISTENT_WEEKS': 0,
    for (final s in progress.skills) '${s.skill.wire}_PASSED': s.completed,
  };

  Map<String, dynamic> requires(String metric, int target) => {
    'metric': metric,
    'value': values[metric]!.clamp(0, target),
    'target': target,
    'met': values[metric]! >= target,
  };

  Map<String, dynamic> ladder(
    List<(String, String, String, int, String, int, Map<String, int>)> ranks,
  ) {
    final views = [
      for (final (key, ar, en, look, color, xp, asks) in ranks)
        {
          'key': key,
          'name': {'ar': ar, 'en': en},
          'look': look,
          'color': color,
          'xp': xp == 0 ? null : xp,
          'reached': asks.entries.every((e) => values[e.key]! >= e.value),
          'requirements': [for (final e in asks.entries) requires(e.key, e.value)],
        },
    ];
    final current = views.lastWhere(
      (r) => r['reached'] as bool,
      orElse: () => const {},
    );
    final next = views.where((r) => !(r['reached'] as bool)).firstOrNull;
    final asks = (next?['requirements'] as List?)?.cast<Map<String, dynamic>>();
    return {
      'current': current['key'],
      'next': next?['key'],
      'progress': asks == null
          ? null
          : asks.fold<double>(
                  0,
                  (n, r) => n + (r['value'] as int) / (r['target'] as int),
                ) /
                asks.length,
      'ranks': views,
    };
  }

  final shield = ladder([
    ('BRONZE', 'الدرع البرونزي', 'Bronze Shield', 1, '#B87333', 50,
        {'WORDS_ADDED': 5, 'SKILLS_COMPLETED': 10, 'LEARNING_DAYS': 3}),
    ('SILVER', 'الدرع الفضي', 'Silver Shield', 2, '#8E9BAE', 150,
        {'WORDS_ADDED': 20, 'ACTIVE_WORDS': 5, 'SKILLS_COMPLETED': 50, 'LEARNING_DAYS': 10, 'CONSISTENT_WEEKS': 1}),
    ('GOLD', 'الدرع الذهبي', 'Gold Shield', 3, '#E0A100', 400,
        {'WORDS_ADDED': 50, 'ACTIVE_WORDS': 20, 'SKILLS_COMPLETED': 160, 'LEARNING_DAYS': 30, 'CONSISTENT_WEEKS': 4}),
    ('PLATINUM', 'الدرع البلاتيني', 'Platinum Shield', 4, '#3FA7B5', 1000,
        {'WORDS_ADDED': 100, 'ACTIVE_WORDS': 50, 'SKILLS_COMPLETED': 350, 'LEARNING_DAYS': 60, 'CONSISTENT_WEEKS': 8}),
  ]);
  final avatar = ladder([
    ('BEGINNER', 'المبتدئ', 'Beginner', 1, '#8A7CF0', 0, const {}),
    ('DEVELOPING', 'الصاعد', 'Developing', 2, '#3B9EDB', 30,
        {'SKILLS_COMPLETED': 15, 'LEARNING_DAYS': 4}),
    ('ADVANCED', 'المتقدّم', 'Advanced', 3, '#1FA187', 100,
        {'ACTIVE_WORDS': 3, 'SKILLS_COMPLETED': 40, 'LEARNING_DAYS': 8}),
    ('EXPERT', 'الخبير', 'Expert', 4, '#D9822B', 300,
        {'ACTIVE_WORDS': 15, 'SKILLS_COMPLETED': 120, 'LEARNING_DAYS': 25}),
    ('MASTER', 'سيّد المفردات', 'Vocabulary Master', 5, '#E0A100', 1000,
        {'ACTIVE_WORDS': 75, 'SKILLS_COMPLETED': 450, 'LEARNING_DAYS': 50}),
  ]);

  Map<String, dynamic> achievement(
    String category,
    String metric,
    int target,
    String ar,
    String en,
    String howAr,
    String howEn,
  ) => {
    'key': '${metric}_$target',
    'category': category,
    'title': {'ar': ar, 'en': en},
    'description': {'ar': howAr, 'en': howEn},
    'metric': metric,
    'value': values[metric]!.clamp(0, target),
    'target': target,
    'xp': 20,
    'unlockedAt': values[metric]! >= target
        ? user.createdAt.toUtc().toIso8601String()
        : null,
  };
  final items = [
    for (final n in [5, 10, 20, 30, 50, 100])
      achievement('WORD_COLLECTION', 'WORDS_ADDED', n, '$n كلمات', '$n Words',
          'أضف $n كلمات إلى مفرداتك.', 'Add $n words to your vocabulary.'),
    for (final n in [1, 5, 10, 20])
      achievement('ACTIVE_VOCABULARY', 'ACTIVE_WORDS', n, '$n كلمات نشطة',
          '$n Active Words', 'أوصل $n كلمات إلى المفردات النشطة.',
          'Take $n words to Active Vocabulary.'),
    achievement('SKILL_MASTERY', 'READING_PASSED', 20, 'متقن القراءة',
        'Reading Master', 'اجتز مهارة القراءة في 20 كلمة.',
        'Pass Reading with 20 words.'),
    achievement('SKILL_MASTERY', 'LISTENING_PASSED', 20, 'متقن الاستماع',
        'Listening Master', 'اجتز مهارة الاستماع في 20 كلمة.',
        'Pass Listening with 20 words.'),
    achievement('CONSISTENCY', 'LEARNING_DAYS', 5, '5 أيام تعلّم',
        '5 Learning Days', 'أكمل نشاطًا تعليميًا في 5 أيام مختلفة.',
        'Finish a learning activity on 5 different days.'),
  ];

  final ahead = [
    for (final a in items)
      if (a['unlockedAt'] == null)
        {
          'kind': 'ACHIEVEMENT',
          'key': a['key'],
          'name': a['title'],
          'description': a['description'],
          'look': 0,
          'category': a['category'],
          'xp': a['xp'],
          'share': (a['value'] as int) / (a['target'] as int),
          'gaps': [
            {
              'metric': a['metric'],
              'value': a['value'],
              'target': a['target'],
              'remaining': (a['target'] as int) - (a['value'] as int),
            },
          ],
        },
  ]..sort((a, b) => (b['share'] as double).compareTo(a['share'] as double));

  final xp = skills * 10 + active * 50;
  return Journey.fromJson({
    'enabled': true,
    'totals': {
      'wordsAdded': v.added,
      'activeWords': active,
      'skillsCompleted': skills,
      'learningDays': days,
    },
    'week': {
      'days': progress.week.learningDays,
      'needed': 4,
      'daysLeft': 4,
    },
    'xp': {
      'total': xp,
      'thisWeek': progress.week.skillsCompleted * 10,
      'rules': [
        {'reason': 'SKILL_PASSED', 'points': 10},
        {'reason': 'WORD_ACTIVATED', 'points': 50},
        {'reason': 'DAILY_MISSION', 'points': 20},
        {'reason': 'WEEKLY_REVIEW', 'points': 30},
      ],
      'recent': const <Object>[],
    },
    'avatar': avatar,
    'shield': shield,
    'achievements': {
      'unlocked': items.where((a) => a['unlockedAt'] != null).length,
      'total': items.length,
      'items': items,
    },
    'nextMilestone': ahead.firstOrNull,
    'upcoming': ahead.skip(1).take(3).toList(),
    'campaigns': const <Object>[],
    'celebration': null,
  });
}
