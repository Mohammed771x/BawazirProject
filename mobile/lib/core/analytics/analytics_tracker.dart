import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api/api_providers.dart';
import '../models/models.dart';
import 'app_visit.dart';

/// Collects on-screen events and sends them in batches (ADR-125, ADR-143).
///
/// Four properties matter more than any event it records:
///
/// * **It never costs the learner anything.** Nothing awaits it, every error
///   is swallowed, and a full queue drops its oldest events rather than grow.
/// * **No timers.** A periodic flush would leave a pending timer in every
///   widget test; batches go when they are full, when the app arrives or
///   leaves, and when a lesson screen closes — the moments a learner stops.
/// * **No decisions.** It reports what happened; the server decides what it
///   means (rule R1), including how long a silence ends a session.
/// * **Nothing twice.** An event is made by something the learner did or the
///   phone did to the app — never by a widget building — and carries its own
///   id, so a batch may be sent again until it is acknowledged.
class AnalyticsTracker {
  AnalyticsTracker(this._send, this._visit, {DateTime Function()? now})
      : _now = now ?? DateTime.now;

  /// Delivers a batch. Completes when the server has answered, with the
  /// session timeout it uses; throws when the batch should be sent again.
  final Future<int?> Function(List<ClientEvent>) _send;
  final AppVisitTracker _visit;
  final DateTime Function() _now;

  final List<ClientEvent> _queue = [];

  static const int _batch = 20;
  static const int _cap = 200;

  DateTime? _onScreenSince;
  bool _everOpened = false;
  bool _sending = false;

  /// Moves on when the learner signs out, so a batch that failed for one
  /// account is never put back to be sent by the next.
  int _account = 0;

  void track(
    String name, {
    String? sessionId,
    String? wordId,
    SkillType? skill,
    int? attempt,
    String? result,
    int? durationMs,
    String? level,
    String? screen,
    Map<String, Object?>? props,
  }) {
    final at = _now();
    _visit.seen(at);
    _enqueue(ClientEvent(
      name: name,
      at: at,
      appSessionId: _visit.id,
      sessionId: sessionId,
      wordId: wordId,
      skill: skill,
      attempt: attempt,
      result: result,
      durationMs: durationMs,
      level: level,
      screen: screen,
      props: props,
    ));
  }

  void _enqueue(ClientEvent event) {
    _queue.add(event);
    if (_queue.length > _cap) _queue.removeRange(0, _queue.length - _cap);
    if (_queue.length >= _batch) unawaited(flush());
  }

  /// Sends what is queued. Safe to call any time; never throws.
  ///
  /// A batch leaves the queue when the server has it, and not before. One that
  /// got no answer goes back to the front for the next flush — there is no
  /// retry loop on a phone with no signal, only the next natural moment.
  Future<void> flush() async {
    if (_sending || _queue.isEmpty) return;
    _sending = true;
    final account = _account;
    final batch = List<ClientEvent>.of(_queue.take(50));
    _queue.removeRange(0, batch.length);
    try {
      final timeout = await _send(batch);
      if (timeout != null) _visit.timeoutMinutes = timeout;
    } catch (_) {
      if (account == _account) {
        _queue.insertAll(0, batch);
        if (_queue.length > _cap) _queue.removeRange(0, _queue.length - _cap);
      }
    } finally {
      _sending = false;
    }
  }

  /// The app arrived in front of the learner — the start of App Time.
  ///
  /// Says nothing if it is already there: an open is an arrival, and whoever
  /// calls this twice has not arrived twice.
  void appOpened() {
    if (_onScreenSince != null) return;
    final now = _now();
    _onScreenSince = now;

    final ended = _visit.arrive(now);
    if (ended != null) {
      _enqueue(ClientEvent(
        name: ClientEvents.sessionEnd,
        at: ended.lastSeenAt,
        appSessionId: ended.id,
        durationMs: ended.lastSeenAt.difference(ended.startedAt).inMilliseconds,
      ));
    }
    if (_visit.isNew) track(ClientEvents.sessionStart);
    track(ClientEvents.appOpen, props: {'cold': !_everOpened});
    _everOpened = true;
    unawaited(flush());
  }

  /// The app went to the background — App Time ends here. The session does
  /// not: the learner may be back in a minute.
  void appBackgrounded() {
    final since = _onScreenSince;
    if (since == null) return;
    _onScreenSince = null;
    track(
      ClientEvents.appBackground,
      durationMs: _now().difference(since).inMilliseconds,
    );
    _visit.save();
    unawaited(flush());
  }

  /// The account is gone from this phone, and with it whatever was still
  /// waiting to be sent: those events are that learner's, and the next batch
  /// will travel under somebody else's name.
  void signedOut() {
    _account++;
    _queue.clear();
    _onScreenSince = null;
    _visit.forget();
  }
}

/// One tracker per app, sending through whichever API is in use.
final analyticsTrackerProvider = Provider<AnalyticsTracker>(
  (ref) {
    final api = ref.watch(wordOsApiProvider);
    return AnalyticsTracker(
      (events) => api.trackEvents(events),
      ref.watch(appVisitProvider),
    );
  },
);
