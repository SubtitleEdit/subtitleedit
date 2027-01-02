using Avalonia.Data;
using Avalonia.Data.Converters;
using System.Collections.Generic;
using System;
using System.Globalization;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Logic.ValueConverters;

public class TimeSpanToDisplayShortConverter : IValueConverter
{
    public static readonly TimeSpanToDisplayShortConverter Instance = new();

    // A VFR duration has no frame count without a start position. Bind both so moving
    // a cue without changing its millisecond length also updates the displayed count.
    internal static MultiBinding IntervalBinding(string start, string duration, IValueConverter fallback, Func<Media.VariableFrameGrid?> getGrid) => new()
    {
        Bindings = { new Binding(start), new Binding(duration) },
        Converter = new IntervalConverter(fallback, getGrid),
        Mode = BindingMode.OneWay,
    };

    private sealed class IntervalConverter(IValueConverter fallback, Func<Media.VariableFrameGrid?> getGrid) : IMultiValueConverter
    {
        public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
        {
            if (Se.Settings.General.UseFrameNumbers && getGrid() is { } grid && values[0] is TimeSpan start)
            {
                // A duration starts at the cue's start. A gap starts at its end and
                // can be negative for overlapping lines. Keep missing-gap sentinels.
                if (values[1] is TimeSpan duration)
                {
                    return FrameNumbers.Count(start, start + duration, grid).ToString(CultureInfo.InvariantCulture);
                }

                if (values[1] is double ms && double.IsFinite(ms) && ms != double.MaxValue)
                {
                    return FrameNumbers.Count(start, start + TimeSpan.FromMilliseconds(ms), grid).ToString(CultureInfo.InvariantCulture);
                }
            }

            return fallback.Convert(values[1], targetType, parameter, culture);
        }
    }

    // Reused to avoid per-call TimeCode allocations (expected to be used from the UI thread only).
    private readonly TimeCode _formattingTimeCode = new();
    private const string ZeroFrameMode = "00.00";
    private const string ZeroTime = "00,000";

    // The duration of every visible row goes through here twice per repaint - see
    // TimeCodeDisplayCache.
    private readonly TimeCodeDisplayCache _cache = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var useFrameMode = Se.Settings.General.UseFrameMode;
        if (value is TimeSpan ts)
        {
            if (_cache.TryGet(ts.Ticks, out var cached))
            {
                return cached;
            }

            if (Se.Settings.General.UseFrameNumbers)
            {
                // A duration in frame numbers mode is a frame count.
                var frameCount = FrameNumbers.Format(ts);
                _cache.Set(ts.Ticks, frameCount);
                return frameCount;
            }

            _formattingTimeCode.TimeSpan = ts;
            var formatted = useFrameMode
                ? _formattingTimeCode.ToShortStringHHMMSSFF()
                : _formattingTimeCode.ToShortString();

            _cache.Set(ts.Ticks, formatted);
            return formatted;
        }

        if (Se.Settings.General.UseFrameNumbers)
        {
            return "0";
        }

        return useFrameMode ? ZeroFrameMode : ZeroTime;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string s)
        {
            if (Se.Settings.General.UseFrameNumbers)
            {
                return FrameNumbers.TryParse(s, out var frameCount) ? frameCount : TimeSpan.Zero;
            }

            var arr = s.Split(',', ':', '.', ';');

            if (Se.Settings.General.UseFrameMode)
            {
                if (arr.Length == 2 &&
                    int.TryParse(arr[0], out var twoSec) &&
                    int.TryParse(arr[1], out var twoframes))
                {
                    return new TimeSpan(0, 0, 0, twoSec,  SubtitleFormat.FramesToMillisecondsMax999(twoframes), 0);
                }

                if (arr.Length == 3 &&
                    int.TryParse(arr[0], out var threeMin) &&
                    int.TryParse(arr[1], out var threeSec) &&
                    int.TryParse(arr[2], out var threeFrames))
                {
                    return new TimeSpan(0, 0, threeMin, threeSec, SubtitleFormat.FramesToMillisecondsMax999(threeFrames), 0);
                }

                if (arr.Length == 4 &&
                    int.TryParse(arr[0], out var fourHour) &&
                    int.TryParse(arr[1], out var fourMin) &&
                    int.TryParse(arr[2], out var fourSec) &&
                    int.TryParse(arr[3], out var fourFrames))
                {
                    return new TimeSpan(0, fourHour, fourMin, fourSec, SubtitleFormat.FramesToMillisecondsMax999(fourFrames), 0);
                }                
            }
            else
            {
                if (arr.Length == 2 &&
                    int.TryParse(arr[0], out var twoSec) &&
                    int.TryParse(arr[1], out var twoMs))
                {
                    return new TimeSpan(0, 0, 0, twoSec, twoMs, 0);
                }

                if (arr.Length == 3 &&
                    int.TryParse(arr[0], out var threeMin) &&
                    int.TryParse(arr[1], out var threeSec) &&
                    int.TryParse(arr[2], out var threeMs))
                {
                    return new TimeSpan(0, 0, threeMin, threeSec, threeMs, 0);
                }

                if (arr.Length == 4 &&
                    int.TryParse(arr[0], out var fourHour) &&
                    int.TryParse(arr[1], out var fourMin) &&
                    int.TryParse(arr[2], out var fourSec) &&
                    int.TryParse(arr[3], out var fourMs))
                {
                    return new TimeSpan(0, fourHour, fourMin, fourSec, fourMs, 0);
                }
            }

        }

        return TimeSpan.Zero;
    }
}