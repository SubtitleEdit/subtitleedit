using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

public class TextQualityCheckerTests
{
    [Theory]
    [InlineData("Are you sure??", 12)]
    [InlineData("No!! Stop.", 2)]
    [InlineData("Wait,, what?", 4)]
    [InlineData("Hmm;; ok", 3)]
    [InlineData("Note:: this", 4)]
    [InlineData("I see.. fine.", 5)]
    [InlineData("Go!!!", 2)]
    public void FindDoublePunctuation_FindsDoubles(string text, int expected)
        => Assert.Equal(expected, TextQualityChecker.FindDoublePunctuation(text));

    [Theory]
    [InlineData("Hello there.")]
    [InlineData("Well...")]
    [InlineData("Well.... maybe")]
    [InlineData("What?!")]
    [InlineData("Really?! No!?")]
    [InlineData("http://example.com")]
    [InlineData("")]
    [InlineData(null)]
    public void FindDoublePunctuation_IgnoresValidText(string? text)
        => Assert.Equal(-1, TextQualityChecker.FindDoublePunctuation(text));

    [Fact]
    public void FindDoublePunctuation_FindsDoubleDotAfterEllipsis()
        => Assert.Equal(9, TextQualityChecker.FindDoublePunctuation("Well... I.. see"));

    [Theory]
    [InlineData("Hello  there", 5)]
    [InlineData("Hello there", -1)]
    [InlineData("One\nTwo", -1)]
    [InlineData("", -1)]
    public void FindDoubleSpace(string text, int expected)
        => Assert.Equal(expected, TextQualityChecker.FindDoubleSpace(text));

    [Theory]
    [InlineData("*", 0)]
    [InlineData("Hello *", 6)]
    [InlineData("Hello", -1)]
    public void FindAsterisk(string text, int expected)
        => Assert.Equal(expected, TextQualityChecker.FindAsterisk(text));

    [Fact]
    public void Excerpt_ShowsContextAroundHit()
    {
        var text = "This is a long line, are you sure?? I am not.";
        var excerpt = TextQualityChecker.Excerpt(text, text.IndexOf("??"), 2);
        Assert.Equal("\"…you sure?? I am no…\"", excerpt);
    }

    [Fact]
    public void Excerpt_ShortTextHasNoEllipsis()
        => Assert.Equal("\"*\"", TextQualityChecker.Excerpt("*", 0, 1));
}
