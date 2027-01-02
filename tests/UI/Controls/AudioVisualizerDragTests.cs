using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System.Reflection;

namespace UITests.Controls;

/// <summary>
/// Waveform drag behavior for issue #13600.
///
/// The drag delta is anchored in absolute waveform time, not pixels: when the view scrolls
/// mid-drag (the position timer jumps the view while the video plays, or the user wheel-scrolls
/// without releasing), the dragged edge must keep following the pointer - SE4 behaved this way,
/// and it is what makes "extend an end cue while the video plays" workable without releasing and
/// re-grabbing the edge once per screenful.
///
/// The classic draw style must also not rebuild its cached per-pixel waveform geometry when a
/// selected line's times change (i.e. on every pointer move of a drag) - the selection is painted
/// as a clipped overlay instead. The fancy style bakes selection into per-column colors, so it
/// still rebuilds.
/// </summary>
public class AudioVisualizerDragTests : IDisposable
{
    // A window left open outlives the test: it keeps the application-wide activation and focused
    // element, so a later test's click or key press is delivered to it instead. The tests close
    // their window on the last line, which leaks one whenever an assertion above it fails - and one
    // stranded window is enough to take the rest of the class down with it.
    private readonly List<Window> _windows = new();
    private readonly bool _snapToFrames = Se.Settings.Waveform.SnapToFrames;
    private readonly bool _snapToShotChanges = Se.Settings.Waveform.SnapToShotChanges;
    private readonly double _frameRate = Se.Settings.General.CurrentFrameRate;

