using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.UiLogic.Http;
using Nikse.SubtitleEdit.UiLogic.LlamaCpp;
using Nikse.SubtitleEdit.UiLogic.Ocr;
using SkiaSharp;
using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Ocr.Engines;

public class LlamaCppOcr : IDisposable
{
    private readonly HttpClient _httpClient;

    public string Error { get; set; }
    internal bool RequestTokenScores { get; init; }
    internal double? TokenScore { get; private set; }

    public LlamaCppOcr(int timeoutMinutes = 5) : this(new HttpClient(), timeoutMinutes)
    {
    }

    internal LlamaCppOcr(HttpClient client, int timeoutMinutes)
    {
        Error = string.Empty;
        _httpClient = client;
        _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("accept", "application/json");
        _httpClient.Timeout = TimeSpan.FromMinutes(Math.Max(1, timeoutMinutes));
    }

    /// <summary>
    /// Completes a remote llama-server URL typed as a bare origin ("http://host:8080") or
    /// "host:8080" to the chat/completions endpoint, like auto-translate and seconv's --ocr-url.
    /// </summary>
    public static string CompleteRemoteUrl(string? url)
    {
        return AutoTranslateUrl.Complete(url, LlamaCppTranslate.DefaultUrl);
    }

    // A bare hosted URL must not inherit llama-server's plain HTTP default.
    // Keep host:port convenient for loopback servers and honor explicit schemes.
    internal static string? CompatibleEndpoint(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(AutoTranslateUrl.Complete(url, OpenAiCompatibleTranslate.DefaultUrl), UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.Host.Length == 0 || uri.UserInfo.Length != 0)
        {
            return null;
        }

        if (!uri.IsLoopback && !url.Contains("://", StringComparison.Ordinal))
        {
            return AutoTranslateUrl.Complete("https://" + url.Trim(), OpenAiCompatibleTranslate.DefaultUrl);
        }

        return uri.AbsoluteUri;
    }

    public static bool IsValidEndpoint(string url, string model) =>
        !string.IsNullOrWhiteSpace(model) && CompatibleEndpoint(url) != null;

    public static LlamaCppOcr CreateCompatible(SeOpenAiCompatibleOcr settings) =>
        new(HttpClientFactoryWithProxy.CreateHttpClientWithProxy(), settings.TimeoutMinutes);

    public Task<string> Ocr(SKBitmap bitmap, SeOpenAiCompatibleOcr settings, string language, CancellationToken cancellationToken) =>
        Recognize(bitmap, CompatibleEndpoint(settings.Url) ?? throw new ArgumentException(
            string.Format(Se.Language.General.XRequiresAValidUrl, OpenAiCompatibleTranslate.StaticName)),
            settings.Model, language, settings.Prompt, settings.ApiKey, cancellationToken);

    public Task<string> Ocr(SKBitmap bitmap, string url, string model, string language, string promptTemplate, CancellationToken cancellationToken) =>
        Recognize(bitmap, url, model, language, promptTemplate, null, cancellationToken);

    private async Task<string> Recognize(SKBitmap bitmap, string url, string model, string language, string promptTemplate,
        string? apiKey, CancellationToken cancellationToken)
    {
        Error = string.Empty;
        TokenScore = null;
        try
        {
            // Square for GLM-OCR and unknown models, a thin border for models that read wide strips better
            using var paddedBitmap = AiOcrImagePadding.Pad(bitmap, LlamaCppServerManager.GetOcrPadding(model));
            string base64Image = paddedBitmap.ToBase64String();

            var template = string.IsNullOrWhiteSpace(promptTemplate) ? SeOcrDefaults.LlamaCppOcrPrompt : promptTemplate;
            var prompt = template.Replace("{language}", language).Replace("\r", " ").Replace("\n", " ");
            var body = new
            {
                model = string.IsNullOrEmpty(model) ? "glmocr" : model,
                temperature = 0,
                messages = new[]
                {
                    new
                    {
                        role = "user",
                        content = new object[]
                        {
                            new { type = "text", text = prompt },
                            new { type = "image_url", image_url = new { url = "data:image/png;base64," + base64Image } },
                        },
                    },
                },
            };
            // Only request log probabilities from the bundled llama.cpp in hybrid mode.
            var input = RequestTokenScores
                ? JsonSerializer.Serialize(new { body.model, body.temperature, body.messages, logprobs = true, top_logprobs = 1 })
                : JsonSerializer.Serialize(body);

            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(input, Encoding.UTF8, "application/json"),
            };
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
            }

