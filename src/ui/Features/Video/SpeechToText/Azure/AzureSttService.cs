using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.OpenAiCompatible;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText.Azure;

public class AzureSttSettings
{
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Either an Azure region such as "eastus", or the full endpoint of the Speech
    /// resource, e.g. "https://my-resource.cognitiveservices.azure.com".
    /// </summary>
    public string Region { get; set; } = "eastus";
    public string Model { get; set; } = AzureSttService.DefaultModel;
    public string Language { get; set; } = string.Empty;
    public bool Diarization { get; set; }

    /// <summary>Custom vocabulary, one phrase per line (blank lines ignored).</summary>
    public string PhraseList { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 3600;
    public Action<string>? Logger { get; set; }

    public static AzureSttSettings FromConfiguration() => new()
    {
        ApiKey = GetEffectiveApiKey(),
        Region = GetEffectiveRegion(),
        Model = Se.Settings.Tools.AzureSttModel,
        Language = Se.Settings.Tools.AzureSttLanguage,
        Diarization = Se.Settings.Tools.AzureSttDiarization,
        PhraseList = Se.Settings.Tools.AzureSttPhraseList,
        TimeoutSeconds = Se.Settings.Tools.AzureSttTimeoutSeconds,
        Logger = message => Se.WriteToolsLog(message),
    };

    /// <summary>The speech-to-text key, or the Azure text-to-speech key when it is empty (one Speech resource key serves both).</summary>
    public static string GetEffectiveApiKey()
        => string.IsNullOrWhiteSpace(Se.Settings.Tools.AzureSttApiKey)
            ? Se.Settings.Video.TextToSpeech.AzureApiKey ?? string.Empty
            : Se.Settings.Tools.AzureSttApiKey.Trim();

    /// <summary>The speech-to-text region/endpoint, or the Azure text-to-speech region when it is empty.</summary>
    public static string GetEffectiveRegion()
        => string.IsNullOrWhiteSpace(Se.Settings.Tools.AzureSttRegion)
            ? Se.Settings.Video.TextToSpeech.AzureRegion ?? string.Empty
            : Se.Settings.Tools.AzureSttRegion.Trim();
}

/// <summary>
/// Speech-to-text via the Azure AI Speech "fast transcription" REST API, which also
/// serves Microsoft's MAI-Transcribe models (issue #17467). One synchronous multipart
/// request per file: the audio plus a JSON "definition", answered with phrases and
/// word timings in milliseconds. No upload storage or polling is involved.
/// https://learn.microsoft.com/azure/ai-services/speech-service/mai-transcribe
/// </summary>
public class AzureSttService : ISttTranscriber
{
    public const string DefaultModel = "MAI-Transcribe-2.5";
    public const string ApiVersion = "2025-10-15";
    private const string TranscribePath = "/speechtotext/transcriptions:transcribe";

    private readonly HttpClient _httpClient;
    private readonly AzureSttSettings _settings;

    public AzureSttService(AzureSttSettings settings)
        : this(OpenAiSttService.SharedHttpClient, settings)
    {
    }

    public AzureSttService(HttpClient httpClient, AzureSttSettings settings)
    {
        _httpClient = httpClient;
        _settings = settings;
    }

    /// <summary>
    /// Base URL for a region ("eastus" → https://eastus.api.cognitive.microsoft.com) or,
    /// when the setting already is a URL, that URL without a trailing slash.
    /// </summary>
    public static string GetBaseUrl(string? regionOrEndpoint)
    {
        var value = (regionOrEndpoint ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            value = "eastus";
        }

        if (value.Contains("://", StringComparison.Ordinal))
        {
            var url = value.TrimEnd('/');
            // Accept a pasted full transcribe URL too.
            var pathIndex = url.IndexOf("/speechtotext", StringComparison.OrdinalIgnoreCase);
            return pathIndex > 0 ? url.Substring(0, pathIndex) : url;
        }

        return $"https://{value.ToLowerInvariant()}.api.cognitive.microsoft.com";
    }

    public static string GetTranscribeUrl(string? regionOrEndpoint)
        => $"{GetBaseUrl(regionOrEndpoint)}{TranscribePath}?api-version={ApiVersion}";

    public async Task<OpenAiCompatibleSttResponse> TranscribeAsync(
        string audioFilePath,
        string? language,
        IProgress<string>? progress,
        IProgress<OpenAiCompatibleSegment>? segmentProgress,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (_settings.TimeoutSeconds > 0)
        {
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(_settings.TimeoutSeconds));
        }
        var ct = timeoutCts.Token;

