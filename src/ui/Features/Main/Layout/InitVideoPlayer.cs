using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.VideoPlayers;
using Nikse.SubtitleEdit.Logic.VideoPlayers.Ffmpeg;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using System;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

public static class InitVideoPlayer
{
    public static Grid MakeLayoutVideoPlayer(MainViewModel vm)
    {
        return MakeLayoutVideoPlayer(vm, out _);
    }

    public static Grid MakeLayoutVideoPlayer(MainViewModel vm, out VideoPlayerControl videoPlayerControl)
    {
        return MakeLayoutVideoPlayer(vm, new Thickness(0, 0, 8, 0), out videoPlayerControl);
    }

    public static Grid MakeLayoutVideoPlayer(MainViewModel vm, Thickness nonFullScreenMargin, out VideoPlayerControl videoPlayerControl)
    {
        var mediaFile = string.Empty;
        double position = 0;
        if (vm.VideoPlayerControl != null)
        {
            mediaFile = vm.VideoPlayerControl.VideoPlayer.FileName;

            // Not VideoPlayer.Position: the outgoing control may still be restoring a position
            // itself (Options/Apply rebuilt it moments ago), and a player that has not finished
            // loading reports 0 - which would be carried forward here as a rewind to the start
            // of the video (issue #14218).
            position = vm.VideoPlayerControl.PositionForRestore;

            // The old control is replaced by the one built below and never used again, so tear
            // it down completely. Closing the file alone left its 50 ms position timer running
            // (which keeps the whole control alive in the dispatcher, polling a dead player from
            // the UI thread) and left the native player core undestroyed - one leaked mpv per
            // layout rebuild, and Options/OK rebuilds the layout on any setting change (#13048).
            vm.VideoPlayerControl.CloseAndDisposePlayer();
            vm.VideoPlayerControl = null;
        }

        var mainGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("*"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Margin = nonFullScreenMargin,
        };

        DragDrop.SetAllowDrop(mainGrid, true);
        mainGrid.AddHandler(DragDrop.DragOverEvent, vm.VideoOnDragOver, RoutingStrategies.Bubble);
        mainGrid.AddHandler(DragDrop.DropEvent, vm.VideoOnDrop, RoutingStrategies.Bubble);

        var control = MakeVideoPlayer();
        control.GetExactFrameGrid = () => vm.ExactFrameGrid;
        control.VideoFileNameSuffix = vm.GetVideoFileNameSuffix;
        control.IsFullScreenChanged += isFullScreen =>
        {
            mainGrid.Margin = isFullScreen ? new Thickness(0) : nonFullScreenMargin;
        };
        // The theme's art for the empty video area. A rebuild that reopens a video sets it only
        // once the video is open, or it would flash up for a moment first.
        if (string.IsNullOrEmpty(mediaFile))
        {
            control.RefreshThemeBackdrop();
        }
        else
        {
            // Announced before the open so a rebuild that lands while this restore is still
            // running gets the position it is heading for rather than the 0 of a player that
            // has not loaded yet (issue #14218).
            control.BeginPositionRestore(position);

            Dispatcher.UIThread.Post(async () =>
            {
                // Opened at the position, like the fullscreen and undocked players: a file
                // opened at 0 and seeked afterwards shows the first frame for a moment and
                // then jumps (#13329, issue #15027).
                await control.Open(mediaFile, position);
                control.RefreshThemeBackdrop();
                await control.WaitForPlayersReadyAsync();

                // Seeks until the player reports it arrived, and bails out when a second rebuild
                // within the ready wait (Options/OK, dock/undock) disposes this control's player
                // via the block above (#13083). Doing this by hand here - ten assignments to
                // Position - is what left the video, and with it the waveform, at 0:00 after a
                // settings change on a long file (issue #14741).
                await control.RestorePositionAsync(position);
            });
        }

        control.FullScreenCommand = vm.VideoFullScreenCommand;
        control.PreviousSubtitleCommand = vm.PlayPreviousCommand;
        control.NextSubtitleCommand = vm.PlayNextCommand;
        control.ToggleSubtitlesCommand = vm.ToggleSubtitlesOnVideoPlayerCommand;
        control.CycleVideoFlipCommand = vm.CycleVideoFlipCommand;
        control.SubtitlesOnVideoIsVisible = vm.SubtitlesOnVideoPlayerVisible;
        control.SubtitleButtonsIsVisible = true;
        control.PlaybackSpeedCommand = vm.SetPlaybackSpeedCommand;
        control.PlaybackSpeeds = vm.Speeds;
        control.PlaybackSpeedText = vm.SelectedSpeed;
        control.PlaybackSpeedIsVisible = true;
        control.IsSmpteTimingEnabled = vm.IsSmpteTimingEnabled;
        videoPlayerControl = control;
        vm.VideoPlayerControl = control;
        control.VideoPlayerDisplayTimeLeft = Se.Settings.Video.VideoPlayerDisplayTimeLeft;
        control.ToggleDisplayProgressTextModeRequested += () => { vm.ToggleVideoPlayerDisplayTimeLeftCommand.Execute(null); };
        control.VideoFileNamePointerPressed += vm.VideoPlayerControlPointerPressed;
        control.SurfacePointerPressed += (_, _) => vm.VideoPlayerAreaPointerPressed();
        control.UserSeeked += vm.OnVideoPlayerUserSeeked;
        control.PositionChanged += vm.OnVideoPlayerPositionSet;
        // Freeze the interpolated waveform cursor the instant a pause is requested from the
        // player itself (toolbar button / click on the video); without this the cursor keeps
        // gliding until mpv's IsPlaying flips ~100 ms later (issue #12233).
        control.PlayPauseRequested += willPause =>
        {
            if (willPause)
            {
                vm.RequestPausePlayheadFreeze();
            }
            else
            {
                vm.CancelPausePlayheadFreeze();
            }
        };
        control.StopRequested += vm.OnVideoPlayerStopRequested;

        Grid.SetRow(control, 0);
        mainGrid.Children.Add(control);

        return mainGrid;
    }

