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
        const string label = "[SPEAKER_05] : ";
        var english = new TranslationPair("English", "en");
        var language = new TranslationPair(code, code, iso);
        Assert.Equal(expectedCode, TranslationPostProcessDictionary.GetLanguage(language));
        var forward = TranslationPostProcessDictionary.Get(english, language);
        var reverse = TranslationPostProcessDictionary.Get(language, english);

        Assert.NotNull(forward);
        Assert.NotNull(reverse);
        Assert.Equal(label + phrase, forward.Match(label + "Thank you.", label + "Thank you.")?.Replacement);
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

    [Theory]
    [InlineData("hi")]
    [InlineData("hi-IN")]
    [InlineData("hin_Deva")]
    public void HindiStarterDictionariesResolveProviderLanguageCodes(string code)
    {
        const string label = "[SPEAKER_05] : ";
        var english = new TranslationPair("English", "en");
        var hindi = new TranslationPair("Hindi", code);
        var forward = TranslationPostProcessDictionary.Get(english, hindi);
        var reverse = TranslationPostProcessDictionary.Get(hindi, english);

        Assert.NotNull(forward);
        Assert.NotNull(reverse);
        Assert.Equal("धन्यवाद।", forward.Match("Thank you.", "Thank you.")?.Replacement);
        Assert.Equal(label + "कल\nमिलते हैं।",
            forward.Match(label + "See you tomorrow.", label + "कल\nमिलते हैं")?.Replacement);
        Assert.Equal("Thank you.", reverse.Match("धन्यवाद।", "धन्यवाद।")?.Replacement);
    }

    [Theory]
    [InlineData("bn")]
    [InlineData("bn-BD")]
    [InlineData("bn-IN")]
    [InlineData("ben_Beng")]
    public void BengaliStarterDictionariesResolveProviderLanguageCodes(string code)
    {
        const string label = "[SPEAKER_05] : ";
        var english = new TranslationPair("English", "en");
        var bengali = new TranslationPair("Bengali", code);
        var forward = TranslationPostProcessDictionary.Get(english, bengali);
        var reverse = TranslationPostProcessDictionary.Get(bengali, english);

        Assert.NotNull(forward);
        Assert.NotNull(reverse);
        Assert.Equal("ধন্যবাদ।", forward.Match("Thank you.", "Thank you.")?.Replacement);
        Assert.Equal(label + "কাল\nদেখা হবে।",
            forward.Match(label + "See you tomorrow.", label + "কাল\nদেখা হবে")?.Replacement);
        Assert.Equal("Thank you.", reverse.Match("ধন্যবাদ।", "ধন্যবাদ।")?.Replacement);
    }

    [Theory]
    [InlineData("ur")]
    [InlineData("ur-PK")]
    [InlineData("urd_Arab")]
    public void UrduStarterDictionariesResolveProviderLanguageCodes(string code)
    {
        const string label = "[SPEAKER_05] : ";
        var english = new TranslationPair("English", "en");
        var urdu = new TranslationPair("Urdu", code);
        var forward = TranslationPostProcessDictionary.Get(english, urdu);
        var reverse = TranslationPostProcessDictionary.Get(urdu, english);

        Assert.NotNull(forward);
        Assert.NotNull(reverse);
        Assert.Equal("شکریہ۔", forward.Match("Thank you.", "Thank you.")?.Replacement);
        Assert.Equal(label + "کل\nملتے ہیں۔",
            forward.Match(label + "See you tomorrow.", label + "کل\nملتے ہیں")?.Replacement);
        Assert.Equal("Thank you.", reverse.Match("شکریہ۔", "شکریہ۔")?.Replacement);
    }

    [Theory]
    [InlineData("pa")]
    [InlineData("pa-IN")]
    [InlineData("pa-Guru-IN")]
    [InlineData("pan_Guru")]
    public void PunjabiStarterDictionariesResolveGurmukhiProviderLanguageCodes(string code)
    {
        const string label = "[SPEAKER_05] : ";
        var english = new TranslationPair("English", "en");
        var punjabi = new TranslationPair("Punjabi", code);
        var forward = TranslationPostProcessDictionary.Get(english, punjabi);
        var reverse = TranslationPostProcessDictionary.Get(punjabi, english);

        Assert.NotNull(forward);
        Assert.NotNull(reverse);
        Assert.Equal("ਧੰਨਵਾਦ।", forward.Match("Thank you.", "Thank you.")?.Replacement);
        Assert.Equal(label + "ਕੱਲ੍ਹ\nਮਿਲਦੇ ਹਾਂ।",
            forward.Match(label + "See you tomorrow.", label + "ਕੱਲ੍ਹ\nਮਿਲਦੇ ਹਾਂ")?.Replacement);
        Assert.Equal("Thank you.", reverse.Match("ਧੰਨਵਾਦ।", "ਧੰਨਵਾਦ।")?.Replacement);
    }

    [Theory]
    [InlineData("pa-Arab")]
    [InlineData("pa-Arab-PK")]
    [InlineData("pa-PK")]
    [InlineData("pnb_Arab")]
    public void ShahmukhiProviderCodesSelectTheirOwnStarterDictionary(string code)
    {
        const string label = "[SPEAKER_05] : ";
        var english = new TranslationPair("English", "en");
        var shahmukhi = new TranslationPair("Punjabi (Shahmukhi)", code, "pa");
        var gurmukhi = new TranslationPair("Punjabi (Gurmukhi)", "pa-Guru-IN");
        var forward = TranslationPostProcessDictionary.Get(english, shahmukhi);
        var reverse = TranslationPostProcessDictionary.Get(shahmukhi, english);

        Assert.NotNull(forward);
        Assert.NotNull(reverse);
        Assert.Equal("شکریہ۔", forward.Match("Thank you.", "Thank you.")?.Replacement);
        Assert.Equal(label + "کل\nملدے آں۔",
            forward.Match(label + "See you tomorrow.", label + "کل\nملدے آں")?.Replacement);
        Assert.Equal("Thank you.", reverse.Match("شکریہ۔", "شکریہ۔")?.Replacement);
        Assert.Null(reverse.Match("ਧੰਨਵਾਦ।", "ਧੰਨਵਾਦ।"));
        Assert.Equal("ਧੰਨਵਾਦ।",
            TranslationPostProcessDictionary.Get(english, gurmukhi)?.Match("Thank you.", "Thank you.")?.Replacement);
    }

    [Theory]
    [InlineData("fa")]
    [InlineData("fa-IR")]
    [InlineData("fas")]
    [InlineData("pes_Arab")]
    public void PersianStarterDictionariesResolveProviderCodesAndKeepHalfSpaces(string code)
    {
        const string label = "[SPEAKER_05] : ";
        var english = new TranslationPair("English", "en");
        var persian = new TranslationPair("Persian", code);
        var forward = TranslationPostProcessDictionary.Get(english, persian);
        var reverse = TranslationPostProcessDictionary.Get(persian, english);

        Assert.NotNull(forward);
        Assert.NotNull(reverse);
        Assert.Equal("نمی\u200cدانم.", forward.Match("I don't know.", "I don't know.")?.Replacement);
        Assert.Equal(label + "فردا\nمی\u200cبینمت.\u200f",
            forward.Match(label + "See you tomorrow.", label + "فردا\nمی\u200cبینمت")?.Replacement);
        Assert.Equal("I don't know.", reverse.Match("نمی\u200cدانم.", "نمی\u200cدانم.")?.Replacement);
    }

    [Theory]
    [InlineData("he")]
    [InlineData("he-IL")]
    [InlineData("iw")]
    [InlineData("heb_Hebr")]
    public void HebrewStarterDictionariesResolveProviderCodesAndOfferGenderedAlternatives(string code)
    {
        const string label = "[SPEAKER_05] : ";
        var english = new TranslationPair("English", "en");
        var hebrew = new TranslationPair("Hebrew", code);
        var forward = TranslationPostProcessDictionary.Get(english, hebrew);
        var reverse = TranslationPostProcessDictionary.Get(hebrew, english);

        Assert.NotNull(forward);
        Assert.NotNull(reverse);
        Assert.Equal("תודה.", forward.Match("Thank you.", "Thank you.")?.Replacement);
        Assert.Equal(label + "נתראה\nמחר.\u200f",
            forward.Match(label + "See you tomorrow.", label + "נתראה\nמחר")?.Replacement);
        Assert.Equal(new[] { "מי אתה?", "מי את?" }, forward.Match("Who are you?", "Who are you?")?.Suggestions);
        Assert.Equal("I don't know.", reverse.Match("אני לא יודעת.", "אני לא יודעת.")?.Replacement);
    }

    [Fact]
    public void HebrewLabeledQuestionSuggestionsGetDirectionMarks()
    {
        const string label = "[SPEAKER_05] : ";
        var rules = TranslationPostProcessDictionary.Get(
            new TranslationPair("English", "en"), new TranslationPair("Hebrew", "he"));
        Assert.NotNull(rules);

        Assert.Equal(new[] { label + "מי אתה?\u200f", label + "מי את?\u200f" },
            rules.Match(label + "Who are you?", label + "Who are you?")?.Suggestions);
        Assert.Equal(new[] { "מי אתה?", "מי את?" },
            rules.Match("Who are you?", "Who are you?")?.Suggestions);
    }

    [Fact]
    public void RtlBracketPairsAreIsolatedOutsideTheLatinLabel()
    {
        const string label = "[SPEAKER_05] : ";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            TranslationPostProcessDictionary.Save("he",
                [new("en", "Wait here.", "חכה כאן.", new(null, ["רגע (NASA [2025])", "[רגע] [NASA]"], null))], folder.FullName);
            var rules = TranslationPostProcessDictionary.Get(
                new TranslationPair("English", "en"), new TranslationPair("Hebrew", "he"), folder.FullName);
            Assert.NotNull(rules);
            Assert.Equal(new[] { label + "\u2067רגע \u2066(NASA [2025])\u2069\u2069", label + "\u2067[רגע] \u2066[NASA]\u2069\u2069" },
                rules.Match(label + "Wait here.", label + "חכה כאן.")?.Suggestions);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(@"\{NASA [2025]\}")]
    [InlineData("﹛NASA [2025]﹜")]
    [InlineData("< NASA [2025] >")]
    [InlineData("⟨NASA [2025]⟩")]
    [InlineData("〈NASA [2025]〉")]
    public void RtlBracesAndAnglesAreIsolatedOutsideTheLatinLabel(string group)
    {
        const string label = "[SPEAKER_05] : ";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            TranslationPostProcessDictionary.Save("he",
                [new("en", "Wait here.", "חכה כאן.", new("רגע " + group, [], null))], folder.FullName);
            var rules = TranslationPostProcessDictionary.Get(
                new TranslationPair("English", "en"), new TranslationPair("Hebrew", "he"), folder.FullName);
            Assert.NotNull(rules);
            Assert.Equal(label + "\u2067רגע \u2066" + group + "\u2069\u2069",
                rules.Match(label + "Wait here.", label + "חכה כאן.")?.Replacement);
            Assert.Null(rules.Match(label + "Wait here.", label + "<i>חכה כאן.</i>"));
            Assert.Null(rules.Match(label + "Wait here.", label + @"{\i1}חכה כאן.{\i0}"));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("רגע «NASA [2025]»", "\u2067רגע \u2066«NASA [2025]»\u2069\u2069")]
    [InlineData("רגע “NASA [2025]”", "\u2067רגע \u2066“NASA [2025]”\u2069\u2069")]
    [InlineData("‘Don’t go’ רגע", "\u2067\u2066‘Don’t go’\u2069 רגע\u2069")]
    [InlineData("רגע «שמע “NASA”»", "\u2067רגע «שמע \u2066“NASA”\u2069»\u2069")]
    [InlineData("“Don’t go” 2025", "“Don’t go” 2025")]
    [InlineData("רגע “NASA", "רגע “NASA")]
    [InlineData("רגע \"NASA [2025]\"", "\u2067רגע \u2066\"NASA [2025]\"\u2069\u2069")]
    [InlineData("רגע 'don't go'", "\u2067רגע \u2066'don't go'\u2069\u2069")]
    [InlineData("רגע \"Don't say 'it's late'\"", "\u2067רגע \u2066\"Don't say 'it's late'\"\u2069\u2069")]
    [InlineData("רגע don't שמע", "\u2067רגע don't שמע\u2069")]
    [InlineData("צה\"ל אמר \"ג'ון NASA\" שמע", "\u2067צה\"ל אמר \"ג'ון NASA\" שמע\u2069")]
    [InlineData("צה\"ל שמע את ג'ון", "צה\"ל שמע את ג'ון")]
    [InlineData("רגע 5'10\" שמע", "רגע 5'10\" שמע")]
    [InlineData("\"Don't go\" 2025", "\"Don't go\" 2025")]
    public void RtlQuotesKeepTheirContentsInReadingOrder(string replacement, string expected)
    {
        const string label = "[SPEAKER_05] : ";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            TranslationPostProcessDictionary.Save("he",
                [new("en", "Wait here.", "חכה כאן.", new(replacement, [], null))], folder.FullName);
            var rules = TranslationPostProcessDictionary.Get(
                new TranslationPair("English", "en"), new TranslationPair("Hebrew", "he"), folder.FullName);
            Assert.NotNull(rules);
            Assert.Equal(label + expected, rules.Match(label + "Wait here.", label + "חכה כאן.")?.Replacement);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("רגע - NASA שמע", "\u2067רגע - NASA שמע\u2069")]
    [InlineData("רגע – NASA שמע", "\u2067רגע – NASA שמע\u2069")]
    [InlineData("רגע—NASA שמע", "\u2067רגע—NASA שמע\u2069")]
    [InlineData("רגע —", "\u2067רגע —\u2069")]
    [InlineData("רגע-", "\u2067רגע-\u2069")]
    [InlineData("רגע NASA-ESA שמע", "\u2067רגע NASA-ESA שמע\u2069")]
    [InlineData("רגע 2024–2025 שמע", "רגע 2024–2025 שמע")]
    [InlineData("רגע ٢٠٢٤–٢٠٢٥ שמע", "רגע ٢٠٢٤–٢٠٢٥ שמע")]
    [InlineData("רגע 2024-2025 שמע", "רגע 2024-2025 שמע")]
    [InlineData("רגע -3 שמע", "רגע -3 שמע")]
    public void RtlDashesFollowTheDialogueBesideALatinLabel(string replacement, string expected)
    {
        const string label = "[SPEAKER_05] : ";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            TranslationPostProcessDictionary.Save("he",
                [new("en", "Wait here.", "חכה כאן.", new(replacement, [], null))], folder.FullName);
            var rules = TranslationPostProcessDictionary.Get(
                new TranslationPair("English", "en"), new TranslationPair("Hebrew", "he"), folder.FullName);
            Assert.NotNull(rules);
            Assert.Equal(label + expected, rules.Match(label + "Wait here.", label + "חכה כאן.")?.Replacement);
            Assert.Null(rules.Match(label + "Wait here.", label + "— חכה כאן."));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("רגע / NASA שמע", "\u2067רגע / NASA שמע\u2069")]
    [InlineData(@"רגע \ NASA שמע", "\u2067רגע \\ NASA שמע\u2069")]
    [InlineData("רגע /usr/bin/ שמע", "\u2067רגע \u2066/usr/bin/\u2069 שמע\u2069")]
    [InlineData(@"רגע C:\new\h\N.txt שמע", "\u2067רגע \u2066C:\\\u2060new\\\u2060h\\\u2060N.txt\u2069 שמע\u2069")]
    [InlineData(@"רגע \\host\share שמע", "\u2067רגע \u2066\\\\\u2060host\\share\u2069 שמע\u2069")]
    [InlineData(@"רגע \N שמע", @"רגע \N שמע")]
    [InlineData(@"רגע \Nnext שמע", @"רגע \Nnext שמע")]
    [InlineData(@"רגע NASA\{2025\} שמע", "\u2067רגע NASA\u2066\\{2025\\}\u2069 שמע\u2069")]
    [InlineData("12/03/2025 שמע", "\u206712/03/2025 שמע\u2069")]
    [InlineData("1⁄2 שמע", "\u20671⁄2 שמע\u2069")]
    [InlineData("12 / 03 / 2025 שמע", "\u2067\u206612 / 03 / 2025\u2069 שמע\u2069")]
    [InlineData("١ / ٢ שמע", "\u2067\u2066١ \u200e/\u200e ٢\u2069 שמע\u2069")]
    [InlineData("12/03/2025 and 1/2", "12/03/2025 and 1/2")]
    public void RtlSlashesKeepPathsDatesAndFractionsInReadingOrder(string replacement, string expected)
    {
        const string label = "[SPEAKER_05] : ";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            TranslationPostProcessDictionary.Save("he",
                [new("en", "Wait here.", "חכה כאן.", new(replacement, [], null))], folder.FullName);
            var rules = TranslationPostProcessDictionary.Get(
                new TranslationPair("English", "en"), new TranslationPair("Hebrew", "he"), folder.FullName);
            Assert.NotNull(rules);
            Assert.Equal(label + expected, rules.Match(label + "Wait here.", label + "חכה כאן.")?.Replacement);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("he", "50% שמע", "\u2067\u206650%\u2069 שמע\u2069")]
    [InlineData("he", "50\u00a0% שמע", "\u2067\u206650\u00a0%\u2069 שמע\u2069")]
    [InlineData("he", "% 50 שמע", "\u2067\u2066% 50\u2069 שמע\u2069")]
    [InlineData("he", "50 € שמע", "\u2067\u206650 €\u2069 שמע\u2069")]
    [InlineData("he", "₪\u202f1,234.50 שמע", "\u2067\u2066₪\u202f1,234.50\u2069 שמע\u2069")]
    [InlineData("he", "רגע -$12.50 שמע", "\u2067רגע \u2066-$12.50\u2069 שמע\u2069")]
    [InlineData("he", "רגע 1 / 2% שמע", "\u2067רגע \u20661 / 2%\u2069 שמע\u2069")]
    [InlineData("ar", "€١٢ قال", "\u2067\u2066€١٢\u2069 قال\u2069")]
    [InlineData("ar", "١٢٪", "\u2067١٢٪\u2069")]
    [InlineData("ar", "تم \"١٢٪\" قال", "\u2067تم \u2066\"\u2067١٢٪\u2069\"\u2069 قال\u2069")]
    [InlineData("fa", "﷼\u202f۱۲ گفت", "\u2067\u2066\u2067﷼\u2069\u202f۱۲\u2069 گفت\u2069")]
    [InlineData("fa", "۱۲\u00a0﷼ گفت", "\u2067\u2066۱۲\u00a0\u2067﷼\u2069\u2069 گفت\u2069")]
    [InlineData("fa", "٪۱۲ گفت", "\u2067\u2066٪۱۲\u2069 گفت\u2069")]
    [InlineData("fa", "$50 and 12%", "$50 and 12%")]
    public void RtlPercentagesAndCurrencyKeepTheirDigitsAndSymbolsTogether(string target, string replacement, string expected)
    {
        const string label = "[SPEAKER_05] : ";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            TranslationPostProcessDictionary.Save(target,
                [new("en", "Wait here.", "Draft.", new(replacement, [], null))], folder.FullName);
            var rules = TranslationPostProcessDictionary.Get(
                new TranslationPair("English", "en"), new TranslationPair(target, target), folder.FullName);
            Assert.NotNull(rules);
            Assert.Equal(label + expected, rules.Match(label + "Wait here.", label + "Draft.")?.Replacement);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void RtlWrappingKeepsAQuotedPhraseAndNonbreakingSpacesTogether()
    {
        const string label = "[SPEAKER_05] : ";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            TranslationPostProcessDictionary.Save("fa",
                [new("en", "Wait here.", "لطفا همین جا صبر کن", new("گفت «\u202fچند کلمه\u202f» بعد.", [], null))], folder.FullName);
            var rules = TranslationPostProcessDictionary.Get(
                new TranslationPair("English", "en"), new TranslationPair("Persian", "fa"), folder.FullName);
            Assert.NotNull(rules);
            Assert.Equal(label + "گفت\n\u2067«\u202fچند کلمه\u202f»\u2069\nبعد.\u200f",
                rules.Match(label + "Wait here.", label + "لطفا\nهمین جا\nصبر کن")?.Replacement);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("he", "רגע [NASA")]
    [InlineData("he", "רגע [(NASA])")]
    [InlineData("he", "רגע [SPEAKER_03] : כאן")]
    [InlineData("he", "רגע [<i>NASA</i>]")]
    [InlineData("fr", "Attends [ici].")]
    [InlineData("he", "רגע <NASA>")]
    [InlineData("he", "רגע {NASA}")]
    [InlineData("he", @"רגע {\i1}NASA{\i0}")]
    [InlineData("he", @"רגע \{\i1\}")]
    [InlineData("he", @"רגע \{NASA}")]
    [InlineData("he", "רגע < NASA>")]
    [InlineData("he", "רגע < NASA ] >")]
    public void LiteralBracketValidationStillRejectsMarkupAndUnbalancedPairs(string target, string replacement)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            Assert.Throws<InvalidDataException>(() => TranslationPostProcessDictionary.Save(target,
                [new("en", "Wait here.", "Draft.", new(replacement, [], null))], folder.FullName));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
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
    [InlineData("[SPEAKER_05] : ", "[SPEAKER_05] : ")]
    [InlineData("(Speaker 5) ", "Speaker 5:  ")]
    public void LabeledCuesMatchDialogueAndPreserveTheDraftPrefix(string sourceLabel, string draftLabel)
    {
        var rules = TranslationPostProcessDictionary.Get(new TranslationPair("English", "en"), new TranslationPair("Danish", "da"));
        Assert.NotNull(rules);

        var correction = rules.Match(sourceLabel + "Thank you.", draftLabel + "Thank you.");
        Assert.Equal(draftLabel + "Tak.", correction?.Replacement);

        var unlabeled = rules.Match("You got it.", "Du har det.");
        var labeled = rules.Match(sourceLabel + "You got it.", draftLabel + "Du har det.");
        Assert.NotNull(unlabeled);
        Assert.NotNull(labeled);
        Assert.Null(labeled.Replacement);
        Assert.Equal(unlabeled.Suggestions.Select(suggestion => draftLabel + suggestion), labeled.Suggestions);
        Assert.Equal(unlabeled.Note, labeled.Note);

        Assert.Equal(draftLabel + "Tak.", rules.Match(sourceLabel + "Thank\r\nyou.", draftLabel + "Thank\nyou.")?.Replacement);
        Assert.Null(rules.Match(sourceLabel + "Thank you.", draftLabel + "Thank\nSpeaker 6: you."));
        Assert.Null(rules.Match(sourceLabel + "Thank you.", draftLabel + "Thank\n- you."));
        Assert.Equal("Tak.", rules.Match("Thank\nyou.", "Thank\nyou.")?.Replacement);
        Assert.Null(rules.Match(sourceLabel + "Thank you.", draftLabel + "\nThank you."));
        Assert.Null(rules.Match(sourceLabel + "Thank you.", draftLabel + "<i>Thank you.</i>"));
        Assert.Null(rules.Match(sourceLabel + "Thank you.", "Thank you."));
    }

    [Fact]
    public void UnlabeledCuesMatchAcrossDraftLineBreaksWithoutDirectionMarks()
    {
        var hebrew = TranslationPostProcessDictionary.Get(new TranslationPair("English", "en"), new TranslationPair("Hebrew", "he"));
        Assert.NotNull(hebrew);
        // Only a Latin speaker label sets the paragraph direction, so plain cues need no marks.
        Assert.Equal("נתראה\nמחר.", hebrew.Match("See you\ntomorrow.", "נתראה\nמחר")?.Replacement);
        Assert.Equal("תודה.", hebrew.Match("Thank you.", "Thank you.")?.Replacement);
        Assert.Null(hebrew.Match("See you tomorrow.", "נתראה\n- מחר"));
        Assert.Null(hebrew.Match("See you tomorrow.", "נתראה\nSpeaker 2: מחר"));
        Assert.Null(hebrew.Match("See you tomorrow.", "<i>נתראה\nמחר</i>"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[SPEAKER_05] : ")]
    public void AssEscapesInPathsGetAWordJoinerWithOrWithoutALabel(string label)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            TranslationPostProcessDictionary.Save("da",
                [new("en", "Open the folder.", "Åbn mappen.", new(@"Åbn C:\new\Hold.", [], null))], folder.FullName);
            var rules = TranslationPostProcessDictionary.Get(
                new TranslationPair("English", "en"), new TranslationPair("Danish", "da"), folder.FullName);
            Assert.NotNull(rules);
            Assert.Equal(label + "Åbn C:\\\u2060new\\Hold.", rules.Match(label + "Open the folder.", label + "Åbn mappen.")?.Replacement);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("Speaker 1: Thank you.", "Tak.", "Tak!")]
    [InlineData("Thank you.", "SPEAKER_00: Tak.", "Tak!")]
    [InlineData("Thank you.", "Tak.", "Speaker 2: Tak!")]
    public void RulesWithSpeakerLabelsAreRejected(string source, string draft, string replacement)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var error = Assert.Throws<InvalidDataException>(() => TranslationPostProcessDictionary.Save("da",
                [new("en", source, draft, new(replacement, [], null))], folder.FullName));
            Assert.Contains("speaker label", error.Message);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void LabeledCorrectionsAndSuggestionsPreserveDraftLineBreaks()
    {
        const string label = "[SPEAKER_05] : ";
        var rules = TranslationPostProcessDictionary.Get(new TranslationPair("English", "en"), new TranslationPair("Danish", "da"));
        Assert.NotNull(rules);

        var correction = rules.Match(label + "Sorry I'm late.", label + "Undskyld, jeg\r\ner sen.");
        Assert.Equal(label + "Undskyld, jeg\r\nkommer for sent.", correction?.Replacement);

        var suggestions = rules.Match(label + "You got it.", label + "Du\nhar det.");
        Assert.Contains(label + "Det\ngør jeg.", suggestions!.Suggestions);

        var shortCorrection = rules.Match(label + "Thank you.", label + "Thank\nyou.");
        Assert.Equal(label + "Tak.", shortCorrection?.Replacement);
    }

    [Fact]
    public void TwoWordCorrectionKeepsOneBreakFromAThreeLineDraft()
    {
        const string label = "[SPEAKER_05] : ";
        var rules = TranslationPostProcessDictionary.Get(new TranslationPair("English", "en"), new TranslationPair("Danish", "da"));
        Assert.NotNull(rules);
        var correction = rules.Match(label + "You're welcome.", label + "Du\r\ner\nvelkommen.");
        Assert.Equal(label + "Selv\r\ntak.", correction?.Replacement);
    }

    [Theory]
    [InlineData("fr", "Et après ?", "Et\naprès ?")]
    [InlineData("fr", "Viens\u202f!", "Viens\u202f!")]
    [InlineData("fr", "Je réponds\u00a0!", "Je\nréponds\u00a0!")]
    [InlineData("fr", "« Par ici ! »", "« Par\nici ! »")]
    [InlineData("fr", "«\u202fPar ici\u202f!\u202f»", "«\u202fPar\nici\u202f!\u202f»")]
    [InlineData("fr", "Un\u2007seul mot.", "Un\u2007seul\nmot.")]
    [InlineData("es", "Dime\u00a0¿ me escuchas?", "Dime\u00a0¿ me\nescuchas?")]
    [InlineData("es", "Oye\u202f¡ escucha!", "Oye\u202f¡ escucha!")]
    [InlineData("es", "¡ Por aquí!", "¡ Por\naquí!")]
    [InlineData("es", "No, ¿y tú?", "No,\n¿y\ntú?")]
    [InlineData("ko", "그가 \" 가자 \" 말했다.", "그가\n\" 가자 \"\n말했다.")]
    [InlineData("ko", "그가\u00a0\" 잠깐 \" 멈췄다.", "그가\u00a0\" 잠깐 \"\n멈췄다.")]
    [InlineData("ko", "그녀가 ' 살려 줘 ' 외쳤다.", "그녀가\n' 살려\n줘 ' 외쳤다.")]
    [InlineData("ko", "'Don't' 멈춰.", "'Don't'\n멈춰.")]
    [InlineData("ko", "“ 아니 ” ( 정말 )", "“ 아니 ”\n( 정말 )")]
    [InlineData("ko", "잠깐 ... 기다려.", "잠깐 ...\n기다려.")]
    [InlineData("ko", "잠깐 … 기다려.", "잠깐 …\n기다려.")]
    [InlineData("ko", "잠깐 ‥ 기다려.", "잠깐 ‥\n기다려.")]
    [InlineData("ko", "잠깐 ⋯⋯ 기다려.", "잠깐 ⋯⋯\n기다려.")]
    [InlineData("ko", "⋯ 잠깐 기다려.", "⋯ 잠깐\n기다려.")]
    [InlineData("ar", "هل تأتي ؟ الآن.", "هل\nتأتي ؟\nالآن.\u200f")]
    [InlineData("ar", "اسمع \u061c؟ الآن.", "اسمع \u061c؟\nالآن.\u200f")]
    [InlineData("ar", "أحقًا \u200f؟ الآن.", "أحقًا \u200f؟\nالآن.\u200f")]
    [InlineData("ar", "جاوب \u200f ؟ الآن.", "جاوب \u200f ؟\nالآن.\u200f")]
    [InlineData("ar", "اذهب ؛ الآن.", "اذهب ؛\nالآن.\u200f")]
    [InlineData("ar", "قال \" أجب \" الآن.", "قال\n\u2067\" أجب \"\u2069\nالآن.\u200f")]
    [InlineData("ar", "قال « تعال » الآن.", "قال\n\u2067« تعال »\u2069\nالآن.\u200f")]
    [InlineData("de", "„ Hilfe “ jetzt.", "„ Hilfe “\njetzt.")]
    [InlineData("de", "‚ Hilfe ‘ jetzt.", "‚ Hilfe ‘\njetzt.")]
    [InlineData("en", "\" Sold \" yesterday.", "\" Sold \"\nyesterday.")]
    [InlineData("fr", "' L'été ' fini.", "' L'été '\nfini.")]
    [InlineData("hi", "सुनो । फिर चलो।", "सुनो ।\nफिर\nचलो।")]
    [InlineData("hi", "रुको । अभी।", "रुको ।\nअभी।")]
    [InlineData("hi", "रुको ॥ फिर चलो।", "रुको ॥\nफिर\nचलो।")]
    [InlineData("hi", "रुको\u00a0। फिर चलो।", "रुको\u00a0।\nफिर\nचलो।")]
    [InlineData("hi", "उसने \" चलो \" कहा।", "उसने\n\" चलो \"\nकहा।")]
    [InlineData("hi", "“ नहीं ” उसने कहा।", "“ नहीं ”\nउसने\nकहा।")]
    [InlineData("bn", "শোনো । তারপর চলো।", "শোনো ।\nতারপর\nচলো।")]
    [InlineData("bn", "থামো ॥ তারপর চলো।", "থামো ॥\nতারপর\nচলো।")]
    [InlineData("bn", "থামো\u00a0। এখনই।", "থামো\u00a0।\nএখনই।")]
    [InlineData("bn", "সে বলল \" চলো \" ।", "সে\nবলল\n\" চলো \" ।")]
    [InlineData("bn", "“ না ” সে বলল।", "“ না ”\nসে\nবলল।")]
    [InlineData("ur", "سنو ۔ پھر چلو۔", "سنو ۔\nپھر\nچلو۔")]
    [InlineData("ur", "رکو\u200f ۔ ابھی۔", "رکو\u200f ۔\nابھی۔")]
    [InlineData("ur", "رکو \u061c۔ ابھی۔", "رکو \u061c۔\nابھی۔")]
    [InlineData("ur", "ٹھہرو\u00a0۔ ابھی۔", "ٹھہرو\u00a0۔\nابھی۔")]
    [InlineData("ur", "' بچاؤ ' ابھی آؤ۔", "\u2067' بچاؤ '\u2069\nابھی\nآؤ۔")]
    [InlineData("ur", "“ نہیں ” ابھی رکو۔", "\u2067“ نہیں ”\u2069\nابھی\nرکو۔")]
    [InlineData("pa", "ਸੁਣੋ । ਫਿਰ ਚੱਲੋ।", "ਸੁਣੋ ।\nਫਿਰ\nਚੱਲੋ।")]
    [InlineData("pa", "ਰੁਕੋ ॥ ਫਿਰ ਚੱਲੋ।", "ਰੁਕੋ ॥\nਫਿਰ\nਚੱਲੋ।")]
    [InlineData("pa", "ਰੁਕੋ\u00a0। ਹੁਣੇ।", "ਰੁਕੋ\u00a0।\nਹੁਣੇ।")]
    [InlineData("pa", "ਉਸ ਨੇ \" ਚੱਲੋ \" ਕਿਹਾ।", "ਉਸ\nਨੇ\n\" ਚੱਲੋ \" ਕਿਹਾ।")]
    [InlineData("pa", "“ ਨਹੀਂ ” ਉਸ ਨੇ ਕਿਹਾ।", "“ ਨਹੀਂ ”\nਉਸ\nਨੇ ਕਿਹਾ।")]
    [InlineData("pa-Arab", "سنو ۔ فیر چلو۔", "سنو ۔\nفیر\nچلو۔")]
    [InlineData("pa-Arab", "رکو\u200f ۔ ہُنے۔", "رکو\u200f ۔\nہُنے۔")]
    [InlineData("pa-Arab", "ٹھہرو\u00a0۔ ہُنے۔", "ٹھہرو\u00a0۔\nہُنے۔")]
    [InlineData("pa-Arab", "اوہنے \" چلو \" آکھیا۔", "اوہنے\n\u2067\" چلو \"\u2069\nآکھیا۔")]
    [InlineData("pa-Arab", "“ چلو ” اوہنے آکھیا۔", "\u2067“ چلو ”\u2069\nاوہنے\nآکھیا۔")]
    [InlineData("fa", "می\u200cروی ؟ الان؟", "می\u200cروی ؟\nالان؟")]
    [InlineData("fa", "می\u200cروی \u200f؟ الان؟", "می\u200cروی \u200f؟\nالان؟")]
    [InlineData("fa", "این\u200cها\u00a0؟ گران\u200cاند.", "این\u200cها\u00a0؟\nگران\u200cاند.\u200f")]
    [InlineData("fa", "گفت « نمی\u200cروم » بعد.", "گفت\n\u2067« نمی\u200cروم »\u2069\nبعد.\u200f")]
    [InlineData("fa", "گفت \" می\u200cآیم \" فردا.", "گفت\n\u2067\" می\u200cآیم \"\u2069\nفردا.\u200f")]
    [InlineData("he", "באמת ? עכשיו?", "באמת ?\u200f\nעכשיו?\u200f")]
    [InlineData("he", "עכשיו \u200f? כן.", "עכשיו \u200f?\u200f\nכן.\u200f")]
    [InlineData("he", "רגע\u00a0? עכשיו?", "רגע\u00a0?\u200f\nעכשיו?\u200f")]
    [InlineData("he", "צה\"ל אמר \" כן \" עכשיו.", "צה\"ל\nאמר\n\u2067\" כן \" עכשיו.\u2069")]
    [InlineData("he", "אמר ' ג'ון ' עכשיו.", "אמר\n\u2067' ג'ון '\u2069\nעכשיו.\u200f")]
    [InlineData("he", "„ לא ” הוא אמר.", "„ לא ”\nהוא\nאמר.\u200f")]
    [InlineData("he", "באמת?\u200f", "באמת?\u200f")]
    [InlineData("he", "הוא שאל \" באמת? \"", "הוא\nשאל\n\u2067\" באמת? \"\u2069")]
    [InlineData("he", "NASA?", "NASA?")]
    [InlineData("ar", "اسمع ? الآن.", "اسمع ?\u200f\nالآن.\u200f")]
    [InlineData("ar", "أحقًا ؟ الآن.", "أحقًا ؟\nالآن.\u200f")]
    [InlineData("ar", "اسمع ?\u061c الآن.", "اسمع ?\u061c\nالآن.\u200f")]
    [InlineData("ar", "NASA?", "NASA?")]
    [InlineData("ur", "سنو ? ابھی۔", "سنو ?\u200f\nابھی۔")]
    [InlineData("ur", "رکو ؟ ابھی۔", "رکو ؟\nابھی۔")]
    [InlineData("fa", "می\u200cروی ? الان؟", "می\u200cروی ?\u200f\nالان؟")]
    [InlineData("fa", "می\u200cروی ?\u200f الان؟", "می\u200cروی ?\u200f\nالان؟")]
    [InlineData("fa", "گفت « نمی\u200cشود? » بعد.", "گفت\n\u2067« نمی\u200cشود? »\u2069\nبعد.\u200f")]
    [InlineData("pa-Arab", "سنو ? ہُنے۔", "سنو ?\u200f\nہُنے۔")]
    [InlineData("pa-Arab", "رکو ؟ ہُنے۔", "رکو ؟\nہُنے۔")]
    [InlineData("ur", "کہا \" خطرہ? \" ابھی۔", "کہا\n\u2067\" خطرہ? \"\u2069\nابھی۔")]
    [InlineData("ar", "قال ( خطر? ) الآن.", "قال\n\u2067( خطر? )\u2069\nالآن.\u200f")]
    [InlineData("he", "תקשיב ! עכשיו.", "תקשיב !\u200f\nעכשיו.\u200f")]
    [InlineData("ar", "تم . الآن.", "تم .\u200f\nالآن.\u200f")]
    [InlineData("ur", "سنو ! ابھی۔", "سنو !\u200f\nابھی۔")]
    [InlineData("fa", "تمام ۔ الان.", "تمام ۔\nالان.\u200f")]
    [InlineData("pa-Arab", "رکو . ہُنے۔", "رکو .\u200f\nہُنے۔")]
    [InlineData("ar", "قال \" توقف! \" الآن.", "قال\n\u2067\" توقف! \"\u2069\nالآن.\u200f")]
    [InlineData("fa", "گفت « شد. » دیروز.", "گفت\n\u2067« شد. »\u2069\nدیروز.\u200f")]
    [InlineData("he", "\" עצור \".", "\u2067\" עצור \".\u2069")]
    [InlineData("ar", "السعر 3.14", "السعر\n3.14")]
    [InlineData("ar", "اسمع !\u200f الآن.", "اسمع !\u200f\nالآن.\u200f")]
    [InlineData("he", "רגע , עכשיו.", "רגע ,\u200f\nעכשיו.\u200f")]
    [InlineData("ar", "تم ، الآن.", "تم ،\u200f\nالآن.\u200f")]
    [InlineData("ar", "تم ؛ الآن", "تم ؛\nالآن")]
    [InlineData("fa", "تمام : بعد.", "تمام :\u200f\nبعد.\u200f")]
    [InlineData("ur", "رکو ; ابھی۔", "رکو ;\u200f\nابھی۔")]
    [InlineData("pa-Arab", "رکو … ہُنے۔", "رکو …\u200f\nہُنے۔")]
    [InlineData("he", "רגע ‥ עכשיו.", "רגע ‥\u200f\nעכשיו.\u200f")]
    [InlineData("he", "רגע ⋯ עכשיו.", "רגע ⋯\u200f\nעכשיו.\u200f")]
    [InlineData("fa", "گفت « بمان… » بعد.", "گفت\n\u2067« بمان… »\u2069\nبعد.\u200f")]
    [InlineData("ar", "السعر 3,14 والوقت 12:30", "السعر\n3,14\nوالوقت 12:30")]
    [InlineData("ar", "السعر ٣،١٤", "السعر\n٣،١٤")]
    [InlineData("ar", "انتظر ... الآن.", "انتظر ...\u200f\nالآن.\u200f")]
    [InlineData("he", "שמע ( כמה מילים ) עכשיו.", "שמע\n\u2067( כמה מילים )\u2069\nעכשיו.\u200f")]
    [InlineData("ar", "قال [ عدة كلمات ] الآن.", "قال\n\u2067[ عدة كلمات ]\u2069\nالآن.\u200f")]
    [InlineData("ur", "کہا ( چند الفاظ ) ابھی۔", "کہا\n\u2067( چند الفاظ )\u2069\nابھی۔")]
    [InlineData("fa", "گفت [ چند کلمه ] بعد.", "گفت\n\u2067[ چند کلمه ]\u2069\nبعد.\u200f")]
    [InlineData("pa-Arab", "آکھیا [ کجھ لفظ ] ہُنے۔", "آکھیا\n\u2067[ کجھ لفظ ]\u2069\nہُنے۔")]
    [InlineData("he", "שמע - כמה מילים עכשיו.", "\u2067שמע -\u2069\nכמה\nמילים עכשיו.\u200f")]
    [InlineData("he", "שמע – כמה מילים עכשיו.", "\u2067שמע –\u2069\nכמה\nמילים עכשיו.\u200f")]
    [InlineData("he", "שמע — כמה מילים עכשיו.", "\u2067שמע —\u2069\nכמה\nמילים עכשיו.\u200f")]
    [InlineData("he", "שמע / כמה מילים עכשיו.", "\u2067שמע /\u2069\nכמה\nמילים עכשיו.\u200f")]
    [InlineData("he", @"שמע \ כמה מילים עכשיו.", "\u2067שמע \\\u2069\nכמה\nמילים עכשיו.\u200f")]
    [InlineData("he", "שמע 1 / 2 עכשיו.", "שמע\n1 / 2\nעכשיו.\u200f")]
    [InlineData("ar", "قال ١ / ٢ هنا.", "قال\n١ \u200e/\u200e ٢\nهنا.\u200f")]
    [InlineData("he", "שמע ₪ 50 עכשיו.", "שמע\n₪ 50\nעכשיו.\u200f")]
    [InlineData("ar", "قال ١٢ ٪ هنا.", "قال\n\u2067١٢ ٪\u2069\nهنا.\u200f")]
    [InlineData("ar", "قال € ١٢ هنا.", "قال\n\u2066€ ١٢\u2069\nهنا.\u200f")]
    public void LineWrappingKeepsPunctuationAndNonbreakingSpaces(string target, string replacement, string expected)
    {
        const string label = "[SPEAKER_05] : ";
        var source = target == "en" ? new TranslationPair("French", "fr") : new TranslationPair("English", "en");
        var sourceText = target == "en" ? "Allons-y." : "Let's go.";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            TranslationPostProcessDictionary.Save(target,
                [new(source.Code, sourceText, "Allons-y maintenant ensemble.", new(replacement, [], null))], folder.FullName);
            var rules = TranslationPostProcessDictionary.Get(
                source, new TranslationPair(target, target), folder.FullName);
            Assert.NotNull(rules);
            var rule = rules.Match(label + sourceText, label + "Allons-y\nmaintenant\nensemble.");
            Assert.Equal(label + expected, rule?.Replacement);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("「はい。」", "「はい。」")]
    [InlineData("「はい。」次へ。", "「はい。」\n次へ。")]
    [InlineData("では「はい。」次へ。", "では\n「はい。」\n次へ。")]
    [InlineData("終わり。次へ。", "終わり。\n次へ。")]
    [InlineData("「𠮷。」次へ。", "「𠮷。」\n次へ。")]
    public void UnspacedJapaneseMatchesAcrossWrapsAndKeepsPunctuationWithThePhrase(string replacement, string expected)
    {
        const string label = "[SPEAKER_05] : ";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            TranslationPostProcessDictionary.Save("ja",
                [new("en", "Let's go.", "今日は一緒に行こう。", new(replacement, [], null))], folder.FullName);
            var rules = TranslationPostProcessDictionary.Get(
                new TranslationPair("English", "en"), new TranslationPair("Japanese", "ja"), folder.FullName);
            Assert.NotNull(rules);
            var rule = rules.Match(label + "Let's go.", label + "今日\nは一緒\nに行こう。");
            Assert.Equal(label + expected, rule?.Replacement);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("zh-hans", "zh-CN", "《春天》。", "《春天》。")]
    [InlineData("zh-hans", "zh-CN", "看《春天》，走吧。", "看\n《春天》，\n走吧。")]
    [InlineData("zh-hans", "zh-CN", "去吧，快点。", "去吧，\n快点。")]
    [InlineData("zh-hant", "zh-TW", "拿書、筆，走吧。", "拿書、\n筆，\n走吧。")]
    [InlineData("zh-hant", "zh-TW", "《春天》。出發。", "《春天》。\n出發。")]
    public void UnspacedChineseMatchesAcrossWrapsAndKeepsTitleMarksAndPunctuation(
        string language, string providerCode, string replacement, string expected)
    {
        const string label = "[SPEAKER_05] : ";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            TranslationPostProcessDictionary.Save(language,
                [new("en", "Let's go.", "今天我们一起走吧。", new(replacement, [], null))], folder.FullName);
            var rules = TranslationPostProcessDictionary.Get(
                new TranslationPair("English", "en"), new TranslationPair(language, providerCode, providerCode), folder.FullName);
            Assert.NotNull(rules);
            var rule = rules.Match(label + "Let's go.", label + "今天\n我们一\n起走吧。");
            Assert.Equal(label + expected, rule?.Replacement);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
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
