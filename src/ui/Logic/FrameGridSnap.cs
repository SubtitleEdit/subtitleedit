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
    public static bool IsOnFrame(double milliseconds, double frameRate, double offsetMs = 0) =>
        Snap(milliseconds, frameRate, offsetMs) == milliseconds;

    /// <summary>
    /// <paramref name="milliseconds"/> unchanged when it is already on a frame, otherwise the
    /// nearest frame's time in whole milliseconds.
    /// </summary>
    public static double Snap(double milliseconds, double frameRate, double offsetMs = 0)
    {
        var offset = NormalizeOffset(offsetMs);
        return SubtitleFormat.SnapToFrame(FrameOf(milliseconds, frameRate, offset), frameRate, milliseconds, offset);
    }

    /// <summary>
    /// Snaps both ends of a cue. Snapping can collapse start and end to the same frame (or invert
    /// them) for sub-frame durations; the cue is then kept one frame long.
    /// </summary>
    public static (double StartMs, double EndMs) SnapCue(double startMs, double endMs, double frameRate, double offsetMs = 0)
    {
        var offset = NormalizeOffset(offsetMs);
        var startFrame = FrameOf(startMs, frameRate, offset);
        var endFrame = Math.Max(startFrame + 1, FrameOf(endMs, frameRate, offset));
        return (SubtitleFormat.SnapToFrame(startFrame, frameRate, startMs, offset),
                SubtitleFormat.SnapToFrame(endFrame, frameRate, endMs, offset));
    }

    private static int FrameOf(double milliseconds, double frameRate, double offset) =>
        Math.Max(0, SubtitleFormat.MillisecondsToFrames(milliseconds - offset, frameRate));

    private static double NormalizeOffset(double offsetMs) =>
        offsetMs > 0 && double.IsFinite(offsetMs) ? offsetMs : 0;
}
