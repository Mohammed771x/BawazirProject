import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:wordos/app/router.dart';
import 'package:wordos/core/analytics/app_signals.dart';
import 'package:wordos/core/api/api_providers.dart';
import 'package:wordos/core/api/server_revision.dart';
import 'package:wordos/core/models/models.dart';
import 'package:wordos/core/notifications/notification_controller.dart';
import 'package:wordos/core/storage/app_preferences.dart';
import 'package:wordos/core/storage/preferences_providers.dart';
import 'package:wordos/mock_backend/mock_wordos_api.dart';

import 'support/test_harness.dart';

/// The phone's half of notifications (ADR-147): it raises what the server
/// wrote, says what became of each, and opens the place it was about.
void main() {
  Future<
      ({
        ProviderContainer app,
        FakeNotificationScheduler phone,
        InMemoryAppPreferences store,
        MockWordOsApi server,
      })> signedIn({bool remindersEnabled = true}) async {
    String? token;
    final server = MockWordOsApi(tokenReader: () => token, latencyScale: 0);
    token = (await server.login(email: 'demo@wordos.app', password: 'wordos123'))
        .token;
    final phone = FakeNotificationScheduler();
    final store = InMemoryAppPreferences(
        locale: const Locale('en'), remindersEnabled: remindersEnabled);
    final app = ProviderContainer(overrides: [
      appPreferencesProvider.overrideWithValue(store),
      wordOsApiProvider.overrideWithValue(server),
      notificationSchedulerProvider.overrideWithValue(phone),
    ]);
    addTearDown(app.dispose);
    return (app: app, phone: phone, store: store, server: server);
  }

  /// One already set on the phone, whose time was an hour ago.
  String held(int position, String id) =>
      '$position|$id|${DateTime.now().toUtc().subtract(const Duration(hours: 1)).toIso8601String()}';

  test('what the server planned is what the phone is asked to raise', () async {
    final (:app, :phone, :store, :server) = await signedIn();
    await app.read(notificationControllerProvider).refresh();

    expect(phone.scheduled, isNotEmpty);
    expect(phone.scheduled.map((n) => n.id).toSet().length,
        phone.scheduled.length);
    for (final n in phone.scheduled) {
      expect(n.at.isAfter(DateTime.now()), isTrue);
      expect(n.title, isNotEmpty);
      final tap = NotificationTap.decode(n.payload)!;
      expect(tap.id, isNotEmpty);
      expect(Routes.fromNotification(tap.link), isNot(Routes.hub),
          reason: 'a notification opens what it is about, never just the app');
    }
    expect(store.notificationsHeld.length, phone.scheduled.length);

    // Asked again, it replaces: two passes must not leave two of each.
    final first = phone.scheduled.length;
    await app.read(notificationControllerProvider).refresh();
    expect(phone.scheduled.length, first);
    expect(server.notificationReports, isEmpty);
  });

  test('one that went off is reported as delivered, once', () async {
    final (:app, :phone, :store, :server) = await signedIn();
    store.notificationsHeld = [held(0, 'shown'), held(1, 'stuck')];
    phone.stillPending = {1};

    final controller = app.read(notificationControllerProvider);
    await controller.refresh();
    await controller.refresh();

    expect(
      server.notificationReports.map((r) => (r.id, r.event, r.reason)),
      unorderedEquals([
        ('shown', NotificationReport.delivered, null),
        ('stuck', NotificationReport.failed, 'not_fired'),
      ]),
    );
    expect(store.notificationReports, isEmpty);
  });

  test('a phone that will not show them says so and is given none', () async {
    final (:app, :phone, :store, :server) = await signedIn();
    store.notificationsHeld = [held(0, 'a')];
    phone.permissionGranted = false;
    phone.stillPending = {};

    await app.read(notificationControllerProvider).refresh();

    expect(phone.scheduled, isEmpty);
    expect(server.notificationReports.single.reason, 'not_allowed');
  });

  test('a tap is kept until the server has heard of it', () async {
    final store = InMemoryAppPreferences();
    final app = ProviderContainer(overrides: [
      appPreferencesProvider.overrideWithValue(store),
      // No token: every call fails, as with no signal.
      wordOsApiProvider.overrideWithValue(
          MockWordOsApi(tokenReader: () => null, latencyScale: 0)),
      notificationSchedulerProvider
          .overrideWithValue(FakeNotificationScheduler()),
    ]);
    addTearDown(app.dispose);

    // And the failure stays where it is: nothing is thrown at the learner.
    await app
        .read(notificationControllerProvider)
        .opened(const NotificationTap('n1', '/mission'));

    final kept = NotificationReport.decode(store.notificationReports.single)!;
    expect((kept.id, kept.event), ('n1', NotificationReport.opened));
  });

  test('calls made together end in one more exchange, not several', () async {
    final (:app, phone: _, store: _, :server) = await signedIn();
    final controller = app.read(notificationControllerProvider);
    await Future.wait([for (var i = 0; i < 5; i++) controller.refresh()]);
    await Future<void>.delayed(Duration.zero);
    await controller.refresh();
    expect(server.notificationSyncs, lessThanOrEqualTo(3));
  });

  test('a switch turned off on this phone before the update stays off',
      () async {
    final (:app, :phone, store: _, server: _) =
        await signedIn(remindersEnabled: false);
    await app.read(notificationControllerProvider).refresh();
    expect(phone.scheduled, isEmpty);
  });

  test('turning them off takes back what is pending, and on brings it back',
      () async {
    final (:app, :phone, store: _, :server) = await signedIn();
    final controller = app.read(notificationControllerProvider);
    await controller.refresh();
    final wants = await server.notificationPreferences();

    await controller.save(wants.copyWith(enabled: false));
    expect(phone.scheduled, isEmpty);
    await controller.save(wants.copyWith(time: PreferredTime.morning));
    expect(phone.scheduled.map((n) => n.at.hour).toSet(), {8});
  });

  test('leaving an account takes everything about it off the phone', () async {
    final (:app, :phone, :store, server: _) = await signedIn();
    final controller = app.read(notificationControllerProvider);
    await controller.refresh();
    await controller.forget();
    expect(phone.scheduled, isEmpty);
    expect(store.notificationsHeld, isEmpty);
    expect(store.notificationReports, isEmpty);
  });

  test('an answer that comes after signing out is not put on the phone',
      () async {
    final (:app, :phone, :store, server: _) = await signedIn();
    final controller = app.read(notificationControllerProvider);
    final asking = controller.refresh();
    await controller.forget();
    await asking;
    expect(phone.scheduled, isEmpty);
    expect(store.notificationsHeld, isEmpty);
  });

  test('a link this build has no screen for opens the hub', () {
    expect(Routes.fromNotification('/session/listening'), '/session/listening');
    expect(Routes.fromNotification('/weekly-film'), '/weekly-film');
    for (final odd in ['/session/dancing', '/developer', 'https://x.example/a', '', '%']) {
      expect(Routes.fromNotification(odd), Routes.hub, reason: odd);
    }
  });

  test('what the server sends is read, and what is sent back is what it reads',
      () {
    final p = NotificationPreferences.fromJson(const {
      'notificationsEnabled': true,
      'preferredTime': 'AFTERNOON',
      'quietHoursStart': '23:30',
      'quietHoursEnd': '06:00',
      'weeklyFilmNotificationsEnabled': false,
      'times': [
        {'time': 'AFTERNOON', 'hour': 15}
      ],
    });
    expect((p.time, p.film, p.skill, p.hours[PreferredTime.afternoon]),
        (PreferredTime.afternoon, false, true, 15));
    expect(p.toJson()['quietHoursStart'], '23:30');
    expect(p.filmAvailable, isFalse);

    final n = PlannedNotification.fromJson(const {
      'id': 'x', 'title': 't', 'body': 'b', 'deepLink': '/mission',
      'localTime': '2026-12-25T20:00',
    });
    expect(n.localTime, DateTime(2026, 12, 25, 20));
  });

  // ── In the app ─────────────────────────────────────────────────────────

  String where(WidgetTester tester) => ProviderScope.containerOf(
          tester.element(find.byType(MaterialApp)))
      .read(routerProvider)
      .routerDelegate
      .currentConfiguration
      .last
      .matchedLocation;

  Future<void> tap(WidgetTester tester, String link) async {
    AppSignals.notificationTapped('{"id":"n1","link":"$link"}');
    await tester.pumpAndSettle();
  }

  testWidgets('a tap opens what it was about, with the hub behind it',
      (tester) async {
    await bootAndSignIn(tester);
    await tap(tester, '/mission');
    expect(where(tester), Routes.mission);

    await tap(tester, '/weekly-review');
    expect(where(tester), Routes.weeklyReview);
    final router = ProviderScope.containerOf(
            tester.element(find.byType(MaterialApp)))
        .read(routerProvider);
    router.pop();
    await tester.pumpAndSettle();
    expect(where(tester), Routes.hub);
  });

  testWidgets('a tap that started the app waits for the learner to be in it',
      (tester) async {
    await bootApp(tester, surfaceSize: const Size(1200, 2600));
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(FilledButton, 'Sign in'));
    // Heard while the router is still on its way from the sign-in screen.
    await tester.pump();
    AppSignals.notificationTapped('{"id":"n1","link":"/add-word"}');
    await tester.pumpAndSettle();
    expect(where(tester), Routes.addWord);
  });

  testWidgets('what is pending is asked for again once the day has changed',
      (tester) async {
    await bootAndSignIn(tester);
    final container =
        ProviderScope.containerOf(tester.element(find.byType(MaterialApp)));
    final server = container.read(wordOsApiProvider) as MockWordOsApi;
    final router = container.read(routerProvider);
    final before = server.notificationSyncs;

    // Moving about changes nothing.
    router.push(Routes.mission);
    await tester.pumpAndSettle();
    expect(server.notificationSyncs, before);

    // An answer inside a lesson asks nothing; leaving the lesson does.
    router.push(Routes.weeklyReview);
    await tester.pumpAndSettle();
    final inside = server.notificationSyncs;
    container.read(serverRevisionProvider.notifier).bump();
    await tester.pumpAndSettle();
    expect(server.notificationSyncs, inside);
    router.pop();
    await tester.pumpAndSettle();
    expect(server.notificationSyncs, inside + 1);
  });

  Future<void> openCard(WidgetTester tester) async {
    await tester.tap(find.text('Settings').last);
    await tester.pumpAndSettle();
    await tester.scrollUntilVisible(find.text('My progress'), 300,
        scrollable: find.byType(Scrollable).first);
    await tester.pumpAndSettle();
  }

  Future<void> press(WidgetTester tester, Finder what) async {
    await tester.ensureVisible(what);
    await tester.pumpAndSettle();
    await tester.tap(what);
    await tester.pumpAndSettle();
  }

  testWidgets('the learner chooses when, about what, and whether at all',
      (tester) async {
    final phone = FakeNotificationScheduler();
    await bootAndSignIn(tester, scheduler: phone);
    await openCard(tester);

    await press(tester, find.text('Afternoon'));
    expect(phone.scheduled, isNotEmpty);
    expect(phone.scheduled.every((n) => n.at.hour == 14), isTrue);

    await press(
        tester,
        find.descendant(
            of: find.ancestor(
                of: find.text('Learning notifications'),
                matching: find.byType(MergeSemantics)),
            matching: find.byType(Switch)));
    expect(phone.scheduled, isEmpty);
    expect(find.text('Quiet hours'), findsNothing,
        reason: 'nothing to set the hours of');
  });

  testWidgets('the film is a choice only while there is a film', (tester) async {
    await bootAndSignIn(tester);
    final server = ProviderScope.containerOf(
            tester.element(find.byType(MaterialApp)))
        .read(wordOsApiProvider);
    unawaited(server.saveNotificationPreferences(
        const NotificationPreferences(filmAvailable: false)));
    await tester.pumpAndSettle();
    await openCard(tester);
    expect(find.text('My daily mission'), findsOneWidget);
    expect(find.text('The weekly film'), findsNothing);
  });

  testWidgets('a phone that refuses is said to be refusing', (tester) async {
    final phone = FakeNotificationScheduler()..permissionGranted = false;
    await bootAndSignIn(tester, scheduler: phone);
    await openCard(tester);
    expect(find.textContaining('phone settings'), findsOneWidget);
  });

  testWidgets('the card fits a small phone in Arabic', (tester) async {
    await bootApp(tester,
        locale: const Locale('ar'), surfaceSize: const Size(960, 1704));
    await tester.pumpAndSettle();
    await tester.tap(find.byType(FilledButton).first);
    await tester.pumpAndSettle();
    await tester.tap(find.text('الإعدادات').last);
    await tester.pumpAndSettle();
    await tester.scrollUntilVisible(find.text('تقدمي'), 200,
        scrollable: find.byType(Scrollable).first);
    expect(tester.takeException(), isNull);
  });
}
