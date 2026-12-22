import 'dart:math';

import '../../core/api/wordos_api.dart';
import '../../core/models/models.dart';
import 'mock_admin.dart';
import 'mock_analytics.dart';
import 'mock_content.dart';
import 'levels/level_engine.dart';
import 'mock_dictionary.dart';
import 'placement/placement_engine.dart';
import 'placement/placement_item_bank.dart';

/// ⚠️ DISPOSABLE DEVELOPMENT COMPONENT — deleted in Phase 7.
///
/// This is a faithful *simulation* of the rules that the C# backend will own:
/// scheduling gaps, eligibility, per-skill independence, partial-failure
/// retention, maturity, active vocabulary and weekly review. It lives outside
/// `lib/features/**` on purpose: the app's feature layer must keep treating
/// these decisions as server-owned facts (rule R1).
class MockEngine {
  MockEngine({
    this.openEverySkillForNewAccounts = false,
    this.requireEmailVerification = false,
  }) {
    _seedData();
  }

  /// The server's `WordOs:RequireEmailVerification` (ADR-141). Off by default,
  /// as there: the flows that predate it run unchanged.
  /// Settable so a widget test can turn it on for the engine the app built.
  bool requireEmailVerification;

  /// A new account starts with a word waiting in every skill, so a demo can
  /// walk from sign-up straight into all five sessions — and their guided
  /// tours (ADR-128) — instead of waiting out four two-day gaps. The app's
  /// mock turns it on; tests leave it off and get an empty account, which is
  /// what the real server gives.
  final bool openEverySkillForNewAccounts;

  final Random _random = Random();
  final MockContentGenerator _content = MockContentGenerator();

  final Map<String, MockUser> _usersByEmail = {};
  final Map<String, MockUser> _usersById = {};
  final Map<String, String> _tokens = {}; // token → userId
  final Map<String, _MockSession> _sessions = {};
  final Map<String, _MockReview> _reviews = {};

  final MockAnalytics analytics = MockAnalytics();
  late final MockAdmin admin = MockAdmin(this, analytics);

  int _idCounter = 0;

  /// Development-only clock shift so the 2-day gaps can be demonstrated
  /// without waiting two days. Never exists in the real backend.
  Duration _clockOffset = Duration.zero;

  DateTime get now => DateTime.now().toUtc().add(_clockOffset);

  Duration get clockOffset => _clockOffset;

  void advanceClock(Duration by) => _clockOffset += by;

  void resetClock() => _clockOffset = Duration.zero;

  String _newId(String prefix) => '${prefix}_${++_idCounter}';

  // ── Configuration (rule R3: never hard-coded in feature code) ─────────────
  static const PublicConfig configuration = PublicConfig(
    skillIntervalDays: 2,
    minDailyTarget: 5,
    maxDailyTarget: 15,
    defaultDailyTarget: 10,
    skillsOrder: [
      SkillType.reading,
      SkillType.listening,
      SkillType.speaking,
      // Spelling before Writing (ADR-087): Writing is the one skill that asks
      // for the written word unaided, so it comes after the spelling of it is
      // no longer in question.
      SkillType.spelling,
      SkillType.writing,
    ],
    weeklyReviewPeriodDays: 7,
  );

  /// The CEFR level that content for [skill] should be generated at.
  ///
  /// Spelling carries no band of its own (ADR-008), so its clue difficulty —
  /// Arabic meaning vs. English definition, tiles vs. free typing — is derived
  /// from the learner's **Reading** level: whether an English definition is a
  /// usable clue is a reading-comprehension question, not a spelling one.
  CefrLevel _contentLevelFor(MockUser user, SkillType skill) {
    final own = user.levels[skill]?.userSelectedLevel;
    if (own != null) return own;
    return user.levels[SkillType.reading]?.userSelectedLevel ?? CefrLevel.b1;
  }

  /// The next skill a word still owes, in pipeline order — not the one after
  /// the skill it just passed.
  ///
  /// Mirrors `Word.NextPendingSkill` on the backend (ADR-087). Advancing by
  /// position breaks every word that was already in flight when the order
  /// changed: one standing on the old last skill passes it, the index says
  /// nothing follows, and the word matures without ever being asked the skill
  /// the new order put at the end.
  /// The language a session's own task instructions are given in, or null for
  /// the learner's.
  ///
  /// English on a Writing session from B1 up (ADR-088), mirroring the real
  /// backend, which derives the same answer from the same two stored facts.
  static String? _instructionLanguage(SkillType skill, CefrLevel level) =>
      skill == SkillType.writing && level.index >= CefrLevel.b1.index
          ? 'EN'
          : null;

  SkillType? _nextPendingSkill(MockWord word) {
    for (final skill in configuration.skillsOrder) {
      final state = word.skills[skill];
      if (state == null || state.status != SkillStatus.passed) return skill;
    }
    return null;
  }

  // ── Auth ──────────────────────────────────────────────────────────────────
  AuthResponse register(
    String email,
    String password,
    String displayName, {
    String? phoneCountryCode,
    String? phoneNumber,
  }) {
    final key = email.trim().toLowerCase();
    if (_usersByEmail.containsKey(key)) {
      throw const ApiException('EMAIL_TAKEN', 'This email is already registered.',
          statusCode: 409);
    }
    if (password.length < 6) {
      throw const ApiException(
          'WEAK_PASSWORD', 'Password must be at least 6 characters.',
          statusCode: 400);
    }

    // A number is required to create an account, exactly as the real server
    // requires it (ADR-054). Checked on the digits: "()-" is punctuation the
    // field permits and not a number.
    final digits = (phoneNumber ?? '').replaceAll(RegExp(r'[^0-9]'), '');
    final code = (phoneCountryCode ?? '').replaceAll(RegExp(r'[^0-9]'), '');
    if (digits.length < 6 || code.isEmpty) {
      throw const ApiException(
          'INVALID_PHONE', 'Enter a valid phone number.',
          statusCode: 400);
    }

    final user = MockUser(
      id: _newId('u'),
      email: key,
      password: password,
      displayName: displayName.trim().isEmpty ? 'Learner' : displayName.trim(),
      createdAt: now,
      phone: '+$code$digits',
    );
    _usersByEmail[key] = user;
    _usersById[user.id] = user;
    if (openEverySkillForNewAccounts) _seedEverySkill(user);
    if (requireEmailVerification) {
      user.stage = OnboardingStage.verifyEmail;
      _issueEmailCode(user);
    }
    return _authFor(user);
  }

  // ── Email verification (ADR-141) ──────────────────────────────────────────
  //
  // The server's rules, simulated: one code at a time, a cooldown between
  // sends, five guesses, an expiry, and nothing past the code until it is
  // entered.

  final Map<String, _MockEmailCode> _emailCodes = {};
  static const int _emailCodeExpiryMinutes = 30;
  static const int _emailCodeMaxAttempts = 5;
  static const int _emailCodeResendSeconds = 60;

  void _issueEmailCode(MockUser user) {
    final code = _random.nextInt(1000000).toString().padLeft(6, '0');
    _emailCodes[user.id] = _MockEmailCode(
      code: code,
      sentAt: now,
      expiresAt: now.add(const Duration(minutes: _emailCodeExpiryMinutes)),
    );
    // ignore: avoid_print
    print('[mock] email verification code for ${user.email}: $code');
  }

  /// The outstanding verification code for [email] — the mock's inbox, so a
  /// widget test can read it the way a learner would.
  String? outstandingEmailCodeFor(String email) =>
      _emailCodes[_usersByEmail[email.trim().toLowerCase()]?.id]?.code;

  UserProfile verifyEmail(MockUser user, String code) {
    if (user.stage != OnboardingStage.verifyEmail) return _profile(user);
    final stored = _emailCodes[user.id];
    if (stored == null ||
        stored.attempts >= _emailCodeMaxAttempts ||
        !stored.expiresAt.isAfter(now)) {
      throw const ApiException('EMAIL_CODE_EXPIRED',
          'That code has expired or was tried too many times.',
          statusCode: 400);
    }
    if (stored.code != code) {
      stored.attempts++;
      throw const ApiException('INVALID_EMAIL_CODE', 'That code is not right.',
          statusCode: 400);
    }
    _emailCodes.remove(user.id);
    user.stage = OnboardingStage.interests;
    return _profile(user);
  }

  int resendEmailCode(MockUser user) {
    if (user.stage != OnboardingStage.verifyEmail) {
      throw const ApiException('EMAIL_ALREADY_VERIFIED',
          'This email address is already verified.',
          statusCode: 409);
    }
    final last = _emailCodes[user.id];
    if (last != null &&
        now.difference(last.sentAt).inSeconds < _emailCodeResendSeconds) {
      throw const ApiException('RATE_LIMITED',
          'Wait a moment before asking for another code.',
          statusCode: 429);
    }
    _issueEmailCode(user);
    return _emailCodeResendSeconds;
  }

  // ── Account deletion (ADR-140) ────────────────────────────────────────────

  void deleteAccount(MockUser user, String password) {
    if (user.role != UserRole.user) {
      throw const ApiException('STAFF_ACCOUNT',
          'Staff accounts cannot be deleted from the app.',
          statusCode: 403);
    }
    if (user.password != password) {
      throw const ApiException('WRONG_PASSWORD', 'That password is not right.',
          statusCode: 400);
    }
    _usersByEmail.remove(user.email);
    _usersById.remove(user.id);
    _tokens.removeWhere((_, userId) => userId == user.id);
    _sessions.removeWhere((_, s) => s.userId == user.id);
    _reviews.removeWhere((_, r) => r.userId == user.id);
    _resetCodes.remove(user.id);
    _emailCodes.remove(user.id);
  }

  /// One word due in each skill, placed exactly as if it had walked the
  /// pipeline with its two-day gaps.
  void _seedEverySkill(MockUser user) {
    _seedWord(user, 'research', addedDaysAgo: 0, passed: const []);
    _seedWord(user, 'evidence', addedDaysAgo: 0, passed: const []);
    _seedWord(user, 'hardware', addedDaysAgo: 3, passed: [SkillType.reading]);
    _seedWord(user, 'interface', addedDaysAgo: 5, passed: [
      SkillType.reading,
      SkillType.listening,
    ]);
    _seedWord(user, 'software', addedDaysAgo: 7, passed: [
      SkillType.reading,
      SkillType.listening,
      SkillType.speaking,
    ]);
    _seedWord(user, 'environment', addedDaysAgo: 9, passed: [
      SkillType.reading,
      SkillType.listening,
      SkillType.speaking,
      SkillType.spelling,
    ]);
  }

  AuthResponse login(String email, String password) {
    final user = _usersByEmail[email.trim().toLowerCase()];
    if (user == null || user.password != password) {
      throw const ApiException('INVALID_CREDENTIALS', 'Wrong email or password.',
          statusCode: 401);
    }
    return _authFor(user);
  }

  // ── Forgotten password (ADR-078) ─────────────────────────────────────────
  //
  // A simulation of the server's rules, not a shortcut around them: the same
  // expiry, the same attempt cap, the same "asking again retires the old
  // code", and above all the same refusal to say whether an address exists.
  // The UI must be built against behaviour it will actually meet in
  // production (rule R1).

  final Map<String, _MockResetCode> _resetCodes = {};

  // Mirrors the server's WordOs:PasswordResetCodeExpiryMinutes and
  // PasswordResetMaxAttempts. Constants here and configuration there is the
  // right split: this file is a disposable simulation, and nothing tunes it.
  static const int _resetCodeExpiryMinutes = 15;
  static const int _resetCodeMaxAttempts = 5;

  /// Always returns normally — a registered address and an unknown one are
  /// indistinguishable from the caller's side, exactly as on the server.
  void requestPasswordReset(String email) {
    final user = _usersByEmail[email.trim().toLowerCase()];
    if (user == null) return;

    final code = _random.nextInt(1000000).toString().padLeft(6, '0');

    // Replaces whatever was outstanding, so three taps do not mean fifteen
    // guesses.
    _resetCodes[user.id] = _MockResetCode(
      code: code,
      expiresAt: now.add(const Duration(minutes: _resetCodeExpiryMinutes)),
    );

    // The mock's stand-in for an inbox. The real backend emails this; here it
    // goes to the developer's console, which is the only way to walk the flow
    // without a provider account.
    // ignore: avoid_print
    print('[mock] password reset code for ${user.email}: $code');
  }

  /// The outstanding code for [email], or null.
  ///
  /// A development affordance of the mock, like the console line above and the
  /// "skip 2 days" control: there is no such thing on the real backend, where
  /// the code exists only in the learner's inbox. It is what lets a widget test
  /// walk the flow the way a learner does.
  String? outstandingResetCodeFor(String email) {
    final user = _usersByEmail[email.trim().toLowerCase()];
    if (user == null) return null;
    final stored = _resetCodes[user.id];
    return stored == null || stored.used ? null : stored.code;
  }

  void resetPassword({
    required String email,
    required String code,
    required String newPassword,
  }) {
    if (newPassword.length < 8) {
      throw const ApiException(
          'WEAK_PASSWORD', 'Password must be at least 8 characters.',
          statusCode: 400);
    }

    final user = _usersByEmail[email.trim().toLowerCase()];
    final stored = user == null ? null : _resetCodes[user.id];
    const maxAttempts = _resetCodeMaxAttempts;

    // One answer for every way this can fail — wrong code, expired code,
    // exhausted code, unknown address. Anything else would let the screen be
    // used to discover who has an account.
    const refusal = ApiException(
      'INVALID_RESET_CODE',
      'That code is wrong or has expired.',
      statusCode: 400,
    );

    if (user == null || stored == null) throw refusal;

    if (stored.used ||
        stored.attempts >= maxAttempts ||
        !stored.expiresAt.isAfter(now)) {
      throw refusal;
    }

    if (stored.code != code) {
      stored.attempts++;
      throw refusal;
    }

    stored.used = true;
    user.password = newPassword;

    // Every existing session ends, as it does on the server.
    _tokens.removeWhere((_, userId) => userId == user.id);
  }

  AuthResponse _authFor(MockUser user) {
    final token = _newId('tok');
    _tokens[token] = user.id;
    analytics.recordSignIn(user.id, now);
    return AuthResponse(token: token, user: _profile(user));
  }

  // ── Owner/Admin ───────────────────────────────────────────────────────────
  //
  // Authorization lives in [MockAdmin], not in the UI: a normal user calling
  // these is refused with 403 exactly as the real backend must refuse them.

