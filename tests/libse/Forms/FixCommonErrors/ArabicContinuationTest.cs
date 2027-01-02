using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Enums;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;

namespace LibSETests.Forms.FixCommonErrors;

public class ArabicContinuationTest
{
    [Theory]
    [InlineData(@"{\pos(100,200)}أنا هنا", "منذ الصباح.", @"{\pos(100,200)}أنا هنا...", "...منذ الصباح.")]
    [InlineData("أنا هنا", @"{\pos(100,200)}منذ الصباح.", "أنا هنا...", @"{\pos(100,200)}...منذ الصباح.")]
    [InlineData("زر https://example.com/?id=1 الآن", "للتسجيل.", "زر https://example.com/?id=1 الآن...", "...للتسجيل.")]
    [InlineData("اشتريت 1,000", "كتاب.", "اشتريت 1,000...", "...كتاب.")]
    [InlineData("لم أذهب؛", "كنت متعبًا.", "لم أذهب؛", "كنت متعبًا.")]
    [InlineData("هل ذهبت؟", "نعم.", "هل ذهبت؟", "نعم.")]
    [InlineData("أنا هنا،", "لكنني متعب.", "أنا هنا...", "...لكنني متعب.")]
    public void LeadingTrailingDots_EditOnlyTheContinuation(string first, string second, string expectedFirst, string expectedSecond)
    {
        var previous = Configuration.Settings.General.ContinuationStyle;
        try
        {
            Configuration.Settings.General.ContinuationStyle = ContinuationStyle.LeadingTrailingDots;
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph(first, 0, 2000));
            subtitle.Paragraphs.Add(new Paragraph(second, 2040, 4000));
            new FixContinuationStyle { FixAction = "act" }.Fix(subtitle, new EmptyFixCallback { Language = "ar" });
            Assert.Equal(expectedFirst, subtitle.Paragraphs[0].Text);
            Assert.Equal(expectedSecond, subtitle.Paragraphs[1].Text);
        }
        finally
        {
            Configuration.Settings.General.ContinuationStyle = previous;
        }
    }

    [Theory]
    [InlineData("أنا هنا،", "أنا هنا، -")]
    [InlineData("أنا هنا,", "أنا هنا, -")]
    public void KeepCommaStyle_PreservesExistingSeparator(string input, string expected)
    {
        var profile = ContinuationUtilities.GetContinuationProfile(ContinuationStyle.LeadingTrailingDash);
        profile.SuffixReplaceComma = false;
        Assert.Equal(expected, ContinuationUtilities.AddSuffixIfNeeded(input, profile, false));
    }

    [Fact]
    public void Merge_PreservesEmbeddedPunctuationAndInsertsArabicComma()
    {
        var profile = ContinuationUtilities.GetContinuationProfile(ContinuationStyle.LeadingTrailingDots);
        var pair = ContinuationUtilities.MergeHelper(@"{\pos(100,200)}اشتريت 1,000...", "...كتاب.", profile, "ar", true);
        Assert.Equal(@"{\pos(100,200)}اشتريت 1,000،", pair.Item1);
        Assert.Equal("كتاب.", pair.Item2);
    }
}
