using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;
using Nikse.SubtitleEdit.Core.Interfaces;

namespace LibSETests.Forms.FixCommonErrors;

public class KeepMinusSignTest
{
    private static string Fix(IFixCommonError rule, string text, params string[] context)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(text, 0, 2000));
        foreach (var cue in context)
        {
            subtitle.Paragraphs.Add(new Paragraph(cue.Replace("\n", Environment.NewLine), 3000, 4000));
        }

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
    [InlineData("- -10°C.", "-10°C.")]
    [InlineData("- -<i>10°C</i>", "-<i>10°C</i>")]
    [InlineData("-Ten people came.", "Ten people came.")]
    public void DialogDashRules_StillRemoveDialogDash(string input, string expected)
    {
        Assert.Equal(expected, Fix(new FixHyphensRemoveDashSingleLine(), input));
        Assert.Equal(expected, Fix(new RemoveDialogFirstLineInNonDialogs(), input));
    }

    [Theory]
    [InlineData("-10 degrees outside.", "10 degrees outside.")]
    [InlineData("-911, what is your emergency?", "911, what is your emergency?")]
    [InlineData("<i>-12:30 p.m.</i>", "<i>12:30 p.m.</i>")]
    [InlineData("−10°C", "−10°C")]
    public void UsesOriginalUnspacedDialog(string input, string expected)
    {
        string[] context = { "-Hello!\n-Hi!", "{\\an8}<i>-Ça va ?</i>\n-Bien.", "- Yes.\n- No." };
        Assert.Equal(expected, Fix(new FixHyphensRemoveDashSingleLine(), input, context));
        Assert.Equal(expected, Fix(new RemoveDialogFirstLineInNonDialogs(), input, context));
    }

    [Theory]
    [InlineData("- Hello!\n- Hi!", "- Yes.\n- No.")]
    [InlineData("-Hello!\n-Hi!", "- Yes.\n- No.")]
    [InlineData("-Hello!\n-Hi!", "-10\n-20")]
    [InlineData("-Hello!\n-Hi!", "-Yes.\n- No.")]
    public void PreservesAmbiguousSignWithoutClearEvidence(string first, string second)
    {
        const string input = "-10 degrees outside.";
        Assert.Equal(input, Fix(new FixHyphensRemoveDashSingleLine(), input, first, second));
        Assert.Equal(input, Fix(new RemoveDialogFirstLineInNonDialogs(), input, first, second));
    }

    [Fact]
    public void StandaloneHelperPreservesMinusWithoutStyleEvidence()
    {
        const string input = "-10°C";
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(input, 0, 2000));
        Assert.Equal(input, Helper.FixHyphensRemoveForSingleLine(subtitle, input, 0));
    }

    [Fact]
    public void SmallUnspacedMajorityIsInsufficient()
    {
        const string input = "-10°C";
        string[] context = { "-Hello!\n-Hi!", "-Yes.\n-No.", "-Here?\n-There.", "- Hi!\n- Hello!", "- No.\n- Yes." };
        Assert.Equal(input, Fix(new FixHyphensRemoveDashSingleLine(), input, context));
        Assert.Equal(input, Fix(new RemoveDialogFirstLineInNonDialogs(), input, context));
    }
}
