import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/api/api_providers.dart';
import '../../core/models/models.dart';

/// The learner's journey (ADR-151).
///
/// The one provider that reads server state without `refetchWhenServerChanges`.
/// Every answer in a lesson is a write, and working out the rewards after each
/// would be work nobody sees: nothing here is on screen during one. The
/// `CelebrationHost` in the shell asks again when the learner is back, which is
/// also when there may be something to celebrate.
final journeyProvider = FutureProvider.autoDispose<Journey>(
  (ref) => ref.watch(wordOsApiProvider).journey(),
);
