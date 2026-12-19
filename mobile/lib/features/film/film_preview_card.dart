import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../app/router.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_tokens.dart';
import '../../core/widgets/app_widgets.dart';

/// The way to the recorded sample film, on a tester's build (ADR-146).
class FilmPreviewCard extends ConsumerWidget {
  const FilmPreviewCard({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final s = ref.watch(stringsProvider);
    final color = context.palette.review;
    return Padding(
      padding: const EdgeInsets.only(bottom: AppSpacing.sm),
      child: AppCard(
        onTap: () => context.push(Routes.filmPreview),
        color: color.withValues(alpha: 0.07),
        borderColor: color.withValues(alpha: 0.35),
        child: Row(
          children: [
            Icon(Icons.movie_creation_outlined, color: color, size: 34),
            const SizedBox(width: AppSpacing.md),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Wrap(
                    spacing: AppSpacing.xs,
                    crossAxisAlignment: WrapCrossAlignment.center,
                    children: [
                      Text(s.weeklyFilm, style: context.text.titleMedium),
                      StatusPill(label: s.filmPreviewBadge, color: color),
                    ],
                  ),
                  const SizedBox(height: AppSpacing.xxs),
                  Text(s.filmPreviewCard, style: context.text.bodySmall),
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
