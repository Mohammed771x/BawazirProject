import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:intl/intl.dart' hide TextDirection;

import '../../core/l10n/app_strings.dart';
import '../../core/models/models.dart';
import '../../core/theme/app_tokens.dart';
import '../../core/widgets/app_widgets.dart';
import 'journey_art.dart';
import 'journey_provider.dart';
import 'journey_text.dart';

/// My WordOS Journey (ADR-151): the avatar, the shield, the points and the
/// achievements, and exactly what comes next.
///
/// Nothing on it is worked out here (rule R1), and there is no other learner
/// on it: it is about how far this one has come.
class JourneyScreen extends ConsumerWidget {
  const JourneyScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final journey = ref.watch(journeyProvider);

    return Scaffold(
      appBar: AppBar(title: Text(s.journeyTitle)),
      body: SafeArea(
        child: journey.when(
          skipLoadingOnReload: true,
          loading: () => BusyView(message: s.loading),
          error: (e, _) => ErrorView.from(
            e,
            s,
            onRetry: () => ref.invalidate(journeyProvider),
          ),
          data: (j) => RefreshIndicator(
            onRefresh: () async => ref.refresh(journeyProvider.future),
            child: _page(context, s, j),
          ),
        ),
      ),
    );
  }

  Widget _page(BuildContext context, AppStrings s, Journey j) {
    const gap = SizedBox(height: AppSpacing.lg);
    const small = SizedBox(height: AppSpacing.sm);
    return ListView(
      padding: const EdgeInsets.fromLTRB(
        AppSpacing.md,
        AppSpacing.sm,
        AppSpacing.md,
        AppSpacing.xl,
      ),
      children: [
        if (!j.enabled)
          Padding(
            padding: const EdgeInsets.only(bottom: AppSpacing.lg),
            child: AppCard(child: Text(s.journeyOff)),
          ),
        if (j.avatar?.current case final stage?)
          _Hero(ladder: j.avatar!, stage: stage, xp: j.xp),
        for (final c in j.campaigns) ...[small, _CampaignBanner(c)],
        if (j.nextMilestone case final next?) ...[
          small,
          _NextMilestone(next, j.week),
        ],
        if (j.shield case final shield?) ...[
          small,
          _ShieldCard(shield, j.week),
        ],
        gap,
        _Totals(j),
        if (j.upcoming.isNotEmpty) ...[
          gap,
          SectionHeader(title: s.comingUp),
          AppCard(
            child: Column(
              children: [
                for (final (i, m) in j.upcoming.indexed) ...[
                  if (i > 0) const Divider(height: AppSpacing.lg),
                  _UpcomingRow(m, j.week),
                ],
              ],
            ),
          ),
        ],
        if (j.achievements case final achievements?) ...[
          gap,
          SectionHeader(
            title: s.achievements,
            trailing: Text(
              s.countOf(achievements.unlocked, achievements.total),
              style: context.text.titleSmall?.copyWith(
                color: context.colors.primary,
              ),
            ),
          ),
          for (final category in AchievementCategory.values)
            if (achievements.items.where((a) => a.category == category).toList()
                case final items when items.isNotEmpty) ...[
              _Category(category, items),
              small,
            ],
        ],
        if (j.xp case final xp?) ...[
          gap,
          _XpSection(xp),
        ],
      ],
    );
  }
}

TextStyle? _quiet(BuildContext context) => context.text.bodySmall?.copyWith(
  color: context.colors.onSurface.withValues(alpha: 0.65),
);

/// The number at the far end of a row: its own width where that fits, and
/// never so much that large text pushes out what it is the number of.
class _Figure extends StatelessWidget {
  const _Figure(this.text, {this.color});

  final String text;
  final Color? color;

  @override
  Widget build(BuildContext context) => ConstrainedBox(
    constraints: BoxConstraints(
      maxWidth: MediaQuery.sizeOf(context).width * 0.3,
    ),
    child: Text(
      text,
      textAlign: TextAlign.end,
      style: context.text.labelLarge?.copyWith(color: color),
    ),
  );
}

String _day(AppStrings s, DateTime day) =>
    DateFormat.yMMMd(s.locale.languageCode).format(day);

