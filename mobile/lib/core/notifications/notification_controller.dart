import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api/api_providers.dart';
import '../models/models.dart';
import '../storage/preferences_providers.dart';
import 'notification_scheduler.dart';

/// The platform side of notifications. Overridden in tests with a fake, which
/// is the only way to assert what the app actually asked the phone to do.
final notificationSchedulerProvider = Provider<NotificationScheduler>(
  (ref) => DeviceNotificationScheduler(),
);

/// What a tapped notification carries: which one it was, and where it leads.
@immutable
class NotificationTap {
  const NotificationTap(this.id, this.link);

  final String id;
  final String link;

  static String encode(PlannedNotification n) =>
      jsonEncode({'id': n.id, 'link': n.deepLink});

  /// Null for one left behind by a build before 1.5.0, which carries nothing.
  static NotificationTap? decode(String? payload) {
    if (payload == null || payload.isEmpty) return null;
    try {
      final json = jsonDecode(payload);
      if (json case {'id': final String id, 'link': final String link}) {
        return NotificationTap(id, link);
      }
    } on FormatException {
      // Not ours.
    }
    return null;
  }
}

/// Keeps this phone holding the notifications the server wants it to
/// (ADR-147), and tells the server what became of the ones it had.
///
/// Both happen in one exchange. The phone says "that one was shown, that one
/// was opened", and is given the list for the days ahead. It decides nothing:
/// not which, not when, not what they say (R1).
class NotificationController {
  NotificationController(this._ref);

  final Ref _ref;

  Future<void>? _running;
  bool _again = false;

  /// Moves on when the account leaves, so an answer still on its way for one
  /// learner is never set on the phone for the next.
  int _account = 0;

  /// Reports, fetches, and replaces what is pending.
  ///
  /// Called when the app arrives, when it is left, and after anything that
  /// changed the learner's day — which is what takes back tonight's reminder
  /// once the mission is done.
  ///
  /// Never throws: a learner blocked from their hub because this was slow
  /// would be a far worse bug than a missing notification. One at a time, and
  /// a call made during another runs once after it.
  Future<void> refresh({bool askAgain = false}) {
    if (_running case final running?) {
      _again = true;
      return running;
    }
    return _running = _refresh(askAgain).whenComplete(() {
      _running = null;
      if (_again) {
        _again = false;
        refresh();
      }
    });
  }

  Future<void> _refresh(bool askAgain) async {
    final store = _ref.read(appPreferencesProvider);
    final scheduler = _ref.read(notificationSchedulerProvider);
    final account = _account;
    try {
      // Checked every time: a learner can take the permission back in the
      // phone's settings, and scheduling without it succeeds and shows
      // nothing. Whether to ask is the scheduler's business.
      final allowed = await scheduler.initialize(askAgain: askAgain);
      await _noticeWhatFired(allowed);

      final reports = store.notificationReports;
      final planned = await _ref.read(wordOsApiProvider).syncNotifications(
            timeZone: scheduler.timeZone,
            allowed: allowed,
            // Where the switch lived before 1.5.0. The server reads it once.
            enabled: store.remindersEnabled,
            reports: [
              for (final r in reports) ?NotificationReport.decode(r),
            ],
          );

      if (account != _account) return;

      // Only what was sent. A tap that arrived meanwhile waits its turn.
      await store.setNotificationReports([
        for (final r in store.notificationReports)
          if (!reports.contains(r)) r,
      ]);

      final now = DateTime.now();
      final ahead = [
        for (final n in planned)
          // A phone set to the wrong time could be handed one already past,
          // and would raise it at once.
          if (n.localTime.isAfter(now) && n.id.isNotEmpty) n,
      ];
      await scheduler.schedule([
        for (final (i, n) in ahead.indexed)
          ScheduledNotification(
            // Position in the list: every pass replaces the last.
            id: i,
            title: n.title,
            body: n.body,
            at: n.localTime,
            payload: NotificationTap.encode(n),
          ),
      ]);
      await store.setNotificationsHeld([
        for (final (i, n) in ahead.indexed)
          '$i|${n.id}|${n.localTime.toUtc().toIso8601String()}',
      ]);
    } catch (error, stack) {
      // Reported, not shown. What the phone already holds stays as it is.
      if (kDebugMode) debugPrintStack(label: '$error', stackTrace: stack);
    }
  }

  /// Turns the ones whose time has gone by into reports.
  ///
  /// The system takes a notification off its pending list when it raises it.
  /// So one that is due and gone was shown, and one that is due and still
  /// there was not: the app was force-stopped, or the alarm has yet to go off
  /// and the learner got here first. Kept on the phone until the server has
  /// them, because this may be happening with no signal.
  Future<void> _noticeWhatFired(bool allowed) async {
    final store = _ref.read(appPreferencesProvider);
    final held = store.notificationsHeld;
    if (held.isEmpty) return;

    final now = DateTime.now();
    final pending =
        await _ref.read(notificationSchedulerProvider).pendingIds();
    final waiting = <String>[];
    final reports = <String>[];
    for (final entry in held) {
      final parts = entry.split('|');
      final at = parts.length == 3 ? DateTime.tryParse(parts[2]) : null;
      if (at == null) continue;
      if (at.isAfter(now)) {
        waiting.add(entry);
        continue;
      }
      final shown = allowed && !pending.contains(int.tryParse(parts[0]));
      reports.add((shown
              ? NotificationReport(parts[1], NotificationReport.delivered, at)
              : NotificationReport(parts[1], NotificationReport.failed, now,
                  reason: allowed ? 'not_fired' : 'not_allowed'))
          .encode());
    }
    if (reports.isEmpty) return;
    await store.setNotificationReports([...store.notificationReports, ...reports]);
    await store.setNotificationsHeld(waiting);
  }

  /// The learner tapped one. Written down first, so it is not lost if there is
  /// no signal or the app is closed before the server hears of it.
  Future<void> opened(NotificationTap tap) async {
    final store = _ref.read(appPreferencesProvider);
    await store.setNotificationReports([
      ...store.notificationReports,
      NotificationReport(tap.id, NotificationReport.opened, DateTime.now())
          .encode(),
    ]);
    await refresh();
  }

  /// Saves the learner's choices and applies them at once: a switch that does
  /// nothing until tomorrow reads as broken.
  ///
  /// Throws what the server answered, for the screen to say.
  Future<NotificationPreferences> save(NotificationPreferences wanted,
      {bool askAgain = false}) async {
    final saved =
        await _ref.read(wordOsApiProvider).saveNotificationPreferences(wanted);
    await refresh(askAgain: askAgain);
    return saved;
  }

  /// The account is leaving this phone, and what was planned for it goes with
  /// it: a pending notification would speak of somebody else's words.
  Future<void> forget() async {
    _account++;
    final store = _ref.read(appPreferencesProvider);
    await store.setNotificationsHeld(const []);
    await store.setNotificationReports(const []);
    try {
      await _ref.read(notificationSchedulerProvider).cancelAll();
    } catch (_) {
      // Nothing here is worth a failure the learner can see.
    }
  }
}

final notificationControllerProvider = Provider<NotificationController>(
  NotificationController.new,
);

/// The learner's notification choices, for Settings.
final notificationPreferencesProvider =
    FutureProvider.autoDispose<NotificationPreferences>(
  (ref) => ref.watch(wordOsApiProvider).notificationPreferences(),
);
