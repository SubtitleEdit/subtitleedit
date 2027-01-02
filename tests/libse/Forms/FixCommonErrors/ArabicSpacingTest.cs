using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;
using Nikse.SubtitleEdit.Core.Interfaces;

namespace LibSETests.Forms.FixCommonErrors;

public class ArabicSpacingTest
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
    [InlineData("انتظر ؛ نعم", "انتظر؛ نعم")]
    [InlineData("انتظر ؛نعم", "انتظر؛ نعم")]
    [InlineData("انتظر؛نعم", "انتظر؛ نعم")]
    [InlineData("انتظر؛«نعم»", "انتظر؛ «نعم»")]
    [InlineData("انتظر؛ نعم", "انتظر؛ نعم")]
    public void SemicolonSpacing(string text, string expected)
    {
        var trimmed = Fix(new FixUnneededSpaces(), text)[0];
        Assert.Equal(expected, Fix(new FixMissingSpaces(), trimmed)[0]);
    }

    [Theory]
    [InlineData("من أنت؟…")]
    [InlineData("من أنت؟\\Nأنا هنا")]
    [InlineData("هل تعرفه؟\u200F")]
    [InlineData("هل تعرفه؟\u00A0نعم")]
    [InlineData("«نعم؛»")]
    [InlineData(@"نعم؛{\i0}")]
    [InlineData("انتظر؛\nنعم")]
    [InlineData("زر https://example.dev/a؛b")]
    public void KeepExistingBoundaries(string text)
    {
        Assert.Equal(text, Fix(new FixMissingSpaces(), text)[0]);
    }

    [Theory]
    [InlineData("؟")]
    [InlineData("،")]
    [InlineData("؛")]
    [InlineData("؟»")]
    [InlineData("؟\u200F")]
    [InlineData("؟\u061C")]
    [InlineData("؟\"")]
    [InlineData("?")]
    public void NoExtraPeriodAfterMixedScriptPunctuation(string ending)
    {
        var text = "هل تستخدم Linux" + ending;
        Assert.Equal(text, Fix(new FixMissingPeriodsAtEndOfLine(), text, "Yes.")[0]);
    }

    [Theory]
    [InlineData("من أنت؟.", "من أنت؟")]
    [InlineData("من أنت؟. أنا هنا", "من أنت؟ أنا هنا")]
    [InlineData("من أنت؟...", "من أنت؟")]
    [InlineData("من أنت؟", "من أنت؟")]
    public void RemoveRedundantPeriods(string text, string expected)
    {
        Assert.Equal(expected, Fix(new FixUnneededPeriods(), text)[0]);
    }

    [Theory]
    [InlineData("؟")]
    [InlineData("،")]
    [InlineData("؛")]
    public void NoSpaceAfterConvertedDash(string mark)
    {
        Assert.Equal("من أنت..." + mark, Fix(new FixDoubleDash(), "من أنت--" + mark)[0]);
    }

    [Fact]
    public void EmptyItalicSpeakerMarkerDoesNotThrow()
    {
        var text = "من أنت؟" + Environment.NewLine + "<i>- ";
        Assert.Equal(text, Fix(new FixStartWithUppercaseLetterAfterParagraph(), text)[0]);
    }

    [Theory]
    [InlineData("«من أنت؟»")]
    [InlineData("من أنت؟\u200F")]
    public void CapitalizeAfterWrappedQuestion(string question)
    {
        Assert.Equal("Hello", Fix(new FixStartWithUppercaseLetterAfterParagraph(), question, "hello")[1]);
    }

    [Fact]
    public void CapitalizeAfterArabicQuestion()
    {
        Assert.Equal("من أنت؟ Hello", Fix(new FixStartWithUppercaseLetterAfterPeriodInsideParagraph(), "من أنت؟ hello")[0]);
        Assert.Equal("Hello", Fix(new FixStartWithUppercaseLetterAfterParagraph(), "من أنت؟", "hello")[1]);
        Assert.Equal("hello", Fix(new FixStartWithUppercaseLetterAfterParagraph(), "انتظر؛", "hello")[1]);
    }
}
