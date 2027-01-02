using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;
using Nikse.SubtitleEdit.Core.Interfaces;

namespace LibSETests.Forms.FixCommonErrors;

public class ArabicDialogueTest
{
    private static string[] Fix(IFixCommonError rule, params string[] texts)
    {
        var subtitle = new Subtitle();
        foreach (var text in texts)
        {
            var start = subtitle.Paragraphs.Count * 2100;
            subtitle.Paragraphs.Add(new Paragraph(text, start, start + 2000));
        }

        subtitle.Renumber();
        rule.Fix(subtitle, new EmptyFixCallback { Language = "ar" });
        return subtitle.Paragraphs.Select(p => p.Text).ToArray();
    }

    [Theory]
    [InlineData("- من أنت؟ - أنا هنا")]
    [InlineData("- من أنت؟ - Hello")]
    [InlineData("- من أنت؟ -أنا هنا")]
    [InlineData("- من أنت؟ - <i>أنا هنا</i>")]
    [InlineData("- من أنت? - أنا هنا")]
    [InlineData("- «من أنت؟» - أنا هنا")]
    [InlineData("- من أنت؟ - «أنا هنا»")]
    [InlineData("- كم العدد؟ - ١٠")]
    public void KeepBothSpeakerDashes(string text)
    {
        Assert.Equal(text, Fix(new RemoveDialogFirstLineInNonDialogs(), text)[0]);
        Assert.Equal(text, Fix(new FixHyphensRemoveDashSingleLine(), text)[0]);
    }

    [Theory]
    [InlineData("- من أنت؟ - أنا هنا")]
    [InlineData("- من أنت؟ -أنا هنا")]
    [InlineData("- من أنت؟ - Hello")]
    [InlineData("من أنت؟ - أنا هنا")]
    public void SplitAtSpeakerChange(string text)
    {
        var lines = Fix(new FixDialogsOnOneLine(), text)[0].SplitToLines();
        Assert.Equal(2, lines.Count);
        Assert.Equal("من أنت؟", lines[0].TrimStart('-', ' '));
        Assert.StartsWith("-", lines[1]);
        Assert.Equal(text.Split('-').Last().Trim(), lines[1].TrimStart('-', ' '));
    }

    [Theory]
    [InlineData("ما الحرارة؟ -10 درجات")]
    [InlineData("ما الحرارة؟ -١٠ درجات")]
    public void PreserveMinusSign(string text)
    {
        Assert.Equal(text, Fix(new FixDialogsOnOneLine(), text)[0]);
    }

    [Fact]
    public void SplitAfterQuotedQuestion()
    {
        Assert.Equal(2, Fix(new FixDialogsOnOneLine(), "- «من أنت؟» - أنا هنا")[0].SplitToLines().Count);
    }

    [Fact]
    public void SingleSpeakerStillLosesDash()
    {
        Assert.Equal("من أنت؟", Fix(new FixHyphensRemoveDashSingleLine(), "- من أنت؟")[0]);
        Assert.Equal("من أنت؟", Fix(new RemoveDialogFirstLineInNonDialogs(), "- من أنت؟")[0]);
    }

    [Theory]
    [InlineData("- \"من أنت؟\n- نعم", "- \"من أنت؟\"\n- نعم")]
    [InlineData("- نعم\n- \"من أنت؟", "- نعم\n- \"من أنت؟\"")]
    [InlineData("قال \"نعم،", "قال \"نعم\"،")]
    public void CloseQuoteOnCorrectLine(string text, string expected)
    {
        Assert.Equal(expected.ReplaceLineEndings(), Fix(new AddMissingQuotes(), text.ReplaceLineEndings())[0]);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void PreserveSpanningQuote(int count)
    {
        var texts = Enumerable.Repeat("أنا", count).ToArray();
        texts[0] = "هل قال \"أنا";
        texts[^1] = "هنا\"؟";
        Assert.Equal(texts, Fix(new AddMissingQuotes(), texts));
    }
}
