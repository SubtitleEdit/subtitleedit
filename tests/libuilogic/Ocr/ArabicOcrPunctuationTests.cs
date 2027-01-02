using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace LibUiLogicTests.Ocr;

public class ArabicOcrPunctuationTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    private readonly Func<string> _originalFolder = SpellCheckConfig.DictionariesFolder;
    private readonly Func<bool> _originalSplit = SpellCheckConfig.UseWordSplitList;

    private string Fix(string text, string? previous = null, bool imageMatcher = false)
    {
        var path = _folder.FullName;
        File.WriteAllText(Path.Combine(path, "ar_SA.aff"), "SET UTF-8\n");
        File.WriteAllText(Path.Combine(path, "ar_SA.dic"), "5\nكيف\nحالك\nHello\nنعم\nهنا\n");
        File.WriteAllText(Path.Combine(path, "ara_WordSplitList.txt"), "كيف\nحالك\n");
        File.WriteAllText(Path.Combine(path, "ara_OCRFixReplaceList.xml"), """
            <OCRFixReplaceList>
              <BeginLines>
                <Beginning from="نعع" to="نعم" />
                <Beginning from="«هناا" to="«هنا" />
              </BeginLines>
              <RegularExpressionsIfSpelledCorrectly>
                <RegEx find="نعم[،؛]" spellCheck="هنا" replaceWith="هنا" />
              </RegularExpressionsIfSpelledCorrectly>
            </OCRFixReplaceList>
            """);
        SpellCheckConfig.DictionariesFolder = () => path;
        SpellCheckConfig.UseWordSplitList = () => true;
        var subtitle = new Subtitle();
        if (previous != null)
        {
            subtitle.Paragraphs.Add(new Paragraph(previous, 0, 1000));
        }

        subtitle.Paragraphs.Add(new Paragraph(text, 1100, 2200));
        IOcrFixEngine engine = new OcrFixEngine(new SpellChecker()) { FixImageMatcherMisreads = imageMatcher };
        engine.Initialize(subtitle, "ara", new SpellCheckDictionaryDisplay { DictionaryFileName = Path.Combine(path, "ar_SA.dic") });
        return engine.FixOcrErrors(subtitle.Paragraphs.Count - 1, text, false).GetText();
    }

    [Theory]
    [InlineData("كيفحالك؟", "كيف حالك؟")]
    [InlineData("كيفحالك،", "كيف حالك،")]
    [InlineData("كيفحالك؛", "كيف حالك؛")]
    [InlineData("«كيفحالك؟»", "«كيف حالك؟»")]
    [InlineData("كيفحالك?", "كيف حالك?")]
    [InlineData("كيفحالك*", "كيفحالك*")]
    [InlineData("قال: ‘نعم’، ثم ذهب", "قال: ‘نعم’، ثم ذهب")]
    [InlineData("‘نعم’ و‘نعم’", "‘نعم’ و‘نعم’")]
    [InlineData("‘نعم’- قال", "‘نعم’- قال")]
    [InlineData("‘نعم’ then goin’", "‘نعم’ then goin'")]
    [InlineData("‘didn’t’", "‘didn't’")]
    [InlineData("نعم،", "نعم،")]
    [InlineData("نعم؛", "نعم؛")]
    [InlineData("it didn’t", "it didn't")]
    [InlineData("من أنت؟ نعع", "من أنت؟ نعم")]
    [InlineData("من أنت? نعع", "من أنت? نعم")]
    [InlineData("هنا؛ نعع", "هنا؛ نعع")]
    [InlineData("«هناا»", "«هنا»")]
    [InlineData("«نعع»", "«نعم»")]
    [InlineData("“نعع”", "“نعم”")]
    [InlineData("نعم، هنا", "نعم، هنا")]
    [InlineData("نعم؛ هنا", "نعم؛ هنا")]
    public void CorrectWordsAtPunctuationBoundaries(string input, string expected)
    {
        Assert.Equal(expected, Fix(input));
    }

    [Theory]
    [InlineData("من أنت؟", "Hello")]
    [InlineData("من أنت؟\u200F", "Hello")]
    [InlineData("من أنت?", "Hello")]
    [InlineData("هنا؛", "hello")]
    [InlineData("هنا،", "hello")]
    public void CapitalizeKnownWordAfterQuestion(string previous, string expected)
    {
        Assert.Equal(expected, Fix("hello", previous));
    }

    [Fact]
    public void ImageMatcher_RemovesSpaceBeforeClosingQuote()
    {
        Assert.Equal("“من أنت؟”", Fix("“من أنت؟ ”", imageMatcher: true));
    }

    public void Dispose()
    {
        SpellCheckConfig.DictionariesFolder = _originalFolder;
        SpellCheckConfig.UseWordSplitList = _originalSplit;
        _folder.Delete(true);
    }
}
