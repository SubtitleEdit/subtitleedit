using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.VideoPlayers;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using System.Diagnostics;
using System.Reflection;

namespace UITests.Features.Main;

/// <summary>
/// A play command must start playback from the cursor the user sees. While paused the waveform
/// cursor deliberately holds the spot where the user paused while mpv settles a wind-down further
/// on (#12740 keeps that residual off the cursor). Resuming used to start from mpv's settled spot
/// and yank the cursor forward to meet it - sub-visible while SE forced a 0.05 s audio buffer,
/// but up to ~0.2 s again once the buffer went back to mpv's default for #14523. Every play
/// request funnels through CancelPausePlayheadFreeze, which now seeks the paused player onto the
/// drawn cursor first; seek-then-play paths pin the playhead to their own target and are left
/// alone. The fake player applies seeks asynchronously, like mpv: the first fix pinned the
/// playhead to the seek target, and the pin's 0.15 s arrive tolerance read the NOT-yet-seeked
/// position as already arrived - the cursor was seeded from the stale clock and jumped forward,
/// then back when the seek landed. A synchronous fake could never see that.
/// </summary>
public class PlayheadResumeFromCursorTests : IDisposable
{
    // Tests that drive commands through GetVideoPlayerControl() must not leave their test-built
    // VideoPlayerControl assigned to the view model: an unparented control left reachable on the
    // per-assembly headless application is the documented contamination-cascade trigger - unrelated
    // windows start failing out of the compositor on CI, a different victim per run (PR #14258).
    private MainViewModel? _vm;

    public void Dispose()
    {
        if (_vm != null)
        {
            _vm.VideoPlayerControl = null;
            _vm.AudioVisualizer = null;
        }
    }

    /// <summary>Models the LibMpv player's seek semantics, which are what broke the first two
    /// attempts at this fix: a seek is asynchronous (the observed clock keeps the old value until
    /// <see cref="LandSeek"/>), the paused-value cache makes Position read as the seek target
    /// while paused, Play/PlayOrPause clear that cache (so Position flips back to the stale
    /// observed clock mid-resume), and seek completion is reported via the playback-restart
    /// signal. A synchronous fake could never see the phantom pin arrival or the flip.</summary>
    private sealed class FakeVideoPlayer : IVideoPlayer
    {
        private double _observedPosition;
        private double? _pausedSeekTarget; // mirrors LibMpvDynamicPlayer._pausedValue
        private long? _restartTimestamp;

        public FakeVideoPlayer(double startSeconds) => _observedPosition = startSeconds;

        public double? SeekTarget { get; private set; }
        public int SeekCount { get; private set; }

        /// <summary>The async seek completes: the observed clock lands on the target and mpv
        /// posts MPV_EVENT_PLAYBACK_RESTART.</summary>
        public void LandSeek()
        {
            if (SeekTarget is { } t)
            {
                _observedPosition = t;
                _restartTimestamp = Stopwatch.GetTimestamp();
            }
        }

        /// <summary>mpv's observed clock moves on its own, as it does once playback runs.</summary>
        public void SetObservedPosition(double seconds) => _observedPosition = seconds;

        public string Name => "fake";
        public string FileName { get; private set; } = string.Empty;

        public bool CanLoad() => true;

        public Task LoadFile(string fileName, double startPositionSeconds = 0)
        {
            FileName = fileName;
            _observedPosition = startPositionSeconds;
            return Task.CompletedTask;
        }

        public void CloseFile() => FileName = string.Empty;

        public void Play()
        {
            _pausedSeekTarget = null;
            IsPlaying = true;
        }

        public void PlayOrPause()
        {
            _pausedSeekTarget = null;
            IsPlaying = !IsPlaying;
        }

        public void Pause() => IsPlaying = false;

        public void Stop() => IsPlaying = false;

        public AudioTrackInfo? ToggleAudioTrack() => null;

        public bool IsPlaying { get; set; }
        public bool IsPaused => !IsPlaying;

        public double Position
        {
            get => !IsPlaying && _pausedSeekTarget.HasValue ? _pausedSeekTarget.Value : _observedPosition;
            set
            {
                SeekTarget = value;
                SeekCount++;
                _pausedSeekTarget = value;
            }
        }