  AdminOverview adminOverview(MockUser caller, {int? days}) =>
      admin.overview(caller, _usersById.values.toList());

  AdminUserPage adminUsers(MockUser caller, {String? query, int? days}) =>
      admin.users(caller, _usersById.values.toList(),
          query: query, days: days, now: now);

  AdminUserDetail adminUserDetail(MockUser caller, String userId) =>
      admin.userDetail(caller, _usersById[userId]);

  /// Brings a learner's waiting skills forward (ADR-037).
  ///
  /// Mirrors the real endpoint: Owner-only, scheduled dates only, and nothing
  /// that already happened is touched.
  ScheduleAdvance adminAdvanceSchedule(
    MockUser caller,
    String userId, {
    int days = 2,
  }) {
    admin.requireOwner(caller);

    final learner = _usersById[userId];
    if (learner == null) {
      throw const ApiException('USER_NOT_FOUND', 'No such learner.',
          statusCode: 404);
    }

    final shift = days.clamp(1, 30);

    for (final word in learner.words) {
      for (final state in word.skills.values) {
        final at = state.availableAt;
        if (at != null) state.availableAt = at.subtract(Duration(days: shift));
      }
    }

    final dueNow = learner.words
        .expand((w) => w.skills.values)
        .where((s) =>
            s.availableAt != null && !s.availableAt!.isAfter(now))
        .length;

    return ScheduleAdvance(
      days: shift,
      wordsShifted: learner.words.length,
      skillsDueNow: dueNow,
    );
  }

  // ── Feedback (ADR-053) ─────────────────────────────────────────────────────
  //
  // Held in memory like everything else here: the mock is a simulation of the
  // C# rules and is deleted in Phase 7. What it has to reproduce is the shape —
  // a learner may write and never read, and only the Owner sees the list.

  final List<FeedbackMessage> _feedback = [];

  void sendFeedback(MockUser caller, String body) {
    final text = body.trim();
    if (text.isEmpty) {
      throw const ApiException(
          'EMPTY_FEEDBACK', 'Write something first.', statusCode: 400);
    }

    _feedback.add(FeedbackMessage(
      id: 'fb_${_feedback.length + 1}',
      body: text,
      handled: false,
      createdAt: now,
      senderId: caller.id,
      senderName: caller.displayName,
      senderEmail: caller.email,
      senderPhone: caller.phone,
      appVersion: 'mock',
      platform: 'mock',
    ));
  }

  FeedbackPage adminFeedback(MockUser caller, {bool? handledOnly}) {
    admin.requireOwner(caller);

    final rows = _feedback
        .where((m) => handledOnly == null || m.handled == handledOnly)
        .toList()
      // Unhandled first, newest first — the order the screen is for.
      ..sort((a, b) {
        if (a.handled != b.handled) return a.handled ? 1 : -1;
        return b.createdAt.compareTo(a.createdAt);
      });

    return FeedbackPage(
      items: rows,
      total: rows.length,
      unread: _feedback.where((m) => !m.handled).length,
      hasMore: false,
    );
  }

  void adminSetFeedbackHandled(MockUser caller, String id, bool handled) {
    admin.requireOwner(caller);

    final index = _feedback.indexWhere((m) => m.id == id);
    if (index < 0) {
      throw const ApiException('NOT_FOUND', 'That message does not exist.',
          statusCode: 404);
    }

    final old = _feedback[index];
    _feedback[index] = FeedbackMessage(
      id: old.id,
      body: old.body,
      handled: handled,
      createdAt: old.createdAt,
      senderId: old.senderId,
      senderName: old.senderName,
      senderEmail: old.senderEmail,
      senderPhone: old.senderPhone,
      appVersion: old.appVersion,
      platform: old.platform,
    );
  }

  AdminWordPage adminUserWords(
    MockUser caller,
    String userId, {
    WordState? state,
    String? query,
  }) =>
      admin.userWords(caller, _usersById[userId], state: state, query: query);

  /// The placement evidence the Owner sees (Part 3).
  ///
  /// Assembled here rather than in [MockAdmin] because only the engine can see
  /// both halves: the finished placement run and the learner's current levels.
  PlacementEvidence adminPlacementEvidence(MockUser caller, String userId) {
    admin.requireOwner(caller);
    final target = _usersById[userId];
    if (target == null) {
      throw const ApiException('NOT_FOUND', 'User not found.', statusCode: 404);
    }

    final run = _placement.completedFor(userId);
    final progress = configuration.skillsOrder
        .where((skill) => skill != SkillType.spelling)
        .map((skill) {
      final level = target.levels[skill]!;
      return PlacementProgressRow(
        skill: skill,
        // Where placement put them, read from the level history rather than
        // stored twice — the record is the source of truth.
        initialLevel: target.levelChanges
            .where((c) =>
                c.skill == skill && c.changeType == LevelChangeType.placement)
            .map((c) => c.next)
            .firstOrNull,
        currentLevel: level.systemAssessedLevel ?? level.userSelectedLevel,
        confidence: level.confidence,
        rollingAccuracy: level.rollingAccuracy,
      );
    }).toList();

    if (run == null) {
      return PlacementEvidence(
        completed: false,
        testVersion: PlacementEngine.currentTestVersion,
        fallbackScoredCount: 0,
        progress: progress,
        answers: const [],
      );
    }

    final answers = <PlacementEvidenceItem>[];
    for (final skill in configuration.skillsOrder) {
      for (final response in run.responsesFor(skill)) {
        final item = PlacementItemBank.byId(response.itemId);
        answers.add(PlacementEvidenceItem(
          itemId: response.itemId,
          skill: skill,
          domain: item?.skill.wire ?? skill.wire,
          level: item?.level ?? CefrLevel.b1,
          difficulty: response.difficulty,
          score: response.score,
          rawAnswer: run.rawAnswers[response.itemId],
          answeredAt: now,
        ));
      }
    }

    return PlacementEvidence(
      completed: true,
      testVersion: PlacementEngine.currentTestVersion,
      fallbackScoredCount: 0,
      progress: progress,
      answers: answers,
    );
  }

  AdminWordJourney adminWordJourney(MockUser caller, String wordId) {
    final owner = _usersById.values.firstWhere(
      // `allWords`: a deleted word is exactly the one an Owner wants the
      // journey of (ADR-071).
      (u) => u.allWords.any((w) => w.id == wordId),
      orElse: () => throw const ApiException('WORD_NOT_FOUND', 'Word not found.',
          statusCode: 404),
    );
    return admin.wordJourney(caller, owner, wordId);
  }

  void logout(String? token) {
    if (token != null) _tokens.remove(token);
  }

  MockUser requireUser(String? token) {
    final id = token == null ? null : _tokens[token];
    final user = id == null ? null : _usersById[id];
    if (user == null) {
      throw const ApiException('UNAUTHORIZED', 'Please sign in again.',
          statusCode: 401);
    }
    return user;
  }

  UserProfile _profile(MockUser user) => UserProfile(
        id: user.id,
        email: user.email,
        displayName: user.displayName,
        role: user.role,
        onboardingStage: user.stage,
        interests: List.unmodifiable(user.interests),
        skillLevels: configuration.skillsOrder
            .map((s) => user.levels[s]!)
            .toList(growable: false),
        createdAt: user.createdAt,
        spellingHints: SpellingHints(
          start: user.spellingHintStart,
          automaticStart: MockContentGenerator.hintStartFor(
              _contentLevelFor(user, SkillType.spelling)),
        ),
      );

  UserProfile profile(MockUser user) => _profile(user);

  // ── Onboarding ────────────────────────────────────────────────────────────
  static const List<InterestOption> interestOptions = [
    InterestOption(slug: 'technology', labelEn: 'Technology', labelAr: 'التقنية', emoji: '💻'),
    InterestOption(slug: 'programming', labelEn: 'Programming', labelAr: 'البرمجة', emoji: '⌨️'),
    InterestOption(slug: 'ai', labelEn: 'Artificial Intelligence', labelAr: 'الذكاء الاصطناعي', emoji: '🤖'),
    InterestOption(slug: 'football', labelEn: 'Football', labelAr: 'كرة القدم', emoji: '⚽'),
    InterestOption(slug: 'business', labelEn: 'Business', labelAr: 'الأعمال', emoji: '📈'),
    InterestOption(slug: 'entrepreneurship', labelEn: 'Entrepreneurship', labelAr: 'ريادة الأعمال', emoji: '🚀'),
    InterestOption(slug: 'economics', labelEn: 'Economics', labelAr: 'الاقتصاد', emoji: '💹'),
    InterestOption(slug: 'medicine', labelEn: 'Medicine', labelAr: 'الطب', emoji: '🩺'),
    InterestOption(slug: 'travel', labelEn: 'Travel', labelAr: 'السفر', emoji: '✈️'),
    InterestOption(slug: 'history', labelEn: 'History', labelAr: 'التاريخ', emoji: '🏛️'),
    InterestOption(slug: 'science', labelEn: 'Science', labelAr: 'العلوم', emoji: '🔬'),
  ];

  UserProfile saveInterests(MockUser user, List<String> interests) {
    if (user.stage == OnboardingStage.verifyEmail) {
      throw const ApiException('EMAIL_NOT_VERIFIED',
          'Verify your email address first.',
          statusCode: 409);
    }
    user.interests
      ..clear()
      ..addAll(interests);
    if (user.stage == OnboardingStage.interests) {
      user.stage = OnboardingStage.placement;
    }
    return _profile(user);
  }

  // ── Placement (adaptive — see docs/06-PLACEMENT-ALGORITHM.md) ─────────────

  final PlacementEngine _placement = PlacementEngine();

  PlacementStep startPlacement(MockUser user) =>
      _placement.start(_newId('pt'), user.id);

  PlacementStep answerPlacement(
    MockUser user,
    String sessionId,
    String itemId,
    String answer,
  ) {
    _requireOwnPlacement(user, sessionId);
    return _placement.answer(sessionId, itemId, answer);
  }

  PlacementResult completePlacement(MockUser user, String sessionId) {
    _requireOwnPlacement(user, sessionId);
    final result = _placement.complete(sessionId);

    for (final level in result.levels) {
      user.levels[level.skill] = level;
    }
    user.spellingDiagnostic = result.spelling;
    user.stage = OnboardingStage.complete;

    return PlacementResult(
      levels: result.levels,
      spelling: result.spelling,
      summary: result.hasLowConfidence
          ? 'These are your starting levels. A couple of them are still '
              'provisional — WordOS keeps measuring your real sessions and '
              'will settle them within your first two weeks.'
          : 'Your starting levels are set per skill. They are a starting '
              'point — WordOS keeps measuring your real performance and '
              'adjusts them over time.',
    );
  }

  void _requireOwnPlacement(MockUser user, String sessionId) {
    final run = _placement.runFor(sessionId);
    if (run == null || run.userId != user.id) {
      throw const ApiException(
        'PLACEMENT_NOT_FOUND',
        'This placement test has expired. Please start again.',
        statusCode: 404,
      );
    }
  }


  // ── Words ─────────────────────────────────────────────────────────────────
  /// With [user], each sense they already own carries `alreadyAdded`, on the
  /// same identity the add path refuses a duplicate on (ADR-136).
  List<WordCandidate> lookup(String query, {MockUser? user}) {
    final results = MockDictionary.lookup(query);
    if (user == null) return results;
    return [
      for (final c in results)
        user.words.any((w) =>
                w.text.toLowerCase() == c.text.toLowerCase() &&
                w.meaning == c.meaning)
            ? WordCandidate(
                text: c.text,
                meaning: c.meaning,
                definitionEn: c.definitionEn,
                partOfSpeech: c.partOfSpeech,
                suggestedLevel: c.suggestedLevel,
                isSpellingSuggestion: c.isSpellingSuggestion,
                senseId: c.senseId,
                alreadyAdded: true,
              )
            : c,
    ];
  }

  WordDefinition define(String word) => MockDictionary.define(word);

  Word addWord(MockUser user, WordCandidate candidate) {
    final text = candidate.text.trim();
    final meaning = candidate.meaning.trim();

    if (text.isEmpty || meaning.isEmpty) {
      throw const ApiException(
        'INVALID_WORD',
        'A word and its intended meaning are both required.',
        statusCode: 400,
      );
    }

    // The lexicon is the authority, not the request body. A client could post a
    // candidate it assembled itself, so the request is treated purely as a
    // lookup key and everything stored comes from the resolved row — a forged
    // meaning, level or definition cannot get in (ADR-012).
    final resolved = MockDictionary.resolve(
      text: text,
      meaning: meaning,
      senseId: candidate.senseId,
    );
    if (resolved == null) {
      throw const ApiException(
        'WORD_NOT_FOUND',
        'That word and meaning are not in the dictionary.',
        statusCode: 404,
      );
    }

    return _createWord(
      user,
      text: resolved.text,
      meaning: resolved.meaning,
      definitionEn: resolved.definitionEn,
      partOfSpeech: resolved.partOfSpeech,
      form: MockDictionary.formOf(candidate.senseId),
      level: resolved.suggestedLevel,
    );
  }

