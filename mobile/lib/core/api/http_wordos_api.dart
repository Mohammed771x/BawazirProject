import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_timezone/flutter_timezone.dart';

import '../models/models.dart';
import 'api_providers.dart';
import '../analytics/app_signals.dart';
import 'wordos_api.dart';

/// Real implementation against the ASP.NET Core backend (Phase 5).
///
/// It is complete and compiles today; it simply has nothing to talk to until
/// the backend ships. Switching the app over is a single provider override in
/// `lib/core/api/api_providers.dart`.
class HttpWordOsApi implements WordOsApi {
  HttpWordOsApi({
    required String baseUrl,
    required this.tokenReader,
    this.refreshTokenReader,
    this.languageReader,
    this.appSessionReader,
    this.onRefreshed,
    this.onUnauthorized,
    this.onChanged,
    Dio? dio,
  }) : _dio = dio ??
            Dio(
              BaseOptions(
                baseUrl: baseUrl,
                connectTimeout: const Duration(seconds: 15),
                // Generous: starting a session waits on Gemini.
                //
                // It must stay *above* the backend's own AI budget
                // (`AiServiceOptions.TimeoutSeconds`, 60s), because when the AI
                // is down the backend spends that budget and then builds
                // fallback content. The two used to be equal at 90s, so the
                // client gave up a fraction of a second before the fallback
                // arrived and the learner saw a timeout instead of a lesson.
                //
                // Both moved together when passages were sized like the exam
                // texts they stand in for (ADR-066), and moved back once the
                // glossary was built in parallel (ADR-067): the measured worst
                // case across all eleven bands is about twenty seconds.
                receiveTimeout: const Duration(seconds: 90),
                sendTimeout: const Duration(seconds: 30),
                contentType: 'application/json',
                // 4xx/5xx are turned into typed ApiExceptions below rather than
                // being handed to callers as "successful" responses.
                validateStatus: (status) => status != null && status < 400,
              ),
            ) {
    _dio.interceptors.add(
      InterceptorsWrapper(
        onRequest: (options, handler) {
          final token = tokenReader();
          if (token != null && token.isNotEmpty) {
            options.headers['Authorization'] = 'Bearer $token';
          }

          // What the app *says to* the learner follows the language they chose
          // — instructions, feedback — while what it teaches them stays
          // English (ADR-035). Sent per request rather than stored, because the
          // language is a device setting and not an account fact (ADR-010).
          final language = languageReader?.call();
          if (language != null && language.isNotEmpty) {
            options.headers['Accept-Language'] = language;
          }

          // Which visit this request is part of, so what the server records
          // about it — an answer, a word added — belongs to the same session
          // as what the phone reports (ADR-143).
          final session = appSessionReader?.call();
          if (session != null) options.headers['X-WordOS-Session'] = session;
          options.headers['X-WordOS-Version'] = AppEnvironment.version;
          options.headers['X-WordOS-Platform'] = AppEnvironment.platformName;
          // So that "today" — and which day is Friday — is the learner's own
          // and not the server's (ADR-145).
          options.headers['X-WordOS-Utc-Offset'] =
              '${DateTime.now().timeZoneOffset.inMinutes}';

          handler.next(options);
        },
        onError: (error, handler) async {
          if (error.response?.statusCode != 401) {
            handler.next(error);
            return;
          }

          // An expired access token is an ordinary event, not a sign-out: the
          // refresh token is exchanged once and the original request replayed,
          // so a learner mid-session never loses their place.
          //
          // `_retried` stops a refresh that itself 401s from looping, and the
          // refresh call is deliberately not retried.
          final isRefreshCall = error.requestOptions.path.contains('/auth/');
          final alreadyRetried =
              error.requestOptions.extra['wordos.retried'] == true;

          if (isRefreshCall || alreadyRetried) {
            onUnauthorized?.call();
            handler.next(error);
            return;
          }

          switch (await _refresh()) {
            case _Refresh.renewed:
              break;

            // The server rejected the refresh token: it is gone, expired or
            // revoked. Drop everything and let the session controller route
            // back to sign-in.
            case _Refresh.rejected:
              onUnauthorized?.call();
              handler.next(error);
              return;

            // **Nobody rejected anything.** The request did not arrive: no
            // network, a timeout, a server still waking up. Signing the learner
            // out here is the bug behind "it asks me to sign in again and I do
            // not know why" — their credentials were deleted because a train
            // went into a tunnel.
            //
            // So the tokens are left exactly where they are and the error is
            // reported as what it is. The access token is still expired, so the
            // next request will 401 again and try the refresh again — which is
            // right, because by then the connection may be back.
            //
            // **As what it is** means the refresh's own failure, not the 401
            // that prompted it. Passing the 401 on told every caller "your
            // session is over" when nothing had ended — and the cold start
            // believed it: `restore()` deleted both tokens on a 401, so an
            // iPhone that opened the app on a weak connection after the access
            // token had lapsed signed the learner out for good (ADR-142).
            case _Refresh.unavailable:
              final failure = _lastRefreshFailure;
              handler.next(failure == null
                  ? error
                  : failure.copyWith(requestOptions: error.requestOptions));
              return;
          }

          try {
            final options = error.requestOptions;
            options.extra['wordos.retried'] = true;
            final token = tokenReader();
            if (token != null) options.headers['Authorization'] = 'Bearer $token';
            handler.resolve(await _dio.fetch<dynamic>(options));
          } on DioException catch (e) {
            handler.next(e);
          }
        },
      ),
    );
  }

