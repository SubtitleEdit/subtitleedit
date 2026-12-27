using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech;
using Nikse.SubtitleEdit.Logic.Media;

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
    public async Task NoVideoIsNoLimit()
    {
        Assert.Null(await TtsLineTiming.GetLastLineLimitMsAsync(string.Empty, null));
        Assert.Null(await TtsLineTiming.GetLastLineLimitMsAsync(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".mkv"), null));
    }

    [Fact]
    public async Task LineAfterTheSpokenOnesIsTheLimit()
    {
        Assert.Equal(3100, await TtsLineTiming.GetLastLineLimitMsAsync(string.Empty, 3100));
    }

    [Fact]
    public void HighQualityStretchOnlyUsesOptionsTheRubberbandFilterHas()
    {
        using var process = FfmpegGenerator.ChangeSpeedHighQuality("in.wav", "out.wav", 1.7f);

        // An unknown option fails the whole run, which silently fell back to atempo.
        Assert.Contains("\"rubberband=tempo=1.7:transients=smooth:window=short\"", process.StartInfo.Arguments);
    }

    [Fact]
    public void ShortenedPausesKeepSomeSilenceOnOldFfmpegToo()
    {
        using var process = FfmpegGenerator.CompressInternalSilence("in.wav", "out.wav", 0.15);

        Assert.Contains("stop_duration=0.075:stop_silence=0.075", process.StartInfo.Arguments);
    }
}
