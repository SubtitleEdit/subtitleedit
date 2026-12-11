using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.LlamaCpp;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;
using SeConv.Core;
using Xunit;

namespace SeConvTests.Core;

// The llamacpp tests plant a fake install in AppContext.BaseDirectory/llama.cpp - the first
// (highest-priority) probe candidate - so resolution never depends on a real Subtitle Edit
// install or a llama-server on PATH. Static server-manager overrides are reset on dispose.
public class AutoTranslateRunnerTest : IDisposable
{
    private readonly string _fakeLlamaFolder = Path.Combine(AppContext.BaseDirectory, "llama.cpp");

    private readonly string _defaultLlamaCppPrompt = Configuration.Settings.Tools.LlamaCppPrompt;
    private readonly string _defaultOllamaPrompt = Configuration.Settings.Tools.OllamaPrompt;
    private readonly string _defaultLmStudioPrompt = Configuration.Settings.Tools.LmStudioPrompt;
    private readonly string _defaultOpenAiCompatibleUrl = Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl;
    private readonly string _defaultOpenAiCompatiblePrompt = Configuration.Settings.Tools.OpenAiCompatibleTranslatePrompt;
    private readonly string _defaultOpenAiCompatibleApiKey = Configuration.Settings.Tools.OpenAiCompatibleTranslateApiKey;
    private readonly string _defaultOpenAiCompatibleModel = Configuration.Settings.Tools.OpenAiCompatibleTranslateModel;
    private readonly string _defaultDeepLUrl = Configuration.Settings.Tools.AutoTranslateDeepLUrl;
    private readonly string _defaultDeepLApiKey = Configuration.Settings.Tools.AutoTranslateDeepLApiKey;

    public AutoTranslateRunnerTest()
    {
        LlamaCppServerManager.FolderOverride = null;
        LlamaCppServerManager.ExecutableOverride = null;
    }

    public void Dispose()
    {
        LlamaCppServerManager.FolderOverride = null;
        LlamaCppServerManager.ExecutableOverride = null;

        // The prompt settings are process-wide; put them back for the next test.
        Configuration.Settings.Tools.LlamaCppPrompt = _defaultLlamaCppPrompt;
        Configuration.Settings.Tools.LlamaCppModelPrompt = string.Empty;
        Configuration.Settings.Tools.OllamaPrompt = _defaultOllamaPrompt;
        Configuration.Settings.Tools.LmStudioPrompt = _defaultLmStudioPrompt;
        Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl = _defaultOpenAiCompatibleUrl;
        Configuration.Settings.Tools.OpenAiCompatibleTranslatePrompt = _defaultOpenAiCompatiblePrompt;
        Configuration.Settings.Tools.OpenAiCompatibleTranslateApiKey = _defaultOpenAiCompatibleApiKey;
        Configuration.Settings.Tools.OpenAiCompatibleTranslateModel = _defaultOpenAiCompatibleModel;
        Configuration.Settings.Tools.AutoTranslateDeepLUrl = _defaultDeepLUrl;
        Configuration.Settings.Tools.AutoTranslateDeepLApiKey = _defaultDeepLApiKey;
        Configuration.Settings.Tools.LlamaCppApiKey = string.Empty;
        Configuration.Settings.Tools.OllamaApiKey = string.Empty;
        Configuration.Settings.Tools.LmStudioApiKey = string.Empty;
        if (Directory.Exists(_fakeLlamaFolder))
            Directory.Delete(_fakeLlamaFolder, recursive: true);
    }

    private static ConversionOptions MakeOptions(string engine = "llamacpp", string? url = null, string? model = null, string to = "de", string? prompt = null, string? apiKey = null,
        int? batchSize = null, int? history = null, string? synopsis = null, string? glossary = null, string? formality = null, bool? keepLineBreaks = null, string? requestJson = null, SeLlamaCppAdvanced? advanced = null)
    {
        return new ConversionOptions
        {
            Patterns = ["in.srt"],
            Format = "subrip",
            TranslateTo = to,
            TranslateEngine = engine,
            TranslateUrl = url,
            TranslateModel = model,
            TranslatePrompt = prompt,
            TranslateApiKey = apiKey,
            TranslateBatchSize = batchSize,
            TranslateHistory = history,
            TranslateSynopsis = synopsis,
            TranslateGlossary = glossary,
            TranslateFormality = formality,
            TranslateKeepLineBreaks = keepLineBreaks,
            TranslateRequestJson = requestJson,
            TranslateAdvancedSettings = advanced,
            Quiet = true,
        };
    }

    private void PlantFakeInstall(params string[] modelFileNames)
    {
        Directory.CreateDirectory(_fakeLlamaFolder);
        var exeName = OperatingSystem.IsWindows() ? "llama-server.exe" : "llama-server";
        File.WriteAllText(Path.Combine(_fakeLlamaFolder, exeName), "fake");

        var models = Path.Combine(_fakeLlamaFolder, "models");
        Directory.CreateDirectory(models);
        foreach (var name in modelFileNames)
        {
            // IsModelInstalled requires > 10 MB; a sparse file keeps this fast.
            using var fs = File.Create(Path.Combine(models, name));
            fs.SetLength(11_000_000);
        }
    }

