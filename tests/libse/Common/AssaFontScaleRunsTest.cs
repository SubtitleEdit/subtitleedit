using Nikse.SubtitleEdit.Core.Common;

namespace Tests.Common;

/// <summary>
/// The "text too wide" check measures ASSA text run by run at the size its \fs / \fscx tags
/// give it, relative to the line's style (#17444).
/// </summary>
public class AssaFontScaleRunsTest
{
    [Theory]
    [InlineData("Hello", false)]
    [InlineData("{\\i1}Hello", false)]
    [InlineData("<font size=\"30\">Hello</font>", false)]
    [InlineData("{\\fs30}Hello", true)]
    [InlineData("{\\fscx80}Hello", true)]
    [InlineData("{\\i1\\r}Hello", true)]
    public void HasSizeTags(string text, bool expected)
    {
        Assert.Equal(expected, AssaFontScaleRuns.HasSizeTags(text));
    }

    [Fact]
    public void Untagged_IsOneRunAtScaleOne()
    {
        var lines = AssaFontScaleRuns.GetLines("Hello there", 60, 100);

        var run = Assert.Single(Assert.Single(lines));
        Assert.Equal("Hello there", run.Text);
        Assert.Equal(1, run.Scale);
    }

    [Fact]
    public void FontSize_IsRelativeToStyle()
    {
        var lines = AssaFontScaleRuns.GetLines("{\\fs30}Hello", 60, 100);

        var run = Assert.Single(Assert.Single(lines));
        Assert.Equal("Hello", run.Text);
        Assert.Equal(0.5, run.Scale, 6);
    }

    [Fact]
    public void FontSizeAndScaleX_Multiply()
    {
        var lines = AssaFontScaleRuns.GetLines("{\\fs30\\fscx50}Hello", 60, 100);

        Assert.Equal(0.25, Assert.Single(Assert.Single(lines)).Scale, 6);
    }

    [Fact]
    public void ScaleX_IsRelativeToStyleScaleX()
    {
        // A style already at 80% that the line sets to 80% again draws as the style does.
        var lines = AssaFontScaleRuns.GetLines("{\\fscx80}Hello", 60, 80);

        Assert.Equal(1, Assert.Single(Assert.Single(lines)).Scale, 6);
    }

    [Fact]
    public void MixedRuns_KeepTheirOwnScale()
    {
        var runs = Assert.Single(AssaFontScaleRuns.GetLines("Big {\\fs30}small{\\fs} big again", 60, 100));

        Assert.Equal(3, runs.Count);
        Assert.Equal(("Big ", 1d), (runs[0].Text, runs[0].Scale));
        Assert.Equal(("small", 0.5), (runs[1].Text, runs[1].Scale));
        Assert.Equal((" big again", 1d), (runs[2].Text, runs[2].Scale));
    }

    [Fact]
    public void Reset_GoesBackToStyle()
    {
        var runs = Assert.Single(AssaFontScaleRuns.GetLines("{\\fs30\\fscx50}a{\\r}b{\\fs120}c{\\rAlt}d", 60, 100));

        Assert.Equal(new[] { 0.25, 1, 2, 1 }, runs.Select(r => r.Scale));
    }

    [Fact]
    public void RelativeFontSize_AddsToCurrent()
    {
        var runs = Assert.Single(AssaFontScaleRuns.GetLines("{\\fs40}a{\\fs+20}b{\\fs-30}c", 80, 100));

        Assert.Equal(new[] { 0.5, 0.75, 0.375 }, runs.Select(r => r.Scale));
    }

    [Theory]
    [InlineData("{\\fscy50}Hello")]
    [InlineData("{\\fsp5}Hello")]
    [InlineData("{\\fsvp10}Hello")]
    [InlineData("{\\t(0,500,\\fs10)}Hello")]
    [InlineData("{\\fs0}Hello")]
    [InlineData("{\\fsabc}Hello")]
    public void TagsThatDoNotChangeTheStartWidth(string text)
    {
        var run = Assert.Single(Assert.Single(AssaFontScaleRuns.GetLines(text, 60, 100)));

        Assert.Equal("Hello", run.Text);
        Assert.Equal(1, run.Scale);
    }

    [Fact]
    public void TagsAfterAnimation_StillApply()
    {
        var run = Assert.Single(Assert.Single(AssaFontScaleRuns.GetLines("{\\t(0,500,\\fs10)\\fs30}Hello", 60, 100)));

        Assert.Equal(0.5, run.Scale, 6);
    }

    [Fact]
    public void LineBreaks_SplitLines_AndKeepTagState()
    {
        var lines = AssaFontScaleRuns.GetLines("{\\fs30}One\\NTwo" + Environment.NewLine + "Three\\nFour", 60, 100);

        Assert.Equal(4, lines.Count);
        Assert.Equal(new[] { "One", "Two", "Three", "Four" }, lines.Select(l => Assert.Single(l).Text));
        Assert.All(lines, l => Assert.Equal(0.5, l[0].Scale, 6));
    }

    [Fact]
    public void HtmlTagsAndNonBreakingSpaces_AreLeftInTheRunText()
    {
        var run = Assert.Single(Assert.Single(AssaFontScaleRuns.GetLines("{\\fs30}<i>Hi\\hthere</i>", 60, 100)));

        Assert.Equal("<i>Hi\\hthere</i>", run.Text);
    }

    [Fact]
    public void UnclosedBrace_IsText()
    {
        var run = Assert.Single(Assert.Single(AssaFontScaleRuns.GetLines("{\\fs30 Hello", 60, 100)));

        Assert.Equal("{\\fs30 Hello", run.Text);
        Assert.Equal(1, run.Scale);
    }
}
