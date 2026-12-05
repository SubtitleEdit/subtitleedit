using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Skia;
using SkiaSharp;
using System;
using System.Diagnostics;

namespace Nikse.SubtitleEdit.Controls;

/// <summary>
/// A decorative subtitle timeline animated on the render thread while the About window is visible.
/// </summary>
internal sealed partial class AboutTimelineBackdrop(bool dark, AboutBackdropHoliday holiday) : Control
{
    internal const float ArtworkOpacity = 0.4f;

    private CompositionCustomVisual? _visual;

    private float _artworkOpacity;

    internal void SetArtworkOpacity(double opacity)
    {
        _artworkOpacity = (float)opacity;
        _visual?.SendHandlerMessage(_artworkOpacity);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        IsHitTestVisible = false;
        var compositor = ElementComposition.GetElementVisual(this)?.Compositor;
        if (compositor == null)
        {
            return;
        }

        _visual = compositor.CreateCustomVisual(new TimelineHandler(dark, holiday));
        ElementComposition.SetElementChildVisual(this, _visual);
        _visual.Size = new Vector(Bounds.Width, Bounds.Height);
        _visual.SendHandlerMessage(_artworkOpacity);
        _visual.SendHandlerMessage(IsVisible);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _visual?.SendHandlerMessage(false);
        ElementComposition.SetElementChildVisual(this, null);
        _visual = null;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_visual != null)
        {
            _visual.Size = new Vector(e.NewSize.Width, e.NewSize.Height);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty)
        {
            _visual?.SendHandlerMessage(IsVisible);
        }
    }

    internal sealed partial class TimelineHandler(bool dark, AboutBackdropHoliday holiday) : CompositionCustomVisualHandler
    {
        private const float PixelsPerSecond = 38;
        private const int FramesPerSecond = 24;
        private const int SecondsPerTick = 3;
        private const float WaveStep = 2.5f;
        private static readonly float[] PeakHeights = BuildPeakHeights();
        private readonly Stopwatch _clock = new();
        private readonly SKPaint _opacityPaint = new();
        private readonly SKPaint _fill = new() { IsAntialias = true };
        private readonly SKPaint _stroke = new() { IsAntialias = true, StrokeWidth = 1, Style = SKPaintStyle.Stroke };
        private readonly SKFont _font = new(SKTypeface.FromFamilyName("monospace"), 11);
        private readonly SKPath _wave = new();
        private readonly bool _dark = dark;
        private readonly AboutBackdropHoliday _holiday = holiday;
        private readonly SKColor _background = dark ? new SKColor(17, 26, 36) : new SKColor(211, 224, 225);
        private readonly SKColor _grid = dark ? new SKColor(48, 77, 89) : new SKColor(146, 174, 178);
        private readonly SKColor _waveFill = dark ? new SKColor(43, 107, 111) : new SKColor(107, 163, 165);
        private readonly SKColor _waveEdge = dark ? new SKColor(123, 212, 204) : new SKColor(45, 114, 118);
        private readonly SKColor _playhead = dark ? new SKColor(245, 194, 123) : new SKColor(150, 88, 32);
        private readonly SKColor _rulerText = dark ? new SKColor(142, 175, 186) : new SKColor(62, 100, 112);
        private float _opacity;
        private long _lastFrame;
        private bool _running;

        public override void OnMessage(object message)
        {
            if (message is float opacity)
            {
                _opacity = opacity;
                Invalidate();
                return;
            }

            if (message is not bool running || running == _running)
            {
                return;
            }

            _running = running;
            if (running)
            {
                _clock.Start();
                RegisterForNextAnimationFrameUpdate();
            }
            else
            {
                _clock.Stop();
            }
        }

        public override void OnAnimationFrameUpdate()
        {
            if (!_running)
            {
                return;
            }

            var now = _clock.ElapsedTicks;
            if (now - _lastFrame >= Stopwatch.Frequency / 30)
            {
                _lastFrame = now;
                Invalidate();
            }

            RegisterForNextAnimationFrameUpdate();
        }

        public override void OnRender(ImmediateDrawingContext context)
        {
            var size = EffectiveSize;
            if (_opacity <= 0 || size.X < 1 || size.Y < 1 ||
                context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature)
            {
                return;
            }

            using var lease = feature.Lease();
            DrawFrame(lease.SkCanvas, (float)size.X, (float)size.Y, _clock.Elapsed.TotalSeconds, _opacity);
        }

        internal void DrawFrame(SKCanvas canvas, float width, float height, double seconds, float opacity)
        {
            var playheadX = width * 0.76f;
            var origin = seconds * PixelsPerSecond - playheadX;
            var middle = height * 0.41f;

            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, width, height));
            // The custom visual draws directly to the leased canvas. Composite its artwork as
            // one translucent layer so the overlap between the grid, waveform, and playhead fades together.
            _opacityPaint.Color = SKColors.White.WithAlpha((byte)Math.Round(opacity * 255));
            canvas.SaveLayer(_opacityPaint);
            _fill.Color = _background;
            canvas.DrawRect(0, 0, width, height, _fill);
            DrawRuler(canvas, width, height, origin, playheadX);
            var ghostX = _holiday == AboutBackdropHoliday.Halloween ? GhostPosition(width, seconds) : float.NaN;
            DrawWave(canvas, width, middle, height * 0.09f, origin, ghostX);
            DrawCues(canvas, width, height * 0.825f + 5, origin, playheadX);
            DrawHoliday(canvas, width, height, seconds, playheadX, ghostX);

            DrawPlayhead(canvas, width, height, playheadX, seconds);
            canvas.Restore();
            canvas.Restore();
        }

        private void DrawRuler(SKCanvas canvas, float width, float height, double origin, float playheadX)
        {
            var step = PixelsPerSecond * SecondsPerTick;
            var tick = (int)Math.Ceiling(origin / step);
            _stroke.Color = _grid;
            _fill.Color = _rulerText;
            for (var x = (float)(tick * step - origin); x < width; x += step, tick++)
            {
                canvas.DrawLine(x, 32, x, height, _stroke);
                // Keep moving labels clear of the centered clock and the dialog edge.
                if (tick >= 0 && x + 80 < width && (x + 80 < playheadX - 49 || x > playheadX + 49))
                {
                    canvas.DrawText(FormatTimecode((long)tick * SecondsPerTick * FramesPerSecond),
                        x + 5, 23, SKTextAlign.Left, _font, _fill);
                }
            }

            canvas.DrawLine(0, 32, width, 32, _stroke);
            canvas.DrawLine(0, height * 0.6f, width, height * 0.6f, _stroke);
        }

        private void DrawWave(SKCanvas canvas, float width, float middle, float amplitude, double origin, float ghostX)
        {
            var first = (long)Math.Floor(origin / WaveStep);
            var firstX = (float)(first * WaveStep - origin);
            var last = (int)Math.Ceiling((width - firstX) / WaveStep);
            _wave.Rewind();
            float WaveHeight(long sample, float x)
            {
                var height = HeightAt(sample) * amplitude;
                return float.IsNaN(ghostX) ? height : height * Math.Clamp((Math.Abs(x - ghostX) - 16) / 32, 0, 1);
            }

            _wave.MoveTo(firstX, middle - WaveHeight(first, firstX));
            for (var i = 1; i <= last; i++)
            {
                var x = firstX + i * WaveStep;
                _wave.LineTo(x, middle - WaveHeight(first + i, x));
            }

            for (var i = last; i >= 0; i--)
            {
                var x = firstX + i * WaveStep;
                _wave.LineTo(x, middle + WaveHeight(first + i + 2, x));
            }

            _wave.Close();
            _fill.Color = _waveFill;
            canvas.DrawPath(_wave, _fill);
            _stroke.Color = _waveEdge;
            canvas.DrawPath(_wave, _stroke);
        }

        private void DrawCues(SKCanvas canvas, float width, float y, double origin, float playheadX)
        {
            var step = PixelsPerSecond * 2.8f;
            var first = (int)Math.Floor(origin / step);
            for (var x = (float)(first * step - origin); x < width; x += step, first++)
            {
                var cueWidth = step * (0.62f + 0.15f * MathF.Sin(first * 2.3f));
                if (_holiday == AboutBackdropHoliday.Easter && first % 3 == 0)
                {
                    DrawEasterCue(canvas, x + cueWidth * 0.6f, y, playheadX);
                }

                _fill.Color = _waveFill;
                canvas.DrawRoundRect(new SKRect(x + 4, y, x + cueWidth, y + 15), 3, 3, _fill);
                _stroke.Color = _waveEdge.WithAlpha(145);
                canvas.DrawLine(x + 10, y + 6, x + cueWidth - 8, y + 6, _stroke);
                canvas.DrawLine(x + 10, y + 10, x + cueWidth * 0.67f, y + 10, _stroke);
                if (_holiday == AboutBackdropHoliday.Christmas)
                {
                    DrawChristmasLights(canvas, x + 7, y, cueWidth - 12, playheadX);
                }
            }
        }

        private void DrawPlayhead(SKCanvas canvas, float width, float height, float x, double seconds)
        {
            _stroke.Color = _playhead.WithAlpha(180);
            canvas.DrawLine(x, 31, x, height, _stroke);
            var left = Math.Clamp(x - 45, 4, Math.Max(4, width - 94));
            _fill.Color = _background;
            canvas.DrawRoundRect(new SKRect(left, 9, left + 90, 30), 4, 4, _fill);
            _stroke.Color = _playhead;
            canvas.DrawRoundRect(new SKRect(left, 9, left + 90, 30), 4, 4, _stroke);
            _fill.Color = _playhead;
            canvas.DrawText(FormatTimecode((long)(seconds * FramesPerSecond)),
                left + 45, 23, SKTextAlign.Center, _font, _fill);
        }

        private static string FormatTimecode(long frames) => FormattableString.Invariant(
            $"{frames / (3600 * FramesPerSecond) % 24:00}:{frames / (60 * FramesPerSecond) % 60:00}:{frames / FramesPerSecond % 60:00}:{frames % FramesPerSecond:00}");

        private static float HeightAt(long index) => PeakHeights[(int)((index % PeakHeights.Length + PeakHeights.Length) % PeakHeights.Length)];

        private static float[] BuildPeakHeights()
        {
            var heights = new float[768];
            var random = new Random(73);
            for (var i = 0; i < heights.Length; i++)
            {
                var phase = i * MathF.Tau / heights.Length;
                var phrase = MathF.Max(0, MathF.Sin(phase * 11) + 0.4f * MathF.Sin(phase * 5));
                var syllable = 0.25f + 0.75f * MathF.Abs(MathF.Sin(phase * 47));
                heights[i] = 0.018f + MathF.Min(1, phrase) * syllable * (0.3f + 0.7f * random.NextSingle());
            }

            return heights;
        }
    }
}
