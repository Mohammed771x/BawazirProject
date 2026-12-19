import 'enums.dart';
import 'review.dart';
import 'session.dart';

/// What today is made of (ADR-145). `GET /api/daily-mission`.
///
/// Everything here was decided on the server — which words, how many, what is
/// suggested, what is finished. The app draws it and starts what is tapped
/// (rule R1).
enum MissionKind {
  coreSkillDuties('CORE_SKILL_DUTIES'),
  reinforcement('SUPPLEMENTAL_VOCABULARY_REVIEW'),
  weeklyFilm('WEEKLY_FILM'),

  /// Nothing to make a mission of: the free lessons are offered instead.
  freePractice('FREE_PRACTICE');

  const MissionKind(this.wire);
  final String wire;

  /// A kind this build has never heard of is shown as a day with the free
  /// lessons in it: always true, and never an empty screen.
  static MissionKind fromWire(String? value) =>
      values.where((k) => k.wire == value).firstOrNull ?? freePractice;
}

/// How far one part of the day has got.
enum MissionStepStatus {
  locked('LOCKED'),
  available('AVAILABLE'),
  inProgress('IN_PROGRESS'),
  completed('COMPLETED');

  const MissionStepStatus(this.wire);
  final String wire;

  static MissionStepStatus fromWire(String? value) =>
      values.where((s) => s.wire == value).firstOrNull ?? available;
}

enum ReinforcementMode {
  multipleChoice('MULTIPLE_CHOICE'),
  reading('READING'),
  listening('LISTENING');

  const ReinforcementMode(this.wire);
  final String wire;

  static ReinforcementMode? fromWire(String? value) =>
      values.where((m) => m.wire == value).firstOrNull;
}

class DailyMission {
  const DailyMission({
    required this.enabled,
    this.missionId,
    this.date,
    this.kind = MissionKind.freePractice,
    this.completed = false,
    this.notice,
    this.progress = const MissionProgress(),
    this.recommended,
    this.skills = const [],
    this.reinforcement,
    this.film,
  });

  factory DailyMission.fromJson(Map<String, dynamic> json) => DailyMission(
        enabled: json['enabled'] as bool? ?? false,
        missionId: json['missionId'] as String?,
        date: DateTime.tryParse(json['date'] as String? ?? ''),
        kind: MissionKind.fromWire(json['kind'] as String?),
        completed: json['status'] == 'COMPLETED',
        notice: json['notice'] as String?,
        progress: MissionProgress.fromJson(_map(json['progress'])),
        recommended: json['recommended'] == null
            ? null
            : MissionSuggestion.fromJson(_map(json['recommended'])),
        skills: _maps(json['skills']).map(MissionSkill.fromJson).toList(),
        reinforcement: json['reinforcement'] == null
            ? null
            : MissionReinforcement.fromJson(_map(json['reinforcement'])),
        film: json['film'] == null
            ? null
            : MissionFilm.fromJson(_map(json['film'])),
      );

  /// False when the Owner has switched the Daily Mission off: the app is then
  /// exactly what it was without it.
  final bool enabled;
  final String? missionId;
  final DateTime? date;
  final MissionKind kind;
  final bool completed;

  /// Why today looks like this, as a key the app puts into words (ADR-035).
  final String? notice;
  final MissionProgress progress;
  final MissionSuggestion? recommended;
  final List<MissionSkill> skills;
  final MissionReinforcement? reinforcement;
  final MissionFilm? film;
}

class MissionProgress {
  const MissionProgress({
    this.total = 0,
    this.completed = 0,
    this.remaining = 0,
    this.percentage = 0,
  });

  factory MissionProgress.fromJson(Map<String, dynamic> json) =>
      MissionProgress(
        total: _int(json['total']),
        completed: _int(json['completed']),
        remaining: _int(json['remaining']),
        percentage: _int(json['percentage']),
      );

  final int total;
  final int completed;
  final int remaining;

  /// 0–100, as the server counted it.
  final int percentage;
}

/// What the server would have the learner do next. A suggestion: every other
/// activity on the screen starts too.
class MissionSuggestion {
  const MissionSuggestion({required this.skill, required this.wordCount});

  factory MissionSuggestion.fromJson(Map<String, dynamic> json) =>
      MissionSuggestion(
        skill: SkillType.fromWire(json['skill'] as String? ?? 'READING'),
        wordCount: _int(json['wordCount']),
      );

  final SkillType skill;
  final int wordCount;
}

class MissionWord {
  const MissionWord({
    required this.wordId,
    required this.text,
    required this.meaning,
    this.completed = false,
    this.active = false,
    this.incorrectAttempts,
  });

  factory MissionWord.fromJson(Map<String, dynamic> json) => MissionWord(
        wordId: json['wordId'] as String? ?? '',
        text: json['text'] as String? ?? '',
        meaning: json['meaning'] as String? ?? '',
        completed: json['completed'] as bool? ?? false,
        active: json['state'] == 'ACTIVE',
        incorrectAttempts: (json['incorrectAttempts'] as num?)?.toInt(),
      );