            using var result = await _httpClient.SendAsync(request, cancellationToken);
            var json = await result.Content.ReadAsStringAsync(cancellationToken);
            if (!result.IsSuccessStatusCode)
            {
                // Errors are shown to users and can reach the Video OCR log.
                if (!string.IsNullOrWhiteSpace(apiKey))
                {
                    json = json.Replace(apiKey.Trim(), "***", StringComparison.Ordinal);
                }

                Error = $"{(int)result.StatusCode} {result.StatusCode}\n{json}".Trim();
                return string.Empty;
            }

            using var response = JsonDocument.Parse(json);
            var choice = response.RootElement.GetProperty("choices")[0];
            var resultText = ReadContent(choice.GetProperty("message").GetProperty("content"));
            if (RequestTokenScores)
            {
                TokenScore = ReadTokenScore(choice);
            }

            // sanitize
            resultText = resultText.Trim();
            resultText = resultText.Replace("\\n", Environment.NewLine);
            resultText = OcrHelper.TrimAiOcrLines(resultText);
            resultText = OcrHelper.FixAiOcrPunctuationSpaces(resultText, language);

            return resultText.Trim();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            Error = "Request timed out";
            SeLogger.Error(ex, "Chat completions OCR request timed out");
            return string.Empty;
        }
        catch (Exception ex)
        {
            // Record it so the caller can tell a real failure apart from a textless image: the
            // OCR loops fail fast on a non-empty Error.
            Error = ex.Message;

            SeLogger.Error(ex, "Error calling chat completions for OCR");
            return string.Empty;
        }
    }

    // Geometric mean so a longer subtitle isn't penalized just for having more tokens.
    // This is a retry heuristic, not a calibrated probability of a correct transcription.
    internal static double? ReadTokenScore(JsonElement choice)
    {
        if (!choice.TryGetProperty("logprobs", out var scores) || scores.ValueKind != JsonValueKind.Object ||
            !scores.TryGetProperty("content", out var tokens) || tokens.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        double sum = 0;
        var count = 0;
        foreach (var token in tokens.EnumerateArray())
        {
            if (token.ValueKind == JsonValueKind.Object && token.TryGetProperty("logprob", out var value) &&
                value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var score) && double.IsFinite(score) && score <= 0)
            {
                sum += score;
                count++;
            }
        }

        return count == 0 ? null : Math.Exp(sum / count);
    }

    // Some compatible servers answer with typed parts instead of one string; only the text
    // parts are the reading (a reasoning model also sends its thinking).
    private static string ReadContent(JsonElement content)
    {
        if (content.ValueKind != JsonValueKind.Array)
        {
            return content.GetString() ?? string.Empty;
        }

        var text = new StringBuilder();
        foreach (var part in content.EnumerateArray())
        {
            if (part.ValueKind == JsonValueKind.Object &&
                part.TryGetProperty("text", out var value) && value.ValueKind == JsonValueKind.String &&
                (!part.TryGetProperty("type", out var type) ||
                 (type.ValueKind == JsonValueKind.String && type.ValueEquals("text"))))
            {
                text.Append(value.GetString());
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// A new engine (and so a new HttpClient, handler and connection pool) is built per OCR run
    /// from several call sites; without disposal those pile up and eventually exhaust sockets.
    /// </summary>
    public void Dispose()
    {
        _httpClient.Dispose();
        GC.SuppressFinalize(this);
    }
}
