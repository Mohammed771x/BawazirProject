using WordOs.Domain.Analytics;

namespace WordOs.Api.Admin;

/// <param name="Source"><c>client</c>, <c>server</c>, or <c>table</c> for a fact a durable table already holds.</param>
public sealed record EventDef(string Name, string Source, string Where, string Meaning);

/// <param name="Status"><c>recorded</c>, <c>derived</c> (computed from other rows), <c>partial</c>, or <c>missing</c>.</param>
public sealed record BriefEvent(string Requested, string Status, string Where, string? Note = null);

/// <summary>
/// The event half of the data dictionary (brief §14–§15, ADR-132).
/// </summary>
/// <remarks>
/// <see cref="BriefCoverage"/> answers, event by event, "does WordOS record
/// what the brief asked for, and where?" — including the ones it does not.
/// A missing event is listed as missing; a figure that depends on it says so
/// on its page instead of drawing a zero.
/// </remarks>
public static class EventDictionary
{
    public static readonly IReadOnlyList<EventDef> Events =
    [
        // ── Durable tables (read in place, never copied — ADR-125 §1) ──
        new("word_events", "table", "word_events.Type", "Added، SkillStarted، SkillPassed، SkillFailed، BecameMature، EnteredActive، ExposureIncremented، Archived، Deleted، MeaningChanged — رحلة كل كلمة."),
        new("skill_sessions", "table", "skill_sessions + session_items", "كل تمرين: المهارة، مستوى المحتوى المستخدم، البداية والنهاية، المحتوى، نسخة الـprompt، ولكل سؤال المحاولات ونتيجة المحاولة الأولى."),
        new("weekly_reviews", "table", "weekly_reviews + weekly_review_items", "المراجعة الأسبوعية: الكلمات، النجاح من أول محاولة، المحاولات."),
        new("daily_missions", "table", "daily_missions + daily_mission_items", "مهمة كل يوم: نوعها، عناصرها، وما اكتمل منها."),
        new("supplemental_reviews", "table", "supplemental_review_sessions + supplemental_review_items", "جولات التدعيم وكل إجابة فيها، منفصلة عن المحاولات الرسمية."),
        new("word_reinforcement_history", "table", "word_reinforcement_history", "كل استخدام لكلمة في التدعيم ومتى يجوز اختيارها من جديد."),
        new("weekly_films", "table", "weekly_films", "فيلم كل أسبوع: كلماته، ما استُخدم منها، ومتى شوهد."),
        new("user_achievements", "table", "user_achievements + reward_steps", "الإنجازات والدروع ومراحل الشخصية التي وصل إليها كل متعلم ومتى."),
        new("xp_transactions", "table", "xp_transactions", "كل منحة نقاط وسببها، مرة واحدة لكل سبب (SourceKey)."),
        new("notification_logs", "table", "notification_logs + notification_events", "كل إشعار بهويته: لمن، نوعه، نصه، المهارة أو المهمة، ومتى جُدول وأُرسل ووصل وفُتح، وما بدأ وما اكتمل بعده."),
        new("user_notification_preferences", "table", "user_notification_preferences", "ما اختاره المتعلم: تشغيل الإشعارات، الوقت المفضل، ساعات الهدوء، والأنواع."),
        new("level_changes", "table", "level_changes", "كل تغيير مستوى لكل مهارة: من، إلى، يدويًا أو من النظام."),
        new("activity_events", "table", "activity_events.Type", "تسجيل الدخول والأنشطة العامة لكل مستخدم."),
        new("feedback_messages", "table", "feedback_messages + admin_notes", "ملاحظات المستخدمين وتصنيفها والملاحظات الإدارية الداخلية."),
        // ── analytics_events ──
        .. AnalyticsEventNames.ClientNames.Order().Select(n => new EventDef(n, "client", "analytics_events", ClientMeaning(n))),
        .. AnalyticsEventNames.ServerNames.Order().Select(n => new EventDef(n, "server", "analytics_events", ServerMeaning(n))),
    ];

