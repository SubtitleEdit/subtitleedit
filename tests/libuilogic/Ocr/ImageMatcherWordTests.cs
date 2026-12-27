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
    [InlineData("dan", 12)]
    [InlineData("deu", 107)]
    [InlineData("eng", 115)]
    [InlineData("fin", 3)]
    [InlineData("fra", 1)]
    [InlineData("rus", 1)]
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

    [Theory]
    [InlineData("dan", @"{\A}\A ses.", @"{\A}Vi ses.")]
    [InlineData("dan", @"{\Al}<i>\Al du med?</i>", @"{\Al}<i>Vil du med?</i>")]
    [InlineData("dan", @"C:\A\Al.txt", @"C:\A\Al.txt")]
    [InlineData("dan", @"\A.txt", @"\A.txt")]
    [InlineData("eng", "ii/Ir. Jones, li/lr. Smith", "Mr. Jones, Mr. Smith")]
    [InlineData("eng", "li/lr", "li/lr")]
    [InlineData("eng", @"V\/hat? I know V\/hat. <i>V\/hat?</i>", "What? I know what. <i>What?</i>")]
    [InlineData("eng", @"See https://example.com for V\/hat follows.", "See https://example.com for what follows.")]
    [InlineData("eng", @"See https://example.com V\/hat follows.", "See https://example.com what follows.")]
    [InlineData("eng", "You shou/dn go.", "You shouldn't go.")]
    [InlineData("eng", "You shou/dn't go.", "You shouldn't go.")]
    [InlineData("eng", "You shou/dn’t go.", "You shouldn't go.")]
    [InlineData("eng", "You shou/dn '1 go.", "You shouldn't go.")]
    [InlineData("eng", "shou/dn '1", "shouldn't")]
    [InlineData("eng", "You shou/dn ’t go.", "You shouldn't go.")]
    [InlineData("eng", "You shou/dn ‘t go.", "You shouldn't go.")]
    [InlineData("eng", "shou/dn 't", "shouldn't")]
    [InlineData("deu", "wei/3", "weiß")]
    [InlineData("eng", "At Li/0/Academy today.", "At Li/0/Academy today.")]
    [InlineData("eng", "We hired a campen/an.", "We hired a camper van.")]
    public void RepairsOnlyTheIntendedText(string language, string input, string expected)
    {
        Assert.Equal(expected, CreateEngine(language).FixOcrErrors(0, input, true).GetText());
    }

    [Theory]
    [InlineData("deu", @"/sf/0/1n da? Ja, /sf/0/1n hier?", "Ist John da? Ja, ist John hier?")]
    [InlineData("deu", @"Und \/\/i6fUl'1l€fi Sie sich?", "Und wie fühlen Sie sich?")]
    [InlineData("deu", @"Ja! <i>\/\/il'fUl'1I'€l'1</i> Sie.", "Ja! <i>Wir führen</i> Sie.")]
    [InlineData("deu", @"Es ist ein \/GFQHUQGH.", "Es ist ein Vergnügen.")]
    [InlineData("deu", @"Keine \/OFVVUFf€ für 5€.", "Keine Vorwürfe für 5€.")]
    [InlineData("deu", @"€5 / 10€", "€5 / 10€")]
    [InlineData("eng", @"\Ne're ready.", "We're ready.")]
    [InlineData("eng", @"I think \Ne're ready.", "I think we're ready.")]
    public void RespectsSentenceCaseAndCurrency(string language, string input, string expected)
    {
        Assert.Equal(expected, CreateEngine(language).FixOcrErrors(0, input, false).GetText());
    }

    [Theory]
    [InlineData(@"Hello\Ne're ready.")]
    [InlineData(@"Hello!\Ne're ready.")]
    [InlineData(@"{\i1}\Ne're ready.")]
    [InlineData(@"First\Nsecond \Ne're ready.")]
    [InlineData(@"\Ne're here.\NNext line.")]
    [InlineData(@"Dialogue: 0,0:00:00.00,0:00:01.00,Default,,0,0,0,, \Ne're here.")]
    [InlineData(@"Dialogue: 0,0:00:00.00,https://example.com \Ne're ready.")]
    [InlineData(@"Comment: 0,0:00:00.00,Text \Ne're ready.")]
    [InlineData(@"First\Nhttps://example.com \Ne're ready.")]
    [InlineData(@"\Ne're.txt")]
    [InlineData(@"\Nhere's the door.")]
    public void LeavesEscapesAndFilenamesAlone(string input)
    {
        Assert.Equal(input, CreateEngine("eng").FixOcrErrors(0, input, false).GetText());
    }

    [Fact]
    public void SkipAllAlsoCoversDottedTitles()
    {
        var engine = CreateEngine("eng");
        engine.SkipAll("ii/Ir.");
        Assert.Equal("ii/Ir. Smith", engine.FixOcrErrors(0, "ii/Ir. Smith", false).GetText());
    }

    [Theory]
    [InlineData("Don lt stop the dancing ♪", "Don't stop the dancing ♪")]
    [InlineData("I don lt know.", "I don't know.")]
    [InlineData("<i>♪ You can lt touch that♪</i>", "<i>♪ You can't touch that♪</i>")]
    [InlineData("because she can lt imagine", "because she can't imagine")]
    [InlineData("♪ Can lt hear you", "♪ Can't hear you")]
    [InlineData("And can lt nobody hold me", "And can't nobody hold me")]
    [InlineData("A little love wouldn lt kill you", "A little love wouldn't kill you")]
    [InlineData("Like it's what we lve been missing", "Like it's what we've been missing")]
    [InlineData("I can lt. It can lt be.", "I can't. It can't be.")]
    [InlineData("He can lt stay, and he can lt leave.", "He can't stay, and he can't leave.")]
    [InlineData("She can lt see it, but you can lt either.", "She can't see it, but you can't either.")]
    [InlineData("We can lt tell if it can lt move.", "We can't tell if it can't move.")]
    [InlineData("They can lt help us if we can lt find them.", "They can't help us if we can't find them.")]
    [InlineData("We lve heard they can lt come.", "We've heard they can't come.")]
    [InlineData("Wouldn lt you agree?", "Wouldn't you agree?")]
    [InlineData("♪ Can lt be true?", "♪ Can it be true?")]
    [InlineData("Can lt be true?", "Can it be true?")]
    [InlineData("What can lt do?", "What can it do?")]
    [InlineData("Can it be true?", "Can it be true?")]
    [InlineData("Lt Smith", "Lt Smith")]
    [InlineData("Don ltd", "Don ltd")]
    [InlineData("In London lt rains.", "In London it rains.")]
    public void SplitContractionsRunBeforeStandaloneIt(string input, string expected)
    {
        Assert.Equal(expected, CreateEngine("eng").FixOcrErrors(0, input, false).GetText());
    }

    [Theory]
    [InlineData("eng", "lnitiate attack! lgnore it!", "Initiate attack! Ignore it!")]
    [InlineData("eng", "ldentify yourself! ldiots!", "Identify yourself! Idiots!")]
    [InlineData("eng", "<i>You guyS went separate wayS.</i>", "<i>You guys went separate ways.</i>")]
    [InlineData("ita", "lnviate i soccorsi", "Inviate i soccorsi")]
    [InlineData("ita", "lnvece sì! lnoltre, è tardi.", "Invece sì! Inoltre, è tardi.")]
    [InlineData("ita", "lnfatti, è vero.", "Infatti, è vero.")]
    [InlineData("ita", "lmpossibile. ldiota! lncredibile!", "Impossibile. Idiota! Incredibile!")]
    [InlineData("ita", "lnizio del Second lmpact.", "Inizio del Second Impact.")]
    [InlineData("dan", "<i>-lnspektør Todd?</i>", "<i>-Inspektør Todd?</i>")]
    [InlineData("eng", "DrivewayS and highways", "DrivewayS and highways")]
    [InlineData("eng", "lnviate", "lnviate")]
    [InlineData("ita", "Impact, inizio e invece", "Impact, inizio e invece")]
    public void RepairsOnlyWholeWordsInTheSelectedLanguage(string language, string input, string expected)
    {
        Assert.Equal(expected, CreateEngine(language).FixOcrErrors(0, input, false).GetText());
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
        const string input = @"fr/ends tv\/o mi//ion They/re \Ne're";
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
        public bool IsWordCorrect(string word) => word is "album" or "alb" or "eine" or "fr" or "ends" or "mi" or "ion" or "weil" or "Lii" or "shouldn't" or "shouldn’t";
        public List<string> GetSuggestions(string word) => new();
    }
}
