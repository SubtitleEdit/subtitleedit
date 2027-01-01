using System.Text.Json;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.SpeakFromLine;

namespace UITests.Features.Video.TextToSpeech.Engines;

public class PhononAudioCppTests
{
    [Fact]
    public async Task CatalogOffersOneFixedEnglishVoiceForSpeechAndPlayback()
    {
        var engine = Assert.Single(TtsEngineCatalog.CreateAll(null!).OfType<PhononAudioCpp>());
        Assert.True(SpeakFromLineViewModel.IsFastEngine(engine));
        Assert.False(engine.HasLanguageParameter);
        Assert.True(engine.HasModel);
        Assert.Equal("English Q8", Assert.Single(await engine.GetModels()));
        Assert.False(engine.SupportsVoiceCloning);
        Assert.False(engine.SupportsPerLineVoiceCloning);
        Assert.DoesNotContain(TtsEngineCatalog.CreateVoiceCloningEngines(), e => e is PhononAudioCpp);
        var voice = Assert.Single(await engine.GetVoices(string.Empty));
        Assert.Equal("English - default", voice.Name);
        Assert.Empty(await engine.GetLanguages(voice, null));
    }

    [Theory]
    [InlineData("cpu")]
    [InlineData("metal")]
    public void ServerLoadsTheDirectoryContainingBothFiles(string backend)
    {
        const string folder = "/data/Subtitle Edit/phonon-31m-en";
        using var config = JsonDocument.Parse(PhononAudioCpp.BuildConfig(12345, backend, folder));
        var root = config.RootElement;
        Assert.Equal("127.0.0.1", root.GetProperty("host").GetString());
        Assert.Equal(12345, root.GetProperty("port").GetInt32());
        Assert.Equal(backend, root.GetProperty("backend").GetString());
        var model = Assert.Single(root.GetProperty("models").EnumerateArray());
        Assert.Equal("gradium_phonon", model.GetProperty("family").GetString());
        Assert.Equal(folder, model.GetProperty("path").GetString());
        Assert.Equal("tts", model.GetProperty("task").GetString());
    }

    [Fact]
    public void InstallRequiresBothCompleteWeightsAndVoice()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var weights = Path.Combine(dir.FullName, "phonon-31m-en-q8_0.gguf");
            var voice = Path.Combine(dir.FullName, "default-voice.safetensors");
            using (var file = File.Create(weights)) file.SetLength(85204768);
            Assert.False(PhononAudioCpp.HasModelFiles(dir.FullName));
            using (var file = File.Create(voice)) file.SetLength(256136);
            Assert.True(PhononAudioCpp.HasModelFiles(dir.FullName));
            File.WriteAllBytes(weights, [0]);
            Assert.False(PhononAudioCpp.HasModelFiles(dir.FullName));
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
