using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic.Media;
using System;
using System.Globalization;

namespace Nikse.SubtitleEdit.Logic;

/// <summary>
/// The "frame numbers" time code mode: a time is shown as its absolute frame number ("15230")
/// at the current frame rate, so a sync offset is just "video frame - start frame" (#15603).
/// </summary>
public static class FrameNumbers
{
    public static int FromMilliseconds(double milliseconds) => SubtitleFormat.MillisecondsToFrames(milliseconds);

    public static double ToMilliseconds(int frames) => SubtitleFormat.FramesToMilliseconds(frames);

    // A frame number is a zero-based index into presentation order. Keep the nominal
    // conversion for signed offsets and controls without a video timeline.
    internal static int FromMilliseconds(double ms, VariableFrameGrid? grid)
    {
        if (grid == null || ms < 0)
        {
            return FromMilliseconds(ms);
        }

        return grid.EndSeconds is { } end && ms >= end * 1000 - 0.500001 ? grid.Count : grid.Nearest(ms / 1000);
    }

    // A project offset (often an hour) shifts the numbering origin, not the
    // timestamp to look up in the video. The container start is already in grid.
    internal static string Format(double ms, VariableFrameGrid? grid, double offsetMs = 0)
    {
        var number = grid == null ? FromMilliseconds(ms + offsetMs) : FromMilliseconds(ms, grid) + FromMilliseconds(offsetMs);
        return number.ToString(CultureInfo.InvariantCulture);
    }

    internal static string FormatPosition(double seconds, VariableFrameGrid? grid, double offsetMs) =>
        grid == null || seconds < 0
            ? Format(seconds * 1000, grid, offsetMs)
            : (grid.Presented(seconds) + FromMilliseconds(offsetMs)).ToString(CultureInfo.InvariantCulture);

    internal static int Count(TimeSpan start, TimeSpan end, VariableFrameGrid grid) =>
        FromMilliseconds(end.TotalMilliseconds, grid) - FromMilliseconds(start.TotalMilliseconds, grid);

    internal static TimeSpan FrameTime(VariableFrameGrid grid, int frame, bool precise = false)
    {
        var ms = (frame == grid.Count ? grid.EndSeconds!.Value : grid.At(frame)) * 1000;
        return TimeSpan.FromMilliseconds(precise ? ms : Math.Floor(ms + 0.500001));
    }

    public static string Format(double milliseconds) => FromMilliseconds(milliseconds).ToString(CultureInfo.InvariantCulture);

    public static string Format(TimeSpan time) => Format(time.TotalMilliseconds);

    /// <summary>
    /// Parses a whole frame number, optionally negative. Anything else (separators, decimals)
    /// is rejected.
    /// </summary>
    public static bool TryParse(string? text, out TimeSpan time) => TryParse(text, null, out time);

    internal static bool TryParse(string? text, VariableFrameGrid? grid, out TimeSpan time, bool precise = false, double offsetMs = 0)
    {
        time = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(text) ||
            !int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var frames))
        {
            return false;
        }

        if (grid != null)
        {
            var index = (long)frames - FromMilliseconds(offsetMs);
            if (index < int.MinValue || index > grid.Count || (index == grid.Count && (precise || grid.EndSeconds == null)))
            {
                return false;
            }

            frames = (int)index;
            if (frames >= 0)
            {
                time = FrameTime(grid, frames, precise);
                return true;
            }
        }

        // Checked in frames first: the millisecond conversion is an int and would overflow.
        var maxFrames = FromMilliseconds(Core.Common.TimeCode.MaxTimeTotalMilliseconds);
        if (frames > maxFrames || frames < -maxFrames)
        {
            return false;
        }

        time = TimeSpan.FromMilliseconds(ToMilliseconds(frames) - (grid == null ? offsetMs : 0));
        return true;
    }

    /// <summary>
    /// The time of the frame <paramref name="time"/> is shown as - what typing the displayed
    /// frame number back in stores.
    /// </summary>
    public static TimeSpan Snap(TimeSpan time) => TimeSpan.FromMilliseconds(ToMilliseconds(FromMilliseconds(time.TotalMilliseconds)));
}
