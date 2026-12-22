import 'dart:math' as math;

import 'package:flutter/material.dart';

import '../../core/models/models.dart';
import '../../core/theme/app_tokens.dart';
import '../../core/theme/journey_art_tokens.dart';
import '../../core/theme/skill_visuals.dart';
import 'avatar_painter.dart';
import 'shield_painter.dart';

/// The falcon, still or moving (ADR-151).
class FalconAvatar extends StatefulWidget {
  const FalconAvatar({
    super.key,
    required this.look,
    required this.color,
    required this.size,
    this.locked = false,
    this.alive = false,
    this.label,
  });

  FalconAvatar.of(
    RewardRank rank, {
    super.key,
    required this.size,
    this.locked = false,
    this.alive = false,
    this.label,
  }) : look = rank.look,
       color = Color(rank.color);

  final int look;
  final Color color;
  final double size;
  final bool locked;

  /// Whether it breathes and blinks for a while when it appears, and again
  /// when tapped. For a while and not for ever: a page left open must not keep
  /// the phone drawing.
  final bool alive;
  final String? label;

  @override
  State<FalconAvatar> createState() => _FalconAvatarState();
}

class _FalconAvatarState extends State<FalconAvatar>
    with SingleTickerProviderStateMixin {
  static const _seconds = 9;

  late final AnimationController _life = AnimationController(
    vsync: this,
    duration: const Duration(seconds: _seconds),
  );
  bool _started = false;
  bool _hop = false;

  /// Seconds from earlier runs, so a tap carries on from where it stood.
  double _lived = 0;

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    if (widget.alive && !_started && !MediaQuery.disableAnimationsOf(context)) {
      _started = true;
      _life.forward();
    }
  }

  @override
  void dispose() {
    _life.dispose();
    super.dispose();
  }

  void _greet() {
    if (MediaQuery.disableAnimationsOf(context)) return;
    _hop = true;
    _lived += _life.value * _seconds;
    _life.forward(from: 0);
  }

  @override
  Widget build(BuildContext context) {
    final drawing = AnimatedBuilder(
      animation: _life,
      builder: (context, _) {
        final t = _life.value * _seconds;
        final clock = _lived + t;
        final hop = _hop && t < 0.55 ? math.sin(t / 0.55 * math.pi) : 0.0;
        return Transform.translate(
          offset: Offset(0, -hop * widget.size * 0.07),
          child: CustomPaint(
            size: Size.square(widget.size),
            painter: AvatarPainter(
              look: widget.look,
              color: widget.color,
              clock: clock,
              locked: widget.locked,
            ),
          ),
        );
      },
    );
    return Semantics(
      image: true,
      label: widget.label,
      child: widget.alive
          ? GestureDetector(
              onTap: _greet,
              excludeFromSemantics: true,
              child: drawing,
            )
          : drawing,
    );
  }
}

class ShieldArt extends StatelessWidget {
  const ShieldArt({
    super.key,
    required this.look,
    required this.color,
    required this.size,
    this.locked = false,
    this.shine = 0,
  });

  ShieldArt.of(
    RewardRank rank, {
    super.key,
    required this.size,
    this.locked = false,
    this.shine = 0,
  }) : look = rank.look,
       color = Color(rank.color);

  final int look;
  final Color color;
  final double size;
  final bool locked;
  final double shine;

  @override
  Widget build(BuildContext context) => ExcludeSemantics(
    child: CustomPaint(
      size: Size.square(size),
      painter: ShieldPainter(
        look: look,
        color: color,
        locked: locked,
        shine: shine,
        dark: context.isDark,
      ),
    ),
  );
}

/// How an achievement looks, by what it is for.
class AchievementVisuals {
  const AchievementVisuals._();

  static SkillType? _skill(RewardMetric? metric) => switch (metric) {
    RewardMetric.readingPassed => SkillType.reading,
    RewardMetric.listeningPassed => SkillType.listening,
    RewardMetric.speakingPassed => SkillType.speaking,
    RewardMetric.spellingPassed => SkillType.spelling,
    RewardMetric.writingPassed => SkillType.writing,
    _ => null,
  };

  static Color color(
    BuildContext context,
    AchievementCategory category,
    RewardMetric? metric,
  ) {
    if (_skill(metric) case final skill?) {
      return SkillVisuals.color(context, skill);
    }
    return switch (category) {
      AchievementCategory.wordCollection => context.colors.primary,
      AchievementCategory.activeVocabulary => context.palette.success,
      AchievementCategory.skillMastery => context.palette.skillListening,
      AchievementCategory.consistency => context.palette.warning,
      AchievementCategory.special => context.palette.review,
    };
  }

