using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.UiLogic.Translate;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;
using Nikse.SubtitleEdit.Features.Ocr;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Tools.AiReview;
using Nikse.SubtitleEdit.Features.Translate.LlamaCppAdvanced;
using Nikse.SubtitleEdit.Features.Translate.LlamaCppEngineSettings;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.Logic.LlamaCpp;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic;
using Nikse.SubtitleEdit.UiLogic.Http;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.UiLogic.LlamaCpp;

namespace Nikse.SubtitleEdit.Features.Translate;

public partial class AutoTranslateViewModel : ObservableObject
{
    [ObservableProperty] private ObservableCollection<TranslateRow> _rows;
    public Window? Window { get; set; }
    public bool OkPressed { get; set; }

    [ObservableProperty] private ObservableCollection<IAutoTranslator> _autoTranslators;
    [ObservableProperty] private IAutoTranslator _selectedAutoTranslator;

    [ObservableProperty] private string _autoTranslatorLinkText;

    [ObservableProperty] private ObservableCollection<TranslationPair> _sourceLanguages = new();
    [ObservableProperty] private TranslationPair? _selectedSourceLanguage;

    [ObservableProperty] private ObservableCollection<TranslationPair> _targetLanguages = new();
    [ObservableProperty] private TranslationPair? _selectedTargetLanguage;

