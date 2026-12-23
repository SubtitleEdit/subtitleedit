using Nikse.SubtitleEdit.Features.Translate.LlamaCppAdvanced;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.UiLogic.Http;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;
using System.Collections.Generic;
using System;

namespace Nikse.SubtitleEdit.Logic.Config;

public class SeAutoTranslate
{
    public const int DefaultCopyPasteMaxBlockSize = 1450;
    public const string DefaultCopyPasteLineSeparator = "@@@";

    public string AutoTranslateLastName { get; set; } = string.Empty;
    public string AutoTranslateLastSource { get; set; } = string.Empty;
    public string AutoTranslateLastTarget { get; set; } = string.Empty;
    public bool TranslateSelectedLinesInPlace { get; set; }
    public bool UsePostProcessDictionary { get; set; }

    /// <summary>
    /// Shows the post-processing dictionary in the Auto Translate window (Options > Settings > Tools).
    /// Off hides it there and no dictionary fixes are applied.
    /// </summary>
    public bool ShowPostProcessDictionary { get; set; } = true;
    public string ChatGptUrl { get; set; }
    public string ChatGptPrompt { get; set; }
    public string ChatGptApiKey { get; set; }
    public string ChatGptModel { get; set; }
    public string OpenAiCompatibleUrl { get; set; }
    public string OpenAiCompatiblePrompt { get; set; }
    public string OpenAiCompatibleApiKey { get; set; }
    public string OpenAiCompatibleModel { get; set; }
    public string OpenCodeGoApiKey { get; set; } = string.Empty;
    public string OpenCodeGoModel { get; set; } = OpenCodeGoTranslate.DefaultModel;
    public string OllamaPrompt { get; set; }
    public string OllamaModel { get; set; }
    public string OllamaModels { get; set; }
    public string OllamaUrl { get; set; }
    public string LmStudioApiUrl { get; set; }
    public string LmStudioModel { get; set; }
    public string LmStudioPrompt { get; set; }
    public string LlamaCppApiUrl { get; set; }
    public string LlamaCppModel { get; set; }
    public string LlamaCppPrompt { get; set; }

    /// <summary>
    /// When true, connect to an external/remote llama.cpp server at <see cref="LlamaCppApiUrl"/>
    /// (e.g. a GPU box) instead of downloading a model and managing a local server (#11584).
    /// </summary>
    public bool LlamaCppUseRemoteServer { get; set; }
    public SeLlamaCppAdvanced LlamaCppAdvanced { get; set; } = new();

    // The Ollama advanced engine uses Ollama's OpenAI-compatible endpoint, not the native
    // /api/generate URL the classic Ollama engine stores in OllamaUrl.
    public string OllamaAdvancedUrl { get; set; } = OllamaAdvancedTranslate.DefaultUrl;
    public string OllamaAdvancedModel { get; set; } = string.Empty;

    // LM Studio advanced: same advanced engine against LM Studio's OpenAI-compatible endpoint.
    public string LmStudioAdvancedUrl { get; set; } = LmStudioAdvancedTranslate.DefaultUrl;
    public string LmStudioAdvancedModel { get; set; } = string.Empty;

    // OpenAI Compatible advanced: the advanced engine against any OpenAI-style endpoint, for example
    // a hosted provider. Url, model and key as for the regular OpenAI Compatible engine.
    public string OpenAiCompatibleAdvancedUrl { get; set; } = OpenAiCompatibleTranslate.DefaultUrl;
    public string OpenAiCompatibleAdvancedModel { get; set; } = string.Empty;
    public string OpenAiCompatibleAdvancedApiKey { get; set; } = string.Empty;

    // The working settings persist independently of explicitly saved profiles.
    public SeLlamaCppAdvanced? OpenAiCompatibleAdvancedSettings { get; set; }
    public List<SeOpenAiAdvancedProfile> OpenAiAdvancedProfiles { get; set; } = new();
    public string OpenAiAdvancedProfileName { get; set; } = string.Empty;

