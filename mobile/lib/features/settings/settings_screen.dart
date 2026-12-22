import 'package:flutter/material.dart';
import 'package:flutter/rendering.dart' show ScrollCacheExtent;
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../app/router.dart';

import '../../core/api/api_providers.dart';
import '../../core/api/wordos_api.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/models/models.dart';
import '../../core/notifications/notification_controller.dart';
import '../../core/storage/preferences_providers.dart';
import '../../core/support/support_contact.dart';
import '../../core/theme/app_tokens.dart';
import '../../core/theme/skill_visuals.dart';
import '../../core/tour/tour.dart';
import '../../core/tour/tour_trigger.dart';
import '../../core/widgets/app_widgets.dart';
import '../auth/session_controller.dart';
import '../onboarding/interests_editor.dart';
import '../onboarding/interests_screen.dart';
import '../tour/app_tours.dart';

final configProvider = FutureProvider<PublicConfig>(
  (ref) => ref.watch(wordOsApiProvider).config(),
);

class SettingsScreen extends ConsumerWidget {
  const SettingsScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final user = ref.watch(sessionProvider).user;
    final config =
        ref.watch(configProvider).valueOrNull ?? PublicConfig.fallback;

    if (user == null) return const SizedBox.shrink();

    return Scaffold(
      appBar: AppBar(
        title: Text(s.settings),
        actions: [
          // Sign out lives here as well as at the foot of the list. At the
          // foot alone it sat behind levels, daily targets, interests and
          // appearance — present, but not findable, which for a learner who
          // wants to switch accounts is the same as missing.
          IconButton(
            onPressed: () => _confirmSignOut(context, ref, s),
            icon: const Icon(Icons.logout_rounded),
            tooltip: s.signOut,
          ),
        ],
      ),
      // Where a level is lowered when it is too hard — which placement told
      // the learner they could do — so it is pointed at (ADR-128).
      body: TourTrigger(
        tours: AppTours.settings,
        child: ListView(
        // Builds the whole page, so the tour can reach the sections below
        // the fold.
        scrollCacheExtent: const ScrollCacheExtent.pixels(4000),
        padding: const EdgeInsets.fromLTRB(
          AppSpacing.md,
          AppSpacing.md,
          AppSpacing.md,
          AppSpacing.xxl,
        ),
        children: [
          _ProfileCard(user: user),
          const SizedBox(height: AppSpacing.lg),
          TourAnchor(
            id: AppTours.settingsLevels,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                SectionHeader(
                  title: s.skillLevels,
                  subtitle: s.levelExplainer,
                ),
                // Keyed by skill (ADR-114): these cards hold state — the
                // slider's value, the level being changed — and Flutter
                // matches state to widgets by position unless told
                // otherwise. When the order moved, one skill's slider value
                // appeared on another skill's card.
                for (final (i, level) in user.skillLevels.indexed) ...[
                  if (i > 0) const SizedBox(height: AppSpacing.xs),
                  _SkillLevelCard(
                    key: ValueKey('level-${level.skill.name}'),
                    level: level,
                  ),
                ],
              ],
            ),
          ),
          const SizedBox(height: AppSpacing.xs),
          const SizedBox(height: AppSpacing.lg),
          TourAnchor(
            id: AppTours.settingsTargets,
            child: SectionHeader(
              title: s.dailyTargets,
              subtitle: s.dailyTargetsExplainer,
            ),
          ),
          for (final level in user.skillLevels) ...[
            _DailyTargetCard(
              key: ValueKey('target-${level.skill.name}'),
              level: level,
              config: config,
            ),
            const SizedBox(height: AppSpacing.xs),
          ],
          const SizedBox(height: AppSpacing.lg),
          SectionHeader(
            title: s.spellingHintsTitle,
            subtitle: s.spellingHintsExplainer,
          ),
          _SpellingHintsCard(hints: user.spellingHints),
          const SizedBox(height: AppSpacing.lg),
          SectionHeader(title: s.interests),
          _InterestsCard(user: user),
          const SizedBox(height: AppSpacing.lg),
          TourAnchor(
            id: AppTours.settingsLook,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                SectionHeader(title: s.appearance),
                const _AppearanceCard(),
              ],
            ),
          ),
          const SizedBox(height: AppSpacing.lg),
          // The only thing the app does when it is not open (ADR-076), so the
          // switch for it belongs where a learner looks to stop it.
          SectionHeader(title: s.notificationsSection),
          const _NotificationsCard(),
          const SizedBox(height: AppSpacing.lg),
          // How a learner reaches a person (ADR-053). Before this there was no
          // way at all — no address, no support screen — so someone who hit a
          // problem could only stop using the app, and nobody would learn why.
          SectionHeader(title: s.feedbackSection),
          const _FeedbackCard(),
          const SizedBox(height: AppSpacing.xs),
          // Straight to a person on WhatsApp (ADR-055). Beside the message box
          // rather than instead of it: one is for something that can wait and
          // be read later, the other for a learner who is stuck right now.
          const _SupportCard(),
          const SizedBox(height: AppSpacing.lg),
          SectionHeader(title: s.helpSection),
          const TourAnchor(
            id: AppTours.settingsReplay,
            child: _ReplayTourCard(),
          ),
          const SizedBox(height: AppSpacing.lg),
          // Owner-only doorway. A normal account never renders this, and the
          // route guard plus the API's role check both refuse it anyway
          // (demo review §13).
          if (user.role == UserRole.owner) ...[
            _OwnerEntryCard(),
            const SizedBox(height: AppSpacing.lg),
          ],
          OutlinedButton.icon(
            onPressed: () => _confirmSignOut(context, ref, s),
            icon: const Icon(Icons.logout_rounded),
            label: Text(s.signOut),
          ),
          // Last, and apart from everything else on the screen: the one action
          // here that cannot be taken back (ADR-140). Staff accounts are
          // removed by the Owner, not from a phone, so they are not offered it.
          if (user.role == UserRole.user) ...[
            const SizedBox(height: AppSpacing.xl),
            SectionHeader(title: s.accountSection),
            const _DeleteAccountCard(),
          ],
        ],
      ),
      ),
    );
  }
}

