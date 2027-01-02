using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.UiLogic;

namespace UITests.Logic.Download;

/// <summary>
/// Faster-Whisper-XXL, whisper-ctranslate2 and Const-me Whisper wrote no .installed.sha256
/// sidecar and had no hashes on file, so however well the install went the engine-settings
/// dialog had nothing to identify it by and reported every one of them as an unrecognized
/// build - which reads as a failed install (issue #14057). These tests pin the install record:
/// the key each engine resolves to on the platform it can be downloaded for, the hash of the
/// archive that key is pinned to, and the file-based sidecar write Faster-Whisper-XXL needs
/// because its archive is streamed to disk rather than to memory.
/// </summary>
public class SpeechToTextInstallRecordTests
{
    // SHA-256 of the archives WhisperDownloadService.cs is pinned to.
    private const string PurfviewWindows = "237dee23939cdabfc96ef859fc5e584b842c3a5557e0d2ca744e1f87c14c5844";
    private const string PurfviewLinux = "510ee48ed73a7d4779fa8a7531437513ae109a76d934e983cbdaea3fc248c4f4";
    private const string CTranslate2Windows = "a076c16b184ee1a8b8c87e7765db77d345a30c504a8e98c77b2cf5b069562ccb";
    private const string CTranslate2MacArm64 = "f1c67d47be9216e9998df53d32a59fdaa0310f3e576fa4d9135aa1d579a71f86";
    private const string CTranslate2LinuxX64 = "02c6c1b738a10b8f72fbd581febbbc4f4e60abe96ad1fab76e1b432e2cce041b";
    private const string ConstMeWindows = "baa9b70c824e50fe91f1858006a24b870b7637135659f17fc42beb1af57bd447";
    private const string WhisperXWindows = "ec1d0e9eff0c2abfbb7331ee321618823b247190323d38aa577f228262c9254d";
    private const string WhisperXMacArm64 = "02b413559216fff54c810f971badc42f9891be18587ebb6ab70687ba0e391ca1";
    private const string WhisperXLinuxX64 = "c1606bf40acc058ec0b63f1e044e1a43b7a7b3ecb6f1f82634cce96340454a04";

    [Theory]
    [InlineData(DownloadHashManager.PurfviewFasterWhisperXxl.Windows, PurfviewWindows)]
    [InlineData(DownloadHashManager.PurfviewFasterWhisperXxl.Linux, PurfviewLinux)]
    [InlineData(DownloadHashManager.WhisperCTranslate2.Windows, CTranslate2Windows)]
    [InlineData(DownloadHashManager.WhisperCTranslate2.MacArm64, CTranslate2MacArm64)]
    [InlineData(DownloadHashManager.WhisperCTranslate2.LinuxX64, CTranslate2LinuxX64)]
    [InlineData(DownloadHashManager.WhisperConstMe.Windows, ConstMeWindows)]
    [InlineData(DownloadHashManager.WhisperX.Windows, WhisperXWindows)]
    [InlineData(DownloadHashManager.WhisperX.MacArm64, WhisperXMacArm64)]
    [InlineData(DownloadHashManager.WhisperX.LinuxX64, WhisperXLinuxX64)]
    public void GetStatus_PinnedArchive_IsUpToDate(string key, string hash)
    {
        // Index 0 of each list must be the archive the download URL currently points at,
        // or a fresh install reports "update available" for the build it just downloaded.
        Assert.Equal(DownloadHashManager.UpdateStatus.UpToDate, DownloadHashManager.GetStatus(key, hash));
    }

    [Theory]
    [InlineData(DownloadHashManager.WhisperX.Windows, "439776243a3040693e9a2767a3efb4b8dd7549244bb6695ce0ef7209e5456bf3")]
    [InlineData(DownloadHashManager.WhisperX.MacArm64, "89ff2f2dd120c8a2ab51c21e6be34a16c954965d4646ecdff77d0911ac6a2c27")]
    [InlineData(DownloadHashManager.WhisperX.LinuxX64, "46070b23bfa7c152c259264ac2a135406b4462b2b979ea126510a9c6f44f80e2")]
    [InlineData(DownloadHashManager.WhisperX.Windows, "43c83f731389f1d84fd1f03e311c9a1a7ed8f08b1fa295a1264570ef41db2ccd")]
    [InlineData(DownloadHashManager.WhisperX.MacArm64, "bd8b18786896f1cd0e3bff3cce9ca55017eced8a4e3b540ec38e73d340fb3b9c")]
    [InlineData(DownloadHashManager.WhisperX.LinuxX64, "31d90c9ca7c465eea831507d8aa675a8a412fc209c96c1f95fb3284e271b38fe")]
    [InlineData(DownloadHashManager.WhisperX.LinuxX64, "1ef965a48910a6e0a921cf1a442c04914eb73e9dc34b771ce90b262959a5f5a9")] // 103, Flatpak FFmpeg conflict (#18360)
    public void GetStatus_OlderWhisperXArchive_IsUpdateAvailable(string key, string hash)
    {
        // whisperx-standalone-101 ignored SE's PYTHON* variables, so its output only arrived
        // once transcription was over and a long run looked hung (#15096); 102 still told every
        // user to run a Lightning checkpoint upgrade command they cannot run (#15170). The
        // update prompt in the speech-to-text window only fires if those installs stay
        // recognized as older.
        Assert.Equal(DownloadHashManager.UpdateStatus.UpdateAvailable, DownloadHashManager.GetStatus(key, hash));
    }

