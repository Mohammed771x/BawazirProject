import Flutter
import UIKit
import UserNotifications

@main
@objc class AppDelegate: FlutterAppDelegate, FlutterImplicitEngineDelegate {
  /// Keeps the app running for a few seconds after it leaves the screen, so a
  /// request already on the wire gets its answer (ADR-142).
  ///
  /// iOS suspends an app within a few seconds of it going to the background,
  /// and a suspended app's sockets die with their replies unread. For most
  /// requests that costs a retry. For `/auth/refresh` it cost the session:
  /// the server had already rotated the token, the new pair died with the
  /// socket, and when the learner came back hours later the app presented the
  /// old token — which the server can only read as stolen, so it revoked them
  /// all and asked for a sign-in. Leaving the app is exactly when a refresh
  /// tends to be in flight, because leaving it sends the "App Time ended"
  /// event, and after fifteen idle minutes that request is the one that finds
  /// the access token expired.
  ///
  /// Observed through notifications rather than the UIApplicationDelegate
  /// methods: this app uses the scene lifecycle, under which
  /// `applicationDidEnterBackground` is never called.
  private var finishingRequests: UIBackgroundTaskIdentifier = .invalid

  /// Long enough for a refresh on a slow connection (the client gives it 20
  /// seconds), short of the ~30 seconds iOS allows before it ends the task.
  private let finishRequestsFor: TimeInterval = 25

  override func application(
    _ application: UIApplication,
    didFinishLaunchingWithOptions launchOptions: [UIApplication.LaunchOptionsKey: Any]?
  ) -> Bool {
    // Daily reminders (ADR-076). Without this delegate a notification that
    // arrives while the app is open is swallowed silently — which is exactly
    // the case a developer testing the feature hits first, and it looks like
    // nothing was ever scheduled.
    if #available(iOS 10.0, *) {
      UNUserNotificationCenter.current().delegate =
        self as? UNUserNotificationCenterDelegate
    }

    let centre = NotificationCenter.default
    centre.addObserver(
      self, selector: #selector(didEnterBackground),
      name: UIApplication.didEnterBackgroundNotification, object: nil)
    centre.addObserver(
      self, selector: #selector(willEnterForeground),
      name: UIApplication.willEnterForegroundNotification, object: nil)

    return super.application(application, didFinishLaunchingWithOptions: launchOptions)
  }

  func didInitializeImplicitFlutterEngine(_ engineBridge: FlutterImplicitEngineBridge) {
    GeneratedPluginRegistrant.register(with: engineBridge.pluginRegistry)
  }

  @objc private func didEnterBackground() {
    endFinishingRequests()
    let application = UIApplication.shared
    finishingRequests = application.beginBackgroundTask(
      withName: "wordos.finish-requests"
    ) { [weak self] in
      // iOS is out of patience: end it ourselves, or the app is killed.
      self?.endFinishingRequests()
    }
    DispatchQueue.main.asyncAfter(deadline: .now() + finishRequestsFor) { [weak self] in
      self?.endFinishingRequests()
    }
  }

  @objc private func willEnterForeground() {
    endFinishingRequests()
  }

  private func endFinishingRequests() {
    guard finishingRequests != .invalid else { return }
    UIApplication.shared.endBackgroundTask(finishingRequests)
    finishingRequests = .invalid
  }
}