/// Shows every guided tour again, starting from the hub (ADR-128).
///
/// The hub first: it is where the tour begins, and starting it here would
/// explain Settings to someone who asked to see the whole app. Each other
/// screen offers its own tour again the next time it is opened.
class _ReplayTourCard extends ConsumerWidget {
  const _ReplayTourCard();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    return AppCard(
      onTap: () {
        final prefs = ref.read(appPreferencesProvider);
        final epoch = ref.read(tourEpochProvider.notifier);
        context.go(Routes.hub);
        // After the switch, so this tab is already behind the hub and does
        // not take the first turn.
        WidgetsBinding.instance.addPostFrameCallback((_) async {
          await prefs.resetTours();
          epoch.state++;
        });
      },
      child: Row(
        children: [
          Icon(Icons.help_outline_rounded, color: context.colors.primary),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(s.replayTour, style: context.text.titleSmall),
                const SizedBox(height: 2),
                Text(
                  s.replayTourHint,
                  style: context.text.bodySmall?.copyWith(
                    color: context.colors.onSurface.withValues(alpha: 0.6),
                  ),
                ),
              ],
            ),
          ),
          Icon(
            Icons.chevron_right_rounded,
            color: context.colors.onSurface.withValues(alpha: 0.65),
          ),
        ],
      ),
    );
  }
}

/// Confirms before ending the session.
///
/// Signing out is one tap from a toolbar now, so it needs the question — an
/// accidental tap otherwise costs the learner their place and a re-login.
Future<void> _confirmSignOut(
  BuildContext context,
  WidgetRef ref,
  AppStrings s,
) async {
  final confirmed = await showDialog<bool>(
    context: context,
    builder: (dialogContext) => AlertDialog(
      title: Text(s.signOut),
      content: Text(s.signOutConfirm),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(dialogContext).pop(false),
          child: Text(s.cancel),
        ),
        FilledButton(
          onPressed: () => Navigator.of(dialogContext).pop(true),
          child: Text(s.signOut),
        ),
      ],
    ),
  );

  if (confirmed == true) {
    await ref.read(sessionProvider.notifier).signOut();
  }
}

class _ProfileCard extends ConsumerWidget {
  const _ProfileCard({required this.user});

