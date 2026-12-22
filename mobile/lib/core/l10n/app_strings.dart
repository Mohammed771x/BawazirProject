import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../models/enums.dart';
import '../models/journey.dart';
import '../models/mission.dart';
import '../models/progress.dart';
import '../models/reminder.dart';
import '../models/review.dart';
import '../storage/app_preferences.dart';
import '../storage/preferences_providers.dart';

/// Lightweight bilingual strings (ADR-004).
///
/// The interface is English + Arabic with full RTL; the *learning content*
/// stays English and the word meanings stay Arabic, as the documents specify.
class AppStrings {
  const AppStrings(this.locale);

  final Locale locale;

  bool get isArabic => locale.languageCode == 'ar';

  /// The strings a session's own task instructions are written with.
  ///
  /// Usually these ones. A session whose server told it `'EN'` renders its
  /// instructions in English instead: from B1 up, a learner about to write
  /// English has already started in it, and an instruction in the language of
  /// the task is one less translation between them and the work (ADR-088).
  ///
  /// Only the instruction moves. The buttons, the headings and the errors
  /// around it stay in the interface's own language, because those are the app
  /// talking rather than the exercise.
  ///
  /// The decision is the server's; this only obeys it (rule R1). Anything other
  /// than `'EN'` — including null, and including a value this build has never
  /// heard of — leaves the learner's language alone.
  AppStrings forInstructions(String? language) =>
      language == 'EN' ? const AppStrings(Locale('en')) : this;

  String _(String en, String ar) => isArabic ? ar : en;

  // Brand & generic
  String get appName => 'WordOS';
  String get tagline =>
      _('Turn every word into language you can use.', 'حوّل كل كلمة إلى لغة تستطيع استخدامها.');
  String get continueLabel => _('Continue', 'متابعة');
  String get next => _('Next', 'التالي');
  String get done => _('Done', 'تم');
  String get cancel => _('Cancel', 'إلغاء');
  String get save => _('Save', 'حفظ');
  String get retry => _('Try again', 'إعادة المحاولة');
  String get close => _('Close', 'إغلاق');
  String get copy => _('Copy', 'نسخ');
  String get finish => _('Finish', 'إنهاء');
  String get start => _('Start', 'ابدأ');
  String get skip => _('Skip', 'تخطي');
  /// What went wrong, in the learner's language.
  ///
  /// The API answers with a stable `code` and an English sentence. The code is
  /// the contract; the sentence is a fallback for anything this app has not met
  /// yet — and it is only ever shown when there is nothing better, because an
  /// English error in an Arabic app reads as a crash (ADR-035).
  String apiError(String code, String fallback) => switch (code) {
        // Getting in.
        'INVALID_CREDENTIALS' => _(
            'Wrong email or password.',
            'البريد الإلكتروني أو كلمة المرور غير صحيحة.',
          ),
        // The server's own rule, said in the learner's language (ADR-054).
        'INVALID_PHONE' => _(
            'Enter a valid phone number.',
            'أدخل رقم هاتف صحيحًا.',
          ),
        'EMAIL_TAKEN' => _(
            'That email already has an account.',
            'يوجد حساب بهذا البريد الإلكتروني بالفعل.',
          ),
        // One sentence for every way a reset can fail — wrong, expired, spent,
        // or too many guesses. The server refuses to distinguish them, so
        // neither may this: a message that said "expired" rather than "wrong"
        // would tell a stranger that the code they guessed once existed
        // (ADR-078).
        'INVALID_RESET_CODE' => _(
            'That code is wrong or has expired. Request a new one.',
            'الرمز غير صحيح أو انتهت صلاحيته. اطلب رمزًا جديدًا.',
          ),
        'WEAK_PASSWORD' => passwordRequired,

        // Proving the email address (ADR-141).
        'INVALID_EMAIL_CODE' => _(
            'That code is not right. Check it and try again.',
            'الرمز غير صحيح. تحقّق منه وحاول مرة أخرى.',
          ),
        'EMAIL_CODE_EXPIRED' => _(
            'That code has expired or was tried too many times. Send a new one.',
            'انتهت صلاحية الرمز أو جُرِّب مرات كثيرة. أرسل رمزًا جديدًا.',
          ),
        'EMAIL_NOT_VERIFIED' => _(
            'Confirm your email address first.',
            'أكّد بريدك الإلكتروني أولًا.',
          ),
        'EMAIL_ALREADY_VERIFIED' => _(
            'Your email address is already confirmed.',
            'بريدك الإلكتروني مؤكَّد بالفعل.',
          ),

        // Deleting the account (ADR-140).
        'WRONG_PASSWORD' => _(
            'That password is not right.',
            'كلمة المرور غير صحيحة.',
          ),
        'STAFF_ACCOUNT' => _(
            'Staff accounts cannot be deleted from the app.',
            'حسابات فريق العمل لا تُحذف من التطبيق.',
          ),

        // Adding words.
        'WORD_ALREADY_ADDED' => alreadyInYourWords,

        // The Daily Mission (ADR-145): the day moved on under the screen.
        'EXERCISE_OPEN' => reinforcementBusy,
        'MODE_UNAVAILABLE' ||
        'NO_REINFORCEMENT_TODAY' ||
        'NO_FILM_TODAY' =>
          _(
            'Your mission has changed. Go back to see it as it is now.',
            'تغيّرت مهمتك. ارجع لتراها كما هي الآن.',
          ),
        'FILM_NOT_READY' => weeklyFilmMaking,
        'FILM_NOT_WATCHED' => weeklyFilmQuestionsLocked,
        'WORD_CHANGED' => _(
            'This word changed while you were editing it. Reopen it and try again.',
            'تغيّرت هذه الكلمة أثناء تعديلها. افتحها من جديد وحاول مرة أخرى.',
          ),
        // Shown only when the checker's own sentence is unavailable — it
        // normally says which spelling it thinks was meant (ADR-075).
        'WORD_NOT_RECOGNIZED' => _(
            'That does not look like an English word. Check the spelling.',
            'لا تبدو كلمة إنجليزية. تحقّق من الإملاء.',
          ),
        'WORD_NOT_FOUND' => _(
            'That word and meaning are not in the dictionary.',
            'هذه الكلمة بهذا المعنى غير موجودة في القاموس.',
          ),
        // The meaning is the learner's to write; the word is not (ADR-072).
        'MEANING_NOT_ARABIC' => _(
            'Write the meaning in Arabic.',
            'اكتب المعنى بالعربية.',
          ),
        // `BAD_WORD` is already answered under "Searching the dictionary"
        // below; the add endpoint raises the same code for the same reason.
        'BAD_SENSE' => _(
            'That is not a dictionary meaning.',
            'هذا ليس معنى من القاموس.',
          ),
        'MEANING_CHECK_UNAVAILABLE' => meaningCheckUnavailable,
        // The passage never explained this word — a name, a number. The sheet
        // falls back to the dictionary rather than showing this (ADR-073), so a
        // learner should not normally meet it.
        'NOT_IN_PASSAGE' => _(
            'This passage has no meaning recorded for that word.',
            'لا يوجد معنى مسجَّل لهذه الكلمة في هذا النص.',
          ),

        // Sessions.
        'NO_WORDS_DUE' => _(
            'Nothing is due for this skill yet.',
            'لا توجد كلمات مستحقة في هذه المهارة الآن.',
          ),
        'EMPTY_ANSWER' => _('Write a sentence first.', 'اكتب جملة أولًا.'),
        'EMPTY_TURN' => _('Say something first.', 'قل شيئًا أولًا.'),
        'SESSION_COMPLETE' => _(
            'This session is already finished.',
            'انتهت هذه الجلسة بالفعل.',
          ),
        'SESSION_NOT_FOUND' => _(
            'This session is no longer available.',
            'لم تعد هذه الجلسة متاحة.',
          ),
        'ITEM_NOT_CURRENT' => _(
            'That question is no longer the active one.',
            'لم يعد هذا السؤال هو السؤال الحالي.',
          ),
        'SESSION_STARTED' => _(
            'The level cannot change once the questions have begun.',
            'لا يمكن تغيير المستوى بعد بدء الأسئلة.',
          ),
        'RELEVEL_UNAVAILABLE' => _(
            'The passage could not be rewritten just now. Try again.',
            'تعذّرت إعادة صياغة النص الآن. حاول مرة أخرى.',
          ),

        // Interests and review.
        'NO_INTERESTS' => _(
            'Choose at least one interest.',
            'اختر اهتمامًا واحدًا على الأقل.',
          ),
        'TOO_MANY_INTERESTS' => _(
            'That is more interests than we can use.',
            'عدد الاهتمامات أكبر مما يمكن استخدامه.',
          ),
        'NO_WORDS_IN_PERIOD' => _(
            'No words were studied in this period.',
            'لا توجد كلمات دُرست في هذه الفترة.',
          ),
        'REVIEW_COMPLETE' => _(
            'This review is already finished.',
            'انتهت هذه المراجعة بالفعل.',
          ),
        'REVIEW_NOT_FOUND' => _(
            'This review is no longer available.',
            'لم تعد هذه المراجعة متاحة.',
          ),
        'PRACTICE_NOTHING_TO_PRACTISE' => _(
            'Finish a weekly review first, then its words can be practised.',
            'أكمل مراجعة أسبوعية أولًا، وبعدها تقدر تراجع كلماتها.',
          ),

        // Placement.
        'PLACEMENT_NOT_FOUND' => _(
            'This placement test is no longer available. Start it again.',
            'لم يعد اختبار تحديد المستوى هذا متاحًا. ابدأه من جديد.',
          ),
        'PLACEMENT_COMPLETE' => _(
            'You have already finished the placement test.',
            'لقد أنهيت اختبار تحديد المستوى بالفعل.',
          ),
        'PLACEMENT_INCOMPLETE' => _(
            'There are still questions left to answer.',
            'ما زالت هناك أسئلة لم تُجب عنها.',
          ),

        // ── The learner is not to blame, and waiting fixes it ──────────────
        //
        // These three are the whole reason 503 exists in this service: too many
        // people at once, not a fault. The wording says so, because "something
        // went wrong" invites the learner to think their answer was lost — and
        // nothing of theirs was even touched (ADR-051).
        'SERVER_BUSY' => _(
            'The server is busy right now. Try again in a moment.',
            'الخادم مشغول الآن. حاول بعد لحظات.',
          ),
        'AI_BUSY' => _(
            'Lessons are in high demand right now. Try again in a moment.',
            'الطلب على الدروس مرتفع الآن. حاول بعد لحظات.',
          ),
        'WRITING_CHECK_UNAVAILABLE' => _(
            'Could not check the meaning just now. Try again in a moment.',
            'تعذّر التحقق من المعنى الآن. حاول بعد لحظات.',
          ),
        'SESSION_STARTING' || 'SESSION_RACE' => _(
            'Your session is still being prepared. Try again in a moment.',
            'ما زال يجري تحضير جلستك. حاول بعد لحظات.',
          ),

        // ── The session ended somewhere else ───────────────────────────────
        //
        // Signing in again is the only way out of these, so they say that
        // rather than describing the mechanism. `REFRESH_REUSED` means a token
        // was presented twice and every session was revoked — the learner did
        // nothing wrong and does not need to be alarmed, they just need to
        // sign in.
        'INVALID_REFRESH' || 'REFRESH_REUSED' || 'UNAUTHORIZED' => _(
            'Your session has ended. Please sign in again.',
            'انتهت جلستك. يُرجى تسجيل الدخول مرة أخرى.',
          ),
        'FORBIDDEN' => _(
            'You do not have access to this.',
            'ليس لديك صلاحية للوصول إلى هذا.',
          ),

        // ── Connection ─────────────────────────────────────────────────────
        //
        // Separated on purpose. "No connection" is something the learner can
        // act on; "the server took too long" is not their doing and retrying
        // usually works. Collapsing both into one message sends people to
        // restart a router that was never the problem.
        'NETWORK' => _(
            'No connection. Check your internet and try again.',
            'لا يوجد اتصال. تحقّق من الإنترنت وحاول مرة أخرى.',
          ),
        'TIMEOUT' => _(
            'The connection is slow and the request timed out. Try again.',
            'الاتصال بطيء وانتهت مهلة الطلب. حاول مرة أخرى.',
          ),
        'INSECURE_CONNECTION' => _(
            'This connection could not be trusted, so it was stopped.',
            'تعذّر الوثوق بهذا الاتصال، لذا تم إيقافه.',
          ),
        'RATE_LIMITED' => _(
            'Too many requests. Wait a moment and try again.',
            'طلبات كثيرة جدًا. انتظر لحظة ثم حاول مرة أخرى.',
          ),

        // ── Nothing the learner can do anything about ──────────────────────
        //
        // Deliberately vague about the cause and specific about what happens
        // next. The detail lives in the server's log, where an attacker cannot
        // read it (docs/07-SECURITY.md §8) — and where it is of no use to a
        // learner anyway.
        'INTERNAL_ERROR' || 'SERVER_ERROR' => _(
            'Something went wrong on our side. Please try again.',
            'حدث خطأ لدينا. يُرجى المحاولة مرة أخرى.',
          ),
        // The response was not what this version of the app expects — an older
        // app against a newer API, or a captive-portal page instead of JSON.
        'BAD_RESPONSE' => _(
            'The app could not read the reply. Try updating the app.',
            'تعذّر على التطبيق قراءة الرد. جرّب تحديث التطبيق.',
          ),
        // Raised by the app about itself, never by the server.
        'UNEXPECTED' => somethingWentWrong,

        // ── Requests that should not have been sent ────────────────────────
        //
        // A learner cannot reach these by tapping: they mean this app sent
        // something the API refused. Shown plainly rather than as a fault the
        // learner must solve, because there is nothing for them to solve.
        'INVALID_PARAMETER' || 'INVALID_SKILL' || 'INVALID_LEVEL' ||
        'INVALID_STATE' || 'INVALID_STATUS' || 'WRONG_SKILL' ||
        'WRONG_ITEM_TYPE' || 'VALIDATION_FAILED' =>
          _(
            'That request could not be completed. Please try again.',
            'تعذّر إتمام هذا الطلب. يُرجى المحاولة مرة أخرى.',
          ),
        'ITEM_NOT_FOUND' => _(
            'That question is no longer available.',
            'لم يعد هذا السؤال متاحًا.',
          ),
        // A 409 that arrived with no body of its own, so there is no more
        // specific code to say what changed underneath.
        'CONFLICT' => _(
            'That is not available right now.',
            'هذا غير متاح في الوقت الحالي.',
          ),
        'UNKNOWN' => somethingWentWrong,
        'NOT_FOUND' || 'USER_NOT_FOUND' => _(
            'That is no longer available.',
            'لم يعد هذا متاحًا.',
          ),
        'NO_CONTENT' => _(
            'This session has no content to show.',
            'لا يوجد محتوى لعرضه في هذه الجلسة.',
          ),
        'NO_WARMUP' => _(
            'There is no warm-up for this session.',
            'لا توجد تهيئة لهذه الجلسة.',
          ),
        'LEVEL_NOT_ADJUSTABLE' || 'SKILL_NOT_LEVELLED' => _(
            'This skill does not have a level to change.',
            'هذه المهارة ليس لها مستوى يمكن تغييره.',
          ),

        // ── Searching the dictionary ───────────────────────────────────────
        'QUERY_TOO_LONG' => _(
            'That search term is too long.',
            'كلمة البحث طويلة جدًا.',
          ),
        'BAD_WORD' => _(
            'Enter a single word to look up.',
            'أدخل كلمة واحدة للبحث عنها.',
          ),
        'EMPTY_FEEDBACK' => _('Write a message first.', 'اكتب رسالة أولًا.'),

        // A cancelled request is the app tidying up after a screen the learner
        // already left. There is nobody to tell, and saying anything would be
        // an error message for something they did on purpose.
        'CANCELLED' => '',

        // Anything this app has not met. The server writes its sentences for a
        // learner to read, so the fallback is safe to show — but a blank one
        // would be a dialog with no text in it, so it never gets that far.
        _ => fallback.trim().isEmpty ? somethingWentWrong : fallback,
      };

  String get somethingWentWrong =>
      _('Something went wrong', 'حدث خطأ ما');
  String get loading => _('Loading…', 'جارٍ التحميل…');

  // ── Onboarding ────────────────────────────────────────────────────────────
  //
  // Short by design. A first-time learner decides whether to continue in a few
  // seconds, and a paragraph is the fastest way to lose them.
  String get onboardingWelcomeTitle =>
      _('Welcome to WordOS', 'أهلًا بك في WordOS');
  String get onboardingWelcomeBody => _(
        'Your own vocabulary, turned into real English you can actually use.',
        'مفرداتك الخاصة، تتحوّل إلى إنجليزية حقيقية تستطيع استخدامها فعلًا.',
      );

  String get onboardingWordsTitle =>
      _('Add the words you meet', 'أضف الكلمات التي تصادفها');
  String get onboardingWordsBody => _(
        'Not another memorisation app. WordOS keeps every word you add and '
            'brings it back until it sticks.',
        'ليس تطبيق حفظ آخر. يحتفظ WordOS بكل كلمة تضيفها ويعيدها إليك حتى '
            'ترسخ في ذاكرتك.',
      );

  String get onboardingSkillsTitle =>
      _('Practise the language, not flashcards', 'تدرّب على اللغة، لا البطاقات');
  String get onboardingSkillsBody => _(
        'Every word travels through reading, listening, speaking and writing — '
            'so you stop switching between apps.',
        'كل كلمة تمرّ عبر القراءة والاستماع والتحدث والكتابة — لتتوقف عن '
            'التنقل بين التطبيقات.',
      );

  String get onboardingStartTitle =>
      _('Ready when you are', 'جاهز عندما تكون مستعدًا');
  String get onboardingStartBody => _(
        'Create your account, take a short placement test, and start at the '
            'right level.',
        'أنشئ حسابك، واخضع لاختبار تحديد مستوى قصير، وابدأ من المستوى المناسب لك.',
      );

  String get onboardingCreateAccount =>
      _('Create your account', 'أنشئ حسابك');
  String get onboardingHaveAccount =>
      _('I already have an account', 'لديّ حساب بالفعل');

  // Auth
  String get phoneNumber => _('Phone number', 'رقم الهاتف');
  String get phoneRequired => _(
        'Enter your phone number so we can reach you.',
        'أدخل رقم هاتفك حتى نتمكن من التواصل معك.',
      );
  String get signIn => _('Sign in', 'تسجيل الدخول');
  String get signUp => _('Create account', 'إنشاء حساب');
  String get signOut => _('Sign out', 'تسجيل الخروج');

