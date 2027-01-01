using System.Globalization;
using System.Text.RegularExpressions;

namespace SupportAssistant.Evaluation;

/// <param name="Ranks">For every question the position of the right chunk (1 = first), or null if it was not found.</param>
public record RetrievalMetrics(IReadOnlyList<int?> Ranks)
{
    public int Hits(int count) => Ranks.Count(r => r <= count);

    /// <summary>Mean Reciprocal Rank: 1 for first place, 1/2 for second place, 0 if not found.</summary>
    public double Mrr => Ranks.Average(r => r is null ? 0 : 1.0 / r.Value);
}

public static partial class AnswerCheck
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Ignores case, spacing and the kind of dash, but not different wording.</summary>
    public static bool Contains(string answer, string expected) => Normalize(answer).Contains(Normalize(expected));

    private static string Normalize(string text) =>
        Spaces().Replace(Dashes().Replace(text.ToLower(Turkish), "-"), " ").Trim();

    [GeneratedRegex(@"\s*[-‐‑–—]\s*")]
    private static partial Regex Dashes();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
