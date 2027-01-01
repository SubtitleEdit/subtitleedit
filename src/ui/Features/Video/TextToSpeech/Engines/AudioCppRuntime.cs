using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;

/// <summary>
/// The pieces of the audio.cpp install shared by every engine that runs on it (IndexTTS 2.5,
/// Higgs Audio v3, Fish Audio S2 Pro, FireRedTTS3): one binaries folder, one server executable, and one
/// backend marker. The binaries are downloaded once and reused by all of them; each engine
/// still runs its own server process on its own loopback port with its own model.
/// </summary>
public static class AudioCppRuntime
{
    /// <summary>
    /// Base URL of the audio-cpp/audio.cpp-gguf HuggingFace repo, pinned to a commit. Model
    /// downloads are checked against fixed SHA-256 hashes and byte sizes, so resolving from
    /// <c>main</c> broke every download the moment upstream re-uploaded a file (#16326: the
    /// 2026-10-19 "Refresh embedded GGUF specs for v0.9.2" commit). Bump it together with
    /// the hashes in DownloadHashManager and the sizes in each engine.
    /// </summary>
    public const string ModelRepoBaseUrl = "https://huggingface.co/audio-cpp/audio.cpp-gguf/resolve/6f45df32f8fb283e4cfce3d3e1cb7688986fcbe6/";

    /// <summary>
    /// Where the audio.cpp binaries live: <c>&lt;data&gt;/audio.cpp/</c>, a top-level folder like
    /// CrispASR and llama.cpp — audio.cpp is a whole runtime rather than one model's engine.
    /// </summary>
    public static string GetSetEngineFolder()
    {
        var folder = Se.AudioCppFolder;
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
        }

