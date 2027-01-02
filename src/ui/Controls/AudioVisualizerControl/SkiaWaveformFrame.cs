using Avalonia;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace Nikse.SubtitleEdit.Controls.AudioVisualizerControl;

#if BROWSER
// The web preview leaves desktop-only frame fields (bookmarks, chapters, etc.) at their defaults.
#pragma warning disable CS0649
#endif

/// <summary>
/// Everything one waveform frame draws, copied on the UI thread so the render thread never touches
/// view models, settings or Avalonia properties. Pooled: a frame goes back to its control's pool
/// when the draw operation that owns it is disposed.
/// </summary>
internal sealed class SkiaWaveformFrame(int bookmarkColorCount = 0)
{
    /// <summary>The original is the layer being edited (AudioVisualizer.EditOriginalTimeCodes).</summary>
    public bool EditOriginal;
    public float Width;
    public float Height;
    public IWavePeakSource? Peaks;
    public int SampleRate;
    public int HighestPeak;
    public double StartSeconds;
    public double EndSeconds;
    public double ZoomFactor;
    public double VerticalZoomFactor;
    public double PixelsPerSecond => SampleRate * ZoomFactor;
    public WaveformDisplayMode DisplayMode;
    public WaveformDrawStyle DrawStyle;
    public float WaveformHeight;
    public float WorkingTextHeight;

    public SKColor BackgroundColor;
    public SKColor WaveformColor;
    public SKColor SelectedColor;
    public SKColor FancyHighColor;
    public SKColor CursorColor;
    public SKColor ShotChangeColor;
    public SKColor GridColor;
    public SKColor ParagraphLeftColor;
    public SKColor ParagraphRightColor;
    public SKColor ParagraphBackgroundColor;
    public SKColor ParagraphSelectedBackgroundColor;
    public SKColor TextColor;
    public SKColor OriginalTextColor;
    public readonly SKColor[] BookmarkColors = new SKColor[bookmarkColorCount];

    public string FontName = string.Empty;
    public float FontSize;
    public bool FontBold;
    public bool UnwrapText;
    public bool BlurText;

    public bool DrawGridLines;
    public bool FrameMode;
    public double FrameRate;
    public double FrameGridOffsetSeconds;
    public VariableFrameGrid? ExactGrid;
    public bool IsFocused;
    public readonly List<SkiaHintButton> HintButtons = new(2);

    public double CursorSeconds = -1;
    public bool CursorOnShotChange;

    public bool HasNewSelection;
    public double NewSelectionStartSeconds;
    public double NewSelectionEndSeconds;
    public string? NewSelectionLabel;

    public double SpectrogramSampleDuration;
    public int SpectrogramImageWidth;

    public readonly List<SkiaTimeLabel> TimeLabels = new(128);
    public readonly List<(double Start, double End)> SelectedRanges = new(16);
    public readonly List<SkiaParagraph> Paragraphs = new(64);
    public readonly List<SkiaParagraph> OriginalCues = new();
    public readonly List<double> ShotChanges = new(32);
    public readonly List<SkiaChapter> Chapters = new();
    public readonly List<(int Index, SKImage Image)> SpectrogramImages = new(4);

    /// <summary>Copies what the cached scenery layer draws: background, grid lines and the waveform.</summary>
    public void CopyViewStateTo(SkiaWaveformFrame target)
    {
        target.Width = Width;
        target.Height = Height;
        target.Peaks = Peaks;
        target.SampleRate = SampleRate;
        target.HighestPeak = HighestPeak;
        target.StartSeconds = StartSeconds;
        target.EndSeconds = EndSeconds;
        target.ZoomFactor = ZoomFactor;
        target.VerticalZoomFactor = VerticalZoomFactor;
        target.DisplayMode = DisplayMode;
        target.DrawStyle = DrawStyle;
        target.WaveformHeight = WaveformHeight;
        target.BackgroundColor = BackgroundColor;
        target.WaveformColor = WaveformColor;
        target.SelectedColor = SelectedColor;
        target.FancyHighColor = FancyHighColor;
        target.DrawGridLines = DrawGridLines;
        target.GridColor = GridColor;
        target.FrameMode = FrameMode;
        target.FrameRate = FrameRate;
        target.FrameGridOffsetSeconds = FrameGridOffsetSeconds;
        target.ExactGrid = ExactGrid;
        target.SelectedRanges.Clear();
        if (DrawStyle == WaveformDrawStyle.Fancy)
        {
            target.SelectedRanges.AddRange(SelectedRanges);
        }
    }

    public void Clear()
    {
        Peaks = null;
        SampleRate = 0;
        ExactGrid = null;
        HintButtons.Clear();
        CursorSeconds = -1;
        CursorOnShotChange = false;
        HasNewSelection = false;
        NewSelectionLabel = null;
        TimeLabels.Clear();
        SelectedRanges.Clear();
        Paragraphs.Clear();
        OriginalCues.Clear();
        ShotChanges.Clear();
        Chapters.Clear();
        SpectrogramImages.Clear();
    }
}

