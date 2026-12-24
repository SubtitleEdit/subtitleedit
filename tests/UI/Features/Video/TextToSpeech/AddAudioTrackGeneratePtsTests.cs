using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Video.TextToSpeech;

/// <summary>
/// The video is stream-copied, so packets without a pts (MPEG-4 ASP/XviD with packed B-frames)
/// made the muxer abort with "Can't write packet with unknown timestamp". genpts is an input
/// option, so it has to come before the video's -i.
/// </summary>
public class AddAudioTrackGeneratePtsTests
{
    private const string Expected = "-nostdin -y -fflags +genpts -i \"in.mkv\" ";

    [Fact]
    public void AddAudioTrack_GeneratesMissingPtsForTheCopiedVideo()
    {
        using var process = FfmpegGenerator.AddAudioTrack("in.mkv", "tts.wav", "out.mkv", string.Empty, null);

        Assert.StartsWith(Expected, process.StartInfo.Arguments);
    }

    [Fact]
    public void AddAudioTrackWithDucking_GeneratesMissingPtsForTheCopiedVideo()
    {
        using var process = FfmpegGenerator.AddAudioTrackWithDucking("in.mkv", "tts.wav", "out.mkv", string.Empty, null, 15);

        Assert.StartsWith(Expected, process.StartInfo.Arguments);
    }

    [Fact]
    public void AddAudioTrackWithBackground_GeneratesMissingPtsForTheCopiedVideo()
    {
        using var process = FfmpegGenerator.AddAudioTrackWithBackground("in.mkv", "bg.wav", "tts.wav", "out.mkv", string.Empty, null, 15);

        Assert.StartsWith(Expected, process.StartInfo.Arguments);
    }

    [Theory]
    [InlineData(-1, "[0:a]volume", "-map 0:a:0")]
    [InlineData(2, "[0:2]volume", "-map 0:2")]
    public void OriginalSound_ComesFromTheChosenTrack(int audioTrackFfIndex, string ducking, string separation)
    {
        using var mix = FfmpegGenerator.AddAudioTrackWithDucking("in.mkv", "tts.wav", "out.mkv", string.Empty, null, 15, audioTrackFfIndex: audioTrackFfIndex);
        using var extract = FfmpegGenerator.ExtractAudioForSeparation("in.mkv", "out.wav", audioTrackFfIndex);

        Assert.Contains(ducking, mix.StartInfo.Arguments);
        Assert.Contains(separation, extract.StartInfo.Arguments);
    }
}
