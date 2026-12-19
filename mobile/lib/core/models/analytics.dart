import 'dart:math';

import 'enums.dart';

/// One thing the learner did on screen, for the admin area (ADR-125).
///
/// Every one has its own [id], made when the thing happens and sent with it, so
/// the server stores it once however many times it is delivered (ADR-143).
///
/// Telemetry, not state: nothing the app shows is ever read back from these,
/// and a batch that never arrives costs a chart one data point. That is why
/// sending them involves no business logic and leaves rule R1 untouched — the
/// phone reports what happened; the server decides what it means.
///
/// Holds no free text the learner typed. [props] is a flat map of flags,
/// counts and short identifiers (a glossary word is a word of the passage,
/// not something the learner wrote).
class ClientEvent {
  ClientEvent({
    required this.name,
    DateTime? at,
    this.appSessionId,
    this.sessionId,
    this.wordId,
    this.skill,
    this.attempt,
    this.result,
    this.durationMs,
    this.level,
    this.screen,
    this.props,
    String? id,
  })  : at = at ?? DateTime.now(),
        id = id ?? newId();

  /// The event's identity — a random UUID, version 4.
  final String id;

  final String name;
  final DateTime at;
  final String? appSessionId;
  final String? sessionId;
  final String? wordId;
  final SkillType? skill;
  final int? attempt;
  final String? result;
  final int? durationMs;
  final String? level;
  final String? screen;
  final Map<String, Object?>? props;

  static final Random _random = Random.secure();

  static String newId() {
    final b = List<int>.generate(16, (_) => _random.nextInt(256));
    b[6] = (b[6] & 0x0f) | 0x40;
    b[8] = (b[8] & 0x3f) | 0x80;
    final h = b.map((x) => x.toRadixString(16).padLeft(2, '0')).join();
    return '${h.substring(0, 8)}-${h.substring(8, 12)}-${h.substring(12, 16)}-'
        '${h.substring(16, 20)}-${h.substring(20)}';
  }

  Map<String, dynamic> toJson() => {
        'eventId': id,
        'name': name,
        'at': at.toUtc().toIso8601String(),
        if (appSessionId != null) 'appSessionId': appSessionId,
        if (sessionId != null) 'sessionId': sessionId,
        if (wordId != null) 'wordId': wordId,
        if (skill != null) 'skill': skill!.wire,
        if (attempt != null) 'attempt': attempt,
        if (result != null) 'result': result,
        if (durationMs != null) 'durationMs': durationMs,
        if (level != null) 'level': level,
        if (screen != null) 'screen': screen,
        if (props != null && props!.isNotEmpty) 'props': props,
      };
}

/// The names the server accepts from a phone — `AnalyticsEventNames.ClientNames`.
///
/// Only what the phone alone can see. A skill passed, a word activated, a
/// review completed, a learning session begun: those are the server's to say,
/// and it refuses them from here (`docs/11-EVENT-DICTIONARY.md`).
abstract final class ClientEvents {
  static const appOpen = 'app_open';
  static const appBackground = 'app_background';
  static const sessionStart = 'session_start';
  static const sessionEnd = 'session_end';
  static const screenViewed = 'screen_viewed';
  static const screenLeft = 'screen_left';
  static const translationOpened = 'translation_opened';
  static const audioPlayed = 'audio_played';
  static const audioReplayed = 'audio_replayed';
  static const audioPaused = 'audio_paused';
  static const audioCompleted = 'audio_completed';
  static const hintUsed = 'hint_used';
  static const feedbackViewed = 'feedback_viewed';
  static const exerciseExited = 'exercise_exited';
  static const notificationOpened = 'notification_opened';
  static const apiError = 'api_error';
  static const emptyStateShown = 'empty_state_shown';
  static const dailyMissionViewed = 'daily_mission_viewed';
}
