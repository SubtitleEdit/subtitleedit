using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.Http;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.OpenAiCompatible;

public class OpenAiSttService : ISttTranscriber
{
    private static HttpClient? _sharedHttpClient;
    private static readonly Lock SharedHttpClientLock = new();

    /// <summary>
    /// Shared HttpClient for the OpenAI Compatible STT service. Created once,
    /// reused across calls — a fresh HttpClient per request leaks sockets into
    /// TIME_WAIT and skips DNS caching. Timeout is set to InfiniteTimeSpan so
    /// per-call deadlines can be applied via a linked CancellationTokenSource;
    /// callers must NOT mutate Timeout on this instance.
    /// </summary>
    public static HttpClient SharedHttpClient
    {
        get
        {
            if (_sharedHttpClient != null)
            {
                return _sharedHttpClient;
            }

            lock (SharedHttpClientLock)
            {
                if (_sharedHttpClient == null)
                {
                    var client = HttpClientFactoryWithProxy.CreateHttpClientWithProxy();
                    client.Timeout = Timeout.InfiniteTimeSpan;
                    _sharedHttpClient = client;
                }
            }

            return _sharedHttpClient;
        }
    }

    private readonly HttpClient _httpClient;
    private readonly OpenAiCompatibleSettings _settings;

    public OpenAiSttService(OpenAiCompatibleSettings settings)
        : this(SharedHttpClient, settings)
    {
    }

    public OpenAiSttService(HttpClient httpClient, OpenAiCompatibleSettings settings)
    {
        _httpClient = httpClient;
        _settings = settings;
        // Don't mutate _httpClient.Timeout — the instance may be shared. The
        // per-call timeout from settings.TimeoutSeconds is applied via a
        // linked CancellationTokenSource in TranscribeAsync.
    }

