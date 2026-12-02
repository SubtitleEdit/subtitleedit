using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.Http;
using System;
using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;

/// <summary>
/// Text to speech through OpenAI's Realtime API (WebSocket). OpenAI retires its
/// <c>/v1/audio/speech</c> models (gpt-4o-mini-tts, tts-1, tts-1-hd) on 2027-01-06, and the
/// replacement, gpt-realtime-2.1-mini, is only served by the Realtime API (#17379).
/// One connection per line: set the voice and pcm output, ask for one out-of-band audio
/// response that reads the text, and collect the base64 pcm chunks until response.done.
/// </summary>
public static class OpenAiRealtimeSpeech
{
    public const string RealtimeUrl = "wss://api.openai.com/v1/realtime";
    public const int SampleRate = 24000;
    public const string DefaultVoice = "marin";

    // Realtime voices - fable, onyx and nova from the speech endpoint are not among them.
    public static readonly string[] Voices = ["alloy", "ash", "ballad", "coral", "echo", "sage", "shimmer", "verse", "marin", "cedar"];

    private const string VerbatimInstructions =
        "You are a text-to-speech voice. Read the user's text aloud exactly as written, word for word, " +
        "in the language it is written in. Do not answer it, comment on it, translate it, or add or leave out anything.";

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    public static bool IsRealtimeModel(string? model)
    {
        return !string.IsNullOrEmpty(model) && model.StartsWith("gpt-realtime", StringComparison.OrdinalIgnoreCase);
    }

    internal static string BuildSessionUpdateJson(string voiceId, string? styleInstructions)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "session.update");
            writer.WriteStartObject("session");
            writer.WriteString("type", "realtime");
            writer.WriteStartArray("output_modalities");
            writer.WriteStringValue("audio");
            writer.WriteEndArray();
            writer.WriteStartObject("audio");
            writer.WriteStartObject("output");
            writer.WriteStartObject("format");
            writer.WriteString("type", "audio/pcm");
            writer.WriteNumber("rate", SampleRate);
            writer.WriteEndObject();
            writer.WriteString("voice", voiceId);
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteString("instructions", BuildInstructions(styleInstructions));
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    internal static string BuildResponseCreateJson(string text, string? styleInstructions)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("type", "response.create");
            writer.WriteStartObject("response");

            // Out of band: no conversation history, so each line is read on its own.
            writer.WriteString("conversation", "none");
            writer.WriteStartArray("output_modalities");
            writer.WriteStringValue("audio");
            writer.WriteEndArray();
            writer.WriteString("instructions", BuildInstructions(styleInstructions));
            writer.WriteStartArray("input");
            writer.WriteStartObject();
            writer.WriteString("type", "message");
            writer.WriteString("role", "user");
            writer.WriteStartArray("content");
            writer.WriteStartObject();
            writer.WriteString("type", "input_text");
            writer.WriteString("text", text);
            writer.WriteEndObject();
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteEndArray();

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string BuildInstructions(string? styleInstructions)
    {
        var style = styleInstructions?.Trim();
        return string.IsNullOrEmpty(style)
            ? VerbatimInstructions
            : VerbatimInstructions + " Voice and delivery: " + style;
    }

    internal enum EventKind
    {
        Other,
        AudioDelta,
        Done,
        Error,
    }

    /// <summary>
    /// Reads one server event. Audio comes as base64 pcm in "delta"; "response.done" ends the
    /// response (an error when its status isn't "completed"); "error" carries error.message.
    /// </summary>
    internal static (EventKind Kind, byte[] Audio, string Error) ParseServerEvent(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var type = root.TryGetProperty("type", out var t) ? t.GetString() ?? string.Empty : string.Empty;
            switch (type)
            {
                case "response.output_audio.delta":
                case "response.audio.delta":
                    var delta = root.TryGetProperty("delta", out var d) ? d.GetString() : null;
                    return string.IsNullOrEmpty(delta)
                        ? (EventKind.Other, [], string.Empty)
                        : (EventKind.AudioDelta, Convert.FromBase64String(delta), string.Empty);

                case "response.done":
                    if (root.TryGetProperty("response", out var response) &&
                        response.TryGetProperty("status", out var status) &&
                        status.GetString() is { } statusText &&
                        !string.Equals(statusText, "completed", StringComparison.OrdinalIgnoreCase))
                    {
                        var details = response.TryGetProperty("status_details", out var sd) ? sd.GetRawText() : string.Empty;
                        return (EventKind.Error, [], $"Response {statusText} {details}".Trim());
                    }

                    return (EventKind.Done, [], string.Empty);

                case "error":
                    var message = root.TryGetProperty("error", out var error) && error.TryGetProperty("message", out var m)
                        ? m.GetString() ?? string.Empty
                        : string.Empty;
                    return (EventKind.Error, [], string.IsNullOrEmpty(message) ? json : message);
            }
        }
        catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException)
        {
            return (EventKind.Error, [], "Bad realtime event: " + exception.Message);
        }

        return (EventKind.Other, [], string.Empty);
    }

    /// <summary>
    /// Speaks <paramref name="text"/> and returns raw 16-bit mono pcm at <see cref="SampleRate"/>.
    /// </summary>
    public static async Task<(bool Ok, string Error, byte[] Pcm)> Speak(
        string apiKey,
        string model,
        string voiceId,
        string text,
        string? styleInstructions,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        var token = timeout.Token;

        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", "Bearer " + apiKey.Trim());
        var uri = new Uri(RealtimeUrl + "?model=" + Uri.EscapeDataString(model));
        try
        {
            Se.WriteToolsLog($"OpenAI realtime TTS: connect (model={model}, voice={voiceId}, textLen={text.Length})");
            // Same proxy (address, credentials, bypass list) as SE's other HTTP requests.
            using var invoker = new HttpMessageInvoker(HttpClientFactoryWithProxy.CreateHandler());
            await socket.ConnectAsync(uri, invoker, token);
            await Send(socket, BuildSessionUpdateJson(voiceId, styleInstructions), token);
            await Send(socket, BuildResponseCreateJson(text, styleInstructions), token);

            using var audio = new MemoryStream();
            while (true)
            {
                var message = await Receive(socket, token);
                if (message == null)
                {
                    return (false, "Realtime connection closed: " + socket.CloseStatusDescription, []);
                }

                var (kind, chunk, error) = ParseServerEvent(message);
                switch (kind)
                {
                    case EventKind.AudioDelta:
                        audio.Write(chunk, 0, chunk.Length);
                        break;
                    case EventKind.Error:
                        return (false, error, []);
                    case EventKind.Done:
                        await CloseQuietly(socket);
                        return audio.Length == 0
                            ? (false, "Empty audio response", [])
                            : (true, string.Empty, audio.ToArray());
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (false, "Realtime request timed out", []);
        }
        catch (WebSocketException exception)
        {
            return (false, exception.Message, []);
        }
    }

    private static Task Send(ClientWebSocket socket, string json, CancellationToken token)
    {
        return socket.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, token);
    }

    private static async Task<string?> Receive(ClientWebSocket socket, CancellationToken token)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer, token);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            message.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                return Encoding.UTF8.GetString(message.ToArray());
            }
        }
    }

    private static async Task CloseQuietly(ClientWebSocket socket)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, string.Empty, cts.Token);
        }
        catch (Exception)
        {
            // The audio is already in hand.
        }
    }
}
