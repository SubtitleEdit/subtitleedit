using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert.FunctionViews;
using Nikse.SubtitleEdit.Features.Translate.LlamaCppAdvanced;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.UiLogic.Translate;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;

namespace UITests.Features.Tools.BatchConvert;

/// <summary>
/// Batch convert builds its auto-translate view in code and keeps its own engine list, so an engine
/// that works in the Auto-translate window can still be missing here - and the "Advanced..." button
/// is only useful if its visibility actually follows the selected engine.
/// </summary>
public class BatchConvertAutoTranslateEngineTests : TestWithFreshSettings
{
    [AvaloniaFact]
    public void ProfilePicker_SwitchesEndpointAndOptionsTogether_WithoutChangingLanguages()
    {
        var config = Se.Settings.AutoTranslate;
        config.OpenAiCompatibleAdvancedApiKey = "hosted-key";
        config.LlamaCppAdvanced.Prompt = "Original";
        config.EnsureOpenAiAdvancedProfiles();
        config.OpenAiAdvancedProfiles.Add(new SeOpenAiAdvancedProfile
        {
            Name = "Local",
            Url = "http://localhost:9000/v1",
            Model = "local-model",
            Settings = new SeLlamaCppAdvanced { Prompt = "Movies", BatchSize = 6, RequestJson = "{\"stream\":false}" },
        });

        var vm = MakeViewModel();
        var view = ViewAutoTranslate.Make(vm);
        var picker = view.GetLogicalDescendants().OfType<ComboBox>()
            .Single(c => AutomationProperties.GetName(c) == Se.Language.General.Profile);
        vm.SelectedAutoTranslator = vm.AutoTranslators.OfType<OpenAiCompatibleAdvancedTranslate>().Single();
        Assert.True(vm.AdvancedProfilesVisible);
        Assert.Equal("Default", picker.SelectedItem);
        var target = vm.SelectedTargetLanguage;
        picker.SelectedItem = "Local";
        Assert.Same(target, vm.SelectedTargetLanguage);
        Assert.Equal("http://localhost:9000/v1", vm.AutoTranslateUrl);
        Assert.Equal("local-model", vm.AutoTranslateModel);
        Assert.Empty(vm.AutoTranslateApiKey);
        var engine = new OpenAiCompatibleAdvancedTranslate();
        Assert.Equal("Movies", engine.Settings.Prompt);
        Assert.Equal(6, engine.Settings.BatchSize);
        Assert.Equal("{\"stream\":false}", engine.Settings.RequestJson);
        engine.Settings.Prompt = "Edited";
        Assert.Equal("Movies", config.OpenAiAdvancedProfiles[1].Settings.Prompt);
        vm.AdvancedProfiles.SaveCommand.Execute(null);
        Assert.Equal("Edited", config.OpenAiAdvancedProfiles[1].Settings.Prompt);
        picker.SelectedItem = "Default";
        Assert.Equal("hosted-key", vm.AutoTranslateApiKey);
        Assert.Equal("Original", engine.Settings.Prompt);
        Assert.NotSame(config.LlamaCppAdvanced, engine.Settings);
        vm.SelectedAutoTranslator = vm.AutoTranslators.OfType<OllamaAdvancedTranslate>().Single();
        Assert.False(vm.AdvancedProfilesVisible);
    }

    [AvaloniaTheory]
    [InlineData("zho_Hans", "zho_Hant")]
    [InlineData("zho_Hant", "zho_Hans")]
    public void ReopenBatch_PreservesNllbScripts(string source, string target)
    {
        using var scope = new SettingsScope("Tools.BatchConvert");
        Se.Settings.Tools.BatchConvert = new SeBatchConvert();
        var vm = MakeViewModel();
        var view = ViewAutoTranslate.Make(vm);
        var engines = view.GetLogicalDescendants().OfType<ComboBox>()
            .Single(c => AutomationProperties.GetName(c) == Se.Language.General.Engine);
        engines.SelectedItem = vm.AutoTranslators.OfType<NoLanguageLeftBehindServe>().Single();
        vm.SelectedSourceLanguage = vm.SourceLanguages.Single(p => p.Code == source);
        vm.SelectedTargetLanguage = vm.TargetLanguages.Single(p => p.Code == target);
        vm.StoreTranslationLanguages(Se.Settings.Tools.BatchConvert);

        var reopened = MakeViewModel();
        var controls = ViewAutoTranslate.Make(reopened).GetLogicalDescendants().OfType<ComboBox>().ToList();
        Assert.Contains(controls, c => c.SelectedItem == reopened.SelectedSourceLanguage);
        Assert.Contains(controls, c => c.SelectedItem == reopened.SelectedTargetLanguage);
        Assert.Equal(source, reopened.SelectedSourceLanguage?.Code);
        Assert.Equal(target, reopened.SelectedTargetLanguage?.Code);
    }

