using Nikse.SubtitleEdit.Features.Shared.SourceView;
using System.Text.RegularExpressions;

namespace UITests.Features;

/// <summary>
/// The source view's find bar wrapped whole-word text in \b, which needs a word character on one
/// side - so a whole-word search for a symbol such as "*" or "♪" found nothing at all. It now uses
/// the same rule as the main find/replace (#17499).
/// </summary>
public class SourceViewWholeWordTests
{
    private static int CountMatches(string searchText, string text, bool useRegularExpression = false)
    {
        var pattern = SourceViewViewModel.BuildSearchPattern(searchText, useRegularExpression, wholeWord: true);
        return Regex.Matches(text, pattern).Count;
    }

    [Theory]
    [InlineData("*", "*Mesmo botão*", 2)]
    [InlineData("♪", "♪ La la ♪", 2)]
    [InlineData("...", "Well... ok...", 2)]
    public void SymbolOnlyText_MatchesEverywhere(string searchText, string text, int expected)
    {
        Assert.Equal(expected, CountMatches(searchText, text));
    }

    [Fact]
    public void Word_StillMatchesWholeWordsOnly()
    {
        Assert.Equal(1, CountMatches("joe", "joe met joey"));
    }

    [Fact]
    public void WhiteSpaceAtEdge_NeedsNoBoundary()
    {
        Assert.Equal(1, CountMatches("Zeyn ", "Zeyn is here"));
    }

    [Fact]
    public void RegularExpression_KeepsWordBoundaries()
    {
        Assert.Equal(1, CountMatches("jo.", "joe met joey", useRegularExpression: true));
    }

    [Fact]
    public void WithoutWholeWord_PlainTextIsEscaped()
    {
        var pattern = SourceViewViewModel.BuildSearchPattern("a.b", useRegularExpression: false, wholeWord: false);

        Assert.Single(Regex.Matches("a.b axb", pattern));
    }
}