internal struct SkiaParagraph
{
    public double StartSeconds;
    public double EndSeconds;
    public bool IsSelected;
    public IReadOnlyList<string> Lines;
    public string Unwrapped;
    public bool RightToLeft;
    public string? NumberLabel;
    public string? NumberAndDurationLabel;
    public string? CpsLabel;
    public double AudioSeconds;

    /// <summary>The first line of the bookmark note, empty for a bookmark without text; null when not bookmarked.</summary>
    public string? BookmarkLabel;
    public SKColor BookmarkColor;
}

internal readonly record struct SkiaTimeLabel(double Seconds, string Text);

internal readonly record struct SkiaChapter(double Seconds, double NextSeconds, string? Title);

internal sealed class SkiaWaveformDrawOperation : ICustomDrawOperation
{
    private readonly SkiaWaveformRenderer _renderer;
    private readonly ConcurrentQueue<SkiaWaveformFrame> _pool;
    private SkiaWaveformFrame? _frame;

    public SkiaWaveformDrawOperation(Rect bounds, SkiaWaveformFrame frame, SkiaWaveformRenderer renderer, ConcurrentQueue<SkiaWaveformFrame> pool)
    {
        Bounds = bounds;
        _frame = frame;
        _renderer = renderer;
        _pool = pool;
    }

    public Rect Bounds { get; }

    public bool HitTest(Point p) => Bounds.Contains(p);

    public bool Equals(ICustomDrawOperation? other) => false;

    public void Render(ImmediateDrawingContext context)
    {
        var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
        if (leaseFeature == null || _frame == null)
        {
            return;
        }

        using var lease = leaseFeature.Lease();
        RenderTo(lease.SkCanvas);
    }

    internal void RenderTo(SKCanvas canvas)
    {
        var frame = _frame;
        if (frame == null)
        {
            return;
        }

        lock (frame)
        {
            // Disposed (and possibly handed back out) while waiting for the lock.
            if (ReferenceEquals(_frame, frame))
            {
                _renderer.Render(canvas, frame);
            }
        }
    }

    public void Dispose()
    {
        var frame = Interlocked.Exchange(ref _frame, null);
        if (frame == null)
        {
            return;
        }

        lock (frame)
        {
            frame.Clear();
        }

        if (_pool.Count < 4)
        {
            _pool.Enqueue(frame);
        }
    }
}

/// <summary>
/// The playhead on the <see cref="TimelineTracks"/>. A draw operation because which device pixels
/// the line covers depends on the canvas scale, as it does for the waveform's own cursor.
/// </summary>
internal sealed class SkiaPlayheadDrawOperation : ICustomDrawOperation
{
    private readonly float _x;
    private readonly SKColor _color;
    private readonly bool _isOnShotChange;

    public SkiaPlayheadDrawOperation(Rect bounds, float x, SKColor color, bool isOnShotChange)
    {
        Bounds = bounds;
        _x = x;
        _color = color;
        _isOnShotChange = isOnShotChange;
    }

    public Rect Bounds { get; }

    public bool HitTest(Point p) => Bounds.Contains(p);

    public bool Equals(ICustomDrawOperation? other) =>
        other is SkiaPlayheadDrawOperation o && o.Bounds == Bounds && o._x == _x && o._color == _color && o._isOnShotChange == _isOnShotChange;

    public void Render(ImmediateDrawingContext context)
    {
        var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
        if (leaseFeature == null)
        {
            return;
        }

        using var lease = leaseFeature.Lease();
        var canvas = lease.SkCanvas;
        var scale = canvas.TotalMatrix.ScaleX;
        var (left, width) = SkiaWaveformRenderer.GetPlayheadSpan(_x, scale > 0 ? scale : 1);
        using var paint = new SKPaint { Color = _color, IsAntialias = false };
        canvas.DrawRect(SKRect.Create(left, 0, width, (float)Bounds.Height), paint);
        if (_isOnShotChange)
        {
            SkiaWaveformRenderer.DrawPlayheadDashes(canvas, left + width / 2, (float)Bounds.Height, paint);
        }
    }

    public void Dispose()
    {
    }
}

/// <summary>A "Generate waveform" / "Use empty waveform" button on a timeline without a waveform.</summary>
public readonly record struct SkiaHintButton(string Text, SKRect Rect, bool IsHovered)
{
    internal static readonly Color BackgroundColor = Color.FromArgb(200, 30, 30, 30);
    internal static readonly Color HoverBackgroundColor = Color.FromArgb(230, 60, 60, 60);
    internal static readonly Color BorderColor = Color.FromArgb(120, 220, 220, 220);
    internal static readonly Color HoverBorderColor = Color.FromArgb(220, 240, 240, 240);
}
