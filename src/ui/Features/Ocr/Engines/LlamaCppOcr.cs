using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.Http;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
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

    public static bool IsValidEndpoint(string url, string model) =>
        !string.IsNullOrWhiteSpace(url) && !string.IsNullOrWhiteSpace(model) &&
        Uri.TryCreate(CompleteRemoteUrl(url), UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" && uri.Host.Length > 0 && uri.UserInfo.Length == 0;

    public static LlamaCppOcr CreateCompatible(SeOpenAiCompatibleOcr settings) =>
        new(HttpClientFactoryWithProxy.CreateHttpClientWithProxy(), settings.TimeoutMinutes);

    public Task<string> Ocr(SKBitmap bitmap, SeOpenAiCompatibleOcr settings, string language, CancellationToken cancellationToken) =>
        Recognize(bitmap, CompleteRemoteUrl(settings.Url), settings.Model, language, settings.Prompt, settings.ApiKey, cancellationToken);

    public Task<string> Ocr(SKBitmap bitmap, string url, string model, string language, string promptTemplate, CancellationToken cancellationToken) =>
        Recognize(bitmap, url, model, language, promptTemplate, null, cancellationToken);

    private async Task<string> Recognize(SKBitmap bitmap, string url, string model, string language, string promptTemplate,
        string? apiKey, CancellationToken cancellationToken)
    {
        Error = string.Empty;
        try
        {
            // Square for GLM-OCR and unknown models, a thin border for models that read wide strips better
            using var paddedBitmap = AiOcrImagePadding.Pad(bitmap, LlamaCppServerManager.GetOcrPadding(model));
            string base64Image = paddedBitmap.ToBase64String();

            var template = string.IsNullOrWhiteSpace(promptTemplate) ? SeOcrDefaults.LlamaCppOcrPrompt : promptTemplate;
            var prompt = template.Replace("{language}", language).Replace("\r", " ").Replace("\n", " ");
            var input = JsonSerializer.Serialize(new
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
            });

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
                Error = $"{(int)result.StatusCode} {result.StatusCode}\n{json}".Trim();
                return string.Empty;
            }

            using var response = JsonDocument.Parse(json);
            var resultText = response.RootElement.GetProperty("choices")[0].GetProperty("message")
                .GetProperty("content").GetString() ?? string.Empty;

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
            // OCR loops fail fast on a non-empty Error and otherwise grind through the whole job
            // only to report "no text found". A non-success HTTP status has already stored the
            // (more informative) response body in Error.
            if (string.IsNullOrEmpty(Error))
            {
                Error = ex.Message;
            }

            SeLogger.Error(ex, "Error calling chat completions for OCR");
            return string.Empty;
        }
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