    public void EnsureOpenAiAdvancedProfiles()
    {
        // Older versions shared the prompt and request options with llama.cpp.
        OpenAiCompatibleAdvancedSettings ??= LlamaCppAdvanced with { };
        if (OpenAiAdvancedProfiles.Count == 0)
        {
            OpenAiAdvancedProfileName = "Default";
            OpenAiAdvancedProfiles.Add(new SeOpenAiAdvancedProfile
            {
                Name = OpenAiAdvancedProfileName,
                Url = OpenAiCompatibleAdvancedUrl,
                ApiKey = OpenAiCompatibleAdvancedApiKey,
                Model = OpenAiCompatibleAdvancedModel,
                Settings = OpenAiCompatibleAdvancedSettings with { },
            });
        }
    }

    // Optional keys for a llama.cpp, Ollama or LM Studio server that asks for one, sent as a
    // Bearer token. One per URL setting above, so a key only ever goes to the address it was
    // entered for; the llama.cpp key is for the external server (the two llama.cpp engines share
    // LlamaCppApiUrl), the server Subtitle Edit starts itself takes none.
    public string LlamaCppApiKey { get; set; } = string.Empty;
    public string OllamaApiKey { get; set; } = string.Empty;
    public string LmStudioApiKey { get; set; } = string.Empty;
    public string OllamaAdvancedApiKey { get; set; } = string.Empty;
    public string LmStudioAdvancedApiKey { get; set; } = string.Empty;
    public string GroqUrl { get; set; }
    public string GroqPrompt { get; set; }
    public string GroqApiKey { get; set; }
    public string GroqModel { get; set; }
    public string GoogleApiV2Key { get; set; }
    public string MicrosoftBingApiId { get; set; }
    public string MicrosoftTranslatorApiKey { get; set; }
    public string MicrosoftTranslatorTokenEndpoint { get; set; }
    public string MicrosoftTranslatorCategory { get; set; }
    public string MicrosoftTranslatorRegion { get; set; }
    public decimal RequestMaxBytes { get; set; }
    public decimal RequestDelaySeconds { get; set; }

    /// <summary>
    /// Times a request that failed with a busy/overloaded server (429, 503...) or a dropped
    /// connection is sent again before the line or file fails; 0 turns retrying off (#17087).
    /// </summary>
    public int RetryCount { get; set; }

    /// <summary>
    /// Longest wait between retries in seconds - the waits grow 5, 15, 45... up to this.
    /// </summary>
    public int RetryDelaySeconds { get; set; }

    /// <summary>
    /// Keep lines wrapped in music symbols (e.g. "♪ lyrics ♪") in the source language instead of
    /// sending them to the translator (#9969).
    /// </summary>
    public bool KeepMusicLinesUntranslated { get; set; }

    /// <summary>
    /// Line-merge strategy per translation engine, keyed by engine name.
    /// A missing entry means <see cref="TranslateStrategy.Default"/>.
    /// </summary>
    public Dictionary<string, string> EngineStrategies { get; set; } = new();
    public string? CopyPasteProvider { get; set; }
    public int CopyPasteMaxBlockSize { get; set; }
    public string CopyPasteLineSeparator { get; set; }
    public string OpenRouterUrl { get; set; }
    public string OpenRouterPrompt { get; set; }
    [Obsolete("Use Se.Settings.Providers.OpenRouterApiKey - kept only so old settings files can be migrated.")]
    public string OpenRouterApiKey { get; set; } = string.Empty;
    public string OpenRouterModel { get; set; }
    public string LibreTranslateApiKey { get; set; }
    public string LibreTranslateUrl { get; set; }
    public string DeepLApiKey { get; set; }
    public string DeepLUrl { get; set; }
    public string DeepLFormality { get; set; }
    public string MyMemoryApiKey { get; set; }
    public string NllbApiUrl { get; set; }
    public string NllbServeUrl { get; set; }
    public string NllbServeModel { get; set; }
    public string DeepSeekUrl { get; set; }
    public string DeepSeekPrompt { get; set; }
    public string DeepSeekApiKey { get; set; }
    public string DeepSeekModel { get; set; }
    public string NvidiaUrl { get; set; }
    public string NvidiaPrompt { get; set; }
    public string NvidiaApiKey { get; set; }
    public string NvidiaModel { get; set; }
    public string PapagoApiKeyId { get; set; }
    public string PapagoApiKey { get; set; }
    [Obsolete("Use Se.Settings.Providers.MistralApiKey - kept only so old settings files can be migrated.")]
    public string MistralApiKey { get; set; } = string.Empty;
    public string MistralUrl { get; set; }
    public string MistralModel { get; set; }
    public string MistralPrompt { get; set; }
    public string ApiRouteUrl { get; set; }
    public string ApiRoutePrompt { get; set; }
    public string ApiRouteApiKey { get; set; }
    public string ApiRouteModel { get; set; }
    public string OpperUrl { get; set; }
    public string OpperPrompt { get; set; }
    public string OpperApiKey { get; set; }
    public string OpperModel { get; set; }

