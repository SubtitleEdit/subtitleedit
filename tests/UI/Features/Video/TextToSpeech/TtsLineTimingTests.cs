using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech;

namespace UITests.Features.Video.TextToSpeech;

public class TtsLineTimingTests
{
    [Theory]
    [InlineData(3400, 400)] // up to the next line
    [InlineData(9000, 1000)] // never more than a second
    [InlineData(3000, 0)]
    [InlineData(2500, 0)] // overlapping lines
    public void BorrowsTheGapToTheNextLine(double nextStartMs, double expected)
    {
        var line = new Paragraph("One", 1000, 3000);
        var next = new Paragraph("Two", nextStartMs, nextStartMs + 1000);

        Assert.Equal(expected, TtsLineTiming.GetBorrowedMs(line, next, 3100));
    }

    [Theory]
    [InlineData(3400.0, 400)] // up to the end of the video
    [InlineData(60000.0, 1000)]
    [InlineData(2900.0, 0)] // the line ends after the video
    [InlineData(null, 1000)] // no video to run past
    public void LastLineBorrowsUpToTheEndOfTheVideo(double? videoDurationMs, double expected)
    {
        var line = new Paragraph("Last", 1000, 3000);

        Assert.Equal(expected, TtsLineTiming.GetBorrowedMs(line, null, videoDurationMs));
    }

    [Fact]
    public async Task NoVideoHasNoDuration()
    {
        Assert.Null(await TtsLineTiming.GetVideoDurationMsAsync(string.Empty));
        Assert.Null(await TtsLineTiming.GetVideoDurationMsAsync(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".mkv")));
    }
}
