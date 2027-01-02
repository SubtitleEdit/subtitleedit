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
    public static bool IsOnFrame(double milliseconds, double frameRate, double offsetMs = 0)
    {
        var offset = NormalizeOffset(offsetMs);
        var frame = FrameOf(milliseconds, frameRate, offset);
        return SubtitleFormat.SnapToFrame(frame, frameRate, milliseconds, offset) == milliseconds;
    }

    /// <summary>
    /// Pick the frame from the precise pointer position, then choose its closest whole-ms
    /// timestamp. Preserving a fractional value within 0.5 ms of the frame can round it off
    /// the grid when stored (e.g. 41.25 ms near frame 1 at 23.976 fps would become 41).
    /// </summary>
    public static double Snap(double milliseconds, double frameRate, double offsetMs = 0)
    {
        var offset = NormalizeOffset(offsetMs);
        var frame = FrameOf(milliseconds, frameRate, offset);
        return SubtitleFormat.SnapToFrame(frame, frameRate, Math.Round(milliseconds, MidpointRounding.AwayFromZero), offset);
    }

    /// <summary>
    /// A relative step preserves an off-grid cue's displacement. Subtract the two rounded
    /// boundaries so repeated steps alternate between 41 and 42 ms at 23.976 fps.
    /// </summary>
    internal static int StepMilliseconds(double milliseconds, int frames, double frameRate, double offsetMs = 0)
    {
        var duration = 1000.0 / SubtitleFormat.GetTimeCodeFrameRate(frameRate);
        var position = milliseconds - NormalizeOffset(offsetMs);
        var frame = Math.Round(position / duration, MidpointRounding.AwayFromZero);
        var from = Math.Round(frame * duration, MidpointRounding.AwayFromZero);
        var to = Math.Round((frame + frames) * duration, MidpointRounding.AwayFromZero);
        // Both whole-ms representations at a half millisecond belong to the same frame.
        if (IsOnFrame(milliseconds, frameRate, offsetMs))
        {
            from = Math.Round(position, MidpointRounding.AwayFromZero);
        }

        return (int)(to - from);
    }

    /// <summary>
    /// Clamp a waveform edit to a minimum or maximum time. Test the stored millisecond
    /// against the bound before moving to another frame, including at half-ms frames.
    /// </summary>
    public static double SnapBound(double boundMs, double frameRate, double offsetMs, bool minimum)
    {
        var offset = NormalizeOffset(offsetMs);
        var frame = FrameOf(boundMs, frameRate, offset);
        var snapped = SubtitleFormat.SnapToFrame(frame, frameRate, boundMs, offset);
        if (minimum ? snapped >= boundMs : snapped <= boundMs)
        {
            return snapped;
        }

        if (!minimum && frame == 0)
        {
            // No frame fits before the first one. Keep the neighbour's gap intact.
            return Math.Max(0, boundMs);
        }

        return SubtitleFormat.SnapToFrame(frame + (minimum ? 1 : -1), frameRate, boundMs, offset);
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
