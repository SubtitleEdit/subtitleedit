using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace UITests.Features.Ocr.FixEngine;

// nOCR reads a plain letter as an accented lookalike when the accent sits where the letter's dot
// is ("ìs", "rîght") and mixes up accents ("Màske" for "Måske"). Measured on real subtitles these
// were the most common errors left after matching; the dictionary decides between the lookalikes.
public class OcrFixAccentMisreadTests : IDisposable
{
    private readonly Func<string> _originalSpellCheckDictionariesFolder;
    private readonly string _tempDictionariesFolder;

    public OcrFixAccentMisreadTests()
    {
        _originalSpellCheckDictionariesFolder = SpellCheckConfig.DictionariesFolder;
        _tempDictionariesFolder = Path.Combine(Path.GetTempPath(), "SeOcrFixAccentMisreadTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDictionariesFolder);
        SpellCheckConfig.DictionariesFolder = () => _tempDictionariesFolder;
    }

    [Theory]
    [InlineData("This ìs it.", "This is it.")]
    [InlineData("All rîght, bîg guy.", "All right, big guy.")]
    [InlineData("Wìth a bunch of movíes.", "With a bunch of movies.")]
    public void FixOcrErrors_PlainLetterReadAsAccented_IsFixed(string input, string expected)
    {
        var engine = CreateEngine("eng", "this", "is", "it", "all", "right", "big", "guy", "with", "a", "bunch", "of", "movies");

        Assert.Equal(expected, engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false).GetText());
    }

    [Fact]
    public void FixOcrErrors_WrongAccent_PrefersAnotherAccentOverThePlainLetter()
    {
        // Both "maske" (mask) and "måske" (maybe) are Danish words; the OCR saw a mark, so the
        // accented reading wins.
        var engine = CreateEngine("dan", "maske", "måske", "får", "far", "du", "det");

        Assert.Equal("Måske får du det.", engine.FixOcrErrors(0, "Màske fàr du det.", doTryToGuessUnknownWords: false).GetText());
    }

    [Fact]
    public void FixOcrErrors_CorrectAccentedWord_IsLeftAlone()
    {
        var engine = CreateEngine("fra", "café", "cafe", "un");

        Assert.Equal("Un café.", engine.FixOcrErrors(0, "Un café.", doTryToGuessUnknownWords: false).GetText());
    }

