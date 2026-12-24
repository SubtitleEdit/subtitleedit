using Avalonia;
using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System.Text.Json;
using UITests;

namespace Tests.Features.Main;

public class WaveformJumpPositionTests
{
    [Fact]
    public void ExistingSettingsKeepCurrentBehaviorAndNewChoicePersists()
    {
        var settings = JsonSerializer.Deserialize("""{"Waveform":{}}""", SeJsonContext.Default.Se)!;
        Assert.Equal(WaveformJumpPosition.KeepIfVisible, settings.Waveform.JumpPosition);
        Assert.Equal(7, settings.Waveform.JumpOffsetPercent);
        settings.Waveform.JumpPosition = WaveformJumpPosition.NearLeftEdge;
        settings.Waveform.JumpOffsetPercent = 23;
        var saved = JsonSerializer.Serialize(settings, SeJsonContext.Default.Se);
        var restored = JsonSerializer.Deserialize(saved, SeJsonContext.Default.Se)!.Waveform;
        Assert.Equal(WaveformJumpPosition.NearLeftEdge, restored.JumpPosition);
        Assert.Equal(23, restored.JumpOffsetPercent);
    }

    [AvaloniaTheory]
    [InlineData(0, 1, 2, 15, 15)]
    [InlineData(25, 1, 12, 15, 12.5)]
    [InlineData(25, 5, 1, 15, 14.5)]
    [InlineData(90, 1, 2, 15, 6)]
    [InlineData(25, 1, 2, 1, 0)]
    [InlineData(25, 1, 2, 28, 21)]
    public void JumpOffsetUsesVisibleWidthAndRespectsMediaBounds(int percent, double zoom, double duration,
        double start, double expected)
    {
        using var scope = new SettingsScope("Waveform.JumpOffsetPercent");
        Se.Settings.Waveform.JumpOffsetPercent = percent;
        var waveform = new AudioVisualizer
        {
            WavePeaks = new WavePeakData2(100, new WavePeak2[3000]),
            ZoomFactor = zoom,
        };
        waveform.Measure(new Size(1000, 100));
        waveform.Arrange(new Rect(0, 0, 1000, 100));
        var line = new SubtitleLineViewModel
        {
            StartTime = TimeSpan.FromSeconds(start),
            EndTime = TimeSpan.FromSeconds(start + duration),
        };

        foreach (var source in Enum.GetValues<WaveformJumpSource>())
        {
            waveform.StartPositionSeconds = 3;
            waveform.PositionOnSubtitleJump(line, start, WaveformJumpPosition.NearLeftEdge, source);
            Assert.Equal(expected, waveform.StartPositionSeconds, 6);
        }
    }

    [AvaloniaTheory]
    [InlineData(400, 1)]
    [InlineData(400, AudioVisualizer.MaxZoomFactor)]
    [InlineData(1200, 2)]
    public void LeftAlignmentPlacesTargetAtSevenPercentOfViewport(int width, double zoom)
    {
        var waveform = new AudioVisualizer
        {
            WavePeaks = new WavePeakData2(100, new WavePeak2[3000]),
            ZoomFactor = zoom,
        };
        waveform.Measure(new Size(width, 100));
        waveform.Arrange(new Rect(0, 0, width, 100));
        var line = new SubtitleLineViewModel { StartTime = TimeSpan.FromSeconds(8) };

        waveform.PositionOnSubtitleJump(line, 8, WaveformJumpPosition.NearLeftEdge, WaveformJumpSource.DoubleClick);

        var visibleSeconds = waveform.EndPositionSeconds - waveform.StartPositionSeconds;
        Assert.Equal(0.07, (8 - waveform.StartPositionSeconds) / visibleSeconds, 6);
    }