  /// Adds a word with a meaning the learner wrote themselves (ADR-072).
  ///
  /// The meaning is theirs, and so — when the dictionary has never heard of it
  /// — is the word (ADR-075). What the dictionary used to settle, the checker
  /// settles instead: is this English, what kind of word is it, how hard is it.
  Word addWordWithMeaning(
    MockUser user, {
    required String text,
    required String meaning,
  }) {
    final word = text.trim();
    final written = meaning.trim();

    if (word.isEmpty) {
      throw const ApiException(
        'BAD_WORD', 'Provide a word.', statusCode: 400);
    }
    if (written.isEmpty) {
      throw const ApiException(
        'INVALID_WORD', 'Write the meaning first.', statusCode: 400);
    }

    // Every skill marks answers against this string, so an English one makes
    // its own questions unanswerable — refused now rather than discovered two
    // days later in a session.
    if (!_arabic.hasMatch(written)) {
      throw const ApiException(
        'MEANING_NOT_ARABIC', 'Write the meaning in Arabic.', statusCode: 400);
    }

    final facts = MockDictionary.define(word);

    // The stand-in for the checker's *word* question (ADR-075). There is no
    // model here to ask whether a string is English, and the one honest
    // substitute is the shape of the string: letters, no digits, plausible
    // length. It refuses `asdfghjkl` the way a grader would not, and accepts
    // `flabbergast` the way the real checker does — which is enough to develop
    // both branches against without pretending to knowledge it has not got.
    if (facts.senses.isEmpty && !_looksLikeAWord(word)) {
      throw WordRejectedException(
        message: '"$word" لا تبدو كلمة إنجليزية. تحقّق من الإملاء.',
        statusCode: 409,
      );
    }

    // The stand-in for the meaning checker (ADR-074). It cannot judge Arabic —
    // there is no model here — so it does the one thing it honestly can: it
    // accepts any meaning the dictionary already lists for this word, and
    // rejects the rest with those meanings as suggestions.
    //
    // That is enough to exercise both paths the real one has: accepted and
    // rejected — and rejected is final (ADR-112). It is deliberately *not* a guess at Arabic
    // correctness, because a mock that pretended to judge language would teach
    // whoever develops against it that the checker is cleverer than it is.
    //
    // A word the dictionary does not have is skipped: there is no list of
    // meanings to compare against, so there is nothing to disagree with.
    if (facts.senses.isNotEmpty) {
      final known = facts.senses.map((s) => s.meaning.trim()).toList();
      if (!known.contains(written)) {
        throw MeaningRejectedException(
          message: 'المعنى "$written" ليس من معاني كلمة '
              '"${facts.senses.first.text}".',
          suggestions: known.take(3).toList(),
          statusCode: 409,
        );
      }
    }

    final base = facts.senses.firstOrNull;
    return _createWord(
      user,
      text: base?.text ?? word,
      meaning: written,
      // Empty for an unknown word, which every reader already handles: the
      // real service fills these from the checker, and a mock inventing an
      // English definition would be inventing the one thing it cannot know.
      definitionEn: base?.definitionEn ?? '',
      partOfSpeech: base?.partOfSpeech ?? '',
      form: null,
      level: base?.suggestedLevel ?? CefrLevel.b1,
      // Only an accepted meaning gets this far (ADR-112).
      checkOverridden: false,
    );
  }

  /// Whether a string is shaped like an English word.
  ///
  /// Not a dictionary and not pretending to be one — the real service asks a
  /// model. This exists so the mock has *some* line between `flabbergast` and
  /// `asdfghjkl`, and it draws it where a keyboard mash actually differs from a
  /// word: letters only, at least one vowel, and no long run of consonants.
  ///
  /// The consonant run is what does the work. `asdfghjkl` has a vowel — it
  /// starts with one — so "has a vowel" alone lets the commonest mash of all
  /// straight through, which is how this heuristic was first written and why
  /// this sentence is here.
  static bool _looksLikeAWord(String text) {
    final trimmed = text.trim().toLowerCase();
    if (trimmed.isEmpty || trimmed.length > 32) return false;
    if (!RegExp(r"^[a-z][a-z'-]*$").hasMatch(trimmed)) return false;
    if (!RegExp('[aeiouy]').hasMatch(trimmed)) return false;

    // Six, because English reaches five: `strengths` ends in `ngths`. A mock
    // that refuses a real word is worse than one that accepts a fake one, so
    // the threshold sits above the longest run a real word produces.
    if (RegExp('[^aeiouy-]{6,}').hasMatch(trimmed)) return false;

    // The other shape of a fake word, and the one the consonant rule misses:
    // `zzzznotaword` has vowels in all the right places. No English word
    // triples a letter — `committee` doubles, nothing trebles.
    return !RegExp(r'(.)\1\1').hasMatch(trimmed);
  }

  /// Adds a word with the meaning it carried **in this session's passage**
  /// (ADR-073).
  ///
  /// The meaning comes from the glossary this engine generated with the
  /// passage — never from the caller. The client says which session and which
  /// word; the answer to "what did it mean there" is the server's.
  Word addWordFromPassage(
    MockUser user, {
    required String sessionId,
    required String word,
  }) {
    final session = _requireSession(user, sessionId);
    final tapped = word.trim();

    final entry = session.snapshot?.content?.glossaryFor(tapped);
    if (entry == null || entry.meaning.trim().isEmpty) {
      // A name or a number: glossed by nothing, because it means nothing to
      // translate. The caller answers this by offering the dictionary instead.
      throw const ApiException(
        'NOT_IN_PASSAGE',
        'This passage has no meaning recorded for that word.',
        statusCode: 404,
      );
    }

    final facts = MockDictionary.define(tapped);
    if (facts.senses.isEmpty) {
      throw ApiException(
        'WORD_NOT_FOUND', "'$tapped' is not in the dictionary.",
        statusCode: 404);
    }

    final base = facts.senses.first;
    return _createWord(
      user,
      text: base.text,
      meaning: entry.meaning.trim(),
      definitionEn: base.definitionEn,
      // The glossary knows the word's role *in this sentence*, which the
      // commonest dictionary sense does not.
      partOfSpeech:
          entry.partOfSpeech.isEmpty ? base.partOfSpeech : entry.partOfSpeech,
      form: null,
      level: base.suggestedLevel,
    );
  }

  /// The daily reminders this learner's phone should raise (ADR-076).
  ///
  /// Mirrors the server: one per time of day for the next week, each carrying
  /// what will be true *at that moment* rather than what is true now. The
  /// per-day count is the whole point — a word two days off its next skill is
  /// not due on Tuesday and is due on Thursday, and a notification the phone
  /// fires offline can only say either if it was worked out in advance.
  ///
  /// The hours are constants here and configuration on the server. This engine
  /// is a disposable simulation deleted in Phase 7, and rule R3 is about the
  /// real service's tunables, not about a stand-in for it.
  List<DailyReminder> dailyReminders(MockUser user) {
    const morningHour = 8;
    const eveningHour = 20;
    const horizonDays = 7;

    final reminders = <DailyReminder>[];
    final today = now.toLocal();

    for (var day = 0; day < horizonDays; day++) {
      final date = DateTime(today.year, today.month, today.day + day);

      for (final (slot, hour) in [
        (ReminderSlot.morning, morningHour),
        (ReminderSlot.evening, eveningHour),
      ]) {
        final at = DateTime(date.year, date.month, date.day, hour);

        // A phone handed a past time fires it at once or drops it. Neither is
        // a reminder.
        if (!at.isAfter(today)) continue;

        final due = user.words
            .where((w) =>
                w.state == WordState.learning &&
                !(w.skills[w.currentSkill]?.availableAt ?? at).isAfter(at))
            .length;

        // Never having started and having nothing due are different things
        // to say to somebody, so they are different keys.
        final kind = user.words.isEmpty
            ? ReminderKind.noWords
            : due > 0
                ? ReminderKind.wordsDue
                : ReminderKind.nothingDue;

        final ripe = user.words
            .where((w) =>
                w.reviewPassedAt == null && !_ripensAt(w).isAfter(at))
            .length;

        final (message, count) = _reminderLine(
          user: user,
          kind: kind,
          due: due,
          ripe: ripe,
          morning: slot == ReminderSlot.morning,
          isToday: day == 0,
          index: reminders.length,
          announcedReview: reminders.any(
              (r) => r.message == ReminderMessage.reviewReady),
        );

        reminders.add(DailyReminder(
          slot: slot,
          date: date,
          hour: hour,
          minute: 0,
          kind: kind,
          count: count,
          message: message,
        ));
      }
    }

    return reminders;
  }

  /// Which of the twenty lines this reminder says (ADR-090).
  ///
  /// A compact stand-in for `ReminderComposer` on the real service, and it
  /// keeps the two properties that matter to anything built against it: no line
  /// repeats immediately, and nothing that looks backwards is ever scheduled
  /// beyond today — because the phone fires these with no network, and a fact
  /// about yesterday is a guess by Thursday.
  (ReminderMessage, int) _reminderLine({
    required MockUser user,
    required ReminderKind kind,
    required int due,
    required int ripe,
    required bool morning,
    required bool isToday,
    required int index,
    required bool announcedReview,
  }) {
    // The challenge opening outranks everything, and is said once.
    if (ripe > 0 && !announcedReview) {
      return (ReminderMessage.reviewReady, 0);
    }

    final options = <(ReminderMessage, int)>[];

    switch (kind) {
      case ReminderKind.noWords:
        options.addAll([
          (ReminderMessage.noWordsFirst, 0),
          (ReminderMessage.noWordsOneADay, 0),
        ]);
      case ReminderKind.wordsDue:
        if (isToday && user.lastWeeklyReviewAt != null) {
          options.add((ReminderMessage.wordsDueAfterGoodDay, 0));
        }
        final almost = user.words
            .where((w) =>
                w.state == WordState.learning &&
                w.currentSkill == configuration.skillsOrder.last)
            .length;
        if (almost > 0) {
          options.add((ReminderMessage.wordsDueAlmostActive, almost));
        }
        if (due == 1) options.add((ReminderMessage.wordsDueOne, 1));
        options.addAll([
          (
            morning
                ? ReminderMessage.wordsDueMorning
                : ReminderMessage.wordsDueEvening,
            0
          ),
          (ReminderMessage.wordsDueShortSession, 0),
          (ReminderMessage.wordsDueCount, due),
        ]);
      case ReminderKind.nothingDue:
        final active =
            user.words.where((w) => w.state == WordState.active).length;
        if (active > 0) {
          options.add((ReminderMessage.nothingDueActiveCount, active));
        }
        options.addAll([
          (ReminderMessage.nothingDueAddOne, 0),
          (ReminderMessage.nothingDueResting, user.words.length),
        ]);
    }

    return options[index % options.length];
  }

  /// Removes a word from the learner's vocabulary (ADR-071).
  ///
  /// A state change, not a removal from the list: the learner stops seeing it
  /// everywhere — `MockUser.words` filters it out — while the Owner's views,
  /// which read `allWords`, keep the whole journey.
  ///
  /// Idempotent, because a retried request must not become a failure.
  void deleteWord(MockUser user, String wordId) {
    final word = user.allWords.where((w) => w.id == wordId).firstOrNull;
    if (word == null) {
      throw const ApiException(
        'WORD_NOT_FOUND', 'Word not found.', statusCode: 404);
    }

    if (word.state == WordState.deleted) return;

    word.state = WordState.deleted;
    word.events.add(WordEvent(
      type: WordEventType.deleted,
      skill: null,
      createdAt: now,
    ));
  }

  /// Rewrites a word's Arabic meaning, leaving its journey alone (ADR-101).
  ///
  /// Mirrors `WordEndpoints.ChangeMeaningAsync`: the dictionary answers first
  /// because it is the only thing that can name the English word a meaning
  /// belongs to, and only a wording it has never seen goes to the checker.
  Word changeWordMeaning(
    MockUser user,
    String wordId, {
    required String meaning,
  }) {
    final word = user.words.where((w) => w.id == wordId).firstOrNull;
    if (word == null) {
      throw const ApiException(
        'WORD_NOT_FOUND', 'Word not found.', statusCode: 404);
    }

    final wanted = meaning.trim();
    if (wanted.isEmpty) {
      throw const ApiException(
        'BAD_MEANING', 'Write a meaning.', statusCode: 400);
    }

    // Opened the field and pressed save: nothing to check, nothing to record.
    if (wanted == word.meaning.trim()) return _wordModel(word);

    final matches = MockDictionary.byMeaning(wanted);
    final sameWord = matches
        .where((c) => c.text.toLowerCase() == word.text.toLowerCase())
        .firstOrNull;

    if (sameWord == null && matches.isNotEmpty) {
      throw MeaningIsAnotherWordException(
        message: '“$wanted” is the meaning of “${matches.first.text}”, '
            'not of “${word.text}”.',
        candidates: matches.take(3).toList(),
        statusCode: 409,
      );
    }

    if (sameWord == null) {
      // Every skill marks answers against this string, so an English one makes
      // its own questions unanswerable.
      if (!_arabic.hasMatch(wanted)) {
        throw const ApiException(
          'MEANING_NOT_ARABIC',
          'Write the meaning in Arabic.',
          statusCode: 400,
        );
      }

      // The stand-in for the checker (ADR-074), the same one `addWordWithMeaning`
      // uses: it cannot judge Arabic, so it accepts what the dictionary lists
      // for this word and rejects the rest. Since the wording is not listed for
      // *any* word here, a word the dictionary knows means this is a refusal,
      // and a final one (ADR-112).
      final known = MockDictionary.define(word.text).senses;
      if (known.isNotEmpty) {
        throw MeaningRejectedException(
          message: 'المعنى "$wanted" ليس من معاني كلمة "${word.text}".',
          suggestions:
              known.map((sense) => sense.meaning.trim()).take(3).toList(),
          statusCode: 409,
        );
      }

      word.checkOverridden = false;
    } else {
      word.definitionEn = sameWord.definitionEn;
      word.partOfSpeech = sameWord.partOfSpeech;
      word.checkOverridden = false;
    }

    // Everything else is deliberately untouched: state, current skill, every
    // skill's status, attempts and schedule, exposures, addedAt.
    word.meaning = sameWord?.meaning ?? wanted;
    word.events.add(WordEvent(
      type: WordEventType.meaningChanged,
      skill: null,
      createdAt: now,
    ));

    return _wordModel(word);
  }

  /// Swaps a word for the sense the learner actually meant (ADR-101).
  ///
  /// One call, because it is one decision: they must not end up holding both
  /// words, or neither. The new one starts from Reading with nothing passed.
  Word replaceWord(
    MockUser user,
    String wordId, {
    required String senseId,
  }) {
    final word = user.words.where((w) => w.id == wordId).firstOrNull;
    if (word == null) {
      throw const ApiException(
        'WORD_NOT_FOUND', 'Word not found.', statusCode: 404);
    }

    final candidate = MockDictionary.bySenseId(senseId);

    if (candidate == null) {
      throw const ApiException(
        'WORD_NOT_FOUND',
        'That word and meaning are not in the dictionary.',
        statusCode: 404,
      );
    }

    // Removed first, so the duplicate check inside `_createWord` sees the
    // vocabulary the learner is about to have rather than the one they had.
    deleteWord(user, wordId);

    return _createWord(
      user,
      text: candidate.text,
      meaning: candidate.meaning,
      definitionEn: candidate.definitionEn,
      partOfSpeech: candidate.partOfSpeech,
      form: MockDictionary.formOf(candidate.senseId),
      level: candidate.suggestedLevel,
    );
  }

  /// Anything Arabic at all. Not a spelling check — a language check.
  static final RegExp _arabic = RegExp(r'[\u0600-\u06FF]');