  /// The launch screen, when a stored session could not be confirmed yet
  /// (ADR-142). It says the learner is still signed in, because they are.
  String get sessionStalled => _(
      "Couldn't open your saved session yet.",
      'تعذّر فتح جلستك المحفوظة الآن.');
  String get stillSignedIn => _(
      "You're still signed in — we'll keep trying.",
      'ما زلت مسجّلًا دخولك، وسنعيد المحاولة تلقائيًا.');
  String get useAnotherAccount =>
      _('Sign in with another account', 'تسجيل الدخول بحساب آخر');
  String get signOutConfirm => _(
        'You will need to sign in again to continue learning.',
        'ستحتاج إلى تسجيل الدخول مرة أخرى لمتابعة التعلّم.',
      );
  String get email => _('Email', 'البريد الإلكتروني');
  String get password => _('Password', 'كلمة المرور');
  String get name => _('Your name', 'اسمك');
  String get welcomeBack => _('Welcome back', 'أهلًا بعودتك');
  String get createYourAccount => _('Create your account', 'أنشئ حسابك');
  String get noAccountYet =>
      _("Don't have an account?", 'ليس لديك حساب؟');
  String get alreadyHaveAccount =>
      _('Already have an account?', 'لديك حساب بالفعل؟');
  String get emailRequired => _('Enter your email', 'أدخل بريدك الإلكتروني');
  /// The **server's** rule, said before the request is sent.
  ///
  /// This used to say six while `RegisterRequest` required eight, so a
  /// seven-character password passed the form, was refused by the API, and came
  /// back as a validation failure that named no field — the learner was told
  /// their details were wrong without being told which, or how.
  ///
  /// Keep this number and [minPasswordLength] in step with `MinLength(8)` in
  /// `AuthEndpoints.RegisterRequest`.
  String get passwordRequired => _(
        'Password must be at least $minPasswordLength characters',
        'كلمة المرور $minPasswordLength أحرف على الأقل',
      );

  /// What the API will accept, so the form can refuse it first.
  static const int minPasswordLength = 8;

  // ── Forgotten password (ADR-078) ─────────────────────────────────────────

  String get forgotPassword =>
      _('Forgot your password?', 'نسيت كلمة المرور؟');
  String get resetPasswordTitle =>
      _('Reset your password', 'إعادة تعيين كلمة المرور');
  String get resetPasswordIntro => _(
        'Enter your email and we will send you a six-digit code.',
        'أدخل بريدك الإلكتروني وسنرسل لك رمزًا من ستة أرقام.',
      );
  String get sendCode => _('Send code', 'إرسال الرمز');

  /// Deliberately conditional — "**if** that email is registered".
  ///
  /// The server answers a registered address and an unknown one identically so
  /// that nobody can use this screen to discover who has an account, and this
  /// sentence is the client half of that promise. "We sent you a code" would
  /// give away the very thing the endpoint refuses to (ADR-078).
  String get resetCodeSentIfRegistered => _(
        'If that email is registered, a six-digit code is on its way. '
            'Check your inbox — and your spam folder.',
        'إن كان هذا البريد مسجَّلًا، فالرمز في طريقه إليك. '
            'تحقّق من بريدك — ومن مجلد الرسائل غير المرغوب فيها.',
      );
  String get enterCodeTitle => _('Enter the code', 'أدخل الرمز');
  String get resetCode => _('Six-digit code', 'الرمز المكوّن من ستة أرقام');
  String get resetCodeRequired =>
      _('Enter the six digits', 'أدخل الأرقام الستة');
  String get newPassword => _('New password', 'كلمة المرور الجديدة');
  String get confirmNewPassword =>
      _('Confirm new password', 'تأكيد كلمة المرور الجديدة');
  String get passwordsDoNotMatch =>
      _('The two passwords do not match', 'كلمتا المرور غير متطابقتين');
  String get setNewPassword => _('Set new password', 'تعيين كلمة المرور');
  String get resendCode => _('Send another code', 'إرسال رمز آخر');

  // ── Confirming the email address (ADR-141) ────────────────────────────────
  String get verifyEmailTitle =>
      _('Confirm your email', 'أكّد بريدك الإلكتروني');
  String verifyEmailIntro(String email) => _(
        'We sent a six-digit code to $email. Enter it to continue.',
        'أرسلنا رمزًا من ستة أرقام إلى $email. أدخله للمتابعة.',
      );
  String get verifyEmailNotThere => _(
        'Not there? Check your spam folder, or send another code.',
        'ما وصلك؟ تفقّد مجلد الرسائل غير المرغوب فيها، أو أرسل رمزًا آخر.',
      );
  String get verifyEmailButton => _('Confirm', 'تأكيد');
  String resendCodeIn(int seconds) => _(
        'Send another code in ${seconds}s',
        'إرسال رمز آخر بعد $seconds ث',
      );
  String get codeSentAgain =>
      _('A new code is on its way.', 'أرسلنا رمزًا جديدًا إلى بريدك.');
  String get wrongEmailSignOut => _(
        'Wrong email? Sign out and register again',
        'البريد غير صحيح؟ سجّل الخروج وأنشئ الحساب من جديد',
      );

  // ── Deleting the account (ADR-140) ────────────────────────────────────────
  String get accountSection => _('Account', 'الحساب');
  String get deleteAccount => _('Delete account', 'حذف الحساب');
  String get deleteAccountHint => _(
        'Permanently delete your account and all of its data',
        'احذف حسابك وكل بياناته نهائيًا',
      );
  String get deleteAccountTitle =>
      _('Delete your account?', 'حذف حسابك نهائيًا؟');
  String get deleteAccountBody => _(
        'This deletes your account and everything in it: your words, your '
            'progress in every skill, your sessions and levels, your reviews '
            'and your messages. It cannot be undone.',
        'سيُحذف حسابك وكل ما فيه: كلماتك، وتقدّمك في كل المهارات، وجلساتك '
            'ومستوياتك، ومراجعاتك ورسائلك. لا يمكن التراجع عن ذلك.',
      );
  String get deleteAccountPasswordPrompt =>
      _('Enter your password to confirm.', 'أدخل كلمة المرور للتأكيد.');
  String get deleteAccountConfirm => _('Delete permanently', 'احذف نهائيًا');
  String get accountDeleted =>
      _('Your account has been deleted.', 'تم حذف حسابك.');

  /// Says the sessions ended, because the learner will notice and should not
  /// have to wonder why.
  String get passwordChangedSignIn => _(
        'Password changed. You have been signed out everywhere — '
            'sign in with your new password.',
        'تم تغيير كلمة المرور. تم تسجيل خروجك من كل الأجهزة — '
            'سجّل الدخول بكلمة المرور الجديدة.',
      );
  String get demoHint => _(
        'Demo account: demo@wordos.app / wordos123',
        'حساب تجريبي: demo@wordos.app / wordos123',
      );

  // Onboarding
  String get interestsTitle => _('What interests you?', 'ما الذي يهمك؟');
  String get interestsSubtitle => _(
        'We use your interests to make the content feel relevant — never to force a topic.',
        'نستخدم اهتماماتك لجعل المحتوى قريبًا منك، دون فرض الموضوع على المحتوى.',
      );
  String get otherInterest => _('Other', 'أخرى');
  String get addInterest => _('Add an interest', 'أضف اهتمامًا');
  String get customInterestHint => _(
        'e.g. astronomy, cooking, chess',
        'مثال: الفلك، الطبخ، الشطرنج',
      );
  String get interestsPickMany => _(
        'Pick everything that applies — the more you choose, the more personal your content becomes.',
        'اختر كل ما ينطبق عليك — كلما اخترت أكثر، أصبح المحتوى أقرب إليك.',
      );
  String interestsSelectedCount(int count) => _(
        '$count selected — keep going if more apply.',
        'اخترت $count — أضف المزيد إن وُجد.',
      );
  String get interestsKeepAtLeastOne => _(
        'Keep at least one interest so we can shape your content.',
        'أبقِ اهتمامًا واحدًا على الأقل حتى نتمكن من تخصيص المحتوى.',
      );
  String get placementTitle => _('Placement test', 'اختبار تحديد المستوى');
  String get placementSubtitle => _(
        'A short check to find your starting point for each skill. It is not a certificate.',
        'اختبار قصير لتحديد نقطة البداية لكل مهارة، وليس شهادة نهائية.',
      );
  // Eight questions, and the app says eight. The note used to promise a test
  // that "stops as soon as it is sure", which was true of the twenty-question
  // version and is a strange thing to read on a fixed-length test (ADR-098).
  String get placementAdaptiveNote => _(
        'Eight questions, and they adapt to your answers — so the test finds '
            'your level without taking your evening.',
        'ثمانية أسئلة فقط، وتتكيّف مع إجاباتك — فيحدّد الاختبار مستواك دون أن يطول عليك.',
      );
  String placementApproxProgress(int current, int approxTotal) => _(
        '$current of $approxTotal',
        '$current من $approxTotal',
      );
  String get placementProvisional => _(
        'Provisional — we will confirm this from your first sessions',
        'مبدئي — سنؤكده من جلساتك الأولى',
      );
  // An estimate, said as an estimate. A placement result is the first thing
  // WordOS ever tells a learner about themselves, and "you are a beginner"
  // reads as a verdict on the person. The levels are the app's current guess,
  // they move with real performance, and the learner can change them — so all
  // three are said plainly.
  String get placementResultTitle =>
      _('Your estimated levels', 'مستوياتك التقديرية');
  String get placementEstimateNote => _(
        'A first, rough reading from eight questions — not a judgement of you. '
        'WordOS keeps adjusting it from your real sessions, and you can change '
        'any of these levels yourself in Settings.',
        'هذا تحليل مبدئي من ثمانية أسئلة — وليس حكمًا عليك. يواصل WordOS تعديله '
        'من جلساتك الفعلية، ويمكنك تعديل أيٍّ من هذه المستويات بنفسك من الإعدادات.',
      );
  String get spellingMeasured => _('Measured', 'مُقاسة');
  String spellingAccuracyLabel(int correct, int total) => _(
        '$correct of $total correct',
        '$correct من $total صحيحة',
      );
  String get startLearning => _('Start learning', 'ابدأ التعلم');
  String get writeYourAnswer => _('Write your answer', 'اكتب إجابتك');
  String get playAudio => _('Play audio', 'تشغيل الصوت');

  // Hub
  String get skillsHub => _('Skills Hub', 'مركز المهارات');
  String get todayProgress => _('Words added today', 'كلمات أضيفت اليوم');
  String get weeklyReview => _('Weekly Review', 'المراجعة الأسبوعية');
  String get weeklyReviewSubtitle => _(
        'Review this week\'s words. It measures memory only — it never changes your pipeline.',
        'مراجعة كلمات الأسبوع. للقياس فقط ولا تغيّر مسار الكلمات.',
      );
  String wordsDue(int count) => _(
        count == 1 ? '1 word ready' : '$count words ready',
        count == 1 ? 'كلمة واحدة جاهزة' : '$count كلمات جاهزة',
      );
  String get nothingDue => _('Nothing due yet', 'لا يوجد مستحق الآن');

  // ── Daily Mission (ADR-145) ────────────────────────────────────────────────

  /// A count of words as Arabic says it: one and two have forms of their own,
  /// three to ten take the plural, and from eleven the singular returns.
  String _words(int n) => _(
        n == 1 ? '1 word' : '$n words',
        switch (n) {
          1 => 'كلمة واحدة',
          2 => 'كلمتان',
          >= 3 && <= 10 => '$n كلمات',
          _ => '$n كلمة',
        },
      );

  String get dailyMission => _('Your Daily Mission', 'مهمتك اليومية');
  String missionHello(String name) =>
      name.isEmpty ? _('Hello!', 'مرحبًا!') : _('Hello, $name!', 'مرحبًا يا $name!');
  String get missionLetsGo =>
      _('Let\'s make progress today.', 'هيا نتقدم خطوة اليوم.');
  String get missionDone => _(
        'You finished today\'s mission. Well done!',
        'أكملت مهمة اليوم. أحسنت!',
      );
  String missionActivities(int done, int total) => _(
        '$done / $total activities completed',
        'أكملت $done من $total',
      );
  String get missionTotal => _('Total', 'الكل');
  String get missionCompleted => _('Completed', 'المكتمل');
  String get missionRemaining => _('Remaining', 'المتبقي');
  String missionProgressLabel(int percent) =>
      _('Today\'s progress: $percent percent', 'تقدم اليوم: $percent بالمئة');

  /// The guide's sentence about what to do first.
  String missionSuggestion(String name, SkillType skill, int words) {
    final ready = _(
      'Your ${skillName(skill)} activity is ready. '
          'You have ${_words(words)} waiting for you.',
      'نشاط ${skillName(skill)} جاهز، وفيه ${_words(words)} بانتظارك.',
    );
    if (name.isEmpty) return ready;
    return _('Let\'s get started, $name! $ready', 'لنبدأ يا $name! $ready');
  }

  String missionStart(SkillType skill) =>
      _('Start ${skillName(skill)}', 'ابدأ ${skillName(skill)}');
  String missionContinue(SkillType skill) =>
      _('Continue ${skillName(skill)}', 'تابع ${skillName(skill)}');
  String get missionOrChoose =>
      _('Or choose another activity', 'أو اختر نشاطًا آخر');
  String get missionTasks => _('Today\'s learning tasks', 'أنشطة اليوم');
  String missionWordsAvailable(int n) =>
      _('${_words(n)} available', '${_words(n)} بانتظارك');
  String missionSkillDone(int n) =>
      _('${_words(n)} done', 'أنجزت ${_words(n)}');
  String missionSkillPartly(int done, int total) =>
      _('$done of ${_words(total)} done', 'أنجزت $done من $total');
  String missionMoreWaiting(int n) => _(
        n == 1 ? '1 more word waiting for another day' : '$n more words waiting for another day',
        'وتنتظرك ${_words(n)} ليوم آخر',
      );

  /// On the hub's card: where today stands, in one line.
  String missionCardLine(MissionKind kind, {required bool done}) => done
      ? _('Done for today', 'اكتملت مهمة اليوم')
      : switch (kind) {
          MissionKind.coreSkillDuties =>
            _('Your activities for today, in one place', 'أنشطة يومك في مكان واحد'),
          MissionKind.reinforcement =>
            _('Strengthen the words you found hard', 'قوِّ الكلمات التي صعبت عليك'),
          MissionKind.weeklyFilm =>
            _('Your weekly English story is ready', 'قصتك الأسبوعية بانتظارك'),
          MissionKind.freePractice =>
            _('Nothing due — read or listen freely', 'لا واجبات — اقرأ أو استمع بحرية'),
        };

  /// Why today looks like this. The server sends the reason; the app says it.
  String? missionNotice(String? key) => switch (key) {
        'NO_DUTIES' => _(
            'Today you have no skills due for official practice. But you still '
                'have an opportunity to strengthen your vocabulary!',
            'لا توجد لديك اليوم مهارات مستحقة للتدريب الرسمي، لكن لديك فرصة '
                'لتقوية كلماتك!',
          ),
        'NO_WEEKLY_WORDS' => _(
            'Today is your film day, but you added no new words this week, so '
                'there is no film. Add words and next week\'s story will be '
                'made from them.',
            'اليوم يوم الفيلم، لكنك لم تضف كلمات جديدة هذا الأسبوع، فلا يوجد '
                'فيلم. أضف كلمات وستُصنع منها قصة الأسبوع القادم.',
          ),
        'RECENTLY_REVIEWED' => _(
            'Nothing is due, and you went over your difficult words recently. '
                'They need a few days to settle.',
            'لا شيء مستحق اليوم، وقد راجعت كلماتك الصعبة مؤخرًا. امنحها بضعة '
                'أيام لتثبت.',
          ),
        'NOTHING_DIFFICULT' => _(
            'Nothing is due, and no word is giving you trouble. Enjoy something '
                'in English!',
            'لا شيء مستحق اليوم، ولا توجد كلمة تصعب عليك. استمتع بشيء '
                'بالإنجليزية!',
          ),
        'NO_WORDS' => _(
            'Add your first words and your daily mission will be built from '
                'them.',
            'أضف كلماتك الأولى، وستُبنى منها مهمتك اليومية.',
          ),
        _ => null,
      };

  String reinforcementIntro(int n) => _(
        'We selected ${_words(n)} that you previously found difficult. '
            'Let\'s practise them in the way you prefer!',
        'اخترنا لك ${_words(n)} صعبت عليك سابقًا. راجعها بالطريقة التي تفضلها!',
      );
  String get reinforcementWords =>
      _('Your selected words', 'كلماتك المختارة');
  String missedTimes(int n) => _(
        n == 1 ? 'missed once' : 'missed $n times',
        switch (n) {
          1 => 'أخطأت فيها مرة',
          2 => 'أخطأت فيها مرتين',
          >= 3 && <= 10 => 'أخطأت فيها $n مرات',
          _ => 'أخطأت فيها $n مرة',
        },
      );
  String get reinforcementChoose =>
      _('Choose how to review', 'اختر طريقة المراجعة');
  String reinforcementTitle(ReinforcementMode mode) => switch (mode) {
        ReinforcementMode.multipleChoice =>
          _('Test your memory', 'اختبر ذاكرتك'),
        ReinforcementMode.reading =>
          _('Read your vocabulary', 'اقرأ كلماتك'),
        ReinforcementMode.listening =>
          _('Listen to your vocabulary', 'استمع إلى كلماتك'),
      };
  String reinforcementBody(ReinforcementMode mode) => switch (mode) {
        ReinforcementMode.multipleChoice => _(
            'Let\'s see how much you remember! Multiple-choice questions on '
                'your difficult words.',
            'لنرَ كم تتذكر! أسئلة اختيار من متعدد على كلماتك الصعبة.',
          ),
        ReinforcementMode.reading => _(
            'Discover your difficult words inside an interesting English story.',
            'اكتشف كلماتك الصعبة داخل قصة إنجليزية ممتعة.',
          ),
        ReinforcementMode.listening => _(
            'Improve your listening while meeting the words you found difficult.',
            'طوّر استماعك وأنت تلتقي بالكلمات التي صعبت عليك.',
          ),
      };
  String get reinforcementBusy => _(
        'Finish the exercise you have open at this skill first.',
        'أكمل أولًا التمرين المفتوح لديك في هذه المهارة.',
      );
  String get reinforcementNote => _(
        'Extra practice: it never changes a word\'s progress.',
        'تدريب إضافي: لا يغيّر مسار أي كلمة.',
      );
  String missionAccuracy(int percent) =>
      _('First try: $percent%', 'من أول محاولة: $percent%');

  String get missionFreeTitle =>
      _('Read or listen freely', 'اقرأ أو استمع بحرية');
  String get missionFreeBody => _(
        'A passage made for your level, with no assigned words.',
        'نص يناسب مستواك، دون كلمات محددة.',
      );
  String get backToMission => _('Back to your mission', 'العودة إلى مهمتك');

