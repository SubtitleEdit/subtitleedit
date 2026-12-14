using Avalonia;
using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;

namespace UITests.Controls;

/// <summary>
/// Zoomed out, each device pixel column of the Skia waveform takes the real min/max of the peaks
/// under it, so a click one peak long must still reach full height. Drawn as a polyline through
/// the column edges, the fill averaged neighbouring columns at the pixel centres and such a peak
/// lost about half its height.
/// </summary>
public class SkiaWaveformEnvelopeTests
{
    private const int Width = 800;
    private const int Height = 200;
    private const int SampleRate = 126;
    private const int ClickPeak = SampleRate * 23 + 17; // inside the view for every start below

    [AvaloniaTheory]
    [InlineData(WaveformDrawStyle.Classic, 1f, 0.1)]
    [InlineData(WaveformDrawStyle.Classic, 1.25f, 0.1)]
    [InlineData(WaveformDrawStyle.Classic, 2f, 0.25)]
    [InlineData(WaveformDrawStyle.Fancy, 1f, 0.1)]
    [InlineData(WaveformDrawStyle.Fancy, 1.25f, 0.1)]
    [InlineData(WaveformDrawStyle.Fancy, 2f, 0.25)]
    public void OneColumnPeakKeepsItsFullHeightWhenZoomedOut(WaveformDrawStyle style, float scale, double zoom)
    {
        var previousMode = SkiaWaveformRenderer.CacheMode;
        try
        {
            foreach (var mode in new[] { SkiaWaveformCacheMode.Image, SkiaWaveformCacheMode.None })
            {
                SkiaWaveformRenderer.CacheMode = mode;

                // Whole, fractional and odd sub-pixel scroll positions put the click at every phase
                // within its column.
                foreach (var startOffsetPixels in new[] { 0.0, 0.25, 0.5, 0.8, 3.37 })
                {
                    var start = 20 + startOffsetPixels / (SampleRate * zoom * scale);
                    var top = TopmostWaveformRow(style, scale, zoom, start, mode);

                    // The click is the highest peak: its column reaches the top. The quiet signal
                    // around it stays within a few percent of the middle.
                    Assert.True(top <= 2, $"{style} {mode} scale {scale} zoom {zoom} offset {startOffsetPixels}: click drawn from row {top} of {Height * scale}");
                }
            }
        }
        finally
        {
            SkiaWaveformRenderer.CacheMode = previousMode;
        }
    }

    private static int TopmostWaveformRow(WaveformDrawStyle style, float scale, double zoom, double start, SkiaWaveformCacheMode mode)
    {
        var av = new SkiaAudioVisualizer
        {
            WavePeaks = MakePeaks(),
            WaveformDrawStyle = style,
            ZoomFactor = zoom,
            DrawGridLines = false,
            WaveformColor = Avalonia.Media.Color.FromRgb(0, 255, 0),
            WaveformFancyHighColor = Avalonia.Media.Color.FromRgb(0, 255, 0),
            WaveformBackgroundColor = Avalonia.Media.Color.FromRgb(0, 0, 0),
        };
        av.Measure(new Size(Width, Height));
        av.Arrange(new Rect(0, 0, Width, Height));
        av.SetPosition(start, new List<SubtitleLineViewModel>(), -1, -1, new List<SubtitleLineViewModel>());

        var pixelWidth = (int)(Width * scale);
        var pixelHeight = (int)(Height * scale);
        using var surface = SKSurface.Create(new SKImageInfo(pixelWidth, pixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Black);
        canvas.Save();
        canvas.Scale(scale);
        using (var operation = av.CreateDrawOperation()!)
        {
            operation.RenderTo(canvas);
        }

        canvas.Restore();
        using var image = surface.Snapshot();
        using var pixmap = image.PeekPixels();

        // The time line is drawn along the bottom; only the upper half matters here.
        for (var y = 0; y < pixelHeight / 2; y++)
        {
            for (var x = 0; x < pixelWidth; x++)
            {
                if (pixmap.GetPixelColor(x, y).Green > 40)
                {
                    return y;
                }
            }
        }

        return pixelHeight / 2;
    }

    private static WavePeakData2 MakePeaks()
    {
        var peaks = new WavePeak2[SampleRate * 200];
        for (var i = 0; i < peaks.Length; i++)
        {
            var amplitude = (short)(i == ClickPeak ? 30000 : 600);
            peaks[i] = new WavePeak2(amplitude, (short)-amplitude);
        }

        return new WavePeakData2(SampleRate, peaks);
    }
}
