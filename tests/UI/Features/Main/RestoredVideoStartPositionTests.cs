using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic.Config;
using System.Reflection;

namespace UITests.Features.Main;

/// <summary>
/// Restoring a session hands the remembered line's start time to the video player so the file
/// opens where the user was, instead of opening at 0:00 and seeking a few hundred milliseconds
/// later - which showed the start of the video and then a visible jump (issue #13329).
/// The first line is restored like any other (issue #16822); only a file with no remembered line -
/// opened for the first time - opens at the beginning (issues #13191 / #12898).
/// </summary>
public class RestoredVideoStartPositionTests : IDisposable
{
    private readonly List<Window> _windows = new();
    private readonly string _tempDirectory;

    public RestoredVideoStartPositionTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "SubtitleEdit.UITests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    public void Dispose()
    {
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

    private string WriteSrt(string name)
    {
        var fileName = Path.Combine(_tempDirectory, name);
        File.WriteAllText(fileName,
            "1" + Environment.NewLine +
            "00:00:01,000 --> 00:00:02,000" + Environment.NewLine +
            "Line one" + Environment.NewLine +
            Environment.NewLine +
            "2" + Environment.NewLine +
            "00:01:30,500 --> 00:01:32,000" + Environment.NewLine +
            "Line two" + Environment.NewLine +
            Environment.NewLine +
            "3" + Environment.NewLine +
            "00:02:05,000 --> 00:02:06,000" + Environment.NewLine +
            "Line three" + Environment.NewLine);
        return fileName;
    }

    private static double GetStartPosition(MainViewModel vm, int? selectedSubtitleIndex, long videoOffsetToRestoreMs = 0) =>
        (double)typeof(MainViewModel)
            .GetMethod("GetRestoredVideoStartPositionSeconds", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(vm, new object?[] { selectedSubtitleIndex, videoOffsetToRestoreMs })!;

    private async Task<MainViewModel> OpenThreeLineFileAsync()
    {
        var (window, vm) = ShowEmptyMainWindow();
        await vm.SubtitleOpen(WriteSrt("restore.srt"), skipLoadVideo: true);
        for (var pump = 0; pump < 5; pump++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }

        Assert.Equal(3, vm.Subtitles.Count);
        return vm;
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecentVideoWithoutPlayer_CanDeclineOrCancelBeforeOpening(bool showPicker)
    {
        using var settings = new SettingsScope("General.LayoutNumber", "File.OpenLastFileOnStart");
        Se.Settings.General.LayoutNumber = InitLayout.LayoutWithoutVideo;
        Se.Settings.File.OpenLastFileOnStart = false;
        var (window, vm) = ShowEmptyMainWindow();
        var video = Path.Combine(_tempDirectory, "selected.mkv");
        File.WriteAllBytes(video, []);

        var open = vm.CommandVideoReopenCommand.ExecuteAsync(video);
        Dispatcher.UIThread.RunJobs();
        var question = Assert.Single(window.OwnedWindows.OfType<MessageBox>());
        question.Close(showPicker ? MessageBoxResult.Yes : MessageBoxResult.No);
        Dispatcher.UIThread.RunJobs();
        if (showPicker)
        {
            Assert.Single(window.OwnedWindows.OfType<LayoutWindow>()).Close();
        }

        await open.WaitAsync(TimeSpan.FromSeconds(2));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(InitLayout.LayoutWithoutVideo, Se.Settings.General.LayoutNumber);
        Assert.Null(vm.GetVideoPlayerControl());
        Assert.True(string.IsNullOrEmpty(vm.CurrentVideoFileName));
    }

    [AvaloniaFact]
    public async Task StartupWithoutPlayer_RestoresSubtitleAndKeepsVideoAssociation()
    {
        using var settings = new SettingsScope("General.LayoutNumber",
            "File.OpenLastFileOnStart", "File.ShowRecentFiles", "File.RecentFiles", "Video.AutoOpen");
        var video = Path.Combine(_tempDirectory, "restore.mkv");
        File.WriteAllBytes(video, []);
        var recent = new RecentFile
        {
            SubtitleFileName = WriteSrt("restore.srt"),
            VideoFileName = video,
            VideoOffsetInMs = 250,
            AudioTrack = 2,
        };
        Se.Settings.General.LayoutNumber = InitLayout.LayoutWithoutVideo;
        var previousOffset = Se.Settings.General.CurrentVideoOffsetInMs;
        Se.Settings.File.OpenLastFileOnStart = true;
        Se.Settings.File.ShowRecentFiles = true;
        Se.Settings.File.RecentFiles = [recent];
        Se.Settings.Video.AutoOpen = true;

        var (window, vm) = ShowEmptyMainWindow();
        try
        {
            // The offset is applied only once SubtitleOpen has returned. A missing player
            // used to hold that up for five seconds (#17708).
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            while (vm.Subtitles.Count == 0 || Se.Settings.General.CurrentVideoOffsetInMs != 250)
            {
                await Task.Delay(20, timeout.Token);
            }

            Assert.Equal(3, vm.Subtitles.Count);
            Assert.Null(vm.GetVideoPlayerControl());
            Assert.True(string.IsNullOrEmpty(vm.CurrentVideoFileName));
        }
        finally
        {
            window.Close();
            _windows.Remove(window);
            Se.Settings.General.CurrentVideoOffsetInMs = previousOffset;
        }

        var saved = Assert.Single(Se.Settings.File.RecentFiles);
        Assert.Equal(video, saved.VideoFileName);
        Assert.Equal(2, saved.AudioTrack);
    }

    [AvaloniaFact]
    public async Task RestoredLineOpensTheVideoAtThatLinesStartTime()
    {
        var vm = await OpenThreeLineFileAsync();

        Assert.Equal(90.5, GetStartPosition(vm, 1));
        Assert.Equal(125, GetStartPosition(vm, 2));
    }

    [AvaloniaFact]
    public async Task RememberedFirstRowOpensTheVideoAtTheFirstLine()
    {
        var vm = await OpenThreeLineFileAsync();

        Assert.Equal(1, GetStartPosition(vm, 0));
    }

    [AvaloniaFact]
    public async Task NoRememberedLineOpensTheVideoAtTheBeginning()
    {
        var vm = await OpenThreeLineFileAsync();

        Assert.Equal(0, GetStartPosition(vm, null));
    }

    [AvaloniaFact]
    public async Task RememberedVideoOffsetIsTakenOffTheStartTime()
    {
        var vm = await OpenThreeLineFileAsync();

        // The file was saved with a video offset, so its time codes are video time + offset; the
        // video has to open at the video time, not at the file's time code.
        Assert.Equal(80.5, GetStartPosition(vm, 1, 10_000));
        Assert.Equal(135, GetStartPosition(vm, 2, -10_000));

        // An offset larger than the start time never seeks before the beginning.
        Assert.Equal(0, GetStartPosition(vm, 1, 100_000));
    }

    [AvaloniaFact]
    public async Task StaleRememberedLineOpensTheVideoAtTheBeginning()
    {
        var vm = await OpenThreeLineFileAsync();

        // The file shrank since the line was remembered - no position to restore.
        Assert.Equal(0, GetStartPosition(vm, 9));
    }
}