  // ── The weekly film (ADR-146) ──────────────────────────────────────────────
  String get weeklyFilm => _('Film of the Week', 'فيلم الأسبوع');
  String get weeklyExperience =>
      _('Your weekly vocabulary experience', 'تجربة كلماتك الأسبوعية');
  String get weeklyFilmIntro => _(
        'Watch your vocabulary come to life in a story written from the words '
            'you added this week.',
        'شاهد كلماتك تنبض بالحياة في قصة كُتبت من الكلمات التي أضفتها هذا '
            'الأسبوع.',
      );
  String get weeklyFilmMaking => _(
        'Your story is being written and voiced. It takes about a minute — you '
            'can leave this screen.',
        'تُكتب قصتك وتُسجَّل أصواتها الآن. يستغرق ذلك نحو دقيقة، ويمكنك مغادرة '
            'الشاشة.',
      );
  String get weeklyFilmFailed => _(
        'We could not make this week\'s film. You can still answer questions '
            'about your words.',
        'تعذّر إعداد فيلم هذا الأسبوع. يمكنك مع ذلك الإجابة عن أسئلة كلماتك.',
      );
  String get weeklyFilmRetry => _('Try making it again', 'حاول إعداده مجددًا');
  String get weeklyFilmWatch => _('Watch the film', 'شاهد الفيلم');
  String get weeklyFilmReplay => _('Watch again', 'شاهد مرة أخرى');
  String get weeklyFilmQuestions =>
      _('Questions about the film', 'أسئلة عن الفيلم');
  String get weeklyFilmQuestionsBody => _(
        'The story, and every word you added this week.',
        'عن القصة، وعن كل كلمة أضفتها هذا الأسبوع.',
      );
  String get weeklyFilmQuestionsLocked => _(
        'They open when you have watched the film.',
        'تُفتح بعد مشاهدة الفيلم.',
      );
  String get weeklyFilmSubtitles =>
      _('English subtitles', 'نص الحوار بالإنجليزية');
  String get weeklyFilmYourWords =>
      _('Your words in this film', 'كلماتك في هذا الفيلم');
  String weeklyFilmCoverage(int used, int total) => _(
        '$used of $total of your words are in the film',
        'في الفيلم $used من كلماتك الـ$total',
      );
  String get weeklyFilmNotUsed =>
      _('not in this film', 'لم تظهر في هذا الفيلم');
  // A recorded sample, in a tester's build only.
  String get filmPreviewBadge => _('Preview', 'عرض تجريبي');
  String get filmPreviewCard => _(
        'A sample of what is coming: a short story made from your own words.',
        'نموذج لما سيأتي: قصة قصيرة تُصنع من كلماتك أنت.',
      );
  String get filmPreviewNote => _(
        'This is a recorded sample with sample words. When the film is ready, '
            'yours will come every week from the words you added, with '
            'questions about it at the end.',
        'هذا نموذج مسجَّل بكلمات للتجربة. عندما يجهز الفيلم، سيأتيك كل أسبوع '
            'فيلم من الكلمات التي أضفتها، وفي نهايته أسئلة عنه.',
      );
  String get filmPreviewWords =>
      _('The words in this film', 'كلمات هذا الفيلم');
  String get weeklyFilmTheEnd => _('The End', 'النهاية');
  String get weeklyFilmWords =>
      _('Words you added this week', 'كلمات أضفتها هذا الأسبوع');

  /// What a question after the film asks for.
  String reviewQuestion(ReviewQuestionKind kind) => switch (kind) {
        ReviewQuestionKind.meaning =>
          _('What does this word mean?', 'ما معنى هذه الكلمة؟'),
        ReviewQuestionKind.context =>
          _('What did it mean in the film?', 'ماذا كانت تعني في الفيلم؟'),
        ReviewQuestionKind.gap =>
          _('Which of your words was said here?', 'أي كلماتك قيلت هنا؟'),
        ReviewQuestionKind.story =>
          _('What happened in the story?', 'ماذا حدث في القصة؟'),
      };
  String filmPlace(String place) => switch (place) {
        'kitchen' => _('The kitchen', 'المطبخ'),
        'living_room' => _('The living room', 'غرفة الجلوس'),
        'garden' => _('The garden', 'الحديقة'),
        'park' => _('The park', 'المتنزه'),
        'classroom' => _('The classroom', 'الصف'),
        'clinic' => _('The clinic', 'العيادة'),
        'street' => _('The street', 'الشارع'),
        'cafe' => _('The café', 'المقهى'),
        _ => place,
      };
  String filmTime(String time) => switch (time) {
        'evening' => _('Evening', 'المساء'),
        'night' => _('Night', 'الليل'),
        _ => _('Daytime', 'النهار'),
      };

  /// The challenge, before it opens (ADR-089).
  ///
  /// A word is not reviewable the day it is added, so a learner's first week
  /// has no challenge in it. Naming the day is what turns that from a feature
  /// that appears broken into one that is obviously coming.
  String challengeOpensOn(String when) =>
      _('Opens on $when', 'يفتح في $when');

  // ── Practice after the challenge (ADR-120) ─────────────────────────────────
  String practiseWeekWords(int count) => _(
        count == 1
            ? 'Done for this week — practise its word again'
            : 'Done for this week — practise its $count words again',
        count == 1
            ? 'أكملت مراجعة هذا الأسبوع — راجع كلمتها مرة ثانية'
            : 'أكملت مراجعة هذا الأسبوع — راجع كلماتها ($count) مرة ثانية',
      );
  String nextChallengeOn(String when) =>
      _('Next weekly review: $when', 'المراجعة الأسبوعية القادمة: $when');
  String get practiceTitle => _('Word practice', 'مراجعة الكلمات');
  String get practiceDoesNotCount => _(
        'Practice only. It is not your weekly review, and it changes nothing.',
        'هذا تمرين فقط، لا يُحسب مراجعة أسبوعية ولا يغيّر أي شيء.',
      );
  String get practiceScore => _('Practice score', 'نتيجة التمرين');

  /// Said before they start, not discovered after they finish.
  String challengeMoreAfterThis(int count) => _(
        count == 1
            ? '1 more word waiting after these'
            : '$count more words waiting after these',
        count == 1
            ? 'كلمة أخرى تنتظر بعد هذه'
            : '$count كلمات أخرى تنتظر بعد هذه',
      );
  String nextDue(String when) =>
      _('Next on $when', 'التالي في $when');
  String get openSkill => _('Start session', 'ابدأ الجلسة');

  // Words
  String get addWord => _('Add word', 'إضافة كلمة');
  String get vocabulary => _('Vocabulary', 'المفردات');
  // The field takes either language: an Arabic word returns the English words
  // that mean it, so a learner who knows what they want to say can still find
  // it (ADR-034).
  String get typeWord => _(
        'Type a word — in English or Arabic',
        'اكتب كلمة — بالإنجليزية أو بالعربية',
      );
  String get chooseWord => _('Choose a word', 'اختر كلمة');
  String get chooseMeaning => _(
        'Which meaning do you mean?',
        'ما المعنى الذي تقصده؟',
      );
  String get chooseMeaningSubtitle => _(
        'A word with two meanings is two different learning journeys.',
        'الكلمة بمعنيين تعني رحلتي تعلّم مختلفتين.',
      );
  String wordNotFound(String query) => _(
        '"$query" is not in the dictionary',
        '«$query» غير موجودة في القاموس',
      );
  /// Not a refusal any more (ADR-075) — an offer.
  ///
  /// The dictionary is a machine join with holes in it, and the word a learner
  /// most wants is often exactly the one that fell down one. So this says what
  /// happens next rather than apologising for a limit.
  String get wordNotFoundBody => _(
        'It is not in our dictionary — but you can still add it. Write what it '
        'means and we will check the word and the meaning together.',
        'غير موجودة في قاموسنا، لكن يمكنك إضافتها. اكتب معناها وسنتحقق من '
        'الكلمة والمعنى معاً.',
      );
  String get wordAdded => _('Added to the learning pipeline', 'أُضيفت إلى مسار التعلّم');
  String get analyzingWord =>
      _('Analyzing the word…', 'جارٍ تحليل الكلمة…');
  String get learning => _('Learning', 'قيد التعلّم');
  String get active => _('Active', 'نشطة');
  String get archived => _('Archived', 'مؤرشفة');
  String get noWordsYet => _('No words here yet', 'لا توجد كلمات هنا بعد');
  // My Words (Part 2 §42–§46). One list, searchable — the pipeline states are
  // how the system thinks about a word, not how a learner looks one up.
  String get myWords => _('My words', 'كلماتي');
  String get searchYourWords =>
      _('Search your words', 'ابحث في كلماتك');
  String get noWordsMatch =>
      _('No words match that search', 'لا توجد كلمات تطابق البحث');
  String wordCount(int count) => _(
        count == 1 ? '1 word' : '$count words',
        count == 1 ? 'كلمة واحدة' : '$count كلمة',
      );
  String get wordKnown => _('Known', 'مُتقنة');
  String get wordJourney => _('Word journey', 'رحلة الكلمة');
  String get exposure => _('Exposure', 'مرات الاستخدام');
  String get addedOn => _('Added', 'أُضيفت');
  String get spellingSuggestion => _('Did you mean', 'هل تقصد');

  // ── My progress (ADR-148) ─────────────────────────────────────────────────
  String get weeklyReports => _('Weekly reports', 'التقارير الأسبوعية');
  String get weeklyReport => _('Weekly report', 'التقرير الأسبوعي');
  String get reportReady => _('Your weekly report is ready', 'تقريرك الأسبوعي جاهز');
  String get reportWaiting => _(
    'Your first report will appear here after the learning week ends.',
    'سيظهر تقريرك الأول هنا عند انتهاء أسبوع التعلّم.',
  );
  String get reportGrowth => _('Vocabulary growth', 'نموّ مفرداتك');
  String get practicedWords => _('Words practiced', 'كلمات تدرّبت عليها');
  String get completedAllSkills => _('Passed all five skills', 'كلمات اجتازت المهارات الخمس');
  String get reportMissions => _('Daily missions completed', 'المهام اليومية المكتملة');
  String get reportAttempts => _('Scored attempts', 'محاولات خضعت للتقييم');
  String get reportRetries => _('Share of attempts that were retries', 'نسبة الإعادات من المحاولات');
  String get reportReviewed => _('Words reviewed', 'كلمات راجعتها');
  String get reportCorrect => _('Correct answers', 'إجابات صحيحة');
  String get reportIncorrect => _('Incorrect answers', 'إجابات غير صحيحة');
  String get reportPrevious => _('Previous reports', 'التقارير السابقة');
  String get reportDayOff => _('No completed activity', 'لا يوجد نشاط مكتمل');
  String get reportDayOn => _('Activity completed', 'أكملت نشاطًا');
  String get reportSkillHint => _(
    'Speaking counts assessed words. A dash means there were no scored answers.',
    'يُقاس التحدّث بالكلمات التي جرى تقييمها. تعني الشرطة عدم وجود إجابات للتقييم.',
  );
  String reportWas(String value) => _('Last week $value', 'الأسبوع الماضي $value');
  String _reportWords(int n) => isArabic && n == 2 ? 'كلمتين' : _words(n);
  String reportMessage(String key, int days, int practiced, int activated, int added) =>
      switch (key) {
        'GOAL' => _(
          'You reached your goal with ${_days(days)} of learning. Keep that rhythm next week!',
          'حقّقت هدفك وتعلّمت في ${_inDays(days)}. حافظ على هذا الانتظام الأسبوع القادم!',
        ),
        'ACTIVATED' => _(
          'You practiced ${_reportWords(practiced)} and added ${_reportWords(activated)} to your active vocabulary. Try using one in a sentence.',
          'تدرّبت على ${_reportWords(practiced)} وأضفت ${_reportWords(activated)} إلى مفرداتك النشطة. جرّب استخدام إحداها في جملة.',
        ),
        'PRACTICED' => _(
          'You practiced ${_reportWords(practiced)}. Start next week by recalling one without a hint.',
          'تدرّبت على ${_reportWords(practiced)}. ابدأ الأسبوع القادم بتذكّر إحداها دون تلميح.',
        ),
        'ADDED' => _(
          'You added ${_reportWords(added)}. Try one in your next reading exercise.',
          'أضفت ${_reportWords(added)}. جرّب إحداها في تمرين القراءة القادم.',
        ),
        'LEARNED' => _(
          'You learned on ${_days(days)}. Pick a day for your next exercise.',
          'تعلّمت في ${_inDays(days)}. اختر يومًا لتمرينك القادم.',
        ),
        _ => _(
          'No completed activities this week. A short reading exercise is a good way to start.',
          'لم تُكمل نشاطًا هذا الأسبوع. ابدأ بتمرين قراءة قصير.',
        ),
      };

  String get myProgress => _('Progress', 'تقدمي');
  String _days(int n) => _(
        n == 1 ? '1 day' : '$n days',
        switch (n) {
          1 => 'يوم واحد',
          2 => 'يومان',
          >= 3 && <= 10 => '$n أيام',
          _ => '$n يومًا',
        },
      );
  String dayCount(int n) => _days(n);

  /// The same after a preposition, where Arabic's dual changes: «من يومين».
  String _inDays(int n) => isArabic && n == 2 ? 'يومين' : _days(n);
  String percent(double share) => '${(share * 100).round()}%';
  String minutes(double? value) {
    if (value == null) return _('not measured', 'غير مقيس');
    final total = value.round();
    if (value > 0 && total == 0) {
      return _('under a minute', 'أقل من دقيقة');
    }
    final (h, m) = (total ~/ 60, total % 60);
    if (h == 0) return _('$m min', '$m د');
    return m == 0 ? _('$h h', '$h س') : _('$h h $m min', '$h س $m د');
  }

  String get progressEmptyTitle =>
      _('Your progress starts here', 'من هنا يبدأ تقدمك');
  String get progressEmptyBody => _(
        'Add your first word and finish an exercise. What you learn will show '
            'up on this page.',
        'أضف كلمتك الأولى وأكمل تمرينًا، وسيظهر ما تتعلمه في هذه الصفحة.',
      );

  String get myVocabulary => _('My vocabulary', 'مفرداتي');
  String get wordsAdded => _('Words added', 'كلمات أضفتها');
  String get wordsInProgress => _('In progress', 'قيد التعلّم');
  String get wordsActive => _('Active words', 'كلمات نشطة');
  String get wordsActiveHint =>
      _('Passed all five skills', 'أكملت المهارات الخمس');
  String get wordsAwaiting => _('Ready to practise', 'جاهزة للتدريب');
  String get wordsAwaitingHint => _('Open them now', 'افتح تمارينها الآن');
  String wordsArchivedNote(int n) => _(
        '${_words(n)} you mastered moved to the archive after your level rose.',
        'انتقلت ${_words(n)} أتقنتها إلى الأرشيف بعد ارتفاع مستواك.',
      );
  String wordsNextReady(String when) => _(
        'Nothing to practise now. The next words open on $when.',
        'لا كلمات جاهزة الآن، وتُفتح الكلمات التالية في $when.',
      );

  String get thisWeek => _('This week', 'هذا الأسبوع');
  String get currentStreak => _('Current streak', 'السلسلة الحالية');
  String get longestStreak => _('Longest streak', 'أطول سلسلة');
  String get streakKeepAlive => _(
        'Finish one activity today to keep your streak.',
        'أكمل نشاطًا واحدًا اليوم لتحافظ على سلسلتك.',
      );
  String get streakStart => _(
        'Finish one activity today to start a streak.',
        'أكمل نشاطًا واحدًا اليوم لتبدأ سلسلتك.',
      );
  String get streakDoneToday =>
      _('You learned today. Well done!', 'تعلّمت اليوم، أحسنت!');
  String get weeklyGoal => _('Weekly goal', 'هدف الأسبوع');
  String weeklyGoalProgress(int done, int goal) => _(
        '$done of ${_days(goal)}',
        '$done من ${_inDays(goal)}',
      );
  String get weeklyGoalMet =>
      _('Goal reached this week!', 'حققت هدف هذا الأسبوع!');
  String get weeklyGoalChange => _('Change goal', 'تغيير الهدف');
  String get weeklyGoalAsk => _(
        'How many days a week do you want to learn?',
        'كم يومًا في الأسبوع تريد أن تتعلم؟',
      );
  String get activityByDay => _('Activities by day', 'الأنشطة حسب اليوم');
  String get legendLessons =>
      _('Exercises and reviews', 'تمارين ومراجعات');
  String get legendPractice => _('Practice', 'تدريب إضافي');
  String dayActivityLabel(String day, int n) => _(
        '$day: ${n == 1 ? '1 activity' : '$n activities'}',
        '$day: $n ${n >= 3 && n <= 10 ? 'أنشطة' : 'نشاط'}',
      );
  String get learningDays => _('Learning days', 'أيام التعلّم');
  String get sessionsCompleted => _('Exercises finished', 'تمارين مكتملة');
  String get skillsCompletedLabel => _('Skills passed', 'مهارات اجتزتها');
  String get wordsActivatedLabel => _('Became active', 'أصبحت نشطة');
  String get learningTime => _('Learning time', 'وقت التعلّم');
  String learningTimeTotal(String? time, int sessions, int days) => _(
        'In total: ${time == null ? '' : '$time, '}${sessions == 1 ? '1 exercise' : '$sessions exercises'} '
            'over ${_days(days)}.',
        'منذ البداية: ${time == null ? '' : '$time، و'}$sessions ${sessions >= 3 && sessions <= 10 ? 'تمارين' : 'تمرين'}'
            ' في ${_inDays(days)}.',
      );

  String get comparedWithLastWeek =>
      _('Compared with last week', 'مقارنةً بالأسبوع الماضي');
  String get comparedSameMoment => _(
        'Up to the same time last week.',
        'حتى الوقت نفسه من الأسبوع الماضي.',
      );
  String metricLabel(ProgressMetric metric) => switch (metric) {
        ProgressMetric.accuracy => _('Accuracy', 'الدقة'),
        ProgressMetric.learningDays => learningDays,
        ProgressMetric.skillsCompleted => skillsCompletedLabel,
        ProgressMetric.wordsActivated => wordsActivatedLabel,
      };
  String verdictLabel(ProgressVerdict verdict) => switch (verdict) {
        ProgressVerdict.up => _('Better', 'أفضل'),
        ProgressVerdict.down => _('Lower', 'أقل'),
        ProgressVerdict.same => _('The same', 'كما هو'),
        ProgressVerdict.notEnough => _('Not enough yet', 'لا يكفي بعد'),
      };
  String comparisonWas(String now, String before) =>
      _('$now, was $before', '$now، وكان $before');
  String notEnoughReason(NotEnoughReason? reason) => switch (reason) {
        NotEnoughReason.weekJustStarted => _(
            'The week has just started. The comparison appears after two days.',
            'الأسبوع في بدايته، وتظهر المقارنة بعد يومين.',
          ),
        NotEnoughReason.noPreviousWeek => _(
            'This is your first week. The comparison starts next week.',
            'هذا أسبوعك الأول، وتبدأ المقارنة من الأسبوع القادم.',
          ),
        NotEnoughReason.fewAnswers => _(
            'Answer more questions and your accuracy can be compared.',
            'أجب عن أسئلة أكثر لتظهر مقارنة الدقة.',
          ),
        NotEnoughReason.previousWeekQuiet || null => _(
            'There was too little activity last week to compare with.',
            'نشاط الأسبوع الماضي قليل، فلا تكفي بياناته للمقارنة.',
          ),
      };

  String get fiveSkills => _('The five skills', 'المهارات الخمس');
  String get fiveSkillsHint => _(
        'Counting only the words whose turn has come. Tap a skill for more.',
        'تُحسب الكلمات التي وصل دورها فقط. اضغط على المهارة للتفاصيل.',
      );
  String completedOf(int done, int of) =>
      _('$done of $of completed', 'اكتمل $done من $of');
  String get noWordsReachedSkill =>
      _('No words have reached it yet', 'لم تصل إليها أي كلمة بعد');
  String skillReady(int n) => _('$n ready now', '$n جاهزة الآن');
  String skillLater(int n) => _('$n open later', '$n تُفتح لاحقًا');
  String skillNotReached(int n) =>
      _('$n not here yet', '$n لم تصل بعد');
  String accuracyShort(double share) =>
      _('Accuracy ${percent(share)}', 'الدقة ${percent(share)}');
  String successShort(double share) =>
      _('Success ${percent(share)}', 'النجاح ${percent(share)}');
  String get firstAttemptAccuracy =>
      _('Right the first time', 'صحيحة من أول محاولة');
  String get firstAttemptAccuracyHint => _(
        'Questions you answered correctly on the first try.',
        'أسئلة أجبت عنها صحيحًا من المحاولة الأولى.',
      );
  String get overallAccuracy => _('Overall accuracy', 'الدقة الإجمالية');
  String get overallAccuracyHint => _(
        'Correct answers out of all your answers, repeats included.',
        'إجاباتك الصحيحة من كل إجاباتك، ومنها الإعادات.',
      );
  String get successRate => _('Success rate', 'نسبة النجاح');
  String get successRateHint => _(
        'How often a word passed this skill when you finished its exercise.',
        'كم مرة اجتازت الكلمة المهارة عند إكمال تمرينها.',
      );
  String get retryRate => _('Needed another try', 'احتاجت إعادة');
  String get retryRateHint => _(
        'Questions that took more than one answer. Repeating is part of learning.',
        'أسئلة احتاجت أكثر من إجابة. الإعادة جزء من التعلّم.',
      );
  String get speakingNoAccuracy => _(
        'Speaking is one conversation judged as a whole, so it has a success '
            'rate and no question accuracy.',
        'التحدث محادثة واحدة تُقيَّم كاملة، فلها نسبة نجاح وليس لها دقة أسئلة.',
      );
  String get noAnswersYet => _('No answers yet', 'لا إجابات بعد');
  String get fewAnswersYet => _('Too few answers', 'الإجابات قليلة');

