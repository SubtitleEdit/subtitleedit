using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace UITests.Features.Ocr.FixEngine;

// nOCR reads a slanted italic "l" as "/" ("p/ease", "re/igions", "/itt/e"). The line splitter cuts
// words at the slash, so the engine repairs these on the line, gated on the dictionary.
public class OcrFixSlashMisreadAsLTests : IDisposable
{
    private readonly Func<string> _originalSpellCheckDictionariesFolder;
    private readonly string _tempDictionariesFolder;

    public OcrFixSlashMisreadAsLTests()
    {
        _originalSpellCheckDictionariesFolder = SpellCheckConfig.DictionariesFolder;

        _tempDictionariesFolder = Path.Combine(
            Path.GetTempPath(),
            "SeOcrFixSlashMisreadAsLTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDictionariesFolder);
        SpellCheckConfig.DictionariesFolder = () => _tempDictionariesFolder;
        File.WriteAllText(
            Path.Combine(_tempDictionariesFolder, "eng_OCRFixReplaceList.xml"),
            "<ReplaceList></ReplaceList>");
    }

    [Theory]
    [InlineData("<i>One moment, p/ease.</i>", "<i>One moment, please.</i>")]
    [InlineData("by any of the re/igions.", "by any of the religions.")]
    [InlineData("Your /itt/e bird has flown.", "Your little bird has flown.")]
    [InlineData("<i>A private jet wi/I pick you up</i>", "<i>A private jet will pick you up</i>")]
    [InlineData("and was teI/ing her", "and was telling her")]
    [InlineData("keep a/I of your be/ongings", "keep all of your belongings")]
    [InlineData("<i>On/y I can tie others.</i>", "<i>Only I can tie others.</i>")]
    [InlineData("<i>a// of them, we// done</i>", "<i>all of them, well done</i>")]
    [InlineData("stop ki//ing", "stop killing")]
    public void FixOcrErrors_SlashMisreadAsL_IsFixed(string input, string expected)
    {
        var engine = CreateEngine();

        var result = engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false);

        Assert.Equal(expected.Replace("\r\n", "\n"), result.GetText().Replace("\r\n", "\n"));
    }


    // A slanted italic "i" or "I" is a slash too: "w/th", "aff/n/ty", and at the start of a word
    // ("/t's", "/'m", "/n") or on its own ("/ can"). The "l" reading is tried first, so "/itt/e"
    // still becomes "little".
    [Theory]
    [InlineData("<i>/t's according to plan.</i>", "<i>It's according to plan.</i>")]
    [InlineData("<i>/'m doing nothing.</i>", "<i>I'm doing nothing.</i>")]
    [InlineData("<i>/n the morning</i>", "<i>In the morning</i>")]
    [InlineData("<i>/ can see it.</i>", "<i>I can see it.</i>")]
    [InlineData("- /s it?\n- /t is.", "- Is it?\n- It is.")]
    [InlineData("<i>You won /n poker w/th them.</i>", "<i>You won in poker with them.</i>")]
    [InlineData("an aff/n/ty for clubs", "an affinity for clubs")]
    [InlineData("<i>/'m do/ng noth/ng.</i>", "<i>I'm doing nothing.</i>")]
    public void FixOcrErrors_SlashMisreadAsCapitalI_IsFixed(string input, string expected)
    {
        var engine = CreateEngine();

        var result = engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false);

        Assert.Equal(expected.Replace("\r\n", "\n"), result.GetText().Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("[AC/DC's \"Back in Black\" plays]")]
    [InlineData("and/or one of your")]
    [InlineData("see http://example.com/please")]
    [InlineData("8600 A/varado Street")]
    [InlineData("1/2 of it")]
    [InlineData("<i>Heil</i> Hitler.")]
    [InlineData("<i>One moment.</i>")]
    [InlineData("<font color=\"red\">Hello</font>")]
    public void FixOcrErrors_RealSlash_IsLeftAlone(string input)
    {
        var engine = CreateEngine();

        var result = engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false);

