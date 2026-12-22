/// My WordOS Journey (ADR-151). `GET /api/journey`.
///
/// XP, achievements, shields and the avatar, as the server worked them out. A
/// part the team has switched off is null, and the app draws nothing for it.
/// The names are the server's too, in both languages: a new achievement needs
/// no new app.
class Journey {
  const Journey({
    required this.enabled,
    required this.totals,
    required this.week,
    this.xp,
    this.avatar,
    this.shield,
    this.achievements,
    this.nextMilestone,
    this.upcoming = const [],
    this.campaigns = const [],
    this.celebration,
  });

  final bool enabled;
  final JourneyTotals totals;
  final JourneyWeek week;
  final JourneyXp? xp;
  final RankLadder? avatar;
  final RankLadder? shield;
  final AchievementList? achievements;
  final JourneyMilestone? nextMilestone;
  final List<JourneyMilestone> upcoming;
  final List<RewardCampaign> campaigns;
  final Celebration? celebration;

  factory Journey.fromJson(Map<String, dynamic> json) => Journey(
    enabled: json['enabled'] as bool? ?? false,
    totals: JourneyTotals.fromJson(_map(json['totals'])),
    week: JourneyWeek.fromJson(_map(json['week'])),
    xp: _maybe(json['xp'], JourneyXp.fromJson),
    avatar: _maybe(json['avatar'], RankLadder.fromJson),
    shield: _maybe(json['shield'], RankLadder.fromJson),
    achievements: _maybe(json['achievements'], AchievementList.fromJson),
    nextMilestone: _maybe(json['nextMilestone'], JourneyMilestone.fromJson),
    upcoming: _list(json['upcoming'], JourneyMilestone.fromJson),
    campaigns: _list(json['campaigns'], RewardCampaign.fromJson),
    celebration: _maybe(json['celebration'], Celebration.fromJson),
  );
}

Map<String, dynamic> _map(Object? json) =>
    json as Map<String, dynamic>? ?? const {};

T? _maybe<T>(Object? json, T Function(Map<String, dynamic>) read) =>
    json == null ? null : read(json as Map<String, dynamic>);

List<T> _list<T>(Object? json, T Function(Map<String, dynamic>) read) => [
  for (final e in json as List<dynamic>? ?? const [])
    read(e as Map<String, dynamic>),
];

int _int(Object? json) => (json as num?)?.toInt() ?? 0;

double _share(Object? json) => ((json as num?)?.toDouble() ?? 0).clamp(0, 1);

DateTime? _when(Object? json) =>
    json == null ? null : DateTime.parse(json as String).toLocal();

/// A name the server keeps, in the two languages the app speaks.
class LocalName {
  const LocalName(this.ar, this.en);

  final String ar;
  final String en;

  String of(String language) => language == 'ar' ? ar : en;

  factory LocalName.fromJson(Map<String, dynamic> json) =>
      LocalName(json['ar'] as String? ?? '', json['en'] as String? ?? '');
}

/// What a reward is measured by. A wire name this build has never heard of
/// reads as null, and is shown without a sentence of its own.
enum RewardMetric {
  wordsAdded('WORDS_ADDED'),
  activeWords('ACTIVE_WORDS'),
  skillsCompleted('SKILLS_COMPLETED'),
  readingPassed('READING_PASSED'),
  listeningPassed('LISTENING_PASSED'),
  speakingPassed('SPEAKING_PASSED'),
  spellingPassed('SPELLING_PASSED'),
  writingPassed('WRITING_PASSED'),
  learningDays('LEARNING_DAYS'),
  consistentWeeks('CONSISTENT_WEEKS'),
  weeklyCycles('WEEKLY_CYCLES'),
  dailyMissions('DAILY_MISSIONS'),
  weeklyReviews('WEEKLY_REVIEWS'),
  filmsCompleted('FILMS_COMPLETED'),
  firstActiveWithinDays('FIRST_ACTIVE_WITHIN_DAYS');

  const RewardMetric(this.wire);
  final String wire;

