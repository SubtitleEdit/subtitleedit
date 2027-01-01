using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using System;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Logic.Download;

public interface IPhononDownloadService
{
    Task Install(bool forceModel, IProgress<float> progress, Action<string> title, CancellationToken token);
}

public sealed class PhononDownloadService(HttpClient client) : IPhononDownloadService
{
    private const string ModelUrl = "https://huggingface.co/gradium/phonon-31m-en-audiocpp/resolve/55e1eabdb970e2bc5e8e5578f80798f0487ea5fa/";
    private const string Version = PhononAudioCpp.RuntimeVersion;
    private const string Release = $"https://github.com/0xShug0/audio.cpp/releases/download/{Version}/audio-{Version}-bin-";

    internal record Package(string Archive, string Backend, int SizeMb, string Hash)
    {
        // A data folder can be shared by different architectures, e.g. Rosetta and native macOS.
        internal string RuntimeDirectory => Version + "-" + Archive.Split('.')[0];
    }

    private static readonly Package? Current = FindPackage(
        OperatingSystem.IsMacOS() ? OSPlatform.OSX :
        OperatingSystem.IsWindows() ? OSPlatform.Windows :
        OperatingSystem.IsLinux() ? OSPlatform.Linux : default,
        RuntimeInformation.ProcessArchitecture);

    internal static bool IsSupported => Current != null;
    internal static Package Platform => Current ??
        throw new PlatformNotSupportedException("No Phonon audio.cpp package for this platform.");

    internal static Package? FindPackage(OSPlatform os, Architecture architecture) => architecture switch
    {
        Architecture.Arm64 when os == OSPlatform.OSX => new("macos-arm64-metal.tar.gz", "metal", 48,
            "090b762746f191343b185a98378f4c2c69d916f28d4a0cf5c943a90a6414fc9d"),
        Architecture.X64 when os == OSPlatform.OSX => new("macos-x64-cpu.tar.gz", "cpu", 51,
            "6db4eb65a52fe9aa7cf38e826befdc16e6743e977214ca8319013cc4b323a4f4"),
        Architecture.X64 when os == OSPlatform.Windows => new("windows-x64-cpu-portable.zip", "cpu", 43,
            "31a4b8efeeaedd77214d04f3b8e41374ff15028bcae4367d7847befac25b8bf4"),
        Architecture.X64 when os == OSPlatform.Linux => new("ubuntu-x64-cpu-portable.tar.gz", "cpu", 83,
            "b1ab60359ab20bfd9e0f7cbc2950405fbcdd878c81b8765e07fff6bba340dbaf"),
        Architecture.Arm64 when os == OSPlatform.Linux => new("ubuntu-arm64-cpu-portable.tar.gz", "cpu", 73,
            "3388a7813fa815331fa8990971f35399d0485384815afabf8d2c33f27b16ad22"),
        _ => null,
    };

    internal static int DownloadSizeMb =>
        (File.Exists(PhononAudioCpp.Executable) ? 0 : Platform.SizeMb) +
        (PhononAudioCpp.HasModelFiles(PhononAudioCpp.ModelFolder) ? 0 : 86);

    public async Task Install(bool forceModel, IProgress<float> progress, Action<string> title, CancellationToken token)
    {
        var package = Platform;
        var folder = PhononAudioCpp.Folder;
        Directory.CreateDirectory(folder);
        var staging = Directory.CreateDirectory(Path.Combine(folder, Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            if (!File.Exists(PhononAudioCpp.Executable))
            {
                title("audio.cpp " + Version);
                var archive = Path.Combine(staging, package.Archive);
                await DownloadVerified(Release + package.Archive, archive, package.Hash, progress, token);
                await Task.Run(() => ExtractRuntime(archive, staging, token), token);
            }

            if (forceModel || !PhononAudioCpp.HasModelFiles(PhononAudioCpp.ModelFolder))
            {
                title("Phonon 31M");
                var voice = Path.Combine(staging, PhononAudioCpp.VoiceFile);
                var model = Path.Combine(staging, PhononAudioCpp.ModelFile);
                await DownloadVerified(ModelUrl + PhononAudioCpp.VoiceFile, voice,
                    "f739e8c4c76ee7f92e7c94a82002748c8cd22e99582ac49f7b9b94cd63786e18", null, token);
                await DownloadVerified(ModelUrl + PhononAudioCpp.ModelFile, model,
                    "0545ad0c500015477b4fbef004810d8d1ba6aca5ccc7cbcde1dc9c7ba9556b05", progress, token);
                Directory.CreateDirectory(PhononAudioCpp.ModelFolder);
                File.Move(voice, Path.Combine(PhononAudioCpp.ModelFolder, PhononAudioCpp.VoiceFile), true);
                File.Move(model, Path.Combine(PhononAudioCpp.ModelFolder, PhononAudioCpp.ModelFile), true);
            }
        }
        finally
        {
            Directory.Delete(staging, true);
        }
    }

    private async Task DownloadVerified(string url, string path, string hash, IProgress<float>? progress, CancellationToken token)
    {
        await DownloadHelper.DownloadFileAsync(client, url, path, progress, token);
        await using var file = File.OpenRead(path);
        var actual = await SHA256.HashDataAsync(file, token);
        if (!actual.AsSpan().SequenceEqual(Convert.FromHexString(hash)))
        {
            throw new InvalidDataException($"SHA-256 mismatch for {Path.GetFileName(path)}");
        }
    }

    private static void ExtractRuntime(string archive, string staging, CancellationToken token)
    {
        var target = Directory.CreateDirectory(Path.Combine(staging, "runtime")).FullName;
        if (OperatingSystem.IsWindows())
        {
            ZipFile.ExtractToDirectory(archive, target);
        }
        else
        {
            using var stream = new GZipStream(File.OpenRead(archive), CompressionMode.Decompress);
            TarFile.ExtractToDirectory(stream, target, false);
        }

        token.ThrowIfCancellationRequested();
        var exe = Path.Combine(target, PhononAudioCpp.ServerFile);
        if (!File.Exists(exe))
        {
            throw new InvalidDataException("Missing audio.cpp server in the Phonon package.");
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(exe, File.GetUnixFileMode(exe) | UnixFileMode.UserExecute);
        }

        if (!Directory.Exists(PhononAudioCpp.RuntimeFolder))
        {
            Directory.Move(target, PhononAudioCpp.RuntimeFolder);
            return;
        }

        // Repair an incomplete install without deleting unrelated files. Publish the server last.
        foreach (var file in Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories))
        {
            if (file == exe)
            {
                continue;
            }

            var dest = Path.Combine(PhononAudioCpp.RuntimeFolder, Path.GetRelativePath(target, file));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Move(file, dest, true);
        }

        File.Move(exe, PhononAudioCpp.Executable, true);
    }
}
