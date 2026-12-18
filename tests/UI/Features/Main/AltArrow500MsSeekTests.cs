using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.VideoPlayers;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using System.Reflection;

namespace UITests.Features.Main;

/// <summary>
/// Alt+Left / Alt+Right are bound to "Video, 500 ms back/forward" by default (#15720), but the
/// seek was dead in common focus states: the edit text box and a stale main-menu focus both
/// swallowed the chord before the shortcut dispatch could run. These tests drive the real
/// <see cref="MainViewModel.OnKeyDownHandler"/> with real key events in each focus state and
/// assert on the position the seek actually reaches in the (test) player - the same player
/// double the playhead tests use, wired through the real VideoPlayerControl.
/// </summary>
public class AltArrow500MsSeekTests : IDisposable
{
    private readonly List<SeShortCut> _shortcuts = Se.Settings.Shortcuts.ToList();
    private readonly bool _allowTextNavigationShortcuts = Se.Settings.Tools.AllowTextNavigationShortcutsInTextbox;

    public AltArrow500MsSeekTests()
    {
        // The shipped default: modified arrow chords keep their caret meaning in a text box
        // unless the user opted in. The Alt+Arrow seek must work under this default too.
        Se.Settings.Tools.AllowTextNavigationShortcutsInTextbox = false;
    }

    public void Dispose()
    {
        Se.Settings.Shortcuts.Clear();
        Se.Settings.Shortcuts.AddRange(_shortcuts);
        Se.Settings.Tools.AllowTextNavigationShortcutsInTextbox = _allowTextNavigationShortcuts;
    }

    private sealed class FakeVideoPlayer : IVideoPlayer
    {
        public string Name => "fake";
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
        public double Duration => 60;
        public int VolumeMaximum => 100;
        public double Volume { get; set; } = 50;
        public double Speed { get; set; } = 1.0;
    }

    [AvaloniaTheory]
    [InlineData(Key.Left, 9.5)]
    [InlineData(Key.Right, 10.5)]
    public void AltArrow_WithEditTextBoxFocused_Seeks500Ms(Key key, double expectedSeconds)
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            var player = SetupSeekablePlayer(vm, startSeconds: 10);
            FocusEditTextBox(vm);

            var e = Press(key, KeyModifiers.Alt);
            vm.OnKeyDownHandler(window, e);

