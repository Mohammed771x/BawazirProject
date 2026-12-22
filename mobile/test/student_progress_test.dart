import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:wordos/core/api/api_providers.dart';
import 'package:wordos/core/api/server_revision.dart';
import 'package:wordos/core/api/wordos_api.dart';
import 'package:wordos/core/l10n/app_strings.dart';
import 'package:wordos/core/models/models.dart';
import 'package:wordos/core/widgets/app_widgets.dart';
import 'package:wordos/features/progress/progress_charts.dart';
import 'package:wordos/features/progress/stage_words_screen.dart';
import 'package:wordos/features/words/word_detail_screen.dart';
import 'package:wordos/mock_backend/mock_wordos_api.dart';

import 'support/test_harness.dart';

/// The mock, reporting whatever progress a test is about.
class _ProgressApi extends MockWordOsApi {
  _ProgressApi({required super.tokenReader, super.onChanged})
    : super(latencyScale: 0);

  StudentProgress? page;
  bool down = false;
  final List<int> goals = [];
  int reads = 0;

  @override
  Future<StudentProgress> progress() async {
    reads++;
    if (down) {
      throw const ApiException('HTTP_500', 'Request failed.', statusCode: 500);
    }
    return page ?? await super.progress();
  }

  @override
  Future<void> setWeeklyGoal(int days) {
    goals.add(days);
    return super.setWeeklyGoal(days);
  }
}

Map<String, dynamic> _skill(
  String name,
  int done,
  int ready,
  int later,
  int before, {
  double? first,
  double? overall,
  double? success,
  double? retry,
}) => {
  'skill': name,
  'eligible': done + ready + later,
  'completed': done,
  'pending': ready + later,
  'readyNow': ready,
  'opensLater': later,
  'notReached': before,
  'questions': first == null ? 0 : 60,
  'wordsJudged': success == null ? 0 : 40,
  'firstAttemptAccuracy': first,
  'overallAccuracy': overall,
  'successRate': success,
  'retryRate': retry,
  'accuracyReady': first != null && first > 0,
  'successReady': success != null,
};

/// The server's own shape, so the parsing is under test with the drawing.
Map<String, dynamic> _json({
  List<Map<String, dynamic>>? comparison,
  bool ready = true,
}) => {
  'vocabulary': {
    'added': 153,
    'inProgress': 101,
    'active': 40,
    'archived': 12,
    'awaitingPractice': 17,
    'nextReadyAt': null,
  },
  'skills': [
    _skill(
      'READING',
      35,
      6,
      4,
      108,
      first: 0.8812,
      overall: 0.79,
      success: 0.9,
      retry: 0.12,
    ),
    _skill(
      'LISTENING',
      20,
      5,
      10,
      118,
      first: 0.7,
      overall: 0.6,
      success: 0.71,
      retry: 0.3,
    ),
    _skill('SPEAKING', 15, 0, 5, 133, success: 0.75),
    _skill('SPELLING', 0, 0, 0, 153),
    // One sentence, wrong: known, and too little to call 0%.
    _skill('WRITING', 0, 1, 0, 152, first: 0, overall: 0, retry: 0),
  ],
  'week': {
    'learningDays': 3,
    'sessions': 5,
    'practice': 2,
    'skillsCompleted': 24,
    'wordsAdded': 11,
    'wordsActivated': 4,
    'learningMinutes': 83.4,
    'days': [
      for (var i = 0; i < 7; i++)
        {
          'date': '2026-12-${19 + i}',
          'today': i == 3,
          'future': i > 3,
          'learned': i < 3,
          'sessions': i == 0 ? 3 : (i < 3 ? 1 : 0),
          'practice': i == 1 ? 2 : 0,
        },
    ],
  },
  'totals': {'sessions': 61, 'learningDays': 33, 'learningMinutes': 912.0},
  'consistency': {
    'currentStreak': 3,
    'longestStreak': 9,
    'learnedToday': false,
    'learningDaysThisWeek': 3,
    'goalDays': 4,
    'goalChosen': false,
    'goalMet': false,
  },
  'journey': [
    {'stage': 'NEW_WORD', 'skill': null, 'passed': 153, 'here': 0},
    {'stage': 'MEANING_SELECTED', 'skill': null, 'passed': 153, 'here': 0},
    for (final (s, p, h) in const [
      ('READING', 35, 10),
      ('LISTENING', 20, 15),
      ('SPEAKING', 15, 5),
      ('SPELLING', 0, 0),
      ('WRITING', 0, 0),
    ])
      {'stage': 'SKILL', 'skill': s, 'passed': p, 'here': h},
    {'stage': 'ACTIVE', 'skill': null, 'passed': 52, 'here': 40},
  ],
  'comparison':
      comparison ??
      [
        {
          'metric': 'ACCURACY',
          'current': 0.88,
          'previous': 0.8,
          'verdict': 'UP',
          'reason': null,
        },
        {
          'metric': 'LEARNING_DAYS',
          'current': 2,
          'previous': 3,
          'verdict': 'DOWN',
          'reason': null,
        },
        {
          'metric': 'SKILLS_COMPLETED',
          'current': 4,
          'previous': 4,
          'verdict': 'SAME',
          'reason': null,
        },
        {
          'metric': 'WORDS_ACTIVATED',
          'current': null,
          'previous': null,
          'verdict': 'NOT_ENOUGH',
          'reason': 'FEW_ANSWERS',
        },
      ],
  'trends': {
    'weeks': [
      for (var i = 0; i < 8; i++)
        {
          'weekStart':
              '2026-${i < 4
                      ? '10'
                      : i < 7
                      ? '11'
                      : '12'}-${(i % 4) * 7 + 1}'
                  .replaceFirstMapped(RegExp(r'-(\d)$'), (m) => '-0${m[1]}'),
          'current': i == 7,
          'learningDays': i % 5,
          'wordsActivated': i,
          'answers': 20,
          'accuracy': i == 3 ? null : 0.5 + i * 0.05,
          'skills': [
            {
              'skill': 'READING',
              'wordsJudged': 5,
              'successRate': 0.6 + i * 0.05,
            },
            {
              'skill': 'LISTENING',
              'wordsJudged': 1,
              'successRate': i > 4 ? 0.4 : null,
            },
          ],
        },
    ],
    'accuracyReady': ready,
    'countsReady': ready,
    'skillsReady': ready ? ['READING', 'LISTENING'] : const <String>[],
  },
  'badges': [
    {'key': 'ACTIVE_WORDS', 'value': 52, 'earned': 50, 'next': 100},
    {'key': 'STREAK', 'value': 9, 'earned': 7, 'next': 14},
    {'key': 'ACTIVITIES', 'value': 61, 'earned': 50, 'next': 100},
    {'key': 'ALL_SKILLS', 'value': 3, 'earned': null, 'next': 5},
    // From a server newer than this build: skipped, not drawn as a blank.
    {'key': 'MOON_LANDING', 'value': 1, 'earned': 1, 'next': null},
  ],
};