    [AvaloniaFact]
    public void RemoveFirstTarget_PromotesNextAndKeepsLastTarget()
    {
        var vm = MakeViewModel();
        vm.ExtraTargetLanguages.Clear();
        var view = ViewAutoTranslate.Make(vm);
        var remove = view.GetLogicalDescendants().OfType<Button>().Single(b => b.Command == vm.RemoveFirstTargetLanguageCommand);
        Assert.False(remove.IsVisible);

        var italian = new TranslationPair("Italian", "it");
        var french = new TranslationPair("French", "fr");
        var german = new TranslationPair("German", "de");
        vm.TargetLanguages.Clear();
        vm.TargetLanguages.Add(italian);
        vm.TargetLanguages.Add(french);
        vm.TargetLanguages.Add(german);
        vm.SelectedTargetLanguage = italian;
        vm.ExtraTargetLanguages.Add(new ExtraTargetLanguageItem { SelectedLanguage = french });
        vm.ExtraTargetLanguages.Add(new ExtraTargetLanguageItem { SelectedLanguage = german });
        Assert.True(remove.IsVisible);

        vm.RemoveFirstTargetLanguageCommand.Execute(null);
        Assert.Equal(french, vm.SelectedTargetLanguage);
        Assert.Equal(german, Assert.Single(vm.ExtraTargetLanguages).SelectedLanguage);
        Assert.True(remove.IsVisible);

        vm.RemoveFirstTargetLanguageCommand.Execute(null);
        Assert.Equal(german, vm.SelectedTargetLanguage);
        Assert.Empty(vm.ExtraTargetLanguages);
        Assert.False(remove.IsVisible);
    }

    [AvaloniaFact]
    public void EngineList_ContainsLlamaCppAdvanced()
    {
        var viewModel = MakeViewModel();

        Assert.Contains(viewModel.AutoTranslators, t => t is LlamaCppAdvancedTranslate);
    }

    /// <summary>
    /// A settings reset or import replaces the settings object; an engine created before that
    /// must translate with the new values, not the ones it saw at construction.
    /// </summary>
    [AvaloniaFact]
    public void AdvancedEngines_ReadReplacedSettingsLive()
    {
        var original = Se.Settings.AutoTranslate.LlamaCppAdvanced;
        try
        {
            var engines = new AdvancedTranslatorBase[] { new LlamaCppAdvancedTranslate(), new OllamaAdvancedTranslate(), new LmStudioAdvancedTranslate() };
            var replaced = new SeLlamaCppAdvanced { BatchSize = 7 };
            Se.Settings.AutoTranslate.LlamaCppAdvanced = replaced;

            Assert.All(engines, e => Assert.Same(replaced, e.Settings));
            var compatible = new OpenAiCompatibleAdvancedTranslate();
            var own = new SeLlamaCppAdvanced { BatchSize = 3 };
            Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedSettings = own;
            Assert.Same(own, compatible.Settings);
            Assert.All(engines, e => Assert.Same(replaced, e.Settings));
        }
        finally
        {
            Se.Settings.AutoTranslate.LlamaCppAdvanced = original;
        }
    }

    [AvaloniaFact]
    public void EngineList_ContainsOllamaAdvanced()
    {
        var viewModel = MakeViewModel();

        Assert.Contains(viewModel.AutoTranslators, t => t is OllamaAdvancedTranslate);
    }

    [AvaloniaFact]
    public void AdvancedButton_IsShownForAdvancedEnginesOnly()
    {
        var viewModel = MakeViewModel();
        var view = ViewAutoTranslate.Make(viewModel);

        var button = view.GetLogicalDescendants().OfType<Button>().FirstOrDefault(b =>
            AutomationProperties.GetName(b) == Se.Language.General.AdvancedSettings);
        Assert.NotNull(button);

        foreach (var engine in viewModel.AutoTranslators)
        {
            viewModel.SelectedAutoTranslator = engine;
            viewModel.OnAutoTranslatorChanged();

            // Batch size, history, synopsis/glossary/style - shared settings, so every engine
            // running the advanced batch protocol opens the same window.
            Assert.Equal(engine is AdvancedTranslatorBase, viewModel.LlamaCppAdvancedButtonIsVisible);
        }
    }

