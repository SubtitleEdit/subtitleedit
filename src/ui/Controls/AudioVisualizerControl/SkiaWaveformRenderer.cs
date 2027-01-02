using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;
using SkiaSharp.HarfBuzz;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Controls.AudioVisualizerControl;

/// <summary>How the scroll-anchored scenery layer (background, grid, waveform) is cached.</summary>
internal enum SkiaWaveformCacheMode
{
    /// <summary>No cache - rebuild and redraw the scenery every frame.</summary>
    None,

    /// <summary>Record the scenery into an <see cref="SKPicture"/> and replay it translated.</summary>
    Picture,

    /// <summary>Rasterize the scenery into an offscreen surface and blit it translated.</summary>
    Image,
}

/// <summary>
/// Render-thread painter for <see cref="SkiaAudioVisualizer"/>: draws one
/// <see cref="SkiaWaveformFrame"/> onto the leased Skia canvas. Owns every buffer, paint and text
/// blob it uses and reuses them across frames, so a steady frame allocates nothing.
/// <para>
/// Coordinates are DIPs (the leased canvas is already scaled); anything that must look crisp is
/// snapped to device pixels via <see cref="_scale"/>. The waveform is built with one point per
/// device pixel column and drawn in a couple of calls - a filled envelope path for the classic
/// style, Gouraud-shaded triangle strips for the fancy style's gradient and glow - so its cost is
/// one tight loop over the peaks, independent of how loud the audio is.
/// </para>
/// </summary>
internal sealed class SkiaWaveformRenderer(SKTypeface? typeface = null, SKTypeface? fallbackTypeface = null)
{
    private const float ChapterFlagHeight = 15;
    private const float ChapterFlagMaxWidth = 170;
    private const float ChapterFlagPadding = 5;
    private const float TimeLineTextOffset = 14;
    private static readonly SKColor ChapterColor = new(0xC0, 0x8A, 0xDF);
    private static readonly SKColor CenterLineColor = new(169, 169, 169, 140);
    private static readonly SKColor TimeLineTickColor = new(128, 128, 128);
    private static readonly SKColor ShotChangeStartColor = new(0, 100, 0, 175);
    private static readonly SKColor ShotChangeEndColor = new(110, 10, 10, 175);
    private static readonly SKColor AudioLengthFitsColor = new(70, 190, 110, 190);
    private static readonly SKColor AudioLengthOverrunColor = new(235, 70, 70, 220);
    private static readonly int[] FrameStepCandidates = { 1, 2, 5, 10, 25, 50, 100, 250, 500, 1000, 2500, 5000 };

    private readonly Lock _lock = new();
    private float _scale = 1;

    private readonly SKPaint _fill = new() { Style = SKPaintStyle.Fill, IsAntialias = false };
    private readonly SKPaint _roundFill = new() { Style = SKPaintStyle.Fill, IsAntialias = true };
    private readonly SKPaint _hairline = new() { Style = SKPaintStyle.Stroke, StrokeWidth = 0, IsAntialias = false };
    private readonly SKPaint _dash = new() { Style = SKPaintStyle.Stroke, IsAntialias = false };
    private readonly SKPaint _vertices = new() { Color = SKColors.White };
    private readonly SKPaint _image = new() { IsAntialias = false };
    private readonly SKPaint _text = new() { IsAntialias = true };
    private readonly SKImageFilter _textBlur = SKImageFilter.CreateBlur(4, 4);
    private readonly SKPaint _ribbonOutline = new()
    {
        Style = SKPaintStyle.Stroke,
        StrokeWidth = (float)RibbonWaveform.OutlineWidth,
        StrokeJoin = SKStrokeJoin.Round,
        IsAntialias = true,
    };
    private readonly List<RibbonWaveform.Column> _ribbonColumns = new(2048);
    private readonly SKBitmap?[] _ribbonTiles = new SKBitmap?[8];
    private readonly SKPath _wavePath = new();
    private readonly SKPathEffect _dashShotChange = SKPathEffect.CreateDash(new[] { 4f, 4f }, 0);
    private static readonly SKPathEffect DashCursor = SKPathEffect.CreateDash(new[] { 3f, 3f }, 1.5f);
    private readonly SkiaTextCache _textCache = new(typeface, fallbackTypeface);

    // Classic uses _upperPoints for its envelope polygon. Fancy uses two vertex pairs
    // per column in each gradient and glow strip.
    private SKPoint[] _upperPoints = Array.Empty<SKPoint>();
    private SKPoint[] _lowerPoints = Array.Empty<SKPoint>();
    private SKPoint[] _upperGlowPoints = Array.Empty<SKPoint>();
    private SKPoint[] _lowerGlowPoints = Array.Empty<SKPoint>();
    private SKColor[] _upperColors = Array.Empty<SKColor>();
    private SKColor[] _lowerColors = Array.Empty<SKColor>();
    private SKColor[] _upperGlowColors = Array.Empty<SKColor>();
    private SKColor[] _lowerGlowColors = Array.Empty<SKColor>();

    // Scroll-anchored cache of everything that depends only on the view: the background, the grid
    // and the waveform. It is anchored to a 256 device pixel block and built one block wider than
    // the control, so scrolling inside the block - what center-mode playback does on every frame -
    // replays the cache translated instead of re-running the per-column peak scan and the fill.
    // Only LayerKey state rebuilds it; the cursor, the paragraphs and (in classic style) the
    // selection are drawn over it every frame.
    private const int CachePadDevicePixels = 256;

    internal static SkiaWaveformCacheMode CacheMode = SkiaWaveformCacheMode.Image;

    private readonly SkiaWaveformFrame _layerFrame = new();
    private SKPixmap? _targetPixels;
    private SKColorType _layerColorType = SKColorType.Bgra8888;
    private SKSurface? _layerSurface;
    internal SKColorType? CachedLayerColorType => _layerImage?.ColorType;
    private SKImage? _layerImage;
    private SKImage? _selectionImage;
    private SKPicture? _layerPicture;
    private LayerKey _layerKey;
    private object? _layerPeaks;
    private bool _layerValid;
    private bool _wavePathValid;
    private float _layerWidth;
    private float _layerHeight;
    private int _layerSurfaceWidth;
    private int _layerSurfaceHeight;
    private static readonly SKSamplingOptions NearestSampling = new(SKFilterMode.Nearest);
    private readonly SKPaint _layerPaint = new() { IsAntialias = false };

    private readonly HashSet<int> _paragraphStartXs = new();
    private readonly HashSet<int> _paragraphEndXs = new();

    private readonly SKPaint _hintPaint = new() { IsAntialias = true };
    private readonly SKPaint _halfLayerPaint = new() { Color = SKColors.White.WithAlpha(128) };

    private static SKColor ToSk(Avalonia.Media.Color c) => new(c.R, c.G, c.B, c.A);

    // Detachment runs on the UI thread. A queued draw or reattachment can rebuild
    // these resources, so serialize cleanup with Render and clear disposed references.
    internal void ReleaseLayerCache()
    {
        lock (_lock)
        {
            _layerValid = false;
            _wavePathValid = false;
            _layerPeaks = null;
            _layerFrame.Peaks = null;
            ReleaseRibbonTiles();
            _targetPixels?.Dispose();
            _targetPixels = null;
            _selectionImage?.Dispose();
            _selectionImage = null;
            _layerImage?.Dispose();
            _layerImage = null;
            _layerSurface?.Dispose();
            _layerSurface = null;
            _layerPicture?.Dispose();
            _layerPicture = null;
        }
    }

