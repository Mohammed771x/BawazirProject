import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:intl/intl.dart' hide TextDirection;

import '../../app/router.dart';
import '../../core/api/api_providers.dart';
import '../../core/api/server_revision.dart';
import '../../core/api/wordos_api.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/models/models.dart';
import '../../core/theme/app_tokens.dart';
import '../../core/theme/skill_visuals.dart';
import '../../core/widgets/app_widgets.dart';
import 'progress_charts.dart';

final progressProvider = FutureProvider.autoDispose<StudentProgress>((ref) {
  refetchWhenServerChanges(ref);
  return ref.watch(wordOsApiProvider).progress();
});

/// How much the learner has learned, what is left, and how steadily they are
/// at it (ADR-148).
///
/// Nothing here is worked out on the phone (rule R1). The detailed figures an
/// Owner reads stay in the admin site; this page keeps to what a learner can
/// act on, and says in words what each one counts.
class ProgressScreen extends ConsumerWidget {
  const ProgressScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final progress = ref.watch(progressProvider);

    return Scaffold(
      appBar: AppBar(
        title: Text(s.myProgress),
        actions: [
          IconButton(
            tooltip: s.weeklyReports,
            icon: const Icon(Icons.calendar_month_rounded),
            onPressed: () => context.push(Routes.reports),
          ),
          IconButton(
            tooltip: s.howCounted,
            icon: const Icon(Icons.info_outline_rounded),
            onPressed: () => _explain(context, s),
          ),
        ],
      ),
      body: SafeArea(
        child: progress.when(
          // Every answer given in another tab refetches this; the page the
          // learner is reading stays while it does.
          skipLoadingOnReload: true,
          loading: () => BusyView(message: s.loading),
          error: (e, _) => ErrorView.from(
            e,
            s,
            onRetry: () => ref.invalidate(progressProvider),
          ),
          data: (p) => RefreshIndicator(
            onRefresh: () async => ref.refresh(progressProvider.future),
            child: p.vocabulary.added == 0 && p.totals.sessions == 0
                ? _empty(context, s)
                : _page(context, s, p),
          ),
        ),
      ),
    );
  }

  Widget _empty(BuildContext context, AppStrings s) => ListView(
    padding: const EdgeInsets.all(AppSpacing.md),
    children: [
      const SizedBox(height: AppSpacing.xxl),
      EmptyState(
        icon: Icons.insights_rounded,
        title: s.progressEmptyTitle,
        message: s.progressEmptyBody,
      ),
      const SizedBox(height: AppSpacing.lg),
      Center(
        child: FilledButton.icon(
          onPressed: () => context.push(Routes.addWord),
          icon: const Icon(Icons.add_rounded),
          label: Text(s.addWord),
        ),
      ),
    ],
  );

  Widget _page(BuildContext context, AppStrings s, StudentProgress p) {
    const gap = SizedBox(height: AppSpacing.lg);
    return ListView(
      padding: const EdgeInsets.fromLTRB(
        AppSpacing.md,
        AppSpacing.sm,
        AppSpacing.md,
        AppSpacing.xl,
      ),
      children: [
        _VocabularySection(p.vocabulary),
        gap,
        _WeekSection(p),
        gap,
        SectionHeader(title: s.fiveSkills, subtitle: s.fiveSkillsHint),
        for (final skill in p.skills) ...[
          _SkillCard(skill),
          const SizedBox(height: AppSpacing.xs),
        ],
        gap,
        SectionHeader(
          title: s.vocabularyJourney,
          subtitle: s.vocabularyJourneyHint,
        ),
        _Journey(p.journey),
        gap,
        _TrendsSection(p),
        gap,
        SectionHeader(title: s.achievements),
        _Badges(p.badges),
      ],
    );
  }

  void _explain(BuildContext context, AppStrings s) =>
      showModalBottomSheet<void>(
        context: context,
        isScrollControlled: true,
        showDragHandle: true,
        builder: (sheet) => SafeArea(
          child: ConstrainedBox(
            constraints: BoxConstraints(
              maxHeight: MediaQuery.sizeOf(sheet).height * 0.8,
            ),
            child: ListView(
              shrinkWrap: true,
              padding: const EdgeInsets.fromLTRB(
                AppSpacing.lg,
                0,
                AppSpacing.lg,
                AppSpacing.lg,
              ),
              children: [
                Text(s.howCounted, style: sheet.text.titleLarge),
                for (final (title, body) in s.howCountedItems) ...[
                  const SizedBox(height: AppSpacing.md),
                  Text(title, style: sheet.text.titleSmall),
                  const SizedBox(height: 2),
                  Text(body, style: sheet.text.bodyMedium),
                ],
              ],
            ),
          ),
        ),
      );
}