  final Dio _dio;

  /// Supplies the current JWT; kept as a callback so the API layer never owns
  /// session state.
  final String? Function() tokenReader;

  /// Supplies the refresh token, when there is one.
  final String? Function()? refreshTokenReader;

  /// The language tag the learner is reading the app in, read per request so
  /// switching language in Settings takes effect on the next call.
  final String? Function()? languageReader;

  /// The application session the phone is in, for the server's own events.
  final String? Function()? appSessionReader;

  /// Hands back the rotated pair. The store, not this class, persists them.
  final void Function(String token, String? refreshToken)? onRefreshed;

  /// Invoked when the session cannot be recovered at all.
  final void Function()? onUnauthorized;

  /// Called after every request that changed something on the server.
  ///
  /// The app uses it to refetch whatever is on screen, so a learner never sees
  /// a screen that disagrees with what they just did (ADR-094).
  final void Function()? onChanged;

  /// Serialises concurrent refreshes: several requests failing at once must
  /// exchange the (single-use) refresh token exactly once between them.
  Future<_Refresh>? _refreshInFlight;

  /// Why the last refresh got no answer, for the requests that waited on it.
  DioException? _lastRefreshFailure;

  Future<_Refresh> _refresh() {
    return _refreshInFlight ??= _performRefresh()
      ..whenComplete(() => _refreshInFlight = null);
  }

  /// The pauses before each further attempt at an unanswered refresh.
  ///
  /// An unanswered refresh is retried at once, a few times, rather than left
  /// for the next request. The reason is the server's replay allowance: if
  /// the first attempt was answered and the answer lost, the server accepts
  /// the old token again for `RefreshReplayGraceSeconds` (60) and no longer.
  /// The next request can be hours away — the learner has put the phone down
  /// — and by then the same retry revokes the session (ADR-142). Even when the
  /// first attempt waits out its whole 20-second timeout, the second goes out
  /// about 21 seconds after it, well inside that minute.
  static const refreshRetryPauses = [Duration(seconds: 1), Duration(seconds: 3)];

  Future<_Refresh> _performRefresh() async {
    final refresh = refreshTokenReader?.call();

    // Nothing to exchange. Not a network problem — there is genuinely no
    // session to recover.
    if (refresh == null || refresh.isEmpty) return _Refresh.rejected;

    _lastRefreshFailure = null;
    for (var attempt = 0;; attempt++) {
      final outcome = await _exchange(refresh);
      final failure = _lastRefreshFailure;
      if (outcome != _Refresh.unavailable ||
          failure == null ||
          !_mayHaveBeenLost(failure) ||
          attempt >= refreshRetryPauses.length) {
        return outcome;
      }
      await Future<void>.delayed(refreshRetryPauses[attempt]);
    }
  }

  /// Whether a failed refresh could have been carried out on the server
  /// without the answer arriving — the case a prompt retry rescues.
  ///
  /// Not a 429: the server answered, and asking again at once is the thing it
  /// just refused.
  static bool _mayHaveBeenLost(DioException e) {
    final status = e.response?.statusCode;
    if (status != null) return status >= 500;
    return e.type != DioExceptionType.cancel &&
        e.type != DioExceptionType.badCertificate;
  }