  static RewardMetric? fromWire(Object? wire) =>
      values.where((m) => m.wire == wire).firstOrNull;
}

enum AchievementCategory {
  wordCollection('WORD_COLLECTION'),
  activeVocabulary('ACTIVE_VOCABULARY'),
  skillMastery('SKILL_MASTERY'),
  consistency('CONSISTENCY'),
  special('SPECIAL');

  const AchievementCategory(this.wire);
  final String wire;

  /// A category this build does not know is still shown, among the special.
  static AchievementCategory fromWire(Object? wire) =>
      values.where((c) => c.wire == wire).firstOrNull ?? special;
}

enum XpReason {
  skillPassed('SKILL_PASSED'),
  wordActivated('WORD_ACTIVATED'),
  dailyMission('DAILY_MISSION'),
  weeklyReview('WEEKLY_REVIEW'),
  weeklyFilm('WEEKLY_FILM'),
  consistentWeek('CONSISTENT_WEEK'),
  achievement('ACHIEVEMENT'),
  shield('SHIELD'),
  avatar('AVATAR');

  const XpReason(this.wire);
  final String wire;

  static XpReason? fromWire(Object? wire) =>
      values.where((r) => r.wire == wire).firstOrNull;
}

class JourneyTotals {
  const JourneyTotals({
    required this.wordsAdded,
    required this.activeWords,
    required this.skillsCompleted,
    required this.learningDays,
  });

  final int wordsAdded;
  final int activeWords;
  final int skillsCompleted;
  final int learningDays;

  factory JourneyTotals.fromJson(Map<String, dynamic> json) => JourneyTotals(
    wordsAdded: _int(json['wordsAdded']),
    activeWords: _int(json['activeWords']),
    skillsCompleted: _int(json['skillsCompleted']),
    learningDays: _int(json['learningDays']),
  );
}

/// How this week stands against what makes a week a consistent one.
class JourneyWeek {
  const JourneyWeek({
    required this.days,
    required this.needed,
    required this.daysLeft,
  });

  final int days;
  final int needed;
  final int daysLeft;

  factory JourneyWeek.fromJson(Map<String, dynamic> json) => JourneyWeek(
    days: _int(json['days']),
    needed: _int(json['needed']),
    daysLeft: _int(json['daysLeft']),
  );
}

class JourneyXp {
  const JourneyXp({
    required this.total,
    required this.thisWeek,
    this.rules = const [],
    this.recent = const [],
  });

  final int total;
  final int thisWeek;
  final List<XpRule> rules;
  final List<XpLine> recent;

  factory JourneyXp.fromJson(Map<String, dynamic> json) => JourneyXp(
    total: _int(json['total']),
    thisWeek: _int(json['thisWeek']),
    rules: _list(json['rules'], XpRule.fromJson),
    recent: _list(json['recent'], XpLine.fromJson),
  );
}

class XpRule {
  const XpRule({required this.reason, required this.points});

  final XpReason? reason;
  final int points;

  factory XpRule.fromJson(Map<String, dynamic> json) => XpRule(
    reason: XpReason.fromWire(json['reason']),
    points: _int(json['points']),
  );
}

/// What one day's work of one kind was worth.
class XpLine {
  const XpLine({
    required this.reason,
    required this.count,
    required this.points,
    required this.day,
    this.name,
    this.boosted = false,
  });

  final XpReason? reason;
  final LocalName? name;
  final int count;
  final int points;
  final DateTime day;

  /// Multiplied by a campaign that was running that day.
  final bool boosted;

  factory XpLine.fromJson(Map<String, dynamic> json) => XpLine(
    reason: XpReason.fromWire(json['reason']),
    name: _maybe(json['name'], LocalName.fromJson),
    count: _int(json['count']),
    points: _int(json['points']),
    day: DateTime.parse(json['day'] as String),
    boosted: json['campaign'] != null,
  );
}

/// The shields, or the avatar's stages: every rank, and where the learner is.
class RankLadder {
  const RankLadder({
    required this.ranks,
    this.current,
    this.next,
    this.progress,
  });

  final List<RewardRank> ranks;

