using SupportAssistant.Search;

namespace SupportAssistant.Tests;

public class RankFusionTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();

    [Fact]
    public void Found_by_both_methods_beats_a_single_first_place()
    {
        var result = RankFusion.Combine([[A, B], [C, B]]).ToList();

        Assert.Equal(B, result[0].Id);
        Assert.Equal(2.0 / 62, result[0].Score, precision: 10);
        Assert.Equal(1.0 / 61, result[1].Score, precision: 10);
    }

    [Fact]
    public void Equal_scores_keep_the_order_of_the_lists()
    {
        Assert.Equal([A, C], RankFusion.Combine([[A], [C]]).Select(r => r.Id));
        Assert.Equal([C, A], RankFusion.Combine([[C], [A]]).Select(r => r.Id));
    }

    [Fact]
    public void One_list_keeps_its_order()
    {
        Assert.Equal([C, A, B], RankFusion.Combine([[C, A, B]]).Select(r => r.Id));
    }
}