  Future<_Refresh> _exchange(String refresh) async {
    _lastRefreshFailure = null;
    try {
      // A bare Dio: the interceptor above must not fire for this call.
      final response = await Dio(BaseOptions(
        baseUrl: _dio.options.baseUrl,
        contentType: 'application/json',
        connectTimeout: const Duration(seconds: 15),
        // Bounded, where it used to wait for ever. A reply that is never
        // coming is a reply the server may already have acted on: the token
        // was rotated and the answer died on the way. The server honours a
        // retry of the old token for `RefreshReplayGraceSeconds` (60), so the
        // retry has to happen inside that minute — which a request hanging on
        // a dead socket never lets it do (ADR-093, ADR-142).
        receiveTimeout: const Duration(seconds: 20),
        sendTimeout: const Duration(seconds: 15),
      )).post<dynamic>('/auth/refresh', data: {'refreshToken': refresh});

      final body = (response.data as Map?)?.cast<String, dynamic>();
      final token = body?['token'] as String?;

      // A 200 with no token in it. The server answered and the answer is
      // useless, which is not something waiting will fix.
      if (token == null || token.isEmpty) return _Refresh.rejected;

      onRefreshed?.call(token, body?['refreshToken'] as String?);
      return _Refresh.renewed;
    } on DioException catch (e) {
      // The distinction this whole enum exists for: did the *server* refuse
      // the token, or did the request never get an answer?
      final status = e.response?.statusCode;

      if (status == 401 || status == 403) return _Refresh.rejected;

      // 5xx, a timeout, a dead socket, DNS, a server still cold-starting.
      // Nobody has said this session is over.
      _lastRefreshFailure = e;
      return _Refresh.unavailable;
    }
  }

  Future<Map<String, dynamic>> _get(String path,
      [Map<String, dynamic>? query]) async {
    final res = await _guard(() => _dio.get<dynamic>(path, queryParameters: query));
    return _asMap(res);
  }

  /// Announced to the app because it changed something on the server.
  ///
  /// The HTTP verb *is* the classification, which is why this lives here rather
  /// than in a list of endpoints somebody has to keep up to date: a method
  /// added tomorrow that goes through [_post] is announced without anyone
  /// deciding that it should be (ADR-094).
  ///
  /// Only on success. A write that failed changed nothing, and telling every
  /// screen to refetch because a request was refused turns one error into a
  /// burst of requests.
  Future<Map<String, dynamic>> _post(String path, [Object? body]) async {
    final res = await _guard(() => _dio.post<dynamic>(path, data: body));
    onChanged?.call();
    return _asMap(res);
  }

  /// A call whose answer is 204, and whose body is therefore nothing.
  ///
  /// Kept apart from [_post] rather than folded into it: `_asMap` turns a body
  /// that is not a JSON object into an empty map, so a delete routed through it
  /// would report success for a response it never actually looked at.
  Future<void> _delete(String path) async {
    await _guard(() => _dio.delete<dynamic>(path));
    onChanged?.call();
  }

  Future<Map<String, dynamic>> _patch(String path, [Object? body]) async {
    final res = await _guard(() => _dio.patch<dynamic>(path, data: body));
    onChanged?.call();
    return _asMap(res);
  }

  Future<Map<String, dynamic>> _put(String path, [Object? body]) async {
    final res = await _guard(() => _dio.put<dynamic>(path, data: body));
    onChanged?.call();
    return _asMap(res);
  }

  Map<String, dynamic> _asMap(Response<dynamic> res) =>
      (res.data as Map?)?.cast<String, dynamic>() ?? <String, dynamic>{};

