using Nikse.SubtitleEdit.Features.Video.SpeechToText;

namespace UITests.Features.Video.SpeechToText;

/// <summary>
/// Purfview XXL's "--ff_track N" in the extra parameters selects the audio track. Since multi-track
/// files go through an extracted single-track WAV, the argument has to pick the track for the
/// extraction and be removed from XXL's own command line, where it fails with "Failed to load audio".
/// </summary>
public class SpeechToTextFfTrackTests
{
    [Theory]
    [InlineData("--ff_track 2", 2)]
    [InlineData("--ff_track=3", 3)]
    [InlineData("--vad_filter True --ff_track 2 --beam_size 5", 2)]
    [InlineData("--FF_TRACK 4", 4)]
    public void ParsesFfTrack(string parameters, int expected)
    {
        Assert.Equal(expected, SpeechToTextViewModel.GetPurfviewFfTrack(parameters));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("--vad_filter True")]
    [InlineData("--ff_track 0")]
    [InlineData("--ff_track abc")]
    [InlineData("--ff_tracks 2")]
    [InlineData("--xff_track 2")]
    public void NoFfTrack(string? parameters)
    {
        Assert.Null(SpeechToTextViewModel.GetPurfviewFfTrack(parameters));
    }

    [Theory]
    [InlineData(1, "-map 0:a:0?")]
    [InlineData(2, "-map 0:a:1?")]
    public void MapsToTheNthAudioStream(int ffTrack, string expected)
    {
        Assert.Equal(expected, SpeechToTextViewModel.BuildFfTrackMapParameter(ffTrack));
    }

    [Theory]
    [InlineData("--ff_track 2", "")]
    [InlineData("--ff_track=2", "")]
    [InlineData("--vad_filter True --ff_track 2 --beam_size 5", "--vad_filter True --beam_size 5")]
    [InlineData("--beam_size 5", "--beam_size 5")]
    public void RemovesFfTrack(string parameters, string expected)
    {
        Assert.Equal(expected, SpeechToTextViewModel.RemoveFfTrackParameter(parameters));
    }
}