  final UserProfile user;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final initials = user.displayName.trim().isEmpty
        ? '?'
        : user.displayName.trim()[0].toUpperCase();
    return AppCard(
      child: Row(
        children: [
          CircleAvatar(
            radius: 26,
            backgroundColor: context.colors.primary.withValues(alpha: 0.14),
            child: Text(
              initials,
              style: context.text.titleLarge
                  ?.copyWith(color: context.colors.primary),
            ),
          ),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(user.displayName, style: context.text.titleMedium),
                Text(
                  user.email,
                  style: context.text.bodySmall?.copyWith(
                    color: context.colors.onSurface.withValues(alpha: 0.6),
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _SkillLevelCard extends ConsumerStatefulWidget {
  const _SkillLevelCard({super.key, required this.level});

  final SkillLevel level;

  @override
  ConsumerState<_SkillLevelCard> createState() => _SkillLevelCardState();
}

class _SkillLevelCardState extends ConsumerState<_SkillLevelCard> {
  bool _saving = false;

  Future<void> _update(CefrLevel level) async {
    setState(() => _saving = true);
    try {
      await ref.read(wordOsApiProvider).updateSkillLevel(
            skill: widget.level.skill,
            level: level,
          );
      await ref.read(sessionProvider.notifier).refresh();
    } catch (rawError) {
      final e = ApiException.from(rawError);
      if (mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(ref.read(stringsProvider).apiError(e.code, e.message))));
      }
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final color = SkillVisuals.color(context, widget.level.skill);

    return AppCard(
      child: Row(
        children: [
          Icon(SkillVisuals.icon(widget.level.skill), color: color, size: 22),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(s.skillName(widget.level.skill),
                    style: context.text.titleSmall),
                const SizedBox(height: 2),
                Text(
                  widget.level.carriesCefrLevel
                      ? '${s.systemLevel}: '
                          '${widget.level.systemAssessedLevel?.label ?? '—'}'
                      : s.spellingNotLevelled,
                  style: context.text.labelSmall?.copyWith(
                    color: context.colors.onSurface.withValues(alpha: 0.55),
                  ),
                ),
              ],
            ),
          ),
          if (_saving)
            const SizedBox(
              width: 18,
              height: 18,
              child: CircularProgressIndicator(strokeWidth: 2.2),
            )
          // Spelling is measured but not levelled, so there is nothing to
          // choose here (ADR-008).
          else if (widget.level.carriesCefrLevel)
            DropdownButton<CefrLevel>(
              value: widget.level.userSelectedLevel,
              underline: const SizedBox.shrink(),
              borderRadius: AppRadii.fieldBorder,
              items: [
                for (final level in CefrLevel.values)
                  DropdownMenuItem(value: level, child: Text(level.label)),
              ],
              onChanged: (value) => value == null ? null : _update(value),
            ),
        ],
      ),
    );
  }
}

class _DailyTargetCard extends ConsumerStatefulWidget {
  const _DailyTargetCard({super.key, required this.level, required this.config});

  final SkillLevel level;
  final PublicConfig config;

  @override
  ConsumerState<_DailyTargetCard> createState() => _DailyTargetCardState();
}

class _DailyTargetCardState extends ConsumerState<_DailyTargetCard> {
  late double _value = widget.level.dailyTargetWords.toDouble();

  Future<void> _commit() async {
    try {
      await ref.read(wordOsApiProvider).updateDailyTarget(
            skill: widget.level.skill,
            target: _value.round(),
          );
      await ref.read(sessionProvider.notifier).refresh();
    } catch (rawError) {
      final e = ApiException.from(rawError);
      if (mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(ref.read(stringsProvider).apiError(e.code, e.message))));
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final color = SkillVisuals.color(context, widget.level.skill);
    final min = widget.config.minDailyTarget;
    final max = widget.config.maxDailyTarget;

    return AppCard(
      child: Column(
        children: [
          Row(
            children: [
              Icon(SkillVisuals.icon(widget.level.skill), color: color, size: 20),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: Text(s.skillName(widget.level.skill),
                    style: context.text.titleSmall),
              ),
              LevelBadge(label: '${_value.round()}', color: color),
            ],
          ),
          Slider(
            value: _value.clamp(min.toDouble(), max.toDouble()),
            min: min.toDouble(),
            max: max.toDouble(),
            divisions: max - min,
            label: '${_value.round()}',
            onChanged: (v) => setState(() => _value = v),
            onChangeEnd: (_) => _commit(),
          ),
        ],
      ),
    );
  }
}

/// Interests stay editable for the whole life of the account: tapping a chip
/// toggles it and "Other" adds one that is not in the catalogue at all
/// (demo review §12).
/// Where every Spelling word's hints start (ADR-115).
///
/// Automatic first, because it is right for most learners and says what it
/// means for them; then the four rungs a word can open on, hardest first — the
/// order the hints themselves come in. The letter count is not offered: it is
/// the last hint, and a word that opened on it would have nothing left to give.
class _SpellingHintsCard extends ConsumerStatefulWidget {
  const _SpellingHintsCard({required this.hints});

  final SpellingHints hints;

