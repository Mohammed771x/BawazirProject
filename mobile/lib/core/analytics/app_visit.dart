import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../models/models.dart';
import '../storage/app_preferences.dart';
import '../storage/preferences_providers.dart';

/// Which application session this phone is in (ADR-143).
///
/// A session is a visit: it survives the app going to the background and even
/// being killed there, and ends when nothing has happened for the server's
/// session timeout. That is why its id is kept on the device — a phone that
/// drops the app from memory while the learner answers a message has not made
/// them visit twice. It is telemetry about this phone and not learning state,
/// so rule R4 has nothing to say about it.
class AppVisitTracker {
  AppVisitTracker(this._preferences) : _visit = _preferences.lastVisit;

  final AppPreferences _preferences;
  AppVisit? _visit;
  DateTime? _savedAt;

  /// Whether the last [arrive] began a session rather than resumed one.
  bool isNew = false;

  String? get id => _visit?.id;

  int get timeoutMinutes => _visit?.timeoutMinutes ?? AppVisit.defaultTimeoutMinutes;

  /// The server's number, from its answer to a batch (rule R3).
  set timeoutMinutes(int minutes) {
    final visit = _visit;
    if (visit == null || minutes <= 0 || minutes == visit.timeoutMinutes) return;
    _visit = visit.copyWith(timeoutMinutes: minutes);
    save();
  }

  /// The app is in front of the learner. Returns the session that turned out
  /// to have ended while it was not, if one did.
  AppVisit? arrive(DateTime now) {
    final last = _visit;
    final silence = last == null ? null : now.difference(last.lastSeenAt);
    // A negative silence is a clock that was set back, which says nothing
    // about how long the learner was gone.
    isNew = silence == null ||
        silence.isNegative ||
        silence >= Duration(minutes: timeoutMinutes);

    _visit = isNew
        ? AppVisit(
            id: ClientEvent.newId(),
            startedAt: now,
            lastSeenAt: now,
            timeoutMinutes: timeoutMinutes,
          )
        : last!.copyWith(lastSeenAt: now);
    save();
    return isNew ? last : null;
  }

  /// Something happened. Written to the device at most once a minute: the
  /// exact second only matters if the app is killed without warning.
  void seen(DateTime at) {
    final visit = _visit;
    if (visit == null) return;
    _visit = visit.copyWith(lastSeenAt: at);
    final saved = _savedAt;
    if (saved == null || at.difference(saved) >= const Duration(minutes: 1)) save();
  }

  void save() {
    _savedAt = _visit?.lastSeenAt;
    _preferences.setLastVisit(_visit);
  }

  void forget() {
    _visit = null;
    save();
  }
}

final appVisitProvider = Provider<AppVisitTracker>(
  (ref) => AppVisitTracker(ref.watch(appPreferencesProvider)),
);
