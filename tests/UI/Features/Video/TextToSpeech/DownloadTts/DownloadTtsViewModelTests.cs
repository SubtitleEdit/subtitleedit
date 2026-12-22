using System.IO.Compression;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.DownloadTts;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Logic.Compression;

namespace UITests.Features.Video.TextToSpeech.DownloadTts;

public sealed class DownloadTtsViewModelTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("Piper upgrade ").FullName;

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

    [Fact]
    public void InstallPiper_UsesPreviousPackagedEngineUntilUpgrade()
    {
        var previous = Directory.CreateDirectory(Path.Combine(_folder, "engine-1.8.0")).FullName;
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
