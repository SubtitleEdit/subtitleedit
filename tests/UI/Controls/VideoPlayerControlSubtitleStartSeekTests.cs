using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Logic.VideoPlayers;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;

namespace UITests.Controls;

/// <summary>
/// "Go to subtitle" seeks go through <see cref="VideoPlayerControl.SeekToSubtitleStart"/>, so the
/// player can pick the subtitle's first frame (#17495). The display must still show the start
/// itself, listeners must hear about it like a Position assignment, and SMPTE timing must expand
/// the value like any other seek.
/// </summary>
public class VideoPlayerControlSubtitleStartSeekTests
{
    private sealed class RecordingVideoPlayer : IVideoPlayer
    {
        public string Name => "recording";
        public string FileName { get; private set; } = string.Empty;
        public bool CanLoad() => true;

        public Task LoadFile(string fileName, double startPositionSeconds = 0)
        {
            FileName = fileName;
            Position = startPositionSeconds;
            return Task.CompletedTask;
        }

        public void CloseFile() => FileName = string.Empty;
        public void Play() => IsPlaying = true;
        public void PlayOrPause() => IsPlaying = !IsPlaying;
        public void Pause() => IsPlaying = false;
        public void Stop() => IsPlaying = false;
        public AudioTrackInfo? ToggleAudioTrack() => null;

        public bool IsPlaying { get; set; }
        public bool IsPaused => !IsPlaying;
        public double Position { get; set; }
        public double Duration => 7200;
        public int VolumeMaximum => 100;
        public double Volume { get; set; } = 50;
        public double Speed { get; set; } = 1.0;

        public List<double> SubtitleStartSeeks { get; } = [];

        public void SeekToSubtitleStart(double seconds)
        {
            SubtitleStartSeeks.Add(seconds);
            Position = seconds;
        }
    }

    [AvaloniaFact]
    public void SeekToSubtitleStart_ReachesThePlayer_AndShowsTheStart()
    {
        var player = new RecordingVideoPlayer();
        var control = new VideoPlayerControl(player);
        control.Duration = 7200;
        var notified = new List<double>();
        control.PositionChanged += notified.Add;

        control.SeekToSubtitleStart(9.722);

        Assert.Equal([9.722], player.SubtitleStartSeeks);
        Assert.Equal(9.722, control.Position, 6);
        Assert.Equal([9.722], notified);
    }

    [AvaloniaFact]
    public void SeekToSubtitleStart_SeeksEvenWhenTheDisplayAlreadyShowsTheStart()
    {
        // A Position assignment equal to the held value is dropped by the styled property.
        var player = new RecordingVideoPlayer();
        var control = new VideoPlayerControl(player);
        control.Duration = 7200;

        control.SeekToSubtitleStart(12.5);
        control.SeekToSubtitleStart(12.5);

        Assert.Equal([12.5, 12.5], player.SubtitleStartSeeks);
    }

    [AvaloniaFact]
    public void SeekToSubtitleStart_WithSmpteTiming_ExpandsToThePlayersRealClock()
    {
        var player = new RecordingVideoPlayer();
        var control = new VideoPlayerControl(player) { IsSmpteTimingEnabled = true };
        control.Duration = 7200;

        control.SeekToSubtitleStart(3600);

        Assert.Equal(3600 * 1001.0 / 1000.0, player.SubtitleStartSeeks.Single(), 4);
        Assert.Equal(3600, control.Position, 4);
    }
}
