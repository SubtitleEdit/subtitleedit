using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Voices;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.UiLogic.Common;
using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;

/// <summary>Gradium Phonon 31M English, Q8 with one prepared voice (Apache-2.0).</summary>
public sealed class PhononAudioCpp : ITtsEngine
{
    internal const string Family = "gradium_phonon";
    internal const string ModelFile = "phonon-31m-en-q8_0.gguf";
    internal const string VoiceFile = "default-voice.safetensors";
    internal const string RuntimeVersion = "v0.9.10-preview";
    private static readonly HttpClient Client = new(new HttpClientHandler { UseProxy = false });
    private static readonly AudioCppServer Server = new("Phonon 31M", "Phonon 31M", Family, Client);

    public string Name => "Phonon 31M (audio.cpp)";
    public string Description => "Gradium Phonon 31M — offline English speech with one preset voice";
    public bool HasLanguageParameter => false;
    public bool HasApiKey => false;
    public bool HasRegion => false;
    public bool HasModel => true;
    public bool HasKeyFile => false;
    public bool SupportsVoiceCloning => false;
    public bool SupportsPerLineVoiceCloning => false;
    public override string ToString() => Name;

    // Subtitle Edit's composite audio.cpp release does not include gradium_phonon.
    // Keep the upstream server isolated so it cannot replace the other engines' binaries.
    internal static string Folder => Path.Combine(Se.TextToSpeechFolder, "PhononAudioCpp");
    internal static string ModelFolder => Path.Combine(Folder, "phonon-31m-en");
    internal static string RuntimeFolder => Path.Combine(Folder, PhononDownloadService.Platform.RuntimeDirectory);
    internal static string ServerFile => OperatingSystem.IsWindows() ? "audiocpp_server.exe" : "audiocpp_server";
    internal static string Executable => Path.Combine(RuntimeFolder, ServerFile);
    internal static bool HasModelFiles(string folder) =>
        AudioCppRuntime.IsValidModelFile(Path.Combine(folder, ModelFile), [85204768]) &&
        AudioCppRuntime.IsValidModelFile(Path.Combine(folder, VoiceFile), [256136]);

    internal static bool Ready => PhononDownloadService.IsSupported && File.Exists(Executable) && HasModelFiles(ModelFolder);
    public Task<bool> IsInstalled(string? region) => Task.FromResult(Ready);
    public bool IsVoiceInstalled(Voice voice) => true;
    public bool ImportVoice(string fileName) => false;
    public Task<Voice[]> GetVoices(string languageCode) => Task.FromResult<Voice[]>([new Voice("English - default")]);
    public Task<Voice[]> RefreshVoices(string language, CancellationToken cancellationToken) => GetVoices(language);
    public Task<string[]> GetModels() => Task.FromResult<string[]>(["English Q8"]);
    public Task<string[]> GetRegions() => Task.FromResult(Array.Empty<string>());
    public Task<TtsLanguage[]> GetLanguages(Voice voice, string? model) => Task.FromResult(Array.Empty<TtsLanguage>());

    internal static string BuildConfig(int port, string backend, string modelFolder) =>
        JsonSerializer.Serialize(new
        {
            host = "127.0.0.1",
            port,
            backend,
            threads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4),
            lazy_load = true,
            // The server resolves both the weights and default voice relative to this directory.
            models = new[] { new { id = Family, family = Family, path = modelFolder, task = "tts", mode = "offline" } },
        });

    private static string WriteConfig(int port, string backend)
    {
        var path = Path.Combine(Folder, "server.json");
        File.WriteAllText(path, BuildConfig(port, backend, ModelFolder));
        return path;
    }

    public async Task<TtsResult> Speak(string text, string outputFolder, Voice voice, TtsLanguage? language,
        string? region, string? model, CancellationToken cancellationToken)
    {
        await Server.EnsureRunningAsync(Family,
            () => (Path.Combine(ModelFolder, ModelFile), HasModelFiles(ModelFolder)),
            WriteConfig, cancellationToken, Executable, PhononDownloadService.Platform.Backend);

        var request = new { model = Family, input = text, voice = "default", language = "en", response_format = "wav" };
        using var response = await Client.PostAsJsonAsync($"{Server.BaseUrl}/v1/audio/speech", request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var error = await LocalServerHelper.SafeReadErrorAsync(response, cancellationToken);
            throw new InvalidOperationException($"Phonon 31M synthesis failed ({(int)response.StatusCode}): {error}");
        }

        var audio = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if (audio.Length <= 44 || !audio.AsSpan().StartsWith("RIFF"u8) || !audio.AsSpan(8, 4).SequenceEqual("WAVE"u8))
        {
            throw new InvalidDataException("Phonon 31M returned invalid WAV audio.");
        }

        var path = Path.Combine(TtsOutputFolder.Resolve(outputFolder, () => Folder), Guid.NewGuid() + ".wav");
        await File.WriteAllBytesAsync(path, audio, cancellationToken);
        return new TtsResult(path, text);
    }

    public static void StopServer() => Server.Stop();
}
