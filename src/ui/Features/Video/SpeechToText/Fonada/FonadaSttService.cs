using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.OpenAiCompatible;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Fonada;

public sealed class FonadaSttService : ISttTranscriber
{
    private const string Endpoint = "https://api.fonada.ai/v3/asr/transcribe";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(10) };
    private readonly string _apiKey;
    private readonly string _language;
    private static readonly object RequestLock = new();
    private static readonly Dictionary<string, Queue<DateTimeOffset>> RequestTimes = new();

    private async Task WaitForRequestSlotAsync(IProgress<string>? progress, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            TimeSpan wait;
            lock (RequestLock)
            {
                var now = DateTimeOffset.UtcNow;
                if (!RequestTimes.TryGetValue(_apiKey, out var times))
                    RequestTimes[_apiKey] = times = new Queue<DateTimeOffset>();
                while (times.Count > 0 && now - times.Peek() >= TimeSpan.FromHours(1))
                    times.Dequeue();
                wait = times.Count >= 100
                    ? times.Peek().AddHours(1) - now
                    : times.Count > 0 ? times.Last().AddSeconds(6.2) - now : TimeSpan.Zero;
                if (wait <= TimeSpan.Zero)
                {
                    times.Enqueue(now);
                    return;
                }
            }
            progress?.Report($"Waiting {Math.Ceiling(wait.TotalSeconds)} seconds for FonadaLabs request allowance (100/hour).");
            await Task.Delay(wait, cancellationToken);
        }
    }

    public FonadaSttService(SeTools settings)
    {
        _apiKey = settings.FonadaSttApiKey.Trim();
        _language = settings.FonadaSttLanguage.Trim();
    }

    public static string? Validate(SeTools settings)
    {
        if (string.IsNullOrWhiteSpace(settings.FonadaSttApiKey)) return "Enter your FonadaLabs API key.";
        var language = settings.FonadaSttLanguage.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(language)) return "Enter a language or auto.";
        return null;
    }

    public async Task<OpenAiCompatibleSttResponse> TranscribeAsync(string audioFilePath, string? language,
        IProgress<string>? progress, IProgress<OpenAiCompatibleSegment>? segmentProgress, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            await WaitForRequestSlotAsync(progress, cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            using var content = new MultipartFormDataContent();
            content.Add(new StringContent(_language), "language_id");
            await using var stream = File.OpenRead(audioFilePath);
            var audio = new StreamContent(stream);
            audio.Headers.ContentType = new MediaTypeHeaderValue(
                Path.GetExtension(audioFilePath).Equals(".wav", StringComparison.OrdinalIgnoreCase) ? "audio/wav" : "audio/mpeg");
            content.Add(audio, "file", Path.GetFileName(audioFilePath));
            request.Content = content;
            progress?.Report(attempt == 1 ? "Uploading audio to FonadaLabs..." : $"Retrying FonadaLabs chunk (attempt {attempt})...");
            using var response = await Client.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.IsSuccessStatusCode) return ParseResponse(body);

            if (response.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout && attempt < 3)
            {
                var delay = TimeSpan.FromSeconds(5 * attempt);
                progress?.Report($"FonadaLabs HTTP {(int)response.StatusCode}; retrying the same chunk in {delay.TotalSeconds} seconds ({attempt}/2).");
                await Task.Delay(delay, cancellationToken);
                continue;
            }

            var retryAfter = GetRetryAfterSeconds(body);
            var headerDelay = response.Headers.RetryAfter?.Delta ??
                (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow);
            if (headerDelay.HasValue)
                retryAfter = Math.Max(retryAfter ?? 0, (int)Math.Ceiling(headerDelay.Value.TotalSeconds));
            if (response.StatusCode == HttpStatusCode.TooManyRequests && retryAfter is > 0 && attempt <= 5)
            {
                progress?.Report($"FonadaLabs rate limit reached; waiting {retryAfter.Value} seconds...");
                await Task.Delay(TimeSpan.FromSeconds(retryAfter.Value), cancellationToken);
                continue;
            }

            string detail;
            try
            {
                using var error = JsonDocument.Parse(body);
                var value = error.RootElement.GetProperty("detail");
                detail = value.ValueKind == JsonValueKind.Object && value.TryGetProperty("message", out var message)
                    ? message.GetString() ?? response.ReasonPhrase ?? "Request failed"
                    : value.ValueKind == JsonValueKind.String
                        ? value.GetString() ?? response.ReasonPhrase ?? "Request failed"
                        : value.ToString();
            }
            catch (Exception) { detail = response.ReasonPhrase ?? "Request failed"; }
            throw new HttpRequestException($"FonadaLabs HTTP {(int)response.StatusCode}: {detail}", null, response.StatusCode);
        }
    }

    private static int? GetRetryAfterSeconds(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var details = document.RootElement.GetProperty("detail").GetProperty("details");
            if (details.TryGetProperty("retry_after_seconds", out var seconds) && seconds.TryGetInt32(out var value))
                return Math.Max(value, 1);
        }
        catch (Exception) { }
        return null;
    }

    public static OpenAiCompatibleSttResponse ParseResponse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new FormatException("FonadaLabs returned an unexpected response: expected a transcription JSON object.");
        if (!root.TryGetProperty("text", out var transcript) || transcript.ValueKind != JsonValueKind.String)
            throw new FormatException("FonadaLabs response is missing the transcription text.");
        var result = new OpenAiCompatibleSttResponse
        {
            Text = transcript.GetString() ?? string.Empty,
            Language = root.TryGetProperty("language", out var language) && language.ValueKind == JsonValueKind.String ? language.GetString() : null,
        };
        if (root.TryGetProperty("transcript_chunks", out var chunks) && chunks.ValueKind == JsonValueKind.Array)
        {
            result.Segments = chunks.EnumerateArray().Where(chunk =>
                chunk.ValueKind == JsonValueKind.Object &&
                chunk.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String &&
                chunk.TryGetProperty("start_s", out var start) && start.ValueKind == JsonValueKind.Number &&
                chunk.TryGetProperty("end_s", out var end) && end.ValueKind == JsonValueKind.Number)
                .Select((chunk, index) => new OpenAiCompatibleSegment
            {
                Id = index,
                Text = chunk.GetProperty("text").GetString() ?? string.Empty,
                Start = chunk.GetProperty("start_s").GetDouble(),
                End = chunk.GetProperty("end_s").GetDouble(),
            }).Where(segment => segment.End > segment.Start && !string.IsNullOrWhiteSpace(segment.Text)).ToList();
        }
        return result;
    }
}