        public double Duration => 60;
        public int VolumeMaximum => 100;
        public double Volume { get; set; } = 50;
        public double Speed { get; set; } = 1.0;
        public bool SupportsPlaybackRestartEvents => true;
        public bool HasPlaybackRestartedSince(long stopwatchTimestamp) =>
            _restartTimestamp is { } ts && ts >= stopwatchTimestamp;
    }

    [AvaloniaTheory]
    [InlineData(true, 3)]
    [InlineData(false, 1)]
    public void PlayFromSelection_SeeksFromSelectedRowAndClearsLoop(bool next, int expected)
    {
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 10, rawSeconds: 10);
        vm.Subtitles.Clear();
        for (var i = 1; i <= 3; i++)
        {
            vm.Subtitles.Add(new SubtitleLineViewModel { StartTime = TimeSpan.FromSeconds(i), EndTime = TimeSpan.FromSeconds(i + 0.5) });
        }

        vm.SubtitleGrid.ItemsSource = vm.Subtitles;
        vm.SubtitleGrid.SelectedItem = vm.Subtitles[0];
        vm.PlayNextAndLoopCommand.Execute(null);
        Assert.NotNull(GetField<object>(vm, "_playSelectionItem"));
        player.LandSeek();
        // Keep both clocks away from row 2 so playhead-based navigation would fail.
        player.SetObservedPosition(10);
        vp.SetPositionDisplayOnly(10);
        Assert.Same(vm.Subtitles[1], vm.SubtitleGrid.SelectedItem);

        var command = next ? vm.PlayNextFromSelectionCommand : vm.PlayPreviousFromSelectionCommand;
        var shortcut = Assert.Single(ShortcutsMain.GetAllShortcuts(vm), s => s.Action == command);
        Assert.Empty(shortcut.Keys);
        shortcut.Action.Execute(null);

        Assert.Same(vm.Subtitles[expected - 1], vm.SubtitleGrid.SelectedItem);
        Assert.Equal((double)expected, player.SeekTarget);
        Assert.True(player.IsPlaying);
        Assert.Null(GetField<object>(vm, "_playSelectionItem"));

