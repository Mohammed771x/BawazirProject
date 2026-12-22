import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../core/models/enums.dart';
import '../core/l10n/app_strings.dart';
import '../core/storage/preferences_providers.dart';
import '../core/theme/app_tokens.dart';
import '../core/widgets/app_widgets.dart';
import '../features/auth/forgot_password_screen.dart';
import '../features/auth/login_screen.dart';
import '../features/auth/register_screen.dart';
import '../features/auth/verify_email_screen.dart';
import '../features/auth/session_controller.dart';
import '../features/developer/developer_screen.dart';
import '../features/developer/developer_user_screen.dart';
import '../features/developer/developer_placement_screen.dart';
import '../features/developer/developer_words_screen.dart';
import '../features/film/weekly_film_screen.dart';
import '../features/hub/app_shell.dart';
import '../features/hub/hub_screen.dart';
import '../features/journey/journey_screen.dart';
import '../features/mission/daily_mission_screen.dart';
import '../features/onboarding/interests_screen.dart';
import '../features/onboarding/placement_screen.dart';
import '../features/onboarding/welcome_onboarding_screen.dart';
import '../features/progress/progress_screen.dart';
import '../features/progress/weekly_report_screen.dart';
import '../features/progress/stage_words_screen.dart';
import '../features/review/weekly_review_screen.dart';
import '../features/session/session_screen.dart';
import '../features/settings/settings_screen.dart';
import '../features/words/add_word_screen.dart';
import '../features/words/vocabulary_screen.dart';
import '../features/words/word_detail_screen.dart';

class Routes {
  const Routes._();

  static const splash = '/splash';
  static const onboarding = '/onboarding';
  static const login = '/login';
  static const register = '/register';
  static const forgotPassword = '/forgot-password';
  static const verifyEmail = '/verify-email';
  static const interests = '/interests';
  static const placement = '/placement';
  static const hub = '/hub';
  static const vocabulary = '/vocabulary';
  static const progress = '/progress';
  static const journey = '/journey';
  static const reports = '/weekly-reports';
  static String report(String id) => '$reports/$id';
  static const settings = '/settings';
  static const addWord = '/add-word';
  static const weeklyReview = '/weekly-review';
  static const weeklyReviewPractice = '/weekly-review?practice=1';
  static const mission = '/mission';
  static const weeklyFilm = '/weekly-film';
  static const filmPreview = '/weekly-film?preview=1';
  static const reinforcementReview = '/weekly-review?round=reinforcement';
  static const filmReview = '/weekly-review?round=film';
  static const developer = '/developer';

  static String developerUser(String id) => '/developer/users/$id';
  static String developerUserWords(String id, {String? state}) =>
      '/developer/users/$id/words${state == null ? '' : '?state=$state'}';
  static String developerWord(String wordId) => '/developer/words/$wordId';
  static String developerPlacement(String id) =>
      '/developer/users/$id/placement';

  /// The words now at one stage of the journey (ADR-148).
  static String wordsAtSkill(SkillType skill) =>
      '/progress-words?skill=${skill.wire}';
  static const activeWords = '/progress-words';

  static String word(String id) => '/word/$id';
  static String session(SkillType skill) =>
      '/session/${skill.wire.toLowerCase()}';

  // The same screen, opened from the daily mission (ADR-145): on a duty, on a
  // passage with today's difficult words in it, or to practise freely.
  static String missionSession(SkillType skill) => '${session(skill)}?from=mission';
  static String reinforcementSession(SkillType skill) =>
      '${missionSession(skill)}&reinforce=1';
  static String freeSession(SkillType skill) =>
      '${missionSession(skill)}&practice=1';

  /// The places a notification may open (ADR-147). The link comes from the
  /// server, which is updated more often than this app is: one this build has
  /// no screen for opens the hub instead of an error page.
  static String fromNotification(String link) {
    final path = Uri.tryParse(link)?.path ?? '';
    final known = const {mission, weeklyReview, weeklyFilm, addWord}
            .contains(path) ||
        SkillType.values.any((s) => path == session(s));
    return known ? link : hub;
  }

  /// Screens a learner is in the middle of something on.
  static bool isExercise(String location) =>
      location.startsWith('/session/') ||
      location.startsWith(weeklyReview) ||
      location.startsWith(weeklyFilm);
}

final _rootKey = GlobalKey<NavigatorState>(debugLabel: 'root');

