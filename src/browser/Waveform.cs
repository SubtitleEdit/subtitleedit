using System.Collections.Concurrent;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;

internal sealed class Waveform : Control
{
    // A new view per batch invalidates the renderer's scenery cache without copying earlier peaks.
    private sealed class PeakView(WavePeak2[] peaks, int count) : IWavePeakSource
    {
        public ReadOnlySpan<WavePeak2> AsSpan() => peaks.AsSpan(0, count);
    }

    private static readonly double[] Steps = [0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200, 14400, 28800];
    private readonly ConcurrentQueue<SkiaWaveformFrame> _pool = new();
    private readonly List<int> _visible = [];
    private SkiaWaveformRenderer? _renderer;
    private WavePeak2[] _peaks = [];
    private PeakView? _view;
    private SkiaParagraph[] _cues = [];
    private int _selected = -1;
    private IBrush _grip = Brushes.White;
    private SKColor _background, _wave, _block, _handle;

    public void SetColors(string background, string wave, string block, string handle)
    {
        _background = SKColor.Parse(background);
        _wave = SKColor.Parse(wave);
        _block = SKColor.Parse(block);
        _handle = SKColor.Parse(handle);
        _grip = Brush.Parse(handle);
        InvalidateVisual();
    }

    private WaveformDrawStyle _style;
    public double Amplitude { get; set; } = 1;
    public void SetStyle(WaveformDrawStyle style)
    {
        _style = style;
        InvalidateVisual();
    }

    private int _rate;
    private double _start;
    private double _end;
    private double _position;

    public void Reset(double duration, int rate)
    {
        _selection = null;
        _rate = rate;
        _position = 0;
        _peaks = new WavePeak2[(int)Math.Ceiling(duration * rate) + 1];
        _view = null;
        SetViewport(0, duration);
    }

    public void AddPeaks(int offset, double[] peaks)
    {
        var count = Math.Min(peaks.Length / 2, _peaks.Length - 1 - offset);
        for (var i = 0; i < count; i++)
        {
            _peaks[offset + i] = new WavePeak2(Scale(peaks[2 * i + 1]), Scale(peaks[2 * i]));
        }

        _view = new PeakView(_peaks, offset + count + 1);
        InvalidateVisual();

        static short Scale(double value) => (short)(Math.Clamp(value, -1, 1) * short.MaxValue);
    }

    public void SetCues(SkiaParagraph[] cues)
    {
        _cues = cues;
        SetViewport(_start, _end);
    }

    public void SetViewport(double start, double end)
    {
        _start = start;
        _end = end;
        _visible.Clear();
        for (var i = 0; i < _cues.Length; i++)
        {
            var cue = _cues[i];
            if (cue.StartSeconds >= end) break;
            if (cue.EndSeconds > start) _visible.Add(i);
        }
        InvalidateVisual();
    }

    public void Select(int index)
    {
        if (_selected == index) return;
        _selected = index;
        InvalidateVisual();
    }

    public void Replace(int index, SkiaParagraph cue)
    {
        _cues[index] = cue;
        SetViewport(_start, _end);
    }

    public (int Index, OriginalDragEdge Part) DragTarget(double seconds, double tolerance)
    {
        var index = -1;
        var part = OriginalDragEdge.Move;
        var best = double.MaxValue;
        foreach (var i in _visible)
        {
            var cue = _cues[i];
            var width = cue.EndSeconds - cue.StartSeconds;
            // Keep at least the middle half available for moving short cues on touch screens.
            var radius = Math.Min(tolerance, width / 4);
            var left = Math.Abs(seconds - cue.StartSeconds);
            var right = Math.Abs(seconds - cue.EndSeconds);
            var nearStart = left <= right;
            var edge = nearStart ? cue.StartSeconds : cue.EndSeconds;
            var distance = Math.Min(left, right);
            if (edge >= _start && edge <= _end && distance <= radius && distance < best)
            {
                best = distance;
                index = i;
                part = nearStart ? OriginalDragEdge.Start : OriginalDragEdge.End;
            }
            else if (part == OriginalDragEdge.Move && (index < 0 || i == _selected) &&
                     seconds >= cue.StartSeconds && seconds <= cue.EndSeconds)
            {
                index = i;
            }
        }
        return (index, part);
    }

