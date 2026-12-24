using Nikse.SubtitleEdit.Logic.SevenZipExtractor;

namespace UITests.Logic.SevenZipExtractor;

public class UnpackerTests : IDisposable
{
    private const string ArchiveBase64 = "N3q8ryccAASRme6J7wAAAAAAAAAWAAAAAAAAANtGIGABABZlbmdpbmVleGVjdXRhYmxlbGljZW5zZQDgAlUAzF0AAIEzB64Pz7XvEA/Ual595dfdm+avUngQmcP0+WCm1/B0sii/q/CHmny4m6aKmeaETC1j6oYCbmCvutV7/FCFvtanCgHlX/zjPbLzpoLXTRu5YlZGWdBR+YNjTU+jaIr+BgzCBmucvUyzM93+Zf2XK7H3EeosnQ88EhVRM096o8AbJeFkMSXMddJen437oUr4YA7ZtjnpAZxnmMuFuDTcR0hzuZ2JwNeddfoONNW9EvkwlskRI/+0AJxZRToJCGFpXlUTmVVoSecnAAAAABcGGwEJgNQABwsBAAEhIQEYDIJWAAA=";
    private const string AbsolutePathArchiveBase64 = "N3q8ryccAASLHia9CwAAAAAAAACCAAAAAAAAACgymrgBAAZvdXRzaWRlAAEEBgABCQsABwsBAAEhIQEADAcACAoBpv3qtQAABQEZDAAAAAAAAAAAAAAAABE7AC8AdABtAHAALwBzAGUAMQAzADIAOAA4AGUAdgBpAGwALwBvAHUAdABzAGkAZABlAC4AdAB4AHQAAAAZABQKAQB8salAgSXdARUGAQAggKSBAAA=";

    private readonly string _tempFolder;

    public UnpackerTests()
    {
        _tempFolder = Path.Combine(Path.GetTempPath(), "SeUnpackerTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempFolder);
    }

    [Fact]
    [Trait("Category", "ExternalToolEncoding")]
    public void Extraction_PreservesUnicodeInProgressAndErrors()
    {
        var info = Unpacker.CreateExtractionStartInfo("7za.exe", "日本語.7z", "output folder");
        Assert.Contains("-sccUTF-8", info.ArgumentList);
        Assert.NotNull(info.StandardOutputEncoding);
        Assert.NotNull(info.StandardErrorEncoding);
        Assert.Equal("Extracting archive: 日本語.7z", info.StandardOutputEncoding.GetString("Extracting archive: 日本語.7z"u8));
        Assert.Equal("ERROR: 日本語.7z", info.StandardErrorEncoding.GetString("ERROR: 日本語.7z"u8));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Extract7ZipSlow_StripsWrapperWithoutRepeatingOriginalEntryPath(bool split)
    {
        var archiveFileName = Path.Combine(_tempFolder, "fixture.7z");
        var outputFolder = Path.Combine(_tempFolder, "output");
        var archive = Convert.FromBase64String(ArchiveBase64);
        if (split)
        {
            var midpoint = archive.Length / 2;
            File.WriteAllBytes(archiveFileName + ".001", archive[..midpoint]);
            File.WriteAllBytes(archiveFileName + ".002", archive[midpoint..]);
            archiveFileName += ".001";
        }
        else
        {
            File.WriteAllBytes(archiveFileName, archive);
        }

        Unpacker.Extract7ZipSlow(
            archiveFileName,
            outputFolder,
            "Faster-Whisper-XXL",
            new CancellationTokenSource(),
            _ => { });

        Assert.Equal("engine", File.ReadAllText(Path.Combine(outputFolder, "_xxl_data", "numpy", "core", "engine.bin")));
        Assert.Equal("executable", File.ReadAllText(Path.Combine(outputFolder, "whisper-faster")));
        Assert.Equal("license", File.ReadAllText(Path.Combine(outputFolder, "license.txt")));
        Assert.False(Directory.Exists(Path.Combine(outputFolder, "_xxl_data", "numpy", "core", "Faster-Whisper-XXL")));
        Assert.Equal(3, Directory.GetFiles(outputFolder, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public void Extract7ZipSlow_RejectsAbsoluteEntryPath()
    {
        var archiveFileName = Path.Combine(_tempFolder, "absolute-path.7z");
        var outputFolder = Path.Combine(_tempFolder, "absolute-output");
        File.WriteAllBytes(archiveFileName, Convert.FromBase64String(AbsolutePathArchiveBase64));

        var exception = Assert.Throws<InvalidDataException>(() => Unpacker.Extract7ZipSlow(
            archiveFileName,
            outputFolder,
            string.Empty,
            new CancellationTokenSource(),
            _ => { }));

        Assert.Contains("outside the extraction folder", exception.Message);
        Assert.Empty(Directory.GetFiles(_tempFolder, "outside.txt", SearchOption.AllDirectories));
    }

    public void Dispose()
    {
        Directory.Delete(_tempFolder, true);
    }
}
