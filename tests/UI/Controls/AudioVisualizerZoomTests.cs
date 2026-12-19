using Avalonia;
using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Controls;

public class AudioVisualizerZoomTests
{
    [AvaloniaTheory]
    [InlineData(true, true, false, 9, 6)]
    [InlineData(true, false, true, 9, 6)]
    [InlineData(true, false, false, 8, 8)]
    [InlineData(false, true, true, 8, 8)]
    [InlineData(false, false, true, 8, 8)]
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
            av.StartPositionSeconds = 8;

            av.ZoomFactor = 2;
            Assert.Equal(zoomedInStart, av.StartPositionSeconds);
            av.ZoomFactor = 0.5;
            Assert.Equal(zoomedOutStart, av.StartPositionSeconds);
            Assert.Equal(10, av.CurrentVideoPositionSeconds);

            av.CurrentVideoPositionSeconds = 0.25;
            av.ZoomFactor = 1;
            Assert.Equal(center && (playing || centerPaused) ? 0 : 8, av.StartPositionSeconds);
        }
        finally
        {
            settings.CenterVideoPosition = oldCenter;
            settings.CenterVideoPositionAlsoWhenPaused = oldPaused;
        }
    }
}
