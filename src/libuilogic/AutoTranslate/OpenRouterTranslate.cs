using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Settings;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.UiLogic.Translate;
using System.Net.Http.Headers;
using System.Text;
using Nikse.SubtitleEdit.UiLogic.Http;

namespace Nikse.SubtitleEdit.UiLogic.AutoTranslate
{
    public class OpenRouterTranslate : IAutoTranslator, IDisposable
    {
        private HttpClient _httpClient = null!;

        public static string StaticName { get; set; } = "OpenRouter";
        public override string ToString() => StaticName;
        public string Name => StaticName;
        public string Url => "https://openrouter.ai/";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1500;

        /// <summary>
        /// See https://openrouter.ai/docs/models
        /// </summary>
        public static string[] Models => new[]
        {
            // High-Reasoning & Multilingual (The Leaders)
            "openai/gpt-5.6-sol",                       // OpenAI flagship for complex professional work
            "openai/gpt-6.3-astra",
            "openai/gpt-6.2-astra",
            "openai/gpt-6.2-sol",                       // Newest OpenAI balanced model
            "openai/gpt-6.1-sol",                       // Previous OpenAI flagship
            "openai/gpt-6-sol",                         // GPT-6 flagship
            "openai/gpt-6.1-terra",                     // Newest OpenAI mid-tier, balanced cost
            "openai/gpt-5.5",                           // Previous-gen flagship general-purpose translator
            "anthropic/claude-opus-5.6",                // Current Anthropic flagship for nuanced translation
            "anthropic/claude-sonnet-5.6",              // Strong balance of quality and cost
            "anthropic/claude-opus-5.5",                // Previous-gen Opus
            "anthropic/claude-sonnet-5.5",              // Previous-gen Sonnet
            "anthropic/claude-fable-5.2",               // Anthropic Fable, newest
            "anthropic/claude-opus-5",                  // Previous Anthropic flagship
            "anthropic/claude-opus-4.8",                // Exceptional nuance and formal tone preservation
            "anthropic/claude-sonnet-5",                // Previous-gen Sonnet
            "google/gemini-4-neon",                     // Google's newest frontier model, fast
            "google/gemini-4-carbon",                   // Google frontier flagship
            "google/gemini-4-argon",
            "google/gemini-4-hydrogen",                 // Fast, low-cost Gemini 4
            "google/gemini-3.1-pro-preview",            // Massive context for translating whole books
            "deepseek/deepseek-v4-pro",                 // The most cost-effective reasoning translator
            "z-ai/glm-5.4",
            "z-ai/glm-5.3",                             // Strong open-weight generalist
            "z-ai/glm-5.2",                             // Previous GLM generalist
            "moonshotai/kimi-k3.1-pro",                 // Newest Kimi, strong for Asian languages
            "moonshotai/kimi-k3",                       // Strong for Asian languages
            "moonshotai/kimi-k2.6",                     // Previous Kimi
            "x-ai/grok-4.7",                            // xAI flagship

            // Efficient / Fast Translation
            "openai/gpt-5.6-terra",                     // Balanced intelligence and cost
            "openai/gpt-6-luna",                        // GPT-6 cost-optimized, high-volume
            "openai/gpt-5.6-luna",                      // Cost-optimized, high-volume
            "google/gemini-3.8-flash",                  // Google's newest flash model, cheaper and smarter
            "google/gemini-3.6-flash",                  // Strong previous-gen flash model
            "google/gemini-3.1-flash-lite",             // Speed-optimized multimodal
            "anthropic/claude-haiku-5.5",               // Fast Anthropic option
            "anthropic/claude-haiku-4.5",               // Previous fast Anthropic option
            "deepseek/deepseek-v4.1-flash",             // Low-latency DeepSeek

            // Specialized & Open-Weight (High Translation Performance)
            "qwen/qwen4-max",                           // Newest Qwen flagship
            "qwen/qwen4-35b-a3b",
            "qwen/qwen3.8-flash-next",
            "qwen/qwen3.8-max-0902",                    // Dominant for Asian & Middle Eastern languages
            "tencent/hy4",                              // Tencent flagship, strong for Chinese
            "tencent/hy4-flash",
            "minimax/minimax-m4",
            "minimax/minimax-m3.1-flash",               // Cheap, fast MiniMax generalist
            "meta-llama/llama-4-maverick",              // MoE architecture, strong multilingual coverage
            "meta/muse-ember-1.1",
            "meta/muse-ember",                          // Meta small, very low cost
            "mistralai/mistral-large-4-0",              // Superior for European romance languages (preview)
            "mistralai/mistral-large-2512",             // Mistral Large 3
            "mistralai/mistral-medium-3-5",             // Solid mid-tier European-language model

            // Free tier
            "google/gemma-4-31b-it:free",               // High-quality free-tier model
            "google/gemma-4-26b-a4b-it:free",           // Free-tier MoE alternative
        };