    // Native window embedding requires X11. Keep the saved choice for the next X11 session.
    internal static string ResolvePlayerName(string name, bool isWayland)
    {
        return isWayland && (string.Equals(name, VideoPlayerName.Vlc, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(name, VideoPlayerName.MpvWid, StringComparison.OrdinalIgnoreCase))
            ? VideoPlayerName.MpvOpenGl
            : name;
    }

    public static VideoPlayerControl MakeVideoPlayer()
    {
        try
        {
            var playerName = ResolvePlayerName(Se.Settings.Video.VideoPlayer, Program.IsWayland);
            if (playerName.Equals(VideoPlayerName.Vlc, StringComparison.OrdinalIgnoreCase))
            {
                var player = new LibVlcDynamicPlayer();
                if (player.CanLoad())
                {
                    var view = new LibVlcDynamicNativeControl(player);
                    return MakeVideoPlayerControl(player, view);
                }
            }

            if (playerName.Equals(VideoPlayerName.Ffmpeg, StringComparison.OrdinalIgnoreCase))
            {
                var player = new FfmpegPlayer();
                if (player.CanLoad())
                {
                    var view = new FfmpegSoftwareControl(player);
                    return MakeVideoPlayerControl(player, view);
                }
            }

            if (playerName.Equals(VideoPlayerName.MpvWid, StringComparison.OrdinalIgnoreCase))
            {
                var player = new LibMpvDynamicPlayer();
                if (player.CanLoad())
                {
                    var view = new LibMpvDynamicNativeControl(player);
                    return MakeVideoPlayerControl(player, view);
                }
            }

            if (playerName.Equals(VideoPlayerName.MpvSw, StringComparison.OrdinalIgnoreCase))
            {
                var player = new LibMpvDynamicPlayer();
                if (player.CanLoad())
                {
                    var view = new LibMpvDynamicSoftwareControl(player);
                    return MakeVideoPlayerControl(player, view);
                }
            }

            if (OperatingSystem.IsMacOS() && playerName.Equals(VideoPlayerName.MpvMetal, StringComparison.OrdinalIgnoreCase))
            {
                var player = new LibMpvDynamicPlayer();
                if (player.CanLoad())
                {
                    var view = new LibMpvDynamicIoSurfaceControl(player);
                    return MakeVideoPlayerControl(player, view);
                }
            }

            if (playerName.StartsWith("mpv", StringComparison.OrdinalIgnoreCase)) // VideoPlayerCodes.MpvOpenGl
            {
                var player = new LibMpvDynamicPlayer();
                if (player.CanLoad())
                {
                    var view = new LibMpvDynamicOpenGlControl(player);
                    return MakeVideoPlayerControl(player, view);
                }
            }

            return MakeVideoPlayerControl(new EmptyVideoPlayer(), new Label());
        }
        catch
        {
            return MakeVideoPlayerControl(new EmptyVideoPlayer(), new Label());
        }

        throw new InvalidOperationException("Failed to create video player control.");
    }

    /// <summary>
    /// Creates a video player that avoids native window embedding on Windows.
    /// On Windows, NativeControlHost (used by mpv-wid and VLC) creates a Win32 HWND
    /// that always renders on top of Avalonia overlays (the "airspace problem"),
    /// making logo/overlay previews invisible. Using software rendering avoids this.
    /// On non-Windows or when mpv is unavailable, falls back to the default player.
    /// </summary>
    public static VideoPlayerControl MakeVideoPlayerPreferNonNative()
    {
        if (OperatingSystem.IsWindows() && Se.Settings.Video.VideoPlayer != VideoPlayerName.MpvOpenGl && Se.Settings.Video.VideoPlayer != VideoPlayerName.Ffmpeg)
        {
            var player = new LibMpvDynamicPlayer();
            if (player.CanLoad())
            {
                var view = new LibMpvDynamicSoftwareControl(player);
                return MakeVideoPlayerControl(player, view);
            }
        }

        return MakeVideoPlayer();
    }

    private static VideoPlayerControl MakeVideoPlayerControl(IVideoPlayer videoPlayer, Control view)
    {
        var control = new VideoPlayerControl(videoPlayer)
        {
            PlayerContent = view,
            // Whether they are shown is up to the controls layout (Video.ControlsItems) - these
            // only let a dialog hide a button it has no use for.
            StopIsVisible = true,
            FullScreenIsVisible = true,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Volume = Se.Settings.Video.Volume,
        };
        control.VolumeChanged += v => { Se.Settings.Video.Volume = v; };
        return control;
    }
}