  /// Turns every failure into a typed [ApiException].
  ///
  /// Raw transport messages are deliberately **not** forwarded to the UI: they
  /// carry the base URL, internal host names and sometimes response bodies,
  /// which is information disclosure in a user-visible string. The `code` is
  /// what callers branch on; the message is a plain sentence the UI can show
  /// (`docs/07-SECURITY.md` §9).
  Future<Response<dynamic>> _guard(
    Future<Response<dynamic>> Function() call,
  ) async {
    try {
      return await call();
    } on DioException catch (e) {
      final status = e.response?.statusCode;
      final data = e.response?.data;

      // The failures a learner experiences as "the app is broken" — no
      // connection, the server falling over, being throttled — are reported
      // for the admin area (ADR-125). A 4xx with a code is the server
      // answering, not failing, and stays out of it.
      if (status == null || status >= 500 || status == 429) {
        final code = data is Map && data['error'] is Map
            ? ((data['error'] as Map)['code'] as String? ?? 'HTTP_$status')
            : status == null
                ? 'NETWORK'
                : 'HTTP_$status';
        AppSignals.apiFailed(
          code,
          e.requestOptions.path.replaceAll(
              RegExp(r'[0-9a-fA-F]{8}-[0-9a-fA-F-]{27}'), ':id'),
          status,
        );
      }

      // A structured error from our own backend is the one case where the
      // message is safe to show — the backend authored it for a user.
      if (data is Map && data['error'] is Map) {
        final error = (data['error'] as Map).cast<String, dynamic>();
        final code = error['code'] as String? ?? 'UNKNOWN';
        final message = error['message'] as String? ?? 'Request failed.';

        // The meaning checker's refusal carries more than a sentence: what it
        // would accept instead (ADR-074). A plain ApiException would drop that
        // and leave the learner told "no" with nothing to do about it.
        if (code == 'MEANING_REJECTED') {
          throw MeaningRejectedException(
            message: message,
            suggestions: (error['suggestions'] as List<dynamic>? ?? const [])
                .whereType<String>()
                .toList(),
            corrected: error['corrected'] as String?,
            statusCode: status,
          );
        }

        // A meaning that belongs to another word carries the words it does
        // belong to (ADR-101), because the useful answer is not "no" — it is
        // "that is `book`; shall I swap them?".
        if (code == 'MEANING_IS_ANOTHER_WORD') {
          throw MeaningIsAnotherWordException(
            message: message,
            candidates: (error['candidates'] as List<dynamic>? ?? const [])
                .whereType<Map<String, dynamic>>()
                .map(WordCandidate.fromJson)
                .toList(),
            statusCode: status,
          );
        }

        // Likewise for a word the checker does not think is English: the
        // spelling it thinks was meant is one tap away from being the word the
        // learner actually wanted (ADR-075).
        if (code == 'WORD_NOT_RECOGNIZED') {
          throw WordRejectedException(
            message: message,
            correctedWord: error['correctedWord'] as String?,
            statusCode: status,
          );
        }

        throw ApiException(code, message, statusCode: status);
      }

      // ASP.NET validation failures arrive as RFC 9110 ProblemDetails, with the
      // offending fields under `errors`. Flattening them here is what lets a
      // form say which field is wrong instead of "request failed".
      if (data is Map && data['errors'] is Map) {
        final fields = (data['errors'] as Map).cast<String, dynamic>();
        final messages = fields.values
            .whereType<List<dynamic>>()
            .expand((e) => e)
            .whereType<String>()
            .toList();

        throw ApiException(
          'VALIDATION_FAILED',
          messages.isEmpty ? 'Please check what you entered.' : messages.first,
          statusCode: status,
          fieldErrors: {
            for (final entry in fields.entries)
              entry.key: (entry.value as List<dynamic>? ?? const [])
                  .whereType<String>()
                  .toList(),
          },
        );
      }

      throw switch (e.type) {
        DioExceptionType.connectionTimeout ||
        DioExceptionType.sendTimeout ||
        DioExceptionType.receiveTimeout =>
          ApiException('TIMEOUT', 'The server took too long to respond.',
              statusCode: status),
        DioExceptionType.connectionError =>
          ApiException('NETWORK', 'No connection. Check your network.',
              statusCode: status),
        DioExceptionType.cancel =>
          ApiException('CANCELLED', 'Request cancelled.', statusCode: status),
        DioExceptionType.badCertificate => const ApiException(
            'INSECURE_CONNECTION',
            'The connection could not be trusted.',
          ),
        // 401 and 403 arrive with an empty body — the framework's own auth
        // challenge, not one of our error envelopes — so they are recognised by
        // status alone.
        _ => switch (status) {
            401 => ApiException('UNAUTHORIZED', 'Please sign in again.',
                statusCode: status),
            403 => ApiException(
                'FORBIDDEN', 'You do not have access to this.',
                statusCode: status),
            404 => ApiException('NOT_FOUND', 'That is no longer available.',
                statusCode: status),
            409 => ApiException('CONFLICT', 'That is not available right now.',
                statusCode: status),
            // Rate limited. The budget is per user and per minute, so waiting
            // genuinely resolves it — say so rather than showing a failure.
            429 => ApiException(
                'RATE_LIMITED',
                'Too many requests. Please wait a moment and try again.',
                statusCode: status),
            _ => ApiException(
                status != null && status >= 500 ? 'SERVER_ERROR' : 'UNKNOWN',
                status != null && status >= 500
                    ? 'Something went wrong on our side. Please try again.'
                    : 'Request failed. Please try again.',
                statusCode: status),
          },
      };
    } on FormatException {
      // The body was not the JSON we expect — a proxy error page, a truncated
      // response, or a contract mismatch. Never let it surface as a raw crash.
      throw const ApiException(
        'BAD_RESPONSE',
        'The server sent something we could not read.',
      );
    }
  }

  @override
  Future<AuthResponse> register({
    required String email,
    required String password,
    required String displayName,
    String? phoneCountryCode,
    String? phoneNumber,
  }) async =>
      AuthResponse.fromJson(await _post('/auth/register', {
        'email': email,
        'password': password,
        'displayName': displayName,
        if (phoneCountryCode != null && phoneCountryCode.isNotEmpty)
          'phoneCountryCode': phoneCountryCode,
        if (phoneNumber != null && phoneNumber.isNotEmpty)
          'phoneNumber': phoneNumber,
      }));

