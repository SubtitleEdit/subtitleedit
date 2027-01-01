using Avalonia.Media;
using Nikse.SubtitleEdit.Logic.Media;
using System;
using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Controls.AudioVisualizerControl;

internal static class RibbonWaveform
{
    internal const double OutlineWidth = 1.15;
    internal const int Pitch = 2;

    internal readonly record struct Column(double X, double Top, double Bottom);

    internal static void Sample(List<Column> columns, ReadOnlySpan<WavePeak2> peaks, double startPixel,
        double width, double height, double samplesPerPixel, double yScale)
    {
        columns.Clear();
        if (height <= 0 || samplesPerPixel <= 0)
        {
            return;
        }

        // Include neighboring columns so the ends of the closed path stay outside the visible
        // area when the scroll cache moves to a new anchor.
        var firstPixel = Math.Max(0, Math.Floor(startPixel / Pitch) * Pitch - Pitch);
        var endPixel = startPixel + width + Pitch;
        var samplesPerColumn = Pitch * samplesPerPixel;
        var inset = Math.Min(OutlineWidth / 2, height / 4);

        for (var pixel = firstPixel; pixel < endPixel; pixel += Pitch)
        {
            if (!PensWaveform.TryGetBar(peaks, pixel * samplesPerPixel, samplesPerColumn, height, yScale,
                out var top, out var bottom))
            {
                break;
            }

            columns.Add(new Column(pixel - startPixel, Math.Max(inset, top), Math.Min(height - inset, bottom)));
        }

        if (columns.Count == 1)
        {
            var column = columns[0];
            columns.Add(column with { X = column.X + Pitch });
        }
    }

    internal static Color GetOutline(Color waveform, Color background)
    {
        var brightness = (background.R * 0.2126 + background.G * 0.7152 + background.B * 0.0722) * background.A / 255;
        var contrast = brightness >= 145 ? (byte)0 : (byte)255;
        return Color.FromArgb(waveform.A, Mix(waveform.R, contrast, 0.48),
            Mix(waveform.G, contrast, 0.48), Mix(waveform.B, contrast, 0.48));
    }

    internal static (Color Edge, Color Center) GetFill(Color waveform, Color outline)
    {
        var r = Mix(waveform.R, outline.R, 0.44);
        var g = Mix(waveform.G, outline.G, 0.44);
        var b = Mix(waveform.B, outline.B, 0.44);
        return (Color.FromArgb((byte)(waveform.A * 0.79), r, g, b),
            Color.FromArgb((byte)(waveform.A * 0.44), r, g, b));
    }

    private static byte Mix(byte start, byte end, double amount) => (byte)(start + (end - start) * amount);
}