// ── The avatar ──────────────────────────────────────────────────────────────

class _Hero extends ConsumerWidget {
  const _Hero({required this.ladder, required this.stage, required this.xp});

  final RankLadder ladder;
  final RewardRank stage;
  final JourneyXp? xp;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final language = s.locale.languageCode;
    final color = Color(stage.color);
    final name = stage.name.of(language);
    final size = math.min(MediaQuery.sizeOf(context).width * 0.56, 230.0);

    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: BoxDecoration(
        borderRadius: AppRadii.cardBorder,
        border: Border.all(color: color.withValues(alpha: 0.35)),
        gradient: LinearGradient(
          begin: Alignment.topCenter,
          end: Alignment.bottomCenter,
          colors: [
            Color.alphaBlend(
              color.withValues(alpha: 0.24),
              context.colors.surface,
            ),
            context.colors.surface,
          ],
        ),
      ),
      child: Column(
        children: [
          FalconAvatar.of(
            stage,
            // A new stage is a new bird, with its own first breath.
            key: ValueKey(stage.key),
            size: size,
            alive: true,
            label: s.avatarLabel(name),
          ),
          const SizedBox(height: AppSpacing.sm),
          Text(
            name,
            textAlign: TextAlign.center,
            style: context.text.headlineSmall?.copyWith(
              fontWeight: FontWeight.w800,
            ),
          ),
          if (xp case final xp?) ...[
            const SizedBox(height: AppSpacing.xs),
            Wrap(
              spacing: AppSpacing.xs,
              runSpacing: AppSpacing.xs,
              alignment: WrapAlignment.center,
              children: [
                StatusPill(
                  label: s.xpAmount(xp.total),
                  icon: Icons.auto_awesome_rounded,
                  color: context.palette.warning,
                ),
                if (xp.thisWeek > 0)
                  StatusPill(
                    label: s.xpThisWeek(xp.thisWeek),
                    color: context.palette.success,
                  ),
              ],
            ),
          ],
          const SizedBox(height: AppSpacing.md),
          if (ladder.next case final next?) ...[
            JourneyBar(share: ladder.progress ?? 0, color: color),
            const SizedBox(height: AppSpacing.xs),
            Row(
              children: [
                Expanded(
                  child: Text(
                    s.nextRank(next.name.of(language)),
                    style: _quiet(context),
                  ),
                ),
                Text(
                  s.percent(ladder.progress ?? 0),
                  style: context.text.labelMedium?.copyWith(
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ],
            ),
          ] else
            Text(s.topStage, style: _quiet(context)),
          TextButton(
            onPressed: () => _showRanks(
              context,
              s,
              s.allStages,
              ladder,
              (rank, size) =>
                  FalconAvatar.of(rank, size: size, locked: !rank.reached),
            ),
            child: Text(s.allStages),
          ),
        ],
      ),
    );
  }
}

// ── What comes next ─────────────────────────────────────────────────────────

Widget _milestoneArt(JourneyMilestone m, double size) => switch (m.kind) {
  MilestoneKind.shield => ShieldArt(
    look: m.look,
    color: Color(m.color ?? 0xFF8E9BAE),
    size: size,
  ),
  MilestoneKind.avatar => FalconAvatar(
    look: m.look,
    color: Color(m.color ?? 0xFF8A7CF0),
    size: size,
    locked: true,
  ),
  MilestoneKind.achievement => AchievementMedal(
    category: m.category ?? AchievementCategory.special,
    metric: m.gaps.firstOrNull?.metric,
    target: m.gaps.firstOrNull?.target ?? 0,
    share: m.share,
    unlocked: false,
    size: size - 8,
  ),
};

class _NextMilestone extends ConsumerWidget {
  const _NextMilestone(this.milestone, this.week);

  final JourneyMilestone milestone;
  final JourneyWeek week;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final m = milestone;
    final color = context.colors.primary;
    final sentence = milestoneInOneSentence(s, m, week);
    final gaps = milestoneGaps(s, m, week);

