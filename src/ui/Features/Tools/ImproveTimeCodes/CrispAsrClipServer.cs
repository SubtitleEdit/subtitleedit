using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.UiLogic.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;

/// <summary>
/// One <c>crispasr --server</c> with the speech-to-text model loaded, for the many short clips of
/// <see cref="SpeechStartRefiner"/>. A process per clip spends nearly all its time starting up and
/// loading the model; here that happens once. Started by the first clip, stopped by Dispose.
/// The words are the same as from <see cref="CrispAsrWordTranscriber"/>'s <c>-ml 1 -sow</c>.
/// </summary>
internal sealed class CrispAsrClipServer : IDisposable
{
    private const int StartupTimeoutMinutes = 2;

    private readonly string _executable;
    private readonly string _backend;
    private readonly string _model;
    private readonly string _language;
    private readonly HttpClient _httpClient;
    private readonly CrispAsrTtsServer _server;
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private string? _baseUrl;
    private volatile bool _failed;

    /// <param name="language">Two-letter code of the spoken language; not "auto".</param>
    public CrispAsrClipServer(string executable, string backend, string model, string language)
    {
        _executable = executable;
        _backend = backend;
        _model = model;
        _language = language;
        _httpClient = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(1) };
        _server = new CrispAsrTtsServer("crispasr (clips)", "Improve time codes (CrispASR)", _httpClient);
    }

    /// <summary>
    /// The words heard in the clip, or null when the server does not work - then, and for every
    /// clip after it, the caller has to transcribe some other way.
    /// </summary>
    public async Task<List<SpeechToTextCheck.HeardWord>?> TryTranscribeAsync(string waveFileName, CancellationToken cancellationToken)
    {
        if (_failed)
        {
            return null;
        }

        try
        {
            await EnsureStartedAsync(cancellationToken).ConfigureAwait(false);
            if (_failed)
            {
                return null;
            }

            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(await File.ReadAllBytesAsync(waveFileName, cancellationToken).ConfigureAwait(false));
            file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            form.Add(file, "file", "clip.wav");
            form.Add(new StringContent(_language), "language");
            form.Add(new StringContent("verbose_json"), "response_format");
            form.Add(new StringContent("word"), "timestamp_granularities[]");

            using var response = await _httpClient
                .PostAsync(_baseUrl + "/v1/audio/transcriptions", form, cancellationToken)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return ParseWords(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                Disable(exception);
            }
            finally
            {
                _startGate.Release();
            }

            return null;
        }
    }

    private async Task EnsureStartedAsync(CancellationToken cancellationToken)
    {
        await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_baseUrl != null || _failed)
            {
                return;
            }

            var port = LocalServerHelper.FindFreeLoopbackPort();
            var startInfo = CrispAsrProcess.CreateStartInfo(_executable);
            foreach (var argument in new[]
                     {
                         "--server", "--backend", _backend, "-l", _language, "-m", _model,
                         "--host", "127.0.0.1", "--port", port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                     })
            {
                startInfo.ArgumentList.Add(argument);
            }

            // Keys set for some other crispasr server would lock us out of our own.
            startInfo.Environment.Remove("CRISPASR_API_KEYS");
            _server.Start(startInfo, port);
            await _server.WaitUntilHealthyAsync(StartupTimeoutMinutes, cancellationToken).ConfigureAwait(false);
            _baseUrl = _server.BaseUrl;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            Disable(exception);
        }
        finally
        {
            _startGate.Release();
        }
    }

    // Called under the startup gate. Release the model before allowing CLI fallback.
    private void Disable(Exception exception)
    {
        if (_failed)
        {
            return;
        }

        _server.Stop();
        _failed = true;
        Se.WriteToolsLog($"Crisp ASR clip server failed, using one process per clip: {exception}{Environment.NewLine}{_server.SnapshotLog()}", true);
    }

    /// <summary>The words of a verbose_json transcription. Text without word times is an error, not silence.</summary>
    internal static List<SpeechToTextCheck.HeardWord> ParseWords(string json)
    {
        using var document = JsonDocument.Parse(json);
        var words = new List<SpeechToTextCheck.HeardWord>();
        foreach (var segment in document.RootElement.GetProperty("segments").EnumerateArray())
        {
            var count = words.Count;
            if (!segment.TryGetProperty("words", out var heard))
            {
                RequireSilence(segment);
                continue;
            }

            foreach (var word in heard.EnumerateArray())
            {
                var text = (word.GetProperty("word").GetString() ?? string.Empty).Trim();
                if (text.Length > 0)
                {
                    words.Add(new SpeechToTextCheck.HeardWord(text, word.GetProperty("start").GetDouble(), word.GetProperty("end").GetDouble()));
                }
            }

            if (words.Count == count)
            {
                RequireSilence(segment);
            }
        }

        if (words.Count == 0)
        {
            RequireSilence(document.RootElement);
        }

        return words;
    }

    private static void RequireSilence(JsonElement element)
    {
        if (element.TryGetProperty("text", out var text) && !string.IsNullOrWhiteSpace(text.GetString()))
        {
            throw new InvalidDataException("The transcription has no word times.");
        }
    }

    public void Stop() => _server.Stop();

    public void Dispose()
    {
        _server.Stop();
        _httpClient.Dispose();
        _startGate.Dispose();
    }
}
