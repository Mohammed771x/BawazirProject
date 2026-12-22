using WordOs.Domain.Rewards;

namespace WordOs.Infrastructure.Persistence;

/// <summary>
/// The achievements WordOS starts with (ADR-151). The Owner edits them in the
/// admin site from there.
/// </summary>
/// <remarks>
/// Changing a row here writes over the Owner's edit of it the next time a
/// migration is made. Add a row instead, or add it in the admin site.
/// </remarks>
internal static class AchievementSeed
{
    private static readonly DateTimeOffset Since = new(2026, 12, 22, 0, 0, 0, TimeSpan.Zero);

    public static readonly object[] Rows =
    [
        // ── Word collection ──
        Words(1, 5, 10, "أول 5 كلمات", "أضف 5 كلمات إلى مفرداتك."),
        Words(2, 10, 15, "10 كلمات", "أضف 10 كلمات إلى مفرداتك."),
        Words(3, 20, 25, "20 كلمة", "أضف 20 كلمة إلى مفرداتك."),
        Words(4, 30, 35, "30 كلمة", "أضف 30 كلمة إلى مفرداتك."),
        Words(5, 50, 60, "50 كلمة", "أضف 50 كلمة إلى مفرداتك."),
        Words(6, 100, 120, "100 كلمة", "أضف 100 كلمة إلى مفرداتك."),

        // ── Active vocabulary ──
        Row("ACTIVE_1", AchievementCategory.ActiveVocabulary, RewardMetric.ActiveWords, 1, 30, 21,
            "أول كلمة نشطة", "أوصل كلمة واحدة إلى المفردات النشطة.",
            "First Active Word", "Take one word all the way to Active Vocabulary."),
        Active(22, 5, 50, "5 كلمات نشطة", "أوصل 5 كلمات إلى المفردات النشطة."),
        Active(23, 10, 80, "10 كلمات نشطة", "أوصل 10 كلمات إلى المفردات النشطة."),
        Active(24, 20, 120, "20 كلمة نشطة", "أوصل 20 كلمة إلى المفردات النشطة."),
        Active(25, 30, 160, "30 كلمة نشطة", "أوصل 30 كلمة إلى المفردات النشطة."),
        Active(26, 50, 250, "50 كلمة نشطة", "أوصل 50 كلمة إلى المفردات النشطة."),
        Active(27, 100, 500, "100 كلمة نشطة", "أوصل 100 كلمة إلى المفردات النشطة."),

        // ── The five skills ──
        Skill(41, "READING", RewardMetric.ReadingPassed, "القراءة", "Reading"),
        Skill(42, "LISTENING", RewardMetric.ListeningPassed, "الاستماع", "Listening"),
        Skill(43, "SPEAKING", RewardMetric.SpeakingPassed, "التحدّث", "Speaking"),
        Skill(44, "SPELLING", RewardMetric.SpellingPassed, "الإملاء", "Spelling"),
        Skill(45, "WRITING", RewardMetric.WritingPassed, "الكتابة", "Writing"),

        // ── Consistency ──
        Days(61, 5, 30, "5 أيام تعلّم", "أكمل نشاطًا تعليميًا في 5 أيام مختلفة."),
        Days(62, 10, 60, "10 أيام تعلّم", "أكمل نشاطًا تعليميًا في 10 أيام مختلفة."),
        Days(63, 30, 200, "30 يوم تعلّم", "أكمل نشاطًا تعليميًا في 30 يومًا مختلفًا."),
        Row("WEEK_CONSISTENT", AchievementCategory.Consistency, RewardMetric.ConsistentWeeks, 1, 50, 64,
            "أسبوع منتظم", "تعلّم في معظم أيام أسبوع واحد.",
            "Consistent Week", "Learn on most days of one week."),

        // ── Special ──
        Row("FIRST_ACTIVE_30_DAYS", AchievementCategory.Special, RewardMetric.FirstActiveWithinDays, 30, 100, 81,
            "انطلاقة سريعة", "أوصل أول كلمة إلى المفردات النشطة خلال 30 يومًا من انضمامك.",
            "Fast Start", "Activate your first word within 30 days of joining."),
        Row("FIRST_FILM", AchievementCategory.Special, RewardMetric.FilmsCompleted, 1, 50, 82,
            "أول فيلم أسبوعي", "شاهد فيلم كلماتك وأجب عن أسئلته.",
            "First Weekly Film", "Watch the film of your words and answer its questions."),
        Row("FIRST_WEEKLY_CYCLE", AchievementCategory.Special, RewardMetric.WeeklyCycles, 1, 60, 83,
            "أول دورة أسبوعية", "أكمل أسبوعًا منتظمًا واختمه بالمراجعة الأسبوعية.",
            "First Weekly Cycle", "Finish a consistent week and close it with the weekly review."),
        Row("ACTIVE_250", AchievementCategory.Special, RewardMetric.ActiveWords, 250, 1000, 84,
            "250 كلمة نشطة", "أوصل 250 كلمة إلى المفردات النشطة.",
            "250 Active Words", "Take 250 words to Active Vocabulary."),
        Row("ACTIVE_500", AchievementCategory.Special, RewardMetric.ActiveWords, 500, 2000, 85,
            "500 كلمة نشطة", "أوصل 500 كلمة إلى المفردات النشطة.",
            "500 Active Words", "Take 500 words to Active Vocabulary."),
    ];

    private static object Words(int order, int count, int xp, string ar, string how) =>
        Row($"WORDS_{count}", AchievementCategory.WordCollection, RewardMetric.WordsAdded, count, xp, order, ar, how,
            count == 5 ? "First 5 Words" : $"{count} Words", $"Add {count} words to your vocabulary.");

    private static object Active(int order, int count, int xp, string ar, string how) =>
        Row($"ACTIVE_{count}", AchievementCategory.ActiveVocabulary, RewardMetric.ActiveWords, count, xp, order, ar, how,
            $"{count} Active Words", $"Take {count} words to Active Vocabulary.");

    private static object Skill(int order, string key, RewardMetric metric, string ar, string en) =>
        Row($"{key}_MASTER", AchievementCategory.SkillMastery, metric, 20, 100, order,
            $"متقن {ar}", $"اجتز مهارة {ar} في 20 كلمة.", $"{en} Master", $"Pass {en} with 20 words.");

    private static object Days(int order, int count, int xp, string ar, string how) =>
        Row($"DAYS_{count}", AchievementCategory.Consistency, RewardMetric.LearningDays, count, xp, order, ar, how,
            $"{count} Learning Days", $"Finish a learning activity on {count} different days.");

    private static object Row(
        string key, AchievementCategory category, RewardMetric metric, int threshold, int xp, int order,
        string titleAr, string descriptionAr, string titleEn, string descriptionEn) => new
    {
        Key = key, Category = category, Metric = metric, Threshold = threshold, Xp = xp, SortOrder = order,
        TitleAr = titleAr, DescriptionAr = descriptionAr, TitleEn = titleEn, DescriptionEn = descriptionEn,
        Active = true, UpdatedAt = Since,
    };
}
