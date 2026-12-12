using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms;

namespace LibSETests.Forms;

/// <summary>
/// Issue #17602: removing "[Emma]" from a dialog whose second line wraps to a third line
/// gave "- - Do you want..." - the 3-to-2 line merge left a leading space before the dash.
/// </summary>
public class RemoveTextForHIIssue17602Test
{
    private static string Run(string text)
    {
        text = text.Replace("\n", Environment.NewLine);
        var s = new Subtitle();
        s.Paragraphs.Add(new Paragraph("Before.", 0, 1000));
        s.Paragraphs.Add(new Paragraph(text, 2000, 3000));
        var settings = new RemoveTextForHISettings(s)
        {
            OnlyIfInSeparateLine = false,
            RemoveTextBetweenSquares = true,
            RemoveTextBetweenBrackets = false,
            RemoveTextBetweenParentheses = false,
            RemoveTextBetweenQuestionMarks = false,
            RemoveInterjections = false,
            RemoveIfAllUppercase = false,
            RemoveTextBeforeColon = true,
            RemoveTextBeforeColonOnlyUppercase = true,
            ColonSeparateLine = false,
        };
        return new RemoveTextForHI(settings).RemoveTextFromHearImpaired(text, s, 1, "en");
    }

    [Theory]
    [InlineData("- Just stop talking.\n- [Emma] Do you want\nto be with me or not?",
                "- Just stop talking.\n- Do you want to be with me or not?")]
    [InlineData("- [Jamal] Get your hands off.\n- [Emma] Do you want to be\nwith me or fuck*ing not?",
                "- Get your hands off.\n- Do you want to be with me or fuck*ing not?")]
    [InlineData("- [Jamal] Calm down, dude.\n- [Emma] Do you want to\nfuck*ing be with me or not?",
                "- Calm down, dude.\n- Do you want to fuck*ing be with me or not?")]
    [InlineData("- Oh my God, Emma.\n- [Emma] No.", "- Oh my God, Emma.\n- No.")]
    public void WrappedDialogLine_NoDoubleDash(string input, string expected)
    {
        Assert.Equal(expected.Replace("\n", Environment.NewLine), Run(input));
    }
}
