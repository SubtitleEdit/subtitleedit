using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.UiLogic.BatchConvert;
using Nikse.SubtitleEdit.UiLogic.Translate;

namespace UITests.Features.Tools.BatchConvert;

/// <summary>
/// Batch Convert can translate one file into several languages in one run (Reddit request):
/// each language starts from the untranslated text and gets its own output file, and the
/// steps after the translation use the target language's rules.
/// </summary>
public class BatchConverterMultipleTargetLanguagesTests
{
    private const string InputSrt = @"1
00:00:01,000 --> 00:00:03,000
Hello world.
";

    /// <summary>Prefixes the text with the target code, and fails for <see cref="FailFor"/>.</summary>
    private sealed class TaggingTranslator : IAutoTranslator
    {
        public string? FailFor { get; init; }
        public List<string> Calls { get; } = new();
        public string Name => "Tagging";
        public string Url => string.Empty;
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1000;
        public void Initialize() { }
        public List<TranslationPair> GetSupportedSourceLanguages() => new() { new TranslationPair("English", "en") };
        public List<TranslationPair> GetSupportedTargetLanguages() => new();

        public Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            Calls.Add(targetLanguageCode);
            if (FailFor == "*" || targetLanguageCode == FailFor)
            {
                throw new InvalidOperationException("engine down for " + targetLanguageCode);
            }

