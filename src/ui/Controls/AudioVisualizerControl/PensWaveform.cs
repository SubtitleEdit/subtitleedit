using Nikse.SubtitleEdit.Logic.Media;
using System;

namespace Nikse.SubtitleEdit.Controls.AudioVisualizerControl;

internal static class PensWaveform
{
    internal const int Pitch = 4;
    internal const int BarWidth = 3;
    internal const float EdgeOpacity = 0.6f;

    internal static bool TryGetBar(ReadOnlySpan<WavePeak2> peaks, double start, double span,
        double height, double yScale, out double top, out double bottom)
    {
        top = bottom = 0;
        if (start >= peaks.Length || start < 0 || height <= 0)
        {
            return false;
        }

        double max;
        double min;
        var first = (int)start;
        if (span < 1)
        {
            var next = peaks[Math.Min(first + 1, peaks.Length - 1)];
            var peak = peaks[first];
            var weight = start - first;
            max = peak.Max + (next.Max - peak.Max) * weight;
            min = peak.Min + (next.Min - peak.Min) * weight;
        }
        else
        {
            var end = (int)Math.Min(peaks.Length, Math.Floor(start + span));
            max = peaks[first].Max;
            min = peaks[first].Min;
            for (var i = first + 1; i < end; i++)
            {
                max = Math.Max(max, peaks[i].Max);
                min = Math.Min(min, peaks[i].Min);
            }
        }

        var center = height / 2;
        var minimumHeight = Math.Min(1, height);
        top = Math.Clamp(center - max * yScale, 0, height - minimumHeight);
        bottom = Math.Clamp(center - min * yScale, top + minimumHeight, height);
        return true;
    }
}
