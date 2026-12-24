using Avalonia;
using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Controls;

public class AudioVisualizerZoomTests
{
    [AvaloniaTheory]
    [InlineData(true, true, false, 9, 6)]
    [InlineData(true, false, true, 9, 6)]
    [InlineData(true, false, false, 9, 9)]
    [InlineData(false, true, true, 9, 9)]
    [InlineData(false, false, true, 9, 9)]
    public void HorizontalZoomRespectsCenterSettings(bool center, bool playing, bool centerPaused,
        double zoomedInStart, double zoomedOutStart)
    {
        var settings = Se.Settings.Waveform;
        var oldCenter = settings.CenterVideoPosition;
        var oldPaused = settings.CenterVideoPositionAlsoWhenPaused;
        try
        {
            settings.CenterVideoPosition = center;
            settings.CenterVideoPositionAlsoWhenPaused = centerPaused;
            var av = new AudioVisualizer
            {
                WavePeaks = new WavePeakData2(100, new WavePeak2[6000]),
                ZoomFactor = 1,
                CurrentVideoPositionSeconds = 10,
                StartPositionSeconds = 8,
                GetIsVideoPlaying = () => playing,
            };
            av.Measure(new Size(400, 100));
            av.Arrange(new Rect(0, 0, 400, 100));
            av.OnVideoPositionChanged += (_, _) => Assert.Fail("Zoom must not seek");

            av.StartPositionSeconds = 7;
            av.VerticalZoomFactor = 2;
            Assert.Equal(7, av.StartPositionSeconds);
            av.StartPositionSeconds = 9; // playhead a quarter into the view, not centered

            av.ZoomFactor = 2;
            Assert.Equal(zoomedInStart, av.StartPositionSeconds);
            av.ZoomFactor = 0.5;
            Assert.Equal(zoomedOutStart, av.StartPositionSeconds);
            Assert.Equal(10, av.CurrentVideoPositionSeconds);

            av.CurrentVideoPositionSeconds = 0.25;
            av.ZoomFactor = 1;
            Assert.Equal(center && (playing || centerPaused) ? 0 : 9, av.StartPositionSeconds);
        }
        finally
        {
            settings.CenterVideoPosition = oldCenter;
            settings.CenterVideoPositionAlsoWhenPaused = oldPaused;
        }
    }

    [AvaloniaTheory]
    [InlineData(1, 5)]
    [InlineData(5, 1)]
    public void ZoomKeepsLeftEdgeUntilTheNextSubtitleJump(double fromZoom, double toZoom)
    {
        WithoutCentering(() =>
        {
            var av = MakeMainWaveform(fromZoom);
            var line = new SubtitleLineViewModel { StartTime = TimeSpan.FromSeconds(30), EndTime = TimeSpan.FromSeconds(32) };
            av.CurrentVideoPositionSeconds = 30;
            av.PositionOnSubtitleJump(line, 30, WaveformJumpPosition.NearLeftEdge, WaveformJumpSource.DoubleClick);

            var left = av.StartPositionSeconds;
            // In small steps, as the slider and the wheel do it.
            for (var i = 1; i <= 40; i++)
            {
                av.ZoomFactor = fromZoom + (toZoom - fromZoom) * i / 40;
                Assert.Equal(left, av.StartPositionSeconds);
            }

            av.PositionOnSubtitleJump(line, 30, WaveformJumpPosition.NearLeftEdge, WaveformJumpSource.DoubleClick);
            Assert.Equal(0.07, (30 - av.StartPositionSeconds) / (av.EndPositionSeconds - av.StartPositionSeconds), 6);
        });
    }

    [AvaloniaTheory]
    [InlineData(5)] // left of the view
    [InlineData(30)] // right of the view
    public void ZoomKeepsLeftEdgeWhenPlayheadIsOutOfView(double playhead)
    {
        WithoutCentering(() =>
        {
            var av = MakeMainWaveform(1);
            av.StartPositionSeconds = 20;
            av.CurrentVideoPositionSeconds = playhead;
            av.ZoomFactor = 2;
            Assert.Equal(20, av.StartPositionSeconds);
        });
    }

    [AvaloniaFact]
    public void ZoomOutNearBeginningKeepsLeftEdge()
    {
        WithoutCentering(() =>
        {
            var av = MakeMainWaveform(2);
            av.StartPositionSeconds = 1;
            av.CurrentVideoPositionSeconds = 2;
            av.ZoomFactor = 0.5;
            Assert.Equal(1, av.StartPositionSeconds);
        });
    }

    [AvaloniaFact]
    public void ZoomDoesNotMoveLinkedWaveformsInOtherWindows()
    {
        WithoutCentering(() =>
        {
            var av = MakeMainWaveform(1);
            av.GetIsVideoPlaying = null;
            av.StartPositionSeconds = 8;
            av.CurrentVideoPositionSeconds = 10;
            av.ZoomFactor = 2;
            Assert.Equal(8, av.StartPositionSeconds);
        });
    }

    private static AudioVisualizer MakeMainWaveform(double zoom)
    {
        var av = new AudioVisualizer
        {
            WavePeaks = new WavePeakData2(100, new WavePeak2[6000]),
            ZoomFactor = zoom,
            GetIsVideoPlaying = () => false,
        };
        av.Measure(new Size(400, 100));
        av.Arrange(new Rect(0, 0, 400, 100));
        return av;
    }

    private static void WithoutCentering(Action test)
    {
        var settings = Se.Settings.Waveform;
        var oldCenter = settings.CenterVideoPosition;
        try
        {
            settings.CenterVideoPosition = false;
            test();
        }
        finally
        {
            settings.CenterVideoPosition = oldCenter;
        }
    }
}