            return Task.FromResult($"[{targetLanguageCode}] {text}");
        }
    }

    private static async Task Run(string postFix, Func<DirectoryInfo, BatchConverter, Task> test)
    {
        var oldPostFix = Se.Settings.Tools.BatchConvert.LanguagePostFix;
        Se.Settings.Tools.BatchConvert.LanguagePostFix = postFix;
        var dir = Directory.CreateTempSubdirectory("se-batch-multi-target-test");
        try
        {
            await test(dir, new BatchConverter(null!, null!, null!));
        }
        finally
        {
            Se.Settings.Tools.BatchConvert.LanguagePostFix = oldPostFix;
            dir.Delete(recursive: true);
        }
    }

    private static BatchConvertConfig MakeConfig(IAutoTranslator translator, string target, params string[] extraTargets)
    {
        var config = new BatchConvertConfig
        {
            SaveInSourceFolder = true,
            Overwrite = false,
            TargetFormatName = SubRip.NameOfFormat,
        };
        config.AutoTranslate.IsActive = true;
        config.AutoTranslate.SourceLanguage = new TranslationPair("English", "en");
        config.AutoTranslate.TargetLanguage = new TranslationPair(target, target);
        config.AutoTranslate.ExtraTargetLanguages = extraTargets.Select(p => new TranslationPair(p, p)).ToList();
        config.AutoTranslate.Translator = translator;
        return config;
    }

    private static async Task<BatchConvertItem> ConvertFile(BatchConverter converter, DirectoryInfo dir, string name = "movie.srt")
    {
        var inputFile = Path.Combine(dir.FullName, name);
        await File.WriteAllTextAsync(inputFile, InputSrt, TestContext.Current.CancellationToken);
        var item = new BatchConvertItem(inputFile, new FileInfo(inputFile).Length, new SubRip().Name, Subtitle.Parse(inputFile));
        await converter.Convert(item, TestContext.Current.CancellationToken);
        return item;
    }

    private static string ReadText(DirectoryInfo dir, string fileName)
    {
        var subtitle = Subtitle.Parse(Path.Combine(dir.FullName, fileName));
        return subtitle.Paragraphs.Single().Text;
    }

    [Fact]
    public async Task Overwrite_TranslatedNamesCannotReplaceAnotherBatchInput()
    {
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            var config = MakeConfig(new TaggingTranslator(), "en");
            config.Overwrite = true;
            config.AutoTranslate.SourceLanguage = new TranslationPair("German", "de");
            var first = Path.Combine(dir.FullName, "movie.de.srt");
            var second = Path.Combine(dir.FullName, "movie.en.srt");
            await File.WriteAllTextAsync(second, InputSrt.Replace("Hello world.", "Second source."), TestContext.Current.CancellationToken);
            converter.Initialize(config, [first, second]);

            await ConvertFile(converter, dir, "movie.de.srt");
            Assert.Equal("Second source.", ReadText(dir, "movie.en.srt"));
            var item = new BatchConvertItem(second, new FileInfo(second).Length, new SubRip().Name, Subtitle.Parse(second));
            await converter.Convert(item, TestContext.Current.CancellationToken);

            Assert.Equal("Second source.", ReadText(dir, "movie.en.srt"));
            Assert.Equal("[en] Hello world.", ReadText(dir, "movie_2.en.srt"));
            Assert.Equal("[en] Second source.", ReadText(dir, "movie_3.en.srt"));
        });
    }

    [Fact]
    public async Task TaggedInput_UsesConfiguredCodesAndKeepsFlagsAfterCollision()
    {
        await Run(Se.Language.General.ThreeLetterLanguageCodeBibliographic, async (dir, converter) =>
        {
            converter.Initialize(MakeConfig(new TaggingTranslator(), "de", "fr"));
            var existing = Path.Combine(dir.FullName, "movie-ger.forced.srt");
            await File.WriteAllTextAsync(existing, "existing", TestContext.Current.CancellationToken);

            await ConvertFile(converter, dir, "movie-en.forced.srt");

            Assert.Equal("existing", await File.ReadAllTextAsync(existing, TestContext.Current.CancellationToken));
            Assert.Equal("[de] Hello world.", ReadText(dir, "movie_2-ger.forced.srt"));
            Assert.Equal("[fr] Hello world.", ReadText(dir, "movie-fre.forced.srt"));
        });
    }

    [Fact]
    public async Task SeveralTargets_EachTranslatedFromSource_IntoOwnFile_EvenWithNoLanguageCodeSetting()
    {
        await Run(Se.Language.General.NoLanguageCode, async (dir, converter) =>
        {
            converter.Initialize(MakeConfig(new TaggingTranslator(), "de", "fr", "da"));

            await ConvertFile(converter, dir);

            // "No language code" would name all three "movie.srt", "movie_2.srt", ... - with
            // several targets the language code is what tells them apart.
            Assert.Equal("[de] Hello world.", ReadText(dir, "movie.de.srt"));
            Assert.Equal("[fr] Hello world.", ReadText(dir, "movie.fr.srt"));
            Assert.Equal("[da] Hello world.", ReadText(dir, "movie.da.srt"));
            Assert.False(File.Exists(Path.Combine(dir.FullName, "movie_2.srt")));
        });
    }

    [Fact]
    public async Task OneTargetFails_OthersAreStillWritten_AndStatusNamesTheFailure()
    {
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            converter.Initialize(MakeConfig(new TaggingTranslator { FailFor = "fr" }, "de", "fr", "da"));

            var item = await ConvertFile(converter, dir);

            Assert.True(File.Exists(Path.Combine(dir.FullName, "movie.de.srt")));
            Assert.True(File.Exists(Path.Combine(dir.FullName, "movie.da.srt")));
            Assert.False(File.Exists(Path.Combine(dir.FullName, "movie.fr.srt")));
            Assert.Contains("fr", item.Status);
        });
    }

    [Fact]
    public async Task OneTargetSaveFails_StatusNamesTheFailure_NotConverted()
    {
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            // A folder where the Danish file should go makes that save fail - the save methods
            // catch it themselves, and the Swedish pass after it used to set "Converted".
            Directory.CreateDirectory(Path.Combine(dir.FullName, "movie.da.srt"));
            converter.Initialize(MakeConfig(new TaggingTranslator(), "da", "sv"));

            var item = await ConvertFile(converter, dir);

            Assert.Equal("[sv] Hello world.", ReadText(dir, "movie.sv.srt"));
            Assert.NotEqual(Se.Language.General.Converted, item.Status);
            Assert.True(BatchConverter.TryGetErrorStatusMessage(item.Status, out var message));
            Assert.StartsWith("da: ", message);
        });
    }

    [Fact]
    public void TryGetErrorStatusMessage_OnlyMatchesErrorStatus()
    {
        Assert.True(BatchConverter.TryGetErrorStatusMessage(string.Format(Se.Language.General.ErrorX, "disk full"), out var message));
        Assert.Equal("disk full", message);
        Assert.False(BatchConverter.TryGetErrorStatusMessage(Se.Language.General.Converted, out _));
        Assert.False(BatchConverter.TryGetErrorStatusMessage(null, out _));
    }

    [Fact]
    public async Task RegionalVariantsOfOneLanguage_GetFullCodes()
    {
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            // Both used to map to ".zh" - "movie.zh.srt" and "movie_2.zh.srt".
            converter.Initialize(MakeConfig(new TaggingTranslator(), "zh-CN", "zh-TW", "de"));

            await ConvertFile(converter, dir);

            Assert.Equal("[zh-CN] Hello world.", ReadText(dir, "movie.zh-CN.srt"));
            Assert.Equal("[zh-TW] Hello world.", ReadText(dir, "movie.zh-TW.srt"));
            Assert.Equal("[de] Hello world.", ReadText(dir, "movie.de.srt"));
            Assert.False(File.Exists(Path.Combine(dir.FullName, "movie_2.zh.srt")));
        });
    }

    [Fact]
    public async Task RegionalVariantsWithEnglishNameCodes_GetTheirIsoCodes()
    {
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            // LLM translators keep the English name in Code and the ISO code separately, so
            // the collision check must compare ISO codes or both variants become ".zh".
            var config = MakeConfig(new TaggingTranslator(), "de");
            config.AutoTranslate.TargetLanguage = new TranslationPair("Chinese (Simplified)", "Chinese (Simplified)", "zh-CN");
            config.AutoTranslate.ExtraTargetLanguages = new List<TranslationPair>
            {
                new("Chinese (Traditional)", "Chinese (Traditional)", "zh-Hant"),
                new("German", "German", "de"),
            };
            converter.Initialize(config);

            await ConvertFile(converter, dir);

            Assert.Equal("[Chinese (Simplified)] Hello world.", ReadText(dir, "movie.zh-CN.srt"));
            Assert.Equal("[Chinese (Traditional)] Hello world.", ReadText(dir, "movie.zh-Hant.srt"));
            Assert.Equal("[German] Hello world.", ReadText(dir, "movie.de.srt"));
            Assert.Empty(Directory.GetFiles(dir.FullName, "*_2*"));
        });
    }

    [Fact]
    public async Task SingleRegionalTarget_KeepsShortCode()
    {
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            converter.Initialize(MakeConfig(new TaggingTranslator(), "pt-BR"));

            await ConvertFile(converter, dir);

            Assert.Equal("[pt-BR] Hello world.", ReadText(dir, "movie.pt.srt"));
        });
    }

    [Theory]
    [InlineData(".{three-letter-country-code}", "movie.deu.srt", "movie.fra.srt")]
    [InlineData(".forced", "movie.forced.de.srt", "movie.forced.fr.srt")]
    public async Task TransportStreamTrackTemplate_UsesTargetLanguage(string template, string expectedDe, string expectedFr)
    {
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            // A track named by the file name ending template ("movie.eng") used to keep the
            // source token and skip the post fix: "movie.eng.srt", "movie.eng_2.srt".
            converter.Initialize(MakeConfig(new TaggingTranslator(), "de", "fr"));
            var inputFile = Path.Combine(dir.FullName, "movie.srt");
            await File.WriteAllTextAsync(inputFile, InputSrt, TestContext.Current.CancellationToken);
            var item = new BatchConvertItem(inputFile, new FileInfo(inputFile).Length, new SubRip().Name, Subtitle.Parse(inputFile))
            {
                LanguageCode = "eng",
                OutputFileName = "movie" + TransportStreamFileNameEnding.Format(template, "eng", 0) + ".ts",
                OutputFileNameIncludesLanguage = true,
                OutputFileNameEndingTemplate = template,
                OutputFileNameTrackId = 0,
            };

            await converter.Convert(item, TestContext.Current.CancellationToken);

            Assert.Equal("[de] Hello world.", ReadText(dir, expectedDe));
            Assert.Equal("[fr] Hello world.", ReadText(dir, expectedFr));
            Assert.Empty(Directory.GetFiles(dir.FullName, "*_2*"));
        });
    }

    [Fact]
    public async Task AllTargetsFail_Throws()
    {
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            converter.Initialize(MakeConfig(new TaggingTranslator { FailFor = "*" }, "de", "fr"));

            await Assert.ThrowsAnyAsync<Exception>(() => ConvertFile(converter, dir));
        });
    }

    [Fact]
    public void ExtraTargets_SkipDuplicatesAndSourceLanguage()
    {
        var config = MakeConfig(new TaggingTranslator(), "de", "de", "en", "fr", "FR");
        var codes = config.AutoTranslate.GetTargetLanguages().Select(p => p.Code).ToList();

        Assert.Equal(new[] { "de", "fr" }, codes);
    }

    [Fact]
    public async Task FilteredFirstTarget_NoLanguageCodeOverwrite_PreservesSource()
    {
        await Run(Se.Language.General.NoLanguageCode, async (dir, converter) =>
        {
            var config = MakeConfig(new TaggingTranslator(), "en", "fr");
            config.Overwrite = true;
            converter.Initialize(config, [Path.Combine(dir.FullName, "movie.srt")]);

            await ConvertFile(converter, dir);

            Assert.Equal("Hello world.", ReadText(dir, "movie.srt"));
            Assert.Equal("[fr] Hello world.", ReadText(dir, "movie.fr.srt"));
        });
    }

    [Fact]
    public async Task SingleTarget_NoLanguageCodeOverwrite_StillTranslatesInPlace()
    {
        await Run(Se.Language.General.NoLanguageCode, async (dir, converter) =>
        {
            var config = MakeConfig(new TaggingTranslator(), "fr");
            config.Overwrite = true;
            converter.Initialize(config, [Path.Combine(dir.FullName, "movie.srt")]);

            await ConvertFile(converter, dir);

            Assert.Equal("[fr] Hello world.", ReadText(dir, "movie.srt"));
            Assert.Single(dir.GetFiles());
        });
    }

    [Fact]
    public async Task FirstTargetMatchesSource_OnlyTranslatesRemainingLanguage()
    {
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            var translator = new TaggingTranslator();
            converter.Initialize(MakeConfig(translator, "EN", "fr", "FR"));

            await ConvertFile(converter, dir);

            Assert.Equal(new[] { "fr" }, translator.Calls);
            Assert.Equal("[fr] Hello world.", ReadText(dir, "movie.fr.srt"));
            Assert.Equal(2, dir.GetFiles().Length);
        });
    }

    [Fact]
    public async Task AllTargetsMatchSource_NoCallsOrOutput()
    {
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            var translator = new TaggingTranslator();
            converter.Initialize(MakeConfig(translator, "en"));

            await ConvertFile(converter, dir);

            Assert.Empty(translator.Calls);
            Assert.Single(dir.GetFiles());
            Assert.Equal("Hello world.", ReadText(dir, "movie.srt"));
        });
    }

    [Fact]
    public async Task SingleTarget_UnchangedNaming()
    {
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            var translator = new TaggingTranslator();
            converter.Initialize(MakeConfig(translator, "de"));

            await ConvertFile(converter, dir);

            Assert.Equal("[de] Hello world.", ReadText(dir, "movie.de.srt"));
            Assert.Equal(new[] { "de" }, translator.Calls.Distinct());
        });
    }

    [Fact]
    public async Task AfterTranslation_LanguageIsTheTarget()
    {
        // Casing, auto balance, remove text for HI, fix common errors etc. run after the
        // translation and used the detected source language ("en") for translated text.
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            converter.Initialize(MakeConfig(new TaggingTranslator(), "ar"));

            await ConvertFile(converter, dir);

            Assert.Equal("ar", converter.Language);
        });
    }

    [Theory]
    [InlineData("de", "de")]
    [InlineData("pt-BR", "pt")]
    [InlineData("zho_Hans", "zh")]
    [InlineData("deu", "de")]
    [InlineData("", null)]
    [InlineData("Klingonese", null)]
    public void GetTwoLetterLanguageCode_MapsTranslatorCodes(string code, string? expected)
    {
        Assert.Equal(expected, BatchConverter.GetTwoLetterLanguageCode(code));
    }

    [Fact]
    public async Task LongTranslation_RebudgetsCounterWithoutReplacingExistingOutput()
    {
        await Run(Se.Language.General.TwoLetterLanguageCode, async (dir, converter) =>
        {
            var config = MakeConfig(new TaggingTranslator(), "id");
            config.Overwrite = true;
            converter.Initialize(config);
            var stem = new string('a', 248);
            var existing = Path.Combine(dir.FullName, stem + ".id.srt");
            File.WriteAllText(existing, "keep");

            await ConvertFile(converter, dir, stem + "x.srt");
            await ConvertFile(converter, dir, stem + "y.srt");

            Assert.Equal("keep", File.ReadAllText(existing));
            Assert.Equal("[id] Hello world.", ReadText(dir, stem[..246] + "_2.id.srt"));
            Assert.Equal("[id] Hello world.", ReadText(dir, stem[..246] + "_3.id.srt"));
        });
    }
}