  /// The shared half of every add: refuse a duplicate, then open the pipeline.
  Word _createWord(
    MockUser user, {
    required String text,
    required String meaning,
    required String definitionEn,
    required String partOfSpeech,
    required String? form,
    required CefrLevel level,
    bool checkOverridden = false,
  }) {
    // Duplicate identity is **word + meaning** (one sense), not word alone:
    // `book = كتاب` and `book = يحجز` are two independent journeys, but adding
    // either of them twice is a duplicate (§19–20, `04-DATA-MODEL.md`).
    //
    // Reads `words`, not `allWords`: a word the learner deleted is one they may
    // add again, and it starts a genuinely new journey (ADR-071).
    final duplicate = user.words.any((w) =>
        w.text.toLowerCase() == text.toLowerCase() && w.meaning == meaning);
    if (duplicate) {
      throw const ApiException(
        'WORD_ALREADY_ADDED',
        'You have already added this word with this meaning.',
        statusCode: 409,
      );
    }

    final firstSkill = configuration.skillsOrder.first;
    final record = MockWord(
      id: _newId('w'),
      text: text,
      meaning: meaning,
      definitionEn: definitionEn,
      partOfSpeech: partOfSpeech,
      form: form,
      level: level,
      checkOverridden: checkOverridden,
      addedAt: now,
      currentSkill: firstSkill,
      skills: {
        for (final skill in configuration.skillsOrder)
          skill: MockSkillState(
            status: skill == firstSkill
                ? SkillStatus.available
                : SkillStatus.pending,
            availableAt: skill == firstSkill ? now : null,
          ),
      },
    );
    record.events.add(WordEvent(
      type: WordEventType.added,
      skill: null,
      createdAt: now,
    ));
    user.allWords.add(record);
    return _wordModel(record);
  }

  Word _wordModel(MockWord w) => Word(
        id: w.id,
        text: w.text,
        meaning: w.meaning,
        definitionEn: w.definitionEn,
        partOfSpeech: w.partOfSpeech,
        form: w.form,
        cefrLevel: w.level,
        state: w.state,
        currentSkill: w.currentSkill,
        addedAt: w.addedAt,
        nextEligibleAt: w.currentSkill == null
            ? null
            : w.skills[w.currentSkill]!.availableAt,
        exposureCount: w.exposureCount,
        skills: configuration.skillsOrder
            .map(
              (skill) => WordSkillState(
                skill: skill,
                status: _effectiveStatus(w.skills[skill]!),
                availableAt: w.skills[skill]!.availableAt,
                attempts: w.skills[skill]!.attempts,
              ),
            )
            .toList(),
      );

  /// A `PENDING` skill becomes `AVAILABLE` the moment its scheduled date passes
  /// — the client is told the effective state, never the raw one.
  SkillStatus _effectiveStatus(MockSkillState state) {
    if (state.status == SkillStatus.pending &&
        state.availableAt != null &&
        !state.availableAt!.isAfter(now)) {
      return SkillStatus.available;
    }
    return state.status;
  }

  WordPage words(
    MockUser user,
    WordState? state, {
    SkillType? skill,
    String? query,
    int page = 0,
    int? pageSize,
    int? offset,
  }) {
    final term = (query ?? '').trim().toLowerCase();
    final items = user.words
        .where((w) => state == null || w.state == state)
        .where((w) =>
            skill == null ||
            (w.state == WordState.learning && w.currentSkill == skill))
        .where((w) =>
            term.isEmpty ||
            w.text.toLowerCase().contains(term) ||
            w.meaning.contains(term))
        .toList()
      ..sort((a, b) => b.addedAt.compareTo(a.addedAt));
    // Paged the way the server pages: 50 by default, never more than 100,
    // and an offset in place of the page number when one is given.
    final size = pageSize == null || pageSize <= 0 ? 50 : min(pageSize, 100);
    final start = min(max(0, offset ?? page * size), items.length);
    final end = min(start + size, items.length);
    return WordPage(
      items: items.sublist(start, end).map(_wordModel).toList(),
      total: items.length,
      page: page,
      hasMore: start + size < items.length,
    );
  }

  WordDetail wordDetail(MockUser user, String wordId) {
    final w = user.words.firstWhere(
      (w) => w.id == wordId,
      orElse: () => throw const ApiException('NOT_FOUND', 'Word not found.',
          statusCode: 404),
    );
    return WordDetail(word: _wordModel(w), events: List.of(w.events));
  }

  // ── Eligibility & hub ─────────────────────────────────────────────────────
  bool _isEligible(MockWord w, SkillType skill) {
    if (w.state != WordState.learning) return false;
    if (w.currentSkill != skill) return false;
    final state = w.skills[skill]!;
    if (state.status == SkillStatus.passed) return false;
    final at = state.availableAt;
    return at == null || !at.isAfter(now);
  }

  List<MockWord> _eligibleWords(MockUser user, SkillType skill) {
    final due = user.words.where((w) => _isEligible(w, skill)).toList();
    // Priority: the longest-overdue first, then the oldest word. Newly eligible
    // words must never be starved (MVP Core part 2 §17).
    due.sort((a, b) {
      final aAt = a.skills[skill]!.availableAt ?? a.addedAt;
      final bAt = b.skills[skill]!.availableAt ?? b.addedAt;
      final cmp = aAt.compareTo(bAt);
      return cmp != 0 ? cmp : a.addedAt.compareTo(b.addedAt);
    });
    return due;
  }

  HubState hub(MockUser user) {
    final today = now;
    final addedToday = user.words
        .where((w) =>
            w.addedAt.year == today.year &&
            w.addedAt.month == today.month &&
            w.addedAt.day == today.day)
        .length;

    final cards = <SkillCard>[];
    for (final skill in configuration.skillsOrder) {
      final due = _eligibleWords(user, skill);
      final upcoming = user.words
          .where((w) =>
              w.state == WordState.learning &&
              w.currentSkill == skill &&
              (w.skills[skill]!.availableAt?.isAfter(now) ?? false))
          .map((w) => w.skills[skill]!.availableAt!)
          .toList()
        ..sort();
      cards.add(
        SkillCard(
          skill: skill,
          availability: due.isEmpty
              ? SkillAvailability.empty
              : SkillAvailability.available,
          dueWordCount: due.length,
          sessionWordCount:
              min(due.length, user.levels[skill]!.dailyTargetWords),
          level: user.levels[skill]!.userSelectedLevel,
          nextDueAt: upcoming.isEmpty ? null : upcoming.first,
        ),
      );
    }

    // Ripeness alone decides now (ADR-089): a word that has had its week and
    // has not been asked about. The old rule — "a week since your last review"
    // — locked out a learner who reviewed on Monday and added ten words on
    // Tuesday, and let one through who had nothing ripe at all.
    final ripe = _ripeForReview(user);
    final periodWords = ripe.take(reviewMaxWords).toList();
    final reviewReady = periodWords.isNotEmpty;

    return HubState(
      dailyProgress: DailyProgress(
        wordsAddedToday: addedToday,
        dailyTarget: user.levels[configuration.skillsOrder.first]!.dailyTargetWords,
      ),
      skills: cards,
      weeklyReview: WeeklyReviewStatus(
        available: reviewReady,
        wordCount: periodWords.length,
        periodStart: periodWords.isEmpty
            ? now.subtract(
                Duration(days: configuration.weeklyReviewPeriodDays))
            : periodWords.first.addedAt,
        // The date the first words ripen, so a learner in their first week is
        // told *when* rather than only that they cannot start.
        nextAvailableAt: reviewReady ? null : _reviewOpensAt(user),
        wordsWaitingAfterThis:
            (ripe.length - periodWords.length).clamp(0, ripe.length),
        practiceAvailable: !reviewReady && _practiceWords(user).isNotEmpty,
        practiceWordCount: reviewReady ? 0 : _practiceWords(user).length,
      ),
      vocabulary: VocabularyCounts(
        learning:
            user.words.where((w) => w.state == WordState.learning).length,
        active: user.words.where((w) => w.state == WordState.active).length,
        archived: user.words.where((w) => w.state == WordState.archived).length,
      ),
    );
  }

  // ── Daily Mission (ADR-145) ───────────────────────────────────────────────
  //
  // Enough of `DailyMissionService` to drive the screens: the same four kinds
  // of day, worked out afresh on each read from the word events. The choosing
  // itself — scores, cooldowns, the week's boundaries — is the server's, and is
  // tested there.
  static bool _sameDay(DateTime a, DateTime b) =>
      a.year == b.year && a.month == b.month && a.day == b.day;

  bool _judgedToday(MockWord w, SkillType skill) => w.events.any((e) =>
      e.skill == skill &&
      (e.type == WordEventType.skillPassed ||
          e.type == WordEventType.skillFailed) &&
      _sameDay(e.createdAt, now));

  int _misses(MockWord w) =>
      w.events.where((e) => e.type == WordEventType.skillFailed).length;

  List<MockWord> _hardWords(MockUser user) {
    final hard = [
      for (final w in user.words)
        if (w.state != WordState.archived &&
            _misses(w) > 0 &&
            (w.reinforcedAt == null ||
                _sameDay(w.reinforcedAt!, now) ||
                now.difference(w.reinforcedAt!).inDays >= 7))
          w,
    ]..sort((a, b) => _misses(b).compareTo(_misses(a)));
    return hard.take(10).toList();
  }

  List<MockWord> _weekWords(MockUser user) => [
        for (final w in user.words)
          if (now.difference(w.addedAt).inDays < 7) w,
      ];

  MissionWord _missionWord(MockWord w, {bool done = false, int? misses}) =>
      MissionWord(
        wordId: w.id,
        text: w.text,
        meaning: w.meaning,
        completed: done,
        active: w.state == WordState.active,
        incorrectAttempts: misses,
      );

  static MissionProgress _progress(Iterable<MissionWord> words,
      {int extra = 0, int extraDone = 0}) {
    final total = words.length + extra;
    final done = words.where((w) => w.completed).length + extraDone;
    return MissionProgress(
      total: total,
      completed: done,
      remaining: total - done,
      percentage: total == 0 ? 0 : done * 100 ~/ total,
    );
  }

  DailyMission dailyMission(MockUser user) {
    if (now.weekday == DateTime.friday) {
      final week = _weekWords(user);
      if (week.isNotEmpty) {
        final watched =
            user.filmWatchedAt != null && _sameDay(user.filmWatchedAt!, now);
        final reviewed =
            user.filmReviewedAt != null && _sameDay(user.filmReviewedAt!, now);
        final words = [for (final w in week) _missionWord(w, done: reviewed)];
        final progress =
            _progress(words, extra: 1, extraDone: watched ? 1 : 0);
        return DailyMission(
          enabled: true,
          missionId: 'mock-mission',
          date: now,
          kind: MissionKind.weeklyFilm,
          completed: progress.remaining == 0,
          progress: progress,
          film: MissionFilm(
            state: FilmState.ready,
            title: 'The Lost Garden Key',
            watched: watched,
            review: reviewed
                ? MissionStepStatus.completed
                : watched
                    ? MissionStepStatus.available
                    : MissionStepStatus.locked,
            words: words,
          ),
        );
      }
    } else {
      final skills = <MissionSkill>[];
      for (final skill in configuration.skillsOrder) {
        final done = [
          for (final w in user.words)
            if (_judgedToday(w, skill)) w,
        ];
        final due = _eligibleWords(user, skill);
        final target = max(0, user.levels[skill]!.dailyTargetWords - done.length);
        final today = due.take(target).toList();
        if (done.isEmpty && today.isEmpty) continue;
        skills.add(MissionSkill(
          skill: skill,
          status: today.isEmpty
              ? MissionStepStatus.completed
              : done.isEmpty
                  ? MissionStepStatus.available
                  : MissionStepStatus.inProgress,
          total: done.length + today.length,
          completed: done.length,
          remaining: today.length,
          waitingAfterThis: due.length - today.length,
          words: [
            for (final w in done) _missionWord(w, done: true),
            for (final w in today) _missionWord(w),
          ],
        ));
      }
      if (skills.isNotEmpty) {
        final progress = _progress(skills.expand((c) => c.words));
        final next =
            skills.where((c) => c.remaining > 0).firstOrNull;
        return DailyMission(
          enabled: true,
          missionId: 'mock-mission',
          date: now,
          kind: MissionKind.coreSkillDuties,
          completed: progress.remaining == 0,
          progress: progress,
          skills: skills,
          recommended: next == null
              ? null
              : MissionSuggestion(skill: next.skill, wordCount: next.remaining),
        );
      }
    }

    final hard = _hardWords(user);
    final friday = now.weekday == DateTime.friday;
    if (hard.isEmpty) {
      return DailyMission(
        enabled: true,
        date: now,
        notice: friday
            ? 'NO_WEEKLY_WORDS'
            : user.words.isEmpty
                ? 'NO_WORDS'
                : 'NOTHING_DIFFICULT',
      );
    }

    final words = [
      for (final w in hard)
        _missionWord(w, done: w.reinforcedAt != null, misses: _misses(w)),
    ];
    final progress = _progress(words);
    return DailyMission(
      enabled: true,
      missionId: 'mock-mission',
      date: now,
      kind: MissionKind.reinforcement,
      notice: friday ? 'NO_WEEKLY_WORDS' : 'NO_DUTIES',
      completed: progress.remaining == 0,
      progress: progress,
      reinforcement: MissionReinforcement(
        words: words,
        modes: [
          for (final mode in ReinforcementMode.values)
            MissionMode(
              mode: mode,
              status: progress.remaining == 0 && user.reinforcedBy == mode
                  ? MissionStepStatus.completed
                  : MissionStepStatus.available,
            ),
        ],
      ),
    );
  }

  ReinforcementStart startReinforcement(MockUser user, ReinforcementMode mode) {
    final words = _hardWords(user);
    if (words.isEmpty) {
      throw const ApiException('NO_REINFORCEMENT_TODAY',
          "Today's mission is not a vocabulary review.",
          statusCode: 409);
    }
    if (mode == ReinforcementMode.multipleChoice) {
      final session = _missionReview(user, words);
      _reviews[session.id]!.finishes = () => _reinforced(user, words, mode);
      return ReinforcementStart(review: session);
    }
    final skill = mode == ReinforcementMode.reading
        ? SkillType.reading
        : SkillType.listening;
    final session = startSession(user, skill, practice: true);
    _sessions[session.id]?.finishes = () => _reinforced(user, words, mode);
    return ReinforcementStart(session: session);
  }