  @override
  ConsumerState<_SpellingHintsCard> createState() => _SpellingHintsCardState();
}

class _SpellingHintsCardState extends ConsumerState<_SpellingHintsCard> {
  static const _rungs = [
    SpellingClueKind.definitionEn,
    SpellingClueKind.simplifiedDefinition,
    SpellingClueKind.synonym,
    SpellingClueKind.arabicMeaning,
  ];

  /// The choice being saved, shown at once rather than after the round trip.
  /// `_saving` distinguishes "saving automatic" (null) from "nothing pending".
  SpellingClueKind? _pending;
  bool _saving = false;

  Future<void> _choose(SpellingClueKind? start) async {
    if (_saving || start == widget.hints.start) return;
    final s = ref.read(stringsProvider);
    setState(() {
      _pending = start;
      _saving = true;
    });
    try {
      await ref.read(wordOsApiProvider).updateSpellingHintStart(start);
      await ref.read(sessionProvider.notifier).refresh();
      if (mounted) {
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text(s.spellingHintsSaved)));
      }
    } catch (rawError) {
      final e = ApiException.from(rawError);
      if (mounted) {
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text(s.apiError(e.code, e.message))));
      }
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final selected = _saving ? _pending : widget.hints.start;

    Widget option(SpellingClueKind? start, String label) {
      final on = selected == start;
      return ListTile(
        key: ValueKey('hint-start-${start?.wire ?? 'AUTO'}'),
        contentPadding: EdgeInsets.zero,
        dense: true,
        enabled: !_saving,
        leading: Icon(
          on ? Icons.radio_button_checked : Icons.radio_button_unchecked,
          color: on ? context.colors.primary : null,
        ),
        title: Text(label, style: context.text.bodyMedium),
        onTap: () => _choose(start),
      );
    }

    return AppCard(
      // The tiles paint their ink on the nearest Material; the card's own
      // colour would otherwise hide every tap.
      child: Material(
        type: MaterialType.transparency,
        child: Column(
          children: [
            option(null, s.spellingHintAutomatic(widget.hints.automaticStart)),
            for (final rung in _rungs)
              option(rung, s.spellingHintStartName(rung)),
          ],
        ),
      ),
    );
  }
}

class _InterestsCard extends ConsumerStatefulWidget {
  const _InterestsCard({required this.user});

  final UserProfile user;

  @override
  ConsumerState<_InterestsCard> createState() => _InterestsCardState();
}

class _InterestsCardState extends ConsumerState<_InterestsCard> {
  bool _saving = false;

  Future<void> _save(Set<String> next) async {
    if (next.isEmpty) {
      // The learning content generator needs at least one topic to work with.
      final s = ref.read(stringsProvider);
      ScaffoldMessenger.of(context)
          .showSnackBar(SnackBar(content: Text(s.interestsKeepAtLeastOne)));
      return;
    }

    setState(() => _saving = true);
    try {
      final profile =
          await ref.read(wordOsApiProvider).saveInterests(next.toList());
      ref.read(sessionProvider.notifier).updateUser(profile);
    } catch (rawError) {
      final e = ApiException.from(rawError);
      if (mounted) {
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(ref.read(stringsProvider).apiError(e.code, e.message))));
      }
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final options = ref.watch(interestOptionsProvider).valueOrNull ?? const [];

    return AppCard(
      child: Opacity(
        opacity: _saving ? 0.6 : 1,
        child: InterestsEditor(
          options: options,
          selected: widget.user.interests.toSet(),
          enabled: !_saving,
          onChanged: _save,
        ),
      ),
    );
  }
}

/// When the app may speak, and about what (ADR-147).
///
/// The choices are the account's and saved as they are made. What the phone's
/// own settings allow is asked of the phone, and said when it is a no: a switch
/// that is on while nothing can arrive would be claiming to work.
class _NotificationsCard extends ConsumerStatefulWidget {
  const _NotificationsCard();

  @override
  ConsumerState<_NotificationsCard> createState() => _NotificationsCardState();
}

class _NotificationsCardState extends ConsumerState<_NotificationsCard> {
  /// What is on screen: the learner's last choice, while it is being saved.
  NotificationPreferences? _shown;
  bool _saving = false;
  bool _blocked = false;

  @override
  void initState() {
    super.initState();
    _checkPhone();
  }

  Future<void> _checkPhone() async {
    final allowed = await ref.read(notificationSchedulerProvider).initialize();
    if (mounted) setState(() => _blocked = !allowed);
  }

