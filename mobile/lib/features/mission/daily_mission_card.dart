import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../app/router.dart';
import '../../core/api/api_providers.dart';
import '../../core/api/server_revision.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/models/models.dart';
import '../../core/theme/app_tokens.dart';
import '../../core/widgets/app_widgets.dart';

/// Today's mission. Asking is what makes it: the hub watches this, so it is
/// ready from the moment the app opens (ADR-145).
final dailyMissionProvider = FutureProvider.autoDispose<DailyMission>((ref) {
  refetchWhenServerChanges(ref);
  return ref.watch(wordOsApiProvider).dailyMission();
});

/// The way in, at the top of the hub.
///
/// Says nothing while it loads or if it cannot be had: the hub underneath is
/// the whole app without it, and an error box at the top of every visit would
/// be worse than a missing shortcut.
class DailyMissionCard extends ConsumerWidget {
  const DailyMissionCard({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final mission = ref.watch(dailyMissionProvider).valueOrNull;
    if (mission == null || !mission.enabled) return const SizedBox.shrink();

    final color = context.colors.primary;
    return Padding(
      padding: const EdgeInsets.only(bottom: AppSpacing.sm),
      child: AppCard(
        onTap: () => context.push(Routes.mission),
        color: color.withValues(alpha: 0.07),
        borderColor: color.withValues(alpha: 0.35),
        child: Row(
          children: [
            if (mission.progress.total > 0)
              MissionRing(percentage: mission.progress.percentage, size: 54)
            else
              Icon(Icons.auto_stories_rounded, color: color, size: 34),
            const SizedBox(width: AppSpacing.md),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(s.dailyMission, style: context.text.titleMedium),
                  const SizedBox(height: 2),
                  Text(
                    mission.progress.total > 0 && !mission.completed
                        ? s.missionActivities(
                            mission.progress.completed, mission.progress.total)
                        : s.missionCardLine(mission.kind,
                            done: mission.completed),
                    style: context.text.bodySmall?.copyWith(
                      color: color,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                  if (mission.progress.total > 0 && !mission.completed) ...[
                    const SizedBox(height: 2),
                    Text(
                      s.missionCardLine(mission.kind, done: false),
                      style: context.text.labelSmall?.copyWith(
                        color:
                            context.colors.onSurface.withValues(alpha: 0.6),
                      ),
                    ),
                  ],
                ],
              ),
            ),
            Icon(
              Icons.chevron_right_rounded,
              color: context.colors.onSurface.withValues(alpha: 0.65),
            ),
          ],
        ),
      ),
    );
  }
}

/// How much of the day is done, as a ring with the number in it.
class MissionRing extends ConsumerWidget {
  const MissionRing({super.key, required this.percentage, this.size = 96});

  final int percentage;
  final double size;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final done = percentage >= 100;
    final color = done ? context.palette.success : context.colors.primary;
    final value = (percentage / 100).clamp(0.0, 1.0);

    return Semantics(
      label: ref.watch(stringsProvider).missionProgressLabel(percentage),
      excludeSemantics: true,
      child: SizedBox.square(
        dimension: size,
        child: Stack(
          fit: StackFit.expand,
          children: [
            TweenAnimationBuilder<double>(
              tween: Tween(begin: 0, end: value),
              duration: AppDurations.slow,
              curve: Curves.easeOutCubic,
              builder: (_, shown, _) => CircularProgressIndicator(
                value: shown,
                strokeWidth: size / 11,
                strokeCap: StrokeCap.round,
                color: color,
                backgroundColor: color.withValues(alpha: 0.15),
              ),
            ),
            Center(
              child: done
                  ? Icon(Icons.check_rounded, color: color, size: size * 0.45)
                  // Inside a fixed circle: large text settings must not push
                  // the number out of it.
                  : Padding(
                      padding: EdgeInsets.all(size / 6),
                      child: FittedBox(
                        child: Text(
                          '$percentage%',
                          textDirection: TextDirection.ltr,
                          style: context.text.titleLarge?.copyWith(
                            color: color,
                            fontWeight: FontWeight.w800,
                          ),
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