  /// Recorded apart from everything the pipeline reads: no state, no
  /// schedule, no exposure.
  void _reinforced(MockUser user, List<MockWord> words, ReinforcementMode mode) {
    user.reinforcedBy = mode;
    for (final w in words) {
      w.reinforcedAt = now;
    }
  }

  WeeklyReviewSession _missionReview(MockUser user, List<MockWord> words) {
    final meanings = words.map((w) => w.meaning).toList();
    final review = _MockReview(
      id: _newId('mr'),
      userId: user.id,
      periodStart: now,
      totalWords: words.length,
      isPractice: true,
    );
    for (final w in words) {
      final item = _content.buildReviewItem(
        wordId: w.id,
        text: w.text,
        meaning: w.meaning,
        otherMeanings: meanings.where((m) => m != w.meaning).toList(),
      );
      review.queue.add(item);
      review.correct[item.id] =
          w.meaning.trim().isEmpty ? '—' : w.meaning.trim();
      review.wordIds.add(w.id);
    }
    _reviews[review.id] = review;
    return WeeklyReviewSession(
      id: review.id,
      periodStart: review.periodStart,
      totalWords: review.totalWords,
      queue: List.of(review.queue),
      isPractice: true,
    );
  }

  void reportFilm(MockUser user, {required bool watched}) {
    if (watched) user.filmWatchedAt = now;
  }

  WeeklyReviewSession startFilmReview(MockUser user) {
    if (user.filmWatchedAt == null) {
      throw const ApiException('FILM_NOT_WATCHED',
          'Watch the film first; the questions are about it.',
          statusCode: 409);
    }
    final session = _missionReview(user, _weekWords(user));
    final review = _reviews[session.id]!;
    const story = ReviewItem(
      id: 'mock-story',
      wordId: null,
      kind: ReviewQuestionKind.story,
      prompt: 'What were they looking for?',
      options: ['A lost key', 'A new car', 'A train ticket', 'A cat'],
    );
    review.queue.insert(0, story);
    review.correct[story.id] = 'A lost key';
    review.finishes = () => user.filmReviewedAt = now;
    return WeeklyReviewSession(
      id: session.id,
      periodStart: session.periodStart,
      totalWords: session.totalWords + 1,
      queue: List.of(review.queue),
      isPractice: true,
    );
  }

  // ── Sessions ──────────────────────────────────────────────────────────────
  SkillSession startSession(
    MockUser user,
    SkillType skill, {
    bool practice = false,
  }) {
    // An unfinished session for this skill is resumed, not replaced — the same
    // rule the real backend applies. Starting a second one would strand the
    // answers already given in a session nothing points at any more, which is
    // exactly what a learner tapping the skill twice would produce.
    for (final open in _sessions.values) {
      if (open.userId == user.id &&
          open.skill == skill &&
          open.snapshot != null) {
        return open.snapshot!;
      }
    }

    final target = user.levels[skill]!.dailyTargetWords;
    final due = _eligibleWords(user, skill).take(target).toList();

    // A session with no vocabulary attached, for the days when nothing is due
    // (Part 2 §5). Only the two skills that mean anything without words.
    final isPractice = practice &&
        (skill == SkillType.reading || skill == SkillType.listening);

    if (due.isEmpty && !isPractice) {
      throw const ApiException(
        'NO_WORDS_DUE',
        'No words are due for this skill yet.',
        statusCode: 409,
      );
    }

    final targetWords = due
        .map((w) => SessionTargetWord(
              wordId: w.id,
              text: w.text,
              meaning: w.meaning,
            ))
        .toList();
    final definitions = due.map((w) => w.definitionEn).toList();
    final level = _contentLevelFor(user, skill);

    final GeneratedSession generated;
    ConversationSetup? conversation;
    switch (skill) {
      case SkillType.reading:
        generated = _content.buildComprehension(
          words: targetWords,
          definitions: definitions,
          interests: user.interests,
          listening: false,
          level: level,
        );
      case SkillType.listening:
        generated = _content.buildComprehension(
          words: targetWords,
          definitions: definitions,
          interests: user.interests,
          listening: true,
          level: level,
        );
      case SkillType.writing:
        generated = _content.buildWriting(
          words: targetWords,
          interests: user.interests,
        );
      case SkillType.spelling:
        generated = _content.buildSpelling(
          words: targetWords,
          definitions: definitions,
          level: level,
          start: user.spellingHintStart,
        );
      case SkillType.speaking:
        generated = GeneratedSession(
          content: null,
          items: const [],
          correctAnswers: const {},
        );
        conversation = _content.buildConversation(
          words: targetWords,
          interests: user.interests,
          learnerName: user.displayName,
        );
    }

    final session = _MockSession(
      id: _newId('s'),
      userId: user.id,
      skill: skill,
      level: level,
      wordIds: due.map((w) => w.id).toList(),
      correctAnswers: generated.correctAnswers,
      startedAt: now,
      targetWords: targetWords,
      isPractice: isPractice,
    );
    _sessions[session.id] = session;
    for (final item in generated.items) {
      session.register(item);
    }

    for (final w in due) {
      w.events.add(WordEvent(
        type: WordEventType.skillStarted,
        skill: skill,
        createdAt: now,
      ));
    }

    return session.snapshot = SkillSession(
      id: session.id,
      skill: skill,
      levelUsed: level,
      instructionLanguage: _instructionLanguage(skill, level),
      content: generated.content,
      targetWords: targetWords,
      items: generated.items,
      conversation: conversation,
      isPractice: isPractice,
      progress: session.progress,
      // The words this conversation is about, each with four meanings —
      // checked before the talking starts (§1–§3). Empty for every other
      // skill, and for a conversation with no words.
      warmup: skill != SkillType.speaking
          ? const []
          : [
              for (final word in targetWords)
                WarmupWord(
                  wordId: word.wordId,
                  text: word.text,
                  options: _content
                      .buildReviewItem(
                        wordId: word.wordId,
                        text: word.text,
                        meaning: word.meaning,
                        otherMeanings: targetWords
                            .map((w) => w.meaning)
                            .where((m) => m != word.meaning)
                            .toList(),
                      )
                      .options,
                ),
            ],
    );
  }

  /// Replays a session as it stands, the way the backend's `GET /sessions/{id}`
  /// does — the content is stored, never regenerated, so resuming shows the
  /// same passage and the queue position the learner left off at.
  /// Re-tells a session's passage at another level.
  ///
  /// The mock cannot rewrite prose, so it regenerates at the new level and
  /// says so — enough for the widget tests to drive the flow. Whether the
  /// re-telling is genuinely the *same* story is a property of the real
  /// generator, and is checked against it.
  SkillSession changeSessionLevel(
    MockUser user,
    String sessionId,
    CefrLevel level,
  ) {
    final session = _requireSession(user, sessionId);
    final snapshot = session.snapshot;

    if (snapshot == null) {
      throw const ApiException('SESSION_NOT_FOUND', 'Session not found.',
          statusCode: 404);
    }

    if (snapshot.skill == SkillType.spelling) {
      throw const ApiException(
        'LEVEL_NOT_ADJUSTABLE',
        'This session has no level to change.',
        statusCode: 400,
      );
    }

    // The level the learner picks here is their level for this skill from now
    // on — the same write-through the real backend performs, so Settings shows
    // it the moment they look (ADR-030, ADR-038).
    updateSkillLevel(user, snapshot.skill, level);

    // Speaking and Writing have no passage to re-tell: the level is an input to
    // what happens next, so nothing is regenerated and nothing the learner has
    // already done is disturbed.
    if (snapshot.skill == SkillType.speaking ||
        snapshot.skill == SkillType.writing) {
      return session.snapshot = SkillSession(
        id: snapshot.id,
        skill: snapshot.skill,
        levelUsed: level,
        instructionLanguage: _instructionLanguage(snapshot.skill, level),
        content: snapshot.content,
        targetWords: snapshot.targetWords,
        items: snapshot.items,
        conversation: snapshot.conversation,
        progress: session.progress,
      );
    }

    if (session.attempts.values.any((a) => a > 0)) {
      throw const ApiException(
        'SESSION_STARTED',
        'The level cannot change once the questions have begun.',
        statusCode: 409,
      );
    }

    // A word the learner deleted while this session was open is simply not
    // described to the generator. `firstWhere` used to throw here, which turned
    // a deletion into a crash in the middle of somebody's reading (ADR-071).
    final definitions = [
      for (final w in snapshot.targetWords)
        if (user.words.where((x) => x.id == w.wordId).firstOrNull
            case final word?)
          word.definitionEn,
    ];

    final generated = _content.buildComprehension(
      words: snapshot.targetWords,
      definitions: definitions,
      interests: user.interests,
      listening: snapshot.skill == SkillType.listening,
      // The band they are moving *to*: re-telling regenerates the questions,
      // so the options move with the text (ADR-088).
      level: level,
    );

    session.replaceItems(generated.items, generated.correctAnswers);

    return session.snapshot = SkillSession(
      id: snapshot.id,
      skill: snapshot.skill,
      levelUsed: level,
      instructionLanguage: _instructionLanguage(snapshot.skill, level),
      content: generated.content,
      targetWords: snapshot.targetWords,
      items: generated.items,
      conversation: null,
      progress: session.progress,
    );
  }

  /// Marks one warm-up answer. Records nothing, exactly as the real one does.
  WarmupResult answerWarmup(
    MockUser user,
    String sessionId,
    String wordId,
    String answer,
  ) {
    _requireSession(user, sessionId);

    final word = user.words.firstWhere(
      (w) => w.id == wordId,
      orElse: () => throw const ApiException(
          'WORD_NOT_FOUND', 'Word not found.', statusCode: 404),
    );

    return WarmupResult(
      wordId: wordId,
      isCorrect: answer.trim() == word.meaning.trim(),
      correctAnswer: word.meaning,
    );
  }

  /// The answer key for one item — the mock's equivalent of reading
  /// `session_items.correct_answer` out of the database.
  ///
  /// Never sent to the client: an option list that carried its own answer would
  /// be a session anyone could pass with the developer tools open. It is here
  /// for tests and for the Developer Dashboard, which are the two callers that
  /// stand *behind* the server rather than in front of it.
  ///
  /// It earns its place now that the correct option is no longer always the
  /// word's Arabic meaning (ADR-088): a test that hard-codes `word.meaning`
  /// silently stops answering correctly the moment the learner's band changes,
  /// and what it reports is a broken pipeline rather than a stale assumption.
  String? correctAnswerFor(MockUser user, String sessionId, String itemId) =>
      _requireSession(user, sessionId).correctAnswers[itemId];

  SkillSession resumeSession(MockUser user, String sessionId) {
    final session = _requireSession(user, sessionId);
    final snapshot = session.snapshot;
    if (snapshot == null) {
      throw const ApiException('SESSION_NOT_FOUND', 'Session not found.',
          statusCode: 404);
    }
    return SkillSession(
      id: snapshot.id,
      skill: snapshot.skill,
      levelUsed: snapshot.levelUsed,
      instructionLanguage: snapshot.instructionLanguage,
      content: snapshot.content,
      targetWords: snapshot.targetWords,
      items: snapshot.items,
      conversation: snapshot.conversation,
      progress: session.progress,
    );
  }

  _MockSession _requireSession(MockUser user, String sessionId) {
    final session = _sessions[sessionId];
    if (session == null || session.userId != user.id) {
      throw const ApiException('SESSION_NOT_FOUND', 'Session not found.',
          statusCode: 404);
    }
    return session;
  }

  AnswerResult submitAnswer(
    MockUser user,
    String sessionId,
    String itemId,
    String answer,
  ) {
    final session = _requireSession(user, sessionId);
    final correct = session.correctAnswers[itemId];
    if (correct == null) {
      throw const ApiException('ITEM_NOT_FOUND', 'Question not found.',
          statusCode: 404);
    }
    if (session.currentItemId != itemId) {
      // A retry after a dropped connection, or a client out of step. Rejecting
      // keeps the attempt counters honest.
      throw const ApiException(
        'ITEM_NOT_CURRENT',
        'That question is no longer the active one.',
        statusCode: 409,
      );
    }

    // Spelling is judged case-insensitively and without regard to spacing —
    // "alarm clock" and "alarmclock" are the same spelling, and the exercise is
    // the letters (ADR-042). Meaning questions are exact matches against the
    // option the backend itself issued.
    String despaced(String text) =>
        text.toLowerCase().replaceAll(RegExp(r'\s+'), '');

    final isCorrect = session.skill == SkillType.spelling
        ? despaced(answer) == despaced(correct)
        : answer == correct;

    final requeued = session.recordAttempt(
      itemId: itemId,
      isCorrect: isCorrect,
      // A comprehension question is asked once; only the word comes back.
      repeatable: session.typeOf(itemId) != SessionItemType.comprehension,
    );
    final wordId = session.wordIdForItem(itemId);

    return AnswerResult(
      itemId: itemId,
      isCorrect: isCorrect,
      correctAnswer: correct,
      wordId: wordId,
      explanation: _explanationFor(user, session, itemId, correct),
      requeued: requeued,
      attemptNumber: session.attemptsFor(itemId),
      progress: session.progress,
    );
  }

  /// A short teaching note shown after every attempt, right or wrong, so the
  /// learner leaves the item knowing *why* (demo review §28).
  String? _explanationFor(
    MockUser user,
    _MockSession session,
    String itemId,
    String correct,
  ) {
    final wordId = session.wordIdForItem(itemId);
    if (wordId == null) return null;
    final word = user.words.where((w) => w.id == wordId).firstOrNull;
    if (word == null) return null;

    if (session.skill == SkillType.spelling) {
      return '"${word.text}" — ${word.meaning}. ${word.definitionEn}';
    }
    return '"${word.text}" means $correct. ${word.definitionEn}';
  }

  WritingEvaluation submitWriting(
    MockUser user,
    String sessionId,
    String itemId,
    String sentence,
  ) {
    final session = _requireSession(user, sessionId);
    final word = session.correctAnswers[itemId];
    if (word == null) {
      throw const ApiException('ITEM_NOT_FOUND', 'Task not found.',
          statusCode: 404);
    }
    if (session.currentItemId != itemId) {
      throw const ApiException(
        'ITEM_NOT_CURRENT',
        'That task is no longer the active one.',
        statusCode: 409,
      );
    }

    final evaluation = _evaluateWriting(word: word, sentence: sentence);
    final requeued = session.recordAttempt(
      itemId: itemId,
      isCorrect: evaluation.passed,
    );
    session.writingSentences[itemId] = sentence;

    return WritingEvaluation(
      itemId: itemId,
      passed: evaluation.passed,
      usedWord: evaluation.usedWord,
      meaningCorrect: evaluation.meaningCorrect,
      usageCorrect: evaluation.usageCorrect,
      understandable: evaluation.understandable,
      grammarNote: evaluation.grammarNote,
      feedback: evaluation.feedback,
      suggestion: evaluation.suggestion,
      requeued: requeued,
      attemptNumber: session.attemptsFor(itemId),
      progress: session.progress,
    );
  }

