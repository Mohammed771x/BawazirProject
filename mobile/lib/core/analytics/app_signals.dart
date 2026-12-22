import 'dart:async';

/// Things the app's lower layers notice and the tracker should hear about,
/// without either side importing the other (ADR-125).
///
/// The HTTP client cannot depend on the tracker — the tracker sends through
/// the HTTP client — and the notification plugin's tap callback has no
/// provider container at all. Both just announce here; the app root listens.
abstract final class AppSignals {
  static final StreamController<ApiFailureSignal> _apiFailures =
      StreamController<ApiFailureSignal>.broadcast();
  static final StreamController<String?> _notificationTaps =
      StreamController<String?>.broadcast();

  static Stream<ApiFailureSignal> get apiFailures => _apiFailures.stream;
  /// The payload of each notification tapped; null for one that had none.
  static Stream<String?> get notificationTaps => _notificationTaps.stream;

  static void apiFailed(String code, String path, int? status) =>
      _apiFailures.add(ApiFailureSignal(code, path, status));

  static void notificationTapped(String? payload) =>
      _notificationTaps.add(payload);
}

class ApiFailureSignal {
  const ApiFailureSignal(this.code, this.path, this.status);

  final String code;

  /// The route with ids replaced, so `/sessions/:id/answer` groups as one.
  final String path;
  final int? status;
}
