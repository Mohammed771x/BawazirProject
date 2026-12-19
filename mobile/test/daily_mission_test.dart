import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:wordos/core/api/api_providers.dart';
import 'package:wordos/core/api/server_revision.dart';
import 'package:wordos/core/api/wordos_api.dart';
import 'package:wordos/core/models/models.dart';
import 'package:wordos/core/widgets/app_widgets.dart';
import 'package:wordos/features/film/film_preview_card.dart';
import 'package:wordos/features/film/weekly_film_screen.dart';
import 'package:wordos/features/mission/daily_mission_card.dart';
import 'package:wordos/features/mission/daily_mission_screen.dart';
import 'package:wordos/features/review/weekly_review_screen.dart';
import 'package:wordos/features/session/session_screen.dart';
import 'package:wordos/mock_backend/engine/mock_engine.dart';
import 'package:wordos/mock_backend/mock_wordos_api.dart';

import 'support/test_harness.dart';

/// The mock, saying whatever day a test is about.
class _DayApi extends MockWordOsApi {
  _DayApi({required super.tokenReader, super.engine, super.onChanged})
      : super(latencyScale: 0);

  DailyMission? day;
  bool missing = false;
  final List<String> calls = [];

  @override
  Future<DailyMission> dailyMission() async {
    calls.add('dailyMission');
    if (missing) {
      throw const ApiException('HTTP_404', 'Request failed.', statusCode: 404);
    }
    return day ?? await super.dailyMission();
  }

  @override
  Future<void> requestWeeklyFilm() {
    calls.add('requestWeeklyFilm');
    return super.requestWeeklyFilm();
  }

  @override
  Future<void> reportFilm({required bool watched}) {
    calls.add(watched ? 'watched' : 'opened');
    return super.reportFilm(watched: watched);
  }
}

