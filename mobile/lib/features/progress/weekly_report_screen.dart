import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart';

import '../../app/router.dart';
import '../../core/api/api_providers.dart';
import '../../core/api/server_revision.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/models/models.dart';
import '../../core/theme/app_tokens.dart';
import '../../core/theme/skill_visuals.dart';
import '../../core/widgets/app_widgets.dart';

final reportHistoryProvider = FutureProvider.autoDispose<List<ReportSummary>>((
  ref,
) {
  refetchWhenServerChanges(ref);
  return ref.watch(wordOsApiProvider).weeklyReports();
});

// Immutable snapshots don't need a refresh when an unrelated lesson finishes.
final weeklyReportProvider = FutureProvider.autoDispose
    .family<WeeklyReport, String>(
      (ref, id) => ref.watch(wordOsApiProvider).weeklyReport(id),
    );

String _range(AppStrings s, DateTime start, DateTime end) {
  final format = DateFormat.yMMMd(s.locale.languageCode);
  return '${format.format(start)} – ${format.format(end)}';
}

class ReportHistoryScreen extends ConsumerWidget {
  const ReportHistoryScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    return Scaffold(
      appBar: AppBar(title: Text(s.weeklyReports)),
      body: SafeArea(
        child: ref
            .watch(reportHistoryProvider)
            .when(
              loading: () => BusyView(message: s.loading),
              error: (e, _) => ErrorView.from(
                e,
                s,
                onRetry: () => ref.invalidate(reportHistoryProvider),
              ),
              data: (reports) => RefreshIndicator(
                onRefresh: () async =>
                    ref.refresh(reportHistoryProvider.future),
                child: ListView.separated(
                  physics: const AlwaysScrollableScrollPhysics(),
                  padding: const EdgeInsets.all(AppSpacing.md),
                  itemCount: reports.isEmpty ? 1 : reports.length,
                  separatorBuilder: (_, _) =>
                      const SizedBox(height: AppSpacing.sm),
                  itemBuilder: (context, index) {
                    if (reports.isEmpty) {
                      return EmptyState(
                        icon: Icons.calendar_month_rounded,
                        title: s.weeklyReports,
                        message: s.reportWaiting,
                      );
                    }
                    final r = reports[index];
                    return AppCard(
                      onTap: () =>
                          context.push(Routes.report(r.id), extra: 'history'),
                      child: Row(
                        children: [
                          Badge(
                            isLabelVisible: r.unread,
                            child: Icon(
                              Icons.date_range_rounded,
                              color: context.colors.primary,
                            ),
                          ),
                          const SizedBox(width: AppSpacing.md),
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Text(
                                  _range(s, r.start, r.end),
                                  style: context.text.titleSmall,
                                ),
                                Text(
                                  '${s.dayCount(r.learningDays)}   ·   ${s.wordsActivatedLabel}  ${r.activated}',
                                  style: context.text.bodySmall,
                                ),
                              ],
                            ),
                          ),
                          const Icon(Icons.chevron_right_rounded),
                        ],
                      ),
                    );
                  },
                ),
              ),
            ),
      ),
    );
  }
}

class WeeklyReportScreen extends ConsumerWidget {
  const WeeklyReportScreen({super.key, required this.id});
  final String id;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final provider = weeklyReportProvider(id);
    return Scaffold(
      appBar: AppBar(title: Text(s.weeklyReport)),
      body: SafeArea(
        child: ref
            .watch(provider)
            .when(
              loading: () => BusyView(message: s.loading),
              error: (e, _) =>
                  ErrorView.from(e, s, onRetry: () => ref.invalidate(provider)),
              data: (r) => _ReportBody(key: ValueKey(r.id), report: r),
            ),
      ),
    );
  }
}

class _ReportBody extends ConsumerStatefulWidget {
  const _ReportBody({super.key, required this.report});
  final WeeklyReport report;

  @override
  ConsumerState<_ReportBody> createState() => _ReportBodyState();
}