    /// <summary>
    /// The advanced Ollama engine talks to the OpenAI-compatible endpoint, which is a different URL
    /// and a separately stored model from the classic Ollama engine - so both fields must be shown
    /// and filled from its own settings, not the classic engine's. The same goes for its API key.
    /// </summary>
    [AvaloniaFact]
    public void OllamaAdvanced_ShowsItsOwnUrlAndModel()
    {
        var viewModel = MakeViewModel();
        Se.Settings.AutoTranslate.OllamaAdvancedUrl = "http://example.local:11434/v1/chat/completions";
        Se.Settings.AutoTranslate.OllamaAdvancedModel = "qwen3:8b";
        Se.Settings.AutoTranslate.OllamaApiKey = "classic-key";
        Se.Settings.AutoTranslate.OllamaAdvancedApiKey = "advanced-key";

        viewModel.SelectedAutoTranslator = viewModel.AutoTranslators.First(t => t is OllamaAdvancedTranslate);
        viewModel.OnAutoTranslatorChanged();

        Assert.True(viewModel.AutoTranslateUrlIsVisible);
        Assert.True(viewModel.AutoTranslateModelIsVisible);
        Assert.True(viewModel.AutoTranslateModelBrowseIsVisible);
        Assert.True(viewModel.AutoTranslateApiKeyIsVisible);
        Assert.Equal("http://example.local:11434/v1/chat/completions", viewModel.AutoTranslateUrl);
        Assert.Equal("qwen3:8b", viewModel.AutoTranslateModel);
        Assert.Equal("advanced-key", viewModel.AutoTranslateApiKey);
    }

    /// <summary>
    /// A llama.cpp, Ollama or LM Studio server can ask for an API key. The key box goes with the URL
    /// box: shown with each engine's own saved key where the URL is editable, hidden for the server
    /// Subtitle Edit starts itself.
    /// </summary>
    [AvaloniaFact]
    public void LocalServerEngines_ShowTheKeyBoxNextToTheUrlBox()
    {
        var keys = Se.Settings.AutoTranslate;
        var saved = (keys.LlamaCppApiKey, keys.OllamaApiKey, keys.LmStudioApiKey, keys.OllamaAdvancedApiKey, keys.LmStudioAdvancedApiKey,
            Se.Settings.Tools.BatchConvert.LlamaCppUseRemoteServer);
        try
        {
            (keys.LlamaCppApiKey, keys.OllamaApiKey, keys.LmStudioApiKey, keys.OllamaAdvancedApiKey, keys.LmStudioAdvancedApiKey) =
                ("llamacpp-key", "ollama-key", "lmstudio-key", "ollama-advanced-key", "lmstudio-advanced-key");
            Se.Settings.Tools.BatchConvert.LlamaCppUseRemoteServer = true;
            var viewModel = MakeViewModel();

            void Select(Type engine)
            {
                viewModel.SelectedAutoTranslator = viewModel.AutoTranslators.First(t => t.GetType() == engine);
                viewModel.OnAutoTranslatorChanged();
            }

            Select(typeof(LmStudioTranslate));
            Assert.True(viewModel.AutoTranslateApiKeyIsVisible);
            Assert.Equal("lmstudio-key", viewModel.AutoTranslateApiKey);

            Select(typeof(LmStudioAdvancedTranslate));
            Assert.True(viewModel.AutoTranslateApiKeyIsVisible);
            Assert.Equal("lmstudio-advanced-key", viewModel.AutoTranslateApiKey);

            Select(typeof(OllamaTranslate));
            Assert.True(viewModel.AutoTranslateUrlIsVisible);
            Assert.Equal(keys.OllamaUrl, viewModel.AutoTranslateUrl);
            Assert.True(viewModel.AutoTranslateApiKeyIsVisible);
            Assert.Equal("ollama-key", viewModel.AutoTranslateApiKey);

            foreach (var llamaCpp in new[] { typeof(LlamaCppTranslate), typeof(LlamaCppAdvancedTranslate) })
            {
                Select(llamaCpp);
                Assert.True(viewModel.AutoTranslateApiKeyIsVisible, llamaCpp.Name);
                Assert.Equal("llamacpp-key", viewModel.AutoTranslateApiKey);
            }

            // The "use external server" switch off: no URL box, no key box.
            viewModel.LlamaCppUseRemoteServer = false;
            Assert.False(viewModel.AutoTranslateUrlIsVisible);
            Assert.False(viewModel.AutoTranslateApiKeyIsVisible);
        }
        finally
        {
            (keys.LlamaCppApiKey, keys.OllamaApiKey, keys.LmStudioApiKey, keys.OllamaAdvancedApiKey, keys.LmStudioAdvancedApiKey,
                Se.Settings.Tools.BatchConvert.LlamaCppUseRemoteServer) = saved;
        }
    }

