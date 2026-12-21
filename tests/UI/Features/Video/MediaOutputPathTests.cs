using Nikse.SubtitleEdit.Features.Video.Chapters;
using Nikse.SubtitleEdit.Features.Video.RemuxVideo;
using Nikse.SubtitleEdit.UiLogic.Media;

namespace UITests.Features.Video;

public class MediaOutputPathTests
{
    [Fact]
    public void RechecksCollisionsAfterShorteningAndKeepsContainer()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var stem = new string('a', 250);
            var input = Path.Combine(folder.FullName, stem + ".mp4");
            var first = WriteChaptersToVideoViewModel.GetSuggestedOutputFileName(input);
            Assert.Equal(stem[..242] + "_chapters.mp4", Path.GetFileName(first));
            File.WriteAllText(first, "keep");
            var second = WriteChaptersToVideoViewModel.GetSuggestedOutputFileName(input);
            Assert.Equal(stem[..240] + "_chapters_2.mp4", Path.GetFileName(second));

            var remux = MediaOutputPath.Available(folder.FullName, stem, "_remuxed", ".webm");
            File.WriteAllText(remux, "keep");
            var retry = MediaOutputPath.Available(folder.FullName, stem, "_remuxed", ".webm");
            Assert.True(RemuxVideoViewModel.IsSuggestedOutput(input, retry));
            Assert.EndsWith("_remuxed_2.webm", retry);
            Assert.Equal(255, Path.GetFileName(retry).Length);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void StagingNamesAreShortAndIndependentOfDestination()
    {
        var target = Path.Combine("folder", new string('a', 251) + ".mkv");
        var path = MediaOutputPath.Staging(target, ".mkv");
        Assert.Equal("folder", Path.GetDirectoryName(path));
        Assert.EndsWith(".mkv", path);
        Assert.False(Path.GetFileName(path).StartsWith('.'));
        Assert.True(Path.GetFileName(path).Length < 50);
        Assert.NotEqual(path, MediaOutputPath.Staging(target, ".mkv"));
    }
}
