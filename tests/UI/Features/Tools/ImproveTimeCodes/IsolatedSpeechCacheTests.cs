using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;

namespace UITests.Features.Tools.ImproveTimeCodes;

public class IsolatedSpeechCacheTests : IDisposable
{
    private readonly DirectoryInfo _work = Directory.CreateTempSubdirectory();
    private readonly IsolatedSpeechCache _cache = new();
    private string Video => Path.Combine(_work.FullName, "video.mp4");
    private string Model => Path.Combine(_work.FullName, "model.gguf");
    private string Speech => Path.Combine(_work.FullName, "speech.wav");

    public IsolatedSpeechCacheTests()
    {
        File.WriteAllText(Video, "video");
        File.WriteAllText(Model, "model");
        File.WriteAllBytes(Speech, new byte[1200]);
    }

    public void Dispose()
    {
        _cache.Clear();
        if (Directory.Exists(_work.FullName))
        {
            _work.Delete(true);
        }
    }

    [Fact]
    public void DownmixOutlivesWorkFolderUntilDialogCloses()
    {
        var input = IsolatedSpeechCache.Input.Read(Video, 2, Model);
        var saved = _cache.Keep(input, Speech);
        Assert.False(File.Exists(Speech));
        Assert.Equal(saved, _cache.Find(IsolatedSpeechCache.Input.Read(Video, 2, Model)));
        _work.Delete(true);
        Assert.Equal(1200, new FileInfo(saved).Length);
        _cache.Clear();
        Assert.False(File.Exists(saved));
        Assert.Null(_cache.Find(input));
    }

    [Theory]
    [InlineData("track")]
    [InlineData("source")]
    [InlineData("model")]
    [InlineData("missing")]
    [InlineData("truncated")]
    public void ChangedInputsOrLostOutputRequireFreshIsolation(string change)
    {
        var saved = _cache.Keep(IsolatedSpeechCache.Input.Read(Video, 2, Model), Speech);
        switch (change)
        {
            case "source": File.AppendAllText(Video, "changed"); break;
            case "model": File.SetLastWriteTimeUtc(Model, DateTime.UtcNow.AddDays(-1)); break;
            case "missing": File.Delete(saved); break;
            case "truncated": File.WriteAllBytes(saved, new byte[44]); break;
        }

        var track = change == "track" ? 3 : 2;
        Assert.Null(_cache.Find(IsolatedSpeechCache.Input.Read(Video, track, Model)));
        Assert.False(File.Exists(saved));
    }

    [Fact]
    public void MissingInputOrEmptyDownmixStaysInWorkFolder()
    {
        File.Delete(Model);
        Assert.Equal(Speech, _cache.Keep(IsolatedSpeechCache.Input.Read(Video, 0, Model), Speech));
        File.WriteAllText(Model, "model");
        var input = IsolatedSpeechCache.Input.Read(Video, 0, Model);
        File.WriteAllBytes(Speech, new byte[44]);
        Assert.Equal(Speech, _cache.Keep(input, Speech));
        Assert.Null(_cache.Find(input));
    }
}