    public void Render(SKCanvas canvas, SkiaWaveformFrame f)
    {
        lock (_lock)
        {
            var scale = canvas.TotalMatrix.ScaleX;
            _scale = scale > 0 ? scale : 1;
            _textCache.SetFont(f.FontName, f.FontBold);

            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, f.Width, f.Height));
            try
            {
                DrawScenery(canvas, f);

                if (f.SampleRate > 0)
                {
                    DrawSpectrogram(canvas, f);
                    DrawTimeLine(canvas, f);
                    DrawParagraphs(canvas, f);
                    DrawOriginalCues(canvas, f);
                    DrawShotChanges(canvas, f);
                    DrawChapters(canvas, f);
                    DrawCursor(canvas, f);
                    DrawNewSelection(canvas, f);
                }

                foreach (var button in f.HintButtons)
                {
                    var text = _textCache.Get(button.Text, 13);
                    var box = button.Rect;
                    _hintPaint.Style = SKPaintStyle.Fill;
                    _hintPaint.Color = ToSk(button.IsHovered ? SkiaHintButton.HoverBackgroundColor : SkiaHintButton.BackgroundColor);
                    canvas.DrawRoundRect(box, 5, 5, _hintPaint);
                    _hintPaint.Style = SKPaintStyle.Stroke;
                    _hintPaint.StrokeWidth = 1 / _scale;
                    _hintPaint.Color = ToSk(button.IsHovered ? SkiaHintButton.HoverBorderColor : SkiaHintButton.BorderColor);
                    canvas.DrawRoundRect(box, 5, 5, _hintPaint);
                    DrawText(canvas, text, box.MidX - text.Width / 2, box.MidY - text.Height / 2, new SKColor(220, 220, 220));
                }

                if (f.IsFocused)
                {
                    var inset = 0.5f / _scale;
                    _hairline.Color = f.SelectedColor;
                    canvas.DrawRect(new SKRect(inset, inset, f.Width - inset, f.Height - inset), _hairline);
                }
            }
            finally
            {
                canvas.Restore();
            }
        }
    }

    private float X(SkiaWaveformFrame f, double seconds) => (float)((seconds - f.StartSeconds) * f.PixelsPerSecond);

    private float Snap(double x) => Snap(x, _scale);

    private static float Snap(double x, float scale) => (float)(Math.Round(x * scale) / scale);

    /// <summary>The device pixels a vertical line covers, in DIPs.</summary>
    private static (float Left, float Width) GetLineSpan(double x, float thickness, float scale)
    {
        var width = Math.Max(1 / scale, Snap(thickness, scale));
        return (Snap(x - width / 2, scale), width);
    }

    /// <summary>
    /// The pixels the playhead covers, also used for the part of it on the
    /// <see cref="TimelineTracks"/>, so the line continues unbroken over both controls (#17932).
    /// </summary>
    internal static (float Left, float Width) GetPlayheadSpan(float x, float scale) => GetLineSpan(Math.Max(x, 0.5f), 1, scale);

    private void FillRect(SKCanvas canvas, float left, float top, float width, float height, SKColor color)
    {
        if (width <= 0 || height <= 0 || color.Alpha == 0)
        {
            return;
        }

        _fill.Color = color;
        canvas.DrawRect(SKRect.Create(left, top, width, height), _fill);
    }

    /// <summary>A crisp full-height vertical line of <paramref name="thickness"/> DIPs, at least one device pixel.</summary>
    private void VerticalLine(SKCanvas canvas, double x, float top, float bottom, float thickness, SKColor color)
    {
        var (left, width) = GetLineSpan(x, thickness, _scale);
        FillRect(canvas, left, top, width, bottom - top, color);
    }

    private void DrawText(SKCanvas canvas, SkiaTextCache.ShapedText text, float x, float top, SKColor color)
    {
        if (text.Blob == null)
        {
            return;
        }

        _text.Color = color;
        canvas.DrawText(text.Blob, x, top + text.Baseline, _text);
    }

    /// <summary>
    /// Background, grid and waveform, from the cache when it is still valid, followed by the
    /// classic style's selection overlay (which is never part of the cache, so dragging a selected
    /// line's times never rebuilds the waveform).
    /// </summary>
    private void DrawScenery(SKCanvas canvas, SkiaWaveformFrame f)
    {
        var devicePixelsPerSecond = f.PixelsPerSecond * _scale;
        var startColumn = f.StartSeconds * devicePixelsPerSecond;
        var anchorColumn = devicePixelsPerSecond > 0
            ? Math.Floor(startColumn / CachePadDevicePixels) * CachePadDevicePixels
            : 0;

        // Whole device pixels, so the blit lands on the same grid the scenery was built on.
        var offset = devicePixelsPerSecond > 0 ? (float)(Math.Floor(startColumn - anchorColumn) / _scale) : 0;

        _layerWidth = f.Width + CachePadDevicePixels / _scale;
        _layerHeight = f.Height;

        canvas.Save();
        canvas.Translate(-offset, 0);
        if (CacheMode == SkiaWaveformCacheMode.None || !EnsureLayer(canvas, f, anchorColumn))
        {
            DrawSceneryInto(canvas, f, anchorColumn);
        }
        else if (CacheMode == SkiaWaveformCacheMode.Picture)
        {
            canvas.DrawPicture(_layerPicture);
        }
        else
        {
            // An opaque background means the blit owns every pixel it covers, so it can overwrite
            // instead of blending - the layer is the first thing drawn inside the control.
            _layerPaint.BlendMode = f.BackgroundColor.Alpha == 255 ? SKBlendMode.Src : SKBlendMode.SrcOver;
            canvas.DrawImage(_layerImage, new SKRect(0, 0, _layerImage!.Width, _layerImage.Height),
                new SKRect(0, 0, _layerWidth, _layerHeight), NearestSampling, _layerPaint);
        }

        canvas.Restore();

        if (f.DrawStyle != WaveformDrawStyle.Fancy && f.Peaks != null && f.DisplayMode != WaveformDisplayMode.OnlySpectrogram)
        {
            DrawWaveformSelection(canvas, f, offset);
        }
    }

    private void DrawSceneryInto(SKCanvas canvas, SkiaWaveformFrame source, double anchorColumn)
    {
        _selectionImage?.Dispose();
        _selectionImage = null;
        _wavePathValid = false;
        _layerValid = false;

        // Copy the extended view only when drawing the scenery, never on a cache hit.
        var f = _layerFrame;
        source.CopyViewStateTo(f);
        if (f.DrawStyle != WaveformDrawStyle.Ribbon || f.Peaks == null || f.DisplayMode == WaveformDisplayMode.OnlySpectrogram)
        {
            ReleaseRibbonTiles();
        }

        f.Width = _layerWidth;
        var devicePixelsPerSecond = f.PixelsPerSecond * _scale;
        f.StartSeconds = devicePixelsPerSecond > 0 ? anchorColumn / devicePixelsPerSecond : source.StartSeconds;

        FillRect(canvas, 0, 0, f.Width, f.Height, f.BackgroundColor);
        DrawGridLines(canvas, f);
        if (f.SampleRate > 0)
        {
            DrawWaveform(canvas, f, anchorColumn);
        }
    }

    /// <summary>Returns false when the scenery has to be drawn straight onto the canvas instead.</summary>
    private bool EnsureLayer(SKCanvas target, SkiaWaveformFrame f, double anchorColumn)
    {
        // A different canvas can have the same size but a different channel order.
        // Reuse the pixmap wrapper and drop its borrowed pixel pointer immediately.
        var colorType = SKColorType.Bgra8888;
        if (CacheMode == SkiaWaveformCacheMode.Image && target.Surface?.PeekPixels(_targetPixels ??= new SKPixmap()) == true)
        {
            if (_targetPixels.ColorType == SKColorType.Rgba8888)
            {
                colorType = SKColorType.Rgba8888;
            }

            _targetPixels.Reset();
        }

        if (colorType != _layerColorType)
        {
            _layerColorType = colorType;
            _layerValid = false;
            _layerSurface?.Dispose();
            _layerSurface = null;
        }

        var key = new LayerKey(
            _layerWidth, _layerHeight, f.WaveformHeight, _scale, anchorColumn, f.ZoomFactor,
            f.VerticalZoomFactor, f.SampleRate, f.HighestPeak, (int)f.DisplayMode, (int)f.DrawStyle,
            ColorKey(f.WaveformColor), ColorKey(f.FancyHighColor), ColorKey(f.SelectedColor),
            ColorKey(f.BackgroundColor), f.DrawGridLines, ColorKey(f.GridColor), f.FrameMode, f.FrameRate, f.FrameGridOffsetSeconds, f.ExactGrid, SelectionKey(f));

        var cached = CacheMode == SkiaWaveformCacheMode.Picture ? _layerPicture != null : _layerImage != null;
        if (_layerValid && cached && ReferenceEquals(_layerPeaks, f.Peaks) && _layerKey.Equals(key))
        {
            return true;
        }

        _layerKey = key;
        _layerPeaks = f.Peaks;
        _layerValid = false;

        if (CacheMode == SkiaWaveformCacheMode.Picture)
        {
            using var recorder = new SKPictureRecorder();
            var recording = recorder.BeginRecording(new SKRect(0, 0, _layerWidth, _layerHeight));
            DrawSceneryInto(recording, f, anchorColumn);
            _layerPicture?.Dispose();
            _layerPicture = recorder.EndRecording();
            _layerValid = _layerPicture != null;
            return _layerValid;
        }

        var width = Math.Max(1, (int)Math.Ceiling(_layerWidth * _scale));
        var height = Math.Max(1, (int)Math.Ceiling(_layerHeight * _scale));
        if (_layerSurface == null || _layerSurfaceWidth != width || _layerSurfaceHeight != height)
        {
            _layerSurface?.Dispose();
            _layerSurface = SKSurface.Create(new SKImageInfo(width, height, _layerColorType, SKAlphaType.Premul));
            _layerSurfaceWidth = width;
            _layerSurfaceHeight = height;
        }

        if (_layerSurface == null)
        {
            return false;
        }

        // Before drawing: the snapshot shares the surface's pixels copy-on-write, so redrawing
        // while it is still alive clones the whole layer.
        _layerImage?.Dispose();
        _layerImage = null;

        var layerCanvas = _layerSurface.Canvas;
        layerCanvas.Clear(SKColors.Transparent);
        layerCanvas.Save();
        layerCanvas.Scale(_scale);
        DrawSceneryInto(layerCanvas, f, anchorColumn);
        layerCanvas.Restore();
        _layerImage = _layerSurface.Snapshot();
        _layerValid = _layerImage != null;
        return _layerValid;
    }

    private static uint ColorKey(SKColor c) => ((uint)c.Alpha << 24) | ((uint)c.Red << 16) | ((uint)c.Green << 8) | c.Blue;

    /// <summary>
    /// All styles except Fancy paint the selection over the cached waveform, so its cache is selection
    /// independent; fancy style bakes the selected color into the columns and has to rebuild.
    /// </summary>
    private static long SelectionKey(SkiaWaveformFrame f)
    {
        if (f.DrawStyle != WaveformDrawStyle.Fancy)
        {
            return 0;
        }

        long hash = 17;
        foreach (var (start, end) in f.SelectedRanges)
        {
            hash = hash * 31 + BitConverter.DoubleToInt64Bits(start);
            hash = hash * 31 + BitConverter.DoubleToInt64Bits(end);
        }

        return hash;
    }

    private readonly record struct LayerKey(
        float Width, float Height, float WaveformHeight, float Scale, double AnchorColumn,
        double ZoomFactor, double VerticalZoomFactor, int SampleRate, int HighestPeak,
        int DisplayMode, int DrawStyle, uint WaveformColor, uint FancyHighColor, uint SelectedColor,
        uint BackgroundColor, bool DrawGridLines, uint GridColor, bool FrameMode, double FrameRate, double FrameGridOffsetSeconds, VariableFrameGrid? ExactGrid, long SelectionHash);

    private void DrawGridLines(SKCanvas canvas, SkiaWaveformFrame f)
    {
        // A zero zoom would never advance the line loops below.
        var pps = f.PixelsPerSecond;
        if (!f.DrawGridLines || (f.SampleRate > 0 && pps <= 0))
        {
            return;
        }

        double stepPixels;
        if (f.SampleRate == 0)
        {
            stepPixels = 10;
            for (var x = 0d; x < f.Width; x += stepPixels)
            {
                AddVertical(x);
            }
        }
        else if (f.FrameMode && f.FrameRate >= 1)
        {
            var pixelsPerFrame = pps / f.FrameRate;
            var framesPerStep = PickFramesPerStep(pixelsPerFrame, 8);
            stepPixels = framesPerStep * pixelsPerFrame;
            if (f.ExactGrid is { } grid)
            {
                foreach (var time in grid.GridLines(f.StartSeconds, f.StartSeconds + f.Width / pps, framesPerStep))
                {
                    AddVertical(X(f, time));
                }
            }
            else
            {
                var startFrame = Math.Max(0, (long)Math.Floor((f.StartSeconds - f.FrameGridOffsetSeconds) * f.FrameRate + 1e-6));
                for (var frame = startFrame - startFrame % framesPerStep; ; frame += framesPerStep)
                {
                    var x = X(f, f.FrameGridOffsetSeconds + frame / f.FrameRate);
                    if (x >= f.Width)
                    {
                        break;
                    }

                    AddVertical(x);
                }
            }
        }
        else
        {
            var interval = f.ZoomFactor >= 0.4 ? 0.1 : 1.0;
            stepPixels = interval * pps;
            for (var i = (long)Math.Floor(f.StartSeconds / interval); ; i++)
            {
                var x = X(f, i * interval);
                if (x >= f.Width)
                {
                    break;
                }

                AddVertical(x);
            }
        }

        if (stepPixels >= 1)
        {
            for (var y = stepPixels; y < f.Height; y += stepPixels)
            {
                FillRect(canvas, 0, Snap(y), f.Width, 1 / _scale, f.GridColor);
            }
        }

        // One filled device-pixel rect per line: measured ~4x cheaper than the same lines as a
        // hairline path on the CPU rasterizer, and crisper (no anti-aliased half coverage).
        void AddVertical(double x) => FillRect(canvas, Snap(x), 0, 1 / _scale, f.Height, f.GridColor);
    }

    private static int PickFramesPerStep(double pixelsPerFrame, double minPixelGap)
    {
        foreach (var candidate in FrameStepCandidates)
        {
            if (pixelsPerFrame * candidate >= minPixelGap)
            {
                return candidate;
            }
        }

        return FrameStepCandidates[^1];
    }

    private void DrawWaveform(SKCanvas canvas, SkiaWaveformFrame f, double originColumn)
    {
        var peakData = f.Peaks;
        if (peakData == null || f.DisplayMode == WaveformDisplayMode.OnlySpectrogram)
        {
            return;
        }

        var peaks = peakData.AsSpan();
        if (f.DrawStyle == WaveformDrawStyle.Pens)
        {
            DrawPensWaveform(canvas, f, originColumn, peaks);
            return;
        }

        if (f.DrawStyle == WaveformDrawStyle.Ribbon)
        {
            DrawRibbonWaveform(canvas, f, originColumn, peaks);
            return;
        }

        var fancy = f.DrawStyle == WaveformDrawStyle.Fancy;
        var columns = (int)Math.Ceiling(f.Width * _scale) + 1;
        EnsureStripCapacity(columns * 4, fancy);

        var halfHeight = f.WaveformHeight / 2;
        var yScale = f.VerticalZoomFactor / f.HighestPeak * halfHeight;
        var height = f.Height;

        // Sample on the absolute device pixel grid, so scrolling by a fraction of a pixel moves
        // the picture instead of re-sampling it (no shimmer in center mode). Zoomed out, a column
        // covers several peaks and takes their real min/max instead of interpolating one of them.
        var devicePixelsPerSecond = f.PixelsPerSecond * _scale;
        var columnOffset = (float)(f.StartSeconds * devicePixelsPerSecond - originColumn);
        var peaksPerColumn = f.SampleRate / devicePixelsPerSecond;
        var inverseScale = 1 / _scale;

        double highestPeak = f.HighestPeak;
        var lowThreshold = highestPeak * 0.3;
        var mediumThreshold = highestPeak * 0.6;
        var inverseMediumRange = 1 / (mediumThreshold - lowThreshold);
        var inverseHighRange = 1 / (highestPeak - mediumThreshold);

        var waveformColor = f.WaveformColor;
        var selectedColor = f.SelectedColor;
        var highColor = f.FancyHighColor;

        var ranges = f.SelectedRanges;
        var rangeIndex = 0;
        var drawn = 0;
        var anyGlow = false;

        for (var column = 0; column < columns; column++)
        {
            var peakPosition = (originColumn + column) * peaksPerColumn;
            var i0 = (int)peakPosition;
            if (i0 < 0 || i0 + 1 >= peaks.Length)
            {
                break;
            }

            double max;
            double min;
            if (peaksPerColumn <= 1)
            {
                var weight1 = peakPosition - i0;
                var weight0 = 1 - weight1;
                max = peaks[i0].Max * weight0 + peaks[i0 + 1].Max * weight1;
                min = peaks[i0].Min * weight0 + peaks[i0 + 1].Min * weight1;
            }
            else
            {
                var i1 = Math.Min(peaks.Length, Math.Max(i0 + 1, (int)(peakPosition + peaksPerColumn)));
                int localMax = short.MinValue;
                int localMin = short.MaxValue;
                for (var i = i0; i < i1; i++)
                {
                    var peak = peaks[i];
                    if (peak.Max > localMax)
                    {
                        localMax = peak.Max;
                    }

                    if (peak.Min < localMin)
                    {
                        localMin = peak.Min;
                    }
                }

                max = localMax;
                min = localMin;
            }

            var top = (float)Math.Clamp(halfHeight - max * yScale, 0, height);
            var bottom = (float)Math.Clamp(halfHeight - min * yScale, 0, height);
            if (bottom < top)
            {
                (top, bottom) = (bottom, top);
            }

            if (bottom - top < 1)
            {
                bottom = top + 1;
            }

            var x = (column - columnOffset) * inverseScale;

            if (!fancy)
            {
                // Build the polygon outwards from the middle of the buffer. Even when the
                // audio ends early, the top and bottom edges form one contiguous span.
                var start = (columns + column) * 2;
                var end = (columns - column) * 2;
                _upperPoints[start] = new SKPoint(x, top);
                _upperPoints[start + 1] = new SKPoint(x + inverseScale, top);
                _upperPoints[end - 1] = new SKPoint(x, bottom);
                _upperPoints[end - 2] = new SKPoint(x + inverseScale, bottom);
                drawn = column + 1;
                continue;
            }

            var seconds = (originColumn + column) / devicePixelsPerSecond;
            while (rangeIndex < ranges.Count && ranges[rangeIndex].End < seconds)
            {
                rangeIndex++;
            }

            var isSelected = rangeIndex < ranges.Count && ranges[rangeIndex].Start <= seconds;

            var amplitude = Math.Max(Math.Abs(max), Math.Abs(min));
            var baseColor = isSelected ? selectedColor : waveformColor;
            SKColor full;
            byte glowAlpha = 0;
            if (amplitude < lowThreshold)
            {
                full = baseColor;
            }
            else if (amplitude < mediumThreshold)
            {
                full = Lerp(baseColor, highColor, (float)((amplitude - lowThreshold) * inverseMediumRange));
            }
            else
            {
                var t = (float)Math.Min(1, (amplitude - mediumThreshold) * inverseHighRange);
                full = highColor.WithAlpha((byte)(highColor.Alpha + t * (255 - highColor.Alpha)));
                glowAlpha = (byte)(90 * t);
                anyGlow |= glowAlpha > 0;
            }

            var edge = full.WithAlpha((byte)(full.Alpha * 0.3f));
            var middle = Math.Clamp(halfHeight, top, bottom);
            // Collapse transparent glow quads so Skia skips rasterizing them.
            var glowPixels = glowAlpha == 0 ? 0f : 3f;
            var glow = full.WithAlpha(glowAlpha);
            var clear = full.WithAlpha(0);

            // A vertex pair on both edges of the column, so the column is a flat step one device
            // pixel wide. With one pair per column the strip interpolated between neighbours and a
            // one-column peak (a click, zoomed out) lost about half its height.
            for (var side = 0; side < 2; side++)
            {
                var sx = side == 0 ? x : x + inverseScale;
                var sv = column * 4 + side * 2;
                _upperPoints[sv] = new SKPoint(sx, top);
                _upperPoints[sv + 1] = new SKPoint(sx, middle);
                _upperColors[sv] = edge;
                _upperColors[sv + 1] = full;
                _lowerPoints[sv] = new SKPoint(sx, middle);
                _lowerPoints[sv + 1] = new SKPoint(sx, bottom);
                _lowerColors[sv] = full;
                _lowerColors[sv + 1] = edge;

                _upperGlowPoints[sv] = new SKPoint(sx, top - glowPixels);
                _upperGlowPoints[sv + 1] = new SKPoint(sx, top);
                _upperGlowColors[sv] = clear;
                _upperGlowColors[sv + 1] = glow;
                _lowerGlowPoints[sv] = new SKPoint(sx, bottom);
                _lowerGlowPoints[sv + 1] = new SKPoint(sx, bottom + glowPixels);
                _lowerGlowColors[sv] = glow;
                _lowerGlowColors[sv + 1] = clear;
            }

            drawn = column + 1;
        }

        if (drawn == 0)
        {
            return;
        }

        if (!fancy)
        {
            // A filled envelope polygon: measured ~2.5x faster than the same columns as a
            // Gouraud-shaded triangle strip on the CPU rasterizer.
            _wavePath.Rewind();
            _wavePath.AddPoly(_upperPoints.AsSpan((columns - drawn) * 2, drawn * 4), true);
            _wavePathValid = true;
            _fill.Color = waveformColor;
            canvas.DrawPath(_wavePath, _fill);
            return;
        }

        // Collapse columns past the end of the audio onto the last real vertex.
        CollapseTail(_upperPoints, drawn * 4);
        CollapseTail(_lowerPoints, drawn * 4);
        HorizontalLine(canvas, halfHeight, f.Width, CenterLineColor);
        if (anyGlow)
        {
            CollapseTail(_upperGlowPoints, drawn * 4);
            CollapseTail(_lowerGlowPoints, drawn * 4);
            canvas.DrawVertices(SKVertexMode.TriangleStrip, _upperGlowPoints, _upperGlowColors, _vertices);
            canvas.DrawVertices(SKVertexMode.TriangleStrip, _lowerGlowPoints, _lowerGlowColors, _vertices);
        }

        canvas.DrawVertices(SKVertexMode.TriangleStrip, _upperPoints, _upperColors, _vertices);
        canvas.DrawVertices(SKVertexMode.TriangleStrip, _lowerPoints, _lowerColors, _vertices);
    }

    private void ReleaseRibbonTiles(int keep = 0)
    {
        for (var i = keep; i < _ribbonTiles.Length && _ribbonTiles[i] != null; i++)
        {
            _ribbonTiles[i]!.Dispose();
            _ribbonTiles[i] = null;
        }
    }

    private void DrawRibbonWaveform(SKCanvas canvas, SkiaWaveformFrame f, double originColumn, ReadOnlySpan<WavePeak2> peaks)
    {
        if (f.PixelsPerSecond <= 0)
        {
            return;
        }

        var columns = _ribbonColumns;
        RibbonWaveform.Sample(columns, peaks, originColumn / _scale, f.Width, f.WaveformHeight,
            f.SampleRate / f.PixelsPerSecond, f.VerticalZoomFactor / f.HighestPeak * f.WaveformHeight / 2);
        if (columns.Count == 0)
        {
            return;
        }

        _wavePath.Rewind();
        var count = columns.Count;
        if (_upperPoints.Length < 2 * count)
        {
            _upperPoints = new SKPoint[2 * count];
        }

        for (var i = 0; i < count; i++)
        {
            var column = columns[i];
            _upperPoints[i] = new SKPoint((float)column.X, (float)column.Top);
            _upperPoints[2 * count - 1 - i] = new SKPoint((float)column.X, (float)column.Bottom);
        }

        _wavePath.AddPoly(_upperPoints.AsSpan(0, 2 * count), true);
        _wavePathValid = true;

        var color = AsAvaloniaColor(f.WaveformColor);
        var outline = RibbonWaveform.GetOutline(color, AsAvaloniaColor(f.BackgroundColor));
        var (edge, center) = RibbonWaveform.GetFill(color, outline);
        using var gradient = SKShader.CreateLinearGradient(default, new SKPoint(0, f.WaveformHeight),
            [AsSkiaColor(edge), AsSkiaColor(center), AsSkiaColor(edge)], [0, 0.5f, 1], SKShaderTileMode.Clamp);
        _roundFill.Color = SKColors.White;
        _roundFill.Shader = gradient;
        _ribbonOutline.Color = AsSkiaColor(outline);
        if (!TryDrawRibbonTiles(canvas, count))
        {
            ReleaseRibbonTiles();
            canvas.DrawPath(_wavePath, _roundFill);
            canvas.DrawPath(_wavePath, _ribbonOutline);
        }
        _roundFill.Shader = null;
    }

    // Rasterizing the antialiased fill and round stroke dominates a Ribbon rebuild.
    // Give each worker a private copy of its background and grid. Only the render
    // thread touches the destination canvas, and the full path stays available for selection.
    private bool TryDrawRibbonTiles(SKCanvas canvas, int count)
    {
        var matrix = canvas.TotalMatrix;
        if (count < 320 || Environment.ProcessorCount < 2 || _scale < 1 ||
            matrix != SKMatrix.CreateScaleTranslation(_scale, _scale, matrix.TransX, 0) ||
            matrix.TransX != MathF.Round(matrix.TransX) || canvas.Surface is not { } surface ||
            !surface.PeekPixels(_targetPixels ??= new SKPixmap()))
        {
            return false;
        }

        var info = _targetPixels.Info;
        _targetPixels.Reset();
        if (info.ColorType is not (SKColorType.Bgra8888 or SKColorType.Rgba8888) ||
            info.AlphaType != SKAlphaType.Premul || info.ColorSpace != null)
        {
            return false;
        }

        var width = info.Width;
        // Narrow paths can change Skia's antialiasing at high DPI. Increase the
        // minimum tile width in logical pixels as well as scaling it to device pixels.
        var minWidth = (int)(256 * _scale * _scale);
        var tiles = Math.Min(Math.Min(_ribbonTiles.Length, Environment.ProcessorCount), width / minWidth);
        if (tiles < 2)
        {
            return false;
        }

        ReleaseRibbonTiles(tiles);

        // Clip outside the final tile so Skia's edge coverage at the seam is
        // computed with both neighboring segments present.
        const int bleed = 8;
        var step = (width + tiles - 1) / tiles;
        for (var i = 0; i < tiles; i++)
        {
            var left = Math.Max(0, i * step - bleed);
            var right = Math.Min(width, (i + 1) * step + bleed);
            var tileInfo = info.WithSize(right - left, info.Height);
            var tile = _ribbonTiles[i];
            if (tile == null || tile.Info != tileInfo)
            {
                tile = new SKBitmap(tileInfo);
                _ribbonTiles[i]?.Dispose();
                _ribbonTiles[i] = tile;
            }

            if (!surface.ReadPixels(tileInfo, tile.GetPixels(), tile.RowBytes, left, 0))
            {
                return false;
            }

            // Even a tile past the last peak gets a new background without a path draw.
            tile.NotifyPixelsChanged();
        }

        Parallel.For(0, tiles, i =>
        {
            var left = Math.Max(0, i * step - bleed);
            var tile = _ribbonTiles[i]!;
            var x = matrix.TransX - left;
            var first = Math.Max(0, (int)Math.Floor((-x / _scale - _upperPoints[0].X) / RibbonWaveform.Pitch) - 2);
            var end = Math.Min(count, (int)Math.Ceiling(((tile.Width - x) / _scale - _upperPoints[0].X) / RibbonWaveform.Pitch) + 3);
            if (end <= first)
            {
                return;
            }

            using var path = new SKPath();
            path.AddPoly(_upperPoints.AsSpan(first, end - first), false);
            for (var j = 2 * count - end; j < 2 * count - first; j++)
            {
                path.LineTo(_upperPoints[j]);
            }
            path.Close();

            using var local = new SKCanvas(tile);
            local.Translate(x, 0);
            local.Scale(_scale);
            local.DrawPath(path, _roundFill);
            local.DrawPath(path, _ribbonOutline);
        });

        canvas.Save();
        canvas.ResetMatrix();
        _layerPaint.BlendMode = SKBlendMode.Src;
        for (var i = 0; i < tiles; i++)
        {
            var x = i * step;
            var offset = i == 0 ? 0 : bleed;
            var length = Math.Min(step, width - x);
            canvas.DrawBitmap(_ribbonTiles[i], SKRect.Create(offset, 0, length, info.Height),
                SKRect.Create(x, 0, length, info.Height), _layerPaint);
        }
        canvas.Restore();
        return true;
    }

    private static Avalonia.Media.Color AsAvaloniaColor(SKColor color) =>
        Avalonia.Media.Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue);

    private static SKColor AsSkiaColor(Avalonia.Media.Color color) => new(color.R, color.G, color.B, color.A);

    private void DrawPensWaveform(SKCanvas canvas, SkiaWaveformFrame f, double originColumn, ReadOnlySpan<WavePeak2> peaks)
    {
        var devicePixelsPerSecond = f.PixelsPerSecond * _scale;
        if (devicePixelsPerSecond <= 0 || f.WaveformHeight <= 0)
        {
            return;
        }

        var pitch = PensWaveform.Pitch * (double)_scale;
        var barWidth = PensWaveform.BarWidth * (double)_scale;
        var firstBar = Math.Max(0, Math.Floor(originColumn / pitch));
        var endColumn = originColumn + f.Width * _scale;
        var samplesPerBar = pitch * f.SampleRate / devicePixelsPerSecond;
        var yScale = f.VerticalZoomFactor / f.HighestPeak * f.WaveformHeight / 2;

        _wavePath.Rewind();
        for (var bar = firstBar; bar * pitch < endColumn; bar++)
        {
            if (!PensWaveform.TryGetBar(peaks, bar * samplesPerBar, samplesPerBar, f.WaveformHeight, yScale,
                out var top, out var bottom))
            {
                break;
            }

            var column = bar * pitch;
            var left = (float)((Math.Round(column) - originColumn) / _scale);
            var right = (float)((Math.Round(column + barWidth) - originColumn) / _scale);
            _wavePath.AddRect(new SKRect(left, (float)top, right, (float)bottom));
        }

        _wavePathValid = !_wavePath.IsEmpty;
        if (!_wavePathValid)
        {
            return;
        }

        var color = f.WaveformColor;
        var edge = color.WithAlpha((byte)(color.Alpha * PensWaveform.EdgeOpacity));
        using var gradient = SKShader.CreateLinearGradient(default, new SKPoint(0, f.WaveformHeight),
            [edge, color, edge], [0, 0.5f, 1], SKShaderTileMode.Clamp);
        _fill.Color = SKColors.White;
        _fill.Shader = gradient;
        canvas.DrawPath(_wavePath, _fill);
        _fill.Shader = null;
    }

    /// <summary>
    /// Paint the cached path clipped to each selected range.
    /// Overlapping ranges are merged first so a shared column is painted exactly once.
    /// </summary>
    private void DrawWaveformSelection(SKCanvas canvas, SkiaWaveformFrame f, float offset)
    {
        var ranges = f.SelectedRanges;
        if (ranges.Count == 0 || !_wavePathValid)
        {
            return;
        }

        var paint = f.DrawStyle == WaveformDrawStyle.Ribbon ? _ribbonOutline : _fill;
        paint.Color = f.DrawStyle switch
        {
            WaveformDrawStyle.Classic => SourceOver(f.SelectedColor, f.WaveformColor),
            WaveformDrawStyle.Ribbon => AsSkiaColor(RibbonWaveform.GetOutline(
                AsAvaloniaColor(f.SelectedColor), AsAvaloniaColor(f.BackgroundColor))),
            _ => f.SelectedColor,
        };
        float mergedLeft = 0;
        float mergedRight = 0;
        var hasMerged = false;
        for (var i = 0; i < ranges.Count; i++)
        {
            var left = Math.Max(0, X(f, ranges[i].Start));
            var right = Math.Min(f.Width, X(f, ranges[i].End));
            if (right <= left)
            {
                continue;
            }

            if (hasMerged && left <= mergedRight)
            {
                mergedRight = Math.Max(mergedRight, right);
                continue;
            }

            if (hasMerged)
            {
                PaintEnvelopeClipped(canvas, paint, mergedLeft, mergedRight, f.Height, offset);
            }

            mergedLeft = left;
            mergedRight = right;
            hasMerged = true;
        }

        if (hasMerged)
        {
            PaintEnvelopeClipped(canvas, paint, mergedLeft, mergedRight, f.Height, offset);
        }
    }

    /// <summary>The clip is in view coordinates; the envelope path lives in the cache's anchor space.</summary>
    private void PaintEnvelopeClipped(SKCanvas canvas, SKPaint paint, float left, float right, float height, float offset)
    {
        canvas.Save();
        canvas.ClipRect(new SKRect(left, 0, right, height));
        canvas.Translate(-offset, 0);
        // The highlight follows the same anchored path as the scenery. Rasterize it once
        // per block on demand, then only change the clip when selecting or dragging lines.
        // Re-stroking the entire Ribbon path for every visible range is particularly costly.
        if (CacheMode == SkiaWaveformCacheMode.Image && _layerValid && _selectionImage == null)
        {
            using var surface = SKSurface.Create(new SKImageInfo(_layerSurfaceWidth, _layerSurfaceHeight,
                _layerColorType, SKAlphaType.Premul));
            if (surface != null)
            {
                var overlay = surface.Canvas;
                overlay.Clear(SKColors.Transparent);
                overlay.Scale(_scale);
                overlay.DrawPath(_wavePath, paint);
                _selectionImage = surface.Snapshot();
            }
        }

        if (_selectionImage != null)
        {
            canvas.DrawImage(_selectionImage, new SKRect(0, 0, _layerWidth, _layerHeight), NearestSampling);
        }
        else
        {
            canvas.DrawPath(_wavePath, paint);
        }
        canvas.Restore();
    }

    private void HorizontalLine(SKCanvas canvas, float y, float width, SKColor color) =>
        FillRect(canvas, 0, Snap(y), width, 1 / _scale, color);

    private void EnsureStripCapacity(int vertexCount, bool fancy)
    {
        if (_upperPoints.Length != vertexCount)
        {
            _upperPoints = new SKPoint[vertexCount];
        }

        if (fancy && _lowerPoints.Length != vertexCount)
        {
            _upperColors = new SKColor[vertexCount];
            _lowerPoints = new SKPoint[vertexCount];
            _lowerColors = new SKColor[vertexCount];
            _upperGlowPoints = new SKPoint[vertexCount];
            _upperGlowColors = new SKColor[vertexCount];
            _lowerGlowPoints = new SKPoint[vertexCount];
            _lowerGlowColors = new SKColor[vertexCount];
        }
    }

    private static void CollapseTail(SKPoint[] points, int used)
    {
        var last = points[used - 1];
        for (var i = used; i < points.Length; i++)
        {
            points[i] = last;
        }
    }

    private static SKColor Lerp(SKColor a, SKColor b, float t) => new(
        (byte)(a.Red + t * (b.Red - a.Red)),
        (byte)(a.Green + t * (b.Green - a.Green)),
        (byte)(a.Blue + t * (b.Blue - a.Blue)),
        (byte)(a.Alpha + t * (b.Alpha - a.Alpha)));

    /// <summary>What the classic renderer's selected pen stroked over the waveform pen looks like.</summary>
    private static SKColor SourceOver(SKColor source, SKColor destination)
    {
        var sa = source.Alpha / 255f;
        var da = destination.Alpha / 255f;
        var outAlpha = sa + da * (1 - sa);
        if (outAlpha <= 0)
        {
            return SKColors.Transparent;
        }

        byte Channel(byte s, byte d) => (byte)Math.Clamp((s * sa + d * da * (1 - sa)) / outAlpha, 0, 255);
        return new SKColor(
            Channel(source.Red, destination.Red),
            Channel(source.Green, destination.Green),
            Channel(source.Blue, destination.Blue),
            (byte)(outAlpha * 255));
    }

    private void DrawSpectrogram(SKCanvas canvas, SkiaWaveformFrame f)
    {
        if (f.SpectrogramImages.Count == 0)
        {
            return;
        }

        var top = f.DisplayMode == WaveformDisplayMode.WaveformAndSpectrogram ? f.WaveformHeight : 0;
        var secondsPerImage = f.SpectrogramSampleDuration * f.SpectrogramImageWidth;
        var sampling = new SKSamplingOptions(SKFilterMode.Linear);
        foreach (var (index, image) in f.SpectrogramImages)
        {
            var left = X(f, index * secondsPerImage);
            var right = X(f, index * secondsPerImage + image.Width * f.SpectrogramSampleDuration);
            canvas.DrawImage(image, new SKRect(0, 0, image.Width, image.Height), new SKRect(left, top, right, f.Height), sampling, _image);
        }
    }

    private void DrawTimeLine(SKCanvas canvas, SkiaWaveformFrame f)
    {
        var pps = f.PixelsPerSecond;
        var height = f.Height;
        var labelSize = Math.Max(1, f.FontSize - 1);
        foreach (var label in f.TimeLabels)
        {
            var x = X(f, label.Seconds);
            if (x < -200 || x > f.Width)
            {
                continue;
            }

            VerticalLine(canvas, x, height - 10, height, 1, TimeLineTickColor);
            var text = _textCache.Get(label.Text, labelSize);
            DrawText(canvas, text, x + 2, Math.Max(0, height - text.Height - 2), f.TextColor);
        }

        if (pps > 64)
        {
            for (var second = Math.Floor(f.StartSeconds); second <= f.EndSeconds; second++)
            {
                VerticalLine(canvas, X(f, second + 0.5), height - 5, height, 1, TimeLineTickColor);
            }
        }
    }

    private void DrawParagraphs(SKCanvas canvas, SkiaWaveformFrame f)
    {
        // Editing the original swaps which layer is drawn at half strength.
        if (f.EditOriginal)
        {
            canvas.SaveLayer(_halfLayerPaint);
        }

        DrawParagraphsInner(canvas, f);

        if (f.EditOriginal)
        {
            canvas.Restore();
        }
    }

    private void DrawParagraphsInner(SKCanvas canvas, SkiaWaveformFrame f)
    {
        foreach (var p in f.Paragraphs)
        {
            var left = X(f, p.StartSeconds);
            var right = X(f, p.EndSeconds);
            var width = right - left;
            if (width <= 5)
            {
                continue;
            }

            FillRect(canvas, left, 0, width, f.Height, p.IsSelected ? f.ParagraphSelectedBackgroundColor : f.ParagraphBackgroundColor);
            VerticalLine(canvas, left + 0.5, 0, f.Height, 1, f.ParagraphLeftColor);
            VerticalLine(canvas, right - 0.5, 0, f.Height, 1, f.ParagraphRightColor);

            canvas.Save();
            canvas.ClipRect(SKRect.Create(left + 1, 0, width - 3, f.WorkingTextHeight));
            DrawParagraphText(canvas, f, p, left + 3, TimeLineTextOffset, 255);
            canvas.Restore();

            canvas.Save();
            canvas.ClipRect(SKRect.Create(left + 1, 0, width - 3, f.Height));
            DrawParagraphFooter(canvas, f, p, left, width);
            if (p.BookmarkLabel != null)
            {
                DrawBookmarkTag(canvas, f, p.BookmarkLabel, p.BookmarkColor, left, width);
            }

            canvas.Restore();

            DrawAudioLength(canvas, f, p, left, right);
        }
    }

    private void DrawParagraphText(SKCanvas canvas, SkiaWaveformFrame f, SkiaParagraph p, float x, float y, byte alpha)
    {
        DrawParagraphText(canvas, f, p, x, y, alpha, f.TextColor);
    }

    private void DrawParagraphText(SKCanvas canvas, SkiaWaveformFrame f, SkiaParagraph p, float x, float y, byte alpha, SKColor baseColor)
    {
        // Screen privacy mode (#15300) blurs the subtitle text; the shared text paint is reset
        // below so numbers, durations and time labels stay sharp.
        _text.ImageFilter = f.BlurText ? _textBlur : null;
        try
        {
            DrawParagraphTextLines(canvas, f, p, x, y, alpha, baseColor);
        }
        finally
        {
            _text.ImageFilter = null;
        }
    }

    private void DrawParagraphTextLines(SKCanvas canvas, SkiaWaveformFrame f, SkiaParagraph p, float x, float y, byte alpha, SKColor baseColor)
    {
        var color = baseColor.WithAlpha((byte)(baseColor.Alpha * alpha / 255));
        if (f.UnwrapText)
        {
            DrawText(canvas, _textCache.Get(p.Unwrapped, f.FontSize, p.RightToLeft), x, y, color);
            return;
        }

        foreach (var line in p.Lines)
        {
            var text = _textCache.Get(line, f.FontSize, p.RightToLeft);
            DrawText(canvas, text, x, y, color);
            y += text.Height;
            if (y > f.Height)
            {
                break;
            }
        }
    }

    private void DrawParagraphFooter(SKCanvas canvas, SkiaWaveformFrame f, SkiaParagraph p, float left, float width)
    {
        const float padding = 3;
        SkiaTextCache.ShapedText? baseLine = null;
        if (p.NumberAndDurationLabel != null)
        {
            var withDuration = _textCache.Get(p.NumberAndDurationLabel, f.FontSize);
            baseLine = withDuration.Width >= width - padding - 1 && p.NumberLabel != null
                ? _textCache.Get(p.NumberLabel, f.FontSize)
                : withDuration;
        }
        else if (p.NumberLabel != null)
        {
            baseLine = _textCache.Get(p.NumberLabel, f.FontSize);
        }

        var y = f.Height - TimeLineTextOffset;
        var x = left + padding;
        if (baseLine != null)
        {
            y -= baseLine.Height;
            DrawText(canvas, baseLine, x, y, f.TextColor);
        }

        if (p.CpsLabel != null)
        {
            var cps = _textCache.Get(p.CpsLabel, f.FontSize);
            DrawText(canvas, cps, x, y - cps.Height, f.TextColor);
        }
    }

    private readonly SKPath _bookmarkRibbon = new();

    /// <summary>See <see cref="WaveformBookmark"/>.</summary>
    private void DrawBookmarkTag(SKCanvas canvas, SkiaWaveformFrame f, string label, SKColor color, float regionLeft, float regionWidth)
    {
        var text = label.Length > 0 ? _textCache.Get(label, f.FontSize) : null;
        var height = (float)Math.Max(WaveformBookmark.MinHeight, (text?.Height ?? 0) + 4);
        var width = (float)(WaveformBookmark.Padding * 2 + WaveformBookmark.RibbonWidth) + (text != null ? (float)WaveformBookmark.Gap + text.Width : 0);
        width = Math.Min(width, regionWidth - 4);
        if (width < WaveformBookmark.RibbonWidth + 4)
        {
            return;
        }

        var x = regionLeft + 2;
        var top = (float)WaveformBookmark.GetTop(0, f.WorkingTextHeight);
        var tag = SKRect.Create(x, top, width, height);
        _roundFill.Color = color;
        canvas.DrawRoundRect(tag, (float)WaveformBookmark.CornerRadius, (float)WaveformBookmark.CornerRadius, _roundFill);

        var dark = WaveformBookmark.UseDarkForeground(color.Red, color.Green, color.Blue);
        var foreground = dark ? SKColors.Black : SKColors.White;
        _bookmarkRibbon.Reset();
        var points = WaveformBookmark.GetRibbon(x + WaveformBookmark.Padding, top + 3, height - 6);
        _bookmarkRibbon.MoveTo((float)points[0].X, (float)points[0].Y);
        for (var i = 1; i < points.Length; i++)
        {
            _bookmarkRibbon.LineTo((float)points[i].X, (float)points[i].Y);
        }

        _bookmarkRibbon.Close();
        _roundFill.Color = foreground;
        canvas.DrawPath(_bookmarkRibbon, _roundFill);

        if (text == null)
        {
            return;
        }

        canvas.Save();
        canvas.ClipRect(tag);
        _text.ImageFilter = f.BlurText ? _textBlur : null;
        try
        {
            var textX = x + (float)(WaveformBookmark.Padding + WaveformBookmark.RibbonWidth + WaveformBookmark.Gap);
            DrawText(canvas, text, textX, top + (height - text.Height) / 2, foreground);
        }
        finally
        {
            _text.ImageFilter = null;
            canvas.Restore();
        }
    }

    private void DrawAudioLength(SKCanvas canvas, SkiaWaveformFrame f, SkiaParagraph p, float left, float right)
    {
        if (p.AudioSeconds <= 0)
        {
            return;
        }

        const float barHeight = 4;
        var audioRight = X(f, p.StartSeconds + p.AudioSeconds);
        var y = f.WorkingTextHeight - barHeight - 1;
        var fitsRight = Math.Min(audioRight, right - 1);
        if (fitsRight > left + 1)
        {
            FillRect(canvas, left + 1, y, fitsRight - left - 1, barHeight, AudioLengthFitsColor);
        }

        if (audioRight > right)
        {
            FillRect(canvas, right - 1, y, audioRight - right + 1, barHeight, AudioLengthOverrunColor);
        }
    }

    private void DrawOriginalCues(SKCanvas canvas, SkiaWaveformFrame f)
    {
        if (f.OriginalCues.Count == 0)
        {
            return;
        }

        var top = f.Height / 2;
        var height = f.Height - top;
        // Half strength as a reference, full while the original is the layer being edited.
        var full = f.EditOriginal;
        SKColor Half(SKColor c) => full ? c : c.WithAlpha((byte)(c.Alpha / 2));
        foreach (var cue in f.OriginalCues)
        {
            var left = X(f, cue.StartSeconds);
            var right = X(f, cue.EndSeconds);
            if (right - left <= 5)
            {
                continue;
            }

            FillRect(canvas, left, top, right - left, height, Half(f.ParagraphBackgroundColor));
            VerticalLine(canvas, left + 0.5, top, f.Height, 1, Half(f.ParagraphLeftColor));
            VerticalLine(canvas, right - 0.5, top, f.Height, 1, Half(f.ParagraphRightColor));
            canvas.Save();
            canvas.ClipRect(SKRect.Create(left + 1, top, right - left - 3, height));
            // The text stays at full strength - at half it was hard to read on top of the
            // waveform peaks (#17119); the dimmed background and edges mark it as the reference.
            DrawParagraphText(canvas, f, cue, left + 3, top + TimeLineTextOffset, 255, f.OriginalTextColor);
            canvas.Restore();
        }
    }

    private void DrawShotChanges(SKCanvas canvas, SkiaWaveformFrame f)
    {
        if (f.ShotChanges.Count == 0)
        {
            return;
        }

        // Same "shot change sits on a paragraph edge / the cursor" highlighting as the classic
        // renderer, compared on whole DIP positions like it does.
        _paragraphStartXs.Clear();
        _paragraphEndXs.Clear();
        foreach (var p in f.Paragraphs)
        {
            _paragraphStartXs.Add((int)Math.Round(X(f, p.StartSeconds)));
            _paragraphEndXs.Add((int)Math.Round(X(f, p.EndSeconds)));
        }

        var cursorX = f.CursorSeconds >= 0 ? (int)Math.Round(X(f, f.CursorSeconds)) : int.MinValue;
        foreach (var seconds in f.ShotChanges)
        {
            var x = X(f, seconds);
            var rounded = (int)Math.Round(x);
            if (rounded <= 0 || x >= f.Width)
            {
                continue;
            }

            if (rounded == cursorX)
            {
                VerticalLine(canvas, rounded, 0, f.Height, 2, f.ShotChangeColor);
                // At the cursor's exact position, which the dashes and the tracks above use too.
                var (left, width) = GetPlayheadSpan(X(f, f.CursorSeconds), _scale);
                FillRect(canvas, left, 0, width, f.Height, f.CursorColor);
            }
            else if (_paragraphStartXs.Contains(rounded) || _paragraphEndXs.Contains(rounded))
            {
                VerticalLine(canvas, rounded, 0, f.Height, 2, f.ShotChangeColor);
                _dash.StrokeWidth = 2;
                _dash.PathEffect = _dashShotChange;
                _dash.Color = _paragraphStartXs.Contains(rounded) ? ShotChangeStartColor : ShotChangeEndColor;
                canvas.DrawLine(Snap(rounded), 0, Snap(rounded), f.Height, _dash);
            }
            else
            {
                VerticalLine(canvas, rounded, 0, f.Height, 1, f.ShotChangeColor);
            }
        }
    }

    private void DrawChapters(SKCanvas canvas, SkiaWaveformFrame f)
    {
        foreach (var chapter in f.Chapters)
        {
            var x = X(f, chapter.Seconds);
            if (x >= 0)
            {
                VerticalLine(canvas, x, 0, f.Height, 1.5f, ChapterColor.WithAlpha(217));
            }

            if (string.IsNullOrEmpty(chapter.Title))
            {
                continue;
            }

            var available = chapter.NextSeconds == double.MaxValue ? float.MaxValue : X(f, chapter.NextSeconds) - x;
            if (available < 12)
            {
                continue;
            }

            var text = _textCache.Get(chapter.Title, 10);
            var flag = SKRect.Create(x, 0, Math.Min(Math.Min(ChapterFlagMaxWidth, text.Width + ChapterFlagPadding * 2), available), ChapterFlagHeight);
            _roundFill.Color = ChapterColor.WithAlpha(230);
            canvas.DrawRoundRect(flag, 3, 3, _roundFill);
            canvas.Save();
            canvas.ClipRect(flag);
            DrawText(canvas, text, x + ChapterFlagPadding, (ChapterFlagHeight - text.Height) / 2, SKColors.Black);
            canvas.Restore();
        }
    }

    private void DrawCursor(SKCanvas canvas, SkiaWaveformFrame f)
    {
        if (f.CursorSeconds < 0)
        {
            return;
        }

        var x = X(f, f.CursorSeconds);
        if (x < 0 || x >= f.Width)
        {
            return;
        }

        var (left, width) = GetPlayheadSpan(x, _scale);
        if (!f.CursorOnShotChange)
        {
            FillRect(canvas, left, 0, width, f.Height, f.CursorColor);
            return;
        }

        DrawPlayheadDashes(canvas, left + width / 2, f.Height, _dash);
    }

    /// <summary>The dashes that mark a playhead on a shot change, centered on its solid line.</summary>
    internal static void DrawPlayheadDashes(SKCanvas canvas, float centerX, float height, SKPaint paint)
    {
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 1.5f;
        paint.PathEffect = DashCursor;
        paint.Color = SKColors.LightCyan;
        canvas.DrawLine(centerX, 0, centerX, height, paint);
    }

    private void DrawNewSelection(SKCanvas canvas, SkiaWaveformFrame f)
    {
        if (!f.HasNewSelection)
        {
            return;
        }

        var left = X(f, f.NewSelectionStartSeconds);
        var right = X(f, f.NewSelectionEndSeconds);
        var width = right - left;
        if (right < 0 || left > f.Width)
        {
            return;
        }

        FillRect(canvas, left, 0, width, f.Height, f.ParagraphBackgroundColor);
        if (f.NewSelectionLabel == null || width <= 5)
        {
            return;
        }

        var text = _textCache.Get(f.NewSelectionLabel, f.FontSize);
        if (text.Width >= width - 4)
        {
            return;
        }

        DrawText(canvas, text, left + (width - text.Width) / 2, f.Height - TimeLineTextOffset - text.Height, f.TextColor);
    }
}

