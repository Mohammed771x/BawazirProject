import 'dart:io';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:wordos/app/wordos_app.dart';
import 'package:wordos/core/analytics/analytics_tracker.dart';
import 'package:wordos/core/analytics/app_visit.dart';
import 'package:wordos/core/api/api_providers.dart';
import 'package:wordos/core/models/models.dart';
import 'package:wordos/core/storage/app_preferences.dart';

import 'support/test_harness.dart';

/// What the phone reports, and above all what it must not (ADR-143).
void main() {
  group('AnalyticsTracker', () {
    late DateTime now;
    late List<List<ClientEvent>> sent;
    late InMemoryAppPreferences preferences;
    late bool online;
    int? serverTimeout;

    AnalyticsTracker launch() => AnalyticsTracker(
          (batch) async {
            sent.add(batch);
            if (!online) throw const SocketException('no signal');
            return serverTimeout;
          },
          AppVisitTracker(preferences),
          now: () => now,
        );

    setUp(() {
      now = DateTime.utc(2026, 12, 19, 9);
      sent = [];
      online = true;
      serverTimeout = 30;
      preferences = InMemoryAppPreferences();
    });

    List<ClientEvent> all() => {
          for (final e in sent.expand((b) => b)) e.id: e,
        }.values.toList();
    Iterable<String> names() => all().map((e) => e.name);
    Future<void> pass(int minutes) async {
      await pumpEventQueue();
      now = now.add(Duration(minutes: minutes));
    }

    test('an open is an arrival, however many times it is announced', () async {
      final t = launch();
      for (var i = 0; i < 100; i++) {
        t.appOpened();
      }
      await t.flush();
      expect(names(), ['session_start', 'app_open']);
    });

    test('a short absence is one session, a long one ends it when it ended', () async {
      final t = launch()..appOpened();
      await pass(5);
      t.appBackgrounded();
      await pass(10);
      t.appOpened();
      await pass(1);
      t.appBackgrounded();
      final left = now;
      await pass(31);
      t.appOpened();
      await pumpEventQueue();

      expect(names(), [
        'session_start', 'app_open', 'app_background', 'app_open', 'app_background',
        'session_end', 'session_start', 'app_open', //
      ]);
      final end = all().singleWhere((e) => e.name == 'session_end');
      expect(end.at, left);
      expect(end.durationMs, 16 * 60000);
      final starts = all().where((e) => e.name == 'session_start').toList();
      expect(end.appSessionId, starts.first.appSessionId);
      expect(starts.last.appSessionId, isNot(starts.first.appSessionId));
    });

    test('an app killed in the background and reopened is the same visit', () async {
      final first = launch()..appOpened();
      await pass(2);
      first.appBackgrounded();
      await pass(3);
      launch().appOpened();
      await pumpEventQueue();

      expect(names().where((n) => n == 'session_start'), hasLength(1));
      expect(all().map((e) => e.appSessionId).toSet(), hasLength(1));
      expect(all().where((e) => e.name == 'app_open').map((e) => e.props!['cold']), [true, true]);
    });

    test('the timeout is the server’s', () async {
      serverTimeout = 10;
      final t = launch()..appOpened();
      await pass(1);
      t.appBackgrounded();
      await pass(12);
      t.appOpened();
      await pumpEventQueue();
      expect(names().where((n) => n == 'session_start'), hasLength(2));
    });

    test('a batch nobody answered is sent again, under the same ids', () async {
      online = false;
      final t = launch()..appOpened();
      await pumpEventQueue();
      final ids = sent.single.map((e) => e.id).toList();
      online = true;
      await t.flush();
      expect(sent, hasLength(2));
      expect(sent.last.map((e) => e.id), ids);
      await t.flush();
      expect(sent, hasLength(2), reason: 'acknowledged, so it is gone');
    });

    test('one learner’s unsent events are not sent as the next one’s', () async {
      online = false;
      final t = launch()..appOpened();
      await pumpEventQueue();
      t.signedOut();
      online = true;
      sent.clear();
      t.appOpened();
      await pumpEventQueue();
      expect(names(), ['session_start', 'app_open']);
    });

    test('every event has an id the server can store', () {
      final ids = {for (var i = 0; i < 500; i++) ClientEvent(name: 'x').id};
      expect(ids, hasLength(500));
      expect(ids.first,
          matches(RegExp(r'^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$')));
    });
  });

  group('the app', () {
    ProviderContainer container(WidgetTester tester) =>
        ProviderScope.containerOf(tester.element(find.byType(WordOsApp)));

    Future<List<String>> reported(WidgetTester tester) async {
      final c = container(tester);
      await c.read(analyticsTrackerProvider).flush();
      return c.read(mockApiProvider)!.trackedEvents.map((e) => e.name).toList();
    }

    Future<void> become(WidgetTester tester, List<AppLifecycleState> states) async {
      for (final s in states) {
        tester.binding.handleAppLifecycleStateChanged(s);
      }
      await tester.pumpAndSettle();
    }

    const glance = [AppLifecycleState.inactive, AppLifecycleState.resumed];
    const away = [AppLifecycleState.inactive, AppLifecycleState.hidden, AppLifecycleState.paused];
    const back = [AppLifecycleState.hidden, AppLifecycleState.inactive, AppLifecycleState.resumed];

    testWidgets('losing the focus is not leaving, and leaving is', (tester) async {
      final scheduler = FakeNotificationScheduler()..permissionGranted = false;
      await bootAndSignIn(tester, scheduler: scheduler);
      expect(await reported(tester), ['session_start', 'app_open']);
      final asked = scheduler.initializeCount;

      // Fifty notification shades — or one refused permission, asked for in a
      // loop, which is what this used to become.
      for (var i = 0; i < 50; i++) {
        await become(tester, glance);
      }
      expect(await reported(tester), ['session_start', 'app_open']);
      expect(scheduler.initializeCount, asked, reason: 'a glance does not ask again');

      await become(tester, away);
      await become(tester, back);
      expect(await reported(tester), ['session_start', 'app_open', 'app_background', 'app_open']);
      expect(scheduler.initializeCount, asked + 1);
    });

    testWidgets('rebuilding and moving between tabs reports nothing', (tester) async {
      await bootAndSignIn(tester);
      final before = await reported(tester);
      for (var i = 0; i < 10; i++) {
        tester.element(find.byType(WordOsApp)).markNeedsBuild();
        await tester.pump();
      }
      for (final tab in ['My words', 'Settings', 'Skills Hub']) {
        await tester.tap(find.text(tab).last);
        await tester.pumpAndSettle();
      }
      expect(await reported(tester), before);
    });
  });

  test('the version the app reports is the version it is', () {
    final line = File('pubspec.yaml').readAsLinesSync().firstWhere((l) => l.startsWith('version:'));
    expect(AppEnvironment.version, line.split(':')[1].trim().split('+').first);
  });
}
