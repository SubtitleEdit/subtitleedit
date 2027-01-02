using System;
using System.Globalization;

namespace Nikse.SubtitleEdit.Logic.Media;

/// <summary>One parser per ffmpeg run. showinfo prints pts_time with limited significant
/// digits, so long videos need the integer PTS and the filter's input time base.</summary>
internal sealed class ShowInfoTimeParser
{
    private int _numerator;
    private int _denominator;

    public bool TryRead(string line, out double seconds)
    {
        seconds = 0;
        const string config = "config in time_base:";
        var index = line.IndexOf(config, StringComparison.Ordinal);
        if (index >= 0)
        {
            var value = line.AsSpan(index + config.Length).TrimStart();
            var slash = value.IndexOf('/');
            var end = value.IndexOf(',');
            _denominator = 0;
            if (slash > 0 && (end < 0 || end > slash) &&
                int.TryParse(value[..slash], CultureInfo.InvariantCulture, out _numerator) && _numerator > 0)
            {
                int.TryParse(value[(slash + 1)..(end < 0 ? value.Length : end)], CultureInfo.InvariantCulture, out _denominator);
            }

            return false;
        }

        if (_denominator > 0 && line.Contains("pts_time:", StringComparison.Ordinal))
        {
            const string pts = " pts:";
            index = line.IndexOf(pts, StringComparison.Ordinal);
            if (index >= 0)
            {
                var value = line.AsSpan(index + pts.Length).TrimStart();
                var end = value.IndexOf(' ');
                if (end > 0 && long.TryParse(value[..end], CultureInfo.InvariantCulture, out var ticks))
                {
                    seconds = ticks * (double)_numerator / _denominator;
                    return true;
                }
            }
        }

        return TimeCodesGenerator.TryParsePtsTime(line, out seconds);
    }
}
