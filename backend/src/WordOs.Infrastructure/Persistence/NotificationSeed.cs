using WordOs.Domain.Notifications;

namespace WordOs.Infrastructure.Persistence;

/// <summary>
/// The sentences notifications start with (ADR-147). The Owner edits them in
/// the admin site from there.
/// </summary>
/// <remarks>
/// <para>Changing one here writes over the Owner's edit of the same row the
/// next time a migration is made. Add a row instead.</para>
///
/// <para>Written under ADR-090's rules: never a reproach, name the size of the
/// ask and not of the backlog, say one thing, no religious frame (ADR-121).</para>
/// </remarks>
internal static class NotificationSeed
{
    private static readonly DateTimeOffset Since = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);

    public static readonly object[] Campaigns =
    [
        .. Both(1, "skill_ready", NotificationSituation.SkillReady,
            "مهارة {skill} جاهزة!", "لديك {words} بانتظارك. لنتدرّب!",
            "Your {skill} skill is ready!", "You have {words} waiting for you. Let's practise!"),
        .. Both(2, "skill_ready_short", NotificationSituation.SkillReady,
            "حان وقت {skill}", "جاهز للتدريب الآن: {words}. خمس دقائق تكفي.",
            "Time for {skill}", "Ready to practise now: {words}. Five minutes is enough."),
        .. Both(3, "mission_waiting", NotificationSituation.MissionWaiting,
            "مهمتك اليومية بانتظارك!", "أكمل أنشطة اليوم وواصل التقدم نحو المفردات النشطة.",
            "Your Daily Mission is waiting!", "Complete today's learning activities and keep progressing toward Active Vocabulary."),
        .. Both(4, "mission_waiting_short", NotificationSituation.MissionWaiting,
            "دقائق لمهمة اليوم؟", "خمس دقائق اليوم تكفي لتتقدّم كلماتك خطوة.",
            "A few minutes for today's mission?", "Five minutes today is enough to move your words forward."),
        .. Both(5, "mission_unfinished", NotificationSituation.MissionUnfinished,
            "بدأت مهمة اليوم، أكملها", "المتبقي لإكمالها: {activities}.",
            "You've started today's mission", "Left to finish it: {activities}."),
        .. Both(6, "review_challenge", NotificationSituation.ReviewChallenge,
            "هل تتذكر كلماتك؟", "مراجعة مفرداتك جاهزة. اختبر ذاكرتك اليوم!",
            "Can you remember your words?", "Your vocabulary review is ready. Test your memory today!"),
        .. Both(7, "review_difficult", NotificationSituation.ReviewDifficult,
            "هل تتذكر هذه الكلمات؟", "راجعها في دقائق: {word_list}",
            "Can you remember these words?", "Go over them in a few minutes: {word_list}"),
        .. Both(8, "weekly_film", NotificationSituation.WeeklyFilm,
            "قصتك الأسبوعية بانتظارك!", "شاهد كلماتك تنبض بالحياة في قصة صُنعت لك.",
            "Your weekly English story is waiting!", "Watch your vocabulary come to life in a story made for you."),
        .. Both(9, "almost_active", NotificationSituation.AlmostActive,
            "اقتربت من المفردات النشطة!", "على بُعد مهارة واحدة: {words}. أكملها اليوم.",
            "You're getting closer to Active Vocabulary!", "One skill away: {words}. Complete it today."),
        .. Both(10, "first_word", NotificationSituation.FirstWord,
            "ابدأ بكلمة واحدة", "أضف أول كلمة، لن تأخذ منك دقيقة.",
            "Start with one word", "Add your first word. It takes less than a minute."),
    ];

    private static object[] Both(
        int number, string name, NotificationSituation situation,
        string titleAr, string bodyAr, string titleEn, string bodyEn) =>
    [
        Row(number * 2 - 1, name, situation, "ar", titleAr, bodyAr),
        Row(number * 2, name, situation, "en", titleEn, bodyEn),
    ];

    private static object Row(
        int id, string name, NotificationSituation situation, string language, string title, string body) => new
    {
        Id = new Guid($"0c47e700-0000-4000-8000-{id:D12}"),
        CampaignName = name,
        NotificationType = situation.Info().Type,
        Situation = situation,
        Language = language,
        TitleTemplate = title,
        BodyTemplate = body,
        situation.Info().DeepLink,
        IsActive = true,
        CreatedAt = Since,
    };
}