            Assert.True(e.Handled);
            Assert.Equal(expectedSeconds, player.Position, 3);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaTheory]
    [InlineData(Key.Left, 9.5)]
    [InlineData(Key.Right, 10.5)]
    public void AltArrow_WithStaleMenuFocus_Seeks500Ms(Key key, double expectedSeconds)
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            var player = SetupSeekablePlayer(vm, startSeconds: 10);

            // Stale menu focus: keyboard focus sits on a top-level menu item, but no menu is
            // open (the state left behind by a closed drop-down or a focus round-trip). The
            // Menu control itself takes no focus (Focusable is false), so focus its first item.
            var firstItem = vm.Menu.Items.OfType<MenuItem>().First();
            firstItem.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.True(firstItem.IsFocused);
            Assert.False(vm.Menu.IsOpen);

            var e = Press(key, KeyModifiers.Alt);
            vm.OnKeyDownHandler(window, e);

            Assert.True(e.Handled);
            Assert.Equal(expectedSeconds, player.Position, 3);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaTheory]
    [InlineData(Key.Left, 9.5)]
    [InlineData(Key.Right, 10.5)]
    public void AltArrow_WithSubtitleGridFocused_Seeks500Ms(Key key, double expectedSeconds)
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            var player = SetupSeekablePlayer(vm, startSeconds: 10);
            AddLine(vm, "A line", 1000, 2000);
            vm.SubtitleGrid.SelectedItem = vm.Subtitles[0];
            Dispatcher.UIThread.RunJobs();
            vm.SubtitleGrid.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.SubtitleGrid.IsFocused);

            var e = Press(key, KeyModifiers.Alt);
            vm.OnKeyDownHandler(window, e);

            Assert.True(e.Handled);
            Assert.Equal(expectedSeconds, player.Position, 3);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaTheory]
    [InlineData(KeyModifiers.None)]
    [InlineData(KeyModifiers.Control)]
    public void BareAndCtrlArrows_WithEditTextBoxFocused_KeepCaretNavigation(KeyModifiers modifiers)
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            var player = SetupSeekablePlayer(vm, startSeconds: 10);
            FocusEditTextBox(vm);
            vm.EditTextBox.CaretIndex = 5;

            var e = Press(Key.Left, modifiers);
            vm.OnKeyDownHandler(window, e);

            // The VM handler must leave these to the editor's own caret navigation.
            Assert.False(e.Handled);
            Assert.Equal(10, player.Position, 3);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void CtrlArrow_WithRtlText_StillUsesRtlCaretNavigation()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            var player = SetupSeekablePlayer(vm, startSeconds: 10);
            FocusEditTextBox(vm);
            // Hebrew "shalom olam": Ctrl+Left at the start jumps visually left, i.e. forward
            // over the first word to index 5 - the RTL path, not a seek.
            vm.EditTextBox.Text = "שלום עולם";
            Dispatcher.UIThread.RunJobs();
            vm.EditTextBox.CaretIndex = 0;

            var e = Press(Key.Left, KeyModifiers.Control);
            vm.OnKeyDownHandler(window, e);

            Assert.True(e.Handled);
            Assert.Equal(5, vm.EditTextBox.CaretIndex);
            Assert.Equal(10, player.Position, 3);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void AltArrow_WithMenuGenuinelyOpen_IsNotHijacked()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            var player = SetupSeekablePlayer(vm, startSeconds: 10);
            vm.Menu.Open();
            Dispatcher.UIThread.RunJobs();
            // Genuinely open means a drop-down is showing: bare Menu.IsOpen (bare-Alt/F10
            // activation with no drop-down) is not menu navigation owning arrow keys.
            var firstItem = vm.Menu.Items.OfType<MenuItem>().First();
            firstItem.Open();
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.Menu.IsOpen);
            Assert.True(firstItem.IsSubMenuOpen);

            var e = Press(Key.Left, KeyModifiers.Alt);
            vm.OnKeyDownHandler(window, e);

            Assert.False(e.Handled);
            Assert.Equal(10, player.Position, 3);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    /// <summary>
    /// Routed-event regression for the stale-menu Alt-release trap: with keyboard focus stranded
    /// on a top-level menu item (menu closed), an Alt+arrow seek marks the chord handled in the
    /// tunnel pass, so Avalonia's AccessKeyHandler never learns Alt was part of a chord and opens
    /// the menu bar on the Alt release. The release must be undone (bar stays closed) or the menu
    /// owns every following key. Driving only the key-down (as the direct-handler tests above do)
    /// never shows this - the release is the bug.
    /// </summary>
    [AvaloniaFact]
    public void AltArrow_WithStaleMenuFocus_ReleaseDoesNotOpenMenu_SecondChordSeeksAgain()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            var player = SetupSeekablePlayer(vm, startSeconds: 10);
            var firstItem = vm.Menu.Items.OfType<MenuItem>().First();
            firstItem.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.True(firstItem.IsFocused);
            Assert.False(vm.Menu.IsOpen);

            PressAltArrowChord(window, Key.Left);
            Assert.Equal(9.5, player.Position, 3);
            Assert.False(vm.Menu.IsOpen);

            PressAltArrowChord(window, Key.Right);
            Assert.Equal(10, player.Position, 3);
            Assert.False(vm.Menu.IsOpen);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    /// <summary>
    /// A bare-Alt-activated bar (IsOpen with no drop-down showing, focus on a top-level item) is
    /// not "genuinely open" menu navigation: a bound Alt+arrow chord seeks instead of moving the
    /// menu selection, the Alt release leaves the activated bar alone, and bare arrows still
    /// navigate the bar. The chord is driven as one routed Alt+arrow event - the Alt-down toggle
    /// of an open bar is Avalonia's own bare-Alt behaviour, not the shortcut guard under test.
    /// </summary>
    [AvaloniaFact]
    public void AltArrow_WithBareAltActivatedBar_SeeksAndLeavesBarActive_BareArrowStillNavigates()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            var player = SetupSeekablePlayer(vm, startSeconds: 10);
            FocusEditTextBox(vm);

            // Real bare-Alt activation through the routed events, as a user gets it.
            window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
            window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.Menu.IsOpen);
            Assert.DoesNotContain(vm.Menu.Items.OfType<MenuItem>(), mi => mi.IsSubMenuOpen);
            Assert.Equal(0, vm.Menu.SelectedIndex);

            window.KeyPress(Key.Left, RawInputModifiers.Alt, PhysicalKey.ArrowLeft, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(9.5, player.Position, 3);
            Assert.Equal(0, vm.Menu.SelectedIndex); // seek, not menu navigation

            window.KeyRelease(Key.Left, RawInputModifiers.Alt, PhysicalKey.ArrowLeft, null);
            window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.Menu.IsOpen); // release leaves the activated bar active

            // Bare arrows still belong to the menu bar.
            var beforeBareLeft = vm.Menu.SelectedIndex;
            window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(9.5, player.Position, 3);
            Assert.NotEqual(beforeBareLeft, vm.Menu.SelectedIndex);
            window.KeyRelease(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
            Dispatcher.UIThread.RunJobs();

            // Shift+Alt+Left is bound to nothing by default: the guard must not exempt it -
            // it stays menu navigation, not a seek.
            var beforeShiftAltLeft = vm.Menu.SelectedIndex;
            window.KeyPress(Key.Left, RawInputModifiers.Alt | RawInputModifiers.Shift, PhysicalKey.ArrowLeft, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(9.5, player.Position, 3);
            Assert.NotEqual(beforeShiftAltLeft, vm.Menu.SelectedIndex);
            Assert.True(vm.Menu.IsOpen);
            window.KeyRelease(Key.Left, RawInputModifiers.Alt | RawInputModifiers.Shift, PhysicalKey.ArrowLeft, null);
            window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    // A full physical Alt+arrow gesture through the routed events: Alt down, arrow down/up
    // with Alt held, Alt up - in the style of AltMenuAccessKeyResetTests.
    private static void PressAltArrowChord(Window window, Key key)
    {
        var physical = key == Key.Left ? PhysicalKey.ArrowLeft : PhysicalKey.ArrowRight;
        window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
        window.KeyPress(key, RawInputModifiers.Alt, physical, null);
        window.KeyRelease(key, RawInputModifiers.Alt, physical, null);
        window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void ReboundVideo500MsBack_AltLeftDoesNotSeek_NewChordDoes()
    {
        // Rebind before the view model loads its shortcuts, the same way a user rebind in
        // Options > Shortcuts persists into Se.Settings.Shortcuts (#15720).
        Se.Settings.Shortcuts.RemoveAll(s =>
            s.ActionName == nameof(MainViewModel.Video500MsBackCommand) ||
            s.ActionName == nameof(MainViewModel.Video500MsForwardCommand));
        Se.Settings.Shortcuts.Add(new SeShortCut(nameof(MainViewModel.Video500MsBackCommand), ["Alt", "J"]));
        Se.Settings.Shortcuts.Add(new SeShortCut(nameof(MainViewModel.Video500MsForwardCommand), ["Alt", "L"]));

        var (window, vm) = CreateMainViewModel();
        try
        {
            var player = SetupSeekablePlayer(vm, startSeconds: 10);
            FocusEditTextBox(vm);

            var altLeft = Press(Key.Left, KeyModifiers.Alt);
            vm.OnKeyDownHandler(window, altLeft);
            Assert.False(altLeft.Handled);
            Assert.Equal(10, player.Position, 3);

            var altJ = Press(Key.J, KeyModifiers.Alt);
            vm.OnKeyDownHandler(window, altJ);
            Assert.True(altJ.Handled);
            Assert.Equal(9.5, player.Position, 3);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void AltGrLeft_WithEditTextBoxFocused_DoesNotSeek()
    {
        var (window, vm) = CreateMainViewModel();
        try
        {
            var player = SetupSeekablePlayer(vm, startSeconds: 10);
            FocusEditTextBox(vm);

            // Windows AltGr arrives as a synthetic LeftCtrl followed by physical right Alt,
            // then the chord key with Ctrl+Alt held - drive the same sequence through the
            // handler so ShortcutManager's AltGr detection sees it (#15618).
            var altGrDown = new KeyEventArgs
            {
                Key = Key.RightAlt,
                PhysicalKey = PhysicalKey.AltRight,
                KeyModifiers = KeyModifiers.Control | KeyModifiers.Alt,
            };
            vm.OnKeyDownHandler(window, altGrDown);

            var e = new KeyEventArgs
            {
                Key = Key.Left,
                PhysicalKey = PhysicalKey.ArrowLeft,
                KeyModifiers = KeyModifiers.Control | KeyModifiers.Alt,
            };
            vm.OnKeyDownHandler(window, e);

            Assert.False(e.Handled);
            Assert.Equal(10, player.Position, 3);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    private static KeyEventArgs Press(Key key, KeyModifiers modifiers) =>
        new() { Key = key, KeyModifiers = modifiers };

    private static void FocusEditTextBox(MainViewModel vm)
    {
        vm.EditTextBox.Text = "hello world this is a line";
        Dispatcher.UIThread.RunJobs();
        vm.EditTextBox.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.EditTextBox.IsFocused);
    }

    private static FakeVideoPlayer SetupSeekablePlayer(MainViewModel vm, double startSeconds)
    {
        var player = new FakeVideoPlayer { Position = startSeconds };
        var vp = new VideoPlayerControl(player) { Duration = 60 };
        vm.VideoPlayerControl = vp;
        vp.SetPositionDisplayOnly(startSeconds);
        typeof(MainViewModel)
            .GetField("_videoFileName", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(vm, "video.mkv");
        return player;
    }

    private static void AddLine(MainViewModel vm, string text, int startMs, int endMs)
    {
        vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph(text, startMs, endMs), null!)
        {
            Number = vm.Subtitles.Count + 1,
        });
    }

    private static (Window Window, MainViewModel Vm) CreateMainViewModel()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var window = new Window { Width = 1200, Height = 800 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        return (window, (MainViewModel)view.DataContext!);
    }

    private static void CloseWindow(Window window, MainViewModel vm)
    {
        // Detach the test-built player control first: leaving it assigned on the shared
        // headless application contaminates unrelated tests (see PlayheadFrameStepTests).
        vm.VideoPlayerControl = null;
        foreach (var ownedWindow in window.OwnedWindows.ToArray())
        {
            ownedWindow.Close();
        }

        window.Closing -= vm.OnClosing;
        if (window.IsVisible)
        {
            window.Close();
        }
    }
}
