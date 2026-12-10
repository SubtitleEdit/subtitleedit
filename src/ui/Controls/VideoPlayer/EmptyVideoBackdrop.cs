using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Skia;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Logic;
using SkiaSharp;
using System;
using System.Diagnostics;
using System.Linq;

namespace Nikse.SubtitleEdit.Controls.VideoPlayer;

/// <summary>Theme-colored motion over empty-player artwork. Never part of the media render path.</summary>
internal sealed class EmptyVideoBackdrop : Control
{
    private static readonly Geometry FarRidge = Geometry.Parse("M-20,123 Q26,77 72,106 T148,99 T226,100 T320,95 V180 H-20 Z");
    private static readonly Geometry NearRidge = Geometry.Parse("M-20,151 Q33,112 79,139 T166,131 T238,126 T320,132 V180 H-20 Z");
    private static readonly Geometry Pines = Geometry.Parse(
        "M-15,166 L3,122 12,141 26,104 39,141 50,125 64,154 76,132 91,162 104,145 117,165 " +
        "132,157 147,169 161,159 171,166 184,143 200,159 213,128 226,151 240,113 256,148 271,119 " +
        "284,145 297,107 315,158 V190 H-15 Z");
    private static readonly IBrush FarTrees = new SolidColorBrush(Color.Parse("#514330"));
    private static readonly IBrush NearTrees = new SolidColorBrush(Color.Parse("#384032"));
    private static readonly IBrush PineSilhouette = new SolidColorBrush(Color.Parse("#22281F"));
    private static readonly IBrush BrownForestSky = new LinearGradientBrush
    {
        StartPoint = RelativePoint.TopLeft,
        EndPoint = new RelativePoint(0.55, 1, RelativeUnit.Relative),
        GradientStops = new GradientStops
        {
            new(Color.Parse("#30251C"), 0), new(Color.Parse("#6B5135"), 0.52), new(Color.Parse("#312921"), 1),
        },
    };
    private static readonly MotionPalette Light = new(MotionEffect.Sheen, 0xffffffff, 0xff7897bd);
    private static readonly MotionPalette Dark = new(MotionEffect.Pulse, 0xffa4c6ec, 0xffb0d7ff);
    private static readonly MotionPalette Classic = new(MotionEffect.Film, 0xffffe7ad, 0xff76674e);
    private static readonly MotionPalette Pastel = new(MotionEffect.Bubbles, 0xffbda4ee, 0xff9f73ce);
    private static readonly MotionPalette Nord = new(MotionEffect.Aurora, 0xff84d8cf, 0xffb6d5f3);
    private static readonly MotionPalette Cinema = new(MotionEffect.Projection, 0xffffc477, 0xffe7ac64);
    private static readonly MotionPalette Sakura = new(0xffefb7cd, 0xffcb628f, 22, 14, 0.78f, Particle.Petal);
    private static readonly MotionPalette Forest = new(0xffd5bd91, 0xfffadea4, 29, 11, 1);

    private CompositionCustomVisual? _motionVisual;
    private MotionState? _sentMotion;
    private bool _animate;
    private MotionPalette _palette = Light;
    private IBrush? _fallback;
    private Window? _window;
    private Visual[] _ancestors = [];

    internal bool IsBrownForest { get; private set; }
    internal bool IsMotionActive => _animate && IsVisible &&
        _window is { WindowState: not WindowState.Minimized } && _ancestors.All(x => x.IsVisible);

    public EmptyVideoBackdrop()
    {
        ClipToBounds = true;
        IsHitTestVisible = false;
        IsVisible = false;
    }

