import '../../core/models/models.dart';
import 'mock_engine.dart';

/// ⚠️ DISPOSABLE — enough of `StudentProgressService` to draw the progress page
/// with (ADR-148). The definitions, the thresholds and the edge cases are the
/// server's and are tested there; this one reads the word records it has and
/// keeps to the same shape.
StudentProgress mockProgress(MockUser user, DateTime now) {
  final words = user.words;
  final order = MockEngine.configuration.skillsOrder;

  DateTime dayOf(DateTime t) {
    final r = t.toUtc().add(const Duration(hours: 3));
    return DateTime(r.year, r.month, r.day);
  }

  DateTime weekOf(DateTime day) =>
      DateTime(day.year, day.month, day.day - (day.weekday + 1) % 7);
  DateTime plus(DateTime d, int days) =>
      DateTime(d.year, d.month, d.day + days);

  final today = dayOf(now);
  final week = weekOf(today);

  // Passes from the skills, failures from the events: seeded words carry the
  // first and not the second.
  final judged = [
    for (final w in user.allWords) ...[
      for (final e in w.skills.entries)
        if (e.value.passedAt != null)
          (skill: e.key, at: e.value.passedAt!, passed: true),
      for (final e in w.events)
        if (e.type == WordEventType.skillFailed && e.skill != null)
          (skill: e.skill!, at: e.createdAt, passed: false),
    ],
  ];
  // One finished exercise judges its words at one instant.
  final sessions = {for (final j in judged) (j.skill, j.at)};
  final activations = [
    for (final w in words)
      if (w.state == WordState.active || w.state == WordState.archived)
        w.skills.values
            .map((s) => s.passedAt)
            .whereType<DateTime>()
            .fold(w.addedAt, (a, b) => b.isAfter(a) ? b : a),
  ];

  bool ready(MockWord w) {
    final at = w.skills[w.currentSkill]?.availableAt;
    return at == null || !at.isAfter(now);
  }

  double? share(Iterable<bool> of) =>
      of.isEmpty ? null : of.where((ok) => ok).length / of.length;

  final skills = [
    for (final skill in order)
      () {
        final here = words
            .where(
              (w) => w.state == WordState.learning && w.currentSkill == skill,
            )
            .toList();
        final open = here.where(ready).length;
        final done = words
            .where((w) => w.skills[skill]!.status == SkillStatus.passed)
            .length;
        final decided = judged.where((j) => j.skill == skill);
        final rate = share(decided.map((j) => j.passed));
        final asks = skill != SkillType.speaking;
        return SkillProgress(
          skill: skill,
          eligible: done + here.length,
          completed: done,
          pending: here.length,
          readyNow: open,
          opensLater: here.length - open,
          notReached: words.length - done - here.length,
          questions: asks ? decided.length : 0,
          wordsJudged: decided.length,
          firstAttemptAccuracy: asks ? rate : null,
          overallAccuracy: asks ? rate : null,
          successRate: rate,
          retryRate: asks && rate != null ? 1 - rate : null,
          accuracyReady: asks && decided.length >= 3,
          successReady: decided.length >= 3,
        );
      }(),
  ];

  DayProgress day(DateTime d) {
    final done = sessions.where((s) => dayOf(s.$2) == d).length;
    final extra = user.practisedAt.where((t) => dayOf(t) == d).length;
    return DayProgress(
      date: d,
      today: d == today,
      future: d.isAfter(today),
      learned: done + extra > 0,
      sessions: done,
      practice: extra,
    );
  }

  final learned = {
    for (final s in sessions) dayOf(s.$2),
    for (final t in user.practisedAt) dayOf(t),
  };
  var current = 0;
  var cursor = learned.contains(today) ? today : plus(today, -1);
  while (learned.contains(cursor)) {
    current++;
    cursor = plus(cursor, -1);
  }
  var longest = 0;
  for (final start in learned) {
    var run = 0;
    while (learned.contains(plus(start, run))) {
      run++;
    }
    if (run > longest) longest = run;
  }

  final days = [for (var i = 0; i < 7; i++) day(plus(week, i))];
  bool thisWeek(DateTime t) => weekOf(dayOf(t)) == week;
  final learnedThisWeek = days.where((d) => d.learned).length;
  final active = words.where((w) => w.state == WordState.active).length;
  final archived = words.where((w) => w.state == WordState.archived).length;

  final weeks = [
    for (var i = 7; i >= 0; i--)
      if (!plus(week, -7 * i).isBefore(weekOf(dayOf(user.createdAt))))
        () {
          final start = plus(week, -7 * i);
          bool within(DateTime t) => weekOf(dayOf(t)) == start;
          final all = judged.where((j) => within(j.at)).toList();
          return WeekPoint(
            weekStart: start,
            current: i == 0,
            learningDays: learned.where((d) => weekOf(d) == start).length,
            wordsActivated: activations.where(within).length,
            accuracy: all.length < 3 ? null : share(all.map((j) => j.passed)),
            skillSuccess: {
              for (final s in order)
                if (all.where((j) => j.skill == s).length >= 2)
                  s: share(
                    all.where((j) => j.skill == s).map((j) => j.passed),
                  )!,
            },
          );
        }(),
  ];

  Milestone badge(BadgeKind kind, int value, List<int> steps) => Milestone(
    kind: kind,
    value: value,
    earned: steps.where((s) => s <= value).lastOrNull,
    next: steps.where((s) => s > value).firstOrNull,
  );

  return StudentProgress(
    vocabulary: VocabularyProgress(
      added: words.length,
      inProgress: words.where((w) => w.state == WordState.learning).length,
      active: active,
      archived: archived,
      awaitingPractice: skills.fold(0, (n, s) => n + s.readyNow),
    ),
    skills: skills,
    week: WeekProgress(
      learningDays: learnedThisWeek,
      sessions: sessions.where((s) => thisWeek(s.$2)).length,
      practice: user.practisedAt.where(thisWeek).length,
      skillsCompleted: judged.where((j) => j.passed && thisWeek(j.at)).length,
      wordsAdded: words.where((w) => thisWeek(w.addedAt)).length,
      wordsActivated: activations.where(thisWeek).length,
      learningMinutes: sessions.where((s) => thisWeek(s.$2)).length * 4,
      days: days,
    ),
    totals: ProgressTotals(
      sessions: sessions.length,
      learningDays: learned.length,
      learningMinutes: sessions.length * 4,
    ),
    consistency: Consistency(
      currentStreak: current,
      longestStreak: longest,
      learnedToday: learned.contains(today),
      learningDaysThisWeek: learnedThisWeek,
      goalDays: user.weeklyGoalDays ?? 4,
      goalMet: learnedThisWeek >= (user.weeklyGoalDays ?? 4),
    ),
    journey: [
      JourneyStage(step: JourneyStep.newWord, passed: words.length, here: 0),
      JourneyStage(
        step: JourneyStep.meaningSelected,
        passed: words.length,
        here: 0,
      ),
      for (final s in skills)
        JourneyStage(
          step: JourneyStep.skill,
          skill: s.skill,
          passed: s.completed,
          here: s.pending,
        ),
      JourneyStage(
        step: JourneyStep.active,
        passed: active + archived,
        here: active,
      ),
    ],
    comparison: [
      for (final m in ProgressMetric.values)
        WeekComparison(
          metric: m,
          verdict: ProgressVerdict.notEnough,
          reason: NotEnoughReason.previousWeekQuiet,
        ),
    ],
    trends: ProgressTrends(
      weeks: weeks,
      accuracyReady: weeks.where((w) => w.accuracy != null).length >= 2,
      countsReady: weeks.length >= 2 && learned.isNotEmpty,
      skillsReady: [
        for (final s in order)
          if (weeks.where((w) => w.skillSuccess[s] != null).length >= 2) s,
      ],
    ),
    badges: [
      badge(BadgeKind.activeWords, active + archived, [1, 10, 25, 50, 100]),
      badge(BadgeKind.streak, longest, [3, 7, 14, 30]),
      badge(BadgeKind.activities, sessions.length, [1, 10, 50, 100]),
      badge(
        BadgeKind.allSkills,
        {
          for (final j in judged)
            if (j.passed) j.skill,
        }.length,
        [5],
      ),
    ],
  );
}