    return AppCard(
      color: color.withValues(alpha: 0.07),
      borderColor: color.withValues(alpha: 0.35),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          _milestoneArt(m, 72),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  s.nextMilestone,
                  style: context.text.labelMedium?.copyWith(
                    color: color,
                    fontWeight: FontWeight.w800,
                  ),
                ),
                const SizedBox(height: 2),
                Text(
                  m.name.of(s.locale.languageCode),
                  style: context.text.titleMedium,
                ),
                const SizedBox(height: AppSpacing.xs),
                JourneyBar(share: m.share, color: color),
                const SizedBox(height: AppSpacing.xs),
                if (sentence != null)
                  Text(sentence, style: context.text.bodyMedium)
                else if (gaps.isNotEmpty) ...[
                  Text(s.milestoneManyGaps, style: _quiet(context)),
                  for (final gap in gaps)
                    Padding(
                      padding: const EdgeInsets.only(top: AppSpacing.xxs),
                      child: Text(
                        '•  ${s.sentence(gap)}',
                        style: context.text.bodyMedium,
                      ),
                    ),
                ] else if (m.description case final how?)
                  Text(
                    how.of(s.locale.languageCode),
                    style: context.text.bodyMedium,
                  ),
                if (m.xp case final xp?) ...[
                  const SizedBox(height: AppSpacing.xs),
                  _XpTag(xp),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _XpTag extends ConsumerWidget {
  const _XpTag(this.points);

  final int points;

  @override
  Widget build(BuildContext context, WidgetRef ref) => StatusPill(
    label: ref.watch(stringsProvider).xpGain(points),
    icon: Icons.auto_awesome_rounded,
    color: context.palette.warning,
  );
}

class _UpcomingRow extends ConsumerWidget {
  const _UpcomingRow(this.milestone, this.week);

  final JourneyMilestone milestone;
  final JourneyWeek week;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final m = milestone;
    final gaps = milestoneGaps(s, m, week);
    return Row(
      children: [
        _milestoneArt(m, 56),
        const SizedBox(width: AppSpacing.md),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                m.name.of(s.locale.languageCode),
                style: context.text.titleSmall,
              ),
              if (gaps.isNotEmpty)
                Text(
                  // Up to two, and the rest are on the card of the shield or
                  // the stage itself.
                  [
                    for (final g in gaps.take(2)) s.sentence(g),
                    if (gaps.length > 2) '…',
                  ].join(' '),
                  style: _quiet(context),
                )
              else if (m.description case final how?)
                Text(how.of(s.locale.languageCode), style: _quiet(context)),
              const SizedBox(height: AppSpacing.xxs),
              JourneyBar(
                share: m.share,
                height: 5,
                color: context.colors.primary,
              ),
            ],
          ),
        ),
      ],
    );
  }
}

class _CampaignBanner extends ConsumerWidget {
  const _CampaignBanner(this.campaign);

  final RewardCampaign campaign;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final c = campaign;
    final color = context.palette.review;
    final times = NumberFormat('0.##', 'en').format(c.multiplier);
    return AppCard(
      color: color.withValues(alpha: 0.08),
      borderColor: color.withValues(alpha: 0.4),
      child: Row(
        children: [
          Icon(Icons.celebration_rounded, color: color, size: 32),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  c.name.of(s.locale.languageCode),
                  style: context.text.titleSmall,
                ),
                Text(
                  s.campaignLine(
                    times,
                    DateFormat.MMMd(s.locale.languageCode).format(c.endsOn),
                  ),
                  style: context.text.bodySmall,
                ),
                for (final r in c.reasons)
                  Text('• ${s.xpReason(r)}', style: _quiet(context)),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

// ── The shield ──────────────────────────────────────────────────────────────

class _ShieldCard extends ConsumerWidget {
  const _ShieldCard(this.ladder, this.week);

  final RankLadder ladder;
  final JourneyWeek week;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final language = s.locale.languageCode;
    final current = ladder.current;
    final next = ladder.next;
    final shown = current ?? next;
    if (shown == null) return const SizedBox.shrink();

    return AppCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              ShieldArt.of(shown, size: 92, locked: current == null),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(s.shield, style: _quiet(context)),
                    Text(
                      current?.name.of(language) ?? s.noShieldYet,
                      style: context.text.titleMedium,
                    ),
                    if (next != null) ...[
                      const SizedBox(height: AppSpacing.xs),
                      JourneyBar(
                        share: ladder.progress ?? 0,
                        color: Color(next.color),
                      ),
                      const SizedBox(height: AppSpacing.xxs),
                      Text(
                        '${s.nextRank(next.name.of(language))} · '
                        '${s.percent(ladder.progress ?? 0)}',
                        style: _quiet(context),
                      ),
                    ] else
                      Text(s.topShield, style: _quiet(context)),
                  ],
                ),
              ),
            ],
          ),
          if (next != null) ...[
            const SizedBox(height: AppSpacing.sm),
            Text(
              s.rankNeeds(next.name.of(language)),
              style: context.text.titleSmall,
            ),
            _Requirements(next.requirements, week: week),
          ],
          Center(
            child: TextButton(
              onPressed: () => _showRanks(
                context,
                s,
                s.allShields,
                ladder,
                (rank, size) =>
                    ShieldArt.of(rank, size: size, locked: !rank.reached),
              ),
              child: Text(s.allShields),
            ),
          ),
        ],
      ),
    );
  }
}