  Future<void> _save(NotificationPreferences wanted) async {
    final before =
        _shown ?? ref.read(notificationPreferencesProvider).valueOrNull;
    if (before == null || _saving) return;
    setState(() {
      _shown = wanted;
      _saving = true;
    });
    try {
      final turnedOn = wanted.enabled && !before.enabled;
      final saved = await ref
          .read(notificationControllerProvider)
          .save(wanted, askAgain: turnedOn);
      if (!mounted) return;
      setState(() => _shown = saved);
      // Turning them on is what prompts, so the answer may be a new one.
      if (turnedOn) await _checkPhone();
    } catch (e) {
      if (!mounted) return;
      setState(() => _shown = before);
      final error = ApiException.from(e);
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(
          content: Text(ref
              .read(stringsProvider)
              .apiError(error.code, error.message))));
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  Future<void> _pick(
      String from, NotificationPreferences Function(String) change) async {
    final parts = from.split(':');
    final picked = await showTimePicker(
      context: context,
      initialTime: TimeOfDay(
          hour: int.tryParse(parts.first) ?? 0,
          minute: int.tryParse(parts.last) ?? 0),
    );
    if (picked == null) return;
    await _save(change('${picked.hour.toString().padLeft(2, '0')}:'
        '${picked.minute.toString().padLeft(2, '0')}'));
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final loaded = ref.watch(notificationPreferencesProvider);
    final p = _shown ?? loaded.valueOrNull;
    if (p == null) {
      return AppCard(
        child: loaded.hasError
            ? TextButton(
                onPressed: () => ref.invalidate(notificationPreferencesProvider),
                child: Text(s.retry),
              )
            : const Center(child: CircularProgressIndicator()),
      );
    }

    final faint = context.text.bodySmall
        ?.copyWith(color: context.colors.onSurface.withValues(alpha: 0.65));
    // A Row and a Switch rather than a SwitchListTile: a ListTile paints its
    // background on the nearest Material ancestor, and every card on this
    // screen is a decorated box — which Flutter flags as an error.
    Widget toggle(String label, bool value, NotificationPreferences Function(bool) change,
            {String? explainer, bool title = false}) =>
        MergeSemantics(
          child: Row(
            children: [
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(label,
                        style: title
                            ? context.text.titleSmall
                            : context.text.bodyMedium),
                    if (explainer != null) ...[
                      const SizedBox(height: AppSpacing.xxs),
                      Text(explainer, style: faint),
                    ],
                  ],
                ),
              ),
              const SizedBox(width: AppSpacing.sm),
              Switch.adaptive(value: value, onChanged: (v) => _save(change(v))),
            ],
          ),
        );
    Widget clock(String label, String time, NotificationPreferences Function(String) change) =>
        Expanded(
          child: OutlinedButton(
            onPressed: () => _pick(time, change),
            child: Text('$label ${_clock(context, time)}'),
          ),
        );

    return AppCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          toggle(s.learningNotifications, p.enabled,
              (v) => p.copyWith(enabled: v),
              explainer: s.learningNotificationsExplainer, title: true),
          if (p.enabled && _blocked) ...[
            const SizedBox(height: AppSpacing.xs),
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Icon(Icons.notifications_off_rounded,
                    size: 18, color: context.palette.warning),
                const SizedBox(width: AppSpacing.xs),
                Expanded(
                  child: Text(s.notificationsBlocked,
                      style: context.text.bodySmall),
                ),
              ],
            ),
          ],
          if (p.enabled) ...[
            const SizedBox(height: AppSpacing.md),
            Text(s.notificationTime, style: context.text.titleSmall),
            const SizedBox(height: AppSpacing.xs),
            SegmentedButton<PreferredTime>(
              segments: [
                for (final time in PreferredTime.values)
                  ButtonSegment(
                    value: time,
                    label: Column(
                      children: [
                        Text(s.preferredTime(time)),
                        if (p.hours[time] case final hour?)
                          Text(_clock(context, '$hour:00'), style: faint),
                      ],
                    ),
                  ),
              ],
              selected: {p.time},
              showSelectedIcon: false,
              onSelectionChanged: (v) => _save(p.copyWith(time: v.first)),
            ),
            const SizedBox(height: AppSpacing.md),
            Text(s.quietHours, style: context.text.titleSmall),
            const SizedBox(height: AppSpacing.xxs),
            Text(s.quietHoursExplainer, style: faint),
            const SizedBox(height: AppSpacing.xs),
            Row(
              children: [
                clock(s.quietFrom, p.quietFrom, (v) => p.copyWith(quietFrom: v)),
                const SizedBox(width: AppSpacing.sm),
                clock(s.quietUntil, p.quietUntil,
                    (v) => p.copyWith(quietUntil: v)),
              ],
            ),
            const SizedBox(height: AppSpacing.md),
            Text(s.notifyAbout, style: context.text.titleSmall),
            toggle(s.notifySkill, p.skill, (v) => p.copyWith(skill: v)),
            toggle(s.notifyMission, p.mission, (v) => p.copyWith(mission: v)),
            toggle(s.notifyReview, p.review, (v) => p.copyWith(review: v)),
            if (p.filmAvailable)
              toggle(s.notifyFilm, p.film, (v) => p.copyWith(film: v)),
            toggle(s.notifyProgress, p.progress, (v) => p.copyWith(progress: v)),
          ],
        ],
      ),
    );
  }

  /// `20:00` as this phone writes the time.
  static String _clock(BuildContext context, String time) {
    final parts = time.split(':');
    return TimeOfDay(
      hour: (int.tryParse(parts.first) ?? 0) % 24,
      minute: int.tryParse(parts.last) ?? 0,
    ).format(context);
  }
}