TextStyle? _quiet(BuildContext context) => context.text.bodySmall?.copyWith(
  color: context.colors.onSurface.withValues(alpha: 0.65),
);

/// What stands at the far end of a row: its own width where that fits, and
/// never more than [share] of the screen, so a large text size wraps it
/// instead of pushing the rest away.
class _End extends StatelessWidget {
  const _End({required this.child, this.share = 0.4});

  final Widget child;
  final double share;

  @override
  Widget build(BuildContext context) => ConstrainedBox(
    constraints: BoxConstraints(
      maxWidth: MediaQuery.sizeOf(context).width * share,
    ),
    child: child,
  );
}

/// Two columns of cards, or one where the learner's text size leaves no room.
class _Tiles extends StatelessWidget {
  const _Tiles({required this.children});

  final List<Widget> children;

  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, box) {
      const gap = AppSpacing.xs;
      final scale = MediaQuery.textScalerOf(context).scale(14) / 14;
      final columns = box.maxWidth / scale < 250 ? 1 : 2;
      final width = (box.maxWidth - gap * (columns - 1)) / columns;
      return Wrap(
        spacing: gap,
        runSpacing: gap,
        children: [
          for (final child in children) SizedBox(width: width, child: child),
        ],
      );
    },
  );
}

// ── The words ────────────────────────────────────────────────────────────────

class _VocabularySection extends ConsumerWidget {
  const _VocabularySection(this.words);

  final VocabularyProgress words;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final opens = words.nextReadyAt?.toLocal();

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        SectionHeader(title: s.myVocabulary),
        _Tiles(
          children: [
            _Counter(
              value: words.added,
              label: s.wordsAdded,
              icon: Icons.library_books_rounded,
              color: context.colors.primary,
              onTap: () => context.go(Routes.vocabulary),
            ),
            _Counter(
              value: words.inProgress,
              label: s.wordsInProgress,
              icon: Icons.trending_up_rounded,
              color: context.palette.skillListening,
            ),
            _Counter(
              value: words.active,
              label: s.wordsActive,
              hint: s.wordsActiveHint,
              icon: Icons.verified_rounded,
              color: context.palette.success,
              onTap: () => context.push(Routes.activeWords),
            ),
            _Counter(
              value: words.awaitingPractice,
              label: s.wordsAwaiting,
              hint: words.awaitingPractice > 0 ? s.wordsAwaitingHint : null,
              icon: Icons.play_circle_rounded,
              color: context.palette.warning,
              onTap: () => context.go(Routes.hub),
            ),
          ],
        ),
        if (opens != null) ...[
          const SizedBox(height: AppSpacing.xs),
          Text(
            s.wordsNextReady(
              DateFormat.MMMd(s.locale.languageCode).add_jm().format(opens),
            ),
            style: _quiet(context),
          ),
        ],
        if (words.archived > 0) ...[
          const SizedBox(height: AppSpacing.xs),
          Text(s.wordsArchivedNote(words.archived), style: _quiet(context)),
        ],
      ],
    );
  }
}

class _Counter extends StatelessWidget {
  const _Counter({
    required this.value,
    required this.label,
    required this.icon,
    required this.color,
    this.hint,
    this.onTap,
  });

