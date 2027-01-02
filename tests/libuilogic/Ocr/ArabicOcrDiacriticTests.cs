using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace LibUiLogicTests.Ocr;

public class ArabicOcrDiacriticTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    private readonly Func<string> _originalFolder = SpellCheckConfig.DictionariesFolder;

    private OcrFixLineResult Fix(string text, bool guess = false)
    {
        File.WriteAllText(Path.Combine(_folder.FullName, "ara_OCRFixReplaceList.xml"), """
            <OCRFixReplaceList>
              <WholeWords>
                <Word from="لم" to="لن" />
                <Word from="ع" to="غ" />
                <Word from="هناا" to="هنا" />
                <Word from="نَعَمْم" to="نَعَم" />
              </WholeWords>
            </OCRFixReplaceList>
            """);
        SpellCheckConfig.DictionariesFolder = () => _folder.FullName;
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(text, 0, 1000));
        IOcrFixEngine engine = new OcrFixEngine(new SpellChecker());
        engine.Initialize(subtitle, "ara", new SpellCheckDictionaryDisplay());
        return engine.FixOcrErrors(0, text, guess);
    }

    [Theory]
    [InlineData("هذا عَلم", "هذا عَلم")]
    [InlineData("هذا عِلْم", "هذا عِلْم")]
    [InlineData("عَلَم، لم", "عَلَم، لن")]
    [InlineData("هنااَك", "هنااَك")]
    [InlineData("هنااَ", "هنااَ")]
    [InlineData("هناا، لم؟", "هنا، لن؟")]
    [InlineData("نَعَمْم؛", "نَعَم؛")]
    [InlineData(@"<i>عَلم</i> {\i1}لم{\i0}", @"<i>عَلم</i> {\i1}لن{\i0}")]
    public void WholeWordCorrections_DoNotRewriteFragments(string input, string expected)
    {
        Assert.Equal(expected, Fix(input).GetText());
        Assert.Equal(expected, Fix(input, guess: true).GetText());
    }

    [Theory]
    [InlineData("مَرْحَبًا")]
    [InlineData("مُدَرِّس")]
    [InlineData("هٰذَا")]
    [InlineData("Cafe\u0301")]
    public void CombiningMarks_StayWithWordAndPreserveOffsets(string word)
    {
        var input = "<i>" + word + "؟</i>";
        var result = Fix(input);
        var token = Assert.Single(result.Words, w => w.LinePartType == OcrFixLinePartType.Word);
        Assert.Equal(word, token.Word);
        Assert.Equal(3, token.WordIndex);
        Assert.Equal(input, result.GetText());
        foreach (var part in result.Words)
        {
            Assert.Equal(part.Word, input.Substring(part.WordIndex, part.Word.Length));
        }
    }

    public void Dispose()
    {
        SpellCheckConfig.DictionariesFolder = _originalFolder;
        _folder.Delete(true);
    }
}