    public string PerplexityUrl { get; set; }
    public string PerplexityPrompt { get; set; }
    public string PerplexityApiKey { get; set; }
    public string PerplexityModel { get; set; }

    public string LaraUrl { get; set; }
    public string LaraApiId { get; set; }
    public string LaraApiSecret { get; set; }


    public string AnthropicApiUrl { get; set; }
    public string AnthropicPrompt { get; set; }
    public string AnthropicApiKey { get; set; }
    public string AnthropicApiModel { get; set; }
    public string BaiduUrl { get; set; }
    public string BaiduApiKey { get; set; }
    public string GeminiProApiKey { get; set; }
    public string GeminiModel { get; set; }
    public string GeminiPrompt { get; set; }
    public string CrispAsrExe { get; set; }
    public string CrispAsrModel { get; set; }

    public SeAutoTranslate()
    {
        AnthropicApiKey = string.Empty;
        AnthropicApiModel = AnthropicTranslate.Models[0];
        AnthropicApiUrl = AnthropicTranslate.DefaultUrl;
        AnthropicPrompt = "Translate from {0} to {1}, keep sentences in {1} as they are, keep punctuation as input, keep line breaks exactly the same, do not censor the translation, give only the output without comments:";
        ApiRouteApiKey = string.Empty;
        ApiRouteModel = ApiRouteTranslate.Models[0];
        ApiRoutePrompt = "Translate from {0} to {1}, keep punctuation as input, do not censor the translation, give only the output without comments:";
        ApiRouteUrl = ApiRouteTranslate.DefaultUrl;
        OpperApiKey = string.Empty;
        OpperModel = OpperTranslate.Models[0];
        OpperPrompt = "Translate from {0} to {1}, keep punctuation as input, do not censor the translation, give only the output without comments:";
        OpperUrl = OpperTranslate.DefaultUrl;
        PerplexityApiKey = string.Empty;
        PerplexityModel = PerplexityTranslate.Models[0];
        PerplexityPrompt = "Translate from {0} to {1}, keep punctuation as input, do not censor the translation, give only the output without comments:";
        PerplexityUrl = PerplexityTranslate.DefaultUrl;
        LaraUrl = "https://api.laratranslate.com";
        BaiduApiKey = string.Empty;
        BaiduUrl = "https://fanyi-api.baidu.com";
        ChatGptApiKey = string.Empty;
        ChatGptModel = ChatGptTranslate.DefaultModel;
        ChatGptPrompt = "Translate from {0} to {1}, keep punctuation as input, do not censor the translation, give only the output without comments:";
        ChatGptUrl = ChatGptTranslate.DefaultUrl;
        OpenAiCompatibleApiKey = string.Empty;
        OpenAiCompatibleModel = string.Empty;
        OpenAiCompatiblePrompt = "Translate from {0} to {1}, keep punctuation as input, keep line breaks exactly the same, do not censor the translation, give only the output without comments:";
        OpenAiCompatibleUrl = OpenAiCompatibleTranslate.DefaultUrl;
        CopyPasteLineSeparator = DefaultCopyPasteLineSeparator;
        CopyPasteMaxBlockSize = DefaultCopyPasteMaxBlockSize;
        DeepLApiKey = string.Empty;
        DeepLFormality = string.Empty;
        DeepLUrl = "https://api-free.deepl.com/";
        DeepSeekApiKey = string.Empty;
        DeepSeekModel = DeepSeekTranslate.Models[0];
        DeepSeekPrompt = "Translate from {0} to {1}, keep punctuation as input, do not censor the translation, give only the output without comments:";
        DeepSeekUrl = DeepSeekTranslate.DefaultUrl;
        NvidiaApiKey = string.Empty;
        NvidiaModel = NvidiaTranslate.Models[0];
        NvidiaPrompt = "Translate from {0} to {1}, keep punctuation as input, do not censor the translation, give only the output without comments:";
        NvidiaUrl = NvidiaTranslate.DefaultUrl;
        GeminiModel = GeminiTranslate.Models[0];
        GeminiProApiKey = string.Empty;
        GeminiPrompt = "Please translate the following text from {0} to {1}, do not censor the translation, only write the result:";
        GoogleApiV2Key = string.Empty;
        GroqApiKey = string.Empty;
        GroqModel = GroqTranslate.Models[0];
        GroqPrompt = "Translate from {0} to {1}, keep punctuation as input, do not censor the translation, give only the output without comments:";
        GroqUrl = GroqTranslate.DefaultUrl;
        LibreTranslateApiKey = string.Empty;
        LibreTranslateUrl = "http://localhost:5000/";
        LibreTranslateUrl = "http://localhost:5000/";
        LlamaCppApiUrl = LlamaCppTranslate.DefaultUrl;
        LlamaCppModel = string.Empty;
        LlamaCppPrompt = "Translate from {0} to {1}, keep punctuation as input, do not censor the translation, give only the output without comments:";
        LmStudioApiUrl = LmStudioTranslate.DefaultUrl;
        LmStudioModel = string.Empty;
        LmStudioPrompt = "Translate from {0} to {1}, keep punctuation as input, do not censor the translation, give only the output without comments:";
        MicrosoftBingApiId = string.Empty;
        MicrosoftTranslatorApiKey = string.Empty;
        MicrosoftTranslatorCategory = string.Empty;
        MicrosoftTranslatorRegion = string.Empty;
        MicrosoftTranslatorTokenEndpoint = "https://api.cognitive.microsoft.com/sts/v1.0/issueToken";
        MistralModel = MistralTranslate.Models[0];
        MistralPrompt = "Translate from {0} to {1}, keep punctuation as input, do not censor the translation, give only the output without comments:";
        MistralUrl = MistralTranslate.DefaultUrl;
        MyMemoryApiKey = string.Empty;
        NllbApiUrl = "http://localhost:7860/api/v4/";
        NllbServeModel = string.Empty;
        NllbServeUrl = "http://127.0.0.1:6060/";
        OllamaModel = string.Empty;
        OllamaModels = "gemma4,gemma4:e4b,qwen3,qwen3:4b,llama3.2,mistral-small3.2";
        OllamaPrompt = "Translate from {0} to {1}, keep punctuation as input, do not censor the translation, give only the output without comments or notes:";
        OllamaUrl = OllamaTranslate.DefaultUrl;
        OpenRouterModel = OpenRouterTranslate.Models[0];
        OpenRouterPrompt = "Translate from {0} to {1}, keep punctuation as input, do not censor the translation, give only the output without comments:";
        OpenRouterUrl = OpenRouterTranslate.DefaultUrl;
        PapagoApiKey = string.Empty;
        PapagoApiKeyId = string.Empty;
        RequestMaxBytes = 1000;
        RetryCount = TransientHttpRetry.DefaultRetryCount;
        RetryDelaySeconds = TransientHttpRetry.DefaultRetryDelaySeconds;
        CrispAsrExe = string.Empty;
        CrispAsrModel = string.Empty;
        LaraApiId = string.Empty;
        LaraApiSecret = string.Empty;
    }

    public bool IsTranslateEachLineSeparately(string engineName)
    {
        return !string.IsNullOrEmpty(engineName) &&
               EngineStrategies.TryGetValue(engineName, out var strategy) &&
               strategy == nameof(TranslateStrategy.TranslateEachLineSeparately);
    }
}
