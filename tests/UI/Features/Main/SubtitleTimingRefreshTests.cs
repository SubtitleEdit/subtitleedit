using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Settings;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System.Collections.ObjectModel;

namespace UITests.Features.Main;

public class SubtitleTimingRefreshTests
{
    private static ObservableCollection<SubtitleLineViewModel> Rows(int count) =>
        new(Enumerable.Range(1, count).Select(i => new SubtitleLineViewModel
        {
            Number = i,
            StartTime = TimeSpan.FromSeconds(i),
            EndTime = TimeSpan.FromSeconds(i + 0.8),
        }));

    private static void AssertGaps(IList<SubtitleLineViewModel> rows)
    {
        if (rows.Count == 0) return;
        Assert.Equal(double.MaxValue, rows[0].PreviousGap);
        for (var i = 1; i < rows.Count; i++)
        {
            var gap = rows[i].StartTime.TotalMilliseconds - rows[i - 1].EndTime.TotalMilliseconds;
            Assert.Equal(gap, rows[i - 1].Gap);
            Assert.Equal(gap, rows[i].PreviousGap);
        }

        Assert.Equal(double.MaxValue, rows[^1].Gap);
    }

    [AvaloniaFact]
    public void MainWindow_TracksEditsMovesAndReset()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        using var provider = services.BuildServiceProvider();
        var vm = provider.GetRequiredService<MainViewModel>();
        var rows = vm.Subtitles;
        rows.Clear();
        foreach (var row in Rows(160)) rows.Add(row);
        vm.UpdateGaps();
        AssertGaps(rows);

        rows[63].EndTime += TimeSpan.FromMilliseconds(350);
        rows[64].StartTime -= TimeSpan.FromMilliseconds(123);
        rows[^1].StartTime += TimeSpan.FromMilliseconds(22);
        vm.UpdateGaps();
        AssertGaps(rows);
        rows.Move(0, 100);
        vm.UpdateGaps();
        AssertGaps(rows);
        rows[100].EndTime += TimeSpan.FromSeconds(1);
        vm.UpdateGaps();
        AssertGaps(rows);

