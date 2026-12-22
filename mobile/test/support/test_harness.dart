import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:wordos/app/wordos_app.dart';
import 'package:wordos/core/api/api_providers.dart';
import 'package:wordos/core/api/server_revision.dart';
import 'package:wordos/core/notifications/notification_scheduler.dart';
import 'package:wordos/core/notifications/notification_controller.dart';
import 'package:wordos/core/storage/app_preferences.dart';
import 'package:wordos/core/storage/preferences_providers.dart';
import 'package:wordos/core/storage/token_store.dart';
import 'package:wordos/mock_backend/mock_wordos_api.dart';

/// In-memory token store — widget tests must not touch the platform keystore.
class FakeTokenStore extends TokenStore {
  String? _value;
  String? _refresh;

  @override
  String? get token => _value;

  @override
  String? get refreshToken => _refresh;

  @override
  Future<TokenRestore> restore() async =>
      _value == null ? TokenRestore.none : TokenRestore.found;

  @override
  Future<void> save(String token, {String? refreshToken}) async {
    _value = token;
    if (refreshToken != null) _refresh = refreshToken;
  }

  @override
  Future<void> clear() async {
    _value = null;
    _refresh = null;
  }
}

/// Records what the app asked the phone to schedule, instead of asking it.
///
/// The real scheduler talks to a platform channel that does not exist in a test
/// binary, so this is what makes the reminders testable at all — and everything
/// worth testing about them (which are kept, what they say, what a refused
/// permission does) lives above the channel anyway.
class FakeNotificationScheduler implements NotificationScheduler {
  /// The last set handed over. Replaced, not appended, exactly as the real one
  /// replaces what is pending.
  List<ScheduledNotification> scheduled = const [];

  int cancelCount = 0;

  /// Those the phone has not raised yet. Null means all that were scheduled,
  /// as if no time had passed.
  Set<int>? stillPending;

  @override
  String? timeZone = 'Asia/Aden';

  @override
  Future<Set<int>> pendingIds() async =>
      stillPending ?? {for (final n in scheduled) n.id};

  /// Set by a test to stand for a learner who said no to notifications.
  bool permissionGranted = true;

  bool initialized = false;

  /// How many times the app came looking for permission.
  int initializeCount = 0;

  @override
  Future<bool> initialize({bool askAgain = false}) async {
    initialized = true;
    initializeCount++;
    return permissionGranted;
  }

  @override
  Future<void> schedule(List<ScheduledNotification> notifications) async {
    scheduled = notifications;
  }

  @override
  Future<void> cancelAll() async {
    cancelCount++;
    scheduled = const [];
  }
}

/// Overrides every provider that would otherwise reach a platform channel —
/// or the network.
///
/// Tests pin the locale to English so assertions can be written against the
/// English strings; the Arabic default is asserted separately in
/// `localization_test.dart`.
///
/// The environment is pinned too, and that one is not a convenience. Since
/// `WORDOS_MOCK` began defaulting to `false` — right, for a device build —
/// every widget test that signed in was pointing at a real server that is not
/// running, and the whole suite failed on a `--dart-define` nobody had passed.
/// The failure did not say so: it said "Found 0 widgets with text 'Skills
/// Hub'", which reads as a UI regression and is not one.
///
/// A widget test must never depend on something outside the process being up,
/// so the choice is made here rather than left to how the runner was invoked.
List<Override> testOverrides({
  Locale locale = const Locale('en'),
  ThemeMode themeMode = ThemeMode.system,
  NotificationScheduler? scheduler,
  double latencyScale = 0,
  // Every guided tour already seen (ADR-128) — a dark layer that swallows
  // taps would fail every test not written about it. `guided_tour_test`
  // turns them back on.
  bool toursSeen = true,
}) =>
    [
      appEnvironmentProvider.overrideWithValue(
        const AppEnvironment(useMockBackend: true, baseUrl: ''),
      ),
      appPreferencesProvider.overrideWithValue(
          InMemoryAppPreferences(
            locale: locale,
            themeMode: themeMode,
            toursSeen: toursSeen,
          )),
      tokenStoreProvider.overrideWith((ref) => FakeTokenStore()),
      // Pinned for every test, not only the ones about notifications: the app
      // schedules reminders on sign-in, so without this every signed-in test
      // would reach a platform channel that is not there.
      notificationSchedulerProvider
          .overrideWithValue(scheduler ?? FakeNotificationScheduler()),
      // The mock's artificial latency exists so loading states are visible
      // while developing. In a test it is a timer with nothing to say — and
      // since every write now refetches whatever is on screen (ADR-094), one
      // started during the last frame outlives the widget tree and fails the
      // test with "pending timers" rather than with anything about the app.
      //
      // Several tests already did this by hand; doing it here is what the
      // `latencyScale` parameter was added for.
      //
      // A test *about* slowness asks for it back — see `stress_navigation`,
      // whose whole subject is a learner tapping a tile six times while a
      // session loads. Zeroing it there would delete the race it exists to
      // catch, and the test would go on passing while catching nothing.
      wordOsApiProvider.overrideWith((ref) {
        final tokens = ref.watch(tokenStoreProvider);
        return MockWordOsApi(
          tokenReader: () => tokens.token,
          latencyScale: latencyScale,
          onChanged: () =>
              ref.read(serverRevisionProvider.notifier).bump(),
        );
      }),
    ];

/// Pumps the real app with test-safe dependencies.
Future<void> bootApp(
  WidgetTester tester, {
  Locale locale = const Locale('en'),
  ThemeMode themeMode = ThemeMode.system,
  double latencyScale = 0,
  Size? surfaceSize,
  /// Extra overrides, for a test that needs to watch what a service was asked
  /// to do — a fake voice engine, say.
  List<Override> overrides = const [],
  NotificationScheduler? scheduler,
  bool toursSeen = true,
}) async {
  if (surfaceSize != null) {
    tester.view.physicalSize = surfaceSize;
    tester.view.devicePixelRatio = 3;
    addTearDown(tester.view.reset);
  }

  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        ...testOverrides(
          locale: locale,
          themeMode: themeMode,
          scheduler: scheduler,
          latencyScale: latencyScale,
          toursSeen: toursSeen,
        ),
        ...overrides,
      ],
      child: const WordOsApp(),
    ),
  );
}

/// Boots the app and signs in with the seeded demo account.
Future<void> bootAndSignIn(
  WidgetTester tester, {
  Size surfaceSize = const Size(1200, 2600),
  NotificationScheduler? scheduler,
  double latencyScale = 0,
  bool toursSeen = true,
}) async {
  await bootApp(tester,
      surfaceSize: surfaceSize,
      scheduler: scheduler,
      latencyScale: latencyScale,
      toursSeen: toursSeen);
  await tester.pumpAndSettle();
  await tester.tap(find.widgetWithText(FilledButton, 'Sign in'));
  // A tour's ring pulses until it is closed, so with tours on this cannot
  // wait for the screen to go still.
  if (toursSeen) {
    await tester.pumpAndSettle();
  } else {
    await tester.pump(const Duration(milliseconds: 500));
  }
}

/// Opens the hub's weekly review card, scrolling to it first.
///
/// The daily mission sits above the skills (ADR-145), so on a phone-sized
/// surface this card starts below the fold — as it does for a learner.
Future<void> openWeeklyReview(WidgetTester tester) async {
  final card = find.text('Weekly Review');
  await tester.scrollUntilVisible(card, 200,
      scrollable: find.byType(Scrollable).first);
  await tester.pumpAndSettle();
  await tester.tap(card);
  await tester.pumpAndSettle();
}
