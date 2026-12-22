import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../core/analytics/analytics_tracker.dart';
import '../core/analytics/app_signals.dart';
import '../core/api/server_revision.dart';
import '../core/models/models.dart';
import '../core/l10n/app_strings.dart';
import '../core/notifications/notification_controller.dart';
import '../core/storage/app_preferences.dart';
import '../core/storage/preferences_providers.dart';
import '../core/theme/app_theme.dart';
import '../features/auth/session_controller.dart';
import '../features/hub/hub_screen.dart';
import '../features/progress/weekly_report_screen.dart';
import 'router.dart';

/// The app, and the one place notifications are kept up to date (ADR-147).
///
/// What the phone holds is a snapshot of what the server believed when it was
/// given, and it goes stale the moment the learner practises anything. So it
/// is rewritten at sign-in, whenever the app comes back to the foreground, and
/// after anything that changed the learner's day: a finished mission has to
/// take tonight's reminder about it with it.
///
/// Here rather than on the hub because it must also happen when the app is
/// opened *to* somewhere else, and must not happen twice because two screens
/// both thought it was their job.
class WordOsApp extends ConsumerStatefulWidget {
  const WordOsApp({super.key});

  @override
  ConsumerState<WordOsApp> createState() => _WordOsAppState();
}

class _WordOsAppState extends ConsumerState<WordOsApp>
    with WidgetsBindingObserver {
  final List<StreamSubscription<Object?>> _signals = [];

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);

    // What the HTTP layer and the notification plugin noticed, turned into
    // events for the admin area (ADR-125). Only for a signed-in learner: an
    // event needs an account to belong to.
    _signals.add(AppSignals.apiFailures.listen((f) {
      if (!ref.read(sessionProvider).isSignedIn) return;
      ref.read(analyticsTrackerProvider).track(ClientEvents.apiError,
          result: 'error', props: {'code': f.code, 'path': f.path, 'status': f.status});
    }));
    _signals.add(AppSignals.notificationTaps.listen((payload) {
      if (!ref.read(sessionProvider).isSignedIn) return;
      final tap = NotificationTap.decode(payload);
      if (tap == null) {
        // Set by a build before 1.5.0 and still pending when it was updated.
        ref.read(analyticsTrackerProvider).track(ClientEvents.notificationOpened);
        return;
      }
      unawaited(ref.read(notificationControllerProvider).opened(tap));
      _follow(tap.link);
    }));

    // After the first frame: this runs during `build` otherwise, and a provider
    // read that touches the network there is a build that does I/O.
    WidgetsBinding.instance.addPostFrameCallback((_) {
      // iOS may build the app ahead of time, in the background, for a learner
      // who has not opened it. That is not an arrival; the `resumed` that
      // follows when they do open it is.
      final state = WidgetsBinding.instance.lifecycleState;
      _away = state == AppLifecycleState.paused ||
          state == AppLifecycleState.hidden ||
          state == AppLifecycleState.detached;
      if (!_away) _arrived();
    });
  }

  @override
  void dispose() {
    for (final s in _signals) {
      s.cancel();
    }
    _router?.routerDelegate.removeListener(_onNavigated);
    WidgetsBinding.instance.removeObserver(this);
    super.dispose();
  }

  /// Opens what a notification was about: the skill, the review, the mission or
  /// the film, with the hub behind it so that back leads somewhere.
  void _follow(String link) {
    // After the frame: a tap that started the app arrives while the router is
    // still leaving the launch screen, and would be redirected over.
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      final router = ref.read(routerProvider);
      final to = Routes.fromNotification(link);
      router.go(Routes.hub);
      if (to != Routes.hub) unawaited(router.push(to));
    });
    WidgetsBinding.instance.ensureVisualUpdate();
  }

  /// Something changed on the server since the notifications were last asked
  /// for, so one of them may be about what the learner has just done.
  bool _stale = false;
  GoRouter? _router;

  /// Asked when a screen is left and not on every answer inside a lesson.
  void _onNavigated() {
    final matches = _router?.routerDelegate.currentConfiguration;
    if (!_stale || matches == null || matches.isEmpty) return;
    if (!Routes.isExercise(matches.last.matchedLocation)) _refreshNotifications();
  }

  /// Whether the app has left the screen since it was last on it.
  bool _away = false;

  /// `resumed` is not "the learner came back". It is "the app has the focus",
  /// and it loses and regains that without going anywhere: the notification
  /// shade, the app switcher, a permission dialog, the microphone prompt. Only
  /// a `paused` in between means the learner was somewhere else (ADR-143).
  ///
  /// Taking the two for the same thing was worse than a wrong count. Coming
  /// back asks for the notification permission; on Android, where it has been
  /// refused, asking opens and closes a system screen — which is a `resumed`,
  /// which asked again. A learner who had said no had an app that flickered
  /// and reported an open, in a loop, for as long as it was on screen.
  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.paused) {
      _away = true;
      ref.read(analyticsTrackerProvider).appBackgrounded();
      // The last chance to take back a reminder about something just done.
      if (_stale) _refreshNotifications();
    }
    if (state == AppLifecycleState.resumed && _away) {
      _away = false;
      // A week can close while the app is asleep, without a write from this device.
      if (ref.read(sessionProvider).isSignedIn) {
        ref.invalidate(hubProvider);
        ref.invalidate(reportHistoryProvider);
      }
      _arrived();
    }
  }

  void _arrived() {
    _refreshNotifications();
    _trackForeground();
  }

  /// App Time starts — only for a signed-in learner, whose events have an
  /// account to belong to.
  void _trackForeground() {
    if (!mounted || _away || !ref.read(sessionProvider).isSignedIn) return;
    ref.read(analyticsTrackerProvider).appOpened();
  }

  /// Rewrites what is pending, if there is anybody to notify.
  ///
  /// Signed out there is nothing to say and nobody to say it to — and asking
  /// the server without a learner would be a 401 on every cold start.
  void _refreshNotifications() {
    if (!mounted || !ref.read(sessionProvider).isSignedIn) return;
    _stale = false;
    // Deliberately not awaited. Nothing on screen depends on it, and the
    // controller swallows its own failures.
    unawaited(ref.read(notificationControllerProvider).refresh());
  }

  @override
  Widget build(BuildContext context) {
    final router = ref.watch(routerProvider);
    if (!identical(router, _router)) {
      _router?.routerDelegate.removeListener(_onNavigated);
      _router = router..routerDelegate.addListener(_onNavigated);
    }

    ref.listen(serverRevisionProvider, (_, _) => _stale = true);

    // Signing in is the other moment what is pending is certainly wrong: it is
    // the previous account's, or there is nothing.
    ref.listen(sessionProvider, (previous, next) {
      if (previous?.isSignedIn != true && next.isSignedIn) {
        _refreshNotifications();
        // The session is restored after the first frame, so on a cold start
        // this — not the frame — is when there is a learner to have arrived.
        _trackForeground();
      }
      if (previous?.isSignedIn == true && !next.isSignedIn) {
        ref.read(analyticsTrackerProvider).signedOut();
        unawaited(ref.read(notificationControllerProvider).forget());
      }
    });

    // Switching the interface language has to rewrite them too: the server
    // wrote them in the language the app was set to when it asked.
    ref.listen(localeProvider, (previous, next) {
      if (previous != next) _refreshNotifications();
    });

    return MaterialApp.router(
      title: 'WordOS',
      debugShowCheckedModeBanner: false,
      routerConfig: router,
      theme: AppTheme.light(),
      darkTheme: AppTheme.dark(),
      themeMode: ref.watch(themeModeProvider),
      locale: ref.watch(localeProvider),
      supportedLocales: AppPreferences.supportedLocales,
      localizationsDelegates: const [
        GlobalMaterialLocalizations.delegate,
        GlobalWidgetsLocalizations.delegate,
        GlobalCupertinoLocalizations.delegate,
      ],
    );
  }
}