        Assert.Equal(input.Replace("\r\n", "\n"), result.GetText().Replace("\r\n", "\n"));
    }

    // A lone slash next to a number or between two all-caps words is a separator (a title card
    // "PILOTEN / OMGEKOMEN" became "PILOTEN I OMGEKOMEN", #16031), not a slanted italic "I".
    [Theory]
    [InlineData("PILOTEN / OMGEKOMEN")]
    [InlineData("<i>PILOTEN / OMGEKOMEN</i>")]
    [InlineData("PILOTEN /\nOMGEKOMEN")]
    [InlineData("AC / DC")]
    [InlineData("1 / 2")]
    [InlineData("Scene 3 / Take 2")]
    public void FixOcrErrors_LoneSeparatorSlash_IsLeftAlone(string input)
    {
        var engine = CreateEngine();

        var result = engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false);

        Assert.Equal(input.Replace("\r\n", "\n"), result.GetText().Replace("\r\n", "\n"));
    }

    // The capital I of the title card is read as "l"; the all-caps rule repairs that afterwards,
    // so the slash guard has to count the "l" as a capital or the slash is gone before it runs.
    [Fact]
    public void FixOcrErrors_LoneSlashBetweenAllCapsWordsWithMisreadBar_KeepsSlash()
    {
        var engine = CreateEngine();

        var result = engine.FixOcrErrors(0, "PlLOTEN / OMGEKOMEN", doTryToGuessUnknownWords: false);

        Assert.Equal("PILOTEN / OMGEKOMEN", result.GetText().Replace("\r\n", "\n"));
    }

    // Only image matchers (nOCR, binary image compare) read a slanted stroke as "/"; text engines
    // (Tesseract, Paddle, llama.cpp) never do, so the rule is off for their output and every
    // slash they produce stays.
    [Theory]
    [InlineData("PILOTEN / OMGEKOMEN")]
    [InlineData("<i>/ can see it.</i>")]
    [InlineData("<i>One moment, p/ease.</i>")]
    [InlineData("<i>/t's according to plan.</i>")]
    [InlineData("teI/ing.okay")]
    [InlineData("We//...done")]
    public void FixOcrErrors_TextEngineOutput_SlashIsLeftAlone(string input)
    {
        var engine = CreateEngine(fixImageMatcherMisreads: false);

        var result = engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false);

        Assert.Equal(input.Replace("\r\n", "\n"), result.GetText().Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("docs/readme.txt")]
    [InlineData(@"src\ui\Program.cs")]
    [InlineData("sub/dir/file.srt")]
    [InlineData("a/bum?q=1.x")]
    [InlineData("he//o.txt")]
    [InlineData("he//o...final.srt")]
    [InlineData("docs/.gitignore")]
    [InlineData("docs/file..txt")]
    [InlineData("docs/file...txt")]
    [InlineData("he//o...txt")]
    [InlineData("he//o...zip")]
    [InlineData("he//o...LOG")]
    [InlineData("he//o...done.Zip")]
    [InlineData("he//o...qzqx")]
    [InlineData("docs/file...done")]
    [InlineData("he//o...done.srt")]
    [InlineData("he//o...done.SRT")]
    [InlineData("he//o.done")]
    [InlineData("teI/ing.log")]
    [InlineData("wi/I.zip")]
    [InlineData("teI/ing.okay.txt")]
    [InlineData("teI/ing.okay.Next")]
    [InlineData("teI/ing.qzqx")]
    [InlineData("teI/ing.it")]
    [InlineData("/teI/ing.okay")]
    [InlineData("/te/Iing.okay")]
    [InlineData("/wi/I.it")]
    [InlineData("https://example.com/teI/ing.okay")]
    [InlineData("../he//o.txt")]
    [InlineData("/usr/local/bin")]
    [InlineData("/file.txt")]
    [InlineData("/a/b")]
    [InlineData("/a/teI/ing.okay")]
    [InlineData("/tmp/We//...done")]
    [InlineData("./teI/ing.okay")]
    [InlineData("~/teI/ing.okay")]
    [InlineData("../teI/ing.okay!")]
    [InlineData("//server/teI/ing.okay")]
    [InlineData("\"/a/My Files/teI/ing.okay\"")]
    [InlineData("/tmp/a...backup")]
    [InlineData(@"C:\subs\Well...done.srt")]
    [InlineData(@"\\server\share\file.srt")]
    [InlineData("http://x.com/a//b.txt")]
    [InlineData("example.org/We//...done")]
    public void FixOcrErrors_Address_IsProtectedAsOnePart(string input)
    {
        var result = CreateEngine().FixOcrErrors(0, input, doTryToGuessUnknownWords: false);

        var part = Assert.Single(result.Words);
        Assert.Equal(OcrFixLinePartType.SpecialCharacters, part.LinePartType);
        Assert.True(part.IsSpellCheckedOk);
        Assert.Equal(input, result.GetText());
    }

    [Theory]
    [InlineData("p/ease...stop", "please...stop")]
    [InlineData("ki//ing...it", "killing...it")]
    [InlineData("wi//...pick", "will...pick")]
    [InlineData("w/th...you", "with...you")]
    [InlineData("/itt/e...bird", "little...bird")]
    [InlineData("We//...done.Okay", "Well...done.Okay")]
    [InlineData("on/y..please", "only..please")]
    [InlineData("teI/ing.okay", "teI/ing.okay")]
    [InlineData("<i>teI/ing.okay</i>", "<i>teI/ing.okay</i>")]
    [InlineData("teI/ing.okay!", "telling.okay!")]
    [InlineData("- wi/I.pick?", "- will.pick?")]
    [InlineData("teI/ing.txt!", "teI/ing.txt!")]
    [InlineData("Open teI/ing.text!", "Open teI/ing.text!")]
    [InlineData("- teI/ing.text", "- teI/ing.text")]
    [InlineData("<i>teI/ing.done</i>", "<i>teI/ing.done</i>")]
    [InlineData("- he//o.okay", "- he//o.okay")]
    [InlineData("teI/ing...you", "telling...you")]
    [InlineData("We//... done!", "Well... done!")]
    [InlineData("We//…done!", "Well…done!")]
    [InlineData("We//...done. Okay", "Well...done. Okay")]
    [InlineData("We//...done! https://x.com/We//...done", "Well...done! https://x.com/We//...done")]
    public void FixOcrErrors_SlashBeforeDots_IsTreatedAsText(string input, string expected)
    {
        var result = CreateEngine().FixOcrErrors(0, input, doTryToGuessUnknownWords: false);

        Assert.Equal(expected, result.GetText());
    }

    [Theory]
    [InlineData("<i>We//... done.</i>", "<i>Well... done.</i>")]
    [InlineData("<i>We//...done!</i>", "<i>Well... done!</i>")]
    [InlineData("A private jet wi/I...pick you up", "A private jet will... pick you up")]
    [InlineData("Well...done!", "Well... done!")]
    [InlineData("Well... done!", "Well... done!")]
    [InlineData("...done!", "...done!")]
    [InlineData("he//o.txt", "he//o.txt")]
    [InlineData("https://example.com/Well...done", "https://example.com/Well...done")]
    [InlineData("teI/ing.okay", "telling. Okay")]
    [InlineData("te/Iing.please", "telling. Please")]
    [InlineData("teI/ing.text", "teI/ing.text")]
    [InlineData("teI/ing.backup", "teI/ing.backup")]
    [InlineData("teI/ing.qzqx", "teI/ing.qzqx")]
    [InlineData("qzI/qx.okay", "qzI/qx.okay")]
    [InlineData("telling.okay", "telling.okay")]
    [InlineData("Open teI/ing.okay", "Open teI/ing.okay")]
    [InlineData("docs/teI/ing.okay", "docs/teI/ing.okay")]
    [InlineData("We//...done! ./teI/ing.okay", "Well... done! ./teI/ing.okay")]
    [InlineData("teI/ing.okay.txt", "teI/ing.okay.txt")]
    [InlineData("teI/ing.okay!", "telling. Okay!")]
    [InlineData("teI/ing.Okay?!", "telling. Okay?!")]
    [InlineData("teI/ing.text?!", "teI/ing.text?!")]
    [InlineData("<i>teI/ing.okay?</i>", "<i>telling. Okay?</i>")]
    [InlineData("wi/I.pick!", "will. Pick!")]
    [InlineData("telling.stop?", "telling. Stop?")]
    [InlineData("stop.please!", "stop. Please!")]
    [InlineData("telling.qzqx!", "telling.qzqx!")]
    [InlineData("qzqx.please!", "qzqx.please!")]
    [InlineData("telling.text!", "telling.text!")]
    [InlineData("example.online!", "example.online!")]
    [InlineData("book.store?", "book.store?")]
    [InlineData("Dr.please!", "Dr.please!")]
    [InlineData("telling.Okay!", "telling. Okay!")]
    [InlineData("telling. Okay!", "telling. Okay!")]
    [InlineData("telling...okay!", "telling... okay!")]
    [InlineData("docs/telling.okay!", "docs/telling.okay!")]
    [InlineData("https://example.com/teI/ing.okay!", "https://example.com/teI/ing.okay!")]
    [InlineData("user@example.okay!", "user@example.okay!")]
    public void FixOcrErrors_EnglishList_SpacesPunctuationBetweenWords(string input, string expected)
    {
        var result = CreateEnglishEngine().FixOcrErrors(0, input, doTryToGuessUnknownWords: false);
        Assert.Equal(expected, result.GetText());
    }

    [Theory]
    [InlineData("teI/ing.okay", "teI/ing")]
    [InlineData("teI/ing.okay", "teI/ing.okay")]
    [InlineData("We//...done!", "We//...done!")]
    public void FixOcrErrors_SkipAllProtectsDottedToken(string input, string skipped)
    {
        var engine = CreateEnglishEngine();
        engine.SkipAll(skipped);
        Assert.Equal(input, engine.FixOcrErrors(0, input, false).GetText());
    }

    private IOcrFixEngine CreateEnglishEngine()
    {
        const string fileName = "eng_OCRFixReplaceList.xml";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Dictionaries", fileName)))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        File.Copy(Path.Combine(dir.FullName, "Dictionaries", fileName),
            Path.Combine(_tempDictionariesFolder, fileName), overwrite: true);

        return CreateEngine();
    }

    private static IOcrFixEngine CreateEngine(bool fixImageMatcherMisreads = true)
    {
        IOcrFixEngine engine = new OcrFixEngine(new FakeSpellChecker()) { FixImageMatcherMisreads = fixImageMatcherMisreads };
        engine.Initialize(new Subtitle(), "eng", new SpellCheckDictionaryDisplay());
        return engine;
    }

    private sealed class FakeSpellChecker : ISpellChecker
    {
        private static readonly HashSet<string> Words = new(StringComparer.Ordinal)
        {
            "I", "one", "moment", "please", "by", "any", "of", "the", "religions", "your", "little",
            "bird", "has", "flown", "a", "private", "jet", "will", "pick", "you", "up", "and", "was",
            "telling", "her", "keep", "all", "belongings", "only", "can", "tie", "others", "or",
            "back", "in", "black", "plays", "see", "street", "it", "AC", "DC",
            // "li" is a dictionary word in Dutch; "</i>" must not become "<li>" because of it.
            "li", "Heil", "Hitler", "hello",
            "it's", "according", "to", "plan", "I'm", "doing", "nothing", "morning", "is", "it", "seeing",
            "won", "poker", "with", "them", "an", "affinity", "for", "clubs", "well", "done", "stop", "killing", "okay", "zip", "log", "text", "example", "online", "book", "store", "backup",
        };

        public bool Initialize(string dictionaryFile, string twoLetterLanguageCode) => true;

        public bool IsWordCorrect(string word)
        {
            if (string.IsNullOrWhiteSpace(word))
            {
                return true;
            }

            return Words.Contains(word) || Words.Contains(word.ToLowerInvariant());
        }

        public List<string> GetSuggestions(string word) => new();
    }

    public void Dispose()
    {
        SpellCheckConfig.DictionariesFolder = _originalSpellCheckDictionariesFolder;
        try
        {
            Directory.Delete(_tempDictionariesFolder, recursive: true);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}
