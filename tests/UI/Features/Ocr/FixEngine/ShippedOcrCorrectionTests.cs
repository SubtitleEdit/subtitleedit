using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace UITests.Features.Ocr.FixEngine;

// Exercise the complete line and word pipeline without a local dictionary or user overrides.
public class ShippedOcrCorrectionTests
{
    [Theory]
    [InlineData("eng", "He has an overactive imagination. We can outthink them.", null)]
    [InlineData("eng", "As is his wont. The public fora are open.", null)]
    [InlineData("eng", "Lt Smith is here. Lt was cold.", "Lt Smith is here. It was cold.")]
    [InlineData("eng", "I wont go. Wont you?", "I won't go. Won't you?")]
    [InlineData("eng", "The ﬂier has a filet and a whodunit.", "The flier has a filet and a whodunit.")]
    [InlineData("eng", "x$ergei $ergeix", null)]
    [InlineData("eng", "Don'l go. Please don’l.", "Don't go. Please don't.")]
    [InlineData("eng", "Hello, $ergei. [$COff$]", "Hello, Sergei. [scoffs]")]
    [InlineData("eng", "The ﬂutist plays.", "The flutist plays.")]
    [InlineData("eng", "Exacﬂy. It's our joumey.", "Exactly. It's our journey.")]
    [InlineData("spa", "El cáncer de mama. El niño mama.", null)]
    [InlineData("swe", "Om tre dar.", null)]
    [InlineData("swe", "sﬁäl", "stjäl")]
    [InlineData("dan", "ﬁeme", "fjerne")]
    [InlineData("dan", "ﬁnderud", "finder ud")]
    [InlineData("deu", "Aﬂes", "Alles")]
    [InlineData("deu", "Pfadﬂndeml", "Pfadfindern!")]
    [InlineData("deu", "auﬂ/viihlt", "aufwühlt")]
    [InlineData("dan", "'ﬁanjins", "Tianjins")]
    [InlineData("dan", "'ﬁlgiv", "Tilgiv")]
    [InlineData("dan", "'ﬁllad", "Tillad")]
    [InlineData("dan", "V\\ﬂlliam", "William")]
    [InlineData("dan", "V\\ﬂlliams", "Williams")]
    [InlineData("dan", "erV\\ﬂlliam", "er William")]
    [InlineData("swe", "V\\ﬁlliams", "Williams")]
    [InlineData("swe", "närV\\ﬁlliam", "när William")]
    [InlineData("swe", "V\\ﬁlliam", "William")]
    [InlineData("swe", "'ﬁdigare", "Tidigare")]
    [InlineData("fin", "poﬂ‹aisi", "potkaisi")]
    [InlineData("hrv", "CIVIL CIVILIZACIJA IVIama", "CIVIL CIVILIZACIJA Mama")]
    [InlineData("hrv", "Mi bi smo došli. Vi bi ste došli.", "Mi bismo došli. Vi biste došli.")]
    [InlineData("hrv", "osjecanja", "osjećanja")]
    [InlineData("mkd", "се се, не не, и и", "сѐ се, не нѐ, и ѝ")]
    public void CorrectsOnceAndPreservesValidText(string language, string input, string? expected)
    {
        var root = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SubtitleEdit.sln")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var original = SpellCheckConfig.DictionariesFolder;
        var folder = Directory.CreateTempSubdirectory();
        IOcrFixEngine engine = new OcrFixEngine(new SpellChecker());
        try
        {
            var file = language + "_OCRFixReplaceList.xml";
            File.Copy(Path.Combine(root.FullName, "Dictionaries", file), Path.Combine(folder.FullName, file));
            SpellCheckConfig.DictionariesFolder = () => folder.FullName;
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph(input, 0, 1000));
            engine.Initialize(subtitle, language, new SpellCheckDictionaryDisplay());

            var actual = engine.FixOcrErrors(0, input, false).GetText();
            Assert.Equal(expected ?? input, actual);
            subtitle.Paragraphs[0].Text = actual;
            Assert.Equal(actual, engine.FixOcrErrors(0, actual, false).GetText());
        }
        finally
        {
            SpellCheckConfig.DictionariesFolder = original;
            engine.Unload();
            folder.Delete(true);
        }
    }
}