class _Requirements extends ConsumerWidget {
  const _Requirements(this.items, {this.week});

  final List<RankRequirement> items;
  final JourneyWeek? week;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    return Column(
      children: [
        for (final r in items)
          MergeSemantics(
            child: Padding(
              padding: const EdgeInsets.only(top: AppSpacing.xs),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Icon(
                    r.met
                        ? Icons.check_circle_rounded
                        : Icons.radio_button_unchecked_rounded,
                    size: 20,
                    semanticLabel: r.met ? s.requirementMet : null,
                    color: r.met
                        ? context.palette.success
                        : context.colors.onSurface.withValues(alpha: 0.35),
                  ),
                  const SizedBox(width: AppSpacing.xs),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          s.rewardMetric(r.metric),
                          style: context.text.bodyMedium,
                        ),
                        // The one name here that needs saying what it is.
                        if (!r.met &&
                            r.metric == RewardMetric.consistentWeeks &&
                            week != null)
                          Text(
                            s.sentence(
                              s.milestoneGap(
                                MilestoneGap(
                                  metric: r.metric,
                                  value: r.value,
                                  target: r.target,
                                  remaining: r.target - r.value,
                                ),
                                week!,
                              )!,
                            ),
                            style: _quiet(context),
                          ),
                      ],
                    ),
                  ),
                  const SizedBox(width: AppSpacing.xs),
                  _Figure(
                    s.countOf(r.value, r.target),
                    color: r.met ? context.palette.success : null,
                  ),
                ],
              ),
            ),
          ),
      ],
    );
  }
}

/// Every rank of a ladder, the ones ahead included: what they look like, and
/// what each one takes.
void _showRanks(
  BuildContext context,
  AppStrings s,
  String title,
  RankLadder ladder,
  Widget Function(RewardRank rank, double size) art,
) {
  final language = s.locale.languageCode;
  showModalBottomSheet<void>(
    context: context,
    isScrollControlled: true,
    showDragHandle: true,
    builder: (sheet) => SafeArea(
      child: ConstrainedBox(
        constraints: BoxConstraints(
          maxHeight: MediaQuery.sizeOf(sheet).height * 0.85,
        ),
        child: ListView(
          shrinkWrap: true,
          padding: const EdgeInsets.fromLTRB(
            AppSpacing.md,
            0,
            AppSpacing.md,
            AppSpacing.lg,
          ),
          children: [
            Text(title, style: sheet.text.titleLarge),
            const SizedBox(height: AppSpacing.sm),
            for (final rank in ladder.ranks) ...[
              AppCard(
                borderColor: rank.key == ladder.current?.key
                    ? Color(rank.color)
                    : null,
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    art(rank, 84),
                    const SizedBox(width: AppSpacing.sm),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            rank.name.of(language),
                            style: sheet.text.titleMedium,
                          ),
                          if (rank.requirements.isEmpty)
                            Text(s.startsHere, style: _quiet(sheet))
                          else if (rank.reached)
                            Text(
                              rank.reachedAt == null
                                  ? s.requirementMet
                                  : s.unlockedOn(_day(s, rank.reachedAt!)),
                              style: sheet.text.bodySmall?.copyWith(
                                color: sheet.palette.success,
                                fontWeight: FontWeight.w600,
                              ),
                            )
                          else
                            _Requirements(rank.requirements),
                          if (rank.xp case final xp? when !rank.reached) ...[
                            const SizedBox(height: AppSpacing.xs),
                            _XpTag(xp),
                          ],
                        ],
                      ),
                    ),
                  ],
                ),
              ),
              const SizedBox(height: AppSpacing.xs),
            ],
          ],
        ),
      ),
    ),
  );
}