  String get vocabularyJourney => _('The word journey', 'رحلة الكلمة');
  String get vocabularyJourneyHint => _(
        'Every word takes this path, with two days between one skill and the '
            'next. Tap a stage to see its words.',
        'تمر كل كلمة بهذا الطريق، وبين كل مهارة والتي تليها يومان. اضغط على '
            'المرحلة لترى كلماتها.',
      );
  String journeyStep(JourneyStage stage) => switch (stage.step) {
        JourneyStep.newWord => _('New word', 'كلمة جديدة'),
        JourneyStep.meaningSelected => _('Meaning chosen', 'اختيار المعنى'),
        JourneyStep.skill => skillName(stage.skill!),
        JourneyStep.active => _('Active vocabulary', 'مفردات نشطة'),
      };
  String journeyPassed(int n) => _('$n passed', 'اجتازتها $n');
  String journeyAll(int n) => _('All your words: $n', 'كل كلماتك: $n');
  String journeyHere(int n) => _('$n here now', '$n هنا الآن');
  String wordsAtStage(String stage) =>
      _('Words at: $stage', 'كلمات في مرحلة: $stage');
  String get noWordsAtStage =>
      _('No words at this stage now', 'لا كلمات في هذه المرحلة الآن');
  String get loadMore => _('Show more', 'عرض المزيد');

  String get progressOverTime => _('Over the weeks', 'عبر الأسابيع');
  String get trendAccuracy =>
      _('Right the first time, by week', 'الصحيحة من أول محاولة أسبوعيًا');
  String get trendActivated =>
      _('Words that became active', 'كلمات أصبحت نشطة');
  String get trendDays => _('Learning days', 'أيام التعلّم');
  String get trendSkills => _('Success in each skill', 'النجاح في كل مهارة');
  String get trendNotEnough => _(
        'This chart appears after two weeks with enough activity.',
        'يظهر هذا الرسم بعد أسبوعين فيهما نشاط كافٍ.',
      );
  String weekOf(String date) => _('Week of $date', 'أسبوع $date');
  String get weekCurrent => _('This week so far', 'هذا الأسبوع حتى الآن');
  String get weekNoFigure => _('too few answers', 'إجابات قليلة');

  String get achievements => _('Achievements', 'إنجازاتي');
  // ── My WordOS Journey (ADR-151) ───────────────────────────────────────────
  String get journeyTitle => _('My WordOS Journey', 'رحلتي في WordOS');
  String get journeyOpen => _('Open my journey', 'افتح رحلتي');
  String get journeyHint => _(
        'Your avatar, shield and achievements',
        'شخصيتك ودرعك وإنجازاتك',
      );
  String get journeyOff => _(
        'Rewards are paused for now. Your learning is not affected.',
        'المكافآت متوقفة حاليًا، ولا يؤثر ذلك في تعلّمك.',
      );
  String get stage => _('Stage', 'المرحلة');
  String get shield => _('Shield', 'الدرع');
  String get noShieldYet => _('No shield yet', 'لا درع بعد');
  String get allStages => _('All the stages', 'كل المراحل');
  String get allShields => _('All the shields', 'كل الدروع');
  String get topStage =>
      _('You reached the highest stage.', 'وصلت إلى أعلى مرحلة.');
  String get topShield =>
      _('You hold the highest shield.', 'حصلت على أعلى درع.');
  String nextRank(String name) => _('Next: $name', 'التالي: $name');
  String rankNeeds(String name) =>
      _('What $name needs', 'المطلوب للوصول إلى: $name');
  String get startsHere => _('Everyone starts here', 'يبدأ الجميع من هنا');
  String reachedOn(String date) =>
      _('Reached on $date', 'وصلت إليها في $date');
  String unlockedOn(String date) => _('Unlocked on $date', 'حصلت عليه في $date');
  String get notUnlockedYet => _('Not unlocked yet', 'لم تحصل عليه بعد');
  String get requirementMet => _('done', 'اكتمل');

  String get xpLabel => _('Experience points (XP)', 'نقاط الخبرة (XP)');
  String xpAmount(int n) => _(
        '$n XP',
        n == 1
            ? 'نقطة واحدة'
            : n == 2
            ? 'نقطتان'
            : '$n ${n % 100 >= 3 && n % 100 <= 10 ? 'نقاط' : 'نقطة'}',
      );
  String xpGain(int n) => _('+$n XP', '+$n نقطة خبرة');
  String xpThisWeek(int n) =>
      _('${xpAmount(n)} this week', '${xpAmount(n)} هذا الأسبوع');
  String get xpHow => _('How to earn XP', 'كيف تكسب النقاط؟');
  String get xpHowNote => _(
        'Points come from learning you finish. Opening the app or repeating '
            'the same exercise gives none.',
        'تأتي النقاط من تعلّم تكمله. فتح التطبيق أو تكرار التمرين نفسه لا يعطي '
            'نقاطًا.',
      );
  String get xpRecent => _('Latest points', 'آخر النقاط');
  String get xpNone => _(
        'No points yet. Pass a skill with a word and they start here.',
        'لا نقاط بعد. اجتز مهارة في كلمة لتبدأ.',
      );
  String xpReason(XpReason? reason, {int count = 1, String? name}) =>
      switch (reason) {
        XpReason.skillPassed => _(
            count == 1 ? 'A word passed a skill' : '$count words passed a skill',
            count == 1
                ? 'كلمة اجتازت مهارة'
                : count == 2
                ? 'كلمتان اجتازتا مهارة'
                : '${_words(count)} اجتازت مهارة',
          ),
        XpReason.wordActivated => _(
            count == 1 ? 'A word became active' : '$count words became active',
            count == 1
                ? 'كلمة أصبحت نشطة'
                : count == 2
                ? 'كلمتان أصبحتا نشطتين'
                : '${_words(count)} أصبحت نشطة',
          ),
        XpReason.dailyMission =>
          _('Daily mission finished', 'إكمال المهمة اليومية'),
        XpReason.weeklyReview =>
          _('Weekly review finished', 'إكمال المراجعة الأسبوعية'),
        XpReason.weeklyFilm => _(
            'Weekly film watched and its questions answered',
            'مشاهدة فيلم الأسبوع والإجابة عن أسئلته',
          ),
        XpReason.consistentWeek => _('A consistent week', 'أسبوع منتظم'),
        XpReason.achievement => name == null
            ? _('An achievement', 'إنجاز')
            : _('Achievement: $name', 'إنجاز: $name'),
        XpReason.shield => name ?? _('A new shield', 'درع جديد'),
        XpReason.avatar => name == null
            ? _('A new stage', 'مرحلة جديدة')
            : _('Stage: $name', 'المرحلة: $name'),
        null => name ?? _('Learning', 'تعلّم'),
      };

  String campaignLine(String times, String until) => _(
        '×$times points until $until',
        'النقاط ×$times حتى $until',
      );

  String get nextMilestone => _('Next milestone', 'إنجازك القادم');
  String get comingUp => _('Coming up', 'قريبًا منك');
  String get achievementsUnlocked =>
      _('Achievements', 'إنجازات حصلت عليها');
  String countOf(int value, int target) =>
      _('$value of $target', '$value من $target');
  String availableUntil(String date) =>
      _('Until $date', 'متاح حتى $date');

  String achievementCategory(AchievementCategory category) =>
      switch (category) {
        AchievementCategory.wordCollection =>
          _('Word collection', 'جمع الكلمات'),
        AchievementCategory.activeVocabulary =>
          _('Active vocabulary', 'المفردات النشطة'),
        AchievementCategory.skillMastery => _('Skills', 'المهارات'),
        AchievementCategory.consistency => _('Consistency', 'الانتظام'),
        AchievementCategory.special => _('Special', 'إنجازات خاصة'),
      };

  /// What a shield or a stage counts, as the name of the number beside it.
  String rewardMetric(RewardMetric? metric) => switch (metric) {
        RewardMetric.wordsAdded => wordsAdded,
        RewardMetric.activeWords => wordsActive,
        RewardMetric.skillsCompleted => skillsCompletedLabel,
        RewardMetric.readingPassed => _skillWords(SkillType.reading),
        RewardMetric.listeningPassed => _skillWords(SkillType.listening),
        RewardMetric.speakingPassed => _skillWords(SkillType.speaking),
        RewardMetric.spellingPassed => _skillWords(SkillType.spelling),
        RewardMetric.writingPassed => _skillWords(SkillType.writing),
        RewardMetric.learningDays => learningDays,
        RewardMetric.consistentWeeks => _('Consistent weeks', 'أسابيع منتظمة'),
        RewardMetric.weeklyCycles => _('Weekly cycles', 'دورات أسبوعية'),
        RewardMetric.dailyMissions => _('Daily missions', 'مهام يومية'),
        RewardMetric.weeklyReviews => _('Weekly reviews', 'مراجعات أسبوعية'),
        RewardMetric.filmsCompleted => _('Weekly films', 'أفلام أسبوعية'),
        RewardMetric.firstActiveWithinDays =>
          _('First active word', 'أول كلمة نشطة'),
        null => _('Learning', 'تعلّم'),
      };

  String _skillWords(SkillType skill) => _(
        'Words through ${skillName(skill)}',
        'كلمات اجتازت ${skillName(skill)}',
      );

  /// "2 more" where there is something already, and plainly "2" where not.
  String _more(int n, bool some, String one, String many, String oneAr,
          String twoAr, String fewAr, String manyAr, {bool feminine = true}) =>
      _(
        '$n ${some ? 'more ' : ''}${n == 1 ? one : many}',
        switch (n) {
          1 => some ? '$oneAr ${feminine ? 'أخرى' : 'آخر'}' : oneAr,
          2 => twoAr,
          _ => '$n ${n % 100 >= 3 && n % 100 <= 10 ? fewAr : manyAr}'
              '${some ? ' أخرى' : ''}',
        },
      );

  /// One thing left to do, as something the learner can go and do.
  ///
  /// Null for a metric this build does not know. [week] is how this week
  /// stands, so a consistent week is asked for in days while it can still be
  /// had, and not as "one more week".
  String? milestoneGap(MilestoneGap gap, JourneyWeek week) {
    final n = gap.remaining;
    final some = gap.value > 0;
    String words() =>
        _more(n, some, 'word', 'words', 'كلمة', 'كلمتين', 'كلمات', 'كلمة');
    String days(int n, bool some) => _more(
          n, some, 'day', 'days', 'يوم', 'يومين', 'أيام', 'يومًا',
          feminine: false);
    String skill(SkillType s) => _(
          'pass ${skillName(s)} with ${words()}',
          'اجتز ${skillName(s)} في ${words()}',
        );
    return switch (gap.metric) {
      RewardMetric.wordsAdded => _('add ${words()}', 'أضف ${words()}'),
      RewardMetric.activeWords => _(
          'take ${words()} to Active Vocabulary',
          'أوصل ${words()} إلى المفردات النشطة',
        ),
      RewardMetric.skillsCompleted => _(
          'pass ${_more(n, some, 'skill', 'skills', '', '', '', '')}',
          'اجتز ${_more(n, some, '', '', 'مهارة', 'مهارتين', 'مهارات', 'مهارة')}',
        ),
      RewardMetric.readingPassed => skill(SkillType.reading),
      RewardMetric.listeningPassed => skill(SkillType.listening),
      RewardMetric.speakingPassed => skill(SkillType.speaking),
      RewardMetric.spellingPassed => skill(SkillType.spelling),
      RewardMetric.writingPassed => skill(SkillType.writing),
      RewardMetric.learningDays => _(
          'learn on ${days(n, some)}',
          'تعلّم في ${days(n, some)}',
        ),
      RewardMetric.consistentWeeks => () {
          final left = week.needed - week.days;
          if (n == 1 && left > 0 && left <= week.daysLeft) {
            return _(
              'learn on ${days(left, week.days > 0)} this week',
              'تعلّم في ${days(left, week.days > 0)} هذا الأسبوع',
            );
          }
          return _(
            'finish ${_more(n, some, 'consistent week', 'consistent weeks', '', '', '', '')} '
                '(${week.needed} learning days each)',
            'أكمل ${_more(n, some, '', '', 'أسبوعًا منتظمًا', 'أسبوعين منتظمين', 'أسابيع منتظمة', 'أسبوعًا منتظمًا', feminine: false)} '
                '(${week.needed} أيام تعلّم في الأسبوع)',
          );
        }(),
      RewardMetric.weeklyCycles => _(
          'finish a consistent week and its weekly review',
          'أكمل أسبوعًا منتظمًا مع مراجعته الأسبوعية',
        ),
      RewardMetric.dailyMissions => _(
          'finish ${_more(n, some, 'daily mission', 'daily missions', '', '', '', '')}',
          'أكمل ${_more(n, some, '', '', 'مهمة يومية', 'مهمتين يوميتين', 'مهام يومية', 'مهمة يومية')}',
        ),
      RewardMetric.weeklyReviews => _(
          'finish ${_more(n, some, 'weekly review', 'weekly reviews', '', '', '', '')}',
          'أكمل ${_more(n, some, '', '', 'مراجعة أسبوعية', 'مراجعتين أسبوعيتين', 'مراجعات أسبوعية', 'مراجعة أسبوعية')}',
        ),
      RewardMetric.filmsCompleted => _(
          'watch the weekly film and answer its questions',
          'شاهد فيلم الأسبوع وأجب عن أسئلته',
        ),
      RewardMetric.firstActiveWithinDays => _(
          'take your first word to Active Vocabulary',
          'أوصل أول كلمة إلى المفردات النشطة',
        ),
      null => null,
    };
  }

  String sentence(String text) => text.isEmpty
      ? text
      : '${text[0].toUpperCase()}${text.substring(1)}.';

  /// "Add 3 more words to unlock your Silver Shield."
  String milestoneSentence(JourneyMilestone m, String gap) {
    final name = m.name.of(locale.languageCode);
    return sentence(switch (m.kind) {
      MilestoneKind.shield => _(
          '$gap to unlock your $name',
          '$gap لتحصل على $name',
        ),
      MilestoneKind.avatar => _(
          '$gap to reach the $name stage',
          '$gap لتصل إلى مرحلة «$name»',
        ),
      MilestoneKind.achievement => _(
          '$gap to unlock “$name”',
          '$gap لتحصل على إنجاز «$name»',
        ),
    });
  }
  String get milestoneManyGaps =>
      _('Still to do:', 'بقي لك:');

  // ── Celebrations ──
  String get celebrateFirstTitle => _(
        'Everything you learned counts',
        'كل ما تعلّمته محسوب لك',
      );
  String get celebrateFirstBody => _(
        'Your journey starts with what you have already achieved.',
        'تبدأ رحلتك بما أنجزته حتى الآن.',
      );
  String get celebrateShield => _('A new shield!', 'درع جديد!');
  String get celebrateAvatar => _('Your falcon has grown!', 'كبر صقرك!');
  String celebrateAvatarBody(String name) =>
      _('It is now at the $name stage.', 'وصل إلى مرحلة «$name».');
  String celebrateAchievements(int n) => _(
        n == 1 ? 'Achievement unlocked!' : '$n achievements unlocked!',
        switch (n) {
          1 => 'إنجاز جديد!',
          2 => 'إنجازان جديدان!',
          <= 10 => '$n إنجازات جديدة!',
          _ => '$n إنجازًا جديدًا!',
        },
      );
  String moreAchievements(int n) =>
      _('and $n more', 'و$n غيرها');

  /// What a screen reader says for the drawing.
  String avatarLabel(String stage) =>
      _('Your falcon, $stage stage', 'صقرك في مرحلة $stage');

  String get howCounted => _('How is this counted?', 'كيف تُحسب هذه الأرقام؟');
  List<(String, String)> get howCountedItems => [
        (
          learningDays,
          _(
            'A day on which you finished an exercise, a review or a practice. '
                'Opening the app does not count, and neither does leaving an '
                'exercise half-way.',
            'يوم أكملت فيه تمرينًا أو مراجعة أو تدريبًا. فتح التطبيق وحده لا '
                'يُحسب، ولا الخروج من التمرين قبل نهايته.',
          ),
        ),
        (
          currentStreak,
          _(
            'Learning days in a row. When no word is due, a practice keeps it '
                'going.',
            'أيام التعلّم المتتالية. إن لم تكن لديك كلمات مستحقة، فالتدريب '
                'الإضافي يحافظ عليها.',
          ),
        ),
        (
          wordsActive,
          _(
            'Words that passed all five skills.',
            'كلمات اجتازت المهارات الخمس كلها.',
          ),
        ),
        (
          wordsAwaiting,
          _(
            'Every word that is due now. The Skills Hub shows how many of them '
                'fit in one exercise, so its number can be smaller.',
            'كل الكلمات المستحقة الآن. مركز المهارات يعرض ما يتسع له التمرين '
                'الواحد منها، فقد يكون رقمه أصغر.',
          ),
        ),
        (
          _('Deleted words', 'الكلمات المحذوفة'),
          _(
            'They leave the word counts. The exercises you did with them stay.',
            'تخرج من عدد الكلمات، ويبقى ما أنجزته فيها من تمارين.',
          ),
        ),
        (
          _('The week', 'الأسبوع'),
          _('From Saturday to Friday.', 'من السبت إلى الجمعة.'),
        ),
      ];

  // Skills
  String skillName(SkillType skill) => switch (skill) {
        SkillType.reading => _('Reading', 'القراءة'),
        SkillType.listening => _('Listening', 'الاستماع'),
        SkillType.speaking => _('Speaking', 'التحدث'),
        SkillType.writing => _('Writing', 'الكتابة'),
        SkillType.spelling => _('Spelling', 'التهجئة'),
      };

  String skillTagline(SkillType skill) => switch (skill) {
        SkillType.reading =>
          _('Understand the word in written context', 'افهم الكلمة داخل نص مكتوب'),
        SkillType.listening =>
          _('Understand the word when you hear it', 'افهم الكلمة عند سماعها'),
        SkillType.speaking =>
          _('Use the word while speaking', 'استخدم الكلمة أثناء التحدث'),
        SkillType.writing =>
          _('Produce the word in writing', 'استخدم الكلمة في الكتابة'),
        SkillType.spelling =>
          _('Write the correct form', 'اكتب الشكل الصحيح للكلمة'),
      };

  String statusLabel(SkillStatus status) => switch (status) {
        SkillStatus.pending => _('Waiting', 'بالانتظار'),
        SkillStatus.available => _('Ready', 'جاهزة'),
        SkillStatus.passed => _('Passed', 'ناجحة'),
        SkillStatus.failed => _('Retry', 'إعادة'),
      };