/// The learner's own progress (ADR-148).
///
/// What each figure is belongs to the server and is tested there
/// (`StudentProgressTests.cs`). Here: that the page draws what it was sent,
/// claims nothing it was not, and leads to the words behind a number.
void main() {
  late _ProgressApi api;
  const en = AppStrings(Locale('en'));
  const ar = AppStrings(Locale('ar'));

  Future<void> open(
    WidgetTester tester, {
    Map<String, dynamic>? json,
    bool down = false,
    Locale locale = const Locale('en'),
    ThemeMode theme = ThemeMode.light,
    // Tall, so a long page is built whole.
    Size size = const Size(1200, 24000),
  }) async {
    await bootApp(
      tester,
      locale: locale,
      themeMode: theme,
      surfaceSize: size,
      overrides: [
        wordOsApiProvider.overrideWith((ref) {
          final tokens = ref.watch(tokenStoreProvider);
          return api =
              _ProgressApi(
                  tokenReader: () => tokens.token,
                  onChanged: () =>
                      ref.read(serverRevisionProvider.notifier).bump(),
                )
                ..page = json == null ? null : StudentProgress.fromJson(json)
                ..down = down;
        }),
      ],
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byType(FilledButton).first);
    await tester.pumpAndSettle();
    await tester.tap(find.text(AppStrings(locale).myProgress).last);
    await tester.pumpAndSettle();
  }

  testWidgets('draws every section with the figures it was sent', (
    tester,
  ) async {
    await open(tester, json: _json());

    expect(find.text('153'), findsOneWidget);
    expect(find.text('101'), findsOneWidget);
    expect(find.text('17'), findsOneWidget);
    expect(find.textContaining('moved to the archive'), findsOneWidget);

    expect(find.text('35 of 45 completed'), findsOneWidget);
    expect(find.text('Accuracy 88%'), findsOneWidget);
    expect(find.text('6 ready now · 4 open later'), findsOneWidget);
    // No word has reached Spelling: said so, and not as 0 of 0.
    expect(find.text(en.noWordsReachedSkill), findsOneWidget);

    expect(find.text('3 of 4 days'), findsOneWidget);
    expect(find.text(en.streakKeepAlive), findsOneWidget);
    expect(find.text('1 h 23 min'), findsOneWidget);
    expect(find.textContaining('61 exercises over 33 days'), findsOneWidget);

    expect(find.byType(ProgressLine), findsNWidgets(2));
    expect(find.textContaining('50 active words · Earned'), findsOneWidget);
    expect(find.text('All five skills: 3 of 5'), findsOneWidget);
    // Nothing on the tab adds a word: that button belongs to the first two.
    expect(find.byType(FloatingActionButton), findsNothing);
  });

  testWidgets('a skill opens to its rates, each with what it means', (
    tester,
  ) async {
    await open(tester, json: _json());
    expect(find.text(en.firstAttemptAccuracyHint), findsNothing);

    await tester.tap(find.text('35 of 45 completed'));
    await tester.pumpAndSettle();
    expect(find.text(en.firstAttemptAccuracyHint), findsOneWidget);
    for (final share in ['88%', '79%', '90%', '12%']) {
      expect(find.text(share), findsWidgets);
    }
    expect(find.text('108 not here yet'), findsOneWidget);
  });

  testWidgets('Speaking has a success rate and is never called 0% accurate', (
    tester,
  ) async {
    await open(tester, json: _json());
    expect(find.text('Success 75%'), findsOneWidget);
    await tester.tap(find.text('15 of 20 completed'));
    await tester.pumpAndSettle();
    expect(find.text(en.speakingNoAccuracy), findsOneWidget);
    expect(find.text(en.firstAttemptAccuracy), findsNothing);
    // The charts name their 0% line; no figure on the page is one.
    expect(find.textContaining(RegExp(r'\S.* 0%$')), findsNothing);
  });

  testWidgets('one wrong answer is too few, and never 0%', (tester) async {
    await open(tester, json: _json());
    await tester.tap(find.text('0 of 1 completed'));
    await tester.pumpAndSettle();
    expect(find.text(en.fewAnswersYet), findsNWidgets(3));
    expect(find.text(en.noAnswersYet), findsOneWidget);
    expect(find.textContaining('Accuracy 0%'), findsNothing);
  });

  testWidgets(
    'weeks are compared where they can be, and the reason given where not',
    (tester) async {
      await open(tester, json: _json());
      expect(find.text('88%, was 80%'), findsOneWidget);
      expect(find.text('2, was 3'), findsOneWidget);
      expect(find.text('4, was 4'), findsOneWidget);
      expect(
        find.text(en.notEnoughReason(NotEnoughReason.fewAnswers)),
        findsOneWidget,
      );
      expect(find.textContaining('null'), findsNothing);
    },
  );

  testWidgets('with nothing comparable it claims no rise and no fall', (
    tester,
  ) async {
    await open(
      tester,
      json: _json(
        ready: false,
        comparison: [
          for (final m in [
            'ACCURACY',
            'LEARNING_DAYS',
            'SKILLS_COMPLETED',
            'WORDS_ACTIVATED',
          ])
            {
              'metric': m,
              'current': null,
              'previous': null,
              'verdict': 'NOT_ENOUGH',
              'reason': 'NO_PREVIOUS_WEEK',
            },
        ],
      ),
    );
    // One reason, said once.
    expect(
      find.text(en.notEnoughReason(NotEnoughReason.noPreviousWeek)),
      findsOneWidget,
    );
    expect(find.textContaining('was'), findsNothing);
    expect(find.byIcon(Icons.arrow_upward_rounded), findsNothing);
    expect(find.byType(ProgressLine), findsNothing);
    expect(find.text(en.trendNotEnough), findsOneWidget);
  });

  testWidgets(
    'a week without enough answers is a gap, and can be asked about',
    (tester) async {
      await open(tester, json: _json());
      final chart = find.byType(ProgressLine).first;
      expect(
        find.descendant(of: chart, matching: find.textContaining('85%')),
        findsOneWidget,
      );
      // The fourth of eight weeks.
      final paint = find
          .descendant(of: chart, matching: find.byType(CustomPaint))
          .first;
      final box = tester.getRect(paint);
      await tester.tapAt(Offset(box.left + box.width * 3.5 / 8, box.center.dy));
      await tester.pumpAndSettle();
      expect(
        find.descendant(
          of: chart,
          matching: find.textContaining(en.weekNoFigure),
        ),
        findsOneWidget,
      );
    },
  );

  testWidgets('one skill is drawn at a time', (tester) async {
    await open(tester, json: _json());
    await tester.tap(find.widgetWithText(ChoiceChip, 'Listening'));
    await tester.pumpAndSettle();
    expect(
      find.descendant(
        of: find.byType(ProgressLine).last,
        matching: find.textContaining('40%'),
      ),
      findsOneWidget,
    );
  });

  testWidgets('the goal is changed on the server and the page follows', (
    tester,
  ) async {
    await open(tester); // the mock's own figures
    await tester.tap(find.text(en.weeklyGoalChange));
    await tester.pumpAndSettle();
    final before = api.reads;
    await tester.tap(find.widgetWithText(ChoiceChip, '6 days'));
    await tester.pumpAndSettle();
    expect(api.goals, [6]);
    expect(api.reads, greaterThan(before));
    expect(find.textContaining('of 6 days'), findsOneWidget);
  });

  testWidgets('a stage of the journey opens its words, and a word its skills', (
    tester,
  ) async {
    await open(tester);
    await tester.tap(find.text('Meaning chosen').last, warnIfMissed: false);
    await tester.pumpAndSettle();
    expect(find.text(en.searchYourWords), findsOneWidget);

    await tester.tap(find.text(en.myProgress).last);
    await tester.pumpAndSettle();
    // `interface` and one more have passed Listening in the seed.
    await tester.tap(find.textContaining('here now').last);
    await tester.pumpAndSettle();
    expect(find.byType(StageWordsScreen), findsOneWidget);
    final words = find.descendant(
      of: find.byType(StageWordsScreen),
      matching: find.byType(AppCard),
    );
    expect(words, findsWidgets);
    await tester.tap(words.first);
    await tester.pumpAndSettle();
    expect(find.byType(WordDetailScreen), findsOneWidget);
    expect(find.text('Reading'), findsWidgets);
  });

  testWidgets('a new learner is told where progress comes from', (
    tester,
  ) async {
    final empty = _json()
      ..['vocabulary'] = {'added': 0}
      ..['totals'] = {'sessions': 0};
    await open(tester, json: empty);
    expect(find.text(en.progressEmptyTitle), findsOneWidget);
    await tester.tap(find.widgetWithText(FilledButton, en.addWord));
    await tester.pumpAndSettle();
    expect(find.text(en.progressEmptyTitle), findsNothing);
  });

  testWidgets('a failure says so and can be retried', (tester) async {
    await open(tester, json: _json(), down: true);
    expect(find.byType(ErrorView), findsOneWidget);
    api.down = false;
    await tester.tap(find.text(en.retry));
    await tester.pumpAndSettle();
    expect(find.text('35 of 45 completed'), findsOneWidget);
  });

  testWidgets('what is counted is explained', (tester) async {
    await open(tester, json: _json(), size: const Size(1200, 2600));
    await tester.tap(find.byTooltip(en.howCounted));
    await tester.pumpAndSettle();
    expect(
      find.textContaining('Opening the app does not count'),
      findsOneWidget,
    );
  });

  // The page is far longer than a phone, so the general matrix sees only its
  // top. Here each width and text size gets the whole of it.
  for (final locale in const [Locale('ar'), Locale('en')]) {
    for (final theme in [ThemeMode.light, ThemeMode.dark]) {
      for (final width in [320.0, 430.0]) {
        for (final scale in [1.0, 2.0]) {
          testWidgets(
            'fits at ${locale.languageCode}/${theme.name}/$width@$scale',
            (tester) async {
              tester.platformDispatcher.textScaleFactorTestValue = scale;
              addTearDown(
                tester.platformDispatcher.clearTextScaleFactorTestValue,
              );
              // Only this page's: the hub is alive in its own tab beside it.
              final seen = <String>[];
              final previous = FlutterError.onError;
              FlutterError.onError = (d) {
                final text = d.toString();
                if (text.contains('features/progress')) {
                  seen.add(text.split('\n').take(9).join('\n'));
                }
              };
              try {
                await open(
                  tester,
                  json: _json(),
                  locale: locale,
                  theme: theme,
                  size: Size(width * 3, 20000 * 3),
                );
                final s = locale.languageCode == 'ar' ? ar : en;
                await tester.tap(find.text(s.completedOf(35, 45)));
                await tester.pumpAndSettle();
              } finally {
                FlutterError.onError = previous;
              }
              expect(find.byType(ProgressLine), findsNWidgets(2));
              expect(seen, isEmpty);
            },
          );
        }
      }
    }
  }

  testWidgets('Arabic runs the week from the right', (tester) async {
    await open(tester, json: _json(), locale: const Locale('ar'));
    final bars = tester
        .widget<ProgressBars>(find.byType(ProgressBars).first)
        .bars;
    final first = find.text(bars.first.label).first;
    final last = find.text(bars.last.label).first;
    expect(tester.getCenter(first).dx, greaterThan(tester.getCenter(last).dx));
    expect(find.text('اكتمل 35 من 45'), findsOneWidget);
    expect(ar.weeklyGoalProgress(2, 2), '2 من يومين');
    expect(ar.weeklyGoalProgress(3, 4), '3 من 4 أيام');
  });
}
