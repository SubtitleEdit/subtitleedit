using SkiaSharp;
using System;

namespace Nikse.SubtitleEdit.Controls;

internal sealed partial class AboutTimelineBackdrop
{
    internal sealed partial class TimelineHandler
    {
        private static readonly (float X, float Y, float Start, float Radius)[] Fireworks =
        [
            (0.72f, 0.37f, 2.2f, 44),
            (0.88f, 0.29f, 3.2f, 34),
            (0.85f, 0.63f, 5.2f, 39),
        ];

        private readonly SKPath _ghost = new();

        private void DrawHoliday(SKCanvas canvas, float width, float height, double seconds, float playheadX, float ghostX)
        {
            switch (_holiday)
            {
                case AboutBackdropHoliday.NewYear:
                    DrawNewYearFireworks(canvas, width, height, seconds);
                    break;
                case AboutBackdropHoliday.Christmas:
                    DrawSnow(canvas, width, height, seconds);
                    break;
                case AboutBackdropHoliday.Halloween:
                    DrawGhost(canvas, ghostX, height * 0.41f - 18, playheadX, (float)seconds);
                    break;
                case AboutBackdropHoliday.LunarNewYear:
                    DrawLanterns(canvas, width, height, (float)seconds);
                    break;
            }
        }

        private void DrawEasterCue(SKCanvas canvas, float x, float y, float playheadX)
        {
            var age = (playheadX - x) / PixelsPerSecond;
            var lavender = _dark ? new SKColor(219, 183, 244) : new SKColor(137, 83, 163);
            var mint = _dark ? new SKColor(211, 241, 173) : new SKColor(89, 128, 69);
            if (age < 0)
            {
                _fill.Color = lavender.WithAlpha(94);
                _stroke.Color = lavender.WithAlpha(218);
                canvas.DrawOval(x, y - 5, 6, 9, _fill);
                canvas.DrawOval(x, y - 5, 6, 9, _stroke);
                _stroke.Color = mint;
                canvas.DrawLine(x - 4, y - 6, x + 4, y - 6, _stroke);
                return;
            }

            var t = age / 0.85f;
            if (t >= 1)
            {
                return;
            }

            var spread = 3 + t * 9;
            var center = y - 8 - t * 11;
            _stroke.Color = mint.WithAlpha((byte)(235 * (1 - t)));
            for (var side = -1; side <= 1; side += 2)
            {
                var edge = x + side * spread;
                canvas.DrawLine(edge, center - 4, edge, center + 4, _stroke);
                canvas.DrawLine(edge, center - 4, edge - side * 3, center - 4, _stroke);
                canvas.DrawLine(edge, center + 4, edge - side * 3, center + 4, _stroke);
            }

            _fill.Color = lavender.WithAlpha((byte)(165 * (1 - t)));
            canvas.DrawCircle(x - spread - 3, center + 3, 1.4f, _fill);
            canvas.DrawCircle(x + spread + 3, center - 3, 1.2f, _fill);
        }

        private void DrawSnow(SKCanvas canvas, float width, float height, double seconds)
        {
            var snow = _dark ? new SKColor(206, 229, 244) : new SKColor(96, 142, 165);
            for (var flake = 0; flake < 34; flake++)
            {
                var travel = (float)seconds * (6 + flake % 5);
                var y = (flake * 49 + travel) % (height + 8) - 4;
                var x = width * ((flake * 37 + 13) % 101) / 101 + 5 * MathF.Sin(flake + (float)seconds * 0.6f);
                _fill.Color = snow.WithAlpha((byte)(85 + (flake % 4) * 32));
                canvas.DrawCircle(x, y, 0.7f + (flake % 3) * 0.48f, _fill);
            }
        }

        private void DrawChristmasLights(SKCanvas canvas, float x, float y, float width, float playheadX)
        {
            var glow = Math.Clamp(1 - Math.Abs(x + width / 2 - playheadX) / 90, 0, 1);
            _stroke.Color = new SKColor(112, 180, 138, 150);
            canvas.DrawLine(x, y - 1, x + width, y - 1, _stroke);
            for (var bulb = 0; bulb <= 6; bulb++)
            {
                var color = (bulb % 3) switch
                {
                    0 => new SKColor(255, 190, 110),
                    1 => new SKColor(245, 137, 138),
                    _ => new SKColor(135, 223, 172),
                };
                _fill.Color = color.WithAlpha((byte)(78 + 175 * glow));
                canvas.DrawCircle(x + width * bulb / 6, y - 2, 1.2f + 0.45f * glow, _fill);
            }
        }

        private static float GhostPosition(float width, double seconds) =>
            width + 34 - (float)(seconds % 13 / 13) * (width + 68);