        rows.Clear();
        vm.UpdateGaps();
        rows.Add(Rows(1)[0]);
        vm.UpdateGaps();
        AssertGaps(rows);
    }

    [AvaloniaFact]
    public void Mark_NewTailBeforeCollectionInvalidation_RebuildsUndersizedBitmap()
    {
        var rows = Rows(64);
        var tracker = new SubtitleTimingRefresh();
        void Refresh() => tracker.Refresh(rows, null, false, false, null);
        Refresh();

        // Simulate an edit arriving before the collection change handler.
        var tail = Rows(65)[^1];
        rows.Add(tail);
        tracker.Mark(rows, tail);
        Refresh();
        AssertGaps(rows);

        tail.StartTime -= TimeSpan.FromMilliseconds(300);
        tracker.Mark(rows, tail);
        Refresh();
        AssertGaps(rows);
    }

    [AvaloniaFact]
    public void InterleavedReferences_KeepWorkingAndReferenceEditsSparseAfterMoves()
    {
        var rows = Rows(160);
        var working = rows[100];
        var reference = new SubtitleLineViewModel { IsReferenceOnly = true };
        rows.Insert(20, reference);
        rows.Insert(64, new SubtitleLineViewModel { IsReferenceOnly = true });
        var tracker = new SubtitleTimingRefresh();
        void Refresh() => tracker.Refresh(rows, null, false, false, null);
        Refresh();

        void Edit(SubtitleLineViewModel row)
        {
            var gap = rows[3].Gap;
            rows[3].Gap = -123; // A full refresh would overwrite this unrelated gap.
            row.SetTimes(row.StartTime + TimeSpan.FromMilliseconds(30), row.EndTime + TimeSpan.FromMilliseconds(45));
            tracker.Mark(rows, row);
            Refresh();
            Assert.Equal(-123, rows[3].Gap);
            rows[3].Gap = gap;
            AssertGaps(rows);
        }

        Edit(working);
        Edit(reference);
        rows.Move(20, 140);
        tracker.Invalidate();
        Refresh();
        Edit(working);
        Edit(reference);
    }

    [AvaloniaFact]
    public void SparseUpdates_CoalesceEditsAcrossWordsAndLeaveUnrelatedRowsAlone()
    {
        var rows = Rows(193);
        var tracker = new SubtitleTimingRefresh();
        void Refresh() => tracker.Refresh(rows, null, false, false, null);
        Refresh();
        rows[90].Gap = -123; // sentinel for a redundant full pass
        Refresh();
        foreach (var i in new[] { 0, 63, 64, 127, 128, 192 })
        {
            for (var edit = 0; edit < 40; edit++)
            {
                rows[i].SetTimes(rows[i].StartTime - TimeSpan.FromMilliseconds(1),
                    rows[i].EndTime + TimeSpan.FromMilliseconds(9));
                tracker.Mark(rows, rows[i]);
            }
        }

        Refresh();
        Assert.Equal(-123, rows[90].Gap);
        tracker.Mark(rows, rows[90]);
        Refresh();
        AssertGaps(rows);
    }

    [AvaloniaFact]
    public void SweepAndSparseOffsets_MatchBinarySearchWithOverlapsTiesAndReversals()
    {
        var rows = Rows(200);
        var cuts = Enumerable.Range(0, 80).Select(i => (double)(i / 2)).ToList();
        var tracker = new SubtitleTimingRefresh();
        var random = new Random(41);
        var general = Configuration.Settings.General;
        var profile = Configuration.Settings.BeautifyTimeCodes.Profile;
        var oldRate = general.CurrentFrameRate;
        try
        {
            general.CurrentFrameRate = 25;
            Configuration.Settings.BeautifyTimeCodes.Profile = new BeautifyTimeCodesSettings.BeautifyTimeCodesProfile
            {
                InCuesGap = 2, InCuesLeftGreenZone = 0, InCuesLeftRedZone = 7,
                InCuesRightRedZone = 0, InCuesRightGreenZone = 32,
                OutCuesGap = 3, OutCuesLeftGreenZone = 9, OutCuesLeftRedZone = 0,
                OutCuesRightRedZone = 6, OutCuesRightGreenZone = 0,
            };
            for (var round = 0; round < 20; round++)
            {
                var count = round % 2 == 0 ? rows.Count : 4;
                for (var i = 0; i < count; i++)
                {
                    var row = rows[count == rows.Count ? i : random.Next(rows.Count)];
                    var start = TimeSpan.FromMilliseconds(random.Next(-5, 85) * 500);
                    row.SetTimes(start, start + TimeSpan.FromMilliseconds(random.Next(4000)));
                    tracker.Mark(rows, row);
                }

                tracker.Refresh(rows, cuts, true, true, null);
                AssertGaps(rows);
                foreach (var row in rows)
                {
                    var input = ShotChangesHelper.TryGetShotChangeOffset(cuts, row.StartTime.TotalMilliseconds,
                        25, 32, out var inMs, out var inFrames);
                    var output = ShotChangesHelper.TryGetShotChangeOffset(cuts, row.EndTime.TotalMilliseconds,
                        25, 25, out var outMs, out var outFrames);
                    var inWarning = input && ShotChangesHelper.IsCueInShotChangeZone(inFrames, 2, 0, 7, 0, 32);
                    var outWarning = output && ShotChangesHelper.IsCueInShotChangeZone(outFrames, -3, 9, 0, 6, 0);
                    // An identical offset (including frames) and warning raises no changes.
                    var before = (row.ShotInDisplay, row.ShotOutDisplay);
                    string? changed = null;
                    row.PropertyChanged += Record;
                    row.SetShotChangeOffsets(input ? inMs : double.NaN, inFrames, inWarning,
                        output ? outMs : double.NaN, outFrames, outWarning);
                    row.PropertyChanged -= Record;
                    Assert.True(changed == null,
                        $"Round {round}, row {row.Number}, {changed}: {before} vs {(row.ShotInDisplay, row.ShotOutDisplay)}");
                    void Record(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => changed ??= args.PropertyName;
                }
            }
        }
        finally
        {
            general.CurrentFrameRate = oldRate;
            Configuration.Settings.BeautifyTimeCodes.Profile = profile;
        }
    }

    [AvaloniaFact]
    public void SettingsCutAndLayerChanges_RefreshWithoutTimingEdits()
    {
        using var scope = new SettingsScope("General.UseFrameMode");
        Se.Settings.General.UseFrameMode = false;
        var rows = Rows(128);
        var tracker = new SubtitleTimingRefresh();
        List<double> cuts = [1.5];
        HashSet<int> layers = [1];
        tracker.Refresh(rows, cuts, true, true, layers);
        Assert.Equal("-500", rows[0].ShotInDisplay);
        Assert.Equal("+300", rows[0].ShotOutDisplay);
        Assert.True(rows[0].IsHidden);
        rows[0].Layer = 1;
        tracker.Mark(rows, rows[0]);
        tracker.Refresh(rows, cuts, true, true, layers);
        Assert.False(rows[0].IsHidden);
        tracker.Refresh(rows, [1.25], true, true, layers);
        Assert.Equal("-250", rows[0].ShotInDisplay);
        tracker.Refresh(rows, cuts, false, true, null);
        Assert.Empty(rows[0].ShotInDisplay);
        Assert.False(rows[1].IsHidden);
        tracker.Refresh(rows, null, false, true, null);
        Assert.Empty(rows[0].ShotOutDisplay);

        // A gaps-only refresh still needs to clear the last active layer filter.
        tracker.Refresh(rows, null, false, false, layers);
        Assert.True(rows[1].IsHidden);
        tracker.Refresh(rows, null, false, false, null);
        Assert.False(rows[1].IsHidden);
    }

    [AvaloniaFact]
    public void MutableProfileAndFrameRate_InvalidateCachedOffsets()
    {
        using var scope = new SettingsScope("General.CurrentFrameRate", "General.UseFrameMode");
        Se.Settings.General.UseFrameMode = true;
        var settings = Configuration.Settings;
        settings.General.CurrentFrameRate = 25;
        var profile = settings.BeautifyTimeCodes.Profile;
        var oldZone = profile.InCuesLeftGreenZone;
        var rows = Rows(1);
        List<double> cuts = [2.4];
        var tracker = new SubtitleTimingRefresh();
        void Refresh() => tracker.Refresh(rows, cuts, true, false, null);
        try
        {
            profile.InCuesLeftGreenZone = 40;
            Refresh();
            Assert.Equal("-35", rows[0].ShotInDisplay);
            profile.InCuesLeftGreenZone = 50;
            settings.General.CurrentFrameRate = 30;
            Refresh();
            Assert.Equal("-42", rows[0].ShotInDisplay);
            profile.InCuesLeftGreenZone = 10;
            Refresh();
            Assert.Empty(rows[0].ShotInDisplay);
        }
        finally
        {
            profile.InCuesLeftGreenZone = oldZone;
        }
    }

    [AvaloniaFact]
    public void EditDuringRefresh_IsAppliedOnNextTick()
    {
        var rows = Rows(130);
        var tracker = new SubtitleTimingRefresh();
        void Refresh() => tracker.Refresh(rows, null, false, false, null);
        Refresh();
        rows[^1].PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SubtitleLineViewModel.PreviousGap))
            {
                rows[0].EndTime += TimeSpan.FromSeconds(1);
                tracker.Mark(rows, rows[0]);
            }
        };
        rows[^1].StartTime += TimeSpan.FromMilliseconds(10);
        tracker.Mark(rows, rows[^1]);
        Refresh();
        Refresh();
        AssertGaps(rows);
    }
}