    /// <summary>
    /// What a run is started with: the key typed for an external llama.cpp server reaches both
    /// llama.cpp engines and is saved; with the switch off the engines get no key, and the saved
    /// one stays for the external server.
    /// </summary>
    [AvaloniaFact]
    public void LlamaCpp_RunGetsTheKeyForAnExternalServerOnly()
    {
        var keys = Se.Settings.AutoTranslate;
        var tools = Configuration.Settings.Tools;
        var saved = (keys.LlamaCppApiKey, keys.LlamaCppApiUrl, tools.LlamaCppApiKey, tools.LlamaCppApiUrl, Se.Settings.Tools.BatchConvert.LlamaCppUseRemoteServer);
        try
        {
            Se.Settings.Tools.BatchConvert.LlamaCppUseRemoteServer = true;
            var viewModel = MakeViewModel();
            viewModel.SelectedAutoTranslator = viewModel.AutoTranslators.First(t => t is LlamaCppTranslate);
            viewModel.OnAutoTranslatorChanged();

            viewModel.AutoTranslateApiKey = " external-key ";
            viewModel.UpdateAutoTranslateSettings();
            Assert.Equal("external-key", tools.LlamaCppApiKey);
            Assert.Equal("external-key", keys.LlamaCppApiKey);

            viewModel.LlamaCppUseRemoteServer = false;
            viewModel.UpdateAutoTranslateSettings();
            Assert.Equal(string.Empty, tools.LlamaCppApiKey);
            Assert.Equal("external-key", keys.LlamaCppApiKey);
        }
        finally
        {
            (keys.LlamaCppApiKey, keys.LlamaCppApiUrl, tools.LlamaCppApiKey, tools.LlamaCppApiUrl, Se.Settings.Tools.BatchConvert.LlamaCppUseRemoteServer) = saved;
        }
    }

    /// <summary>
    /// The engines read their URL from Configuration.Settings.Tools, which is not persisted, and a
    /// run copies several of the saved URLs over it. So a URL typed in the box has to land in both
    /// places, or it is ignored (LibreTranslate, NLLB, DeepL) or gone after a restart (LM Studio).
    /// An emptied box keeps the saved URL.
    /// </summary>
    [AvaloniaFact]
    public void TypedUrl_IsUsedForTheRunAndSaved()
    {
        using var _ = new TranslateSettingsSnapshot();
        var se = Se.Settings.AutoTranslate;
        var tools = Configuration.Settings.Tools;
        var viewModel = MakeViewModel();
        var engines = new (Type Engine, Func<string> Saved, Func<string> Used)[]
        {
            (typeof(LibreTranslate), () => se.LibreTranslateUrl, () => tools.AutoTranslateLibreUrl),
            (typeof(NoLanguageLeftBehindServe), () => se.NllbServeUrl, () => tools.AutoTranslateNllbServeUrl),
            (typeof(NoLanguageLeftBehindApi), () => se.NllbApiUrl, () => tools.AutoTranslateNllbApiUrl),
            (typeof(DeepLTranslate), () => se.DeepLUrl, () => tools.AutoTranslateDeepLUrl),
            (typeof(LmStudioTranslate), () => se.LmStudioApiUrl, () => tools.LmStudioApiUrl),
            (typeof(OllamaTranslate), () => se.OllamaUrl, () => tools.OllamaApiUrl),
        };

        foreach (var (engine, savedUrl, usedUrl) in engines)
        {
            viewModel.SelectedAutoTranslator = viewModel.AutoTranslators.First(t => t.GetType() == engine);
            viewModel.OnAutoTranslatorChanged();
            Assert.True(viewModel.AutoTranslateUrlIsVisible, engine.Name);

            var typed = "http://typed.example/" + engine.Name + "/";
            viewModel.AutoTranslateUrl = " " + typed + " ";
            viewModel.UpdateAutoTranslateSettings();
            Assert.Equal(typed, usedUrl());
            Assert.Equal(typed, savedUrl());

            viewModel.AutoTranslateUrl = string.Empty;
            viewModel.UpdateAutoTranslateSettings();
            Assert.Equal(typed, usedUrl());
            Assert.Equal(typed, savedUrl());
        }
    }