class _AppearanceCard extends ConsumerWidget {
  const _AppearanceCard();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final mode = ref.watch(themeModeProvider);
    final locale = ref.watch(localeProvider);

    return AppCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          SegmentedButton<ThemeMode>(
            segments: [
              ButtonSegment(value: ThemeMode.system, label: Text(s.themeSystem)),
              ButtonSegment(value: ThemeMode.light, label: Text(s.themeLight)),
              ButtonSegment(value: ThemeMode.dark, label: Text(s.themeDark)),
            ],
            selected: {mode},
            showSelectedIcon: false,
            onSelectionChanged: (value) =>
                ref.read(themeModeProvider.notifier).setThemeMode(value.first),
          ),
          const SizedBox(height: AppSpacing.sm),
          SegmentedButton<String>(
            segments: const [
              ButtonSegment(value: 'ar', label: Text('العربية')),
              ButtonSegment(value: 'en', label: Text('English')),
            ],
            selected: {locale.languageCode},
            showSelectedIcon: false,
            onSelectionChanged: (value) => ref
                .read(localeProvider.notifier)
                .setLocale(Locale(value.first)),
          ),
        ],
      ),
    );
  }
}

/// Doorway to the Owner area. It is a plain link — every piece of actual
/// authorization lives on the server (`MockAdmin.requireOwner`).
class _OwnerEntryCard extends ConsumerWidget {
  const _OwnerEntryCard();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    return AppCard(
      onTap: () => context.push(Routes.developer),
      color: context.palette.warningSurface,
      borderColor: context.palette.warning.withValues(alpha: 0.35),
      child: Row(
        children: [
          Icon(Icons.insights_rounded, color: context.palette.warning),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(s.developerDashboard, style: context.text.titleSmall),
                Text(
                  s.devEntryHint,
                  style: context.text.labelSmall?.copyWith(
                    color: context.colors.onSurface.withValues(alpha: 0.6),
                  ),
                ),
              ],
            ),
          ),
          const Icon(Icons.chevron_right_rounded),
        ],
      ),
    );
  }
}

/// "Tell us what went wrong" — the learner's half of feedback (ADR-053).
///
/// A dialog rather than a screen: the whole interaction is one field and one
/// button, and a route would put a back stack between a learner and the thing
/// they were about to describe.
class _FeedbackCard extends ConsumerWidget {
  const _FeedbackCard();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);

    return AppCard(
      onTap: () => _composeFeedback(context, ref),
      child: Row(
        children: [
          Icon(Icons.forum_rounded, color: context.colors.primary),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(s.feedbackTitle, style: context.text.titleSmall),
                Text(
                  s.feedbackHint,
                  style: context.text.labelSmall?.copyWith(
                    color: context.colors.onSurface.withValues(alpha: 0.6),
                  ),
                ),
              ],
            ),
          ),
          const Icon(Icons.chevron_right_rounded),
        ],
      ),
    );
  }
}

Future<void> _composeFeedback(BuildContext context, WidgetRef ref) async {
  final sent = await showDialog<bool>(
    context: context,
    builder: (_) => const _FeedbackDialog(),
  );

  if (sent == true && context.mounted) {
    final s = ref.read(stringsProvider);
    ScaffoldMessenger.of(context)
        .showSnackBar(SnackBar(content: Text(s.feedbackSent)));
  }
}

/// Stateful because the controller has to outlive the frames the dialog spends
/// animating away — a disposed controller read during that is what closed the
/// app the last time a dialog owned one (ADR-036).
class _FeedbackDialog extends ConsumerStatefulWidget {
  const _FeedbackDialog();