/// <summary>
/// Shaped, positioned text blobs for the render thread, keyed by string and size. Shaping goes
/// through HarfBuzz (<see cref="SKShaper"/>), so ligatures and right to left scripts come out in
/// visual order; characters the UI font cannot show are shaped in runs with a system font that
/// has them. (Mixed-direction bidi reordering is not done.)
/// </summary>
internal sealed class SkiaTextCache(SKTypeface? embeddedTypeface = null, SKTypeface? fallbackTypeface = null)
{
    internal sealed class ShapedText
    {
        public SKTextBlob? Blob;
        public float Width;
        public float Baseline;
        public float Height;
    }

    private readonly Dictionary<(string Text, float Size, bool RightToLeft), ShapedText> _texts = new(1024);
    private readonly Dictionary<(SKTypeface Typeface, float Size), SKFont> _fonts = new();
    private readonly Dictionary<SKTypeface, SKShaper> _shapers = new();
    private readonly Dictionary<int, SKTypeface> _fallbacks = new();
    private SKTypeface _typeface = SKTypeface.Default;
    private string? _familyName;
    private bool _bold;

    public void SetFont(string familyName, bool bold)
    {
        if (familyName == _familyName && bold == _bold)
        {
            return;
        }

        Clear();
        _familyName = familyName;
        _bold = bold;
        _typeface = embeddedTypeface ?? SKTypeface.FromFamilyName(familyName,
            bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
            SKFontStyleWidth.Normal,
            SKFontStyleSlant.Upright) ?? SKTypeface.Default;
    }

