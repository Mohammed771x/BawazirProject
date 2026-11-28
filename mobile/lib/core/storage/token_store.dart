import 'dart:async';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';

/// What [TokenStore.restore] found in the keystore.
enum TokenRestore {
  /// A session to carry on with: at least a refresh token.
  found,

  /// Nothing stored. The device has never been signed in, or signed out.
  none,

  /// The keystore did not answer. **Not** the same as [none]: on iOS the
  /// keychain refuses reads while the phone is locked or the app is being
  /// pre-warmed, and a slow one can miss the deadline. Reading that as "no
  /// session" sent learners to the sign-in form with their tokens still
  /// safely stored (ADR-142).
  unreadable,
}

/// Holds the session tokens in memory and mirrors them to the platform keystore
/// so the user stays signed in across app launches.
///
/// Two tokens, with different lifetimes and different jobs:
///
/// * the **access token** is short-lived and sent on every request;
/// * the **refresh token** is long-lived, sent only to `/auth/refresh`, and
///   rotated on each use — the server revokes the whole family if an already
///   used one is ever presented, so a stolen token is worth one call at most.
///
/// Both live in the keystore and nowhere else: never in preferences, never in
/// a log, never in a URL. The API implementations read them through callbacks,
/// which keeps session ownership out of the networking layer.
///
/// Because the refresh token rotates, **the keystore copy must never fall
/// behind the one in memory.** If it does, the next cold start presents a
/// token the server has already exchanged, which reads as theft and revokes
/// the session. That is why the items are readable and writable after the
/// first unlock rather than only while the phone is unlocked (ADR-142).
class TokenStore {
  TokenStore({FlutterSecureStorage? storage})
      : _storage = storage ?? const FlutterSecureStorage(iOptions: options);

  /// After the first unlock since boot, on this device only.
  ///
  /// The default was `unlocked`: the item exists only while the screen is
  /// unlocked. A refresh that completed a few seconds after the learner locked
  /// their iPhone therefore rotated the token on the server and failed to save
  /// the new one here — and the next launch replayed the old one and was
  /// signed out. `first_unlock` is what Apple recommends for items a
  /// background task needs; `_this_device` keeps the tokens out of backups, so
  /// restoring an old backup never replays an exchanged token either.
  static const options = IOSOptions(
    accessibility: KeychainAccessibility.first_unlock_this_device,
  );

  /// Where every installed copy before ADR-142 kept its tokens.
  ///
  /// The plugin puts the accessibility in its *queries*, so items written
  /// under the old class are invisible to a read under the new one. Without
  /// this, the update itself would have signed every iPhone learner out.
  static const legacyOptions = IOSOptions(
    accessibility: KeychainAccessibility.unlocked,
  );

  static const _accessKey = 'wordos.session.token';
  static const _refreshKey = 'wordos.session.refresh';

  /// How long one keystore call may take before it counts as unanswered.
  static const _deadline = Duration(seconds: 3);

  final FlutterSecureStorage _storage;
  String? _token;
  String? _refreshToken;

  String? get token => _token;

  String? get refreshToken => _refreshToken;

  /// Loads the stored session into memory.
  ///
  /// Tried a few times before giving up, because the failure it guards
  /// against — a keychain that is momentarily unavailable — clears by itself
  /// in about a second.
  Future<TokenRestore> restore() async {
    for (var attempt = 0; attempt < 3; attempt++) {
      if (attempt > 0) await Future<void>.delayed(const Duration(seconds: 1));
      try {
        _token = await _read(_accessKey);
        _refreshToken = await _read(_refreshKey);

        if (_token == null && _refreshToken == null) {
          await _migrateLegacy();
        }
        return _token == null && _refreshToken == null
            ? TokenRestore.none
            : TokenRestore.found;
      } catch (_) {
        // Keystore unavailable or too slow — try again, then say so.
        _token = null;
        _refreshToken = null;
      }
    }
    return TokenRestore.unreadable;
  }

  /// A read that never hangs the splash screen, and never mistakes silence
  /// for absence: a timeout throws, it does not return null.
  Future<String?> _read(String key, {IOSOptions? iOptions}) =>
      _storage.read(key: key, iOptions: iOptions).timeout(_deadline);

  /// Moves tokens written under [legacyOptions] to [options], once.
  ///
  /// Delete before writing, never after: the plugin deletes without regard to
  /// accessibility, so deleting the old item after writing the new one would
  /// remove both.
  Future<void> _migrateLegacy() async {
    final access = await _read(_accessKey, iOptions: legacyOptions);
    final refresh = await _read(_refreshKey, iOptions: legacyOptions);
    if (access == null && refresh == null) return;

    _token = access;
    _refreshToken = refresh;

    await _storage.delete(key: _accessKey).timeout(_deadline);
    await _storage.delete(key: _refreshKey).timeout(_deadline);
    await _persist(access, refresh);
  }

  Future<void> save(String token, {String? refreshToken}) async {
    _token = token;
    if (refreshToken != null) _refreshToken = refreshToken;
    try {
      await _persist(token, refreshToken);
    } catch (_) {
      // Non-fatal: the session still works for this app run.
    }
  }

  /// The refresh token first. It is the one that cannot be recovered: a stale
  /// access token is simply refreshed, a stale refresh token ends the session.
  Future<void> _persist(String? access, String? refresh) async {
    if (refresh != null) {
      await _storage.write(key: _refreshKey, value: refresh);
    }
    if (access != null) {
      await _storage.write(key: _accessKey, value: access);
    }
  }

  Future<void> clear() async {
    _token = null;
    _refreshToken = null;
    try {
      // The plugin's delete ignores accessibility, so this removes items under
      // the legacy class as well as the current one.
      await _storage.delete(key: _accessKey);
      await _storage.delete(key: _refreshKey);
    } catch (_) {
      // Ignore.
    }
  }
}
