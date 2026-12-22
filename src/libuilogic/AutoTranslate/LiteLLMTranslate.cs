using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Settings;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.UiLogic.Translate;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Nikse.SubtitleEdit.UiLogic.Http;

namespace Nikse.SubtitleEdit.UiLogic.AutoTranslate
{
    /// <summary>
    /// Translates through a LiteLLM proxy (https://docs.litellm.ai/docs/simple_proxy), an
    /// OpenAI-compatible gateway in front of 100+ providers. The proxy decides which models exist,
    /// so the model is a free-text field that "Browse" fills from GET {base}/v1/models.
    /// </summary>
    public class LiteLLMTranslate : IAutoTranslator, IDisposable
    {
        private HttpClient _httpClient = null!;

        public static string StaticName { get; set; } = "LiteLLM";
        public override string ToString() => StaticName;
        public string Name => StaticName;
        public string Url => "https://docs.litellm.ai/docs/simple_proxy";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1500;

        /// <summary>
        /// Endpoint of a LiteLLM proxy started with its defaults ("litellm --config config.yaml").
        /// </summary>
        public const string DefaultUrl = "http://localhost:4000/v1/chat/completions";

        private const int ModelListLimit = 20;

        public void Initialize()
        {
            _httpClient?.Dispose();
            _httpClient = HttpClientFactoryWithProxy.CreateHttpClientWithProxy();
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Content-Type", "application/json");
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("accept", "application/json");
            _httpClient.BaseAddress = new Uri(AutoTranslateUrl.Complete(Configuration.Settings.Tools.LiteLLMUrl, DefaultUrl));
            _httpClient.Timeout = TimeSpan.FromMinutes(15);

            // Optional: a proxy started without a master key accepts requests without one.
            if (!string.IsNullOrWhiteSpace(Configuration.Settings.Tools.LiteLLMApiKey))
            {
                _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer " + Configuration.Settings.Tools.LiteLLMApiKey.Trim());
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
            var model = Configuration.Settings.Tools.LiteLLMModel?.Trim();
            if (string.IsNullOrEmpty(model))
            {
                // The proxy has no default model; say so instead of sending a request it will reject.
                Error = "No LiteLLM model is set. Use \"Browse\" to pick one of the models your proxy serves.";
                throw new InvalidOperationException(Error);
            }

            if (string.IsNullOrEmpty(Configuration.Settings.Tools.LiteLLMPrompt))
            {
                Configuration.Settings.Tools.LiteLLMPrompt = new ToolsSettings().LiteLLMPrompt;
            }

            var prompt = string.Format(Configuration.Settings.Tools.LiteLLMPrompt, sourceLanguageCode, targetLanguageCode);

            // drop_params: the proxy may route the model to any provider; let it drop the
            // parameters that provider does not accept instead of failing the request.
            var input = "{\"model\": \"" + Json.EncodeJsonText(model) + "\",\"drop_params\": true,\"messages\": [{ \"role\": \"user\", \"content\": \"" + Json.EncodeJsonText(prompt) + "\\n\\n" + Json.EncodeJsonText(text.Trim()) + "\" }]}";

            var content = new StringContent(input, Encoding.UTF8);
            content.Headers.ContentType = MediaTypeHeaderValue.Parse("application/json");
            var result = await TransientHttpRetry.SendAsync(Name, requestToken => _httpClient.PostAsync(string.Empty, content, requestToken), cancellationToken);
            var bytes = await result.Content.ReadAsByteArrayAsync(cancellationToken);
            var json = Encoding.UTF8.GetString(bytes).Trim();

            if (!result.IsSuccessStatusCode)
            {
                Error = await DescribeError(result.StatusCode, json, model, cancellationToken);
                SeLogger.Error("LiteLLM Translate failed calling API: Status code=" + result.StatusCode + Environment.NewLine + json);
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
        /// Turns a failed proxy response into a message that says what to change: the key for
        /// 401/403, and for an unknown model the names the proxy does serve for this key.
        /// </summary>
        private async Task<string> DescribeError(HttpStatusCode statusCode, string json, string model, CancellationToken cancellationToken)
        {
            var message = ReadErrorMessage(json);
            if (statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return $"The LiteLLM proxy rejected the API key ({(int)statusCode}): {message} Check the API key.";
            }

            if (!IsUnknownModelError(statusCode, message))
            {
                return string.IsNullOrEmpty(message) ? json : message;
            }

            var problem = $"The LiteLLM proxy does not serve the model \"{model}\".";
            try
            {
                var models = await OpenAiModelList.GetModelsAsync(_httpClient.BaseAddress?.ToString(), Configuration.Settings.Tools.LiteLLMApiKey, cancellationToken);
                return FormatUnknownModelMessage(problem, models);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                SeLogger.Error(exception, "LiteLLM Translate could not list the proxy's models");
                return problem + " Use \"Browse\" to pick one of the models your proxy serves.";
            }
        }

        internal static string FormatUnknownModelMessage(string problem, IReadOnlyList<string> models)
        {
            var names = models.Where(m => !string.IsNullOrWhiteSpace(m)).Distinct().OrderBy(m => m, StringComparer.Ordinal).ToList();
            if (names.Count == 0)
            {
                return problem + " The proxy lists no models for this key.";
            }

            var shown = string.Join(", ", names.Take(ModelListLimit));
            var more = names.Count > ModelListLimit ? $" and {names.Count - ModelListLimit} more" : string.Empty;
            return $"{problem} Models it serves: {shown}{more}.";
        }

        internal static bool IsUnknownModelError(HttpStatusCode statusCode, string message)
        {
            if (statusCode is not (HttpStatusCode.BadRequest or HttpStatusCode.NotFound))
            {
                return false;
            }

            return message.Contains("model", StringComparison.OrdinalIgnoreCase) &&
                   (message.Contains("invalid model", StringComparison.OrdinalIgnoreCase) ||
                    message.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
                    message.Contains("does not exist", StringComparison.OrdinalIgnoreCase) ||
                    message.Contains("no such model", StringComparison.OrdinalIgnoreCase));
        }

        internal static string ReadErrorMessage(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return string.Empty;
            }

            // A non-JSON body (an HTML gateway page, say) has no "message"; show it as it is.
            var message = new SeJsonParser().GetFirstObject(json, "message");
            return string.IsNullOrWhiteSpace(message) ? json.Trim() : Json.DecodeJsonText(message).Trim();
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
