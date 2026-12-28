using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;
using Nikse.SubtitleEdit.Core.Interfaces;

namespace LibSETests.Forms.FixCommonErrors;

public class KeepMinusSignTest
{
    private static string Fix(IFixCommonError rule, string text)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(text, 0, 2000));
        rule.Fix(subtitle, new EmptyFixCallback());
        return subtitle.Paragraphs[0].Text;
    }

    [Theory]
    [InlineData("-10 degrees outside.")]
    [InlineData("\u221210 degrees outside.")] // the real minus sign
    [InlineData("<i>-10 degrees outside.</i>")]
    [InlineData("{\\an8}-10 degrees outside.")]
    [InlineData("Temperature:\n-10")]
    public void DialogDashRules_KeepMinusSign(string input)
    {
        input = input.Replace("\n", Environment.NewLine);

        Assert.Equal(input, Fix(new FixHyphensRemoveDashSingleLine(), input));
        Assert.Equal(input, Fix(new RemoveDialogFirstLineInNonDialogs(), input));
    }

    [Theory]
    [InlineData("- 10 people came.", "10 people came.")]
    [InlineData("-Ten people came.", "Ten people came.")]
    public void DialogDashRules_StillRemoveDialogDash(string input, string expected)
    {
        Assert.Equal(expected, Fix(new FixHyphensRemoveDashSingleLine(), input));
        Assert.Equal(expected, Fix(new RemoveDialogFirstLineInNonDialogs(), input));
    }
}