    /// <summary>
    /// The shaped glyphs for one line of text. <paramref name="rightToLeft"/> is the paragraph
    /// direction: HarfBuzz shapes a buffer in one direction and does no bidi reordering, so a
    /// right to left line with Latin words or digits is split into directional runs first (see
    /// <see cref="SkiaBidiRuns"/>) and each run is shaped with an explicit direction. A left to
    /// right line without right to left letters keeps the single shaping pass.
    /// </summary>
    public ShapedText Get(string text, float size, bool rightToLeft = false)
    {
        if (_texts.TryGetValue((text, size, rightToLeft), out var shaped))
        {
            return shaped;
        }

        if (_texts.Count > 4000)
        {
            foreach (var old in _texts.Values)
            {
                old.Blob?.Dispose();
            }

            _texts.Clear();
        }

        var segments = SplitByTypeface(text);
        var ascent = 0f;
        var descent = 0f;
        var leading = 0f;
        foreach (var typeface in DistinctTypefaces(segments))
        {
            GetFont(typeface, size).GetFontMetrics(out var metrics);
            ascent = Math.Min(ascent, metrics.Ascent);
            descent = Math.Max(descent, metrics.Descent);
            leading = Math.Max(leading, metrics.Leading);
        }

        shaped = new ShapedText
        {
            Baseline = -ascent,
            Height = descent - ascent + leading,
        };

        if (!string.IsNullOrWhiteSpace(text))
        {
            if (!rightToLeft && !SkiaBidiRuns.HasStrongRightToLeft(text))
            {
                if (segments.Count == 1)
                {
                    ShapeSingleRun(text, GetFont(segments[0].Typeface, size), shaped);
                }
                else
                {
                    using var builder = new SKTextBlobBuilder();
                    var x = ShapeSegments(builder, segments, size, false, 0, out var any);
                    if (any)
                    {
                        shaped.Blob = builder.Build();
                    }

                    shaped.Width = x;
                }
            }
            else
            {
                ShapeBidiRuns(text, size, rightToLeft, shaped);
            }
        }

        _texts[(text, size, rightToLeft)] = shaped;
        return shaped;
    }

