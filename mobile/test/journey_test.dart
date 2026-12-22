import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:wordos/core/api/api_providers.dart';
import 'package:wordos/core/api/server_revision.dart';
import 'package:wordos/core/api/wordos_api.dart';
import 'package:wordos/core/l10n/app_strings.dart';
import 'package:wordos/core/models/models.dart';
import 'package:wordos/features/journey/journey_art.dart';
import 'package:wordos/features/journey/journey_card.dart';
import 'package:wordos/features/journey/journey_screen.dart';
import 'package:wordos/features/journey/journey_text.dart';
import 'package:wordos/mock_backend/mock_wordos_api.dart';

import 'support/test_harness.dart';

/// The mock, reporting whatever journey a test is about.
class _JourneyApi extends MockWordOsApi {
  _JourneyApi({required super.tokenReader, super.onChanged})
    : super(latencyScale: 0);

  Map<String, dynamic>? page;
  int reads = 0;
  bool deaf = false;
  final List<String> told = [];

  @override
  Future<Journey> journey() async {
    reads++;
    return page == null ? await super.journey() : Journey.fromJson(page!);
  }

  @override
  Future<void> journeySeen(String asOf) async {
    if (deaf) throw const ApiException('NETWORK', 'Offline');
    told.add(asOf);
    // What the server does with it: nothing left to celebrate.
    page = {...?page, 'celebration': null};
  }
}

Map<String, dynamic> _name(String en) => {'ar': 'ع $en', 'en': en};

Map<String, dynamic> _rank(
  String key,
  int look, {
  bool reached = false,
  List<Map<String, dynamic>> asks = const [],
}) => {
  'key': key,
  'name': _name(key),
  'look': look,
  'color': '#3B9EDB',
  'xp': 50,
  'reached': reached,
  'reachedAt': reached ? '2026-12-20T10:00:00Z' : null,
  'requirements': asks,
};

Map<String, dynamic> _need(String metric, int value, int target) => {
  'metric': metric,
  'value': value,
  'target': target,
  'met': value >= target,
};

Map<String, dynamic> _gap(String metric, int value, int target) => {
  'metric': metric,
  'value': value,
  'target': target,
  'remaining': target - value,
};

Map<String, dynamic> _achievement(String key, {bool got = false}) => {
  'key': key,
  'category': 'WORD_COLLECTION',
  'title': _name(key),
  'description': _name('How to get $key'),
  'metric': 'WORDS_ADDED',
  'value': got ? 10 : 7,
  'target': 10,
  'xp': 15,
  'unlockedAt': got ? '2026-12-20T10:00:00Z' : null,
};

/// The server's own shape, so the parsing is under test with the drawing.
Map<String, dynamic> _json({
  Map<String, dynamic>? celebration,
  Map<String, dynamic>? next,
  bool enabled = true,
}) => {
  'enabled': enabled,
  'totals': {
    'wordsAdded': 17,
    'activeWords': 2,
    'skillsCompleted': 33,
    'learningDays': 6,
  },
  'week': {'days': 2, 'needed': 4, 'daysLeft': 3},
  'xp': {
    'total': 480,
    'thisWeek': 60,
    'rules': [
      {'reason': 'SKILL_PASSED', 'points': 10},
      {'reason': 'SOMETHING_NEW', 'points': 5},
    ],
    'recent': [
      {
        'reason': 'SKILL_PASSED',
        'name': null,
        'count': 3,
        'points': 60,
        'day': '2026-12-21',
        'campaign': 'WEEKEND',
      },
    ],
  },
  'avatar': {
    'current': 'Fledgling',
    'next': 'Reader',
    'progress': 0.4,
    'ranks': [
      _rank('Chick', 1, reached: true),
      _rank('Fledgling', 2, reached: true, asks: [_need('SKILLS_COMPLETED', 15, 15)]),
      _rank('Reader', 3, asks: [_need('ACTIVE_WORDS', 2, 3)]),
    ],
  },
  'shield': {
    'current': 'Bronze',
    'next': 'Silver',
    'progress': 0.7,
    'ranks': [
      _rank('Bronze', 1, reached: true, asks: [_need('WORDS_ADDED', 5, 5)]),
      _rank('Silver', 2, asks: [
        _need('WORDS_ADDED', 17, 20),
        _need('LEARNING_DAYS', 6, 6),
        _need('CONSISTENT_WEEKS', 0, 1),
        // From a server newer than this build.
        _need('MOON_LANDINGS', 0, 1),
      ]),
    ],
  },
  'achievements': {
    'unlocked': 1,
    'total': 2,
    'items': [_achievement('Five', got: true), _achievement('Ten')],
  },
  'nextMilestone':
      next ??
      {
        'kind': 'SHIELD',
        'key': 'Silver',
        'name': _name('Silver Shield'),
        'look': 2,
        'color': '#8E9BAE',
        'xp': 150,
        'share': 0.7,
        'gaps': [_gap('ACTIVE_WORDS', 2, 5)],
      },
  'upcoming': [
    {
      'kind': 'ACHIEVEMENT',
      'key': 'Listening Master',
      'name': _name('Listening Master'),
      'look': 0,
      'category': 'SKILL_MASTERY',
      'xp': 100,
      'share': 0.9,
      'gaps': [_gap('LISTENING_PASSED', 18, 20)],
    },
  ],
  'campaigns': [
    {
      'key': 'WEEKEND',
      'name': _name('Double weekend'),
      'multiplier': 2.0,
      'endsOn': '2026-12-26',
      'reasons': ['SKILL_PASSED'],
    },
  ],
  'celebration': celebration,
};

