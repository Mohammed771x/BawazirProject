import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../app/router.dart';
import '../../core/analytics/analytics_tracker.dart';
import '../../core/api/api_providers.dart';
import '../../core/api/wordos_api.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/models/models.dart';
import '../../core/theme/app_tokens.dart';
import '../../core/theme/skill_visuals.dart';
import '../../core/widgets/app_widgets.dart';
import '../auth/session_controller.dart';
import '../film/weekly_film_screen.dart';
import 'daily_mission_card.dart';

/// The learner's whole day on one screen (ADR-145).
///
/// Draws the mission the server organised and starts what is tapped, in the
/// screens that already run it. It counts nothing, decides nothing and marks
/// nothing as done: when a lesson ends the server sees it, and this is asked
/// for again (rule R1).
class DailyMissionScreen extends ConsumerStatefulWidget {
  const DailyMissionScreen({super.key});

  @override
  ConsumerState<DailyMissionScreen> createState() => _DailyMissionScreenState();
}

class _DailyMissionScreenState extends ConsumerState<DailyMissionScreen> {
  Timer? _filmCheck;

  @override
  void initState() {
    super.initState();
    // Once for the visit, and never from a build (ADR-143).
    ref
        .read(analyticsTrackerProvider)
        .track(ClientEvents.dailyMissionViewed, screen: 'mission');
  }

  @override
  void dispose() {
    _filmCheck?.cancel();
    super.dispose();
  }

  /// Asks again while the film is being made, and stops when it is.
  void _watchForFilm(DailyMission mission) {
    _filmCheck?.cancel();
    if (mission.film?.state != FilmState.generating) return;
    _filmCheck = Timer(const Duration(seconds: 5), () {
      if (mounted) ref.invalidate(dailyMissionProvider);
    });
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final mission = ref.watch(dailyMissionProvider);
    ref.listen(dailyMissionProvider, (_, next) {
      if (next.valueOrNull case final m? when !next.isLoading) _watchForFilm(m);
    });

    return Scaffold(
      appBar: AppBar(title: Text(s.dailyMission)),
      body: SafeArea(
        child: RefreshIndicator(
          onRefresh: () async => ref.refresh(dailyMissionProvider.future),
          child: mission.when(
            // What is on screen stays while the next answer comes: returning
            // from a lesson must not flash an empty page.
            skipLoadingOnReload: true,
            skipLoadingOnRefresh: true,
            loading: () => BusyView(message: s.loading),
            error: (e, _) => ErrorView.from(
              e,
              s,
              onRetry: () => ref.invalidate(dailyMissionProvider),
            ),
            data: (m) {
              if (_filmCheck == null) _watchForFilm(m);
              return _MissionBody(mission: m);
            },
          ),
        ),
      ),
    );
  }
}

class _MissionBody extends ConsumerWidget {
  const _MissionBody({required this.mission});

  final DailyMission mission;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final name = ref.watch(sessionProvider).user?.displayName ?? '';
    final notice = s.missionNotice(mission.notice);

