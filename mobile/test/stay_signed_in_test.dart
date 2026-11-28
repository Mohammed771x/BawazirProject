import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:wordos/app/wordos_app.dart';
import 'package:wordos/core/api/api_providers.dart';
import 'package:wordos/core/api/server_revision.dart';
import 'package:wordos/core/api/wordos_api.dart';
import 'package:wordos/core/models/models.dart';
import 'package:wordos/core/storage/token_store.dart';
import 'package:wordos/mock_backend/engine/mock_engine.dart';
import 'package:wordos/mock_backend/mock_wordos_api.dart';

import 'support/test_harness.dart';

/// "After two hours on the iPhone it asks me to sign in again" (ADR-142).
///
/// iOS ends a backgrounded app after a while, so coming back after a couple of
/// hours is a cold start: the stored session is read from the keychain and
/// confirmed with the server. Both of those can fail for reasons that have
/// nothing to do with the session — a weak signal, a slow server, a keychain
/// the phone has not unlocked yet — and every one of them used to land the
/// learner on the sign-in form. Some of them also deleted the tokens.
///
/// The rule these pin: **only the server refusing the session ends it.**
void main() {
  late MockEngine engine;
  late _StoredSession tokens;
  late _FlakyApi api;

  Future<void> boot(WidgetTester tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          ...testOverrides(),
          tokenStoreProvider.overrideWith((ref) => tokens),
          wordOsApiProvider.overrideWith((ref) {
            api = _FlakyApi(engine, tokens,
                onChanged: () =>
                    ref.read(serverRevisionProvider.notifier).bump());
            return api;
          }),
        ],
        child: const WordOsApp(),
      ),
    );
  }

  setUp(() async {
    engine = MockEngine();
    final signedIn = engine.login('demo@wordos.app', 'wordos123');
    // The mock issues no refresh token; a real session always has one.
    tokens = _StoredSession(signedIn.token, 'stored-refresh-token');
  });

  testWidgets('no signal at launch keeps the session and says so',
      (tester) async {
    _FlakyApi.mode = _Mode.offline;
    await boot(tester);
    await tester.pump(const Duration(milliseconds: 100));
    await tester.pump(const Duration(milliseconds: 100));

    expect(find.text('Welcome back'), findsNothing,
        reason: 'the sign-in form says the session ended, and it did not');
    expect(find.textContaining('No connection'), findsOneWidget);
    expect(find.textContaining('still signed in'), findsOneWidget);
    expect(find.text('Sign in with another account'), findsOneWidget);
    expect(tokens.refreshToken, isNotNull, reason: 'nothing was deleted');

    // The connection comes back; the screen retries on its own.
    _FlakyApi.mode = _Mode.online;
    await tester.pump(const Duration(seconds: 3));
    await tester.pumpAndSettle();

    expect(find.text('Skills Hub'), findsWidgets);
  });

  testWidgets('a keychain that has not answered is not an empty one',
      (tester) async {
    // A locked or pre-warming iPhone refuses keychain reads. That used to be
    // read as "no session" and showed the sign-in form.
    _FlakyApi.mode = _Mode.online;
    tokens.unreadableFor = 1;
    await boot(tester);
    await tester.pump(const Duration(milliseconds: 100));

    expect(find.text('Welcome back'), findsNothing);
    expect(find.textContaining('saved session'), findsOneWidget);
    expect(find.textContaining('still signed in'), findsOneWidget);

    await tester.pump(const Duration(seconds: 3));
    await tester.pumpAndSettle();

    expect(find.text('Skills Hub'), findsWidgets);
  });

  testWidgets('a session the server refused does end', (tester) async {
    // The other half: a revoked session must not live on the device.
    _FlakyApi.mode = _Mode.refused;
    await boot(tester);
    await tester.pumpAndSettle();

    expect(find.text('Welcome back'), findsOneWidget);
    expect(tokens.refreshToken, isNull);
  });

  testWidgets('another account can still be reached while offline',
      (tester) async {
    _FlakyApi.mode = _Mode.offline;
    await boot(tester);
    await tester.pump(const Duration(milliseconds: 200));

    await tester.tap(find.text('Sign in with another account'));
    await tester.pumpAndSettle();

    expect(find.text('Welcome back'), findsOneWidget);
    expect(tokens.refreshToken, isNull,
        reason: 'choosing to leave is signing out');
  });
}

enum _Mode { online, offline, refused }

/// A keychain holding a session, which can be told to refuse reads.
class _StoredSession extends TokenStore {
  _StoredSession(this._token, this._refresh);

  String? _token;
  String? _refresh;
  int unreadableFor = 0;

  @override
  String? get token => _token;

  @override
  String? get refreshToken => _refresh;

  @override
  Future<TokenRestore> restore() async {
    if (unreadableFor > 0) {
      unreadableFor--;
      return TokenRestore.unreadable;
    }
    return _refresh == null && _token == null
        ? TokenRestore.none
        : TokenRestore.found;
  }

  @override
  Future<void> save(String token, {String? refreshToken}) async {
    _token = token;
    if (refreshToken != null) _refresh = refreshToken;
  }

  @override
  Future<void> clear() async {
    _token = null;
    _refresh = null;
  }
}

/// The mock backend behind a connection that can drop, or a server that can
/// refuse the session — which, like the real API layer, drops the tokens.
class _FlakyApi extends MockWordOsApi {
  _FlakyApi(MockEngine engine, this._tokens, {super.onChanged})
      : super(
            engine: engine,
            tokenReader: () => _tokens.token,
            latencyScale: 0);

  static _Mode mode = _Mode.online;
  final _StoredSession _tokens;

  @override
  Future<UserProfile> me() async {
    switch (mode) {
      case _Mode.offline:
        throw const ApiException('NETWORK', 'No connection. Check your network.');
      case _Mode.refused:
        await _tokens.clear();
        throw const ApiException('UNAUTHORIZED', 'Please sign in again.',
            statusCode: 401);
      case _Mode.online:
        return super.me();
    }
  }
}
