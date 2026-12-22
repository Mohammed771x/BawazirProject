import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../app/router.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_tokens.dart';
import '../../core/widgets/app_widgets.dart';
import 'journey_art.dart';
import 'journey_provider.dart';
import 'journey_text.dart';

/// The way in to the journey, from the hub and from the progress page: where
/// the learner stands, and the one thing that comes next.
///
/// Like the daily mission's card it says nothing while it loads or if it
/// cannot be had. A page that is about learning is whole without it.
class JourneyCard extends ConsumerWidget {
  const JourneyCard({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final journey = ref.watch(journeyProvider).valueOrNull;
    if (journey == null || !journey.enabled) return const SizedBox.shrink();

    final language = s.locale.languageCode;
    final avatar = journey.avatar?.current;
    final shield = journey.shield?.current;
    final next = journey.nextMilestone;
    final tint = Color(avatar?.color ?? shield?.color ?? 0xFF8A7CF0);
    final standing = [
      ?avatar?.name.of(language),
      ?shield?.name.of(language),
      if (journey.xp case final xp?) s.xpAmount(xp.total),
    ].join(' · ');

    return AppCard(
      onTap: () => context.push(Routes.journey),
      color: tint.withValues(alpha: 0.08),
      borderColor: tint.withValues(alpha: 0.35),
      child: Row(
        children: [
          if (avatar != null)
            FalconAvatar.of(avatar, size: 68)
          else if (shield != null)
            ShieldArt.of(shield, size: 68)
          else
            Icon(Icons.emoji_events_rounded, color: tint, size: 40),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(s.journeyTitle, style: context.text.titleSmall),
                const SizedBox(height: 2),
                Text(
                  standing.isEmpty ? s.journeyHint : standing,
                  style: context.text.labelMedium?.copyWith(
                    fontWeight: FontWeight.w700,
                    color: context.colors.onSurface.withValues(alpha: 0.75),
                  ),
                ),
                if (next != null) ...[
                  const SizedBox(height: AppSpacing.xs),
                  JourneyBar(share: next.share, color: tint, height: 6),
                  const SizedBox(height: AppSpacing.xxs),
                  Text(
                    milestoneInOneSentence(s, next, journey.week) ??
                        s.nextRank(next.name.of(language)),
                    style: context.text.bodySmall?.copyWith(
                      color: context.colors.onSurface.withValues(alpha: 0.7),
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
    );
  }
}