    return ListView(
      padding: const EdgeInsets.fromLTRB(
        AppSpacing.md,
        AppSpacing.md,
        AppSpacing.md,
        AppSpacing.xxl,
      ),
      children: [
        Text(s.missionHello(name), style: context.text.headlineSmall),
        const SizedBox(height: 2),
        Text(
          mission.completed ? s.missionDone : s.missionLetsGo,
          style: context.text.bodyMedium?.copyWith(
            color: mission.completed
                ? context.palette.success
                : context.colors.onSurface.withValues(alpha: 0.65),
            fontWeight: mission.completed ? FontWeight.w600 : null,
          ),
        ),
        const SizedBox(height: AppSpacing.md),
        if (mission.progress.total > 0) ...[
          _ProgressCard(progress: mission.progress),
          const SizedBox(height: AppSpacing.lg),
        ],
        if (notice != null && !mission.completed) ...[
          _Notice(text: notice),
          const SizedBox(height: AppSpacing.lg),
        ],
        ...switch (mission.kind) {
          MissionKind.coreSkillDuties => _duties(context, s, name),
          MissionKind.reinforcement => _reinforcement(context, s),
          MissionKind.weeklyFilm => [_FilmDay(film: mission.film!)],
          MissionKind.freePractice => const <Widget>[],
        },
        // The free lessons, when the day has nothing else in it or is over.
        // Never beside unfinished work: two ways to read on one screen, only
        // one of which counts, is the confusion this screen exists to remove.
        if (mission.kind == MissionKind.freePractice || mission.completed) ...[
          if (mission.kind != MissionKind.freePractice)
            const SizedBox(height: AppSpacing.lg),
          SectionHeader(title: s.missionFreeTitle, subtitle: s.missionFreeBody),
          for (final skill in const [SkillType.reading, SkillType.listening])
            Padding(
              padding: const EdgeInsets.only(bottom: AppSpacing.xs),
              child: _ActionCard(
                icon: SkillVisuals.icon(skill),
                color: SkillVisuals.color(context, skill),
                title: s.skillName(skill),
                onTap: () => context.push(Routes.freeSession(skill)),
              ),
            ),
        ],
      ],
    );
  }

  // ── Official duties ────────────────────────────────────────────────────────

  List<Widget> _duties(BuildContext context, AppStrings s, String name) {
    final next = mission.recommended;
    final suggested =
        mission.skills.where((c) => c.skill == next?.skill).firstOrNull;
    // The suggestion is that skill's card, so it is not drawn a second time.
    final others = [
      for (final card in mission.skills)
        if (card != suggested) card,
    ];

    return [
      if (next != null && suggested != null)
        _Suggestion(card: suggested, words: next.wordCount, name: name),
      if (others.isNotEmpty) ...[
        if (suggested != null) const SizedBox(height: AppSpacing.lg),
        SectionHeader(
          title: suggested != null ? s.missionOrChoose : s.missionTasks,
        ),
        for (final card in others)
          Padding(
            padding: const EdgeInsets.only(bottom: AppSpacing.sm),
            child: _SkillCard(card: card),
          ),
      ],
    ];
  }

  // ── Reinforcement ──────────────────────────────────────────────────────────

  List<Widget> _reinforcement(BuildContext context, AppStrings s) {
    final plan = mission.reinforcement!;
    return [
      if (!mission.completed) ...[
        Text(s.reinforcementIntro(plan.words.length),
            style: context.text.bodyLarge),
        const SizedBox(height: AppSpacing.lg),
      ],
      // The choice first, the words under it: ten words would push the three
      // options off a small phone, and the options are what the screen asks.
      SectionHeader(
          title: s.reinforcementChoose, subtitle: s.reinforcementNote),
      for (final m in plan.modes)
        Padding(
          padding: const EdgeInsets.only(bottom: AppSpacing.sm),
          child: _ModeCard(mode: m),
        ),
      const SizedBox(height: AppSpacing.sm),
      SectionHeader(title: s.reinforcementWords),
      AppCard(
        padding: const EdgeInsets.symmetric(
          horizontal: AppSpacing.md,
          vertical: AppSpacing.xs,
        ),
        child: Column(
          children: [
            for (final (i, w) in plan.words.indexed) ...[
              if (i > 0) const Divider(height: 1),
              _WordRow(word: w),
            ],
          ],
        ),
      ),
    ];
  }
}

// ── Pieces ───────────────────────────────────────────────────────────────────

class _ProgressCard extends ConsumerWidget {
  const _ProgressCard({required this.progress});

  final MissionProgress progress;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    Widget figure(String label, int value, Color color) => Expanded(
          child: Column(
            children: [
              Text('$value',
                  style: context.text.titleLarge?.copyWith(color: color)),
              Text(
                label,
                textAlign: TextAlign.center,
                style: context.text.labelSmall?.copyWith(
                  color: context.colors.onSurface.withValues(alpha: 0.6),
                ),
              ),
            ],
          ),
        );

