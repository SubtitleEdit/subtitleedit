using System.IO.Compression;
using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.DownloadTts;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Voices;
using Nikse.SubtitleEdit.Logic.Compression;

namespace UITests.Features.Video.TextToSpeech.DownloadTts;

public sealed class DownloadTtsViewModelTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("Piper upgrade ").FullName;

    [AvaloniaFact]
    public void PiperVoices_UsesUpdatedCatalogAndKeepsInstalledRetiredVoices()
    {
        const string oldCatalog = """
            {"en_US-danny-low":{"name":"danny","quality":"low","language":{"name_english":"English"},
              "files":{"en/en_US-danny-low.onnx":{},"en/en_US-danny-low.onnx.json":{}}}}
            """;
        File.WriteAllText(Path.Combine(_folder, "PiperVoices.json"), oldCatalog);
        const string retired = "en_US-danny-low.onnx";
        Assert.DoesNotContain(Piper.LoadVoices(_folder), v => v.Name == "English - danny (low)");

        foreach (var model in new[] { retired, "my-voice.onnx" })
        {
            File.WriteAllText(Path.Combine(_folder, model), "model");
            File.WriteAllText(Path.Combine(_folder, model + ".json"), "config");
        }

        var voices = Piper.LoadVoices(_folder).Select(v => Assert.IsType<PiperVoice>(v.EngineVoice)).ToArray();
        Assert.Contains(voices, v => v.ModelShort == "as_IN-rasa_female-medium.onnx");
        Assert.Contains(voices, v => v.ModelShort == "en_US-danny-medium.onnx");
        Assert.Contains(voices, v => v.Model == retired && v.ToString() == "English - danny (low)");
        Assert.Contains(voices, v => v.Model == "my-voice.onnx" && v.Quality == "custom");

        var cache = Path.Combine(_folder, Piper.VoiceCacheFileName);
        File.WriteAllText(cache, oldCatalog);
        Assert.Equal(2, Piper.LoadVoices(_folder).Length);
        File.WriteAllText(cache, "{}");
        Assert.Equal(voices.Length, Piper.LoadVoices(_folder).Length);
    }

    [Fact]
    public void InstallPiper_PreservesVoicesAndInstallsTheEngineBesideThem()
    {
        const string model = "ur_PK-fasih-medium.onnx";
        File.WriteAllText(Path.Combine(_folder, model), "model");
        File.WriteAllText(Path.Combine(_folder, model + ".json"), "config");
        File.WriteAllText(Path.Combine(_folder, Piper.ExecutableName), "old runtime");

        using var archive = MakeArchive(Piper.ExecutableName);
        DownloadTtsViewModel.InstallPiper(new ZipUnpacker(), archive, _folder);

        Assert.Equal("model", File.ReadAllText(Path.Combine(_folder, model)));
        Assert.Equal("config", File.ReadAllText(Path.Combine(_folder, model + ".json")));
        Assert.Equal("new runtime", File.ReadAllText(Path.Combine(_folder, Piper.EngineFolderName, Piper.ExecutableName)));
    }

    [Theory]
    [InlineData("engine-1.8.0")]
    [InlineData("engine-1.9.2")]
    public void InstallPiper_UsesPreviousPackagedEngineUntilUpgrade(string previousEngine)
    {
        var previous = Directory.CreateDirectory(Path.Combine(_folder, previousEngine)).FullName;
        var executable = Path.Combine(previous, Piper.ExecutableName);
        File.WriteAllText(executable, "previous runtime");
        Assert.Equal(executable, Piper.GetPiperExecutableFileName(_folder));

        using var archive = MakeArchive(Piper.ExecutableName);
        DownloadTtsViewModel.InstallPiper(new ZipUnpacker(), archive, _folder);

        Assert.Equal(Path.Combine(_folder, Piper.EngineFolderName, Piper.ExecutableName),
            Piper.GetPiperExecutableFileName(_folder));
    }

    [Fact]
    public void InstallPiper_MissingExecutableLeavesPreviousEngineUsable()
    {
        var engine = Directory.CreateDirectory(Path.Combine(_folder, Piper.EngineFolderName)).FullName;
        var executable = Path.Combine(engine, Piper.ExecutableName);
        File.WriteAllText(executable, "previous runtime");

        using var archive = MakeArchive("other-file");
        Assert.Throws<InvalidDataException>(() => DownloadTtsViewModel.InstallPiper(new ZipUnpacker(), archive, _folder));

        Assert.Equal("previous runtime", File.ReadAllText(executable));
    }

    private static MemoryStream MakeArchive(string fileName)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var writer = new StreamWriter(zip.CreateEntry($"piper/{Piper.EngineFolderName}/{fileName}").Open()))
        {
            writer.Write("new runtime");
        }

        stream.Position = 0;
        return stream;
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
