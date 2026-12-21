using Xunit;

namespace Super.Launcher.Tests;

public class FuzzyMatchTests
{
    [Fact]
    public void An_Empty_Query_Matches_Everything()
    {
        Assert.NotNull(FuzzyMatch.Find("", "dig-fight"));
    }

    [Fact]
    public void Characters_In_Order_Match_And_Report_Their_Positions()
    {
        var result = FuzzyMatch.Find("dgf", "dig-fight");

        Assert.NotNull(result);
        Assert.Equal(3, result!.Positions.Count);
        Assert.True(result.Positions[0] < result.Positions[1] && result.Positions[1] < result.Positions[2]);
    }

    [Fact]
    public void A_Missing_Or_Misordered_Character_Does_Not_Match()
    {
        Assert.Null(FuzzyMatch.Find("xyz", "dig-fight"));
        Assert.Null(FuzzyMatch.Find("fd", "dig-f"));
        Assert.Null(FuzzyMatch.Find("digfightx", "dig-fight"));
    }

    [Fact]
    public void Case_Is_Ignored()
    {
        Assert.NotNull(FuzzyMatch.Find("DIG", "dig-fight"));
    }

    [Fact]
    public void A_Prefix_Scores_Above_A_Scattered_Match()
    {
        var prefix = FuzzyMatch.Find("dig", "dig-fight")!;
        var scattered = FuzzyMatch.Find("dig", "good-ice-gate")!;

        Assert.True(prefix.Score > scattered.Score);
    }

    [Fact]
    public void Starting_Each_Word_Scores_Above_A_Run_Inside_One()
    {
        var words = FuzzyMatch.Find("df", "dig-fight")!;
        var inside = FuzzyMatch.Find("df", "undefined")!;

        Assert.True(words.Score > inside.Score);
    }

    [Fact]
    public void Characters_Next_To_Each_Other_Score_Above_The_Same_Apart()
    {
        var together = FuzzyMatch.Find("fish", "fishing")!;
        var apart = FuzzyMatch.Find("fish", "fxixsxhx")!;

        Assert.True(together.Score > apart.Score);
    }
}