  final int value;
  final String label;
  final String? hint;
  final IconData icon;
  final Color color;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) => MergeSemantics(
    child: AppCard(
      onTap: onTap,
      padding: const EdgeInsets.all(AppSpacing.sm),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(icon, color: color, size: 22),
              const SizedBox(width: AppSpacing.xs),
              Flexible(
                child: FittedBox(
                  child: Text(
                    '$value',
                    style: context.text.headlineMedium?.copyWith(
                      fontWeight: FontWeight.w800,
                    ),
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.xxs),
          Text(label, style: context.text.labelLarge),
          // Kept as a line even when empty, so the cards of one row are
          // the same height.
          Text(hint ?? '', style: _quiet(context)),
        ],
      ),
    ),
  );
}

// ── This week ────────────────────────────────────────────────────────────────

class _WeekSection extends ConsumerWidget {
  const _WeekSection(this.progress);

  final StudentProgress progress;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final week = progress.week;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        SectionHeader(title: s.thisWeek),
        _ConsistencyCard(progress.consistency),
        const SizedBox(height: AppSpacing.xs),
        AppCard(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(s.activityByDay, style: context.text.titleSmall),
              const SizedBox(height: AppSpacing.sm),
              _WeekChart(week.days),
              const Divider(height: AppSpacing.lg),
              _Figure(s.learningDays, '${week.learningDays}'),
              _Figure(s.sessionsCompleted, '${week.sessions}'),
              _Figure(s.skillsCompletedLabel, '${week.skillsCompleted}'),
              _Figure(s.wordsAdded, '${week.wordsAdded}'),
              _Figure(s.wordsActivatedLabel, '${week.wordsActivated}'),
              _Figure(s.learningTime, s.minutes(week.learningMinutes)),
              const SizedBox(height: AppSpacing.xs),
              Text(
                s.learningTimeTotal(
                  progress.totals.learningMinutes == null
                      ? null
                      : s.minutes(progress.totals.learningMinutes),
                  progress.totals.sessions,
                  progress.totals.learningDays,
                ),
                style: _quiet(context),
              ),
            ],
          ),
        ),
        const SizedBox(height: AppSpacing.xs),
        _ComparisonCard(progress.comparison),
      ],
    );
  }
}

/// A name and its figure, on one line where they fit.
class _Figure extends StatelessWidget {
  const _Figure(this.label, this.value, {this.hint});

  final String label;
  final String value;
  final String? hint;

  @override
  Widget build(BuildContext context) => MergeSemantics(
    child: Padding(
      padding: const EdgeInsets.symmetric(vertical: 5),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(label, style: context.text.bodyMedium),
                if (hint != null) Text(hint!, style: _quiet(context)),
              ],
            ),
          ),
          const SizedBox(width: AppSpacing.sm),
          _End(
            share: 0.35,
            child: Text(
              value,
              style: context.text.titleSmall,
              textAlign: TextAlign.end,
            ),
          ),
        ],
      ),
    ),
  );
}

class _WeekChart extends ConsumerWidget {
  const _WeekChart(this.days);

  final List<DayProgress> days;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final lessons = context.colors.primary;
    final practice = lessons.withValues(alpha: 0.4);
    final short = DateFormat.E(s.locale.languageCode);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        ProgressBars(
          bars: [
            for (final d in days)
              ProgressBar(
                label: short.format(d.date),
                segments: [
                  (d.sessions.toDouble(), lessons),
                  (d.practice.toDouble(), practice),
                ],
                semantics: s.dayActivityLabel(
                  DateFormat.EEEE(s.locale.languageCode).format(d.date),
                  d.sessions + d.practice,
                ),
                emphasised: d.today,
                faded: d.future,
                mark: Icon(
                  d.learned
                      ? Icons.check_circle_rounded
                      : Icons.circle_outlined,
                  size: 16,
                  color: d.learned
                      ? context.palette.success
                      : context.palette.border.withValues(
                          alpha: d.future ? 0.5 : 1,
                        ),
                ),
              ),
          ],
        ),
        const SizedBox(height: AppSpacing.xs),
        Wrap(
          spacing: AppSpacing.md,
          runSpacing: AppSpacing.xxs,
          children: [
            LegendDot(color: lessons, label: s.legendLessons),
            LegendDot(color: practice, label: s.legendPractice),
          ],
        ),
      ],
    );
  }
}