    private (int Start, int End)? _selection;

    public void PreviewRange(int start, int end)
    {
        _selection = end > start ? (start, end) : null;
        InvalidateVisual();
    }

    public void SetPosition(double seconds)
    {
        _position = seconds;
        InvalidateVisual();
    }

    private SKTypeface? _fallback;

    public void SetFallback(SKTypeface typeface)
    {
        _fallback = typeface;
        // The previous renderer cached shaped text with missing glyphs.
        _renderer?.ReleaseLayerCache();
        _renderer = null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (_end <= _start || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        _renderer ??= new SkiaWaveformRenderer(SKTypeface.FromStream(
            AssetLoader.Open(new Uri("avares://Avalonia.Fonts.Inter/Assets/Inter-Regular.ttf"))), _fallback);
        if (!_pool.TryDequeue(out var frame)) frame = new SkiaWaveformFrame();

        frame.Width = (float)Bounds.Width;
        frame.Height = frame.WaveformHeight = frame.WorkingTextHeight = (float)Bounds.Height;
        frame.StartSeconds = _start;
        frame.EndSeconds = _end;
        frame.SampleRate = _rate;
        frame.Peaks = _view;
        frame.HighestPeak = short.MaxValue;
        frame.VerticalZoomFactor = 0.85 * Amplitude;
        frame.ZoomFactor = frame.Width / ((_end - _start) * _rate);
        frame.DrawGridLines = frame.PixelsPerSecond >= 10;
        frame.CursorSeconds = _position;
        if (_selection is { } range)
        {
            frame.HasNewSelection = true;
            frame.NewSelectionStartSeconds = range.Start / 1000d;
            frame.NewSelectionEndSeconds = range.End / 1000d;
            frame.NewSelectionLabel = $"{(range.End - range.Start) / 1000d:0.000} s";
        }
        frame.FontSize = 13;
        frame.DrawStyle = _style;
        frame.FancyHighColor = SKColor.Parse("#82eacf");
        frame.SelectedColor = _handle;
        frame.BackgroundColor = _background;
        frame.GridColor = new SKColor(160, 170, 185, 35);
        frame.WaveformColor = _wave;
        frame.CursorColor = SKColor.Parse("#ffbc70");
        frame.TextColor = SKColors.White;
        frame.ParagraphLeftColor = frame.ParagraphRightColor = _handle;
        frame.ParagraphBackgroundColor = _block.WithAlpha(42);
        frame.ParagraphSelectedBackgroundColor = _block.WithAlpha(128);
        foreach (var i in _visible)
        {
            frame.Paragraphs.Add(_cues[i] with { IsSelected = i == _selected });
        }

        var step = Steps.FirstOrDefault(value => value * frame.PixelsPerSecond >= 92, 86400);
        var format = step < 1 ? @"hh\:mm\:ss\.ff" : _end >= 3600 ? @"hh\:mm\:ss" : @"mm\:ss";
        for (var i = Math.Ceiling(_start / step); i * step < _end; i++)
        {
            var seconds = i * step;
            var text = TimeSpan.FromSeconds(seconds).ToString(format, CultureInfo.InvariantCulture);
            frame.TimeLabels.Add(new SkiaTimeLabel(seconds, text));
        }

        context.Custom(new SkiaWaveformDrawOperation(new Rect(Bounds.Size), frame, _renderer, _pool));
        foreach (var i in _visible)
        {
            var cue = _cues[i];
            var left = (cue.StartSeconds - _start) * frame.PixelsPerSecond;
            var right = (cue.EndSeconds - _start) * frame.PixelsPerSecond;
            if (right - left < 12) continue;
            var height = i == _selected ? 30 : 18;
            context.FillRectangle(_grip, new Rect(left - 2, (Bounds.Height - height) / 2, 4, height), 2);
            context.FillRectangle(_grip, new Rect(right - 2, (Bounds.Height - height) / 2, 4, height), 2);
        }
    }
}
