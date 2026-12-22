import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:wordos/core/api/api_providers.dart';
import 'package:wordos/core/l10n/app_strings.dart';
import 'package:wordos/core/models/models.dart';
import 'package:wordos/mock_backend/mock_wordos_api.dart';

import 'support/test_harness.dart';

class _Reports extends MockWordOsApi {
  _Reports({required super.tokenReader}) : super(latencyScale: 0);

  final viewed = <String>[];
  bool empty = false;

  @override
  Future<HubState> hub() async => HubState.fromJson({
    ...(await super.hub()).toJson(),
    if (!empty && viewed.isEmpty) 'unreadWeeklyReportId': 'latest',
  });

  Map<String, dynamic> row(String id) => {
    'id': id,
    'weekStart': id == 'latest' ? '2026-12-12' : '2026-12-05',
    'weekEnd': id == 'latest' ? '2026-12-18' : '2026-12-11',
    'viewedAt': id == 'latest' && viewed.isEmpty
        ? null
        : '2026-12-12T08:00:00Z',
    'learningDays': id == 'latest' ? 2 : 0,
    'totalWordsActivated': 0,
  };

  @override
  Future<List<ReportSummary>> weeklyReports() async => [
    if (!empty)
      for (final id in ['latest', 'older']) ReportSummary.fromJson(row(id)),
  ];

  @override
  Future<void> markReportViewed(String id) async => viewed.add(id);

  @override
  Future<WeeklyReport> weeklyReport(String id) async {
    final active = id == 'latest';
    return WeeklyReport.fromJson({
      ...row(id),
      'snapshot': {
        'message': active ? 'GOAL' : 'START',
        'goalDays': 2,
        'goalMet': active,
        'stats': {
          'added': active ? 9 : 0,
          'practiced': active ? 7 : 0,
          'completedAllSkills': 0,
          'activated': 0,
          'active': 21,
          'learningDays': active ? 2 : 0,
          'sessions': active ? 3 : 0,
          'practice': 0,
          'skillsCompleted': 0,
          'durationMs': active ? 120000 : null,
          'missions': active ? 2 : 0,
          'missionsCompleted': active ? 1 : 0,
          'missionRate': active ? 0.5 : null,
          'learnedDates': [
            if (active) ...['2026-12-12', '2026-12-18'],
          ],
          'skills': [
            for (final skill in SkillType.values)
              {
                'skill': skill.wire,
                'attempts': active ? 11 : 0,
                'firstAttemptAccuracy': active ? .9 : null,
                'overallAccuracy': active ? .91 : null,
                'retryRate': active ? .09 : null,
              },
          ],
          'review': {'words': 0, 'correct': 0, 'incorrect': 0},
        },
        'changes': [
          if (active)
            {
              'metric': 'LEARNING_DAYS',
              'current': 2,
              'previous': 0,
              'direction': 'UP',
            },
        ],
      },
    });
  }
}

void main() {
  late _Reports api;
  Future<void> open(
    WidgetTester tester,
    AppStrings s, {
    bool empty = false,
  }) async {
    await bootApp(
      tester,
      locale: s.locale,
      surfaceSize: const Size(1080, 24000),
      overrides: [
        wordOsApiProvider.overrideWith((ref) {
          final tokens = ref.watch(tokenStoreProvider);
          return api = _Reports(tokenReader: () => tokens.token)..empty = empty;
        }),
      ],
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byType(FilledButton).first);
    await tester.pumpAndSettle();
  }

  for (final lang in ['ar', 'en']) {
    final s = AppStrings(Locale(lang));
    testWidgets(
      'weekly reports $lang: display, acknowledge once and browse history',
      (tester) async {
        await open(tester, s);
        expect(api.viewed, isEmpty);
        await tester.tap(find.text(s.reportReady));
        await tester.pumpAndSettle();
        expect(api.viewed, ['latest']);
        expect(find.text(s.reportMessage('GOAL', 2, 7, 0, 9)), findsOneWidget);
        expect(find.text('90%'), findsNWidgets(5));
        expect(find.text('91%'), findsNWidgets(5));
        expect(find.text('9%'), findsNWidgets(5));
        expect(find.text(s.reportWas('0')), findsOneWidget);
        expect(find.text('1/2  ·  50%'), findsOneWidget);
        expect(find.text(s.reportReviewed), findsOneWidget);
        await tester.tap(find.text(s.reportPrevious));
        await tester.pumpAndSettle();
        expect(find.text(s.weeklyReports), findsOneWidget);
        await tester.tap(find.byIcon(Icons.date_range_rounded).last);
        await tester.pumpAndSettle();
        expect(find.text(s.reportMessage('START', 0, 0, 0, 0)), findsOneWidget);
        expect(find.text('0%'), findsNothing);
        expect(find.text(s.comparedWithLastWeek), findsNothing);
        expect(api.viewed, ['latest']);
        await tester.tap(find.text(s.reportPrevious));
        await tester.pumpAndSettle();
        expect(find.text(s.weeklyReports), findsOneWidget);
      },
    );
  }
  testWidgets('large text still fits the Arabic report on a small screen', (
    tester,
  ) async {
    const s = AppStrings(Locale('ar'));
    await open(tester, s);
    await tester.tap(find.text(s.reportReady));
    await tester.pumpAndSettle();
    tester.view.physicalSize = const Size(960, 42000);
    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await tester.pumpAndSettle();
    expect(find.text(s.reportPrevious), findsOneWidget);
    expect(tester.takeException(), isNull);
  });
  testWidgets('no closed week yet: history is reachable from progress', (
    tester,
  ) async {
    const s = AppStrings(Locale('en'));
    await open(tester, s, empty: true);
    expect(find.text(s.reportReady), findsNothing);
    await tester.tap(find.text(s.myProgress).last);
    await tester.pumpAndSettle();
    await tester.tap(find.byTooltip(s.weeklyReports));
    await tester.pumpAndSettle();
    expect(find.text(s.reportWaiting), findsOneWidget);
    expect(api.viewed, isEmpty);
  });
}