  @override
  Future<AuthResponse> login({
    required String email,
    required String password,
  }) async =>
      AuthResponse.fromJson(
          await _post('/auth/login', {'email': email, 'password': password}));

  @override
  Future<void> logout() async {
    await _post('/auth/logout');
  }

  @override
  Future<void> requestPasswordReset(String email) async {
    await _post('/auth/password/forgot', {'email': email});
  }

  @override
  Future<void> resetPassword({
    required String email,
    required String code,
    required String newPassword,
  }) async {
    await _post('/auth/password/reset', {
      'email': email,
      'code': code,
      'newPassword': newPassword,
    });
  }

  @override
  Future<UserProfile> me() async => UserProfile.fromJson(await _get('/me'));

  @override
  Future<UserProfile> verifyEmail(String code) async =>
      UserProfile.fromJson(await _post('/auth/email/verify', {'code': code}));

  @override
  Future<int> resendEmailCode() async {
    final body = await _post('/auth/email/resend', const <String, dynamic>{});
    return (body['resendAfterSeconds'] as num?)?.toInt() ?? 60;
  }

  @override
  Future<void> deleteAccount({required String password}) async {
    // Not through [_post]: that announces a change, and every screen on the
    // stack would refetch — with a token whose account no longer exists, which
    // the refresh logic reads as an expired session and says so on the way
    // out. The caller forgets the tokens instead.
    await _guard(() => _dio.post<dynamic>('/me/delete', data: {'password': password}));
  }

  @override
  Future<List<InterestOption>> interestOptions() async {
    final res = await _guard(() => _dio.get<dynamic>('/onboarding/interests'));
    return (res.data as List<dynamic>)
        .map((e) => InterestOption.fromJson((e as Map).cast<String, dynamic>()))
        .toList();
  }

  @override
  Future<UserProfile> saveInterests(List<String> interests) async =>
      UserProfile.fromJson(await _put('/me/interests', {'interests': interests}));

  @override
  Future<PlacementStep> startPlacement() async =>
      PlacementStep.fromJson(await _post('/placement/start', const {}));

  @override
  Future<PlacementStep> answerPlacement({
    required String sessionId,
    required String itemId,
    required String answer,
  }) async =>
      PlacementStep.fromJson(await _post('/placement/$sessionId/answer', {
        'itemId': itemId,
        'answer': answer,
      }));

  @override
  Future<PlacementResult> completePlacement(String sessionId) async =>
      PlacementResult.fromJson(
          await _post('/placement/$sessionId/complete', const {}));

  @override
  Future<HubState> hub() async {
    String? zone;
    try {
      zone = (await FlutterTimezone.getLocalTimezone()).identifier;
    } catch (_) {
      // The UTC offset header still reaches the API without a platform plugin.
    }
    return HubState.fromJson(await _get('/hub', {'timeZone': ?zone}));
  }

  @override
  Future<List<ReportSummary>> weeklyReports() async {
    final body = await _get('/weekly-reports');
    return (body['reports'] as List).cast<Map<String, dynamic>>()
        .map(ReportSummary.fromJson).toList();
  }

  @override
  Future<WeeklyReport> weeklyReport(String id) async => WeeklyReport.fromJson(
      await _get('/weekly-reports/${Uri.encodeComponent(id)}'));

  @override
  Future<void> markReportViewed(String id) =>
      _post('/weekly-reports/${Uri.encodeComponent(id)}/view');

  @override
  Future<StudentProgress> progress() async =>
      StudentProgress.fromJson(await _get('/progress'));

  @override
  Future<void> setWeeklyGoal(int days) =>
      _put('/progress/goal', {'days': days});

  @override
  Future<Journey> journey() async => Journey.fromJson(await _get('/journey'));

  /// Not through [_post]: that tells every screen to read again, and nothing
  /// any of them shows has changed.
  @override
  Future<void> journeySeen(String asOf) => _guard(
    () => _dio.post<dynamic>('/journey/seen', data: {'asOf': asOf}),
  );

  @override
  Future<DailyMission> dailyMission() async =>
      DailyMission.fromJson(await _get('/daily-mission'));

  @override
  Future<ReinforcementStart> startReinforcement(ReinforcementMode mode) async =>
      ReinforcementStart.fromJson(
          await _post('/daily-mission/reinforcement', {'mode': mode.wire}));

  @override
  Future<void> requestWeeklyFilm() => _post('/daily-mission/film');

  @override
  Future<WeeklyFilm> weeklyFilm() async =>
      WeeklyFilm.fromJson(await _get('/daily-mission/film'));

