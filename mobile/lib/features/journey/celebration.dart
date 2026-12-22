import 'dart:async';
import 'dart:math' as math;

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../app/router.dart';
import '../../core/api/api_providers.dart';
import '../../core/api/server_revision.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/models/models.dart';
import '../../core/theme/app_tokens.dart';
import '../../core/theme/journey_art_tokens.dart';
import 'journey_art.dart';
import 'journey_provider.dart';

/// Shows what was earned, once the learner is back from earning it (ADR-151).
///
/// It wraps the shell and works only while the shell is what is on screen. A
/// lesson, a review, the film, a tour and an open sheet all sit above the
/// shell, so none of them can be interrupted: a badge unlocked by the third
/// answer of a lesson waits for the lesson to end.
///
/// Points alone pass by at the top of the screen. A badge, a shield or a new
/// stage gets a moment of its own.
class CelebrationHost extends ConsumerStatefulWidget {
  const CelebrationHost({super.key, required this.child});

  final Widget child;

  @override
  ConsumerState<CelebrationHost> createState() => _CelebrationHostState();
}

class _CelebrationHostState extends ConsumerState<CelebrationHost> {
  bool _onScreen = true;

  /// Something was written since the journey was last read.
  bool _stale = false;
  bool _busy = false;

  /// The last celebration shown here, and one the server could not be told
  /// about. That one would otherwise be celebrated again with the next.
  String? _shown;
  String? _untold;

  /// Points passing by, or null.
  int? _points;

  Future<void> _settle() async {
    if (!mounted || !_onScreen || _busy) return;
    if (_stale) {
      _stale = false;
      ref.invalidate(journeyProvider);
      return;
    }
    final read = ref.read(journeyProvider);
    final journey = read.valueOrNull;
    final news = journey?.celebration;
    if (read.isLoading || news == null || news.asOf == _shown) return;

    _busy = true;
    try {
      if (_untold case final earlier?) {
        if (!await _tell(earlier)) return;
        _untold = null;
        _stale = true;
      } else {
        _shown = news.asOf;
        // Told as it is shown, and not after: closing the app in the middle of
        // it must not bring it back.
        unawaited(_tell(news.asOf).then((ok) => _untold = ok ? null : news.asOf));
        if (news.onlyXp) {
          setState(() => _points = news.xp);
        } else {
          final open = await showCelebration(context, journey!, news);
          if (open && mounted) unawaited(context.push(Routes.journey));
        }
      }
    } finally {
      _busy = false;
    }
    unawaited(_settle());
  }

  Future<bool> _tell(String asOf) async {
    try {
      await ref.read(wordOsApiProvider).journeySeen(asOf);
      return true;
    } catch (_) {
      return false;
    }
  }

  @override
  Widget build(BuildContext context) {
    final onScreen = ModalRoute.isCurrentOf(context) ?? true;
    if (onScreen != _onScreen) {
      _onScreen = onScreen;
      if (onScreen) {
        WidgetsBinding.instance.addPostFrameCallback((_) => _settle());
      }
    }
    ref.listen(serverRevisionProvider, (_, _) {
      _stale = true;
      _settle();
    });
    ref.listen(journeyProvider, (_, next) {
      if (next.hasValue && !next.isLoading) _settle();
    });

    return Stack(
      children: [
        widget.child,
        if (_points case final points?)
          PositionedDirectional(
            top: MediaQuery.paddingOf(context).top + AppSpacing.xs,
            start: AppSpacing.md,
            end: AppSpacing.md,
            child: _PassingPoints(
              points,
              onGone: () => setState(() => _points = null),
            ),
          ),
      ],
    );
  }
}

/// "+30 XP", for as long as it takes to read. Takes no taps.
class _PassingPoints extends ConsumerStatefulWidget {
  const _PassingPoints(this.points, {required this.onGone});

  final int points;
  final VoidCallback onGone;

  @override
  ConsumerState<_PassingPoints> createState() => _PassingPointsState();
}

