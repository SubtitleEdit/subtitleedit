using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Logic.Media;

public class VariableFrameGridTests
{
    private readonly VariableFrameGrid _grid = new([0, 0.0417, 0.125125, 0.1665, 0.2], 0.02);

    [Theory]
    [InlineData(0, -1, 0)]
    [InlineData(1, 1, 1)]
    [InlineData(0.1, 0, 0.1)]
    [InlineData(0, 1, 0.02)]
    [InlineData(0.02, -1, 0.02)]
    [InlineData(0.1, 1, 0.145125)]
    [InlineData(0.1, -1, 0.0617)]
    [InlineData(0.1, 2, 0.1865)]
    [InlineData(0.186, 1, 0.22)]
    [InlineData(0.187, -1, 0.145125)]
    [InlineData(0.22, 1, 0.22)]
    [InlineData(1, -1, 0.22)]
    public void Step_UsesDirectionalBoundariesAndClamps(double seconds, int steps, double expected)
    {
        Assert.Equal(expected, _grid.Step(seconds, steps), 9);
    }

    [Fact]
    public void DragBounds_RespectHalfMillisecondsAndPreserveGapsOutsideTheVideo()
    {
        Assert.Equal(145, _grid.SnapMilliseconds(165));
        Assert.Equal(186, _grid.SnapMilliseconds(165, minimum: true));
        Assert.Equal(187, _grid.SnapMilliseconds(200, minimum: false));
        Assert.Equal(186, _grid.SnapMilliseconds(186, minimum: true));
        Assert.Equal(187, _grid.SnapMilliseconds(187, minimum: false));
        Assert.Equal(10, _grid.SnapMilliseconds(10, minimum: false));
        Assert.Equal(240, _grid.SnapMilliseconds(240, minimum: true));
    }

    [Fact]
    public void RepeatedSteps_StayOnEachFrameThroughAnHourWithIrregularIntervals()
    {
        var times = Enumerable.Range(0, 100000).Select(i => (i / 2 * 3003L + i % 2 * 1001) / 24000.0).ToList();
        var grid = new VariableFrameGrid(times, 0.02);
        var position = 0.02;
        var ms = 20;
        foreach (var direction in new[] { 1, -1 })
        {
            for (var n = 1; n < times.Count; n++)
            {
                position = grid.Step(position, direction);
                ms += grid.StepMilliseconds(ms, direction);
                var expected = times[direction == 1 ? n : times.Count - 1 - n] + 0.02;
                Assert.Equal(expected, position, 9);
                Assert.InRange(Math.Abs(ms - expected * 1000), 0, 0.500001);
            }
        }
    }

    [Fact]
    public void RenderedBoundaries_MatchSeeksAcrossAnOffsetAndSmpteClock()
    {
        var grid = new VariableFrameGrid([0, 0.1001, 0.25025, 0.3003], 0.1001, true);
        Assert.Equal(0.35, grid.Snap(0.32), 9);
        Assert.Equal(0.35, grid.Step(0.20, 1), 9);
        Assert.Equal(new[] { 200d, 350d }, grid.GridLines(0.15, 0.39, 1).Select(t => Math.Round(t * 1000)));
    }
}