  @override
  Future<void> reportFilm({required bool watched}) => _post(
      '/daily-mission/film/progress', {'stage': watched ? 'WATCHED' : 'OPENED'});

  @override
  Future<WeeklyReviewSession> startFilmReview() async =>
      WeeklyReviewSession.fromJson(await _post('/daily-mission/film/review'));

  @override
  Future<List<WordCandidate>> lookupWord(String query) async {
    final res = await _guard(
      () => _dio.get<dynamic>('/words/lookup', queryParameters: {'q': query}),
    );
    return (res.data as List<dynamic>)
        .map((e) => WordCandidate.fromJson((e as Map).cast<String, dynamic>()))
        .toList();
  }

  @override
  Future<WordDefinition> defineWord(String word) async {
    final res = await _guard(
      () => _dio.get<dynamic>('/words/define', queryParameters: {'w': word}),
    );
    return WordDefinition.fromJson((res.data as Map).cast<String, dynamic>());
  }

  @override
  Future<Word> addWord(WordCandidate candidate) async =>
      // The sense id is the whole request. Sending the level, meaning or
      // definition would be pointless — the server re-resolves the sense
      // against the lexicon and stores its own row (ADR-012) — and sending them
      // anyway would suggest the client has a say in what a word means.
      Word.fromJson(await _post('/words', {
        'senseId': candidate.senseId,
        'text': candidate.text,
        'meaning': candidate.meaning,
      }));

  @override
  Future<Word> addWordWithMeaning({
    required String text,
    required String meaning,
  }) async =>
      // No sense id: there is no lexicon row for this meaning, which is the
      // point of the call. The server resolves `text` for the word's grammar
      // and stores `customMeaning` as written (ADR-072), after asking the
      // checker about it (ADR-074).
      Word.fromJson(await _post('/words', {
        'text': text,
        'customMeaning': meaning,
      }));

  @override
  Future<Word> addWordFromPassage({
    required String sessionId,
    required String word,
  }) async =>
      // Deliberately no meaning in the body. The server holds the glossary it
      // wrote for this passage and answers from that; sending a meaning would
      // only give it something to ignore, and would suggest the client had a
      // say in what the word meant (ADR-073).
      Word.fromJson(await _post('/words', {
        'text': word,
        'fromSessionId': sessionId,
      }));

  @override
  Future<Word> changeWordMeaning({
    required String wordId,
    required String meaning,
  }) async =>
      Word.fromJson(await _patch('/words/$wordId/meaning', {
        'meaning': meaning,
      }));

  @override
  Future<Word> replaceWord({
    required String wordId,
    required String meaning,
    required String senseId,
  }) async =>
      Word.fromJson(await _patch('/words/$wordId/meaning', {
        'meaning': meaning,
        'replaceWithSenseId': senseId,
      }));

  @override
  Future<void> deleteWord(String wordId) => _delete('/words/$wordId');

  @override
  Future<List<PlannedNotification>> syncNotifications({
    String? timeZone,
    required bool allowed,
    required bool enabled,
    required List<NotificationReport> reports,
  }) async {
    // Not `_post`: that announces a change, and this is asked *because* of one.
    final response =
        await _guard(() => _dio.post<dynamic>('/notifications/sync', data: {
              'timeZone': ?timeZone,
              'allowed': allowed,
              'enabled': enabled,
              'reports': [for (final r in reports) r.toJson()],
            }));
    return [
      for (final n in (_asMap(response)['notifications'] as List<dynamic>? ??
              const [])
          .whereType<Map<String, dynamic>>())
        PlannedNotification.fromJson(n),
    ];
  }

  @override
  Future<NotificationPreferences> notificationPreferences() async =>
      NotificationPreferences.fromJson(
          await _get('/notifications/preferences', const {}));

  @override
  Future<NotificationPreferences> saveNotificationPreferences(
      NotificationPreferences preferences) async {
    final response = await _guard(() => _dio.put<dynamic>(
        '/notifications/preferences', data: preferences.toJson()));
    return NotificationPreferences.fromJson(_asMap(response));
  }

  @override
  Future<WordPage> words({
    WordState? state,
    SkillType? skill,
    int page = 0,
    int? pageSize,
    int? offset,
    String? query,
  }) async =>
      WordPage.fromJson(await _get('/words', {
        if (state != null) 'state': state.wire,
        'skill': ?skill?.wire,
        if (query != null && query.trim().isNotEmpty) 'q': query.trim(),
        'page': page,
        'pageSize': ?pageSize,
        'offset': ?offset,
      }));

  @override
  Future<WordDetail> wordDetail(String wordId) async =>
      WordDetail.fromJson(await _get('/words/$wordId'));