    private void ShapeSingleRun(string text, SKFont font, ShapedText shaped)
    {
        var result = GetShaper(font.Typeface).Shape(text, font);
        var count = result.Codepoints.Length;
        if (count == 0)
        {
            return;
        }

        using var builder = new SKTextBlobBuilder();
        AppendRun(builder, font, result);
        shaped.Blob = builder.Build();
        shaped.Width = result.Width;
    }

    private void ShapeBidiRuns(string text, float size, bool rightToLeft, ShapedText shaped)
    {
        var runs = SkiaBidiRuns.Split(text, rightToLeft);
        using var builder = new SKTextBlobBuilder();
        var x = 0f;
        var any = false;
        foreach (var run in runs)
        {
            x = ShapeSegments(builder, SplitByTypeface(run.Text), size, run.RightToLeft, x, out var runAny);
            any |= runAny;
        }

        if (any)
        {
            shaped.Blob = builder.Build();
        }

        shaped.Width = x;
    }

    /// <summary>
    /// Shapes font segments of one directional run side by side from <paramref name="x"/> and
    /// returns the x after the last one. The segments are in logical order, so a right to left run
    /// lays them out last to first.
    /// </summary>
    private float ShapeSegments(SKTextBlobBuilder builder, List<(string Text, SKTypeface Typeface)> segments, float size, bool rightToLeft, float x, out bool any)
    {
        any = false;
        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[rightToLeft ? segments.Count - 1 - i : i];
            var font = GetFont(segment.Typeface, size);
            using var buffer = new HarfBuzzSharp.Buffer();
            buffer.AddUtf16(segment.Text);
            buffer.Direction = rightToLeft ? HarfBuzzSharp.Direction.RightToLeft : HarfBuzzSharp.Direction.LeftToRight;
            buffer.GuessSegmentProperties();
            var result = GetShaper(font.Typeface).Shape(buffer, x, 0, font);
            if (result.Codepoints.Length > 0)
            {
                AppendRun(builder, font, result);
                any = true;
            }

            x += result.Width;
        }