    [Theory]
    [InlineData("A café.")]
    [InlineData("René is here.")]
    [InlineData("A résumé.")]
    [InlineData("So naïve.")]
    public void FixOcrErrors_English_AccentedLoanwordOrName_IsNotStripped(string input)
    {
        // English dictionaries are plain ASCII, so "cafe"/"Rene"/"resume" would always be "confirmed".
        var engine = CreateEngine("eng", "a", "cafe", "rene", "is", "here", "resume", "so", "naive");

        Assert.Equal(input, engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false).GetText());
    }

    [Fact]
    public void FixOcrErrors_French_AccentedToPlain_StillFixed()
    {
        var engine = CreateEngine("fra", "il", "est", "là");

        Assert.Equal("Il est là.", engine.FixOcrErrors(0, "Il ést là.", doTryToGuessUnknownWords: false).GetText());
    }

    [Theory]
    [InlineData("Eén voor de sergeant.")]
    [InlineData("Vijf zijn schroot. Eén mist z'n")]
    [InlineData("Eénmaal is genoeg.")]
    public void FixOcrErrors_Dutch_CapitalizedEen_IsNotStripped(string input)
    {
        // Dutch capitalizes "één" as "Eén"; the spell checker lowercases that to "eén", which is no
        // word, and "Een" is - so the accent fix used to strip it (#16031).
        var engine = CreateEngine("nld", "een", "één", "éénmaal", "voor", "de", "sergeant", "vijf", "zijn", "schroot", "mist", "z'n", "is", "genoeg");

        Assert.Equal(input, engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false).GetText());
    }

    [Fact]
    public void FixOcrErrors_Dutch_MisreadAccentWithoutAccentedWord_StillFixed()
    {
        var engine = CreateEngine("nld", "een", "voor", "de", "sergeant");

        Assert.Equal("Een voor de sergeant.", engine.FixOcrErrors(0, "Eèn voor de sergeant.", doTryToGuessUnknownWords: false).GetText());
    }

    [Theory]
    [InlineData("Říkám kuš!")]
    [InlineData("To je Hád.")]
    [InlineData("Hélios a Seléné.")]
    [InlineData("Bůh Hádés.")]
    [InlineData("Přišla Afrodíté.")]
    public void FixOcrErrors_Czech_NativeAccentedLetters_AreNotChanged(string input)
    {
        // Unknown Czech words (mostly names) must not become the dictionary word their plain or
        // other-accent variant spells: "kuš" -> "kus", "Hád" -> "Had", "Seléné" -> "Selene" (#16982).
        var engine = CreateEngine("ces", "říkám", "kus", "to", "je", "had", "a", "selene", "bůh", "hádes", "přišla", "afroditě");

        Assert.Equal(input, engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false).GetText());
    }

    [Theory]
    [InlineData("slk", "To je Hád.", new[] { "to", "je", "had" })]
    [InlineData("pol", "To jest Łoś.", new[] { "to", "jest", "los" })]
    [InlineData("hun", "Ez a Kürt.", new[] { "ez", "a", "kurt" })]
    [InlineData("ron", "Este Câine.", new[] { "este", "caine" })]
    [InlineData("hrv", "To je Đurić.", new[] { "to", "je", "duric", "đuric" })]
    [InlineData("tur", "Bu Şeker.", new[] { "bu", "seker" })]
    public void FixOcrErrors_NativeAccentedLetter_IsNotChanged(string language, string input, string[] words)
    {
        var engine = CreateEngine(language, words);

        Assert.Equal(input, engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false).GetText());
    }

    [Fact]
    public void FixOcrErrors_Polish_ForeignAccentedLetter_StillFixed()
    {
        // "à" is not a Polish letter.
        var engine = CreateEngine("pol", "tak", "jest");

        Assert.Equal("Tak jest.", engine.FixOcrErrors(0, "Tàk jest.", doTryToGuessUnknownWords: false).GetText());
    }

    [Fact]
    public void FixOcrErrors_Czech_ForeignAccentedLetter_StillFixed()
    {
        // "ë" is not a Czech letter: it is nOCR's misread of "č".
        var engine = CreateEngine("ces", "počkej", "tady");

        Assert.Equal("Počkej tady.", engine.FixOcrErrors(0, "Poëkej tady.", doTryToGuessUnknownWords: false).GetText());
    }

    [Theory]
    [InlineData("fra", "C'est une piña colada.")]
    [InlineData("fra", "PIÑA COLADA.")]
    [InlineData("eng", "A piña colada.")]
    public void FixOcrErrors_Tilde_IsNotStripped(string language, string input)
    {
        // French Hunspell accepts "pina" (from "piner"), which turned a correct "piña" into it (#17311).
        var engine = CreateEngine(language, "c'est", "une", "pina", "colada", "a");

        Assert.Equal(input, engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false).GetText());
    }

    [Theory]
    [InlineData("RÍO CURUÇÁ, AMAZONAS")]
    [InlineData("AFFLUENT DU RÍO CURUÇÁ")]
    [InlineData("C'EST MÌO.")]
    public void FixOcrErrors_CapitalIWithAccent_IsNotStripped(string input)
    {
        // A capital "I" has no dot to misread as an accent; French Hunspell knows "Rio" (#17408).
        var engine = CreateEngine("fra", "rio", "curuçá", "amazonas", "affluent", "du", "c'est", "mio");

        Assert.Equal(input, engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false).GetText());
    }

    [Theory]
    [InlineData("On coupera le gâteau après le dîner.")]
    [InlineData("Qui a fait croître l'entreprise.")]
    [InlineData("Un enchaînement.")]
    [InlineData("Une flûte.")]
    [InlineData("LE DÎNER.")]
    public void FixOcrErrors_French_CircumflexOnIOrU_IsNotStripped(string input)
    {
        // fr-reforme1990 spells these without the circumflex and lacks the traditional forms.
        var engine = CreateEngine("fra", "on", "coupera", "le", "gâteau", "après", "diner", "qui", "a", "fait",
            "croitre", "l'entreprise", "un", "enchainement", "une", "flute");

        Assert.Equal(input, engine.FixOcrErrors(0, input, doTryToGuessUnknownWords: false).GetText());
    }

    [Fact]
    public void FixOcrErrors_French_CircumflexReadForGrave_StillFixed()
    {
        // nOCR reads the grave of "où" as a circumflex.
        var engine = CreateEngine("fra", "où", "ou", "es-tu", "cole");

        Assert.Equal("Cole, où es-tu ?", engine.FixOcrErrors(0, "Cole, oû es-tu ?", doTryToGuessUnknownWords: false).GetText());
    }

    [Fact]
    public void FixOcrErrors_French_OtherAccentOnIStillFixed()
    {
        var engine = CreateEngine("fra", "il", "est", "ici");

        Assert.Equal("Il est ici.", engine.FixOcrErrors(0, "Il est ìcí.", doTryToGuessUnknownWords: false).GetText());
    }

    [Fact]
    public void FixOcrErrors_CapitalIWithWrongAccent_OtherAccentStillFixed()
    {
        var engine = CreateEngine("fra", "maître", "le");

        Assert.Equal("LE MAÎTRE", engine.FixOcrErrors(0, "LE MAÏTRE", doTryToGuessUnknownWords: false).GetText());
    }

    [Fact]
    public void FixOcrErrors_Tilde_OtherAccentedLookalikeStillFixed()
    {
        var engine = CreateEngine("pol", "koń", "jest");

        Assert.Equal("Koń jest.", engine.FixOcrErrors(0, "Koñ jest.", doTryToGuessUnknownWords: false).GetText());
    }

    [Fact]
    public void FixOcrErrors_NoLookalikeInDictionary_IsLeftAlone()
    {
        var engine = CreateEngine("eng", "is");

        Assert.Equal("Zoë is", engine.FixOcrErrors(0, "Zoë is", doTryToGuessUnknownWords: false).GetText());
    }

    [Theory]
    [InlineData("dan", "Abn", "Åbn")]
    [InlineData("dan", "Aeblet", "Æblet")]
    [InlineData("nor", "skjonner", "skjønner")]
    [InlineData("swe", "oppna", "öppna")]
    [InlineData("deu", "strasse", "straße")]
    [InlineData("fra", "diner", "dîner")]
    [InlineData("spa", "manana", "mañana")]
    [InlineData("pol", "Lódź", "Łódź")]
    [InlineData("ces", "prosim", "prosím")]
    [InlineData("slk", "dakujem", "ďakujem")]
    [InlineData("ron", "multumesc", "mulțumesc")]
    [InlineData("tur", "teşekkur", "teşekkür")]
    public void MissingMark_OneDictionaryReading_PreservesFormatting(string language, string input, string expected)
    {
        var engine = CreateEngine(language, expected);
        var line = engine.FixOcrErrors(0, $"<i>{input}.</i>", false);

        Assert.Equal($"<i>{expected}.</i>", line.GetText());
        Assert.Contains(line.Words, w => w.GuessUsed && w.IsSpellCheckedOk == true);
    }

    [Fact]
    public void MissingMark_DanishInternalO_NeedsCorroborationForCompounds()
    {
        File.WriteAllText(Path.Combine(_tempDictionariesFolder, "dan_WordSplitList.txt"), "hører");
        var engine = CreateEngine("dan", "hører", "løgfiler");

        Assert.Equal("hører logfiler", engine.FixOcrErrors(0, "horer logfiler", false).GetText());
    }

    [Theory]
    [InlineData("dan", "modes", new[] { "modes", "mødes" })]
    [InlineData("nor", "modes", new[] { "modes", "mødes" })]
    [InlineData("spa", "manana.es", new[] { "mañana", "es" })]
    [InlineData("spa", "video.manana", new[] { "video", "mañana" })]
    [InlineData("spa", "manana", new[] { "mañana", "mananá" })]
    [InlineData("fra", "beta", new[] { "bêta" })]
    [InlineData("swe", "saker", new[] { "säker", "såker" })]
    [InlineData("fra", "eleve", new[] { "élève" })]
    [InlineData("fra", "Subtitle Edit", new[] { "subtitle", "édit" })]
    [InlineData("ces", "Vulkan", new[] { "vulkán" })]
    [InlineData("swe", "ASSA", new[] { "asså" })]
    [InlineData("eng", "manana", new[] { "mañana" })]
    [InlineData("por", "bilingue", new[] { "bilíngue" })]
    [InlineData("nor", "skjonner*", new[] { "skjønner" })]
    public void MissingMark_UnsafeOrUnsupportedReading_IsUnchanged(string language, string input, string[] words)
    {
        var engine = CreateEngine(language, words);
        Assert.Equal(input, engine.FixOcrErrors(0, input, false).GetText());
    }

    [Theory]
    [InlineData("dan", "Vi modes ved søen.", "Vi mødes ved søen.")]
    [InlineData("dan", "Hvis vi modes igen.", "Hvis vi mødes igen.")]
    [InlineData("dan", "Det gor jeg.", "Det gør jeg.")]
    [InlineData("swe", "År du redo?", "Är du redo?")]
    [InlineData("swe", "Vilket år du föddes?", "Vilket år du föddes?")]
    [InlineData("swe", "År du minns", "År du minns")]
    [InlineData("swe", "År du minns. Vilka då?", "År du minns. Vilka då?")]
    [InlineData("swe", "År du minns!\nVilka då?", "År du minns!\nVilka då?")]
    [InlineData("dan", "Vi modes.dk", "Vi modes.dk")]
    [InlineData("dan", "Alle modes er aktive.", "Alle modes er aktive.")]
    [InlineData("nor", "Vi modes ved søen.", "Vi modes ved søen.")]
    public void NordicPhrase_RequiresMatchingContext(string language, string input, string expected)
    {
        var engine = CreateEngine(language, "vi", "modes", "mødes", "år", "är", "du", "gor", "gør");
        Assert.Equal(expected.ReplaceLineEndings(), engine.FixOcrErrors(0, input, false).GetText().ReplaceLineEndings());
    }

    [Theory]
    [InlineData("År du 18–25 år?", "Är du 18–25 år?")]
    [InlineData("År du ”redo”?", "Är du ”redo”?")]
    [InlineData("- År du redo?", "- Är du redo?")]
    [InlineData("<i>År du redo?</i>", "<i>Är du redo?</i>")]
    [InlineData("År du redo?!", "Är du redo?!")]
    [InlineData("– <i>År du redo?!</i>", "– <i>Är du redo?!</i>")]
    [InlineData("- Hej.\r\n—År du redo?", "- Hej.\r\n—Är du redo?")]
    [InlineData("År du minns\n- Vilka då?", "År du minns\n- Vilka då?")]
    [InlineData("År du minns\r\n<i>– Vilka då?</i>", "År du minns\r\n<i>– Vilka då?</i>")]
    [InlineData("År du minns\n–“Vilka då?”", "År du minns\n–“Vilka då?”")]
    [InlineData("År du verkligen\nredo?", "Är du verkligen\nredo?")]
    [InlineData("Vilket <i>År du minns?</i>", "Vilket <i>År du minns?</i>")]
    public void SwedishQuestion_UsesOnlyTheCurrentDialogue(string input, string expected)
    {
        var engine = CreateEngine("swe", "år", "är", "du", "redo", "verkligen", "hej", "vilket", "minns", "vilka", "då");
        Assert.Equal(expected.ReplaceLineEndings(), engine.FixOcrErrors(0, input, false).GetText().ReplaceLineEndings());
    }

    [Theory]
    [InlineData("Han kommér hjem.", "Han kommer hjem.")]
    [InlineData("De har to bilér.", "De har to biler.")]
    [InlineData("Han dansér.", "Han danser.")]
    [InlineData("Acceptér det.", "Acceptér det.")]
    public void Danish_OnlyProtectStressedVerbEndings(string input, string expected)
    {
        var engine = CreateEngine("dan", "han", "kommer", "hjem", "de", "har", "to", "biler", "accepter", "acceptere", "accepterer", "det", "danser", "dansere", "danse");
        Assert.Equal(expected, engine.FixOcrErrors(0, input, false).GetText());
    }

    [Fact]
    public void NordicPhrase_RespectsDictionaryAndUserChoices()
    {
        var engine = CreateEngine("dan", "vi", "modes");
        Assert.Equal("Vi modes.", engine.FixOcrErrors(0, "Vi modes.", false).GetText());

        engine = CreateEngine("dan", "vi", "modes", "mødes");
        engine.SkipAll("modes");
        Assert.Equal("Vi modes.", engine.FixOcrErrors(0, "Vi modes.", false).GetText());
    }

    [Fact]
    public void NordicPhrase_IgnoresPreviousWordReplacedByUser()
    {
        var engine = CreateEngine("dan", "vi", "alle", "modes", "mødes");
        engine.ChangeAll("Vi", "Alle");
        Assert.Equal("Alle modes.", engine.FixOcrErrors(0, "Vi modes.", false).GetText());
    }

    [Fact]
    public void NordicPhrase_RespectsDisabledHardcodedRules()
    {
        var settings = Configuration.Settings.Tools;
        var previous = settings.OcrFixUseHardcodedRules;
        try
        {
            settings.OcrFixUseHardcodedRules = false;
            var engine = CreateEngine("dan", "vi", "modes", "mødes");
            Assert.Equal("Vi modes.", engine.FixOcrErrors(0, "Vi modes.", false).GetText());
        }
        finally
        {
            settings.OcrFixUseHardcodedRules = previous;
        }
    }

    [Fact]
    public void Danish_KeepStressedImperativeEnding()
    {
        var engine = CreateEngine("dan", "registrer", "generer", "godt", "er");
        Assert.Equal("Registrér og generér.", engine.FixOcrErrors(0, "Registrér og generér.", false).GetText());
        Assert.Equal("er godt", engine.FixOcrErrors(0, "ér gødt", false).GetText());
    }

    private static IOcrFixEngine CreateEngine(string language, params string[] words)
    {
        IOcrFixEngine engine = new OcrFixEngine(new FakeSpellChecker(words));
        engine.Initialize(new Subtitle(), language, new SpellCheckDictionaryDisplay());
        return engine;
    }

    private sealed class FakeSpellChecker(string[] words) : ISpellChecker
    {
        private readonly HashSet<string> _words = new(words, StringComparer.Ordinal);

        public bool Initialize(string dictionaryFile, string twoLetterLanguageCode) => true;

        public bool IsWordCorrect(string word)
        {
            if (string.IsNullOrWhiteSpace(word))
            {
                return true;
            }

            return _words.Contains(word) || _words.Contains(word.ToLowerInvariant());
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