    public async Task<OpenAiCompatibleSttResponse> TranscribeAsync(
        string audioFilePath,
        string? language = null,
        IProgress<string>? progress = null,
        IProgress<OpenAiCompatibleSegment>? segmentProgress = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var fileStream = File.OpenRead(audioFilePath);
            return await TranscribeAsync(fileStream, Path.GetFileName(audioFilePath), language, progress, segmentProgress, cancellationToken);
        }
        catch (HttpRequestException exception) when (!_settings.Stream && IsVerboseJsonRejected(exception))
        {
            // vLLM only does verbose_json for models with Whisper-style timestamp tokens and
            // answers 400 for any other model. Ask again for plain json - the text comes back
            // without segments and the caller spreads it over sentences. The file is opened
            // again, as the first request disposed its stream.
            _settings.Logger?.Invoke("OpenAI-compatible STT: server rejected verbose_json, retrying with json");
            using var fileStream = File.OpenRead(audioFilePath);
            return await TranscribeAsync(fileStream, Path.GetFileName(audioFilePath), language, progress, segmentProgress, cancellationToken, forceJson: true);
        }
    }

    private static bool IsVerboseJsonRejected(HttpRequestException exception)
    {
        var status = (int?)exception.StatusCode;
        return status is >= 400 and < 500 &&
               exception.Message.Contains("verbose_json", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<OpenAiCompatibleSttResponse> TranscribeAsync(
        Stream audioStream,
        string fileName,
        string? language = null,
        IProgress<string>? progress = null,
        IProgress<OpenAiCompatibleSegment>? segmentProgress = null,
        CancellationToken cancellationToken = default)
    {
        return await TranscribeAsync(audioStream, fileName, language, progress, segmentProgress, cancellationToken, forceJson: false);
    }

    private async Task<OpenAiCompatibleSttResponse> TranscribeAsync(
        Stream audioStream,
        string fileName,
        string? language,
        IProgress<string>? progress,
        IProgress<OpenAiCompatibleSegment>? segmentProgress,
        CancellationToken cancellationToken,
        bool forceJson)
    {
        // Apply the per-call deadline via a linked CTS rather than the shared
        // HttpClient.Timeout, so the shared client stays unmodified.
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (_settings.TimeoutSeconds > 0)
        {
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(_settings.TimeoutSeconds));
        }

        try
        {
            return await TranscribeCoreAsync(audioStream, fileName, language, progress, segmentProgress, forceJson, timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Our own timeout fired, not a user cancel — surface it as an error
            // so the caller doesn't mistake it for cancellation.
            throw new TimeoutException($"STT request timed out after {_settings.TimeoutSeconds} seconds.");
        }
    }

    private async Task<OpenAiCompatibleSttResponse> TranscribeCoreAsync(
        Stream audioStream,
        string fileName,
        string? language,
        IProgress<string>? progress,
        IProgress<OpenAiCompatibleSegment>? segmentProgress,
        bool forceJson,
        CancellationToken cancellationToken)
    {
        using var content = new MultipartFormDataContent();

        // Content-Type, upload filename extension, and bytes must all agree —
        // OpenAI rejects e.g. webm-Opus bytes sent as audio/wav. The on-disk
        // extension is the source of truth: the ViewModel's 16 kHz WAV short-
        // circuit can hand us a real .wav even when the user picked "mp3" in
        // settings. Fall back to the configured AudioFormat only when the
        // file's extension isn't one we recognise, and never mutate _settings.
        var effectiveFormat = ResolveEffectiveFormat(fileName);
        var uploadFileName = NormalizeUploadFileName(fileName, effectiveFormat);
        var fileContent = new StreamContent(audioStream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(GetMediaTypeForFormat(effectiveFormat));

        // Add model
        if (!string.IsNullOrEmpty(_settings.Model))
        {
            content.Add(new StringContent(_settings.Model), "model");
        }

        // Add language if specified
        var languageToUse = language ?? _settings.Language;
        if (!string.IsNullOrEmpty(languageToUse))
        {
            content.Add(new StringContent(languageToUse), "language");
        }

        // Pick response_format based on streaming: OpenAI's streaming endpoint
        // only emits `json`, while `timestamp_granularities[]` is rejected
        // unless `response_format=verbose_json` (issue #11146). Send the
        // granularity hints only with verbose_json — segments come through
        // the SSE `transcript.text.done` event anyway during streaming.
        // OpenAI's GPT transcription models (gpt-4o-transcribe, and gpt-transcribe that replaces
        // whisper-1 on 2027-02-26) only document json - ask for it straight away instead of
        // uploading the audio twice through the verbose_json rejection retry.
        var useJson = _settings.Stream || forceJson || OpenRouter.OpenRouterSttService.IsJsonOnlyModel(_settings.Model);
        var responseFormat = useJson ? "json" : "verbose_json";
        content.Add(new StringContent(responseFormat), "response_format");

        if (!useJson)
        {
            content.Add(new StringContent("segment"), "timestamp_granularities[]");
            content.Add(new StringContent("word"), "timestamp_granularities[]");
        }

        // Enable streaming (some OpenAI-compatible servers, e.g. Groq, reject this param)
        if (_settings.Stream)
        {
            content.Add(new StringContent("true"), "stream");
        }

        // Add temperature if specified
        if (_settings.Temperature > 0)
        {
            content.Add(new StringContent(_settings.Temperature.ToString("F2", CultureInfo.InvariantCulture)), "temperature");
        }

        // Add prompt if specified
        if (!string.IsNullOrEmpty(_settings.Prompt))
        {
            content.Add(new StringContent(_settings.Prompt), "prompt");
        }

        // The audio goes in last on purpose: xAI's /v1/stt documents that "file"
        // must be the final field in the multipart form, and servers that stream
        // the upload to a decoder generally want the parameters parsed before the
        // payload arrives. OpenAI and friends don't care about field order.
        content.Add(fileContent, "file", uploadFileName);

        // Create request
        using var request = new HttpRequestMessage(HttpMethod.Post, _settings.EndpointUrl)
        {
            Content = content
        };

        // Add authorization header
        if (!string.IsNullOrEmpty(_settings.ApiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);
        }

        // Add extra headers if specified
        if (!string.IsNullOrEmpty(_settings.ExtraHeaders))
        {
            AddExtraHeaders(request.Headers, _settings.ExtraHeaders);
        }

        // Send request. Dispose the HttpResponseMessage in both branches so we
        // don't leak the connection — ParseSseStreamAsync only owns the body
        // stream, not the response itself.
        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorContent = await response.Content.ReadAsStringAsync(cancellationToken);
            var statusCode = (int)response.StatusCode;
            var temperatureSummary = _settings.Temperature > 0
                ? _settings.Temperature.ToString("F2", CultureInfo.InvariantCulture)
                : "(not sent)";
            var granularitiesSummary = useJson ? "(not sent)" : "[segment,word]";
            var paramSummary =
                $"model={_settings.Model}, language={languageToUse}, " +
                $"response_format={responseFormat}, timestamp_granularities={granularitiesSummary}, " +
                $"stream={(_settings.Stream ? "true" : "(not sent)")}, " +
                $"temperature={temperatureSummary}, " +
                $"promptLen={_settings.Prompt?.Length ?? 0}, file={fileName}";
            var safeEndpoint = SanitizeEndpointForLog(_settings.EndpointUrl);
            _settings.Logger?.Invoke(
                $"OpenAI-compatible STT failed: POST {safeEndpoint}{Environment.NewLine}" +
                $"Status: {statusCode} {response.StatusCode}{Environment.NewLine}" +
                $"RequestParams: {paramSummary}{Environment.NewLine}" +
                $"ResponseBody: {errorContent}");
            // Carry the status code on the exception: the caller turns a 4xx that
            // complains about "model" into a hint about the Model field, and
            // sniffing the number back out of the message is fragile (issue #12877).
            throw new HttpRequestException(
                $"STT request failed with status {statusCode} ({response.StatusCode}) " +
                $"calling {safeEndpoint}. Response: {errorContent}",
                null,
                response.StatusCode);
        }

        // Check if streaming (SSE)
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "";
        if (contentType.Contains("text/event-stream") || response.Headers.Contains("Server-Sent-Events"))
        {
            return await ParseSseStreamAsync(response, progress, segmentProgress, cancellationToken);
        }

        // Non-streaming response
        var jsonResponse = await response.Content.ReadAsStringAsync(cancellationToken);
        return ParseJsonResponse(jsonResponse);
    }

    private static async Task<OpenAiCompatibleSttResponse> ParseSseStreamAsync(
        HttpResponseMessage response,
        IProgress<string>? progress = null,
        IProgress<OpenAiCompatibleSegment>? segmentProgress = null,
        CancellationToken cancellationToken = default)
    {
        var segments = new List<OpenAiCompatibleSegment>();
        var fullText = new StringBuilder();
        string? currentSegmentText = null;
        int currentSegmentId = 0;
        double currentSegmentStart = 0;
        double currentSegmentEnd = 0;

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);

        string? line;
        string eventType = "";
        var dataBuilder = new StringBuilder();

        // Pass the token: without it a server that opens the stream and then stalls blocks here
        // forever, and the per-call timeout never fires.
        while ((line = await reader.ReadLineAsync(cancellationToken)) != null)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(line))
            {
                // Empty line = end of event, process it
                if (dataBuilder.Length > 0)
                {
                    var data = dataBuilder.ToString().Trim();
                    // Per the SSE spec an event with no "event:" line is type "message", and
                    // the transcription payloads carry their own "type" field - keying only
                    // off "event:" discarded every event from servers that omit it.
                    ProcessSseEvent(ResolveSseEventType(eventType, data), data, segments, fullText, progress, segmentProgress, ref currentSegmentText, ref currentSegmentId, ref currentSegmentStart, ref currentSegmentEnd);
                }
                eventType = "";
                dataBuilder.Clear();
                continue;
            }

            if (line.StartsWith("event:"))
            {
                eventType = line.Substring(6).Trim();
            }
            else if (line.StartsWith("data:"))
            {
                dataBuilder.AppendLine(line.Substring(5).Trim());
            }
        }

        // Process any remaining event
        if (dataBuilder.Length > 0)
        {
            var data = dataBuilder.ToString().Trim();
            ProcessSseEvent(ResolveSseEventType(eventType, data), data, segments, fullText, progress, segmentProgress, ref currentSegmentText, ref currentSegmentId, ref currentSegmentStart, ref currentSegmentEnd);
        }

        return new OpenAiCompatibleSttResponse
        {
            Text = fullText.ToString().Trim(),
            Segments = segments,
            Language = null,
            Duration = segments.Count > 0 ? segments[^1].End : 0
        };
    }

    /// <summary>
    /// The event type to dispatch on: the SSE "event:" field when the server sends one,
    /// otherwise the "type" the JSON payload carries itself (OpenAI's transcription stream
    /// sends bare "data: {"type":"transcript.text.delta",...}" lines).
    /// </summary>
    private static string ResolveSseEventType(string eventType, string data)
    {
        if (!string.IsNullOrEmpty(eventType))
        {
            return eventType;
        }

        try
        {
            using var doc = JsonDocument.Parse(data);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("type", out var typeElement) &&
                typeElement.ValueKind == JsonValueKind.String)
            {
                return typeElement.GetString() ?? string.Empty;
            }
        }
        catch (JsonException)
        {
            // Not JSON (e.g. the "[DONE]" sentinel) - nothing to dispatch on.
        }

        return string.Empty;
    }

    private static void ProcessSseEvent(
        string eventType,
        string data,
        List<OpenAiCompatibleSegment> segments,
        StringBuilder fullText,
        IProgress<string>? progress,
        IProgress<OpenAiCompatibleSegment>? segmentProgress,
        ref string? currentSegmentText,
        ref int currentSegmentId,
        ref double currentSegmentStart,
        ref double currentSegmentEnd)
    {
        try
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
            };
            options.Converters.Add(new JsonStringEnumConverter());

            if (eventType == "transcript.text.delta")
            {
                var deltaObj = JsonSerializer.Deserialize<TranscriptDelta>(data, options);
                if (deltaObj?.Delta != null)
                {
                    fullText.Append(deltaObj.Delta);
                    progress?.Report(deltaObj.Delta);
                }
            }
            else if (eventType == "transcript.text.done")
            {
                var doneObj = JsonSerializer.Deserialize<TranscriptDone>(data, options);

                // The done event carries the complete transcript. Servers that stream nothing but
                // this final event (and any run whose deltas were dropped as malformed) left
                // fullText empty, so the whole transcription came back blank.
                if (fullText.Length == 0 && !string.IsNullOrEmpty(doneObj?.Text))
                {
                    fullText.Append(doneObj.Text);
                    progress?.Report(doneObj.Text);
                }

                if (doneObj?.Segments != null && doneObj.Segments.Count > 0)
                {
                    if (segments.Count == 0)
                    {
                        foreach (var seg in doneObj.Segments)
                        {
                            segments.Add(seg);
                            segmentProgress?.Report(seg);
                        }
                    }
                }
                // No segments from streaming or from the done.segments array: leave the
                // text to be returned as Text with no segments, so the caller's
                // sentence-spreading fallback gives it real time codes. Synthesising a
                // 0/0 segment here instead produced one cue holding the whole transcript
                // at 00:00:00,000 --> 00:00:00,000 and suppressed that fallback.
            }
            else if (eventType == "transcript.segment" || eventType == "transcript.text.segment")
            {
                var segObj = JsonSerializer.Deserialize<TranscriptSegment>(data, options);
                if (segObj?.Segment != null)
                {
                    segments.Add(segObj.Segment);
                    segmentProgress?.Report(segObj.Segment);
                }
            }
            else if (eventType.Length == 0)
            {
                ProcessUntypedSseChunk(data, fullText, progress);
            }
        }
        catch (JsonException)
        {
            // Ignore malformed JSON
        }
    }

    /// <summary>
    /// Chunks without an event type: vLLM streams its transcription chat-completion style, as
    /// <c>{"object":"transcription.chunk","choices":[{"delta":{"content":"..."}}]}</c>, and reports
    /// a failure mid-stream as <c>{"error":{"message":"..."}}</c>.
    /// </summary>
    private static void ProcessUntypedSseChunk(string data, StringBuilder fullText, IProgress<string>? progress)
    {
        using var doc = JsonDocument.Parse(data);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (root.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null)
        {
            var message = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var messageElement)
                ? messageElement.ToString()
                : error.ToString();
            throw new HttpRequestException("STT stream failed: " + message);
        }

        if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var choice in choices.EnumerateArray())
        {
            if (choice.ValueKind == JsonValueKind.Object &&
                choice.TryGetProperty("delta", out var delta) &&
                delta.ValueKind == JsonValueKind.Object &&
                delta.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String)
            {
                var text = content.GetString();
                if (!string.IsNullOrEmpty(text))
                {
                    fullText.Append(text);
                    progress?.Report(text);
                }
            }
        }
    }

    private static OpenAiCompatibleSttResponse ParseJsonResponse(string jsonResponse)
    {
        try
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
            };
            options.Converters.Add(new JsonStringEnumConverter());

            var result = JsonSerializer.Deserialize<OpenAiCompatibleSttResponse>(jsonResponse, options);
            if (result != null)
            {
                // Providers that return only top-level word timings and no
                // segments (e.g. xAI Grok at /v1/stt, discussion #11239) would
                // otherwise collapse to a single timestamp-less block. Group the
                // words into segments so the timings survive.
                if ((result.Segments == null || result.Segments.Count == 0) &&
                    result.Words != null && result.Words.Count > 0)
                {
                    result.Segments = BuildSegmentsFromWords(result.Words);
                }

                return result;
            }
        }
        catch (JsonException)
        {
            // If verbose_json fails, try simple text response
        }

        // Fallback: treat as plain text response. No synthetic segment - the caller takes the
        // segments branch whenever Segments.Count > 0, so a 0/0 entry put the whole transcript in
        // one cue at 00:00:00,000 --> 00:00:00,000 and suppressed the sentence-spreading
        // fallback. Same fix as the streaming path above; OpenRouterSttService does it this way.
        return new OpenAiCompatibleSttResponse
        {
            Text = jsonResponse.Trim(),
        };
    }

    /// <summary>
    /// Group timed words within each pause-delimited run. For unspaced Chinese
    /// and Japanese, choose breaks before discarding the word timings (#18351).
    /// </summary>
    internal static List<OpenAiCompatibleSegment> BuildSegmentsFromWords(List<OpenAiCompatibleWord> words)
    {
        var segments = new List<OpenAiCompatibleSegment>();
        var tokens = words.FindAll(w => !string.IsNullOrEmpty(w.EffectiveText));
        var text = new StringBuilder();
        var first = 0;
        while (first < tokens.Count)
        {
            var limit = first + 1;
            while (limit < tokens.Count && tokens[limit].Start - tokens[limit - 1].End <= 0.5)
            {
                limit++;
            }

            var cjk = false;
            for (var i = first; i < limit && !cjk; i++)
            {
                cjk = tokens[i].EffectiveText.Any(SttWordJoiner.IsUnspacedScript);
            }

            var maxChars = cjk ? SpeechToTextPostProcessor.GetParagraphMaxChars() : 80;
            while (first < limit)
            {
                text.Clear();
                var end = first;
                (int End, int Length)? fallback = null;
                (int End, int Length)? sentence = null;
                (int End, int Length)? clause = null;
                while (end < limit)
                {
                    var word = tokens[end].EffectiveText;
                    var space = text.Length > 0 && SttWordJoiner.NeedsSpace(text[^1], word[0]);
                    // Keep a single oversized token intact. It has no internal timings.
                    if (end > first && text.Length + word.Length + (cjk && space ? 1 : 0) > maxChars)
                    {
                        if ((sentence ?? clause ?? fallback) is { } cut)
                        {
                            end = cut.End;
                            text.Length = cut.Length;
                        }

                        break;
                    }

                    if (space)
                    {
                        text.Append(' ');
                    }

                    text.Append(word);
                    end++;
                    // Azure can time punctuation separately. Avoid starting the
                    // next cue with it when the preceding word can move with it.
                    if (!cjk || end == limit || "。！？，、；：」』）".Contains(tokens[end].EffectiveText[0]))
                    {
                        continue;
                    }

                    fallback = (end, text.Length);
                    if ("。！？".Contains(word[^1]))
                    {
                        sentence = (end, text.Length);
                    }
                    else if ("，、；：".Contains(word[^1]))
                    {
                        clause = (end, text.Length);
                    }
                }

                segments.Add(new OpenAiCompatibleSegment
                {
                    Id = segments.Count,
                    Start = tokens[first].Start,
                    End = tokens[end - 1].End,
                    Text = text.ToString().Trim(),
                });
                first = end;
            }
        }

        return segments;
    }

    /// <summary>
    /// Strip credentials from an endpoint URL before logging or echoing it back
    /// to the user. Removes any userinfo segment and redacts the values of
    /// query parameters that commonly carry secrets (api_key, apikey, key,
    /// token, access_token). Non-URL strings are returned unchanged.
    /// </summary>
    internal static string SanitizeEndpointForLog(string endpointUrl)
    {
        if (string.IsNullOrWhiteSpace(endpointUrl))
        {
            return endpointUrl;
        }

        if (!Uri.TryCreate(endpointUrl, UriKind.Absolute, out var uri))
        {
            return endpointUrl;
        }

        var builder = new UriBuilder(uri)
        {
            UserName = string.Empty,
            Password = string.Empty,
        };

        if (!string.IsNullOrEmpty(uri.Query))
        {
            var query = uri.Query.StartsWith('?') ? uri.Query[1..] : uri.Query;
            var redacted = new StringBuilder();
            foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                if (redacted.Length > 0)
                {
                    redacted.Append('&');
                }
                var eq = part.IndexOf('=');
                var name = eq >= 0 ? part[..eq] : part;
                if (eq >= 0 && IsSensitiveQueryParam(name))
                {
                    redacted.Append(name).Append("=***");
                }
                else
                {
                    redacted.Append(part);
                }
            }
            builder.Query = redacted.ToString();
        }

        return builder.Uri.ToString();
    }

    /// <summary>
    /// MIME type to send for an audio upload format. OpenAI accepts mp3, mp4,
    /// mpeg, mpga, m4a, wav, and webm — Opus is shipped inside a webm
    /// container. Unknown formats fall back to audio/wav for safety.
    /// </summary>
    internal static string GetMediaTypeForFormat(string? format)
    {
        return NormalizeFormat(format) switch
        {
            "mp3" => "audio/mpeg",
            "m4a" => "audio/mp4",
            "webm" => "audio/webm",
            _ => "audio/wav",
        };
    }

    /// <summary>
    /// File extension (no leading dot) for an audio upload format. The
    /// extension is part of the multipart "filename" the server uses to
    /// dispatch its decoder, so it must agree with the bytes and the
    /// Content-Type.
    /// </summary>
    internal static string GetFileExtensionForFormat(string? format)
    {
        return NormalizeFormat(format) switch
        {
            "mp3" => "mp3",
            "m4a" => "m4a",
            "webm" => "webm",
            "flac" => "flac",
            _ => "wav",
        };
    }

    private static string NormalizeFormat(string? format)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            return "wav";
        }

        return format.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// Pick the format we will actually report to the server. Prefer the
    /// extension of the file we are about to upload (the bytes don't lie); if
    /// that extension isn't one we have a MIME mapping for, fall back to the
    /// configured AudioFormat. Never mutates _settings.
    /// </summary>
    private string ResolveEffectiveFormat(string fileName)
    {
        var ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        return ext switch
        {
            "mp3" or "m4a" or "webm" or "wav" => ext,
            _ => NormalizeFormat(_settings.AudioFormat),
        };
    }

    /// <summary>
    /// Force the multipart "filename" to end in the effective format's
    /// extension so the filename, Content-Type, and bytes all agree. Servers
    /// that dispatch their decoder off the filename (instead of the Content-
    /// Type header) need this to pick the right codec.
    /// </summary>
    private static string NormalizeUploadFileName(string fileName, string effectiveFormat)
    {
        var ext = GetFileExtensionForFormat(effectiveFormat);
        var baseName = Path.GetFileNameWithoutExtension(fileName);
        if (string.IsNullOrEmpty(baseName))
        {
            baseName = "audio";
        }

        return baseName + "." + ext;
    }

    private static bool IsSensitiveQueryParam(string name)
    {
        return name.Equals("api_key", StringComparison.OrdinalIgnoreCase)
            || name.Equals("apikey", StringComparison.OrdinalIgnoreCase)
            || name.Equals("key", StringComparison.OrdinalIgnoreCase)
            || name.Equals("token", StringComparison.OrdinalIgnoreCase)
            || name.Equals("access_token", StringComparison.OrdinalIgnoreCase);
    }

    private static void AddExtraHeaders(HttpRequestHeaders headers, string extraHeaders)
    {
        if (string.IsNullOrWhiteSpace(extraHeaders))
        {
            return;
        }

        var lines = extraHeaders.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            var parts = line.Split(':', 2);
            if (parts.Length == 2)
            {
                var headerName = parts[0].Trim();
                var headerValue = parts[1].Trim();

                // Skip if header already exists (like Authorization)
                if (!headers.Contains(headerName))
                {
                    try
                    {
                        headers.Add(headerName, headerValue);
                    }
                    catch
                    {
                        // Ignore invalid headers
                    }
                }
            }
        }
    }

    public static OpenAiCompatibleSettings GetSettingsFromConfiguration()
    {
        var settings = Se.Settings.Tools;
        return new OpenAiCompatibleSettings
        {
            EndpointUrl = settings.OpenAiCompatibleSttUrl,
            ApiKey = settings.OpenAiCompatibleSttApiKey,
            Model = settings.OpenAiCompatibleSttModel,
            ExtraHeaders = settings.OpenAiCompatibleSttExtraHeaders,
            TimeoutSeconds = settings.OpenAiCompatibleSttTimeoutSeconds,
            Language = settings.OpenAiCompatibleSttLanguage,
            Temperature = (double)settings.OpenAiCompatibleSttTemperature,
            Prompt = settings.OpenAiCompatibleSttPrompt,
            Stream = settings.OpenAiCompatibleSttStream,
            AudioFormat = settings.OpenAiCompatibleSttAudioFormat,
            // Forced write: the logger only fires on a hard HTTP failure, and the
            // "write tools log" setting is off by default — without force the
            // request params and the server's response body never reach the log
            // the user would attach to a bug report (issue #12860).
            Logger = log => Se.WriteToolsLog(log, true)
        };
    }

    public static bool IsConfigured()
    {
        var settings = GetSettingsFromConfiguration();
        // For local servers, only endpoint URL is required
        return !string.IsNullOrEmpty(settings.EndpointUrl);
    }
}