  /// The Owner's word journey reads these; a learner never sees them, because
  /// they name pipeline machinery rather than learning (Part 3).
  String wordEventLabel(WordEventType type) => switch (type) {
        WordEventType.added => _('Added', 'أُضيفت'),
        WordEventType.skillStarted => _('Session started', 'بدأت الجلسة'),
        WordEventType.skillPassed => _('Passed', 'نجحت'),
        WordEventType.skillFailed => _('Failed', 'أخفقت'),
        WordEventType.becameMature => _('Matured', 'نضجت'),
        WordEventType.enteredActive =>
          _('Entered active vocabulary', 'دخلت المفردات النشطة'),
        WordEventType.exposureIncremented => _('Reused', 'أُعيد استخدامها'),
        WordEventType.archived => _('Archived', 'أُرشفت'),
        WordEventType.deleted => _('Deleted by the learner', 'حذفها المتعلّم'),
        WordEventType.meaningChanged =>
          _('Meaning rewritten', 'عدّل المتعلّم المعنى'),
      };

  String get pipeline => _('Pipeline', 'المسار');
  String devSkillsPassed(int count) =>
      _('$count/5 skills', '$count/5 مهارات');
  String devAttempts(int count) => _('$count attempts', '$count محاولة');
  String get devJourneyHint => _(
        'Every recorded event for this word, oldest first.',
        'كل حدث مسجّل لهذه الكلمة، من الأقدم إلى الأحدث.',
      );
  String get devNoEvents => _('Nothing recorded yet', 'لا توجد أحداث بعد');
  String get devExposureHint => _(
        'When this word was reused in generated content or a review.',
        'متى أُعيد استخدام هذه الكلمة في محتوى مُولَّد أو مراجعة.',
      );

  String stateLabel(WordState state) => switch (state) {
        WordState.learning => learning,
        WordState.mature => _('Mature', 'ناضجة'),
        WordState.active => active,
        WordState.archived => archived,
        // Only ever seen in the Owner's views: the server never hands a
        // learner a word it has deleted for them (ADR-071).
        WordState.deleted => _('Deleted', 'محذوفة'),
      };

  // ── Deleting a word (ADR-071) ─────────────────────────────────────────────
  String get deleteWord => _('Delete word', 'حذف الكلمة');
  String get deleteWordConfirmTitle =>
      _('Delete this word?', 'حذف هذه الكلمة؟');

  /// Said plainly, and said honestly.
  ///
  /// It does not promise that nothing is kept — the row survives for the
  /// Owner's measurements — only that the learner is finished with it, which is
  /// the part that is theirs to know. What it must be clear about is the part
  /// they might not expect: the progress goes too, and adding the word again
  /// starts it from Reading.
  String deleteWordConfirmBody(String word) => _(
        'You will lose the progress "$word" has made. You can add it again '
        'later, but it will start from the beginning.',
        'ستفقد ما أحرزته كلمة "$word" من تقدّم. يمكنك إضافتها لاحقاً، '
        'لكنها ستبدأ من جديد.',
      );
  String get deleteWordDone => _('Word deleted', 'تم حذف الكلمة');

  // ── Daily reminders (ADR-076) ─────────────────────────────────────────────
  //
  // The words the phone says when the app is not open. The server decides
  // *which* of these to use and what the number is; this file decides how it
  // reads (ADR-035) — nothing here is ever sent from the server, which does not
  // know which language this installation is in.

  String get remindersSection => _('Reminders', 'التذكيرات');
  String get dailyReminders => _('Daily reminders', 'تذكيرات يومية');

  /// Says what the learner actually gets, times included. A switch labelled
  /// "notifications" leaves them to find out by being interrupted.
  String get dailyRemindersExplainer => _(
        'A nudge in the morning and one in the evening, telling you how many '
        'words are ready. Nothing else.',
        'تنبيه في الصباح وآخر في المساء يخبرك بعدد الكلمات الجاهزة. لا شيء غير ذلك.',
      );

  /// Shown when the phone itself is refusing, which no switch here can undo.
  String get remindersBlocked => _(
        'Notifications are turned off for WordOS in your phone settings.',
        'الإشعارات موقوفة لتطبيق WordOS من إعدادات هاتفك.',
      );

  String get reminderTitleMorning => _('Good morning', 'صباح الخير');
  String get reminderTitleEvening => _('Good evening', 'مساء الخير');

  /// Words are waiting. The number is the point — "you have words waiting" is
  /// a nag, and "you have 4 words waiting" is a task with an end to it.
  String reminderWordsDue(int count) => _(
        count == 1
            ? '1 word is ready to practise. Five minutes is enough.'
            : '$count words are ready to practise. Five minutes is enough.',
        count == 1
            ? 'لديك كلمة واحدة جاهزة للتدريب. خمس دقائق تكفي.'
            : 'لديك $count كلمة جاهزة للتدريب. خمس دقائق تكفي.',
      );

  /// Nothing due, and something learned. Deliberately not an apology for having
  /// nothing to ask: a day with no words due is the spaced gap working.
  String reminderNothingDue(int count) => _(
        'Nothing is due yet — your words are resting. Add a new one today.',
        'لا شيء مستحق اليوم، كلماتك ترتاح. أضف كلمة جديدة.',
      );

  /// Never started. A different sentence from "nothing is due", because "you
  /// have 0 words ready" is true for both and useless to both.
  String get reminderNoWords => _(
        'Your vocabulary is empty. Add your first word — it takes a minute.',
        'قائمتك فارغة. أضف أول كلمة، لن تأخذ منك دقيقة.',
      );

  /// The twenty lines a reminder can say (ADR-090).
  ///
  /// The server chooses which — it is the only side that knows whether there is
  /// a streak to mention or a level that moved — and this decides how it reads.
  /// [message] is null on a server that predates the catalogue or a key this
  /// build has never met, and then [kind] answers instead: three sentences that
  /// are always true, which is what a fallback has to be.
  ///
  /// Written to be read, not to nag. The rules they were written under:
  ///
  /// * **Never a reproach.** "You haven't practised in 4 days" is accurate and
  ///   it makes the app something to avoid. The same fact says "your words are
  ///   where you left them".
  /// * **Name the size of the ask, not the size of the backlog.** "Five
  ///   minutes" is a decision somebody can make standing at a bus stop; "you
  ///   have 23 words waiting" is a decision to postpone.
  /// * **The number is a guest, not the host.** It appears where it helps and
  ///   is absent everywhere else — see how few of these carry one.
  /// * **Say one thing.** A notification is read in the time it takes to
  ///   decide whether to swipe it away.
  String reminderBody(ReminderMessage? message, ReminderKind kind, int count) =>
      switch (message) {
        // ── Words are waiting ────────────────────────────────────────────────
        ReminderMessage.wordsDueCount => reminderWordsDue(count),

        ReminderMessage.wordsDueOne => _(
            'One word is waiting. That is the whole list.',
            'كلمة واحدة تنتظرك. هذه كل القائمة.',
          ),

        // It said "five minutes now beats an hour on Friday", which in Arabic
        // read as a saying about the day of Jumu'ah. The product owner asked
        // for it gone (ADR-121): a reminder never borrows a religious frame.
        // The server no longer sends this key; an old one says the count line.
        ReminderMessage.wordsDueFiveMinutes => reminderWordsDue(count),

        ReminderMessage.wordsDueShortSession => _(
            'Five minutes today is enough to move your words forward.',
            'خمس دقائق اليوم تكفي لتتقدّم كلماتك خطوة.',
          ),

        ReminderMessage.wordsDueMorning => _(
            'Start the day with your words, before the day takes the time.',
            'ابدأ يومك بكلماتك، قبل أن يأخذ اليوم وقته منك.',
          ),

        ReminderMessage.wordsDueEvening => _(
            'The day is nearly over, and your words are still waiting.',
            'اليوم أوشك على الانتهاء، وكلماتك ما زالت تنتظر.',
          ),

        ReminderMessage.wordsDueStreak => _(
            '$count days in a row. Today keeps it going.',
            'ـ$count أيام متتالية. اليوم يكملها.',
          ),

        // The one line in here with a deadline in it, and the reason the
        // composer refuses to let the rotation trade it for a gentler one.
        ReminderMessage.wordsDueStreakAtRisk => _(
            'Your $count-day run ends at midnight. A few minutes saves it.',
            'سلسلتك التي بلغت $count أيام تنتهي منتصف الليل. دقائق تكفي لإنقاذها.',
          ),

        ReminderMessage.wordsDueAfterGoodDay => _(
            'Yesterday went well. Today is waiting for you.',
            'الأمس كان جيدًا. واليوم ينتظرك.',
          ),

        // Never "you have been away for four days". The fact is the same and
        // the sentence is an accusation.
        ReminderMessage.wordsDueWelcomeBack => _(
            'Your words are exactly where you left them. Pick one up.',
            'كلماتك في مكانها تمامًا كما تركتها. ابدأ بواحدة.',
          ),

        ReminderMessage.wordsDueLevelRose => _(
            'Your level went up recently. Today shows whether it holds.',
            'مستواك ارتفع مؤخرًا. اليوم يثبت إن كان سيصمد.',
          ),

        ReminderMessage.wordsDueAlmostActive => _(
            count == 1
                ? 'One word is a single step from being yours for good.'
                : '$count words are one step from being yours for good.',
            count == 1
                ? 'كلمة واحدة تفصلها خطوة عن أن تصبح لك للأبد.'
                : 'ـ$count كلمات تفصلها خطوة واحدة عن أن تصبح لك للأبد.',
          ),

        // ── Nothing due, and that is the design working ──────────────────────
        ReminderMessage.nothingDueResting => reminderNothingDue(count),

        ReminderMessage.nothingDueAddOne => _(
            'A quiet day. A good one to add a word you met today.',
            'يوم هادئ. فرصة لإضافة كلمة قابلتها اليوم.',
          ),

        ReminderMessage.nothingDueActiveCount => _(
            count == 1
                ? 'One word has made it all the way. Nothing due today.'
                : '$count words have made it all the way. Nothing due today.',
            count == 1
                ? 'كلمة واحدة أكملت الطريق حتى النهاية. لا شيء مستحق اليوم.'
                : 'ـ$count كلمات أكملت الطريق حتى النهاية. لا شيء مستحق اليوم.',
          ),

        ReminderMessage.nothingDueNextOpens => _(
            count <= 1
                ? 'Nothing today — your next words open tomorrow.'
                : 'Nothing today — your next words open in $count days.',
            count <= 1
                ? 'لا شيء اليوم، وكلماتك التالية تفتح غدًا.'
                : 'لا شيء اليوم، وكلماتك التالية تفتح بعد $count أيام.',
          ),

        // ── Nothing at all ───────────────────────────────────────────────────
        ReminderMessage.noWordsFirst => reminderNoWords,

        ReminderMessage.noWordsOneADay => _(
            'One word a day is three hundred a year. Start with one.',
            'كلمة واحدة كل يوم تعني ثلاثمئة في السنة. ابدأ بواحدة.',
          ),

        // ── The weekly challenge (ADR-089) ───────────────────────────────────
        //
        // Neither carries a number, by instruction: how many words ripened is
        // the product's bookkeeping, and a count here would make a quiet week
        // look like a failure.
        ReminderMessage.reviewReady => _(
            'Your words for this week are ready. Start the challenge.',
            'كلماتك لهذا الأسبوع جاهزة. ابدأ التحدي.',
          ),

        ReminderMessage.reviewMoreWaiting => _(
            'There is another group of words waiting. Finish them off.',
            'ما زالت هناك مجموعة أخرى من الكلمات. أكملها.',
          ),

        ReminderMessage.openTheApp => _(
            'A few minutes with your words today?',
            'دقائق قليلة مع كلماتك اليوم؟',
          ),

        // A key this build does not know, or a server that predates them all.
        null => switch (kind) {
            ReminderKind.wordsDue => reminderWordsDue(count),
            ReminderKind.nothingDue => reminderNothingDue(count),
            ReminderKind.noWords => reminderNoWords,
          },
      };

  // ── Writing your own meaning (ADR-072) ────────────────────────────────────
  String get writeMeaningYourself =>
      _('Write the meaning yourself', 'اكتب المعنى بنفسك');
  String get writeMeaningTitle => _('The meaning you mean', 'المعنى الذي تقصده');

  /// Why this exists, without blaming the learner for needing it.
  String get writeMeaningSubtitle => _(
        'Not finding the right meaning above? Write it in Arabic and this word '
        'will be learned with your wording.',
        'لم تجد المعنى الصحيح فوق؟ اكتبه بالعربية وستتعلّم الكلمة بصياغتك أنت.',
      );
  String get meaningFieldHint => _('The meaning in Arabic', 'المعنى بالعربية');
  String get saveWord => _('Save the word', 'حفظ الكلمة');
  String get meaningRequired =>
      _('Write the meaning first', 'اكتب المعنى أولاً');

  /// The word is checked even when the meaning is not.
  ///
  /// Worth saying out loud, because the two halves of the screen now follow
  /// different rules and a learner refused after typing a meaning would
  /// otherwise think the meaning was rejected.
  // ── The meaning checker (ADR-074) ─────────────────────────────────────────
  String get checkingMeaning =>
      _('Checking the meaning…', 'يتحقق من المعنى…');

  /// Said above the checker's own sentence, so the learner knows who is
  /// speaking. The sentence itself is the model's, written in their language —
  /// there is no canned string for "what is wrong with *this* meaning", which
  /// is the entire reason for asking.
  String get meaningLooksWrong =>
      _('Check this meaning', 'راجع هذا المعنى');
  String get meaningSuggestions => _('Did you mean:', 'هل تقصد:');
  /// Under a rejected meaning, where "save it anyway" used to be (ADR-112):
  /// the two ways forward, since a wrong meaning is never saved.
  String get meaningFixToSave => _(
        'Pick one of these, or correct the meaning above — the word is saved '
        'once its meaning is right.',
        'اختر أحد هذه المعاني، أو صحّح المعنى في الخانة — تُحفظ الكلمة عندما '
        'يكون معناها صحيحًا.',
      );
  String get editMeaning => _('Edit', 'تعديل');

  /// Shown when the checker cannot be reached at all.
  ///
  /// Deliberately not "something went wrong": the learner did nothing wrong,
  /// their word is not lost, and the thing to do is wait a moment. Saving
  /// without the check is not offered, because an unchecked meaning that looks
  /// exactly like a checked one is worse than a delay.
  String get meaningCheckUnavailable => _(
        'Could not check that meaning just now. Try again in a moment.',
        'تعذّر التحقق من المعنى الآن. حاول بعد قليل.',
      );

  // ── Rewriting the meaning of a word already owned (ADR-101) ───────────────

  String get changeMeaningTitle =>
      _('What does this word mean?', 'ما معنى هذه الكلمة؟');

  /// Said above the field, because the rule is not obvious and the refusal
  /// downstream would otherwise arrive as a surprise: the *meaning* is theirs
  /// to change, the *word* is not.
  String changeMeaningNote(String word) => _(
        'Write it however you would say it. It still has to be a meaning of '
        '"$word" — a meaning of a different word is a different word, and this '
        'one keeps everything you have done on it.',
        'اكتبه كما تقوله أنت. لكن يبقى شرطًا أن يكون معنى لكلمة «$word» — فمعنى '
        'كلمة أخرى هو كلمة أخرى، وهذه تحتفظ بكل ما أنجزته فيها.',
      );

  String get meaningUpdated => _('Meaning updated', 'تم تعديل المعنى');

  String get meaningIsAnotherWordTitle =>
      _('That is a different word', 'هذا معنى كلمة أخرى');

  /// Names both words, because the learner was not wrong — they were on
  /// another word, and the useful thing to say is which.
  String meaningIsAnotherWordBody(
    String meaning,
    String otherWord,
    String thisWord,
  ) =>
      _(
        '"$meaning" is what "$otherWord" means, not "$thisWord". Swap them? '
        '"$thisWord" is removed and "$otherWord" starts from the beginning — '
        'it has never been tested on you.',
        '«$meaning» معنى كلمة «$otherWord»، وليست «$thisWord». تبديلهما؟ '
        'ستُحذف «$thisWord» وتبدأ «$otherWord» من أول المسار — فأنت لم تُختبر '
        'فيها بعد.',
      );

  String swapForWord(String word) =>
      _('Swap for "$word"', 'استبدلها بـ«$word»');

  String wordSwapped(String word) =>
      _('"$word" added, from the beginning', 'أُضيفت «$word» من البداية');

  String get meaningNeedsRealWord => _(
        'The meaning is yours to write. We check the spelling and that it '
        'really is what the word means.',
        'المعنى لك أن تكتبه. نحن نتحقق من الإملاء ومن أنه فعلاً معنى الكلمة.',
      );

  // ── A word the dictionary does not have (ADR-075) ─────────────────────────

  /// The card offering to add a word the lookup found nothing for.
  String addItAnyway(String word) => _(
        'Add "$word" with your own meaning',
        'أضف «$word» بمعنى من عندك',
      );

  /// Said above the checker's sentence when the *word* is what it doubts.
  ///
  /// A different heading from `meaningLooksWrong` on purpose: being told the
  /// meaning is wrong when the problem is a typo in the English sends the
  /// learner to rewrite the half that was right.
  String get wordLooksWrong =>
      _('Check the spelling', 'راجع إملاء الكلمة');

  String didYouMeanWord(String word) => _('Did you mean "$word"?', 'هل تقصد «$word»؟');

  /// Puts the checker's spelling in the field and looks it up again.
  String get useThisSpelling => _('Use this spelling', 'استخدم هذا الإملاء');

  // Sessions
  String get readPassage => _('Read the passage', 'اقرأ النص');
  String get listenCarefully => _('Listen carefully', 'استمع بتركيز');
  String get playAgain => _('Play again', 'إعادة التشغيل');
  String get slowSpeed => _('Slow', 'بطيء');
  String get normalSpeed => _('Normal', 'عادي');
  String get showTranscript => _('Show transcript', 'إظهار النص');
  String get iFinishedReading => _('I finished reading', 'أنهيت القراءة');
  /// The way back to the passage once the questions have started (Reading
  /// only — see [backToQuestions]).
  String get showPassage => _('Show the passage', 'عرض النص');
  String get showRecording => _('Back to the recording', 'العودة إلى التسجيل');
  String get checkBeforeSending =>
      _('Read it over before sending', 'راجع ما قلته قبل الإرسال');
  String get recordAgain => _('Record again', 'تسجيل من جديد');
  String get send => _('Send', 'إرسال');
  /// The clip is paused, not stopped: the control that suspends it says so,
  /// and the one that picks it up again promises to continue rather than to
  /// start over (ADR-080).
  String get pauseAudio => _('Pause', 'إيقاف مؤقت');
  String get resumeAudio => _('Continue', 'متابعة');

  /// The line under the control names the **state**, not the next tap.
  ///
  /// It used to name the action, so a learner who had just pressed pause read
  /// "Continue" and understood the clip to be running. The icon is the verb;
  /// the words say where things stand (ADR-082).
  String get audioPlaying => _('Playing', 'قيد التشغيل');
  String get audioPaused => _('Paused', 'متوقف مؤقتًا');
  String get audioFinished => _('Finished', 'انتهى المقطع');

  /// Elapsed and total, as `0:12 / 0:45`.
  ///
  /// Both are **estimates**. Text-to-speech has no file and no duration to
  /// report, so the clock is the playhead expressed in seconds, using a
  /// speaking rate measured as the clip runs (ADR-082).
  String clipClock(String elapsed, String total) => '$elapsed / $total';
  String get jumpToStart => _('Back to the start', 'إلى البداية');