class _ReportBodyState extends ConsumerState<_ReportBody> {
  @override
  void initState() {
    super.initState();
    if (widget.report.unread) {
      WidgetsBinding.instance.addPostFrameCallback((_) async {
        if (!mounted || ModalRoute.of(context)?.isCurrent != true) return;
        try {
          await ref.read(wordOsApiProvider).markReportViewed(widget.report.id);
        } catch (_) {
          // The receipt is idempotent. An offline reader can reopen to retry.
        }
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final r = widget.report;
    String share(double? value) => value == null ? '—' : s.percent(value);
    const gap = SizedBox(height: AppSpacing.sm);
    return ListView(
      padding: const EdgeInsets.all(AppSpacing.md),
      children: [
        AppCard(
          color: context.colors.primaryContainer,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(_range(s, r.start, r.end), style: context.text.labelLarge),
              gap,
              Row(
                children: [
                  Icon(
                    r.goalMet ? Icons.emoji_events_rounded : Icons.flag_rounded,
                    color: context.colors.primary,
                  ),
                  const SizedBox(width: AppSpacing.xs),
                  Expanded(
                    child: Text(
                      '${s.weeklyGoal} · ${s.weeklyGoalProgress(r.learningDays, r.goalDays)}',
                      style: context.text.titleMedium,
                    ),
                  ),
                ],
              ),
              gap,
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  for (var i = 0; i < 7; i++)
                    Expanded(
                      child: _day(
                        s,
                        DateTime(r.start.year, r.start.month, r.start.day + i),
                      ),
                    ),
                ],
              ),
              gap,
              Text(
                s.reportMessage(
                  r.message,
                  r.learningDays,
                  r.practiced,
                  r.activated,
                  r.added,
                ),
                style: context.text.bodyLarge,
              ),
            ],
          ),
        ),
        gap,
        _section(s.reportGrowth, [
          _row(s.wordsAdded, '${r.added}'),
          _row(s.practicedWords, '${r.practiced}'),
          _row(s.completedAllSkills, '${r.completedAllSkills}'),
          _row(
            s.wordsActivatedLabel,
            // "+0" in green would congratulate a week in which none did.
            r.activated > 0 ? '+${r.activated}' : '0',
            color: r.activated > 0 ? context.palette.success : null,
          ),
          _row(s.wordsActive, '${r.active}'),
        ]),
        gap,
        _section(s.activityByDay, [
          _row(s.learningDays, '${r.learningDays}'),
          _row(s.sessionsCompleted, '${r.sessions}'),
          _row(s.legendPractice, '${r.practice}'),
          _row(s.skillsCompletedLabel, '${r.skillsCompleted}'),
          _row(
            s.learningTime,
            s.minutes(r.durationMs == null ? null : r.durationMs! / 60000),
          ),
          _row(
            s.reportMissions,
            r.missionRate == null
                ? '—'
                : '${r.missionsCompleted}/${r.missions}  ·  ${share(r.missionRate)}',
          ),
          if (r.missionRate != null)
            LinearProgressIndicator(
              value: r.missionRate,
              borderRadius: AppRadii.chipBorder,
            ),
        ]),
        if (r.changes.isNotEmpty) ...[
          gap,
          _section(s.comparedWithLastWeek, [
            for (final change in r.changes) _change(s, change),
          ]),
        ],
        const SizedBox(height: AppSpacing.lg),
        SectionHeader(title: s.fiveSkills, subtitle: s.reportSkillHint),
        for (final skill in r.skills) ...[
          _section(s.skillName(skill.skill), [
            _row(s.reportAttempts, '${skill.attempts}'),
            _row(s.firstAttemptAccuracy, share(skill.first)),
            if (skill.first != null)
              LinearProgressIndicator(
                value: skill.first,
                color: SkillVisuals.color(context, skill.skill),
                borderRadius: AppRadii.chipBorder,
              ),
            _row(s.overallAccuracy, share(skill.overall)),
            _row(s.reportRetries, share(skill.retries)),
          ], skill: skill.skill),
          gap,
        ],
        _section(s.weeklyReview, [
          _row(s.reportReviewed, '${r.review.words}'),
          _row(s.reportCorrect, '${r.review.correct}'),
          _row(s.reportIncorrect, '${r.review.incorrect}'),
          _row(s.firstAttemptAccuracy, share(r.review.first)),
          _row(s.overallAccuracy, share(r.review.overall)),
        ]),
        gap,
        OutlinedButton.icon(
          onPressed: () {
            if (GoRouterState.of(context).extra == 'history') {
              context.pop();
            } else {
              context.pushReplacement(Routes.reports);
            }
          },
          icon: const Icon(Icons.history_rounded),
          label: Text(s.reportPrevious),
        ),
      ],
    );
  }

  Widget _day(AppStrings s, DateTime day) {
    final learned = widget.report.learnedDates.contains(day);
    final locale = s.locale.languageCode;
    return Semantics(
      label:
          '${DateFormat.EEEE(locale).format(day)} · ${learned ? s.reportDayOn : s.reportDayOff}',
      excludeSemantics: true,
      child: Column(
        children: [
          FittedBox(
            child: Text(
              DateFormat.E(locale).format(day),
              style: context.text.labelSmall,
            ),
          ),
          const SizedBox(height: AppSpacing.xxs),
          Icon(
            learned ? Icons.check_circle_rounded : Icons.circle_outlined,
            color: learned ? context.palette.success : context.colors.outline,
          ),
        ],
      ),
    );
  }

  Widget _change(AppStrings s, ReportChange change) {
    final skill = SkillType.values
        .where((v) => v.wire == change.metric)
        .firstOrNull;
    final metric = ProgressMetric.values
        .where((v) => v.wire == change.metric)
        .firstOrNull;
    if (metric == null && skill == null) return const SizedBox.shrink();
    final label = skill == null
        ? s.metricLabel(metric!)
        : '${s.skillName(skill)} · ${s.firstAttemptAccuracy}';
    final suffix = skill == null ? '' : '%';
    final (icon, color) = switch (change.direction) {
      ProgressVerdict.up => (
        Icons.trending_up_rounded,
        context.palette.success,
      ),
      ProgressVerdict.down => (
        Icons.trending_down_rounded,
        context.palette.warning,
      ),
      _ => (Icons.trending_flat_rounded, context.colors.onSurfaceVariant),
    };
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: AppSpacing.xs),
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(label),
                Text(
                  s.reportWas('${change.previous}$suffix'),
                  style: context.text.bodySmall,
                ),
              ],
            ),
          ),
          Icon(
            icon,
            color: color,
            semanticLabel: s.verdictLabel(change.direction),
          ),
          const SizedBox(width: AppSpacing.xs),
          Text('${change.current}$suffix', style: context.text.titleSmall),
        ],
      ),
    );
  }

  Widget _section(String title, List<Widget> rows, {SkillType? skill}) =>
      AppCard(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                if (skill != null) ...[
                  Icon(
                    SkillVisuals.icon(skill),
                    color: SkillVisuals.color(context, skill),
                  ),
                  const SizedBox(width: AppSpacing.xs),
                ],
                Expanded(child: Text(title, style: context.text.titleMedium)),
              ],
            ),
            const SizedBox(height: AppSpacing.xs),
            ...rows,
          ],
        ),
      );

  Widget _row(String label, String value, {Color? color}) => Padding(
    padding: const EdgeInsets.symmetric(vertical: AppSpacing.xs),
    child: Row(
      mainAxisAlignment: MainAxisAlignment.spaceBetween,
      children: [
        Flexible(
          flex: 3,
          child: Padding(
            padding: const EdgeInsetsDirectional.only(end: AppSpacing.xs),
            child: Text(label),
          ),
        ),
        Flexible(
          flex: 2,
          child: Text(
            value,
            textAlign: TextAlign.end,
            style: context.text.titleSmall?.copyWith(color: color),
          ),
        ),
      ],
    ),
  );
}
