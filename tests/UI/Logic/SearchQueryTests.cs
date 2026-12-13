using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

public class SearchQueryTests
{
    [Fact]
    public void MatchesRequiresEveryTokenAndOnlyCorrectsLongTokensWhenEnabled()
    {
        const string text = "Tools Adjust duration";
        Assert.True(SearchQuery.Matches(text, ["DUR", "adjust"]));
        Assert.False(SearchQuery.Matches(text, ["dur", "adjsut"]));
        Assert.True(SearchQuery.Matches(text, ["dur", "adjsut"], allowTypos: true));
        Assert.False(SearchQuery.Matches(text, ["adjust", "tol"], allowTypos: true));
        Assert.False(SearchQuery.Matches(null, []));
        Assert.True(SearchQuery.Matches(text, []));
    }
}