    // Beside the figures rather than above them: what to do next is the point
    // of the screen, and a tall card pushed it off a phone.
    return AppCard(
      child: Row(
        children: [
          MissionRing(percentage: progress.percentage, size: 88),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              children: [
                Text(
                  s.missionActivities(progress.completed, progress.total),
                  textAlign: TextAlign.center,
                  style: context.text.titleSmall,
                ),
                const SizedBox(height: AppSpacing.sm),
                Row(
                  children: [
                    figure(s.missionTotal, progress.total,
                        context.colors.onSurface),
                    figure(s.missionCompleted, progress.completed,
                        context.palette.success),
                    figure(s.missionRemaining, progress.remaining,
                        context.colors.primary),
                  ],
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _Notice extends StatelessWidget {
  const _Notice({required this.text});

  final String text;

  @override
  Widget build(BuildContext context) => Container(
        padding: const EdgeInsets.all(AppSpacing.md),
        decoration: BoxDecoration(
          color: context.palette.subtleSurface,
          borderRadius: AppRadii.fieldBorder,
        ),
        child: Text(text, style: context.text.bodyMedium),
      );
}

/// What to do first, said plainly, with the button that does it.
class _Suggestion extends ConsumerWidget {
  const _Suggestion({
    required this.card,
    required this.words,
    required this.name,
  });

  final MissionSkill card;
  final int words;
  final String name;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final color = SkillVisuals.color(context, card.skill);
    return AppCard(
      color: color.withValues(alpha: 0.08),
      borderColor: color.withValues(alpha: 0.4),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              _Badge(icon: SkillVisuals.icon(card.skill), color: color),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: Text(
                  s.missionSuggestion(name, card.skill, words),
                  style: context.text.titleSmall?.copyWith(height: 1.5),
                ),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.sm),
          _Words(words: card.words),
          if (card.waitingAfterThis > 0) ...[
            const SizedBox(height: AppSpacing.xs),
            _Quiet(s.missionMoreWaiting(card.waitingAfterThis)),
          ],
          const SizedBox(height: AppSpacing.md),
          FilledButton.icon(
            onPressed: () => context.push(Routes.missionSession(card.skill)),
            icon: const Icon(Icons.play_arrow_rounded),
            label: Text(card.status == MissionStepStatus.inProgress
                ? s.missionContinue(card.skill)
                : s.missionStart(card.skill)),
          ),
        ],
      ),
    );
  }
}

class _SkillCard extends ConsumerWidget {
  const _SkillCard({required this.card});

  final MissionSkill card;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final done = card.status == MissionStepStatus.completed;
    final color =
        done ? context.palette.success : SkillVisuals.color(context, card.skill);

    return AppCard(
      borderColor: color.withValues(alpha: 0.35),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              _Badge(
                icon: done ? Icons.check_rounded : SkillVisuals.icon(card.skill),
                color: color,
              ),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(s.skillName(card.skill), style: context.text.titleSmall),
                    const SizedBox(height: 2),
                    Text(
                      done
                          ? s.missionSkillDone(card.completed)
                          : card.completed > 0
                              ? s.missionSkillPartly(card.completed, card.total)
                              : s.missionWordsAvailable(card.remaining),
                      style: context.text.bodySmall?.copyWith(
                        color: color,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ],
                ),
              ),
              if (!done)
                FilledButton.tonal(
                  // The app's buttons fill their row; this one sits in one.
                  style: FilledButton.styleFrom(
                    minimumSize: const Size(72, 44),
                  ),
                  onPressed: () => context.push(Routes.missionSession(card.skill)),
                  child: Text(card.status == MissionStepStatus.inProgress
                      ? s.continueLabel
                      : s.start),
                ),
            ],
          ),
          const SizedBox(height: AppSpacing.sm),
          _Words(words: card.words),
          if (card.waitingAfterThis > 0) ...[
            const SizedBox(height: AppSpacing.xs),
            _Quiet(s.missionMoreWaiting(card.waitingAfterThis)),
          ],
        ],
      ),
    );
  }
}

class _ModeCard extends ConsumerWidget {
  const _ModeCard({required this.mode});

