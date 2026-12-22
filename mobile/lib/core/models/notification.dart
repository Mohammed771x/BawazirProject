import 'package:flutter/foundation.dart';

/// A notification this phone should raise (ADR-147).
///
/// Finished before it arrives: what it says, when, and where a tap goes. A
/// local notification fires with no network and usually with the app closed,
/// so there is nobody to ask when it goes off (R1).
@immutable
class PlannedNotification {
  const PlannedNotification({
    required this.id,
    required this.title,
    required this.body,
    required this.localTime,
    required this.deepLink,
  });

  /// The server's own row for it. What the phone reports goes by this.
  final String id;
  final String title;
  final String body;

  /// Wall-clock time on this phone, which is what a learner means by "in the
  /// evening" — not an instant worked out somewhere else.
  final DateTime localTime;

  final String deepLink;

  factory PlannedNotification.fromJson(Map<String, dynamic> json) =>
      PlannedNotification(
        id: json['id'] as String? ?? '',
        title: json['title'] as String? ?? '',
        body: json['body'] as String? ?? '',
        // No zone in it, so it is read as this phone's local time.
        localTime: DateTime.tryParse(json['localTime'] as String? ?? '') ??
            DateTime.fromMillisecondsSinceEpoch(0),
        deepLink: json['deepLink'] as String? ?? '',
      );
}

/// Something that happened to a notification, kept until the server has it.
@immutable
class NotificationReport {
  const NotificationReport(this.id, this.event, this.at, {this.reason});

  static const delivered = 'DELIVERED';
  static const opened = 'OPENED';
  static const failed = 'FAILED';

  final String id;
  final String event;
  final DateTime at;
  final String? reason;

  Map<String, dynamic> toJson() => {
        'id': id,
        'event': event,
        'at': at.toUtc().toIso8601String(),
        if (reason != null) 'reason': reason,
      };

  String encode() => [id, event, at.toUtc().toIso8601String(), reason ?? ''].join('|');

  static NotificationReport? decode(String text) {
    final parts = text.split('|');
    if (parts.length != 4) return null;
    final at = DateTime.tryParse(parts[2]);
    return at == null
        ? null
        : NotificationReport(parts[0], parts[1], at,
            reason: parts[3].isEmpty ? null : parts[3]);
  }
}

/// When in the day a learner wants to hear from the app.
enum PreferredTime {
  morning('MORNING'),
  afternoon('AFTERNOON'),
  evening('EVENING');

  const PreferredTime(this.wire);
  final String wire;

  static PreferredTime fromWire(String? wire) =>
      values.firstWhere((v) => v.wire == wire, orElse: () => evening);
}

/// What this learner wants to hear about, and when. The account's, not the
/// phone's (ADR-147).
@immutable
class NotificationPreferences {
  const NotificationPreferences({
    this.enabled = true,
    this.time = PreferredTime.evening,
    this.quietFrom = '22:00',
    this.quietUntil = '07:00',
    this.skill = true,
    this.review = true,
    this.mission = true,
    this.film = true,
    this.progress = true,
    this.filmAvailable = true,
    this.hours = const {
      PreferredTime.morning: 8,
      PreferredTime.afternoon: 14,
      PreferredTime.evening: 20,
    },
  });

  final bool enabled;
  final PreferredTime time;

  /// `HH:mm`, on the learner's own clock.
  final String quietFrom;
  final String quietUntil;

  final bool skill;
  final bool review;
  final bool mission;
  final bool film;
  final bool progress;

  /// Whether there is a weekly film to be told about. The server's to say: it
  /// can be switched off, and a choice about it would then do nothing.
  final bool filmAvailable;

  /// The hour each choice stands for. The server's to decide (R3).
  final Map<PreferredTime, int> hours;

  NotificationPreferences copyWith({
    bool? enabled,
    PreferredTime? time,
    String? quietFrom,
    String? quietUntil,
    bool? skill,
    bool? review,
    bool? mission,
    bool? film,
    bool? progress,
  }) =>
      NotificationPreferences(
        enabled: enabled ?? this.enabled,
        time: time ?? this.time,
        quietFrom: quietFrom ?? this.quietFrom,
        quietUntil: quietUntil ?? this.quietUntil,
        skill: skill ?? this.skill,
        review: review ?? this.review,
        mission: mission ?? this.mission,
        film: film ?? this.film,
        progress: progress ?? this.progress,
        filmAvailable: filmAvailable,
        hours: hours,
      );

  factory NotificationPreferences.fromJson(Map<String, dynamic> json) {
    bool flag(String name) => json[name] as bool? ?? true;
    return NotificationPreferences(
      enabled: flag('notificationsEnabled'),
      time: PreferredTime.fromWire(json['preferredTime'] as String?),
      quietFrom: json['quietHoursStart'] as String? ?? '22:00',
      quietUntil: json['quietHoursEnd'] as String? ?? '07:00',
      skill: flag('skillNotificationsEnabled'),
      review: flag('reviewNotificationsEnabled'),
      mission: flag('dailyMissionNotificationsEnabled'),
      film: flag('weeklyFilmNotificationsEnabled'),
      progress: flag('progressNotificationsEnabled'),
      filmAvailable: json['weeklyFilmAvailable'] == true,
      hours: {
        for (final t in (json['times'] as List<dynamic>? ?? const [])
            .whereType<Map<String, dynamic>>())
          PreferredTime.fromWire(t['time'] as String?):
              (t['hour'] as num?)?.toInt() ?? 0,
      },
    );
  }

  Map<String, dynamic> toJson() => {
        'notificationsEnabled': enabled,
        'preferredTime': time.wire,
        'quietHoursStart': quietFrom,
        'quietHoursEnd': quietUntil,
        'skillNotificationsEnabled': skill,
        'reviewNotificationsEnabled': review,
        'dailyMissionNotificationsEnabled': mission,
        'weeklyFilmNotificationsEnabled': film,
        'progressNotificationsEnabled': progress,
      };
}