    /// <summary>
    /// The key goes with the URL: what is typed for Ollama or LM Studio reaches the run and is
    /// saved, and an emptied box clears it.
    /// </summary>
    [AvaloniaFact]
    public void OllamaAndLmStudio_TypedKeyIsUsedForTheRunAndSaved()
    {
        using var _ = new TranslateSettingsSnapshot();
        var se = Se.Settings.AutoTranslate;
        var tools = Configuration.Settings.Tools;
        var viewModel = MakeViewModel();
        var engines = new (Type Engine, Func<string> Saved, Func<string> Used)[]
        {
            (typeof(OllamaTranslate), () => se.OllamaApiKey, () => tools.OllamaApiKey),
            (typeof(LmStudioTranslate), () => se.LmStudioApiKey, () => tools.LmStudioApiKey),
        };

        foreach (var (engine, savedKey, usedKey) in engines)
        {
            viewModel.SelectedAutoTranslator = viewModel.AutoTranslators.First(t => t.GetType() == engine);
            viewModel.OnAutoTranslatorChanged();

            viewModel.AutoTranslateApiKey = " typed-key ";
            viewModel.UpdateAutoTranslateSettings();
            Assert.Equal("typed-key", usedKey());
            Assert.Equal("typed-key", savedKey());

            viewModel.AutoTranslateApiKey = string.Empty;
            viewModel.UpdateAutoTranslateSettings();
            Assert.Equal(string.Empty, usedKey());
            Assert.Equal(string.Empty, savedKey());
        }
    }

    /// <summary>
    /// LibreTranslate's key is optional too (a self-hosted server asks for none), so an emptied box
    /// clears the saved key, as the Auto-translate window does. The run used to send it anyway.
    /// </summary>
    [AvaloniaFact]
    public void LibreTranslate_EmptiedKeyBoxClearsTheSavedKey()
    {
        using var _ = new TranslateSettingsSnapshot();
        Se.Settings.AutoTranslate.LibreTranslateApiKey = "saved-key";
        var viewModel = MakeViewModel();
        viewModel.SelectedAutoTranslator = viewModel.AutoTranslators.First(t => t is LibreTranslate);
        viewModel.OnAutoTranslatorChanged();

        // The box shows the saved key, and left as it is, the run uses it.
        Assert.Equal("saved-key", viewModel.AutoTranslateApiKey);
        viewModel.UpdateAutoTranslateSettings();
        Assert.Equal("saved-key", Configuration.Settings.Tools.AutoTranslateLibreApiKey);

        viewModel.AutoTranslateApiKey = string.Empty;
        viewModel.UpdateAutoTranslateSettings();
        Assert.Equal(string.Empty, Configuration.Settings.Tools.AutoTranslateLibreApiKey);
        Assert.Equal(string.Empty, Se.Settings.AutoTranslate.LibreTranslateApiKey);
    }

