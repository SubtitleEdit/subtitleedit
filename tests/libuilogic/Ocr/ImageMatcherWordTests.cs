using System.Xml.Linq;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace LibUiLogicTests.Ocr;

public class ImageMatcherWordTests : IDisposable
{
    private readonly Func<string> _original = SpellCheckConfig.DictionariesFolder;
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();

    private IOcrFixEngine CreateEngine(string language, bool image = true)
    {
        var root = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (root != null && !File.Exists(Path.Combine(root.FullName, "SubtitleEdit.sln")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var file = language + "_OCRFixReplaceList.xml";
        File.Copy(Path.Combine(root.FullName, "Dictionaries", file), Path.Combine(_folder.FullName, file));
        SpellCheckConfig.DictionariesFolder = () => _folder.FullName;
        IOcrFixEngine engine = new OcrFixEngine(new Checker()) { FixImageMatcherMisreads = image };
        engine.Initialize(new Subtitle(), language, new SpellCheckDictionaryDisplay());
        return engine;
    }

    [Theory]
    [InlineData("dan", 10)]
    [InlineData("deu", 97)]
    [InlineData("eng", 100)]
    [InlineData("fin", 2)]
    [InlineData("fra", 1)]
    [InlineData("swe", 7)]
    public void MarkedWordsReachTheirTargetsBeforeSplitting(string language, int minimum)
    {
        var engine = CreateEngine(language);
        var xml = XDocument.Load(Path.Combine(_folder.FullName, language + "_OCRFixReplaceList.xml"));
        var words = xml.Root!.Elements("WholeWords").Elements()
            .Where(w => (string?)w.Attribute("imageMatcher") == "true").ToList();
        Assert.True(words.Count >= minimum);
        foreach (var word in words)
        {
            var input = (string)word.Attribute("from")!;
            var target = (string)word.Attribute("to")!;
            Assert.Equal($"<i>{target}</i>", engine.FixOcrErrors(0, $"<i>{input}</i>", false).GetText());
        }
    }

    [Theory]
    [InlineData("eng", "https://example.org/foo?a/bum")]
    [InlineData("eng", @"C:\data\a/bum.txt")]
    [InlineData("deu", @"C:\data\e/ne.txt")]
    [InlineData("fra", "https://example.org/foo?a/bum")]
    [InlineData("eng", @"\\host\share\fr/ends.txt")]
    [InlineData("eng", "/tmp/fr/ends")]
    [InlineData("eng", "//example.org/fr/ends")]
    [InlineData("eng", @"""C:\My Files\a/bum.txt""")]
    [InlineData("eng", "../fr/ends.txt")]
    [InlineData("eng", "a/b and/or AC/DC 1/2")]
    [InlineData("eng", "We/came")]
    public void PreservesAddressesAndRealSeparators(string language, string input)
    {
        Assert.Equal(input, CreateEngine(language).FixOcrErrors(0, input, true).GetText());
    }

    [Fact]
    public void PreservesOnlyAddressesOnMixedLines()
    {
        var engine = CreateEngine("eng");
        var result = engine.FixOcrErrors(0, @"fr/ends https://example.org/mi//ion tv\/o C:\a\fr/ends.txt mi//ion", false);
        Assert.Equal(@"friends https://example.org/mi//ion two C:\a\fr/ends.txt million", result.GetText());
        Assert.Equal(8, result.Words.Single(w => w.Word.StartsWith("https://", StringComparison.Ordinal)).WordIndex);
    }

    [Fact]
    public void RespectsSkippedWords()
    {
        var engine = CreateEngine("eng");
        engine.SkipAll("fr/ends");
        Assert.Equal("fr/ends million", engine.FixOcrErrors(0, "fr/ends mi//ion", false).GetText());
    }

    [Fact]
    public void LeavesTextOcrAlone()
    {
        const string input = @"fr/ends tv\/o mi//ion They/re";
        Assert.Equal(input, CreateEngine("eng", false).FixOcrErrors(0, input, false).GetText());
    }

    public void Dispose()
    {
        SpellCheckConfig.DictionariesFolder = _original;
        _folder.Delete(true);
    }

    private sealed class Checker : ISpellChecker
    {
        public bool Initialize(string dictionaryFile, string twoLetterLanguageCode) => true;
        public bool IsWordCorrect(string word) => word is "album" or "alb" or "eine" or "fr" or "ends" or "mi" or "ion";
        public List<string> GetSuggestions(string word) => new();
    }
}
