using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using System.Reflection;

namespace UITests.Features.Main;

/// <summary>
/// The second subtitle file (Video menu) is kept on the recent-file entry of the subtitle it was
/// shown with, and comes back when that subtitle is opened again - if "Remember second subtitle
/// file" is on (#15044).
/// </summary>
public class SecondarySubtitleRememberTests : IDisposable
{
    private readonly List<Window> _windows = new();
    private readonly string _tempDirectory;
    private readonly bool _oldRememberFile;
    private readonly bool _checkOutside = Se.Settings.General.CheckSubtitleFileChangedOutside;
    private readonly string _outsideAction = Se.Settings.General.FileChangedOutsideAction;

    public SecondarySubtitleRememberTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "SubtitleEdit.UITests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _oldRememberFile = Se.Settings.Video.SecondarySubtitleRememberFile;
    }

    public void Dispose()
    {
        Se.Settings.Video.SecondarySubtitleRememberFile = _oldRememberFile;
        Se.Settings.General.CheckSubtitleFileChangedOutside = _checkOutside;
        Se.Settings.General.FileChangedOutsideAction = _outsideAction;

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

    private MainViewModel ShowEmptyMainWindow()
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

        // The recent-file writes are skipped while the window still counts as loading.
        typeof(MainViewModel)
            .GetField("_loading", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(vm, false);
        return vm;
    }

    private string WriteSrt(string name, string text)
    {
        var fileName = Path.Combine(_tempDirectory, name);
        File.WriteAllText(fileName,
            "1" + Environment.NewLine +
            "00:00:01,000 --> 00:00:02,000" + Environment.NewLine +
            text + Environment.NewLine);
        return fileName;
    }

    private static string? SecondaryFileName(MainViewModel vm) =>
        (string?)typeof(MainViewModel)
            .GetField("_subtitleSecondaryFileName", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(vm);

    private static void RememberSecondary(string fileName, string secondaryFileName) =>
        Se.Settings.File.AddToRecentFiles(fileName, string.Empty, string.Empty, 0, string.Empty, 0, false, -1, secondaryFileName);

    private static RecentFile? RecentEntryFor(string fileName) =>
        Se.Settings.File.RecentFiles.FirstOrDefault(r => r.SubtitleFileName == fileName);

    private static Subtitle Secondary(MainViewModel vm, string field = "_subtitleSecondary") =>
        (Subtitle)typeof(MainViewModel).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(vm)!;

    private async Task<MainViewModel> OpenPair()
    {
        Se.Settings.Video.SecondarySubtitleRememberFile = true;
        Se.Settings.General.CheckSubtitleFileChangedOutside = true;
        Se.Settings.General.FileChangedOutsideAction = nameof(FileChangedOutsideActionType.ReloadWhenUnmodified);
        var vm = ShowEmptyMainWindow();
        var primary = WriteSrt("main.srt", "Main");
        RememberSecondary(primary, WriteSrt("second.srt", "Second"));
        await vm.SubtitleOpen(primary, skipLoadVideo: true);
        _windows.Single().Activate();
        Dispatcher.UIThread.RunJobs();
        Assert.True(_windows.Single().IsActive);
        return vm;
    }

    [AvaloniaFact]
    public async Task ExternalEdit_ReloadsOnlySecondSubtitle_KeepingStyleAndUnsavedPrimary()
    {
        var vm = await OpenPair();
        var header = Secondary(vm).Header;
        vm.Subtitles.Single().Text = "Unsaved";
        var modified = File.GetLastWriteTimeUtc(SecondaryFileName(vm)!);
        var path = WriteSrt("second.srt", "Edited");
        File.SetLastWriteTimeUtc(path, modified);

        await vm.CheckSubtitleFileChangedOutside();

        Assert.Equal("Edited", Secondary(vm).Paragraphs.Single().Text);
        Assert.Equal("Edited", Secondary(vm, "_subtitleSecondarySource").Paragraphs.Single().Text);
        Assert.Equal(header, Secondary(vm).Header);
        Assert.Equal("Unsaved", vm.Subtitles.Single().Text);
        var updated = Secondary(vm);
        await vm.CheckSubtitleFileChangedOutside();
        Assert.Same(updated, Secondary(vm));
    }

    [AvaloniaFact]
    public async Task ExternalEdit_RetriesAfterMissingOrEmptyFile_AndHonorsReloadSettings()
    {
        var vm = await OpenPair();
        var original = Secondary(vm);
        var path = SecondaryFileName(vm)!;
        File.Delete(path);
        await vm.CheckSubtitleFileChangedOutside();
        File.WriteAllText(path, string.Empty);
        await vm.CheckSubtitleFileChangedOutside();
        Assert.Same(original, Secondary(vm));

        WriteSrt("second.srt", "Updated");
        Se.Settings.General.FileChangedOutsideAction = nameof(FileChangedOutsideActionType.Never);
        await vm.CheckSubtitleFileChangedOutside();
        Assert.Same(original, Secondary(vm));
        Se.Settings.General.FileChangedOutsideAction = nameof(FileChangedOutsideActionType.ReloadWhenUnmodified);
        await vm.CheckSubtitleFileChangedOutside();
        Assert.Equal("Updated", Secondary(vm).Paragraphs.Single().Text);

        vm.ClearSecondarySubtitleCommand.Execute(null);
        WriteSrt("second.srt", "Removed");
        await vm.CheckSubtitleFileChangedOutside();
        Assert.False(vm.IsSubtitleSecondaryVisible);
    }

    [AvaloniaFact]
    public async Task ExternalEdit_PrimaryOnly_RefreshesPreviewWithoutReplacingOverlay()
    {
        var vm = await OpenPair();
        var overlay = Secondary(vm);
        var dirty = typeof(MainViewModel).GetField("_mpvPreviewDirty", BindingFlags.NonPublic | BindingFlags.Instance)!;
        dirty.SetValue(vm, false);
        WriteSrt("main.srt", "Updated primary");

        await vm.CheckSubtitleFileChangedOutside();

        Assert.Equal("Updated primary", vm.Subtitles.Single().Text);
        Assert.Same(overlay, Secondary(vm));
        Assert.True((bool)dirty.GetValue(vm)!);
    }

    [AvaloniaFact]
    public async Task ExternalEdit_BothFilesReload_EvenWhenRememberingIsDisabled()
    {
        var vm = await OpenPair();
        Se.Settings.Video.SecondarySubtitleRememberFile = false;
        WriteSrt("main.srt", "New primary");
        WriteSrt("second.srt", "New secondary");

        await vm.CheckSubtitleFileChangedOutside();

        Assert.Equal("New primary", vm.Subtitles.Single().Text);
        Assert.Equal("New secondary", Secondary(vm).Paragraphs.Single().Text);
    }

    [AvaloniaFact]
    public async Task Opening_RestoresTheRememberedSecondSubtitle_AndKeepsItOnTheEntry()
    {
        Se.Settings.Video.SecondarySubtitleRememberFile = true;
        var vm = ShowEmptyMainWindow();
        var fileName = WriteSrt("main.srt", "Main");
        var secondaryFileName = WriteSrt("second.srt", "Second");
        RememberSecondary(fileName, secondaryFileName);

        await vm.SubtitleOpen(fileName, skipLoadVideo: true);

        Assert.Equal(secondaryFileName, SecondaryFileName(vm));
        Assert.True(vm.IsSubtitleSecondaryVisible);

        // The open rewrites the entry - the second subtitle must not be dropped by that.
        Assert.Equal(secondaryFileName, RecentEntryFor(fileName)!.SubtitleFileNameSecondary);
    }

    [AvaloniaFact]
    public async Task Opening_LeavesTheSecondSubtitleAlone_WhenTheSettingIsOff()
    {
        Se.Settings.Video.SecondarySubtitleRememberFile = false;
        var vm = ShowEmptyMainWindow();
        var fileName = WriteSrt("main.srt", "Main");
        RememberSecondary(fileName, WriteSrt("second.srt", "Second"));

        await vm.SubtitleOpen(fileName, skipLoadVideo: true);

        Assert.Null(SecondaryFileName(vm));
        Assert.False(vm.IsSubtitleSecondaryVisible);
    }

    [AvaloniaFact]
    public async Task Opening_SkipsASecondSubtitleThatIsGone()
    {
        Se.Settings.Video.SecondarySubtitleRememberFile = true;
        var vm = ShowEmptyMainWindow();
        var fileName = WriteSrt("main.srt", "Main");
        RememberSecondary(fileName, Path.Combine(_tempDirectory, "missing.srt"));

        await vm.SubtitleOpen(fileName, skipLoadVideo: true);

        Assert.Null(SecondaryFileName(vm));
        Assert.Single(vm.Subtitles);
    }
}