  @override
  Future<SkillSession> startSession(
    SkillType skill, {
    bool practice = false,
  }) async =>
      SkillSession.fromJson(await _post(
        '/sessions/${skill.wire.toLowerCase()}/start'
        '${practice ? '?practice=true' : ''}',
      ));

  @override
  Future<AnswerResult> submitAnswer({
    required String sessionId,
    required String itemId,
    required String answer,
    int? timeMs,
  }) async =>
      AnswerResult.fromJson(await _post('/sessions/$sessionId/answer', {
        'itemId': itemId,
        'answer': answer,
        'elapsedMs': ?timeMs,
      }));

  @override
  Future<WarmupResult> answerWarmup({
    required String sessionId,
    required String wordId,
    required String answer,
  }) async =>
      WarmupResult.fromJson(
          await _post('/sessions/$sessionId/warmup/answer', {
        'wordId': wordId,
        'answer': answer,
      }));

  @override
  Future<SkillSession> resumeSession(String sessionId) async =>
      SkillSession.fromJson(await _get('/sessions/$sessionId'));

  @override
  Future<SkillSession> changeSessionLevel(
    String sessionId,
    CefrLevel level,
  ) async =>
      SkillSession.fromJson(await _post('/sessions/$sessionId/level', {
        'level': level.wire,
      }));

  @override
  Future<WritingEvaluation> submitWriting({
    required String sessionId,
    required String itemId,
    required String sentence,
    int? timeMs,
  }) async =>
      WritingEvaluation.fromJson(await _post('/sessions/$sessionId/writing', {
        'itemId': itemId,
        'answer': sentence,
        'elapsedMs': ?timeMs,
      }));

  @override
  Future<SpeakingTurn> submitSpeakingTurn({
    required String sessionId,
    required String transcript,
    int? timeMs,
  }) async =>
      SpeakingTurn.fromJson(await _post(
        '/sessions/$sessionId/speaking/turn',
        {'transcript': transcript, 'elapsedMs': ?timeMs},
      ));

  @override
  Future<String> transcribeSpeech(
    Uint8List audio, {
    String mimeType = 'audio/mp4',
  }) async {
    // The raw recording as the body, typed by its Content-Type — the backend
    // reads bytes, not a form. The send timeout is the one worth raising: a
    // minute of speech on a weak connection takes longer to upload than a
    // JSON body ever does.
    final res = await _guard(() => _dio.post<dynamic>(
          '/speech/transcribe',
          data: Stream.fromIterable([audio]),
          options: Options(
            contentType: mimeType,
            headers: {Headers.contentLengthHeader: audio.length},
            sendTimeout: const Duration(seconds: 60),
          ),
        ));
    return (_asMap(res)['text'] as String? ?? '').trim();
  }

  @override
  Future<SynthesizedSpeech> synthesizeSpeech(String text) async {
    // Not `_post`: rendering a voice changes nothing on the server, so it must
    // not announce a change and make every open screen reload (ADR-094).
    final res = await _guard(() => _dio.post<dynamic>(
          '/speech/synthesize',
          data: {'text': text},
        ));
    return SynthesizedSpeech.fromJson(_asMap(res));
  }

  @override
  Future<SessionResult> completeSession(String sessionId) async =>
      SessionResult.fromJson(await _post('/sessions/$sessionId/complete'));

  @override
  Future<void> abandonSession(String sessionId) async {
    await _post('/sessions/$sessionId/abandon');
  }

  @override
  Future<WeeklyReviewSession> startWeeklyReview() async =>
      WeeklyReviewSession.fromJson(await _post('/weekly-review/start'));

  @override
  Future<WeeklyReviewSession> startWeeklyReviewPractice() async =>
      WeeklyReviewSession.fromJson(
          await _post('/weekly-review/practice/start'));

  @override
  Future<ReviewAnswerResult> answerWeeklyReview({
    required String reviewId,
    required String itemId,
    required String answer,
    int? timeMs,
  }) async =>
      ReviewAnswerResult.fromJson(
        await _post('/weekly-review/$reviewId/answer', {
          'itemId': itemId,
          'answer': answer,
          'elapsedMs': ?timeMs,
        }),
      );

  @override
  Future<WeeklyReviewResult> completeWeeklyReview(String reviewId) async =>
      WeeklyReviewResult.fromJson(
          await _post('/weekly-review/$reviewId/complete'));

  @override
  Future<SkillLevel> updateSkillLevel({
    required SkillType skill,
    required CefrLevel level,
  }) async =>
      SkillLevel.fromJson(await _patch('/settings/skill-level', {
        'skill': skill.wire,
        'level': level.wire,
      }));

