using Nikse.SubtitleEdit.UiLogic.Translate;

namespace LibUiLogicTests.Translate;

public class TranslationPostProcessDictionaryTests
{
    [Fact]
    public void EveryBundledDictionaryPassesEditorValidation()
    {
        Assert.All(TranslationPostProcessDictionary.Languages, language =>
            Assert.NotEmpty(TranslationPostProcessDictionary.Read(language)));
    }

    [Theory]
    [InlineData("Danish", "Danish", "da", "Tak.")]
    [InlineData("Norwegian", "Norwegian", "no", "Takk.")]
    [InlineData("Brazilian Portuguese", "Brazilian Portuguese", "pt-BR", "Obrigado.")]
    [InlineData("Chinese", "Chinese", "zh-TW", "謝謝。")]
    public void EmbeddedDictionariesResolveProviderLanguageMetadata(string name, string code, string iso, string expected)
    {
        var rules = TranslationPostProcessDictionary.Get(
            new TranslationPair("English", "EN-US"), new TranslationPair(name, code, iso));
        // Portuguese thanks depend on the speaker's gender, so they are suggestions; the first is applied.
        var rule = rules?.Match("Thank you.", "Thank you.");
        Assert.Equal(expected, rule?.Replacement ?? rule?.Suggestions[0]);
    }

    [Theory]
    [InlineData("tha_Thai", "", "th", "ขอบคุณ")]
    [InlineData("tam_Taml", "tam", "ta", "நன்றி.")]
    [InlineData("tel_Telu", "tel", "te", "ధన్యవాదాలు.")]
    [InlineData("mar_Deva", "mr", "mr", "धन्यवाद.")]
    [InlineData("mal_Mlym", "mal", "ml", "നന്ദി.")]
    [InlineData("kan_Knda", "", "kn", "ಧನ್ಯವಾದಗಳು.")]
    [InlineData("guj_Gujr", "guj", "gu", "આભાર.")]
    [InlineData("zsm_Latn", "", "ms", "Terima kasih.")]
    [InlineData("swh_Latn", "swh", "sw", "Asante.")]
    [InlineData("sw-KE", "sw-KE", "sw", "Asante.")]
    public void NewStarterDictionariesResolveProviderCodesInBothDirections(string code, string iso, string expectedCode, string phrase)
    {
        var english = new TranslationPair("English", "en");
        var language = new TranslationPair(code, code, iso);
        Assert.Equal(expectedCode, TranslationPostProcessDictionary.GetLanguage(language));
        var forward = TranslationPostProcessDictionary.Get(english, language);
        var reverse = TranslationPostProcessDictionary.Get(language, english);

        Assert.NotNull(forward);
        Assert.NotNull(reverse);
        Assert.Equal(phrase, forward.Match("Thank you.", "Thank you.")?.Replacement);
        Assert.Equal("Thank you.", reverse.Match(phrase, phrase)?.Replacement);
        Assert.Null(forward.Match("Thank you!", "Thank you."));
    }

    [Fact]
    public void MalayArabicScriptDoesNotUseTheLatinMalayDictionary()
    {
        var english = new TranslationPair("English", "en");
        var jawi = new TranslationPair("Malay (Jawi Script)", "ms-Arab-MY", "ms");
        Assert.Null(TranslationPostProcessDictionary.Get(english, jawi));
        Assert.Null(TranslationPostProcessDictionary.Get(jawi, english));
    }

    [Theory]
    [InlineData("DARI", "fa-AF", "fa-AF")]
    [InlineData("Dari", "Dari", "fa-AF")]
    [InlineData("Dari", "prs_Arab", "")]
    [InlineData("Dari", "prs", "prs")]
    public void DariDoesNotUseThePersianDictionary(string name, string code, string iso)
    {
        var english = new TranslationPair("English", "en");
        var dari = new TranslationPair(name, code, iso);
        Assert.Equal("prs", TranslationPostProcessDictionary.GetLanguage(dari));
        Assert.Null(TranslationPostProcessDictionary.Get(english, dari));
        Assert.Null(TranslationPostProcessDictionary.Get(dari, english));
        Assert.Equal("fa", TranslationPostProcessDictionary.GetLanguage(new TranslationPair("Persian", "fa-IR", "fa")));
    }

    [Fact]
    public void DanishRequiresTheObservedSourceAndDraft()
    {
        var rules = TranslationPostProcessDictionary.Get(new TranslationPair("English", "en"), new TranslationPair("Danish", "da"));
        Assert.NotNull(rules);
        Assert.Null(rules.Match("You got it.", "Det gør jeg."));
        Assert.Null(rules.Match("I got it.", "Du har det."));
        Assert.Null(rules.Match("- You got it.", "- Du har det."));
        Assert.Null(rules.Match("I wouldn't count on it.", "Jeg ville ikke regne med det."));
        Assert.Equal("Det ville jeg ikke regne med.", rules.Match("I wouldn’t count on it.", "Jeg kan ikke regne på det.")?.Replacement);
        var review = rules.Match("You got it.", "Du har det.");
        Assert.NotNull(review);
        Assert.Null(review.Replacement);
        Assert.Contains("Det gør jeg.", review.Suggestions);
    }

