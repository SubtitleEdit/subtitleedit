using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared;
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

        // Remove this test's recent entries (the a.srt/b.srt files above) so a remembered
        // offset for a deleted temp file cannot leak into a later test or a real session.
        Se.Settings.File.RecentFiles.RemoveAll(r =>
            r.SubtitleFileName != null &&
            r.SubtitleFileName.StartsWith(_tempDirectory, StringComparison.OrdinalIgnoreCase));

        foreach (var window in _windows)
        {
            foreach (var ownedWindow in window.OwnedWindows.ToArray())
            {
                ownedWindow.Close();
            }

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

    private static string? CurrentSubtitleFileName(MainViewModel vm) =>
        (string?)typeof(MainViewModel)
            .GetField("_subtitleFileName", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(vm);

    private static void SetSubtitleFileName(MainViewModel vm, string value) =>
        typeof(MainViewModel)
            .GetField("_subtitleFileName", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(vm, value);

    private static void Pump(Window window, int times = 5)
    {
        for (var pump = 0; pump < times; pump++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    // Bounded wait for a recent-file reopen: the file name is set by the open itself, but the
    // remembered offset is only applied afterwards (SetRecentFileProperties), so waiting for
    // the name alone could read the offset before it landed.
    private static async Task WaitForCurrentFileWithOffsetAsync(MainViewModel vm, string fileName, long expectedOffsetMs)
    {
        for (var i = 0; i < 200 &&
             !(string.Equals(CurrentSubtitleFileName(vm), fileName, StringComparison.OrdinalIgnoreCase) &&
               Se.Settings.General.CurrentVideoOffsetInMs == expectedOffsetMs); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static async Task<MessageBox?> WaitForSaveChangesPromptAsync(Window window)
    {
        for (var i = 0; i < 200; i++)
        {
            var prompt = window.OwnedWindows.OfType<MessageBox>()
                .FirstOrDefault(p => p.Title == Se.Language.General.SaveChangesTitle);
            if (prompt != null)
            {
                return prompt;
            }

            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }

        return null;
    }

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

    [AvaloniaFact]
    public async Task Offset_SurvivesSwitchingFiles_AndIsRestoredOnRecentReopen()
    {
        // #16597: setting a video offset only changed the global setting, so opening another
        // file (ResetSubtitle zeroes it) and reopening the first from the recent list in the
        // same session lost the offset - it was only remembered after a restart, via the
        // recent entry written on save/close.
        var (window, vm) = ShowEmptyMainWindow();
        var fileA = WriteSrt("a.srt", "01:00:01,000", "01:00:02,000");
        await vm.SubtitleOpen(fileA, skipLoadVideo: true);
        for (var pump = 0; pump < 5; pump++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }

        Assert.Equal(2, vm.Subtitles.Count);

        // The open's own recent-file write no-ops while still loading (startup finishes it a
        // second later); mirror that finished-loading state and create the entry as the real
        // open leaves it behind - with the offset still zero.
        SetLoading(vm, false);
        Invoke(vm, "AddToRecentFiles", false, (int?)0);
        Assert.Equal(0, RecentEntryFor(fileA)!.VideoOffsetInMs);

        // The file's time codes already carry the offset; "keep existing time codes" moves the
        // rows to video-relative time and leaves the file (and the dirty state) alone.
        ApplyOffset(vm, OneHour, keepTimeCodes: true);
        Assert.Equal((long)OneHour.TotalMilliseconds, Se.Settings.General.CurrentVideoOffsetInMs);
        Assert.Equal(OneSecond, FirstRowStart(vm));
        Assert.False(vm.HasChanges());

        // Setting the offset must reach this file's recent entry immediately.
        Assert.Equal((long)OneHour.TotalMilliseconds, RecentEntryFor(fileA)!.VideoOffsetInMs);

        // Switch to another file in the same session: ResetSubtitle zeroes the global offset
        // for the new file, but must not lose the first file's remembered offset.
        var fileB = WriteSrt("b.srt", "00:00:05,000", "00:00:06,000");
        await vm.SubtitleOpen(fileB, skipLoadVideo: true);
        for (var pump = 0; pump < 5; pump++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }

        Assert.Equal(fileB, CurrentSubtitleFileName(vm));
        Assert.Equal(0, Se.Settings.General.CurrentVideoOffsetInMs);
        Assert.Equal((long)OneHour.TotalMilliseconds, RecentEntryFor(fileA)!.VideoOffsetInMs);

        // Reopen the first file through the recent-files mechanism (the File > Recent menu).
        var entryA = RecentEntryFor(fileA);
        Assert.NotNull(entryA);
        Invoke(vm, "CommandFileReopen", entryA);
        await WaitForCurrentFileWithOffsetAsync(vm, fileA, (long)OneHour.TotalMilliseconds);

        Assert.Equal(fileA, CurrentSubtitleFileName(vm));
        Assert.Equal((long)OneHour.TotalMilliseconds, Se.Settings.General.CurrentVideoOffsetInMs);
        Assert.Equal(OneSecond, FirstRowStart(vm));
        Assert.Equal((OneHour + OneSecond).TotalMilliseconds, FirstSavedStartMs(vm));
        Assert.False(vm.HasChanges());
        Assert.Equal((long)OneHour.TotalMilliseconds, RecentEntryFor(fileA)!.VideoOffsetInMs);
    }

    [AvaloniaFact]
    public async Task UndoOfSetVideoOffset_PersistsZeroToRecentEntry_AndReopenStaysZero()
    {
        // Undoing a SetVideoOffset restores the global offset (RestoreUndoRedoState) but, before
        // the fix, never wrote it back to the recent entry: the entry kept the stale 1h. A later
        // switch through an import flow - those clear _subtitleFileName before ResetSubtitle, so
        // ResetSubtitle's own persist cannot find the entry either - then resurrected the 1h on
        // reopening this file (#16597 follow-up).
        var (window, vm) = ShowEmptyMainWindow();
        var fileA = WriteSrt("a.srt", "01:00:01,000", "01:00:02,000");
        await vm.SubtitleOpen(fileA, skipLoadVideo: true);
        Pump(window);
        Assert.Equal(2, vm.Subtitles.Count);

        SetLoading(vm, false);
        Invoke(vm, "AddToRecentFiles", false, (int?)0);
        Assert.Equal(0, RecentEntryFor(fileA)!.VideoOffsetInMs);

        // Set the offset through the same UI path the dialog uses, then undo it with the same
        // command other MainViewModel undo tests use.
        ApplyOffset(vm, OneHour, keepTimeCodes: true);
        Assert.Equal((long)OneHour.TotalMilliseconds, Se.Settings.General.CurrentVideoOffsetInMs);
        Assert.Equal((long)OneHour.TotalMilliseconds, RecentEntryFor(fileA)!.VideoOffsetInMs);
        Assert.True(vm.UndoCommand.CanExecute(null));

        vm.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(0, Se.Settings.General.CurrentVideoOffsetInMs);
        Assert.Equal(OneHour + OneSecond, FirstRowStart(vm));
        // The undo must reach the recent entry, not just the global setting.
        Assert.Equal(0, RecentEntryFor(fileA)!.VideoOffsetInMs);

        // Switch away the way the import flows do (they clear _subtitleFileName before
        // ResetSubtitle, so that persist site cannot rescue a stale entry), then reopen A.
        SetSubtitleFileName(vm, string.Empty);
        var fileB = WriteSrt("b.srt", "00:00:05,000", "00:00:06,000");
        await vm.SubtitleOpen(fileB, skipLoadVideo: true);
        Pump(window);

        Assert.Equal(fileB, CurrentSubtitleFileName(vm));
        Assert.Equal(0, Se.Settings.General.CurrentVideoOffsetInMs);
        Assert.Equal(0, RecentEntryFor(fileA)!.VideoOffsetInMs);

        var entryA = RecentEntryFor(fileA);
        Assert.NotNull(entryA);
        Invoke(vm, "CommandFileReopen", entryA);
        await WaitForCurrentFileWithOffsetAsync(vm, fileA, 0);

        Assert.Equal(fileA, CurrentSubtitleFileName(vm));
        Assert.Equal(0, Se.Settings.General.CurrentVideoOffsetInMs);
        Assert.Equal(OneHour + OneSecond, FirstRowStart(vm));
        Assert.Equal((OneHour + OneSecond).TotalMilliseconds, FirstSavedStartMs(vm));
        Assert.Equal(0, RecentEntryFor(fileA)!.VideoOffsetInMs);
    }

    [AvaloniaFact]
    public async Task ResetSubtitle_PersistsOffsetChangedWithoutSetVideoOffset_OnSwitch()
    {
        // Isolates the ResetSubtitle persist site (#16597): the global offset is changed by a
        // direct assignment - simulating an external restore - with SetVideoOffset deliberately
        // untouched, so nothing has written the entry yet. Only ResetSubtitle zeroing the global
        // on the switch to B can carry the value onto A's entry; removing that persist makes
        // this fail (the entry stays 0 and the reopen below applies nothing).
        var (window, vm) = ShowEmptyMainWindow();
        var fileA = WriteSrt("a.srt", "01:00:01,000", "01:00:02,000");
        await vm.SubtitleOpen(fileA, skipLoadVideo: true);
        Pump(window);
        Assert.Equal(2, vm.Subtitles.Count);

        SetLoading(vm, false);
        Invoke(vm, "AddToRecentFiles", false, (int?)0);
        Assert.Equal(0, RecentEntryFor(fileA)!.VideoOffsetInMs);

        Se.Settings.General.CurrentVideoOffsetInMs = (long)OneHour.TotalMilliseconds;
        Assert.Equal(0, RecentEntryFor(fileA)!.VideoOffsetInMs);

        var fileB = WriteSrt("b.srt", "00:00:05,000", "00:00:06,000");
        await vm.SubtitleOpen(fileB, skipLoadVideo: true);
        Pump(window);

        Assert.Equal(fileB, CurrentSubtitleFileName(vm));
        Assert.Equal(0, Se.Settings.General.CurrentVideoOffsetInMs);
        Assert.Equal((long)OneHour.TotalMilliseconds, RecentEntryFor(fileA)!.VideoOffsetInMs);

        var entryA = RecentEntryFor(fileA);
        Assert.NotNull(entryA);
        Invoke(vm, "CommandFileReopen", entryA);
        await WaitForCurrentFileWithOffsetAsync(vm, fileA, (long)OneHour.TotalMilliseconds);

        Assert.Equal(fileA, CurrentSubtitleFileName(vm));
        Assert.Equal((long)OneHour.TotalMilliseconds, Se.Settings.General.CurrentVideoOffsetInMs);
        Assert.Equal(OneSecond, FirstRowStart(vm));
        Assert.Equal((OneHour + OneSecond).TotalMilliseconds, FirstSavedStartMs(vm));
        Assert.False(vm.HasChanges());
        Assert.Equal((long)OneHour.TotalMilliseconds, RecentEntryFor(fileA)!.VideoOffsetInMs);
    }

    [AvaloniaFact]
    public async Task DiscardingUnsavedOffsetChange_KeepsOffsetOnRecentEntry_AndReopenAppliesIt()
    {
        // Documented discard semantics (#16597): the video offset is per-file sync/view state,
        // not subtitle content, so it is persisted to the recent entry immediately when set -
        // discarding the unsaved subtitle change on a file switch does not roll it back (the
        // same is already true on close, where OnClosing writes the entry before the
        // save-changes prompt). This drives the real prompt headlessly: CommandFileReopen(B)
        // asks, and the MessageBox is answered No, exactly as MainReadOnlyOriginalTests do.
        var (window, vm) = ShowEmptyMainWindow();
        var fileA = WriteSrt("a.srt", "02:00:01,000", "02:00:02,000");
        var fileB = WriteSrt("b.srt", "00:00:05,000", "00:00:06,000");

        // Create B's recent entry first, so switching to it goes through File > Recent - the
        // path that prompts about unsaved changes - rather than a bare SubtitleOpen.
        await vm.SubtitleOpen(fileB, skipLoadVideo: true);
        Pump(window);
        SetLoading(vm, false);
        Invoke(vm, "AddToRecentFiles", false, (int?)0);
        Assert.NotNull(RecentEntryFor(fileB));

        await vm.SubtitleOpen(fileA, skipLoadVideo: true);
        Pump(window);
        Assert.Equal(2, vm.Subtitles.Count);
        SetLoading(vm, false);
        Invoke(vm, "AddToRecentFiles", false, (int?)0);
        Assert.Equal(0, RecentEntryFor(fileA)!.VideoOffsetInMs);

        // keepTimeCodes:false makes the offset a modification of the file, but nothing is saved.
        ApplyOffset(vm, OneHour, keepTimeCodes: false);
        Assert.Equal((long)OneHour.TotalMilliseconds, Se.Settings.General.CurrentVideoOffsetInMs);
        Assert.Equal(2 * OneHour + OneSecond, FirstRowStart(vm));
        Assert.Equal((3 * OneHour + OneSecond).TotalMilliseconds, FirstSavedStartMs(vm));
        Assert.True(vm.HasChanges());
        Assert.Equal((long)OneHour.TotalMilliseconds, RecentEntryFor(fileA)!.VideoOffsetInMs);
        Assert.Contains("02:00:01,000", await File.ReadAllTextAsync(fileA));

        // Switch to B and answer No: the subtitle change is discarded, the file is not saved.
        var entryB = RecentEntryFor(fileB);
        Assert.NotNull(entryB);
        Invoke(vm, "CommandFileReopen", entryB);

        var prompt = await WaitForSaveChangesPromptAsync(window);
        Assert.NotNull(prompt);
        prompt!.Close(MessageBoxResult.No);
        Dispatcher.UIThread.RunJobs();

        await WaitForCurrentFileWithOffsetAsync(vm, fileB, 0);
        Assert.Equal(fileB, CurrentSubtitleFileName(vm));
        Assert.Equal(0, Se.Settings.General.CurrentVideoOffsetInMs);
        // ...but the offset stays on A's entry, and A's file on disk is untouched.
        Assert.Equal((long)OneHour.TotalMilliseconds, RecentEntryFor(fileA)!.VideoOffsetInMs);
        Assert.Contains("02:00:01,000", await File.ReadAllTextAsync(fileA));

        // Reopening A therefore applies the remembered offset again.
        var entryA = RecentEntryFor(fileA);
        Assert.NotNull(entryA);
        Invoke(vm, "CommandFileReopen", entryA);
        await WaitForCurrentFileWithOffsetAsync(vm, fileA, (long)OneHour.TotalMilliseconds);

        Assert.Equal(fileA, CurrentSubtitleFileName(vm));
        Assert.Equal((long)OneHour.TotalMilliseconds, Se.Settings.General.CurrentVideoOffsetInMs);
        Assert.Equal(OneHour + OneSecond, FirstRowStart(vm));
        Assert.Equal((2 * OneHour + OneSecond).TotalMilliseconds, FirstSavedStartMs(vm));
        Assert.False(vm.HasChanges());
        Assert.Equal((long)OneHour.TotalMilliseconds, RecentEntryFor(fileA)!.VideoOffsetInMs);
    }
}
