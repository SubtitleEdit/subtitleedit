using System;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.UiLogic;

namespace Nikse.SubtitleEdit.Logic.Download;

public interface ILlamaCppDownloadService
{
    Task DownloadEngine(Stream stream, string variant, IProgress<float>? progress, CancellationToken cancellationToken);
    Task DownloadCudaRuntime(Stream stream, string variant, IProgress<float>? progress, CancellationToken cancellationToken);
    Task DownloadModel(string url, string destinationFileName, IProgress<float>? progress, CancellationToken cancellationToken);
}

public class LlamaCppDownloadService(HttpClient httpClient) : ILlamaCppDownloadService
{
    public const string ReleaseTag = "b13580";

    // b13171 is the last release with an Intel Mac archive.
    public static readonly string PlatformReleaseTag =
        OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.X64
            ? "b13171"
            : ReleaseTag;

    private static readonly string BaseUrl = "https://github.com/ggml-org/llama.cpp/releases/download/" + PlatformReleaseTag + "/";
    private static readonly string EngineUrlPrefix = BaseUrl + "llama-" + PlatformReleaseTag;

    public const string VariantCpu = "cpu";
    public const string VariantVulkan = "vulkan";

    /// <summary>The CUDA 12.4 build - works with most current NVIDIA drivers.</summary>
    public const string VariantCuda = "cuda";

    /// <summary>The CUDA 13.5 build - for driver stacks built for CUDA 13.</summary>
    public const string VariantCuda13 = "cuda13";

    public async Task DownloadEngine(Stream stream, string variant, IProgress<float>? progress, CancellationToken cancellationToken)
    {
        await DownloadHelper.DownloadFileAsync(httpClient, GetEngineUrl(variant), stream, progress, cancellationToken);
        await VerifyArchive(stream, DownloadHashManager.ResolveLlamaCppKey(variant), "engine", cancellationToken);
    }

    // Compares the downloaded bytes against the known SHA-256 for this key and throws on mismatch
    // so the caller's IsFaulted branch surfaces "Download failed" instead of silently unpacking a
    // truncated or tampered file. Mirrors Qwen3TtsCppDownloadService.VerifyArchive.
    private static async Task VerifyArchive(Stream stream, string? key, string label, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(key) || stream.Length == 0)
        {
            return;
        }

        var expected = DownloadHashManager.GetLatestKnownHash(key);
        if (string.IsNullOrEmpty(expected))
        {
            return;
        }

        stream.Position = 0;
        var actual = await Sha256Util.ComputeSha256Async(stream, cancellationToken);
        stream.Position = 0;

        if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException(
                $"llama.cpp {label} download failed integrity check (expected SHA-256 {expected}, got {actual}).");
        }
    }

    public async Task DownloadCudaRuntime(Stream stream, string variant, IProgress<float>? progress, CancellationToken cancellationToken)
    {
        // The two CUDA builds need different redistributables (cudart64_12.dll vs cudart64_13.dll),
        // so the runtime archive has to follow whichever engine variant was picked.
        var isCuda13 = variant == VariantCuda13;
        var url = BaseUrl + (isCuda13 ? "cudart-llama-bin-win-cuda-13.5-x64.zip" : "cudart-llama-bin-win-cuda-12.4-x64.zip");
        var key = isCuda13 ? DownloadHashManager.LlamaCpp.WindowsCuda13Runtime : DownloadHashManager.LlamaCpp.WindowsCudaRuntime;

        await DownloadHelper.DownloadFileAsync(httpClient, url, stream, progress, cancellationToken);
        await VerifyArchive(stream, key, "CUDA runtime", cancellationToken);
    }

    public async Task DownloadModel(string url, string destinationFileName, IProgress<float>? progress, CancellationToken cancellationToken)
    {
        await DownloadHelper.DownloadFileAsync(httpClient, url, destinationFileName, progress, cancellationToken);
    }

    /// <summary>
    /// All builds unpack into one folder and unpacking only overwrites, so the GPU backend of a
    /// previous build would survive a switch - ggml would keep loading it, and the variant detection
    /// would keep reporting it. Removes the files that <paramref name="variant"/> does not ship.
    /// </summary>
    public static void DeleteOtherBuildFiles(string folder, string variant)
    {
        var isCuda = variant == VariantCuda || variant == VariantCuda13;
        var staleFiles = new (string FileName, bool IsStale)[]
        {
            ("ggml-vulkan.dll", variant != VariantVulkan),
            ("libggml-vulkan.so", variant != VariantVulkan),
            ("ggml-cuda.dll", !isCuda),
            ("cudart64_12.dll", variant != VariantCuda),
            ("cudart64_13.dll", variant != VariantCuda13),
        };

        foreach (var (fileName, isStale) in staleFiles)
        {
            var path = Path.Combine(folder, fileName);
            if (isStale && File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>
    /// True when the given variant ships its GPU runtime DLLs in a separate archive (Windows CUDA build).
    /// </summary>
    public static bool VariantNeedsCudaRuntime(string variant)
    {
        return OperatingSystem.IsWindows() && (variant == VariantCuda || variant == VariantCuda13);
    }

    private static string GetEngineUrl(string variant)
    {
        if (OperatingSystem.IsWindows())
        {
            return variant switch
            {
                VariantCuda => EngineUrlPrefix + "-bin-win-cuda-12.4-x64.zip",
                VariantCuda13 => EngineUrlPrefix + "-bin-win-cuda-13.5-x64.zip",
                VariantVulkan => EngineUrlPrefix + "-bin-win-vulkan-x64.zip",
                _ => EngineUrlPrefix + "-bin-win-cpu-x64.zip",
            };
        }

        if (OperatingSystem.IsLinux())
        {
            if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            {
                if (variant == VariantCuda)
                {
                    throw new PlatformNotSupportedException("llama.cpp CUDA build is not available for Linux ARM64.");
                }

                return variant == VariantVulkan
                    ? EngineUrlPrefix + "-bin-ubuntu-vulkan-arm64.tar.gz"
                    : EngineUrlPrefix + "-bin-ubuntu-arm64.tar.gz";
            }

            return variant == VariantVulkan
                ? EngineUrlPrefix + "-bin-ubuntu-vulkan-x64.tar.gz"
                : EngineUrlPrefix + "-bin-ubuntu-x64.tar.gz";
        }

        if (OperatingSystem.IsMacOS())
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64
                ? EngineUrlPrefix + "-bin-macos-arm64.tar.gz"
                : EngineUrlPrefix + "-bin-macos-x64.tar.gz";
        }

        throw new PlatformNotSupportedException("llama.cpp download is not supported on this platform.");
    }
}