        return folder;
    }

    public static string GetServerExecutable() =>
        Path.Combine(GetSetEngineFolder(), OperatingSystem.IsWindows() ? "audiocpp_server.exe" : "audiocpp_server");

    /// <summary>
    /// Identity of the server binary on disk (size + last write), or empty when it is missing.
    /// The engines record it when they launch a server and restart when it changes: an engine
    /// update extracts a new binary while the old process keeps running, and reusing that
    /// process means the new build (and any family it adds) is never actually used.
    /// </summary>
    public static string GetServerExecutableStamp(string? executable = null)
    {
        try
        {
            var fi = new FileInfo(executable ?? GetServerExecutable());
            return fi.Exists ? $"{fi.Length}:{fi.LastWriteTimeUtc.Ticks}" : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Model families compiled into the installed runtime, read from the <c>models</c> line of
    /// the <c>BUILD-INFO.txt</c> our support-files workflow puts at the archive root
    /// (<c>models      : index_tts2,higgs_audio_tts,fish_audio,fireredtts3</c>). Null when the
    /// file is missing or has no such line — every archive we have shipped carries it, so that
    /// means a hand-installed build we know nothing about.
    /// </summary>
    public static IReadOnlyCollection<string>? GetBuiltModelFamilies()
    {
        var buildInfo = ReadBuildInfo();
        return buildInfo == null ? null : ParseBuiltModelFamilies(buildInfo);
    }

    private static string? ReadBuildInfo()
    {
        try
        {
            var buildInfo = Path.Combine(GetSetEngineFolder(), "BUILD-INFO.txt");
            return File.Exists(buildInfo) ? File.ReadAllText(buildInfo) : null;
        }
        catch
        {
            return null;
        }
    }

    public static IReadOnlyCollection<string>? ParseBuiltModelFamilies(string buildInfoText) =>
        ReadBuildInfoValue(buildInfoText, "models")?
            .Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToArray();

    /// <summary>Value of a <c>name : value</c> line in BUILD-INFO.txt, or null without one.</summary>
    private static string? ReadBuildInfoValue(string buildInfoText, string name)
    {
        foreach (var rawLine in buildInfoText.Split('\n'))
        {
            var line = rawLine.Trim();
            var colon = line.IndexOf(':');
            if (colon > 0 && line[..colon].Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return line[(colon + 1)..].Trim();
            }
        }

        return null;
    }

    /// <summary>
    /// Between our last build with the speaker encoder bug (2026-11-15, audio.cpp v0.9.5) and the
    /// first one without it (2026-11-21, v0.9.6).
    /// </summary>
    private static readonly DateTimeOffset SpeakerEncoderReuseFixed = new(2026, 11, 20, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Whether the installed runtime computes a wrong speaker embedding when it reuses its CAMPPlus
    /// graph - see <see cref="HasSpeakerEncoderReuseBug(string)"/>.
    /// </summary>
    public static bool HasSpeakerEncoderReuseBug() =>
        ReadBuildInfo() is { } buildInfo && HasSpeakerEncoderReuseBug(buildInfo);

    /// <summary>
    /// audio.cpp before v0.9.6 wrote the constants of the CAMPPlus speaker encoder graph once, into
    /// memory the graph then used as scratch. A new reference with the same frame count as the
    /// previous one reuses the graph, so its embedding came out as garbage (norm 168 instead of
    /// 22), and stayed in the reference cache for later requests with that voice. Fixed upstream in
    /// https://github.com/0xShug0/audio.cpp/pull/1284. A build without a readable date is trusted,
    /// like in <see cref="SupportsFamily"/>.
    /// </summary>
    public static bool HasSpeakerEncoderReuseBug(string buildInfoText)
    {
        // "2026-10-04T07:55:04Z by Build audio.cpp IndexTTS release archives"
        var built = ReadBuildInfoValue(buildInfoText, "built")?.Split(' ')[0];
        return DateTimeOffset.TryParse(built, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
               && date < SpeakerEncoderReuseFixed;
    }

    /// <summary>
    /// Whether the installed runtime was built with <paramref name="family"/> (an engine's
    /// <c>FamilyName</c>). The binary is shared by every audio.cpp engine, so a user who
    /// downloaded it for IndexTTS 2.5 in August has one that rejects every family added since
    /// ("unsupported model family hint") until it is re-downloaded — the installer uses this to
    /// ask for that update instead of failing at synthesis time. An unknown build (no
    /// BUILD-INFO.txt) is trusted rather than nagged about.
    /// </summary>
    public static bool SupportsFamily(string family)
    {
        var families = GetBuiltModelFamilies();
        return families == null || families.Contains(family, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// ggml backend the installed archive was built for, stored at install time. The setting
    /// keeps its historical IndexTts25-prefixed name — it predates the runtime being shared —
    /// and renaming it would throw away every existing user's stored backend choice.
    /// </summary>
    public static string GetBackend()
    {
        var saved = Se.Settings.Video.TextToSpeech.IndexTts25AudioCppBackend;
        if (!string.IsNullOrEmpty(saved))
        {
            return saved;
        }

        return OperatingSystem.IsMacOS() ? "metal" : "cpu";
    }

    /// <summary>
    /// Turns the exit codes that mean "this build cannot run on this machine" into an
    /// actionable message, since the process dies in the loader before it can print anything
    /// useful of its own:
    ///  - Windows 0xC0000135 / -1073741515 (STATUS_DLL_NOT_FOUND): a GPU build without its
    ///    runtime. The Vulkan binaries import vulkan-1.dll (from the GPU driver) at load time.
    ///  - Linux 127: the dynamic loader could not find a shared library. The Linux CUDA
    ///    archive does NOT bundle libcudart.so.12 / libcublas.so.12 the way the Windows CUDA
    ///    zip bundles its DLLs, so it needs a system CUDA 12 runtime.
    /// </summary>
    public static string DescribeStartupExit(int exitCode, string backend) => exitCode switch
    {
        -1073741515 => $"The {backend} build could not load its GPU runtime library. "
            + "Re-download the engine and pick the CPU variant.",
        -1073741795 => "The CPU build uses instructions this processor does not have.",
        127 when string.Equals(backend, "cuda", StringComparison.OrdinalIgnoreCase) =>
            "The Linux CUDA build needs the CUDA 12 runtime (libcudart.so.12 and libcublas.so.12) "
            + "installed on this system. Install the CUDA 12 runtime, or re-download the engine "
            + "and pick the CPU or Vulkan variant.",
        127 => $"The {backend} build could not load a shared library it needs.",
        _ => string.Empty,
    };

    /// <summary>
    /// Version status of the shared audio.cpp binaries, from the hash sidecar beside the server.
    /// </summary>
    public static DownloadHashManager.UpdateStatus GetEngineUpdateStatus()
    {
        var exe = GetServerExecutable();
        if (!File.Exists(exe))
        {
            return DownloadHashManager.UpdateStatus.Unknown;
        }

        var folder = Path.GetDirectoryName(exe);
        return string.IsNullOrEmpty(folder)
            ? DownloadHashManager.UpdateStatus.Unknown
            : DownloadHashManager.GetSidecarStatus(folder);
    }

    /// <summary>
    /// True when the model file exists and, when its exact byte sizes on the HuggingFace repo are
    /// known, has one of them. A download that dies partway leaves a file the loader rejects with
    /// "GGUF tensor data range is out of bounds", so the size is checked before a server starts.
    /// </summary>
    public static bool IsValidModelFile(string path, long[]? expectedSizes)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        if (expectedSizes == null)
        {
            return true;
        }

        try
        {
            var info = new FileInfo(path);

            // FileInfo.Length reports the size of the *link* for a symlink, not of its target,
            // so a symlinked GGUF (a reasonable way to share a multi-GB model between apps or
            // put it on another disk) would look truncated — and the caller deletes files it
            // considers truncated. Resolve to the final target before measuring.
            var length = info.ResolveLinkTarget(returnFinalTarget: true) is FileInfo target
                ? target.Length
                : info.Length;

            return Array.IndexOf(expectedSizes, length) >= 0;
        }
        catch
        {
            return false;
        }
    }
}
