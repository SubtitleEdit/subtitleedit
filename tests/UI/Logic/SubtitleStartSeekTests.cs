using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;

namespace UITests.Logic;

/// <summary>
/// A seek to a subtitle's start must show the subtitle's first frame (#17495). mpv's exact seek
/// keeps the first frame whose pts is not more than 5 ms before the target, so a start 0-5 ms
/// after a frame showed that frame - the previous line, or nothing in a gap. The frame times
/// below are from a 23.976 fps video (frame n at n * 1001 / 24000 s), checked against mpv 0.41.
/// </summary>
public class SubtitleStartSeekTests
{
    private const double Frame233 = 233 * 1001.0 / 24000; // 9.71804 s
    private const double Frame234 = 234 * 1001.0 / 24000; // 9.75975 s

    // mpv's rule: the first frame with pts >= target - 5 ms.
    private static double FrameMpvShows(double target)
    {
        for (var n = 0; ; n++)
        {
            var pts = n * 1001.0 / 24000;
            if (pts >= target - SubtitleStartSeek.MpvExactSeekToleranceSeconds)
            {
                return pts;
            }
        }
    }

    [Fact]
    public void StartJustAfterAFrame_LandsOnTheNextFrame()
    {
        // The reported case: start 9.722, 4 ms after frame 233. Seeking to the start itself showed
        // frame 233, before the line - libass drew the previous line there.
        Assert.Equal(Frame233, FrameMpvShows(9.722), 6);
        Assert.Equal(Frame234, FrameMpvShows(SubtitleStartSeek.MpvTarget(9.722)), 6);
    }

    [Fact]
    public void StartRoundedUpFromItsFrame_StillLandsOnThatFrame()
    {
        // A frame-snapped start is stored in whole ms: frame 234 (9.75975) becomes 9.760. libass
        // rounds the frame time to 9760 ms, so frame 234 is the line's first frame - the target
        // must not move past it.
        Assert.Equal(Frame234, FrameMpvShows(SubtitleStartSeek.MpvTarget(9.760)), 6);
    }

    [Fact]
    public void StartRoundedDownToItsFrame_LandsOnThatFrame()
    {
        Assert.Equal(Frame233, FrameMpvShows(SubtitleStartSeek.MpvTarget(9.718)), 6);
    }

    [Fact]
    public void Target_IsJustUnderFiveMillisecondsPastTheStart()
    {
        Assert.Equal(10.0045, SubtitleStartSeek.MpvTarget(10.0), 9);
    }
}
