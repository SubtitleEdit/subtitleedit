using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;

namespace LibSETests.Forms.FixCommonErrors;

public class ArabicPunctuationTest
{
    [Theory]
    [InlineData("كيف حالك؟", "أنا بخير")]
    [InlineData("من أنت؟", "ماذا تريد؟")]
    [InlineData("انتظر؛", "لا تذهب")]
    [InlineData("انتظر!", "لا تذهب")]
    public void ShortLines_PreserveInternalPunctuationBreak(string first, string second)
    {
        var text = first + Environment.NewLine + second;
        Assert.Equal(text, Helper.FixShortLines(text, "ar"));
    }

    [Theory]
    [InlineData("؟")]
    [InlineData("؛")]
    public void ShortLines_IgnoreFinalPunctuation(string punctuation)
    {
        var text = "هل" + Environment.NewLine + "تسمعني" + punctuation;
        Assert.Equal("هل تسمعني" + punctuation, Helper.FixShortLines(text, "ar"));
    }

    [Theory]
    [InlineData("قال لي: «لا تتأخر.»")]
    [InlineData("سألني: «هل تسمعني؟»")]
    [InlineData("قال لي: “لا تتأخر!”")]
    [InlineData("قال لي: „لا تتأخر!“")]
    [InlineData("قال لي: ‘لا تتأخر!’")]
    [InlineData("قال لي: \"لا تتأخر.\"")]
    [InlineData(@"{\i1}من أنت؟{\i0}")]
    [InlineData(@"{\i1}من أنت؟{\i0}{\b0}»")]
    [InlineData(@"{\i1}من أنت؟{\i0} أنا هنا")]
    [InlineData("<i>من أنت؟</i>")]
    public void MissingSpaces_PreserveClosingQuotesAndTags(string text)
    {
        Assert.Equal(text, FixSpaces(text));
    }

    [Theory]
    [InlineData("من أنت؟أنا هنا", "من أنت؟ أنا هنا")]
    [InlineData("قال،“نعم”", "قال، “نعم”")]
    [InlineData("قال،“…نعم”", "قال، “…نعم”")]
    [InlineData("قال،«نعم»", "قال، «نعم»")]
    [InlineData(@"من أنت؟{\i1}أنا هنا", @"من أنت؟ {\i1}أنا هنا")]
    public void MissingSpaces_SeparateFollowingText(string text, string expected)
    {
        Assert.Equal(expected, FixSpaces(text));
    }

    private static string FixSpaces(string text)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(text, 0, 2000));
        new FixMissingSpaces().Fix(subtitle, new EmptyFixCallback { Language = "ar" });
        return subtitle.Paragraphs[0].Text;
    }
}
