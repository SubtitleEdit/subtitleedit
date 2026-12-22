using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;
using Nikse.SubtitleEdit.Core.Interfaces;

namespace LibSETests.Forms.FixCommonErrors;

public class FixMarkupTest
{
    private sealed class SkipParagraph(int number) : EmptyFixCallback, IFixCallbacks
    {
        bool IFixCallbacks.AllowFix(Paragraph p, string action) => p.Number != number;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void RejectingEitherSideKeepsThePairButAllowsIndependentFixes(int rejected)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("<font color=red>Hello", 0, 1000));
        subtitle.Paragraphs.Add(new Paragraph("world</font>", 1000, 2000));
        subtitle.Paragraphs.Add(new Paragraph("<i>Good", 2000, 3000));
        subtitle.Paragraphs.Add(new Paragraph("morning</i>", 3000, 4000));
        subtitle.Renumber();

        new FixMarkup().Fix(subtitle, new SkipParagraph(rejected));

        Assert.Equal("<font color=red>Hello", subtitle.Paragraphs[0].Text);
        Assert.Equal("world</font>", subtitle.Paragraphs[1].Text);
        Assert.Equal("<i>Good</i>", subtitle.Paragraphs[2].Text);
        Assert.Equal("<i>morning</i>", subtitle.Paragraphs[3].Text);
    }
}
