import '../../core/l10n/app_strings.dart';
import '../../core/models/models.dart';

/// What is still missing for [m], one thing to do per line.
List<String> milestoneGaps(AppStrings s, JourneyMilestone m, JourneyWeek week) =>
    [for (final g in m.gaps) ?s.milestoneGap(g, week)];

/// The whole of it in one sentence, or null when there is too much of it for
/// one — naming only the first of four things would say it is the only one.
String? milestoneInOneSentence(
  AppStrings s,
  JourneyMilestone m,
  JourneyWeek week,
) {
  final gaps = milestoneGaps(s, m, week);
  if (gaps.isEmpty || gaps.length != m.gaps.length || gaps.length > 2) {
    return null;
  }
  return s.milestoneSentence(m, gaps.join(s.isArabic ? ' و' : ' and '));
}
