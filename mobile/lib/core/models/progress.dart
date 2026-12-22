import 'enums.dart';

/// The learner's own progress (ADR-148). `GET /api/progress`.
///
/// Every figure, share, verdict and badge was worked out on the server. The
/// app draws them, and a share that is null is one that cannot be known yet —
/// never a zero (rule R1).
class StudentProgress {
  const StudentProgress({
    required this.vocabulary,
    required this.skills,
    required this.week,
    required this.totals,
    required this.consistency,
    required this.journey,
    required this.comparison,
    required this.trends,
    required this.badges,
  });

  final VocabularyProgress vocabulary;
  final List<SkillProgress> skills;
  final WeekProgress week;
  final ProgressTotals totals;
  final Consistency consistency;
  final List<JourneyStage> journey;
  final List<WeekComparison> comparison;
  final ProgressTrends trends;
  final List<Milestone> badges;

  factory StudentProgress.fromJson(Map<String, dynamic> json) =>
      StudentProgress(
        vocabulary: VocabularyProgress.fromJson(_map(json['vocabulary'])),
        skills: _list(json['skills'], SkillProgress.fromJson),
        week: WeekProgress.fromJson(_map(json['week'])),
        totals: ProgressTotals.fromJson(_map(json['totals'])),
        consistency: Consistency.fromJson(_map(json['consistency'])),
        journey: _list(json['journey'], JourneyStage.fromJson),
        comparison: _list(json['comparison'], WeekComparison.fromJson),
        trends: ProgressTrends.fromJson(_map(json['trends'])),
        badges: _list(json['badges'], Milestone.fromJson),
      );
}

Map<String, dynamic> _map(Object? json) =>
    json as Map<String, dynamic>? ?? const {};

List<T> _list<T>(Object? json, T Function(Map<String, dynamic>) read) => [
  for (final e in json as List<dynamic>? ?? const [])
    read(e as Map<String, dynamic>),
];

int _int(Object? json) => (json as num?)?.toInt() ?? 0;

double? _share(Object? json) => (json as num?)?.toDouble();

class VocabularyProgress {
  const VocabularyProgress({
    required this.added,
    required this.inProgress,
    required this.active,
    required this.archived,
    required this.awaitingPractice,
    this.nextReadyAt,
  });

  final int added;
  final int inProgress;
  final int active;
  final int archived;

  /// Words whose exercise can be opened now.
  final int awaitingPractice;

  /// When the first waiting word opens, while none is open.
  final DateTime? nextReadyAt;

  factory VocabularyProgress.fromJson(Map<String, dynamic> json) =>
      VocabularyProgress(
        added: _int(json['added']),
        inProgress: _int(json['inProgress']),
        active: _int(json['active']),
        archived: _int(json['archived']),
        awaitingPractice: _int(json['awaitingPractice']),
        nextReadyAt: DateTime.tryParse(
          json['nextReadyAt'] as String? ?? '',
        )?.toUtc(),
      );
}

class SkillProgress {
  const SkillProgress({
    required this.skill,
    required this.eligible,
    required this.completed,
    required this.pending,
    required this.readyNow,
    required this.opensLater,
    required this.notReached,
    this.questions = 0,
    this.wordsJudged = 0,
    this.firstAttemptAccuracy,
    this.overallAccuracy,
    this.successRate,
    this.retryRate,
    this.accuracyReady = false,
    this.successReady = false,
  });

  final SkillType skill;

  /// Words whose turn at this skill has come: passed it, or are at it now.
  final int eligible;
  final int completed;

  /// Eligible and not passed yet: [readyNow] and [opensLater] together.
  final int pending;
  final int readyNow;
  final int opensLater;

  /// Words still at an earlier skill, and in no other figure here.
  final int notReached;

  final int questions;
  final int wordsJudged;
  final double? firstAttemptAccuracy;
  final double? overallAccuracy;
  final double? successRate;
  final double? retryRate;

  /// Whether enough was answered, or judged, for the figure to be shown.
  final bool accuracyReady;
  final bool successReady;

  factory SkillProgress.fromJson(Map<String, dynamic> json) => SkillProgress(
    skill: SkillType.fromWire(json['skill'] as String?),
    eligible: _int(json['eligible']),
    completed: _int(json['completed']),
    pending: _int(json['pending']),
    readyNow: _int(json['readyNow']),
    opensLater: _int(json['opensLater']),
    notReached: _int(json['notReached']),
    questions: _int(json['questions']),
    wordsJudged: _int(json['wordsJudged']),
    firstAttemptAccuracy: _share(json['firstAttemptAccuracy']),
    overallAccuracy: _share(json['overallAccuracy']),
    successRate: _share(json['successRate']),
    retryRate: _share(json['retryRate']),
    accuracyReady: json['accuracyReady'] as bool? ?? false,
    successReady: json['successReady'] as bool? ?? false,
  );
}

