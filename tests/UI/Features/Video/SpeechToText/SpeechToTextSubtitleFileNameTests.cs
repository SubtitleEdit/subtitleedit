using Nikse.SubtitleEdit.Features.Video.SpeechToText;

namespace UITests.Features.Video.SpeechToText;

public class SpeechToTextSubtitleFileNameTests : IDisposable
{
    private readonly string _folder;

    public SpeechToTextSubtitleFileNameTests()
    {
        _folder = Path.Combine(Path.GetTempPath(), "se-stt-name-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    private string Video(string name) => Path.Combine(_folder, name);

    [Fact]
    public void NoLanguageCode_UsesVideoName()
    {
        var result = SpeechToTextViewModel.GetSubtitleFileName(Video("My Video.mkv"), null);

        Assert.Equal(Video("My Video.srt"), result);
    }

    [Fact]
    public void LanguageCode_IsInsertedBeforeExtension()
    {
        var result = SpeechToTextViewModel.GetSubtitleFileName(Video("My Video.mkv"), "fr");

        Assert.Equal(Video("My Video.fr.srt"), result);
    }

    [Fact]
    public void EmptyLanguageCode_UsesVideoName()
    {
        var result = SpeechToTextViewModel.GetSubtitleFileName(Video("My Video.mkv"), string.Empty);

        Assert.Equal(Video("My Video.srt"), result);
    }

    [Fact]
    public void ExistingFile_GetsCounter()
    {
        File.WriteAllText(Video("My Video.srt"), string.Empty);

        var result = SpeechToTextViewModel.GetSubtitleFileName(Video("My Video.mkv"), null);

        Assert.Equal(Video("My Video_2.srt"), result);
    }

    [Fact]
    public void ExistingFileWithLanguageCode_CounterKeepsLanguageTokenBeforeExtension()
    {
        // "My Video.fr_2.srt" would break media player language detection - the
        // counter must go on the base name: "My Video_2.fr.srt".
        File.WriteAllText(Video("My Video.fr.srt"), string.Empty);
        File.WriteAllText(Video("My Video_2.fr.srt"), string.Empty);

        var result = SpeechToTextViewModel.GetSubtitleFileName(Video("My Video.mkv"), "fr");

        Assert.Equal(Video("My Video_3.fr.srt"), result);
    }

    [Fact]
    public void BatchWrite_ReservesGrowingCountersAndNeverOverwrites()
    {
        var prefix = new string('a', 248);
        var first = SpeechToTextViewModel.WriteBatchSubtitle(Video(prefix + ".mp4"), "id", null, "first");
        Assert.Equal(Video(prefix + ".id.srt"), first);
        for (var i = 2; i <= 10; i++)
        {
            var path = SpeechToTextViewModel.WriteBatchSubtitle(Video(prefix + i + ".mp4"), "id", null, i.ToString());
            var suffix = $"_{i}.id.srt";
            Assert.Equal(Video(prefix[..(255 - suffix.Length)] + suffix), path);
            Assert.Equal(i.ToString(), File.ReadAllText(path));
        }

        Assert.Equal("first", File.ReadAllText(first));
    }

    [Fact]
    public void TighterVolumeLimit_RetriesInSameDirectory()
    {
        var stem = new string('a', 248);
        var result = SpeechToTextViewModel.FindSubtitleFileName(Video(stem + ".mp4"), "ja", null,
            path => Path.GetFileName(path).Length > 252 ? throw new PathTooLongException() : true);
        Assert.Equal(Video(stem[..245] + ".ja.srt"), result);
    }

    [Fact]
    public void DirectoryTooLong_StopsRetrying()
    {
        var attempts = 0;
        Assert.Throws<PathTooLongException>(() => SpeechToTextViewModel.FindSubtitleFileName(
            Video(new string('a', 248) + ".mp4"), "id", null, _ =>
            {
                attempts++;
                throw new PathTooLongException();
            }));
        Assert.InRange(attempts, 2, 14);
    }
}
