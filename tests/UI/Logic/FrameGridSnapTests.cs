using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

/// <summary>
/// "Snap all times to frames" used 1000 / 23.976 ms per frame instead of the exact 1001/24 that
/// libse and Beautify time codes use. The two grids drift apart by a few ms over a feature film, so
/// a file already on frames had almost every time code "snapped". Values are from a real 23.976
/// SDH file where Beautify found only four time codes off the frame grid.
/// </summary>
public class FrameGridSnapTests
{
    private const double Ntsc24 = 23.976;

    [Theory]
    [InlineData(3578897, 3578909)] // 0.28 frame early, almost an hour in
    [InlineData(3578980, 3578992)]
    [InlineData(3077354, 3077366)]
    public void Snap_OffGridTime_MovesToTheFrameBeautifyUses(double input, double expected)
    {
        Assert.False(FrameGridSnap.IsOnFrame(input, Ntsc24));
        Assert.Equal(expected, FrameGridSnap.Snap(input, Ntsc24));
    }

    [Theory]
    [InlineData(3577365)] // an hour in: the nominal 23.976 grid is ~3.6 ms away from it here
    [InlineData(3581161)]
    [InlineData(66566)] // frame 1596 is exactly 66566.5 ms - either whole ms is on the frame
    [InlineData(66567)]
    [InlineData(500)] // frame 12 is 500.5 ms, but computes as 500.49999999999994
    [InlineData(501)]
    [InlineData(0)]
    public void Snap_TimeAlreadyOnFrame_IsLeftAlone(double input)
    {
        Assert.True(FrameGridSnap.IsOnFrame(input, Ntsc24));
        Assert.Equal(input, FrameGridSnap.Snap(input, Ntsc24));
    }

    [Fact]
    public void Snap_25Fps_RoundsToTheNearest40Ms()
    {
        Assert.Equal(1000, FrameGridSnap.Snap(1013, 25));
        Assert.Equal(6480, FrameGridSnap.Snap(6499, 25));
        Assert.Equal(4000, FrameGridSnap.Snap(4000, 25));
    }

    [Fact]
    public void SnapCue_SubFrameCue_StaysOneFrameLong()
    {
        var (start, end) = FrameGridSnap.SnapCue(10001, 10009, 25);

        Assert.Equal(10000, start);
        Assert.Equal(10040, end);
    }

    [Fact]
    public void SnapCue_SubFrameCueAt23976_EndsOnTheNextFrame()
    {
        var startFrame = SubtitleFormat.MillisecondsToFrames(3578909, Ntsc24);

        var (start, end) = FrameGridSnap.SnapCue(3578905, 3578912, Ntsc24);

        Assert.Equal(3578909, start);
        Assert.Equal(SubtitleFormat.FramesToMilliseconds(startFrame + 1, Ntsc24), end);
    }

    [Theory]
    [InlineData(500, 501, 0)]
    [InlineData(481, 501, 0)]
    [InlineData(542, 543, 42)]
    public void SnapCue_BothEndsOnFrame12_ExtendsToFrame13(double start, double end, double offset)
    {
        var snapped = FrameGridSnap.SnapCue(start, end, Ntsc24, offset);

        Assert.Equal((500 + offset, 542 + offset), snapped);
        Assert.Equal(snapped, FrameGridSnap.SnapCue(snapped.StartMs, snapped.EndMs, Ntsc24, offset));
    }

    [Theory]
    [InlineData(499, 500, 500, 500)]
    [InlineData(501, 502, 501, 501)]
    [InlineData(499, 502, 500, 501)]
    public void SnapCue_HalfMillisecondBoundary_KeepsAdjacentCuesInOrder(
        double end, double start, double expectedEnd, double expectedStart)
    {
        var left = FrameGridSnap.SnapCue(100, end, Ntsc24);
        var right = FrameGridSnap.SnapCue(start, 900, Ntsc24);

        Assert.Equal(expectedEnd, left.EndMs);
        Assert.Equal(expectedStart, right.StartMs);
        Assert.True(left.EndMs <= right.StartMs);
    }

    /// <summary>
    /// A video starting at 0.02 s has its 25 fps frames at 20, 60, 100... ms on the player's
    /// timeline (#17149): the grid starts at the offset, and nothing goes before the first frame.
    /// </summary>
    [Theory]
    [InlineData(1000, 1020)]
    [InlineData(1020, 1020)]
    [InlineData(1039, 1020)]
    [InlineData(5, 20)]
    public void Snap_WithVideoStartOffset_UsesTheGridFromTheFirstFrame(double input, double expected)
    {
        Assert.Equal(expected, FrameGridSnap.Snap(input, 25, 20));
    }

    [Fact]
    public void IsOnFrame_WithVideoStartOffset_At23976_ShiftsTheExactGrid()
    {
        Assert.True(FrameGridSnap.IsOnFrame(3577365 + 42, Ntsc24, 42));
        Assert.False(FrameGridSnap.IsOnFrame(3577365, Ntsc24, 42));
        Assert.Equal((10020d, 10060d), FrameGridSnap.SnapCue(10021, 10029, 25, 20));
    }

    [Theory]
    [InlineData(500, 500, 500)]
    [InlineData(501, 501, 501)]
    [InlineData(499, 459, 500)]
    [InlineData(502, 501, 542)]
    [InlineData(3577365, 3577365, 3577365)]
    public void WaveformBounds_UseClosestStoredFrameOnEachSide(double ms, double floor, double ceiling)
    {
        const double offset = 42;
        Assert.Equal(floor + offset, FrameGridSnap.SnapBound(ms + offset, Ntsc24, offset, minimum: false));
        Assert.Equal(ceiling + offset, FrameGridSnap.SnapBound(ms + offset, Ntsc24, offset, minimum: true));
    }

    [Theory]
    [InlineData(41.25, 42)]
    [InlineData(83.75, 83)]
    [InlineData(20.8, 0)] // Rounding before choosing a frame would pick frame 1.
    [InlineData(500.25, 500)]
    [InlineData(500.75, 501)]
    public void WaveformPointer_SnapsToAStorableMillisecond(double pointerMs, double expectedMs)
    {
        var stored = FrameGridSnap.Snap(pointerMs, Ntsc24);

        Assert.Equal(expectedMs, stored);
        Assert.True(FrameGridSnap.IsOnFrame(stored, Ntsc24));
    }

    [Theory]
    [InlineData(23.976, 24)]
    [InlineData(29.97, 30)]
    [InlineData(59.94, 60)]
    public void RepeatedRelativeSteps_AdvanceExactly1001MsAndReturn(double rate, int frames)
    {
        const double offset = 20;
        var time = 3603600 + offset;
        for (var i = 0; i < frames; i++)
        {
            time += FrameGridSnap.StepMilliseconds(time, 1, rate, offset);
            Assert.True(FrameGridSnap.IsOnFrame(time, rate, offset));
        }

        Assert.Equal(3604601 + offset, time);
        for (var i = 0; i < frames; i++)
        {
            time += FrameGridSnap.StepMilliseconds(time, -1, rate, offset);
        }

        Assert.Equal(3603600 + offset, time);
    }

    [Fact]
    public void SnapCue_UsesPresentationTimesAndKeepsTheEndOfTheLastFrame()
    {
        List<double> times = [0, 0.067, 0.167, 0.233, 0.333];
        var grid = new Nikse.SubtitleEdit.Logic.Media.VariableFrameGrid(times, 0.02);
        Assert.Equal((87d, 187d), grid.SnapCue(84, 89));
        Assert.Equal((253d, 420d), grid.SnapCue(255, 420));
    }
}
