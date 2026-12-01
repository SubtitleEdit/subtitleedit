using Nikse.SubtitleEdit.Features.Files.ImportPlainText;
using Nikse.SubtitleEdit.Features.Main;

namespace UITests.Features.Files.ImportPlainText;

public class ImportPlainTextAppendTests
{
    [Fact]
    public void ShiftToStart_MovesCalculatedLinesToStartTimeKeepingDurationsAndGaps()
    {
        // Appending a transcript to a half-done subtitle: the calculated lines are timed from
        // zero and must start at the chosen time instead, e.g. 00:59:27,400 (#17333).
        var lines = new List<SubtitleLineViewModel>
        {
            new() { Text = "One", StartTime = TimeSpan.Zero, EndTime = TimeSpan.FromMilliseconds(1500) },
            new() { Text = "Two", StartTime = TimeSpan.FromMilliseconds(1524), EndTime = TimeSpan.FromMilliseconds(3000) },
        };
        var start = new TimeSpan(0, 0, 59, 27, 400);

        ImportPlainTextViewModel.ShiftToStart(lines, start);

        Assert.Equal(start, lines[0].StartTime);
        Assert.Equal(start + TimeSpan.FromMilliseconds(1500), lines[0].EndTime);
        Assert.Equal(start + TimeSpan.FromMilliseconds(1524), lines[1].StartTime);
        Assert.Equal(start + TimeSpan.FromMilliseconds(3000), lines[1].EndTime);
        Assert.Equal(TimeSpan.FromMilliseconds(1476), lines[1].Duration);
    }
}