class DayProgress {
  const DayProgress({
    required this.date,
    this.today = false,
    this.future = false,
    this.learned = false,
    this.sessions = 0,
    this.practice = 0,
  });

  final DateTime date;
  final bool today;
  final bool future;
  final bool learned;

  /// Exercises and weekly reviews finished.
  final int sessions;

  /// Free practice and mission rounds finished.
  final int practice;

  factory DayProgress.fromJson(Map<String, dynamic> json) => DayProgress(
    date: _date(json['date']),
    today: json['today'] as bool? ?? false,
    future: json['future'] as bool? ?? false,
    learned: json['learned'] as bool? ?? false,
    sessions: _int(json['sessions']),
    practice: _int(json['practice']),
  );
}

/// A calendar day as the server named it, with no zone to shift it by.
DateTime _date(Object? json) =>
    DateTime.tryParse(json as String? ?? '') ?? DateTime(2000);

class WeekProgress {
  const WeekProgress({
    required this.learningDays,
    required this.sessions,
    required this.practice,
    required this.skillsCompleted,
    required this.wordsAdded,
    required this.wordsActivated,
    required this.learningMinutes,
    required this.days,
  });

  final int learningDays;
  final int sessions;
  final int practice;
  final int skillsCompleted;
  final int wordsAdded;
  final int wordsActivated;

  /// Null when it was not measured, which is not the same as none.
  final double? learningMinutes;
  final List<DayProgress> days;

  factory WeekProgress.fromJson(Map<String, dynamic> json) => WeekProgress(
    learningDays: _int(json['learningDays']),
    sessions: _int(json['sessions']),
    practice: _int(json['practice']),
    skillsCompleted: _int(json['skillsCompleted']),
    wordsAdded: _int(json['wordsAdded']),
    wordsActivated: _int(json['wordsActivated']),
    learningMinutes: _share(json['learningMinutes']),
    days: _list(json['days'], DayProgress.fromJson),
  );
}

class ProgressTotals {
  const ProgressTotals({
    required this.sessions,
    required this.learningDays,
    required this.learningMinutes,
  });

  final int sessions;
  final int learningDays;

  /// Null when it was not measured, which is not the same as none.
  final double? learningMinutes;

  factory ProgressTotals.fromJson(Map<String, dynamic> json) => ProgressTotals(
    sessions: _int(json['sessions']),
    learningDays: _int(json['learningDays']),
    learningMinutes: _share(json['learningMinutes']),
  );
}

class Consistency {
  const Consistency({
    required this.currentStreak,
    required this.longestStreak,
    required this.learnedToday,
    required this.learningDaysThisWeek,
    required this.goalDays,
    required this.goalMet,
  });

  final int currentStreak;
  final int longestStreak;
  final bool learnedToday;
  final int learningDaysThisWeek;
  final int goalDays;
  final bool goalMet;

  factory Consistency.fromJson(Map<String, dynamic> json) => Consistency(
    currentStreak: _int(json['currentStreak']),
    longestStreak: _int(json['longestStreak']),
    learnedToday: json['learnedToday'] as bool? ?? false,
    learningDaysThisWeek: _int(json['learningDaysThisWeek']),
    goalDays: _int(json['goalDays']),
    goalMet: json['goalMet'] as bool? ?? false,
  );
}

enum JourneyStep {
  newWord('NEW_WORD'),
  meaningSelected('MEANING_SELECTED'),
  skill('SKILL'),
  active('ACTIVE');

  const JourneyStep(this.wire);
  final String wire;
}

class JourneyStage {
  const JourneyStage({
    required this.step,
    this.skill,
    required this.passed,
    required this.here,
  });

  final JourneyStep step;
  final SkillType? skill;

  /// Words that have been through it.
  final int passed;

  /// Words at it now.
  final int here;

  factory JourneyStage.fromJson(Map<String, dynamic> json) => JourneyStage(
    step:
        JourneyStep.values.where((s) => s.wire == json['stage']).firstOrNull ??
        JourneyStep.newWord,
    skill: json['skill'] == null
        ? null
        : SkillType.fromWire(json['skill'] as String?),
    passed: _int(json['passed']),
    here: _int(json['here']),
  );
}

enum ProgressMetric {
  accuracy('ACCURACY'),
  learningDays('LEARNING_DAYS'),
  skillsCompleted('SKILLS_COMPLETED'),
  wordsActivated('WORDS_ACTIVATED');

