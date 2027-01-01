using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Voices;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.UiLogic.Common;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;

public class KokoroTtsCpp : ITtsEngine
{
    public string Name => "Kokoro TTS";
    public string Description => "free/fast/multilingual";
    public bool HasLanguageParameter => false;
    public bool HasApiKey => false;
    public bool HasRegion => false;
    public bool HasModel => false;
    public bool HasKeyFile => false;
    public bool SupportsVoiceCloning => false;
    public bool SupportsPerLineVoiceCloning => false;

    public const string DefaultVoice = "af_maple";

    // Both packs are pinned. A single server's /v1/speakers only lists its own pack.
    private static readonly string[] MultilingualVoices =
    {
        "af_alloy", "af_aoede", "af_bella", "af_heart", "af_jessica", "af_kore",
        "af_nicole", "af_nova", "af_river", "af_sarah", "af_sky", "am_adam",
        "am_echo", "am_eric", "am_fenrir", "am_liam", "am_michael", "am_onyx",
        "am_puck", "am_santa", "bf_alice", "bf_emma", "bf_isabella", "bf_lily",
        "bm_daniel", "bm_fable", "bm_george", "bm_lewis", "ef_dora", "em_alex",
        "em_santa", "ff_siwis", "hf_alpha", "hf_beta", "hm_omega", "hm_psi",
        "if_sara", "im_nicola", "jf_alpha", "jf_gongitsune", "jf_nezumi", "jf_tebukuro",
        "jm_kumo", "pf_dora", "pm_alex", "pm_santa", "zf_xiaobei", "zf_xiaoni",
        "zf_xiaoxiao", "zf_xiaoyi", "zm_yunjian", "zm_yunxi", "zm_yunxia", "zm_yunyang",
    };

    private static readonly string[] ChinesePackVoices =
    {
        "af_maple", "af_sol", "bf_vale",
        "zf_001", "zf_002", "zf_003", "zf_004", "zf_005", "zf_006", "zf_007", "zf_008",
        "zf_017", "zf_018", "zf_019", "zf_021", "zf_022", "zf_023", "zf_024", "zf_026",
        "zf_027", "zf_028", "zf_032", "zf_036", "zf_038", "zf_039", "zf_040", "zf_042",
        "zf_043", "zf_044", "zf_046", "zf_047", "zf_048", "zf_049", "zf_051", "zf_059",
        "zf_060", "zf_067", "zf_070", "zf_071", "zf_072", "zf_073", "zf_074", "zf_075",
        "zf_076", "zf_077", "zf_078", "zf_079", "zf_083", "zf_084", "zf_085", "zf_086",
        "zf_087", "zf_088", "zf_090", "zf_092", "zf_093", "zf_094", "zf_099",
        "zm_009", "zm_010", "zm_011", "zm_012", "zm_013", "zm_014", "zm_015", "zm_016",
        "zm_020", "zm_025", "zm_029", "zm_030", "zm_031", "zm_033", "zm_034", "zm_035",
        "zm_037", "zm_041", "zm_045", "zm_050", "zm_052", "zm_053", "zm_054", "zm_055",
        "zm_056", "zm_057", "zm_058", "zm_061", "zm_062", "zm_063", "zm_064", "zm_065",
        "zm_066", "zm_068", "zm_069", "zm_080", "zm_081", "zm_082", "zm_089", "zm_091",
        "zm_095", "zm_096", "zm_097", "zm_098", "zm_100",
    };

    private static readonly HttpClient HttpClient = new()
    {
        Timeout = TimeSpan.FromMinutes(5),
    };
    // Keep each model warm once used, including when alternating actors between lines.
    private static readonly KokoroServer ChineseServer = new(KokoroModels.Chinese, KokoroModels.ChineseVoices);
    private static readonly KokoroServer MultilingualServer = new(KokoroModels.Multilingual, KokoroModels.MultilingualVoices);

    internal static bool UsesMultilingualModel(string voice) => MultilingualVoices.Contains(voice);

    public Task<bool> IsInstalled(string? region)
    {
        return Task.FromResult(File.Exists(GetExecutableFileName()));
    }

    internal static bool IsEngineCurrent() => GetEngineUpdateStatus() == DownloadHashManager.UpdateStatus.UpToDate;

    public static bool AreModelsInstalled() => KokoroModels.MissingBytes(GetSetModelsFolder()) == 0;

    public static string MissingDownloadSize => $"~{Math.Ceiling(KokoroModels.MissingBytes(GetSetModelsFolder()) / 1_000_000d)} MB";

