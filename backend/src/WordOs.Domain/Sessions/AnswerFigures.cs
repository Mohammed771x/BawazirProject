using System.Linq.Expressions;

namespace WordOs.Domain.Sessions;

/// <summary>
/// What a set of answered questions adds up to: the one definition of accuracy
/// and retries, read by the admin area and by the learner's own progress page
/// (ADR-148).
/// </summary>
/// <param name="Questions">Questions answered at least once.</param>
/// <param name="Attempts">Every answer given to them.</param>
/// <param name="FirstKnown">Questions whose first answer is on record.</param>
/// <param name="FirstRight">Of those, right the first time.</param>
/// <param name="Retried">Questions that took more than one answer.</param>
/// <param name="Right">Questions that ended with a right answer.</param>
public readonly record struct AnswerFigures(
    int Questions, int Attempts, int FirstKnown, int FirstRight, int Retried, int Right)
{
    public double? FirstAttemptAccuracy => Of(FirstRight, FirstKnown);

    /// <summary>Right answers over all answers. A question has at most one right answer: its last.</summary>
    public double? OverallAccuracy => Of(Right, Attempts);

    public double? RetryRate => Of(Retried, Questions);

    public static AnswerFigures operator +(AnswerFigures a, AnswerFigures b) => new(
        a.Questions + b.Questions, a.Attempts + b.Attempts, a.FirstKnown + b.FirstKnown,
        a.FirstRight + b.FirstRight, a.Retried + b.Retried, a.Right + b.Right);

    /// <summary>
    /// Whether a question ended with a right answer, as an expression so the
    /// database and the admin area's memory read the same rule.
    /// </summary>
    /// <remarks>
    /// <b>Not</b> <see cref="SessionItem.IsCleared"/>. That says the question
    /// will not be asked again, which is also true of a comprehension question
    /// answered wrong (it is asked once) and of a word missed as many times as
    /// allowed. Counting those as right put Reading's overall accuracy at 87%
    /// on a history where 37% of the answers were right.
    ///
    /// <para>The item keeps its last answer, so where there is one fixed answer
    /// it is compared. A written sentence has none: one that used up its last
    /// try is counted as not right, because nothing on the item says
    /// otherwise.</para>
    /// </remarks>
    public static Expression<Func<SessionItem, bool>> EndedRight(int maxAttempts) => i =>
        i.FirstAttemptCorrect == true
        || (i.IsCleared && i.Attempts > 1 && i.Type != SessionItemType.Comprehension
            && (i.Type == SessionItemType.WritingTask
                ? i.Attempts < maxAttempts
                : i.LastAnswer != null
                  // Spaces and case are not part of a spelling (ADR-042).
                  && i.LastAnswer.Replace(" ", "").ToLower() == i.CorrectAnswer.Replace(" ", "").ToLower()));

    public static AnswerFigures From(IEnumerable<SessionItem> items, int maxAttempts)
    {
        var right = EndedRight(maxAttempts).Compile();
        var answered = items.Where(i => i.Attempts > 0).ToList();
        return new AnswerFigures(
            answered.Count,
            answered.Sum(i => i.Attempts),
            answered.Count(i => i.FirstAttemptCorrect is not null),
            answered.Count(i => i.FirstAttemptCorrect == true),
            answered.Count(i => i.Attempts > 1),
            answered.Count(right));
    }

    private static double? Of(int part, int whole) => whole > 0 ? (double)part / whole : null;
}

/// <summary>What the pipeline decided about words at a skill: passed, or to be tried again.</summary>
public readonly record struct DecisionFigures(int Passed, int Failed)
{
    public int Decided => Passed + Failed;

    public double? PassRate => Decided > 0 ? (double)Passed / Decided : null;
}
