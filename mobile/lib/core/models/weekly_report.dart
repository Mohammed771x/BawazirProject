import 'enums.dart';
import 'progress.dart';

typedef _Json = Map<String, dynamic>;

class ReportSummary {
  ReportSummary.fromJson(Map<String, dynamic> json)
    : id = json['id'] as String,
      start = DateTime.parse(json['weekStart'] as String),
      end = DateTime.parse(json['weekEnd'] as String),
      learningDays = json['learningDays'] as int,
      activated = json['totalWordsActivated'] as int,
      unread = json['viewedAt'] == null;

  final String id;
  final DateTime start, end;
  final int learningDays, activated;
  final bool unread;
}

class WeeklyReport {
  factory WeeklyReport.fromJson(Map<String, dynamic> json) {
    final snapshot = json['snapshot'] as _Json;
    return WeeklyReport._(json, snapshot, snapshot['stats'] as _Json);
  }

  WeeklyReport._(_Json json, _Json snapshot, _Json stats)
    : id = json['id'] as String,
      start = DateTime.parse(json['weekStart'] as String),
      end = DateTime.parse(json['weekEnd'] as String),
      unread = json['viewedAt'] == null,
      message = snapshot['message'] as String,
      goalDays = snapshot['goalDays'] as int,
      goalMet = snapshot['goalMet'] as bool,
      added = stats['added'] as int,
      practiced = stats['practiced'] as int,
      completedAllSkills = stats['completedAllSkills'] as int,
      activated = stats['activated'] as int,
      active = stats['active'] as int,
      learningDays = stats['learningDays'] as int,
      sessions = stats['sessions'] as int,
      practice = stats['practice'] as int,
      skillsCompleted = stats['skillsCompleted'] as int,
      durationMs = stats['durationMs'] as int?,
      missions = stats['missions'] as int,
      missionsCompleted = stats['missionsCompleted'] as int,
      missionRate = (stats['missionRate'] as num?)?.toDouble(),
      learnedDates = (stats['learnedDates'] as List)
          .cast<String>()
          .map(DateTime.parse)
          .toSet(),
      skills = (stats['skills'] as List)
          .cast<_Json>()
          .map(ReportSkill.fromJson)
          .toList(),
      review = ReportReview.fromJson(stats['review'] as _Json),
      changes = (snapshot['changes'] as List)
          .cast<_Json>()
          .map(ReportChange.fromJson)
          .toList();

  final String id, message;
  final DateTime start, end;
  final bool unread, goalMet;
  final int goalDays, added, practiced, completedAllSkills, activated, active;
  final int learningDays,
      sessions,
      practice,
      skillsCompleted,
      missions,
      missionsCompleted;
  final int? durationMs;
  final double? missionRate;
  final Set<DateTime> learnedDates;
  final List<ReportSkill> skills;
  final ReportReview review;
  final List<ReportChange> changes;
}

class ReportSkill {
  ReportSkill.fromJson(Map<String, dynamic> json)
    : skill = SkillType.fromWire(json['skill'] as String),
      attempts = json['attempts'] as int,
      first = (json['firstAttemptAccuracy'] as num?)?.toDouble(),
      overall = (json['overallAccuracy'] as num?)?.toDouble(),
      retries = (json['retryRate'] as num?)?.toDouble();

  final SkillType skill;
  final int attempts;
  final double? first, overall, retries;
}

class ReportReview {
  ReportReview.fromJson(Map<String, dynamic> json)
    : words = json['words'] as int,
      correct = json['correct'] as int,
      incorrect = json['incorrect'] as int,
      first = (json['firstAttemptAccuracy'] as num?)?.toDouble(),
      overall = (json['overallAccuracy'] as num?)?.toDouble();

  final int words, correct, incorrect;
  final double? first, overall;
}

class ReportChange {
  ReportChange.fromJson(Map<String, dynamic> json)
    : metric = json['metric'] as String,
      current = json['current'] as int,
      previous = json['previous'] as int,
      direction = ProgressVerdict.fromWire(json['direction'] as String);

  final String metric;
  final int current, previous;
  final ProgressVerdict direction;
}