        // At the first or last row, repeating the command must leave playback alone.
        var seeks = player.SeekCount;
        shortcut.Action.Execute(null);
        Assert.Equal(seeks, player.SeekCount);
        Assert.True(player.IsPlaying);
    }

    [AvaloniaFact]
    public void ResumeAfterPause_SeeksThePausedPlayerOntoTheVisibleCursor()
    {
        // Paused with the cursor frozen at 1.0 while mpv's wind-down settled at 1.18 - the
        // standing residual #12740 keeps off the cursor.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 1.0, rawSeconds: 1.18);

        vm.CancelPausePlayheadFreeze(); // what every play path does just before playing

        Assert.Equal(1.0, player.SeekTarget ?? -1, 4); // playback will start at the drawn cursor
        Assert.Equal(1.0, GetField<double?>(vm, "_playheadSeekTarget") ?? -1, 4); // pinned there

        // While paused-with-seek-in-flight, Position reads as the seek target (paused-value
        // cache); the restart gate keeps the pin from treating that echo as arrival.
        Assert.Equal(1.0, Tick(vm, vp, isPlaying: false), 3);

        // The unpause clears the paused-value cache: Position flips back to the stale observed
        // clock until the hr-seek lands. Following this flip was the double jump of the second
        // attempt; releasing the pin onto it was the jump of the first.
        player.PlayOrPause();
        Assert.Equal(1.18, player.Position, 4); // the flip is really being exercised
        Assert.Equal(1.0, Tick(vm, vp, isPlaying: true), 3);

        player.LandSeek(); // mpv's restart: the seek landed right where the cursor is held
        Assert.Equal(1.0, Tick(vm, vp, isPlaying: true), 3);
        Assert.Null(GetField<double?>(vm, "_playheadSeekTarget")); // released cleanly onto the target
    }

    [AvaloniaFact]
    public void ResumeAfterPause_ResidualInsideArriveTolerance_PinHoldsUntilTheSeekLands()
    {
        // The typical wind-down residual (~0.05-0.15 s) is smaller than the pin's arrive
        // tolerance, so the stale clock after the unpause flip already reads as "arrived" -
        // the phantom arrival that seeded the cursor from the stale position and made the
        // first fix jump. Only mpv's restart signal may release the pin.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 1.0, rawSeconds: 1.1);

        vm.CancelPausePlayheadFreeze();
        player.PlayOrPause(); // flip: Position reads 1.1 again, within tolerance of the 1.0 pin

        Assert.Equal(1.1, player.Position, 4);
        Assert.Equal(1.0, Tick(vm, vp, isPlaying: true), 3); // held - no restart yet
        Assert.Equal(1.0, GetField<double?>(vm, "_playheadSeekTarget") ?? -1, 4);

        player.LandSeek();
        Assert.Equal(1.0, Tick(vm, vp, isPlaying: true), 3);
    }

    [AvaloniaFact]
    public void PauseWindDown_OnceSettled_AlignsThePlayerWithTheCursor()
    {
        // The preferred moment for the alignment seek is the pause settle, not the play: aligned
        // while paused, mpv has the whole pause to re-prime and play stays a hot, instant
        // unpause. Seeking at play time started the audio output starved - a brief stutter,
        // then a forward hop when the clock recovered.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 1.0, rawSeconds: 1.18);
        SetField(vm, "_playheadPausedSettled", false); // the wind-down has just come to rest

        Assert.Equal(1.0, Tick(vm, vp, isPlaying: false), 3); // the settle tick holds the cursor...
        Assert.Equal(1, player.SeekCount); // ...and moves mpv onto it instead (#12740 intact)
        Assert.Equal(1.0, player.SeekTarget ?? -1, 4);

        player.LandSeek();
        Assert.Equal(1.0, Tick(vm, vp, isPlaying: false), 3); // pin releases onto the cursor spot

        // Play much later: everything is already aligned, so no seek and no cold start.
        vm.CancelPausePlayheadFreeze();
        Assert.Equal(1, player.SeekCount);
        player.PlayOrPause();
        Assert.Equal(1.0, Tick(vm, vp, isPlaying: true), 3);
    }

    [AvaloniaFact]
    public void ResumeAfterPause_WithinAFrame_DoesNotSeek()
    {
        // A residual too small to see is not worth an hr-seek on every resume.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 1.0, rawSeconds: 1.02);

        vm.CancelPausePlayheadFreeze();

        Assert.Equal(0, player.SeekCount);
    }

    [AvaloniaFact]
    public void ResumeAfterPause_DiscontinuityGap_DoesNotTrustTheEstimate()
    {
        // A gap at the discontinuity threshold means the estimate is not what stands on screen
        // (the paused branch snaps such a gap to mpv within a tick) - e.g. an unpinned foreign
        // seek still in flight. Resuming must not pull the player back to the stale spot.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 1.0, rawSeconds: 3.0);

        vm.CancelPausePlayheadFreeze();

        Assert.Equal(0, player.SeekCount);
    }

    [AvaloniaFact]
    public void SeekThenPlay_PinnedTargetIsLeftAlone()
    {
        // Play line / play next / grid click-to-play: seek to the target, pin, then play. The
        // resume-from-cursor seek must not override the pinned target with the old cursor spot.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 1.0, rawSeconds: 1.18);

        PinPlayheadTo(vm, 9.0); // the caller's own seek target (its seek is async too)
        vm.CancelPausePlayheadFreeze();

        Assert.Equal(0, player.SeekCount); // no second seek was issued
        Assert.Equal(9.0, GetField<double?>(vm, "_playheadSeekTarget") ?? -1, 4);
    }

    [AvaloniaFact]
    public void SeekThenPin_OntoTheSpotAlreadyShown_StillSeeksSoThePinReleases()
    {
        // #14894 on the waveform drag path: parked at 0, a drag past the start clamps back onto 0.
        // Seek-then-pin paths wrote vp.Position, which drops a value equal to the one it holds, so
        // no seek reached the player - but the pin still waited for the player to confirm one and
        // held the cursor frozen through playback until its 5 s cap.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 0, rawSeconds: 0);

        vm.AudioVisualizerOnVideoPositionChanged(this, new AudioVisualizer.PositionEventArgs { PositionInSeconds = -0.5 });

        Assert.Equal(1, player.SeekCount);
        Assert.Equal(0, player.SeekTarget ?? -1, 4);

        player.Play();
        player.LandSeek();
        Assert.Equal(0, Tick(vm, vp, isPlaying: true), 3);
        Assert.Null(GetField<double?>(vm, "_playheadSeekTarget")); // released: the cursor follows playback
    }

    [AvaloniaFact]
    public void SeekThenPin_ToANewSpot_SeeksOnce()
    {
        // The seek no longer rides the Position property, and the slider bound to that property
        // must not echo the display update back as a second seek.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 1.0, rawSeconds: 1.0);

        vm.AudioVisualizerOnVideoPositionChanged(this, new AudioVisualizer.PositionEventArgs { PositionInSeconds = 3.0 });
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, player.SeekCount);
        Assert.Equal(3.0, player.SeekTarget ?? -1, 4);
        Assert.Equal(3.0, vp.Position, 4); // the display moved with it
    }

    [AvaloniaFact]
    public void SecondFunnelPass_DoesNotSeekAgain()
    {
        // TogglePlayPause funnels through CancelPausePlayheadFreeze twice (the view model command
        // and the control's PlayPauseRequested wiring); the pin set by the first pass makes the
        // second a no-op, else it would issue the same seek again.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 1.0, rawSeconds: 1.18);

        vm.CancelPausePlayheadFreeze();
        vm.CancelPausePlayheadFreeze();

        Assert.Equal(1, player.SeekCount);
    }

    [AvaloniaFact]
    public void ResumeWhilePlaying_DoesNothing()
    {
        // With mpv's clock live there is no settled residual; the drift logic owns the cursor.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 1.0, rawSeconds: 1.2);
        player.IsPlaying = true;

        vm.CancelPausePlayheadFreeze();

        Assert.Equal(0, player.SeekCount);
    }

    [AvaloniaFact]
    public void TogglePlayPause_WhilePaused_StartsPlaybackAtTheCursor()
    {
        // End to end through the toggle command: the seek is issued before the play command.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 1.0, rawSeconds: 1.18);

        vm.TogglePlayPauseCommand.Execute(null);

        Assert.True(player.IsPlaying);
        Assert.Equal(1, player.SeekCount);
        Assert.Equal(1.0, player.SeekTarget ?? -1, 4);

        Assert.Equal(1.0, Tick(vm, vp, isPlaying: true), 2); // stale clock until the seek lands
        player.LandSeek();
        Assert.Equal(1.0, player.Position, 4);
        Assert.Equal(1.0, Tick(vm, vp, isPlaying: true), 2);
    }

    [AvaloniaFact]
    public void PlayAfterSeek_FirstWholeFrameClockStep_DoesNotMoveTheCursor()
    {
        // #14909: parked on a landed seek (a waveform click), mpv's clock opens playback with a
        // whole-frame step - 41.7 ms at 23.976 fps - within a single tick. The on-play resync read
        // that as a standing residual and snapped the cursor a frame forward: in center mode the
        // whole waveform jumped at every play, and the cursor then ran a frame ahead of the audio.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 5.0, rawSeconds: 5.0);
        Assert.Equal(5.0, Tick(vm, vp, isPlaying: false), 3); // a paused tick arms the on-play resync

        vm.CancelPausePlayheadFreeze();
        player.Play();
        Assert.Equal(5.0, Tick(vm, vp, isPlaying: true), 3); // mpv's clock has not moved yet: hold

        player.SetObservedPosition(5.0 + 1001.0 / 24000.0);
        Assert.InRange(Tick(vm, vp, isPlaying: true), 5.0, 5.01); // glides on from 5.0, no frame hop
    }

    [AvaloniaFact]
    public void PlayWithARealResidual_StillResyncsOnTheFirstClockMove()
    {
        // A gap bigger than a frame step is a real residual (e.g. an unpinned foreign seek), and
        // too small for the lag snap to catch - the on-play resync still owns it.
        var (vm, vp, player) = MakeViewModelWithPlayer(cursorSeconds: 5.0, rawSeconds: 5.0);
        Assert.Equal(5.0, Tick(vm, vp, isPlaying: false), 3);

        player.Play();
        Assert.Equal(5.0, Tick(vm, vp, isPlaying: true), 3);

        player.SetObservedPosition(5.12);
        Assert.Equal(5.12, Tick(vm, vp, isPlaying: true), 2);
    }

    [AvaloniaTheory]
    [InlineData(8.100, 8.330)]
    [InlineData(8.330, 8.100)]
    [InlineData(213.851, 214.000)]
    [InlineData(8.100, 8.700)]
    public void DoubleClickAndPause_PreservesNearbySubtitleSeekAfterPauseSettles(double from, double to)
    {
        var (vm, vp, player) = MakeViewModelWithPlayer(from, from);
        vp.Duration = 300;
        var general = Se.Settings.General;
        var original = general.SubtitleDoubleClickAction;
        var originalMode = Se.Settings.Waveform.JumpPosition;
        try
        {
            Se.Settings.Waveform.JumpPosition = WaveformJumpPosition.NearLeftEdge;
            vm.AudioVisualizer = new AudioVisualizer { WavePeaks = new WavePeakData2(100, new WavePeak2[30000]) };
            vm.AudioVisualizer.Measure(new Size(1000, 100));
            vm.AudioVisualizer.Arrange(new Rect(0, 0, 1000, 100));
            general.SubtitleDoubleClickAction = SubtitleDoubleClickActionType.GoToSubtitleAndPause.ToString();
            vm.Subtitles.Clear();
            vm.Subtitles.Add(new SubtitleLineViewModel { StartTime = TimeSpan.FromSeconds(to), EndTime = TimeSpan.FromSeconds(to + 2) });
            vm.SubtitleGrid.ItemsSource = vm.Subtitles;
            vm.SubtitleGrid.SelectedItem = vm.Subtitles[0];
            vm.OnSubtitleGridDoubleTapped(vm.SubtitleGrid);
            Assert.Equal(to, player.SeekTarget ?? -1, 4);
            Assert.Equal(to - 0.7, vm.AudioVisualizer.StartPositionSeconds, 4); // 7% of the ten-second view
            Assert.Equal(to, GetField<double>(vm, "_pausedCenterLastSeconds"), 4);
            player.LandSeek();
            Tick(vm, vp, false);
            // Advance past the pause settle delay. The old cursor must not undo the seek (#17826).
            SetField(vm, "_playheadLastRawChangeTs", Stopwatch.GetTimestamp() - Stopwatch.Frequency);
            Assert.Equal(to, Tick(vm, vp, false), 4);
            Assert.Equal(to, player.SeekTarget ?? -1, 4);
        }
        finally
        {
            general.SubtitleDoubleClickAction = original;
            Se.Settings.Waveform.JumpPosition = originalMode;
        }
    }

    private (MainViewModel Vm, VideoPlayerControl Vp, FakeVideoPlayer Player) MakeViewModelWithPlayer(double cursorSeconds, double rawSeconds)
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var vm = Locator.Services.GetRequiredService<MainViewModel>();
        var player = new FakeVideoPlayer(rawSeconds);
        var vp = new VideoPlayerControl(player);

        vm.VideoPlayerControl = vp;
        _vm = vm; // detached again in Dispose - see the cascade note on the field
        vp.Duration = 60; // published, or the bound position slider clamps the display write
        vp.SetPositionDisplayOnly(rawSeconds);
        SetField(vm, "_videoFileName", "video.mkv");

        // A settled pause: the cursor froze at cursorSeconds when the user paused, mpv's
        // wind-down then came to rest at rawSeconds, and the settle logic saw it stop there.
        SetField(vm, "_playheadEstimateSeconds", cursorSeconds);
        SetField(vm, "_playheadLastRealSeconds", rawSeconds);
        SetField(vm, "_playheadValid", true);
        SetField(vm, "_playheadPausedSettled", true);
        SetField(vm, "_playheadWasPlaying", false);

        return (vm, vp, player);
    }

    private static void PinPlayheadTo(MainViewModel vm, double seconds) =>
        typeof(MainViewModel)
            .GetMethod("PinPlayheadTo", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(vm, [seconds]);

    private static double Tick(MainViewModel vm, VideoPlayerControl vp, bool isPlaying) =>
        (double)typeof(MainViewModel)
            .GetMethod("UpdatePlayheadEstimate", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(vm, [vp, isPlaying])!;

    private static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(target, value);

    private static T? GetField<T>(object target, string name) =>
        (T?)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target);
}
