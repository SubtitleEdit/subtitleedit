using System;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Logic.Download;

public interface IQwen3AsrCppDownloadService
{
    Task DownloadEngine(Stream stream, IProgress<float>? progress, CancellationToken cancellationToken, bool useVulkan = false);
}

public class Qwen3AsrCppDownloadService : IQwen3AsrCppDownloadService
{
    private readonly HttpClient _httpClient;

    // Built by https://github.com/niksedk/qwen3-asr.cpp (.github/workflows/release.yml) — these
    // are the binaries with the JSON word-truncation fix (issue #11717) plus the valid-JSON fix
    // for non-finite/oversized timestamps (issue #11375). v0.1.6 merged upstream (mixed-CJK
    // tokenization fix, multilingual alignment encoding, tokenizer-config GGUF vocab, thread-
    // count propagation). v0.1.7 fixes the Vulkan (discrete GPU) crash where the engine produced
    // no output JSON — weights are now uploaded to a device-local buffer instead of wrapped from
    // an unreadable host pointer (issue #12815) — and bumps the ggml backend to 0.17.0. v0.1.8
    // fixes invalid JSON output ("start": 1,840) on Windows with comma-decimal regional formats
    // (French, German, ...): the v0.1.6 UTF-8 console setup let the user's LC_NUMERIC leak into
    // the JSON timestamp formatting. v0.1.9 fixes the mel filterbank (HTK scale → Slaney scale as
    // in the Whisper feature extractor): the log-mel input was off by up to 1.6, which made the
    // model mis-detect languages on short clips and cost ~9 WER points versus transformers; it
    // also pads the trailing conv chunk like the reference and forces the language from the
    // prompt when -l is given. v0.1.10 adds beam search (--beam-size); SE passes --beam-size 3,
    // which took a Danish fine-tune from 25.2 to about 23 WER at roughly 2x decode time. v0.1.11
    // fixes the instant SIGILL (exit code 132) on Linux (#16593): v0.1.10's Linux packages were
    // built for the CI runner's CPU (AVX-512 on x64, SVE on arm64); Windows and Linux now ship one
    // ggml CPU module per instruction set and pick the best at run time. It also replaces the
    // Windows/Linux mel spectrogram's direct DFT with a threaded FFT (~4 min saved per hour of
    // audio) and bumps ggml to 0.28.0. v0.1.12 updates ggml to 1.3.0 and rejects incompatible
    // encoder weights before transcription.
    // CPU for every platform, plus Vulkan (GPU) for win64 and linux-x64. When bumping: also prepend the new archive + executable hashes in
    // DownloadHashManager (Qwen3AsrCpp keys) so the update prompt fires for old installs.
    private const string ReleaseUrlBase = "https://github.com/niksedk/qwen3-asr.cpp/releases/download/v0.1.12/";
    private const string WindowsUrl = ReleaseUrlBase + "qwen3-asr-cpp-win64.zip";
    private const string WindowsVulkanUrl = ReleaseUrlBase + "qwen3-asr-cpp-win64-vulkan.zip";
    private const string MacArmUrl = ReleaseUrlBase + "qwen3-asr-cpp-mac.zip";
    private const string MacX64Url = ReleaseUrlBase + "qwen3-asr-cpp-mac-x64.zip";
    private const string LinuxUrl = ReleaseUrlBase + "qwen3-asr-cpp-linux.zip";
    private const string LinuxVulkanUrl = ReleaseUrlBase + "qwen3-asr-cpp-linux-vulkan.zip";
    private const string LinuxArm64Url = ReleaseUrlBase + "qwen3-asr-cpp-linux-arm64.zip";

    public Qwen3AsrCppDownloadService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    /// <summary>
    /// True when a Vulkan (GPU) build exists for the current platform — win64 and linux-x64.
    /// Used to decide whether to offer the user a CPU/GPU choice before downloading.
    /// </summary>
    public static bool IsVulkanBuildAvailable()
    {
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
        {
            return false;
        }

        return OperatingSystem.IsWindows() || OperatingSystem.IsLinux();
    }

    public async Task DownloadEngine(Stream stream, IProgress<float>? progress, CancellationToken cancellationToken, bool useVulkan = false)
    {
        await DownloadHelper.DownloadFileAsync(_httpClient, GetUrl(useVulkan), stream, progress, cancellationToken);
    }

    private static string GetUrl(bool useVulkan)
    {
        if (OperatingSystem.IsWindows())
        {
            return useVulkan ? WindowsVulkanUrl : WindowsUrl;
        }

        if (OperatingSystem.IsLinux())
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            {
                return LinuxArm64Url; // no Vulkan build for ARM64
            }

            return useVulkan ? LinuxVulkanUrl : LinuxUrl;
        }

        if (OperatingSystem.IsMacOS())
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? MacArmUrl : MacX64Url;
        }

        throw new PlatformNotSupportedException();
    }
}