  final MissionMode mode;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final (icon, color, route) = switch (mode.mode) {
      ReinforcementMode.multipleChoice => (
          Icons.psychology_rounded,
          context.palette.review,
          Routes.reinforcementReview,
        ),
      ReinforcementMode.reading => (
          SkillVisuals.icon(SkillType.reading),
          SkillVisuals.color(context, SkillType.reading),
          Routes.reinforcementSession(SkillType.reading),
        ),
      ReinforcementMode.listening => (
          SkillVisuals.icon(SkillType.listening),
          SkillVisuals.color(context, SkillType.listening),
          Routes.reinforcementSession(SkillType.listening),
        ),
    };
    final accuracy = mode.accuracy;

    return _ActionCard(
      icon: icon,
      color: color,
      title: s.reinforcementTitle(mode.mode),
      body: mode.available ? s.reinforcementBody(mode.mode) : s.reinforcementBusy,
      status: mode.status,
      detail: accuracy == null ? null : s.missionAccuracy(accuracy.round()),
      onTap: mode.available ? () => context.push(route) : null,
    );
  }
}

/// The rest day: the film, then the questions about it.
class _FilmDay extends ConsumerStatefulWidget {
  const _FilmDay({required this.film});

  final MissionFilm film;

  @override
  ConsumerState<_FilmDay> createState() => _FilmDayState();
}

class _FilmDayState extends ConsumerState<_FilmDay> {
  bool _asking = false;

  Future<void> _retry() async {
    setState(() => _asking = true);
    try {
      await ref.read(wordOsApiProvider).requestWeeklyFilm();
      ref.invalidate(dailyMissionProvider);
    } catch (e) {
      if (!mounted) return;
      final failure = ApiException.from(e);
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(
        content: Text(ref
            .read(stringsProvider)
            .apiError(failure.code, failure.message)),
      ));
    } finally {
      if (mounted) setState(() => _asking = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final film = widget.film;
    final color = context.palette.review;
    final accuracy = film.reviewAccuracy;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        SectionHeader(title: s.weeklyExperience, subtitle: s.weeklyFilmIntro),
        AppCard(
          padding: EdgeInsets.zero,
          borderColor: color.withValues(alpha: 0.4),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              const ClipRRect(
                borderRadius: BorderRadius.vertical(top: AppRadii.lg),
                child: AspectRatio(aspectRatio: 16 / 8, child: FilmPoster()),
              ),
              Padding(
                padding: const EdgeInsets.all(AppSpacing.md),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: switch (film.state) {
                    FilmState.generating => [
                        const LinearProgressIndicator(),
                        const SizedBox(height: AppSpacing.sm),
                        Text(s.weeklyFilmMaking,
                            style: context.text.bodyMedium),
                      ],
                    FilmState.failed => [
                        Text(s.weeklyFilmFailed,
                            style: context.text.bodyMedium),
                        if (film.canRetry) ...[
                          const SizedBox(height: AppSpacing.sm),
                          OutlinedButton.icon(
                            onPressed: _asking ? null : _retry,
                            icon: const Icon(Icons.refresh_rounded),
                            label: Text(s.weeklyFilmRetry),
                          ),
                        ],
                      ],
                    FilmState.ready => [
                        EnglishText(film.title,
                            style: context.text.titleLarge,
                            textAlign: TextAlign.center),
                        const SizedBox(height: AppSpacing.sm),
                        if (film.watched)
                          OutlinedButton.icon(
                            onPressed: () => context.push(Routes.weeklyFilm),
                            icon: const Icon(Icons.replay_rounded),
                            label: Text(s.weeklyFilmReplay),
                          )
                        else
                          FilledButton.icon(
                            onPressed: () => context.push(Routes.weeklyFilm),
                            icon: const Icon(Icons.play_arrow_rounded),
                            label: Text(s.weeklyFilmWatch),
                          ),
                      ],
                  },
                ),
              ),
            ],
          ),
        ),
        const SizedBox(height: AppSpacing.sm),
        _ActionCard(
          icon: Icons.quiz_rounded,
          color: color,
          title: s.weeklyFilmQuestions,
          body: film.review == MissionStepStatus.locked
              ? s.weeklyFilmQuestionsLocked
              : s.weeklyFilmQuestionsBody,
          status: film.review,
          detail: accuracy == null ? null : s.missionAccuracy(accuracy.round()),
          onTap: film.review == MissionStepStatus.locked
              ? null
              : () => context.push(Routes.filmReview),
        ),
        const SizedBox(height: AppSpacing.lg),
        SectionHeader(title: s.weeklyFilmWords),
        _Words(words: film.words, meanings: true),
      ],
    );
  }
}

