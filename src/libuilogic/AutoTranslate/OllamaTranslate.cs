using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.UiLogic.Http;
using Nikse.SubtitleEdit.UiLogic.Translate;
using System.Net.Http.Headers;
using System.Text;
using Nikse.SubtitleEdit.Core.Settings;

namespace Nikse.SubtitleEdit.UiLogic.AutoTranslate
{
    public class OllamaTranslate : IAutoTranslator, IDisposable
    {
        private HttpClient _httpClient = null!;

        public static string StaticName { get; set; } = "Ollama (local LLM)";
        public override string ToString() => StaticName;
        public string Name => StaticName;
        public string Url => "https://github.com/ollama/ollama";
        public string Error { get; set; } = string.Empty;
        public int MaxCharacters => 1000;

        /// <summary>
        /// Endpoint used when the url in settings is only the service base - see <see cref="AutoTranslateUrl"/>.
        /// </summary>
        public const string DefaultUrl = "http://localhost:11434/api/generate";

        public void Initialize()
        {
            _httpClient?.Dispose();
            // The Ollama url is user-configurable and may point at a remote host, so the SE proxy
            // settings apply like they do for the other translate engines.
            _httpClient = HttpClientFactoryWithProxy.CreateHttpClientWithProxy();
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Content-Type", "application/json");
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("accept", "application/json");
            _httpClient.BaseAddress = new Uri(AutoTranslateUrl.Complete(Configuration.Settings.Tools.OllamaApiUrl, DefaultUrl));
            _httpClient.Timeout = TimeSpan.FromMinutes(25);

            // Optional: Ollama's hosted models need a key, and a local server may sit behind a reverse proxy.
            if (!string.IsNullOrEmpty(Configuration.Settings.Tools.OllamaApiKey))
            {
                _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer " + Configuration.Settings.Tools.OllamaApiKey);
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
            var model = Configuration.Settings.Tools.OllamaModel;
            var modelJson = string.Empty;
            if (!string.IsNullOrEmpty(model))
            {
                modelJson = "\"model\": \"" + Json.EncodeJsonText(model) + "\",";
                Configuration.Settings.Tools.OllamaModel = model;
            }

            if (string.IsNullOrWhiteSpace(Configuration.Settings.Tools.OllamaPrompt))
            {
                Configuration.Settings.Tools.OllamaPrompt = new ToolsSettings().OllamaPrompt;
            }
            var encodedUserMessage = LlmTranslatePrompt.BuildEncodedUserMessage(
                Configuration.Settings.Tools.OllamaPrompt, sourceLanguageCode, targetLanguageCode, text);
            var input = "{ " + modelJson + " \"prompt\": \"" + encodedUserMessage + "\", \"stream\": false }";
            if (Configuration.Settings.Tools.OllamaApiUrl.TrimEnd('/').EndsWith("v1/chat/completions"))
            {
                input = "{ " + modelJson + " \"messages\": [{ \"role\": \"user\", \"content\": \"" + encodedUserMessage + "\" }]}";
            }
            var content = new StringContent(input, Encoding.UTF8);
            content.Headers.ContentType = MediaTypeHeaderValue.Parse("application/json");
            var result = await TransientHttpRetry.SendAsync(Name, requestToken => _httpClient.PostAsync(string.Empty, content, requestToken), cancellationToken).ConfigureAwait(false);
            var bytes = await result.Content.ReadAsByteArrayAsync(cancellationToken);
            var json = Encoding.UTF8.GetString(bytes).Trim();
            if (!result.IsSuccessStatusCode)
            {
                Error = json;
                SeLogger.Error("Error calling + " + StaticName + ": Status code=" + result.StatusCode + Environment.NewLine + json);
            }

            result.EnsureSuccessStatusCode();

            var parser = new SeJsonParser();
            var resultText = parser.GetFirstObject(json, "response");
            if (string.IsNullOrEmpty(resultText))
            {
                resultText = parser.GetFirstObject(json, "content");
            }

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

        public void Dispose()
        {
            _httpClient?.Dispose();
        }
    }
}