  @override
  ConsumerState<_FeedbackDialog> createState() => _FeedbackDialogState();
}

class _FeedbackDialogState extends ConsumerState<_FeedbackDialog> {
  final _controller = TextEditingController();

  /// What the learner says it is about; optional, so a learner in a hurry
  /// is never stopped from writing (ADR-125).
  FeedbackTopic? _topic;
  bool _sending = false;
  String? _error;

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  Future<void> _send() async {
    final body = _controller.text.trim();
    if (body.isEmpty) return;

    setState(() {
      _sending = true;
      _error = null;
    });

    try {
      await ref.read(wordOsApiProvider).sendFeedback(body, topic: _topic);
      if (mounted) Navigator.of(context).pop(true);
    } catch (rawError) {
      final e = ApiException.from(rawError);
      if (mounted) {
        setState(() {
          _sending = false;
          // Localised by its code, with the server's own sentence as the
          // fallback (ADR-035). Anything with no code of its own — a broken
          // response, a bug here — lands on `UNEXPECTED`, so the separate
          // catch-all this used to carry is no longer doing anything.
          _error = ref.read(stringsProvider).apiError(e.code, e.message);
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);

    return AlertDialog(
      title: Text(s.feedbackTitle),
      // Scrolls: with the topic chips the form is taller than a small phone
      // with its keyboard up.
      content: SingleChildScrollView(
        child: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            s.feedbackPrompt,
            style: context.text.bodySmall?.copyWith(
              color: context.colors.onSurface.withValues(alpha: 0.7),
            ),
          ),
          const SizedBox(height: AppSpacing.sm),
          Text(s.feedbackTopicLabel, style: context.text.labelMedium),
          const SizedBox(height: AppSpacing.xs),
          Wrap(
            spacing: AppSpacing.xs,
            runSpacing: AppSpacing.xs,
            children: [
              for (final topic in FeedbackTopic.values)
                ChoiceChip(
                  label: Text(s.feedbackTopic(topic)),
                  selected: _topic == topic,
                  onSelected: _sending
                      ? null
                      : (on) => setState(() => _topic = on ? topic : null),
                ),
            ],
          ),
          const SizedBox(height: AppSpacing.sm),
          TextField(
            controller: _controller,
            autofocus: true,
            minLines: 4,
            maxLines: 8,
            // The same ceiling the server enforces, so a long message is
            // stopped where it is written rather than rejected after sending.
            maxLength: 4000,
            textInputAction: TextInputAction.newline,
            decoration: InputDecoration(
              hintText: s.feedbackPlaceholder,
              border: const OutlineInputBorder(),
            ),
          ),
          if (_error != null) ...[
            const SizedBox(height: AppSpacing.xs),
            Text(
              _error!,
              style: context.text.labelSmall
                  ?.copyWith(color: context.palette.danger),
            ),
          ],
        ],
        ),
      ),
      actions: [
        TextButton(
          onPressed:
              _sending ? null : () => Navigator.of(context).pop(false),
          child: Text(s.cancel),
        ),
        FilledButton(
          onPressed: _sending ? null : _send,
          child: Text(_sending ? s.feedbackSending : s.feedbackSend),
        ),
      ],
    );
  }
}

/// "Contact the developer" — one tap into WhatsApp (ADR-055).
///
/// No dialog and no confirmation: the learner asked to talk to someone, and a
/// question in between is a question they did not ask for.
class _SupportCard extends ConsumerWidget {
  const _SupportCard();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);

    return AppCard(
      onTap: () => _openSupport(context, ref),
      child: Row(
        children: [
          Icon(Icons.support_agent_rounded, color: context.palette.success),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(s.supportTitle, style: context.text.titleSmall),
                Text(
                  s.supportHint,
                  style: context.text.labelSmall?.copyWith(
                    color: context.colors.onSurface.withValues(alpha: 0.6),
                  ),
                ),
              ],
            ),
          ),
          const Icon(Icons.chevron_right_rounded),
        ],
      ),
    );
  }
}

