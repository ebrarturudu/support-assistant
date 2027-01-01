namespace SupportAssistant.Search;

/// <summary>
/// Reciprocal Rank Fusion. Vector distances and text ranks have unrelated scales, so only the
/// position in each list counts: every list adds 1 / (K + position) to the score.
/// </summary>
public static class RankFusion
{
    // The usual value. It keeps a single first place from outweighing good places in both lists.
    private const int K = 60;

    public static IEnumerable<(Guid Id, double Score)> Combine(IEnumerable<IReadOnlyList<Guid>> rankings) =>
        rankings
            .SelectMany(ranking => ranking.Select((id, index) => (Id: id, Score: 1.0 / (K + index + 1))))
            .GroupBy(entry => entry.Id)
            .Select(group => (Id: group.Key, Score: group.Sum(entry => entry.Score)))
            // Equal scores keep the order of the lists, because this sort is stable.
            .OrderByDescending(entry => entry.Score);
}