  /// Stand-in for the AI writing evaluator (Phase 6).
  ///
  /// It scores the dimensions the documents name — did they use the word, is
  /// the usage right, is the sentence understandable — and returns feedback
  /// that teaches rather than only reporting pass or fail
  /// (`MVP Core.txt` §32, demo review §44).
  _WritingVerdict _evaluateWriting({
    required String word,
    required String sentence,
  }) {
    final trimmed = sentence.trim();
    final normalized = trimmed.toLowerCase();
    final target = word.toLowerCase();

    // Accept simple inflections so a correct sentence is not failed on
    // morphology: allocate / allocated / allocating / allocates.
    final stem = target.endsWith('e')
        ? target.substring(0, target.length - 1)
        : target;
    final usedWord = normalized.contains(target) ||
        RegExp('\\b${RegExp.escape(stem)}(e?[sd]|ing)\\b')
            .hasMatch(normalized);

    final words =
        trimmed.split(RegExp(r'\s+')).where((w) => w.isNotEmpty).toList();
    final understandable = words.length >= 4;

    // A verb or connective suggests a real clause rather than a bare phrase.
    final hasClause = RegExp(
      r'\b(is|are|was|were|has|have|had|do|does|did|can|will|would|and|but|because|so|when|to)\b',
      caseSensitive: false,
    ).hasMatch(normalized);

    // Small grammar slips must not fail a correct usage (MVP Core §32): the
    // capital letter and full stop are reported, never penalised.
    final tidyStart = trimmed.isNotEmpty &&
        trimmed[0] == trimmed[0].toUpperCase() &&
        trimmed[0] != trimmed[0].toLowerCase();
    final tidyEnd = trimmed.endsWith('.') ||
        trimmed.endsWith('!') ||
        trimmed.endsWith('?');

    final usageCorrect = usedWord && hasClause;
    final passed = usedWord && understandable;

    final String feedback;
    if (trimmed.isEmpty) {
      feedback = 'Write a sentence before checking.';
    } else if (!usedWord) {
      feedback = 'Your sentence does not use "$word". '
          'The task is to use the word itself, in any form.';
    } else if (!understandable) {
      feedback = 'You used "$word", but the sentence is too short to show that '
          'you understand it. Add who, what or why.';
    } else if (!usageCorrect) {
      feedback = 'You used "$word", but the sentence has no clear verb, so the '
          'meaning is hard to judge. Try a full sentence.';
    } else if (!tidyStart || !tidyEnd) {
      feedback = 'Correct — "$word" is used well. '
          'Small thing: start with a capital letter and end with a full stop.';
    } else {
      feedback = 'Correct — "$word" is used naturally and the sentence is '
          'clear.';
    }

    return _WritingVerdict(
      passed: passed,
      usedWord: usedWord,
      meaningCorrect: passed,
      usageCorrect: usageCorrect,
      understandable: understandable,
      grammarNote: !tidyStart || !tidyEnd ? 'punctuation' : 'none',
      feedback: feedback,
      suggestion: passed && !usageCorrect
          ? 'A fuller version: "I had to $word my time carefully last week."'
          : null,
    );
  }


  /// One turn of the Speaking conversation.
  ///
  /// This is a conversation, not a quiz read aloud: the reply reacts to what
  /// the learner just said, acknowledges the target words they managed to use,
  /// and only then steers toward the next one (demo review §36–39). Phase 6
  /// replaces the scripted reply with the AI service; the *shape* — a message
  /// plus, on the final turn, one structured evaluation per word — is the
  /// contract that stays.
  /// Refuses the next Speaking turn as an unreachable AI would — a test hook
  /// for what the screen does with a line that could not be sent.
  bool failNextSpeakingTurn = false;

  SpeakingTurn submitSpeakingTurn(
    MockUser user,
    String sessionId,
    String transcript,
  ) {
    if (failNextSpeakingTurn) {
      failNextSpeakingTurn = false;
      throw const ApiException(
          'AI_UNAVAILABLE', 'The tutor is unavailable.', statusCode: 502);
    }
    final session = _requireSession(user, sessionId);

    if (transcript.trim().isEmpty) {
      throw const ApiException(
        'EMPTY_TURN',
        'Say something before sending your turn.',
        statusCode: 400,
      );
    }

    final alreadyUsed = _wordsUsedIn(session.transcripts.join(' '), session);
    session.transcripts.add(transcript);
    final usedNow = _wordsUsedIn(session.transcripts.join(' '), session);

    // Words the learner produced in *this* turn, so the reply can acknowledge
    // them specifically.
    final justUsed = usedNow
        .where((w) => !alreadyUsed.any((u) => u.wordId == w.wordId))
        .toList();
    final remaining = session.targetWords
        .where((w) => !usedNow.any((u) => u.wordId == w.wordId))
        .toList();

    final maxTurns = session.targetWords.length + 3;
    final isFinal =
        remaining.isEmpty || session.transcripts.length >= maxTurns;

    if (!isFinal) {
      return SpeakingTurn(
        aiMessage: _content.conversationReply(
          remaining: remaining,
          justUsed: justUsed,
          turn: session.transcripts.length,
        ),
        isFinal: false,
        evaluations: const [],
      );
    }

    final evaluations = <SpeakingEvaluation>[];
    for (final word in session.targetWords) {
      final turnWithWord = session.transcripts.firstWhere(
        (t) => _mentions(t, word.text),
        orElse: () => '',
      );
      final used = turnWithWord.isNotEmpty;
      // Judge the turn the word appeared in, not the whole transcript: a long
      // conversation should not make a one-word answer look competent.
      final wordCount = turnWithWord
          .split(RegExp(r'\s+'))
          .where((w) => w.isNotEmpty)
          .length;
      final understandable = used && wordCount >= 5;
      final passed = used && understandable;

      session.wordOverrides[word.wordId] = passed;
      evaluations.add(
        SpeakingEvaluation(
          wordId: word.wordId,
          usedWord: used,
          meaningCorrect: passed,
          usageCorrect: passed,
          // Pronunciation cannot be judged from typed input. It is reported as
          // acceptable rather than silently failing the learner, and real
          // assessment arrives with voice capture in Phase 7.
          pronunciationAcceptable: used,
          understandable: understandable,
          passed: passed,
          feedback: passed
              ? 'You used "${word.text}" naturally and in a full sentence.'
              : used
                  ? 'You said "${word.text}", but the answer was too short to '
                      'show you understand it. Try a fuller sentence next time.'
                  : 'You did not use "${word.text}" during the conversation.',
        ),
      );
    }

    return SpeakingTurn(
      aiMessage: 'Thanks — that is enough for today. Here is how it went.',
      isFinal: true,
      evaluations: evaluations,
    );
  }

  /// Whether the learner said the word (ADR-049).
  ///
  /// A whole word, not a prefix: `booking` and `bookshop` are not `book`, and
  /// a learner who has not used the word must not be moved on from it. A plain
  /// noun's regular plural *is* the word, because `book` and `books` are one
  /// word to a learner. The server decides that from the lexicon; the mock has
  /// no lexicon, so it accepts the regular endings and nothing else — which is
  /// the same answer for every word this simulation is used with.
  static bool _mentions(String text, String word) {
    final target = RegExp.escape(word.toLowerCase().trim());
    final plural = word.toLowerCase().endsWith('y')
        ? '|${RegExp.escape(word.toLowerCase().substring(0, word.length - 1))}ies'
        : '';
    return RegExp(
      '\\b(?:$target(?:e?s)?$plural)\\b',
      caseSensitive: false,
    ).hasMatch(text.toLowerCase());
  }

  List<SessionTargetWord> _wordsUsedIn(String text, _MockSession session) =>
      session.targetWords.where((w) => _mentions(text, w.text)).toList();


  /// Applies the WordOS state machine. This is the rule set the C# backend owns.
  SessionResult completeSession(MockUser user, String sessionId) {
    final session = _requireSession(user, sessionId);
    session.finishes?.call();
    if (session.isPractice) user.practisedAt.add(now);
    final skill = session.skill;
    final outcomes = <WordOutcome>[];

    var comprehensionCorrect = 0;
    var comprehensionTotal = 0;
    session.results.forEach((itemId, ok) {
      if (session.wordIdForItem(itemId) == null) {
        comprehensionTotal++;
        if (ok) comprehensionCorrect++;
      }
    });

    for (final wordId in session.wordIds) {
      // Deleted mid-session (ADR-071). The session finishes normally and simply
      // applies nothing to this word — the same answer the server gives, and
      // the same one it already gave for a word that had moved on elsewhere.
      // Tearing the session down instead would lose the answers the learner had
      // given on the *other* words in it.
      final word = user.words.where((w) => w.id == wordId).firstOrNull;
      if (word == null) continue;

      final passed = session.passedFor(wordId);
      final state = word.skills[skill]!;
      state.attempts += 1;

      SkillType? nextSkill;
      DateTime? nextEligibleAt;
      var becameActive = false;

      if (passed) {
        state.status = SkillStatus.passed;
        state.passedAt = now;
        word.events.add(WordEvent(
          type: WordEventType.skillPassed,
          skill: skill,
          createdAt: now,
        ));

        nextSkill = _nextPendingSkill(word);
        if (nextSkill == null) {
          // All five skills passed → Mature → Active (Word Life Cycle §22).
          word.state = WordState.active;
          word.currentSkill = null;
          word.events
            ..add(WordEvent(
                type: WordEventType.becameMature, skill: null, createdAt: now))
            ..add(WordEvent(
                type: WordEventType.enteredActive, skill: null, createdAt: now));
          becameActive = true;
        } else {
          nextEligibleAt =
              now.add(Duration(days: configuration.skillIntervalDays));
          word.currentSkill = nextSkill;
          word.skills[nextSkill]!
            ..status = SkillStatus.pending
            ..availableAt = nextEligibleAt;
        }
      } else {
        // Failure reschedules ONLY this skill; passed skills keep their status
        // (rule R5 / Word Life Cycle §34).
        state.status = SkillStatus.failed;
        state.availableAt =
            now.add(Duration(days: configuration.skillIntervalDays));
        nextEligibleAt = state.availableAt;
        nextSkill = skill;
        word.events.add(WordEvent(
          type: WordEventType.skillFailed,
          skill: skill,
          createdAt: now,
        ));
      }

      analytics.recordAttempt(
        userId: user.id,
        wordId: word.id,
        skill: skill,
        passed: passed,
        attemptNumber: state.attempts,
        at: now,
      );

      outcomes.add(
        WordOutcome(
          wordId: word.id,
          text: word.text,
          meaning: word.meaning,
          passed: passed,
          newStatus: state.status,
          nextSkill: nextSkill,
          nextEligibleAt: nextEligibleAt,
          becameActive: becameActive,
          firstAttemptCorrect: passed,
          attemptsInSession: session.attemptsForWord(word.id),
          // A conversation ends in coaching, not a verdict (ADR-048). The real
          // service writes this; the mock stands in with the same shape so the
          // screen is developed against what it will actually receive.
          feedback: skill != SkillType.speaking
              ? null
              : passed
                  ? 'You used "${word.text}" correctly and clearly.'
                  : 'You did not use "${word.text}" as it is meant here. '
                      'It comes back another day — nothing is lost.',
          evidence: skill == SkillType.speaking && passed
              ? 'I used ${word.text} in my answer.'
              : null,
          better: skill == SkillType.speaking
              ? 'Yesterday I used ${word.text} at school.'
              : null,
        ),
      );
    }

    // Rolling per-skill performance feeds the level engine (User Flow §10–11).
    final level = user.levels[skill]!;
    final accuracy = comprehensionTotal > 0
        ? comprehensionCorrect / comprehensionTotal
        : outcomes.where((o) => o.passed).length /
            max(1, outcomes.length);
    final sessions = level.evaluationSessions + 1;
    final rolling =
        ((level.rollingAccuracy * level.evaluationSessions) + accuracy) /
            sessions;
    user.levels[skill] = level.copyWith(
      evaluationSessions: sessions,
      rollingAccuracy: rolling,
    );

    // With fresh evidence in hand, ask the level engine whether the
    // system-validated level should move — and, if it rose, whether any Active
    // words have now fallen far enough behind to retire (rule R6).
    _reviewLevel(user, skill);

    final durationMs = now.difference(session.startedAt).inMilliseconds.abs();
    analytics.recordSession(
      userId: user.id,
      skill: skill,
      at: now,
      durationMs: durationMs,
      wordCount: session.wordIds.length,
    );

    final result = SessionResult(
      sessionId: session.id,
      skill: skill,
      comprehensionCorrect: comprehensionCorrect,
      comprehensionTotal: comprehensionTotal,
      words: outcomes,
      durationMs: durationMs,
      summary: skill != SkillType.speaking
          ? null
          : 'You kept the conversation going and used most of your words.',
    );
    _sessions.remove(session.id);
    return result;
  }

  // ── Level progression & archiving (see levels/level_engine.dart) ──────────

  final LevelEngine _levels = const LevelEngine();

  /// Runs the level policy for [skill] and, on a promotion, the archiving
  /// sweep. Called after every completed session.
  void _reviewLevel(MockUser user, SkillType skill) {
    final decision = _levels.evaluate(user.levels[skill]!);
    if (decision == null) return;

    user.levels[skill] = _levels.apply(user.levels[skill]!, decision);

    if (!decision.moved) return;

    user.levelChanges.add(
      LevelChangeRecord(
        skill: skill,
        previous: decision.previous,
        next: decision.next,
        changeType: LevelChangeType.systemValidated,
        accuracy: decision.accuracy,
        sessionsConsidered: decision.sessionsConsidered,
        createdAt: now,
      ),
    );

    // Only *growth* can retire words. A demotion must never un-archive or
    // archive anything (`Word Life Cycle.txt` §28).
    if (decision.isPromotion) _archiveEligibleWords(user);
  }