        var url = GetTranscribeUrl(_settings.Region);
        try
        {
            var bytes = await File.ReadAllBytesAsync(audioFilePath, ct);
            var fileName = Path.GetFileName(audioFilePath);

            using var form = new MultipartFormDataContent();
            var audioContent = new ByteArrayContent(bytes);
            audioContent.Headers.ContentType = new MediaTypeHeaderValue(GetMediaType(fileName));
            form.Add(audioContent, "audio", fileName);
            form.Add(new StringContent(BuildDefinition(_settings, language), Encoding.UTF8, "application/json"), "definition");

            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
            request.Headers.TryAddWithoutValidation("Ocp-Apim-Subscription-Key", _settings.ApiKey);

            var phraseCount = GetPhrases(_settings.PhraseList).Count;
            var languageText = GetLocale(_settings, language) ?? "auto";
            progress?.Report($"Azure Speech: model {GetModel(_settings)}, language {languageText}, " +
                             $"{bytes.Length / (1024.0 * 1024.0):0.0} MB, {new Uri(url).Host}" +
                             (phraseCount > 0 ? $", {phraseCount} phrase(s) in phrase list" : string.Empty) +
                             (_settings.Diarization ? ", diarization on" : string.Empty));
            _settings.Logger?.Invoke($"Azure STT: POST {url}, model={_settings.Model}, bytes={bytes.Length}");

            using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var json = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                _settings.Logger?.Invoke($"Azure STT failed: POST {url} => {(int)response.StatusCode}: {json}");
                throw new HttpRequestException($"Azure Speech transcription failed ({(int)response.StatusCode}). Response: {json}", null, response.StatusCode);
            }

