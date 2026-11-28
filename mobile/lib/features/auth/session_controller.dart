import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/api/api_providers.dart';
import '../../core/api/wordos_api.dart';
import '../../core/models/models.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/storage/preferences_providers.dart';
import '../../core/storage/token_store.dart';

class SessionState {
  const SessionState({
    this.user,
    this.restoring = true,
    this.stalled = false,
    this.busy = false,
    this.error,
  });

  final UserProfile? user;
  final bool restoring;

  /// A stored session exists and could not be confirmed yet — the server did
  /// not answer, or the keychain did not.
  ///
  /// **Not signed out.** The learner is kept on the launch screen with a way
  /// to try again, because the sign-in form is a claim that their session has
  /// ended, and nothing has ended it (ADR-142). It used to be exactly that
  /// screen: an iPhone opening the app on a weak signal after a couple of
  /// hours was shown "sign in" with its tokens still stored.
  final bool stalled;
  final bool busy;
  final String? error;

  bool get isSignedIn => user != null;

  SessionState copyWith({
    UserProfile? user,
    bool? restoring,
    bool? stalled,
    bool? busy,
    String? error,
    bool clearUser = false,
    bool clearError = false,
  }) =>
      SessionState(
        user: clearUser ? null : (user ?? this.user),
        restoring: restoring ?? this.restoring,
        stalled: stalled ?? this.stalled,
        busy: busy ?? this.busy,
        error: clearError ? null : (error ?? this.error),
      );
}

/// Owns authentication and the cached user profile. Onboarding progress is a
/// server-side fact (`onboardingStage`) that the router simply follows.
class SessionController extends Notifier<SessionState> {
  @override
  SessionState build() {
    // The API layer cannot end the session itself — it is what this controller
    // is built from — so it raises a signal and this is what acts on it.
    final expired = ref.read(sessionExpiredProvider);
    void onExpired() => expire();
    expired.addListener(onExpired);
    ref.onDispose(() => expired.removeListener(onExpired));

    Future.microtask(restore);
    return const SessionState();
  }

  WordOsApi get _api => ref.read(wordOsApiProvider);

  Future<void> restore() async {
    final tokens = ref.read(tokenStoreProvider);
    final stored = await tokens.restore();

    // The keychain did not answer. There may well be a session in it; saying
    // "sign in" here is how a locked or pre-warming iPhone lost one.
    if (stored == TokenRestore.unreadable) {
      state = SessionState(
        restoring: false,
        stalled: true,
        error: ref.read(stringsProvider).sessionStalled,
      );
      return;
    }

    // A stored refresh token is enough to carry on: the access token may have
    // expired while the app was closed, and the API layer will exchange it on
    // the first 401.
    if (stored == TokenRestore.none) {
      state = state.copyWith(restoring: false, stalled: false, clearUser: true);
      return;
    }
    try {
      final user = await _api.me();
      state = SessionState(user: user, restoring: false);
    } catch (rawError) {
      final e = ApiException.from(rawError);

      // Over only when the server said so. A refused refresh token reaches
      // here with the tokens already dropped by the API layer; a 401 with the
      // refresh token still in hand means the exchange never got an answer,
      // and deleting the tokens over that was the permanent sign-out behind
      // "after two hours it asks me to sign in again" (ADR-142).
      final refused = (e.isUnauthorized || e.isForbidden) &&
          (tokens.refreshToken == null || tokens.refreshToken!.isEmpty);
      if (refused) {
        await tokens.clear();
        state = const SessionState(restoring: false);
      } else {
        // Offline, timed out, the server waking up, rate limited: the session
        // is untouched, and the launch screen says so and offers a retry.
        state = SessionState(restoring: false, stalled: true, error: _message(e));
      }
    }
  }

  /// Tries again to confirm a stalled session.
  ///
  /// Quietly: the launch screen keeps showing its message while this runs, so
  /// its retry timer survives and backs off instead of starting over.
  Future<void> retryRestore() async {
    if (_retrying || !state.stalled) return;
    _retrying = true;
    try {
      await restore();
    } finally {
      _retrying = false;
    }
  }

  bool _retrying = false;