    public void Dispose()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }

        _windows.Clear();
        Se.Settings.Waveform.SnapToFrames = _snapToFrames;
        Se.Settings.Waveform.SnapToShotChanges = _snapToShotChanges;
        Se.Settings.General.CurrentFrameRate = _frameRate;
    }

    private const int SampleRate = 126; // Se.Settings.Waveform.WaveformMinimumSampleRate default
    private const double WidthPx = 800;
    private const double HeightPx = 200;

    private static WavePeakData2 MakePeaks(int seconds)
    {
        var peaks = new WavePeak2[SampleRate * seconds];
        for (var i = 0; i < peaks.Length; i++)
        {
            peaks[i] = new WavePeak2(8000, -8000);
        }

        return new WavePeakData2(SampleRate, peaks);
    }

    private static SubtitleLineViewModel Line(double startSeconds, double endSeconds, string text = "text") => new()
    {
        Text = text,
        StartTime = TimeSpan.FromSeconds(startSeconds),
        EndTime = TimeSpan.FromSeconds(endSeconds),
    };

    private (Window Window, AudioVisualizer Av, List<SubtitleLineViewModel> Lines) Open(params SubtitleLineViewModel[] lines) =>
        Open(false, lines);

    private (Window Window, AudioVisualizer Av, List<SubtitleLineViewModel> Lines) Open(bool useSkia, params SubtitleLineViewModel[] lines)
    {
        AudioVisualizer av = useSkia ? new SkiaAudioVisualizer() : new AudioVisualizer();
        av.WavePeaks = MakePeaks(60);
        av.Width = WidthPx;
        av.Height = HeightPx;

        var list = new List<SubtitleLineViewModel>(lines);
        av.SetPosition(0, list, 0, 0, new List<SubtitleLineViewModel>());

        var window = new Window
        {
            Width = WidthPx,
            Height = HeightPx,
            Content = av,
        };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        return (window, av, list);
    }

    [AvaloniaTheory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void ClickWithSmallPointerMovement_DoesNotChangeTimes_Issue15989(bool useSkia, bool snap, bool multiSelection)
    {
        Se.Settings.Waveform.SnapToFrames = snap;
        Se.Settings.Waveform.SnapToShotChanges = snap;
        Se.Settings.General.CurrentFrameRate = 25;
        var first = Line(1.003, 3.007);
        var second = Line(3.251, 5.009);
        var (window, av, _) = Open(useSkia, first, second);
        var (firstStart, firstEnd, secondStart, secondEnd) = (first.StartTime, first.EndTime, second.StartTime, second.EndTime);
        av.ShotChanges = new List<double> { 1, 3 };
        if (multiSelection)
        {
            av.AllSelectedParagraphs = new List<SubtitleLineViewModel> { first, second };
        }

        var seeks = new List<double>();
        av.OnVideoPositionChanged += (_, e) => seeks.Add(e.PositionInSeconds);

        window.MouseDown(new Point(252, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(254, 100), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();

        // Even a transient edit can be observed by change detection or snapping. At this zoom,
        // two pixels would move the cue about 16 ms despite being treated as a click on release.
        Assert.Equal(firstStart, first.StartTime);
        Assert.Equal(firstEnd, first.EndTime);
        Assert.Equal(secondStart, second.StartTime);
        Assert.Equal(secondEnd, second.EndTime);

        window.MouseUp(new Point(254, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(seeks, position => Math.Abs(position - 254.0 / SampleRate) < 0.001);
        Assert.False(av.IsEditingWithPointer);
        Assert.Equal(firstStart, first.StartTime);
        Assert.Equal(firstEnd, first.EndTime);
        Assert.Equal(secondStart, second.StartTime);
        Assert.Equal(secondEnd, second.EndTime);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(126, -3)]
    [InlineData(126, 0)]
    [InlineData(126, 3)]
    [InlineData(379, -3)]
    [InlineData(379, 0)]
    [InlineData(379, 3)]
    public void ClickNearCueEdge_DoesNotResizeOrSnapTimes(double pressX, double movement)
    {
        Se.Settings.Waveform.SnapToFrames = true;
        Se.Settings.Waveform.SnapToShotChanges = false;
        Se.Settings.General.CurrentFrameRate = 25;
        var line = Line(1.003, 3.007);
        var (window, av, _) = Open(line);
        var (start, end) = (line.StartTime, line.EndTime);

        window.MouseDown(new Point(pressX, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(pressX + movement, 100), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(pressX + movement, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(start, line.StartTime);
        Assert.Equal(end, line.EndTime);
        Assert.False(av.IsEditingWithPointer);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(126)]
    [InlineData(252)]
    [InlineData(378)]
    public void DragReturningNearPress_ContinuesUpdatingTimes(double pressX)
    {
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.SnapToShotChanges = false;
        var line = Line(1, 3);
        var (window, _, _) = Open(line);

        window.MouseDown(new Point(pressX, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(pressX + 63, 100), RawInputModifiers.LeftMouseButton);
        window.MouseMove(new Point(pressX + 1, 100), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();

        if (pressX != 378)
        {
            Assert.Equal(TimeSpan.FromMilliseconds(1008), line.StartTime);
        }

        if (pressX != 126)
        {
            Assert.Equal(TimeSpan.FromMilliseconds(3008), line.EndTime);
        }

        window.MouseUp(new Point(pressX + 1, 100), MouseButton.Left, RawInputModifiers.None);
        window.Close();
    }

    [AvaloniaFact]
    public void DragDoesNotSeekOnRelease_AndNextClickDoesNotMoveTimes()
    {
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.SnapToShotChanges = false;
        var line = Line(1, 3);
        var (window, av, _) = Open(line);
        var seeks = 0;
        av.OnVideoPositionChanged += (_, _) => seeks++;

        window.MouseDown(new Point(252, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(315, 100), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(315, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(TimeSpan.FromMilliseconds(1500), line.StartTime);
        Assert.Equal(TimeSpan.FromMilliseconds(3500), line.EndTime);
        Assert.Equal(0, seeks);

        window.MouseDown(new Point(315, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(316, 100), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(316, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(TimeSpan.FromMilliseconds(1500), line.StartTime);
        Assert.Equal(TimeSpan.FromMilliseconds(3500), line.EndTime);
        Assert.True(seeks > 0);
        window.Close();
    }

    [AvaloniaFact]
    public void DragClampedByNeighbours_LeavesTimesUnchanged_AndStillSeeksOnRelease()
    {
        // The cue sits exactly one minimum gap from both neighbours, so a move has no room in
        // either direction. The pointer did pass the slop, but nothing was edited, so release
        // still behaves like a click (seek) instead of silently doing nothing.
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.SnapToShotChanges = false;
        var before = Line(0, 0.9);
        var line = Line(1, 3);
        var after = Line(3.1, 5);
        var (window, av, _) = Open(before, line, after);
        var seeks = new List<double>();
        av.OnVideoPositionChanged += (_, e) => seeks.Add(e.PositionInSeconds);

        window.MouseDown(new Point(252, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(258, 100), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(TimeSpan.FromSeconds(1), line.StartTime);
        Assert.Equal(TimeSpan.FromSeconds(3), line.EndTime);

        window.MouseUp(new Point(258, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(TimeSpan.FromSeconds(1), line.StartTime);
        Assert.Equal(TimeSpan.FromSeconds(3), line.EndTime);
        Assert.Contains(seeks, position => Math.Abs(position - 258.0 / SampleRate) < 0.001);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(-4)]
    [InlineData(8)]
    public void DragSharedEdge_ResizesTheCueOnTheDragSide_WithoutSeeking(double movement)
    {
        // Two cues share the edge at 3 s (x = 378). Pressing there is an "Or" resize: the
        // direction of the first move past the slop decides which cue gets the edge.
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.SnapToShotChanges = false;
        var first = Line(1, 3);
        var second = Line(3, 5);
        var (window, av, _) = Open(first, second);
        var seeks = 0;
        av.OnVideoPositionChanged += (_, _) => seeks++;

        window.MouseDown(new Point(378, 100), MouseButton.Left, RawInputModifiers.None);
        // The switch to the other cue re-anchors the drag on its first move, so a second move
        // is what actually resizes it.
        window.MouseMove(new Point(378 + movement / 2, 100), RawInputModifiers.LeftMouseButton);
        window.MouseMove(new Point(378 + movement, 100), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(378 + movement, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        if (movement < 0)
        {
            // The shared edge leaves no gap, so the pulled-back end is also clamped to the
            // minimum gap before the second cue; either way it moved left and only it moved.
            Assert.True(first.EndTime.TotalSeconds < 3, $"first end {first.EndTime.TotalSeconds}");
            Assert.Equal(TimeSpan.FromSeconds(3), second.StartTime);
        }
        else
        {
            Assert.Equal(TimeSpan.FromSeconds(3), first.EndTime);
            Assert.True(second.StartTime.TotalSeconds > 3, $"second start {second.StartTime.TotalSeconds}");
        }

        Assert.Equal(TimeSpan.FromSeconds(1), first.StartTime);
        Assert.Equal(TimeSpan.FromSeconds(5), second.EndTime);
        Assert.Equal(0, seeks);
        window.Close();
    }

    [AvaloniaFact]
    public void Assa_Move_LinesWithTheSameTimes_MoveTogether()
    {
        // A clip art is one ASSA drawing line per layer, all 1-3 s; dragging one moved only that layer
        var a = Line(1, 3, "{\\p1}m 0 0 l 10 0 10 10{\\p0}");
        var b = Line(1, 3, "{\\p1}m 5 5 l 15 5 15 15{\\p0}");
        var sign = Line(1, 3, "A sign with the same times");
        var neighbour = Line(4, 5);
        var (window, av, _) = Open(a, b, sign, neighbour);
        av.MovesSameTimeLinesTogether = () => true;

        window.MouseDown(new Point(252, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(315, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(new Point(315, 100), MouseButton.Left, RawInputModifiers.None);

        // +63 px = +0.5 s for the whole stack; the line after it is not part of it
        Assert.All(new[] { a, b, sign }, line => Assert.Equal(1.5, line.StartTime.TotalSeconds, 2));
        Assert.All(new[] { a, b, sign }, line => Assert.Equal(3.5, line.EndTime.TotalSeconds, 2));
        Assert.Equal(4, neighbour.StartTime.TotalSeconds, 2);
        window.Close();
    }

    [AvaloniaFact]
    public void Assa_Move_LinesWithTheSameTimes_StopAtTheNeighbour()
    {
        // A dialogue line with a Comment twin at the same times is a stack too - it must still keep
        // the minimum gap to the next line instead of sliding over it
        var line = Line(1, 3, "Dialogue");
        var twin = Line(1, 3, "Dialogue (original)");
        var neighbour = Line(3.5, 5);
        var (window, av, _) = Open(line, twin, neighbour);
        av.MovesSameTimeLinesTogether = () => true;

        window.MouseDown(new Point(252, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(315, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(new Point(315, 100), MouseButton.Left, RawInputModifiers.None);

        Assert.All(new[] { line, twin }, l => Assert.Equal(3.4, l.EndTime.TotalSeconds, 2));
        Assert.All(new[] { line, twin }, l => Assert.Equal(1.4, l.StartTime.TotalSeconds, 2));
        Assert.Equal(3.5, neighbour.StartTime.TotalSeconds, 2);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(126, 1.5, 3)]  // left edge at x = 1 s, +63 px -> 1.5 s
    [InlineData(378, 1, 3.5)]  // right edge at x = 3 s, +63 px -> 3.5 s
    public void Assa_EdgeDrag_ResizesTheLinesWithTheSameTimes(double edgeX, double expectedStart, double expectedEnd)
    {
        var a = Line(1, 3);
        var b = Line(1, 3);
        var c = Line(1, 3);
        var (window, av, _) = Open(a, b, c);
        av.MovesSameTimeLinesTogether = () => true;

        window.MouseDown(new Point(edgeX, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(edgeX + 63, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(new Point(edgeX + 63, 100), MouseButton.Left, RawInputModifiers.None);

        Assert.All(new[] { a, b, c }, line => Assert.Equal(expectedStart, line.StartTime.TotalSeconds, 2));
        Assert.All(new[] { a, b, c }, line => Assert.Equal(expectedEnd, line.EndTime.TotalSeconds, 2));
        window.Close();
    }

    [AvaloniaFact]
    public void NotAssa_Move_LinesWithTheSameTimes_MovesJustTheOne()
    {
        var a = Line(1, 3);
        var b = Line(1, 3);
        var (window, _, _) = Open(a, b);

        window.MouseDown(new Point(252, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(378, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(new Point(378, 100), MouseButton.Left, RawInputModifiers.None);

        Assert.Single(new[] { a, b }, line => Math.Abs(line.StartTime.TotalSeconds - 2) < 0.01);
        window.Close();
    }

    [AvaloniaFact]
    public void ResizeRight_FollowsPointer_WhileViewIsStatic()
    {
        // One line 1-3 s; at zoom 1 the right edge sits at x = 3 * 126 = 378.
        var (window, av, _) = Open(Line(1, 3));
        var line = av.SelectedParagraph!;

        window.MouseDown(new Point(378, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(478, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        // +100 px = +100/126 s.
        Assert.Equal(3 + 100.0 / SampleRate, line.EndTime.TotalSeconds, 2);

        window.MouseUp(new Point(478, 100), MouseButton.Left, RawInputModifiers.None);
        window.Close();
    }

    [AvaloniaFact]
    public void ResizeRight_FollowsScroll_WhenViewScrollsMidDrag()
    {
        // The #13600 regression: the view scrolling under an active drag must carry the dragged
        // edge along with the pointer. With the old pixel-delta math the edge stayed frozen at
        // the pre-scroll time and the drag went dead at the window border.
        var (window, av, _) = Open(Line(1, 3));
        var line = av.SelectedParagraph!;

        window.MouseDown(new Point(378, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(478, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        // What the position timer does when the playhead crosses the view edge during playback.
        av.StartPositionSeconds = 2;
        window.MouseMove(new Point(479, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        // End = original 3 s + pointer delta (101/126 s) + the 2 s the view scrolled.
        Assert.Equal(3 + 101.0 / SampleRate + 2, line.EndTime.TotalSeconds, 2);

        window.MouseUp(new Point(479, 100), MouseButton.Left, RawInputModifiers.None);
        window.Close();
    }

    [AvaloniaFact]
    public void MoveWholeLine_FollowsScroll_WhenViewScrollsMidDrag()
    {
        var (window, av, _) = Open(Line(1, 3));
        var line = av.SelectedParagraph!;

        // Grab the middle of the line (x = 2 s * 126 = 252) and drag right.
        window.MouseDown(new Point(252, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(302, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1 + 50.0 / SampleRate, line.StartTime.TotalSeconds, 2);

        av.StartPositionSeconds = 2;
        window.MouseMove(new Point(303, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1 + 51.0 / SampleRate + 2, line.StartTime.TotalSeconds, 2);
        Assert.Equal(2, line.Duration.TotalSeconds, 2); // duration preserved by a whole-line move

        window.MouseUp(new Point(303, 100), MouseButton.Left, RawInputModifiers.None);
        window.Close();
    }

    // #14000: hosts (the TTS review window) select the grabbed line on press, before the drag
    // mutates it. The event must name the line under the pointer, fire for both a middle grab
    // and an edge grab, and stay silent for a press on empty waveform (new-selection drag) and
    // when time codes are locked. The args carry a copy of the line (ParagraphEventArgs clones),
    // so identity is checked by Id, as hosts must.
    [AvaloniaFact]
    public void OnDragStarted_FiresWithGrabbedLine_ForMoveAndResize()
    {
        var first = Line(1, 3);
        var second = Line(5, 7);
        var (window, av, _) = Open(first, second);
        var raised = new List<SubtitleLineViewModel>();
        av.OnDragStarted += (_, e) => raised.Add(e.Paragraph);

        // Middle of the second (unselected) line: x = 6 s * 126 = 756.
        window.MouseDown(new Point(756, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(new Point(756, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(raised);
        Assert.Equal(second.Id, raised[0].Id);

        // Right edge of the first line: x = 3 s * 126 = 378.
        window.MouseDown(new Point(378, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(new Point(378, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, raised.Count);
        Assert.Equal(first.Id, raised[1].Id);

        // Empty waveform (x = 4 s) starts a new-selection drag, not a line drag.
        window.MouseDown(new Point(504, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(new Point(504, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, raised.Count);

        window.Close();
    }

    [AvaloniaFact]
    public void OnDragStarted_Silent_WhenReadOnly()
    {
        var (window, av, _) = Open(Line(1, 3));
        av.IsReadOnly = true;
        var raised = 0;
        av.OnDragStarted += (_, _) => raised++;

        window.MouseDown(new Point(252, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(new Point(252, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, raised);
        window.Close();
    }

    /// <summary>Ages the "last pointer edit" stamp past the 500 ms grace, i.e. simulates half a
    /// second of a held-down drag in which the time codes did not change.</summary>
    private static void ExpirePointerEditGrace(AudioVisualizer av)
    {
        var field = typeof(AudioVisualizer).GetField("_lastPointerEditMs", BindingFlags.NonPublic | BindingFlags.Instance)!;
        field.SetValue(av, Environment.TickCount64 - 5000);
    }

    [AvaloniaFact]
    public void IsEditingWithPointer_StaysTrue_WhenDragPausesMidDrag_Issue13636()
    {
        // Undo change detection is suppressed for the whole drag, not just 500 ms after the last
        // time-code-changing move. Holding still mid-drag (or fine-tuning inside one pixel column,
        // where the same-X early return never stamps) used to reopen the window, and the next
        // detection tick banked the half-finished times as an undo entry - so undo stepped back
        // through the middle of the drag instead of to before it.
        var (window, av, _) = Open(Line(1, 3));

        window.MouseDown(new Point(378, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(478, 100), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        Assert.True(av.IsEditingWithPointer);

        ExpirePointerEditGrace(av);
        Assert.True(av.IsEditingWithPointer);

        // The on-video preview settle keeps the plain 500 ms timing: a wasted refresh mid-drag is
        // cheap, and a held pause is when the user wants to see the frame they are aiming at.
        Assert.False(av.IsPointerEditSettling);

        window.MouseUp(new Point(478, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        // Released: only the 500 ms tail is left, and that one has been aged out - so the settled
        // times are free to be snapshotted, once.
        Assert.False(av.IsEditingWithPointer);

        window.Close();
    }

    [AvaloniaFact]
    public void IsEditingWithPointer_False_AfterEscapeCancelsDrag()
    {
        var (window, av, _) = Open(Line(1, 3));

        window.MouseDown(new Point(378, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(478, 100), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        ExpirePointerEditGrace(av);

        Assert.False(av.IsEditingWithPointer);

        window.Close();
    }

    [AvaloniaFact]
    public void IsEditingWithPointer_False_WhenPointerMovesWithNoButtonDown()
    {
        // Self-heal for a drag that never delivered a release: any later button-less move over the
        // waveform clears the flag, so change detection can never stay switched off.
        var (window, av, _) = Open(Line(1, 3));

        window.MouseDown(new Point(378, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(478, 100), RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        ExpirePointerEditGrace(av);
        Assert.True(av.IsEditingWithPointer);

        window.MouseMove(new Point(500, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        ExpirePointerEditGrace(av);

        Assert.False(av.IsEditingWithPointer);

        window.Close();
    }

    [AvaloniaFact]
    public void IsEditingWithPointer_False_ForAPlainClick()
    {
        // A press that starts no drag (empty area click on a waveform with no line under it is a
        // new-selection drag, so click the middle of the line and release without moving) must not
        // suppress change detection at all.
        var (window, av, _) = Open(Line(1, 3));

        window.MouseDown(new Point(252, 100), MouseButton.Left, RawInputModifiers.None);
        Assert.True(av.IsEditingWithPointer); // press established a Moving drag
        window.MouseUp(new Point(252, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.False(av.IsEditingWithPointer);

        window.Close();
    }

    [AvaloniaFact]
    public void NewSelection_LeftToRightDrag_WorksAfterPlainClickAtSameSpot_Issue15716()
    {
        // A plain click on empty waveform (to seek) must not leave an invisible empty selection
        // behind: a later drag starting near the same spot grabbed its left edge, so dragging
        // to the right did nothing and only right-to-left drags made a selection.
        var (window, av, _) = Open(Line(1, 3));

        window.MouseDown(new Point(504, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(new Point(504, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Null(av.NewSelectionParagraph);

        window.MouseDown(new Point(506, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(630, 100), RawInputModifiers.LeftMouseButton);
        window.MouseMove(new Point(756, 100), RawInputModifiers.LeftMouseButton);
        window.MouseUp(new Point(756, 100), MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        var selection = av.NewSelectionParagraph;
        Assert.NotNull(selection);
        Assert.Equal(506.0 / SampleRate, selection!.StartTime.TotalSeconds, 2);
        Assert.Equal(756.0 / SampleRate, selection.EndTime.TotalSeconds, 2);

        window.Close();
    }

    // #14000: the generated-audio length bar. The provider is consulted once per drawn
    // paragraph with the very instance the control draws (hosts key on it), and a render with
    // a provider that overruns the cue, fits the cue, or returns 0 must not throw.
    [AvaloniaFact]
    public void ParagraphAudioLengthProvider_IsAskedPerDrawnParagraph()
    {
        var av = MakeMeasuredVisualizer(WaveformDrawStyle.Classic, out var line);
        var asked = new List<SubtitleLineViewModel>();
        var lengths = new[] { 5.0, 1.0, 0.0 };
        foreach (var length in lengths)
        {
            asked.Clear();
            av.ParagraphAudioLengthProvider = p =>
            {
                asked.Add(p);
                return length;
            };
            RenderFrame(av);
            Assert.Single(asked);
            Assert.Same(line, asked[0]);
        }

        av.ParagraphAudioLengthProvider = null;
        RenderFrame(av);
    }

    private static Geometry FirstCachedWaveformGeometry(AudioVisualizer av)
    {
        var field = typeof(AudioVisualizer).GetField("_waveformCacheDraws", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var list = (System.Collections.IList)field.GetValue(av)!;
        Assert.True(list.Count > 0);
        var (_, _, geometry) = (ValueTuple<IBrush?, IPen?, Geometry>)list[0]!;
        return geometry;
    }

    private static void RenderFrame(AudioVisualizer av)
    {
        var drawingGroup = new DrawingGroup();
        using var context = drawingGroup.Open();
        av.Render(context);
    }

    private static AudioVisualizer MakeMeasuredVisualizer(WaveformDrawStyle style, out SubtitleLineViewModel selectedLine)
    {
        var av = new AudioVisualizer
        {
            WaveformDrawStyle = style,
            WavePeaks = MakePeaks(60),
        };
        av.Measure(new Size(WidthPx, HeightPx));
        av.Arrange(new Rect(0, 0, WidthPx, HeightPx));

        var lines = new List<SubtitleLineViewModel> { Line(1, 3) };
        av.SetPosition(0, lines, 0, 0, new List<SubtitleLineViewModel>());
        selectedLine = lines[0];
        return av;
    }

    [AvaloniaTheory]
    [InlineData(WaveformDrawStyle.Classic)]
    [InlineData(WaveformDrawStyle.Pens)]
    [InlineData(WaveformDrawStyle.Ribbon)]
    public void WaveformWithSelectionOverlay_ReusesGeometryOnSelectedTimeChange(WaveformDrawStyle style)
    {
        // Dragging a selected line changes its times on every pointer move.
        var av = MakeMeasuredVisualizer(style, out var line);

        RenderFrame(av);
        var before = FirstCachedWaveformGeometry(av);

        line.EndTime = line.EndTime + TimeSpan.FromSeconds(0.2);
        RenderFrame(av);
        var after = FirstCachedWaveformGeometry(av);

        Assert.Same(before, after);
    }

    [AvaloniaFact]
    public void FancyWaveformCache_RebuildsOnSelectedTimeChange()
    {
        // The fancy style bakes the selection into per-column colors, so a selected-time change
        // must still invalidate the cached geometry.
        var av = MakeMeasuredVisualizer(WaveformDrawStyle.Fancy, out var line);

        RenderFrame(av);
        var before = FirstCachedWaveformGeometry(av);

        line.EndTime = line.EndTime + TimeSpan.FromSeconds(0.2);
        RenderFrame(av);
        var after = FirstCachedWaveformGeometry(av);

        Assert.NotSame(before, after);
    }

    // A frame project with a 2-frame minimum gap (Amazon): dragging the previous line's end
    // toward the next in-cue stopped at 3 frames. The clamp set the end to "next start minus gap
    // minus 1 ms" and then floored to a frame, so the 1 ms nudge always cost a whole frame.
    [AvaloniaFact]
    public void ResizeRight_ClampsToExactlyMinGap_WhenSnappingToFrames()
    {
        Se.Settings.Waveform.SnapToFrames = true;
        Se.Settings.General.CurrentFrameRate = 25; // one frame = 40 ms

        var (window, av, _) = Open(Line(1, 3), Line(4, 6));
        av.MinGapSeconds = 0.08; // 2 frames
        var line = av.SelectedParagraph!;

        // Right edge of the first line at x = 3 s * 126 = 378; drag it to ~3.97 s, inside the gap.
        window.MouseDown(new Point(378, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(500, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        // 4000 ms - 2 frames = frame 98 = 3920 ms (the old clamp gave frame 97 = 3880 ms).
        Assert.Equal(3920, line.EndTime.TotalMilliseconds);

        window.MouseUp(new Point(500, 100), MouseButton.Left, RawInputModifiers.None);
        window.Close();
    }

    [AvaloniaFact]
    public void ResizeRight_ClampsToExactlyMinGap_AtNonIntegerFrameRate()
    {
        // Times are stored as whole milliseconds, so at 29.97 fps frame 101 is 3370 ms (true
        // 3370.03). A plain floor of (3370 - 67) / 33.37 = 98.99 dropped to frame 98 even without
        // the 1 ms nudge; the bound must be compared at whole-ms resolution.
        Se.Settings.Waveform.SnapToFrames = true;
        Se.Settings.General.CurrentFrameRate = 29.97;

        var next = new SubtitleLineViewModel
        {
            Text = "text",
            StartTime = TimeSpan.FromMilliseconds(3370),
            EndTime = TimeSpan.FromMilliseconds(5000),
        };
        var (window, av, _) = Open(Line(1, 3), next);
        av.MinGapSeconds = 0.067; // 2 frames, as SubtitleFormat.FramesToMilliseconds rounds them
        var line = av.SelectedParagraph!;

        window.MouseDown(new Point(378, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(422, 100), RawInputModifiers.None); // ~3.35 s, inside the gap
        Dispatcher.UIThread.RunJobs();

        // Frame 99 = 3303.3 ms -> 3303 ms, exactly 67 ms before the next start.
        Assert.Equal(3303, line.EndTime.TotalMilliseconds);

        window.MouseUp(new Point(422, 100), MouseButton.Left, RawInputModifiers.None);
        window.Close();
    }

    [AvaloniaFact]
    public void ResizeLeft_ClampsToExactlyMinGap_WhenSnappingToFrames()
    {
        // The mirror clamp: "previous end plus gap plus 1 ms", then ceiling to a frame, opened the
        // gap to 3 frames when the next line's in-cue was dragged back toward the previous out-cue.
        Se.Settings.Waveform.SnapToFrames = true;
        Se.Settings.General.CurrentFrameRate = 25;

        var second = Line(4, 6);
        var (window, av, _) = Open(Line(1, 3), second);
        av.MinGapSeconds = 0.08;

        // Left edge of the second line at x = 4 s * 126 = 504; drag it to ~3.05 s, inside the gap.
        window.MouseDown(new Point(504, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(384, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        // 3000 ms + 2 frames = frame 77 = 3080 ms (the old clamp gave frame 78 = 3120 ms).
        Assert.Equal(3080, second.StartTime.TotalMilliseconds);

        window.MouseUp(new Point(384, 100), MouseButton.Left, RawInputModifiers.None);
        window.Close();
    }

    [AvaloniaFact]
    public void DragEnd_ClampsToLastRealFrameBeforeNeighbourGap()
    {
        Se.Settings.Waveform.SnapToFrames = true;
        Se.Settings.Waveform.SnapToShotChanges = false;
        Se.Settings.General.CurrentFrameRate = 25;
        var (window, av, _) = Open(Line(1, 3), Line(4, 6));
        var grid = new VariableFrameGrid([0, 1, 3, 3.85, 3.9015, 3.965, 4, 6]);
        av.GetExactFrameGrid = () => grid;
        av.MinGapSeconds = 0.08;
        var line = av.SelectedParagraph!;
        window.MouseDown(new Point(378, 100), MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(new Point(500, 100), RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3902, line.EndTime.TotalMilliseconds);
        window.MouseUp(new Point(500, 100), MouseButton.Left, RawInputModifiers.None);
    }
}