    public static DownloadHashManager.UpdateStatus GetEngineUpdateStatus()
    {
        var sidecar = DownloadHashManager.TryReadSidecar(GetSetFolder());
        return File.Exists(GetExecutableFileName()) && sidecar is { } installed &&
               installed.Key == DownloadHashManager.ResolveKokoroTtsCppKey()
            ? DownloadHashManager.GetStatus(installed.Key, installed.Hash)
            : DownloadHashManager.UpdateStatus.Unknown;
    }

    public override string ToString() => Name;

    public static string GetSetFolder()
    {
        if (!Directory.Exists(Se.TextToSpeechFolder))
        {
            Directory.CreateDirectory(Se.TextToSpeechFolder);
        }

        var folder = Path.Combine(Se.TextToSpeechFolder, "KokoroTtsCpp");
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
        }

        return folder;
    }

    public static string GetSetModelsFolder()
    {
        var modelsFolder = Path.Combine(GetSetFolder(), "models");
        if (!Directory.Exists(modelsFolder))
        {
            Directory.CreateDirectory(modelsFolder);
        }

        return modelsFolder;
    }

    public static string GetExecutableFileName()
    {
        return Path.Combine(GetSetFolder(), OperatingSystem.IsWindows() ? "kokoro-tts-server.exe" : "kokoro-tts-server");
    }

    public Task<Voice[]> GetVoices(string language)
    {
        return Task.FromResult(ChinesePackVoices.Concat(MultilingualVoices)
            .Select(name => new Voice(new KokoroVoice(name))).ToArray());
    }

    public bool IsVoiceInstalled(Voice voice)
    {
        return true;
    }

    public Task<string[]> GetRegions()
    {
        return Task.FromResult(Array.Empty<string>());
    }

    public Task<string[]> GetModels()
    {
        return Task.FromResult(Array.Empty<string>());
    }

    public Task<TtsLanguage[]> GetLanguages(Voice voice, string? model)
    {
        return Task.FromResult(Array.Empty<TtsLanguage>());
    }

    public Task<Voice[]> RefreshVoices(string language, CancellationToken cancellationToken) => GetVoices(language);

    public async Task<TtsResult> Speak(
        string text,
        string outputFolder,
        Voice voice,
        TtsLanguage? language,
        string? region,
        string? model,
        CancellationToken cancellationToken)
    {
        if (voice.EngineVoice is not KokoroVoice kokoroVoice)
        {
            throw new ArgumentException("Voice is not a KokoroVoice");
        }

        var outputFileName = Path.Combine(TtsOutputFolder.Resolve(outputFolder, GetSetFolder), Guid.NewGuid() + ".wav");
        var inputText = text;
        var voiceName = string.IsNullOrEmpty(kokoroVoice.Voice) ? DefaultVoice : kokoroVoice.Voice;

        var server = UsesMultilingualModel(voiceName) ? MultilingualServer : ChineseServer;
        var serverBaseUrl = await server.EnsureRunningAsync(cancellationToken);
        var body = JsonSerializer.Serialize(new { text = inputText, voice = voiceName });
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        Se.WriteToolsLog($"Kokoro TTS: POST {serverBaseUrl}/v1/synthesize (voice={voiceName}, textLen={text.Length})");
        using var response = await HttpClient.PostAsync($"{serverBaseUrl}/v1/synthesize", content, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await LocalServerHelper.SafeReadErrorAsync(response, cancellationToken);
            var errMsg = $"Kokoro TTS server error {(int)response.StatusCode} {response.StatusCode} - "
                + $"Voice: {voiceName}, Text: {text}, Body: {errorBody}";
            Se.LogError(errMsg);
            Se.WriteToolsLog(errMsg);
            throw new InvalidOperationException(
                $"Kokoro TTS synthesis failed ({(int)response.StatusCode}): {errorBody}");
        }

        await using (var fileStream = File.Create(outputFileName))
        await using (var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken))
        {
            await contentStream.CopyToAsync(fileStream, cancellationToken);
        }

        return new TtsResult(outputFileName, text);
    }

    private sealed class KokoroServer(KokoroModels.Asset model, KokoroModels.Asset voices)
    {
        // Serialize startup so simultaneous requests for different packs cannot reserve the same port.
        private static readonly SemaphoreSlim ServerLock = new(1, 1);
        private Process? _serverProcess;
        private int _serverPort;
        private bool _processExitHooked;

        public async Task<string> EnsureRunningAsync(CancellationToken ct)
        {
            await ServerLock.WaitAsync(ct);
            try
            {
                if (_serverProcess is { HasExited: false } && _serverPort != 0)
                {
                    return $"http://127.0.0.1:{_serverPort}";
                }

                StopServerInternal();
                var exe = GetExecutableFileName();
                if (!File.Exists(exe))
                {
                    throw new FileNotFoundException("Kokoro TTS server executable not found.", exe);
                }

                var modelsFolder = GetSetModelsFolder();
                var modelPath = Path.Combine(modelsFolder, model.FileName);
                var voicesPath = Path.Combine(modelsFolder, voices.FileName);
                if (!File.Exists(modelPath) || !File.Exists(voicesPath))
                {
                    throw new FileNotFoundException("Kokoro TTS model or voices file missing.",
                        File.Exists(modelPath) ? voicesPath : modelPath);
                }

                var port = LocalServerHelper.FindFreeLoopbackPort();
                var psi = new ProcessStartInfo
                {
                    // Working directory must be GetSetFolder() so the server can find dict/vocab.txt
                    // (relative path baked into the binary's default --vocab arg).
                    WorkingDirectory = GetSetFolder(),
                    FileName = exe,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                    // The server writes UTF-8. Without these the reader decodes it in the OS default
                    // codepage, and non-ASCII text in the captured log - the line being synthesised,
                    // upstream's em dashes - reaches bug reports as mojibake (#13572).
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                };
                psi.ArgumentList.Add("-m");
                psi.ArgumentList.Add(modelPath);
                psi.ArgumentList.Add("-V");
                psi.ArgumentList.Add(voicesPath);
                psi.ArgumentList.Add("--host");
                psi.ArgumentList.Add("127.0.0.1");
                psi.ArgumentList.Add("--port");
                psi.ArgumentList.Add(port.ToString());

                var process = Process.Start(psi)
                    ?? throw new InvalidOperationException("Failed to start kokoro-tts-server");

                _serverProcess = process;
                HookProcessExitOnce();
                Se.WriteToolsLog($"Kokoro TTS server starting - PID: {process.Id}, "
                    + $"Cmd: {exe} {string.Join(' ', psi.ArgumentList)}");

                var stderrBuffer = new StringBuilder();
                void CaptureStartupOutput(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data != null)
                    {
                        lock (stderrBuffer)
                        {
                            stderrBuffer.AppendLine(e.Data);
                        }
                    }
                }

                process.ErrorDataReceived += CaptureStartupOutput;
                process.OutputDataReceived += CaptureStartupOutput;
                process.BeginErrorReadLine();
                process.BeginOutputReadLine();

                var deadline = DateTime.UtcNow.AddSeconds(60);
                while (DateTime.UtcNow < deadline)
                {
                    ct.ThrowIfCancellationRequested();
                    if (process.HasExited)
                    {
                        var tail = SnapshotStderr(stderrBuffer);
                        // An empty tail plus a 0xC00000xx code means the loader killed it before main -
                        // NativeExitCodeHelper explains those instead of just printing the raw number.
                        var hint = NativeExitCodeHelper.GetHint(process.ExitCode, "Kokoro TTS", GetSetFolder());
                        throw new InvalidOperationException(
                            $"kokoro-tts-server exited during startup (code {NativeExitCodeHelper.Describe(process.ExitCode)})."
                            + (hint == null ? string.Empty : " " + hint)
                            + $" Output: {tail}");
                    }
                    if (await LocalServerHelper.ProbeHealthAsync(HttpClient, port, TimeSpan.FromSeconds(1), ct))
                    {
                        // Continue draining both pipes without retaining every subtitle in memory.
                        process.ErrorDataReceived -= CaptureStartupOutput;
                        process.OutputDataReceived -= CaptureStartupOutput;
                        _serverPort = port;
                        return $"http://127.0.0.1:{port}";
                    }
                    await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
                }

                var lastOutput = SnapshotStderr(stderrBuffer);
                throw new TimeoutException(
                    $"kokoro-tts-server did not report healthy within 60s. Last output: {lastOutput}");
            }
            catch
            {
                StopServerInternal();
                throw;
            }
            finally
            {
                ServerLock.Release();
            }
        }

        private static string SnapshotStderr(StringBuilder buffer)
        {
            lock (buffer)
            {
                var s = buffer.ToString().TrimEnd();
                return s.Length > 2000 ? s[^2000..] : s;
            }
        }

        private void HookProcessExitOnce()
        {
            if (_processExitHooked)
            {
                return;
            }
            _processExitHooked = true;
            AppDomain.CurrentDomain.ProcessExit += (_, _) => StopServerInternal();
        }

        private void StopServerInternal()
        {
            var p = _serverProcess;
            _serverProcess = null;
            _serverPort = 0;
            if (p == null)
            {
                return;
            }
            try
            {
                if (!p.HasExited)
                {
                    p.Kill(entireProcessTree: true);
                    p.WaitForExit(2000);
                }
            }
            catch
            {
                // best effort
            }
            finally
            {
                p.Dispose();
            }
        }
    }

    public bool ImportVoice(string fileName)
    {
        // Kokoro uses fixed pre-trained voice style vectors; voice cloning is not supported.
        return false;
    }
}