  Future<bool> signIn(String email, String password) =>
      _authenticate(() => _api.login(email: email, password: password));

  Future<bool> signUp(
    String email,
    String password,
    String displayName, {
    String? phoneCountryCode,
    String? phoneNumber,
  }) =>
      _authenticate(() => _api.register(
            email: email,
            password: password,
            displayName: displayName,
            phoneCountryCode: phoneCountryCode,
            phoneNumber: phoneNumber,
          ));

  Future<bool> _authenticate(Future<AuthResponse> Function() call) async {
    state = state.copyWith(busy: true, clearError: true);
    try {
      final result = await call();
      await ref
          .read(tokenStoreProvider)
          .save(result.token, refreshToken: result.refreshToken);
      state = SessionState(user: result.user, restoring: false);
      return true;
    } catch (rawError) {
      final e = ApiException.from(rawError);
      state = state.copyWith(
          busy: false, error: _message(e), restoring: false);
      return false;
    }
  }

  /// The session ended on the server side and cannot be recovered.
  ///
  /// Reached when a refresh is refused: the refresh token expired, was revoked
  /// by signing out elsewhere, or was replayed and the whole family was
  /// invalidated. The API layer has already dropped the tokens; what it cannot
  /// do is tell the rest of the app, and until it did, nothing here changed —
  /// `isSignedIn` stayed true, so the router kept the learner on a screen whose
  /// every request now answered 401, with nothing on screen to say why.
  ///
  /// Clearing the user is what sends them to sign-in; the message is what stops
  /// that looking like the app throwing them out at random.
  void expire() {
    if (!state.isSignedIn) return;
    state = SessionState(
      restoring: false,
      error: ref.read(stringsProvider).apiError('UNAUTHORIZED', ''),
    );
  }

  /// Applies a profile the server just returned (interests, placement, levels).
  void updateUser(UserProfile user) =>
      state = state.copyWith(user: user, busy: false, clearError: true);

  Future<void> refresh() async {
    try {
      updateUser(await _api.me());
    } on ApiException {
      // Keep the cached profile; the failing screen surfaces the error.
    }
  }

  /// Ends the session on this device, immediately.
  ///
  /// Local first, server second, and deliberately not the other way round.
  /// Awaiting the round-trip meant that a slow, unreachable or simply
  /// unresponsive server left the button looking dead for up to the receive
  /// timeout — the learner taps "sign out" and nothing whatsoever happens.
  ///
  /// Revoking the refresh tokens still matters, so it is still sent; it is
  /// just no longer allowed to hold the learner hostage. If it fails, this
  /// device has already forgotten its tokens, and the refresh token expires
  /// on its own.
  Future<void> signOut() async {
    await ref.read(tokenStoreProvider).clear();

    // The product tour is for a device that has never had an account on it.
    // Someone signing out is trying to reach the login form — usually to come
    // back as somebody else — and putting a slide show in front of them makes
    // them re-answer a question they answered when they installed the app.
    await ref.read(appPreferencesProvider).setOnboardingSeen(true);
    state = const SessionState(restoring: false);

    unawaited(_api.logout().catchError((Object _) {}));
  }

  /// Deletes the account on the server, then forgets it here (ADR-140).
  ///
  /// Throws the server's refusal (a wrong password, a staff account) so the
  /// confirmation dialog can say why and stay open. On success nothing of the
  /// account is left to sign out of: the tokens are dropped locally and no
  /// logout is sent, because its token now names nobody.
  Future<void> deleteAccount(String password) async {
    await _api.deleteAccount(password: password);
    await ref.read(tokenStoreProvider).clear();
    await ref.read(appPreferencesProvider).setOnboardingSeen(true);
    state = const SessionState(restoring: false);
  }

  /// The failure in the learner's language.
  ///
  /// "Wrong email or password" is the app talking to the learner, so it is said
  /// in the language they read the app in; the server's English sentence is the
  /// fallback for a code this app has not met (ADR-035).
  String _message(ApiException e) =>
      ref.read(stringsProvider).apiError(e.code, e.message);

  void clearError() => state = state.copyWith(clearError: true);
}

final sessionProvider =
    NotifierProvider<SessionController, SessionState>(SessionController.new);
