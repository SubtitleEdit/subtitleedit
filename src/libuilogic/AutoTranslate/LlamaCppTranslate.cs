using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Settings;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.UiLogic.Translate;
using System.Net.Http.Headers;
using System.Text;
using Nikse.SubtitleEdit.UiLogic.Http;

namespace Nikse.SubtitleEdit.UiLogic.AutoTranslate
{
    public class LlamaCppTranslate : IAutoTranslator, IDisposable
    {
        private HttpClient _httpClient = null!;

        public static string StaticName { get; set; } = "llama.cpp (local LLM)";
        public override string ToString() => StaticName;
        public string Name => StaticName;
        public string Url => "https://github.com/ggml-org/llama.cpp";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1000;

        /// <summary>
        /// Endpoint used when the url in settings is only the service base - see <see cref="AutoTranslateUrl"/>.
        /// </summary>
        public const string DefaultUrl = "http://localhost:8080/v1/chat/completions";

        public void Initialize()
        {
            _httpClient?.Dispose();
            _httpClient = HttpClientFactoryWithProxy.CreateHttpClientWithProxy();
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Content-Type", "application/json");
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("accept", "application/json");
            _httpClient.BaseAddress = new Uri(AutoTranslateUrl.Complete(Configuration.Settings.Tools.LlamaCppApiUrl, DefaultUrl));
            _httpClient.Timeout = TimeSpan.FromMinutes(15);

            // Optional: a llama-server started with --api-key, or one behind a reverse proxy.
            if (!string.IsNullOrEmpty(Configuration.Settings.Tools.LlamaCppApiKey))
            {
                _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer " + Configuration.Settings.Tools.LlamaCppApiKey);
            }
        }

        public List<TranslationPair> GetSupportedSourceLanguages()
        {
            return ChatGptTranslate.ListLanguages();
        }

        public List<TranslationPair> GetSupportedTargetLanguages()
        {
            return ChatGptTranslate.ListLanguages();
        }

        public async Task<string> Translate(string text, string sourceLanguageCode, string targetLanguageCode, CancellationToken cancellationToken)
        {
            Error = string.Empty; // describes this line's failure only - never an earlier line's
            var template = Configuration.Settings.Tools.LlamaCppModelPrompt;
            if (string.IsNullOrWhiteSpace(template))
            {
                if (string.IsNullOrWhiteSpace(Configuration.Settings.Tools.LlamaCppPrompt))
                {
                    Configuration.Settings.Tools.LlamaCppPrompt = new ToolsSettings().LlamaCppPrompt;
                }

                template = Configuration.Settings.Tools.LlamaCppPrompt;
            }

            // The "codes" this engine receives are already English language names - ListLanguages()
            // puts the name in TranslationPair.Code - which is what the templates expect.
            var outputText = await RequestTranslation(template, text, sourceLanguageCode, targetLanguageCode, null, cancellationToken);
            if (!TranslationEchoGuard.IsUntranslatedEcho(text, outputText, sourceLanguageCode, targetLanguageCode))
            {
                return outputText;
            }

            // The model handed the source back untranslated (TranslateGemma 12B does this for merged
            // multi-line requests). Ask once more - at greedy sampling the same request echoes every
            // time, so a model-defined temperature is nudged up; with none set the server samples
            // anyway and a second draw is already different.
            var temperature = Configuration.Settings.Tools.LlamaCppModelTemperature;
            double? retryTemperature = temperature >= 0 ? Math.Min(1.0, temperature + EchoRetryTemperatureBump) : (double?)null;
            outputText = await RequestTranslation(template, text, sourceLanguageCode, targetLanguageCode, retryTemperature, cancellationToken);
            if (!TranslationEchoGuard.IsUntranslatedEcho(text, outputText, sourceLanguageCode, targetLanguageCode))
            {
                return outputText;
            }

            // Still the source after the warmer retry: accept it. A line can legitimately read the
            // same in both languages (a source line already in the target language, or two variants
            // of one language), and failing it would abort the whole translation.
            SeLogger.Error(StaticName + ": the model returned the " + sourceLanguageCode + " source text untranslated twice (target " + targetLanguageCode + "), keeping it: " + outputText);
            return outputText;
        }

        private const double EchoRetryTemperatureBump = 0.3;

        private async Task<string> RequestTranslation(string template, string text, string sourceLanguageCode, string targetLanguageCode, double? temperatureOverride, CancellationToken cancellationToken)
        {
            var encodedUserMessage = LlmTranslatePrompt.BuildEncodedUserMessage(
                template, sourceLanguageCode, targetLanguageCode, text);

            // No "model" field: llama-server serves the single model it was started with, and for a
            // remote server the user's own llama-server does the same. Sending one would only risk a
            // mismatch with whatever that server has loaded.
            // Generous output budget (a translation is roughly source-sized) so a model stuck in a
            // generation loop runs out of tokens instead of generating until the context fills (#13830).
            var maxTokens = 200 + 2 * text.Length;
            var input = "{ \"messages\": [{ \"role\": \"user\", \"content\": \"" + encodedUserMessage + "\" }], \"max_tokens\": " + maxTokens + MakeSamplingJson(temperatureOverride) + "}";
            var content = new StringContent(input, Encoding.UTF8);
            content.Headers.ContentType = MediaTypeHeaderValue.Parse("application/json");
            var result = await TransientHttpRetry.SendAsync(Name, requestToken => _httpClient.PostAsync(string.Empty, content, requestToken), cancellationToken);
            var bytes = await result.Content.ReadAsByteArrayAsync(cancellationToken);
            var json = Encoding.UTF8.GetString(bytes).Trim();
            if (!result.IsSuccessStatusCode)
            {
                Error = json;
                SeLogger.Error("Error calling + " + StaticName + ": Status code=" + result.StatusCode + Environment.NewLine + json);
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

        /// <summary>
        /// Model-recommended sampling parameters as extra JSON fields (empty when the selected
        /// model defines none, keeping the server defaults - the behavior before per-model
        /// sampling existed).
        /// </summary>
        private static string MakeSamplingJson(double? temperatureOverride = null)
        {
            var sb = new StringBuilder();
            var tools = Configuration.Settings.Tools;
            var temperature = temperatureOverride ?? tools.LlamaCppModelTemperature;
            if (temperature >= 0)
            {
                sb.Append(", \"temperature\": ").Append(temperature.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            if (tools.LlamaCppModelTopP >= 0)
            {
                sb.Append(", \"top_p\": ").Append(tools.LlamaCppModelTopP.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            if (tools.LlamaCppModelTopK >= 0)
            {
                sb.Append(", \"top_k\": ").Append(tools.LlamaCppModelTopK.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            if (tools.LlamaCppModelRepeatPenalty >= 0)
            {
                sb.Append(", \"repeat_penalty\": ").Append(tools.LlamaCppModelRepeatPenalty.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        public void Dispose()
        {
            _httpClient?.Dispose();
        }
    }
}