    /// <summary>
    /// The generic OpenAI-compatible engine (vLLM, a hand-started llama-server, hosted providers)
    /// has no model list to browse, so all three of URL, API key and model are free-text and come
    /// from its own settings.
    /// </summary>
    [AvaloniaFact]
    public void OpenAiCompatible_ShowsUrlApiKeyModelAndBrowse()
    {
        var viewModel = MakeViewModel();
        Se.Settings.AutoTranslate.OpenAiCompatibleUrl = "http://example.local:8000/v1/chat/completions";
        Se.Settings.AutoTranslate.OpenAiCompatibleApiKey = "sk-test";
        Se.Settings.AutoTranslate.OpenAiCompatibleModel = "gemma-3-12b";

        viewModel.SelectedAutoTranslator = viewModel.AutoTranslators.First(t => t is OpenAiCompatibleTranslate);
        viewModel.OnAutoTranslatorChanged();

        Assert.True(viewModel.AutoTranslateUrlIsVisible);
        Assert.True(viewModel.AutoTranslateApiKeyIsVisible);
        Assert.True(viewModel.AutoTranslateModelIsVisible);
        Assert.True(viewModel.AutoTranslateModelBrowseIsVisible);
        Assert.Equal("http://example.local:8000/v1/chat/completions", viewModel.AutoTranslateUrl);
        Assert.Equal("sk-test", viewModel.AutoTranslateApiKey);
        Assert.Equal("gemma-3-12b", viewModel.AutoTranslateModel);
    }

    /// <summary>
    /// The OpenAI Compatible advanced engine takes url, key and model like the regular OpenAI
    /// Compatible engine, from its own settings: the boxes and Browse show its saved values, a run
    /// saves what is typed, an emptied url box falls back to the default url, and an emptied key or
    /// model box clears it.
    /// </summary>
    [AvaloniaFact]
    public void OpenAiCompatibleAdvanced_ShowsItsOwnUrlKeyAndModel_AndARunSavesThem()
    {
        using var _ = new TranslateSettingsSnapshot();
        var se = Se.Settings.AutoTranslate;
        (se.OpenAiCompatibleUrl, se.OpenAiCompatibleModel, se.OpenAiCompatibleApiKey) = ("http://regular.example/v1/chat/completions", "regular-model", "regular-key");
        (se.OpenAiCompatibleAdvancedUrl, se.OpenAiCompatibleAdvancedModel, se.OpenAiCompatibleAdvancedApiKey) = ("https://hosted.example/api/v1/chat/completions", "vendor/model", "advanced-key");
        var viewModel = MakeViewModel();

        viewModel.SelectedAutoTranslator = viewModel.AutoTranslators.First(t => t is OpenAiCompatibleAdvancedTranslate);
        viewModel.OnAutoTranslatorChanged();

        Assert.True(viewModel.AutoTranslateUrlIsVisible);
        Assert.True(viewModel.AutoTranslateApiKeyIsVisible);
        Assert.True(viewModel.AutoTranslateModelIsVisible);
        Assert.True(viewModel.AutoTranslateModelBrowseIsVisible);
        Assert.True(viewModel.LlamaCppAdvancedButtonIsVisible);
        Assert.Equal("https://hosted.example/api/v1/chat/completions", viewModel.AutoTranslateUrl);
        Assert.Equal("advanced-key", viewModel.AutoTranslateApiKey);
        Assert.Equal("vendor/model", viewModel.AutoTranslateModel);

        viewModel.AutoTranslateUrl = " http://typed.example/v1/chat/completions ";
        viewModel.AutoTranslateApiKey = " typed-key ";
        viewModel.AutoTranslateModel = " typed/model ";
        viewModel.UpdateAutoTranslateSettings();
        Assert.Equal("http://typed.example/v1/chat/completions", se.OpenAiCompatibleAdvancedUrl);
        Assert.Equal("typed-key", se.OpenAiCompatibleAdvancedApiKey);
        Assert.Equal("typed/model", se.OpenAiCompatibleAdvancedModel);

        viewModel.AutoTranslateUrl = string.Empty;
        viewModel.AutoTranslateApiKey = string.Empty;
        viewModel.AutoTranslateModel = string.Empty;
        viewModel.UpdateAutoTranslateSettings();
        Assert.Equal(OpenAiCompatibleTranslate.DefaultUrl, se.OpenAiCompatibleAdvancedUrl);
        Assert.Equal(string.Empty, se.OpenAiCompatibleAdvancedApiKey);
        Assert.Equal(string.Empty, se.OpenAiCompatibleAdvancedModel);

        // The regular engine's settings are its own.
        Assert.Equal(("http://regular.example/v1/chat/completions", "regular-model", "regular-key"), (se.OpenAiCompatibleUrl, se.OpenAiCompatibleModel, se.OpenAiCompatibleApiKey));
    }