        private void DrawGhost(SKCanvas canvas, float x, float y, float playheadX, float seconds)
        {
            y += 3 * MathF.Sin(seconds * 1.6f);
            var reveal = Math.Clamp(1 - Math.Abs(x - playheadX) / 88, 0, 1);
            var violet = _dark ? new SKColor(198, 164, 251) : new SKColor(111, 76, 158);
            var alpha = 88 + 162 * reveal;
            for (var i = 3; i >= 1; i--)
            {
                _stroke.Color = violet.WithAlpha((byte)(alpha / (i + 2)));
                canvas.DrawLine(x + i * 10, y + i * 2, x + i * 10 + 16, y + i * 2, _stroke);
            }

            _ghost.Rewind();
            _ghost.MoveTo(x - 10, y + 9);
            _ghost.LineTo(x - 10, y - 1);
            _ghost.CubicTo(x - 10, y - 15, x + 10, y - 15, x + 10, y - 1);
            _ghost.LineTo(x + 10, y + 9);
            _ghost.QuadTo(x + 5, y + 4, x, y + 9);
            _ghost.QuadTo(x - 5, y + 4, x - 10, y + 9);
            _ghost.Close();
            _fill.Color = violet.WithAlpha((byte)(alpha * 0.34));
            canvas.DrawPath(_ghost, _fill);
            _stroke.Color = violet.WithAlpha((byte)alpha);
            canvas.DrawPath(_ghost, _stroke);
            _fill.Color = violet.WithAlpha((byte)alpha);
            canvas.DrawCircle(x - 3.5f, y - 2, 1.2f, _fill);
            canvas.DrawCircle(x + 3.5f, y - 2, 1.2f, _fill);
        }

        private void DrawLanterns(SKCanvas canvas, float width, float height, float seconds)
        {
            for (var i = 0; i < 3; i++)
            {
                var t = ((seconds + i * 2.8f) % 9) / 9;
                var x = width * (0.57f + i * 0.14f) + 10 * MathF.Sin(t * MathF.Tau + i);
                var y = height * (0.82f - 0.51f * t);
                var alpha = (byte)(223 * MathF.Sin(t * MathF.PI));
                var gold = _dark ? new SKColor(255, 202, 125) : new SKColor(160, 88, 32);
                _stroke.Color = gold.WithAlpha((byte)(alpha * 0.48f));
                canvas.DrawLine(x, y + 8, x, y + 23, _stroke);
                _fill.Color = new SKColor(216, 92, 63, (byte)(alpha * 0.55f));
                canvas.DrawRoundRect(new SKRect(x - 7, y - 8, x + 7, y + 8), 3, 3, _fill);
                _stroke.Color = gold.WithAlpha(alpha);
                canvas.DrawRoundRect(new SKRect(x - 7, y - 8, x + 7, y + 8), 3, 3, _stroke);
                canvas.DrawLine(x - 3, y - 8, x - 3, y + 8, _stroke);
                canvas.DrawLine(x + 3, y - 8, x + 3, y + 8, _stroke);
            }
        }

        private void DrawNewYearFireworks(SKCanvas canvas, float width, float height, double seconds)
        {
            const float launchDuration = 0.35f;
            const float burstDuration = 1.25f;
            var phase = (float)(seconds % 8.5);
            var gold = _dark ? new SKColor(255, 207, 135) : new SKColor(158, 93, 34);
            var silver = _dark ? new SKColor(190, 218, 243) : new SKColor(66, 104, 151);

            for (var burst = 0; burst < Fireworks.Length; burst++)
            {
                var layout = Fireworks[burst];
                var age = phase - layout.Start;
                if (age < -launchDuration || age >= burstDuration)
                {
                    continue;
                }

                var x = width * layout.X;
                var y = height * layout.Y;
                if (age < 0)
                {
                    var launchY = y - age / launchDuration * 36;
                    _stroke.Color = gold.WithAlpha(150);
                    canvas.DrawLine(x, launchY, x, launchY + 9, _stroke);
                    continue;
                }

                var t = age / burstDuration;
                var expansion = 1 - (1 - t) * (1 - t);
                var fall = 16 * t * t;
                var alpha = (byte)(245 * (1 - t) * (1 - t));
                for (var ray = 0; ray < 24; ray++)
                {
                    var angle = ray * MathF.Tau / 24 + burst * 0.38f;
                    var (dy, dx) = MathF.SinCos(angle);
                    var radius = layout.Radius * (0.67f + ((ray * 17 + burst * 5) % 13) / 30f) * expansion;
                    var inner = Math.Max(0, radius - 5 * (1 - t));
                    var spark = ray % 5 == 0 ? silver : gold;
                    _stroke.Color = spark.WithAlpha(alpha);
                    canvas.DrawLine(x + dx * inner, y + dy * inner + fall,
                        x + dx * radius, y + dy * radius + fall, _stroke);
                }
            }
        }

    }
}