    [ObservableProperty] private TranslateRow? _selectedTranslateRow;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTranslatePrimary))]
    [NotifyPropertyChangedFor(nameof(IsOkPrimary))]
    [NotifyPropertyChangedFor(nameof(IsOkEnabled))]
    private bool _isTranslateEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTranslatePrimary))]
    [NotifyPropertyChangedFor(nameof(IsOkPrimary))]
    [NotifyPropertyChangedFor(nameof(IsOkEnabled))]
    private bool _hasTranslatedSomething;

    public bool IsTranslatePrimary => IsTranslateEnabled && !HasTranslatedSomething;
    public bool IsOkPrimary => IsTranslateEnabled && HasTranslatedSomething;
    public bool IsOkEnabled => IsTranslateEnabled && HasTranslatedSomething;

    /// <summary>Whether any row holds text worth applying - blank or whitespace-only rows do not count.</summary>
    public bool HasUsableTranslation => Rows.Any(r => !string.IsNullOrWhiteSpace(r.TranslatedText));

    [ObservableProperty] private string _statusText = string.Empty;
    [ObservableProperty] double _progressValue;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowUnchangedTranslations))]
    private bool _isProgressEnabled;
    [ObservableProperty] private string _progressText = string.Empty;

    [ObservableProperty] private bool _apiKeyIsVisible;
    [ObservableProperty] private string _apiKeyText;
    [ObservableProperty] private string _apiIdText;
    [ObservableProperty] private bool _apiIdIsVisible;
    [ObservableProperty] private string _apiRegionText;
    [ObservableProperty] private bool _apiRegionIsVisible;
    [ObservableProperty] private string _apiSecretText;
    [ObservableProperty] private bool _apiSecretIsVisible;
    [ObservableProperty] private bool _apiUrlIsVisible;
    [ObservableProperty] private string _apiUrlText;
    [ObservableProperty] private bool _buttonApiUrlIsVisible;
    [ObservableProperty] private bool _modelIsVisible;
    [ObservableProperty] private bool _modelBrowseIsVisible;
    [ObservableProperty] private string _modelText;
    [ObservableProperty] private ObservableCollection<string> _modelPresets = new();
    [ObservableProperty] private bool _modelComboIsVisible;
    [ObservableProperty] private bool _modelTextBoxIsVisible;
    [ObservableProperty] private bool _translateInPlaceIsVisible;
    [ObservableProperty] private bool _translateInPlace;
    [ObservableProperty] private bool _buttonDownloadIsVisible;
    [ObservableProperty] private ObservableCollection<SpeechToTextModelDisplay> _crispAsrModels = new();
    [ObservableProperty] private SpeechToTextModelDisplay? _selectedCrispAsrModel;
    [ObservableProperty] private bool _crispAsrModelComboIsVisible;
    [ObservableProperty] private bool _engineUpdateButtonIsVisible;
    [ObservableProperty] private ObservableCollection<LlamaCppModelDisplay> _llamaCppModels = new();
    [ObservableProperty] private LlamaCppModelDisplay? _selectedLlamaCppModel;
    [ObservableProperty] private bool _llamaCppModelComboIsVisible;

    [ObservableProperty] private ObservableCollection<DeepLFormalityItem> _formalities = new();
    [ObservableProperty] private DeepLFormalityItem? _selectedFormality;
    [ObservableProperty] private bool _formalityIsVisible;
    [ObservableProperty] private bool _llamaCppButtonsAreVisible;
    [ObservableProperty] private bool _llamaCppAdvancedButtonIsVisible;
    [ObservableProperty] private bool _llamaCppRemoteToggleIsVisible;
    [ObservableProperty] private bool _llamaCppUseRemoteServer;
    [ObservableProperty] private string _llamaCppServerButtonText = Se.Language.General.StartServer;
    [ObservableProperty] private string? _llamaCppServerUrlInfo;
    [ObservableProperty] private string _llamaCppDownloadButtonText = string.Empty;
    [ObservableProperty] private string _crispAsrDownloadButtonText = string.Empty;

    public TableView? RowGrid { get; set; }

    private CancellationTokenSource _cancellationTokenSource;
    private bool _translationInProgress = false;
    private bool _translationStarting = false;
    private bool _abort = false;
    private List<string> _apiUrls = new();
    private List<string> _apiModels = new();
    private bool _onlyCurrentLine;
    private List<int> _onlyRowIndices = new(); // "Translate rows": the selected rows, in order (empty = not limited to a selection)
    private bool _autoStart;
    private bool _translationFailed;
    private Subtitle _subtitle = new Subtitle();
    private bool _llamaCppUpdatePromptShown;
    private bool _suppressLlamaCppRemoteToggle;
    private readonly IWindowService _windowService;
    private readonly IFolderHelper _folderHelper;

    /// <summary>
    /// Hook the view wires up so the engine combobox can re-evaluate its install-status dots
    /// after a download finishes. Without this, the FuncDataTemplate row visuals stay on the
    /// pre-download snapshot (typically amber/grey) even though the install is now current.
    /// </summary>
    public Action? RefreshDownloadDots { get; set; }

    public AutoTranslateViewModel(IWindowService windowService, IFolderHelper folderHelper)
    {
        _windowService = windowService;
        _folderHelper = folderHelper;

        TranslateUiUpdates = new CoalescedUiUpdateQueue(SelectAndScrollToRow, ApplyTranslateProgress);

        ApiKeyText = string.Empty;
        ApiUrlText = string.Empty;
        ModelText = string.Empty;
        ApiIdText = string.Empty;
        ApiSecretText = string.Empty;
        ApiRegionText = string.Empty;

        AutoTranslators = new ObservableCollection<IAutoTranslator>
        {
            new GoogleTranslateV1(),
            new GoogleTranslateV2(),
            new MicrosoftTranslator(),
            new DeepLTranslate(),
            new LibreTranslate(),
            new MyMemoryApi(),
            new ChatGptTranslate(),
            new OpenAiCompatibleTranslate(),
            new OpenCodeGoTranslate(),
            new OpenAiCompatibleAdvancedTranslate(),
            new LmStudioTranslate(),
            new LmStudioAdvancedTranslate(),
            new OllamaTranslate(),
            new OllamaAdvancedTranslate(),
            new LlamaCppTranslate(),
            new LlamaCppAdvancedTranslate(),
            new AnthropicTranslate(),
            new GroqTranslate(),
            new OpenRouterTranslate(),
            new ApiRouteTranslate(),
            new OpperTranslate(),
            new LiteLLMTranslate(),
            new LaraTranslate(),
            new PerplexityTranslate(),
            new GeminiTranslate(),
            new NvidiaTranslate(),
            new MistralTranslate(),
            new DeepSeekTranslate(),
            new PapagoTranslate(),
            new NoLanguageLeftBehindServe(),
            new NoLanguageLeftBehindApi(),
            new BaiduTranslate(),
            new CrispAsrMadladTranslate(),
        };
        SelectedAutoTranslator = AutoTranslators[0];
        AutoTranslatorLinkText = SelectedAutoTranslator.Name;

        Formalities = new ObservableCollection<DeepLFormalityItem>
        {
            new("default", "Default"),
            new("more", "More formal"),
            new("less", "Less formal"),
            new("prefer_more", "More formal (fall back to default)"),
            new("prefer_less", "Less formal (fall back to default)"),
        };

        Rows = new ObservableCollection<TranslateRow>();
        IsTranslateEnabled = true;
        HasTranslatedSomething = false;
        StatusText = Se.Language.Translate.ReadyToTranslate;
        _cancellationTokenSource = new CancellationTokenSource();
    }

    public void Initialize(Subtitle subtitle)
    {
        _processedRows.Clear();
        _dictionaryMatches.Clear();
        _dictionaryAvailability = null;
        _loadingDictionarySetting = true;
        ShowPostProcessDictionary = Se.Settings.AutoTranslate.ShowPostProcessDictionary;
        UsePostProcessDictionary = Se.Settings.AutoTranslate.UsePostProcessDictionary;
        _loadingDictionarySetting = false;
        RefreshDictionaryRows();
        _subtitle = new Subtitle(subtitle, false);
        LoadSettings();
    }

    /// <summary>
    /// For "Selected lines > Auto translate" with no original loaded: offers translating the lines in
    /// place instead of making the subtitle the original (#14926). The choice is remembered.
    /// </summary>
    public void OfferTranslateInPlace()
    {
        TranslateInPlaceIsVisible = true;
        TranslateInPlace = Se.Settings.AutoTranslate.TranslateSelectedLinesInPlace;
    }

    /// <summary>
    /// For the "Auto-translate selected lines (no prompt)" shortcut (#15603): translate right away
    /// with the last used engine and languages, and close with OK when done. On an error or cancel
    /// the window stays open, so the user can fix the settings or retry.
    /// </summary>
    public void SetAutoStart()
    {
        _autoStart = true;
    }

    private void LoadSettings()
    {
        Configuration.Settings.Tools.OllamaApiUrl = Se.Settings.AutoTranslate.OllamaUrl;
        Configuration.Settings.Tools.OllamaApiKey = Se.Settings.AutoTranslate.OllamaApiKey;
        Configuration.Settings.Tools.OllamaModel = Se.Settings.AutoTranslate.OllamaModel;
        Configuration.Settings.Tools.OllamaPrompt = Se.Settings.AutoTranslate.OllamaPrompt;

        Configuration.Settings.Tools.OpenRouterApiKey = Se.Settings.Providers.OpenRouterApiKey;
        Configuration.Settings.Tools.OpenRouterModel = Se.Settings.AutoTranslate.OpenRouterModel;
        Configuration.Settings.Tools.OpenRouterPrompt = Se.Settings.AutoTranslate.OpenRouterPrompt;

        // The url is saved but was the only field of these two engines never bridged back, so both
        // the url box and the translator fell back to the built-in endpoint on the next start.
        Configuration.Settings.Tools.OpenRouterUrl = Se.Settings.AutoTranslate.OpenRouterUrl;

        Configuration.Settings.Tools.ApiRouteApiKey = Se.Settings.AutoTranslate.ApiRouteApiKey;
        Configuration.Settings.Tools.ApiRouteUrl = Se.Settings.AutoTranslate.ApiRouteUrl;
        Configuration.Settings.Tools.ApiRouteModel = Se.Settings.AutoTranslate.ApiRouteModel;
        Configuration.Settings.Tools.ApiRoutePrompt = Se.Settings.AutoTranslate.ApiRoutePrompt;

        Configuration.Settings.Tools.OpperApiKey = Se.Settings.AutoTranslate.OpperApiKey;
        Configuration.Settings.Tools.OpperUrl = Se.Settings.AutoTranslate.OpperUrl;
        Configuration.Settings.Tools.OpperModel = Se.Settings.AutoTranslate.OpperModel;
        Configuration.Settings.Tools.OpperPrompt = Se.Settings.AutoTranslate.OpperPrompt;

        Configuration.Settings.Tools.LiteLLMApiKey = Se.Settings.AutoTranslate.LiteLLMApiKey;
        Configuration.Settings.Tools.LiteLLMUrl = Se.Settings.AutoTranslate.LiteLLMUrl;
        Configuration.Settings.Tools.LiteLLMModel = Se.Settings.AutoTranslate.LiteLLMModel;
        Configuration.Settings.Tools.LiteLLMPrompt = Se.Settings.AutoTranslate.LiteLLMPrompt;

        Configuration.Settings.Tools.ChatGptApiKey = Se.Settings.AutoTranslate.ChatGptApiKey;
        Configuration.Settings.Tools.ChatGptUrl = Se.Settings.AutoTranslate.ChatGptUrl;
        Configuration.Settings.Tools.ChatGptModel = Se.Settings.AutoTranslate.ChatGptModel;
        Configuration.Settings.Tools.ChatGptPrompt = Se.Settings.AutoTranslate.ChatGptPrompt;

        Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl = Se.Settings.AutoTranslate.OpenAiCompatibleUrl;
        Configuration.Settings.Tools.OpenAiCompatibleTranslateApiKey = Se.Settings.AutoTranslate.OpenAiCompatibleApiKey;
        Configuration.Settings.Tools.OpenAiCompatibleTranslateModel = Se.Settings.AutoTranslate.OpenAiCompatibleModel;
        Configuration.Settings.Tools.OpenAiCompatibleTranslatePrompt = Se.Settings.AutoTranslate.OpenAiCompatiblePrompt;

        Configuration.Settings.Tools.LmStudioApiUrl = Se.Settings.AutoTranslate.LmStudioApiUrl;
        Configuration.Settings.Tools.LmStudioApiKey = Se.Settings.AutoTranslate.LmStudioApiKey;
        Configuration.Settings.Tools.LmStudioModel = Se.Settings.AutoTranslate.LmStudioModel;
        Configuration.Settings.Tools.LmStudioPrompt = Se.Settings.AutoTranslate.LmStudioPrompt;

        // Only the translate-settings dialog writes the llama.cpp prompt back, so without this the
        // saved one is lost on the next start (a curated model's own prompt still takes precedence).
        Configuration.Settings.Tools.LlamaCppPrompt = Se.Settings.AutoTranslate.LlamaCppPrompt;

        Configuration.Settings.Tools.GroqApiKey = Se.Settings.AutoTranslate.GroqApiKey;
        Configuration.Settings.Tools.GroqModel = Se.Settings.AutoTranslate.GroqModel;
        Configuration.Settings.Tools.GroqPrompt = Se.Settings.AutoTranslate.GroqPrompt;
        Configuration.Settings.Tools.GroqUrl = Se.Settings.AutoTranslate.GroqUrl;

        Configuration.Settings.Tools.GoogleApiV2Key = Se.Settings.AutoTranslate.GoogleApiV2Key;

        Configuration.Settings.Tools.MicrosoftTranslatorApiKey = Se.Settings.AutoTranslate.MicrosoftTranslatorApiKey;
        Configuration.Settings.Tools.MicrosoftTranslatorCategory = Se.Settings.AutoTranslate.MicrosoftTranslatorCategory;
        Configuration.Settings.Tools.MicrosoftTranslatorTokenEndpoint = Se.Settings.AutoTranslate.MicrosoftTranslatorTokenEndpoint;
        Configuration.Settings.Tools.MicrosoftTranslatorRegion = Se.Settings.AutoTranslate.MicrosoftTranslatorRegion;

        Configuration.Settings.Tools.AutoTranslateDeepLApiKey = Se.Settings.AutoTranslate.DeepLApiKey;
        Configuration.Settings.Tools.AutoTranslateDeepLUrl = Se.Settings.AutoTranslate.DeepLUrl;
        Configuration.Settings.Tools.AutoTranslateDeepLFormality = Se.Settings.AutoTranslate.DeepLFormality;

        Configuration.Settings.Tools.AutoTranslateLibreUrl = Se.Settings.AutoTranslate.LibreTranslateUrl;

        Configuration.Settings.Tools.AutoTranslateMyMemoryApiKey = Se.Settings.AutoTranslate.MyMemoryApiKey;

        Configuration.Settings.Tools.AutoTranslateLibreApiKey = Se.Settings.AutoTranslate.LibreTranslateApiKey;
        Configuration.Settings.Tools.AutoTranslateLibreUrl = Se.Settings.AutoTranslate.LibreTranslateUrl;

        Configuration.Settings.Tools.AutoTranslateNllbApiUrl = Se.Settings.AutoTranslate.NllbApiUrl;
        Configuration.Settings.Tools.AutoTranslateNllbServeUrl = Se.Settings.AutoTranslate.NllbServeUrl;

        Configuration.Settings.Tools.DeepSeekApiKey = Se.Settings.AutoTranslate.DeepSeekApiKey;
        Configuration.Settings.Tools.DeepSeekUrl = Se.Settings.AutoTranslate.DeepSeekUrl;
        Configuration.Settings.Tools.DeepSeekModel = Se.Settings.AutoTranslate.DeepSeekModel;
        Configuration.Settings.Tools.DeepSeekPrompt = Se.Settings.AutoTranslate.DeepSeekPrompt;

        Configuration.Settings.Tools.NvidiaApiKey = Se.Settings.AutoTranslate.NvidiaApiKey;
        Configuration.Settings.Tools.NvidiaUrl = Se.Settings.AutoTranslate.NvidiaUrl;
        Configuration.Settings.Tools.NvidiaModel = Se.Settings.AutoTranslate.NvidiaModel;
        Configuration.Settings.Tools.NvidiaPrompt = Se.Settings.AutoTranslate.NvidiaPrompt;

        Configuration.Settings.Tools.AutoTranslateMistralApiKey = Se.Settings.Providers.MistralApiKey;
        Configuration.Settings.Tools.AutoTranslateMistralUrl = Se.Settings.AutoTranslate.MistralUrl;
        Configuration.Settings.Tools.AutoTranslateMistralModel = Se.Settings.AutoTranslate.MistralModel;
        Configuration.Settings.Tools.AutoTranslateMistralPrompt = Se.Settings.AutoTranslate.MistralPrompt;

        Configuration.Settings.Tools.PerplexityApiKey = Se.Settings.AutoTranslate.PerplexityApiKey;
        Configuration.Settings.Tools.PerplexityUrl = Se.Settings.AutoTranslate.PerplexityUrl;
        Configuration.Settings.Tools.PerplexityModel = Se.Settings.AutoTranslate.PerplexityModel;
        Configuration.Settings.Tools.PerplexityPrompt = Se.Settings.AutoTranslate.PerplexityPrompt;

        Configuration.Settings.Tools.AnthropicApiKey = Se.Settings.AutoTranslate.AnthropicApiKey;
        Configuration.Settings.Tools.AnthropicApiModel = Se.Settings.AutoTranslate.AnthropicApiModel;
        Configuration.Settings.Tools.AnthropicApiUrl = Se.Settings.AutoTranslate.AnthropicApiUrl;
        Configuration.Settings.Tools.AnthropicPrompt = Se.Settings.AutoTranslate.AnthropicPrompt;

        Configuration.Settings.Tools.BaiduUrl = Se.Settings.AutoTranslate.BaiduUrl;
        Configuration.Settings.Tools.BaiduApiKey = Se.Settings.AutoTranslate.BaiduApiKey;

        Configuration.Settings.Tools.GeminiModel = Se.Settings.AutoTranslate.GeminiModel;
        Configuration.Settings.Tools.GeminiProApiKey = Se.Settings.AutoTranslate.GeminiProApiKey;
        Configuration.Settings.Tools.GeminiPrompt = Se.Settings.AutoTranslate.GeminiPrompt;

        Configuration.Settings.Tools.AutoTranslateCrispAsrExe = Se.Settings.AutoTranslate.CrispAsrExe;
        Configuration.Settings.Tools.AutoTranslateCrispAsrModel = Se.Settings.AutoTranslate.CrispAsrModel;

        Configuration.Settings.Tools.AutoTranslatePapagoApiKeyId = Se.Settings.AutoTranslate.PapagoApiKeyId;
        Configuration.Settings.Tools.AutoTranslatePapagoApiKey = Se.Settings.AutoTranslate.PapagoApiKey;
    }

    public void SaveSettings()
    {
        var translator = SelectedAutoTranslator;
        if (translator == null)
        {
            return;
        }

        var engineType = translator.GetType();
        var apiKey = ApiKeyText ?? string.Empty;
        var apiUrl = ApiUrlText ?? string.Empty;
        var apiModel = ModelText ?? string.Empty;
        var apiId = ApiIdText ?? string.Empty;
        var apiSecret = ApiSecretText ?? string.Empty;

        if (engineType == typeof(GoogleTranslateV2))
        {
            Configuration.Settings.Tools.GoogleApiV2Key = apiKey.Trim();
        }

        if (engineType == typeof(MicrosoftTranslator))
        {
            Configuration.Settings.Tools.MicrosoftTranslatorApiKey = apiKey.Trim();
            Configuration.Settings.Tools.MicrosoftTranslatorRegion = (ApiRegionText ?? string.Empty).Trim();
        }

        if (engineType == typeof(DeepLTranslate))
        {
            Configuration.Settings.Tools.AutoTranslateDeepLUrl = apiUrl.Trim();
            Configuration.Settings.Tools.AutoTranslateDeepLApiKey = apiKey.Trim();
        }

        if (engineType == typeof(LibreTranslate))
        {
            Configuration.Settings.Tools.AutoTranslateLibreUrl = apiUrl.Trim();
            Configuration.Settings.Tools.AutoTranslateLibreApiKey = apiKey.Trim();
        }

        if (engineType == typeof(MyMemoryApi))
        {
            Configuration.Settings.Tools.AutoTranslateMyMemoryApiKey = apiKey.Trim();
        }

        // Both NLLB engines read their base address from Configuration at Initialize; without
        // these blocks the URL typed in the window was never written back, so only a hand-edited
        // settings file could change the endpoint (#12641).
        if (engineType == typeof(NoLanguageLeftBehindApi))
        {
            Configuration.Settings.Tools.AutoTranslateNllbApiUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.NllbApiUrl = apiUrl.Trim();
        }

        if (engineType == typeof(NoLanguageLeftBehindServe))
        {
            Configuration.Settings.Tools.AutoTranslateNllbServeUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.NllbServeUrl = apiUrl.Trim();
        }

        if (engineType == typeof(ChatGptTranslate))
        {
            Configuration.Settings.Tools.ChatGptApiKey = apiKey.Trim();
            Configuration.Settings.Tools.ChatGptUrl = apiUrl.Trim();
            Configuration.Settings.Tools.ChatGptModel = apiModel.Trim();
        }

        if (translator is OpenCodeGoTranslate openCodeGo)
        {
            openCodeGo.GoApiKey = Se.Settings.AutoTranslate.OpenCodeGoApiKey = apiKey.Trim();
            openCodeGo.GoModel = Se.Settings.AutoTranslate.OpenCodeGoModel =
                string.IsNullOrWhiteSpace(apiModel) ? OpenCodeGoTranslate.DefaultModel : apiModel.Trim();
        }

        if (engineType == typeof(OpenAiCompatibleTranslate))
        {
            Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl = apiUrl.Trim();
            Configuration.Settings.Tools.OpenAiCompatibleTranslateApiKey = apiKey.Trim();
            Configuration.Settings.Tools.OpenAiCompatibleTranslateModel = apiModel.Trim();
        }

        if (engineType == typeof(LmStudioTranslate))
        {
            Configuration.Settings.Tools.LmStudioApiUrl = apiUrl.Trim();
            Configuration.Settings.Tools.LmStudioApiKey = apiKey.Trim();
            Configuration.Settings.Tools.LmStudioModel = apiModel.Trim();
        }

        if (engineType == typeof(LlamaCppTranslate) || engineType == typeof(LlamaCppAdvancedTranslate))
        {
            Se.Settings.AutoTranslate.LlamaCppUseRemoteServer = LlamaCppUseRemoteServer;
            if (LlamaCppUseRemoteServer)
            {
                // Remote mode: persist the user-entered endpoint and its optional key.
                Configuration.Settings.Tools.LlamaCppApiUrl = apiUrl.Trim();
                Se.Settings.AutoTranslate.LlamaCppApiUrl = apiUrl.Trim();
                Se.Settings.AutoTranslate.LlamaCppApiKey = apiKey.Trim();
            }
            // Local mode stays server-managed: the API URL is set by LlamaCppServerManager and the
            // model is persisted via OnSelectedLlamaCppModelChanged.

            // Both llama.cpp engines read the key from here. It belongs to the external server:
            // the one Subtitle Edit starts itself asks for none and must not be sent the saved key.
            Configuration.Settings.Tools.LlamaCppApiKey = LlamaCppUseRemoteServer ? apiKey.Trim() : string.Empty;

            // Model-specific prompt/sampling only apply in local mode, where we know which curated
            // model the server runs (e.g. Hy-MT2's trained-in prompt); a remote server's model is
            // unknown and a custom .gguf carries no template, so both fall back to the generic
            // prompt and server-default sampling.
            var curatedModel = LlamaCppUseRemoteServer ? null : SelectedLlamaCppModel?.Model;
            LlamaCppServerManager.ApplyTranslatePromptSettings(curatedModel);
        }
        else
        {
            // Another engine runs no local model either: clear the model-specific prompt/sampling as
            // for a remote server, or the advanced engines send that sampling for every field left unset.
            LlamaCppServerManager.ApplyTranslatePromptSettings(null);
        }

        if (engineType == typeof(OllamaTranslate))
        {
            Configuration.Settings.Tools.OllamaApiUrl = apiUrl.Trim();
            Configuration.Settings.Tools.OllamaApiKey = apiKey.Trim();
            Configuration.Settings.Tools.OllamaModel = apiModel.Trim();
            Se.Settings.AutoTranslate.OllamaUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.OllamaApiKey = apiKey.Trim();
            Se.Settings.AutoTranslate.OllamaModel = apiModel.Trim();
        }

        if (engineType == typeof(OllamaAdvancedTranslate))
        {
            Se.Settings.AutoTranslate.OllamaAdvancedUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.OllamaAdvancedApiKey = apiKey.Trim();
            Se.Settings.AutoTranslate.OllamaAdvancedModel = apiModel.Trim();
        }

        if (engineType == typeof(LmStudioAdvancedTranslate))
        {
            Se.Settings.AutoTranslate.LmStudioAdvancedUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.LmStudioAdvancedApiKey = apiKey.Trim();
            Se.Settings.AutoTranslate.LmStudioAdvancedModel = apiModel.Trim();
        }

        if (engineType == typeof(OpenAiCompatibleAdvancedTranslate))
        {
            Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedApiKey = apiKey.Trim();
            Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedModel = apiModel.Trim();
        }

        if (engineType == typeof(AnthropicTranslate))
        {
            Configuration.Settings.Tools.AnthropicApiKey = apiKey.Trim();
            Configuration.Settings.Tools.AnthropicApiModel = apiModel.Trim();
            Configuration.Settings.Tools.AnthropicApiUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.AnthropicApiUrl = apiUrl.Trim();
        }

        if (engineType == typeof(LaraTranslate))
        {
            Configuration.Settings.Tools.LaraApiId = apiId.Trim();
            Configuration.Settings.Tools.LaraApiSecret = apiSecret.Trim();
            Configuration.Settings.Tools.LaraUrl = Se.Settings.AutoTranslate.LaraUrl.Trim();
            Se.Settings.AutoTranslate.LaraApiId = apiId.Trim();
            Se.Settings.AutoTranslate.LaraApiSecret = apiSecret.Trim();
        }

        if (engineType == typeof(BaiduTranslate))
        {
            var baiduApiKey = $"{apiId.Trim()}|{apiSecret.Trim()}";
            Configuration.Settings.Tools.BaiduUrl = apiUrl.Trim();
            Configuration.Settings.Tools.BaiduApiKey = baiduApiKey;
            Se.Settings.AutoTranslate.BaiduUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.BaiduApiKey = baiduApiKey;
        }

        if (engineType == typeof(PerplexityTranslate))
        {
            Configuration.Settings.Tools.PerplexityApiKey = apiKey.Trim();
            Configuration.Settings.Tools.PerplexityModel = apiModel.Trim();
            Configuration.Settings.Tools.PerplexityUrl = Se.Settings.AutoTranslate.PerplexityUrl.Trim();
        }

        if (engineType == typeof(GroqTranslate))
        {
            Configuration.Settings.Tools.GroqApiKey = apiKey.Trim();
            Configuration.Settings.Tools.GroqModel = apiModel.Trim();
            Configuration.Settings.Tools.GroqUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.GroqUrl = apiUrl.Trim();
        }

        if (engineType == typeof(OpenRouterTranslate))
        {
            Configuration.Settings.Tools.OpenRouterApiKey = apiKey.Trim();
            Configuration.Settings.Tools.OpenRouterModel = apiModel.Trim();
            Configuration.Settings.Tools.OpenRouterUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.OpenRouterUrl = apiUrl.Trim();
        }

        if (engineType == typeof(ApiRouteTranslate))
        {
            Configuration.Settings.Tools.ApiRouteApiKey = apiKey.Trim();
            Configuration.Settings.Tools.ApiRouteModel = apiModel.Trim();
            Configuration.Settings.Tools.ApiRouteUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.ApiRouteUrl = apiUrl.Trim();
        }

        if (engineType == typeof(OpperTranslate))
        {
            Configuration.Settings.Tools.OpperApiKey = apiKey.Trim();
            Configuration.Settings.Tools.OpperModel = apiModel.Trim();
            Configuration.Settings.Tools.OpperUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.OpperUrl = apiUrl.Trim();
        }

        if (engineType == typeof(LiteLLMTranslate))
        {
            Configuration.Settings.Tools.LiteLLMApiKey = apiKey.Trim();
            Configuration.Settings.Tools.LiteLLMModel = apiModel.Trim();
            Configuration.Settings.Tools.LiteLLMUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.LiteLLMUrl = apiUrl.Trim();
        }

        if (engineType == typeof(GeminiTranslate))
        {
            Configuration.Settings.Tools.GeminiProApiKey = apiKey.Trim();
            Configuration.Settings.Tools.GeminiModel = apiModel.Trim();
        }

        if (engineType == typeof(NvidiaTranslate))
        {
            Configuration.Settings.Tools.NvidiaApiKey = apiKey.Trim();
            Configuration.Settings.Tools.NvidiaModel = apiModel.Trim();
            Configuration.Settings.Tools.NvidiaUrl = apiUrl.Trim();
            Se.Settings.AutoTranslate.NvidiaUrl = apiUrl.Trim();
        }

        if (engineType == typeof(MistralTranslate))
        {
            Configuration.Settings.Tools.AutoTranslateMistralApiKey = apiKey.Trim();
            Configuration.Settings.Tools.AutoTranslateMistralUrl = apiUrl.Trim();
            Configuration.Settings.Tools.AutoTranslateMistralModel = apiModel.Trim();
        }

        if (engineType == typeof(DeepSeekTranslate))
        {
            Configuration.Settings.Tools.DeepSeekApiKey = apiKey.Trim();
            Configuration.Settings.Tools.DeepSeekUrl = apiUrl.Trim();
            Configuration.Settings.Tools.DeepSeekModel = apiModel.Trim();
        }

        if (engineType == typeof(PapagoTranslate))
        {
            Configuration.Settings.Tools.AutoTranslatePapagoApiKeyId = apiUrl.Trim();
            Configuration.Settings.Tools.AutoTranslatePapagoApiKey = apiKey.Trim();
        }

        if (engineType == typeof(CrispAsrMadladTranslate))
        {
            Configuration.Settings.Tools.AutoTranslateCrispAsrModel = apiModel.Trim();
        }


        Se.Settings.AutoTranslate.AutoTranslateLastName = SelectedAutoTranslator.Name;
        if (TranslateInPlaceIsVisible)
        {
            Se.Settings.AutoTranslate.TranslateSelectedLinesInPlace = TranslateInPlace;
        }
        Se.Settings.AutoTranslate.AutoTranslateLastSource = SelectedSourceLanguage?.Code ?? string.Empty;
        Se.Settings.AutoTranslate.AutoTranslateLastTarget = SelectedTargetLanguage?.Code ?? string.Empty;

        Se.Settings.AutoTranslate.OllamaUrl = Configuration.Settings.Tools.OllamaApiUrl;
        Se.Settings.AutoTranslate.OllamaModel = Configuration.Settings.Tools.OllamaModel;
        Se.Settings.AutoTranslate.OllamaPrompt = Configuration.Settings.Tools.OllamaPrompt;

        Se.Settings.Providers.OpenRouterApiKey = Configuration.Settings.Tools.OpenRouterApiKey;
        Se.Settings.AutoTranslate.OpenRouterModel = Configuration.Settings.Tools.OpenRouterModel;
        Se.Settings.AutoTranslate.OpenRouterPrompt = Configuration.Settings.Tools.OpenRouterPrompt;

        Se.Settings.AutoTranslate.ApiRouteApiKey = Configuration.Settings.Tools.ApiRouteApiKey;
        Se.Settings.AutoTranslate.ApiRouteUrl = Configuration.Settings.Tools.ApiRouteUrl;
        Se.Settings.AutoTranslate.ApiRouteModel = Configuration.Settings.Tools.ApiRouteModel;
        Se.Settings.AutoTranslate.ApiRoutePrompt = Configuration.Settings.Tools.ApiRoutePrompt;

        Se.Settings.AutoTranslate.OpperApiKey = Configuration.Settings.Tools.OpperApiKey;
        Se.Settings.AutoTranslate.OpperUrl = Configuration.Settings.Tools.OpperUrl;
        Se.Settings.AutoTranslate.OpperModel = Configuration.Settings.Tools.OpperModel;
        Se.Settings.AutoTranslate.OpperPrompt = Configuration.Settings.Tools.OpperPrompt;

        Se.Settings.AutoTranslate.LiteLLMApiKey = Configuration.Settings.Tools.LiteLLMApiKey;
        Se.Settings.AutoTranslate.LiteLLMUrl = Configuration.Settings.Tools.LiteLLMUrl;
        Se.Settings.AutoTranslate.LiteLLMModel = Configuration.Settings.Tools.LiteLLMModel;
        Se.Settings.AutoTranslate.LiteLLMPrompt = Configuration.Settings.Tools.LiteLLMPrompt;

        Se.Settings.AutoTranslate.ChatGptApiKey = Configuration.Settings.Tools.ChatGptApiKey;
        Se.Settings.AutoTranslate.ChatGptUrl = Configuration.Settings.Tools.ChatGptUrl;
        Se.Settings.AutoTranslate.ChatGptModel = Configuration.Settings.Tools.ChatGptModel;
        Se.Settings.AutoTranslate.ChatGptPrompt = Configuration.Settings.Tools.ChatGptPrompt;

        Se.Settings.AutoTranslate.OpenAiCompatibleUrl = Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl;
        Se.Settings.AutoTranslate.OpenAiCompatibleApiKey = Configuration.Settings.Tools.OpenAiCompatibleTranslateApiKey;
        Se.Settings.AutoTranslate.OpenAiCompatibleModel = Configuration.Settings.Tools.OpenAiCompatibleTranslateModel;
        Se.Settings.AutoTranslate.OpenAiCompatiblePrompt = Configuration.Settings.Tools.OpenAiCompatibleTranslatePrompt;

        Se.Settings.AutoTranslate.LmStudioApiUrl = Configuration.Settings.Tools.LmStudioApiUrl;
        Se.Settings.AutoTranslate.LmStudioApiKey = Configuration.Settings.Tools.LmStudioApiKey;
        Se.Settings.AutoTranslate.LmStudioModel = Configuration.Settings.Tools.LmStudioModel;
        Se.Settings.AutoTranslate.LmStudioPrompt = Configuration.Settings.Tools.LmStudioPrompt;

        Se.Settings.AutoTranslate.GroqApiKey = Configuration.Settings.Tools.GroqApiKey;
        Se.Settings.AutoTranslate.GroqModel = Configuration.Settings.Tools.GroqModel;
        Se.Settings.AutoTranslate.GroqPrompt = Configuration.Settings.Tools.GroqPrompt;

        Se.Settings.AutoTranslate.GoogleApiV2Key = Configuration.Settings.Tools.GoogleApiV2Key;

        Se.Settings.AutoTranslate.MicrosoftTranslatorApiKey = Configuration.Settings.Tools.MicrosoftTranslatorApiKey;
        Se.Settings.AutoTranslate.MicrosoftTranslatorCategory = Configuration.Settings.Tools.MicrosoftTranslatorCategory;
        Se.Settings.AutoTranslate.MicrosoftTranslatorTokenEndpoint = Configuration.Settings.Tools.MicrosoftTranslatorTokenEndpoint;
        Se.Settings.AutoTranslate.MicrosoftTranslatorRegion = Configuration.Settings.Tools.MicrosoftTranslatorRegion;

        Se.Settings.AutoTranslate.DeepLApiKey = Configuration.Settings.Tools.AutoTranslateDeepLApiKey;
        Se.Settings.AutoTranslate.DeepLUrl = Configuration.Settings.Tools.AutoTranslateDeepLUrl;
        Se.Settings.AutoTranslate.DeepLFormality = Configuration.Settings.Tools.AutoTranslateDeepLFormality;

        Se.Settings.AutoTranslate.LibreTranslateUrl = Configuration.Settings.Tools.AutoTranslateLibreUrl;

        Se.Settings.AutoTranslate.MyMemoryApiKey = Configuration.Settings.Tools.AutoTranslateMyMemoryApiKey;

        Se.Settings.AutoTranslate.LibreTranslateApiKey = Configuration.Settings.Tools.AutoTranslateLibreApiKey;
        Se.Settings.AutoTranslate.LibreTranslateUrl = Configuration.Settings.Tools.AutoTranslateLibreUrl;

        Se.Settings.AutoTranslate.NllbApiUrl = Configuration.Settings.Tools.AutoTranslateNllbApiUrl;
        Se.Settings.AutoTranslate.NllbServeUrl = Configuration.Settings.Tools.AutoTranslateNllbServeUrl;

        Se.Settings.AutoTranslate.DeepSeekApiKey = Configuration.Settings.Tools.DeepSeekApiKey;
        Se.Settings.AutoTranslate.DeepSeekUrl = Configuration.Settings.Tools.DeepSeekUrl;
        Se.Settings.AutoTranslate.DeepSeekModel = Configuration.Settings.Tools.DeepSeekModel;
        Se.Settings.AutoTranslate.DeepSeekPrompt = Configuration.Settings.Tools.DeepSeekPrompt;

        Se.Settings.AutoTranslate.NvidiaApiKey = Configuration.Settings.Tools.NvidiaApiKey;
        Se.Settings.AutoTranslate.NvidiaUrl = Configuration.Settings.Tools.NvidiaUrl;
        Se.Settings.AutoTranslate.NvidiaModel = Configuration.Settings.Tools.NvidiaModel;
        Se.Settings.AutoTranslate.NvidiaPrompt = Configuration.Settings.Tools.NvidiaPrompt;

        Se.Settings.Providers.MistralApiKey = Configuration.Settings.Tools.AutoTranslateMistralApiKey;
        Se.Settings.AutoTranslate.MistralUrl = Configuration.Settings.Tools.AutoTranslateMistralUrl;
        Se.Settings.AutoTranslate.MistralModel = Configuration.Settings.Tools.AutoTranslateMistralModel;
        Se.Settings.AutoTranslate.MistralPrompt = Configuration.Settings.Tools.AutoTranslateMistralPrompt;

        Se.Settings.AutoTranslate.AnthropicApiKey = Configuration.Settings.Tools.AnthropicApiKey;
        Se.Settings.AutoTranslate.AnthropicApiModel = Configuration.Settings.Tools.AnthropicApiModel;
        Se.Settings.AutoTranslate.AnthropicApiUrl = Configuration.Settings.Tools.AnthropicApiUrl;
        Se.Settings.AutoTranslate.AnthropicPrompt = Configuration.Settings.Tools.AnthropicPrompt;

        Se.Settings.AutoTranslate.BaiduUrl = Configuration.Settings.Tools.BaiduUrl;
        Se.Settings.AutoTranslate.BaiduApiKey = Configuration.Settings.Tools.BaiduApiKey;

        Se.Settings.AutoTranslate.GeminiModel = Configuration.Settings.Tools.GeminiModel;
        Se.Settings.AutoTranslate.GeminiProApiKey = Configuration.Settings.Tools.GeminiProApiKey;
        Se.Settings.AutoTranslate.GeminiPrompt = Configuration.Settings.Tools.GeminiPrompt;

        Se.Settings.AutoTranslate.CrispAsrExe = Configuration.Settings.Tools.AutoTranslateCrispAsrExe;
        Se.Settings.AutoTranslate.CrispAsrModel = Configuration.Settings.Tools.AutoTranslateCrispAsrModel;

        Se.Settings.AutoTranslate.PapagoApiKeyId = Configuration.Settings.Tools.AutoTranslatePapagoApiKeyId;
        Se.Settings.AutoTranslate.PapagoApiKey = Configuration.Settings.Tools.AutoTranslatePapagoApiKey;

        // Perplexity was the only engine missing from this block, so its API key, model and URL
        // were read from Se.Settings on open but only ever written to the libse-side settings -
        // and lost on restart.
        Se.Settings.AutoTranslate.PerplexityApiKey = Configuration.Settings.Tools.PerplexityApiKey;
        Se.Settings.AutoTranslate.PerplexityUrl = Configuration.Settings.Tools.PerplexityUrl;
        Se.Settings.AutoTranslate.PerplexityModel = Configuration.Settings.Tools.PerplexityModel;
        Se.Settings.AutoTranslate.PerplexityPrompt = Configuration.Settings.Tools.PerplexityPrompt;

        Se.SaveSettings();
    }

    private void UpdateSourceLanguages(IAutoTranslator autoTranslator)
    {
        UpdateSourceLanguages(autoTranslator, SourceLanguages);
    }

    private void UpdateSourceLanguages(IAutoTranslator autoTranslator, ObservableCollection<TranslationPair> sourceLanguages)
    {
        SourceLanguages.Clear();
        if (autoTranslator == null)
        {
            return;
        }

        foreach (var language in LanguageFavoritesHelper.Order(autoTranslator.GetSupportedSourceLanguages(), p => p.Code))
        {
            SourceLanguages.Add(language);
        }

        var sourceLanguageCode = EvaluateDefaultSourceLanguageCode(_subtitle.OriginalEncoding, _subtitle, sourceLanguages);
        SelectedSourceLanguage = FindLanguage(SourceLanguages, sourceLanguageCode);

        if (SelectedSourceLanguage == null)
        {
            var last = NormalizeSavedLanguageCode(Se.Settings.AutoTranslate.AutoTranslateLastSource,
                Se.Settings.AutoTranslate.AutoTranslateLastName);
            SelectedSourceLanguage = FindLanguage(SourceLanguages, last);
        }

        // Never silently pick an arbitrary first item (e.g. Abkhaz for Chinese).
        SelectedSourceLanguage ??= FindLanguage(SourceLanguages, "en");
        SelectedSourceLanguage ??= SourceLanguages.FirstOrDefault();
    }

    private void UpdateTargetLanguages(IAutoTranslator autoTranslator)
    {
        TargetLanguages.Clear();
        if (autoTranslator == null)
        {
            return;
        }

        foreach (var language in LanguageFavoritesHelper.Order(autoTranslator.GetSupportedTargetLanguages(), p => p.Code))
        {
            TargetLanguages.Add(language);
        }

        SelectedTargetLanguage = FindDefaultTargetLanguage(
            TargetLanguages,
            SelectedSourceLanguage,
            Se.Settings.AutoTranslate.AutoTranslateLastTarget,
            Se.Language.CultureName,
            Se.Settings.AutoTranslate.AutoTranslateLastSource,
            System.Globalization.CultureInfo.CurrentUICulture.Name,
            Se.Settings.AutoTranslate.AutoTranslateLastName);
    }

    /// <summary>
    /// Applies a manual edit of a translation cell. An edit can add the first translation (enables
    /// OK) or clear the last one (disables it again, as there is nothing left to apply).
    /// </summary>
    public void OnTranslationEdited(TranslateRow row, string text)
    {
        row.TranslatedText = text;
        if (_processedRows.Contains(row))
        {
            RefreshUnchangedTranslations([row]);
        }

        HasTranslatedSomething = HasUsableTranslation;
        if (_dictionaryMatches.ContainsKey(row))
        {
            // An edit by the user counts as having checked the dictionary's choice.
            MarkDictionaryMatchChecked(row);
            SyncDictionaryMarker(row);
            RefreshDictionaryCounts();
            if (ReferenceEquals(row, SelectedTranslateRow))
            {
                RefreshDictionarySelection();
            }
        }
    }

    private readonly HashSet<TranslateRow> _processedRows = new();
    private readonly HashSet<TranslateRow> _unchangedTranslations = new();

    public bool ShowUnchangedTranslations => !IsProgressEnabled && _unchangedTranslations.Count > 0;
    public string UnchangedTranslationsText => string.Format(Se.Language.Translate.UnchangedTranslationsX, _unchangedTranslations.Count);

    // A name can legitimately be the same in both languages. Offer review rather than
    // treating the translation as an error or automatically sending it again.
    internal static bool IsUnchangedTranslation(TranslateRow row)
    {
        // Translators can rewrap the same words or reorder equivalent formatting tags.
        var source = HtmlUtil.RemoveHtmlTags(row.Text, true);
        var translation = HtmlUtil.RemoveHtmlTags(row.TranslatedText, true);
        return (source == translation || Words(source).SequenceEqual(Words(translation))) &&
               source.EnumerateRunes().Any(Rune.IsLetter) &&
               !MergeAndSplitHelper.IsKeptUntranslated(row.Text);

        static string[] Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    }

    private void RefreshUnchangedTranslations(IEnumerable<TranslateRow>? changedRows = null)
    {
        if (changedRows == null)
        {
            _unchangedTranslations.Clear();
        }

        foreach (var row in changedRows ?? _processedRows)
        {
            if (IsUnchangedTranslation(row))
            {
                _unchangedTranslations.Add(row);
            }
            else
            {
                _unchangedTranslations.Remove(row);
            }
        }

        OnPropertyChanged(nameof(ShowUnchangedTranslations));
        OnPropertyChanged(nameof(UnchangedTranslationsText));
    }

    [RelayCommand]
    private void SelectAllUnchangedTranslations()
    {
        if (!ShowUnchangedTranslations || RowGrid?.SelectedItems is not { } selection)
        {
            return;
        }

        selection.Clear();
        foreach (var row in Rows.Where(_unchangedTranslations.Contains))
        {
            selection.Add(row);
        }

        if (RowGrid.SelectedItem is TranslateRow first)
        {
            RowGrid.ScrollIntoView(first);
        }
    }

    [RelayCommand]
    private async Task RetryUnchangedTranslations()
    {
        if (_translationInProgress || !ShowUnchangedTranslations)
        {
            return;
        }

        // An empty selection means translate the whole file. Only submit flagged rows.
        var indices = Enumerable.Range(0, Rows.Count).Where(i => _unchangedTranslations.Contains(Rows[i])).ToList();
        if (indices.Count > 0)
        {
            await DoTranslate(onlyCurrentLine: false, indices);
        }
    }

    [RelayCommand]
    private void SelectNextUnchangedTranslation()
    {
        var current = SelectedTranslateRow == null ? -1 : Rows.IndexOf(SelectedTranslateRow);
        for (var offset = 1; offset <= Rows.Count; offset++)
        {
            var index = (current + offset) % Rows.Count;
            if (_unchangedTranslations.Contains(Rows[index]))
            {
                SelectAndScrollToRow(index);
                return;
            }
        }
    }

    [RelayCommand]
    private void Ok()
    {
        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        var wasTranslating = !IsTranslateEnabled;
        _abort = true;
        _cancellationTokenSource.Cancel();
        IsProgressEnabled = false;

        if (IsTranslateEnabled)
        {
            Window?.Close();
            return;
        }

        if (wasTranslating)
        {
            StatusText = Se.Language.Translate.TranslationCancelled;
            StopLocalLlamaCppServerAfterCancel();
        }
    }

    /// <summary>
    /// Cancelling a local llama.cpp translation also stops the SE-managed server, so the model's
    /// RAM/VRAM is released right away instead of after the app closes (#13830). Only mid-run: a
    /// server left idle by a completed translation stays warm (Stop server button / app exit).
    /// The next translate run auto-restarts it.
    /// </summary>
    private void StopLocalLlamaCppServerAfterCancel()
    {
        if (SelectedAutoTranslator is not (LlamaCppTranslate or LlamaCppAdvancedTranslate) ||
            LlamaCppUseRemoteServer ||
            !LlamaCppServerManager.IsServerRunning)
        {
            return;
        }

        // Off the UI thread - StopServer kills the process and waits up to 2 s for it to exit.
        _ = Task.Run(() =>
        {
            LlamaCppServerManager.StopServer();
            Dispatcher.UIThread.Post(UpdateLlamaCppServerButtonText);
        });
    }

    [RelayCommand]
    private void SwapLanguages()
    {
        if (SelectedSourceLanguage == null || SelectedTargetLanguage == null)
        {
            return;
        }

        var sourceCode = SelectedSourceLanguage.Code;
        var targetCode = SelectedTargetLanguage.Code;

        var newSource = SourceLanguages.FirstOrDefault(p => p.Code == targetCode);
        var newTarget = TargetLanguages.FirstOrDefault(p => p.Code == sourceCode);

        if (newSource != null)
        {
            SelectedSourceLanguage = newSource;
        }

        if (newTarget != null)
        {
            SelectedTargetLanguage = newTarget;
        }
    }

    [RelayCommand]
    private async Task OpenSettings()
    {
        await _windowService.ShowDialogAsync<TranslateSettingsWindow, TranslateSettingsViewModel>(Window!, vm =>
        {
            vm.LoadValues(SelectedAutoTranslator);
        });
    }

    [RelayCommand]
    private async Task GoToAutoTranslatorUri()
    {
        var autoTranslator = SelectedAutoTranslator;
        if (autoTranslator == null)
        {
            return;
        }

        await Window!.Launcher.LaunchUriAsync(new System.Uri(autoTranslator.Url));
    }

    [RelayCommand]
    private async Task Translate()
    {
        await DoTranslate(onlyCurrentLine: false);
    }

    [RelayCommand]
    private async Task TranslateRow()
    {
        // Ignore while a translation is running - flipping _onlyCurrentLine here would
        // switch the in-flight loop into single-line mode instead of translating a row.
        if (_translationInProgress)
        {
            return;
        }

        await DoTranslate(onlyCurrentLine: true);
    }

    [RelayCommand]
    private async Task TranslateRows()
    {
        // Same guard as TranslateRow - a running translation must not be switched to selected-rows mode.
        if (_translationInProgress)
        {
            return;
        }

        var indices = RowGrid?.SelectedItems?
            .OfType<TranslateRow>()
            .Select(row => Rows.IndexOf(row))
            .Where(index => index >= 0)
            .Distinct()
            .OrderBy(index => index)
            .ToList() ?? new List<int>();
        if (indices.Count == 0)
        {
            return;
        }

        await DoTranslate(onlyCurrentLine: false, indices);
    }

    [RelayCommand]
    private async Task BrowseModel()
    {
        // OpenAI-compatible servers list their models at GET {base}/v1/models; Ollama uses /api/tags.
        var isOpenAiStyle = SelectedAutoTranslator is OpenAiCompatibleTranslate or OpenAiCompatibleAdvancedTranslate or LmStudioTranslate or LmStudioAdvancedTranslate or LiteLLMTranslate;
        var apiKey = ApiKeyText; // a server that asks for a key asks for it on the model list too
        var result = await _windowService.ShowDialogAsync<PickOllamaModelWindow, PickOllamaModelViewModel>(Window!, vm =>
        {
            if (SelectedAutoTranslator is OpenCodeGoTranslate)
            {
                vm.InitializeOpenAiCompatible(Se.Language.General.PickModel, ModelText, OpenCodeGoTranslate.ModelsUrl, apiKey: null, modelType: "chat");
            }
            else if (isOpenAiStyle)
            {
                vm.InitializeOpenAiCompatible(Se.Language.General.PickModel, ModelText, ApiUrlText, apiKey);
            }
            else
            {
                vm.Initialize(Se.Language.General.PickOllamaModel, ModelText, ApiUrlText, apiKey: apiKey);
            }
        });

        if (result is { OkPressed: true, SelectedModel: not null })
        {
            ModelText = result.SelectedModel;
            SaveSettings();
        }
    }

    [RelayCommand]
    private async Task DownloadCrispAsr()
    {
        if (Window == null)
        {
            return;
        }

        var downloadedModelName = await CrispAsrTranslateDownloadHelper.DownloadAsync(
            Window, _windowService, SelectedCrispAsrModel?.Model.Name, autoStartModelDownload: true);
        if (downloadedModelName != null)
        {
            PopulateCrispAsrModels(downloadedModelName);
            SaveSettings();
        }

        RefreshDownloadDots?.Invoke();
        RefreshEngineUpdateButton();
    }

    [RelayCommand]
    private async Task UpdateEngine()
    {
        if (Window == null)
        {
            return;
        }

        if (SelectedAutoTranslator is CrispAsrMadladTranslate)
        {
            await UpdateCrispAsrEngineAsync();
        }
        else if (SelectedAutoTranslator is LlamaCppTranslate or LlamaCppAdvancedTranslate && GetLlamaCppEngineUpdate() is var (key, _))
        {
            await UpdateLlamaCppEngineAsync(key);
        }
    }

    private async Task UpdateCrispAsrEngineAsync()
    {
        var updated = await CrispAsrTranslateDownloadHelper.UpdateEngineAsync(Window!, _windowService);
        if (updated)
        {
            PopulateCrispAsrModels(SelectedCrispAsrModel?.Model.Name);
            SaveSettings();
        }

        RefreshDownloadDots?.Invoke();
        RefreshEngineUpdateButton();
    }

    // Shows the "Update" button next to the engine combo only when the selected SE-managed engine is
    // installed but outdated (the amber status dot): CrispASR/MADLAD or llama.cpp. Cloud/API translators
    // have no local binary to update, so the button stays hidden for them.
    private void RefreshEngineUpdateButton()
    {
        EngineUpdateButtonIsVisible = SelectedAutoTranslator switch
        {
            CrispAsrMadladTranslate => CrispAsrTranslateDownloadHelper.IsEngineUpdateAvailable(),
            LlamaCppTranslate => GetLlamaCppEngineUpdate() != null,
            LlamaCppAdvancedTranslate => GetLlamaCppEngineUpdate() != null,
            _ => false,
        };
    }

    private void PopulateCrispAsrModels(string? selectModelName)
    {
        SelectedCrispAsrModel = CrispAsrTranslateDownloadHelper.PopulateModels(CrispAsrModels, selectModelName);
    }

    partial void OnSelectedCrispAsrModelChanged(SpeechToTextModelDisplay? value)
    {
        UpdateCrispAsrDownloadButtonText();

        if (value == null)
        {
            return;
        }

        ModelText = new CrispAsrMadlad().GetModelForCmdLine(value.Model.Name);
    }

    // "Download" when the selected model is not on disk, "Re-download" when it is.
    private void UpdateCrispAsrDownloadButtonText()
    {
        var selected = SelectedCrispAsrModel;
        CrispAsrDownloadButtonText = selected != null && selected.Engine.IsModelInstalled(selected.Model)
            ? Se.Language.General.Redownload
            : Se.Language.General.Download;
    }

    private async Task<bool> EnsureCrispAsrReady()
    {
        if (Window == null)
        {
            return false;
        }

        var ready = await CrispAsrTranslateDownloadHelper.EnsureReadyAsync(Window, _windowService, SelectedCrispAsrModel?.Model.Name);
        if (ready)
        {
            PopulateCrispAsrModels(Path.GetFileName(Se.Settings.AutoTranslate.CrispAsrModel ?? string.Empty));
        }

        RefreshDownloadDots?.Invoke();
        RefreshEngineUpdateButton();
        return ready;
    }

    partial void OnSelectedLlamaCppModelChanged(LlamaCppModelDisplay? value)
    {
        UpdateLlamaCppDownloadButtonText();

        if (value == null)
        {
            return;
        }

        Se.Settings.AutoTranslate.LlamaCppModel = LlamaCppServerManager.GetModelPath(value.Model.FileName);
    }

    // "Download" when the selected model is not on disk, "Re-download" when it is.
    private void UpdateLlamaCppDownloadButtonText()
    {
        var model = SelectedLlamaCppModel?.Model;
        LlamaCppDownloadButtonText = model != null && LlamaCppServerManager.IsModelInstalled(model)
            ? Se.Language.General.Redownload
            : Se.Language.General.Download;
    }

    private void UpdateLlamaCppServerButtonText()
    {
        LlamaCppServerButtonText = LlamaCppServerManager.IsServerRunning ? Se.Language.General.StopServer : Se.Language.General.StartServer;

        // The SE-managed server runs on a random free port, not the URL from remote-server mode -
        // surface the live endpoint so the two are not mistaken for each other (#13830).
        LlamaCppServerUrlInfo = LlamaCppServerManager.IsServerRunning
            ? string.Format(Se.Language.Translate.ServerRunningAtX, LlamaCppServerManager.ApiUrl)
            : null;
    }

    [RelayCommand]
    private async Task DownloadLlamaCpp()
    {
        if (Window == null)
        {
            return;
        }

        var model = SelectedLlamaCppModel?.Model;
        var forceModelDownload = false;
        if (model != null && LlamaCppServerManager.IsModelInstalled(model.FileName))
        {
            var answer = await MessageBox.Show(
                Window!,
                Se.Language.General.Download,
                string.Format(Se.Language.Translate.XIsAlreadyDownloadedReDownload, model.DisplayName),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            forceModelDownload = true;
        }

        var downloaded = await LlamaCppDownloadHelper.DownloadAsync(Window, _windowService, model, forceModelDownload: forceModelDownload);
        if (downloaded != null)
        {
            var selectName = string.IsNullOrEmpty(downloaded) ? model?.FileName : downloaded;
            SelectedLlamaCppModel = LlamaCppDownloadHelper.PopulateModels(LlamaCppModels, GetLlamaCppModelsForEngine(), selectName);
        }

        RefreshDownloadDots?.Invoke();
    }

    /// <summary>
    /// The llama.cpp model list for the currently selected engine: everything for the regular
    /// engine, but no completion-only models (MiLMMT-46) for the advanced engine - they cannot
    /// follow its JSON batch protocol and reply with well-formed JSON holding the untranslated
    /// source lines, which would land in the grid as a "successful" batch.
    /// </summary>
    private IReadOnlyList<LlamaCppModel> GetLlamaCppModelsForEngine()
    {
        var models = LlamaCppServerManager.GetAllTranslateModels();
        return SelectedAutoTranslator is LlamaCppAdvancedTranslate
            ? models.Where(m => !m.CompletionOnly).ToList()
            : models;
    }

    /// <summary>
    /// Opens the CrispASR engine settings dialog (installed build, pinned release, install status),
    /// which is where the MADLAD build is switched.
    /// </summary>
    [RelayCommand]
    private async Task ShowCrispAsrEngineSettings()
    {
        if (Window == null)
        {
            return;
        }

        await CrispAsrTranslateDownloadHelper.ShowEngineSettingsAsync(Window, _windowService);
        RefreshDownloadDots?.Invoke();
        RefreshEngineUpdateButton();
    }

    /// <summary>
    /// Opens the llama.cpp engine settings dialog (installed backend, pinned release, install status).
    /// Its download button routes back through <see cref="UpdateLlamaCppEngineAsync"/> so the running
    /// server is stopped first and the model list and status dots refresh afterwards.
    /// </summary>
    [RelayCommand]
    private async Task ShowLlamaCppEngineSettings()
    {
        if (Window == null)
        {
            return;
        }

        await _windowService.ShowDialogAsync<LlamaCppEngineSettingsWindow, LlamaCppEngineSettingsViewModel>(
            Window!,
            vm => vm.Initialize(() => UpdateLlamaCppEngineAsync(string.Empty, askForBuild: true)));

        RefreshDownloadDots?.Invoke();
        RefreshEngineUpdateButton();
    }

    /// <summary>
    /// Opens the advanced engine's batch/context/sampling settings dialog (the sub-window of the
    /// "llama.cpp advanced" engine).
    /// </summary>
    [RelayCommand]
    private async Task ShowLlamaCppAdvancedSettings()
    {
        if (Window == null)
        {
            return;
        }

        // Generate with AI sends the dialog's Extra request JSON as it stands in the box, saved or not.
        await _windowService.ShowDialogAsync<LlamaCppAdvancedSettingsWindow, LlamaCppAdvancedSettingsViewModel>(
            Window!,
            vm => vm.Initialize(_subtitle.Paragraphs.Count > 0
                ? new AiReviewContextGenerate((owner, progress, cancellationToken) => GenerateLlamaCppAdvancedSynopsisAsync(owner, progress, cancellationToken, vm.RequestJson))
                : null,
                SelectedSourceLanguage?.Code,
                SelectedTargetLanguage?.Code));
    }

    /// <summary>
    /// "Generate with AI" in the advanced settings (#16589): drafts names, terms and a synopsis
    /// from the whole subtitle with the selected engine's model, like AI review's reference context.
    /// llama.cpp advanced uses the local model, or its external server when one is set; the other
    /// advanced engines use their own server. The requests carry the dialog's Extra request JSON, as
    /// the translate requests do.
    /// </summary>
    internal async Task<string?> GenerateLlamaCppAdvancedSynopsisAsync(Window owner, Action<int, int> progress, CancellationToken cancellationToken, string? extraRequestJson = null)
    {
        if (_cancellationTokenSource.IsCancellationRequested)
        {
            _cancellationTokenSource = new CancellationTokenSource();
        }

        // The dialog checks the box on OK, which has not happened yet: the same check, before any
        // server is started or asked.
        var requestJsonError = LlamaCppAdvancedClient.ValidateRequestJson(extraRequestJson);
        if (requestJsonError != null)
        {
            await MessageBox.Show(owner, Se.Language.Translate.ExtraRequestJson, requestJsonError, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return null;
        }

        string url;
        var model = string.Empty;
        string? apiKey = null;
        string modelForLog;
        if (SelectedAutoTranslator is AdvancedTranslatorBase advanced && (advanced is not LlamaCppAdvancedTranslate || LlamaCppUseRemoteServer))
        {
            // Ollama, LM Studio and OpenAI Compatible advanced, and llama.cpp advanced with an external
            // server: the endpoint, model and key in the boxes, saved first so a value typed but not
            // yet run is the one asked.
            SaveSettings();
            var endpoint = advanced.GetEndpoint();
            url = endpoint.Url;
            model = endpoint.Model ?? string.Empty;
            apiKey = endpoint.ApiKey;
            modelForLog = $"{advanced.Name} {url} {model}".TrimEnd();
        }
        else
        {
            if (!await EnsureLlamaCppReady(owner))
            {
                return null;
            }

            url = LlamaCppServerManager.ApiUrl;
            modelForLog = SelectedLlamaCppModel?.Model?.FileName ?? string.Empty;
        }

        var lines = new List<string>();
        foreach (var p in _subtitle.Paragraphs)
        {
            var text = HtmlUtil.RemoveHtmlTags(p.Text ?? string.Empty, true)
                .Replace(Environment.NewLine, " ")
                .Replace('\n', ' ')
                .Trim();
            if (text.Length > 0)
            {
                lines.Add(string.IsNullOrWhiteSpace(p.Actor) ? text : $"[{p.Actor.Trim()}] {text}");
            }
        }

        // The source combo may say "auto", so name the language the subtitle is actually in.
        var languageName = LanguageAutoDetect.AutoDetectGoogleLanguage(_subtitle);
        try
        {
            var name = System.Globalization.CultureInfo.GetCultureInfo(languageName).EnglishName;
            var idx = name.IndexOf(" (", StringComparison.Ordinal);
            languageName = idx > 0 ? name.Substring(0, idx) : name;
        }
        catch (System.Globalization.CultureNotFoundException)
        {
            // keep the code
        }

        // The advanced server runs with the user's context size (2048-262144), so the parts and the
        // answer must fit it - a fixed 3000-token part plus an uncapped reply overflowed 4096 (#16701).
        var contextSize = Math.Clamp(Se.Settings.AutoTranslate.LlamaCppAdvanced.ContextSize, 2048, 262144);
        using var client = new AiReviewClient { Log = s => Se.WriteToolsLog(s, true), ExtraRequestJson = extraRequestJson?.Trim() ?? string.Empty };
        Se.WriteToolsLog($"Advanced translate - Generate with AI: model {modelForLog}, server context size {contextSize}");
        return await AiReviewContextGenerator.GenerateAsync(lines, languageName,
            (systemPrompt, userContent, jsonObject, ct) => client.ChatAsync(url, model, systemPrompt, userContent, ct, apiKey, jsonObject, AiReviewContextGenerator.MaxAnswerTokens),
            progress, cancellationToken, (s, force) => Se.WriteToolsLog(s, force), AiReviewContextGenerator.TokensPerPartForContextSize(contextSize));
    }

    [RelayCommand]
    private async Task OpenLlamaCppModelsFolder()
    {
        if (Window == null)
        {
            return;
        }

        try
        {
            await _folderHelper.OpenFolder(Window, LlamaCppServerManager.GetAndCreateModelsFolder());
        }
        catch
        {
            // best-effort - the path itself is shown in the model combo, so a silent failure is OK
        }
    }

    [RelayCommand]
    private async Task ToggleLlamaCppServer()
    {
        if (Window == null)
        {
            return;
        }

        if (LlamaCppServerManager.IsServerRunning)
        {
            LlamaCppServerManager.StopServer();
            UpdateLlamaCppServerButtonText();
            return;
        }

        // A cancelled translation (or Escape) leaves the shared token source cancelled;
        // EnsureLlamaCppReady would then fail immediately with a dead token.
        if (_cancellationTokenSource.IsCancellationRequested)
        {
            _cancellationTokenSource = new CancellationTokenSource();
        }

        await EnsureLlamaCppReady();
        UpdateLlamaCppServerButtonText();
    }

    private async Task<bool> EnsureLlamaCppReady(Window? owner = null)
    {
        owner ??= Window;
        if (owner == null)
        {
            return false;
        }

        var model = SelectedLlamaCppModel?.Model;
        if (model == null)
        {
            return false;
        }

        if (!await LlamaCppDownloadHelper.EnsureReadyAsync(owner, _windowService, model.FileName))
        {
            return false;
        }

        SelectedLlamaCppModel = LlamaCppDownloadHelper.PopulateModels(LlamaCppModels, GetLlamaCppModelsForEngine(), model.FileName);
        RefreshDownloadDots?.Invoke();

        try
        {
            // The advanced engine stuffs history/synopsis/glossary into every request, so it gets
            // a user-configurable (default larger) server context; everything else keeps the default.
            var isAdvanced = SelectedAutoTranslator is LlamaCppAdvancedTranslate;
            var contextSize = isAdvanced
                ? Math.Clamp(Se.Settings.AutoTranslate.LlamaCppAdvanced.ContextSize, 2048, 262144)
                : LlamaCppServerManager.DefaultContextSize;
            var extraArguments = isAdvanced ? Se.Settings.AutoTranslate.LlamaCppAdvanced.ServerArguments : null;
            var extraArgumentsOnly = isAdvanced && Se.Settings.AutoTranslate.LlamaCppAdvanced.ServerArgumentsOnly;
            await LlamaCppServerManager.EnsureServerRunningAsync(model, _cancellationTokenSource.Token, contextSize, extraArguments, extraArgumentsOnly);
        }
        catch (Exception ex)
        {
            await MessageBox.Show(
                owner,
                Se.Language.General.Error,
                ex.Message,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return false;
        }

        UpdateLlamaCppServerButtonText();
        return true;
    }

    /// <summary>
    /// When the llama.cpp engine is selected, checks whether the installed llama-server is older
    /// than the version SE currently ships and offers to re-download it. The install version is
    /// taken from the <c>.installed.sha256</c> sidecar, falling back to hashing llama-server itself.
    /// </summary>
    private async Task CheckLlamaCppForUpdateAsync()
    {
        if (_llamaCppUpdatePromptShown || Window == null)
        {
            return;
        }

        if (GetLlamaCppEngineUpdate() is not var (key, _))
        {
            return;
        }

        _llamaCppUpdatePromptShown = true;

        var answer = await MessageBox.Show(
            Window!,
            string.Format(Se.Language.Video.AudioToText.UpdateXTitle, "llama.cpp"),
            string.Format(Se.Language.Video.AudioToText.UpdateXMessage, "llama.cpp", Environment.NewLine),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        await UpdateLlamaCppEngineAsync(key);
    }

    /// <summary>
    /// Returns the install key/hash of the installed llama-server when a newer build than the one
    /// SE ships is available (sidecar hash, falling back to hashing the executable), otherwise null.
    /// </summary>
    private (string key, string hash)? GetLlamaCppEngineUpdate()
    {
        if (!LlamaCppServerManager.IsEngineInstalled())
        {
            return null;
        }

        var folder = LlamaCppServerManager.GetAndCreateFolder();
        var lookup = LlamaCppUpdateStatus.TryReadSidecarHash(folder) ?? TryHashInstalledLlamaCppExecutable();
        if (lookup is not var (key, hash))
        {
            return null;
        }

        return DownloadHashManager.GetStatus(key, hash) == DownloadHashManager.UpdateStatus.UpdateAvailable
            ? (key, hash)
            : null;
    }

    /// <summary>
    /// Stops the running llama-server (it holds the binary open and would keep serving a stale build),
    /// re-downloads the matching llama.cpp build, and refreshes the model list and status indicators.
    /// With <paramref name="askForBuild"/> the user picks the build instead, so it can be changed.
    /// </summary>
    private async Task UpdateLlamaCppEngineAsync(string installedKey, bool askForBuild = false)
    {
        if (Window == null)
        {
            return;
        }

        LlamaCppServerManager.StopServer();
        UpdateLlamaCppServerButtonText();

        var folder = LlamaCppServerManager.GetAndCreateFolder();
        var variant = askForBuild ? null : DownloadHashManager.GetLlamaCppWindowsVariant(installedKey) ?? DetectInstalledLlamaCppVariant(folder);

        var model = SelectedLlamaCppModel?.Model;
        var downloaded = await LlamaCppDownloadHelper.DownloadAsync(Window, _windowService, model, variant, forceEngineDownload: true);
        if (downloaded != null)
        {
            var selectName = string.IsNullOrEmpty(downloaded) ? model?.FileName : downloaded;
            SelectedLlamaCppModel = LlamaCppDownloadHelper.PopulateModels(LlamaCppModels, GetLlamaCppModelsForEngine(), selectName);
        }

        RefreshDownloadDots?.Invoke();
        UpdateLlamaCppServerButtonText();
        RefreshEngineUpdateButton();
    }

    private static string? DetectInstalledLlamaCppVariant(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            return DownloadHashManager.DetectLlamaCppWindowsVariant(folder);
        }

        return OperatingSystem.IsLinux() ? DownloadHashManager.DetectLlamaCppLinuxVariant(folder) : null;
    }

    private static (string key, string hash)? TryHashInstalledLlamaCppExecutable()
    {
        try
        {
            var key = DownloadHashManager.ResolveLlamaCppExecutableKey();
            if (key == null)
            {
                return null;
            }

            var hash = Sha256Util.ComputeSha256(LlamaCppServerManager.GetExecutable());
            return hash == null ? null : (key, hash);
        }
        catch
        {
            return null;
        }
    }

    private async Task<bool> DoTranslate(bool onlyCurrentLine, List<int>? onlyRowIndices = null)
    {
        // The pre-flight below awaits (model download, server startup) before
        // _translationInProgress is set - block re-entry for that whole window so a
        // second click cannot start a competing translation loop.
        if (_translationStarting)
        {
            return false;
        }

        var translator = SelectedAutoTranslator;
        if (translator == null || Window == null)
        {
            return false;
        }

        if (SelectedTargetLanguage == null)
        {
            // show message about selecting target language
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                Se.Language.Translate.PleaseSelectATargetLanguage,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);

            return false;
        }

        if (_translationInProgress)
        {
            _translationInProgress = false;
            _abort = true;
            await _cancellationTokenSource.CancelAsync();
            return false;
        }

        _onlyCurrentLine = onlyCurrentLine;
        _onlyRowIndices = onlyRowIndices ?? new List<int>();
        _translationStarting = true;
        try
        {
            return await StartTranslation(translator);
        }
        finally
        {
            _translationStarting = false;
        }
    }

    /// <summary>
    /// Engines that show the API key box but also run with it empty: a LibreTranslate,
    /// OpenAI-compatible, llama.cpp, Ollama or LM Studio server may ask for no key (the advanced
    /// engines talk to the same servers), and MyMemory works without one (anonymous daily quota,
    /// the key only raises the limit). These engines leave the key out of the request when it is
    /// empty. Batch convert uses the same list for its start guard.
    /// </summary>
    internal static bool ApiKeyIsOptional(IAutoTranslator translator)
    {
        return translator is LibreTranslate or MyMemoryApi or (OpenAiCompatibleTranslate and not OpenCodeGoTranslate)
            or LlamaCppTranslate or OllamaTranslate or LmStudioTranslate or LiteLLMTranslate or AdvancedTranslatorBase;
    }

    private async Task<bool> StartTranslation(IAutoTranslator translator)
    {
        _abort = false;
        _translationFailed = false;
        IsProgressEnabled = true;
        var engineType = translator.GetType();

        if (ApiKeyIsVisible && string.IsNullOrWhiteSpace(ApiKeyText) && !ApiKeyIsOptional(translator))
        {
            IsProgressEnabled = false;
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                string.Format(Se.Language.General.XRequiresAnApiKey, translator.Name),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return false;
        }

        // Papago repurposes the URL field as its client ID, so only the empty check applies there.
        if (ApiUrlIsVisible && engineType == typeof(PapagoTranslate) && string.IsNullOrWhiteSpace(ApiUrlText))
        {
            IsProgressEnabled = false;
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                string.Format(Se.Language.General.XRequiresAnApiKey, translator.Name),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return false;
        }

        // An empty or non-http(s) URL would otherwise reach the engine's Initialize() and
        // throw an uncaught UriFormatException from "new Uri(...)".
        if (ApiUrlIsVisible && engineType != typeof(PapagoTranslate) &&
            (!Uri.TryCreate((ApiUrlText ?? string.Empty).Trim(), UriKind.Absolute, out var apiUri) ||
             (apiUri.Scheme != Uri.UriSchemeHttp && apiUri.Scheme != Uri.UriSchemeHttps)))
        {
            IsProgressEnabled = false;
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                string.Format(Se.Language.General.XRequiresAValidUrl, translator.Name),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return false;
        }

        if (engineType == typeof(CrispAsrMadladTranslate) && !await EnsureCrispAsrReady())
        {
            IsProgressEnabled = false;
            return false;
        }

        _cancellationTokenSource = new CancellationTokenSource();

        if (engineType == typeof(LlamaCppTranslate) || engineType == typeof(LlamaCppAdvancedTranslate))
        {
            if (Se.Settings.AutoTranslate.LlamaCppUseRemoteServer)
            {
                // Remote server: use the configured endpoint directly, skip local server management.
                Configuration.Settings.Tools.LlamaCppApiUrl = (ApiUrlText ?? string.Empty).Trim();
            }
            else if (!await EnsureLlamaCppReady())
            {
                IsProgressEnabled = false;
                return false;
            }
        }

        _translationInProgress = true;


        SaveSettings();

        IsTranslateEnabled = false;
        StatusText = Se.Language.Translate.Translating;
        ProgressValue = 0;
        ProgressText = "0 %";

        try
        {
            translator.Initialize();
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Failed to initialize translation engine " + translator.Name);
            _translationInProgress = false;
            IsTranslateEnabled = true;
            IsProgressEnabled = false;
            StatusText = Se.Language.Translate.ReadyToTranslate;
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                string.Format(Se.Language.General.ErrorX, exception.Message),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return false;
        }

        var sourceLanguage = translator.GetSupportedSourceLanguages()
            .FirstOrDefault(p => p.Code == SelectedSourceLanguage?.Code);

        var targetLanguage = translator.GetSupportedTargetLanguages()
            .FirstOrDefault(p => p.Code == SelectedTargetLanguage?.Code);

        if (sourceLanguage == null || targetLanguage == null)
        {
            _translationInProgress = false;
            IsTranslateEnabled = true;
            IsProgressEnabled = false;
            StatusText = Se.Language.Translate.ReadyToTranslate;
            return false;
        }

        RememberLanguageCodes(sourceLanguage, targetLanguage);

        // do translation in background
#pragma warning disable CS4014
        var dictionary = IsPostProcessDictionaryActive
            ? TranslationPostProcessDictionary.Get(sourceLanguage, targetLanguage, Se.TranslationPostProcessDictionariesFolder)
            : null;
        var completedRows = new List<TranslateRow>();
        Task.Run(() =>
        {
            DoTranslate(sourceLanguage, targetLanguage, translator, _cancellationTokenSource.Token, dictionary, completedRows);
        });
#pragma warning restore CS4014
        return true;
    }

    // The identifier stored in the user settings must describe the actual provider selection.
    // Two-letter ISO metadata is only for display/output naming; it loses NLLB script variants
    // (zho_Hans / zho_Hant both become "zh") and can be empty for some languages.
    internal static void RememberLanguageCodes(TranslationPair sourceLanguage, TranslationPair targetLanguage)
    {
        Se.Settings.AutoTranslate.AutoTranslateLastSource = sourceLanguage.Code;
        Se.Settings.AutoTranslate.AutoTranslateLastTarget = targetLanguage.Code;
    }

    private async Task DoTranslate(TranslationPair sourceLanguage, TranslationPair targetLanguage, IAutoTranslator translator, CancellationToken cancellationToken, TranslationPostProcessDictionary? dictionary, List<TranslateRow> completedRows)
    {
        // A busy server (429/503...) is retried after a wait - say so, or a minute-long wait
        // looks like a hang (#17087). The next progress update puts "Translating..." back.
        using var retryListener = TransientHttpRetry.Listen(ShowRetryStatus);
        try
        {
            if (_onlyRowIndices.Count > 0)
            {
                await TranslateSelectedRows(sourceLanguage, targetLanguage, translator, cancellationToken, completedRows);
                return; // the finally block below reports completion
            }

            var start = 0;
            if (SelectedTranslateRow is TranslateRow selectedItem)
            {
                start = Rows.IndexOf(selectedItem);
            }

            await TranslateRange(Rows, start, EnqueueTranslateProgress, sourceLanguage, targetLanguage, translator, cancellationToken, completedRows);
        }
        catch (OperationCanceledException) when (_abort || _cancellationTokenSource.IsCancellationRequested)
        {
            // User pressed Cancel — let the finally block report it; do not surface as an error.
            // Check both _abort and the token: Cancel() sets _abort then fires the token, but the
            // worker thread can observe cancellation before _abort is visible across threads.
        }
        catch (Exception ex)
        {
            _translationFailed = true;
            _ = Dispatcher.UIThread.Invoke(async () =>
            {
                var details = new System.Text.StringBuilder();

                // Lead with the endpoint actually used - reports often only show the error
                // dialog, and a wrong URL/port is invisible without it (#12907).
                var configuredApiUrl = GetConfiguredApiUrl(translator);
                if (!string.IsNullOrWhiteSpace(configuredApiUrl))
                {
                    details.AppendLine("API url: " + configuredApiUrl);
                    details.AppendLine();
                }

                try
                {
                    var json = translator.Error;
                    var seParser = new SeJsonParser();
                    var apiError = seParser.GetFirstObject(json, "error");
                    if (!string.IsNullOrEmpty(apiError))
                    {
                        details.AppendLine("API error: " + Json.DecodeJsonText(apiError));
                        details.AppendLine();
                    }
                    else if (!string.IsNullOrEmpty(json))
                    {
                        details.AppendLine("API response: " + json);
                        details.AppendLine();
                    }
                }
                catch
                {
                    // ignore
                }

                details.AppendLine(ex.Message);
                if (!string.IsNullOrEmpty(ex.StackTrace))
                {
                    details.AppendLine();
                    details.AppendLine(ex.StackTrace);
                }

                await _windowService.ShowDialogAsync<TranslationErrorWindow, TranslationErrorViewModel>(Window!, vm =>
                {
                    vm.Initialize(translator.Name, details.ToString().TrimEnd());
                });
            });
        }
        finally
        {
            _translationInProgress = false;

            Dispatcher.UIThread.Invoke(() =>
            {
                // Apply whatever is still queued first, so the final progress/selection below
                // is the last word instead of being overridden by a stale queued update.
                TranslateUiUpdates.Flush();
                _processedRows.UnionWith(completedRows);
                if (dictionary != null || HasDictionaryMatches)
                {
                    // Finish using the engine drafts as context before changing the displayed translations.
                    ApplyPostProcessDictionary(completedRows, dictionary);
                }
                else
                {
                    RefreshUnchangedTranslations(completedRows);
                }

                IsTranslateEnabled = true;
                IsProgressEnabled = false;

                if (_abort)
                {
                    StatusText = Se.Language.Translate.TranslationCancelled;
                }
                else if (HasTranslatedSomething)
                {
                    StatusText = Se.Language.Translate.TranslationComplete;
                }

                // Only a full translation follows the translated rows in the grid.
                if (!_onlyCurrentLine && _onlyRowIndices.Count == 0 &&
                    Rows.LastOrDefault(p => !string.IsNullOrEmpty(p.TranslatedText)) is { } lastTranslatedRow)
                {
                    SelectAndScrollToRow(Rows.IndexOf(lastTranslatedRow));
                }

                if (_autoStart && !_abort && !_translationFailed && HasTranslatedSomething && !HasDictionaryMatches)
                {
                    Ok();
                }
            });
        }
    }

    /// <summary>
    /// "Translate rows": each unbroken run of selected rows takes the same batch path as a full
    /// translation, so lines are still merged and the rows above stay available as context.
    /// A run gets a list that ends at its last row, which keeps a batch from reaching past the selection.
    /// </summary>
    private async Task TranslateSelectedRows(TranslationPair sourceLanguage, TranslationPair targetLanguage, IAutoTranslator translator, CancellationToken cancellationToken, List<TranslateRow> completedRows)
    {
        var total = _onlyRowIndices.Count;
        var finishedRows = 0;
        foreach (var (first, last) in GetRowRuns(_onlyRowIndices))
        {
            if (_abort || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            var finishedBefore = finishedRows;
            var rows = new ObservableCollection<TranslateRow>(Rows.Take(last + 1));
            await TranslateRange(rows, first, index => EnqueueSelectedRowsProgress(finishedBefore + index - first, total),
                sourceLanguage, targetLanguage, translator, cancellationToken, completedRows);
            finishedRows += last - first + 1;
        }
    }

    /// <summary>
    /// Groups sorted row indices into runs of adjacent rows, as (first, last) pairs.
    /// </summary>
    internal static List<(int First, int Last)> GetRowRuns(IReadOnlyList<int> sortedIndices)
    {
        var runs = new List<(int First, int Last)>();
        foreach (var index in sortedIndices)
        {
            if (runs.Count > 0 && runs[^1].Last + 1 == index)
            {
                runs[^1] = (runs[^1].First, index);
            }
            else
            {
                runs.Add((index, index));
            }
        }

        return runs;
    }

    private async Task TranslateRange(ObservableCollection<TranslateRow> rows, int start, Action<int> reportProgress, TranslationPair sourceLanguage, TranslationPair targetLanguage, IAutoTranslator translator, CancellationToken cancellationToken, List<TranslateRow> completedRows)
    {
        // Single-line mode forced by the user setting or the engine itself is permanent;
        // forceSingleLineMode may additionally be turned on temporarily after errors and
        // is only allowed to fall back to merged mode when the permanent flag is off.
        var alwaysSingleLineMode = Se.Settings.AutoTranslate.IsTranslateEachLineSeparately(translator.Name) ||
                                   translator.Name ==
                                   NoLanguageLeftBehindApi.StaticName || // NLLB seems to miss some text...
                                   translator.Name == NoLanguageLeftBehindServe.StaticName ||
                                   translator.Name == CrispAsrMadladTranslate.StaticName || // one CLI process per line
                                   _onlyCurrentLine;
        var forceSingleLineMode = alwaysSingleLineMode;

        var index = start;

        // The advanced llama.cpp engine runs its own batch loop: numbered batches with a
        // schema-forced JSON reply and rolling context, so MergeAndSplitHelper's merge/split
        // heuristics are not needed (and would break the line alignment the schema guarantees).
        // "Translate current line" still goes through the regular single-line path below.
        if (translator is AdvancedTranslatorBase advancedTranslator && !_onlyCurrentLine)
        {
            while (index < rows.Count)
            {
                if (_abort || cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var translatedCount = await advancedTranslator.TranslateBatchAsync(rows, index, sourceLanguage.Code, targetLanguage.Code, ApplyRowUpdateOnUiThread, cancellationToken);
                completedRows.AddRange(rows.Skip(index).Take(translatedCount));
                index += translatedCount;

                reportProgress(index);
            }

            return;
        }

        var linesTranslated = 0;
        var errorCount = 0;
        var noErrorCount = 0;
        var noProgressCount = 0;
        while (index < rows.Count)
        {
            if (_abort || cancellationToken.IsCancellationRequested)
            {
                break;
            }

            var linesMergedAndTranslated = 0;

            if (!_onlyCurrentLine)
            {
                linesMergedAndTranslated = await MergeAndSplitHelper.MergeAndTranslateIfPossible(rows, sourceLanguage, targetLanguage, index, translator, forceSingleLineMode,
                    cancellationToken, ApplyRowUpdateOnUiThread);
            }

            if (linesMergedAndTranslated > 0)
            {
                completedRows.AddRange(rows.Skip(index).Take(linesMergedAndTranslated));
                noErrorCount++;
                index += linesMergedAndTranslated;

                if (!_onlyCurrentLine)
                {
                    reportProgress(index);
                }
                else
                {
                    Dispatcher.UIThread.Invoke(() => HasTranslatedSomething = true);
                }

                linesTranslated += linesMergedAndTranslated;
                errorCount = 0;
                noProgressCount = 0;

                if (noErrorCount > 7 && !alwaysSingleLineMode)
                {
                    forceSingleLineMode = false;
                }

                continue;
            }

            errorCount++;
            noErrorCount = 0;
            if (errorCount > 3)
            {
                forceSingleLineMode = true;
            }


            var translateCount = await MergeAndSplitHelper.MergeAndTranslateIfPossible(
                rows,
                sourceLanguage,
                targetLanguage,
                index,
                translator,
                forceSingleLineMode,
                cancellationToken,
                ApplyRowUpdateOnUiThread);

            completedRows.AddRange(rows.Skip(index).Take(translateCount));
            if (_abort || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (translateCount > 0)
            {
                index += translateCount;
                noProgressCount = 0;

                reportProgress(index);

                if (_onlyCurrentLine)
                {
                    break;
                }
            }
            else
            {
                forceSingleLineMode = true;

                // The engine keeps returning nothing for this line without throwing -
                // without a cap the loop would retry the same line forever.
                noProgressCount++;
                if (noProgressCount > 3)
                {
                    throw new Exception($"Translation engine {translator.Name} returned no translation for line {index + 1} after {noProgressCount} attempts");
                }
            }
        }
    }

    /// <summary>
    /// The endpoint the given engine reads at Initialize, mirroring the SaveSettings blocks.
    /// Empty for engines without a configurable URL (and for Papago, whose "URL" is a client ID).
    /// </summary>
    private static string GetConfiguredApiUrl(IAutoTranslator translator)
    {
        var settings = Configuration.Settings.Tools;
        return translator switch
        {
            DeepLTranslate => settings.AutoTranslateDeepLUrl,
            LibreTranslate => settings.AutoTranslateLibreUrl,
            NoLanguageLeftBehindApi => settings.AutoTranslateNllbApiUrl,
            NoLanguageLeftBehindServe => settings.AutoTranslateNllbServeUrl,
            ChatGptTranslate => settings.ChatGptUrl,
            OpenCodeGoTranslate => OpenCodeGoTranslate.ChatCompletionsUrl,
            OpenAiCompatibleTranslate => settings.OpenAiCompatibleTranslateUrl,
            LmStudioTranslate => settings.LmStudioApiUrl,
            OllamaTranslate => settings.OllamaApiUrl,
            LlamaCppTranslate => settings.LlamaCppApiUrl,
            LlamaCppAdvancedTranslate => settings.LlamaCppApiUrl,
            OllamaAdvancedTranslate => Se.Settings.AutoTranslate.OllamaAdvancedUrl,
            LmStudioAdvancedTranslate => Se.Settings.AutoTranslate.LmStudioAdvancedUrl,
            OpenAiCompatibleAdvancedTranslate => Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedUrl,
            AnthropicTranslate => settings.AnthropicApiUrl,
            GroqTranslate => settings.GroqUrl,
            OpenRouterTranslate => settings.OpenRouterUrl,
            ApiRouteTranslate => settings.ApiRouteUrl,
            OpperTranslate => settings.OpperUrl,
            LiteLLMTranslate => settings.LiteLLMUrl,
            LaraTranslate => settings.LaraUrl,
            PerplexityTranslate => settings.PerplexityUrl,
            NvidiaTranslate => settings.NvidiaUrl,
            MistralTranslate => settings.AutoTranslateMistralUrl,
            DeepSeekTranslate => settings.DeepSeekUrl,
            BaiduTranslate => settings.BaiduUrl,
            _ => string.Empty,
        };
    }

    /// <summary>
    /// Coalesced per-batch UI feedback during translation (#13885, the pattern OCR uses).
    /// Only the pure feedback - progress and the follow-along selection - is queued. The row
    /// TranslatedText writes stay immediate on purpose: the advanced engines read them back for
    /// the next batch's rolling context (AdvancedTranslatorBase.CollectHistory) and
    /// MergeAndSplitHelper reads existing translations when re-applying formatting, so a
    /// deferred write would silently degrade the translation itself.
    /// </summary>
    private CoalescedUiUpdateQueue TranslateUiUpdates { get; }

    private void ApplyTranslateProgress(double value, string text)
    {
        ProgressValue = value;
        ProgressText = text;
    }

    private volatile bool _retryStatusShown;

    private void ShowRetryStatus(TransientRetryEventArgs args)
    {
        var reason = args.StatusCode.HasValue ? ((int)args.StatusCode.Value).ToString(CultureInfo.InvariantCulture) : args.ErrorMessage ?? string.Empty;
        var seconds = (int)Math.Ceiling(args.Delay.TotalSeconds);
        _retryStatusShown = true;
        TranslateUiUpdates.EnqueueUpdate(() => StatusText = string.Format(Se.Language.Translate.RetryingInXSeconds, reason, seconds, args.Retry, args.MaxRetries));
    }

    private void ClearRetryStatus()
    {
        if (_retryStatusShown)
        {
            _retryStatusShown = false;
            TranslateUiUpdates.EnqueueUpdate(() => StatusText = Se.Language.Translate.Translating);
        }
    }

    private void EnqueueTranslateProgress(int translatedIndex)
    {
        ClearRetryStatus();
        var progressValue = (double)translatedIndex * 100 / Rows.Count;
        TranslateUiUpdates.EnqueueProgress(progressValue, $"{(int)progressValue} %");
        TranslateUiUpdates.EnqueueUpdate(() => HasTranslatedSomething = true);
        if (!_onlyCurrentLine)
        {
            TranslateUiUpdates.EnqueueSelect(translatedIndex - 1);
        }
    }

    /// <summary>
    /// Progress over the selected rows; no follow-along select, so the selection stays.
    /// </summary>
    private void EnqueueSelectedRowsProgress(int translatedCount, int total)
    {
        ClearRetryStatus();
        var progressValue = (double)translatedCount * 100 / total;
        TranslateUiUpdates.EnqueueProgress(progressValue, $"{(int)progressValue} %");
        TranslateUiUpdates.EnqueueUpdate(() => HasTranslatedSomething = true);
    }

    private void SelectAndScrollToRow(int index)
    {
        if (RowGrid == null)
        {
            return;
        }

        Dispatcher.UIThread.Invoke(async () =>
        {
            index = Math.Max(0, index);
            RowGrid.SelectedItem = Rows[index];

            var scrollIndex = Math.Min(index + 5, Rows.Count - 1);
            if (scrollIndex < 0)
            {
                return;
            }

            await Task.Delay(5);
            RowGrid.ScrollIntoView(Rows[scrollIndex]);
        });
    }

    internal void AutoTranslatorChanged(AvaloniaObject sender)
    {
        var translator = SelectedAutoTranslator;
        if (translator == null)
        {
            return;
        }

        // Each engine advertises its own language list, so both combos are rebuilt from the new
        // engine and a default re-derived from the subtitle. That threw away the languages the
        // user had just picked - switching engine to compare them silently reset one or both, and
        // they had to be set again before translating (#13943). Carry the picks across instead;
        // the re-derived default only stands when the new engine cannot offer the same language.
        var previousSource = SelectedSourceLanguage;
        var previousTarget = SelectedTargetLanguage;

        SetAutoTranslatorEngine(translator);
        UpdateSourceLanguages(translator);
        UpdateTargetLanguages(translator);

        var restoredSource = FindSameLanguage(previousSource, SourceLanguages);
        if (restoredSource != null)
        {
            SelectedSourceLanguage = restoredSource;
        }

        var restoredTarget = FindSameLanguage(previousTarget, TargetLanguages);
        if (restoredTarget != null)
        {
            SelectedTargetLanguage = restoredTarget;
        }
    }

    /// <summary>
    /// The entry in <paramref name="languages"/> standing for the same language as
    /// <paramref name="previous"/>, or null when the engine does not offer it.
    ///
    /// Name first, then code: engines do not agree on how a language is spelled. NLLB uses
    /// "eng_Latn" where Google uses "en", and the LLM engines take English names rather than
    /// codes - so matching on the code alone would drop the selection between exactly the
    /// engines a user is most likely to be comparing. Names also say more than short codes:
    /// Microsoft's "pt" is Brazilian Portuguese, LibreTranslate's is not.
    /// </summary>
    internal static TranslationPair? FindSameLanguage(TranslationPair? previous, IList<TranslationPair> languages)
    {
        if (previous == null)
        {
            return null;
        }

        // A hit on a code is not a hit on a name: Google's "GA" (Ga, code gaa) is not "ga" (Irish).
        var byName = FindLanguage(languages, previous.Name);
        if (byName != null &&
            (byName.Name.Equals(previous.Name, StringComparison.OrdinalIgnoreCase) ||
             !byName.Code.Equals(previous.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return byName;
        }

        var byCode = FindLanguage(languages, previous.Code);
        if (byCode != null)
        {
            return byCode;
        }

        // The full code is explicit about a script/region. Falling back to a bare ISO
        // value would silently turn e.g. NLLB Romanized Arabic into Arabic script.
        var previousCode = previous.Code ?? string.Empty;
        if (previousCode.Contains('_') || previousCode.StartsWith("zh-", StringComparison.OrdinalIgnoreCase) ||
            previousCode.StartsWith("pt-", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var sameIso = languages.Where(p => !string.IsNullOrEmpty(p.TwoLetterIsoLanguageName) &&
                                           p.TwoLetterIsoLanguageName.Equals(previous.TwoLetterIsoLanguageName, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToList();
        return sameIso.Count == 1 ? sameIso[0] : FindLanguage(languages, previous.TwoLetterIsoLanguageName);
    }

    partial void OnSelectedTargetLanguageChanged(TranslationPair? value)
    {
        UpdateFormalityVisibility();
        RefreshDictionaryCounts();
    }

    partial void OnSelectedFormalityChanged(DeepLFormalityItem? value)
    {
        var code = value?.Code ?? "default";
        Configuration.Settings.Tools.AutoTranslateDeepLFormality = code;
        Se.Settings.AutoTranslate.DeepLFormality = code;
    }

    // Formality only applies to DeepL, and only for target languages that support it
    // (HasFormality - e.g. German/French/Spanish/Japanese..., but not English).
    private void UpdateFormalityVisibility()
    {
        FormalityIsVisible = SelectedAutoTranslator is DeepLTranslate && SelectedTargetLanguage?.HasFormality == true;
    }

    private void LoadSelectedFormality()
    {
        var code = Configuration.Settings.Tools.AutoTranslateDeepLFormality;
        if (string.IsNullOrWhiteSpace(code))
        {
            code = "default";
        }

        SelectedFormality = Formalities.FirstOrDefault(f => f.Code.Equals(code, StringComparison.OrdinalIgnoreCase))
                            ?? Formalities.FirstOrDefault();
    }

    private void SetAutoTranslatorEngine(IAutoTranslator translator)
    {
        SetAutoTranslatorEngineFields(translator);

        // Each engine's known models used to be collected here and then never shown - the model
        // was a bare text box, so the names had to be typed from memory (#14926). They are now the
        // drop-down of an editable combo; engines without a list keep the plain text box.
        var presets = _apiModels.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m.Trim()).Distinct().ToList();
        if (!ModelPresets.SequenceEqual(presets))
        {
            ModelPresets = new ObservableCollection<string>(presets);
        }

        ModelComboIsVisible = ModelIsVisible && ModelPresets.Count > 0;
        ModelTextBoxIsVisible = ModelIsVisible && ModelPresets.Count == 0;
    }

    private void SetAutoTranslatorEngineFields(IAutoTranslator translator)
    {
        SelectedAutoTranslator = translator;
        AutoTranslatorLinkText = translator.Name;

        ApiKeyIsVisible = false;
        ApiKeyText = string.Empty;
        ApiUrlIsVisible = false;
        ApiUrlText = string.Empty;
        ButtonApiUrlIsVisible = false;
        FormalityIsVisible = false;
        ModelIsVisible = false;
        ModelBrowseIsVisible = false;
        ButtonDownloadIsVisible = false;
        CrispAsrModelComboIsVisible = false;
        EngineUpdateButtonIsVisible = false;
        CrispAsrModels.Clear();
        SelectedCrispAsrModel = null;
        LlamaCppModelComboIsVisible = false;
        LlamaCppButtonsAreVisible = false;
        LlamaCppAdvancedButtonIsVisible = false;
        LlamaCppRemoteToggleIsVisible = false;
        LlamaCppModels.Clear();
        SelectedLlamaCppModel = null;
        ModelText = string.Empty;
        //LabelApiUrl.Text = "API url";
        //LabelApiKey.Text = "API key";
        ApiIdIsVisible = false;
        ApiSecretIsVisible = false;
        ApiRegionIsVisible = false;
        ApiRegionText = string.Empty;

        _apiUrls.Clear();
        _apiModels.Clear();

        var engineType = translator.GetType();

        if (engineType == typeof(GoogleTranslateV1))
        {
            return;
        }

        if (engineType == typeof(GoogleTranslateV2))
        {
            ApiKeyText = Configuration.Settings.Tools.GoogleApiV2Key;
            ApiKeyIsVisible = true;
            return;
        }

        if (engineType == typeof(MicrosoftTranslator))
        {
            ApiKeyText = Configuration.Settings.Tools.MicrosoftTranslatorApiKey;
            ApiKeyIsVisible = true;
            ApiRegionText = Configuration.Settings.Tools.MicrosoftTranslatorRegion ?? string.Empty;
            ApiRegionIsVisible = true;
            return;
        }

        if (engineType == typeof(DeepLTranslate))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.AutoTranslateDeepLUrl,
                Configuration.Settings.Tools.AutoTranslateDeepLUrl.Contains("api-free.deepl.com") ? "https://api.deepl.com/" : "https://api-free.deepl.com/",
            });

            ApiKeyText = Configuration.Settings.Tools.AutoTranslateDeepLApiKey;
            ApiKeyIsVisible = true;

            LoadSelectedFormality();
            UpdateFormalityVisibility();

            return;
        }

        if (engineType == typeof(NoLanguageLeftBehindServe))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.AutoTranslateNllbServeUrl,
                "http://127.0.0.1:6060/",
                "http://192.168.8.127:6060/",
            });

            return;
        }

        if (engineType == typeof(NoLanguageLeftBehindApi))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.AutoTranslateNllbApiUrl,
                "http://localhost:7860/api/v4/",
                "https://winstxnhdw-nllb-api.hf.space/api/v4/",
            });

            return;
        }

        if (engineType == typeof(BaiduTranslate))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.BaiduUrl,
            });

            var baiduKey = Configuration.Settings.Tools.BaiduApiKey ?? string.Empty;
            var baiduParts = baiduKey.Split('|');
            ApiIdText = baiduParts.Length >= 1 ? baiduParts[0].Trim() : string.Empty;
            ApiSecretText = baiduParts.Length >= 2 ? baiduParts[1].Trim() : string.Empty;
            ApiIdIsVisible = true;
            ApiSecretIsVisible = true;

            return;
        }

        if (engineType == typeof(LibreTranslate))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.AutoTranslateLibreUrl,
                "http://localhost:5000/",
                "https://libretranslate.com/",
                "https://translate.argosopentech.com/",
                "https://translate.terraprint.co/",
            });

            ApiKeyText = Configuration.Settings.Tools.AutoTranslateLibreApiKey;
            ApiKeyIsVisible = true;

            return;
        }

        if (engineType == typeof(PapagoTranslate))
        {
            //LabelApiUrl.Text = "Client ID";
            ApiUrlText = Configuration.Settings.Tools.AutoTranslatePapagoApiKeyId;
            ApiUrlIsVisible = true;
            //LabelApiUrl.IsVisible = true;

            //LabelApiKey.Text = "Client secret";
            ApiKeyText = Configuration.Settings.Tools.AutoTranslatePapagoApiKey;
            ApiKeyIsVisible = true;

            return;
        }


        if (engineType == typeof(MyMemoryApi))
        {
            ApiKeyText = Configuration.Settings.Tools.AutoTranslateMyMemoryApiKey;
            ApiKeyIsVisible = true;
            return;
        }

        if (engineType == typeof(ChatGptTranslate))
        {
            Configuration.Settings.Tools.ChatGptUrl ??= "https://api.openai.com/v1/chat/completions";

            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.ChatGptUrl.TrimEnd('/'),
                Configuration.Settings.Tools.ChatGptUrl.StartsWith("http://localhost:1234/v1/chat/completions", StringComparison.OrdinalIgnoreCase) ? "https://api.openai.com/v1/chat/completions" : "http://localhost:1234/v1/chat/completions"
            });

            ModelIsVisible = true;
            _apiModels = ChatGptTranslate.Models.ToList();

            Configuration.Settings.Tools.ChatGptModel = ChatGptTranslate.ResolveModel(
                Configuration.Settings.Tools.ChatGptModel, Configuration.Settings.Tools.ChatGptUrl);
            ModelText = Configuration.Settings.Tools.ChatGptModel;

            ApiKeyText = Configuration.Settings.Tools.ChatGptApiKey;
            ApiKeyIsVisible = true;
            return;
        }

        if (engineType == typeof(OpenCodeGoTranslate))
        {
            ApiKeyText = Se.Settings.AutoTranslate.OpenCodeGoApiKey;
            ApiKeyIsVisible = true;
            ModelText = Se.Settings.AutoTranslate.OpenCodeGoModel;
            ModelIsVisible = true;
            ModelBrowseIsVisible = true;
            return;
        }

        if (engineType == typeof(OpenAiCompatibleTranslate))
        {
            if (string.IsNullOrEmpty(Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl))
            {
                Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl = "http://localhost:8000/v1/chat/completions";
            }

            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl.TrimEnd('/'),
                "http://localhost:8000/v1/chat/completions",
                "http://localhost:1234/v1/chat/completions",
            }.Distinct().ToList());

            ApiKeyText = Configuration.Settings.Tools.OpenAiCompatibleTranslateApiKey;
            ApiKeyIsVisible = true;

            // No fixed model list - the server decides which models exist, so the model stays a
            // free-text field (may be left empty for one-model servers); "Browse" asks /v1/models.
            ModelIsVisible = true;
            ModelBrowseIsVisible = true;
            ModelText = Configuration.Settings.Tools.OpenAiCompatibleTranslateModel;

            return;
        }

        if (engineType == typeof(OpenAiCompatibleAdvancedTranslate))
        {
            // Url, key and model as for the regular OpenAI Compatible engine above.
            LlamaCppAdvancedButtonIsVisible = true;

            if (string.IsNullOrEmpty(Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedUrl))
            {
                Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedUrl = OpenAiCompatibleTranslate.DefaultUrl;
            }

            FillUrls(new List<string>
            {
                Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedUrl.TrimEnd('/'),
                "http://localhost:8000/v1/chat/completions",
                "http://localhost:1234/v1/chat/completions",
            }.Distinct().ToList());

            ApiKeyText = Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedApiKey;
            ApiKeyIsVisible = true;

            ModelIsVisible = true;
            ModelBrowseIsVisible = true;
            ModelText = Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedModel;

            return;
        }

        if (engineType == typeof(LmStudioTranslate))
        {
            if (string.IsNullOrEmpty(Configuration.Settings.Tools.LmStudioApiUrl))
            {
                Configuration.Settings.Tools.LmStudioApiUrl = "http://localhost:1234/v1/chat/completions";
            }

            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.LmStudioApiUrl.TrimEnd('/'),
            });

            // Optional: only a server set up to ask for a key needs one.
            ApiKeyText = Configuration.Settings.Tools.LmStudioApiKey;
            ApiKeyIsVisible = true;

            // LM Studio serves whatever model is loaded - free-text field, may be left empty.
            ModelIsVisible = true;
            ModelBrowseIsVisible = true;
            ModelText = Configuration.Settings.Tools.LmStudioModel;

            return;
        }

        if (engineType == typeof(LmStudioAdvancedTranslate))
        {
            ModelBrowseIsVisible = true;
            LlamaCppAdvancedButtonIsVisible = true;

            if (string.IsNullOrEmpty(Se.Settings.AutoTranslate.LmStudioAdvancedUrl))
            {
                Se.Settings.AutoTranslate.LmStudioAdvancedUrl = LmStudioAdvancedTranslate.DefaultUrl;
            }

            FillUrls(new List<string>
            {
                Se.Settings.AutoTranslate.LmStudioAdvancedUrl.TrimEnd('/'),
            });

            ApiKeyText = Se.Settings.AutoTranslate.LmStudioAdvancedApiKey;
            ApiKeyIsVisible = true;

            // Empty model = whatever model LM Studio has loaded.
            ModelIsVisible = true;
            ModelText = Se.Settings.AutoTranslate.LmStudioAdvancedModel;

            return;
        }

        if (engineType == typeof(LlamaCppTranslate) || engineType == typeof(LlamaCppAdvancedTranslate))
        {
            // The remote toggle is always available for llama.cpp; its current value decides
            // whether we show the local model/server controls or a plain API URL field (#11584).
            LlamaCppRemoteToggleIsVisible = true;

            // Batch/context/sampling options only exist on the advanced engine; they apply to
            // local and remote servers alike.
            LlamaCppAdvancedButtonIsVisible = engineType == typeof(LlamaCppAdvancedTranslate);
            _suppressLlamaCppRemoteToggle = true;
            LlamaCppUseRemoteServer = Se.Settings.AutoTranslate.LlamaCppUseRemoteServer;
            _suppressLlamaCppRemoteToggle = false;

            if (LlamaCppUseRemoteServer)
            {
                // Remote/external server: just edit the URL (the llama.cpp server is OpenAI-compatible,
                // same as the LM Studio engine). No local download or server management.
                if (string.IsNullOrEmpty(Se.Settings.AutoTranslate.LlamaCppApiUrl))
                {
                    Se.Settings.AutoTranslate.LlamaCppApiUrl = "http://localhost:8080/v1/chat/completions";
                }

                FillUrls(new List<string>
                {
                    Se.Settings.AutoTranslate.LlamaCppApiUrl.TrimEnd('/'),
                });

                // For a llama-server started with --api-key; the local one below takes no key.
                ApiKeyText = Se.Settings.AutoTranslate.LlamaCppApiKey;
                ApiKeyIsVisible = true;

                return;
            }

            LlamaCppModelComboIsVisible = true;
            LlamaCppButtonsAreVisible = true;
            var savedModelName = Path.GetFileName(Se.Settings.AutoTranslate.LlamaCppModel ?? string.Empty);
            SelectedLlamaCppModel = LlamaCppDownloadHelper.PopulateModels(LlamaCppModels, GetLlamaCppModelsForEngine(), savedModelName);
            UpdateLlamaCppServerButtonText();
            RefreshEngineUpdateButton();

            if (!_llamaCppUpdatePromptShown)
            {
                Dispatcher.UIThread.Post(async () => await CheckLlamaCppForUpdateAsync());
            }

            return;
        }

        if (engineType == typeof(OllamaTranslate))
        {
            ModelBrowseIsVisible = true;

            if (string.IsNullOrEmpty(Se.Settings.AutoTranslate.OllamaUrl))
            {
                Se.Settings.AutoTranslate.OllamaUrl = "http://localhost:11434/api/generate";
            }

            FillUrls(new List<string>
            {
                Se.Settings.AutoTranslate.OllamaUrl.TrimEnd('/'),
            });

            ApiKeyText = Se.Settings.AutoTranslate.OllamaApiKey;
            ApiKeyIsVisible = true;

            _apiModels = Se.Settings.AutoTranslate.OllamaModels.Split(',').ToList();
            ModelIsVisible = true;
            ModelText = Se.Settings.AutoTranslate.OllamaModel;

            return;
        }

        if (engineType == typeof(OllamaAdvancedTranslate))
        {
            ModelBrowseIsVisible = true;
            LlamaCppAdvancedButtonIsVisible = true;

            if (string.IsNullOrEmpty(Se.Settings.AutoTranslate.OllamaAdvancedUrl))
            {
                Se.Settings.AutoTranslate.OllamaAdvancedUrl = "http://localhost:11434/v1/chat/completions";
            }

            FillUrls(new List<string>
            {
                Se.Settings.AutoTranslate.OllamaAdvancedUrl.TrimEnd('/'),
            });

            ApiKeyText = Se.Settings.AutoTranslate.OllamaAdvancedApiKey;
            ApiKeyIsVisible = true;

            // Same installed-model list as the classic Ollama engine - only the endpoint differs.
            _apiModels = Se.Settings.AutoTranslate.OllamaModels.Split(',').ToList();
            ModelIsVisible = true;
            ModelText = Se.Settings.AutoTranslate.OllamaAdvancedModel;

            return;
        }

        if (engineType == typeof(AnthropicTranslate))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.AnthropicApiUrl,
            });

            ApiKeyText = Configuration.Settings.Tools.AnthropicApiKey;
            ApiKeyIsVisible = true;

            _apiModels = AnthropicTranslate.Models.ToList();
            ModelIsVisible = true;
            ModelText = Configuration.Settings.Tools.AnthropicApiModel;

            return;
        }

        if (engineType == typeof(LaraTranslate))
        {
            ApiIdText = Se.Settings.AutoTranslate.LaraApiId;
            ApiIdIsVisible = true;

            ApiSecretText = Se.Settings.AutoTranslate.LaraApiSecret;
            ApiSecretIsVisible = true;

            return;
        }

        if (engineType == typeof(PerplexityTranslate))
        {
            ApiKeyText = Configuration.Settings.Tools.PerplexityApiKey;
            ApiKeyIsVisible = true;

            _apiModels = PerplexityTranslate.Models.ToList();
            ModelIsVisible = true;
            ModelText = Configuration.Settings.Tools.PerplexityModel;

            return;
        }

        if (engineType == typeof(GroqTranslate))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.GroqUrl,
            });

            ApiKeyText = Configuration.Settings.Tools.GroqApiKey;
            ApiKeyIsVisible = true;

            _apiModels = GroqTranslate.Models.ToList();
            ModelIsVisible = true;
            ModelText = string.IsNullOrEmpty(Configuration.Settings.Tools.GroqModel) ? _apiModels[0] : Configuration.Settings.Tools.GroqModel;

            return;
        }


        if (engineType == typeof(OpenRouterTranslate))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.OpenRouterUrl,
            });

            ApiKeyText = Configuration.Settings.Tools.OpenRouterApiKey;
            ApiKeyIsVisible = true;

            _apiModels = OpenRouterTranslate.Models.ToList();
            ModelIsVisible = true;
            ModelText = OpenRouterTranslate.ResolveModel(
                Configuration.Settings.Tools.OpenRouterModel, Configuration.Settings.Tools.OpenRouterUrl);

            return;
        }

        if (engineType == typeof(ApiRouteTranslate))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.ApiRouteUrl,
            });

            ApiKeyText = Configuration.Settings.Tools.ApiRouteApiKey;
            ApiKeyIsVisible = true;

            _apiModels = ApiRouteTranslate.Models.ToList();
            ModelIsVisible = true;
            ModelText = string.IsNullOrEmpty(Configuration.Settings.Tools.ApiRouteModel) ? _apiModels[0] : Configuration.Settings.Tools.ApiRouteModel;

            return;
        }

        if (engineType == typeof(OpperTranslate))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.OpperUrl,
            });

            ApiKeyText = Configuration.Settings.Tools.OpperApiKey;
            ApiKeyIsVisible = true;

            _apiModels = OpperTranslate.Models.ToList();
            ModelIsVisible = true;
            ModelText = string.IsNullOrEmpty(Configuration.Settings.Tools.OpperModel) ? _apiModels[0] : Configuration.Settings.Tools.OpperModel;

            return;
        }

        if (engineType == typeof(LiteLLMTranslate))
        {
            if (string.IsNullOrEmpty(Configuration.Settings.Tools.LiteLLMUrl))
            {
                Configuration.Settings.Tools.LiteLLMUrl = LiteLLMTranslate.DefaultUrl;
            }

            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.LiteLLMUrl.TrimEnd('/'),
                LiteLLMTranslate.DefaultUrl,
            }.Distinct().ToList());

            // Optional: a proxy started without a master key accepts requests without one.
            ApiKeyText = Configuration.Settings.Tools.LiteLLMApiKey;
            ApiKeyIsVisible = true;

            // No fixed model list - the proxy config decides which models exist, so the model is a
            // free-text field and "Browse" asks the proxy's /v1/models with the key above.
            ModelIsVisible = true;
            ModelBrowseIsVisible = true;
            ModelText = Configuration.Settings.Tools.LiteLLMModel;

            return;
        }

        if (engineType == typeof(GeminiTranslate))
        {
            ApiKeyText = Configuration.Settings.Tools.GeminiProApiKey;
            ApiKeyIsVisible = true;

            _apiModels = GeminiTranslate.Models.ToList();
            ModelIsVisible = true;
            ModelText = string.IsNullOrEmpty(Configuration.Settings.Tools.GeminiModel) ? _apiModels[0] : Configuration.Settings.Tools.GeminiModel;

            return;
        }

        if (engineType == typeof(NvidiaTranslate))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.NvidiaUrl,
            });

            ApiKeyText = Configuration.Settings.Tools.NvidiaApiKey;
            ApiKeyIsVisible = true;

            _apiModels = NvidiaTranslate.Models.ToList();
            ModelIsVisible = true;
            ModelText = string.IsNullOrEmpty(Configuration.Settings.Tools.NvidiaModel) ? _apiModels[0] : Configuration.Settings.Tools.NvidiaModel;

            return;
        }

        if (engineType == typeof(MistralTranslate))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.AutoTranslateMistralUrl,
            });

            ApiKeyText = Configuration.Settings.Tools.AutoTranslateMistralApiKey;
            ApiKeyIsVisible = true;

            _apiModels = MistralTranslate.Models.ToList();
            ModelIsVisible = true;
            ModelText = string.IsNullOrEmpty(Configuration.Settings.Tools.AutoTranslateMistralModel) ? _apiModels[0] : Configuration.Settings.Tools.AutoTranslateMistralModel;

            return;
        }

        if (engineType == typeof(DeepSeekTranslate))
        {
            FillUrls(new List<string>
            {
                Configuration.Settings.Tools.DeepSeekUrl,
            });

            ApiKeyText = Configuration.Settings.Tools.DeepSeekApiKey;
            ApiKeyIsVisible = true;

            _apiModels = DeepSeekTranslate.Models.ToList();
            ModelIsVisible = true;
            ModelText = string.IsNullOrEmpty(Configuration.Settings.Tools.DeepSeekModel) ? _apiModels[0] : Configuration.Settings.Tools.DeepSeekModel;

            return;
        }

        if (engineType == typeof(CrispAsrMadladTranslate))
        {
            if (string.IsNullOrEmpty(Se.Settings.AutoTranslate.CrispAsrExe))
            {
                Se.Settings.AutoTranslate.CrispAsrExe = new CrispAsrMadlad().GetExecutable();
                Configuration.Settings.Tools.AutoTranslateCrispAsrExe = Se.Settings.AutoTranslate.CrispAsrExe;
            }

            PopulateCrispAsrModels(Path.GetFileName(Se.Settings.AutoTranslate.CrispAsrModel ?? string.Empty));

            CrispAsrModelComboIsVisible = true;
            ButtonDownloadIsVisible = true;
            RefreshEngineUpdateButton();

            return;
        }

        throw new Exception($"Engine {translator.Name} not handled!");
    }

    partial void OnLlamaCppUseRemoteServerChanged(bool value)
    {
        // Ignore the programmatic assignment made while SetAutoTranslatorEngine builds the panel.
        if (_suppressLlamaCppRemoteToggle)
        {
            return;
        }

        Se.Settings.AutoTranslate.LlamaCppUseRemoteServer = value;

        // Swap the llama.cpp panel between the local model/server controls and the remote URL field.
        if (SelectedAutoTranslator is LlamaCppTranslate or LlamaCppAdvancedTranslate)
        {
            SetAutoTranslatorEngine(SelectedAutoTranslator);
        }
    }

    private void FillUrls(List<string> urls)
    {
        ApiUrlText = urls.Count > 0 ? urls[0] : string.Empty;
        _apiUrls = urls;
        ApiUrlIsVisible = true;
        ButtonApiUrlIsVisible = urls.Count > 0;
    }

    public static string EvaluateDefaultSourceLanguageCode(Encoding? encoding, Subtitle subtitle, ObservableCollection<TranslationPair> sourceLanguages)
    {
        var detected = encoding == null ? string.Empty : LanguageAutoDetect.AutoDetectGoogleLanguage(encoding);
        if (string.IsNullOrEmpty(detected))
        {
            // Preserve a Chinese writing system when it can be reliably identified.
            detected = LanguageAutoDetect.AutoDetectGoogleLanguageOrNull(subtitle, detectChineseScript: true) ?? string.Empty;
        }

        var previous = NormalizeSavedLanguageCode(Se.Settings.AutoTranslate.AutoTranslateLastSource,
            Se.Settings.AutoTranslate.AutoTranslateLastName);
        var previousLanguage = FindLanguage(sourceLanguages, previous);

        if (!string.IsNullOrEmpty(detected))
        {
            // The detector returns generic ISO codes. A provider may now expose only
            // region-specific entries, e.g. pt-PT and pt-BR with no bare "pt".
            var resolved = ResolveDetectedSourceLanguage(
                detected, sourceLanguages, previousLanguage, Se.Language.CultureName);
            if (resolved != null)
            {
                return resolved.Code;
            }
        }

        // Nothing recognizable, or a language this engine lacks - typically a line or two picked
        // for "Selected lines > Auto translate". Assuming English then pushed an English target
        // off the target combo, so it opened on German instead (#14926). The last source is a
        // better guess.
        if (previousLanguage != null)
        {
            return previousLanguage.Code;
        }

        // English is safer than selecting Abkhaz/Acehnese by index.
        return FindLanguage(sourceLanguages, "en")?.Code ?? string.Empty;
    }

    internal static TranslationPair? ResolveDetectedSourceLanguage(
        string detected, IList<TranslationPair> languages, TranslationPair? previousLanguage,
        string? uiCultureName = null)
    {
        if (string.IsNullOrWhiteSpace(detected))
        {
            return null;
        }

        // Generic detection must not discard a previously selected region or script.
        // Check before FindLanguage: Google includes a generic "zh" entry but now uses
        // explicit pt-PT/pt-BR entries, neither of which matches a bare detected "pt".
        if (previousLanguage != null &&
            ((detected.Equals("pt", StringComparison.OrdinalIgnoreCase) &&
              (previousLanguage.Code.Equals("pt", StringComparison.OrdinalIgnoreCase) ||
               previousLanguage.Code.StartsWith("pt-", StringComparison.OrdinalIgnoreCase) ||
               previousLanguage.Code.Equals("por_Latn", StringComparison.OrdinalIgnoreCase) ||
               previousLanguage.Name.Equals("Portuguese", StringComparison.OrdinalIgnoreCase) ||
               previousLanguage.Name.Equals("Brazilian Portuguese", StringComparison.OrdinalIgnoreCase) ||
               previousLanguage.Name.Equals("PORTUGUESE (BRAZIL)", StringComparison.OrdinalIgnoreCase))) ||
             (detected.Equals("zh", StringComparison.OrdinalIgnoreCase) &&
              (previousLanguage.Code.Equals("zh", StringComparison.OrdinalIgnoreCase) ||
               previousLanguage.Code.StartsWith("zh-", StringComparison.OrdinalIgnoreCase) ||
               previousLanguage.Code.Equals("zho_Hans", StringComparison.OrdinalIgnoreCase) ||
               previousLanguage.Code.Equals("zho_Hant", StringComparison.OrdinalIgnoreCase) ||
               previousLanguage.TwoLetterIsoLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase)))))
        {
            return previousLanguage;
        }

        // A detected language may not use the same code as the current translator, and
        // detection must not replace the region of a previous choice (fr-CA with fr-FR).
        if (previousLanguage != null &&
            detected.Equals(previousLanguage.TwoLetterIsoLanguageName, StringComparison.OrdinalIgnoreCase))
        {
            return previousLanguage;
        }

        var match = FindLanguage(languages, detected);
        if (match != null)
        {
            return match;
        }

        if (detected.Equals("pt", StringComparison.OrdinalIgnoreCase))
        {
            // A language detector cannot distinguish European from Brazilian Portuguese.
            // If this provider has no neutral "pt" entry, prefer the configured UI region.
            // Otherwise retain the provider's generic NLLB Portuguese entry, or fall back
            // to its original "Portuguese" (pt-PT) option rather than incorrectly claiming
            // the source is English. The user may still choose the other region explicitly.
            var generic = languages.FirstOrDefault(p =>
                p.Code.Equals("por_Latn", StringComparison.OrdinalIgnoreCase));
            if (generic != null)
            {
                return generic;
            }

            if (!string.IsNullOrWhiteSpace(uiCultureName))
            {
                if (uiCultureName.Equals("pt-BR", StringComparison.OrdinalIgnoreCase))
                {
                    var brazilian = FindLanguage(languages, "pt-BR");
                    if (brazilian != null)
                    {
                        return brazilian;
                    }
                }
                else if (uiCultureName.Equals("pt-PT", StringComparison.OrdinalIgnoreCase))
                {
                    var european = FindLanguage(languages, "pt-PT");
                    if (european != null)
                    {
                        return european;
                    }
                }
            }

            return FindLanguage(languages, "pt-PT") ??
                   FindLanguage(languages, "pt-BR");
        }

        return null;
    }

    /// <summary>
    /// The target language a freshly built target combo starts on: the last target used, then the
    /// last source if the last target is now the source (the reverse direction), then the UI
    /// language, then the OS language, then English - skipping any that is the source language (#14903).
    /// The OS language makes a Danish macOS with an English UI suggest Danish for an English
    /// subtitle instead of the German fallback.
    ///
    /// The old default only matched on <see cref="TranslationPair.Code"/> and guessed the user's
    /// language from the region part of the OS culture ("US" in "en-US"). The LLM engines keep the
    /// English name in Code ("Chinese") while the last target may have been saved as an ISO code
    /// ("zh"), so nothing matched and the combo fell back to its first entry - Abkhaz.
    /// </summary>
    internal static TranslationPair? FindDefaultTargetLanguage(
        IList<TranslationPair> targetLanguages,
        TranslationPair? sourceLanguage,
        string? lastTarget,
        string? uiCultureName,
        string? lastSource = null,
        string? osCultureName = null,
        string? savedProviderName = null)
    {
        if (targetLanguages.Count == 0)
        {
            return null;
        }

        var candidates = new List<string?> { NormalizeSavedLanguageCode(lastTarget, savedProviderName) };
        var lastTargetLanguage = FindLanguage(targetLanguages, candidates[0]);
        if (lastTargetLanguage != null && IsSameLanguage(lastTargetLanguage, sourceLanguage))
        {
            candidates.Add(NormalizeSavedLanguageCode(lastSource, savedProviderName));
        }

        AddCultureCandidates(candidates, uiCultureName);
        AddCultureCandidates(candidates, osCultureName);
        candidates.Add("en");
        candidates.Add("de");

        foreach (var candidate in candidates)
        {
            var language = FindLanguage(targetLanguages, candidate);
            if (language != null && !IsSameLanguage(language, sourceLanguage))
            {
                return language;
            }
        }

        return targetLanguages.FirstOrDefault(p => !IsSameLanguage(p, sourceLanguage)) ?? targetLanguages[0];
    }

    private static void AddCultureCandidates(List<string?> candidates, string? cultureName)
    {
        if (string.IsNullOrEmpty(cultureName))
        {
            return;
        }

        candidates.Add(cultureName);
        if (cultureName.Contains('-'))
        {
            candidates.Add(cultureName.Substring(0, cultureName.IndexOf('-')));
        }
    }

    // Saved settings refer to the provider that last wrote them. In particular the old
    // two-letter "pt" was European Portuguese in Gemini/ChatGPT, but Brazilian Portuguese
    // in Google V1 and V2. Both Google entries now store "pt-BR" explicitly; migrate legacy
    // "pt" only when its previous provider is known. Never infer a missing script.
    internal static string? NormalizeSavedLanguageCode(string? code, string? savedProviderName)
    {
        if (!string.Equals(code, "pt", StringComparison.OrdinalIgnoreCase))
        {
            return code;
        }

        if (string.Equals(savedProviderName, GoogleTranslateV1.StaticName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(savedProviderName, GoogleTranslateV2.StaticName, StringComparison.OrdinalIgnoreCase))
        {
            return "pt-BR";
        }

        if (string.Equals(savedProviderName, GeminiTranslate.StaticName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(savedProviderName, ChatGptTranslate.StaticName, StringComparison.OrdinalIgnoreCase))
        {
            return "pt-PT";
        }

        return code; // Historical codes without a known provider are inherently ambiguous.
    }

    /// <summary>
    /// The entry for a language Batch Convert saved as its two-letter ISO value, which for
    /// Google's Brazilian Portuguese used to be "pt".
    /// </summary>
    internal static TranslationPair? FindBatchConvertLanguage(IList<TranslationPair> languages, string? saved, string? savedProviderName)
    {
        return languages.FirstOrDefault(p => p.TwoLetterIsoLanguageName == saved)
               ?? FindLanguage(languages, NormalizeSavedLanguageCode(saved, savedProviderName));
    }

    // Only documented NLLB script-qualified codes can be reduced to a generic ISO code.
    // The lookup is lazy because most providers match a code/name without the NLLB fallback.
    private static readonly Lazy<HashSet<string>> KnownNllbLanguageCodes = new(() =>
        new HashSet<string>(new NoLanguageLeftBehindServe().GetSupportedTargetLanguages()
            .Select(p => NormalizeLanguageIdentifier(p.Code)), StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// The entry for a saved code or name, however the engine spells it: a code ("zh-CN",
    /// "zho_Hans"), an English name ("Chinese"), or the ISO code behind either.
    /// </summary>
    // Deliberately no lossy lookup of a script-qualified language by its bare ISO prefix.
    // Mapped aliases are only accepted when they pick exactly one current-provider entry.
    internal static TranslationPair? FindLanguage(IList<TranslationPair> languages, string? codeOrName)
    {
        if (string.IsNullOrWhiteSpace(codeOrName))
        {
            return null;
        }

        var exact = languages.FirstOrDefault(p => codeOrName.Equals(p.Code, StringComparison.OrdinalIgnoreCase))
                    ?? languages.FirstOrDefault(p => codeOrName.Equals(p.Name, StringComparison.OrdinalIgnoreCase));
        if (exact != null)
        {
            return exact;
        }

        var identifier = NormalizeLanguageIdentifier(codeOrName);
        var normalizedExact = languages.Where(p =>
                identifier.Equals(NormalizeLanguageIdentifier(p.Code), StringComparison.OrdinalIgnoreCase) ||
                identifier.Equals(NormalizeLanguageIdentifier(p.Name), StringComparison.OrdinalIgnoreCase))
            .Take(2).ToList();
        if (normalizedExact.Count == 1)
        {
            return normalizedExact[0];
        }
        if (normalizedExact.Count > 1)
        {
            return null;
        }

        // Known script/regional variants across NLLB, Google and LLM APIs. Use Code/Name
        // only: TwoLetterIsoLanguageName can collapse distinct scripts into the same "zh".
        // NLLB "por_Latn" is language-only, with no PT/BR distinction; the default here
        // follows its European Portuguese naming. It cannot reconstruct an unknown choice.
        string[][] aliases =
        {
            new[] { "zho_Hans", "zh-Hans", "zh-CN", "Chinese (Simplified)", "CHINESE_SIMPLIFIED" },
            new[] { "zho_Hant", "zh-Hant", "zh-TW", "Chinese (Traditional)", "CHINESE_TRADITIONAL" },
            new[] { "pt-PT", "por_Latn", "Portuguese", "PORTUGUESE", "Portuguese (European)", "Portuguese (Portugal)" },
            new[] { "pt-BR", "pb", "Brazilian Portuguese", "PORTUGUESE (BRAZIL)", "Portuguese (Brazil)", "Portuguese (Brazilian)" },
            new[] { "yue_Hant", "Cantonese", "Yue Chinese" },
        };

        foreach (var group in aliases)
        {
            if (!group.Any(alias => identifier.Equals(NormalizeLanguageIdentifier(alias), StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var groupMatches = languages.Where(p => group.Any(alias =>
                    alias.Equals(p.Code, StringComparison.OrdinalIgnoreCase) ||
                    alias.Equals(p.Name, StringComparison.OrdinalIgnoreCase)))
                .Take(2).ToList();
            if (groupMatches.Count == 0 && group[0].StartsWith("pt-", StringComparison.Ordinal))
            {
                return FindOnlyPortuguese(languages);
            }

            return groupMatches.Count == 1 ? groupMatches[0] : null;
        }

        // Exact provider ISO metadata may be shared by several entries (e.g. zh for both
        // Chinese scripts in NLLB, ks for two Kashmiri scripts). Never pick the first of those;
        // regions of one written language (en-AU, en-GB) are a different matter.
        var isoMatches = languages.Where(p =>
                identifier.Equals(NormalizeLanguageIdentifier(p.TwoLetterIsoLanguageName), StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (isoMatches.Count == 1)
        {
            return isoMatches[0];
        }
        if (isoMatches.Count > 1)
        {
            return FindByIsoEnglishName(languages, identifier) ?? FindRegionOfOneWrittenLanguage(isoMatches, identifier);
        }

        // NLLB includes individual ISO-639-3 language identifiers, not all of which are
        // covered by ISO-639-2. Translate only known language-equivalent prefixes.
        var dash = identifier.IndexOf('-');
        var prefix = dash >= 0 ? identifier[..dash] : identifier;
        if (prefix.Length == 2 && dash < 0)
        {
            // A bare "pt" does not say which region, and "Portuguese" alone would answer European.
            return identifier.Equals("pt", StringComparison.OrdinalIgnoreCase)
                ? null
                : FindByIsoEnglishName(languages, identifier);
        }
        if (prefix.Length != 3)
        {
            return null;
        }

        var iso = prefix.ToLowerInvariant() switch
        {
            "arb" => "ar", // Modern Standard Arabic
            "pes" => "fa", // Western Persian
            "zsm" => "ms", // Standard Malay
            "nob" => "no", // Bokmål -> generic Norwegian where no variant exists
            "yue" => "yue", // Cantonese
            _ => Iso639Dash2LanguageCode.GetTwoLetterCodeFromThreeLetterCode(prefix),
        };
        if (string.IsNullOrEmpty(iso))
        {
            return null;
        }

        // A three-letter prefix alone cannot preserve an explicitly selected writing
        // system. For NLLB languages with more than one script, a generic provider code
        // is not proof of script compatibility. Keep only native-script Arabic as a
        // deliberate, unambiguous exception (arb_Arab -> ar); let the UI choose another
        // default rather than silently turning Romanized Arabic into Arabic script.
        if (dash >= 0 &&
            (!KnownNllbLanguageCodes.Value.Contains(identifier) ||
             prefix is "ace" or "bjn" or "kas" or "knc" or "min" or "taq" or "zho" ||
             (prefix == "arb" && !identifier.Equals("arb-Arab", StringComparison.OrdinalIgnoreCase))))
        {
            return null;
        }

        var isoCodeMatches = languages.Where(p => iso.Equals(p.Code, StringComparison.OrdinalIgnoreCase) ||
                                                  iso.Equals(p.TwoLetterIsoLanguageName, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToList();
        if (isoCodeMatches.Count == 1)
        {
            return isoCodeMatches[0];
        }
        if (isoCodeMatches.Count > 1)
        {
            return null;
        }

        return FindByIsoEnglishName(languages, iso);
    }

    private static TranslationPair? FindByIsoEnglishName(IList<TranslationPair> languages, string iso)
    {
        var englishName = Iso639Dash2LanguageCode.List
            .FirstOrDefault(l => l.TwoLetterCode.Equals(iso, StringComparison.OrdinalIgnoreCase))?.EnglishName;
        if (englishName == null)
        {
            return null;
        }

        var byName = languages.Where(p => englishName.Equals(p.Name, StringComparison.OrdinalIgnoreCase))
            .Take(2).ToList();
        return byName.Count == 1 ? byName[0] : null;
    }

    // A code like "en-AU" names a region, unlike "sr-Cyrl-RS" or "kas_Arab". Portuguese and
    // Chinese regions stay out: those choices are exactly what must not be guessed.
    private static TranslationPair? FindRegionOfOneWrittenLanguage(List<TranslationPair> matches, string iso)
    {
        if (iso.Equals("pt", StringComparison.OrdinalIgnoreCase) || iso.Equals("zh", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return matches.All(p => IsRegionalCode(p.Code)) ? matches[0] : null;
    }

    private static bool IsRegionalCode(string code)
    {
        var parts = code.Split('-');
        return parts.Length == 2 && parts[1].Length == 2;
    }

    // The two Portuguese regions read alike, so an engine with a single Portuguese entry is a
    // better answer for either of them than dropping the language altogether.
    private static TranslationPair? FindOnlyPortuguese(IList<TranslationPair> languages)
    {
        var portuguese = languages.Where(p => p.Name.StartsWith("Portuguese", StringComparison.OrdinalIgnoreCase))
            .Take(2).ToList();
        return portuguese.Count == 1 ? portuguese[0] : null;
    }

    private static string NormalizeLanguageIdentifier(string? value)
    {
        return (value ?? string.Empty).Trim().Replace('_', '-');
    }

    private static bool IsSameLanguage(TranslationPair language, TranslationPair? other)
    {
        return other != null &&
               ((!string.IsNullOrEmpty(language.Code) && language.Code.Equals(other.Code, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(language.Name) && language.Name.Equals(other.Name, StringComparison.OrdinalIgnoreCase)));
    }

    public void KeyDown(KeyEventArgs e)
    {
        if (HandleFindReplaceKeys(e))
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            Cancel();
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            RunDefaultButton(e);
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/auto-translate");
        }
    }

    /// <summary>
    /// The row grid marks Enter as handled without doing anything with it, so a key press made
    /// with a line selected never reached the window. Take it while the event tunnels down when
    /// the grid has the keyboard - everything else that uses Enter (a focused button, an open
    /// combo box drop-down) is left alone and answered by <see cref="KeyDown"/> on the way back up.
    /// </summary>
    public void PreviewKeyDown(KeyEventArgs e)
    {
        // e.Source is TextBox: the translation column's in-place editor owns Enter (it commits).
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && RowGrid?.IsKeyboardFocusWithin == true && e.Source is not TextBox)
        {
            RunDefaultButton(e);
        }
    }

    internal enum DefaultButtonAction
    {
        None,
        Translate,
        Ok,
    }

    /// <summary>
    /// What Enter does in the window - the same rule that gives one of the footer buttons the
    /// accent colour: Translate until something has been translated, then OK. Nothing while a
    /// translation is running, as both buttons are disabled then.
    /// </summary>
    internal DefaultButtonAction GetDefaultButtonAction()
    {
        if (IsOkPrimary)
        {
            return DefaultButtonAction.Ok;
        }

        return IsTranslatePrimary ? DefaultButtonAction.Translate : DefaultButtonAction.None;
    }

    /// <summary>
    /// Avalonia has no WinForms-style AcceptButton, so the accented button only looked like the
    /// default one: Enter did nothing unless that button also had keyboard focus. Anything that
    /// uses Enter itself - a focused button, an open combo box drop-down - has already marked the
    /// key handled before it reaches the window.
    /// </summary>
    private void RunDefaultButton(KeyEventArgs e)
    {
        switch (GetDefaultButtonAction())
        {
            case DefaultButtonAction.Ok:
                e.Handled = true;
                Ok();
                break;
            case DefaultButtonAction.Translate:
                e.Handled = true;
                TranslateCommand.Execute(null);
                break;
        }
    }

    /// <summary>
    /// Marshals row writes from the background translation loop to the UI thread -
    /// the rows are grid-bound and Avalonia bindings are not thread-safe.
    /// </summary>
    private static void ApplyRowUpdateOnUiThread(Action action)
    {
        Dispatcher.UIThread.Invoke(action);
    }

    internal void OnClosing()
    {
        // The OS close button bypasses the Cancel command - stop a running translation
        // loop so it does not keep calling the translation API against a closed window.
        var wasTranslating = !IsTranslateEnabled;
        _abort = true;
        _cancellationTokenSource.Cancel();
        if (wasTranslating)
        {
            StopLocalLlamaCppServerAfterCancel();
        }
    }

    internal void OnLoaded()
    {
        Dispatcher.UIThread.Invoke(() =>
        {
            var rows = _subtitle.Paragraphs.Select(p => new TranslateRow
            {
                Number = p.Number,
                Show = p.StartTime.TimeSpan,
                Hide = p.EndTime.TimeSpan,
                Duration = p.Duration.ToShortDisplayString(),
                Text = p.Text,
            });

            Rows.Clear();
            Rows.AddRange(rows);

            // Restore the engine before building its language lists. Building them for the
            // constructor's default engine first let the engine-change carry-over (#13943) replace
            // the saved target with whatever that other engine had fallen back to (#14903).
            if (!string.IsNullOrEmpty(Se.Settings.AutoTranslate.AutoTranslateLastName))
            {
                var autoTranslator = AutoTranslators.FirstOrDefault(x => x.Name == Se.Settings.AutoTranslate.AutoTranslateLastName);
                if (autoTranslator != null)
                {
                    SetAutoTranslatorEngine(autoTranslator);
                }
                else
                {
                    // The saved engine is gone (e.g. DeepLX was removed) - never auto-start with
                    // the first engine in the list; open the dialog so the user picks one.
                    _autoStart = false;
                }
            }

            UpdateSourceLanguages(SelectedAutoTranslator);
            UpdateTargetLanguages(SelectedAutoTranslator);

            if (Rows.Count > 0)
            {
                SelectedTranslateRow = Rows[0];
            }
        });

        if (_autoStart)
        {
            Dispatcher.UIThread.Post(async () => await DoTranslate(onlyCurrentLine: false));
        }
    }
}