    /// <summary>
    /// LM Studio's model box opens with the model saved in the Auto-translate window, so a run
    /// uses that model instead of clearing it.
    /// </summary>
    [AvaloniaFact]
    public void LmStudio_RunUsesTheSavedModel()
    {
        using var _ = new TranslateSettingsSnapshot();
        Se.Settings.AutoTranslate.LmStudioModel = "saved-model";
        Configuration.Settings.Tools.LmStudioModel = string.Empty;
        var viewModel = MakeViewModel();
        viewModel.SelectedAutoTranslator = viewModel.AutoTranslators.First(t => t is LmStudioTranslate);
        viewModel.OnAutoTranslatorChanged();
        Assert.True(viewModel.AutoTranslateModelIsVisible);
        Assert.Equal("saved-model", viewModel.AutoTranslateModel);

        viewModel.UpdateAutoTranslateSettings();

        Assert.Equal("saved-model", Configuration.Settings.Tools.LmStudioModel);
        Assert.Equal("saved-model", Se.Settings.AutoTranslate.LmStudioModel);
    }

    /// <summary>
    /// A model typed for LM Studio is used for the run and saved, and an emptied box clears it:
    /// LM Studio then uses the model it has loaded, as in the Auto-translate window.
    /// </summary>
    [AvaloniaFact]
    public void LmStudio_TypedModelIsUsedAndSaved_EmptiedBoxClearsIt()
    {
        using var _ = new TranslateSettingsSnapshot();
        Se.Settings.AutoTranslate.LmStudioModel = "saved-model";
        var viewModel = MakeViewModel();
        viewModel.SelectedAutoTranslator = viewModel.AutoTranslators.First(t => t is LmStudioTranslate);
        viewModel.OnAutoTranslatorChanged();
        Assert.True(viewModel.AutoTranslateModelBrowseIsVisible);

        viewModel.AutoTranslateModel = " typed-model ";
        viewModel.UpdateAutoTranslateSettings();
        Assert.Equal("typed-model", Configuration.Settings.Tools.LmStudioModel);
        Assert.Equal("typed-model", Se.Settings.AutoTranslate.LmStudioModel);

        viewModel.AutoTranslateModel = string.Empty;
        viewModel.UpdateAutoTranslateSettings();
        Assert.Equal(string.Empty, Configuration.Settings.Tools.LmStudioModel);
        Assert.Equal(string.Empty, Se.Settings.AutoTranslate.LmStudioModel);
    }

    /// <summary>
    /// UpdateAutoTranslateSettings writes URLs, keys, models and more to both static settings
    /// objects; this puts every string and bool property of both back afterwards.
    /// </summary>
    /// <summary>
    /// Closing Auto-translate copies libse's LmStudioApiKey (null by default) into the saved
    /// settings; a Batch convert run with LM Studio then crashed trimming the null key.
    /// </summary>
    [AvaloniaFact]
    public void LmStudio_NullSavedApiKey_DoesNotCrash()
    {
        using var _ = new TranslateSettingsSnapshot();
        Se.Settings.AutoTranslate.LmStudioApiKey = null!;
        Se.Settings.AutoTranslate.LmStudioApiUrl = null!;
        var viewModel = MakeViewModel();
        viewModel.SelectedAutoTranslator = viewModel.AutoTranslators.First(t => t is LmStudioTranslate);
        viewModel.OnAutoTranslatorChanged();

        viewModel.UpdateAutoTranslateSettings();

        Assert.Equal(string.Empty, Configuration.Settings.Tools.LmStudioApiKey);
        Assert.Equal(string.Empty, Se.Settings.AutoTranslate.LmStudioApiKey);
    }

    internal sealed class TranslateSettingsSnapshot : IDisposable
    {
        private readonly List<(object Target, System.Reflection.PropertyInfo Property, object? Value)> _values = new();

        public TranslateSettingsSnapshot()
        {
            foreach (var target in new object[] { Se.Settings.AutoTranslate, Configuration.Settings.Tools })
            {
                foreach (var property in target.GetType().GetProperties())
                {
                    if ((property.PropertyType == typeof(string) || property.PropertyType == typeof(bool)) &&
                        property.CanRead && property.CanWrite && property.GetIndexParameters().Length == 0)
                    {
                        _values.Add((target, property, property.GetValue(target)));
                    }
                }
            }
        }

        public void Dispose()
        {
            foreach (var (target, property, value) in _values)
            {
                property.SetValue(target, value);
            }
        }
    }

    private static BatchConvertViewModel MakeViewModel()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<BatchConvertViewModel>();
    }
}
