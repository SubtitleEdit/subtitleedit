using Nikse.SubtitleEdit.Features.Main;

namespace UITests.Features.Main;

public class SubtitleRowOrderTests
{
    private static SubtitleLineViewModel Row(int seconds, bool reference = false) =>
        new() { StartTime = TimeSpan.FromSeconds(seconds), IsReferenceOnly = reference };

    [Fact]
    public void PreviousMatchesStableTimeOrderOnUnsortedGrid()
    {
        SubtitleLineViewModel[] rows = [Row(4), Row(2), Row(6), Row(4), Row(1), Row(2)];
        Assert.Null(MainViewModel.FindPreviousSubtitle(rows, double.NaN));
        Assert.Null(MainViewModel.FindPreviousSubtitle(rows, 0));
        Assert.Same(rows[4], MainViewModel.FindPreviousSubtitle(rows, 1));
        Assert.Same(rows[5], MainViewModel.FindPreviousSubtitle(rows, 3.5));
        Assert.Same(rows[0], MainViewModel.FindPreviousSubtitle(rows, 3.99));
        Assert.Same(rows[0], MainViewModel.FindPreviousSubtitle(rows, 5));
        Assert.Same(rows[3], MainViewModel.FindPreviousSubtitle(rows, 5.01));
        Assert.Same(rows[3], MainViewModel.FindPreviousSubtitle(rows, 6));
    }

    [Fact]
    public void ReferenceOrderRequiresWorkingRowsFirstAtEqualTimes()
    {
        Assert.True(MainViewModel.IsInReferenceOrder([Row(1), Row(1, true), Row(1, true), Row(2)]));
        Assert.False(MainViewModel.IsInReferenceOrder([Row(1, true), Row(1)]));
        Assert.False(MainViewModel.IsInReferenceOrder([Row(2), Row(1, true)]));
        Assert.False(MainViewModel.IsInReferenceOrder([Row(2, true), Row(1, true)]));
    }
}