        /// <summary>
        /// Endpoint used when the url in settings is only the service base - see <see cref="AutoTranslateUrl"/>.
        /// </summary>
        public const string DefaultUrl = "https://openrouter.ai/api/v1/chat/completions";

        public static string ResolveModel(string? model, string? url)
        {
            if (string.IsNullOrWhiteSpace(model))
            {
                return Models[0];
            }

            // The remaining ERNIE route is paid. Keep saved free selections on a free route.
            if (model.Equals("baidu/ernie-5.5-flash-preview:free", StringComparison.OrdinalIgnoreCase) &&
                AutoTranslateUrl.UsesDefaultHost(url, DefaultUrl))
            {
                return "google/gemma-4-31b-it:free";
            }

            return model;
        }

        public void Initialize()
        {
            _httpClient?.Dispose();
            _httpClient = HttpClientFactoryWithProxy.CreateHttpClientWithProxy();
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Content-Type", "application/json");
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("accept", "application/json");
            _httpClient.BaseAddress = new Uri(AutoTranslateUrl.Complete(Configuration.Settings.Tools.OpenRouterUrl, DefaultUrl));
            _httpClient.Timeout = TimeSpan.FromMinutes(15);

            if (!string.IsNullOrEmpty(Configuration.Settings.Tools.OpenRouterApiKey))
            {
                _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer " + Configuration.Settings.Tools.OpenRouterApiKey);
            }
        }

        public List<TranslationPair> GetSupportedSourceLanguages()
        {
            return ListLanguages();
        }

        public List<TranslationPair> GetSupportedTargetLanguages()
        {
            return ListLanguages();
        }

        public async Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            var model = ResolveModel(Configuration.Settings.Tools.OpenRouterModel, Configuration.Settings.Tools.OpenRouterUrl);

            if (string.IsNullOrEmpty(Configuration.Settings.Tools.OpenRouterPrompt))
            {
                Configuration.Settings.Tools.OpenRouterPrompt = new ToolsSettings().OpenRouterPrompt;
            }
            var prompt = string.Format(Configuration.Settings.Tools.OpenRouterPrompt, sourceLanguageCode, targetLanguageCode);
            var input = "{\"model\": \"" + Json.EncodeJsonText(model) + "\",\"messages\": [{ \"role\": \"user\", \"content\": \"" + Json.EncodeJsonText(prompt) + "\\n\\n" + Json.EncodeJsonText(text.Trim()) + "\" }]}";

            var content = new StringContent(input, Encoding.UTF8);
            content.Headers.ContentType = MediaTypeHeaderValue.Parse("application/json");
            var result = await TransientHttpRetry.SendAsync(Name, requestToken => _httpClient.PostAsync(string.Empty, content, requestToken), cancellationToken);
            var bytes = await result.Content.ReadAsByteArrayAsync(cancellationToken);
            var json = Encoding.UTF8.GetString(bytes).Trim();

            if (!result.IsSuccessStatusCode)
            {
                Error = json;
                SeLogger.Error("OpenRouter Translate failed calling API: Status code=" + result.StatusCode + Environment.NewLine + json);
            }

            result.EnsureSuccessStatusCode();

            var parser = new SeJsonParser();
            var resultText = parser.GetFirstObject(json, "content");
            if (resultText == null)
            {
                return string.Empty;
            }

            var outputText = Json.DecodeJsonText(resultText).Trim();
            if (outputText.StartsWith('"') && outputText.EndsWith('"') && !text.StartsWith('"'))
            {
                outputText = outputText.Trim('"').Trim();
            }

            outputText = ChatGptTranslate.FixNewLines(outputText);
            outputText = ChatGptTranslate.RemovePreamble(text, outputText);
            outputText = ChatGptTranslate.DecodeUnicodeEscapes(outputText);
            return outputText.Trim();
        }

        public static List<TranslationPair> ListLanguages()
        {
            return ChatGptTranslate.ListLanguages();
        }

        public void Dispose()
        {
            _httpClient?.Dispose();
        }
    }
}