  String get jumpToEnd => _('Skip to the end', 'إلى النهاية');
  /// Where the clip has reached. Counted in sentences because that is what a
  /// text-to-speech voice can actually be positioned at — there is no
  /// playhead to report seconds from (ADR-068).
  String clipPosition(int current, int total) =>
      _('Sentence $current of $total', 'الجملة $current من $total');
  /// Shown while a passage is being written or re-told. Sized like an exam
  /// text now (ADR-066), a C1 passage takes some thirty-five seconds to
  /// generate, so the wait needs to say what it is waiting for — "evaluating"
  /// described neither, and a learner watching a spinner with the wrong label
  /// has no way to tell a slow passage from a stuck one.
  String get writingPassage =>
      _('Writing your passage…', 'يُكتب النص الآن…');
  String get backToQuestions => _('Back to the questions', 'العودة إلى الأسئلة');
  String get iFinishedListening => _('I finished listening', 'أنهيت الاستماع');
  String questionOf(int current, int total) =>
      _('Question $current of $total', 'السؤال $current من $total');
  String retryAttempt(int attempt) =>
      _('Attempt $attempt', 'المحاولة $attempt');
  String get comesBackLater => _(
        'This one will come back before the session ends',
        'ستعود هذه قبل نهاية الجلسة',
      );
  String get guessFromContext => _(
        'Use the sentences around it to work out the meaning.',
        'استعن بالجمل المحيطة لاستنتاج المعنى.',
      );
  // Tapping a word inside a passage (Part 2 §17–§19).
  /// What kind of word this is, in the interface language.
  ///
  /// A learner needs it to understand what they are adding: "will" as an
  /// auxiliary is a different thing to learn than "will" as a noun. The
  /// generator answers for the sentence at hand, so the same word can be a
  /// verb in one passage and a noun in another.
  /// Every code the lexicon actually stores, in both languages.
  ///
  /// The closed-class words are imported with short codes — `prep`, `det`,
  /// `aux`, `modal` — and only the spelled-out names were listed here, so the
  /// fallthrough printed the raw code at the learner: a word tagged `modal`
  /// read as "modal" in an Arabic interface (ADR-056).
  String partOfSpeechLabel(String raw) => switch (raw.trim().toLowerCase()) {
        'noun' || 'n' => _('noun', 'اسم'),
        'verb' || 'v' => _('verb', 'فعل'),
        // `s` is WordNet's adjective satellite — an adjective to a learner.
        'adjective' || 'adj' || 'a' || 's' => _('adjective', 'صفة'),
        'adverb' || 'adv' || 'r' => _('adverb', 'ظرف'),
        'pronoun' || 'pron' => _('pronoun', 'ضمير'),
        'preposition' || 'prep' => _('preposition', 'حرف جر'),
        'conjunction' || 'conj' => _('conjunction', 'أداة ربط'),
        'determiner' || 'det' => _('determiner', 'أداة تعريف'),
        'auxiliary' || 'aux' => _('auxiliary verb', 'فعل مساعد'),
        'modal' => _('modal verb', 'فعل ناقص'),
        'interjection' || 'intj' => _('interjection', 'أداة تعجّب'),
        'particle' || 'part' => _('particle', 'أداة'),
        'numeral' || 'num' => _('number', 'عدد'),
        // Better an empty chip than a raw code shown to a learner.
        _ => raw,
      };

  /// Which form of the word this entry is (ADR-056).
  ///
  /// Null for a word in its plain form: a learner looking at `book` needs no
  /// label telling them it is `book`.
  String? wordFormLabel(String? key) => switch (key) {
        'past' => _('past tense', 'الماضي'),
        'pastParticiple' => _('past participle', 'اسم المفعول'),
        'ing' => _('-ing form', 'صيغة ing'),
        'plural' => _('plural', 'جمع'),
        _ => null,
      };

  // Changing the level of a passage (§4). Said as "the same text, easier" —
  // because that is what happens, and a learner who fears losing the story
  // will not press it otherwise.
  String get changeLevelTitle =>
      _('Change the level', 'غيّر المستوى');
  String get changeLevelHint => _(
        'The same passage, re-told at the level you choose. Only before you '
        'start the questions.',
        'النص نفسه، مُعاد صياغته بالمستوى الذي تختاره. متاح قبل بدء الأسئلة فقط.',
      );
  String get changeLevelHintSpeaking => _(
        'The conversation continues at the level you choose, from the tutor\'s '
        'next reply onwards.',
        'تستمر المحادثة بالمستوى الذي تختاره، ابتداءً من رد المدرّس التالي.',
      );
  String get meaningHere => _('Meaning here', 'المعنى هنا');
  String get tapAnyWord => _(
        'Tap any word to hear it and see what it means.',
        'اضغط على أي كلمة لسماعها ومعرفة معناها.',
      );
  String get targetWordNoMeaning => _(
        'This is one of the words in this session — its meaning stays hidden '
        'until the questions are done.',
        'هذه إحدى كلمات هذه الجلسة — يبقى معناها مخفيًا حتى تنتهي الأسئلة.',
      );
  String get noDictionaryEntry => _(
        'No dictionary entry for this word. You can still hear it.',
        'لا يوجد مدخل في القاموس لهذه الكلمة. لا يزال بإمكانك سماعها.',
      );
  String fromWord(String base) => _('from "$base"', 'من «$base»');
  String get addToMyWords => _('Add to my words', 'أضفها إلى كلماتي');
  String get alreadyInYourWords => _('Already in your words', 'موجودة في كلماتك');
  /// On a dictionary result the learner already owns (ADR-136).
  String get wordAlreadyAdded => _('Added', 'مضافة');
  // Speaking: the pre-conversation briefing (Part 2 §26).
  String get beforeYouSpeak => _('Before you start', 'قبل أن تبدأ');
  String get warmupHint => _(
        'A quick check before you talk. It is not scored — a word you miss '
        'simply comes back.',
        'مراجعة سريعة قبل الحديث. لا تُحتسب في تقييمك — والكلمة التي تخطئ '
        'فيها تعود إليك ببساطة.',
      );
  String warmupRemaining(int count) => _(
        count == 1 ? '1 word left' : '$count words left',
        count == 1 ? 'بقيت كلمة واحدة' : 'بقيت $count كلمات',
      );
  String get beforeYouSpeakHint => _(
        'You are about to have a short conversation. Try to use these words '
        'naturally — listen to each one first if you need to.',
        'ستجري محادثة قصيرة. حاول استخدام هذه الكلمات بشكل طبيعي — '
        'استمع إلى كل كلمة أولًا إن احتجت.',
      );
  String get startConversation => _('Start the conversation', 'ابدأ المحادثة');
  String get listenToSentence => _('Listen to this sentence', 'استمع إلى هذه الجملة');
  /// The target word said on its own, beside the question that asks about it.
  ///
  /// Listening is the one skill where the word is never read aloud in
  /// isolation — it arrives buried in a sentence, at speaking speed — so
  /// "what does it mean" is asked of a learner who may not have caught how it
  /// sounds at all (ADR-081).
  String get hearTheWord => _('Hear the word', 'استمع إلى الكلمة');
  String hearTheWordSlowly(String word) =>
      _('Hear "$word" slowly', 'استمع إلى «$word» ببطء');
  String hearTheWordNormally(String word) =>
      _('Hear "$word"', 'استمع إلى «$word»');
  String get audioUnavailable => _(
        'Audio is unavailable on this device — here is the sentence instead',
        'الصوت غير متاح على هذا الجهاز — إليك الجملة بدلًا من ذلك',
      );
  String get undoLetter => _('Undo last letter', 'تراجع عن آخر حرف');
  String get showHint => _('Need a hint?', 'تحتاج تلميحًا؟');

  /// Every press steps one rung down the ladder, so the label has to promise
  /// something *easier* than the help already on screen — otherwise it reads
  /// as the same button repeated.
  String get easierHint => _('Something easier', 'مساعدة أسهل');
  String spellingClueLabel(SpellingClueKind? kind) => switch (kind) {
        SpellingClueKind.definitionEn => _('Definition', 'التعريف'),
        SpellingClueKind.simplifiedDefinition =>
          _('In simpler words', 'بكلمات أبسط'),
        SpellingClueKind.synonym => _('Similar word', 'كلمة مرادفة'),
        SpellingClueKind.letterCount =>
          _('Number of letters', 'عدد الحروف'),
        _ => _('Meaning', 'المعنى'),
      };
  String get correct => _('Correct', 'إجابة صحيحة');
  String get incorrect => _('Not quite', 'إجابة غير صحيحة');
  String get correctAnswerIs => _('Correct answer', 'الإجابة الصحيحة');
  /// The instruction for one session item.
  ///
  /// Said in the learner's language, because it is the app talking rather than
  /// the material being taught. Anything the server wrote for this session in
  /// particular — a comprehension question, its options — has no key and is
  /// shown exactly as it arrived (ADR-035).
  String sessionPrompt(SessionPromptKey? key, String word) => switch (key) {
        SessionPromptKey.writeTheWord => _('Write the word', 'اكتب الكلمة'),
        SessionPromptKey.writeASentence => _(
            'Write one sentence using "$word".',
            'اكتب جملة واحدة تستخدم فيها «$word».',
          ),
        SessionPromptKey.writeASentenceAboutYourself => _(
            'Write one sentence about your own life using "$word".',
            'اكتب جملة واحدة عن حياتك تستخدم فيها «$word».',
          ),
        // [word] is deliberately unused. Listening's whole task is that the
        // learner never sees the word — they hear it inside a sentence and say
        // what it meant — so the question names it in no language (ADR-085).
        SessionPromptKey.listeningWordMeaning => _(
            'What does the word you just heard mean here?',
            'ما معنى الكلمة التي سمعتها في هذه الجملة؟',
          ),
        null => '',
      };

  /// The heading above the rewrite a learner is shown after writing.
  ///
  /// Named for what it is: the same sentence at their level, not a red pen.
  /// A learner who reads it as a correction concludes they made a mistake even
  /// when they did not (ADR-038).
  String atYourLevel(CefrLevel level) => _(
        'Your sentence at ${level.label}',
        'جملتك بمستوى ${level.label}',
      );

  /// Above the model sentence a learner can copy after a conversation.
  String get sayItLikeThis => _('Say it like this', 'قُلها هكذا');

  String get writeSentence =>
      _('Write your sentence', 'اكتب جملتك');
  String get evaluating => _('Evaluating…', 'جارٍ التقييم…');
  String get sendMessage => _('Send', 'إرسال');
  String get yourTurn => _('Your turn — type what you would say',
      'دورك — اكتب ما ستقوله');
  String get speakingHint => _(
        'Speak naturally — the microphone opens by itself when your tutor '
            'finishes.',
        'تحدث بشكل طبيعي — سيفتح الميكروفون تلقائيًا عندما ينتهي معلمك.',
      );

  // ── Voice conversation ────────────────────────────────────────────────────
  String get tutorSpeaking => _('Your tutor is speaking…', 'معلمك يتحدث…');
  String get listeningNow => _('Listening — go ahead', 'أستمع إليك — تفضل');
  String get thinking => _('Thinking…', 'أفكر…');
  String get tapToSpeak => _('Tap to speak', 'اضغط للتحدث');
  String get didNotCatchThat => _(
        "I didn't catch that. Tap the microphone and try again.",
        'لم أسمع ذلك. اضغط على الميكروفون وحاول مرة أخرى.',
      );
  // The server recogniser (ADR-107) could not be reached or no engine
  // answered. Not "I didn't catch that": the learner spoke fine, and should
  // know that trying again — or typing — is the way on.
  String get couldNotListen => _(
        "We couldn't listen just now. Try again, or type your answer.",
        'تعذّر علينا الاستماع الآن. حاول مرة أخرى، أو اكتب إجابتك.',
      );
  String get transcribing =>
      _('Writing down what you said…', 'نكتب ما قلته…');
  String get microphoneUnavailable => _(
        'This device cannot listen, so you can type your turn instead.',
        'هذا الجهاز لا يستطيع الاستماع، يمكنك كتابة دورك بدلًا من ذلك.',
      );
  // Push-to-talk. The learner starts and ends their own turn — nothing is
  // waiting for them to fall silent, because a learner hunting for a word in a
  // foreign language pauses constantly.
  String get tapWhenDone =>
      _('Speak freely — tap when you finish', 'تحدّث براحتك — اضغط عند الانتهاء');
  String get typeInstead => _('Type instead', 'اكتب بدلًا من ذلك');
  String get useVoice => _('Use voice', 'استخدم الصوت');
  String get discardRecording =>
      _('Delete and record again', 'احذف وسجّل من جديد');
  String get replayTurn => _('Say that again', 'أعد ما قلته');
  // ── Spoken placement ──────────────────────────────────────────────────────
  String get answerOutLoud => _('Answer out loud', 'أجب بصوتك');
  String get tapThenSpeak =>
      _('Tap the microphone and answer', 'اضغط الميكروفون وأجب');
  String get listeningToYou => _('Listening…', 'أستمع إليك…');
  String get yourAnswer => _('Your answer', 'إجابتك');
  String get speakAgain => _('Answer again', 'أجب مرة أخرى');
  String get micUnavailableType => _(
        'This device cannot listen. You can type your answer instead.',
        'هذا الجهاز لا يستطيع الاستماع. يمكنك كتابة إجابتك بدلًا من ذلك.',
      );
  // The recording, handed back after the test (§5). During the session it was
  // the test itself; afterwards it is study material.
  String get listenAgain => _('Listen again', 'استمع مرة أخرى');
  String get stopAudio => _('Stop', 'إيقاف');
  String get tapLetters => _('Tap the letters in order', 'اضغط الحروف بالترتيب');
  String get clear => _('Clear', 'مسح');
  String get checkAnswer => _('Check', 'تحقق');
  String get sessionComplete => _('Session complete', 'انتهت الجلسة');
  String get backToHub => _('Back to Skills Hub', 'العودة إلى مركز المهارات');
  String get comprehension => _('Comprehension', 'فهم المحتوى');
  String becameActiveMsg(String word) => _(
        '"$word" completed all five skills and moved to Active Vocabulary.',
        '«$word» أكملت المهارات الخمس وانتقلت إلى المفردات النشطة.',
      );
  String nextSkillOn(String skill, String when) =>
      _('$skill on $when', '$skill في $when');
  String get retryScheduled =>
      _('Will come back for another try', 'ستعود لمحاولة أخرى');
  String get noWordsDue => _(
        'No words are due for this skill yet.',
        'لا توجد كلمات مستحقة لهذه المهارة الآن.',
      );
  String get noWordsDueBody => _(
        'Words become available after the scheduled gap between skills — that gap is what makes the memory work.',
        'تصبح الكلمات متاحة بعد الفاصل الزمني بين المهارات، وهذا الفاصل هو ما يقوّي التذكّر.',
      );

  // The empty-pipeline fallback (Part 2 §5). Practice is real content and real
  // questions, but it owns no words — so the offer says exactly that, and the
  // session says it again while it runs.
  String get practiceOfferBody => _(
        'Words become available after the scheduled gap between skills. You can '
        'still practise with a passage in the meantime — it will not change any '
        'of your words.',
        'تصبح الكلمات متاحة بعد الفاصل الزمني بين المهارات. يمكنك في هذه '
        'الأثناء التدرّب على نص قرائي — ولن يؤثر ذلك على أي من كلماتك.',
      );
  String get practiseAnyway => _('Practise anyway', 'تدرّب على أي حال');
  String get practiceSession => _('Practice', 'تدريب');
  String get practiceNotCounted => _(
        'Practice only — your words are not affected.',
        'تدريب فقط — لا تتأثر كلماتك.',
      );

  // Weekly review
  String get reviewRemaining => _('Remaining', 'المتبقي');
  String get reviewRequeued =>
      _('This word will come back', 'ستعود هذه الكلمة مرة أخرى');
  String get weeklyScore => _('Weekly score', 'نتيجة الأسبوع');
  String get firstPassCorrect =>
      _('Correct on first attempt', 'صحيحة من المحاولة الأولى');
  String get reviewDoesNotChange => _(
        'This review measures memory. It does not change any word\'s skill state.',
        'هذه المراجعة تقيس التذكّر فقط ولا تغيّر حالة أي كلمة.',
      );

  // Settings
  String get settings => _('Settings', 'الإعدادات');
  String get profile => _('Profile', 'الملف الشخصي');
  String get skillLevels => _('Skill levels', 'مستويات المهارات');
  String get yourLevel => _('Your choice', 'اختيارك');
  String get systemLevel => _('System-validated', 'المستوى المُثبت من النظام');
  String get levelExplainer => _(
        'Changing your level changes the difficulty of generated content only. Progression and archiving follow the level WordOS has validated from your performance.',
        'تغيير مستواك يغيّر صعوبة المحتوى فقط. أما التقدّم والأرشفة فيعتمدان على المستوى الذي أثبته أداؤك.',
      );
  String get spellingNotLevelled => _(
        'Measured, but not a CEFR level',
        'تُقاس، لكنها ليست مستوى CEFR',
      );
  String get dailyTargets => _('Daily word targets', 'الهدف اليومي للكلمات');
  String get dailyTargetsExplainer => _(
        'Each skill can carry a different load.',
        'يمكن أن يختلف العدد من مهارة إلى أخرى.',
      );
  // ── Where Spelling's hints start (ADR-115) ────────────────────────────────
  String get spellingHintsTitle =>
      _('Spelling hints', 'تلميحات التهجئة');
  String get spellingHintsExplainer => _(
        'Every word starts here. Each tap on the hint button steps to an '
        'easier one, and the next word starts here again.',
        'كل كلمة تبدأ من هنا، وكل ضغطة على التلميح تنزل خطوة أسهل، '
        'والكلمة التالية ترجع تبدأ من هنا.',
      );

  /// A rung of the ladder, named for choosing a start — fuller than the
  /// short label shown on the hint itself.
  String spellingHintStartName(SpellingClueKind kind) => switch (kind) {
        SpellingClueKind.definitionEn =>
          _('Dictionary definition', 'تعريف من القاموس'),
        SpellingClueKind.simplifiedDefinition =>
          _('Simplified definition', 'تعريف مبسّط'),
        SpellingClueKind.synonym => _('Synonyms', 'مرادفات'),
        SpellingClueKind.arabicMeaning =>
          _('Arabic meaning', 'المعنى بالعربية'),
        SpellingClueKind.letterCount => _('Number of letters', 'عدد الحروف'),
      };

  /// Automatic, and what it means for them, so the choice is informed.
  String spellingHintAutomatic(SpellingClueKind start) => _(
        'Automatic — for your level: ${spellingHintStartName(start).toLowerCase()}',
        'تلقائي — حسب مستواك: ${spellingHintStartName(start)}',
      );
  String get spellingHintsSaved => _(
        'Saved. Your next Spelling session starts here.',
        'تم الحفظ. جلسة التهجئة القادمة تبدأ من هنا.',
      );

  String get interests => _('Interests', 'الاهتمامات');
  String get appearance => _('Appearance', 'المظهر');
  String get themeSystem => _('System', 'النظام');
  String get themeLight => _('Light', 'فاتح');
  String get themeDark => _('Dark', 'داكن');
  String get language => _('Language', 'اللغة');
  String get developerTools => _('Developer tools', 'أدوات المطوّر');