  static IconData icon(RewardMetric? metric) {
    if (_skill(metric) case final skill?) return SkillVisuals.icon(skill);
    return switch (metric) {
      RewardMetric.wordsAdded => Icons.library_books_rounded,
      RewardMetric.activeWords => Icons.bolt_rounded,
      RewardMetric.skillsCompleted => Icons.task_alt_rounded,
      RewardMetric.learningDays => Icons.local_fire_department_rounded,
      RewardMetric.consistentWeeks => Icons.event_available_rounded,
      RewardMetric.weeklyCycles => Icons.autorenew_rounded,
      RewardMetric.dailyMissions => Icons.flag_rounded,
      RewardMetric.weeklyReviews => Icons.replay_circle_filled_rounded,
      RewardMetric.filmsCompleted => Icons.movie_rounded,
      RewardMetric.firstActiveWithinDays => Icons.rocket_launch_rounded,
      _ => Icons.emoji_events_rounded,
    };
  }
}

/// One achievement's medal, with how far along it is around the edge.
class AchievementMedal extends StatelessWidget {
  const AchievementMedal({
    super.key,
    required this.category,
    required this.metric,
    required this.target,
    required this.share,
    required this.unlocked,
    this.size = 64,
  });

  AchievementMedal.of(Achievement a, {super.key, this.size = 64})
    : category = a.category,
      metric = a.metric,
      target = a.target,
      share = a.target == 0 ? 0 : a.value / a.target,
      unlocked = a.unlocked;

  final AchievementCategory category;
  final RewardMetric? metric;
  final int target;
  final double share;
  final bool unlocked;
  final double size;

  @override
  Widget build(BuildContext context) {
    final color = AchievementVisuals.color(context, category, metric);
    final quiet = context.colors.onSurface.withValues(alpha: 0.4);
    return ExcludeSemantics(
      child: SizedBox.square(
        dimension: size,
        child: Stack(
          alignment: Alignment.center,
          clipBehavior: Clip.none,
          children: [
            if (!unlocked)
              SizedBox.square(
                dimension: size,
                child: CircularProgressIndicator(
                  value: share,
                  strokeWidth: 3,
                  color: color,
                  backgroundColor: context.palette.border,
                ),
              ),
            Container(
              width: size - 10,
              height: size - 10,
              decoration: BoxDecoration(
                shape: BoxShape.circle,
                color: unlocked ? null : context.palette.subtleSurface,
                gradient: unlocked
                    ? LinearGradient(
                        begin: Alignment.topLeft,
                        end: Alignment.bottomRight,
                        colors: [
                          Color.lerp(color, JourneyArt.emblem, 0.25)!,
                          Color.lerp(color, JourneyArt.line, 0.2)!,
                        ],
                      )
                    : null,
                border: unlocked
                    ? Border.all(color: JourneyArt.gold, width: 2.5)
                    : null,
              ),
              child: Icon(
                AchievementVisuals.icon(metric),
                size: size * 0.42,
                color: unlocked ? JourneyArt.emblem : quiet,
              ),
            ),
            if (target > 1)
              PositionedDirectional(
                bottom: -4,
                end: -4,
                child: Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: AppSpacing.xs - 2,
                    vertical: 1,
                  ),
                  decoration: BoxDecoration(
                    color: unlocked ? JourneyArt.gold : context.palette.border,
                    borderRadius: AppRadii.chipBorder,
                    border: Border.all(color: context.colors.surface, width: 2),
                  ),
                  child: Text(
                    '$target',
                    textScaler: TextScaler.noScaling,
                    style: context.text.labelSmall?.copyWith(
                      fontWeight: FontWeight.w800,
                      color: unlocked
                          ? JourneyArt.line
                          : context.colors.onSurface.withValues(alpha: 0.7),
                    ),
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

/// A bar that fills to where it is when it appears.
class JourneyBar extends StatelessWidget {
  const JourneyBar({
    super.key,
    required this.share,
    required this.color,
    this.height = 8,
  });

  final double share;
  final Color color;
  final double height;

  @override
  Widget build(BuildContext context) {
    final still = MediaQuery.disableAnimationsOf(context);
    return ClipRRect(
      borderRadius: BorderRadius.circular(height),
      child: TweenAnimationBuilder<double>(
        tween: Tween(begin: still ? share : 0, end: share),
        duration: still ? Duration.zero : AppDurations.slow * 2,
        curve: Curves.easeOutCubic,
        builder: (_, value, _) => LinearProgressIndicator(
          value: value,
          minHeight: height,
          color: color,
          backgroundColor: color.withValues(alpha: 0.16),
        ),
      ),
    );
  }
}