    [Fact]
    public void Create_UnsupportedEngine_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AutoTranslateRunner.Create(MakeOptions(engine: "bing")));
        Assert.Contains("not supported", ex.Message);
        Assert.Contains("llamacpp", ex.Message);
    }

    [Fact]
    public void Create_Ollama_AppliesUrlAndModel()
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "ollama", url: "http://myhost:11434/api/generate", model: "gemma2"));

        Assert.NotNull(runner);
        Assert.Equal("http://myhost:11434/api/generate", Configuration.Settings.Tools.OllamaApiUrl);
        Assert.Equal("gemma2", Configuration.Settings.Tools.OllamaModel);
    }

    [Fact]
    public void Create_LmStudio_DefaultsUrl()
    {
        AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio"));

        Assert.Equal("http://localhost:1234/v1/chat/completions", Configuration.Settings.Tools.LmStudioApiUrl);
    }

    [Theory]
    [InlineData("http://myhost:8080", "http://myhost:8080/v1/chat/completions")]
    [InlineData("http://myhost:8080/", "http://myhost:8080/v1/chat/completions")]
    [InlineData("http://myhost:8080/v1/chat/completions", "http://myhost:8080/v1/chat/completions")]
    public void Create_LlamaCppWithUrl_CompletesEndpoint(string url, string expected)
    {
        AutoTranslateRunner.Create(MakeOptions(url: url));

        Assert.Equal(expected, Configuration.Settings.Tools.LlamaCppApiUrl);
    }

    [Fact]
    public void Create_LlamaCppLocal_NoInstall_ThrowsWithInstructions()
    {
        // No fake install planted; guard against a real llama-server on the test machine's
        // PATH or in the user's SE data folder making this env-dependent - if one exists,
        // Create legitimately succeeds, so only assert the error when it throws.
        try
        {
            AutoTranslateRunner.Create(MakeOptions());
        }
        catch (InvalidOperationException ex)
        {
            Assert.True(
                ex.Message.Contains("llama-server not found") || ex.Message.Contains("No llama.cpp translate model"),
                $"Unexpected message: {ex.Message}");
        }
    }

    [Fact]
    public void Create_LlamaCppLocal_PicksFirstInstalledCuratedModel()
    {
        PlantFakeInstall("translategemma-4b_Q5_K_M.gguf");

        var runner = AutoTranslateRunner.Create(MakeOptions());

        Assert.NotNull(runner.LlamaCppModel);
        Assert.Equal("translategemma-4b_Q5_K_M.gguf", runner.LlamaCppModel!.FileName);
        // Curated TranslateGemma entries carry the gemma chat-template override.
        Assert.Equal("gemma", runner.LlamaCppModel.ChatTemplate);
        Assert.True(runner.LlamaCppModel.NoJinja);
    }

    [Fact]
    public void Create_LlamaCppLocal_CustomModelByName()
    {
        PlantFakeInstall("my-own-model.gguf");

        var runner = AutoTranslateRunner.Create(MakeOptions(model: "my-own-model"));

        Assert.NotNull(runner.LlamaCppModel);
        Assert.Equal("my-own-model.gguf", runner.LlamaCppModel!.FileName);
        // Unknown family: leave the embedded template alone.
        Assert.Null(runner.LlamaCppModel.ChatTemplate);
        Assert.False(runner.LlamaCppModel.NoJinja);
    }

    [Fact]
    public void Create_LlamaCppLocal_ModelByFullPath_InheritsCuratedTemplateFlags()
    {
        PlantFakeInstall();
        var path = Path.Combine(_fakeLlamaFolder, "models", "Qwen_Qwen3-8B-Q4_K_M.gguf");
        using (var fs = File.Create(path))
        {
            fs.SetLength(11_000_000);
        }

        var runner = AutoTranslateRunner.Create(MakeOptions(model: path));

        Assert.NotNull(runner.LlamaCppModel);
        Assert.Equal(path, runner.LlamaCppModel!.FileName);
        Assert.Null(runner.LlamaCppModel.ChatTemplate);
        Assert.False(runner.LlamaCppModel.NoJinja);
        Assert.True(runner.LlamaCppModel.NoThinking);
    }

    // A TranslateGemma size/quant we do not curate (issue #12440 asked for the 27B). Whether it is
    // dropped into the models folder or passed as a full path, it still needs gemma + --no-jinja:
    // TranslateGemma's embedded Jinja template is non-standard, so serving it unflagged is broken.
    [Fact]
    public void Create_LlamaCppLocal_UncuratedTranslateGemmaByName_GetsGemmaTemplate()
    {
        PlantFakeInstall("translategemma-27b-it.Q4_K_M.gguf");

        var runner = AutoTranslateRunner.Create(MakeOptions(model: "translategemma-27b-it.Q4_K_M"));

        Assert.NotNull(runner.LlamaCppModel);
        Assert.Equal("translategemma-27b-it.Q4_K_M.gguf", runner.LlamaCppModel!.FileName);
        Assert.Equal("gemma", runner.LlamaCppModel.ChatTemplate);
        Assert.True(runner.LlamaCppModel.NoJinja);
    }

    [Fact]
    public void Create_LlamaCppLocal_UncuratedTranslateGemmaByFullPath_GetsGemmaTemplate()
    {
        PlantFakeInstall();
        var path = Path.Combine(_fakeLlamaFolder, "models", "translategemma-27b-it.Q5_K_M.gguf");
        using (var fs = File.Create(path))
        {
            fs.SetLength(11_000_000);
        }

        var runner = AutoTranslateRunner.Create(MakeOptions(model: path));

        Assert.NotNull(runner.LlamaCppModel);
        Assert.Equal("gemma", runner.LlamaCppModel!.ChatTemplate);
        Assert.True(runner.LlamaCppModel.NoJinja);
    }

    [Theory]
    [InlineData("translategemma-4b_Q5_K_M.gguf", "gemma", true, false)]   // curated: exact match
    [InlineData("translategemma-27b-it.Q4_K_M.gguf", "gemma", true, false)] // uncurated: inferred
    [InlineData("google_gemma-3-27b-it-Q4_K_M.gguf", "gemma", true, false)]
    [InlineData("Qwen_Qwen3.5-32B-Q4_K_M.gguf", null, false, true)]
    [InlineData("aya-expanse-8b-Q4_K_M.gguf", null, false, false)]        // curated: embedded template
    [InlineData("Meta-Llama-3.1-70B-Instruct-Q4_K_M.gguf", null, false, false)]
    [InlineData("some-unknown-model.gguf", null, false, false)]
    // Gemma 4 keeps its embedded template but must not think - both spellings of the family, and
    // both the curated entry and a self-supplied quant (e.g. a fine-tune) we do not list.
    [InlineData("google_gemma-4-E4B-it-Q4_K_M.gguf", null, false, true)]  // curated
    [InlineData("gemma-4-27B-it-Q4_K_M.gguf", null, false, true)]         // uncurated size
    [InlineData("translate_gemma4_sub-E4B-Q4_K_XL.gguf", null, false, true)]
    // "translategemma-4b" is TranslateGemma at 4B, not Gemma 4 - it still needs the gemma template.
    [InlineData("translategemma-4b_Q6_K.gguf", "gemma", true, false)]
    // TranslatePsy-AfriSLM is a Qwen 3.5 fine-tune that thinks by default, without "qwen" in the
    // file name - the curated 4B and the smaller sizes we do not list.
    [InlineData("TranslatePsy-AfriSLM-4B-Q4_K_M-imat.gguf", null, false, true)] // curated
    [InlineData("TranslatePsy-AfriSLM-2B-Q8_0-imat.gguf", null, false, true)]   // uncurated size
    // Index-Translate is a Qwen 3.5 fine-tune too, again without "qwen" in the file name.
    [InlineData("Index-Translate-2B.Q8_0.gguf", null, false, true)]             // curated
    [InlineData("Index-Translate-2B.Q4_K_M.gguf", null, false, true)]           // uncurated quant
    // Index-Nailong (#16856) is from the same family.
    [InlineData("Index-Nailong-9B.Q4_K_M.gguf", null, false, true)]             // curated
    [InlineData("Index-Nailong-9B.Q8_0.gguf", null, false, true)]               // uncurated quant
    public void InferChatTemplate_PicksFlagsByFamily(string fileName, string? expectedTemplate, bool expectedNoJinja, bool expectedNoThinking)
    {
        var (chatTemplate, noJinja, noThinking) = LlamaCppServerManager.InferChatTemplate(fileName);

        Assert.Equal(expectedTemplate, chatTemplate);
        Assert.Equal(expectedNoJinja, noJinja);
        Assert.Equal(expectedNoThinking, noThinking);
    }

    [Fact]
    public void Create_LlamaCppLocal_UnknownModelName_Throws()
    {
        PlantFakeInstall("translategemma-4b_Q5_K_M.gguf");

        var ex = Assert.Throws<InvalidOperationException>(() => AutoTranslateRunner.Create(MakeOptions(model: "no-such-model")));
        Assert.Contains("not found", ex.Message);
    }

    [Theory]
    [InlineData(null, "llamacpp")]
    [InlineData("", "llamacpp")]
    [InlineData("llama.cpp", "llamacpp")]
    [InlineData("LlamaCpp", "llamacpp")]
    [InlineData("ollama", "ollama")]
    [InlineData("llama-advanced", "llamacpp-advanced")]
    [InlineData("LLAMA.CPP-ADVANCED", "llamacpp-advanced")]
    public void NormalizeEngine_ResolvesAliasesAndDefault(string? engine, string expected)
    {
        Assert.Equal(expected, AutoTranslateRunner.NormalizeEngine(engine));
    }

    // ConvertCommand validates --translate-engine with IsSupportedEngine, so the aliases are
    // accepted at the command level too (the raw value used to be checked against the list).
    [Theory]
    [InlineData("llama-advanced", true)]
    [InlineData("llama.cpp-advanced", true)]
    [InlineData("llama", true)]
    [InlineData("llama.cpp", true)]
    [InlineData(" LLAMACPP-ADVANCED ", true)]
    [InlineData("bing", false)]
    public void IsSupportedEngine_ResolvesAliasesBeforeChecking(string engine, bool expected)
    {
        Assert.Equal(expected, AutoTranslateRunner.IsSupportedEngine(engine));
    }

    [Theory]
    [InlineData(null, true)] // default engine is llamacpp
    [InlineData("llama.cpp", true)]
    [InlineData("ollama", true)]
    [InlineData("lmstudio", true)]
    [InlineData("openai-compatible", true)]
    [InlineData("libretranslate", false)]
    [InlineData("deepl", false)]
    [InlineData("nllb-serve", false)]
    [InlineData("nllb-api", false)]
    [InlineData("llamacpp-advanced", true)]
    [InlineData("ollama-advanced", true)]
    [InlineData("lmstudio-advanced", true)]
    [InlineData("openai-compatible-advanced", true)]
    public void SupportsPrompt_OnlyForLlmEngines(string? engine, bool expected)
    {
        Assert.Equal(expected, AutoTranslateRunner.SupportsPrompt(engine));
    }

    [Fact]
    public void ReadPromptOption_NotGiven_ReturnsNull()
    {
        Assert.Null(AutoTranslateRunner.ReadPromptOption(null));
    }

    [Fact]
    public void ReadPromptOption_InlineText_UnescapesLineBreaks()
    {
        var prompt = AutoTranslateRunner.ReadPromptOption("Translate this from {0} to {1}:\\n{0}: {2}\\n{1}:");

        Assert.Equal("Translate this from {0} to {1}:\n{0}: {2}\n{1}:", prompt);
    }

    [Fact]
    public void ReadPromptOption_KeepsUnknownEscapesAndBackslashes()
    {
        Assert.Equal("keep \\d and \\ here", AutoTranslateRunner.ReadPromptOption("keep \\d and \\\\ here"));
    }

    [Fact]
    public void ReadPromptOption_Empty_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AutoTranslateRunner.ReadPromptOption("   "));
        Assert.Contains("empty", ex.Message);
    }

    [Fact]
    public void ReadPromptOption_File_IsReadFromDisk()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".txt");
        File.WriteAllText(path, "Translate this from {0} to {1}:\n{0}: {2}\n{1}:\n");
        try
        {
            Assert.Equal("Translate this from {0} to {1}:\n{0}: {2}\n{1}:", AutoTranslateRunner.ReadPromptOption(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // A path-shaped value is a path even when it does not exist - saying so beats sending
    // "prompts/mine.tmpl" to the model as the prompt, which would silently translate a whole
    // batch under a garbage instruction.
    [Theory]
    [InlineData("no-such-prompt.txt")]      // prompt-file extension
    [InlineData("prompts/mine.tmpl")]       // any extension, no spaces
    [InlineData("./missing")]               // no extension at all
    [InlineData("my prompts/milmmt.txt")]   // spaces in the path, prompt-file extension
    public void ReadPromptOption_MissingPromptFile_Throws(string value)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AutoTranslateRunner.ReadPromptOption(value));
        Assert.Contains("not found", ex.Message);
    }

    // ... while anything sentence-shaped stays inline text, placeholders included.
    [Theory]
    [InlineData("Translate from {0} to {1}:")]
    [InlineData("{0}->{1}:")]                       // terse, no spaces, but has placeholders
    [InlineData("Translate this. Keep line breaks.")]
    public void ReadPromptOption_SentenceShapedValue_StaysInline(string value)
    {
        Assert.Equal(value, AutoTranslateRunner.ReadPromptOption(value));
    }

    [Fact]
    public void ReadPromptOption_ExistingFile_WinsOverAnyShape()
    {
        // No extension and no spaces, but it exists - read it.
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName().Replace(".", string.Empty));
        File.WriteAllText(path, "Translate from {0} to {1}:");
        try
        {
            Assert.Equal("Translate from {0} to {1}:", AutoTranslateRunner.ReadPromptOption(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ReadPromptOption_HugeFile_Throws()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".txt");
        using (var fs = File.Create(path))
        {
            fs.SetLength(300 * 1024); // e.g. --translate-prompt pointed at a data file by mistake
        }

        try
        {
            var ex = Assert.Throws<InvalidOperationException>(() => AutoTranslateRunner.ReadPromptOption(path));
            Assert.Contains("too large", ex.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Create_Ollama_AppliesPrompt()
    {
        AutoTranslateRunner.Create(MakeOptions(engine: "ollama", prompt: "Translate {0} to {1} like a pirate:"));

        Assert.Equal("Translate {0} to {1} like a pirate:", Configuration.Settings.Tools.OllamaPrompt);
    }

    [Fact]
    public void Create_LmStudio_AppliesPrompt()
    {
        AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio", prompt: "Translate {0} to {1} like a pirate:"));

        Assert.Equal("Translate {0} to {1} like a pirate:", Configuration.Settings.Tools.LmStudioPrompt);
    }

    [Fact]
    public void Create_OpenAiCompatible_AppliesUrlKeyModelAndPrompt()
    {
        AutoTranslateRunner.Create(MakeOptions(engine: "openai-compatible", url: "https://api.example.com/v1", model: " my-model ", prompt: "Translate {0} to {1}:", apiKey: "sk-test"));

        Assert.Equal("https://api.example.com/v1", Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl);
        Assert.Equal("sk-test", Configuration.Settings.Tools.OpenAiCompatibleTranslateApiKey);
        Assert.Equal("my-model", Configuration.Settings.Tools.OpenAiCompatibleTranslateModel);
        Assert.Equal("Translate {0} to {1}:", Configuration.Settings.Tools.OpenAiCompatibleTranslatePrompt);
    }

    [Fact]
    public void Create_DeepL_AppliesUrlAndKey()
    {
        AutoTranslateRunner.Create(MakeOptions(engine: "deepl", url: "https://api.deepl.com/", apiKey: "abc"));

        Assert.Equal("https://api.deepl.com/", Configuration.Settings.Tools.AutoTranslateDeepLUrl);
        Assert.Equal("abc", Configuration.Settings.Tools.AutoTranslateDeepLApiKey);
    }

    [Fact]
    public void Create_DeepL_NoApiKey_Throws()
    {
        Configuration.Settings.Tools.AutoTranslateDeepLApiKey = string.Empty;

        var ex = Assert.Throws<InvalidOperationException>(() => AutoTranslateRunner.Create(MakeOptions(engine: "deepl")));

        Assert.Contains("--translate-api-key", ex.Message);
    }

    [Fact]
    public void Create_ApiKeyWithEngineThatHasNone_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => AutoTranslateRunner.Create(MakeOptions(engine: "libretranslate", apiKey: "abc")));

        Assert.Contains("--translate-api-key is not supported", ex.Message);
    }

    [Fact]
    public void Create_LocalEngines_ApplyApiKey()
    {
        AutoTranslateRunner.Create(MakeOptions(engine: "llamacpp", url: "http://myhost:8080", apiKey: " llama-key "));
        AutoTranslateRunner.Create(MakeOptions(engine: "ollama", apiKey: "ollama-key"));
        AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio", apiKey: "lm-key"));

        Assert.Equal("llama-key", Configuration.Settings.Tools.LlamaCppApiKey);
        Assert.Equal("ollama-key", Configuration.Settings.Tools.OllamaApiKey);
        Assert.Equal("lm-key", Configuration.Settings.Tools.LmStudioApiKey);
    }

    [Theory]
    [InlineData("llamacpp-advanced", "http://myhost:8080", null)]
    [InlineData("ollama-advanced", null, "gemma4")]
    [InlineData("lmstudio-advanced", null, null)]
    [InlineData("openai-compatible-advanced", null, null)]
    public void Create_AdvancedEngines_PassApiKeyToTheEngine(string engineName, string? url, string? model)
    {
        var withKey = AutoTranslateRunner.Create(MakeOptions(engine: engineName, url: url, model: model, apiKey: "abc"));
        var withoutKey = AutoTranslateRunner.Create(MakeOptions(engine: engineName, url: url, model: model));

        Assert.Equal("abc", Assert.IsType<AdvancedTranslateEngine>(withKey.Translator).ApiKey);
        Assert.Null(Assert.IsType<AdvancedTranslateEngine>(withoutKey.Translator).ApiKey);
    }

    [Theory]
    [InlineData("llamacpp")]
    [InlineData("llamacpp-advanced")]
    public void Create_LlamaCppLocal_ApiKeyWithoutUrl_Throws(string engineName)
    {
        // seconv would start the llama-server itself, and that server takes no key.
        var ex = Assert.Throws<InvalidOperationException>(
            () => AutoTranslateRunner.Create(MakeOptions(engine: engineName, apiKey: "abc")));

        Assert.Contains("--translate-api-key needs --translate-url", ex.Message);
    }

    [Fact]
    public void Create_LlamaCppRemote_AppliesPrompt()
    {
        AutoTranslateRunner.Create(MakeOptions(url: "http://myhost:8080", prompt: "Translate {0} to {1}:"));

        Assert.Equal("Translate {0} to {1}:", Configuration.Settings.Tools.LlamaCppPrompt);
        Assert.Equal("Translate {0} to {1}:", Configuration.Settings.Tools.LlamaCppModelPrompt);
    }

    // LlamaCppTranslate prefers the per-model template over the plain prompt, and the curated
    // template is re-applied before every file - so an explicit --translate-prompt has to win
    // there too, or it would silently do nothing for exactly the models people run headless.
    [Fact]
    public void ApplyPromptSettings_CustomPrompt_BeatsCuratedModelTemplate()
    {
        PlantFakeInstall("MiLMMT-46-4B-v1.0.Q4_K_M.gguf");

        var runner = AutoTranslateRunner.Create(MakeOptions(prompt: "Translate {0} to {1}:"));
        Assert.NotNull(runner.LlamaCppModel);
        Assert.False(string.IsNullOrEmpty(runner.LlamaCppModel!.PromptTemplate));

        runner.ApplyPromptSettings(); // what TranslateAsync does before each file

        Assert.Equal("Translate {0} to {1}:", Configuration.Settings.Tools.LlamaCppModelPrompt);
        Assert.Equal("Translate {0} to {1}:", Configuration.Settings.Tools.LlamaCppPrompt);
        // The model's sampling recommendations still apply - only the prompt is overridden.
        Assert.Equal(0, Configuration.Settings.Tools.LlamaCppModelTemperature);
    }

    [Fact]
    public void ApplyPromptSettings_NoCustomPrompt_KeepsCuratedModelTemplate()
    {
        PlantFakeInstall("MiLMMT-46-4B-v1.0.Q4_K_M.gguf");

        var runner = AutoTranslateRunner.Create(MakeOptions());
        runner.ApplyPromptSettings();

        Assert.Equal(runner.LlamaCppModel!.PromptTemplate, Configuration.Settings.Tools.LlamaCppModelPrompt);
    }

    [Fact]
    public void Create_PromptWithEngineThatHasNone_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => AutoTranslateRunner.Create(MakeOptions(engine: "libretranslate", prompt: "Translate {0} to {1}:")));

        Assert.Contains("--translate-prompt is not supported", ex.Message);
        Assert.Contains("llamacpp, ollama, lmstudio", ex.Message);
    }

    [Fact]
    public void ResolveLanguage_MatchesCodeAndName_CaseInsensitive()
    {
        var languages = new OllamaTranslate().GetSupportedTargetLanguages();

        Assert.Equal("de", AutoTranslateRunner.ResolveLanguage(languages, "de", "target").TwoLetterIsoLanguageName);
        Assert.Equal("de", AutoTranslateRunner.ResolveLanguage(languages, "german", "target").TwoLetterIsoLanguageName);
        Assert.Throws<InvalidOperationException>(() => AutoTranslateRunner.ResolveLanguage(languages, "klingon", "target"));
    }

    // The LLM engines' shared list keeps the English name as the pair's Code (their prompts
    // want the name), so the output suffix has to come from TwoLetterIsoLanguageName; the
    // other engines keep their own codes (NLLB's "deu_Latn" stays as it is).
    [Theory]
    [InlineData("lmstudio", "de", "de")]
    [InlineData("lmstudio", "German", "de")]
    [InlineData("lmstudio", "zh-CN", "zh-CN")]
    [InlineData("nllb-serve", "de", "deu_Latn")]
    public void TargetLanguageCode_IsTheEngineCode_NotTheEnglishName(string engine, string to, string expected)
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: engine, to: to));

        Assert.Equal(expected, runner.TargetLanguageCode);
    }

    // The OpenAI-style ".../v1" base (no trailing slash) used to fail the old "/v1/" check
    // and come out as ".../v1/v1/chat/completions".
    [Theory]
    [InlineData("http://localhost:8080", "http://localhost:8080/v1/chat/completions")]
    [InlineData("localhost:8080", "http://localhost:8080/v1/chat/completions")]
    [InlineData("192.168.1.10:8000/v1", "http://192.168.1.10:8000/v1/chat/completions")]
    [InlineData("http://localhost:8080/", "http://localhost:8080/v1/chat/completions")]
    [InlineData("http://localhost:8080/v1", "http://localhost:8080/v1/chat/completions")]
    [InlineData("http://localhost:8080/v1/", "http://localhost:8080/v1/chat/completions")]
    [InlineData("http://localhost:8080/v1/chat/completions", "http://localhost:8080/v1/chat/completions")]
    [InlineData("http://localhost:8080/V1/Chat/Completions", "http://localhost:8080/V1/Chat/Completions")]
    public void CompleteChatCompletionsUrl_CompletesWithoutDoublingV1(string input, string expected)
    {
        Assert.Equal(expected, AutoTranslateRunner.CompleteChatCompletionsUrl(input));
    }

    // --- the advanced engines (#16373): libuilogic's batch/context loop driven from the command line ---

    [Fact]
    public void Create_LlamaCppAdvancedWithUrl_BuildsSettingsFromOptions()
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "llamacpp-advanced", url: "http://myhost:8080",
            prompt: "Translate from {0} to {1}, keep it short.", batchSize: 5, history: 2,
            synopsis: "A crime drama.", glossary: "the Chief = der Chef\\nthe office = das Büro", formality: "Informal"));

        var engine = Assert.IsType<AdvancedTranslateEngine>(runner.Translator);
        Assert.Equal("http://myhost:8080/v1/chat/completions", engine.ApiUrl);
        Assert.Null(engine.Model); // llama-server serves the single model it was started with
        var settings = runner.AdvancedSettings;
        Assert.NotNull(settings);
        Assert.Same(settings, engine.Settings);
        Assert.Equal("Translate from {0} to {1}, keep it short.", settings.Prompt);
        Assert.Equal(5, settings.BatchSize);
        Assert.Equal(2, settings.HistoryPairs);
        Assert.Equal("A crime drama.", settings.Synopsis);
        Assert.Equal("the Chief = der Chef\nthe office = das Büro", settings.Glossary);
        Assert.Equal(SeLlamaCppAdvanced.FormalityInformal, settings.Formality);
        // The advanced prompt is the batch protocol's system prompt; the regular engine's prompt fields stay untouched.
        Assert.Equal(_defaultLlamaCppPrompt, Configuration.Settings.Tools.LlamaCppPrompt);
    }

    [Fact]
    public void Create_LlamaCppAdvanced_DefaultsMatchTheGuiDialog()
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "llamacpp-advanced", url: "http://myhost:8080"));

        var settings = runner.AdvancedSettings!;
        Assert.Equal(10, settings.BatchSize);
        Assert.Equal(12, settings.HistoryPairs);
        Assert.Equal(string.Empty, settings.Synopsis);
        Assert.Equal(string.Empty, settings.Glossary);
        Assert.Equal(string.Empty, settings.Prompt);
        Assert.Equal(SeLlamaCppAdvanced.FormalityDefault, settings.Formality);
        Assert.True(settings.KeepLineBreaks);
        Assert.Equal(16384, settings.ContextSize);
    }

    [Fact]
    public void Create_RegularEngine_HasNoAdvancedSettings()
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio"));

        Assert.Null(runner.AdvancedSettings);
        Assert.IsType<LmStudioTranslate>(runner.Translator);
    }

    [Fact]
    public void Create_OllamaAdvanced_RequiresModel()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AutoTranslateRunner.Create(MakeOptions(engine: "ollama-advanced")));

        Assert.Contains("--translate-model", ex.Message);
    }

    [Theory]
    [InlineData(null, "http://localhost:11434/v1/chat/completions")]
    [InlineData("http://myhost:11434", "http://myhost:11434/v1/chat/completions")]
    [InlineData("http://myhost:11434/v1/chat/completions", "http://myhost:11434/v1/chat/completions")]
    public void Create_OllamaAdvanced_UsesTheOpenAiCompatibleEndpoint(string? url, string expected)
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "ollama-advanced", url: url, model: " gemma4 "));

        var engine = Assert.IsType<AdvancedTranslateEngine>(runner.Translator);
        Assert.Equal(expected, engine.ApiUrl);
        Assert.Equal("gemma4", engine.Model);
    }

    [Fact]
    public void Create_LmStudioAdvanced_DefaultsUrl_ModelOptional()
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced"));

        var engine = Assert.IsType<AdvancedTranslateEngine>(runner.Translator);
        Assert.Equal("http://localhost:1234/v1/chat/completions", engine.ApiUrl);
        Assert.Null(engine.Model);
    }

    /// <summary>As for openai-compatible: a hosted provider requires the model, a single-model server ignores it.</summary>
    [Fact]
    public void Create_OpenAiCompatibleAdvanced_ModelOptional()
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "openai-compatible-advanced", url: "http://myhost:8080"));

        Assert.Null(Assert.IsType<AdvancedTranslateEngine>(runner.Translator).Model);
    }

    /// <summary>The url is taken like the regular openai-compatible engine's: same default, a base is completed, a full endpoint is kept.</summary>
    [Theory]
    [InlineData(null, "http://localhost:8000/v1/chat/completions")]
    [InlineData("myhost:8000", "http://myhost:8000/v1/chat/completions")]
    [InlineData("https://api.example.com/v1", "https://api.example.com/v1/chat/completions")]
    [InlineData("https://openrouter.ai/api/v1/chat/completions", "https://openrouter.ai/api/v1/chat/completions")]
    public void Create_OpenAiCompatibleAdvanced_CompletesTheUrl(string? url, string expected)
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "openai-compatible-advanced", url: url, model: " some/model "));

        var engine = Assert.IsType<AdvancedTranslateEngine>(runner.Translator);
        Assert.Equal(expected, engine.ApiUrl);
        Assert.Equal("some/model", engine.Model);
        Assert.NotNull(runner.AdvancedSettings); // the batch/context loop, with the advanced options
    }

    /// <summary>
    /// Only the engine for any OpenAI-style endpoint leaves the llama.cpp request fields out; the
    /// three engines for local servers keep sending them.
    /// </summary>
    [Theory]
    [InlineData("openai-compatible-advanced", null, null, false)]
    [InlineData("lmstudio-advanced", null, null, true)]
    [InlineData("ollama-advanced", null, "gemma4", true)]
    [InlineData("llamacpp-advanced", "http://myhost:8080", null, true)]
    public void Create_AdvancedEngines_LlamaCppExtensions(string engineName, string? url, string? model, bool expected)
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: engineName, url: url, model: model));

        Assert.Equal(expected, Assert.IsType<AdvancedTranslateEngine>(runner.Translator).LlamaCppExtensions);
    }

    [Fact]
    public void Create_RetryOptions_SetTheRetrySettings()
    {
        var tools = Configuration.Settings.Tools;
        var (count, delay) = (tools.AutoTranslateRetryCount, tools.AutoTranslateRetryDelaySeconds);
        try
        {
            AutoTranslateRunner.Create(MakeOptions(engine: "openai-compatible", url: "http://localhost:9/v1/chat/completions") with
            {
                TranslateRetries = 2,
                TranslateRetryDelay = 7,
            });

            Assert.Equal(2, tools.AutoTranslateRetryCount);
            Assert.Equal(7, tools.AutoTranslateRetryDelaySeconds);
        }
        finally
        {
            tools.AutoTranslateRetryCount = count;
            tools.AutoTranslateRetryDelaySeconds = delay;
        }
    }

    [Fact]
    public void RetryDefaults_AreFiveRetriesUpToSixtySeconds()
    {
        var defaults = new Nikse.SubtitleEdit.Core.Settings.ToolsSettings();

        Assert.Equal(5, defaults.AutoTranslateRetryCount);
        Assert.Equal(60, defaults.AutoTranslateRetryDelaySeconds);
    }

    [Fact]
    public void Create_AdvancedOptionsWithRegularEngine_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => AutoTranslateRunner.Create(MakeOptions(engine: "ollama", batchSize: 5)));

        Assert.Contains("--translate-batch-size", ex.Message);
        Assert.Contains("llamacpp-advanced", ex.Message);
    }

    [Fact]
    public void Create_KeepLineBreaksWithRegularEngine_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => AutoTranslateRunner.Create(MakeOptions(engine: "ollama", keepLineBreaks: false)));

        Assert.Contains("--translate-keep-line-breaks", ex.Message);
        Assert.Contains("llamacpp-advanced", ex.Message);
    }

    // The GUI's "Keep line breaks" switch from the command line: the option wins over the settings
    // file in both directions, and leaving it out keeps the file's value.
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    [InlineData(false, null, false)]
    public void Create_Advanced_KeepLineBreaks_OptionWinsOverSettingsFile(bool fromFile, bool? option, bool expected)
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", keepLineBreaks: option,
            advanced: new SeLlamaCppAdvanced { KeepLineBreaks = fromFile }));

        Assert.Equal(expected, runner.AdvancedSettings!.KeepLineBreaks);
    }

    // The protocol sends the lines as JSON in the user message, so a completion template with
    // the text at {2} (MiLMMT style) has nowhere to put it.
    [Fact]
    public void Create_AdvancedPromptWithTextPlaceholder_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", prompt: "Translate this from {0} to {1}:\\n{0}: {2}\\n{1}:")));

        Assert.Contains("{2}", ex.Message);
        Assert.Contains("--translate-engine:llamacpp", ex.Message);
    }

    [Theory]
    [InlineData("polite")]
    [InlineData("very formal")]
    public void Create_Advanced_InvalidFormality_Throws(string formality)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", formality: formality)));

        Assert.Contains("--translate-formality", ex.Message);
        Assert.Contains("informal", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public void Create_Advanced_BatchSizeOutOfRange_Throws(int batchSize)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", batchSize: batchSize)));

        Assert.Contains("--translate-batch-size", ex.Message);
    }

    [Fact]
    public void Create_Advanced_HistoryOutOfRange_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", history: -1)));

        Assert.Contains("--translate-history", ex.Message);
    }

    // --- --translate-request-json: provider fields merged into every request, checked up front ---

    [Fact]
    public void Create_Advanced_RequestJsonInline_IsKeptExactly()
    {
        // Nothing is unescaped: the \n inside the JSON string stays a JSON escape.
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", requestJson: "{\"reasoning\": {\"enabled\": false}, \"stop\": [\"\\n\"]}"));

        Assert.Equal("{\"reasoning\": {\"enabled\": false}, \"stop\": [\"\\n\"]}", runner.AdvancedSettings!.RequestJson);
    }

    [Fact]
    public void Create_Advanced_RequestJsonFromFile_IsRead()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
        File.WriteAllText(path, "{ \"top_k\": 40 }\n");
        try
        {
            var runner = AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", requestJson: path));

            Assert.Equal("{ \"top_k\": 40 }", runner.AdvancedSettings!.RequestJson);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("{\"top_k\": ", "not valid JSON")]
    [InlineData("{\"messages\": []}", "\"messages\"")]
    [InlineData("{\"response_format\": {\"type\": \"text\"}}", "\"response_format\"")]
    public void Create_Advanced_RequestJsonUnusable_Throws(string requestJson, string expectedInMessage)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", requestJson: requestJson)));

        Assert.Contains("--translate-request-json", ex.Message);
        Assert.Contains(expectedInMessage, ex.Message);
    }

    [Fact]
    public void Create_Advanced_RequestJsonMissingFile_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", requestJson: "no-such-file.json")));

        Assert.Contains("file not found", ex.Message);
    }

    [Fact]
    public void Create_Advanced_SettingsFileRequestJson_IsCheckedToo()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", advanced: new SeLlamaCppAdvanced { RequestJson = "[1, 2]" })));

        Assert.Contains("tools.llamaCppAdvanced.requestJson", ex.Message);
        Assert.Contains("must be a JSON object", ex.Message);
    }

    [Fact]
    public void Create_RequestJsonWithRegularEngine_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AutoTranslateRunner.Create(MakeOptions(engine: "ollama", requestJson: "{\"top_k\": 40}")));

        Assert.Contains("--translate-request-json", ex.Message);
        Assert.Contains("llamacpp-advanced", ex.Message);
    }

    [Fact]
    public void Create_Advanced_SettingsFileIsTheBase_CommandLineWins()
    {
        var fromFile = new SeLlamaCppAdvanced
        {
            BatchSize = 7,
            HistoryPairs = 4,
            Synopsis = "From the settings file.",
            Formality = SeLlamaCppAdvanced.FormalityInformal,
            Prompt = "Translate {0} to {1} tersely.",
            ContextSize = 4096,
            Temperature = 0.3,
            ServerArguments = "-ngl 99",
        };

        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", batchSize: 3, advanced: fromFile));

        var s = runner.AdvancedSettings!;
        Assert.Equal(3, s.BatchSize); // the option wins
        Assert.Equal(4, s.HistoryPairs); // everything else comes from the file
        Assert.Equal("From the settings file.", s.Synopsis);
        Assert.Equal(SeLlamaCppAdvanced.FormalityInformal, s.Formality);
        Assert.Equal("Translate {0} to {1} tersely.", s.Prompt);
        Assert.Equal(4096, s.ContextSize);
        Assert.Equal(0.3, s.Temperature);
        Assert.Equal("-ngl 99", s.ServerArguments);
        Assert.Same(s, ((AdvancedTranslateEngine)runner.Translator).Settings);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public void Create_Advanced_SettingsFileBatchSizeOutOfRange_Throws(int batchSize)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", advanced: new SeLlamaCppAdvanced { BatchSize = batchSize })));

        Assert.Contains("tools.llamaCppAdvanced.batchSize", ex.Message);
        Assert.Contains("--translate-batch-size", ex.Message);
    }

    [Fact]
    public void Create_Advanced_SettingsFilePromptWithTextPlaceholder_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", advanced: new SeLlamaCppAdvanced { Prompt = "Translate: {2}" })));

        Assert.Contains("tools.llamaCppAdvanced.prompt", ex.Message);
        Assert.Contains("{2}", ex.Message);
    }

    [Fact]
    public void Create_RegularEngine_IgnoresTheSettingsFileAdvancedSection()
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio", advanced: new SeLlamaCppAdvanced { BatchSize = 99 }));

        Assert.Null(runner.AdvancedSettings);
    }

    [Fact]
    public void Create_Advanced_SynopsisAndGlossaryFromFiles()
    {
        var synopsis = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".txt");
        var glossary = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".txt");
        File.WriteAllText(synopsis, "A Scandinavian crime drama.\n");
        File.WriteAllText(glossary, "the Chief = der Chef\nthe office = das Büro\n");
        try
        {
            var runner = AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", synopsis: synopsis, glossary: glossary));

            Assert.Equal("A Scandinavian crime drama.", runner.AdvancedSettings!.Synopsis);
            Assert.Equal("the Chief = der Chef\nthe office = das Büro", runner.AdvancedSettings.Glossary);
        }
        finally
        {
            File.Delete(synopsis);
            File.Delete(glossary);
        }
    }

    [Fact]
    public void Create_Advanced_MissingGlossaryFile_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", glossary: "no-such-glossary.txt")));

        Assert.Contains("not found", ex.Message);
        Assert.Contains("--translate-glossary", ex.Message);
    }

    // The GUI hides completion-only models (MiLMMT) from the advanced engine: they answer the
    // JSON batch protocol with the untranslated lines in well-formed JSON. Same rule here - the
    // default pick skips them (MiLMMT is curated before Gemma 4) and a name is refused.
    [Fact]
    public void Create_LlamaCppAdvancedLocal_SkipsCompletionOnlyModelByDefault()
    {
        PlantFakeInstall("MiLMMT-46-4B-v1.0.Q4_K_M.gguf", "google_gemma-4-E4B-it-Q4_K_M.gguf");

        Assert.Equal("MiLMMT-46-4B-v1.0.Q4_K_M.gguf", AutoTranslateRunner.Create(MakeOptions()).LlamaCppModel!.FileName);
        Assert.Equal("google_gemma-4-E4B-it-Q4_K_M.gguf", AutoTranslateRunner.Create(MakeOptions(engine: "llamacpp-advanced")).LlamaCppModel!.FileName);
    }

    [Fact]
    public void Create_LlamaCppAdvancedLocal_CompletionOnlyModelByName_Throws()
    {
        PlantFakeInstall("MiLMMT-46-4B-v1.0.Q4_K_M.gguf");

        var ex = Assert.Throws<InvalidOperationException>(
            () => AutoTranslateRunner.Create(MakeOptions(engine: "llamacpp-advanced", model: "MiLMMT-46-4B-v1.0.Q4_K_M")));

        Assert.Contains("completion-only", ex.Message);
        Assert.Contains("--translate-engine:llamacpp", ex.Message);
    }

    // A completion-only model given by full path used to return before the check above ran.
    [Fact]
    public void Create_LlamaCppAdvancedLocal_CompletionOnlyModelByPath_Throws()
    {
        PlantFakeInstall();
        var path = Path.Combine(_fakeLlamaFolder, "models", "MiLMMT-46-4B-v1.0.Q4_K_M.gguf");
        File.WriteAllText(path, "fake");

        var ex = Assert.Throws<InvalidOperationException>(
            () => AutoTranslateRunner.Create(MakeOptions(engine: "llamacpp-advanced", model: path)));
        Assert.Contains("completion-only", ex.Message);

        // The regular engine still takes it: completion-only only matters for the batch protocol.
        Assert.True(AutoTranslateRunner.Create(MakeOptions(model: path)).LlamaCppModel!.CompletionOnly);
    }

    [Fact]
    public void Create_LlamaCppAdvancedLocal_OnlyCompletionOnlyModelsInstalled_Throws()
    {
        PlantFakeInstall("MiLMMT-46-4B-v1.0.Q4_K_M.gguf");

        var ex = Assert.Throws<InvalidOperationException>(() => AutoTranslateRunner.Create(MakeOptions(engine: "llamacpp-advanced")));

        Assert.Contains("No llama.cpp chat translate model", ex.Message);
    }

    // --- --verbose prints the prompt the engine sends, which the prompt field never shows in full ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DescribePrompt_Advanced_IsTheCompleteSystemPrompt(bool keepLineBreaks)
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced", synopsis: "A crime drama.",
            glossary: "the Chief = der Chef", formality: "informal", advanced: new SeLlamaCppAdvanced { KeepLineBreaks = keepLineBreaks }));

        var prompt = runner.DescribePrompt("English", "German")!;

        Assert.StartsWith("You are a professional subtitle translator. Translate each subtitle line from English to German.", prompt);
        Assert.Equal(keepLineBreaks, prompt.Contains("Keep the same number of line breaks"));
        Assert.Contains("informal address", prompt);
        Assert.Contains("A crime drama.", prompt);
        Assert.Contains("the Chief = der Chef", prompt);
        Assert.Contains("The user message is a JSON object.", prompt);
        Assert.Equal(LlamaCppAdvancedProtocol.BuildSystemPrompt("English", "German", runner.AdvancedSettings!), prompt);
    }

    [Fact]
    public void DescribePrompt_RegularEngines_FillTheTemplateWithATextPlaceholder()
    {
        // A completion template keeps the text at {2}; a chat prompt gets it after a blank line.
        var completion = AutoTranslateRunner.Create(MakeOptions(engine: "llamacpp", url: "http://myhost:8080", prompt: "Translate this from {0} to {1}:\\n{0}: {2}\\n{1}:"));
        Assert.Equal("Translate this from English to German:\nEnglish: <text>\nGerman:", completion.DescribePrompt("English", "German"));

        var chat = AutoTranslateRunner.Create(MakeOptions(engine: "ollama", prompt: "Translate from {0} to {1}, output only the translation:"));
        Assert.Equal("Translate from English to German, output only the translation:\n\n<text>", chat.DescribePrompt("English", "German"));

        // llamacpp without --translate-prompt: the curated model's template when one is active.
        Configuration.Settings.Tools.LlamaCppModelPrompt = "Model template {0}>{1}: {2}";
        var curated = AutoTranslateRunner.Create(MakeOptions(engine: "llamacpp", url: "http://myhost:8080"));
        Assert.Equal("Model template English>German: <text>", curated.DescribePrompt("English", "German"));

        // The translation services have no prompt to show.
        Assert.Null(AutoTranslateRunner.Create(MakeOptions(engine: "libretranslate")).DescribePrompt("English", "German"));
    }

    [Fact]
    public void WritePromptIfVerbose_PrintsOncePerLanguagePair_OnlyWhenVerboseAndNotQuiet()
    {
        var runner = AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced") with { Verbose = true, Quiet = false });
        var output = new StringWriter();
        runner.WritePromptIfVerbose(output, "English", "German");
        runner.WritePromptIfVerbose(output, "English", "German"); // the same pair again: nothing new
        runner.WritePromptIfVerbose(output, "Danish", "German"); // the next file's source language differs: printed again

        var text = output.ToString();
        Assert.Contains("  System prompt sent to the model:", text);
        Assert.Equal(1, Occurrences(text, "from English to German"));
        Assert.Equal(1, Occurrences(text, "from Danish to German"));

        // --quiet (and --json, which implies it) keeps stdout clean whatever --verbose says.
        var silent = new StringWriter();
        AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced") with { Verbose = false, Quiet = false }).WritePromptIfVerbose(silent, "English", "German");
        AutoTranslateRunner.Create(MakeOptions(engine: "lmstudio-advanced") with { Verbose = true, Quiet = true }).WritePromptIfVerbose(silent, "English", "German");
        Assert.Equal(string.Empty, silent.ToString());
    }

    private static int Occurrences(string text, string needle)
    {
        return text.Split(needle).Length - 1;
    }
}