Map<String, dynamic> _news({
  bool first = false,
  int xp = 0,
  Map<String, dynamic>? shield,
  Map<String, dynamic>? avatar,
  List<Map<String, dynamic>> achievements = const [],
  String asOf = '2026-12-22T09:00:00.123456+00:00',
}) => {
  'asOf': asOf,
  'first': first,
  'xp': xp,
  'shield': shield,
  'avatar': avatar,
  'achievements': achievements,
};

/// My WordOS Journey (ADR-151).
///
/// What earns what belongs to the server and is tested there
/// (`RewardTests.cs`). Here: that the page draws what it was sent, says what is
/// next in words a learner can act on, and celebrates once, and never over a
/// lesson.
void main() {
  late _JourneyApi api;
  const en = AppStrings(Locale('en'));
  const ar = AppStrings(Locale('ar'));

  Future<void> boot(
    WidgetTester tester,
    Map<String, dynamic>? page, {
    Locale locale = const Locale('en'),
    Size size = const Size(1200, 2600),
  }) async {
    await bootApp(
      tester,
      locale: locale,
      surfaceSize: size,
      overrides: [
        wordOsApiProvider.overrideWith((ref) {
          final tokens = ref.watch(tokenStoreProvider);
          return api = _JourneyApi(
            tokenReader: () => tokens.token,
            onChanged: () => ref.read(serverRevisionProvider.notifier).bump(),
          )..page = page;
        }),
      ],
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byType(FilledButton).first);
    await tester.pumpAndSettle();
  }

  Future<void> open(WidgetTester tester) async {
    await tester.tap(find.byType(JourneyCard).first);
    await tester.pumpAndSettle();
    expect(find.byType(JourneyScreen), findsOneWidget);
  }

  Future<void> reach(WidgetTester tester, Finder what) async {
    await tester.scrollUntilVisible(what, 250,
        scrollable: find.byType(Scrollable).last);
    await tester.ensureVisible(what.first);
    await tester.pumpAndSettle();
  }

  testWidgets('the hub leads to it, with the one thing that comes next', (
    tester,
  ) async {
    await boot(tester, _json());

    expect(find.text('Fledgling · Bronze · 480 XP'), findsOneWidget);
    expect(
      find.text(
        'Take 3 more words to Active Vocabulary to unlock your Silver Shield.',
      ),
      findsOneWidget,
    );
    await open(tester);
  });

  testWidgets('every part is there, as it was sent', (tester) async {
    await boot(tester, _json());
    await open(tester);

    expect(find.text('Fledgling'), findsOneWidget);
    expect(find.text('Next: Reader'), findsOneWidget);
    expect(find.text('40%'), findsOneWidget);
    expect(find.text('Double weekend'), findsOneWidget);
    expect(find.text('Next milestone'), findsOneWidget);

    await reach(tester, find.text('What Silver needs'));
    expect(find.text('17 of 20'), findsOneWidget);
    expect(find.text('Learn on 2 more days this week.'), findsOneWidget);

    await reach(tester, find.text(en.skillsCompletedLabel));
    expect(find.text('17'), findsOneWidget);
    expect(find.text('33'), findsOneWidget);
    expect(find.text('1 of 2'), findsWidgets);

    await reach(tester, find.text('Listening Master'));
    expect(find.text('Pass Listening with 2 more words.'), findsOneWidget);

    await reach(tester, find.text('3 words passed a skill'));
    // The rule for one word, and the day's line for three.
    expect(find.text('+10 XP'), findsOneWidget);
    expect(find.text('+60 XP'), findsWidgets);
  });

  testWidgets('a badge says how it is earned', (tester) async {
    await boot(tester, _json());
    await open(tester);
    await reach(tester, find.text('Ten'));
    await tester.tap(find.text('Ten'));
    await tester.pumpAndSettle();

    expect(find.text('How to get Ten'), findsOneWidget);
    expect(find.text('7 of 10'), findsWidgets);
    expect(find.text('+15 XP'), findsOneWidget);
  });

  testWidgets('all the shields, and what each one takes', (tester) async {
    await boot(tester, _json());
    await open(tester);
    await reach(tester, find.text(en.allShields));
    await tester.tap(find.text(en.allShields));
    await tester.pumpAndSettle();

    expect(find.byType(ShieldArt), findsWidgets);
    expect(find.textContaining('Unlocked on'), findsOneWidget);
    expect(find.text('+50 XP'), findsOneWidget);
  });

  testWidgets('what is switched off is not drawn', (tester) async {
    await boot(tester, {
      ..._json(),
      'xp': null,
      'avatar': null,
      'achievements': null,
      'campaigns': const <Object>[],
    });
    // The shield stands in for the avatar on the card.
    expect(find.text('Bronze'), findsOneWidget);
    await open(tester);

    expect(find.byType(FalconAvatar), findsNothing);
    expect(find.text(en.xpHow, skipOffstage: false), findsNothing);
    expect(find.text(en.achievements, skipOffstage: false), findsNothing);
    expect(find.text(en.learningDays), findsWidgets);
  });

  testWidgets('switched off altogether, there is no way in', (tester) async {
    await boot(tester, {
      'enabled': false,
      'totals': <String, dynamic>{},
      'week': <String, dynamic>{},
    });
    expect(find.text(en.journeyTitle), findsNothing);
  });

  group('celebrating', () {
    testWidgets('a new shield rises from the old one, and once', (
      tester,
    ) async {
      final silver = _rank('Silver', 2, reached: true, asks: [_need('WORDS_ADDED', 20, 20)]);
      await boot(
        tester,
        _json(
          celebration: _news(
            xp: 165,
            shield: silver,
            achievements: [_achievement('Ten', got: true)],
          ),
        ),
      );

      expect(find.text(en.celebrateShield), findsOneWidget);
      // Told while it is showing: closing the app now must not bring it back.
      expect(api.told, ['2026-12-22T09:00:00.123456+00:00']);
      // One thing at a time, and the points with the last of them.
      expect(find.text('+165 XP'), findsNothing);
      await tester.tap(find.text(en.next));
      await tester.pumpAndSettle();
      expect(find.text(en.celebrateAchievements(1)), findsOneWidget);
      expect(find.text('+165 XP'), findsOneWidget);
      await tester.tap(find.text(en.continueLabel));
      await tester.pumpAndSettle();
      expect(find.text(en.celebrateAchievements(1)), findsNothing);

      // Back to the hub after looking around: nothing is shown again.
      await tester.tap(find.text(en.settings));
      await tester.pumpAndSettle();
      expect(find.byType(Dialog), findsNothing);
      expect(api.told, hasLength(1));
    });

    testWidgets('it leads to the journey', (tester) async {
      await boot(
        tester,
        _json(
          celebration: _news(avatar: _rank('Fledgling', 2, reached: true, asks: [_need('WORDS_ADDED', 1, 1)])),
        ),
      );
      expect(find.text(en.celebrateAvatar), findsOneWidget);
      await tester.tap(find.text(en.journeyOpen));
      await tester.pumpAndSettle();
      expect(find.byType(JourneyScreen), findsOneWidget);
    });

    testWidgets('points alone pass by', (tester) async {
      await boot(tester, _json());
      api.page = _json(celebration: _news(xp: 30));
      api.onChanged!();
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 600));

      expect(find.text('+30 XP'), findsOneWidget);
      expect(find.text(en.continueLabel), findsNothing);
      await tester.pumpAndSettle();
      expect(find.text('+30 XP'), findsNothing);
    });

    testWidgets('what came before the first look is one summary', (
      tester,
    ) async {
      await boot(
        tester,
        _json(
          celebration: _news(
            first: true,
            xp: 900,
            shield: _rank('Bronze', 1, reached: true),
            achievements: [
              for (var i = 0; i < 8; i++) _achievement('A$i', got: true),
            ],
          ),
        ),
      );
      expect(find.text(en.celebrateFirstTitle), findsOneWidget);
      expect(find.text('and 2 more'), findsOneWidget);
      expect(find.text(en.next), findsNothing);
      await tester.tap(find.text(en.continueLabel));
      await tester.pumpAndSettle();
      expect(find.text(en.celebrateFirstTitle), findsNothing);
    });

    testWidgets('never over what the learner is doing', (tester) async {
      await boot(tester, _json());
      final before = api.reads;
      await tester.tap(find.text(en.addWord));
      await tester.pumpAndSettle();

      // Answers go in, and rewards with them, while another page is up.
      api.page = _json(
        celebration: _news(achievements: [_achievement('Ten', got: true)]),
      );
      api.onChanged!();
      api.onChanged!();
      await tester.pumpAndSettle();
      expect(find.text(en.celebrateAchievements(1)), findsNothing);
      // Nor is the server asked to work it out after each of them.
      expect(api.reads, before);

      await tester.pageBack();
      await tester.pumpAndSettle();
      expect(find.text(en.celebrateAchievements(1)), findsOneWidget);
      expect(api.reads, before + 1);
    });

    testWidgets('one the server never heard of is not shown twice', (
      tester,
    ) async {
      await boot(tester, _json());
      api
        ..deaf = true
        ..page = _json(celebration: _news(xp: 30));
      api.onChanged!();
      await tester.pumpAndSettle();
      expect(api.told, isEmpty);

      // The next answer brings the same points and ten more. The first
      // celebration is delivered before anything else is shown.
      api
        ..deaf = false
        ..page = _json(celebration: _news(xp: 40, asOf: '2026-12-22T10:00:00Z'));
      api.onChanged!();
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 600));
      expect(api.told, ['2026-12-22T09:00:00.123456+00:00']);
      expect(find.text('+40 XP'), findsNothing);
      await tester.pumpAndSettle();
    });
  });

  group('what is still missing, in words', () {
    const week = JourneyWeek(days: 2, needed: 4, daysLeft: 3);
    String say(AppStrings s, String metric, int value, int target,
        {String kind = 'SHIELD', JourneyWeek at = week}) {
      final m = JourneyMilestone.fromJson({
        'kind': kind,
        'key': 'K',
        'name': {'ar': 'الدرع الفضي', 'en': 'Silver Shield'},
        'share': 0.5,
        'gaps': [_gap(metric, value, target)],
      });
      return milestoneInOneSentence(s, m, at)!;
    }

    test('English', () {
      expect(say(en, 'WORDS_ADDED', 0, 5), 'Add 5 words to unlock your Silver Shield.');
      expect(say(en, 'WORDS_ADDED', 4, 5), 'Add 1 more word to unlock your Silver Shield.');
      expect(say(en, 'CONSISTENT_WEEKS', 0, 1),
          'Learn on 2 more days this week to unlock your Silver Shield.');
      // Not enough of the week is left, so it is a week and not days.
      expect(
        say(en, 'CONSISTENT_WEEKS', 0, 1,
            at: const JourneyWeek(days: 1, needed: 4, daysLeft: 2)),
        'Finish 1 consistent week (4 learning days each) to unlock your Silver Shield.',
      );
    });

    test('Arabic, with its plurals', () {
      String words(int value, int target) => say(ar, 'ACTIVE_WORDS', value, target);
      expect(words(4, 5), 'أوصل كلمة أخرى إلى المفردات النشطة لتحصل على الدرع الفضي.');
      expect(words(3, 5), 'أوصل كلمتين إلى المفردات النشطة لتحصل على الدرع الفضي.');
      expect(words(2, 5), 'أوصل 3 كلمات أخرى إلى المفردات النشطة لتحصل على الدرع الفضي.');
      expect(words(0, 20), 'أوصل 20 كلمة إلى المفردات النشطة لتحصل على الدرع الفضي.');
      expect(say(ar, 'LEARNING_DAYS', 9, 10), 'تعلّم في يوم آخر لتحصل على الدرع الفضي.');
      expect(say(ar, 'CONSISTENT_WEEKS', 0, 1),
          'تعلّم في يومين هذا الأسبوع لتحصل على الدرع الفضي.');
      expect(say(ar, 'SKILLS_COMPLETED', 1, 100, kind: 'AVATAR'),
          'اجتز 99 مهارة أخرى لتصل إلى مرحلة «الدرع الفضي».');
    });

    test('too much for one sentence is not cut down to one', () {
      final m = JourneyMilestone.fromJson({
        'kind': 'SHIELD',
        'key': 'K',
        'name': _name('Gold'),
        'share': 0.2,
        'gaps': [
          _gap('WORDS_ADDED', 1, 5),
          _gap('LEARNING_DAYS', 1, 5),
          _gap('ACTIVE_WORDS', 1, 5),
        ],
      });
      expect(milestoneInOneSentence(en, m, week), isNull);
      expect(milestoneGaps(en, m, week), hasLength(3));
      // Nor is a part this build cannot name left out without a word.
      final unknown = JourneyMilestone.fromJson({
        'kind': 'SHIELD',
        'key': 'K',
        'name': _name('Gold'),
        'share': 0.2,
        'gaps': [_gap('WORDS_ADDED', 1, 5), _gap('MOON_LANDINGS', 0, 1)],
      });
      expect(milestoneInOneSentence(en, unknown, week), isNull);
    });
  });

  for (final (label, locale, theme, scale) in [
    ('Arabic, dark, small', const Locale('ar'), ThemeMode.dark, 1.0),
    ('Arabic, light, large text', const Locale('ar'), ThemeMode.light, 2.0),
    ('English, light, large text', const Locale('en'), ThemeMode.light, 2.0),
  ]) {
    testWidgets('nothing overflows: $label', (tester) async {
      tester.platformDispatcher.textScaleFactorTestValue = scale;
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
      tester.view.physicalSize = const Size(320, 568) * 3;
      tester.view.devicePixelRatio = 3;
      addTearDown(tester.view.reset);
      await bootApp(tester, locale: locale, themeMode: theme, overrides: [
        wordOsApiProvider.overrideWith((ref) {
          final tokens = ref.watch(tokenStoreProvider);
          return api = _JourneyApi(tokenReader: () => tokens.token)
            ..page = _json(
              celebration: _news(
                first: true,
                xp: 1200,
                achievements: [
                  for (var i = 0; i < 8; i++) _achievement('A$i', got: true),
                ],
              ),
            );
        }),
      ]);
      await tester.pumpAndSettle();
      await tester.ensureVisible(find.byType(FilledButton).first);
      await tester.tap(find.byType(FilledButton).first);
      await tester.pumpAndSettle();
      final s = locale.languageCode == 'ar' ? ar : en;
      await tester.ensureVisible(find.text(s.journeyOpen));
      await tester.pumpAndSettle();
      await tester.tap(find.text(s.journeyOpen));
      await tester.pumpAndSettle();
      expect(find.byType(JourneyScreen), findsOneWidget);
      for (var i = 0; i < 20; i++) {
        await tester.drag(find.byType(Scrollable).last, const Offset(0, -420));
        await tester.pumpAndSettle();
      }
      expect(find.text(s.xpRecent), findsOneWidget);
    });
  }
}