    private static string ClientMeaning(string n) => n switch
    {
        AnalyticsEventNames.AppOpen => "التطبيق وصل إلى الواجهة من الخلفية أو من الإغلاق. استعادة التركيز (شريط الإشعارات، نافذة إذن) ليست فتحًا.",
        AnalyticsEventNames.AppBackground => "التطبيق انتقل إلى الخلفية، ومدة بقائه على الشاشة.",
        AnalyticsEventNames.SessionStart => "بداية جلسة تطبيق — مرة واحدة لكل session_id. لا تعني جلسة تعلم.",
        AnalyticsEventNames.SessionEnd => "نهاية جلسة تطبيق بعد مهلة عدم النشاط؛ يُرسل عند بدء الجلسة التالية بوقت آخر نشاط.",
        AnalyticsEventNames.ScreenViewed => "شاشة ظهرت.",
        AnalyticsEventNames.ScreenLeft => "شاشة أُغلقت، مع مدة بقائها — أساس وقت التعلم الفعلي داخل التمرين.",
        AnalyticsEventNames.TranslationOpened => "فتح ترجمة كلمة في النص.",
        AnalyticsEventNames.AudioPlayed => "تشغيل مقطع صوتي.",
        AnalyticsEventNames.AudioReplayed => "إعادة تشغيل مقطع.",
        AnalyticsEventNames.AudioPaused => "إيقاف مؤقت.",
        AnalyticsEventNames.AudioCompleted => "اكتمل الاستماع إلى المقطع.",
        AnalyticsEventNames.HintUsed => "طلب تلميح (Spelling).",
        AnalyticsEventNames.FeedbackViewed => "عرض تقييم الـAI ومدة قراءته.",
        AnalyticsEventNames.ExerciseExited => "الخروج من تمرين قبل نهايته.",
        AnalyticsEventNames.NotificationOpened => "فتح التطبيق من إشعار. الإصدارات من 1.5.0 تذكر أي إشعار (notificationId) ويكتبه الخادم.",
        AnalyticsEventNames.ApiError => "طلب فشل كما رآه التطبيق.",
        AnalyticsEventNames.EmptyStateShown => "شاشة فارغة عُرضت.",
        AnalyticsEventNames.DailyMissionViewed => "شاشة المهمة اليومية فُتحت.",
        _ => n,
    };