// ── The numbers ─────────────────────────────────────────────────────────────

class _Totals extends ConsumerWidget {
  const _Totals(this.journey);

  final Journey journey;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final t = journey.totals;
    final p = context.palette;
    final figures = [
      (Icons.library_books_rounded, s.wordsAdded, '${t.wordsAdded}', context.colors.primary),
      (Icons.bolt_rounded, s.wordsActive, '${t.activeWords}', p.success),
      (Icons.task_alt_rounded, s.skillsCompletedLabel, '${t.skillsCompleted}', p.skillListening),
      if (journey.achievements case final a?)
        (Icons.emoji_events_rounded, s.achievementsUnlocked, s.countOf(a.unlocked, a.total), p.warning)
      else
        (Icons.local_fire_department_rounded, s.learningDays, '${t.learningDays}', p.warning),
    ];
    return LayoutBuilder(
      builder: (context, box) {
        // One under the other where large text leaves no room for two.
        final columns = MediaQuery.textScalerOf(context).scale(1) > 1.4 ? 1 : 2;
        final width =
            (box.maxWidth - AppSpacing.xs * (columns - 1)) / columns;
        return Wrap(
          spacing: AppSpacing.xs,
          runSpacing: AppSpacing.xs,
          children: [
            for (final (icon, label, value, color) in figures)
              SizedBox(
                width: width,
                child: MergeSemantics(
                  child: AppCard(
                    padding: const EdgeInsets.all(AppSpacing.sm),
                    child: Row(
                      children: [
                        Icon(icon, color: color, size: 28),
                        const SizedBox(width: AppSpacing.xs),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                value,
                                style: context.text.titleLarge?.copyWith(
                                  fontWeight: FontWeight.w800,
                                ),
                              ),
                              Text(label, style: _quiet(context)),
                            ],
                          ),
                        ),
                      ],
                    ),
                  ),
                ),
              ),
          ],
        );
      },
    );
  }
}

// ── Achievements ────────────────────────────────────────────────────────────

class _Category extends ConsumerWidget {
  const _Category(this.category, this.items);

  final AchievementCategory category;
  final List<Achievement> items;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final done = items.where((a) => a.unlocked).length;
    return AppCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(
                  s.achievementCategory(category),
                  style: context.text.titleSmall,
                ),
              ),
              Text(s.countOf(done, items.length), style: _quiet(context)),
            ],
          ),
          const SizedBox(height: AppSpacing.sm),
          LayoutBuilder(
            builder: (context, box) {
              final large = MediaQuery.textScalerOf(context).scale(1) > 1.4;
              final columns = large ? 2 : 3;
              final width =
                  (box.maxWidth - AppSpacing.xs * (columns - 1)) / columns;
              return Wrap(
                spacing: AppSpacing.xs,
                runSpacing: AppSpacing.md,
                children: [
                  for (final a in items)
                    SizedBox(width: width, child: _Tile(a)),
                ],
              );
            },
          ),
        ],
      ),
    );
  }
}

class _Tile extends ConsumerWidget {
  const _Tile(this.achievement);

