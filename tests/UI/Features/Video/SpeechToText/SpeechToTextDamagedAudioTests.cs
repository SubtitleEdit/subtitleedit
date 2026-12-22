using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Video.SpeechToText;

/// <summary>
/// #17882: one damaged AAC frame that claimed 50 channels made ffmpeg stop the audio extraction, and
/// the rest of the recording could not be transcribed. The log lines are from ffmpeg 9.1 with a
/// 12 second file that has one such frame.
/// </summary>
public class SpeechToTextDamagedAudioTests
{
    private const string StoppedLog =
        "  Duration: 00:00:12.03, start: 0.000000, bitrate: 130 kb/s\n" +
        "size=       0KiB time=N/A bitrate=N/A speed=N/A\n" +
        "[af#0:0 @ 0x601f420c6f00] Error reinitializing filters!\n" +
        "[af#0:0 @ 0x601f420c6f00] Task finished with error: Invalid argument\n" +
        "size=     133KiB time=00:00:04.26 bitrate= 256.1kbits/s speed=  56x elapsed=0:00:00.07\n" +
        "Conversion failed!\n";

    private const string SkippedOneFrameLog =
        "  Duration: 00:00:11.97, start: 1.400000, bitrate: 162 kb/s\n" +
        "[af#0:0 @ 0x5f8e0ec72540] Avoiding reinit; dropping frame pts: 204800 bound for aresample:default\n" +
        "[af#0:0 @ 0x5f8e0ec72540] Total changed input frames dropped : 1\n" +
        "size=     256KiB time=00:00:08.10 bitrate= 256.1kbits/s speed=80.1x elapsed=0:00:00.10\n" +
        "size=     375KiB time=00:00:12.01 bitrate= 256.1kbits/s speed=88.7x elapsed=0:00:00.13\n";

    // The decoder gave up on the file: another error, which skipping changed frames does not help.
    private const string DecodeErrorsLog =
        "[aist#0:0/aac @ 0x654cbb112fc0] Error submitting packet to decoder: Invalid data found when processing input\n" +
        "size=      95KiB time=00:00:03.02 bitrate= 256.2kbits/s speed= 150x\n";

    [Fact]
    public void StoppedAtChangedAudioFormat_OnlyForThatError()
    {
        Assert.True(SpeechToTextViewModel.StoppedAtChangedAudioFormat(StoppedLog));
        Assert.False(SpeechToTextViewModel.StoppedAtChangedAudioFormat(SkippedOneFrameLog));
        Assert.False(SpeechToTextViewModel.StoppedAtChangedAudioFormat(DecodeErrorsLog));
        Assert.False(SpeechToTextViewModel.StoppedAtChangedAudioFormat(string.Empty));
    }

    [Fact]
    public void GetExtractedDuration_ReadsTheLastProgressLine()
    {
        Assert.Equal(TimeSpan.FromSeconds(4.26), SpeechToTextViewModel.GetExtractedDuration(StoppedLog));
        Assert.Equal(TimeSpan.FromSeconds(12.01), SpeechToTextViewModel.GetExtractedDuration(SkippedOneFrameLog));
        Assert.Equal(new TimeSpan(2, 3, 51), SpeechToTextViewModel.GetExtractedDuration("size=N/A time=02:03:51 bitrate=N/A"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("size=       0KiB time=N/A bitrate=N/A speed=N/A")]
    public void GetExtractedDuration_UnknownWithoutAProgressTime(string log)
    {
        Assert.Null(SpeechToTextViewModel.GetExtractedDuration(log));
    }

    [Theory]
    [InlineData(12.01, 12.03, false)]
    [InlineData(4.26, 12.03, true)]
    [InlineData(7431.87, 7432, false)]
    [InlineData(5743.6, 7432, true)] // the times from the issue
    [InlineData(7380, 7432, false)] // less than 1% of a long recording
    [InlineData(30, 0, false)] // unknown length of the source
    public void IsMuchShorter_AllowsForSmallDifferences(double extractedSeconds, double sourceSeconds, bool expected)
    {
        Assert.Equal(expected, SpeechToTextViewModel.IsMuchShorter(
            TimeSpan.FromSeconds(extractedSeconds), TimeSpan.FromSeconds(sourceSeconds)));
    }

    [Theory]
    [InlineData("-drop_changed[:<stream_spec>] <>  drop frame instead of reiniting filtergraph on input parameter changes", "-drop_changed:a 1 ")] // 8.0+
    [InlineData("     drop_changed                 .D.VA.....P Drop frames whose parameters differ from first decoded frame", "-flags:a +drop_changed ")] // 7.1
    [InlineData("-reinit_filter[:<stream_spec>] <>  reinit filtergraph on input parameter changes", "")]
    [InlineData("", "")]
    public void ParseSkipChangedAudioArguments_UsesWhatThisFfmpegHas(string helpLine, string expected)
    {
        Assert.Equal(expected, FfmpegHelper.ParseSkipChangedAudioArguments("Hyper fast Audio and Video encoder\r\n" + helpLine + "\r\nlast line"));
    }
}