    private static string ServerMeaning(string n) => n switch
    {
        AnalyticsEventNames.WordAdded => "كلمة حُفظت — في معاملة الحفظ نفسها.",
        AnalyticsEventNames.PracticeStarted => "تمرين مهارة فُتح وبُني محتواه.",
        AnalyticsEventNames.LearningSessionStarted => "أول إجابة في تمرين أو مراجعة — هنا تبدأ جلسة التعلم، لا عند فتح الشاشة.",
        AnalyticsEventNames.LearningSessionEnded => "جلسة تعلم اكتملت أو انسحب منها المتعلم أو حلّت أخرى محلها (outcome)، والوقت النشط فيها.",
        AnalyticsEventNames.SkillEvaluationFailed => "تعذّر التقييم الآلي للكتابة أو التحدث. يُسجّل العطل منفصلًا عن أخطاء المتعلم.",
        AnalyticsEventNames.SkillAttemptSubmitted => "إجابة سُلّمت للتقييم في أي مهارة: السؤال، رقم المحاولة، النتيجة، وزمن الإجابة من ظهور السؤال.",
        AnalyticsEventNames.SkillPassed => "قرار الخادم: الكلمة اجتازت المهارة.",
        AnalyticsEventNames.SkillFailed => "قرار الخادم: محاولة الكلمة في المهارة لم تنجح، وستعود بعد الفاصل.",
        AnalyticsEventNames.SkillRetryStarted => "بدأ المتعلم محاولة جديدة لكلمة سبق الحكم عليها في المهارة نفسها.",
        AnalyticsEventNames.ReviewCompleted => "مراجعة أسبوعية اكتملت (دون التدريب).",
        AnalyticsEventNames.WordActivated => "الخادم نقل الكلمة إلى Active Vocabulary — مرة واحدة في عمرها.",
        AnalyticsEventNames.WritingEvaluated => "تقييم جملة Writing وأسباب الفشل (استخدام الكلمة، المعنى، الاستعمال).",
        AnalyticsEventNames.SpeakingTurn => "رد المتعلم في المحادثة وزمنه وعدد الكلمات المستهدفة المستخدمة.",
        AnalyticsEventNames.SpeakingWordEvaluated => "الحكم على استخدام كل كلمة في Speaking.",
        AnalyticsEventNames.ReviewAnswered => "إجابة في المراجعة الأسبوعية.",
        AnalyticsEventNames.AiCall => "كل طلب إلى خدمة الـAI: المدة، النتيجة، البديل.",
        AnalyticsEventNames.SessionAbandoned => "تمرين انسحب منه المتعلم — يُكتب قبل حذف التمرين.",
        AnalyticsEventNames.RemindersPlanned => "مواعيد التذكير التي سلّمها الخادم للهاتف ونوع كل منها.",
        AnalyticsEventNames.NotificationsTurnedOff => "المتعلم أوقف الإشعارات من التطبيق أو من إعدادات الهاتف (where)، وآخر إشعار وصله.",
        AnalyticsEventNames.NotificationsTurnedOn => "المتعلم أعاد تشغيل الإشعارات.",
        // ── المهمة اليومية (ADR-145): لا شيء منها اجتياز رسمي لمهارة ──
        AnalyticsEventNames.DailyMissionGenerated => "مهمة يوم أُنشئت لمتعلم — مرة واحدة لكل يوم محلي، مع نوعها.",
        AnalyticsEventNames.DailyMissionStarted => "أول شيء بدأه المتعلم من مهمة يومه.",
        AnalyticsEventNames.DailyMissionItemCompleted => "عنصر من المهمة اكتمل: واجب مهارة حكم عليه المسار الرسمي، أو كلمة تدعيم، أو الفيلم.",
        AnalyticsEventNames.DailyMissionCompleted => "كل عناصر اليوم اكتملت — مرة واحدة في اليوم.",
        AnalyticsEventNames.DailyMissionAbandoned => "بدأها المتعلم وانتهى اليوم قبل أن يكملها. يُكتب عند فتح اليوم التالي.",
        AnalyticsEventNames.SupplementalReviewStarted => "جولة اختيار من متعدد على كلمات التدعيم بدأت (بمحرك المراجعة الأسبوعية).",
        AnalyticsEventNames.SupplementalReviewItemAnswered => "إجابة في جولة تدعيم أو في أسئلة ما بعد الفيلم (source). ليست محاولة رسمية.",
        AnalyticsEventNames.SupplementalReviewCompleted => "جولة التدعيم اكتملت، ودقتها من أول محاولة.",
        AnalyticsEventNames.SupplementalReviewAbandoned => "جولة بدأت وانتهى يومها قبل أن تكتمل.",
        AnalyticsEventNames.ReinforcementWordsSelected => "الكلمات التي اختيرت للتدعيم: عددها، وكم كلمة صعبة استُبعدت لأنها روجعت حديثًا.",
        AnalyticsEventNames.ReinforcementOptionSelected => "الطريقة التي اختارها المتعلم: MULTIPLE_CHOICE أو READING أو LISTENING.",
        AnalyticsEventNames.ReinforcementWordPresented => "كلمة عُرضت فعلًا: سُئل عنها، أو وردت في النص، أو قيلت في الفيلم.",
        AnalyticsEventNames.ReinforcementWordReviewed => "كلمة أُجيب عنها أو أُكمل النص الذي وردت فيه.",
        AnalyticsEventNames.ReinforcementCompleted => "نشاط التدعيم المختار اكتمل.",
        AnalyticsEventNames.WeeklyFilmGenerated => "فيلم الأسبوع كُتب وسُجلت أصواته: الكلمات، المستخدم منها، النموذج، والـtokens.",
        AnalyticsEventNames.WeeklyFilmViewed => "الفيلم فُتح أول مرة.",
        AnalyticsEventNames.WeeklyFilmCompleted => "الفيلم شوهد إلى نهايته.",
        AnalyticsEventNames.WeeklyFilmReviewStarted => "أسئلة ما بعد الفيلم بدأت.",
        AnalyticsEventNames.WeeklyFilmReviewCompleted => "أسئلة ما بعد الفيلم اكتملت.",
        // ── المكافآت (ADR-151): نتيجة للتعلم، وليست تعلمًا ──
        AnalyticsEventNames.AchievementUnlocked => "إنجاز فُتح للمتعلم — مرة واحدة لكل إنجاز (key).",
        AnalyticsEventNames.ShieldUpgraded => "المتعلم وصل إلى درع جديد (key).",
        AnalyticsEventNames.AvatarEvolved => "شخصية المتعلم انتقلت إلى مرحلة جديدة (key).",
        _ => n,
    };