  // ── Feedback (ADR-053) ─────────────────────────────────────────────────────
  String get feedbackSection => _('Help', 'المساعدة');
  String get feedbackTitle =>
      _('Message the team', 'راسل فريق التطبيق');
  String get feedbackHint => _(
        'Report a problem or suggest something',
        'أبلغ عن مشكلة أو اقترح شيئًا',
      );
  String get feedbackPrompt => _(
        'Tell us what happened. We read every message.',
        'اكتب لنا ما حدث. نقرأ كل رسالة.',
      );
  String get feedbackPlaceholder => _(
        'What went wrong, or what would you like to see?',
        'ما الذي حدث؟ أو ما الذي تودّ رؤيته؟',
      );
  String get feedbackSend => _('Send', 'إرسال');
  String get feedbackTopicLabel => _('What is it about?', 'عن أي جزء؟');

  /// The short names of the feedback topics (ADR-125).
  String feedbackTopic(FeedbackTopic topic) => switch (topic) {
        FeedbackTopic.reading => _('Reading', 'القراءة'),
        FeedbackTopic.listening => _('Listening', 'الاستماع'),
        FeedbackTopic.speaking => _('Speaking', 'المحادثة'),
        FeedbackTopic.writing => _('Writing', 'الكتابة'),
        FeedbackTopic.spelling => _('Spelling', 'التهجئة'),
        FeedbackTopic.weeklyReview => _('Weekly review', 'المراجعة الأسبوعية'),
        FeedbackTopic.addWord => _('Adding words', 'إضافة كلمة'),
        FeedbackTopic.other => _('Something else', 'شيء آخر'),
      };
  String get feedbackSending => _('Sending…', 'جارٍ الإرسال…');
  String get feedbackSent =>
      _('Sent — thank you.', 'تم الإرسال — شكرًا لك.');
  String get feedbackFailed => _(
        'That could not be sent. Try again in a moment.',
        'تعذّر الإرسال. حاول بعد لحظة.',
      );

  String get supportTitle =>
      _('Contact support', 'تواصل مع الدعم');
  String get supportHint => _(
        'Chat with the developer on WhatsApp',
        'محادثة مع المطوّر عبر واتساب',
      );
  String get supportUnavailable => _(
        'WhatsApp could not be opened. You can reach us on this number:',
        'تعذّر فتح واتساب. يمكنك التواصل معنا على هذا الرقم:',
      );

  // The Owner's side of it.
  String get devFeedback => _('Feedback', 'الملاحظات');
  String get devFeedbackTitle => _('User feedback', 'ملاحظات المستخدمين');
  String get devFeedbackHint => _(
        'What learners have written, unread first.',
        'ما كتبه المتعلمون، غير المقروء أولًا.',
      );
  String get devFeedbackEmpty =>
      _('No messages yet.', 'لا توجد رسائل بعد.');
  String devFeedbackUnread(int count) => _(
        '$count unread',
        '$count غير مقروءة',
      );
  String get devFeedbackMarkHandled => _('Mark handled', 'تمّت المعالجة');
  String get devFeedbackMarkNew => _('Mark unread', 'أعِدها غير مقروءة');
  String get devFeedbackHandled => _('Handled', 'مُعالجة');
  String get devContact => _('Contact', 'التواصل');
  String get devNoPhone => _('No number given', 'لم يُدخل رقمًا');
  String get devCopied => _('Copied', 'تم النسخ');

  // Owner / developer dashboard
  String get developerDashboard =>
      _('Developer Dashboard', 'لوحة تحكم المطوّر');
  String get devEntryHint => _(
        'Users, analytics and algorithm health',
        'المستخدمون والتحليلات وصحّة الخوارزمية',
      );
  // The dashboard's reporting window (Part 3).
  String get devRangeAllTime => _('All time', 'كل الوقت');
  String get devRangeToday => _('Today', 'اليوم');
  String devRangeDays(int days) => _('$days days', '$days أيام');
  String get devRangeCustom => _('Custom…', 'مخصص…');
  String get devRangeCustomTitle =>
      _('How many days?', 'كم عدد الأيام؟');
  String devShowingRange(String range) =>
      _('Showing: $range', 'المعروض: $range');
  String get devSearchUsers =>
      _('Search by name or email', 'ابحث بالاسم أو البريد');
  /// Accounts, not learners.
  ///
  /// This list shows every account including the Owner's own, while the
  /// overview counts learners alone — so calling both "learners" made two
  /// screens disagree about the same word (185 here, 180 there).
  String devUsersFound(int count) => _(
        count == 1 ? '1 account' : '$count accounts',
        count == 1 ? 'حساب واحد' : '$count حساب',
      );
  String get devNoUsersMatch =>
      _('No learners match', 'لا يوجد متعلّمون مطابقون');
  // Placement evidence (Part 3): the answers behind a level, and where the
  // learner started against where they are now.
  String get devPlacementEvidence =>
      _('Placement evidence', 'أدلة تحديد المستوى');
  String get devInitialVsCurrent =>
      _('Started at → now', 'البداية ← الآن');
  String get devInitialVsCurrentHint => _(
        'The band placement assigned, beside the level the system has since '
        'validated from real sessions.',
        'المستوى الذي حدده الاختبار، بجانب المستوى الذي تحقّق منه النظام من '
        'الجلسات الفعلية.',
      );
  String get devPlacementAnswers => _('Answers', 'الإجابات');
  String get devPlacementAnswersHint => _(
        'Every item asked, with what the learner actually answered.',
        'كل سؤال طُرح، مع ما أجاب به المتعلّم فعليًا.',
      );
  String devTestVersion(int version) =>
      _('Test version $version', 'إصدار الاختبار $version');
  String devFallbackScored(int count) => _(
        '$count scored offline',
        'صُحّحت $count دون الذكاء الاصطناعي',
      );
  String devAlsoEvidenceFor(String skill) =>
      _('Also evidence for $skill', 'دليل أيضًا على $skill');
  String get devNoPlacement =>
      _('No placement test on record', 'لا يوجد اختبار تحديد مستوى مسجّل');
  String get devOverview => _('Overview', 'نظرة عامة');
  String get devUsers => _('Users', 'المستخدمون');
  String get devUserCount => _('Learners', 'المتعلمون');
  String get devActiveToday => _('Active today', 'نشطون اليوم');
  String devActiveThisWeek(int count) =>
      _('$count this week', '$count هذا الأسبوع');
  String get devAvgWordsPerDay =>
      _('Words / learner / day', 'كلمات لكل متعلم يوميًا');
  String devWordsTotal(int count) => _('$count total', '$count إجمالًا');
  String get devAvgSessions => _('Sessions / learner', 'جلسات لكل متعلم');
  /// The typical session, formatted as a person would say it.
  ///
  /// Was the mean, printed in raw seconds — which read "avg 2716s" for a
  /// population whose middle session is sixteen seconds long.
  String devTypicalDuration(int seconds) {
    final text = seconds >= 60
        ? _('${seconds ~/ 60}m ${seconds % 60}s', '${seconds ~/ 60}د ${seconds % 60}ث')
        : _('${seconds}s', '$secondsث');
    return _('typical $text', 'المعتاد $text');
  }
  String get devPipelineCompletion =>
      _('Pipeline completion', 'إكمال المسار');
  String get devPipelineCompletionHint =>
      _('added → Active', 'من الإضافة إلى النشطة');
  String get devAiFallback => _('AI fallback rate', 'نسبة بديل الذكاء');
  String get devAiFallbackHint =>
      _('scored without AI', 'قُيّمت بدون ذكاء اصطناعي');
  String get devPassRate => _('Pass rate by skill', 'نسبة النجاح لكل مهارة');
  String get devPassRateHint => _(
        'A skill far below the others usually means the task is mistuned, not that learners are weak.',
        'انخفاض مهارة كثيرًا عن البقية يعني غالبًا أن التمرين غير مضبوط، لا أن المتعلمين ضعفاء.',
      );
  String get devFirstAttempt =>
      _('First-attempt accuracy', 'دقة المحاولة الأولى');
  String get devFirstAttemptHint => _(
        'Of the words this skill has decided, the share that passed without a retry.',
        'من الكلمات التي حُسم أمرها في هذه المهارة، نسبة ما نجح دون إعادة.',
      );
  String get devFailureDistribution =>
      _('Where failures land', 'أين تتركز الإخفاقات');
  String get devFailureDistributionHint => _(
        'Share of all failures attributable to each skill.',
        'نصيب كل مهارة من إجمالي الإخفاقات.',
      );
  String get devLevelDistribution =>
      _('Level distribution', 'توزيع المستويات');
  String get devLevelDistributionHint => _(
        'System-validated levels only. Spelling is measured but never levelled.',
        'المستويات المُثبتة من النظام فقط. التهجئة تُقاس ولا تُصنَّف بمستوى.',
      );
  String get devTopInterests => _('Interests', 'الاهتمامات');
  String get devTopInterestsHint => _(
        'Marked ✨ = typed by a learner, not in our catalogue yet.',
        'المعلَّمة ✨ كتبها المتعلمون ولم تُدرَج في القائمة بعد.',
      );
  String get devOwnerRole => _('Owner', 'مالك');
  String devUserRowSummary(int words, int active, int sessions) => _(
        '$words words · $active active · $sessions sessions done',
        '$words كلمة · $active نشطة · $sessions جلسة مكتملة',
      );
  String devLastActive(String when) =>
      _('Last active $when', 'آخر نشاط $when');
  String get devNeverActive => _('Never active', 'لا يوجد نشاط');
  String get devToolsUnavailable =>
      _('Not available on the real backend', 'غير متاح مع الخادم الحقيقي');
  String get devToolsUnavailableBody => _(
        'Time travel only exists in the development mock.',
        'السفر عبر الزمن موجود فقط في النسخة التجريبية.',
      );

  // Owner → user detail
  String get devAccount => _('Account', 'الحساب');

  // ── The time skip (ADR-037) ────────────────────────────────────────────────
  String get devTimeTravel => _('Testing tools', 'أدوات الاختبار');
  String get devSkipDays => _('Skip 2 days', 'تقديم يومين');
  String get devSkipDaysHint => _(
        'The pipeline waits two days between one skill and the next. This brings '
        'this learner\'s waiting skills forward so the gap can be tested without '
        'waiting — nothing that already happened changes, and the skip is recorded.',
        'يفصل المسار يومين بين مهارة وأخرى. هذا يقدّم المهارات المنتظرة لهذا '
        'المتعلّم حتى تُختبر الفجوة دون انتظار — لا يتغيّر شيء مما حدث فعلًا، '
        'والتقديم يُسجَّل.',
      );
  String devSkipDaysDone(int days, int due) => _(
        'Moved $days days forward — $due skills are available now.',
        'تم التقديم $days يومين — $due مهارة متاحة الآن.',
      );
  String get devJoined => _('Joined', 'تاريخ الانضمام');
  String get devLastActiveLabel => _('Last active', 'آخر نشاط');
  String get devSignIns => _('Sign-ins', 'مرات الدخول');
  String get devVocabularyHint =>
      _('Lifecycle and recent additions.', 'دورة الحياة والإضافات الأخيرة.');
  String get devToday => _('Today', 'اليوم');
  String get devThisWeek => _('This week', 'هذا الأسبوع');
  String get devThisMonth => _('This month', 'هذا الشهر');
  String get devLevelsHint => _(
        'Chosen level and system-validated level are shown separately — the gap between them is the signal.',
        'يُعرض المستوى المختار والمستوى المُثبت منفصلين، والفارق بينهما هو المؤشر.',
      );
  String get devSkillPerformance =>
      _('Performance by skill', 'الأداء لكل مهارة');
  String get devSkillPerformanceHint => _(
        'Sessions completed, and words passed versus failed.',
        'الجلسات المكتملة والكلمات الناجحة مقابل الفاشلة.',
      );
  /// Three numbers that do not add up, because they are not the same thing:
  /// a session covers several words, so sessions can never be the sum of the
  /// two word counts beside them. The unit is now said out loud.
  String devSkillStatLine(int sessions, int passed, int failed) => _(
        '$sessions sessions · words: $passed passed, $failed failed',
        '$sessions جلسة · الكلمات: $passed ناجحة، $failed فاشلة',
      );
  String get devDaily => _('Day by day', 'يومًا بيوم');
  String get devDailyHint => _(
        'Faded columns are days with no sign-in.',
        'الأعمدة الباهتة أيام بلا تسجيل دخول.',
      );
  String get devDailyWordsAdded => _('Words added', 'الكلمات المضافة');
  String get devDailySessions => _('Skill attempts', 'محاولات المهارات');
  String get devMistakes => _('Words got wrong', 'الكلمات الخاطئة');
  String get devMistakesHint => _(
        'A wrong answer never deletes a word — it schedules it again.',
        'الإجابة الخاطئة لا تحذف الكلمة، بل تعيد جدولتها.',
      );
  String get devNoMistakes => _('No mistakes recorded', 'لا أخطاء مسجلة');
  String get devLevelHistory => _('Level history', 'سجل المستويات');
  String get devLevelHistoryHint => _(
        'A wide gap between what the learner chose and what the system proved is the interesting signal.',
        'الفارق الكبير بين ما اختاره المتعلم وما أثبته النظام هو المؤشر المهم.',
      );
  String get devNoLevelChanges =>
      _('No level changes yet', 'لا تغييرات في المستوى بعد');
  String devSystemChanges(int count) =>
      _('$count system-validated', '$count مُثبت من النظام');
  String devManualChanges(int count) =>
      _('$count manual', '$count يدوي');
  String get devMastered => _('Mastered (Active)', 'متقنة (نشطة)');
  String get devMasteredHint => _(
        'Passed all five skills.',
        'اجتازت المهارات الخمس.',
      );
  String get devNoneYet => _('None yet', 'لا شيء بعد');
  String get timeTravel => _('Time travel', 'السفر عبر الزمن');
  String get timeTravelExplainer => _(
        'Mock backend only: skip ahead to see words become due after the skill gap.',
        'للخادم التجريبي فقط: تقدّم بالوقت لترى الكلمات تصبح مستحقة بعد الفاصل الزمني.',
      );
  String get advanceTwoDays => _('Skip 2 days', 'تقديم يومين');
  String get resetClock => _('Reset clock', 'إعادة ضبط الوقت');
  String clockOffsetLabel(int days) =>
      _('Clock is $days days ahead', 'الوقت متقدّم $days يومًا');

  // Guided tour (ADR-128). Each card says what the learner *does* here, in a
  // sentence or two — never the name of the widget alone.
  String get tourSkip => _('Skip', 'تخطي');
  String get tourDone => _('Got it', 'فهمت');
  String get helpSection => _('Help', 'المساعدة');
  String get replayTour => _('Replay the app tour', 'إعادة جولة التعريف');
  String get replayTourHint => _(
        'A quick look at what each part of the app does.',
        'شرح سريع لما يفعله كل قسم في التطبيق.',
      );

  // Placement — said before the first question.
  String get tourPlacementIntroTitle =>
      _('Next: a short placement test', 'الخطوة التالية: تحديد المستوى');
  String get tourPlacementIntroBody => _(
        'It is required, and it is only eight questions — so your words and '
            'passages start at the level that fits you in each skill.',
        'خطوة ضرورية، وهي ثمانية أسئلة فقط — حتى تبدأ كلماتك ونصوصك من '
            'المستوى المناسب لك في كل مهارة.',
      );
  String get tourPlacementNotFinalTitle =>
      _('This is not your final level', 'هذا ليس مستواك النهائي');
  String get tourPlacementNotFinalBody => _(
        'The result is only a starting point. If it suits you, keep it. If it '
            'feels hard, lower it — or raise it if it is easy — any time from '
            'Settings.',
        'النتيجة مجرد نقطة بداية: إن ناسبك المستوى فابقَ عليه، وإن وجدته صعبًا '
            'فاخفضه — أو ارفعه إن كان سهلًا — في أي وقت من الإعدادات.',
      );
  String get tourPlacementStartTitle => _('Ready?', 'جاهز؟');
  String get tourPlacementStartBody => _(
        'Answer naturally — there is nothing to prepare. Press Start when you '
            'are ready.',
        'أجب بشكل طبيعي، لا تحتاج أي تحضير. اضغط «ابدأ» عندما تكون جاهزًا.',
      );

  // Placement — the first question, and the first of each kind.
  String get tourQuestionSkillTitle =>
      _('The skill being measured', 'المهارة التي يقيسها السؤال');
  String get tourQuestionSkillBody => _(
        'Each question tests one skill — reading, listening, speaking, '
            'spelling or writing. This tag says which.',
        'كل سؤال يقيس مهارة واحدة: القراءة أو الاستماع أو التحدث أو التهجئة أو '
            'الكتابة — وهذا الوسم يخبرك بها.',
      );
  String get tourQuestionProgressTitle => _('Where you are', 'أين وصلت');
  String get tourQuestionProgressBody => _(
        'Eight questions in total. This bar fills as you go.',
        'ثمانية أسئلة فقط، ويمتلئ هذا الشريط كلما تقدّمت.',
      );
  String get tourQuestionNextTitle => _('Then press Next', 'ثم اضغط «التالي»');
  String get tourQuestionNextBody => _(
        'Once you have answered, this takes you to the next question.',
        'بعد أن تجيب، ينقلك هذا الزر إلى السؤال التالي.',
      );
  String get tourChoiceTitle => _('Pick one answer', 'اختر إجابة واحدة');
  String get tourChoiceBody => _(
        'Tap the option you think is right. You can change it before you '
            'press Next.',
        'اضغط على الخيار الذي تراه صحيحًا، ويمكنك تغييره قبل أن تضغط «التالي».',
      );
  String get tourPassageTitle => _('Read first', 'اقرأ أولًا');
  String get tourPassageBody => _(
        'Read this short text, then answer the question under it.',
        'اقرأ هذا النص القصير، ثم أجب عن السؤال الذي تحته.',
      );
  String get tourListenTitle => _('Listen first', 'استمع أولًا');
  String get tourListenBody => _(
        'Press play to hear the clip, or the slow button to hear it slowly. '
            'Listen as many times as you like.',
        'اضغط تشغيل لتسمع المقطع، أو زر السرعة البطيئة لتسمعه ببطء. استمع كما '
            'تشاء.',
      );
  String get tourSpeakTitle => _('Answer out loud', 'أجب بصوتك');
  String get tourSpeakBody => _(
        'Press the microphone and speak in English, then press it again when '
            'you finish. If you cannot speak right now, you can type instead.',
        'اضغط على الميكروفون وتحدّث بالإنجليزية، ثم اضغطه مرة أخرى عند '
            'الانتهاء. وإن لم تستطع التحدث الآن يمكنك الكتابة بدلًا من ذلك.',
      );
  String get tourWriteTitle => _('Write your answer', 'اكتب إجابتك');
  String get tourWriteBody => _(
        'Type your answer in English here — a sentence or two is enough.',
        'اكتب إجابتك هنا بالإنجليزية — جملة أو جملتان تكفي.',
      );

  // Placement — the result.
  String get tourResultLevelsTitle =>
      _('Your starting levels', 'مستوياتك المبدئية');
  String get tourResultLevelsBody => _(
        'Not final. If a level feels too hard, lower it from Settings → Skill '
            'levels; if it feels too easy, raise it.',
        'ليست نهائية. إن شعرت أن مستوى ما صعب عليك فاخفضه من «الإعدادات ← '
            'مستويات المهارات»، وإن كان سهلًا فارفعه.',
      );
  String get tourResultStartTitle => _('All set', 'كل شيء جاهز');
  String get tourResultStartBody =>
      _('Press here to start learning.', 'اضغط هنا لتبدأ التعلّم.');