class _ConsistencyCard extends ConsumerWidget {
  const _ConsistencyCard(this.consistency);

  final Consistency consistency;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final c = consistency;
    final alive = c.currentStreak > 0;
    final flame = alive
        ? context.palette.skillWriting
        : context.colors.onSurface.withValues(alpha: 0.35);
    final goal = c.goalMet ? context.palette.success : context.colors.primary;

    return AppCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(Icons.local_fire_department_rounded, color: flame, size: 40),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(s.currentStreak, style: _quiet(context)),
                    Text(
                      alive ? s.dayCount(c.currentStreak) : '0',
                      style: context.text.titleLarge?.copyWith(
                        fontWeight: FontWeight.w800,
                      ),
                    ),
                  ],
                ),
              ),
              _End(
                share: 0.3,
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.end,
                  children: [
                    Text(
                      s.longestStreak,
                      style: _quiet(context),
                      textAlign: TextAlign.end,
                    ),
                    Text(
                      c.longestStreak == 0 ? '0' : s.dayCount(c.longestStreak),
                      style: context.text.titleSmall,
                      textAlign: TextAlign.end,
                    ),
                  ],
                ),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.xs),
          Text(
            c.learnedToday
                ? s.streakDoneToday
                : alive
                ? s.streakKeepAlive
                : s.streakStart,
            style: context.text.bodySmall,
          ),
          const Divider(height: AppSpacing.lg),
          Row(
            children: [
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(s.weeklyGoal, style: _quiet(context)),
                    Text(
                      s.weeklyGoalProgress(c.learningDaysThisWeek, c.goalDays),
                      style: context.text.titleSmall,
                    ),
                  ],
                ),
              ),
              _End(
                child: TextButton(
                  onPressed: () => _changeGoal(context, ref, s),
                  child: Text(s.weeklyGoalChange, textAlign: TextAlign.center),
                ),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.xxs),
          _Bar(
            parts: [(c.learningDaysThisWeek.clamp(0, c.goalDays), goal)],
            of: c.goalDays,
          ),
          if (c.goalMet) ...[
            const SizedBox(height: AppSpacing.xs),
            Text(
              s.weeklyGoalMet,
              style: context.text.labelLarge?.copyWith(color: goal),
            ),
          ],
        ],
      ),
    );
  }

  Future<void> _changeGoal(
    BuildContext context,
    WidgetRef ref,
    AppStrings s,
  ) async {
    final chosen = await showModalBottomSheet<int>(
      context: context,
      showDragHandle: true,
      isScrollControlled: true,
      builder: (sheet) => SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.fromLTRB(
            AppSpacing.lg,
            0,
            AppSpacing.lg,
            AppSpacing.lg,
          ),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(s.weeklyGoalAsk, style: sheet.text.titleMedium),
              const SizedBox(height: AppSpacing.md),
              Wrap(
                spacing: AppSpacing.xs,
                runSpacing: AppSpacing.xs,
                children: [
                  for (var n = 1; n <= DateTime.daysPerWeek; n++)
                    ChoiceChip(
                      label: Text(s.dayCount(n)),
                      selected: n == consistency.goalDays,
                      onSelected: (_) => Navigator.of(sheet).pop(n),
                    ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
    if (chosen == null || chosen == consistency.goalDays) return;

    try {
      // The write refetches the page by itself (ADR-094).
      await ref.read(wordOsApiProvider).setWeeklyGoal(chosen);
    } catch (raw) {
      final e = ApiException.from(raw);
      if (context.mounted) {
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text(s.apiError(e.code, e.message))));
      }
    }
  }
}

/// A progress bar of one or more parts, first to last in reading direction.
class _Bar extends StatelessWidget {
  const _Bar({required this.parts, required this.of, this.height = 10});

  final List<(int, Color)> parts;
  final int of;
  final double height;

  @override
  Widget build(BuildContext context) {
    final filled = parts.fold(0, (n, p) => n + p.$1);
    return ExcludeSemantics(
      child: ClipRRect(
        borderRadius: BorderRadius.circular(height / 2),
        child: SizedBox(
          height: height,
          child: Row(
            spacing: 2,
            children: [
              for (final (n, color) in parts)
                if (n > 0)
                  Expanded(
                    flex: n,
                    child: ColoredBox(
                      color: color,
                      child: const SizedBox.expand(),
                    ),
                  ),
              if (of > filled || of == 0)
                Expanded(
                  flex: of == 0 ? 1 : of - filled,
                  child: ColoredBox(
                    color: context.palette.border,
                    child: const SizedBox.expand(),
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }
}

class _ComparisonCard extends ConsumerWidget {
  const _ComparisonCard(this.comparison);

  final List<WeekComparison> comparison;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final known = [
      for (final c in comparison)
        if (c.metric != null) c,
    ];
    final compared = known
        .where((c) => c.verdict != ProgressVerdict.notEnough)
        .toList();
    final reasons = {
      for (final c in known)
        if (c.verdict == ProgressVerdict.notEnough) s.notEnoughReason(c.reason),
    };
    if (known.isEmpty) return const SizedBox.shrink();

    return AppCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SizedBox(
            width: double.infinity,
            child: Text(s.comparedWithLastWeek, style: context.text.titleSmall),
          ),
          if (compared.isNotEmpty)
            Text(s.comparedSameMoment, style: _quiet(context)),
          const SizedBox(height: AppSpacing.xs),
          for (final c in compared) _row(context, s, c),
          for (final reason in reasons)
            Padding(
              padding: const EdgeInsets.only(top: AppSpacing.xxs),
              child: Text(reason, style: _quiet(context)),
            ),
        ],
      ),
    );
  }

  Widget _row(BuildContext context, AppStrings s, WeekComparison c) {
    final (icon, color) = switch (c.verdict) {
      ProgressVerdict.up => (
        Icons.arrow_upward_rounded,
        context.palette.success,
      ),
      ProgressVerdict.down => (
        Icons.arrow_downward_rounded,
        context.palette.warning,
      ),
      _ => (
        Icons.drag_handle_rounded,
        context.colors.onSurface.withValues(alpha: 0.6),
      ),
    };
    String figure(double? v) => v == null
        ? '—'
        : c.metric == ProgressMetric.accuracy
        ? s.percent(v)
        : '${v.round()}';

    return MergeSemantics(
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: 5),
        child: Row(
          children: [
            Icon(
              icon,
              size: 18,
              color: color,
              semanticLabel: s.verdictLabel(c.verdict),
            ),
            const SizedBox(width: AppSpacing.xs),
            Expanded(
              child: Text(
                s.metricLabel(c.metric!),
                style: context.text.bodyMedium,
              ),
            ),
            const SizedBox(width: AppSpacing.xs),
            _End(
              child: Text(
                s.comparisonWas(figure(c.current), figure(c.previous)),
                style: context.text.labelLarge,
                textAlign: TextAlign.end,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

// ── The five skills ──────────────────────────────────────────────────────────

class _SkillCard extends ConsumerStatefulWidget {
  const _SkillCard(this.progress);

  final SkillProgress progress;

  @override
  ConsumerState<_SkillCard> createState() => _SkillCardState();
}

class _SkillCardState extends ConsumerState<_SkillCard> {
  bool _open = false;

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final p = widget.progress;
    final color = SkillVisuals.color(context, p.skill);
    // One figure on the closed card. Speaking has no questions to be accurate
    // about, so it shows how often its words passed.
    final headline = p.accuracyReady && p.firstAttemptAccuracy != null
        ? s.accuracyShort(p.firstAttemptAccuracy!)
        : p.successReady && p.successRate != null
        ? s.successShort(p.successRate!)
        : null;

    return AppCard(
      onTap: () => setState(() => _open = !_open),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Icon(SkillVisuals.icon(p.skill), color: color, size: 22),
              const SizedBox(width: AppSpacing.xs),
              Expanded(
                child: Text(
                  s.skillName(p.skill),
                  style: context.text.titleSmall,
                ),
              ),
              if (headline != null)
                _End(
                  child: Text(
                    headline,
                    style: context.text.labelLarge,
                    textAlign: TextAlign.end,
                  ),
                ),
              Icon(
                _open ? Icons.expand_less_rounded : Icons.expand_more_rounded,
                color: context.colors.onSurface.withValues(alpha: 0.5),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.xs),
          _Bar(
            parts: [
              (p.completed, color),
              (p.readyNow, color.withValues(alpha: 0.45)),
            ],
            of: p.eligible,
          ),
          const SizedBox(height: AppSpacing.xs),
          Text(
            p.eligible == 0
                ? s.noWordsReachedSkill
                : s.completedOf(p.completed, p.eligible),
            style: context.text.bodyMedium,
          ),
          if (p.pending > 0)
            Text(
              [
                if (p.readyNow > 0) s.skillReady(p.readyNow),
                if (p.opensLater > 0) s.skillLater(p.opensLater),
              ].join(' · '),
              style: _quiet(context),
            ),
          if (_open) ..._details(context, s, p),
        ],
      ),
    );
  }

  List<Widget> _details(BuildContext context, AppStrings s, SkillProgress p) {
    String share(double? v, {required bool ready}) => v == null
        ? s.noAnswersYet
        : ready
        ? s.percent(v)
        : s.fewAnswersYet;
    return [
      const Divider(height: AppSpacing.lg),
      if (p.skill != SkillType.speaking) ...[
        _Figure(
          s.firstAttemptAccuracy,
          share(p.firstAttemptAccuracy, ready: p.accuracyReady),
          hint: s.firstAttemptAccuracyHint,
        ),
        _Figure(
          s.overallAccuracy,
          share(p.overallAccuracy, ready: p.accuracyReady),
          hint: s.overallAccuracyHint,
        ),
      ],
      _Figure(
        s.successRate,
        share(p.successRate, ready: p.successReady),
        hint: s.successRateHint,
      ),
      if (p.skill != SkillType.speaking)
        _Figure(
          s.retryRate,
          share(p.retryRate, ready: p.accuracyReady),
          hint: s.retryRateHint,
        )
      else
        Text(s.speakingNoAccuracy, style: _quiet(context)),
      if (p.notReached > 0) ...[
        const SizedBox(height: AppSpacing.xs),
        Text(s.skillNotReached(p.notReached), style: _quiet(context)),
      ],
    ];
  }
}

// ── The journey ──────────────────────────────────────────────────────────────

class _Journey extends ConsumerWidget {
  const _Journey(this.stages);

  final List<JourneyStage> stages;

  @override
  Widget build(BuildContext context, WidgetRef ref) => AppCard(
    padding: const EdgeInsets.symmetric(vertical: AppSpacing.xs),
    child: Column(
      children: [
        for (final (i, stage) in stages.indexed)
          _stage(
            context,
            ref.watch(stringsProvider),
            stage,
            first: i == 0,
            last: i == stages.length - 1,
          ),
      ],
    ),
  );

  Widget _stage(
    BuildContext context,
    AppStrings s,
    JourneyStage stage, {
    required bool first,
    required bool last,
  }) {
    final (icon, color) = switch (stage.step) {
      JourneyStep.newWord => (Icons.add_circle_rounded, context.colors.primary),
      JourneyStep.meaningSelected => (
        Icons.translate_rounded,
        context.colors.primary,
      ),
      JourneyStep.skill => (
        SkillVisuals.icon(stage.skill!),
        SkillVisuals.color(context, stage.skill!),
      ),
      JourneyStep.active => (Icons.verified_rounded, context.palette.success),
    };
    final open = switch (stage.step) {
      JourneyStep.skill when stage.here > 0 => () => context.push(
        Routes.wordsAtSkill(stage.skill!),
      ),
      JourneyStep.active when stage.here > 0 => () => context.push(
        Routes.activeWords,
      ),
      JourneyStep.newWord ||
      JourneyStep.meaningSelected => () => context.go(Routes.vocabulary),
      _ => null,
    };
    final counts = switch (stage.step) {
      JourneyStep.skill => s.journeyPassed(stage.passed),
      JourneyStep.active => s.wordCount(stage.here),
      _ => s.journeyAll(stage.passed),
    };

    Widget wire(bool hidden) => Expanded(
      child: Container(
        width: 2,
        color: hidden ? Colors.transparent : context.palette.border,
      ),
    );

    return MergeSemantics(
      child: InkWell(
        onTap: open,
        child: IntrinsicHeight(
          child: Row(
            children: [
              const SizedBox(width: AppSpacing.md),
              Column(
                children: [
                  wire(first),
                  Container(
                    width: 36,
                    height: 36,
                    decoration: BoxDecoration(
                      color: color.withValues(alpha: 0.14),
                      shape: BoxShape.circle,
                    ),
                    child: Icon(icon, size: 19, color: color),
                  ),
                  wire(last),
                ],
              ),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: Padding(
                  padding: const EdgeInsets.symmetric(vertical: AppSpacing.sm),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        s.journeyStep(stage),
                        style: context.text.titleSmall,
                      ),
                      Text(counts, style: _quiet(context)),
                    ],
                  ),
                ),
              ),
              if (stage.step == JourneyStep.skill && stage.here > 0)
                _End(
                  share: 0.3,
                  child: Text(
                    s.journeyHere(stage.here),
                    style: context.text.labelLarge,
                    textAlign: TextAlign.end,
                  ),
                ),
              SizedBox(
                width: AppSpacing.xl,
                child: open == null
                    ? null
                    : Icon(
                        Icons.chevron_right_rounded,
                        color: context.colors.onSurface.withValues(alpha: 0.5),
                      ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

// ── The weeks ────────────────────────────────────────────────────────────────

class _TrendsSection extends ConsumerStatefulWidget {
  const _TrendsSection(this.progress);

  final StudentProgress progress;

  @override
  ConsumerState<_TrendsSection> createState() => _TrendsSectionState();
}

class _TrendsSectionState extends ConsumerState<_TrendsSection> {
  SkillType? _chosen;

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final trends = widget.progress.trends;
    final weeks = trends.weeks;
    final date = DateFormat.MMMd(s.locale.languageCode);
    final day = DateFormat('d/M');
    final captions = [
      for (final w in weeks)
        w.current ? s.weekCurrent : s.weekOf(date.format(w.weekStart)),
    ];
    final skill = trends.skillsReady.contains(_chosen)
        ? _chosen
        : trends.skillsReady.firstOrNull;

    ProgressBars counts(int Function(WeekPoint) of, Color color) =>
        ProgressBars(
          bars: [
            for (final (i, w) in weeks.indexed)
              ProgressBar(
                label: day.format(w.weekStart),
                segments: [(of(w).toDouble(), color)],
                semantics: '${captions[i]}: ${of(w)}',
                emphasised: w.current,
              ),
          ],
        );

    final charts = <(String, Widget?)>[
      (
        s.trendAccuracy,
        trends.accuracyReady
            ? ProgressLine(
                values: [for (final w in weeks) w.accuracy],
                captions: captions,
                color: context.colors.primary,
              )
            : null,
      ),
      (
        s.trendActivated,
        trends.countsReady
            ? counts((w) => w.wordsActivated, context.palette.success)
            : null,
      ),
      (
        s.trendDays,
        trends.countsReady
            ? counts((w) => w.learningDays, context.colors.primary)
            : null,
      ),
      (
        s.trendSkills,
        // One skill at a time: five lines crossing on a phone say nothing.
        skill == null
            ? null
            : Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Wrap(
                    spacing: AppSpacing.xs,
                    children: [
                      for (final k in trends.skillsReady)
                        ChoiceChip(
                          avatar: Icon(
                            SkillVisuals.icon(k),
                            size: 16,
                            color: SkillVisuals.color(context, k),
                          ),
                          showCheckmark: false,
                          label: Text(s.skillName(k)),
                          selected: k == skill,
                          onSelected: (_) => setState(() => _chosen = k),
                        ),
                    ],
                  ),
                  const SizedBox(height: AppSpacing.xs),
                  ProgressLine(
                    key: ValueKey(skill),
                    values: [for (final w in weeks) w.skillSuccess[skill]],
                    captions: captions,
                    color: SkillVisuals.color(context, skill),
                  ),
                ],
              ),
      ),
    ];
    final ready = [
      for (final c in charts)
        if (c.$2 != null) c,
    ];

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        SectionHeader(title: s.progressOverTime),
        for (final (title, chart) in ready) ...[
          AppCard(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(title, style: context.text.titleSmall),
                const SizedBox(height: AppSpacing.sm),
                chart!,
              ],
            ),
          ),
          const SizedBox(height: AppSpacing.xs),
        ],
        // The charts still waiting, named together: four cards each saying
        // "not yet" would be most of a new learner's page.
        if (ready.length < charts.length)
          AppCard(
            color: context.palette.subtleSurface,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  [
                    for (final c in charts)
                      if (c.$2 == null) c.$1,
                  ].join(s.isArabic ? '، ' : ', '),
                  style: context.text.labelLarge,
                ),
                const SizedBox(height: AppSpacing.xxs),
                Text(s.trendNotEnough, style: _quiet(context)),
              ],
            ),
          ),
      ],
    );
  }
}

// ── Achievements ─────────────────────────────────────────────────────────────

class _Badges extends ConsumerWidget {
  const _Badges(this.badges);

  final List<Milestone> badges;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    return AppCard(
      child: Column(
        children: [
          for (final b in badges)
            if (b.kind != null) _badge(context, s, b),
        ],
      ),
    );
  }

  Widget _badge(BuildContext context, AppStrings s, Milestone b) {
    final icon = switch (b.kind!) {
      BadgeKind.activeWords => Icons.verified_rounded,
      BadgeKind.streak => Icons.local_fire_department_rounded,
      BadgeKind.activities => Icons.task_alt_rounded,
      BadgeKind.allSkills => Icons.stars_rounded,
    };
    final earned = b.earned != null;
    final color = earned
        ? context.palette.warning
        : context.colors.onSurface.withValues(alpha: 0.35);

    return MergeSemantics(
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: AppSpacing.xs),
        child: Row(
          children: [
            Container(
              width: 44,
              height: 44,
              decoration: BoxDecoration(
                color: color.withValues(alpha: 0.14),
                shape: BoxShape.circle,
              ),
              child: Icon(icon, color: color),
            ),
            const SizedBox(width: AppSpacing.sm),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  if (earned)
                    Text(
                      '${s.badgeTitle(b.kind!, b.earned!)} · ${s.badgeEarned}',
                      style: context.text.titleSmall,
                    ),
                  if (b.next != null) ...[
                    if (earned) const SizedBox(height: AppSpacing.xxs),
                    Text(
                      '${s.badgeTitle(b.kind!, b.next!)}: '
                      '${s.badgeProgress(b.value, b.next!)}',
                      style: earned ? _quiet(context) : context.text.titleSmall,
                    ),
                    const SizedBox(height: AppSpacing.xxs),
                    _Bar(
                      parts: [(b.value.clamp(0, b.next!), color)],
                      of: b.next!,
                      height: 6,
                    ),
                  ],
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