    public static readonly IReadOnlyList<BriefEvent> BriefCoverage =
    [
        new("app_opened", "recorded", "analytics_events: app_open"),
        new("session_started", "recorded", "analytics_events: session_start / learning_session_started", "جلسة التطبيق وجلسة التعلم مفهومان منفصلان."),
        new("session_ended", "recorded", "analytics_events: session_end / learning_session_ended"),
        new("onboarding_started", "derived", "users.CreatedAt"),
        new("onboarding_completed", "derived", "placement_sessions + users", "مرحلة في Activation Funnel."),
        new("word_added", "recorded", "word_events: Added"),
        new("translation_opened", "recorded", "analytics_events"),
        new("audio_played", "recorded", "analytics_events"),
        new("audio_replayed", "recorded", "analytics_events"),
        new("level_changed", "recorded", "level_changes"),
        new("skill_started", "recorded", "word_events: SkillStarted / skill_sessions"),
        new("question_presented", "partial", "session_items + elapsedMs", "لا حدث مستقل لظهور السؤال؛ زمن الإجابة من ظهوره يُرسل مع الإجابة (elapsedMs)."),
        new("question_answered", "recorded", "analytics_events: skill_attempt_submitted"),
        new("answer_submitted", "recorded", "analytics_events: skill_attempt_submitted"),
        new("skill_passed", "recorded", "word_events: SkillPassed"),
        new("skill_failed", "recorded", "word_events: SkillFailed"),
        new("hint_used", "recorded", "analytics_events"),
        new("retry_started", "recorded", "analytics_events: skill_retry_started", "إعادة السؤال داخل التمرين نفسه: skill_attempt_submitted.Attempt > 1."),
        new("feedback_viewed", "recorded", "analytics_events"),
        new("feedback_submitted", "recorded", "feedback_messages"),
        new("word_mastered", "recorded", "word_events: BecameMature"),
        new("word_entered_active", "recorded", "word_events: EnteredActive"),
        new("weekly_review_started", "recorded", "weekly_reviews.StartedAt"),
        new("weekly_review_completed", "recorded", "weekly_reviews.CompletedAt"),
        new("notification_sent", "recorded", "notification_logs.SentAt", "الهاتف يطلق الإشعار بنفسه؛ «أُرسل» تعني أن وقته حلّ وهو على الهاتف. الإصدارات الأقدم من 1.5.0: reminders_planned فقط."),
        new("notification_delivered", "recorded", "notification_logs.DeliveredAt", "كما يؤكده الهاتف عند فتح التطبيق بعده؛ من لم يعد لا يؤكد شيئًا."),
        new("notification_opened", "recorded", "notification_logs.OpenedAt / analytics_events"),
        new("notification_converted", "recorded", "notification_events: PracticeStarted / PracticeCompleted", "تمرين أو مراجعة أو فيلم خلال نافذة الإسناد. الإصدارات الأقدم: مستنتج من الوقت."),
        new("user_feedback_created", "recorded", "feedback_messages"),
        new("content_version", "partial", "skill_sessions.PromptVersion + ContentText", "النص محفوظ مع تمرينه ونسخة الـprompt التي كتبته؛ لا جدول محتوى مستقل لأن كل نص يُولَّد لتمرينه."),
        new("word_used_after_active", "recorded", "word_events: ExposureIncremented"),
    ];
}
