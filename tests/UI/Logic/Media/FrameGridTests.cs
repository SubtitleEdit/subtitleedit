using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Logic.Media;

/// <summary>
/// #17149: frame snapping must count from the video's first frame, which sits at the file's start
/// time on the player's timeline - not from 0.
/// </summary>
public class FrameGridTests
{
    private const double FrameDuration = 0.04; // 25 fps

    [Theory]
    [InlineData(24.29, 0.02, 24.30)]
    [InlineData(24.31, 0.02, 24.30)]
    [InlineData(21.42, 0.02, 21.42)]
    [InlineData(21.42, 0.0, 21.44)]
    [InlineData(0.0, 0.02, 0.02)]
    public void Snap_UsesGridStartingAtOffset(double seconds, double offset, double expected)
    {
        Assert.Equal(expected, FrameGrid.Snap(seconds, FrameDuration, offset), 6);
    }

    [Fact]
    public void Snap_WorksInMilliseconds()
    {
        Assert.Equal(24_300, FrameGrid.Snap(24_290, 40, 20), 6);
    }

    [Fact]
    public void Snap_NeverReturnsNegativeTime()
    {
        Assert.True(FrameGrid.Snap(0.0, FrameDuration, 0.0) >= 0);
    }

    [Theory]
    [InlineData(0.02, 0.02)]
    [InlineData(0.0, 0.0)]
    [InlineData(-0.5, 0.0)]
    [InlineData(double.NaN, 0.0)]
    [InlineData(double.PositiveInfinity, 0.0)]
    public void NormalizeOffset_KeepsOnlyPositiveFiniteOffsets(double offset, double expected)
    {
        Assert.Equal(expected, FrameGrid.NormalizeOffset(offset));
    }

    [Theory]
    [InlineData(23.976, 86400)]
    [InlineData(29.97, 108000)]
    [InlineData(59.94, 216000)]
    public void Step_UsesExactRateEvenAnHourIntoVideo(double fps, int frame)
    {
        const double offset = 0.02;
        var duration = 3603.6 / frame;
        Assert.Equal(3603.62, FrameGrid.Snap(3603.62, FrameGrid.DurationSeconds(fps), offset), 9);
        Assert.Equal(3603.62 + duration, FrameGrid.Step(3603.62, 1, fps, offset), 9);
        Assert.Equal(3603.62 - duration, FrameGrid.Step(3603.62, -1, fps, offset), 9);
    }

    [Theory]
    [InlineData(0.500)]
    [InlineData(0.501)]
    public void Step_BothRoundedTimesForFrame12_LeaveThatFrame(double seconds)
    {
        Assert.Equal(13 * 1.001 / 24, FrameGrid.Step(seconds, 1, 23.976, 0), 9);
        Assert.Equal(11 * 1.001 / 24, FrameGrid.Step(seconds, -1, 23.976, 0), 9);
    }

    [Theory]
    [InlineData(1.0, 1, 1.02)]
    [InlineData(1.0, -1, 0.98)]
    [InlineData(1.02, 3, 1.14)]
    [InlineData(1.02, -2, 0.94)]
    [InlineData(0.02, -1, 0.02)]
    [InlineData(0, 1, 0.02)]
    public void Step_UsesVideoStartAndDirection(double seconds, int steps, double expected)
    {
        Assert.Equal(expected, FrameGrid.Step(seconds, steps, 25, 0.02), 9);
    }

    [Fact]
    public void Step_SmpteTiming_UsesWholeNumberClock()
    {
        var settings = Configuration.Settings.General;
        var oldSmpte = settings.CurrentVideoIsSmpte;
        try
        {
            settings.CurrentVideoIsSmpte = true;
            Assert.Equal(3600.02 + 1.0 / 24, FrameGrid.Step(3600.02, 1, 23.976, 0.02), 9);
        }
        finally
        {
            settings.CurrentVideoIsSmpte = oldSmpte;
        }
    }
}