  @override
  Future<SkillLevel> updateDailyTarget({
    required SkillType skill,
    required int target,
  }) async =>
      SkillLevel.fromJson(await _patch('/settings/daily-target', {
        'skill': skill.wire,
        'target': target,
      }));

  @override
  Future<SpellingHints> updateSpellingHintStart(
          SpellingClueKind? start) async =>
      SpellingHints.fromJson(await _patch('/settings/spelling-hints', {
        'start': start?.wire ?? 'AUTO',
      }));

  @override
  Future<PublicConfig> config() async =>
      PublicConfig.fromJson(await _get('/config'));

  @override
  Future<AdminOverview> adminOverview({int? days}) async =>
      AdminOverview.fromJson(await _get('/admin/overview', {'days': ?days}));

  @override
  Future<AdminUserPage> adminUsers({
    String? query,
    int? days,
    int page = 0,
  }) async =>
      AdminUserPage.fromJson(await _get('/admin/users', {
        if (query != null && query.trim().isNotEmpty) 'q': query.trim(),
        'days': ?days,
        'page': page,
      }));

  @override
  Future<AdminUserDetail> adminUserDetail(String userId) async =>
      AdminUserDetail.fromJson(await _get('/admin/users/$userId'));

  @override
  Future<void> sendFeedback(String body, {FeedbackTopic? topic}) async {
    // The build travels with the message so the Owner is not left guessing
    // which version "it crashed" happened on (ADR-053).
    await _post('/feedback', {
      'body': body,
      'appVersion': AppEnvironment.version,
      'platform': AppEnvironment.platformName,
      if (topic != null) 'category': topic.wire,
    });
  }

  @override
  Future<int?> trackEvents(List<ClientEvent> events) async {
    if (events.isEmpty) return null;
    // Straight to Dio, not `_post`: telemetry changes nothing a screen shows,
    // so it must not announce a change (ADR-094), and its own failure must not
    // be reported as an api_error event about itself.
    try {
      final response = await _dio.post<dynamic>('/events', data: {
        'events': [for (final e in events) e.toJson()],
        'appVersion': AppEnvironment.version,
        'platform': AppEnvironment.platformName,
        // What this phone's clock reads now, so the server can take out
        // whatever it is wrong by and keep each event's real time.
        'sentAt': DateTime.now().toUtc().toIso8601String(),
      });
      return (_asMap(response)['sessionTimeoutMinutes'] as num?)?.toInt();
    } on DioException catch (e) {
      final status = e.response?.statusCode;
      if (status != null && status >= 400 && status < 500 && status != 401 && status != 429) {
        return null;
      }
      rethrow;
    }
  }

  @override
  Future<FeedbackPage> adminFeedback({bool? handledOnly, int page = 0}) async {
    final status = handledOnly == null
        ? ''
        : '&status=${handledOnly ? 'HANDLED' : 'NEW'}';

    return FeedbackPage.fromJson(
        await _get('/admin/feedback?page=$page&pageSize=50$status'));
  }

  @override
  Future<void> adminSetFeedbackHandled(String id, bool handled) async {
    await _patch('/admin/feedback/$id', {'handled': handled});
  }

  @override
  Future<ScheduleAdvance> adminAdvanceSchedule(
    String userId, {
    int days = 2,
  }) async =>
      ScheduleAdvance.fromJson(await _post(
        '/admin/users/$userId/advance-schedule',
        {'days': days},
      ));

  @override
  Future<AdminWordPage> adminUserWords(
    String userId, {
    WordState? state,
    String? query,
    int page = 0,
  }) async =>
      AdminWordPage.fromJson(await _get('/admin/users/$userId/words', {
        if (state != null) 'state': state.wire,
        if (query != null && query.trim().isNotEmpty) 'q': query.trim(),
        'page': page,
      }));

  @override
  Future<AdminWordJourney> adminWordJourney(String wordId) async =>
      AdminWordJourney.fromJson(await _get('/admin/words/$wordId'));

  @override
  Future<PlacementEvidence> adminPlacementEvidence(String userId) async =>
      PlacementEvidence.fromJson(
          await _get('/admin/users/$userId/placement'));
}

/// What came back when the app tried to renew an expired access token.
///
/// Three outcomes, not two, and the third is the whole point. Treating *any*
/// failed refresh as a dead session signs a learner out because their
/// connection dropped — which is the bug behind "after a while it asks me to
/// sign in again and I do not know why" (ADR-093).
enum _Refresh {
  /// A new access token is in hand; replay the original request.
  renewed,

  /// The server refused the refresh token. The session really is over.
  rejected,

  /// Nobody answered. The session is untouched and worth trying again.
  unavailable,
}
