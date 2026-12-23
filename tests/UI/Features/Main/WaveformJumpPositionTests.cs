using Avalonia;
using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System.Text.Json;

namespace Tests.Features.Main;

public class WaveformJumpPositionTests
{
    [Fact]
    public void ExistingSettingsKeepCurrentBehaviorAndNewChoicePersists()
    {
        var settings = JsonSerializer.Deserialize("""{"Waveform":{}}""", SeJsonContext.Default.Se)!;
        Assert.Equal(WaveformJumpPosition.KeepIfVisible, settings.Waveform.JumpPosition);
        settings.Waveform.JumpPosition = WaveformJumpPosition.NearLeftEdge;
        var saved = JsonSerializer.Serialize(settings, SeJsonContext.Default.Se);
        Assert.Equal(WaveformJumpPosition.NearLeftEdge,
            JsonSerializer.Deserialize(saved, SeJsonContext.Default.Se)!.Waveform.JumpPosition);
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
}
