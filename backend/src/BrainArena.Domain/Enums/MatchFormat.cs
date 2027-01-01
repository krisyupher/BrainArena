namespace BrainArena.Domain.Enums;

/// <summary>How a match is won. In every format but FixedQuestions a question is worth one point (see MatchFormats).</summary>
public enum MatchFormat
{
    /// <summary>A set number of questions, then the highest score wins. Tournaments and solo practice always use it.</summary>
    FixedQuestions,
    BestOf5,
    BestOf7,
    BestOf9,
    LeadBy2,
    LeadBy3,
    SuddenDeath
}