    [Theory]
    [InlineData("Sorry about that.", "Undskyld det.", "Undskyld.")]
    [InlineData("Sorry to hear that.", "Undskyld at høre det.", "Det er jeg ked af at høre.")]
    [InlineData("Sorry for your loss.", "Undskyld for dit tab.", "Jeg kondolerer.")]
    [InlineData("Sorry I'm late.", "Undskyld, jeg er sen.", "Undskyld, jeg kommer for sent.")]
    [InlineData("You're welcome.", "Du er velkommen.", "Selv tak.")]
    public void DanishFixesLiteralApologiesAndReplies(string source, string draft, string expected)
    {
        var rules = TranslationPostProcessDictionary.Get(new TranslationPair("English", "en"), new TranslationPair("Danish", "da"));
        Assert.NotNull(rules);
        Assert.Equal(expected, rules.Match(source, draft)?.Replacement);
    }

    [Theory]
    [InlineData("Swedish", "sv", "Sorry about that.", "Ursäkta det.", "Förlåt.")]
    [InlineData("Swedish", "sv", "Sorry for your loss.", "Ledsen för din förlust.", "Jag beklagar sorgen.")]
    [InlineData("Swedish", "sv", "You're welcome.", "Du är välkommen.", "Varsågod.")]
    [InlineData("Norwegian", "nb", "Sorry about that.", "Unnskyld det.", "Unnskyld.")]
    [InlineData("Norwegian", "nb", "Sorry to hear that.", "Unnskyld å høre det.", "Leit å høre.")]
    [InlineData("Norwegian", "nb", "You're welcome.", "Du er velkommen.", "Bare hyggelig.")]
    [InlineData("German", "de", "Sorry about that.", "Entschuldige das.", "Tut mir leid.")]
    [InlineData("German", "de", "Sorry for your loss.", "Entschuldigung für Ihren Verlust.", "Mein Beileid.")]
    [InlineData("German", "de", "You're welcome.", "Du bist willkommen.", "Gern geschehen.")]
    [InlineData("Dutch", "nl", "Sorry about that.", "Sorry daarover.", "Sorry.")]
    [InlineData("Dutch", "nl", "Sorry I'm late.", "Sorry, ik ben laat.", "Sorry dat ik te laat ben.")]
    [InlineData("Dutch", "nl", "You're welcome.", "Je bent welkom.", "Graag gedaan.")]
    [InlineData("French", "fr", "Sorry about that.", "Désolé à propos de ça.", "Désolé.")]
    [InlineData("French", "fr", "Sorry for your loss.", "Désolé pour votre perte.", "Toutes mes condoléances.")]
    [InlineData("French", "fr", "You're welcome.", "Vous êtes bienvenu.", "De rien.")]
    [InlineData("Spanish", "es", "Sorry about that.", "Lo siento acerca de eso.", "Lo siento.")]
    [InlineData("Spanish", "es", "Sorry I'm late.", "Lo siento, estoy tarde.", "Perdón por llegar tarde.")]
    [InlineData("Spanish", "es", "You're welcome.", "Eres bienvenido.", "De nada.")]
    [InlineData("Italian", "it", "Sorry about that.", "Scusa per quello.", "Scusa.")]
    [InlineData("Italian", "it", "Makes sense.", "Fa senso.", "Ha senso.")]
    [InlineData("Italian", "it", "You're welcome.", "Sei benvenuto.", "Prego.")]
    [InlineData("Portuguese", "pt", "Sorry about that.", "Desculpe sobre isso.", "Desculpe.")]
    [InlineData("Brazilian Portuguese", "pt-BR", "You're welcome.", "Você é bem-vindo.", "De nada.")]
    [InlineData("European Portuguese", "pt-PT", "Sorry for your loss.", "Desculpa pela tua perda.", "Os meus pêsames.")]
    public void FixesLiteralApologiesAndReplies(string name, string code, string source, string draft, string expected)
    {
        var rules = TranslationPostProcessDictionary.Get(new TranslationPair("English", "en"), new TranslationPair(name, code));
        Assert.NotNull(rules);
        Assert.Equal(expected, rules.Match(source, draft)?.Replacement);
    }

    [Fact]
    public void UserOverridesReloadAndCanRemoveBundledRules()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var source = new TranslationPair("English", "en");
            var target = new TranslationPair("Danish", "da");
            var defaults = TranslationPostProcessDictionary.Read("da");
            var edit = new TranslationPostProcessDictionary.Entry("en", "Thank you.", "Thank you.",
                new TranslationPostProcessDictionary.Rule("Mange tak!", Array.Empty<string>(), null));
            Assert.Equal("Tak.", TranslationPostProcessDictionary.Get(source, target, folder.FullName)
                ?.Match("Thank you.", "Thank you.")?.Replacement);

            TranslationPostProcessDictionary.Save("da", new[] { edit }, folder.FullName);
            Assert.Equal("Mange tak!", TranslationPostProcessDictionary.Get(source, target, folder.FullName)
                ?.Match("Thank you.", "Thank you.")?.Replacement);
            Assert.Null(TranslationPostProcessDictionary.Get(source, target, folder.FullName)?.Match("Good night.", "Good night."));

            Assert.Throws<InvalidDataException>(() =>
                TranslationPostProcessDictionary.Save("da", new[] { edit, edit }, folder.FullName));
            Assert.Single(TranslationPostProcessDictionary.Read("da", folder.FullName));
            Assert.Equal(defaults.Count, TranslationPostProcessDictionary.Read("da").Count);

            File.WriteAllText(Path.Combine(folder.FullName, "da.json"), "{}");
            Assert.Throws<InvalidDataException>(() => TranslationPostProcessDictionary.Read("da", folder.FullName));
            Assert.Equal("Tak.", TranslationPostProcessDictionary.Get(source, target, folder.FullName)
                ?.Match("Thank you.", "Thank you.")?.Replacement);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
