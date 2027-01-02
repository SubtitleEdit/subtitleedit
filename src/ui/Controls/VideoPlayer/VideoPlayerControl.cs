using Avalonia;
using Avalonia.Animation;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.VideoPlayers;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using Optris.Icons.Avalonia;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Nikse.SubtitleEdit.Controls.VideoPlayer
{
    public partial class VideoPlayerControl : UserControl
    {
        public static readonly StyledProperty<double> VolumeProperty =
            AvaloniaProperty.Register<VideoPlayerControl, double>(nameof(Volume), 100);

        public static readonly StyledProperty<string> ProgressTextProperty =
            AvaloniaProperty.Register<VideoPlayerControl, string>(nameof(ProgressText), default!);

        public static readonly StyledProperty<IReadOnlyList<string>?> PlaybackSpeedsProperty =
            AvaloniaProperty.Register<VideoPlayerControl, IReadOnlyList<string>?>(nameof(PlaybackSpeeds));

        [GeneratedStyledProperty]
        public partial Control? PlayerContent { get; set; }

        /// <summary>
        /// Theme art shown in the video area while no video is loaded.
        /// </summary>
        public IImage? EmptyBackground
        {
            get => _emptyBackground.Source;
            set
            {
                _emptyBackground.Source = value;
                UpdateEmptyBackground();
            }
        }

        private readonly Image _emptyBackground;
        private readonly EmptyVideoBackdrop _animatedBackdrop;
        private string? _backdropTheme;
        private bool _animateBackdrop;

        internal void RefreshThemeBackdrop()
        {
            _backdropTheme = UiTheme.ThemeName;
            _animateBackdrop = Se.Settings.Appearance.AnimateEmptyVideoBackdrop;
            EmptyBackground = UiTheme.GetThemeArt(UiTheme.VideoBackgroundFileName);
        }

        // From the start of Open until Close - the file name is only set once the file is loaded
        private bool _hasVideo;

        private void UpdateEmptyBackground()
        {
            var showForest = _backdropTheme == UiTheme.ThemeNameBrownForest;
            var showArt = !_hasVideo && (_emptyBackground.Source != null || showForest || _animateBackdrop);
            _emptyBackground.IsVisible = showArt && !showForest && _emptyBackground.Source != null;
            var fallback = showArt && !showForest && _emptyBackground.Source == null
                ? (Color?)UiTheme.GetThemeBackgroundColor()
                : null;
            _animatedBackdrop.Update(showArt ? _backdropTheme : null, _animateBackdrop, fallback);

            // A native player window (mpv "wid" - the Windows default - and VLC) is drawn on top
            // of everything Avalonia draws, so it is hidden while the art shows. A presenter hidden
            // before its first measure never creates its child, so the native window and the mpv
            // core in it only come up when a video opens (#16513); hiding one that already exists
            // just hides the window. The presenter is hidden rather than the control itself, as
            // mpv's Linux resize workaround toggles the control's own IsVisible.
            if (_contentPresenter != null && PlayerContent is NativeControlHost)
            {
                _contentPresenter.IsVisible = !showArt;
            }
        }

        public double Volume
        {
            get => GetValue(VolumeProperty);
            set
            {
                if (value < 0)
                {
                    value = 0;
                }
                else if (value > _videoPlayerInstance.VolumeMaximum)
                {
                    value = _videoPlayerInstance.VolumeMaximum;
                }

                SetValue(VolumeProperty, value);
                _videoPlayerInstance.Volume = value;
            }
        }

        /// <summary>
        /// Video position in seconds.
        /// </summary>
        [GeneratedStyledProperty]
        public partial double Position { get; set; }

        [GeneratedStyledProperty]
        public partial double Duration { get; set; }

        public string ProgressText
        {
            get => GetValue(ProgressTextProperty);
            set => SetValue(ProgressTextProperty, value);
        }

        private readonly TextBlock _textBlockVideoFileName;
        private readonly TextBlock _textBlockPlayerName;
        private readonly TextBlock _textBlockProgress;

        [GeneratedStyledProperty]
        public partial ICommand PlayCommand { get; set; }

        [GeneratedStyledProperty]
        public partial ICommand StopCommand { get; set; }

        [GeneratedStyledProperty]
        public partial ICommand FullScreenCommand { get; set; }

        [GeneratedStyledProperty]
        public partial ICommand? PreviousSubtitleCommand { get; set; }

        [GeneratedStyledProperty]
        public partial ICommand? NextSubtitleCommand { get; set; }

        [GeneratedStyledProperty]
        public partial ICommand? ToggleSubtitlesCommand { get; set; }

        [GeneratedStyledProperty]
        public partial ICommand? CycleVideoFlipCommand { get; set; }

        /// <summary>
        /// Whether the subtitles are shown on the video - the checked state of the toggle
        /// subtitles button. Set by the owner after <see cref="ToggleSubtitlesCommand"/> runs.
        /// </summary>
        [GeneratedStyledProperty(DefaultValue = true)]
        public partial bool SubtitlesOnVideoIsVisible { get; set; }

        /// <summary>
        /// The previous/next subtitle and toggle subtitles buttons need the main window's
        /// subtitle, so only its players (and the controls preview) show them - when the
        /// controls layout does (#16047).
        /// </summary>
        [GeneratedStyledProperty]
        public partial bool SubtitleButtonsIsVisible { get; set; }

        /// <summary>
        /// Runs with the picked speed (e.g. "1.4x") from the playback speed button's menu (#16306).
        /// The owner keeps the speed, and sets <see cref="PlaybackSpeedText"/> when it changes.
        /// </summary>
        [GeneratedStyledProperty]
        public partial ICommand? PlaybackSpeedCommand { get; set; }

        /// <summary>
        /// The speeds offered in the playback speed button's menu, e.g. "0.2x" ... "3.0x".
        /// </summary>
        public IReadOnlyList<string>? PlaybackSpeeds
        {
            get => GetValue(PlaybackSpeedsProperty);
            set => SetValue(PlaybackSpeedsProperty, value);
        }

        /// <summary>
        /// The playback speed button needs an owner that keeps the speed (the main window's
        /// players and the controls preview) - shown when the controls layout does too (#16306).
        /// </summary>
        [GeneratedStyledProperty]
        public partial bool PlaybackSpeedIsVisible { get; set; }

        /// <summary>
        /// The current speed shown on the playback speed button - set by the owner.
        /// </summary>
        [GeneratedStyledProperty(DefaultValue = "1.0x")]
        public partial string PlaybackSpeedText { get; set; }

        [GeneratedStyledProperty]
        public partial bool StopIsVisible { get; set; }

        [GeneratedStyledProperty]
        public partial bool FullScreenIsVisible { get; set; }

        private bool _isFullScreen = false;

        public event Action<bool>? IsFullScreenChanged;

        public bool IsFullScreen
        {
            get => _isFullScreen;
            set
            {
                if (_isFullScreen == value)
                {
                    return;
                }

                _buttonFullScreenCollapse.IsVisible = value;
                _buttonFullScreen.IsVisible = !value;
                _isFullScreen = value;
                ApplyFullScreenLayout();

                // Start or stop the auto-hide mechanism based on full screen state
                if (value)
                {
                    StartAutoHideControls();
                }
                else
                {
                    StopAutoHideControls();
                    ShowControls();
                }

                IsFullScreenChanged?.Invoke(value);
            }
        }

        public bool IsPlaying => _videoPlayerInstance.IsPlaying;

        public IVideoPlayer VideoPlayer => _videoPlayerInstance;
        public bool VideoPlayerDisplayTimeLeft { get; set; }

        double _positionIgnore = -1;
        double _volumeIgnore = -1;
        private readonly Button _buttonPlay;
        private readonly Button _buttonFullScreen;
        private readonly Button _buttonFullScreenCollapse;
        private readonly Button _buttonStop;
        private readonly Button _buttonPreviousSubtitle;
        private readonly Button _buttonNextSubtitle;
        private readonly NonSpaceToggleButton _buttonToggleSubtitles;
        private readonly Button _buttonCycleVideoFlip;
        private readonly Button _buttonPlaybackSpeed;
        private readonly StackPanel _panelFullScreen;
        private readonly Slider _sliderPosition;
        private readonly StackPanel _panelVolume;
        private int _captionColumn; // the position slider's (star) column, where the captions start
        private bool _isVideoFileNameLeftOfPositionText;
        private bool _isPositionSliderOnOwnRow; // above the other controls, when they leave it too little width
        private double _positionSliderSpacing;
        private readonly Icon _iconVolume;
        private UiTickPump? _positionTimer; // posted ticks, not a DispatcherTimer - see UiTickPump
        private int _slowPollCounter;
        private IVideoPlayer _videoPlayerInstance;
        private string _videoFileName;

        // Duration ffmpeg reported for the open file, 0 when unknown. MPEG transport/program
        // streams store no duration, so mpv estimates one and re-estimates it after seeks -
        // a 1.5 h TV recording could jump to 8 h mid-scrub and squash the slider (#15740).
        // When set, it replaces the player's value for the slider range and total time.
        private double _probedDuration;
        private int _durationProbeGeneration;
        private readonly Grid _gridProgress; // Reference to the controls grid
        private readonly LayoutTransformControl _controlsScale; // scales the controls up in full screen
        private readonly Border _controlsBar; // holds the controls; fades, and overlays the video in full screen
        private readonly Grid _mainGrid;
        private Popup? _controlsPopup; // hosts the controls over a native player in full screen
        private bool _controlsInPopup;
        private int _controlsHideVersion;
        private DispatcherTimer? _autoHideTimer;
        private bool _isPlaybackSpeedMenuOpen;

        // True while the user is dragging (or arrow-keying) the position slider. The position
        // timer must leave the slider alone for as long as it is set - see StartPositionTimer.
        private bool _isUserMovingPositionSlider;
        private ContentPresenter? _contentPresenter;

        // Where an in-flight open+restore sequence is heading. See PositionForRestore.
        private double? _pendingRestorePositionSeconds;

        // How close the player has to be to the restore target to count as arrived. Same value
        // for the arrival check in the position tick and for EndPositionRestoreIfArrived.
        private const double PositionRestoreArrivedToleranceSeconds = 0.5;

        /// <summary>
        /// The position another player should be handed when this control is thrown away and
        /// rebuilt (layout rebuild, dock/undock, fullscreen) - the pending restore target while
        /// an open+restore sequence is still in flight, and the live <see cref="Position"/>
        /// otherwise.
        /// <para>
        /// Never sample <see cref="Position"/> for that: <see cref="Open"/> zeroes the position
        /// display before loading, and a freshly created player reports 0 until its core is up
        /// and playback has restarted, so anything reading the live position during that window
        /// (half a second plus the load, easily seconds on a big file) carries 0 forward and
        /// rewinds the video to the start. Settings -> Apply -> OK does exactly that: Apply
        /// rebuilds the player and OK rebuilds it again while the first restore is still
        /// running (issue #14218).
        /// </para>
        /// </summary>
        internal double PositionForRestore => _pendingRestorePositionSeconds ?? Position;

        // When the pending restore was announced (Stopwatch ticks), and whether the sequence that
        // announced it is still trying to get there. See PositionRestoreHoldSeconds.
        private long _pendingRestoreStartedTs;
        private bool _positionRestoreInFlight;

        // An open+restore sequence is a bounded ready wait plus a bounded run of seeks (8 s at the
        // defaults); past this the player is not going to arrive and the hold must let go.
        private const double PositionRestoreHoldMaxSeconds = 10;

        /// <summary>
        /// Where the play-head should be shown while an open+restore sequence is still in flight,
        /// or null when the live position is the truth. A player that is still loading reports 0,
        /// and anything that follows the live position through that window - the waveform cursor,
        /// the centered waveform scroll, "select current subtitle" - jumps to the start of the
        /// video and back on every layout rebuild, dock/undock and fullscreen (issue #15027).
        /// <para>
        /// Unlike <see cref="PositionForRestore"/>, which deliberately keeps its target after a
        /// restore that ran out of time, this lets go then - and after a hard cap for a sequence
        /// nothing ever ended: a display held on a target the player never reaches would sit
        /// frozen through playback.
        /// </para>
        /// </summary>
        internal double? PositionRestoreHoldSeconds
        {
            get
            {
                if (!_positionRestoreInFlight || IsDisposed || _pendingRestorePositionSeconds is not { } pending)
                {
                    return null;
                }

                var elapsedSeconds = (Stopwatch.GetTimestamp() - _pendingRestoreStartedTs) / (double)Stopwatch.Frequency;
                if (elapsedSeconds > PositionRestoreHoldMaxSeconds)
                {
                    _positionRestoreInFlight = false;
                    return null;
                }

                return pending;
            }
        }

        /// <summary>
        /// Announces that an open+restore sequence heading for <paramref name="seconds"/> has
        /// started, so <see cref="PositionForRestore"/> reports that target instead of the 0 the
        /// not-yet-loaded player reports. <see cref="Open"/> calls this itself when given a start
        /// position; callers that seek only after the open (the layout rebuild) call it first.
        /// The pending value is dropped by <see cref="EndPositionRestore"/> /
        /// <see cref="EndPositionRestoreIfArrived"/> and, as a safety net for restores that are
        /// abandoned without one, as soon as the player actually reports the restored position.
        /// </summary>
        internal void BeginPositionRestore(double seconds)
        {
            if (seconds > 0)
            {
                _pendingRestorePositionSeconds = seconds;
                _pendingRestoreStartedTs = Stopwatch.GetTimestamp();
                _positionRestoreInFlight = true;
            }
        }

        /// <summary>
        /// Ends the restore announced by <see cref="BeginPositionRestore"/>: the player is where
        /// it should be, so <see cref="PositionForRestore"/> follows the live position again.
        /// </summary>
        internal void EndPositionRestore()
        {
            _pendingRestorePositionSeconds = null;
            _positionRestoreInFlight = false;
        }

        /// <summary>
        /// Ends the restore announced by <see cref="BeginPositionRestore"/> only if the player
        /// has actually arrived there. A restore sequence runs a fixed number of seeks after a
        /// bounded ready wait, so it can run out while mpv is still loading (a big file, a busy
        /// machine) - and ending the restore there hands <see cref="PositionForRestore"/> back to
        /// a player that is still reporting 0, which is exactly the rewind
        /// <see cref="BeginPositionRestore"/> exists to prevent (issue #14218). Keeping the target
        /// in that case costs nothing: the position tick drops it the moment the player does
        /// land, and until then the target is a far better answer for a rebuild than the 0 of a
        /// player that never got where it was told to go.
        /// </summary>
        internal void EndPositionRestoreIfArrived()
        {
            // A torn-down player throws rather than reporting a position, and it has nothing left
            // to say about where the video is anyway - leave the target alone (issue #13083).
            if (IsDisposed)
            {
                return;
            }

            if (_pendingRestorePositionSeconds is { } pending &&
                HasPlayerArrivedAtUiPosition(pending))
            {
                EndPositionRestore();
            }
        }

        /// <summary>
        /// A seek issued while an open+restore sequence is still in flight moves where the user
        /// wants to be, so the pending target follows it. Dropping the target instead would
        /// reopen the issue #14218 rewind (a still-loading player reports 0); keeping the old
        /// one would make the next rebuild jump back to a spot the user has already left. The
        /// restore sequence's own seeks re-announce the unchanged target, and the position tick
        /// still ends the restore once the player lands near the (re)target.
        /// </summary>
        private void RetargetPositionRestore(double seconds)
        {
            if (_pendingRestorePositionSeconds != null)
            {
                _pendingRestorePositionSeconds = seconds;
            }
        }

        private void NotifyPositionChanged(double newPosition)
        {
            if (Math.Abs(_positionIgnore - newPosition) < 0.001)
            {
                return;
            }

            // Only a control that knows its duration reports trustworthy values here: until it is
            // published, the bound position slider clamps every write, so this fires with the
            // clamped echo of the restore sequence's own seeks - retargeting on that would hand
            // the pending target the near-0 the guard exists to keep out (issue #14218).
            if (Duration > 0)
            {
                RetargetPositionRestore(newPosition);
            }

            // First update our property
            Position = newPosition;

            _videoPlayerInstance.Position = UiToPlayerSeconds(newPosition);

            // Then notify listeners like the ViewModel
            PositionChanged?.Invoke(newPosition);
        }

        /// <summary>
        /// UI position values (the <see cref="Position"/> property, the sliders, the waveform
        /// time axis) run on the SMPTE drop-frame clock while <see cref="IsSmpteTimingEnabled"/>:
        /// every read from the player is compressed by 1000/1001 (the position timer below, the
        /// view model's playhead estimator, the waveform peaks). A seek must expand the UI value
        /// back to the player's real clock, or every seek lands 0.1% early - proportional to the
        /// absolute position, about a second per 17 minutes - and the playhead pin, whose arrive
        /// check compares in UI space, then snaps the cursor back once its timeout expires.
        /// </summary>
        private double UiToPlayerSeconds(double seconds)
        {
            return IsSmpteTimingEnabled ? seconds * 1001.0 / 1000.0 : seconds;
        }

        private bool HasPlayerArrivedAtUiPosition(double seconds)
        {
            return Math.Abs(_videoPlayerInstance.Position - UiToPlayerSeconds(seconds)) < PositionRestoreArrivedToleranceSeconds;
        }

        public void SetPosition(double seconds)
        {
            Position = seconds;
        }

        /// <summary>
        /// Lets external position sliders that are bound to <see cref="Position"/> (the
        /// waveform toolbar's) join the same mid-drag gate as this control's own slider:
        /// while set, the position timer leaves <see cref="Position"/> alone, so the timer
        /// can't yank the dragged thumb back to mpv's not-yet-seeked position (issue #13910
        /// - fixing only the built-in slider left the toolbar slider fighting the timer).
        /// </summary>
        public void SetUserMovingPositionSlider(bool moving)
        {
            _isUserMovingPositionSlider = moving;
        }

        public void SetPositionDisplayOnly(double seconds)
        {
            _positionIgnore = seconds;
            Position = seconds;
        }

        /// <summary>
        /// Seeks the player and moves the position display with it. Prefer this over assigning
        /// <see cref="Position"/> when the seek must happen: the styled property drops an
        /// assignment equal to the value it already holds, so a caller landing on the spot the
        /// display happens to show (a frame step parking back where the last tick reported)
        /// would silently never reach the player.
        /// </summary>
        public void SeekTo(double seconds)
        {
            RetargetPositionRestore(seconds);
            SetPositionDisplayOnly(seconds);
            _videoPlayerInstance.Position = UiToPlayerSeconds(seconds);
        }

        /// <summary>
        /// Seeks to a subtitle's start so the video shows the subtitle's first frame - a plain
        /// <see cref="Position"/> assignment can land on the frame before it, showing the
        /// previous line or nothing (#17495). Otherwise it behaves like assigning
        /// <see cref="Position"/>, including the <see cref="PositionChanged"/> notification, and
        /// it also seeks when the display already shows <paramref name="seconds"/>.
        /// </summary>
        public void SeekToSubtitleStart(double seconds)
        {
            if (Duration > 0)
            {
                RetargetPositionRestore(seconds);
            }

            SetPositionDisplayOnly(seconds);
            _videoPlayerInstance.SeekToSubtitleStart(UiToPlayerSeconds(seconds));
            PositionChanged?.Invoke(seconds);
        }

        public int ContentWidth => _contentPresenter?.Bounds.Width > 0 ? (int)_contentPresenter.Bounds.Width : 0;
        public int ContentHeight => _contentPresenter?.Bounds.Height > 0 ? (int)_contentPresenter.Bounds.Height : 0;

        public VideoPlayerControl(IVideoPlayer videoPlayerInstance)
        {
            // A named region, so a screen reader user can jump to the player and hears where
            // its buttons and sliders belong (#12087).
            this.WithAccessibleGroup(Se.Language.General.VideoPlayer);

            // A right to left UI language sets the whole window to RightToLeft, which
            // mirrors every visual, including this video surface (the picture and any
            // overlay would render flipped). Pin the player to left to right so the
            // video is never mirrored regardless of the UI language.
            FlowDirection = Avalonia.Media.FlowDirection.LeftToRight;

            _videoPlayerInstance = videoPlayerInstance;
            _videoFileName = string.Empty;

            var mainGrid = new Grid
            {
                RowDefinitions = new RowDefinitions("*,Auto"), // video + controls
                Background = Brushes.Transparent // Enable hit testing for pointer events
            };
            _mainGrid = mainGrid;

            // PlayerContent
            var contentPresenter = new ContentPresenter
            {
                [!ContentPresenter.ContentProperty] = this[!PlayerContentProperty],
                Background = new SolidColorBrush(Colors.Black),
            };
            _contentPresenter = contentPresenter;
            mainGrid.Children.Add(contentPresenter);
            Grid.SetRow(contentPresenter, 0);

            _emptyBackground = new Image
            {
                Stretch = Stretch.UniformToFill,
                IsHitTestVisible = false,
                IsVisible = false,
            };
            mainGrid.Children.Add(_emptyBackground);
            Grid.SetRow(_emptyBackground, 0);
            _animatedBackdrop = new EmptyVideoBackdrop();
            mainGrid.Children.Add(_animatedBackdrop);
            Grid.SetRow(_animatedBackdrop, 0);

            // Row with buttons + position slider + volume slider - the columns are made by
            // ApplyControlsLayout, from the user's order and visibility (#15286)
            _gridProgress = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,Auto,Auto"), // slider, optional separate time code, controls
                Margin = new Thickness(10, 4)
            };

            // In full screen the controls are scaled up, laid over the video when the player
            // allows it, and fade in and out instead of popping (#16306) - see ApplyFullScreenLayout.
            _controlsScale = new LayoutTransformControl { Child = _gridProgress };
            _controlsBar = new Border
            {
                Child = _controlsScale,
                ClipToBounds = true, // the position slider's trimmed blank space must not cover the video
                VerticalAlignment = VerticalAlignment.Bottom,
                Transitions =
                [
                    new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(ControlsFadeMilliseconds) },
                ],
            };
            Grid.SetRow(_controlsBar, 1);
            mainGrid.Children.Add(_controlsBar);

            // Attach a tunnel handler so we see clicks even if child handles them.
            mainGrid.AddHandler(InputElement.PointerPressedEvent, OnMainGridPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
            // Release handler is on `this` (not mainGrid) so it still fires when the pointer
            // is captured to this control — routing wouldn't reach mainGrid in that case.
            this.AddHandler(InputElement.PointerReleasedEvent, OnMainGridPointerReleased, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
            // Scrub the video by scrolling the mouse wheel over the video surface (issue #11080).
            this.AddHandler(InputElement.PointerWheelChangedEvent, OnVideoWheelChanged, RoutingStrategies.Bubble, handledEventsToo: true);

            // Play
            // NonSpaceButton: a focused Button would otherwise consume/duplicate the global
            // play/pause Space shortcut once clicked with the mouse (issue #12759).
            _buttonPlay = new NonSpaceButton
            {
                VerticalAlignment = VerticalAlignment.Center,
                [AutomationProperties.NameProperty] = Se.Language.General.Play,
            };
            Attached.SetIcon(_buttonPlay, "fa-solid fa-play");
            _buttonPlay.Click += (_, _) =>
            {
                var wasPlaying = _videoPlayerInstance.IsPlaying;
                PlayPauseRequested?.Invoke(wasPlaying);
                _videoPlayerInstance.PlayOrPause();
            };
            _buttonPlay.Bind(Button.CommandProperty, new Binding
            {
                Path = nameof(PlayCommand),
                Source = this
            });
            if (Se.Settings.Appearance.ShowHints)
            {
                ToolTip.SetTip(_buttonPlay, Se.Language.General.Play);
            }


            // Stop
            var buttonStop = new NonSpaceButton
            {
                VerticalAlignment = VerticalAlignment.Center,
                [AutomationProperties.NameProperty] = Se.Language.General.Stop,
            };
            buttonStop.Bind(Button.IsVisibleProperty, new Binding
            {
                Path = nameof(StopIsVisible),
                Source = this
            });
            Attached.SetIcon(buttonStop, "fa-solid fa-stop");
            buttonStop.Click += (_, _) =>
            {
                _videoPlayerInstance.Stop();
                StopRequested?.Invoke();
            };
            if (Se.Settings.Appearance.ShowHints)
            {
                ToolTip.SetTip(buttonStop, Se.Language.General.Stop);
            }
            _buttonStop = buttonStop;
            buttonStop.Bind(Button.CommandProperty, new Binding
            {
                Path = nameof(StopCommand),
                Source = this
            });

            // Previous/next subtitle and toggle subtitles on the video (#16047)
            _buttonPreviousSubtitle = MakeSubtitleButton(
                new NonSpaceButton(),
                Se.Language.Options.Settings.VideoControlsPreviousSubtitle,
                "fa-solid fa-backward-step",
                nameof(PreviousSubtitleCommand));
            _buttonNextSubtitle = MakeSubtitleButton(
                new NonSpaceButton(),
                Se.Language.Options.Settings.VideoControlsNextSubtitle,
                "fa-solid fa-forward-step",
                nameof(NextSubtitleCommand));
            // Checked (and a filled icon) while the subtitles are shown on the video.
            _buttonToggleSubtitles = MakeSubtitleButton(
                new NonSpaceToggleButton(),
                Se.Language.Video.ToggleSubtitlesOnVideoPlayer,
                "fa-solid fa-closed-captioning",
                nameof(ToggleSubtitlesCommand));
            _buttonToggleSubtitles.Bind(ToggleButton.IsCheckedProperty, new Binding
            {
                Path = nameof(SubtitlesOnVideoIsVisible),
                Source = this,
                Mode = BindingMode.OneWay,
            });

            // Off, horizontal, vertical, both - the main window's players only, like the
            // subtitle buttons, as the command is the main window's (#17012).
            _buttonCycleVideoFlip = MakeSubtitleButton(
                new NonSpaceButton(),
                Se.Language.Video.CycleVideoFlip,
                "fa-solid fa-arrows-left-right",
                nameof(CycleVideoFlipCommand));

            // Playback speed, e.g. "1.0x" - a click opens a menu with the speeds (#16306).
            _buttonPlaybackSpeed = new NonSpaceButton
            {
                VerticalAlignment = VerticalAlignment.Center,
                [AutomationProperties.NameProperty] = Se.Language.General.PlaybackSpeed,
            };
            _buttonPlaybackSpeed.Bind(IsVisibleProperty, new Binding
            {
                Path = nameof(PlaybackSpeedIsVisible),
                Source = this
            });
            _buttonPlaybackSpeed.Bind(ContentControl.ContentProperty, new Binding
            {
                Path = nameof(PlaybackSpeedText),
                Source = this
            });
            if (Se.Settings.Appearance.ShowHints)
            {
                ToolTip.SetTip(_buttonPlaybackSpeed, Se.Language.General.PlaybackSpeed);
            }
            _buttonPlaybackSpeed.Click += (_, _) => ShowPlaybackSpeedMenu();

            // Fullscreen
            _buttonFullScreen = new NonSpaceButton
            {
                [AutomationProperties.NameProperty] = Se.Language.General.FullScreen,
            };
            _buttonFullScreen.Bind(IsVisibleProperty, new Binding
            {
                Path = nameof(FullScreenIsVisible),
                Source = this
            });
            Attached.SetIcon(_buttonFullScreen, "fa-solid fa-expand");
            _buttonFullScreen.Click += (_, _) => FullscreenRequested?.Invoke();
            if (Se.Settings.Appearance.ShowHints)
            {
                ToolTip.SetTip(_buttonFullScreen, Se.Language.General.FullScreen);
            }
            _buttonFullScreen.Bind(Button.CommandProperty, new Binding
            {
                Path = nameof(FullScreenCommand),
                Source = this
            });


            _buttonFullScreenCollapse = new NonSpaceButton()
            {
                IsVisible = false,
                [AutomationProperties.NameProperty] = Se.Language.General.ExitFullScreen,
            };
            Attached.SetIcon(_buttonFullScreenCollapse, "fa-solid fa-compress");
            _buttonFullScreenCollapse.Click += (_, _) => FullscreenCollapseRequested?.Invoke();
            if (Se.Settings.Appearance.ShowHints)
            {
                ToolTip.SetTip(_buttonFullScreenCollapse, Se.Language.General.ExitFullScreen);
            }

            // Full screen and exit full screen share a spot - only one of them is shown.
            _panelFullScreen = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _buttonFullScreen, _buttonFullScreenCollapse },
            };

            var sliderPosition = new Slider
            {
                Minimum = 0,
                ZIndex = -1, // its trimmed blank space must not cover the buttons
                [AutomationProperties.NameProperty] = Se.Language.General.VideoPosition,
            };
            if (Se.Settings.Appearance.ShowHints)
            {
                ToolTip.SetTip(sliderPosition, Se.Language.General.VideoPosition);

                // Show the hovered timestamp in the tooltip, in the current time code mode.
                // Avalonia's Slider centers the thumb on the value point, so the effective
                // value-range track is narrower than the slider by one thumb width — we have
                // to match that mapping or the hint reads later than the actual click target.
                const double thumbWidth = 14.0;
                sliderPosition.AddHandler(PointerMovedEvent, (_, e) =>
                {
                    var available = sliderPosition.Bounds.Width - thumbWidth;
                    if (available <= 0 || Duration <= 0)
                    {
                        return;
                    }

                    var x = e.GetPosition(sliderPosition).X - thumbWidth / 2;
                    var ratio = Math.Clamp(x / available, 0.0, 1.0);
                    var hovered = sliderPosition.Minimum + ratio * (sliderPosition.Maximum - sliderPosition.Minimum);
                    ToolTip.SetTip(sliderPosition, FormatPosition(hovered));
                });
            }
            sliderPosition.TemplateApplied += (s, e) =>
            {
                if (e.NameScope.Find<Thumb>("thumb") is Thumb thumb)
                {
                    thumb.Width = 14;
                    thumb.Height = 14;
                }
            };

            sliderPosition.Bind(RangeBase.MaximumProperty, this.GetObservable(DurationProperty));
            sliderPosition.Bind(RangeBase.ValueProperty, this.GetObservable(PositionProperty));

            // Also ensure the control can receive keyboard focus
            sliderPosition.Focusable = true;

            sliderPosition.AddHandler(PointerPressedEvent, (_, _) => _isUserMovingPositionSlider = true, RoutingStrategies.Tunnel);
            sliderPosition.AddHandler(PointerReleasedEvent, (_, _) => _isUserMovingPositionSlider = false, RoutingStrategies.Tunnel);
            sliderPosition.AddHandler(PointerCaptureLostEvent, (_, _) => _isUserMovingPositionSlider = false, RoutingStrategies.Tunnel);
            sliderPosition.AddHandler(KeyDownEvent, (_, e) =>
            {
                if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown)
                {
                    _isUserMovingPositionSlider = true;
                }
            }, RoutingStrategies.Tunnel);
            sliderPosition.AddHandler(KeyUpEvent, (_, _) => _isUserMovingPositionSlider = false, RoutingStrategies.Tunnel);

            // For any direct value changes
            sliderPosition.ValueChanged += (s, e) =>
            {
                NotifyPositionChanged(e.NewValue);
                if (_isUserMovingPositionSlider)
                {
                    UserSeeked?.Invoke(e.NewValue);
                }
            };

            _sliderPosition = sliderPosition;

            _iconVolume = new Icon
            {
                Value = "fa-solid fa-volume-up",
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            };

            var sliderVolume = new Slider
            {
                Minimum = 0,
                Maximum = videoPlayerInstance.VolumeMaximum,
                Width = 80,
                VerticalAlignment = VerticalAlignment.Center,
                Focusable = true,
                [AutomationProperties.NameProperty] = Se.Language.General.Volume,
            };
            if (Se.Settings.Appearance.ShowHints)
            {
                ToolTip.SetTip(sliderVolume, Se.Language.General.Volume);
            }
            sliderVolume.TemplateApplied += (s, e) =>
            {
                if (e.NameScope.Find<Thumb>("thumb") is Thumb thumb)
                {
                    thumb.Width = 14;
                    thumb.Height = 14;
                }
            };
            sliderVolume.Bind(RangeBase.ValueProperty, this.GetObservable(VolumeProperty));

            sliderVolume.ValueChanged += (s, e) =>
            {
                if (_volumeIgnore == e.NewValue)
                {
                    return;
                }

                Volume = e.NewValue;
                _videoPlayerInstance.Volume = e.NewValue;
                VolumeChanged?.Invoke(e.NewValue);
                SetVolumeIcon(e.NewValue < 0.0001);

                ToolTip.SetTip(sliderVolume, $"{Se.Language.General.Volume} {sliderVolume.Value:0}%");
            };

            _panelVolume = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { _iconVolume, sliderVolume },
            };


            // ProgressText
            var progressText = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                FontSize = UiUtil.ScaledFontSize(12),
                FontWeight = FontWeight.Bold,
                FontFeatures = FontFeatureCollection.Parse("tnum"),
            };
            _textBlockProgress = progressText;
            progressText.Bind(TextBlock.TextProperty, this.GetObservable(ProgressTextProperty));
            ProgressText = string.Empty;
            progressText.PointerPressed += (_, _) => ToggleDisplayProgressTextModeRequested?.Invoke();

            _textBlockPlayerName = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right,
                FontSize = UiUtil.ScaledFontSize(9),
                FontWeight = FontWeight.Bold,
                Opacity = 0.6,
            };

            _textBlockVideoFileName = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Right,
                FontSize = UiUtil.ScaledFontSize(9),
                FontWeight = FontWeight.Bold,
                Opacity = 0.6,
                TextAlignment = TextAlignment.Right,
                // Trim from the start so the file extension stays visible (e.g. "…movie.mkv").
                TextTrimming = TextTrimming.PrefixCharacterEllipsis,
                MaxLines = 1,
            };
            ApplyControlsLayout(Se.Settings.Video.ControlsItems);
            IsFileNameHidden = UiUtil.HideFileNames;
            _textBlockVideoFileName.PointerPressed += (_, e) => { VideoFileNamePointerPressed?.Invoke(e); };

            // Resize the file-name label with the window: cap its width to the space to the
            // right of the centered position/duration text so it fills what's available
            // without overlapping that text. Recompute both when the controls grow/shrink
            // (window resize) and when the progress text changes size — the latter covers
            // startup, where the progress text is still empty when the grid is first laid out.
            // LayoutUpdated also covers buttons being shown or hidden.
            _gridProgress.LayoutUpdated += (_, _) => UpdateVideoFileNameMaxWidth();
            _textBlockProgress.SizeChanged += (_, _) => UpdateVideoFileNameMaxWidth();

            Content = mainGrid;

            sliderPosition.Maximum = 1;
            sliderPosition.Value = 0;

            sliderVolume.Maximum = LibMpvDynamicPlayer.MaxVolume;
            sliderVolume.Value = 50;

            // Attach keyboard event handler to detect keyboard activity
            this.KeyDown += OnKeyDown;
        }

        // Raised when the user clicks the video surface (row 0), not the controls row.
        public event EventHandler<PointerPressedEventArgs>? SurfacePointerPressed;

        // Enable/disable click-to-toggle behavior (default on)
        public bool ClickToTogglePlay { get; set; } = true;

        // Mouse wheel / trackpad scroll over the video seeks (default on)
        public bool WheelToSeek { get; set; } = true;
        public bool IsSmpteTimingEnabled { get; set; }

        /// <summary>
        /// Shows "FC" after the time code while only the front center audio channel plays (#17233).
        /// </summary>
        public bool IsFrontCenterAudioOnly { get; set; }

        private bool _surfaceLeftButtonDown;

        private void OnMainGridPointerPressed(object? sender, PointerPressedEventArgs e)
        {
            // Only a left click toggles play or opens a video - right/middle clicks must not
            var props = e.GetCurrentPoint(this).Properties;
            if (props.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
            {
                return;
            }

            // If the click is inside the controls row (_gridProgress), ignore it
            if (IsPointerOverControls(e))
            {
                return;
            }

            _surfaceLeftButtonDown = true;
            e.Pointer.Capture(this);

            // This is a click on the video surface
            SurfacePointerPressed?.Invoke(this, e);

            if (ClickToTogglePlay)
            {
                var wasPlaying = _videoPlayerInstance.IsPlaying;
                PlayPauseRequested?.Invoke(wasPlaying);
                _videoPlayerInstance.PlayOrPause();
                e.Handled = true;
            }

            if (IsFullScreen)
            {
                // Consider this user activity for the auto-hide logic
                OnUserActivity();
            }
        }

        private void OnMainGridPointerReleased(object? sender, PointerReleasedEventArgs e)
        {
            if (!_surfaceLeftButtonDown)
            {
                return;
            }

            _surfaceLeftButtonDown = false;
            var props = e.GetCurrentPoint(this).Properties;
            if (!props.IsLeftButtonPressed)
            {
                e.Pointer.Capture(null);
            }
        }

        // Faded-out full-screen controls don't count: a click there goes to the video.
        private bool IsPointerOverControls(PointerEventArgs e)
        {
            if (!_gridProgress.IsVisible || !_controlsBar.IsVisible || !_controlsBar.IsHitTestVisible)
            {
                return false;
            }

            try
            {
                var ptInControls = e.GetPosition(_gridProgress);
                return ptInControls.X >= 0 && ptInControls.Y >= 0 &&
                       ptInControls.X <= _gridProgress.Bounds.Width &&
                       ptInControls.Y <= _gridProgress.Bounds.Height;
            }
            catch
            {
                return false;
            }
        }

        private void OnVideoWheelChanged(object? sender, PointerWheelEventArgs e)
        {
            if (!WheelToSeek)
            {
                return;
            }

            // Ignore wheel events over the controls row (sliders, buttons).
            if (IsPointerOverControls(e))
            {
                return;
            }

            var delta = e.Delta.Y;
            if (Math.Abs(delta) < 0.1 && Math.Abs(e.Delta.X) > 0.1)
            {
                delta = e.Delta.X;
            }

            if (Math.Abs(delta) < 0.0001)
            {
                return;
            }

            if (Se.Settings.Waveform.InvertMouseWheel)
            {
                delta = -delta;
            }

            const double stepSeconds = 0.5;
            var newPosition = Position + delta * stepSeconds;

            var duration = Duration;
            if (newPosition < 0)
            {
                newPosition = 0;
            }
            else if (duration > 0 && newPosition > duration)
            {
                newPosition = duration;
            }

            // Wheeling past either end while already parked there clamps back onto the current
            // position: there is nothing to seek (NotifyPositionChanged would drop it anyway), so
            // don't raise UserSeeked either. Its playhead pin waits for the player to confirm a
            // seek, and with no seek sent that only ends at the pin's 5 s cap - the cursor stayed
            // stuck through the start of playback (issue #14894).
            if (Math.Abs(newPosition - Position) >= 0.001)
            {
                NotifyPositionChanged(newPosition);
                UserSeeked?.Invoke(newPosition);
            }

            if (IsFullScreen)
            {
                OnUserActivity();
            }

            e.Handled = true;
        }

        /// <summary>
        /// Raised when the user toggles playback via this control (toolbar button, click on the
        /// video surface or <see cref="TogglePlayPause"/>). The argument is true when playback was
        /// running, i.e. the request pauses. Raised before the toggle is sent to the player: the
        /// player's IsPlaying lags the pause command (~100 ms for mpv), so owners react on the
        /// request itself — e.g. freeze the interpolated waveform cursor (issue #12233) — and a
        /// resume handler may reposition the paused player onto the drawn cursor, which must reach
        /// the player before the play command so no audio from the old spot escapes first.
        /// </summary>
        public event Action<bool>? PlayPauseRequested;
        public event Action? StopRequested;
        public event Action? FullscreenRequested;
        public event Action? FullscreenCollapseRequested;
        public event Action<double>? PositionChanged;
        public event Action<double>? UserSeeked;
        public event Action<double>? VolumeChanged;
        public event Action? ToggleDisplayProgressTextModeRequested;
        public event Action<PointerPressedEventArgs>? VideoFileNamePointerPressed;

        public void SetPlayPauseIcon(bool isPlaying)
        {
            if (isPlaying)
            {
                Attached.SetIcon(_buttonPlay, "fa-solid fa-pause");
                AutomationProperties.SetName(_buttonPlay, Se.Language.General.Pause);
                if (Se.Settings.Appearance.ShowHints)
                {
                    ToolTip.SetTip(_buttonPlay, Se.Language.General.Pause);
                }
            }
            else
            {
                Attached.SetIcon(_buttonPlay, "fa-solid fa-play");
                AutomationProperties.SetName(_buttonPlay, Se.Language.General.Play);
                if (Se.Settings.Appearance.ShowHints)
                {
                    ToolTip.SetTip(_buttonPlay, Se.Language.General.Play);
                }
            }
        }

        public void SetVolumeIcon(bool isMuted)
        {
            Dispatcher.UIThread.Invoke(() => { _iconVolume.Value = isMuted ? "fa-solid fa-volume-xmark" : "fa-solid fa-volume-up"; });
        }

        /// <param name="startPositionSeconds">
        /// Where the video should already be when it comes up. Callers that restore a position
        /// (session restore, fullscreen, undock) pass it here instead of seeking afterwards:
        /// a later seek leaves the player showing 0:00 for a moment and then jumping (#13329).
        /// </param>
        internal async Task Open(string videoFileName, double startPositionSeconds = 0, CancellationToken token = default)
        {
            if (IsDisposed)
            {
                return;
            }

            // From here until the file is up and playback has restarted the position reads 0,
            // so remember where this open is heading for anything that rebuilds the player
            // meanwhile (issue #14218). Callers that seek only after the open have already
            // announced their target - a start-less open must not clear it.
            BeginPositionRestore(startPositionSeconds);
            _hasVideo = true;
            UpdateEmptyBackground();

            // Reset slider state before LoadFile. Otherwise, when the new file's
            // Duration arrives on the next timer tick, the slider's Maximum drops
            // and a stale Value (left over from the previous file) gets clamped to
            // the new Maximum — firing ValueChanged and seeking mpv to EOF.
            SetPositionDisplayOnly(0);
            Duration = 0;
            StartDurationProbe(videoFileName);

            // The mpv core only comes up with the OpenGL control's first frame - ask for one in
            // case the request made when it was attached never ran.
            (PlayerContent as LibMpvDynamicOpenGlControl)?.RequestInitialization();

            await _videoPlayerInstance.LoadFile(videoFileName, UiToPlayerSeconds(startPositionSeconds));

            // The control may have been torn down while LoadFile was awaiting (fullscreen
            // closed mid-open, a second layout rebuild). Starting the position timer then
            // would poll the disposed player from the dispatcher for the rest of the session.
            if (IsDisposed || token.IsCancellationRequested)
            {
                return;
            }

            RecoverOpenGlInitialization();

            _videoPlayerInstance.Volume = Volume;
            _positionTimer?.Stop();
            _slowPollCounter = 4; // force Duration+icon update on the very first tick
            StartPositionTimer();
            _videoPlayerInstance.Pause();
            _textBlockPlayerName.Text = _videoPlayerInstance.Name;
            _videoFileName = videoFileName;

            // Re-arm fullscreen auto-hide. A preceding Close() (e.g. via Ctrl+N
            // before opening a new file) stops _autoHideTimer, and the IsFullScreen
            // setter doesn't run a fresh true→true transition — so without this
            // the controls would stay visible until the user moves the cursor on
            // the fullscreen monitor.
            if (IsFullScreen)
            {
                StartAutoHideControls();
            }

            RefreshVideoFileName();
        }

        internal Func<string, string>? VideoFileNameSuffix { get; set; }

        internal static string FormatVideoFileNameSuffix(FfmpegMediaInfo2 info, SeVideo settings)
        {
            var details = new List<string>(2);
            if (settings.ShowFrameRateAfterVideoFileName && info.FramesRate > 0)
            {
                details.Add($"{info.FramesRate:0.###} fps");
            }

            if (settings.ShowResolutionAfterVideoFileName && info.Dimension is { Width: > 0, Height: > 0 })
            {
                details.Add($"{info.Dimension.Width}×{info.Dimension.Height}");
            }

            return details.Count == 0 ? string.Empty : $" ({string.Join(", ", details)})";
        }

        internal void RefreshVideoFileName()
        {
            _textBlockVideoFileName.Text = System.IO.Path.GetFileName(_videoFileName) + VideoFileNameSuffix?.Invoke(_videoFileName);
            UpdateVideoFileNameMaxWidth();
        }

        /// <summary>
        /// LoadFile waited for the mpv core and gave up: the load is parked until the OpenGL
        /// control's first frame initializes the core. If Avalonia's one-time OpenGL
        /// initialization failed (or the request for that first frame was lost), that frame never
        /// comes - Avalonia ignores every later frame request - and the video stays unplayable for
        /// the rest of the session. Detaching and re-attaching the control resets Avalonia's
        /// initialization, so the next frame retries it and the parked load is replayed.
        /// </summary>
        private void RecoverOpenGlInitialization()
        {
            if (PlayerContent is not LibMpvDynamicOpenGlControl glControl ||
                glControl.Player is not { IsCoreInitialized: false } ||
                TopLevel.GetTopLevel(glControl) == null)
            {
                return;
            }

            Se.LogError("VideoPlayerControl: mpv OpenGL control never initialized - re-attaching it to retry");
            PlayerContent = null;
            PlayerContent = glControl;
        }

        /// <summary>
        /// Blurs the video file name label so it can't be read in a screen recording (#15300).
        /// </summary>
        public bool IsFileNameHidden
        {
            get => _textBlockVideoFileName.Effect != null;
            set => _textBlockVideoFileName.Effect = value ? new BlurEffect { Radius = 8 } : null;
        }

        /// <summary>
        /// Lays out the controls row from the user's order and visibility (#15286). Called once
        /// from the constructor and again when the settings change, so it only rearranges the
        /// existing controls - no new player or native window.
        /// </summary>
        public void ApplyControlsLayout(IEnumerable<SeVideoControlsItem>? items)
        {
            var ordered = SeVideoControlsItem.Normalize(items);

            _gridProgress.Children.Clear();
            _gridProgress.ColumnDefinitions.Clear();
            _captionColumn = 0;
            SeVideoControlsItemType? previousType = null;

            foreach (var item in ordered)
            {
                Control? control = item.Type switch
                {
                    SeVideoControlsItemType.Play => _buttonPlay,
                    SeVideoControlsItemType.Stop => _buttonStop,
                    SeVideoControlsItemType.PreviousSubtitle => _buttonPreviousSubtitle,
                    SeVideoControlsItemType.NextSubtitle => _buttonNextSubtitle,
                    SeVideoControlsItemType.ToggleSubtitles => _buttonToggleSubtitles,
                    SeVideoControlsItemType.PlaybackSpeed => _buttonPlaybackSpeed,
                    SeVideoControlsItemType.CycleVideoFlip => _buttonCycleVideoFlip,
                    SeVideoControlsItemType.FullScreen => _panelFullScreen,
                    SeVideoControlsItemType.PositionSlider => _sliderPosition,
                    SeVideoControlsItemType.Volume => _panelVolume,
                    _ => null,
                };

                if (control == null)
                {
                    continue;
                }

                var column = _gridProgress.ColumnDefinitions.Count;
                if (item.Type == SeVideoControlsItemType.PositionSlider)
                {
                    // A hidden slider still leaves its stretching column, so the items after it
                    // keep to the right and the captions keep their place.
                    _gridProgress.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                    _captionColumn = column;
                    if (!item.IsVisible)
                    {
                        continue;
                    }
                }
                else if (!item.IsVisible)
                {
                    continue;
                }
                else
                {
                    _gridProgress.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                }

                // The spacing goes with the neighbors, so any order is spaced like the default.
                control.Margin = previousType == null
                    ? new Thickness(0)
                    : new Thickness(GetControlsSpacing(previousType.Value, item.Type), 0, 0, 0);
                previousType = item.Type;
                if (control == _sliderPosition)
                {
                    _positionSliderSpacing = control.Margin.Left;
                }

                _gridProgress.Add(control, 2, column);
            }

            var captionSpan = _gridProgress.ColumnDefinitions.Count - _captionColumn;
            var positionText = ordered.First(p => p.Type == SeVideoControlsItemType.PositionText);
            var videoFileName = ordered.First(p => p.Type == SeVideoControlsItemType.VideoFileName);
            _isVideoFileNameLeftOfPositionText = positionText.IsVisible && videoFileName.IsVisible &&
                                                 videoFileName.SortOrder < positionText.SortOrder;

            if (positionText.IsVisible)
            {
                _gridProgress.Add(_textBlockProgress, 2, _captionColumn); // see UpdatePositionSliderRow
            }

            if (videoFileName.IsVisible)
            {
                if (_isVideoFileNameLeftOfPositionText)
                {
                    _textBlockVideoFileName.HorizontalAlignment = HorizontalAlignment.Left;
                    _textBlockVideoFileName.TextAlignment = TextAlignment.Left;
                }
                else
                {
                    _textBlockVideoFileName.HorizontalAlignment = HorizontalAlignment.Right;
                    _textBlockVideoFileName.TextAlignment = TextAlignment.Right;
                }

                _gridProgress.Add(_textBlockVideoFileName, 2, _captionColumn, 1, captionSpan);
            }

            if (ordered.First(p => p.Type == SeVideoControlsItemType.PlayerName).IsVisible)
            {
                _gridProgress.Add(_textBlockPlayerName, 2, _gridProgress.ColumnDefinitions.Count - 1);
            }

            UpdateVideoFileNameMaxWidth();
        }

        private T MakeSubtitleButton<T>(T button, string name, string iconName, string commandPropertyName) where T : Button
        {
            button.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(button, name);
            button.Bind(IsVisibleProperty, new Binding
            {
                Path = nameof(SubtitleButtonsIsVisible),
                Source = this
            });
            Attached.SetIcon(button, iconName);
            if (Se.Settings.Appearance.ShowHints)
            {
                ToolTip.SetTip(button, name);
            }

            button.Bind(Button.CommandProperty, new Binding
            {
                Path = commandPropertyName,
                Source = this
            });
            return button;
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property == SubtitlesOnVideoIsVisibleProperty)
            {
                Attached.SetIcon(_buttonToggleSubtitles, SubtitlesOnVideoIsVisible
                    ? "fa-solid fa-closed-captioning"
                    : "fa-regular fa-closed-captioning");
            }
        }

        private void ShowPlaybackSpeedMenu()
        {
            var speeds = PlaybackSpeeds;
            var command = PlaybackSpeedCommand;
            if (speeds == null || speeds.Count == 0 || command == null)
            {
                return;
            }

            var flyout = new MenuFlyout { Placement = PlacementMode.Top };
            foreach (var speed in speeds)
            {
                var menuItem = new Avalonia.Controls.MenuItem
                {
                    Header = speed,
                    ToggleType = MenuItemToggleType.Radio,
                    IsChecked = speed == PlaybackSpeedText,
                    Command = command,
                    CommandParameter = speed,
                };
                flyout.Items.Add(menuItem);
            }

            // Keep the full-screen controls up while the menu is open.
            flyout.Opened += (_, _) =>
            {
                _isPlaybackSpeedMenuOpen = true;
                StopAutoHideControls();
            };
            flyout.Closed += (_, _) =>
            {
                _isPlaybackSpeedMenuOpen = false;
                if (IsFullScreen)
                {
                    StartAutoHideControls();
                }
            };
            flyout.ShowAt(_buttonPlaybackSpeed);
        }

        private static double GetControlsSpacing(SeVideoControlsItemType left, SeVideoControlsItemType right)
        {
            static bool IsButton(SeVideoControlsItemType type) =>
                type is SeVideoControlsItemType.Play or SeVideoControlsItemType.Stop or SeVideoControlsItemType.FullScreen or
                    SeVideoControlsItemType.PreviousSubtitle or SeVideoControlsItemType.NextSubtitle or
                    SeVideoControlsItemType.ToggleSubtitles or SeVideoControlsItemType.PlaybackSpeed or
                    SeVideoControlsItemType.CycleVideoFlip;

            if (IsButton(left) && IsButton(right))
            {
                return 3;
            }

            if (left == SeVideoControlsItemType.Volume || right == SeVideoControlsItemType.Volume)
            {
                return 10;
            }

            return 5;
        }

        /// <summary>
        /// Fills the captions with sample texts, for a preview of the layout without a video.
        /// </summary>
        internal void SetPreviewCaptions(string progressText, string videoFileName, string playerName)
        {
            ProgressText = progressText;
            _textBlockVideoFileName.Text = videoFileName;
            _textBlockPlayerName.Text = playerName;
            UpdateVideoFileNameMaxWidth();
        }

        // Places the position slider and the position/duration text: inline with the other controls,
        // or on their own row above them when those leave too little width.
        private void UpdatePositionSliderRow()
        {
            // Auto columns can also be widened by captions such as the player name.
            var width = _gridProgress.Bounds.Width;
            var available = width;
            var columnCount = _gridProgress.ColumnDefinitions.Count;
            for (var i = 0; i < columnCount; i++)
            {
                if (i != _captionColumn)
                {
                    available -= _gridProgress.ColumnDefinitions[i].ActualWidth;
                }
            }

            // Bounds can already be clipped. A wrapped time code needs the full row
            // until it fits on one line again.
            var layout = _textBlockProgress.Parent != null && width > 0 ? _textBlockProgress.TextLayout : null;
            var wrapped = layout?.TextLines.Count > 1;
            var textWidth = Math.Ceiling(layout?.WidthIncludingTrailingWhitespace ?? 0);
            var minWidth = Math.Max(180 * UiTheme.FontScale, textWidth);
            if (_isPositionSliderOnOwnRow)
            {
                minWidth += 20 * UiTheme.FontScale; // avoid flicker near the breakpoint
            }

            _isPositionSliderOnOwnRow = width > 0 && _sliderPosition.Parent != null && (wrapped || available < minWidth);
            if (_isPositionSliderOnOwnRow)
            {
                // Keep at least a volume slider's worth of track, otherwise put the time below.
                var reserve = textWidth > 0 ? textWidth + 5 : 0;
                var stack = wrapped || (reserve > 0 && width - reserve < 80 * UiTheme.FontScale);
                _textBlockProgress.TextWrapping = stack ? TextWrapping.Wrap : TextWrapping.NoWrap;
                Place(_sliderPosition, 0, 0, columnCount, new Thickness(0, -10, stack ? 0 : reserve, -10));
                Place(_textBlockProgress, stack ? 1 : 0, 0, columnCount, new Thickness(0));
                _textBlockProgress.HorizontalAlignment = stack ? HorizontalAlignment.Center : HorizontalAlignment.Right;
                _textBlockProgress.VerticalAlignment = VerticalAlignment.Center;
                return;
            }

            // The text is centered under the slider, or to the right of the file name.
            _textBlockProgress.TextWrapping = TextWrapping.NoWrap;
            Place(_sliderPosition, 2, _captionColumn, 1, new Thickness(_positionSliderSpacing, 0, 0, 0));
            Place(_textBlockProgress, 2, _captionColumn, _isVideoFileNameLeftOfPositionText ? columnCount - _captionColumn : 1, new Thickness(0));
            _textBlockProgress.HorizontalAlignment = _isVideoFileNameLeftOfPositionText ? HorizontalAlignment.Right : HorizontalAlignment.Center;
            _textBlockProgress.VerticalAlignment = VerticalAlignment.Bottom;

            static void Place(Control control, int row, int column, int columnSpan, Thickness margin)
            {
                Grid.SetRow(control, row);
                Grid.SetColumn(control, column);
                Grid.SetColumnSpan(control, columnSpan);
                control.Margin = margin;
            }
        }

        // Cap the file-name label to the width available beside the position/duration text, so
        // it fills the free space and grows/shrinks with the window while its
        // PrefixCharacterEllipsis trims the start when the name is too long to fit.
        private void UpdateVideoFileNameMaxWidth()
        {
            UpdatePositionSliderRow();

            var gridWidth = _gridProgress.Bounds.Width;
            if (gridWidth <= 0 || _textBlockVideoFileName.Parent == null)
            {
                return;
            }

            // Left edge of the captions: the position slider's column.
            double captionLeft = 0;
            for (var i = 0; i < _captionColumn && i < _gridProgress.ColumnDefinitions.Count; i++)
            {
                captionLeft += _gridProgress.ColumnDefinitions[i].ActualWidth;
            }

            var hasProgress = !_isPositionSliderOnOwnRow && _textBlockProgress.Parent != null && _textBlockProgress.Bounds.Width > 0;
            const double gap = 8;
            double available;
            if (_isVideoFileNameLeftOfPositionText)
            {
                // File name to the left of the right-aligned position text.
                var progressLeft = hasProgress ? _textBlockProgress.Bounds.Left : gridWidth;
                available = progressLeft - captionLeft - gap;
            }
            else
            {
                // File name to the right of the centered position text (falls back to the
                // center before that text has been laid out).
                var progressRight = _isPositionSliderOnOwnRow || _textBlockProgress.Parent == null
                    ? captionLeft
                    : hasProgress ? _textBlockProgress.Bounds.Right : gridWidth / 2;
                available = gridWidth - progressRight - gap;
            }

            _textBlockVideoFileName.MaxWidth = Math.Max(0, available);
        }

        internal void Close()
        {
            _positionTimer?.Stop();
            StopAutoHideControls();
            _videoPlayerInstance.CloseFile();
            ProgressText = string.Empty;
            _videoFileName = string.Empty;
            _textBlockVideoFileName.Text = string.Empty;
            _hasVideo = false;
            UpdateEmptyBackground();
            SetPositionDisplayOnly(0);
            Duration = 0;
            StartDurationProbe(null);
        }

        private static readonly HashSet<string> DurationProbeExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".ts", ".m2ts", ".mts", ".m2t", ".tp", ".trp", ".mpg", ".mpeg", ".vob",
        };

        private void StartDurationProbe(string? videoFileName)
        {
            _probedDuration = 0;
            var generation = ++_durationProbeGeneration;
            if (string.IsNullOrEmpty(videoFileName) ||
                !DurationProbeExtensions.Contains(System.IO.Path.GetExtension(videoFileName)))
            {
                return;
            }

            _ = Task.Run(() =>
            {
                var seconds = Logic.Media.FfmpegMediaInfo2.TryGetDurationSeconds(videoFileName);
                if (seconds is > 0)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (generation == _durationProbeGeneration && !IsDisposed)
                        {
                            _probedDuration = seconds.Value;
                        }
                    });
                }
            });
        }

        /// <summary>
        /// Set once <see cref="CloseAndDisposePlayer"/> has started tearing this control down.
        /// Every async open/restore sequence (Open, WaitForPlayersReadyAsync, the reopen
        /// continuations in the layout rebuild, fullscreen and Reopen paths) must bail out when
        /// this is set: a control is disposed from window Closed handlers and layout rebuilds
        /// while such a sequence may still be awaiting, and without the check the continuation
        /// keeps polling and seeking the dead player for seconds (issue #13083) - or worse,
        /// restarts the 50 ms position timer on it, which then P/Invokes the freed core forever.
        /// </summary>
        internal bool IsDisposed { get; private set; }

        /// <summary>
        /// Permanently tears this control down: stops the polling timers, unloads the file,
        /// detaches the native render host and destroys the underlying player.
        /// <para>
        /// Call this - not just <c>VideoPlayer.CloseFile()</c> - whenever a control is thrown
        /// away (layout rebuild, leaving fullscreen, closing the undocked window). Skipping it
        /// leaks two things that survive until the app exits: the 50 ms <see cref="_positionTimer"/>,
        /// which a running <see cref="DispatcherTimer"/> keeps rooted in the dispatcher (so it goes
        /// on P/Invoking the dead player from the UI thread forever), and the native player core
        /// itself, whose worker threads and GPU context are only released by its Dispose. Since
        /// Options/OK rebuilds the layout on any setting change, that used to leak one mpv core
        /// plus one UI-thread poller per OK, which is what made the waveform playhead stutter
        /// until restart (issue #13048).
        /// </para>
        /// <para>
        /// Order matters: stop and unload first so the player is idle, then drop the content
        /// (which destroys the embedded window), and only then destroy the core. mpv's
        /// <c>mpv_terminate_destroy</c> blocks until every worker has exited - milliseconds when
        /// idle, but many seconds if a load is stuck on a slow path - so it runs on a worker
        /// thread rather than freezing the UI (same reasoning as issue #11176).
        /// </para>
        /// </summary>
        internal void CloseAndDisposePlayer()
        {
            IsDisposed = true;
            Close();

            // Mark before the content goes. On the OpenGL host mpv's render context may only be
            // freed from the GL deinit callback (the GL context has to be current), and dropping
            // the content is what fires that callback - so it has to already know the player is
            // being discarded, or it hands back to a Dispose that can no longer free the context.
            (_videoPlayerInstance as LibMpvDynamicPlayer)?.MarkForDispose();

            Content = null;

            if (_videoPlayerInstance is not IDisposable disposablePlayer)
            {
                return;
            }

            Task.Run(() =>
            {
                try
                {
                    disposablePlayer.Dispose();
                }
                catch (Exception exception)
                {
                    Se.LogError(exception, "VideoPlayerControl background player dispose");
                }
            });
        }

        /// <summary>
        /// Seeks a freshly opened player back to <paramref name="seconds"/> and keeps at it until
        /// it reports it is actually there, then ends the restore announced by
        /// <see cref="BeginPositionRestore"/>.
        /// <para>
        /// Every rebuild path (layout rebuild, dock/undock, fullscreen) used to do this by hand,
        /// by assigning <see cref="Position"/> ten times over 100 ms. Both halves of that were
        /// wrong. The property reaches the player only through the bound position slider, whose
        /// Maximum is this control's <see cref="Duration"/> - published from the position tick,
        /// not by <see cref="WaitForPlayersReadyAsync"/>, which waits on the core's duration - so
        /// a write landing in that gap is clamped and seeks the video to the start instead. And
        /// once the duration is published the repeats stop happening at all: the property already
        /// holds the value, so the styled-property layer drops the rest and they never reach the
        /// slider - a 100 ms budget that is really one seek. mpv swallows seeks while it is still
        /// loading, which a 43 minute file does for far longer than that, and nothing re-seeked
        /// afterwards: the video stayed at 0:00 after Options/OK, and the waveform, which follows
        /// the play-head, sat on the first line of the file (issue #14741).
        /// </para>
        /// <para>
        /// Uses <see cref="SeekTo"/>, which writes the player directly and so is immune to both,
        /// and gives up only after <paramref name="timeoutMs"/> - keeping the pending target when
        /// it does, so a rebuild is still handed where the video should be rather than the 0 of a
        /// player that never got there (issue #14218).
        /// </para>
        /// </summary>
        internal async Task RestorePositionAsync(double seconds, int timeoutMs = 5000)
        {
            if (seconds <= 0)
            {
                EndPositionRestore();
                return;
            }

            var end = Environment.TickCount64 + timeoutMs;
            var delayMs = 10;
            while (true)
            {
                if (IsDisposed)
                {
                    return;
                }

                SeekTo(seconds);
                await Task.Delay(delayMs);

                // A control torn down while this was awaiting has nothing left to seek, and its
                // player throws rather than reporting a position (issue #13083).
                if (IsDisposed)
                {
                    return;
                }

                if (HasPlayerArrivedAtUiPosition(seconds))
                {
                    EndPositionRestore();
                    return;
                }

                if (Environment.TickCount64 >= end)
                {
                    // The target stays for a rebuild to pick up, but nothing is heading for it
                    // any more - stop holding the play-head display on it.
                    _positionRestoreInFlight = false;
                    return;
                }

                // Back off: the first few tries cover a player that is merely settling, the
                // slower ones a file still loading, without polling it flat out for seconds.
                delayMs = Math.Min(delayMs * 2, 200);
            }
        }

        internal async Task WaitForPlayersReadyAsync(int timeoutMs = 2500)
        {
            var end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < end)
            {
                // A disposed player reports Duration 0 forever, so without this check the
                // poll always runs to the full timeout against the dead core (issue #13083).
                if (IsDisposed)
                {
                    return;
                }

                // Consider player ready when Duration is known (> 0)
                var ready = VideoPlayer.Duration > 0.001;

                if (ready)
                {
                    break;
                }

                await Task.Delay(100);
            }

            // Small extra delay to ensure seeking is reliable
            await Task.Delay(200);
        }

        internal void TogglePlayPause()
        {
            var wasPlaying = _videoPlayerInstance.IsPlaying;
            PlayPauseRequested?.Invoke(wasPlaying);
            _videoPlayerInstance.PlayOrPause();
        }

        internal AudioTrackInfo? ToggleAudioTrack()
        {
            return _videoPlayerInstance.ToggleAudioTrack();
        }

        private void StartPositionTimer()
        {
            _positionTimer = new UiTickPump(TimeSpan.FromMilliseconds(50));
            _positionTimer.Tick += (s, e) =>
            {
                // Duration and IsPlaying change infrequently — poll every 5th tick (~250 ms)
                // instead of every 50 ms to reduce P/Invoke overhead on the UI thread.
                // Polled first so that ProgressText below always uses the current Duration.
                _slowPollCounter++;
                if (_slowPollCounter >= 5)
                {
                    _slowPollCounter = 0;
                    var playerDuration = _videoPlayerInstance.Duration;
                    Duration = _probedDuration > 0 && playerDuration > 0 ? _probedDuration : playerDuration;
                    SetPlayPauseIcon(_videoPlayerInstance.IsPlaying);

                    // The ffmpeg player only knows its decoder (hardware vs. software) once the
                    // video thread has opened it, and may drop to software mid-playback.
                    var playerName = _videoPlayerInstance.Name;
                    if (_textBlockPlayerName.Text != playerName)
                    {
                        _textBlockPlayerName.Text = playerName;
                    }
                }

                var postFix = IsSmpteTimingEnabled ? " (SMPTE)" : string.Empty;
                if (IsFrontCenterAudioOnly)
                {
                    postFix += " FC";
                }

                double pos;
                if (_isUserMovingPositionSlider)
                {
                    // While the slider is being dragged its own value is the truth. Writing the
                    // player position back into Position mid-drag pulls the thumb off the mouse
                    // until the seek lands, and the next mouse move pulls it forward again -
                    // the back and forth jumping in issue #13910. It only showed up during
                    // playback because a paused player reports the seeked-to position right
                    // away, leaving nothing to fight over.
                    pos = Position;
                }
                else
                {
                    pos = _videoPlayerInstance.Position;
                    if (IsSmpteTimingEnabled)
                    {
                        pos = pos * 1000.0 / 1001.0; // SMPTE timing adjustment
                    }

                    // The player has arrived where the restore was heading - drop the pending
                    // target even if the restoring code never got to end it (an abandoned
                    // sequence would otherwise pin PositionForRestore for the rest of the
                    // control's life). Checked on the player's own position, before the hold
                    // below replaces it for display.
                    if (_pendingRestorePositionSeconds is { } pending &&
                        Math.Abs(pos - pending) < PositionRestoreArrivedToleranceSeconds)
                    {
                        EndPositionRestore();
                    }

                    // Still loading its way back after a rebuild: the player reports 0, which
                    // showed as the time text and the slider dropping to 0:00 and jumping back
                    // once the restore seek landed. Show where the video is going to be, like
                    // the waveform play-head does (issue #15027). Display only - nothing here
                    // reaches the player.
                    if (PositionRestoreHoldSeconds is { } holdSeconds)
                    {
                        pos = holdSeconds;
                    }

                    SetPositionDisplayOnly(pos);
                }

                var grid = Se.Settings.General.UseFrameNumbers ? GetExactFrameGrid?.Invoke() : null;
                var fullDuration = grid != null
                    ? (grid.Count + FrameNumbers.FromMilliseconds(Se.Settings.General.CurrentVideoOffsetInMs)).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : FormatPosition(Duration);
                if (VideoPlayerDisplayTimeLeft)
                {
                    var left = Duration - pos;

                    if (grid != null)
                    {
                        var remaining = pos >= (grid.EndSeconds ?? Duration) ? 0 : grid.Count - grid.Presented(pos);
                        ProgressText = $"{-remaining} / {fullDuration}{postFix}";
                    }
                    else if (left > 0.001)
                    {
                        ProgressText =
                            $"-{FormatPosition(left, false)} / {fullDuration}{postFix}";
                    }
                    else
                    {
                        ProgressText =
                            $"{FormatPosition(0, false)} / {fullDuration}{postFix}";
                    }
                }
                else
                {
                    ProgressText =
                        $" {FormatPosition(pos)} / {fullDuration}{postFix}";
                }
            };
            _positionTimer.Start();
        }

        // The video position in the current time code mode: a time code, or in frame numbers
        // mode the frame number, so it can be compared with a subtitle's start frame (#15603).
        internal Func<VariableFrameGrid?>? GetExactFrameGrid { get; set; }

        internal string FormatPosition(double seconds, bool useOffset = true)
        {
            var offsetMs = useOffset ? Se.Settings.General.CurrentVideoOffsetInMs : 0;
            return Se.Settings.General.UseFrameNumbers
                ? FrameNumbers.FormatPosition(seconds, GetExactFrameGrid?.Invoke(), offsetMs)
                : TimeCode.FromSeconds(seconds + offsetMs / 1000.0).ToDisplayString();
        }

        private void StartAutoHideControls()
        {
            // When the user opts to hide controls in full-screen, never show them —
            // not even briefly on entry — and don't bother arming the auto-hide timer.
            if (Se.Settings.Video.FullscreenHideControls)
            {
                HideControls();
                _autoHideTimer?.Stop();
                return;
            }

            // Show controls initially when entering full screen
            ShowControls();

            // Single one-shot timer reset on each user activity. Stops itself on tick so
            // Stop()+Start() reliably reschedules a fresh 3-second wait from "now" — a
            // free-running periodic timer can drift out of phase with the last activity
            // and fail to hide after the user re-shows controls during playback.
            if (_autoHideTimer == null)
            {
                _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                _autoHideTimer.Tick += (s, e) =>
                {
                    _autoHideTimer?.Stop();
                    if (IsFullScreen && !_isPlaybackSpeedMenuOpen)
                    {
                        HideControls();
                    }
                };
            }

            _autoHideTimer.Stop();
            _autoHideTimer.Start();
        }

        private void StopAutoHideControls()
        {
            _autoHideTimer?.Stop();
        }

        private void OnUserActivity()
        {
            if (IsFullScreen)
            {
                // If the user opted to hide controls in full-screen, don't reveal them on activity.
                if (Se.Settings.Video.FullscreenHideControls)
                {
                    return;
                }

                ShowControls();
                if (_autoHideTimer != null)
                {
                    _autoHideTimer.Stop();
                    _autoHideTimer.Start();
                }
            }
        }

        public void NotifyUserActivity()
        {
            OnUserActivity();
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (IsFullScreen)
            {
                OnUserActivity();
            }
        }

        public void Reload()
        {
            var videoFileName = _videoFileName;
            var position = Position;
            Close();
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    await Task.Delay(100);
                    await Open(videoFileName);
                    await Task.Delay(100);
                    Position = position;
                }
                catch (Exception e)
                {
                    Se.LogError(e, "Failed to reload video");
                }
            });
        }

        private void ShowControls()
        {
            Dispatcher.UIThread.Post(() =>
            {
                _controlsBar.IsVisible = true;
                _controlsBar.IsHitTestVisible = true;
                _controlsBar.Opacity = 1;
                _controlsHideVersion++;
                if (_controlsPopup != null && _controlsInPopup && !_controlsPopup.IsOpen && TopLevel.GetTopLevel(this) != null)
                {
                    _controlsPopup.IsOpen = true;
                }

                SetVideoCursorHidden(false);
            });
        }

        private void HideControls()
        {
            Dispatcher.UIThread.Post(() =>
            {
                // Faded out but still laid out, so the video keeps its size (#16306). With
                // "hide controls in full screen" they are never shown, so the video gets the room.
                _controlsBar.IsHitTestVisible = false;
                _controlsBar.Opacity = 0;
                _controlsBar.IsVisible = !Se.Settings.Video.FullscreenHideControls;
                SetVideoCursorHidden(true);

                // A faded-out popup would still be a window over the video, catching the mouse
                // (and showing the pointer) - close it once the fade is done. Task.Delay, not a
                // DispatcherTimer: the native mpv window can starve those.
                if (_controlsPopup != null && _controlsInPopup)
                {
                    var version = ++_controlsHideVersion;
                    _ = Task.Delay(ControlsFadeMilliseconds + 50).ContinueWith(_ => Dispatcher.UIThread.Post(() =>
                    {
                        if (version == _controlsHideVersion && _controlsPopup != null)
                        {
                            _controlsPopup.IsOpen = false;
                        }
                    }));
                }
            });
        }

        internal const double FullScreenControlsScale = 1.4;
        private const int ControlsFadeMilliseconds = 250;

        /// <summary>
        /// Full screen: bigger controls that are easier to hit on a large screen, laid over the
        /// bottom of the video on a translucent bar (#16306). A native player window (mpv "wid",
        /// VLC) is drawn on top of anything Avalonia draws in the same window, so with those the
        /// bar is hosted in a popup - its own top-level window - which can sit over the video.
        /// </summary>
        private void ApplyFullScreenLayout()
        {
            _controlsScale.LayoutTransform = _isFullScreen
                ? new ScaleTransform(FullScreenControlsScale, FullScreenControlsScale)
                : null;

            SetControlsInPopup(_isFullScreen && PlayerContent is NativeControlHost);
            Grid.SetRow(_controlsBar, _isFullScreen ? 0 : 1);
            _controlsBar.Background = _isFullScreen && EditorChrome.WindowBrush is ISolidColorBrush window
                ? new SolidColorBrush(window.Color, 0.8)
                : null;
        }

        private void SetControlsInPopup(bool inPopup)
        {
            if (inPopup == _controlsInPopup)
            {
                return;
            }

            _controlsInPopup = inPopup;
            if (inPopup)
            {
                _mainGrid.Children.Remove(_controlsBar);
                _controlsPopup ??= CreateControlsPopup();
                _controlsPopup.Child = _controlsBar;
                _controlsBar.Width = Bounds.Width > 0 ? Bounds.Width : double.NaN;
                if (TopLevel.GetTopLevel(this) != null && _controlsBar.IsVisible && _controlsBar.Opacity > 0)
                {
                    _controlsPopup.IsOpen = true;
                }
            }
            else if (_controlsPopup != null)
            {
                _controlsPopup.IsOpen = false;
                _controlsPopup.Child = null;
                _controlsBar.Width = double.NaN;
                _mainGrid.Children.Add(_controlsBar);
            }
        }

        private Popup CreateControlsPopup()
        {
            var popup = new Popup
            {
                PlacementTarget = this,
                Placement = PlacementMode.AnchorAndGravity,
                PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.Bottom,
                PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.Top,
                IsLightDismissEnabled = false,
                TakesFocusFromNativeControl = false,

                // The popup is checked against the screen's working area, which leaves out the
                // taskbar - a bar on the bottom edge of a full-screen window would not "fit" there,
                // and got flipped to the top of the screen.
                PlacementConstraintAdjustment = Avalonia.Controls.Primitives.PopupPositioning.PopupPositionerConstraintAdjustment.None,
            };
            _mainGrid.Children.Add(popup);

            // Opened before the window reached its full-screen size, or with the window resized:
            // match the width and re-place the popup at the new bottom edge.
            SizeChanged += (_, e) =>
            {
                if (!_controlsInPopup)
                {
                    return;
                }

                _controlsBar.Width = e.NewSize.Width;
                if (popup.IsOpen)
                {
                    popup.IsOpen = false;
                    popup.IsOpen = true;
                }
            };

            AttachedToVisualTree += (_, _) =>
            {
                if (_controlsInPopup && _controlsBar.IsVisible && _controlsBar.Opacity > 0)
                {
                    Dispatcher.UIThread.Post(() => popup.IsOpen = _controlsInPopup && _controlsBar.Opacity > 0);
                }
            };

            return popup;
        }

        /// <summary>
        /// Auto-hides the mouse pointer together with the on-screen controls while in
        /// full screen, matching Subtitle Edit 4 behavior (issue #12826). The pointer is
        /// only hidden in full screen; the docked player always keeps it visible.
        /// </summary>
        private void SetVideoCursorHidden(bool hidden)
        {
            if (!IsFullScreen)
            {
                hidden = false;
            }

            Cursor = new Cursor(hidden ? StandardCursorType.None : StandardCursorType.Arrow);

            // The mpv "wid" player renders into a native child window that sits on top of
            // Avalonia, so the Cursor above doesn't cover the video area. Route the request
            // to the native control, which hides the pointer via its own WndProc.
            if (PlayerContent is LibMpvDynamicNativeControl nativeControl)
            {
                nativeControl.SetCursorHidden(hidden);
            }
        }

        internal void SetSpeed(double speed)
        {
            _videoPlayerInstance.Speed = speed;
        }

        public void HideVideoControls()
        {
            _gridProgress.IsVisible = false;
        }
    }
}

