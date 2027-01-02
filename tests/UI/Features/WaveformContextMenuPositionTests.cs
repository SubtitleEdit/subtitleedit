using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features;

/// <summary>
/// Opening the waveform context menu must not nudge a play-head set by a left-click (#17357):
/// a right-click on the play-head keeps it, a right-click elsewhere snaps to frames like a
/// left-click, and the Menu key / Shift+F10 open the menu at the play-head without seeking.
/// </summary>
public class WaveformContextMenuPositionTests : IDisposable
{
    private readonly TestWindows _windows = new();

    public void Dispose() => _windows.Dispose();

    private const int SampleRate = 100; // 100 px per second at zoom 1

    private sealed class Harness
    {
        public required Window Window { get; init; }
        public required AudioVisualizer Av { get; init; }
        public List<double> Seeks { get; } = new();
        public List<double> MenuPositions { get; } = new();
    }

    private Harness Build(double playheadSeconds)
    {
        var peaks = new WavePeak2[SampleRate * 60];
        for (var i = 0; i < peaks.Length; i++)
        {
            peaks[i] = new WavePeak2(200, -200);
        }

        var av = new AudioVisualizer
        {
            WavePeaks = new WavePeakData2(SampleRate, peaks),
            MenuFlyout = new MenuFlyout(),
            StartPositionSeconds = 0,
            ZoomFactor = 1,
        };
        var window = _windows.Track(new Window { Width = 800, Height = 200, Content = av });
        window.Show();
        Dispatcher.UIThread.RunJobs();
        av.CurrentVideoPositionSeconds = playheadSeconds;

        var h = new Harness { Window = window, Av = av };
        av.OnVideoPositionChanged += (_, e) => h.Seeks.Add(e.PositionInSeconds);
        av.FlyoutMenuOpening += (_, e) => h.MenuPositions.Add(e.PositionInSeconds);
        return h;
    }

    private static void RightClick(Harness h, double x)
    {
        var point = new Point(x, 100);
        h.Window.MouseDown(point, MouseButton.Right);
        h.Window.MouseUp(point, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
    }

    private static T WithSettings<T>(bool snapToFrames, Func<T> action)
    {
        var oldSnap = Se.Settings.Waveform.SnapToFrames;
        var oldFps = Se.Settings.General.CurrentFrameRate;
        var oldRightClickSelects = Se.Settings.Waveform.RightClickSelectsSubtitle;
        try
        {
            Se.Settings.Waveform.SnapToFrames = snapToFrames;
            Se.Settings.General.CurrentFrameRate = 25;
            Se.Settings.Waveform.RightClickSelectsSubtitle = false;
            return action();
        }
        finally
        {
            Se.Settings.Waveform.SnapToFrames = oldSnap;
            Se.Settings.General.CurrentFrameRate = oldFps;
            Se.Settings.Waveform.RightClickSelectsSubtitle = oldRightClickSelects;
        }
    }

    [AvaloniaFact]
    public void Cleanup_ReleasesWindowWhileContextMenuIsOpen()
    {
        var h = Build(2.0);
        RightClick(h, 202);
        Assert.True(h.Av.MenuFlyout!.IsOpen);

        _windows.Dispose();

        Assert.False(h.Av.MenuFlyout.IsOpen);
        Assert.Null(h.Window.PlatformImpl);
    }

    [AvaloniaFact]
    public void RightClickOnPlayhead_DoesNotMoveIt()
    {
        var h = WithSettings(true, () =>
        {
            var harness = Build(2.0);
            RightClick(harness, 202); // 2 px right of the play-head at x = 200
            return harness;
        });

        Assert.Empty(h.Seeks);
        Assert.Equal(2.0, Assert.Single(h.MenuPositions), 6);
        Assert.Equal(2.0, h.Av.CurrentVideoPositionSeconds, 6);
    }

    [AvaloniaFact]
    public void RightClickAwayFromPlayhead_SeeksToFrameSnappedPosition()
    {
        var h = WithSettings(true, () =>
        {
            var harness = Build(2.0);
            RightClick(harness, 401.3); // raw 4.013 s, nearest 25 fps frame 4.000 s
            return harness;
        });

        Assert.Equal(4.0, Assert.Single(h.Seeks), 6);
        Assert.Equal(4.0, Assert.Single(h.MenuPositions), 6);
    }

    [AvaloniaFact]
    public void RightClickAwayFromPlayhead_NoFrameSnap_SeeksToRawPosition()
    {
        var h = WithSettings(false, () =>
        {
            var harness = Build(2.0);
            RightClick(harness, 401.3);
            return harness;
        });

        Assert.Equal(4.013, Assert.Single(h.Seeks), 6);
    }

    [AvaloniaTheory]
    [InlineData(Key.Apps, KeyModifiers.None)]
    [InlineData(Key.F10, KeyModifiers.Shift)]
    public void KeyboardContextMenuKey_OpensMenuAtPlayheadWithoutSeeking(Key key, KeyModifiers modifiers)
    {
        var h = Build(3.21);
        var e = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };

        h.Av.RaiseEvent(e);

        Assert.True(e.Handled);
        Assert.Empty(h.Seeks);
        Assert.Equal(3.21, Assert.Single(h.MenuPositions), 6);
    }

    [AvaloniaFact]
    public void PlainF10_DoesNotOpenWaveformMenu()
    {
        var h = Build(3.21);
        var e = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F10, KeyModifiers = KeyModifiers.None };

        h.Av.RaiseEvent(e);

        Assert.False(e.Handled);
        Assert.Empty(h.MenuPositions);
    }

    [AvaloniaFact]
    public void RightClick_SeeksToExactFractionalFrameOnOffsetGrid()
    {
        var h = WithSettings(true, () =>
        {
            Se.Settings.General.CurrentFrameRate = 23.976;
            var harness = Build(2.0);
            harness.Av.GetFrameGridOffsetSeconds = () => 0.02;
            RightClick(harness, 53); // 530 ms, closest to frame 12 at 520.5 ms
            return harness;
        });

        Assert.Equal(0.5205, Assert.Single(h.Seeks), 9);
        Assert.Equal(0.5205, Assert.Single(h.MenuPositions), 9);
    }

    [AvaloniaFact]
    public void RightClick_UsesUnroundedVariableFrameTimestamp()
    {
        var h = WithSettings(true, () =>
        {
            var harness = Build(2.0);
            var grid = new VariableFrameGrid([0, 0.41, 0.5005, 0.61], 0.02);
            harness.Av.GetExactFrameGrid = () => grid;
            RightClick(harness, 53);
            return harness;
        });

        Assert.Equal(0.5205, Assert.Single(h.Seeks), 9);
        Assert.Equal(0.5205, Assert.Single(h.MenuPositions), 9);
    }
}