  const ProgressMetric(this.wire);
  final String wire;
}

enum ProgressVerdict {
  up('UP'),
  down('DOWN'),
  same('SAME'),
  notEnough('NOT_ENOUGH');

  const ProgressVerdict(this.wire);
  final String wire;

  /// A verdict this build has never heard of claims nothing.
  static ProgressVerdict fromWire(String? raw) =>
      values.where((v) => v.wire == raw).firstOrNull ?? notEnough;
}

/// Why two weeks were not compared.
enum NotEnoughReason {
  weekJustStarted('WEEK_JUST_STARTED'),
  noPreviousWeek('NO_PREVIOUS_WEEK'),
  previousWeekQuiet('PREVIOUS_WEEK_QUIET'),
  fewAnswers('FEW_ANSWERS');

  const NotEnoughReason(this.wire);
  final String wire;
}

class WeekComparison {
  const WeekComparison({
    required this.metric,
    required this.verdict,
    this.current,
    this.previous,
    this.reason,
  });

  final ProgressMetric? metric;
  final ProgressVerdict verdict;
  final double? current;
  final double? previous;
  final NotEnoughReason? reason;

  factory WeekComparison.fromJson(Map<String, dynamic> json) => WeekComparison(
    metric: ProgressMetric.values
        .where((m) => m.wire == json['metric'])
        .firstOrNull,
    verdict: ProgressVerdict.fromWire(json['verdict'] as String?),
    current: _share(json['current']),
    previous: _share(json['previous']),
    reason: NotEnoughReason.values
        .where((r) => r.wire == json['reason'])
        .firstOrNull,
  );
}

class WeekPoint {
  const WeekPoint({
    required this.weekStart,
    this.current = false,
    this.learningDays = 0,
    this.wordsActivated = 0,
    this.accuracy,
    this.skillSuccess = const {},
  });

  final DateTime weekStart;
  final bool current;
  final int learningDays;
  final int wordsActivated;

  /// Null in a week with too few answers for one.
  final double? accuracy;

  /// Share of the words judged at each skill that passed; absent when too few
  /// were judged that week.
  final Map<SkillType, double> skillSuccess;

  factory WeekPoint.fromJson(Map<String, dynamic> json) => WeekPoint(
    weekStart: _date(json['weekStart']),
    current: json['current'] as bool? ?? false,
    learningDays: _int(json['learningDays']),
    wordsActivated: _int(json['wordsActivated']),
    accuracy: _share(json['accuracy']),
    skillSuccess: {
      for (final s in json['skills'] as List<dynamic>? ?? const [])
        if ((s as Map<String, dynamic>)['successRate'] != null)
          SkillType.fromWire(s['skill'] as String?): _share(s['successRate'])!,
    },
  );
}

class ProgressTrends {
  const ProgressTrends({
    required this.weeks,
    required this.accuracyReady,
    required this.countsReady,
    required this.skillsReady,
  });

  final List<WeekPoint> weeks;

  /// Whether there are weeks enough to draw each one. The server's call.
  final bool accuracyReady;
  final bool countsReady;
  final List<SkillType> skillsReady;

  factory ProgressTrends.fromJson(Map<String, dynamic> json) => ProgressTrends(
    weeks: _list(json['weeks'], WeekPoint.fromJson),
    accuracyReady: json['accuracyReady'] as bool? ?? false,
    countsReady: json['countsReady'] as bool? ?? false,
    skillsReady: [
      for (final s in json['skillsReady'] as List<dynamic>? ?? const [])
        SkillType.fromWire(s as String?),
    ],
  );
}

enum BadgeKind {
  activeWords('ACTIVE_WORDS'),
  streak('STREAK'),
  activities('ACTIVITIES'),
  allSkills('ALL_SKILLS');

  const BadgeKind(this.wire);
  final String wire;
}

class Milestone {
  const Milestone({
    required this.kind,
    required this.value,
    this.earned,
    this.next,
  });

  /// Null for a badge this build has never heard of, which is not drawn.
  final BadgeKind? kind;
  final int value;

  /// The highest step reached, or null before the first.
  final int? earned;

  /// The step after it, or null at the top.
  final int? next;

  factory Milestone.fromJson(Map<String, dynamic> json) => Milestone(
    kind: BadgeKind.values.where((b) => b.wire == json['key']).firstOrNull,
    value: _int(json['value']),
    earned: (json['earned'] as num?)?.toInt(),
    next: (json['next'] as num?)?.toInt(),
  );
}