  /// Null before the first shield.
  final RewardRank? current;

  /// Null at the top.
  final RewardRank? next;

  /// 0 to 1 towards [next].
  final double? progress;

  /// The rank before [rank]: what it is an upgrade from.
  RewardRank? before(RewardRank rank) {
    final i = ranks.indexWhere((r) => r.key == rank.key);
    return i > 0 ? ranks[i - 1] : null;
  }

  factory RankLadder.fromJson(Map<String, dynamic> json) {
    final ranks = _list(json['ranks'], RewardRank.fromJson);
    RewardRank? named(Object? key) =>
        ranks.where((r) => r.key == key).firstOrNull;
    return RankLadder(
      ranks: ranks,
      current: named(json['current']),
      next: named(json['next']),
      progress: json['progress'] == null ? null : _share(json['progress']),
    );
  }
}

class RewardRank {
  const RewardRank({
    required this.key,
    required this.name,
    required this.look,
    required this.color,
    required this.reached,
    this.xp,
    this.reachedAt,
    this.requirements = const [],
  });

  final String key;
  final LocalName name;

  /// Which drawing, 1 to 5. The server says which; the app has the drawings.
  final int look;

  /// 0xAARRGGBB, as the team chose it.
  final int color;
  final int? xp;
  final bool reached;
  final DateTime? reachedAt;
  final List<RankRequirement> requirements;

  factory RewardRank.fromJson(Map<String, dynamic> json) => RewardRank(
    key: json['key'] as String,
    name: LocalName.fromJson(_map(json['name'])),
    look: _int(json['look']).clamp(1, 5),
    color: colorOf(json['color']) ?? 0xFF8A7CF0,
    xp: (json['xp'] as num?)?.toInt(),
    reached: json['reached'] as bool? ?? false,
    reachedAt: _when(json['reachedAt']),
    requirements: _list(json['requirements'], RankRequirement.fromJson),
  );

  static int? colorOf(Object? hex) {
    final value = hex is String ? int.tryParse(hex.replaceFirst('#', ''), radix: 16) : null;
    return value == null ? null : 0xFF000000 | value;
  }
}

class RankRequirement {
  const RankRequirement({
    required this.metric,
    required this.value,
    required this.target,
    required this.met,
  });

  final RewardMetric? metric;
  final int value;
  final int target;
  final bool met;

  factory RankRequirement.fromJson(Map<String, dynamic> json) =>
      RankRequirement(
        metric: RewardMetric.fromWire(json['metric']),
        value: _int(json['value']),
        target: _int(json['target']),
        met: json['met'] as bool? ?? false,
      );
}

class AchievementList {
  const AchievementList({
    required this.unlocked,
    required this.total,
    required this.items,
  });

  final int unlocked;
  final int total;
  final List<Achievement> items;

  factory AchievementList.fromJson(Map<String, dynamic> json) =>
      AchievementList(
        unlocked: _int(json['unlocked']),
        total: _int(json['total']),
        items: _list(json['items'], Achievement.fromJson),
      );
}

class Achievement {
  const Achievement({
    required this.key,
    required this.category,
    required this.title,
    required this.description,
    required this.metric,
    required this.value,
    required this.target,
    this.xp,
    this.unlockedAt,
    this.endsOn,
  });

  final String key;
  final AchievementCategory category;
  final LocalName title;
  final LocalName description;
  final RewardMetric? metric;
  final int value;
  final int target;
  final int? xp;
  final DateTime? unlockedAt;

  /// The last day it can be earned, for one that is not there for good.
  final DateTime? endsOn;

  bool get unlocked => unlockedAt != null;

  factory Achievement.fromJson(Map<String, dynamic> json) => Achievement(
    key: json['key'] as String,
    category: AchievementCategory.fromWire(json['category']),
    title: LocalName.fromJson(_map(json['title'])),
    description: LocalName.fromJson(_map(json['description'])),
    metric: RewardMetric.fromWire(json['metric']),
    value: _int(json['value']),
    target: _int(json['target']),
    xp: (json['xp'] as num?)?.toInt(),
    unlockedAt: _when(json['unlockedAt']),
    endsOn: json['endsOn'] == null
        ? null
        : DateTime.parse(json['endsOn'] as String),
  );
}

