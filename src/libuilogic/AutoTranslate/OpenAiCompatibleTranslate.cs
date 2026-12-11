using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Settings;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.UiLogic.Translate;
using System.Net.Http.Headers;
using System.Text;
using Nikse.SubtitleEdit.UiLogic.Http;

namespace Nikse.SubtitleEdit.UiLogic.AutoTranslate
{
    /// <summary>
    /// Generic engine for any service exposing an OpenAI-compatible "chat/completions"
    /// endpoint (vLLM, Xiaomi MIMO, Together, etc.) - URL, API key, and model are all
    /// user-configured, so providers SE has no dedicated engine for still work (#12324).
    /// </summary>
    public class OpenAiCompatibleTranslate : IAutoTranslator, IDisposable
    {
        private HttpClient _httpClient = null!;

        public static string StaticName { get; set; } = "OpenAI Compatible API";
        public override string ToString() => Name;
        public virtual string Name => StaticName;
        public virtual string Url => "https://platform.openai.com/docs/api-reference/chat";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1500;

        /// <summary>
        /// Endpoint used when the url in settings is only the service base - see <see cref="AutoTranslateUrl"/>.
        /// </summary>
        public const string DefaultUrl = "http://localhost:8000/v1/chat/completions";

        protected virtual string Endpoint => AutoTranslateUrl.Complete(Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl, DefaultUrl);
        protected virtual string ApiKey => Configuration.Settings.Tools.OpenAiCompatibleTranslateApiKey;
        protected virtual string Model => Configuration.Settings.Tools.OpenAiCompatibleTranslateModel;
        protected virtual string Prompt
        {
            get
            {
                var settings = Configuration.Settings.Tools;
                if (string.IsNullOrWhiteSpace(settings.OpenAiCompatibleTranslatePrompt))
                {
                    settings.OpenAiCompatibleTranslatePrompt = new ToolsSettings().OpenAiCompatibleTranslatePrompt;
                }

                return settings.OpenAiCompatibleTranslatePrompt;
            }
        }

        protected virtual bool TryDisableThinking => true;

        protected virtual void ConfigureRequestHeaders(HttpRequestHeaders headers)
        {
        }

        // Every request asks the chat template to skip thinking (chat_template_kwargs.enable_thinking=false,
        // read by llama-server, mlx_lm.server, vLLM, Rapid-MLX, ...). A hybrid model such as Qwen3.5
        // otherwise thinks by default there: the request sends no max_tokens, so one line takes
        // minutes, or the server's own cap is spent on thoughts and "content" comes back empty.
        // A strict server (a hosted provider) can reject the unknown field with a 4xx - the request
        // is then sent again without it, and the field stays off until the next Initialize.
        private bool _sendThinkingSwitch = true;

        public void Initialize()
        {
            _sendThinkingSwitch = TryDisableThinking;
            Error = string.Empty;
            _httpClient?.Dispose();
            _httpClient = HttpClientFactoryWithProxy.CreateHttpClientWithProxy();
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Content-Type", "application/json");
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("accept", "application/json");
            _httpClient.BaseAddress = new Uri(Endpoint);
            _httpClient.Timeout = TimeSpan.FromMinutes(15);

            var apiKey = ApiKey;
            if (!string.IsNullOrEmpty(apiKey))
            {
                _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer " + apiKey);
            }

            ConfigureRequestHeaders(_httpClient.DefaultRequestHeaders);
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
            // Model stays optional: single-model servers (e.g. llama.cpp, vLLM with one
            // model loaded) ignore it, while hosted providers require it.
            var model = Model;
            var modelJson = string.Empty;
            if (!string.IsNullOrEmpty(model))
            {
                modelJson = "\"model\": \"" + Json.EncodeJsonText(model) + "\",";
            }

            var encodedUserMessage = LlmTranslatePrompt.BuildEncodedUserMessage(
                Prompt, sourceLanguageCode, targetLanguageCode, text);
            var (statusCode, json) = await PostAsync(BuildRequestJson(modelJson, encodedUserMessage, _sendThinkingSwitch), cancellationToken);
            if (_sendThinkingSwitch && IsClientError(statusCode) && !cancellationToken.IsCancellationRequested)
            {
                var retry = await PostAsync(BuildRequestJson(modelJson, encodedUserMessage, false), cancellationToken);
                if (IsSuccess(retry.statusCode))
                {
                    SeLogger.Error(Name + ": server rejected chat_template_kwargs.enable_thinking, sending requests without it: " + json);
                    _sendThinkingSwitch = false;
                    (statusCode, json) = retry;
                }
            }

            if (!IsSuccess(statusCode))
            {
                Error = json;
                SeLogger.Error("Error calling " + Name + ": Status code=" + statusCode + Environment.NewLine + json);
                throw new HttpRequestException("Response status code does not indicate success: " + (int)statusCode + " (" + statusCode + ").", null, statusCode);
            }

            var parser = new SeJsonParser();
            var resultText = parser.GetFirstObject(json, "content");
            if (string.IsNullOrWhiteSpace(resultText) || string.IsNullOrWhiteSpace(Json.DecodeJsonText(resultText)))
            {
                // A thinking model that never got to the answer: report it instead of returning a
                // blank line that looks like a translation.
                // llama-server and KoboldCpp use "reasoning_content", mlx_lm.server and Ollama "reasoning".
                if (!string.IsNullOrWhiteSpace(parser.GetFirstObject(json, "reasoning_content")) ||
                    !string.IsNullOrWhiteSpace(parser.GetFirstObject(json, "reasoning")))
                {
                    SeLogger.Error(Name + ": reply had reasoning only, no content: " + json);
                    throw new InvalidOperationException(ReasoningOnlyMessage);
                }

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

        internal const string ReasoningOnlyMessage =
            "The model replied with reasoning (thinking) only and no translation. " +
            "Turn thinking off on the server (for llama-server: --reasoning off) or pick a model that does not think. " +
            "Ollama ignores the thinking switch on this endpoint - use the Ollama engine for it.";

        internal static string BuildRequestJson(string modelJson, string encodedUserMessage, bool disableThinking)
        {
            var thinkingJson = disableThinking ? ", \"chat_template_kwargs\": { \"enable_thinking\": false }" : string.Empty;
            return "{" + modelJson + "\"messages\": [{ \"role\": \"user\", \"content\": \"" + encodedUserMessage + "\" }]" + thinkingJson + "}";
        }

        private async Task<(System.Net.HttpStatusCode statusCode, string json)> PostAsync(string input, CancellationToken cancellationToken)
        {
            var content = new StringContent(input, Encoding.UTF8);
            content.Headers.ContentType = MediaTypeHeaderValue.Parse("application/json");
            using var result = await TransientHttpRetry.SendAsync(Name, requestToken => _httpClient.PostAsync(string.Empty, content, requestToken), cancellationToken);
            var bytes = await result.Content.ReadAsByteArrayAsync(cancellationToken);
            return (result.StatusCode, Encoding.UTF8.GetString(bytes).Trim());
        }

        private static bool IsSuccess(System.Net.HttpStatusCode statusCode) => (int)statusCode >= 200 && (int)statusCode < 300;

        private static bool IsClientError(System.Net.HttpStatusCode statusCode) => (int)statusCode >= 400 && (int)statusCode < 500;

        public void Dispose()
        {
            _httpClient?.Dispose();
        }
    }
}
