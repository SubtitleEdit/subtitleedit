using System;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.UiLogic;

namespace Nikse.SubtitleEdit.Logic.Download;

public interface IKokoroTtsCppDownloadService
{
    Task DownloadEngine(Stream stream, IProgress<float>? progress, CancellationToken cancellationToken);
    Task DownloadModels(string modelsFolder, IProgress<float>? progress, Action<string>? titleProgress, CancellationToken cancellationToken);
}

public class KokoroTtsCppDownloadService : IKokoroTtsCppDownloadService
{
    private readonly HttpClient _httpClient;

    // kokoro.cpp release pin. Bump in lockstep with the hashes in
    // DownloadHashManager.KokoroTtsCpp (each new release: prepend the new SHA-256 at index 0).
    public const string ReleaseTag = "v0.1.3";
    private const string ReleaseUrlBase = "https://github.com/niksedk/kokoro.cpp/releases/download/" + ReleaseTag + "/";

    private const string WindowsUrl  = ReleaseUrlBase + "kokoro-tts-server-" + ReleaseTag + "-windows-x64.zip";
    private const string MacUrl      = ReleaseUrlBase + "kokoro-tts-server-" + ReleaseTag + "-macos-arm64.zip";
    private const string LinuxUrl    = ReleaseUrlBase + "kokoro-tts-server-" + ReleaseTag + "-linux-x64.zip";
    private const string LinuxArmUrl = ReleaseUrlBase + "kokoro-tts-server-" + ReleaseTag + "-linux-arm64.zip";

    public KokoroTtsCppDownloadService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task DownloadEngine(Stream stream, IProgress<float>? progress, CancellationToken cancellationToken)
    {
        await DownloadHelper.DownloadFileAsync(_httpClient, GetUrl(), stream, progress, cancellationToken);
        await VerifyArchive(stream, DownloadHashManager.ResolveKokoroTtsCppKey(), "engine", cancellationToken);
    }

    // Compares the downloaded bytes against the known SHA-256 for this key and throws on mismatch
    // so the caller's IsFaulted branch surfaces "Download failed" instead of silently unpacking a
    // truncated or tampered file. Mirrors OmniVoiceDownloadService.VerifyArchive.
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
                $"Kokoro TTS {label} download failed integrity check (expected SHA-256 {expected}, got {actual}).");
        }
    }

    public async Task DownloadModels(string modelsFolder, IProgress<float>? progress, Action<string>? titleProgress, CancellationToken cancellationToken)
    {
        var missing = KokoroModels.Missing(modelsFolder);
        for (var i = 0; i < missing.Length; i++)
        {
            var asset = missing[i];
            titleProgress?.Invoke($"Downloading Kokoro TTS models ({i + 1}/{missing.Length}): {asset.FileName}");
            await DownloadAsset(asset, modelsFolder, progress, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task DownloadAsset(KokoroModels.Asset asset, string folder, IProgress<float>? progress, CancellationToken token)
    {
        var temp = Path.Combine(folder, Path.GetRandomFileName());
        var converted = temp + ".converted";
        try
        {
            await DownloadHelper.DownloadFileAsync(_httpClient, asset.BaseUrl + asset.FileName, temp, progress, token).ConfigureAwait(false);
            await using (var input = File.OpenRead(temp))
            {
                var hash = await Sha256Util.ComputeSha256Async(input, token).ConfigureAwait(false);
                if (!string.Equals(hash, asset.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"Kokoro TTS integrity check failed for {asset.FileName}.");
                }

                if (asset.ConvertedSize is long size)
                {
                    input.Position = 0;
                    using var output = File.Create(converted);
                    KokoroModels.ConvertVoices(input, output, token);
                    if (output.Length != size)
                    {
                        throw new InvalidDataException($"Unexpected converted size for {asset.FileName}.");
                    }
                }
            }

            token.ThrowIfCancellationRequested();
            File.Move(asset.ConvertedSize.HasValue ? converted : temp, Path.Combine(folder, asset.FileName), overwrite: true);
        }
        finally
        {
            File.Delete(temp);
            File.Delete(converted);
        }
    }

    private static string GetUrl()
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsUrl;
        }

        if (OperatingSystem.IsLinux())
        {
            return RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? LinuxArmUrl : LinuxUrl;
        }

        if (OperatingSystem.IsMacOS())
        {
            return MacUrl;
        }

        throw new PlatformNotSupportedException();
    }
}