            var result = ParseTranscriptionResult(json, _settings.Logger);
            progress?.Report($"Azure Speech: received {result.Segments?.Count ?? 0} segment(s)" +
                             (string.IsNullOrEmpty(result.Language) ? string.Empty : $", detected language {result.Language}"));
            return result;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"Azure Speech transcription timed out after {_settings.TimeoutSeconds} seconds.");
        }
    }

    private static string GetMediaType(string fileName)
    {
        return Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".mp3" => "audio/mpeg",
            ".flac" => "audio/flac",
            ".ogg" or ".opus" => "audio/ogg",
            _ => "audio/wav",
        };
    }

    /// <summary>
    /// The JSON "definition" form field. For MAI-Transcribe, word timestamps are requested
    /// in enhancedMode.modelOptions (the shared pipeline cuts subtitle lines at pauses between
    /// words); the standard model returns word timings without it. "locales" is omitted for
    /// automatic language detection.
    /// </summary>
    private static string GetModel(AzureSttSettings settings)
        => string.IsNullOrWhiteSpace(settings.Model) ? DefaultModel : settings.Model.Trim();

    /// <summary>The locale to force, or null for automatic detection.</summary>
    private static string? GetLocale(AzureSttSettings settings, string? language)
    {
        var languageToUse = (string.IsNullOrWhiteSpace(language) ? settings.Language : language)?.Trim();
        return string.IsNullOrEmpty(languageToUse) || string.Equals(languageToUse, "auto", StringComparison.OrdinalIgnoreCase)
            ? null
            : languageToUse;
    }

    /// <summary>One phrase per line; blank lines dropped, duplicates removed (case-sensitive).</summary>
    internal static List<string> GetPhrases(string? phraseList)
    {
        var phrases = new List<string>();
        if (string.IsNullOrWhiteSpace(phraseList))
        {
            return phrases;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        using var reader = new StringReader(phraseList);
        while (reader.ReadLine() is { } line)
        {
            var phrase = line.Trim();
            if (phrase.Length > 0 && seen.Add(phrase))
            {
                phrases.Add(phrase);
            }
        }

        return phrases;
    }

    internal static string BuildDefinition(AzureSttSettings settings, string? language)
    {
        var locale = GetLocale(settings, language);
        var model = GetModel(settings);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();

            if (!string.Equals(model, "standard", StringComparison.OrdinalIgnoreCase))
            {
                writer.WritePropertyName("enhancedMode");
                writer.WriteStartObject();
                writer.WriteBoolean("enabled", true);
                writer.WriteString("model", model);

                // MAI-Transcribe reads its options inside enhancedMode, and "timestamps"
                // defaults to "none" - a top-level modelOptions is not seen, so the
                // response would have no word timings to cut lines at.
                writer.WritePropertyName("modelOptions");
                writer.WriteStartObject();
                writer.WriteString("timestamps", "word");
                writer.WriteEndObject();

                writer.WriteEndObject();
            }

            if (locale != null)
            {
                writer.WritePropertyName("locales");
                writer.WriteStartArray();
                writer.WriteStringValue(locale);
                writer.WriteEndArray();
            }

            var phrases = GetPhrases(settings.PhraseList);
            if (phrases.Count > 0)
            {
                writer.WritePropertyName("phraseList");
                writer.WriteStartObject();
                writer.WritePropertyName("phrases");
                writer.WriteStartArray();
                foreach (var phrase in phrases)
                {
                    writer.WriteStringValue(phrase);
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            if (settings.Diarization)
            {
                writer.WritePropertyName("diarization");
                writer.WriteStartObject();
                writer.WriteBoolean("enabled", true);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Map the transcribe response into the shared response shape. Phrases with word
    /// timings are cut at pauses by the same helper the OpenAI path uses; a phrase
    /// without words becomes one segment.
    /// </summary>
    internal static OpenAiCompatibleSttResponse ParseTranscriptionResult(string json, Action<string>? logger = null)
    {
        var response = new OpenAiCompatibleSttResponse { Segments = new List<OpenAiCompatibleSegment>() };
        var fullText = new StringBuilder();

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (root.TryGetProperty("durationMilliseconds", out var duration) && duration.TryGetDouble(out var durationMs))
            {
                response.Duration = durationMs / 1000.0;
            }

            if (root.TryGetProperty("phrases", out var phrases) && phrases.ValueKind == JsonValueKind.Array)
            {
                foreach (var phrase in phrases.EnumerateArray())
                {
                    var text = phrase.TryGetProperty("text", out var t) ? (t.GetString() ?? string.Empty).Trim() : string.Empty;
                    if (text.Length == 0)
                    {
                        continue;
                    }

                    if (response.Language == null && phrase.TryGetProperty("locale", out var locale))
                    {
                        var code = locale.GetString();
                        if (!string.IsNullOrEmpty(code))
                        {
                            response.Language = code.Split('-')[0];
                        }
                    }

                    var phraseStart = GetSeconds(phrase, "offsetMilliseconds");
                    var phraseEnd = phraseStart + GetSeconds(phrase, "durationMilliseconds");

                    var words = new List<OpenAiCompatibleWord>();
                    if (phrase.TryGetProperty("words", out var wordArray) && wordArray.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var w in wordArray.EnumerateArray())
                        {
                            var word = w.TryGetProperty("text", out var wt) ? wt.GetString() ?? string.Empty : string.Empty;
                            var start = GetSeconds(w, "offsetMilliseconds");
                            var end = start + GetSeconds(w, "durationMilliseconds");
                            if (word.Length == 0 || start < 0 || end < start)
                            {
                                logger?.Invoke($"Azure STT: dropped word '{word}' with timing {start:0.###}-{end:0.###} s");
                                continue;
                            }

                            words.Add(new OpenAiCompatibleWord { Word = word, Start = start, End = end });
                        }
                    }

                    if (words.Count > 0)
                    {
                        foreach (var built in OpenAiSttService.BuildSegmentsFromWords(words))
                        {
                            built.Id = response.Segments.Count;
                            response.Segments.Add(built);
                        }
                    }
                    else
                    {
                        response.Segments.Add(new OpenAiCompatibleSegment
                        {
                            Id = response.Segments.Count,
                            Start = phraseStart,
                            End = phraseEnd,
                            Text = text,
                        });
                    }

                    if (fullText.Length > 0)
                    {
                        fullText.Append(' ');
                    }
                    fullText.Append(text);
                }
            }

            if (fullText.Length == 0 &&
                root.TryGetProperty("combinedPhrases", out var combined) &&
                combined.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in combined.EnumerateArray())
                {
                    if (c.TryGetProperty("text", out var ct))
                    {
                        fullText.Append(ct.GetString()).Append(' ');
                    }
                }
            }
        }
        catch (JsonException ex)
        {
            logger?.Invoke($"Azure STT: could not parse response: {ex.Message}");
        }

        response.Text = fullText.ToString().Trim();
        return response;
    }

    private static double GetSeconds(JsonElement element, string property)
    {
        return element.TryGetProperty(property, out var value) && value.TryGetDouble(out var ms)
            ? ms / 1000.0
            : 0;
    }
}
