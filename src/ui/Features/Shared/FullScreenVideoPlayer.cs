using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Options.Shortcuts;
using Nikse.SubtitleEdit.Logic;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Shared;

public class FullScreenVideoWindow : Window
{
    private DispatcherTimer? _mouseMoveDetectionTimer;
    private (int X, int Y) _lastCursorPosition;
    private (int X, int Y) _lastPointerMovedCursorPosition;
    private readonly Grid _grid;
    private readonly Action<KeyEventArgs> _handleKeyDown;
    private readonly Action<KeyEventArgs> _handleKeyUp;

    public FullScreenVideoWindow(
        Controls.VideoPlayer.VideoPlayerControl videoPlayer,
        string videoFileName,
        string subtitleFileName,
        double position,
        double volume,
        Action onClose,
        List<string>? toggleShortcutKeys = null,
        List<string>? toggle2ShortcutKeys = null,
        List<string>? showMediaInformationKeys = null,
        Action<Window>? showMediaInformation = null,
        IReadOnlyList<(string name, List<string> keys, IRelayCommand command)>? extraBindings = null,
        Action<Controls.VideoPlayer.VideoPlayerControl>? onPlayerReady = null)
    {
        WindowState = WindowState.FullScreen;
        WindowDecorations = WindowDecorations.None;


        // Focusable so the window can hold keyboard focus itself. Avalonia sends every key to the
        // one globally focused element - not to the window that has the OS focus - so until some
        // element in here is focused, keys keep going to whatever was focused in the main window.
        var grid = new Grid
        {
            Background = Brushes.Transparent, // Enable hit testing for pointer events
            Focusable = true,
            FocusAdorner = null,
        };
        _grid = grid;
        grid.Children.Add(videoPlayer);

        Content = grid;

        const int mouseMovementMinPixels = 20;

        var shortcutManager = new ShortcutManager();
        if (toggleShortcutKeys != null && toggleShortcutKeys.Count > 0)
        {
            shortcutManager.RegisterShortcut(new ShortCut(
                nameof(FullScreenVideoWindow),
                toggleShortcutKeys,
                ShortcutCategory.General,
                new RelayCommand(Close)));
        }

        if (toggle2ShortcutKeys != null && toggle2ShortcutKeys.Count > 0)
        {
            shortcutManager.RegisterShortcut(new ShortCut(
                nameof(FullScreenVideoWindow),
                toggle2ShortcutKeys,
                ShortcutCategory.General,
                new RelayCommand(Close)));
        }

        // Handle the Show-Media-Information shortcut locally so the dialog can be
        // opened with the fullscreen window as owner (otherwise it would appear
        // behind the fullscreen window which has the main window as its owner).
        if (showMediaInformationKeys != null && showMediaInformationKeys.Count > 0 && showMediaInformation != null)
        {
            shortcutManager.RegisterShortcut(new ShortCut(
                nameof(FullScreenVideoWindow) + "_ShowMediaInformation",
                showMediaInformationKeys,
                ShortcutCategory.General,
                new RelayCommand(() => showMediaInformation(this))));
        }

        // Honor the user-configured video shortcuts (jump back/forward, play/pause,
        // brightness, etc.) by registering them on the local shortcut manager.
        // The commands themselves come from the main view model and operate on
        // the fullscreen player because GetVideoPlayerControl() returns it while
        // fullscreen is open.
        if (extraBindings != null)
        {
            foreach (var (name, keys, command) in extraBindings)
            {
                if (keys == null || keys.Count == 0)
                {
                    continue;
                }

                shortcutManager.RegisterShortcut(new ShortCut(
                    nameof(FullScreenVideoWindow) + "_" + name,
                    keys,
                    ShortcutCategory.General,
                    command));
            }
        }

        // Poll for actual cursor position using platform APIs
        // This works regardless of Avalonia event handling or MPV
        _mouseMoveDetectionTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _mouseMoveDetectionTimer.Tick += (s, e) =>
        {
            try
            {
                var cursorPos = CursorPositionHelper.GetCursorPosition();
                if (cursorPos.HasValue)
                {
                    if (Math.Abs(cursorPos.Value.X - _lastCursorPosition.X) > mouseMovementMinPixels ||
                        Math.Abs(cursorPos.Value.Y - _lastCursorPosition.Y) > mouseMovementMinPixels)
                    {
                        _lastCursorPosition = cursorPos.Value;

                        // Only movement over this window counts - the poll is desktop-wide,
                        // so mouse movement in another app or on another monitor must not
                        // bring the controls back up (issue #13207).
                        if (CursorPositionHelper.IsCursorOverWindow(this, cursorPos.Value))
                        {
                            videoPlayer.NotifyUserActivity();
                        }
                    }
                }
            }
            catch
            {
                // Ignore errors
            }
        };

        // Keep these handlers as fallback if native APIs fail
        grid.PointerMoved += (_, e) =>
        {
            var pos = e.GetCurrentPoint(this);
            if (Math.Abs(pos.Position.X - _lastPointerMovedCursorPosition.X) > mouseMovementMinPixels ||
                Math.Abs(pos.Position.Y - _lastPointerMovedCursorPosition.Y) > mouseMovementMinPixels)
            {
                videoPlayer.NotifyUserActivity();
                _lastPointerMovedCursorPosition = ((int)pos.Position.X, (int)pos.Position.Y);
            }

            videoPlayer.IsFullScreen = true;
        };

        _handleKeyDown = e =>
        {
            // Window-management keys always win — Esc/F11 must close the
            // fullscreen window regardless of user shortcut bindings.
            if (e.Key == Key.Escape || e.Key == Key.F11)
            {
                e.Handled = true;
                Close();
                videoPlayer.NotifyUserActivity();
                return;
            }

            // User-configured shortcuts win over hardcoded defaults. Without
            // this, a user with "1 sec forward" bound to Right would still get
            // a hardcoded 2-second jump (issue #11392).
            shortcutManager.OnKeyPressed(this, e);
            var command = shortcutManager.CheckShortcuts(e, ShortcutCategory.General.ToString());
            if (command != null)
            {
                e.Handled = true;
                command.Execute(null);
                videoPlayer.NotifyUserActivity();
                return;
            }

            // Fallbacks for keys the user hasn't bound to anything.
            // Volume Up/Down stay here because there are no Volume RelayCommands
            // in the main view model — these are the only way to control volume
            // from the keyboard in fullscreen.
            switch (e.Key)
            {
                case Key.Space:
                    videoPlayer.TogglePlayPause();
                    break;
                case Key.Right when e.KeyModifiers == KeyModifiers.None:
                    videoPlayer.Position += 2;
                    break;
                case Key.Left when e.KeyModifiers == KeyModifiers.None:
                    videoPlayer.Position -= 2;
                    break;
                case Key.Up when e.KeyModifiers == KeyModifiers.None:
                    videoPlayer.Volume += 2;
                    break;
                case Key.Down when e.KeyModifiers == KeyModifiers.None:
                    videoPlayer.Volume -= 2;
                    break;
                default:
                    videoPlayer.NotifyUserActivity();
                    return;
            }

            e.Handled = true;
            videoPlayer.NotifyUserActivity();
        };

        _handleKeyUp = e => shortcutManager.OnKeyReleased(this, e);
        KeyDown += (_, e) => _handleKeyDown(e);
        KeyUp += (_, e) => _handleKeyUp(e);

        videoPlayer.FullscreenCollapseRequested += Close;

        Closing += (_, _) =>
        {
            onClose?.Invoke();
            _mouseMoveDetectionTimer?.Stop();
            _mouseMoveDetectionTimer = null;
            videoPlayer.FullscreenCollapseRequested -= Close;
            videoPlayer.VideoPlayer.CloseFile();

            // A fresh player is built for every fullscreen session and this one is never used
            // again, so destroy it instead of only unloading the file - otherwise each enter/leave
            // fullscreen leaked a live player core plus its 50 ms position timer (same root cause
            // as issue #13048). onClose above has already copied position and volume back to the
            // docked player.
            // Done from Closing, not Closed: Avalonia detaches the visual tree - which fires the
            // OpenGL deinit, the only place mpv's render context can be freed - before it raises
            // Closed. Disposing from Closed marked the player too late, so the deinit was a no-op
            // and every round trip leaked an mpv core with ~600 MiB of VRAM (issue #15971).
            videoPlayer.CloseAndDisposePlayer();
        };

        // Focus explicitly instead of waiting for the first activation: on X11 Avalonia only
        // activates a window when the window manager says so (_NET_WM_STATE_FOCUSED or root
        // _NET_ACTIVE_WINDOW), and some don't for this window - Hyprland's XWayland gives it the
        // X focus but never reports it active. Escape and the arrow keys then went to the main
        // window, where they could even walk the main menu (issue #16039).
        Opened += (_, _) => FocusVideo();
        Loaded += async(_, _) =>
        {
            WindowState = WindowState.Maximized;
            WindowState = WindowState.FullScreen;
            FocusVideo();

            // Start polling for cursor movement
            _mouseMoveDetectionTimer?.Start();

            // Open where the user was rather than at 0:00 - going fullscreen otherwise shows the
            // start of the video for a moment and then jumps back (issue #13329).
            await videoPlayer.Open(videoFileName, position);
            await videoPlayer.WaitForPlayersReadyAsync();

            // The freshly opened player starts at 0:00; seek back to where the user was. The seek
            // doesn't reliably stick right after the player reports ready — it can leave fullscreen
            // sitting at the beginning, most visibly when paused on an empty stretch of the timeline
            // where nothing else re-seeks afterwards. Settle briefly and re-apply, the same pattern
            // used by the startup file-restore and Reopen paths.
            await Task.Delay(200);

            // Closing the window while the open sequence above was still awaiting has already
            // run the Closed handler and disposed the player - don't keep driving it (#13083).
            if (videoPlayer.IsDisposed)
            {
                return;
            }

            videoPlayer.VideoPlayer.Pause();
            videoPlayer.SeekTo(position);
            videoPlayer.Volume = volume;

            // Position and volume are not the only state the fresh player starts over with -
            // let the caller re-apply whatever else it tracks (the selected audio track, #12844).
            onPlayerReady?.Invoke(videoPlayer);

            Dispatcher.UIThread.Post(async () =>
            {
                if (videoPlayer.IsDisposed)
                {
                    return;
                }

                // Re-seeks until the player reports it arrived, and only then lets a rebuild
                // reading from this control get the live position again (issue #14218). mpv can
                // still be loading here, and handing a rebuild the 0 of a player that never
                // reached the target is the rewind that guard exists to prevent - which a single
                // extra re-apply, as this did, cannot promise (issue #14741).
                await videoPlayer.RestorePositionAsync(position);
            });
        };
    }

    /// <summary>
    /// Moves keyboard focus into this window, so the following keys arrive here directly.
    /// </summary>
    public void FocusVideo() => _grid.Focus();

    /// <summary>
    /// Handles a key that went to the main window while this window should have had it.
    /// </summary>
    public void HandleForwardedKeyDown(KeyEventArgs e) => _handleKeyDown(e);

    /// <summary>
    /// Handles a key release that went to the main window while this window should have had it.
    /// </summary>
    public void HandleForwardedKeyUp(KeyEventArgs e) => _handleKeyUp(e);
}