    [AvaloniaTheory]
    [InlineData(WaveformJumpPosition.KeepIfVisible, 8.33, 5, 5, 5)]
    [InlineData(WaveformJumpPosition.KeepIfVisible, 5, 1, 5, 0)]
    [InlineData(WaveformJumpPosition.KeepIfVisible, 16, 12, 12, 11)]
    [InlineData(WaveformJumpPosition.CenterSubtitle, 8.33, 4.33, 4.33, 4.33)]
    [InlineData(WaveformJumpPosition.NearLeftEdge, 8.33, 7.63, 7.63, 7.63)]
    [InlineData(WaveformJumpPosition.NearLeftEdge, 0.1, 0, 0, 0)]
    [InlineData(WaveformJumpPosition.NearLeftEdge, 28, 21, 21, 21)] // One second of trailing space.
    public void PositionsTenSecondWindow(WaveformJumpPosition mode, double start,
        double doubleClick, double enter, double shortcut)
    {
        var waveform = new AudioVisualizer { WavePeaks = new WavePeakData2(100, new WavePeak2[3000]) };
        waveform.Measure(new Size(1000, 100));
        waveform.Arrange(new Rect(0, 0, 1000, 100));
        var line = new SubtitleLineViewModel
        {
            StartTime = TimeSpan.FromSeconds(start),
            EndTime = TimeSpan.FromSeconds(start + 2),
        };

        CheckPosition(WaveformJumpSource.DoubleClick, doubleClick);
        CheckPosition(WaveformJumpSource.Enter, enter);
        CheckPosition(WaveformJumpSource.StartShortcut, shortcut);

        void CheckPosition(WaveformJumpSource source, double expected)
        {
            waveform.StartPositionSeconds = 5;
            waveform.PositionOnSubtitleJump(line, start, mode, source);
            Assert.Equal(expected, waveform.StartPositionSeconds, 4);
        }
    }

    // The view is 10 seconds wide at 100% zoom and 2 seconds at 500%. Double-click and Enter center
    // the line in both modes, as the start is out of view to begin with.
    [AvaloniaTheory]
    [InlineData(1, 50, 20, 49.3)] // does not fit: start 7% into the view
    [InlineData(5, 50, 20, 49.86)]
    [InlineData(5, 50, 3, 49.86)]
    [InlineData(1, 50, 10, 49.3)] // exactly as long as the view
    [InlineData(1, 50, 9.8, 49.9)] // just fits: still centered, start visible
    [InlineData(1, 50, 2, 46)]
    [InlineData(5, 50, 1, 49.5)]
    [InlineData(1, 0.3, 20, 0)] // the view cannot start before zero
    public void CenteringKeepsTheStartOfALongLineInView(double zoom, double start, double duration, double expected)
    {
        using var scope = new SettingsScope("Waveform.JumpOffsetPercent");
        Se.Settings.Waveform.JumpOffsetPercent = 40;
        var waveform = new AudioVisualizer
        {
            WavePeaks = new WavePeakData2(100, new WavePeak2[20000]),
            ZoomFactor = zoom,
        };
        waveform.Measure(new Size(1000, 100));
        waveform.Arrange(new Rect(0, 0, 1000, 100));
        var line = new SubtitleLineViewModel
        {
            StartTime = TimeSpan.FromSeconds(start),
            EndTime = TimeSpan.FromSeconds(start + duration),
        };

        foreach (var mode in new[] { WaveformJumpPosition.CenterSubtitle, WaveformJumpPosition.KeepIfVisible })
        {
            foreach (var source in new[] { WaveformJumpSource.DoubleClick, WaveformJumpSource.Enter })
            {
                waveform.StartPositionSeconds = 150;
                waveform.PositionOnSubtitleJump(line, start, mode, source);
                Assert.Equal(expected, waveform.StartPositionSeconds, 4);
                Assert.InRange(start, waveform.StartPositionSeconds, waveform.EndPositionSeconds);
            }
        }
    }

    [AvaloniaTheory]
    [InlineData(10, 50, 49.3)]
    [InlineData(10, 60, 50.7)]
    [InlineData(20, 70, 60.7)]
    [InlineData(2, 52, 46)]
    public void TimeCodeNavigationKeepsTheRequestedBoundaryVisible(double duration, double target, double expectedStart)
    {
        var waveform = new AudioVisualizer { WavePeaks = new WavePeakData2(100, new WavePeak2[20000]) };
        waveform.Measure(new Size(1000, 100));
        waveform.Arrange(new Rect(0, 0, 1000, 100));
        var line = new SubtitleLineViewModel
        {
            StartTime = TimeSpan.FromSeconds(50),
            EndTime = TimeSpan.FromSeconds(50 + duration),
        };

        waveform.CenterOnPosition(line, target);

        Assert.Equal(expectedStart, waveform.StartPositionSeconds, 4);
        Assert.InRange(target, waveform.StartPositionSeconds, waveform.EndPositionSeconds);
    }
}
