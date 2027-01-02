using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Controls;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.ValueConverters;

namespace UITests.Controls;

// "Frame numbers" time code mode (#15603): times are shown and typed as absolute frame numbers,
// so a sync offset is "video frame - start frame" with no hh:mm:ss:ff arithmetic.
public class FrameNumbersModeTests : IDisposable
{
    private readonly List<Window> _windows = new();
    private readonly SettingsScope _scope;
    private readonly long _videoOffset;
    private readonly double _frameRate;

    public FrameNumbersModeTests()
    {
        _scope = new SettingsScope("General.UseFrameMode", "General.UseFrameNumbersPersisted");
        _videoOffset = Se.Settings.General.CurrentVideoOffsetInMs;
        _frameRate = Configuration.Settings.General.CurrentFrameRate;

        Se.Settings.General.UseFrameMode = true;
        Se.Settings.General.UseFrameNumbersPersisted = true;
        Se.Settings.General.CurrentVideoOffsetInMs = 0;
        Configuration.Settings.General.CurrentFrameRate = 25;
    }

    public void Dispose()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }

        Configuration.Settings.General.CurrentFrameRate = _frameRate;
        Se.Settings.General.CurrentVideoOffsetInMs = _videoOffset;
        _scope.Dispose();
    }

    // Keys sent with window.KeyPress go to the focused element, and KeyPress first runs any
    // queued dispatcher jobs. A window an earlier test left open can have a focus/activate job
    // still queued; run before our Focus() it lets that window take focus, the Up key never
    // reaches this text box and the value stays put ("62" instead of "63" in a full run).
    // Drain those jobs first, then activate and focus, and check focus actually landed.
    private (Window window, TextBox textBox) Show(Control control)
    {
        Dispatcher.UIThread.RunJobs();

        var window = new Window { Content = control };
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var textBox = control.GetVisualDescendants().OfType<TextBox>().Single();
        window.Activate();
        textBox.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(textBox.IsFocused, $"Focus is on {window.FocusManager?.GetFocusedElement()}");
        return (window, textBox);
    }

    [Fact]
    public void FrameNumbersNeedFrameMode()
    {
        Se.Settings.General.UseFrameMode = false;

        Assert.False(Se.Settings.General.UseFrameNumbers);
    }

    [Theory]
    [InlineData("15230", 609200)]
    [InlineData(" 0 ", 0)]
    [InlineData("-25", -1000)]
    public void ParsesFrameNumbers(string text, int expectedMs)
    {
        Assert.True(FrameNumbers.TryParse(text, out var time));
        Assert.Equal(expectedMs, time.TotalMilliseconds);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData("12.5")]
    [InlineData("00:00:01:00")]
    [InlineData("999999999")] // past 99:59:59 - the millisecond conversion would overflow
    public void RejectsNonFrameNumbers(string text)
    {
        Assert.False(FrameNumbers.TryParse(text, out _));
    }

    [Fact]
    public void GridShowsStartAndDurationAsFrames()
    {
        var start = TimeCodeFullConvert(TimeSpan.FromMilliseconds(609200));
        var duration = TimeSpanToDisplayShortConverter.Instance.Convert(TimeSpan.FromMilliseconds(2480), typeof(string), null, CultureInfo.InvariantCulture);

        Assert.Equal("15230", start);
        Assert.Equal("62", duration);
        Assert.Equal(TimeSpan.FromMilliseconds(609200),
            TimeSpanToDisplayFullConverter.Instance.ConvertBack("15230", typeof(TimeSpan), null, CultureInfo.InvariantCulture));
    }

    private static object TimeCodeFullConvert(TimeSpan time) =>
        TimeSpanToDisplayFullConverter.Instance.Convert(time, typeof(string), null, CultureInfo.InvariantCulture);

    // 23.976 frames are not whole milliseconds and do not line up with the HH:MM:SS:FF grid, so
    // snapping must keep the frame number the user typed.
    [Fact]
    public void SnapKeepsTheTypedFrameNumberAt23976()
    {
        Configuration.Settings.General.CurrentFrameRate = 23.976;

        for (var frame = 14380; frame < 14420; frame++)
        {
            var time = TimeSpan.FromMilliseconds(FrameNumbers.ToMilliseconds(frame));
            Assert.Equal(frame, FrameNumbers.FromMilliseconds(FrameModeTimeSnapper.Snap(time).TotalMilliseconds));
        }
    }

    [AvaloniaFact]
    public void TimeCodeUpDownTypesAndStepsFrames()
    {
        var control = new TimeCodeUpDown { Value = TimeSpan.FromMilliseconds(609200) };
        var (window, textBox) = Show(control);
        Assert.Equal("15230", textBox.Text);

        textBox.SelectAll();
        window.KeyTextInput("16470");
        Assert.Equal("16470", textBox.Text);
        Assert.Equal(658800, control.Value.TotalMilliseconds);

        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Assert.Equal("16471", textBox.Text);

        window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        Assert.Equal("1647", textBox.Text);
        Assert.Equal(65880, control.Value.TotalMilliseconds);
    }

    [AvaloniaFact]
    public void SecondsUpDownShowsDurationAsFrameCount()
    {
        var control = new SecondsUpDown { Value = TimeSpan.FromMilliseconds(2480) };
        var (window, textBox) = Show(control);
        Assert.Equal("62", textBox.Text);

        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Assert.Equal("63", textBox.Text);
        Assert.Equal(2520, control.Value.TotalMilliseconds);
    }

    [Fact]
    public void VariableFrameNumbers_RoundTripThroughAnHourWithOffsetsAndSmpte()
    {
        var times = Enumerable.Range(0, 100000).Select(i => (i / 2 * 3003L + i % 2 * 1001) / 24000.0).ToList();
        var grid = new VariableFrameGrid(times, 0.02002, true);
        foreach (var frame in new[] { 0, 1, 237, 85337, 99999 })
        {
            var text = frame.ToString(CultureInfo.InvariantCulture);
            Assert.True(FrameNumbers.TryParse(text, grid, out var stored));
            var expected = (times[frame] + 0.02002) / 1.001;
            Assert.InRange(Math.Abs(stored.TotalMilliseconds - expected * 1000), 0, 0.500001);
            Assert.Equal(text, FrameNumbers.Format(stored.TotalMilliseconds, grid));
            Assert.True(FrameNumbers.TryParse(text, grid, out var seek, precise: true));
            Assert.Equal(expected, seek.TotalSeconds, 6);
        }

        Assert.False(FrameNumbers.TryParse("100000", grid, out _));
    }

    [Fact]
    public void DurationIncludesTheLastFrameWithoutAddingASeekTarget()
    {
        var grid = new VariableFrameGrid([0, 0.04, 0.1], durationSeconds: 0.24);
        Assert.Equal(1, FrameNumbers.Count(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(240), grid));
        Assert.True(FrameNumbers.TryParse("3", grid, out var end));
        Assert.Equal(240, end.TotalMilliseconds);
        Assert.Equal(0.1, grid.Step(0.1, 1));
    }

    [Fact]
    public void GridConverter_ChangesVideosAndAppliesDisplayOffsetOnlyOnce()
    {
        Se.Settings.General.CurrentVideoOffsetInMs = 3600000;
        VariableFrameGrid? grid = new([0, 0.0417, 0.125125, 0.2], 0.02);
        var converter = new TimeSpanToDisplayFullConverter { GetExactFrameGrid = () => grid };
        var value = TimeSpan.FromMilliseconds(145);
        object Display() => converter.Convert(value, typeof(string), null, CultureInfo.InvariantCulture);
        Assert.Equal("90002", Display());
        Assert.Equal(value, converter.ConvertBack("90002", typeof(TimeSpan), null, CultureInfo.InvariantCulture));
        grid = new([0, 0.125125, 0.2], 0.02);
        Assert.Equal("90001", Display());
        grid = null;
        Assert.Equal("90004", Display());
    }

    [AvaloniaFact]
    public void WaveformAndEditor_UseTheSameFrameForTypingAndStepping()
    {
        var grid = new VariableFrameGrid([0, 0.0417, 0.125125, 0.1665, 0.2], 0.02);
        var waveform = new AudioVisualizer { GetExactFrameGrid = () => grid };
        var control = new TimeCodeUpDown { GetExactFrameGrid = () => grid, Value = TimeSpan.FromMilliseconds(145) };
        var (window, textBox) = Show(control);
        Assert.Equal("2", waveform.GetDisplayTime(0.145125));
        Assert.Equal("2", textBox.Text);
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Assert.Equal("3", textBox.Text);
        Assert.Equal(187, control.Value.TotalMilliseconds);
        textBox.SelectAll();
        window.KeyTextInput("1");
        Assert.Equal(62, control.Value.TotalMilliseconds);
    }

    [AvaloniaFact]
    public void Playhead_ShowsTheHeldPictureAndCannotStepBeyondTheLastOne()
    {
        var grid = new VariableFrameGrid([0, 0.0417, 1.125125], durationSeconds: 1.5);
        var control = new TimeCodeUpDown
        {
            GetExactFrameGrid = () => grid,
            PreciseFramePosition = true,
            Value = TimeSpan.FromSeconds(1),
        };
        var (window, textBox) = Show(control);
        Assert.Equal("1", textBox.Text);
        Assert.Equal("1", new AudioVisualizer { GetExactFrameGrid = () => grid }.GetDisplayTime(1));
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Assert.Equal("2", textBox.Text);
        Assert.Equal(1.125125, control.Value.TotalSeconds, 6);
        control.Value = TimeSpan.FromSeconds(1.5);
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Assert.Equal(1.5, control.Value.TotalSeconds);
        Assert.Equal("2", textBox.Text);
        Assert.False(FrameNumbers.TryParse("3", grid, out _, precise: true));
    }

    [AvaloniaFact]
    public void DurationCount_DependsOnBothEdges()
    {
        var grid = new VariableFrameGrid([0, 0.04, 0.1, 0.2, 0.24]);
        var control = new SecondsUpDown { GetExactFrameGrid = () => grid, Value = TimeSpan.FromMilliseconds(100) };
        var (window, textBox) = Show(control);
        Assert.Equal("2", textBox.Text);
        control.SetValue(SecondsUpDown.FrameStartProperty, TimeSpan.FromMilliseconds(100));
        Assert.Equal("1", textBox.Text);
        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
        Assert.Equal("2", textBox.Text);
        Assert.Equal(140, control.Value.TotalMilliseconds);
    }
}