  final String wordId;
  final String text;
  final String meaning;
  final bool completed;
  final bool active;

  /// How often it has been missed, when that is why it is here.
  final int? incorrectAttempts;
}

class MissionSkill {
  const MissionSkill({
    required this.skill,
    required this.status,
    required this.total,
    required this.completed,
    required this.remaining,
    this.waitingAfterThis = 0,
    this.words = const [],
  });

  factory MissionSkill.fromJson(Map<String, dynamic> json) => MissionSkill(
        skill: SkillType.fromWire(json['skill'] as String? ?? 'READING'),
        status: MissionStepStatus.fromWire(json['status'] as String?),
        total: _int(json['total']),
        completed: _int(json['completed']),
        remaining: _int(json['remaining']),
        waitingAfterThis: _int(json['waitingAfterThis']),
        words: _maps(json['words']).map(MissionWord.fromJson).toList(),
      );

  final SkillType skill;
  final MissionStepStatus status;
  final int total;
  final int completed;
  final int remaining;

  /// Due as well, and beyond today's sitting.
  final int waitingAfterThis;
  final List<MissionWord> words;
}

class MissionReinforcement {
  const MissionReinforcement({this.words = const [], this.modes = const []});

  factory MissionReinforcement.fromJson(Map<String, dynamic> json) =>
      MissionReinforcement(
        words: _maps(json['words']).map(MissionWord.fromJson).toList(),
        modes: [
          for (final m in _maps(json['modes']))
            // A way of reviewing this build cannot play is not offered.
            if (ReinforcementMode.fromWire(m['mode'] as String?) case final mode?)
              MissionMode(
                mode: mode,
                status: MissionStepStatus.fromWire(m['status'] as String?),
                available: m['available'] as bool? ?? true,
                accuracy: (m['accuracy'] as num?)?.toDouble(),
              ),
        ],
      );

  /// The same words, whichever way they are gone over.
  final List<MissionWord> words;
  final List<MissionMode> modes;
}

class MissionMode {
  const MissionMode({
    required this.mode,
    this.status = MissionStepStatus.available,
    this.available = true,
    this.accuracy,
  });

  final ReinforcementMode mode;
  final MissionStepStatus status;

  /// False while an official exercise at that skill is still open.
  final bool available;

  /// 0–100, of the last finished round.
  final double? accuracy;
}

enum FilmState {
  generating('GENERATING'),
  ready('READY'),
  failed('FAILED');

  const FilmState(this.wire);
  final String wire;

  static FilmState fromWire(String? value) =>
      values.where((s) => s.wire == value).firstOrNull ?? generating;
}

class MissionFilm {
  const MissionFilm({
    required this.state,
    this.title = '',
    this.watched = false,
    this.canRetry = false,
    this.review = MissionStepStatus.locked,
    this.reviewAccuracy,
    this.words = const [],
  });

  factory MissionFilm.fromJson(Map<String, dynamic> json) => MissionFilm(
        state: FilmState.fromWire(json['status'] as String?),
        title: json['title'] as String? ?? '',
        watched: json['watched'] as bool? ?? false,
        canRetry: json['canRetry'] as bool? ?? false,
        review: MissionStepStatus.fromWire(json['reviewStatus'] as String?),
        reviewAccuracy: (json['reviewAccuracy'] as num?)?.toDouble(),
        words: _maps(json['words']).map(MissionWord.fromJson).toList(),
      );

  final FilmState state;
  final String title;
  final bool watched;
  final bool canRetry;

  /// The questions after it, which open when it has been watched.
  final MissionStepStatus review;
  final double? reviewAccuracy;

  /// Every word of the week, in the film or not.
  final List<MissionWord> words;
}

/// What going over the words turned out to be: a round of questions, or a
/// passage. Exactly one of the two.
class ReinforcementStart {
  const ReinforcementStart({this.review, this.session});

  factory ReinforcementStart.fromJson(Map<String, dynamic> json) =>
      ReinforcementStart(
        review: json['review'] == null
            ? null
            : WeeklyReviewSession.fromJson(_map(json['review'])),
        session: json['session'] == null
            ? null
            : SkillSession.fromJson(_map(json['session'])),
      );

  final WeeklyReviewSession? review;
  final SkillSession? session;
}

int _int(Object? value) => (value as num?)?.toInt() ?? 0;

Map<String, dynamic> _map(Object? value) =>
    (value as Map?)?.cast<String, dynamic>() ?? const {};

List<Map<String, dynamic>> _maps(Object? value) =>
    ((value as List?) ?? const [])
        .whereType<Map>()
        .map((e) => e.cast<String, dynamic>())
        .toList();
