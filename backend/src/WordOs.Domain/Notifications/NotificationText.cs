using System.Text.RegularExpressions;
using WordOs.Domain.Common;

namespace WordOs.Domain.Notifications;

/// <param name="Count">Words, or activities left — whatever the situation counts.</param>
/// <param name="WordList">A few of the words themselves.</param>
public sealed record NotificationValues(int Count = 0, SkillType? Skill = null, IReadOnlyList<string>? WordList = null);

/// <summary>
/// Fills a campaign's template in the learner's language.
/// </summary>
/// <remarks>
/// <para>The reminders before this were keys the app turned into sentences
/// (ADR-035), because the server does not know which language an installation
/// reads. It is now told, with each request, and what was said is stored — so
/// the sentence has to be made here.</para>
///
/// <para>A template says <c>{words}</c> and not <c>{count} words</c>. Arabic
/// has a form for one, for two, for three to ten and for more, and a template
/// that glues a digit to a noun is wrong in three of the four. The phrase is
/// the subject or the object of a nominal sentence in every seeded template;
/// the dual changes its ending after a preposition, which is why none of them
/// puts one before it.</para>
/// </remarks>
public static partial class NotificationText
{
    public const string Count = "count";
    public const string Words = "words";
    public const string Skill = "skill";
    public const string WordList = "word_list";
    public const string Activities = "activities";

    public static readonly IReadOnlyList<string> Languages = ["ar", "en"];

    [GeneratedRegex(@"\{([a-z_]*)\}")]
    private static partial Regex Placeholder();

    public static string Render(string template, string language, NotificationValues facts)
    {
        var arabic = language == "ar";
        return Placeholder().Replace(template, m => m.Groups[1].Value switch
        {
            Count => facts.Count.ToString(),
            Words => arabic
                ? Arabic(facts.Count, "كلمة واحدة", "كلمتان", "كلمات", "كلمة")
                : facts.Count == 1 ? "1 word" : $"{facts.Count} words",
            Activities => arabic
                ? Arabic(facts.Count, "نشاط واحد", "نشاطان", "أنشطة", "نشاطًا")
                : facts.Count == 1 ? "1 activity" : $"{facts.Count} activities",
            Skill => facts.Skill is { } s ? SkillName(s, arabic) : "",
            WordList => string.Join(arabic ? "، " : ", ", facts.WordList ?? []),
            _ => m.Value,
        }).Trim();
    }

    /// <summary>The route a tap opens, with the skill as the app's own path says it.</summary>
    public static string RenderLink(string template, SkillType? skill) =>
        template.Replace("{skill}", skill?.ToWire().ToLowerInvariant() ?? "");

    /// <summary>What is wrong with a template for this situation, or null.</summary>
    public static string? ProblemWith(string? template, NotificationSituation situation, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(template)) return "Write something.";
        if (template.Trim().Length > maxLength) return $"At most {maxLength} characters.";

        var allowed = situation.Info().Variables;
        var unknown = Placeholder().Matches(template).Select(m => m.Groups[1].Value)
            .Where(v => !allowed.Contains(v)).Distinct().ToList();
        if (unknown.Count > 0)
            return $"Not available here: {string.Join(", ", unknown.Select(v => $"{{{v}}}"))}. "
                   + (allowed.Count == 0 ? "This one takes no variables."
                       : $"Use {string.Join(", ", allowed.Select(v => $"{{{v}}}"))}.");

        // A brace left over is a variable somebody mistyped, and it would
        // reach a lock screen exactly as written.
        return Placeholder().Replace(template, "").IndexOfAny(['{', '}']) >= 0 ? "A variable is not closed." : null;
    }

    private static string Arabic(int n, string one, string two, string few, string many) => n switch
    {
        1 => one,
        2 => two,
        _ => $"{n} {(n % 100 is >= 3 and <= 10 ? few : many)}",
    };

    private static string SkillName(SkillType skill, bool arabic) => skill switch
    {
        SkillType.Reading => arabic ? "القراءة" : "Reading",
        SkillType.Listening => arabic ? "الاستماع" : "Listening",
        SkillType.Speaking => arabic ? "التحدث" : "Speaking",
        SkillType.Writing => arabic ? "الكتابة" : "Writing",
        SkillType.Spelling => arabic ? "التهجئة" : "Spelling",
        _ => skill.ToString(),
    };
}
