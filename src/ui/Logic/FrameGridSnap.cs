using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using System;

namespace Nikse.SubtitleEdit.Logic;

/// <summary>
/// Snaps subtitle times to the frame grid that libse (and Beautify time codes) use: frame number
/// times the exact frame duration - 24000/1001 for 23.976, the whole-number rate in SMPTE timing.
/// "1000 / 23.976" drifts from that grid by a few ms over a feature film, so every time code ended
/// up "snapped". A time within half a millisecond of its frame is already on it (subtitle times are
/// whole ms, and frame 1596 at 23.976 is 66566.5 ms), so it is left as it is.
/// The grid starts at <c>offsetMs</c>, the video's first frame on the player's timeline (#17149);
/// nothing is shown before it, so times before it go to the first frame.
/// </summary>
internal static class FrameGridSnap
{
    // A hair over half a millisecond: a frame on a half ms computes as e.g. 500.49999999999994.
    private const double OnFrameToleranceMs = 0.5 + 1e-6;

    public static bool IsOnFrame(double milliseconds, double frameRate, double offsetMs = 0)
    {
        var offset = NormalizeOffset(offsetMs);
        var frames = FrameOf(milliseconds, frameRate, offset);
        return Math.Abs(milliseconds - (ExactFrameMilliseconds(frames, frameRate) + offset)) <= OnFrameToleranceMs;
    }

    /// <summary>
    /// <paramref name="milliseconds"/> unchanged when it is already on a frame, otherwise the
    /// nearest frame's time in whole milliseconds.
    /// </summary>
    public static double Snap(double milliseconds, double frameRate, double offsetMs = 0)
    {
        if (IsOnFrame(milliseconds, frameRate, offsetMs))
        {
            return milliseconds;
        }

        var offset = NormalizeOffset(offsetMs);
        return SubtitleFormat.FramesToMilliseconds(FrameOf(milliseconds, frameRate, offset), frameRate) + offset;
    }

    /// <summary>
    /// Snaps both ends of a cue. Snapping can collapse start and end to the same frame (or invert
    /// them) for sub-frame durations; the cue is then kept one frame long.
    /// </summary>
    public static (double StartMs, double EndMs) SnapCue(double startMs, double endMs, double frameRate, double offsetMs = 0)
    {
        var newStartMs = Snap(startMs, frameRate, offsetMs);
        var newEndMs = Snap(endMs, frameRate, offsetMs);
        if (newEndMs <= newStartMs)
        {
            var offset = NormalizeOffset(offsetMs);
            var startFrame = FrameOf(newStartMs, frameRate, offset);
            newEndMs = SubtitleFormat.FramesToMilliseconds(startFrame + 1, frameRate) + offset;
        }

        return (newStartMs, newEndMs);
    }

    private static int FrameOf(double milliseconds, double frameRate, double offset) =>
        Math.Max(0, SubtitleFormat.MillisecondsToFrames(milliseconds - offset, frameRate));

    private static double NormalizeOffset(double offsetMs) =>
        offsetMs > 0 && double.IsFinite(offsetMs) ? offsetMs : 0;

    private static double ExactFrameMilliseconds(int frames, double frameRate) =>
        frames * TimeCode.BaseUnit / SubtitleFormat.GetTimeCodeFrameRate(frameRate);
}
