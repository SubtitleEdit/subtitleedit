using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Sync.PointSyncViaOther;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Sync.PointSyncViaOther;

/// <summary>
/// Selecting a line in either grid scrolls the opposite grid to the matching line, without
/// changing that grid's selection - left to right (#12529) and right to left (#17536).
/// </summary>
public class PointSyncViaOtherMatchScrollTests
{
    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private static SubtitleLineViewModel Line(double startMs) => new()
    {
        Text = "Hello",
        StartTime = TimeSpan.FromMilliseconds(startMs),
        EndTime = TimeSpan.FromMilliseconds(startMs + 1000),
    };

    // Left: 10, 20, 30, 40 s. Right: the same lines 5 s later.
    private static PointSyncViaOtherViewModel MakeViewModel(int selectedIndex = 0)
    {
        var vm = new PointSyncViaOtherViewModel(new FileHelper(), new WindowService(new NullServiceProvider()));
        vm.Initialize(new List<SubtitleLineViewModel> { Line(10_000), Line(20_000), Line(30_000), Line(40_000) },
            selectedIndex, string.Empty, string.Empty, VideoPreviewSubtitleContext.Default);
        vm.Othersubtitles.Add(Line(15_000));
        vm.Othersubtitles.Add(Line(25_000));
        vm.Othersubtitles.Add(Line(35_000));
        vm.Othersubtitles.Add(Line(45_000));
        return vm;
    }

    [Fact]
    public void SelectingOtherLine_WithoutSyncPoints_ScrollsLeftToClosestStartTime()
    {
        var vm = MakeViewModel();
        SubtitleLineViewModel? scrolledTo = null;
        vm.ScrollLeftToLine = line => scrolledTo = line;
        var leftSelection = vm.SelectedSubtitle;

        vm.SelectedOtherSubtitle = vm.Othersubtitles[2]; // 35 s ties 30 s and 40 s; first wins (30 s)

        Assert.Same(vm.Subtitles[2], scrolledTo);
        Assert.Same(leftSelection, vm.SelectedSubtitle);
    }

    [Fact]
    public void SelectingOtherLine_UsesNearestSyncPointOffset()
    {
        var vm = MakeViewModel();
        vm.SelectedSubtitle = vm.Subtitles[0];
        vm.SelectedOtherSubtitle = vm.Othersubtitles[0];
        vm.SetSyncPointCommand.Execute(null); // right is 5 s ahead

        SubtitleLineViewModel? scrolledTo = null;
        vm.ScrollLeftToLine = line => scrolledTo = line;

        // 25 s - 5 s offset = 20 s; without the offset it would tie between 20 s and 30 s.
        vm.SelectedOtherSubtitle = vm.Othersubtitles[1];
        Assert.Same(vm.Subtitles[1], scrolledTo);

        vm.SelectedOtherSubtitle = vm.Othersubtitles[3]; // 45 s - 5 s = 40 s
        Assert.Same(vm.Subtitles[3], scrolledTo);
    }

    [Fact]
    public void SelectingOtherLine_AfterApply_MatchesOriginalLeftTimes()
    {
        var vm = MakeViewModel();
        vm.SelectedSubtitle = vm.Subtitles[0];
        vm.SelectedOtherSubtitle = vm.Othersubtitles[0];
        vm.SetSyncPointCommand.Execute(null);

        // "Apply" previews the shifted times in the left grid; matching must still use the
        // original times the sync points were made from (#12942).
        foreach (var line in vm.Subtitles)
        {
            line.StartTime += TimeSpan.FromSeconds(5);
        }

        SubtitleLineViewModel? scrolledTo = null;
        vm.ScrollLeftToLine = line => scrolledTo = line;

        vm.SelectedOtherSubtitle = vm.Othersubtitles[2]; // 35 s - 5 s = original 30 s
        Assert.Same(vm.Subtitles[2], scrolledTo);
    }

    [Fact]
    public void SelectingLeftLine_ScrollsOtherWithoutChangingItsSelection()
    {
        var vm = MakeViewModel();
        vm.SelectedOtherSubtitle = vm.Othersubtitles[0];
        SubtitleLineViewModel? scrolledTo = null;
        vm.ScrollOtherToLine = line => scrolledTo = line;
        SubtitleLineViewModel? leftScrolledTo = null;
        vm.ScrollLeftToLine = line => leftScrolledTo = line;

        vm.SelectedSubtitle = vm.Subtitles[3]; // 40 s -> other 35 s or 45 s; first wins (35 s)

        Assert.Same(vm.Othersubtitles[2], scrolledTo);
        Assert.Same(vm.Othersubtitles[0], vm.SelectedOtherSubtitle);
        Assert.Null(leftScrolledTo); // no ping-pong back into the left grid
    }
}