/// One thing to do: what it is, how far it has got, and a tap that starts it.
class _ActionCard extends StatelessWidget {
  const _ActionCard({
    required this.icon,
    required this.color,
    required this.title,
    this.body,
    this.detail,
    this.status = MissionStepStatus.available,
    this.onTap,
  });

  final IconData icon;
  final Color color;
  final String title;
  final String? body;
  final String? detail;
  final MissionStepStatus status;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final done = status == MissionStepStatus.completed;
    final shown = onTap == null
        ? context.colors.onSurface.withValues(alpha: 0.45)
        : done
            ? context.palette.success
            : color;
    return AppCard(
      onTap: onTap,
      borderColor: shown.withValues(alpha: 0.35),
      child: Row(
        children: [
          _Badge(
            icon: status == MissionStepStatus.locked
                ? Icons.lock_rounded
                : done
                    ? Icons.check_rounded
                    : icon,
            color: shown,
          ),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(title, style: context.text.titleSmall),
                if (body != null) ...[
                  const SizedBox(height: 2),
                  Text(
                    body!,
                    style: context.text.bodySmall?.copyWith(
                      color: context.colors.onSurface.withValues(alpha: 0.65),
                    ),
                  ),
                ],
                if (detail != null) ...[
                  const SizedBox(height: 2),
                  Text(
                    detail!,
                    style: context.text.labelMedium?.copyWith(color: shown),
                  ),
                ],
              ],
            ),
          ),
          if (onTap != null)
            Icon(
              Icons.chevron_right_rounded,
              color: context.colors.onSurface.withValues(alpha: 0.65),
            ),
        ],
      ),
    );
  }
}

class _Badge extends StatelessWidget {
  const _Badge({required this.icon, required this.color});

  final IconData icon;
  final Color color;

  @override
  Widget build(BuildContext context) => Container(
        width: 44,
        height: 44,
        decoration: BoxDecoration(
          color: color.withValues(alpha: 0.14),
          borderRadius: const BorderRadius.all(AppRadii.md),
        ),
        child: Icon(icon, color: color),
      );
}

class _Quiet extends StatelessWidget {
  const _Quiet(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Text(
        text,
        style: context.text.labelSmall?.copyWith(
          color: context.colors.onSurface.withValues(alpha: 0.6),
        ),
      );
}

/// The words of an activity. Those finished are ticked.
class _Words extends StatelessWidget {
  const _Words({required this.words, this.meanings = false});

  final List<MissionWord> words;
  final bool meanings;

  @override
  Widget build(BuildContext context) => Wrap(
        spacing: AppSpacing.xs,
        runSpacing: AppSpacing.xs,
        children: [
          for (final w in words)
            StatusPill(
              label: meanings ? '${w.text} · ${w.meaning}' : w.text,
              color: w.completed
                  ? context.palette.success
                  : context.colors.onSurface.withValues(alpha: 0.7),
              icon: w.completed ? Icons.check_rounded : null,
              filled: w.completed,
            ),
        ],
      );
}

/// A chosen word, what it means, and why it was chosen.
class _WordRow extends ConsumerWidget {
  const _WordRow({required this.word});

  final MissionWord word;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final missed = word.incorrectAttempts ?? 0;
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: AppSpacing.sm),
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(word.text, style: context.text.titleSmall),
                Text(
                  word.meaning,
                  style: context.text.bodySmall?.copyWith(
                    color: context.colors.onSurface.withValues(alpha: 0.65),
                  ),
                ),
              ],
            ),
          ),
          if (word.completed)
            Icon(Icons.check_circle_rounded, color: context.palette.success)
          else if (missed > 0)
            _Quiet(s.missedTimes(missed)),
        ],
      ),
    );
  }
}