  // The hub, and the bar under it.
  String tourHubWelcomeTitle(String name) => name.isEmpty
      ? _('Welcome to WordOS', 'أهلًا بك في WordOS')
      : _('Welcome, $name!', 'أهلًا $name!');
  String get tourHubWelcomeBody => _(
        'A quick look around — it takes less than a minute.',
        'جولة سريعة في التطبيق — لن تستغرق أكثر من دقيقة.',
      );
  String get tourHubTodayTitle => _('Today', 'كلمات اليوم');
  String get tourHubTodayBody => _(
        'How many new words you have added today.',
        'عدد الكلمات الجديدة التي أضفتها اليوم.',
      );
  String get tourHubReadingTitle =>
      _('Every word starts here', 'كل كلمة تبدأ من هنا');
  String get tourHubReadingBody => _(
        'This is Reading. Tap a skill to start its session — a short text '
            'written around your own words.',
        'هذه مهارة القراءة. اضغط على أي مهارة لتبدأ جلستها — نص قصير مكتوب '
            'حول كلماتك أنت.',
      );
  String get tourHubSkillsTitle =>
      _('Five skills, one journey', 'خمس مهارات، رحلة واحدة');
  String get tourHubSkillsBody => _(
        'Each word moves Reading → Listening → Speaking → Spelling → Writing, '
            'two days apart. The badge beside a skill is your level in it.',
        'تنتقل كل كلمة: قراءة ← استماع ← تحدّث ← تهجئة ← كتابة، بفاصل يومين '
            'بين كل مهارة. والشارة بجانب المهارة هي مستواك فيها.',
      );
  String get tourHubWeeklyBody => _(
        'Once a week, a quick check of the words you have met.',
        'مرة كل أسبوع، مراجعة سريعة للكلمات التي مررت بها.',
      );
  String get tourHubCountsTitle =>
      _('Your vocabulary at a glance', 'حصيلتك في لمحة');
  String get tourHubCountsBody => _(
        'Learning: still on its journey. Active: mastered and in use. '
            'Archived: kept for good.',
        'قيد التعلّم: ما زالت في رحلتها. نشطة: أتقنتها وتُستخدم. مؤرشفة: '
            'محفوظة دائمًا.',
      );
  String get tourHubAddBody => _(
        'Met a new word? Add it here and pick the meaning you intend — it '
            'joins Reading straight away.',
        'صادفت كلمة جديدة؟ أضفها من هنا واختر المعنى الذي تقصده — وتدخل مهارة '
            'القراءة فورًا.',
      );
  String get tourHubWordsBody => _(
        'Here you will find all your words, and how far each one has got.',
        'هنا ستجد كل كلماتك، وأين وصلت كل كلمة في رحلتها.',
      );
  String get tourHubSettingsBody => _(
        'Change your levels, daily words, language and look — and replay this '
            'tour any time.',
        'غيّر مستوياتك وعدد كلماتك اليومية واللغة والمظهر — ومن هنا تعيد هذه '
            'الجولة متى شئت.',
      );
  String get tourHubDoneTitle => _('You are ready!', 'أنت جاهز!');
  String get tourHubDoneBody => _(
        'Start by adding a word, or open Reading.',
        'ابدأ بإضافة كلمة، أو افتح مهارة القراءة.',
      );

  // My Words.
  String get tourWordsTitle => _('Your words', 'كلماتك');
  String get tourWordsBody => _(
        'Every word you add is kept here — nothing is ever lost.',
        'كل كلمة تضيفها تُحفظ هنا — ولا يضيع منها شيء.',
      );
  String get tourWordsSearchTitle => _('Find a word', 'ابحث عن كلمة');
  String get tourWordsSearchBody => _(
        'Type part of a word to find it quickly.',
        'اكتب جزءًا من الكلمة لتجدها بسرعة.',
      );
  String get tourWordsTileTitle => _('Open a word', 'افتح الكلمة');
  String get tourWordsTileBody => _(
        'Tap a word to see its journey through the five skills. Swipe it '
            'sideways to delete it.',
        'اضغط على الكلمة لترى رحلتها في المهارات الخمس، واسحبها جانبًا لحذفها.',
      );

  // A word's own page.
  String get tourWordListenTitle => _('Hear it', 'استمع إليها');
  String get tourWordListenBody => _(
        'Hear the word spoken — at normal speed or slowly.',
        'استمع إلى نطق الكلمة — بالسرعة العادية أو ببطء.',
      );
  String get tourWordMeaningTitle =>
      _('The meaning you chose', 'المعنى الذي اخترته');
  String get tourWordMeaningBody => _(
        'Not the meaning you intended? Change it here.',
        'ليس هذا المعنى الذي قصدته؟ غيّره من هنا.',
      );
  String get tourWordSkillsTitle => _('Its journey', 'رحلتها');
  String get tourWordSkillsBody => _(
        'Each skill shows whether it is passed, open now, or when it opens.',
        'تُظهر كل مهارة هل اجتزتها، أو أنها متاحة الآن، أو متى تُفتح.',
      );
  String get tourWordDeleteBody => _(
        'Do not need this word any more? Delete it from here.',
        'لم تعد تحتاج هذه الكلمة؟ احذفها من هنا.',
      );

  // Adding a word.
  String get tourAddFieldTitle => _('Type the word', 'اكتب الكلمة');
  String get tourAddFieldBody => _(
        'Type the English word you met. Matching words and their meanings '
            'appear as you type.',
        'اكتب الكلمة الإنجليزية التي صادفتها، وستظهر الكلمات المطابقة ومعانيها '
            'أثناء الكتابة.',
      );
  String get tourAddMeaningTitle => _('Choose your meaning', 'اختر المعنى');
  String get tourAddMeaningBody => _(
        'Pick the meaning you intend — it is the one every skill will teach '
            'you. Not listed? You can write your own.',
        'اختر المعنى الذي تقصده — فهو المعنى الذي ستعلّمك إياه كل المهارات. '
            'وإن لم تجده يمكنك كتابة معناك بنفسك.',
      );

  // Settings.
  String get tourSettingsLevelsTitle => _('Your levels', 'مستوياتك');
  String get tourSettingsLevelsBody => _(
        'The level you learn at in each skill. Too hard? Lower it. Too easy? '
            'Raise it. Your next session follows the change.',
        'المستوى الذي تتعلّم به في كل مهارة. صعب عليك؟ اخفضه. سهل؟ ارفعه. '
            'وجلستك التالية تتبع التغيير.',
      );
  String get tourSettingsTargetsBody => _(
        'How many words each skill brings you a day.',
        'كم كلمة تتدرّب عليها يوميًا في كل مهارة.',
      );
  String get tourSettingsLookTitle => _('Language and look', 'اللغة والمظهر');
  String get tourSettingsLookBody => _(
        'Switch between Arabic and English, and between light and dark.',
        'بدّل بين العربية والإنجليزية، وبين الوضع الفاتح والداكن.',
      );
  String get tourSettingsReplayTitle =>
      _('Need a reminder?', 'تحتاج تذكيرًا؟');
  String get tourSettingsReplayBody => _(
        'Replay this tour from here whenever you like.',
        'أعد هذه الجولة من هنا متى شئت.',
      );

  // The first session of each skill.
  String tourSessionTitle(SkillType skill) => switch (skill) {
        SkillType.reading => _('How Reading works', 'كيف تعمل القراءة'),
        SkillType.listening => _('How Listening works', 'كيف يعمل الاستماع'),
        SkillType.speaking => _('How Speaking works', 'كيف يعمل التحدث'),
        SkillType.spelling => _('How Spelling works', 'كيف تعمل التهجئة'),
        SkillType.writing => _('How Writing works', 'كيف تعمل الكتابة'),
      };
  String tourSessionBody(SkillType skill) => switch (skill) {
        SkillType.reading => _(
            'Read the passage — your words are in it. Tap any word to see '
                'its meaning, then answer the questions.',
            'اقرأ النص — كلماتك موجودة فيه. اضغط على أي كلمة لترى معناها، ثم '
                'أجب عن الأسئلة.',
          ),
        SkillType.listening => _(
            'Press play when you are ready and listen to the clip, then '
                'answer the questions. You can pause and carry on.',
            'اضغط تشغيل عندما تكون جاهزًا واستمع إلى المقطع، ثم أجب عن '
                'الأسئلة. ويمكنك الإيقاف والمتابعة.',
          ),
        SkillType.speaking => _(
            'A quick warm-up, then a short conversation. Press the microphone, '
                'speak, and press it again when you finish — and try to use '
                'your words.',
            'تمرين إحماء سريع، ثم محادثة قصيرة. اضغط على الميكروفون وتحدّث، ثم '
                'اضغطه مرة أخرى عند الانتهاء — وحاول أن تستخدم كلماتك.',
          ),
        SkillType.spelling => _(
            'Build the word from the letter tiles using the clue. Stuck? Ask '
                'for a hint and the clue gets easier.',
            'كوّن الكلمة من مربعات الحروف بالاستعانة بالتلميح. احترت؟ اطلب '
                'تلميحًا ويصبح التلميح أسهل.',
          ),
        SkillType.writing => _(
            'Write one sentence with each word. Then you will see your sentence '
                'the way a writer at your level would put it.',
            'اكتب جملة واحدة بكل كلمة، ثم سترى جملتك كما يكتبها كاتب في مستواك.',
          ),
      };
  // Inside each skill — every part of a session, the first time it appears.
  String get tourPassageCardTitle => _('Your passage', 'نصّك');
  String get tourPassageCardBody => _(
        'Written around your own words. Tap any word to see what it means in '
            'this sentence — and add it to your words if it is new.',
        'مكتوب حول كلماتك أنت. اضغط على أي كلمة لترى معناها في هذه الجملة — '
            'وأضفها لكلماتك إن كانت جديدة.',
      );
  String get tourTargetsTitle => _('This session’s words', 'كلمات هذه الجلسة');
  String get tourTargetsBody => _(
        'These are the words you are practising. Look out for them in the '
            'text — the questions will ask about them.',
        'هذه الكلمات التي تتدرّب عليها الآن. ابحث عنها في النص — فالأسئلة '
            'ستسألك عنها.',
      );
  String get tourDoneReadingTitle =>
      _('Then to the questions', 'ثم إلى الأسئلة');
  String get tourDoneReadingBody => _(
        'When you have finished reading, press here. You can still come back '
            'to the text during the questions.',
        'عندما تنتهي من القراءة اضغط هنا. وتستطيع الرجوع إلى النص أثناء الأسئلة '
            'أيضًا.',
      );
  String get tourQuestionCountTitle => _('Question by question', 'سؤال بسؤال');
  String get tourQuestionCountBody => _(
        'Which question you are on, and how many are left.',
        'هنا ترى رقم السؤال الحالي، وكم بقي.',
      );
  String get tourReadOptionsBody => _(
        'Tap the answer you think is right — nothing is sent yet, so you can '
            'change your mind.',
        'اضغط على الإجابة التي تراها صحيحة — لن تُرسَل بعد، فيمكنك تغيير رأيك.',
      );
  String get tourBackToPassageTitle =>
      _('Back to the text, any time', 'ارجع للنص متى شئت');
  String get tourBackToPassageBody => _(
        'Forgot a detail? This brings the passage back, and returns you to the '
            'same question.',
        'نسيت تفصيلة؟ هذا الزر يعيد لك النص، ثم يرجعك إلى نفس السؤال.',
      );
  String get tourCheckTitle => _('Check, then next', 'تحقّق، ثم التالي');
  String get tourCheckBody => _(
        'Press Check to see if you were right and why. The same button then '
            'takes you to the next question.',
        'اضغط «تحقق» لترى هل أصبت ولماذا، ثم يصبح نفس الزر «التالي».',
      );
  String get tourWordQuestionTitle =>
      _('A question about one of your words', 'سؤال عن إحدى كلماتك');
  String get tourWordQuestionBody => _(
        'Here is the word in its sentences from the text. Work out what it '
            'means here — and listen to it, normally or slowly.',
        'هذه الكلمة في جملها من النص. استنتج معناها هنا — واستمع إليها بالسرعة '
            'العادية أو ببطء.',
      );

  String get tourPlayTitle => _('Start the clip', 'شغّل المقطع');
  String get tourPlayBody => _(
        'Press play when you are ready. Pause and carry on whenever you like.',
        'اضغط تشغيل عندما تكون جاهزًا، وأوقف وتابع متى شئت.',
      );
  String get tourPlayerTitle => _('Where you are', 'أين وصلت');
  String get tourPlayerBody => _(
        'The bar shows how far the clip has played. These buttons jump to the '
            'start or the end.',
        'الشريط يبيّن أين وصل المقطع، وهذان الزران يرجعانك للبداية أو ينقلانك '
            'للنهاية.',
      );
  String get tourDoneListeningBody => _(
        'Listened enough? Press here for the questions. You can play the clip '
            'again during them.',
        'استمعت بما يكفي؟ اضغط هنا للأسئلة. وتستطيع تشغيل المقطع مرة أخرى '
            'أثناءها.',
      );
  String get tourBackToClipTitle =>
      _('Back to the clip, any time', 'ارجع للمقطع متى شئت');
  String get tourBackToClipBody => _(
        'Missed something? This brings the recording back, and returns you to '
            'the same question.',
        'فاتك شيء؟ هذا الزر يعيد لك التسجيل، ثم يرجعك إلى نفس السؤال.',
      );
  String get tourSentenceTitle =>
      _('Listen to the sentence', 'استمع إلى الجملة');
  String get tourSentenceBody => _(
        'The question is about a word in this sentence. It is never written — '
            'this skill is about hearing it.',
        'السؤال عن كلمة في هذه الجملة. لن تُكتب لك — فهذه المهارة عن سماعها.',
      );
  String get tourWordAloneTitle => _('Just the word', 'الكلمة وحدها');
  String get tourWordAloneBody => _(
        'Hear only the word, at normal speed or slowly.',
        'استمع إلى الكلمة وحدها، بالسرعة العادية أو ببطء.',
      );

  String get tourWarmupTitle => _('A quick warm-up', 'إحماء سريع');
  String get tourWarmupBody => _(
        'Before the conversation, recall what each word means. It does not '
            'count — it just makes sure you are ready.',
        'قبل المحادثة، تذكّر معنى كل كلمة. هذا لا يُحتسب — هو فقط ليتأكد أنك '
            'جاهز.',
      );
  String get tourWarmupWordBody => _(
        'Listen to the word, then pick its meaning. A miss comes back at the '
            'end until you get it.',
        'استمع للكلمة ثم اختر معناها. وإن أخطأت تعود إليك في الآخر حتى تعرفها.',
      );
  String get tourSpeakTargetsTitle =>
      _('Words to use', 'الكلمات المطلوبة');
  String get tourSpeakTargetsBody => _(
        'Try to use these words in what you say. At the end of each turn the '
            'tutor tells you which word it wants next.',
        'حاول أن تستخدم هذه الكلمات في كلامك. وفي نهاية كل رد يخبرك المعلم '
            'بالكلمة التي يريدها بعد ذلك.',
      );
  String get tourChatTitle => _('The conversation', 'المحادثة');
  String get tourChatBody => _(
        'The tutor speaks and its words appear here, with yours under them. '
            'It is a real conversation, not a list of questions.',
        'المعلم يتكلم وكلامه يظهر هنا، وكلامك تحته. إنها محادثة حقيقية وليست '
            'قائمة أسئلة.',
      );
  String get tourMicTitle => _('Your turn to speak', 'دورك في الكلام');
  String get tourMicBody => _(
        'Press, speak for as long as you need, then press again when you '
            'finish. You will see what was heard and can fix it before sending.',
        'اضغط وتكلّم كما تحتاج، ثم اضغط مرة أخرى عند الانتهاء. سترى ما سُمع '
            'وتستطيع تصحيحه قبل الإرسال.',
      );
  String get tourTypeInsteadBody => _(
        'Somewhere you cannot talk? Answer by typing instead.',
        'في مكان لا تستطيع التكلم فيه؟ أجب بالكتابة بدلًا من ذلك.',
      );
  String get tourSpeakEndTitle => _('At the end', 'في النهاية');
  String get tourSpeakEndBody => _(
        'You get a short lesson on each word: what you did well, and a '
            'sentence to copy. Pronunciation is never marked.',
        'تحصل على درس قصير لكل كلمة: ما أحسنت فيه، وجملة لتقتدي بها. والنطق لا '
            'يُقيَّم أبدًا.',
      );

  String get tourClueTitle => _('Your clue', 'التلميح');
  String get tourClueBody => _(
        'Work out the word from this — a definition, a synonym or the Arabic '
            'meaning, depending on your level.',
        'استنتج الكلمة من هذا — تعريف أو مرادف أو المعنى بالعربية، بحسب '
            'مستواك.',
      );
  String get tourHintBody => _(
        'Stuck? Each press gives an easier clue, down to the number of letters.',
        'احترت؟ كل ضغطة تعطيك تلميحًا أسهل، حتى عدد الحروف.',
      );
  String get tourTilesTitle => _('Build the word', 'كوّن الكلمة');
  String get tourTilesBody => _(
        'Tap the letters in order. Careful — some of them are extra.',
        'اضغط على الحروف بالترتيب. انتبه — بعضها زائد.',
      );
  String get tourSpellActionsBody => _(
        'Remove the last letter or clear them all, then press Check.',
        'احذف آخر حرف أو امسحها كلها، ثم اضغط «تحقق».',
      );

  String get tourTaskTitle => _('Your task', 'المطلوب منك');
  String get tourTaskBody => _(
        'One sentence with the word. Sometimes plain, sometimes about your own '
            'life.',
        'جملة واحدة بالكلمة. أحيانًا جملة عادية، وأحيانًا عن حياتك أنت.',
      );
  String get tourSentenceFieldTitle =>
      _('Write it here', 'اكتبها هنا');
  String get tourSentenceFieldBody => _(
        'In English. A small grammar slip does not fail a word used rightly.',
        'بالإنجليزية. والخطأ النحوي البسيط لا يُفشل كلمة استخدمتها صحيحًا.',
      );
  String get tourWriteCheckBody => _(
        'Press Check. You will see the tutor’s view, and your sentence the '
            'way a writer at your level would put it.',
        'اضغط «تحقق». سترى رأي المعلم، وجملتك كما يكتبها كاتب في مستواك.',
      );

  String get tourSessionLevelTitle => _('Session level', 'مستوى الجلسة');
  String get tourSessionLevelBody => _(
        'Too hard or too easy? Tap here to change the level — your Settings '
            'change with it.',
        'صعب أو سهل؟ اضغط هنا لتغيير المستوى — ويتغيّر في الإعدادات أيضًا.',
      );
}

/// Selected UI locale.
///
/// Defaults to **Arabic** and persists an explicit choice from Settings. The
/// device locale is deliberately ignored: the current audience is Arabic-
/// speaking, so an English phone must still open the app in Arabic until the
/// learner says otherwise (demo review §2).
class LocaleController extends StateNotifier<Locale> {
  LocaleController(this._prefs) : super(_prefs.locale);

  final AppPreferences _prefs;

  Future<void> setLocale(Locale locale) async {
    if (locale == state) return;
    state = locale;
    await _prefs.setLocale(locale);
  }
}

final localeProvider = StateNotifierProvider<LocaleController, Locale>(
  (ref) => LocaleController(ref.watch(appPreferencesProvider)),
);

final stringsProvider =
    Provider<AppStrings>((ref) => AppStrings(ref.watch(localeProvider)));