enum MilestoneKind { shield, avatar, achievement }

/// Something within reach, and exactly what is missing for it.
class JourneyMilestone {
  const JourneyMilestone({
    required this.kind,
    required this.key,
    required this.name,
    required this.look,
    required this.share,
    this.description,
    this.color,
    this.category,
    this.xp,
    this.gaps = const [],
  });

  final MilestoneKind kind;
  final String key;
  final LocalName name;
  final LocalName? description;
  final int look;
  final int? color;
  final AchievementCategory? category;
  final int? xp;

  /// 0 to 1, how close it is.
  final double share;
  final List<MilestoneGap> gaps;

  factory JourneyMilestone.fromJson(Map<String, dynamic> json) =>
      JourneyMilestone(
        kind: switch (json['kind']) {
          'SHIELD' => MilestoneKind.shield,
          'AVATAR' => MilestoneKind.avatar,
          _ => MilestoneKind.achievement,
        },
        key: json['key'] as String,
        name: LocalName.fromJson(_map(json['name'])),
        description: _maybe(json['description'], LocalName.fromJson),
        look: _int(json['look']).clamp(1, 5),
        color: RewardRank.colorOf(json['color']),
        category: json['category'] == null
            ? null
            : AchievementCategory.fromWire(json['category']),
        xp: (json['xp'] as num?)?.toInt(),
        share: _share(json['share']),
        gaps: _list(json['gaps'], MilestoneGap.fromJson),
      );
}

class MilestoneGap {
  const MilestoneGap({
    required this.metric,
    required this.value,
    required this.target,
    required this.remaining,
  });

  final RewardMetric? metric;
  final int value;
  final int target;
  final int remaining;

  factory MilestoneGap.fromJson(Map<String, dynamic> json) => MilestoneGap(
    metric: RewardMetric.fromWire(json['metric']),
    value: _int(json['value']),
    target: _int(json['target']),
    remaining: _int(json['remaining']),
  );
}

/// A few days on which some work is worth more.
class RewardCampaign {
  const RewardCampaign({
    required this.key,
    required this.name,
    required this.multiplier,
    required this.endsOn,
    this.reasons = const [],
  });

  final String key;
  final LocalName name;
  final double multiplier;
  final DateTime endsOn;

  /// What it covers. Empty is everything.
  final List<XpReason> reasons;

  factory RewardCampaign.fromJson(Map<String, dynamic> json) => RewardCampaign(
    key: json['key'] as String,
    name: LocalName.fromJson(_map(json['name'])),
    multiplier: (json['multiplier'] as num?)?.toDouble() ?? 1,
    endsOn: DateTime.parse(json['endsOn'] as String),
    reasons: [
      for (final r in json['reasons'] as List<dynamic>? ?? const [])
        ?XpReason.fromWire(r),
    ],
  );
}

/// What was earned and has not been shown yet.
class Celebration {
  const Celebration({
    required this.asOf,
    required this.first,
    required this.xp,
    this.shield,
    this.avatar,
    this.achievements = const [],
  });

  /// Sent back exactly as it came once this has been shown.
  final String asOf;

  /// Everything earned before the learner first saw this page.
  final bool first;
  final int xp;
  final RewardRank? shield;
  final RewardRank? avatar;
  final List<Achievement> achievements;

  /// Points and nothing else: worth a word in passing, and no more.
  bool get onlyXp =>
      !first && shield == null && avatar == null && achievements.isEmpty;

  factory Celebration.fromJson(Map<String, dynamic> json) => Celebration(
    asOf: json['asOf'] as String,
    first: json['first'] as bool? ?? false,
    xp: _int(json['xp']),
    shield: _maybe(json['shield'], RewardRank.fromJson),
    avatar: _maybe(json['avatar'], RewardRank.fromJson),
    achievements: _list(json['achievements'], Achievement.fromJson),
  );
}