  /// Archives Active words the learner has visibly outgrown.
  ///
  /// Never deletes: the row stays, gains `archivedAt`, and keeps its whole
  /// history (rule R8, lifecycle §31).
  void _archiveEligibleWords(MockUser user) {
    final proven = _levels.systemValidatedLevel(user.levels.values);
    if (proven == null) return;

    for (final word in user.words) {
      final eligible = _levels.shouldArchive(
        wordLevel: word.level,
        state: word.state,
        exposureCount: word.exposureCount,
        systemValidatedLevel: proven,
      );
      if (!eligible) continue;

      word.state = WordState.archived;
      word.archivedAt = now;
      word.events.add(WordEvent(
        type: WordEventType.archived,
        skill: null,
        createdAt: now,
      ));
    }
  }

  /// A manual level change is logged too, so the dashboard can compare manual
  /// against system-validated movement (`MVP Core.txt` §60).
  void _recordManualLevelChange(
    MockUser user,
    SkillType skill,
    CefrLevel? previous,
    CefrLevel next,
  ) =>
      user.levelChanges.add(
        LevelChangeRecord(
          skill: skill,
          previous: previous,
          next: next,
          changeType: LevelChangeType.userManualChange,
          accuracy: 0,
          sessionsConsidered: 0,
          createdAt: now,
        ),
      );

  void abandonSession(MockUser user, String sessionId) {
    final session = _sessions[sessionId];
    if (session != null && session.userId == user.id) {
      _sessions.remove(sessionId);
    }
  }

  // ── Weekly review ─────────────────────────────────────────────────────────

  /// Days a word must sit before the challenge may ask about it (ADR-089).
  ///
  /// A word tested the day it was added is not being reviewed, it is being
  /// taught again — the learner still has it in mind, answers correctly, and
  /// the score says nothing about retention, which is the only thing rule R9
  /// lets this measure.
  static const int reviewMaturityDays = 7;

  /// The most words one sitting may ask about. Past this the rest carry over.
  static const int reviewMaxWords = 50;

  /// A week after the word was last put in front of the learner (ADR-099).
  DateTime _ripensAt(MockWord word) => (word.lastReviewedAt ?? word.addedAt)
      .add(const Duration(days: reviewMaturityDays));

  /// Every word still owed a review and old enough for one, oldest first.
  ///
  /// Owed means never recalled correctly — being asked is not what retires a
  /// word, getting it right is (ADR-099).
  List<MockWord> _ripeForReview(MockUser user) => user.words
      .where((w) =>
          w.reviewPassedAt == null && !_ripensAt(w).isAfter(now))
      .toList()
    ..sort((a, b) => a.addedAt.compareTo(b.addedAt));

  /// What one sitting asks about — the backlog, capped.
  List<MockWord> _weeklyReviewWords(MockUser user) =>
      _ripeForReview(user).take(reviewMaxWords).toList();

  /// When the first word ripens, for a learner with none ripe yet.
  DateTime? _reviewOpensAt(MockUser user) {
    final pending = user.words.where((w) => w.reviewPassedAt == null).toList();
    if (pending.isEmpty) return null;
    return pending.map(_ripensAt).reduce((a, b) => a.isBefore(b) ? a : b);
  }

  /// The last finished review's words the learner still has (ADR-120).
  List<MockWord> _practiceWords(MockUser user) => [
        for (final w in user.words)
          if (user.lastReviewWordIds.contains(w.id)) w,
      ];

  /// Mirrors `POST /weekly-review/practice/start`: the same words, recorded
  /// as nothing (ADR-120).
  WeeklyReviewSession startWeeklyReviewPractice(MockUser user) {
    final words = _practiceWords(user);
    if (words.isEmpty) {
      throw const ApiException(
        'PRACTICE_NOTHING_TO_PRACTISE',
        'Finish a weekly review first; its words can then be practised.',
        statusCode: 409,
      );
    }
    final allMeanings = words.map((w) => w.meaning).toList();
    final review = _MockReview(
      id: _newId('wp'),
      userId: user.id,
      periodStart:
          now.subtract(Duration(days: configuration.weeklyReviewPeriodDays)),
      totalWords: words.length,
      isPractice: true,
    );
    for (final w in words) {
      final item = _content.buildReviewItem(
        wordId: w.id,
        text: w.text,
        meaning: w.meaning,
        otherMeanings: allMeanings.where((m) => m != w.meaning).toList(),
      );
      review.queue.add(item);
      review.correct[item.id] = w.meaning.trim().isEmpty ? '—' : w.meaning.trim();
      review.wordIds.add(w.id);
    }
    review.queue.shuffle(_random);
    _reviews[review.id] = review;

    return WeeklyReviewSession(
      id: review.id,
      periodStart: review.periodStart,
      totalWords: review.totalWords,
      queue: List.of(review.queue),
      isPractice: true,
    );
  }

  WeeklyReviewSession startWeeklyReview(MockUser user) {
    final words = _weeklyReviewWords(user);
    if (words.isEmpty) {
      // Two different situations, and telling them apart is the value of the
      // message: a learner in their first week has a date to be given, and one
      // who has cleared everything has nothing to do and should be told so.
      throw _reviewOpensAt(user) == null
          ? const ApiException(
              'REVIEW_NOTHING_TO_REVIEW',
              'Every word you have added has already been reviewed.',
              statusCode: 409,
            )
          : const ApiException(
              'REVIEW_NOT_READY',
              'Your words need a week to settle before the challenge opens.',
              statusCode: 409,
            );
    }
    final allMeanings = words.map((w) => w.meaning).toList();
    final review = _MockReview(
      id: _newId('wr'),
      userId: user.id,
      periodStart:
          now.subtract(Duration(days: configuration.weeklyReviewPeriodDays)),
      totalWords: words.length,
    );
    for (final w in words) {
      final item = _content.buildReviewItem(
        wordId: w.id,
        text: w.text,
        meaning: w.meaning,
        otherMeanings: allMeanings.where((m) => m != w.meaning).toList(),
      );
      review.queue.add(item);
      review.correct[item.id] = w.meaning.trim().isEmpty ? '—' : w.meaning.trim();
      review.wordIds.add(w.id);
    }
    review.queue.shuffle(_random);
    _reviews[review.id] = review;

    return WeeklyReviewSession(
      id: review.id,
      periodStart: review.periodStart,
      totalWords: review.totalWords,
      queue: List.of(review.queue),
    );
  }

  ReviewAnswerResult answerWeeklyReview(
    MockUser user,
    String reviewId,
    String itemId,
    String answer,
  ) {
    final review = _reviews[reviewId];
    if (review == null || review.userId != user.id) {
      throw const ApiException('REVIEW_NOT_FOUND', 'Review not found.',
          statusCode: 404);
    }
    final correct = review.correct[itemId];
    if (correct == null) {
      throw const ApiException('ITEM_NOT_FOUND', 'Review item not found.',
          statusCode: 404);
    }

    final isCorrect = answer == correct;
    final isFirstAttempt = !review.attempted.contains(itemId);

    // Recalling the word is what takes it out of the pool — being asked is
    // not (ADR-099). A word missed here ripens again a week from now and comes
    // back; a word named right on the first attempt is finished with.
    final asked = review.queue.where((i) => i.id == itemId).firstOrNull;
    // A practice is recorded as nothing (ADR-120).
    if (asked != null && !review.isPractice) {
      for (final w in user.words) {
        if (w.id != asked.wordId) continue;
        w.lastReviewedAt = now;
        if (isCorrect && isFirstAttempt) w.reviewPassedAt ??= now;
      }
    }

    review.attempted.add(itemId);
    review.totalAttempts += 1;
    if (isCorrect && isFirstAttempt) review.firstPassCorrect += 1;

    final index = review.queue.indexWhere((i) => i.id == itemId);
    ReviewItem? item;
    if (index >= 0) {
      item = review.queue.removeAt(index);
    }
    // Wrong answers go back to the END of the queue (MVP Core §43).
    if (!isCorrect && item != null) review.queue.add(item);

    return ReviewAnswerResult(
      itemId: itemId,
      isCorrect: isCorrect,
      correctAnswer: correct,
      requeued: !isCorrect,
      remaining: review.queue.length,
      nextItem: review.queue.isEmpty ? null : review.queue.first,
    );
  }

  WeeklyReviewResult completeWeeklyReview(MockUser user, String reviewId) {
    final review = _reviews[reviewId];
    if (review == null || review.userId != user.id) {
      throw const ApiException('REVIEW_NOT_FOUND', 'Review not found.',
          statusCode: 404);
    }
    if (!review.isPractice) {
      user.lastWeeklyReviewAt = now;
      user.lastReviewWordIds = review.wordIds.toList();
    }
    review.finishes?.call();
    user.practisedAt.add(now);
    _reviews.remove(reviewId);
    // Note: no word state is touched here — measurement only (rule R9).
    return WeeklyReviewResult(
      isPractice: review.isPractice,
      reviewId: review.id,
      totalWords: review.totalWords,
      firstPassCorrect: review.firstPassCorrect,
      weeklyScore: review.totalWords == 0
          ? 0
          : review.firstPassCorrect / review.totalWords,
      totalAttempts: review.totalAttempts,
    );
  }

  // ── Settings ──────────────────────────────────────────────────────────────
  SkillLevel updateSkillLevel(MockUser user, SkillType skill, CefrLevel level) {
    if (!user.levels[skill]!.carriesCefrLevel) {
      // Spelling has no CEFR band to set (ADR-008). Rejecting rather than
      // silently ignoring means a client bug shows up immediately.
      throw const ApiException(
        'SKILL_NOT_LEVELLED',
        'This skill is measured but does not carry a CEFR level.',
        statusCode: 400,
      );
    }
    // Manual change updates ONLY the user-selected level (rule R6). It is
    // logged, but it can never archive a word or move the validated level.
    final previous = user.levels[skill]!.userSelectedLevel;
    user.levels[skill] = user.levels[skill]!.copyWith(userSelectedLevel: level);
    _recordManualLevelChange(user, skill, previous, level);
    return user.levels[skill]!;
  }

  /// Mirrors `PATCH /api/settings/spelling-hints` (ADR-115): null is
  /// automatic, and the letter count is the last hint, never a start.
  SpellingHints updateSpellingHintStart(
      MockUser user, SpellingClueKind? start) {
    if (start == SpellingClueKind.letterCount) {
      throw const ApiException('INVALID_HINT_START',
          'The letter count is the last hint, not a place to start.',
          statusCode: 400);
    }
    user.spellingHintStart = start;
    return _profile(user).spellingHints;
  }

  SkillLevel updateDailyTarget(MockUser user, SkillType skill, int target) {
    final clamped = target.clamp(
      configuration.minDailyTarget,
      configuration.maxDailyTarget,
    );
    user.levels[skill] =
        user.levels[skill]!.copyWith(dailyTargetWords: clamped);
    return user.levels[skill]!;
  }

  // ── Seed data ─────────────────────────────────────────────────────────────

  /// Seeds an owner and two learners at different points in the lifecycle, so
  /// both the learner app and the Owner dashboard are explorable on first run.
  void _seedData() {
    final owner = _addUser(
      email: 'owner@wordos.app',
      password: 'wordos123',
      displayName: 'System Owner',
      daysAgo: 30,
      role: UserRole.owner,
      interests: const ['technology'],
    );
    // The owner is not a learner; nothing else is seeded for them.
    owner.stage = OnboardingStage.complete;

    final demo = _addUser(
      email: 'demo@wordos.app',
      password: 'wordos123',
      displayName: 'Demo Learner',
      daysAgo: 9,
      interests: const ['technology', 'programming', 'ai'],
    );

    // A spread of lifecycle positions so the app is explorable immediately.
    _seedWord(demo, 'operating system', addedDaysAgo: 8, passed: [
      SkillType.reading,
      SkillType.listening,
      SkillType.speaking,
      SkillType.writing,
      SkillType.spelling,
    ], active: true);
    _seedWord(demo, 'interface', addedDaysAgo: 6, passed: [
      SkillType.reading,
      SkillType.listening,
    ]);
    _seedWord(demo, 'hardware', addedDaysAgo: 5, passed: [SkillType.reading]);
    // One word standing at the end of the pipeline, so Writing — now the last
    // skill (ADR-087) — is reachable on first run instead of four spaced gaps
    // away. Everything before it is passed, which is exactly what Writing
    // being last is supposed to mean: the spelling is no longer in question.
    _seedWord(demo, 'environment', addedDaysAgo: 12, passed: [
      SkillType.reading,
      SkillType.listening,
      SkillType.speaking,
      SkillType.spelling,
    ]);
    _seedWord(demo, 'software',
        addedDaysAgo: 4, passed: [SkillType.reading], failed: SkillType.listening);
    _seedWord(demo, 'research', addedDaysAgo: 1, passed: const []);
    _seedWord(demo, 'significant', addedDaysAgo: 1, passed: const []);
    _seedWord(demo, 'reliable', addedDaysAgo: 0, passed: const []);
    _seedWord(demo, 'evidence', addedDaysAgo: 0, passed: const []);

    // A second learner, weaker and less consistent, so the dashboard shows a
    // distribution rather than one data point.
    final second = _addUser(
      email: 'sara@wordos.app',
      password: 'wordos123',
      displayName: 'Sara Al-Amri',
      daysAgo: 5,
      interests: const ['medicine', 'science', 'تصوير فوتوغرافي'],
    );
    for (final skill in configuration.skillsOrder) {
      final level = second.levels[skill]!;
      second.levels[skill] = level.carriesCefrLevel
          ? level.copyWith(userSelectedLevel: CefrLevel.a2, systemAssessedLevel: CefrLevel.a2)
          : level;
    }
    _seedWord(second, 'evidence', addedDaysAgo: 4, passed: [SkillType.reading]);
    _seedWord(second, 'reliable',
        addedDaysAgo: 3, passed: const [], failed: SkillType.reading);
    _seedWord(second, 'research', addedDaysAgo: 2, passed: const []);
  }

  MockUser _addUser({
    required String email,
    required String password,
    required String displayName,
    required int daysAgo,
    required List<String> interests,
    UserRole role = UserRole.user,
  }) {
    final user = MockUser(
      id: _newId('u'),
      email: email,
      password: password,
      displayName: displayName,
      createdAt: now.subtract(Duration(days: daysAgo)),
    )
      ..stage = OnboardingStage.complete
      ..role = role
      ..interests.addAll(interests);

    _usersByEmail[user.email] = user;
    _usersById[user.id] = user;

    // Seeded history has to be visible to analytics too, otherwise the
    // dashboard would show an empty system on first run.
    for (var back = daysAgo; back >= 0; back -= 2) {
      analytics.recordSignIn(user.id, now.subtract(Duration(days: back)));
    }
    return user;
  }