class _PassingPointsState extends ConsumerState<_PassingPoints>
    with SingleTickerProviderStateMixin {
  late final AnimationController _time =
      AnimationController(vsync: this, duration: const Duration(milliseconds: 2800))
        ..addStatusListener((s) {
          if (s == AnimationStatus.completed) widget.onGone();
        })
        ..forward();

  @override
  void dispose() {
    _time.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final still = MediaQuery.disableAnimationsOf(context);
    return IgnorePointer(
      child: AnimatedBuilder(
        animation: _time,
        builder: (_, child) {
          final t = _time.value;
          final come = Curves.easeOutBack.transform((t / 0.14).clamp(0, 1));
          final go = ((t - 0.86) / 0.14).clamp(0.0, 1.0);
          return Opacity(
            opacity: still ? 1 : ((t / 0.08).clamp(0.0, 1.0) * (1 - go)),
            child: Transform.translate(
              offset: Offset(0, still ? 0 : -40 * (1 - come) - 24 * go),
              child: child,
            ),
          );
        },
        child: Center(
          child: Material(
            elevation: 6,
            color: JourneyArt.gold,
            shape: const StadiumBorder(),
            child: Padding(
              padding: const EdgeInsets.symmetric(
                horizontal: AppSpacing.md,
                vertical: AppSpacing.xs + 2,
              ),
              child: Semantics(
                liveRegion: true,
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    const Icon(
                      Icons.auto_awesome_rounded,
                      size: 20,
                      color: JourneyArt.line,
                    ),
                    const SizedBox(width: AppSpacing.xs),
                    Flexible(
                      child: Text(
                        s.xpGain(widget.points),
                        style: context.text.titleSmall?.copyWith(
                          color: JourneyArt.line,
                          fontWeight: FontWeight.w800,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// The moment itself. True when the learner asked to see the whole journey.
Future<bool> showCelebration(
  BuildContext context,
  Journey journey,
  Celebration news,
) async =>
    await showGeneralDialog<bool>(
      context: context,
      barrierDismissible: true,
      barrierLabel: MaterialLocalizations.of(context).modalBarrierDismissLabel,
      barrierColor: Theme.of(context).colorScheme.scrim.withValues(alpha: 0.6),
      transitionDuration: AppDurations.slow,
      transitionBuilder: (_, animation, _, child) => FadeTransition(
        opacity: animation,
        child: ScaleTransition(
          scale: Tween(begin: 0.9, end: 1.0).animate(
            CurvedAnimation(parent: animation, curve: Curves.easeOutBack),
          ),
          child: child,
        ),
      ),
      pageBuilder: (_, _, _) => _CelebrationView(journey, news),
    ) ??
    false;

enum _Scene { summary, shield, avatar, achievements }

class _CelebrationView extends ConsumerStatefulWidget {
  const _CelebrationView(this.journey, this.news);

  final Journey journey;
  final Celebration news;

  @override
  ConsumerState<_CelebrationView> createState() => _CelebrationViewState();
}

class _CelebrationViewState extends ConsumerState<_CelebrationView>
    with SingleTickerProviderStateMixin {
  late final AnimationController _time = AnimationController(
    vsync: this,
    duration: const Duration(milliseconds: 3200),
  );

  /// Everything from before the learner first saw this is one summary, and not
  /// a queue of twenty.
  late final List<_Scene> _scenes = widget.news.first
      ? const [_Scene.summary]
      : [
          if (widget.news.shield != null) _Scene.shield,
          if (widget.news.avatar != null) _Scene.avatar,
          if (widget.news.achievements.isNotEmpty) _Scene.achievements,
        ];
  int _at = 0;

  bool get _last => _at == _scenes.length - 1;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (_time.value > 0) return;
    // Reduced motion gets the end of it: the same news, standing still.
    MediaQuery.disableAnimationsOf(context) ? _time.value = 1 : _time.forward();
  }

  @override
  void dispose() {
    _time.dispose();
    super.dispose();
  }

  void _next() {
    if (_last) {
      Navigator.of(context).pop(false);
      return;
    }
    setState(() => _at++);
    if (!MediaQuery.disableAnimationsOf(context)) _time.forward(from: 0);
  }

  @override
  Widget build(BuildContext context) {
    final s = ref.watch(stringsProvider);
    final news = widget.news;
    return Center(
      child: ConstrainedBox(
        constraints: const BoxConstraints(maxWidth: 420),
        child: Padding(
          padding: const EdgeInsets.all(AppSpacing.md),
          child: Material(
            color: context.colors.surface,
            borderRadius: AppRadii.cardBorder,
            clipBehavior: Clip.antiAlias,
            child: Stack(
              children: [
                Positioned.fill(
                  child: IgnorePointer(
                    child: AnimatedBuilder(
                      animation: _time,
                      builder: (_, _) =>
                          CustomPaint(painter: _Confetti(_time.value)),
                    ),
                  ),
                ),
                SingleChildScrollView(
                  padding: const EdgeInsets.all(AppSpacing.lg),
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      AnimatedBuilder(
                        animation: _time,
                        builder: (context, _) => _scene(context, s),
                      ),
                      if (_last && news.xp > 0) ...[
                        const SizedBox(height: AppSpacing.md),
                        Text(
                          s.xpGain(news.xp),
                          textAlign: TextAlign.center,
                          style: context.text.titleLarge?.copyWith(
                            color: context.palette.warning,
                            fontWeight: FontWeight.w800,
                          ),
                        ),
                      ],
                      const SizedBox(height: AppSpacing.lg),
                      FilledButton(
                        onPressed: _next,
                        child: Text(_last ? s.continueLabel : s.next),
                      ),
                      if (_last)
                        TextButton(
                          onPressed: () => Navigator.of(context).pop(true),
                          child: Text(s.journeyOpen),
                        ),
                    ],
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }

  Widget _scene(BuildContext context, AppStrings s) {
    final language = s.locale.languageCode;
    final journey = widget.journey;
    final news = widget.news;
    Widget words(String title, [String? name, String? body]) => Column(
      children: [
        const SizedBox(height: AppSpacing.md),
        Semantics(
          liveRegion: true,
          child: Text(
            title,
            textAlign: TextAlign.center,
            style: context.text.headlineSmall?.copyWith(
              fontWeight: FontWeight.w800,
            ),
          ),
        ),
        if (name != null)
          Text(
            name,
            textAlign: TextAlign.center,
            style: context.text.titleMedium,
          ),
        if (body != null) ...[
          const SizedBox(height: AppSpacing.xxs),
          Text(
            body,
            textAlign: TextAlign.center,
            style: context.text.bodyMedium,
          ),
        ],
      ],
    );

    switch (_scenes[_at]) {
      case _Scene.shield:
        final to = news.shield!;
        final from = journey.shield?.before(to);
        return Column(
          children: [
            _Becoming(
              t: _time.value,
              color: Color(to.color),
              before: from == null ? null : ShieldArt.of(from, size: 170),
              after: ShieldArt.of(
                to,
                size: 170,
                shine: ((_time.value - 0.6) / 0.25).clamp(0, 1),
              ),
            ),
            words(s.celebrateShield, to.name.of(language)),
          ],
        );
      case _Scene.avatar:
        final to = news.avatar!;
        final from = journey.avatar?.before(to);
        final clock = _time.value * 3.2;
        Widget bird(RewardRank r) => FalconAvatar.of(
          r,
          size: 190,
          label: r == to ? s.avatarLabel(to.name.of(language)) : null,
        );
        return Column(
          children: [
            _Becoming(
              t: _time.value,
              color: Color(to.color),
              before: from == null ? null : bird(from),
              after: Transform.translate(
                offset: Offset(
                  0,
                  _time.value < 1 ? -4 * math.sin(clock * 6).abs() : 0,
                ),
                child: bird(to),
              ),
            ),
            words(
              s.celebrateAvatar,
              null,
              s.celebrateAvatarBody(to.name.of(language)),
            ),
          ],
        );
      case _Scene.achievements:
        final got = news.achievements;
        final pop = Curves.elasticOut.transform((_time.value / 0.35).clamp(0, 1));
        if (got.length == 1) {
          return Column(
            children: [
              Transform.scale(
                scale: pop,
                child: AchievementMedal.of(got.single, size: 128),
              ),
              words(
                s.celebrateAchievements(1),
                got.single.title.of(language),
                got.single.description.of(language),
              ),
            ],
          );
        }
        return Column(
          children: [
            Transform.scale(scale: pop, child: _medals(context, s, got)),
            words(s.celebrateAchievements(got.length)),
          ],
        );
      case _Scene.summary:
        return Column(
          children: [
            Wrap(
              alignment: WrapAlignment.center,
              crossAxisAlignment: WrapCrossAlignment.center,
              spacing: AppSpacing.sm,
              children: [
                if (journey.avatar?.current case final a?)
                  FalconAvatar.of(
                    a,
                    size: 140,
                    label: s.avatarLabel(a.name.of(language)),
                  ),
                if (journey.shield?.current case final r?)
                  ShieldArt.of(r, size: 110),
              ],
            ),
            words(
              s.celebrateFirstTitle,
              [
                ?journey.avatar?.current?.name.of(language),
                ?journey.shield?.current?.name.of(language),
              ].join(' · '),
              s.celebrateFirstBody,
            ),
            if (news.achievements.isNotEmpty) ...[
              const SizedBox(height: AppSpacing.md),
              _medals(context, s, news.achievements),
            ],
          ],
        );
    }
  }

  Widget _medals(BuildContext context, AppStrings s, List<Achievement> got) {
    const most = 6;
    final language = s.locale.languageCode;
    return Column(
      children: [
        Wrap(
          alignment: WrapAlignment.center,
          spacing: AppSpacing.sm,
          runSpacing: AppSpacing.sm,
          children: [
            for (final a in got.take(most))
              SizedBox(
                width: 88,
                child: Column(
                  children: [
                    AchievementMedal.of(a, size: 60),
                    const SizedBox(height: AppSpacing.xs),
                    Text(
                      a.title.of(language),
                      textAlign: TextAlign.center,
                      style: context.text.labelSmall,
                    ),
                  ],
                ),
              ),
          ],
        ),
        if (got.length > most) ...[
          const SizedBox(height: AppSpacing.xs),
          Text(
            s.moreAchievements(got.length - most),
            style: context.text.labelMedium,
          ),
        ],
      ],
    );
  }
}

/// The old one trembles, the light covers it, and the new one stands there.
class _Becoming extends StatelessWidget {
  const _Becoming({
    required this.t,
    required this.color,
    required this.before,
    required this.after,
  });

  final double t;
  final Color color;
  final Widget? before;
  final Widget after;

  @override
  Widget build(BuildContext context) {
    final change = before == null ? 0.0 : 0.38;
    final light = before == null
        ? 0.0
        : (1 - ((t - change) / 0.16).abs()).clamp(0.0, 1.0);
    final grown = Curves.elasticOut.transform(((t - change) / 0.4).clamp(0, 1));
    return SizedBox(
      height: 200,
      child: Stack(
        alignment: Alignment.center,
        children: [
          if (t < change)
            Transform.translate(
              offset: Offset(math.sin(t * 120) * 5 * (t / change), 0),
              child: before,
            )
          else
            Transform.scale(scale: 0.55 + 0.45 * grown, child: after),
          if (light > 0)
            Opacity(
              opacity: light,
              child: Container(
                width: 200,
                height: 200,
                decoration: BoxDecoration(
                  shape: BoxShape.circle,
                  gradient: RadialGradient(
                    colors: [
                      JourneyArt.emblem,
                      JourneyArt.spark,
                      color.withValues(alpha: 0),
                    ],
                    stops: const [0.35, 0.6, 1],
                  ),
                ),
              ),
            ),
        ],
      ),
    );
  }
}

class _Confetti extends CustomPainter {
  const _Confetti(this.t);

  final double t;

  @override
  void paint(Canvas canvas, Size size) {
    if (t <= 0 || t >= 1) return;
    // The same fall each time: random per piece, and not per frame.
    final random = math.Random(7);
    for (var i = 0; i < 70; i++) {
      final x = random.nextDouble() * size.width;
      final late = random.nextDouble() * 0.35;
      final speed = 0.8 + random.nextDouble() * 0.6;
      final sway = random.nextDouble() * math.pi * 2;
      final wide = 5.0 + random.nextDouble() * 5;
      final color = JourneyArt.confetti[i % JourneyArt.confetti.length];
      final f = (t - late) * speed / 0.65;
      if (f <= 0 || f >= 1.1) continue;
      canvas.save();
      canvas.translate(
        x + math.sin(f * 7 + sway) * 14,
        -10 + f * (size.height + 20),
      );
      canvas.rotate(f * 9 + sway);
      canvas.drawRect(
        Rect.fromCenter(center: Offset.zero, width: wide, height: wide * 0.5),
        Paint()..color = color.withValues(alpha: (1.1 - f).clamp(0, 1) * 0.85),
      );
      canvas.restore();
    }
  }

  @override
  bool shouldRepaint(_Confetti old) => old.t != t;
}
