using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Controls;

/// <summary>
/// Waveform multi-selection (#17119) must leave start and end clicks available over other lines (#17641).
/// </summary>
public class AudioVisualizerToggleSelectionTests : IDisposable
{
    private readonly List<Window> _windows = new();
    private readonly bool _snapToFrames = Se.Settings.Waveform.SnapToFrames;
    private readonly bool _snapToShotChanges = Se.Settings.Waveform.SnapToShotChanges;

    private const int SampleRate = 126;

    public void Dispose()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }

        Se.Settings.Waveform.SnapToFrames = _snapToFrames;
        Se.Settings.Waveform.SnapToShotChanges = _snapToShotChanges;
    }

    [Theory]
    [InlineData(KeyModifiers.Control, false, false)]
    [InlineData(KeyModifiers.Control | KeyModifiers.Shift, false, false)]
    [InlineData(KeyModifiers.Shift, false, false)]
    [InlineData(KeyModifiers.Control | KeyModifiers.Alt, false, true)]
    [InlineData(KeyModifiers.None, false, false)]
    [InlineData(KeyModifiers.Meta | KeyModifiers.Alt, true, true)]
    [InlineData(KeyModifiers.Control | KeyModifiers.Alt, true, false)]
    [InlineData(KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift, false, false)]
    [InlineData(KeyModifiers.Meta, true, false)]
    [InlineData(KeyModifiers.Shift, true, false)]
    [InlineData(KeyModifiers.Meta | KeyModifiers.Shift, true, false)]
    [InlineData(KeyModifiers.Control, true, false)]
    [InlineData(KeyModifiers.None, true, false)]
    public void ToggleModifierPerPlatform(KeyModifiers modifiers, bool isMac, bool expected)
    {
        Assert.Equal(expected, AudioVisualizer.IsToggleSelectionModifier(modifiers, isMac));
    }

    private static SubtitleLineViewModel Line(double start, double end) => new()
    {
        Text = "text",
        StartTime = TimeSpan.FromSeconds(start),
        EndTime = TimeSpan.FromSeconds(end),
    };

    private (Window Window, AudioVisualizer Av, List<SubtitleLineViewModel> Toggled) Open(bool useSkia, SubtitleLineViewModel[] lines, SubtitleLineViewModel selected)
    {
        Se.Settings.Waveform.SnapToFrames = false;
        Se.Settings.Waveform.SnapToShotChanges = false;

        AudioVisualizer av = useSkia ? new SkiaAudioVisualizer() : new AudioVisualizer();
        var peaks = new WavePeak2[SampleRate * 60];
        for (var i = 0; i < peaks.Length; i++)
        {
            peaks[i] = new WavePeak2(200, -200);
        }

        av.WavePeaks = new WavePeakData2(SampleRate, peaks);
        av.Width = 1000;
        av.Height = 200;
        av.SetPosition(0, new List<SubtitleLineViewModel>(lines), 0, Array.IndexOf(lines, selected), new List<SubtitleLineViewModel> { selected });
        var toggled = new List<SubtitleLineViewModel>();
        av.OnToggleSelection += (_, e) => toggled.Add(e.Paragraph);

        var window = new Window { Width = 1000, Height = 200, Content = av };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return (window, av, toggled);
    }

    private static void Click(Window window, double seconds, RawInputModifiers modifiers)
    {
        var point = new Point(seconds * SampleRate, 120);
        window.MouseDown(point, MouseButton.Left, modifiers);
        window.MouseUp(point, MouseButton.Left, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private static RawInputModifiers EndModifier => OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    private static RawInputModifiers ToggleModifier => EndModifier | RawInputModifiers.Alt;

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToggleClickOnAnotherLine_TogglesIt_AndLeavesTheSelectedLineAlone(bool useSkia)
    {
        var first = Line(1, 3);
        var second = Line(4, 6);
        var (window, _, toggled) = Open(useSkia, new[] { first, second }, first);

        Click(window, 5, ToggleModifier);

        Assert.Equal(new[] { second.Id }, toggled.Select(p => p.Id));
        Assert.Equal(1, first.StartTime.TotalSeconds, 3);
        Assert.Equal(3, first.EndTime.TotalSeconds, 3);
        Assert.Equal(4, second.StartTime.TotalSeconds, 3);
        Assert.Equal(6, second.EndTime.TotalSeconds, 3);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShiftClickOnAnotherLine_SetsSelectedStart(bool useSkia)
    {
        var first = Line(1, 3);
        var second = Line(4, 6);
        var (window, _, toggled) = Open(useSkia, new[] { first, second }, second);

        Click(window, 2, RawInputModifiers.Shift);

        Assert.Empty(toggled);
        Assert.Equal(2, second.StartTime.TotalSeconds, 3);
        Assert.Equal(1, first.StartTime.TotalSeconds, 3);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void EndClickOnAnotherLine_SetsSelectedEnd(bool useSkia)
    {
        var first = Line(1, 3);
        var second = Line(4, 6);
        var (window, _, toggled) = Open(useSkia, new[] { first, second }, first);

        Click(window, 5, EndModifier);

        Assert.Empty(toggled);
        Assert.Equal(5, first.EndTime.TotalSeconds, 3);
        Assert.Equal(6, second.EndTime.TotalSeconds, 3);
    }

    [AvaloniaTheory]
    [InlineData(2.5)]
    [InlineData(5.0)]
    public void ToggleClickOnOnlySelectedLineOrEmptySpace_LeavesTimingAlone(double seconds)
    {
        var first = Line(1, 3);
        var (window, _, toggled) = Open(false, new[] { first }, first);

        Click(window, seconds, ToggleModifier);

        Assert.Empty(toggled);
        Assert.Equal(1, first.StartTime.TotalSeconds, 3);
        Assert.Equal(3, first.EndTime.TotalSeconds, 3);
    }
}