    [Fact]
    public void ResolvePurfviewFasterWhisperXxlKey_MatchesDownloadablePlatforms()
    {
        var key = DownloadHashManager.ResolvePurfviewFasterWhisperXxlKey();

        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(DownloadHashManager.PurfviewFasterWhisperXxl.Windows, key);
        }
        else if (OperatingSystem.IsLinux() && !IsArm64)
        {
            Assert.Equal(DownloadHashManager.PurfviewFasterWhisperXxl.Linux, key);
        }
        else
        {
            // macOS and Linux ARM64 have no Faster-Whisper-XXL build to download.
            Assert.Null(key);
        }
    }

    [Fact]
    public void ResolveWhisperCTranslate2Key_MatchesDownloadablePlatforms()
    {
        var key = DownloadHashManager.ResolveWhisperCTranslate2Key();

        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(DownloadHashManager.WhisperCTranslate2.Windows, key);
        }
        else if (OperatingSystem.IsMacOS() && IsArm64)
        {
            Assert.Equal(DownloadHashManager.WhisperCTranslate2.MacArm64, key);
        }
        else if (OperatingSystem.IsLinux() && !IsArm64)
        {
            Assert.Equal(DownloadHashManager.WhisperCTranslate2.LinuxX64, key);
        }
        else
        {
            Assert.Null(key);
        }
    }

    [Fact]
    public void ResolveWhisperConstMeKey_IsWindowsOnly()
    {
        Assert.Equal(
            OperatingSystem.IsWindows() ? DownloadHashManager.WhisperConstMe.Windows : null,
            DownloadHashManager.ResolveWhisperConstMeKey());
    }

    [Fact]
    public void ResolveWhisperXKey_MatchesDownloadablePlatforms()
    {
        var key = DownloadHashManager.ResolveWhisperXKey();

        if (OperatingSystem.IsWindows() && !IsArm64)
        {
            Assert.Equal(DownloadHashManager.WhisperX.Windows, key);
        }
        else if (OperatingSystem.IsMacOS() && IsArm64)
        {
            Assert.Equal(DownloadHashManager.WhisperX.MacArm64, key);
        }
        else if (OperatingSystem.IsLinux() && !IsArm64)
        {
            Assert.Equal(DownloadHashManager.WhisperX.LinuxX64, key);
        }
        else
        {
            // Windows ARM64, macOS x64 and Linux ARM64 have no WhisperX standalone build.
            Assert.Null(key);
        }
    }

    [Fact]
    public void EveryEngineKey_HasAtLeastOneKnownHash()
    {
        // A key with no hashes behind it resolves fine and still leaves the install
        // unidentifiable - exactly the state #14057 was about.
        foreach (var key in new[]
                 {
                     DownloadHashManager.PurfviewFasterWhisperXxl.Windows,
                     DownloadHashManager.PurfviewFasterWhisperXxl.Linux,
                     DownloadHashManager.WhisperCTranslate2.Windows,
                     DownloadHashManager.WhisperCTranslate2.MacArm64,
                     DownloadHashManager.WhisperCTranslate2.LinuxX64,
                     DownloadHashManager.WhisperConstMe.Windows,
                     DownloadHashManager.WhisperX.Windows,
                     DownloadHashManager.WhisperX.MacArm64,
                     DownloadHashManager.WhisperX.LinuxX64,
                 })
        {
            Assert.NotEmpty(DownloadHashManager.GetKnownHashes(key));
        }
    }

    [Fact]
    public void WriteSidecar_FromArchiveFile_RecordsKeyAndArchiveHash()
    {
        var folder = MakeTempFolder();
        try
        {
            var archive = Path.Combine(folder, "engine.7z");
            File.WriteAllText(archive, "not really a 7-zip archive");
            var expectedHash = Sha256Util.ComputeSha256(archive);

            DownloadHashManager.WriteSidecar(folder, DownloadHashManager.PurfviewFasterWhisperXxl.Windows, archive);

            var sidecar = DownloadHashManager.TryReadSidecar(folder);
            Assert.NotNull(sidecar);
            Assert.Equal(DownloadHashManager.PurfviewFasterWhisperXxl.Windows, sidecar!.Value.Key);
            Assert.Equal(expectedHash, sidecar.Value.Hash);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void WriteSidecar_FromArchiveFile_KnownHashReadsAsUpToDate()
    {
        // The whole point of the sidecar: it survives the archive being deleted after unpacking,
        // and the engine-settings dialog reads the status straight back out of it.
        var folder = MakeTempFolder();
        try
        {
            var archive = Path.Combine(folder, "engine.zip");
            File.WriteAllText(archive, "cli.zip stand-in");
            File.WriteAllText(
                Path.Combine(folder, ".installed.sha256"),
                DownloadHashManager.WhisperConstMe.Windows + Environment.NewLine + ConstMeWindows);

            Assert.Equal(DownloadHashManager.UpdateStatus.UpToDate, DownloadHashManager.GetSidecarStatus(folder));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void WriteSidecar_MissingArchiveOrNoKey_WritesNothing()
    {
        var folder = MakeTempFolder();
        try
        {
            DownloadHashManager.WriteSidecar(folder, DownloadHashManager.PurfviewFasterWhisperXxl.Windows,
                Path.Combine(folder, "does-not-exist.7z"));
            Assert.Null(DownloadHashManager.TryReadSidecar(folder));

            var archive = Path.Combine(folder, "engine.7z");
            File.WriteAllText(archive, "x");
            DownloadHashManager.WriteSidecar(folder, null, archive);
            Assert.Null(DownloadHashManager.TryReadSidecar(folder));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static bool IsArm64 =>
        System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture ==
        System.Runtime.InteropServices.Architecture.Arm64;

    private static string MakeTempFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "se-install-record-" + Path.GetRandomFileName());
        Directory.CreateDirectory(folder);
        return folder;
    }
}