  void _seedWord(
    MockUser user,
    String key, {
    required int addedDaysAgo,
    required List<SkillType> passed,
    SkillType? failed,
    bool active = false,
  }) {
    final candidate = MockDictionary.entries[key]!.first;
    final addedAt = now.subtract(Duration(days: addedDaysAgo));
    final skills = <SkillType, MockSkillState>{
      for (final s in configuration.skillsOrder)
        s: MockSkillState(status: SkillStatus.pending),
    };

    final wordId = _newId('w');
    var cursor = addedAt;
    for (final s in passed) {
      skills[s]!
        ..status = SkillStatus.passed
        ..availableAt = cursor
        ..passedAt = cursor
        ..attempts = 1;
      analytics
        ..recordAttempt(
          userId: user.id,
          wordId: wordId,
          skill: s,
          passed: true,
          attemptNumber: 1,
          at: cursor,
        )
        ..recordSession(
          userId: user.id,
          skill: s,
          at: cursor,
          durationMs: 210000,
          wordCount: 1,
        );
      cursor = cursor.add(Duration(days: configuration.skillIntervalDays));
    }

    SkillType? current;
    if (active) {
      current = null;
    } else if (failed != null) {
      skills[failed]!
        ..status = SkillStatus.failed
        ..availableAt = cursor
        ..attempts = 1;
      current = failed;
      analytics
        ..recordAttempt(
          userId: user.id,
          wordId: wordId,
          skill: failed,
          passed: false,
          attemptNumber: 1,
          at: cursor,
        )
        ..recordSession(
          userId: user.id,
          skill: failed,
          at: cursor,
          durationMs: 240000,
          wordCount: 1,
        );
    } else {
      current = configuration.skillsOrder.firstWhere(
        (s) => !passed.contains(s),
        orElse: () => configuration.skillsOrder.last,
      );
      skills[current]!
        ..status = SkillStatus.pending
        ..availableAt = cursor;
    }

    user.allWords.add(
      MockWord(
        id: wordId,
        text: candidate.text,
        meaning: candidate.meaning,
        definitionEn: candidate.definitionEn,
        partOfSpeech: candidate.partOfSpeech,
        level: candidate.suggestedLevel,
        addedAt: addedAt,
        currentSkill: current,
        skills: skills,
        state: active ? WordState.active : WordState.learning,
        exposureCount: active ? 2 : 0,
      )..events.add(
          WordEvent(type: WordEventType.added, skill: null, createdAt: addedAt),
        ),
    );
  }
}

// ── Internal mutable records ────────────────────────────────────────────────

/// Mock per-skill state (public so [MockWord] can expose its map).
class MockSkillState {
  MockSkillState({this.status = SkillStatus.pending, this.availableAt});

  int attempts = 0;
  DateTime? passedAt;

  SkillStatus status;
  DateTime? availableAt;
}

/// Mock word record (public so [MockUser] can expose its list).
class MockWord {
  MockWord({
    required this.id,
    required this.text,
    required this.meaning,
    required this.definitionEn,
    required this.partOfSpeech,
    this.form,
    required this.level,
    this.checkOverridden = false,
    required this.addedAt,
    required this.currentSkill,
    required this.skills,
    this.state = WordState.learning,
    this.exposureCount = 0,
  });

  final String id;
  final String text;

  // Mutable because the learner may rewrite the meaning of a word they own,
  // and the English definition and part of speech follow it when the new
  // wording is another sense of the same word (ADR-101). The *word* never
  // changes: a different word is a different row.
  String meaning;
  String definitionEn;
  String partOfSpeech;

  /// `past`, `pastParticiple`, `ing`, `plural` — or null for the plain word.
  /// The server reads this off the sense id (ADR-045); the mock dictionary
  /// states it outright, which is the same fact by a shorter route.
  final String? form;
  final CefrLevel level;

  /// Whether the learner saved this meaning over the checker's objection
  /// (ADR-074). Never shown to them; kept because "the checker said no and the
  /// learner said yes" is what explains a word failing later.
  bool checkOverridden;
  final DateTime addedAt;
  SkillType? currentSkill;
  final Map<SkillType, MockSkillState> skills;
  WordState state;
  int exposureCount;

  /// When the weekly challenge last asked about this word (ADR-089).
  ///
  /// Null means it is still owed one. It is what makes a word leave the
  /// challenge pool after it has been asked, and what lets an unanswered word
  /// carry over to the following week instead of expiring.
  DateTime? lastReviewedAt;

  /// When the learner first recalled this word in a weekly challenge — after
  /// which it is never asked about again (ADR-099).
  DateTime? reviewPassedAt;

  /// When a daily mission last went over it (ADR-145). Never read by the
  /// pipeline.
  DateTime? reinforcedAt;
  DateTime? archivedAt;
  final List<WordEvent> events = [];
}

/// Internal result of the writing evaluator, before it is shaped for the wire.
class _WritingVerdict {
  const _WritingVerdict({
    required this.passed,
    required this.usedWord,
    required this.meaningCorrect,
    required this.usageCorrect,
    required this.understandable,
    required this.grammarNote,
    required this.feedback,
    required this.suggestion,
  });

  final bool passed;
  final bool usedWord;
  final bool meaningCorrect;
  final bool usageCorrect;
  final bool understandable;
  final String grammarNote;
  final String feedback;
  final String? suggestion;
}

/// One in-flight skill session, including the **in-session learning loop**.
///
/// The queue is the important part. A wrong answer does not drop the item: it
/// is recorded and pushed back to the end of the queue so the learner meets it
/// again before the session ends (demo review §29–31, §47). Only a *first*
/// attempt success passes the word for that skill; anything else leaves the
/// word to be rescheduled, which is what turns a mistake into reinforcement
/// rather than a dead end.
class _MockEmailCode {
  _MockEmailCode({
    required this.code,
    required this.sentAt,
    required this.expiresAt,
  });

  final String code;
  final DateTime sentAt;
  final DateTime expiresAt;
  int attempts = 0;
}

class _MockSession {
  _MockSession({
    required this.id,
    required this.userId,
    required this.skill,
    required this.level,
    required this.wordIds,
    required this.correctAnswers,
    required this.startedAt,
    required this.targetWords,
    this.isPractice = false,
  });

  /// How many times one item may be asked in a single session. Without a cap a
  /// learner who keeps answering wrongly would never reach the end
  /// (demo review §56).
  static const int maxAttemptsPerItem = 3;

  final String id;
  final String userId;
  final SkillType skill;
  final CefrLevel level;
  final List<String> wordIds;
  final Map<String, String> correctAnswers;
  final DateTime startedAt;
  final List<SessionTargetWord> targetWords;

  /// A session that owns no words: nothing passes, nothing fails (§5).
  final bool isPractice;

  /// What a daily mission does when this is finished (ADR-145).
  void Function()? finishes;

  /// Cleared items → whether they were right on the **first** attempt.
  final Map<String, bool> results = {};

  final Map<String, int> attempts = {};
  final Map<String, String> writingSentences = {};
  final List<String> transcripts = [];

  /// Speaking results are decided by the evaluation, not by per-item answers.
  final Map<String, bool> wordOverrides = {};

  /// The payload handed out at start, kept so a resume replays it rather than
  /// generating different content.
  SkillSession? snapshot;

  final List<String> queue = [];
  final Map<String, String> _itemToWord = {};

  /// What kind of question each item is — a comprehension question is asked
  /// once, a word comes back until it is right.
  final Map<String, SessionItemType> _itemTypes = {};
  int _totalItems = 0;

  int get totalItems => _totalItems;

  String? get currentItemId => queue.isEmpty ? null : queue.first;

  String? wordIdForItem(String itemId) => _itemToWord[itemId];

  SessionItemType? typeOf(String itemId) => _itemTypes[itemId];

  void register(SessionItem item) {
    queue.add(item.id);
    _totalItems++;
    _itemTypes[item.id] = item.type;
    if (item.wordId != null) _itemToWord[item.id] = item.wordId!;
  }

  /// Swaps the whole question set, for a passage re-told at another level.
  ///
  /// Only ever called before anything has been answered — the real backend
  /// refuses it afterwards, because these are the items the learner's answers
  /// belong to.
  void replaceItems(List<SessionItem> items, Map<String, String> answers) {
    queue.clear();
    results.clear();
    attempts.clear();
    _itemToWord.clear();
    _itemTypes.clear();
    _totalItems = 0;
    correctAnswers
      ..clear()
      ..addAll(answers);

    for (final item in items) {
      register(item);
    }
  }

  bool knows(String itemId) => correctAnswers.containsKey(itemId);

  int attemptsFor(String itemId) => attempts[itemId] ?? 0;

  /// Records an attempt and decides what happens to the item.
  ///
  /// Returns true when the item was requeued for another try.
  bool recordAttempt({
    required String itemId,
    required bool isCorrect,
    bool repeatable = true,
  }) {
    final attempt = (attempts[itemId] ?? 0) + 1;
    attempts[itemId] = attempt;

    // First attempt only — a later success reinforces the word but does not
    // pass the skill.
    if (attempt == 1) results[itemId] = isCorrect;

    queue.remove(itemId);

    // Only items about a word come back. A comprehension question measures
    // whether the passage was pitched right, and it has; asking it again
    // teaches nothing and strands the learner at the end of the session
    // re-reading questions they have finished with.
    final canRetry =
        repeatable && !isCorrect && attempt < maxAttemptsPerItem;
    if (canRetry) {
      queue.add(itemId);
      return true;
    }
    return false;
  }

  int get clearedCount => _totalItems - queue.length;

  SessionProgress get progress => SessionProgress(
        nextItemId: currentItemId,
        remaining: queue.length,
        answered: clearedCount,
        total: _totalItems,
      );

  List<String> itemsForWord(String wordId) => _itemToWord.entries
      .where((e) => e.value == wordId)
      .map((e) => e.key)
      .toList();

  bool passedFor(String wordId) {
    if (wordOverrides.containsKey(wordId)) return wordOverrides[wordId]!;
    final itemIds = itemsForWord(wordId);
    if (itemIds.isEmpty) return false;
    return itemIds.every((id) => results[id] == true);
  }

  int attemptsForWord(String wordId) {
    final itemIds = itemsForWord(wordId);
    if (itemIds.isEmpty) return 0;
    return itemIds
        .map(attemptsFor)
        .fold(0, (a, b) => a > b ? a : b);
  }
}

class _MockReview {
  _MockReview({
    required this.id,
    required this.userId,
    required this.periodStart,
    required this.totalWords,
    this.isPractice = false,
  });

  final String id;
  final String userId;
  final DateTime periodStart;
  final int totalWords;
  final bool isPractice;

  final List<ReviewItem> queue = [];
  final Map<String, String> correct = {};

  /// Every word asked about, kept after the queue empties: practice goes
  /// over them later (ADR-120).
  final Set<String> wordIds = {};
  final Set<String> attempted = {};

  /// What a daily mission does when this is finished (ADR-145).
  void Function()? finishes;
  int firstPassCorrect = 0;
  int totalAttempts = 0;
}

/// One outstanding reset code, with the state that bounds it.
class _MockResetCode {
  _MockResetCode({required this.code, required this.expiresAt});

  final String code;
  final DateTime expiresAt;
  int attempts = 0;
  bool used = false;
}

/// Mock user record. Public so the API adapter can hold a resolved user.
class MockUser {
  MockUser({
    required this.id,
    required this.email,
    required this.password,
    required this.displayName,
    required this.createdAt,
    this.phone,
  }) {
    for (final skill in MockEngine.configuration.skillsOrder) {
      levels[skill] = skill == SkillType.spelling
          ? SkillLevel.unlevelled(
              skill: skill,
              evaluationSessions: 0,
              rollingAccuracy: 0,
              dailyTargetWords: MockEngine.configuration.defaultDailyTarget,
            )
          : SkillLevel(
              skill: skill,
              userSelectedLevel: CefrLevel.b1,
              systemAssessedLevel: CefrLevel.b1,
              evaluationSessions: 0,
              rollingAccuracy: 0,
              dailyTargetWords: MockEngine.configuration.defaultDailyTarget,
            );
    }
  }

  final String id;
  final String email;

  /// Not final: a password reset replaces it (ADR-078).
  String password;
  final String displayName;
  final DateTime createdAt;

  /// International form, as registration collects it — Owner-visible only.
  final String? phone;

  /// Set at seed time only. Self-service registration always creates a `USER`;
  /// there is deliberately no client-reachable path to becoming an `OWNER`.
  UserRole role = UserRole.user;

  OnboardingStage stage = OnboardingStage.interests;
  final List<String> interests = [];
  final Map<SkillType, SkillLevel> levels = {};

  /// Where Spelling's hints start, or null for automatic (ADR-115).
  SpellingClueKind? spellingHintStart;
  /// Every word this learner ever added, deleted ones included.
  ///
  /// The Owner's views read this; nothing the learner touches does. It mirrors
  /// `IgnoreQueryFilters()` on the server, and it is named so that reaching for
  /// it is a visible decision rather than the default.
  final List<MockWord> allWords = [];

  /// The words the learner has — what every learner-facing path reads.
  ///
  /// The mock's stand-in for the server's global query filter on `words`
  /// (ADR-071). A filter rather than a `where` at each of two dozen call sites,
  /// for the same reason the server uses one: "remember to exclude deleted"
  /// would be wrong in one of them within a month, and that one is a learner
  /// being tested on a word they deleted.
  List<MockWord> get words =>
      [for (final w in allWords) if (w.state != WordState.deleted) w];
  DateTime? lastWeeklyReviewAt;

  /// Practice and reviews finished, and the weekly goal chosen (ADR-148).
  final List<DateTime> practisedAt = [];
  int? weeklyGoalDays;

  // Today's mission (ADR-145, ADR-146).
  ReinforcementMode? reinforcedBy;
  DateTime? filmWatchedAt;
  DateTime? filmReviewedAt;

  /// The words of the last finished review, which practice goes over
  /// (ADR-120). Empty until one is finished.
  List<String> lastReviewWordIds = [];

  /// What placement measured for Spelling instead of a CEFR band (ADR-008).
  SpellingDiagnostic? spellingDiagnostic;

  /// Append-only level history — manual and system-validated alike (rule R6).
  final List<LevelChangeRecord> levelChanges = [];
}