  final Achievement achievement;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final a = achievement;
    return Semantics(
      button: true,
      child: InkWell(
        borderRadius: AppRadii.fieldBorder,
        onTap: () => _show(context, s),
        child: Column(
          children: [
            const SizedBox(height: AppSpacing.xxs),
            AchievementMedal.of(a),
            const SizedBox(height: AppSpacing.xs),
            Text(
              a.title.of(s.locale.languageCode),
              textAlign: TextAlign.center,
              style: context.text.labelMedium?.copyWith(
                fontWeight: FontWeight.w700,
                color: a.unlocked
                    ? null
                    : context.colors.onSurface.withValues(alpha: 0.7),
              ),
            ),
            if (a.unlocked)
              Icon(
                Icons.check_rounded,
                size: 16,
                color: context.palette.success,
                semanticLabel: s.requirementMet,
              )
            else
              Text(s.countOf(a.value, a.target), style: _quiet(context)),
          ],
        ),
      ),
    );
  }

  void _show(BuildContext context, AppStrings s) {
    final a = achievement;
    final language = s.locale.languageCode;
    showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (sheet) => SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.fromLTRB(
            AppSpacing.lg,
            0,
            AppSpacing.lg,
            AppSpacing.lg,
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Center(child: AchievementMedal.of(a, size: 104)),
              const SizedBox(height: AppSpacing.md),
              Text(
                a.title.of(language),
                textAlign: TextAlign.center,
                style: sheet.text.titleLarge,
              ),
              const SizedBox(height: AppSpacing.xs),
              Text(
                a.description.of(language),
                textAlign: TextAlign.center,
                style: sheet.text.bodyMedium,
              ),
              const SizedBox(height: AppSpacing.md),
              if (a.unlockedAt case final at?)
                Text(
                  s.unlockedOn(_day(s, at)),
                  textAlign: TextAlign.center,
                  style: sheet.text.titleSmall?.copyWith(
                    color: sheet.palette.success,
                  ),
                )
              else ...[
                JourneyBar(
                  share: a.target == 0 ? 0 : a.value / a.target,
                  color: AchievementVisuals.color(sheet, a.category, a.metric),
                ),
                const SizedBox(height: AppSpacing.xs),
                Text(
                  s.countOf(a.value, a.target),
                  textAlign: TextAlign.center,
                  style: _quiet(sheet),
                ),
                if (a.endsOn case final end?)
                  Text(
                    s.availableUntil(_day(s, end)),
                    textAlign: TextAlign.center,
                    style: _quiet(sheet),
                  ),
              ],
              if (a.xp case final xp?) ...[
                const SizedBox(height: AppSpacing.sm),
                Center(child: _XpTag(xp)),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

// ── XP ──────────────────────────────────────────────────────────────────────

class _XpSection extends ConsumerWidget {
  const _XpSection(this.xp);

  final JourneyXp xp;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final language = s.locale.languageCode;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        SectionHeader(title: s.xpHow, subtitle: s.xpHowNote),
        AppCard(
          child: Column(
            children: [
              for (final rule in xp.rules)
                _line(context, s.xpReason(rule.reason), s.xpGain(rule.points)),
            ],
          ),
        ),
        const SizedBox(height: AppSpacing.lg),
        SectionHeader(title: s.xpRecent),
        AppCard(
          child: xp.recent.isEmpty
              ? Text(s.xpNone, style: _quiet(context))
              : Column(
                  children: [
                    for (final line in xp.recent)
                      _line(
                        context,
                        s.xpReason(
                          line.reason,
                          count: line.count,
                          name: line.name?.of(language),
                        ),
                        s.xpGain(line.points),
                        under: DateFormat.MMMd(language).format(line.day),
                        boosted: line.boosted,
                      ),
                  ],
                ),
        ),
      ],
    );
  }

  Widget _line(
    BuildContext context,
    String label,
    String points, {
    String? under,
    bool boosted = false,
  }) => MergeSemantics(
    child: Padding(
      padding: const EdgeInsets.symmetric(vertical: AppSpacing.xs - 2),
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(label, style: context.text.bodyMedium),
                if (under != null) Text(under, style: _quiet(context)),
              ],
            ),
          ),
          const SizedBox(width: AppSpacing.sm),
          if (boosted)
            Padding(
              padding: const EdgeInsetsDirectional.only(end: AppSpacing.xxs),
              child: Icon(
                Icons.celebration_rounded,
                size: 16,
                color: context.palette.review,
              ),
            ),
          _Figure(points, color: context.palette.warning),
        ],
      ),
    ),
  );
}
