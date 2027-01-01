using Avalonia;
using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;
using System.Diagnostics;

namespace UITests.Controls;

/// <summary>
/// The Skia renderer caches the scenery (background, grid, waveform) in an offscreen layer anchored
/// to a 256 device pixel block and blits it translated while the view scrolls inside that block -
/// which is what center-mode playback does on every frame. A cache that drifts by a pixel, or that
/// is not invalidated when the view changes, would show up as a waveform that no longer lines up
/// with the paragraphs and the cursor drawn over it, so these compare the cached output against the
/// same frames drawn without a cache.
/// </summary>
public class SkiaWaveformCacheTests
{
    private const int Width = 800;
    private const int Height = 200;
    private const int SampleRate = 126;

    [AvaloniaFact]
    public void RgbaParagraphFillsFollowColorChangesOnACachedFrame()
    {
        var lines = MakeLines();
        var av = new SkiaAudioVisualizer { WavePeaks = MakePeaks(), ZoomFactor = 1 };
        av.Measure(new Size(Width, Height));
        av.Arrange(new Rect(0, 0, Width, Height));
        av.SetPosition(0, lines, 0.5, 0, [lines[0]]);
        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul));

        byte[] Draw()
        {
            using var operation = av.CreateDrawOperation()!;
            surface.Canvas.Clear(SKColors.Black);
            operation.RenderTo(surface.Canvas);
            using var image = surface.Snapshot();
            using var pixels = image.PeekPixels();
            return pixels.GetPixelSpan().ToArray();
        }

        var red = Avalonia.Media.Color.FromArgb(120, 255, 0, 0);
        var blue = Avalonia.Media.Color.FromArgb(120, 0, 0, 255);
        av.ParagraphBackground = red;
        av.ParagraphSelectedBackground = blue;
        var original = Draw();
        av.ParagraphBackground = blue;
        Assert.False(original.AsSpan().SequenceEqual(Draw()));
        av.ParagraphBackground = red;
        av.ParagraphSelectedBackground = red;
        Assert.False(original.AsSpan().SequenceEqual(Draw()));
        av.ParagraphSelectedBackground = blue;
        Assert.Equal(original, Draw());
    }

    [AvaloniaTheory]
    [InlineData(false, 1.0)]
    [InlineData(true, 1.0)]
    [InlineData(true, 0.5)]
    [InlineData(false, 2.0)]
    public void RenderAdvancesTheCursorAndOnlyScrollsACenteredView(bool centered, double speed)
    {
        var av = new SkiaAudioVisualizer { WavePeaks = MakePeaks(), ZoomFactor = 1 };
        av.Measure(new Size(Width, Height));
        av.Arrange(new Rect(0, 0, Width, Height));
        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul));

        byte[] Draw()
        {
            using var operation = av.CreateDrawOperation()!;
            surface.Canvas.Clear(SKColors.Black);
            operation.RenderTo(surface.Canvas);
            using var image = surface.Snapshot();
            using var pixels = image.PeekPixels();
            return pixels.GetPixelSpan().ToArray();
        }

        // A tick older than the 34 ms cap gives a deterministic offset without sleeping.
        av.StartPositionSeconds = 10;
        av.CurrentVideoPositionSeconds = 13;
        var stationary = Draw();
        av.SetPlayheadMotion(Stopwatch.GetTimestamp() - Stopwatch.Frequency, speed, centered);
        var moving = Draw();
        Assert.Equal(10, av.StartPositionSeconds);
        Assert.Equal(13, av.CurrentVideoPositionSeconds);
        Assert.False(stationary.AsSpan().SequenceEqual(moving));

        var delta = 0.034 * speed;
        av.StartPositionSeconds = centered ? 10 + delta : 10;
        av.CurrentVideoPositionSeconds = 13 + delta;
        av.SetPlayheadMotion(Stopwatch.GetTimestamp(), 0, centered);
        AssertSamePicture(Draw(), moving, WaveformDrawStyle.Classic, "render-time playhead");

        // A backward seek between ticks cancels the previous motion immediately.
        av.SetPlayheadMotion(Stopwatch.GetTimestamp() - Stopwatch.Frequency, speed, centered);
        av.StartPositionSeconds = 10;
        av.CurrentVideoPositionSeconds = 13;
        AssertSamePicture(stationary, Draw(), WaveformDrawStyle.Classic, "seek between ticks");
    }

    [AvaloniaTheory]
    [InlineData(WaveformDrawStyle.Classic, 1f)]
    [InlineData(WaveformDrawStyle.Classic, 2f)]
    [InlineData(WaveformDrawStyle.Fancy, 1f)]
    [InlineData(WaveformDrawStyle.Fancy, 2f)]
    [InlineData(WaveformDrawStyle.Pens, 1f)]
    [InlineData(WaveformDrawStyle.Pens, 1.25f)]
    [InlineData(WaveformDrawStyle.Pens, 2f)]
    [InlineData(WaveformDrawStyle.Ribbon, 1f)]
    [InlineData(WaveformDrawStyle.Ribbon, 1.25f)]
    [InlineData(WaveformDrawStyle.Ribbon, 2f)]
    public void CachedSceneryMatchesUncachedDrawing(WaveformDrawStyle style, float scale)
    {
        // Sub-pixel steps inside one anchor block, then across block boundaries, then a far jump:
        // the cache has to translate, rebuild at the boundary, and rebuild after the jump.
        var starts = new List<double>();
        for (var i = 0; i < 12; i++)
        {
            starts.Add(10 + i * 0.017);
        }

        starts.Add(12.7);
        starts.Add(13.0);
        starts.Add(600.0);

        foreach (var start in starts)
        {
            var uncached = Render(style, SkiaWaveformCacheMode.None, scale, new[] { start });
            var cached = Render(style, SkiaWaveformCacheMode.Image, scale, new[] { start });
            AssertSamePicture(uncached, cached, style, $"start {start}");
        }

        // Scrolling through every position must end on the same picture as jumping straight there:
        // a cache that drifts while translating would only show up this way.
        AssertSamePicture(
            Render(style, SkiaWaveformCacheMode.None, scale, new[] { starts[^1] }),
            Render(style, SkiaWaveformCacheMode.Image, scale, starts.ToArray()),
            style,
            "scrolled through");
    }

    [AvaloniaTheory]
    [InlineData(1f, SKColorType.Bgra8888)]
    [InlineData(1.25f, SKColorType.Rgba8888)]
    [InlineData(2f, SKColorType.Bgra8888)]
    public void RibbonTilesMatchSinglePath(float scale, SKColorType colorType)
    {
        // A canvas backed directly by a bitmap has no SKSurface, so it draws one path.
        const WaveformDrawStyle style = WaveformDrawStyle.Ribbon;
        var starts = new List<double>();
        foreach (var start in new[] { 0.0, 10.051, 13.0, 694.0, 698.0 })
        {
            var reference = Render(style, SkiaWaveformCacheMode.None, scale, [start], colorType: colorType, useBitmap: true, width: 1600);
            // Reuse the tiles across seeks, including a partial waveform with empty trailing tiles.
            starts.Add(start);
            var raster = Render(style, SkiaWaveformCacheMode.None, scale, starts.ToArray(), colorType: colorType, width: 1600);
            AssertSamePicture(reference, raster, style, $"Ribbon at {start}, scale {scale}");
        }
    }

    [AvaloniaTheory]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(2f)]
    public void ClassicDoesNotReuseColumnsBeyondTheEndOfTheAudio(float scale)
    {
        // Only one second of the 700-second signal remains. A previously full buffer
        // must render the same empty tail as a fresh buffer after seeking here.
        const WaveformDrawStyle style = WaveformDrawStyle.Classic;
        AssertSamePicture(
            Render(style, SkiaWaveformCacheMode.Image, scale, [699.0]),
            Render(style, SkiaWaveformCacheMode.Image, scale, [10.0, 699.0]),
            style, "seek to final second");
    }

    /// <summary>
    /// Classic is pixel exact. Compositing through the offscreen layer can round translucent
    /// gradients in Fancy and Pens by a couple of channel levels.
    /// </summary>
    private static void AssertSamePicture(byte[] expected, byte[] actual, WaveformDrawStyle style, string what)
    {
        Assert.Equal(expected.Length, actual.Length);
        var differing = 0;
        var maxDelta = 0;
        var edgeDifferences = 0;
        for (var i = 0; i < expected.Length; i++)
        {
            if (expected[i] != actual[i])
            {
                differing++;
                var delta = Math.Abs(expected[i] - actual[i]);
                maxDelta = Math.Max(maxDelta, delta);
                if (delta > 2)
                {
                    edgeDifferences++;
                }
            }
        }

        if (style == WaveformDrawStyle.Classic)
        {
            Assert.True(differing == 0, $"{what}: {differing} bytes differ (max delta {maxDelta})");
            return;
        }

        if (style == WaveformDrawStyle.Ribbon)
        {
            // At fractional scales, the translucent outline adds a second rounding step on edge pixels.
            Assert.True(maxDelta <= 8 && edgeDifferences < expected.Length / 1000,
                $"{what}: max channel delta {maxDelta}, {edgeDifferences} channels differ by more than two");
        }
        else
        {
            Assert.True(maxDelta <= 2, $"{what}: max channel delta {maxDelta}");
        }
        Assert.True(differing < expected.Length / 20, $"{what}: {differing} of {expected.Length} bytes differ");
    }

    [AvaloniaTheory]
    [InlineData(WaveformDrawStyle.Classic)]
    [InlineData(WaveformDrawStyle.Fancy)]
    [InlineData(WaveformDrawStyle.Pens)]
    [InlineData(WaveformDrawStyle.Ribbon)]
    public void HighlightTracksSelectionChangesWithinBlockAndAcrossRebuilds(WaveformDrawStyle style)
    {
        // Move from one selected range to two, scroll within the block, then cross its boundary.
        // Compare every step with direct path drawing, including after the cache is warm.
        double[] starts = [10, 10.017, 10.034, 11.5];
        for (var i = 1; i < starts.Length; i++)
        {
            var steps = starts[..(i + 1)];
            AssertSamePicture(
                Render(style, SkiaWaveformCacheMode.None, 1.25f, steps, changeSelection: true),
                Render(style, SkiaWaveformCacheMode.Image, 1.25f, steps, changeSelection: true),
                style, $"selection at {starts[i]}");
        }
    }

    [AvaloniaFact]
    public void CachedLayerTracksTheTargetFormatWithoutAResize()
    {
        var renderer = new SkiaWaveformRenderer();
        var frame = new SkiaWaveformFrame { Width = Width, Height = Height, BackgroundColor = SKColors.Black };
        using var bgra = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var rgba = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul));

        renderer.Render(bgra.Canvas, frame);
        Assert.Equal(SKColorType.Bgra8888, renderer.CachedLayerColorType);
        renderer.Render(rgba.Canvas, frame);
        Assert.Equal(SKColorType.Rgba8888, renderer.CachedLayerColorType);
        renderer.Render(bgra.Canvas, frame);
        Assert.Equal(SKColorType.Bgra8888, renderer.CachedLayerColorType);
    }

    [AvaloniaFact]
    public void ReleasedLayerCacheCanBeRebuiltForTheSameFrame()
    {
        var renderer = new SkiaWaveformRenderer();
        var frame = new SkiaWaveformFrame { Width = Width, Height = Height, BackgroundColor = SKColors.Red };
        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        renderer.Render(surface.Canvas, frame);
        renderer.ReleaseLayerCache();
        renderer.ReleaseLayerCache();
        Assert.Null(renderer.CachedLayerColorType);

        surface.Canvas.Clear(SKColors.Black);
        renderer.Render(surface.Canvas, frame);
        Assert.Equal(SKColorType.Rgba8888, renderer.CachedLayerColorType);
        using var pixels = surface.PeekPixels();
        Assert.Equal(SKColors.Red, pixels.GetPixelColor(Width / 2, Height / 2));
        renderer.ReleaseLayerCache();
    }

    [AvaloniaFact]
    public void ClassicRgbaCacheMatchesDirectDrawingAfterScrolling()
    {
        const WaveformDrawStyle style = WaveformDrawStyle.Classic;
        const SKColorType rgba = SKColorType.Rgba8888;
        var direct = Render(style, SkiaWaveformCacheMode.None, 1, [10.051], colorType: rgba);
        var cached = Render(style, SkiaWaveformCacheMode.Image, 1, [10, 10.017, 10.051], colorType: rgba);
        AssertSamePicture(direct, cached, style, "RGBA scroll");
    }

    /// <summary>Renders each start position in order - so a cache sees a real scroll - and returns the last frame.</summary>
    private static byte[] Render(WaveformDrawStyle style, SkiaWaveformCacheMode mode, float scale, double[] starts,
        bool changeSelection = false, SKColorType colorType = SKColorType.Bgra8888, bool useBitmap = false, int width = Width)
    {
        var previousMode = SkiaWaveformRenderer.CacheMode;
        SkiaWaveformRenderer.CacheMode = mode;
        try
        {
            var av = new SkiaAudioVisualizer
            {
                WavePeaks = MakePeaks(),
                WaveformDrawStyle = style,
                DrawGridLines = true,
                WaveformColor = Avalonia.Media.Color.FromArgb(150, 144, 238, 144),
                WaveformSelectedColor = Avalonia.Media.Color.FromArgb(210, 254, 10, 10),
                WaveformBackgroundColor = Avalonia.Media.Color.FromArgb(90, 70, 70, 70),
                WaveformFancyHighColor = Avalonia.Media.Colors.Orange,
            };
            av.Measure(new Size(width, Height));
            av.Arrange(new Rect(0, 0, width, Height));

            var lines = MakeLines();
            var selection = new List<SubtitleLineViewModel> { lines[4] };
            var info = new SKImageInfo((int)(width * scale), (int)(Height * scale), colorType, SKAlphaType.Premul);
            using var surface = useBitmap ? null : SKSurface.Create(info);
            using var bitmap = useBitmap ? new SKBitmap(info) : null;
            using var direct = bitmap == null ? null : new SKCanvas(bitmap);
            var canvas = direct ?? surface!.Canvas;
            foreach (var start in starts)
            {
                if (changeSelection && start != starts[0])
                {
                    selection = [lines[5], lines[6]];
                }
                av.SetPosition(start, lines, start + 2, selection[0].Number - 1, selection);
                using var operation = av.CreateDrawOperation()!;
                canvas.Clear(SKColors.Black);
                canvas.Save();
                canvas.Scale(scale);
                operation.RenderTo(canvas);
                canvas.Restore();
            }

            if (bitmap != null)
            {
                return bitmap.Bytes;
            }

            using var image = surface!.Snapshot();
            using var pixels = image.PeekPixels();
            return pixels.GetPixelSpan().ToArray();
        }
        finally
        {
            SkiaWaveformRenderer.CacheMode = previousMode;
        }
    }

    private static List<SubtitleLineViewModel> MakeLines()
    {
        var lines = new List<SubtitleLineViewModel>();
        for (var i = 0; i < 300; i++)
        {
            lines.Add(new SubtitleLineViewModel
            {
                Number = i + 1,
                Text = "Line " + i + "\nsecond line of text",
                StartTime = TimeSpan.FromSeconds(1 + i * 2.5),
                EndTime = TimeSpan.FromSeconds(3 + i * 2.5),
            });
        }

        return lines;
    }

    private static WavePeakData2 MakePeaks()
    {
        var random = new Random(42);
        var peaks = new WavePeak2[SampleRate * 700];
        for (var i = 0; i < peaks.Length; i++)
        {
            var seconds = i / (double)SampleRate;
            var amplitude = seconds % 0.5 < 0.3 ? random.Next(4000, 28000) : random.Next(0, 900);
            peaks[i] = new WavePeak2((short)amplitude, (short)-random.Next(amplitude / 2, amplitude + 1));
        }

        return new WavePeakData2(SampleRate, peaks);
    }
}
