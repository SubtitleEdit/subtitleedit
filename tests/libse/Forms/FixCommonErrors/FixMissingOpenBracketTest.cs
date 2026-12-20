using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;

namespace LibSETests.Forms.FixCommonErrors;

public class FixMissingOpenBracketTest
{
    private static string Fix(string text)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(text, 0, 2000));
        new FixMissingOpenBracket().Fix(subtitle, new EmptyFixCallback());
        return subtitle.Paragraphs[0].Text;
    }

    [Fact]
    public void BracketOpenedOnPreviousLine_IsNotReopened()
    {
        var text = "[\"Get Up\" by A.D." + Environment.NewLine + "playing loudly over speakers]";
        Assert.Equal(text, Fix(text));
    }

    [Fact]
    public void MissingOpenOnSecondLine_StillFixed()
    {
        var text = "[Door slams]" + Environment.NewLine + "Wind blowing]";
        Assert.Equal("[Door slams]" + Environment.NewLine + "[Wind blowing]", Fix(text));
    }
}
