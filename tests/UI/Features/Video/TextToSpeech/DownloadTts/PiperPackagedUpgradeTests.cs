using System.IO.Compression;
using System.Security.Cryptography;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.DownloadTts;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Voices;
using Nikse.SubtitleEdit.Logic.Compression;
using Nikse.SubtitleEdit.Logic.Download;

namespace UITests.Features.Video.TextToSpeech.DownloadTts;

public sealed class PiperPackagedUpgradeTests
{
    [Fact]
    public async Task WindowsPiperUpgrade_SpeaksFasihUsingExistingVoiceFiles()
    {
        var fixtureRoot = Environment.GetEnvironmentVariable("SE_PIPER_UPGRADE_TEST_FIXTURES");
        Assert.SkipUnless(OperatingSystem.IsWindows() && !string.IsNullOrWhiteSpace(fixtureRoot),
            "Requires the Windows Piper packaging job's archives and Fasih voice.");

        var folder = Piper.GetSetPiperFolder();
        Assert.Empty(Directory.EnumerateFileSystemEntries(folder));

        const string model = "ur_PK-fasih-medium.onnx";
        var voice = new Voice(new PiperVoice("fasih", "Urdu", "medium", model, model + ".json"));
        var piper = new Piper(null!);
        var unpacker = new ZipUnpacker();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try
        {
            using (var legacy = File.OpenRead(Path.Combine(fixtureRoot!, "smoke test é", "legacy.zip")))
            {
                unpacker.UnpackZipStream(legacy, folder, "piper", false, new List<string>(), null);
            }

            var paths = new[] { model, model + ".json" };
            foreach (var name in paths)
            {
                File.Copy(Path.Combine(fixtureRoot!, "smoke test é", "piper", name), Path.Combine(folder, name));
            }

            var originalHashes = paths.Select(name => Digest(Path.Combine(folder, name))).ToArray();
            Assert.Equal(DownloadHashManager.UpdateStatus.UpdateAvailable, Piper.GetEngineUpdateStatus());
            Assert.True(piper.IsVoiceInstalled(voice));

            var output = Directory.CreateDirectory(Path.Combine(folder, "voice output é")).FullName;
            const string text = "یہ ایک سادہ جملہ ہے۔";
            var before = await piper.Speak(text, output, voice, null, null, null, timeout.Token);
            Assert.True(before.Error);

            using (var upgrade = File.OpenRead(Path.Combine(fixtureRoot!, "piper-1.8.0-win-x64.zip")))
            {
                DownloadTtsViewModel.InstallPiper(unpacker, upgrade, folder);
            }

            Assert.Equal(originalHashes, paths.Select(name => Digest(Path.Combine(folder, name))).ToArray());
            Assert.Equal(Path.Combine(folder, Piper.EngineFolderName, Piper.ExecutableName), Piper.GetPiperExecutableFileName());
            var after = await piper.Speak(text, output, voice, null, null, null, timeout.Token);
            Assert.False(after.Error);
            using var wav = new BinaryReader(File.OpenRead(after.FileName));
            Assert.Equal("RIFF", new string(wav.ReadChars(4)));
            Assert.True(wav.BaseStream.Length > 22050);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string Digest(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }
}
