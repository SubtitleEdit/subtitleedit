using Nikse.SubtitleEdit.Logic.LlamaCpp;
using static Nikse.SubtitleEdit.Logic.Download.DownloadHashManager;

namespace UITests.Logic.Download;

public class LlamaCppUpdateStatusTests
{
    [Theory]
    [InlineData(LlamaCpp.MacOsArm64Executable, LlamaCpp.MacOsArm64, "3eca6041c3a4e1a42c56136c34b88c55f5dc52028b8947f3e688548de1d7b1c9")]
    [InlineData(LlamaCpp.MacOsX64Executable, LlamaCpp.MacOsX64, "3c8fd1a9910907f13bb47481499222bad2ad47d23772347cb1c16663ace83a0f")]
    public void MacUpdateStatus_UsesMatchingArchiveWhenLauncherIsUnchanged(string exeKey, string archiveKey, string oldHash)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var exe = Path.Combine(folder.FullName, "llama-server");
            var sidecar = Path.Combine(folder.FullName, ".installed.sha256");
            UpdateStatus Status() => LlamaCppUpdateStatus.GetEngineUpdateStatus(exe, exeKey);

            File.WriteAllText(exe, "unchanged launcher");
            Assert.Equal(UpdateStatus.Unknown, Status());
            File.WriteAllText(sidecar, $"{archiveKey}\n{oldHash}");
            Assert.Equal(UpdateStatus.UpdateAvailable, Status());
            File.WriteAllText(sidecar, $"{archiveKey}\n{GetLatestKnownHash(archiveKey)}");
            Assert.Equal(UpdateStatus.UpToDate, Status());
            File.WriteAllText(sidecar, $"{LlamaCpp.WindowsCpu}\n{GetLatestKnownHash(LlamaCpp.WindowsCpu)}");
            Assert.Equal(UpdateStatus.Unknown, Status());
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