    internal void Update(string? theme, bool animate, Color? fallback = null)
    {
        IsBrownForest = theme == UiTheme.ThemeNameBrownForest;
        _palette = GetPalette(theme);
        _animate = animate;
        _fallback = fallback is { } color ? new SolidColorBrush(color) : null;
        IsVisible = theme != null && (IsBrownForest || animate);
        UpdateMotion();
        InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        _ancestors = this.GetVisualAncestors().ToArray();
        foreach (var visual in _ancestors)
        {
            visual.PropertyChanged += AncestorOnPropertyChanged;
        }

        if (ElementComposition.GetElementVisual(this)?.Compositor is { } compositor)
        {
            _motionVisual = compositor.CreateCustomVisual(new MotionHandler());
            _motionVisual.Size = new Vector(Bounds.Width, Bounds.Height);
            ElementComposition.SetElementChildVisual(this, _motionVisual);
        }

        UpdateMotion();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        foreach (var visual in _ancestors)
        {
            visual.PropertyChanged -= AncestorOnPropertyChanged;
        }

        _ancestors = [];
        _window = null;

        _motionVisual?.SendHandlerMessage(new MotionState(false, _palette));
        ElementComposition.SetElementChildVisual(this, null);
        _motionVisual = null;
        _sentMotion = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_motionVisual != null)
        {
            _motionVisual.Size = new Vector(e.NewSize.Width, e.NewSize.Height);
        }
    }

    private void AncestorOnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty || e.Property == Window.WindowStateProperty)
        {
            UpdateMotion();
        }
    }

    private void UpdateMotion()
    {
        var state = new MotionState(IsMotionActive, _palette);
        if (_motionVisual != null && state != _sentMotion)
        {
            _sentMotion = state;
            _motionVisual.SendHandlerMessage(state);
        }
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        if (!IsBrownForest)
        {
            if (_fallback != null)
            {
                context.FillRectangle(_fallback, bounds);
            }

            return;
        }

        context.FillRectangle(BrownForestSky, bounds);
        var scale = Math.Max(bounds.Width / 300, bounds.Height / 180);
        using var fit = context.PushTransform(Matrix.CreateScale(scale, scale) *
            Matrix.CreateTranslation((bounds.Width - 300 * scale) / 2, (bounds.Height - 180 * scale) / 2));
        context.DrawGeometry(FarTrees, null, FarRidge);
        context.DrawGeometry(NearTrees, null, NearRidge);
        context.DrawGeometry(PineSilhouette, null, Pines);
    }

    private static MotionPalette GetPalette(string? theme) => theme switch
    {
        UiTheme.ThemeNameDark => Dark,
        UiTheme.ThemeNameClassic => Classic,
        UiTheme.ThemeNamePastel => Pastel,
        UiTheme.ThemeNameNord => Nord,
        UiTheme.ThemeNameMidnightCinema => Cinema,
        UiTheme.ThemeNameSakura => Sakura,
        UiTheme.ThemeNameBrownForest => Forest,
        _ => Light,
    };

    private enum Particle { Glow, Petal }
    private enum MotionEffect { Atmosphere, Sheen, Pulse, Film, Bubbles, Aurora, Projection }

    private sealed class MotionPalette(uint mist, uint highlight, byte mistOpacity, int count, float speed,
        Particle shape = Particle.Glow, MotionEffect effect = MotionEffect.Atmosphere)
    {
        public MotionPalette(MotionEffect effect, uint mist, uint highlight) : this(mist, highlight, 0, 0, 1, effect: effect) { }

        private readonly Lazy<SKShader> _mist = new(() => MakeMist(new SKColor(mist)));
        public SKShader Mist => _mist.Value;
        public SKColor Highlight { get; } = new(highlight);
        public byte MistOpacity { get; } = mistOpacity;
        public int Count { get; } = count;
        public float Speed { get; } = speed;
        public Particle Shape { get; } = shape;
        public MotionEffect Effect { get; } = effect;
    }

    private readonly record struct MotionState(bool Running, MotionPalette Palette);

    // As in the About backdrop, frame invalidation stays on the composition thread.
    private sealed class MotionHandler : CompositionCustomVisualHandler
    {
        private readonly Stopwatch _clock = new();
        private readonly SKPaint _paint = new() { IsAntialias = true };
        private long _lastFrame;
        private MotionState _state = new(false, Light);

        public override void OnMessage(object message)
        {
            if (message is not MotionState state || state == _state)
            {
                return;
            }

            var wasRunning = _state.Running;
            _state = state;
            if (state.Running && !wasRunning)
            {
                _clock.Start();
                RegisterForNextAnimationFrameUpdate();
            }
            else if (!state.Running)
            {
                _clock.Stop();
            }

            Invalidate();
        }

        public override void OnAnimationFrameUpdate()
        {
            if (!_state.Running)
            {
                return;
            }

            var now = _clock.ElapsedTicks;
            if (now - _lastFrame >= Stopwatch.Frequency / 24)
            {
                _lastFrame = now;
                Invalidate();
            }

            RegisterForNextAnimationFrameUpdate();
        }

        public override void OnRender(ImmediateDrawingContext context)
        {
            var size = EffectiveSize;
            if (!_state.Running || size.X < 1 || size.Y < 1 ||
                context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature)
            {
                return;
            }

            using var lease = feature.Lease();
            DrawMotion(lease.SkCanvas, _paint, (float)size.X, (float)size.Y,
                (float)_clock.Elapsed.TotalSeconds, _state.Palette);
        }
    }

    internal static void DrawMotion(SKCanvas canvas, SKPaint paint, float width, float height, float seconds, string theme) =>
        DrawMotion(canvas, paint, width, height, seconds, GetPalette(theme));

    private static void DrawMotion(SKCanvas canvas, SKPaint paint, float width, float height, float seconds, MotionPalette palette)
    {
        var scale = Math.Clamp(Math.Min(width, height) / 180, 0.4f, 3f);
        canvas.Save();
        canvas.ClipRect(new SKRect(0, 0, width, height));
        switch (palette.Effect)
        {
            case MotionEffect.Sheen:
                DrawSheen(canvas, paint, width, height, seconds, palette);
                break;
            case MotionEffect.Pulse:
                DrawPulse(canvas, paint, width, height, scale, seconds, palette.Highlight);
                break;
            case MotionEffect.Film:
                DrawFilm(canvas, paint, width, height, scale, seconds, palette);
                break;
            case MotionEffect.Bubbles:
                DrawBubbles(canvas, paint, width, height, scale, seconds);
                break;
            case MotionEffect.Aurora:
                DrawAurora(canvas, paint, width, height, scale, seconds, palette.Highlight);
                break;
            case MotionEffect.Projection:
                DrawProjection(canvas, paint, width, height, seconds, palette);
                break;
            default:
                DrawAtmosphere(canvas, paint, width, height, scale, seconds, palette);
                break;
        }

        canvas.Restore();
    }

    private static void DrawAtmosphere(SKCanvas canvas, SKPaint paint, float width, float height, float scale,
        float seconds, MotionPalette palette)
    {
        for (var i = 0; i < 3; i++)
        {
            var phase = seconds * palette.Speed * (0.17f + i * 0.035f) + i * 2.2f;
            var x = width * (0.5f + 0.36f * MathF.Sin(phase));
            var y = height * (0.54f + i * 0.105f + 0.035f * MathF.Cos(phase));
            var radius = width * 0.42f;
            canvas.Save();
            canvas.Translate(x, y);
            canvas.Scale(radius, radius * Math.Clamp(height / width * 0.24f, 0.035f, 0.35f));
            paint.Shader = palette.Mist;
            paint.Color = SKColors.White.WithAlpha((byte)(palette.MistOpacity - i * 5));
            canvas.DrawCircle(0, 0, 1, paint);
            paint.Shader = null;
            canvas.Restore();
        }

        for (var i = 0; i < palette.Count; i++)
        {
            var phase = seconds * palette.Speed * (0.52f + 0.061f * i) + i * 2.39996f;
            var x = width * (0.08f + (i * 43 % 85) / 100f) + 10 * scale * MathF.Sin(phase);
            var y = height * (0.39f + (i * 17 % 42) / 100f) + 7 * scale * MathF.Cos(phase * 0.8f);
            var glow = MathF.Pow((1 + MathF.Sin(phase + i)) * 0.5f, 3);
            paint.Color = palette.Highlight.WithAlpha((byte)(glow * 43));
            canvas.DrawCircle(x, y, 4 * scale, paint);
            paint.Color = palette.Highlight.WithAlpha((byte)(glow * 182));
            if (palette.Shape == Particle.Petal)
            {
                canvas.Save();
                canvas.RotateDegrees(phase * 36, x, y);
                canvas.DrawOval(x, y, 2.8f * scale, 1.3f * scale, paint);
                canvas.Restore();
            }
            else
            {
                canvas.DrawCircle(x, y, 1.25f * scale, paint);
            }
        }

    }

    private static SKShader MakeMist(SKColor tint) => SKShader.CreateRadialGradient(
        new SKPoint(0, 0), 1, [tint, tint.WithAlpha(0)], null, SKShaderTileMode.Clamp);

    private static void DrawPulse(SKCanvas canvas, SKPaint paint, float width, float height, float scale,
        float seconds, SKColor tint)
    {
        var shortSide = Math.Min(width, height);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = Math.Max(0.6f, scale * 0.65f);
        for (var i = 0; i < 3; i++)
        {
            var phase = UnitPhase(seconds / 7f + i / 3f);
            var alpha = MathF.Sin(MathF.PI * phase) * (1 - 0.6f * phase);
            paint.Color = tint.WithAlpha((byte)(46 * alpha));
            canvas.DrawCircle(width * 0.5f, height * 0.5f, shortSide * (0.105f + 0.35f * phase), paint);
        }

        paint.Style = SKPaintStyle.Fill;
    }

    private static void DrawSheen(SKCanvas canvas, SKPaint paint, float width, float height, float seconds,
        MotionPalette palette)
    {
        // A wide, soft reflection crosses the pane at an angle and leaves the far edge before it repeats.
        var phase = UnitPhase(seconds / 16);
        var x = width * (-0.55f + phase * 2.1f);
        var opacity = MathF.Sin(MathF.PI * phase);
        canvas.Save();
        canvas.Translate(x, height * 0.5f);
        canvas.RotateDegrees(28);
        canvas.Scale(width * 0.14f, height * 1.65f);
        paint.Shader = palette.Mist;
        paint.Color = SKColors.White.WithAlpha((byte)(130 * opacity));
        canvas.DrawCircle(0, 0, 1, paint);
        canvas.Translate(1.3f, 0);
        canvas.Scale(0.35f, 1);
        paint.Color = SKColors.White.WithAlpha((byte)(74 * opacity));
        canvas.DrawCircle(0, 0, 1, paint);
        paint.Shader = null;
        canvas.Restore();
    }

    private static void DrawFilm(SKCanvas canvas, SKPaint paint, float width, float height, float scale,
        float seconds, MotionPalette palette)
    {
        // A warm projector beam wanders on the paper without duplicating the reel in the artwork.
        var phase = seconds * 0.32f;
        canvas.Save();
        canvas.Translate(width * (0.46f + 0.13f * MathF.Sin(phase)),
            height * (0.45f + 0.08f * MathF.Cos(phase * 0.8f)));
        canvas.Scale(width * 0.40f, height * 0.53f);
        paint.Shader = palette.Mist;
        paint.Color = SKColors.White.WithAlpha(112);
        canvas.DrawCircle(0, 0, 1, paint);
        paint.Shader = null;
        canvas.Restore();

        var centerX = width * 0.5f;
        var centerY = height * 0.5f;
        var radius = Math.Min(width, height) * 0.14f;
        var dial = new SKRect(centerX - radius, centerY - radius, centerX + radius, centerY + radius);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = Math.Max(0.75f, scale * 0.9f);
        paint.Color = palette.Highlight.WithAlpha(39);
        canvas.DrawOval(dial, paint);
        paint.Color = palette.Highlight.WithAlpha(110);
        canvas.DrawArc(dial, UnitPhase(seconds / 9) * 360 - 90, 62, false, paint);
        paint.Style = SKPaintStyle.Fill;

        for (var i = 0; i < 13; i++)
        {
            var drift = UnitPhase(seconds * (0.052f + i % 3 * 0.012f) + i * 0.618034f);
            var x = width * (0.12f + (i * 43 % 70) / 100f) + 4 * scale * MathF.Sin(drift * MathF.Tau + i);
            var y = height * (0.83f - 0.69f * drift);
            paint.Color = palette.Highlight.WithAlpha((byte)(66 * MathF.Sin(MathF.PI * drift)));
            canvas.DrawCircle(x, y, (0.65f + i % 3 * 0.3f) * scale, paint);
        }
    }

    private static void DrawProjection(SKCanvas canvas, SKPaint paint, float width, float height, float seconds,
        MotionPalette palette)
    {
        // Use the same centered cover fit as the 16:9 backdrop so the moving frames stay
        // between the rails in the artwork, even when the sides are cropped.
        const float artWidth = 320, artHeight = 180, pitch = 62;
        const float leftRail = 78.5f, rightRail = artWidth - leftRail;
        var cover = Math.Max(width / artWidth, height / artHeight);
        canvas.Save();
        canvas.Translate((width - artWidth * cover) * 0.5f, (height - artHeight * cover) * 0.5f);
        canvas.Scale(cover);

        var projectionTime = seconds * 0.55f;
        var travel = projectionTime * 25;
        var frameAtTop = (int)MathF.Floor(travel / pitch);
        var firstTop = -(travel - frameAtTop * pitch);
        for (var i = 0; firstTop + i * pitch < artHeight; i++)
        {
            var top = firstTop + i * pitch;
            var light = ProjectorLight(top + pitch * 0.5f);
            var aperture = new SKRect(88, top + 3, 232, top + pitch - 8);

            paint.Color = palette.Highlight.WithAlpha((byte)(29 * light));
            canvas.DrawRoundRect(aperture, 2, 2, paint);
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 0.8f;
            paint.Color = palette.Highlight.WithAlpha((byte)(137 * light));
            canvas.DrawRoundRect(aperture, 2, 2, paint);
            paint.Style = SKPaintStyle.Fill;

            // A pair of reel-change cues appears on every fourth frame.
            if ((frameAtTop + i) % 4 == 0)
            {
                paint.Color = palette.Highlight.WithAlpha((byte)(162 * light));
                canvas.DrawCircle(aperture.Right - 9, aperture.Top + 8, 1.8f, paint);
                canvas.DrawCircle(aperture.Right - 14, aperture.Top + 8, 0.9f, paint);
            }

            for (var hole = 0; hole < 6; hole++)
            {
                var y = top + (hole + 0.5f) * pitch / 6;
                paint.Color = palette.Highlight.WithAlpha((byte)(146 * ProjectorLight(y)));
                canvas.DrawRoundRect(new SKRect(leftRail - 2.7f, y - 2, leftRail + 2.7f, y + 2), 0.7f, 0.7f, paint);
                canvas.DrawRoundRect(new SKRect(rightRail - 2.7f, y - 2, rightRail + 2.7f, y + 2), 0.7f, 0.7f, paint);
            }
        }

        // A soft horizontal flare follows the light in the projector gate, not the film feed.
        canvas.Translate(160 + 15 * MathF.Sin(projectionTime * 0.67f), 90 + 5 * MathF.Sin(projectionTime * 0.46f));
        canvas.Scale(88, 8);
        paint.Shader = palette.Mist;
        paint.Color = SKColors.White.WithAlpha((byte)(48 + 19 * MathF.Sin(projectionTime * 0.83f)));
        canvas.DrawCircle(0, 0, 1, paint);
        paint.Shader = null;
        canvas.Restore();
    }

    private static float ProjectorLight(float y)
    {
        var offset = (y - 90) / 57;
        return MathF.Exp(-offset * offset);
    }

    private static readonly Lazy<SKShader> AuroraCyan = new(() => MakeAuroraShader(new(103, 226, 205), 0.08f, 0.41f));
    private static readonly Lazy<SKShader> AuroraViolet = new(() => MakeAuroraShader(new(143, 155, 236), 0.16f, 0.49f));
    // The ribbons use normalized coordinates. Blur their mask in device pixels instead.
    private static readonly Lazy<SKMaskFilter> AuroraBlurSmall = new(() => SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 5, false));
    private static readonly Lazy<SKMaskFilter> AuroraBlurMedium = new(() => SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 12, false));
    private static readonly Lazy<SKMaskFilter> AuroraBlurLarge = new(() => SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 23, false));

    private static SKShader MakeAuroraShader(SKColor tint, float top, float bottom) =>
        SKShader.CreateLinearGradient(new SKPoint(0, top), new SKPoint(0, bottom),
            [tint.WithAlpha(0), tint.WithAlpha(116), tint.WithAlpha(35), tint.WithAlpha(0)],
            [0, 0.45f, 0.72f, 1], SKShaderTileMode.Clamp);

    private static void DrawAurora(SKCanvas canvas, SKPaint paint, float width, float height, float scale,
        float seconds, SKColor tint)
    {
        canvas.Save();
        var pixelHeight = height * Math.Abs(canvas.TotalMatrix.ScaleY);
        canvas.ClipRect(new SKRect(0, 0, width, height * 0.5f));
        canvas.Scale(width, height);
        paint.MaskFilter = (pixelHeight < 280 ? AuroraBlurSmall : pixelHeight < 550 ? AuroraBlurMedium : AuroraBlurLarge).Value;
        using var ribbon = new SKPath();
        for (var layer = 0; layer < 2; layer++)
        {
            // Let the crests travel in opposite directions, with enough movement to read
            // against the static colors in the mountain artwork even at a glance.
            var t = seconds * (layer == 0 ? 0.74f : -0.51f) + layer * 1.7f;
            var y = 0.15f + layer * 0.075f;
            var left = y + 0.065f * MathF.Sin(t);
            var middle = y + 0.090f * MathF.Sin(t + 1.9f);
            var right = y + 0.076f * MathF.Sin(t + 4.1f);
            ribbon.Rewind();
            ribbon.MoveTo(-0.02f, left);
            ribbon.CubicTo(0.16f, left + 0.10f, 0.32f, middle - 0.11f, 0.52f, middle);
            ribbon.CubicTo(0.70f, middle + 0.09f, 0.83f, right - 0.09f, 1.02f, right);
            ribbon.LineTo(1.02f, right + 0.09f);
            ribbon.CubicTo(0.83f, right + 0.02f, 0.70f, middle + 0.22f, 0.52f, middle + 0.09f);
            ribbon.CubicTo(0.32f, middle - 0.01f, 0.16f, left + 0.21f, -0.02f, left + 0.10f);
            ribbon.Close();
            paint.Shader = (layer == 0 ? AuroraCyan : AuroraViolet).Value;
            paint.Color = SKColors.White.WithAlpha(layer == 0 ? (byte)194 : (byte)159);
            canvas.DrawPath(ribbon, paint);
            paint.Shader = null;
        }

        paint.MaskFilter = null;
        canvas.Restore();
        for (var i = 0; i < 14; i++)
        {
            var x = width * (0.04f + (i * 37 % 91) / 100f);
            var y = height * (0.045f + (i * 13 % 34) / 100f);
            var twinkle = 0.30f + 0.70f * MathF.Pow((1 + MathF.Sin(seconds * 0.86f + i * 2.39996f)) * 0.5f, 3);
            paint.Color = tint.WithAlpha((byte)(104 * twinkle));
            canvas.DrawCircle(x, y, (0.60f + i % 4 * 0.18f) * scale, paint);
        }
    }

    private static readonly SKColor[] BubbleColors = [new(129, 106, 211), new(97, 158, 194), new(111, 173, 151)];

    private static void DrawBubbles(SKCanvas canvas, SKPaint paint, float width, float height, float scale, float seconds)
    {
        for (var i = 0; i < 12; i++)
        {
            var phase = UnitPhase(seconds * (0.039f + i % 4 * 0.008f) + i * 0.618034f);
            var fade = MathF.Sin(MathF.PI * phase);
            var x = width * (0.06f + (i * 41 % 88) / 100f) + 10 * scale * MathF.Sin(phase * MathF.Tau + i);
            var y = height * (1.04f - 1.13f * phase);
            var radius = (4 + i * 7 % 13) * scale;
            var tint = BubbleColors[i % BubbleColors.Length];
            paint.Color = tint.WithAlpha((byte)(24 * fade));
            canvas.DrawCircle(x, y, radius, paint);
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = Math.Max(0.75f, scale * 0.9f);
            paint.Color = tint.WithAlpha((byte)(92 * fade));
            canvas.DrawCircle(x, y, radius, paint);
            paint.Style = SKPaintStyle.Fill;
            paint.Color = SKColors.White.WithAlpha((byte)(170 * fade));
            canvas.DrawCircle(x - radius * 0.36f, y - radius * 0.43f, Math.Max(0.7f, radius * 0.16f), paint);
        }
    }

    private static float UnitPhase(float value) => value - MathF.Floor(value);
}
