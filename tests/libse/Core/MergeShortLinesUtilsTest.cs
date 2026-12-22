using Nikse.SubtitleEdit.Core.Common;

namespace LibSETests.Core;

public class MergeShortLinesUtilsTest
{
    [Fact]
    public void ThreeShortLines()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("How", 0, 200));
        subtitle.Paragraphs.Add(new Paragraph("are", 200, 400));
        subtitle.Paragraphs.Add(new Paragraph("you?", 400, 600));
        var mergedSubtitle = MergeShortLinesUtils.MergeShortLinesInSubtitle(subtitle, 500, 80, true);

        Assert.Single(mergedSubtitle.Paragraphs);
        Assert.Equal("How are you?", mergedSubtitle.Paragraphs[0].Text);
    }

    [Fact]
    public void ThreeShortLinesNoMergeDueToLength()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("How", 0, 200));
        subtitle.Paragraphs.Add(new Paragraph("are", 200, 400));
        subtitle.Paragraphs.Add(new Paragraph("you?", 400, 600));
        var mergedSubtitle = MergeShortLinesUtils.MergeShortLinesInSubtitle(subtitle, 500, 2, true);

        Assert.Equal(3, mergedSubtitle.Paragraphs.Count);
    }

    [Fact]
    public void ThreeShortLinesNoMergeDueToGap()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("How", 0, 200));
        subtitle.Paragraphs.Add(new Paragraph("are", 2000, 2400));
        subtitle.Paragraphs.Add(new Paragraph("you?", 4400, 4600));
        var mergedSubtitle = MergeShortLinesUtils.MergeShortLinesInSubtitle(subtitle, 500, 80, true);

        Assert.Equal(3, mergedSubtitle.Paragraphs.Count);
    }

    [Theory]
    [InlineData("<font color=red>A</font> B", "<font color=red>C</font> D", "<font color=red>A</font> B <font color=red>C</font> D")]
    [InlineData("<b>A</b> B", "<b>C</b> D", "<b>A</b> B <b>C</b> D")]
    [InlineData("<b>A</b>", "<b>B</b>", "<b>A B</b>")]
    public void MergeSharesOnlyCompleteWrappers(string left, string right, string expected)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(left, 0, 500));
        subtitle.Paragraphs.Add(new Paragraph(right, 500, 1000));
        var merged = MergeShortLinesUtils.MergeShortLinesInSubtitle(subtitle, 500, 100, false);
        Assert.Equal(expected, Assert.Single(merged.Paragraphs).Text);
    }

    [Fact]
    public void MergePreservesDifferentColorsWhenFontTagsAreLong()
    {
        var subtitle = new Subtitle();
        const string first = "<font face=\"Arial\" color=\"red\">Hello</font>";
        const string second = "<font face=\"Arial\" color=\"blue\">there</font>";
        subtitle.Paragraphs.Add(new Paragraph(first, 0, 500));
        subtitle.Paragraphs.Add(new Paragraph(second, 500, 1000));

        var merged = MergeShortLinesUtils.MergeShortLinesInSubtitle(subtitle, 500, 100, false);

        Assert.Equal(first + " " + second, Assert.Single(merged.Paragraphs).Text);
    }

    [Theory]
    [InlineData("Ich weiß")] // not in the configured alphabet
    [InlineData("Das ist groß")]
    [InlineData("Příliš")]
    [InlineData("זה לא")]
    [InlineData("ไม่รู้")]
    [InlineData("Wir treffen uns um 10")]
    [InlineData("See you in room 2B at 3")]
    [InlineData("午後３")] // fullwidth digit
    [InlineData("Where are you,")]
    public void QualifiesForMergeOnlyContinuationLinesAnyLetter(string text)
    {
        var p = new Paragraph(text, 0, 1000);
        var next = new Paragraph("next line.", 1100, 2000);

        Assert.True(Utilities.QualifiesForMerge(p, next, 500, 200, true));
    }

    [Theory]
    [InlineData("Das ist groß.")]
    [InlineData("Wirklich?")]
    [InlineData("Er sagte:")]
    public void QualifiesForMergeOnlyContinuationLinesNotContinuation(string text)
    {
        var p = new Paragraph(text, 0, 1000);
        var next = new Paragraph("next line.", 1100, 2000);

        Assert.False(Utilities.QualifiesForMerge(p, next, 500, 200, true));
    }
}