public class OpenAiCompatibleSettings
{
    public string EndpointUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public string ExtraHeaders { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 300;
    public string Language { get; set; } = string.Empty;
    public double Temperature { get; set; }
    public string Prompt { get; set; } = string.Empty;
    public bool Stream { get; set; }

    /// <summary>
    /// Audio container/codec sent to the STT endpoint. Valid values: "wav",
    /// "mp3", "m4a", "webm" (webm carries Opus). Used to pick the multipart
    /// Content-Type and filename extension. Defaults to "wav" to match the
    /// historical behavior when callers don't set it.
    /// </summary>
    public string AudioFormat { get; set; } = "wav";

    /// <summary>
    /// Optional diagnostic sink used on failure paths. Set by
    /// <see cref="OpenAiSttService.GetSettingsFromConfiguration"/> to
    /// <c>Se.WriteToolsLog</c>; left null in unit tests so the service
    /// does not touch the SE data folder.
    /// </summary>
    public Action<string>? Logger { get; set; }
}

// SSE event models
internal class TranscriptDelta
{
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("delta")]
    public string? Delta { get; set; }

    [JsonPropertyName("segment_id")]
    public int SegmentId { get; set; }
}

internal class TranscriptDone
{
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("segments")]
    public List<OpenAiCompatibleSegment>? Segments { get; set; }
}

internal class TranscriptSegment
{
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("segment")]
    public OpenAiCompatibleSegment? Segment { get; set; }
}
