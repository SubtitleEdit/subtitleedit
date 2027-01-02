using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.UndoRedo;
using System.Reflection;

namespace UITests.Features.Main;

/// <summary>
/// SE 4 semantics of the video offset: the rows hold video-relative time codes, the grid shows
/// and a save writes "time code + offset". "Keep existing time codes" decides whether an offset
/// change moves the file (unchecked: the rows stay, the file gets the offset - a modification) or
/// the rows (checked: the file stays as it is - not a modification). A file reopened from the
/// recent list, whose time codes carry the remembered offset, gets it taken off the rows again.
/// </summary>
public class VideoOffsetSaveTests : IDisposable
{
    private readonly List<Window> _windows = new();
    private readonly string _tempDirectory;

    public VideoOffsetSaveTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "SubtitleEdit.UITests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        Se.Settings.General.CurrentVideoOffsetInMs = 0;
    }

    public void Dispose()
    {
        // Global setting - never leave an offset behind for the next test.
        Se.Settings.General.CurrentVideoOffsetInMs = 0;

        foreach (var window in _windows)
        {
            window.Close();
        }

        _windows.Clear();

        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private (Window Window, MainViewModel Vm) ShowEmptyMainWindow()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var window = new Window { Width = 1400, Height = 900 };
        _windows.Add(window);
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var vm = (MainViewModel)view.DataContext!;
        window.SuppressSaveChangesPromptOnClose(vm);
        return (window, vm);
    }

    private string WriteSrt(string name, string firstStart, string firstEnd)
    {
        var fileName = Path.Combine(_tempDirectory, name);
        File.WriteAllText(fileName,
            "1" + Environment.NewLine +
            firstStart + " --> " + firstEnd + Environment.NewLine +
            "Line one" + Environment.NewLine +
            Environment.NewLine +
            "2" + Environment.NewLine +
            "09:59:59,000 --> 10:00:00,000" + Environment.NewLine +
            "Line two" + Environment.NewLine);
        return fileName;
    }

    private async Task<(MainViewModel Vm, string FileName)> OpenAsync(string firstStart, string firstEnd)
    {
        var (window, vm) = ShowEmptyMainWindow();
        var fileName = WriteSrt("offset.srt", firstStart, firstEnd);
        await vm.SubtitleOpen(fileName, skipLoadVideo: true);
        for (var pump = 0; pump < 5; pump++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }

        Assert.Equal(2, vm.Subtitles.Count);
        Assert.False(vm.HasChanges());
        return (vm, fileName);
    }

    [AvaloniaFact]
    public async Task AutoSave_RejectsOversizeSccAndResumesAfterCorrection()
    {
        var (vm, fileName) = await OpenAsync("00:00:01,000", "00:00:03,000");
        var before = File.ReadAllBytes(fileName);
        vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f is Nikse.SubtitleEdit.Core.SubtitleFormats.ScenaristClosedCaptions);
        typeof(MainViewModel).GetField("_lastOpenSaveFormat", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(vm, vm.SelectedSubtitleFormat);
        Task<bool> AutoSave() => (Task<bool>)typeof(MainViewModel)
            .GetMethod("SaveSubtitle", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(vm, new object[] { true })!;

        vm.Subtitles[1].Text = new string('a', 33);
        Assert.False(await AutoSave());
        Assert.Equal(before, File.ReadAllBytes(fileName));
        Assert.True(vm.HasChanges());
        Assert.Contains("#2", vm.AutoSaveWarning);
        vm.ReviewAutoSaveWarningCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(vm.Subtitles[1], vm.SelectedSubtitle);

        vm.Subtitles[1].Text = "Corrected";
        Assert.True(await AutoSave());
        Assert.False(vm.HasChanges());
        Assert.NotEqual(before, File.ReadAllBytes(fileName));
    }

    [AvaloniaFact]
    public async Task EditDuringSave_RemainsDirtyUntilNextSave()
    {
        var (vm, fileName) = await OpenAsync("00:00:01,000", "00:00:03,000");
        vm.Subtitles[0].Text = "Saved version";
        var save = vm.CommandFileSaveCommand.ExecuteAsync(null);
        vm.Subtitles[0].Text = "New edit";
        await save;

        Assert.Contains("Saved version", File.ReadAllText(fileName));
        Assert.True(vm.HasChanges());

        await vm.CommandFileSaveCommand.ExecuteAsync(null);
        Assert.Contains("New edit", File.ReadAllText(fileName));
        Assert.False(vm.HasChanges());
    }

    private static void Invoke(MainViewModel vm, string method, params object[] args)
    {
        typeof(MainViewModel)
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(vm, args);
    }

    private static void ApplyOffset(MainViewModel vm, TimeSpan offset, bool keepTimeCodes) =>
        Invoke(vm, "ApplyVideoOffset", offset, false, keepTimeCodes);

    private static void ResetOffset(MainViewModel vm, bool keepTimeCodes) =>
        Invoke(vm, "ResetVideoOffset", keepTimeCodes);

    private static void SetLoading(MainViewModel vm, bool value) =>
        typeof(MainViewModel)
            .GetField("_loading", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(vm, value);

    private static RecentFile? RecentEntryFor(string fileName) =>
        Se.Settings.File.RecentFiles.FirstOrDefault(r => r.SubtitleFileName == fileName);

    private static TimeSpan FirstRowStart(MainViewModel vm) => vm.Subtitles[0].StartTime;

    private static double FirstSavedStartMs(MainViewModel vm) => vm.GetSaveSubtitle().Paragraphs[0].StartTime.TotalMilliseconds;

    private static readonly TimeSpan OneHour = TimeSpan.FromHours(1);
    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

    [AvaloniaFact]
    public async Task AddingAnOffset_KeepsTheRowsAndMovesTheFile()
    {
        // A video-relative file that should carry the burned-in time code: the subtitles keep
        // matching the video (rows unchanged), the file gets the offset, and that is a change.
        var (vm, _) = await OpenAsync("00:00:01,000", "00:00:02,000");

        ApplyOffset(vm, OneHour, keepTimeCodes: false);

        Assert.Equal(OneSecond, FirstRowStart(vm));
        Assert.Equal((OneHour + OneSecond).TotalMilliseconds, FirstSavedStartMs(vm));
        Assert.True(vm.HasChanges());
    }

    [AvaloniaFact]
    public async Task KeepingExistingTimeCodes_MovesTheRowsAndLeavesTheFileAlone()
    {
        // A file that already starts at 01:00:01 (#11637): lining the video up must not touch
        // what gets saved, so the rows move the other way and nothing is modified.
        var (vm, _) = await OpenAsync("01:00:01,000", "01:00:02,000");

        ApplyOffset(vm, OneHour, keepTimeCodes: true);

        Assert.Equal(OneSecond, FirstRowStart(vm));
        Assert.Equal((OneHour + OneSecond).TotalMilliseconds, FirstSavedStartMs(vm));
        Assert.False(vm.HasChanges());

        // Reset with the box still checked: the file is still what it was.
        ResetOffset(vm, keepTimeCodes: true);

        Assert.Equal(OneHour + OneSecond, FirstRowStart(vm));
        Assert.Equal((OneHour + OneSecond).TotalMilliseconds, FirstSavedStartMs(vm));
        Assert.False(vm.HasChanges());
    }

    [AvaloniaFact]
    public async Task ResetWithoutKeepingTimeCodes_TakesTheOffsetOutOfTheFileAgain()
    {
        var (vm, _) = await OpenAsync("00:00:01,000", "00:00:02,000");
        ApplyOffset(vm, OneHour, keepTimeCodes: false);
        Assert.True(vm.HasChanges());

        ResetOffset(vm, keepTimeCodes: false);

        Assert.Equal(OneSecond, FirstRowStart(vm));
        Assert.Equal(OneSecond.TotalMilliseconds, FirstSavedStartMs(vm));
        Assert.False(vm.HasChanges());
    }

    // One undo change-detection tick, as UndoRedoManager.CheckForChanges runs it: a state the
    // undo list already holds is left alone, anything else goes to OnChangeDetected first - which
    // in frame mode snaps the lines re-timed since the last recorded step.
    private static void RunChangeDetectionTick(MainViewModel vm)
    {
        var manager = (IUndoRedoManager)typeof(MainViewModel)
            .GetField("_undoRedoManager", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(vm)!;
        var hash = vm.GetUndoRedoHash();
        if (manager.UndoList.Any(item => item.Hash == hash))
        {
            return;
        }

        ((IUndoRedoClient)vm).OnChangeDetected(manager.UndoList.LastOrDefault());
    }

    private static SettingsScope FrameModeAt25Fps()
    {
        var scope = new SettingsScope("General.UseFrameMode", "General.CurrentFrameRate");
        Se.Settings.General.UseFrameMode = true;
        Se.Settings.General.CurrentFrameRate = 25;
        Configuration.Settings.General.CurrentFrameRate = 25;
        return scope;
    }

    [AvaloniaFact]
    public async Task FrameMode_KeepingExistingTimeCodes_WithAnOffsetOffTheFrameGrid_LeavesTheFileAlone()
    {
        // #17552: "relative to current video position" makes an offset that is almost never a
        // whole number of frames. The rows moved by it, and frame mode snapped every one of them
        // to frames on the next detection tick - so the saved time codes moved (5000 -> 5002 ms)
        // and the file showed as modified with "Keep existing time codes" on.
        using var _ = FrameModeAt25Fps();
        var (vm, _) = await OpenAsync("00:00:05,000", "00:00:07,000");
        var before = vm.GetSaveSubtitle().Paragraphs.Select(p => (p.StartTime.TotalMilliseconds, p.EndTime.TotalMilliseconds)).ToList();

        ApplyOffset(vm, TimeSpan.FromMilliseconds(-7123), keepTimeCodes: true);
        RunChangeDetectionTick(vm);

        var after = vm.GetSaveSubtitle().Paragraphs.Select(p => (p.StartTime.TotalMilliseconds, p.EndTime.TotalMilliseconds)).ToList();
        Assert.Equal(before, after);
        Assert.False(vm.HasChanges());
    }

    [AvaloniaFact]
    public async Task FrameMode_ARetimedLine_SnapsToTheFramesTheGridShows()
    {
        // The rows are video-relative; the grid shows, and a save writes, "time + offset". With
        // an offset off the frame grid, snapping the row time itself put the line between the
        // frames the user sees.
        using var _ = FrameModeAt25Fps();
        var (vm, _) = await OpenAsync("00:00:05,000", "00:00:07,000");
        ApplyOffset(vm, TimeSpan.FromMilliseconds(7123), keepTimeCodes: false);

        vm.Subtitles[0].SetTimes(TimeSpan.FromMilliseconds(3000), TimeSpan.FromMilliseconds(4000));
        RunChangeDetectionTick(vm);

        var saved = vm.GetSaveSubtitle().Paragraphs[0];
        Assert.Equal(TimeSpan.FromMilliseconds(saved.StartTime.TotalMilliseconds), FrameModeTimeSnapper.Snap(TimeSpan.FromMilliseconds(saved.StartTime.TotalMilliseconds)));
        Assert.Equal(TimeSpan.FromMilliseconds(saved.EndTime.TotalMilliseconds), FrameModeTimeSnapper.Snap(TimeSpan.FromMilliseconds(saved.EndTime.TotalMilliseconds)));
    }

    [AvaloniaFact]
    public async Task ApplyingTwice_IsAgainstTheOffsetInForce()
    {
        var (vm, _) = await OpenAsync("00:00:01,000", "00:00:02,000");

        ApplyOffset(vm, OneHour, keepTimeCodes: false);
        ApplyOffset(vm, TimeSpan.FromHours(10), keepTimeCodes: false);

        Assert.Equal(OneSecond, FirstRowStart(vm));
        Assert.Equal((TimeSpan.FromHours(10) + OneSecond).TotalMilliseconds, FirstSavedStartMs(vm));
    }

    [AvaloniaFact]
    public async Task Save_WritesTheOffsetIntoTheFile()
    {
        var (vm, fileName) = await OpenAsync("00:00:01,000", "00:00:02,000");
        ApplyOffset(vm, OneHour, keepTimeCodes: false);

        var saved = await (Task<bool>)typeof(MainViewModel)
            .GetMethod("SaveSubtitle", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(vm, new object[] { false })!;

        Assert.True(saved);
        Assert.Contains("01:00:01,000 --> 01:00:02,000", await File.ReadAllTextAsync(fileName));
        Assert.Equal(OneSecond, FirstRowStart(vm)); // the rows are not shifted by saving
        Assert.False(vm.HasChanges());
    }

    [AvaloniaFact]
    public async Task SmpteSubRipSaveScalesOnlyTheFileAndDoesNotAffectFrameExports()
    {
        var (vm, fileName) = await OpenAsync("01:00:00,000", "01:00:02,000");
        var settings = Configuration.Settings.General;
        var oldRate = settings.CurrentFrameRate;
        try
        {
            settings.CurrentFrameRate = 29.97;
            vm.IsSmpteTimingEnabled = true;
            var saved = await (Task<bool>)typeof(MainViewModel)
                .GetMethod("SaveSubtitle", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(vm, new object[] { false })!;

            Assert.True(saved);
            Assert.Contains("01:00:03,600 --> 01:00:05,602", await File.ReadAllTextAsync(fileName));
            Assert.Equal(OneHour, FirstRowStart(vm));
            Assert.Equal(3600000, vm.GetExportSubtitle().Paragraphs[0].StartTime.TotalMilliseconds);
            Assert.False(vm.HasChanges());
        }
        finally
        {
            vm.IsSmpteTimingEnabled = false;
            settings.CurrentFrameRate = oldRate;
        }
    }

    [AvaloniaTheory]
    [InlineData("media.vtt", "WEBVTT\n\n", "01:00:03.600 --> 01:00:05.602")]
    [InlineData("media.srt", "1\n", "01:00:03,600 --> 01:00:05,602")]
    public async Task ReopeningMediaTimeWithSmpteTiming_DoesNotStretchAgainOnSave(string name, string header, string timing)
    {
        var (_, vm) = ShowEmptyMainWindow();
        var fileName = Path.Combine(_tempDirectory, name);
        File.WriteAllText(fileName, $"{header}{timing}\nTest\n");
        await vm.SubtitleOpen(fileName, skipLoadVideo: true);
        var settings = Configuration.Settings.General;
        var oldRate = settings.CurrentFrameRate;
        try
        {
            settings.CurrentFrameRate = 29.97;
            vm.IsSmpteTimingEnabled = true;
            Invoke(vm, "SetRecentFileProperties", new RecentFile
            {
                SubtitleFileName = fileName,
                VideoIsSmpte = true,
                VideoOffsetInMs = 1000,
            });

            Assert.Equal(OneHour - OneSecond, FirstRowStart(vm));
            Assert.Contains(timing, vm.GetSaveSubtitle().ToText(vm.SelectedSubtitleFormat));
            Assert.False(vm.HasChanges());
        }
        finally
        {
            vm.IsSmpteTimingEnabled = false;
            settings.CurrentFrameRate = oldRate;
        }
    }

    [AvaloniaFact]
    public async Task ReopeningWithARememberedOffset_TakesItOffTheRowsAndStaysClean()
    {
        // The file on disk carries the offset (it was saved with it); the remembered offset
        // splits it back into video-relative rows plus offset, without looking modified.
        var (vm, fileName) = await OpenAsync("01:00:01,000", "01:00:02,000");

        Invoke(vm, "SetRecentFileProperties", new RecentFile
        {
            SubtitleFileName = fileName,
            VideoOffsetInMs = (long)OneHour.TotalMilliseconds,
        });

        Assert.Equal(OneSecond, FirstRowStart(vm));
        Assert.Equal((OneHour + OneSecond).TotalMilliseconds, FirstSavedStartMs(vm));
        Assert.False(vm.HasChanges());
    }

    [AvaloniaFact]
    public async Task ReopeningWithARememberedOffset_WritesTheOffsetBackToTheRecentFile()
    {
        // The open that precedes the restore zeroes the offset (ResetSubtitle) and then persists
        // the recent entry twice while it is still zero - when the video opens and at the end of
        // SubtitleOpen. So by the time the offset is restored, the remembered value is already
        // gone from disk; the restore has to write it back or it survives only in memory.
        var (vm, fileName) = await OpenAsync("01:00:01,000", "01:00:02,000");
        SetLoading(vm, false);

        // What the open leaves behind: the entry, with the offset still zeroed.
        Invoke(vm, "AddToRecentFiles", false, (int?)0);
        Assert.Equal(0, RecentEntryFor(fileName)!.VideoOffsetInMs);

        Invoke(vm, "SetRecentFileProperties", new RecentFile
        {
            SubtitleFileName = fileName,
            SelectedLine = 1,
            VideoOffsetInMs = (long)OneHour.TotalMilliseconds,
        });

        var entry = RecentEntryFor(fileName);
        Assert.NotNull(entry);
        Assert.Equal((long)OneHour.TotalMilliseconds, entry!.VideoOffsetInMs);

        // The restored line is passed explicitly - the selection is applied through a dispatcher
        // post, so reading it back off the view model could persist 0 instead.
        Assert.Equal(1, entry.SelectedLine);
    }
}
