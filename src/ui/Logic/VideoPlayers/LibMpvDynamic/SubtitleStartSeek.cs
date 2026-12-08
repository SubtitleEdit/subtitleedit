namespace Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;

/// <summary>
/// Where to send mpv so a seek to a subtitle's start shows the subtitle's first frame (#17495).
/// <para>
/// An exact seek in mpv does not land on the first frame at or after the target: mpv keeps the
/// first decoded frame whose pts is not more than 5 ms BEFORE the target (player/video.c,
/// "tolerance = hrseek_backstep ? 0 : .005", there so a seek to a rounded time does not skip
/// the frame it was rounded from). When a subtitle starts 0-5 ms after a frame, a seek to its
/// start therefore shows that earlier frame - and libass, drawing for the frame's time, shows
/// the previous line, or nothing when there is a gap.
/// </para>
/// <para>
/// Sending mpv the start plus that tolerance cancels it, so mpv shows the first frame at or after
/// the start. Half a millisecond of it is kept: start times are stored in whole milliseconds and
/// libass rounds a frame's time to the millisecond too, so a start rounded up from its frame
/// (9.760 for a frame at 9.75975) must still land on that frame, not the one after.
/// </para>
/// Only for seeks to a subtitle start: any other seek is fine with mpv's own rule.
/// </summary>
public static class SubtitleStartSeek
{
    /// <summary>mpv's hard-coded hr-seek tolerance - frames this much before the target still count.</summary>
    public const double MpvExactSeekToleranceSeconds = 0.005;

    /// <summary>The rounding a millisecond start time and libass's millisecond frame time allow for.</summary>
    public const double HalfMillisecondSeconds = 0.0005;

    /// <summary>
    /// The position to send mpv for a seek to a subtitle starting at <paramref name="startSeconds"/>.
    /// </summary>
    public static double MpvTarget(double startSeconds)
    {
        return startSeconds + MpvExactSeekToleranceSeconds - HalfMillisecondSeconds;
    }
}
