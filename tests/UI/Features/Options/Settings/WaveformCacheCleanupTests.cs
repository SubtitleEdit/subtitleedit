using Nikse.SubtitleEdit.Features.Options.Settings;

namespace UITests.Features.Options.Settings;

public class WaveformCacheCleanupTests
{
    [Fact]
    public void DeleteCache_RemovesNestedSpectrogramsAndTemporaryFilesOnlyInScope()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var waves = root.CreateSubdirectory("waves");
            var spectra = root.CreateSubdirectory("spectra");
            var nested = spectra.CreateSubdirectory("nested");
            var keep = waves.CreateSubdirectory("nested");
            string[] cache =
            [
                Path.Combine(waves.FullName, "track.wav"),
                Path.Combine(waves.FullName, "track.wav.tmp"),
                Path.Combine(spectra.FullName, "track.spectrogram"),
                Path.Combine(nested.FullName, "track.spectrogram"),
                Path.Combine(nested.FullName, "track.spectrogram.tmp"),
            ];
            string[] unrelated =
            [
                Path.Combine(keep.FullName, "audio.wav"),
                Path.Combine(nested.FullName, "notes.tmp"),
                Path.Combine(spectra.FullName, "track.spectrogram.bak"),
            ];
            foreach (var path in cache.Concat(unrelated))
            {
                File.WriteAllText(path, "test");
            }

            SettingsViewModel.DeleteWaveformAndSpectrogramFiles(waves.FullName, spectra.FullName);

            Assert.All(cache, path => Assert.False(File.Exists(path), path));
            Assert.All(unrelated, path => Assert.True(File.Exists(path), path));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