        return x;
    }

    private static IEnumerable<SKTypeface> DistinctTypefaces(List<(string Text, SKTypeface Typeface)> segments)
    {
        var seen = new HashSet<SKTypeface>();
        foreach (var segment in segments)
        {
            if (seen.Add(segment.Typeface))
            {
                yield return segment.Typeface;
            }
        }
    }

    private static void AppendRun(SKTextBlobBuilder builder, SKFont font, SKShaper.Result result)
    {
        var count = result.Codepoints.Length;
        var run = builder.AllocatePositionedRun(font, count);
        var glyphs = run.Glyphs;
        var positions = run.Positions;
        for (var i = 0; i < count; i++)
        {
            glyphs[i] = (ushort)result.Codepoints[i];
            positions[i] = result.Points[i];
        }
    }

    private SKShaper GetShaper(SKTypeface typeface)
    {
        if (!_shapers.TryGetValue(typeface, out var shaper))
        {
            shaper = new SKShaper(typeface);
            _shapers[typeface] = shaper;
        }

        return shaper;
    }

    /// <summary>
    /// Splits <paramref name="text"/> into runs that each use one typeface: the UI font where it
    /// has the character, else a system font that has it (#17189 - one fallback font picked for
    /// the whole line from its first missing character showed boxes for characters that font
    /// lacks, e.g. a CJK Extension B ideograph after common Han characters). Spaces, controls and
    /// combining marks stay with the run they are in.
    /// </summary>
    internal List<(string Text, SKTypeface Typeface)> SplitByTypeface(string text)
    {
        var segments = new List<(string Text, SKTypeface Typeface)>(1);
        SKTypeface? current = null;
        var start = 0;
        var index = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (!IsNeutral(rune))
            {
                var typeface = PickTypeface(rune, current ?? _typeface);
                if (current != null && typeface != current)
                {
                    segments.Add((text.Substring(start, index - start), current));
                    start = index;
                }

                current = typeface;
            }

            index += rune.Utf16SequenceLength;
        }

        segments.Add((text.Substring(start), current ?? _typeface));
        return segments;
    }

    private SKTypeface PickTypeface(System.Text.Rune rune, SKTypeface current)
    {
        if (rune.Value < 0x80 || _typeface.ContainsGlyph(rune.Value))
        {
            return _typeface;
        }

        if (current != _typeface && current.ContainsGlyph(rune.Value))
        {
            return current;
        }

        if (fallbackTypeface != null && fallbackTypeface.ContainsGlyph(rune.Value))
        {
            return fallbackTypeface;
        }

        if (!_fallbacks.TryGetValue(rune.Value, out var fallback))
        {
            fallback = SKFontManager.Default.MatchCharacter(_familyName ?? string.Empty,
                _bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
                SKFontStyleWidth.Normal, SKFontStyleSlant.Upright, null, rune.Value) ?? _typeface;
            _fallbacks[rune.Value] = fallback;
        }

        return fallback;
    }

    private static bool IsNeutral(System.Text.Rune rune)
    {
        if (System.Text.Rune.IsWhiteSpace(rune) || System.Text.Rune.IsControl(rune))
        {
            return true;
        }

        var category = System.Text.Rune.GetUnicodeCategory(rune);
        return category is System.Globalization.UnicodeCategory.NonSpacingMark
            or System.Globalization.UnicodeCategory.EnclosingMark
            or System.Globalization.UnicodeCategory.SpacingCombiningMark
            or System.Globalization.UnicodeCategory.Format;
    }

    private SKFont GetFont(SKTypeface typeface, float size)
    {
        if (!_fonts.TryGetValue((typeface, size), out var font))
        {
            font = new SKFont(typeface, size) { Subpixel = true, Edging = SKFontEdging.Antialias };
            _fonts[(typeface, size)] = font;
        }

        return font;
    }

    private void Clear()
    {
        foreach (var text in _texts.Values)
        {
            text.Blob?.Dispose();
        }

        _texts.Clear();
        _fonts.Clear();
        _shapers.Clear();
        _fallbacks.Clear();
    }
}