/// Routing with onboarding guards. The guard follows the *server-provided*
/// `onboardingStage` — the client never decides where the user "should" be.
final routerProvider = Provider<GoRouter>((ref) {
  final refresh = ValueNotifier<int>(0);
  ref.listen(sessionProvider, (_, _) => refresh.value++);
  ref.onDispose(refresh.dispose);

  return GoRouter(
    navigatorKey: _rootKey,
    initialLocation: Routes.splash,
    refreshListenable: refresh,
    redirect: (context, state) {
      final session = ref.read(sessionProvider);
      final path = state.matchedLocation;

      // A stored session the app could not confirm yet stays on the launch
      // screen, which says why and retries. It is not a signed-out learner,
      // and sending it to the sign-in form told them it was (ADR-142).
      if (session.restoring || (session.stalled && !session.isSignedIn)) {
        return path == Routes.splash ? null : Routes.splash;
      }

      // Recovery counts as an auth route. Without it the guard below sends a
      // signed-out learner straight back to /login — which is the screen they
      // came from precisely because they cannot get past it (ADR-078).
      final isAuthRoute = path == Routes.login ||
          path == Routes.register ||
          path == Routes.forgotPassword;

      if (!session.isSignedIn) {
        // A first-time learner is shown what WordOS is before being asked for
        // anything. Once seen, this installation never shows it again — the
        // flag is on the device, so it survives before there is an account to
        // attach it to.
        final seenOnboarding = ref.read(appPreferencesProvider).onboardingSeen;

        if (!seenOnboarding) {
          return path == Routes.onboarding ? null : Routes.onboarding;
        }

        return isAuthRoute ? null : Routes.login;
      }

      // A signed-in learner has no business back in the product tour.
      if (path == Routes.onboarding) return Routes.hub;

      // The Owner area is a separate space, not a section of Settings. This
      // guard is UX, not security — the API refuses these calls for a
      // non-owner regardless of what the client renders (`MockAdmin`).
      if (path.startsWith(Routes.developer) &&
          session.user!.role != UserRole.owner) {
        return Routes.hub;
      }

      switch (session.user!.onboardingStage) {
        // Before anything else, when the server requires it (ADR-141).
        case OnboardingStage.verifyEmail:
          return path == Routes.verifyEmail ? null : Routes.verifyEmail;
        case OnboardingStage.interests:
          return path == Routes.interests ? null : Routes.interests;
        case OnboardingStage.placement:
          return path == Routes.placement ? null : Routes.placement;
        case OnboardingStage.complete:
          if (isAuthRoute ||
              path == Routes.splash ||
              path == Routes.verifyEmail ||
              path == Routes.interests ||
              path == Routes.placement) {
            return Routes.hub;
          }
          return null;
      }
    },
    routes: [
      GoRoute(
        path: Routes.splash,
        builder: (_, _) => const _SplashScreen(),
      ),
      GoRoute(
        path: Routes.onboarding,
        builder: (_, _) => const WelcomeOnboardingScreen(),
      ),
      GoRoute(path: Routes.login, builder: (_, _) => const LoginScreen()),
      GoRoute(path: Routes.register, builder: (_, _) => const RegisterScreen()),
      GoRoute(
        path: Routes.forgotPassword,
        builder: (_, _) => const ForgotPasswordScreen(),
      ),
      GoRoute(
        path: Routes.verifyEmail,
        builder: (_, _) => const VerifyEmailScreen(),
      ),
      GoRoute(
        path: Routes.interests,
        builder: (_, _) => const InterestsScreen(),
      ),
      GoRoute(
        path: Routes.placement,
        builder: (_, _) => const PlacementScreen(),
      ),
      StatefulShellRoute.indexedStack(
        builder: (_, _, shell) => AppShell(shell: shell),
        branches: [
          StatefulShellBranch(
            routes: [
              GoRoute(path: Routes.hub, builder: (_, _) => const HubScreen()),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: Routes.vocabulary,
                builder: (_, _) => const VocabularyScreen(),
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: Routes.progress,
                builder: (_, _) => const ProgressScreen(),
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: Routes.settings,
                builder: (_, _) => const SettingsScreen(),
              ),
            ],
          ),
        ],
      ),
      GoRoute(
        path: Routes.journey,
        parentNavigatorKey: _rootKey,
        builder: (_, _) => const JourneyScreen(),
      ),
      GoRoute(
        path: Routes.reports,
        parentNavigatorKey: _rootKey,
        builder: (_, _) => const ReportHistoryScreen(),
        routes: [
          GoRoute(
            path: ':id',
            builder: (_, state) => WeeklyReportScreen(id: state.pathParameters['id']!),
          ),
        ],
      ),
      GoRoute(
        path: Routes.addWord,
        parentNavigatorKey: _rootKey,
        builder: (_, _) => const AddWordScreen(),
      ),
      GoRoute(
        path: Routes.weeklyReview,
        parentNavigatorKey: _rootKey,
        // `?practice=1` is the finished review's words again (ADR-120).
        // `?round=` is a daily mission's (ADR-145).
        builder: (_, state) => WeeklyReviewScreen(
          round: switch (state.uri.queryParameters) {
            {'practice': '1'} => ReviewRound.practice,
            {'round': 'reinforcement'} => ReviewRound.reinforcement,
            {'round': 'film'} => ReviewRound.film,
            _ => ReviewRound.weekly,
          },
        ),
      ),
      GoRoute(
        path: Routes.mission,
        parentNavigatorKey: _rootKey,
        builder: (_, _) => const DailyMissionScreen(),
      ),
      GoRoute(
        path: Routes.activeWords,
        parentNavigatorKey: _rootKey,
        builder: (_, state) => StageWordsScreen(
          skill: state.uri.queryParameters['skill'] == null
              ? null
              : SkillType.fromWire(state.uri.queryParameters['skill']),
        ),
      ),
      GoRoute(
        path: Routes.weeklyFilm,
        parentNavigatorKey: _rootKey,
        builder: (_, state) => WeeklyFilmScreen(
            preview: state.uri.queryParameters['preview'] == '1'),
      ),
      GoRoute(
        path: Routes.developer,
        parentNavigatorKey: _rootKey,
        builder: (_, _) => const DeveloperScreen(),
        routes: [
          GoRoute(
            path: 'users/:id',
            parentNavigatorKey: _rootKey,
            builder: (_, state) =>
                DeveloperUserScreen(userId: state.pathParameters['id']!),
            routes: [
              GoRoute(
                path: 'placement',
                parentNavigatorKey: _rootKey,
                builder: (_, state) => DeveloperPlacementScreen(
                  userId: state.pathParameters['id']!,
                ),
              ),
              GoRoute(
                path: 'words',
                parentNavigatorKey: _rootKey,
                builder: (_, state) => DeveloperWordsScreen(
                  userId: state.pathParameters['id']!,
                  // Absent means every word, whatever state it is in.
                  state: state.uri.queryParameters['state'] == null
                      ? null
                      : WordState.fromWire(
                          state.uri.queryParameters['state']),
                ),
              ),
            ],
          ),
          GoRoute(
            path: 'words/:wordId',
            parentNavigatorKey: _rootKey,
            builder: (_, state) => DeveloperWordJourneyScreen(
              wordId: state.pathParameters['wordId']!,
            ),
          ),
        ],
      ),
      GoRoute(
        path: '/word/:id',
        parentNavigatorKey: _rootKey,
        builder: (_, state) =>
            WordDetailScreen(wordId: state.pathParameters['id']!),
      ),
      GoRoute(
        path: '/session/:skill',
        parentNavigatorKey: _rootKey,
        builder: (_, state) => SessionScreen(
          skill: SkillType.fromWire(
            state.pathParameters['skill']!.toUpperCase(),
          ),
          fromMission: state.uri.queryParameters['from'] == 'mission',
          reinforces: state.uri.queryParameters['reinforce'] == '1',
          practise: state.uri.queryParameters['practice'] == '1',
        ),
      ),
    ],
  );
});

class _SplashScreen extends ConsumerWidget {
  const _SplashScreen();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final session = ref.watch(sessionProvider);
    if (!session.stalled) {
      return const Scaffold(
        body: Center(child: CircularProgressIndicator()),
      );
    }

    // The session is stored and unconfirmed — offline, a slow server, a
    // keychain that has not answered. Retried on its own (and on returning to
    // the app), with a way out for someone who wants another account.
    final strings = ref.watch(stringsProvider);
    final controller = ref.read(sessionProvider.notifier);
    return Scaffold(
      body: SafeArea(
        child: Column(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            ErrorView(
              message: session.error ?? strings.sessionStalled,
              retryLabel: strings.retry,
              onRetry: controller.retryRestore,
              healsItself: true,
            ),
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: AppSpacing.lg),
              child: Text(
                strings.stillSignedIn,
                textAlign: TextAlign.center,
                style: Theme.of(context).textTheme.bodyMedium,
              ),
            ),
            const SizedBox(height: AppSpacing.md),
            TextButton(
              onPressed: controller.signOut,
              child: Text(strings.useAnotherAccount),
            ),
          ],
        ),
      ),
    );
  }
}