/// The daily mission on the phone (ADR-145, ADR-146).
///
/// What a day contains is the server's decision and is tested there
/// (`DailyMissionTests.cs`). Here: that every kind of day is drawn, that each
/// activity opens the screen that already runs it, and that nothing on this
/// screen is ever empty.
void main() {
  late _DayApi api;

  Future<void> boot(
    WidgetTester tester, {
    MockEngine? engine,
    DailyMission? day,
    bool missing = false,
    Locale locale = const Locale('en'),
    // Tall, so a long list is built whole: what is asked here is what the
    // screen holds, and the small phones have their own tests below.
    Size size = const Size(1200, 7200),
    bool filmPreview = false,
  }) async {
    await bootApp(
      tester,
      locale: locale,
      surfaceSize: size,
      overrides: [
        filmSilentProvider.overrideWithValue(true),
        filmPreviewProvider.overrideWithValue(filmPreview),
        wordOsApiProvider.overrideWith((ref) {
          final tokens = ref.watch(tokenStoreProvider);
          return api = _DayApi(
            tokenReader: () => tokens.token,
            engine: engine,
            onChanged: () => ref.read(serverRevisionProvider.notifier).bump(),
          )
            ..day = day
            ..missing = missing;
        }),
      ],
    );
    await tester.pumpAndSettle();
    final signIn = find.byType(FilledButton).first;
    await tester.ensureVisible(signIn);
    await tester.pumpAndSettle();
    await tester.tap(signIn);
    await tester.pumpAndSettle();
  }

  Future<void> openMission(WidgetTester tester) async {
    await tester.tap(find.byType(DailyMissionCard));
    await tester.pumpAndSettle();
    expect(find.byType(DailyMissionScreen), findsOneWidget);
  }

  Future<void> tapText(WidgetTester tester, String text) async {
    final target = find.text(text).last;
    await tester.ensureVisible(target);
    await tester.pumpAndSettle();
    await tester.tap(target);
    await tester.pumpAndSettle();
  }

  MissionWord word(String text, {bool done = false, int? missed}) =>
      MissionWord(
          wordId: text,
          text: text,
          meaning: 'معنى',
          completed: done,
          incorrectAttempts: missed);

  final duties = DailyMission(
    enabled: true,
    missionId: 'm',
    kind: MissionKind.coreSkillDuties,
    progress: const MissionProgress(
        total: 11, completed: 7, remaining: 4, percentage: 63),
    recommended: const MissionSuggestion(skill: SkillType.reading, wordCount: 3),
    skills: [
      MissionSkill(
        skill: SkillType.reading,
        status: MissionStepStatus.available,
        total: 3,
        completed: 0,
        remaining: 3,
        waitingAfterThis: 2,
        words: [word('brave'), word('path'), word('gather')],
      ),
      MissionSkill(
        skill: SkillType.listening,
        status: MissionStepStatus.completed,
        total: 7,
        completed: 7,
        remaining: 0,
        words: [for (var i = 0; i < 7; i++) word('done$i', done: true)],
      ),
      MissionSkill(
        skill: SkillType.speaking,
        status: MissionStepStatus.available,
        total: 1,
        completed: 0,
        remaining: 1,
        words: [word('negotiate')],
      ),
    ],
  );

  final reinforcement = DailyMission(
    enabled: true,
    missionId: 'm',
    kind: MissionKind.reinforcement,
    notice: 'NO_DUTIES',
    progress: const MissionProgress(total: 2, remaining: 2),
    reinforcement: MissionReinforcement(
      words: [word('reluctant', missed: 6), word('thorough', missed: 2)],
      modes: const [
        MissionMode(mode: ReinforcementMode.multipleChoice),
        MissionMode(mode: ReinforcementMode.reading),
        MissionMode(mode: ReinforcementMode.listening, available: false),
      ],
    ),
  );

  DailyMission filmDay(FilmState state,
          {bool watched = false,
          MissionStepStatus review = MissionStepStatus.locked}) =>
      DailyMission(
        enabled: true,
        missionId: 'm',
        kind: MissionKind.weeklyFilm,
        progress: const MissionProgress(total: 3, remaining: 3),
        film: MissionFilm(
          state: state,
          title: 'The Lost Garden Key',
          watched: watched,
          canRetry: state == FilmState.failed,
          review: review,
          words: [word('path'), word('serene')],
        ),
      );

  testWidgets('the day is on one screen, with a suggestion and a choice',
      (tester) async {
    await boot(tester, day: duties);
    expect(find.text('7 / 11 activities completed'), findsOneWidget);
    await openMission(tester);

    expect(find.text('63%'), findsOneWidget);
    expect(find.text('7 / 11 activities completed'), findsOneWidget);
    expect(find.text('Remaining'), findsOneWidget);
    expect(
        find.textContaining(
            'Your Reading activity is ready. You have 3 words waiting for you.'),
        findsOneWidget);
    expect(find.text('2 more words waiting for another day'), findsOneWidget);
    expect(find.text('negotiate'), findsOneWidget);
    expect(find.text('7 words done'), findsOneWidget);

    // The suggestion is the card: its words are not listed twice.
    expect(find.text('brave'), findsOneWidget);

    // Not the suggested one: the choice is the learner's.
    await tapText(tester, 'Start');
    expect(tester.widget<SessionScreen>(find.byType(SessionScreen)).skill,
        SkillType.speaking);
  });

  testWidgets('finishing a lesson is noticed without being reported',
      (tester) async {
    final engine = MockEngine();
    // Not a Friday: that is the film's day.
    while (engine.now.weekday == DateTime.friday) {
      engine.advanceClock(const Duration(days: 1));
    }
    await boot(tester, engine: engine);
    await openMission(tester);
    final before = api.calls.length;
    expect(find.byType(MissionRing), findsOneWidget);

    await tester.tap(find.widgetWithText(FilledButton, 'Start Reading'));
    await tester.pumpAndSettle();
    expect(find.byType(SessionScreen), findsOneWidget);

    // Played behind the screen, through the same API the lesson uses.
    final session = await api.startSession(SkillType.reading);
    String? next = session.progress!.nextItemId;
    final user = engine.requireUser(api.tokenReader());
    while (next != null) {
      next = (await api.submitAnswer(
        sessionId: session.id,
        itemId: next,
        answer: engine.correctAnswerFor(user, session.id, next)!,
      ))
          .progress
          .nextItemId;
    }
    await api.completeSession(session.id);
    await tester.pageBack();
    await tester.pumpAndSettle();

    expect(api.calls.length, greaterThan(before));
    expect(find.text('0%'), findsNothing);
  });

  testWidgets('hard words are offered three ways, over the same list',
      (tester) async {
    await boot(tester, day: reinforcement);
    await openMission(tester);
    expect(find.textContaining('no skills due'), findsOneWidget);
    expect(find.text('reluctant'), findsOneWidget);
    expect(find.text('missed 6 times'), findsOneWidget);
    expect(find.text('Test your memory'), findsOneWidget);

    // Held by an open exercise: said, and not tappable.
    await tapText(tester, 'Listen to your vocabulary');
    expect(find.byType(SessionScreen), findsNothing);
    expect(find.textContaining('Finish the exercise you have open'),
        findsOneWidget);

    await tapText(tester, 'Read your vocabulary');
    final session = tester.widget<SessionScreen>(find.byType(SessionScreen));
    expect((session.skill, session.reinforces), (SkillType.reading, true));
  });

  testWidgets('a round of questions runs on the weekly review and ends the day',
      (tester) async {
    final engine = MockEngine();
    final user = engine.requireUser(
        engine.login('demo@wordos.app', 'wordos123').token);
    // Every word missed at Reading, then the next day: nothing is due and
    // everything was hard.
    while (engine.now.weekday != DateTime.sunday) {
      engine.advanceClock(const Duration(days: 1));
    }
    for (final w in user.words.toList()) {
      if (w.state == WordState.active) continue;
      engine.deleteWord(user, w.id);
    }
    final active = user.words.where((w) => w.state == WordState.active).first;
    active.events.add(WordEvent(
        type: WordEventType.skillFailed,
        skill: SkillType.reading,
        createdAt: engine.now.subtract(const Duration(days: 9))));
    await boot(tester, engine: engine);
    await openMission(tester);
    expect(find.text(active.text), findsOneWidget);

    await tapText(tester, 'Test your memory');
    expect(
        tester.widget<WeeklyReviewScreen>(find.byType(WeeklyReviewScreen)).round,
        ReviewRound.reinforcement);
    await tester.tap(find.widgetWithText(OptionTile, active.meaning));
    await tester.pump(const Duration(seconds: 1));
    await tester.pumpAndSettle();
    expect(find.text('100%'), findsOneWidget);
    await tapText(tester, 'Back to your mission');

    expect(find.text("You finished today's mission. Well done!"), findsOneWidget);
    expect(active.state, WordState.active, reason: 'reinforcement moves nothing');
    // Over, and still not a dead end.
    expect(find.text('Read or listen freely'), findsOneWidget);
  });

  testWidgets('the film plays to its end, and then its questions open',
      (tester) async {
    final engine = MockEngine();
    while (engine.now.weekday != DateTime.friday) {
      engine.advanceClock(const Duration(days: 1));
    }
    final user = engine.requireUser(
        engine.login('demo@wordos.app', 'wordos123').token);
    final hit = engine.lookup('research', user: user);
    if (hit.isNotEmpty && !hit.first.alreadyAdded) {
      engine.addWord(user, hit.first);
    }
    await boot(tester, engine: engine);
    await openMission(tester);
    expect(find.text('Your weekly vocabulary experience'), findsOneWidget);
    expect(find.textContaining('open when you have watched'), findsOneWidget);

    final watch = find.text('Watch the film');
    await tester.tap(watch);
    // Not pumpAndSettle: a film is always moving.
    for (var i = 0; i < 4; i++) {
      await tester.pump(const Duration(milliseconds: 400));
    }
    expect(find.byType(WeeklyFilmScreen), findsOneWidget);
    expect(api.calls, contains('opened'));
    expect(api.calls, isNot(contains('watched')));

    for (var i = 0; i < 90 && find.text('The End').evaluate().isEmpty; i++) {
      await tester.pump(const Duration(seconds: 1));
    }
    expect(find.text('The End'), findsOneWidget);
    expect(api.calls.where((c) => c == 'watched'), hasLength(1));

    await tester.tap(find.text('Questions about the film'));
    for (var i = 0; i < 6; i++) {
      await tester.pump(const Duration(milliseconds: 300));
    }
    expect(find.byType(WeeklyReviewScreen), findsOneWidget);
    expect(find.text('What happened in the story?'), findsOneWidget);
    expect(find.text('What were they looking for?'), findsOneWidget);
  });

  testWidgets('a film being made says so, asks again, and stops when it is ready',
      (tester) async {
    await boot(tester, day: filmDay(FilmState.generating));
    await tester.tap(find.byType(DailyMissionCard));
    await tester.pump(const Duration(milliseconds: 600));
    await tester.pump(const Duration(milliseconds: 600));
    expect(find.textContaining('being written and voiced'), findsOneWidget);

    api.day = filmDay(FilmState.ready);
    await tester.pump(const Duration(seconds: 6));
    await tester.pumpAndSettle();
    expect(find.text('Watch the film'), findsOneWidget);
    final asked = api.calls.length;
    await tester.pump(const Duration(seconds: 30));
    expect(api.calls.length, asked);
  });

  testWidgets('a film that could not be made still leaves the questions',
      (tester) async {
    await boot(tester,
        day: filmDay(FilmState.failed, review: MissionStepStatus.available));
    await openMission(tester);
    expect(find.textContaining('could not make'), findsOneWidget);
    await tapText(tester, 'Try making it again');
    expect(api.calls, contains('requestWeeklyFilm'));
    expect(find.textContaining('every word you added this week'), findsOneWidget);
  });

  testWidgets('a day with nothing in it offers reading and listening',
      (tester) async {
    await boot(tester,
        day: const DailyMission(enabled: true, notice: 'NO_WEEKLY_WORDS'));
    await openMission(tester);
    expect(find.textContaining('you added no new words this week'), findsOneWidget);
    await tapText(tester, 'Listening');
    final session = tester.widget<SessionScreen>(find.byType(SessionScreen));
    expect((session.skill, session.practise, session.reinforces),
        (SkillType.listening, true, false));
  });

  testWidgets('switched off, or on a server without it, the hub is as it was',
      (tester) async {
    await boot(tester, day: const DailyMission(enabled: false));
    expect(find.text('Your Daily Mission'), findsNothing);
    expect(find.text('Skills Hub'), findsWidgets);
  });

  testWidgets('a server that has never heard of it costs the hub nothing',
      (tester) async {
    await boot(tester, missing: true);
    expect(find.text('Your Daily Mission'), findsNothing);
    expect(find.text('Skills Hub'), findsWidgets);
  });

  testWidgets('the sample film is only in a build made to show it',
      (tester) async {
    await boot(tester, day: duties);
    expect(find.byType(FilmPreviewCard), findsNothing);
  });

  for (final locale in const [Locale('en'), Locale('ar')]) {
    testWidgets('the sample film says it is one and tells the server nothing: '
        '$locale', (tester) async {
      await boot(tester,
          day: duties,
          locale: locale,
          filmPreview: true,
          size: const Size(1080, 4800));
      rootBundle.evict('assets/film_preview.json'); // read by another test
      await tester.tap(find.byType(FilmPreviewCard));
      // The sample is a real file, which is read in real time; the film itself
      // then runs on the test's clock.
      for (var i = 0; i < 40; i++) {
        await tester.pump(const Duration(milliseconds: 50));
        await tester.runAsync(
            () => Future<void>.delayed(const Duration(milliseconds: 10)));
      }
      expect(find.text('The Hidden Garden Treasure'), findsWidgets);
      expect(
          find.textContaining(
              locale.languageCode == 'ar' ? 'نموذج مسجَّل' : 'recorded sample'),
          findsOneWidget);
      // To the end: every line, and then no questions.
      for (var i = 0; i < 400; i++) {
        await tester.pump(const Duration(milliseconds: 500));
      }
      expect(find.text(locale.languageCode == 'ar' ? 'النهاية' : 'The End'),
          findsOneWidget);
      expect(find.byIcon(Icons.quiz_rounded), findsNothing);
      expect(api.calls, isNot(contains('opened')));
      expect(api.calls, isNot(contains('watched')));
      await tester.pumpWidget(const SizedBox());
    });
  }

  test('an answer from a newer server is read, not refused', () {
    final mission = DailyMission.fromJson(const {
      'enabled': true,
      'kind': 'SOMETHING_NEW',
      'reinforcement': {
        'modes': [
          {'mode': 'SINGING'},
          {'mode': 'READING', 'status': 'COMPLETED'},
        ],
      },
    });
    expect(mission.kind, MissionKind.freePractice);
    expect(mission.reinforcement!.modes.single.mode, ReinforcementMode.reading);
  });

  // Every kind of day, on the smallest phone the app supports with the largest
  // text, in both languages. An overflow fails the test by itself.
  for (final locale in const [Locale('en'), Locale('ar')]) {
    for (final (name, day) in [
      ('duties', duties),
      ('reinforcement', reinforcement),
      ('film', filmDay(FilmState.ready, watched: true, review: MissionStepStatus.completed)),
      ('free', const DailyMission(enabled: true, notice: 'RECENTLY_REVIEWED')),
    ]) {
      testWidgets('fits a small phone with large text: $name/$locale',
          (tester) async {
        tester.platformDispatcher.textScaleFactorTestValue = 2;
        addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
        await boot(tester, day: day, locale: locale, size: const Size(960, 1704));
        final card = find.byType(DailyMissionCard);
        await tester.ensureVisible(card);
        await tester.pumpAndSettle();
        await tester.tap(card);
        await tester.pumpAndSettle();
        expect(find.byType(DailyMissionScreen), findsOneWidget);
        await tester.drag(find.byType(ListView).last, const Offset(0, -3000));
        await tester.pumpAndSettle();
      });
    }
  }
}