Future<void> _openSupport(BuildContext context, WidgetRef ref) async {
  final opened = await SupportContact.openWhatsApp();
  if (opened || !context.mounted) return;

  // WhatsApp is not installed, or the device refused to hand the link on. The
  // learner still gets the number — a button that does nothing is worse than
  // no button, and copying it is the thing they were about to do anyway.
  final s = ref.read(stringsProvider);

  await showDialog<void>(
    context: context,
    builder: (dialogContext) => AlertDialog(
      title: Text(s.supportTitle),
      content: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(s.supportUnavailable),
          const SizedBox(height: AppSpacing.sm),
          SelectableText(
            SupportContact.displayNumber,
            // The number is a Latin string in an Arabic interface; without
            // this it inherits the page direction and reads back to front.
            textDirection: TextDirection.ltr,
            style: Theme.of(dialogContext).textTheme.titleMedium,
          ),
        ],
      ),
      actions: [
        TextButton(
          onPressed: () async {
            await Clipboard.setData(
                const ClipboardData(text: SupportContact.displayNumber));
            if (dialogContext.mounted) Navigator.of(dialogContext).pop();
          },
          child: Text(s.copy),
        ),
        FilledButton(
          onPressed: () => Navigator.of(dialogContext).pop(),
          child: Text(s.close),
        ),
      ],
    ),
  );
}

/// The way to delete the account (ADR-140; Google Play requires one in-app).
class _DeleteAccountCard extends ConsumerWidget {
  const _DeleteAccountCard();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final danger = context.palette.danger;
    return AppCard(
      onTap: () => showDialog<void>(
        context: context,
        builder: (_) => const _DeleteAccountDialog(),
      ),
      child: Row(
        children: [
          Icon(Icons.delete_forever_rounded, color: danger),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(s.deleteAccount,
                    style: context.text.titleSmall?.copyWith(color: danger)),
                const SizedBox(height: 2),
                Text(
                  s.deleteAccountHint,
                  style: context.text.bodySmall?.copyWith(
                    color: context.colors.onSurface.withValues(alpha: 0.6),
                  ),
                ),
              ],
            ),
          ),
          Icon(
            Icons.chevron_right_rounded,
            color: context.colors.onSurface.withValues(alpha: 0.65),
          ),
        ],
      ),
    );
  }
}

/// Says exactly what goes, and asks for the password before anything goes.
///
/// The server decides — a wrong password or a staff account is its refusal,
/// shown here with the dialog left open. On success the session is already
/// gone, so the router takes the learner to sign-in; the snackbar is said on
/// the root messenger so it outlives this screen.
class _DeleteAccountDialog extends ConsumerStatefulWidget {
  const _DeleteAccountDialog();

  @override
  ConsumerState<_DeleteAccountDialog> createState() =>
      _DeleteAccountDialogState();
}

class _DeleteAccountDialogState extends ConsumerState<_DeleteAccountDialog> {
  final _password = TextEditingController();
  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _password.dispose();
    super.dispose();
  }

  Future<void> _delete() async {
    final s = ref.read(stringsProvider);
    if (_password.text.isEmpty) {
      setState(() => _error = s.deleteAccountPasswordPrompt);
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    final messenger = ScaffoldMessenger.of(context);
    final navigator = Navigator.of(context);
    try {
      await ref.read(sessionProvider.notifier).deleteAccount(_password.text);
      navigator.pop();
      messenger.showSnackBar(SnackBar(content: Text(s.accountDeleted)));
    } on ApiException catch (e) {
      if (mounted) {
        setState(() {
          _busy = false;
          _error = s.apiError(e.code, e.message);
        });
      }
    } catch (_) {
      if (mounted) {
        setState(() {
          _busy = false;
          _error = s.somethingWentWrong;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final danger = context.palette.danger;
    return AlertDialog(
      icon: Icon(Icons.warning_amber_rounded, color: danger),
      title: Text(s.deleteAccountTitle),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(s.deleteAccountBody),
            const SizedBox(height: AppSpacing.md),
            Text(s.deleteAccountPasswordPrompt, style: context.text.bodySmall),
            const SizedBox(height: AppSpacing.xs),
            TextField(
              controller: _password,
              obscureText: true,
              enabled: !_busy,
              autofillHints: const [AutofillHints.password],
              decoration: InputDecoration(
                labelText: s.password,
                prefixIcon: const Icon(Icons.lock_outline_rounded),
                errorText: _error,
                errorMaxLines: 3,
              ),
              onSubmitted: (_) => _busy ? null : _delete(),
            ),
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: _busy ? null : () => Navigator.of(context).pop(),
          child: Text(s.cancel),
        ),
        FilledButton(
          style: FilledButton.styleFrom(
            backgroundColor: danger,
            foregroundColor: Colors.white,
          ),
          onPressed: _busy ? null : _delete,
          child: _busy
              ? const SizedBox(
                  width: 18,
                  height: 18,
                  child: CircularProgressIndicator(
                    strokeWidth: 2.2,
                    color: Colors.white,
                  ),
                )
              : Text(s.deleteAccountConfirm),
        ),
      ],
    );
  }
}
