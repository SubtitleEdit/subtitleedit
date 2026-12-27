using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Features.Video.BurnIn;
using Nikse.SubtitleEdit.Features.Video.TransparentSubtitles;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Video;

/// <summary>
/// Remove and Clear in the batch lists of "Burn-in" and "Transparent subtitles": Remove selects the
/// next row, so a second click removes that one, and neither touches the list during a run, which
/// finds its current job by index. The windows are shown, as the list's own selection binding
/// clears the selected item when its row goes away.
/// </summary>
public class VideoBatchListRemoveTests
{
    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private static WindowService MakeWindowService() => new(new NullServiceProvider());

    private static List<BurnInJobItem> MakeJobs() =>
        Enumerable.Range(1, 3).Select(i => new BurnInJobItem($"input{i}.mp4", 1280, 720)).ToList();

    private static void WithBurnIn(Action<BurnInViewModel, List<BurnInJobItem>> test)
    {
        var vm = new BurnInViewModel(new FolderHelper(), new FileHelper(), MakeWindowService());
        var window = new BurnInWindow(vm);
        var jobs = MakeJobs();
        try
        {
            window.Show();
            vm.BatchModeCommand.Execute(null);
            jobs.ForEach(vm.JobItems.Add);
            Dispatcher.UIThread.RunJobs();
            test(vm, jobs);
        }
        finally
        {
            vm.IsGenerating = false;
            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
    }

    private static void WithTransparent(Action<TransparentSubtitlesViewModel, List<BurnInJobItem>> test)
    {
        var vm = new TransparentSubtitlesViewModel(new FolderHelper(), new FileHelper(), MakeWindowService());
        var window = new TransparentSubtitlesWindow(vm);
        var jobs = MakeJobs();
        try
        {
            window.Show();
            vm.BatchModeCommand.Execute(null);
            jobs.ForEach(vm.JobItems.Add);
            Dispatcher.UIThread.RunJobs();
            test(vm, jobs);
        }
        finally
        {
            vm.IsGenerating = false;
            Dispatcher.UIThread.RunJobs();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void BurnIn_Remove_SelectsTheNextRow_UntilTheListIsEmpty() => WithBurnIn((vm, jobs) =>
    {
        vm.SelectedJobItem = jobs[1];
        Dispatcher.UIThread.RunJobs();

        vm.RemoveCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([jobs[0], jobs[2]], vm.JobItems);
        Assert.Same(jobs[2], vm.SelectedJobItem);

        vm.RemoveCommand.Execute(null); // the last row: the one above is selected
        Dispatcher.UIThread.RunJobs();
        Assert.Same(jobs[0], vm.SelectedJobItem);

        vm.RemoveCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(vm.JobItems);
        Assert.Null(vm.SelectedJobItem);
    });

    [AvaloniaFact]
    public void Transparent_Remove_SelectsTheNextRow_UntilTheListIsEmpty() => WithTransparent((vm, jobs) =>
    {
        vm.SelectedJobItem = jobs[1];
        Dispatcher.UIThread.RunJobs();

        vm.RemoveCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([jobs[0], jobs[2]], vm.JobItems);
        Assert.Same(jobs[2], vm.SelectedJobItem);

        vm.RemoveCommand.Execute(null); // the last row: the one above is selected
        Dispatcher.UIThread.RunJobs();
        Assert.Same(jobs[0], vm.SelectedJobItem);

        vm.RemoveCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(vm.JobItems);
        Assert.Null(vm.SelectedJobItem);
    });

    [AvaloniaFact]
    public void BurnIn_RemoveAndClear_LeaveTheListAlone_WhileGenerating() => WithBurnIn((vm, jobs) =>
    {
        vm.SelectedJobItem = jobs[0];
        vm.IsGenerating = true;

        vm.RemoveCommand.Execute(null);
        vm.ClearCommand.Execute(null);
        Assert.Equal(jobs, vm.JobItems);

        vm.IsGenerating = false;
        vm.ClearCommand.Execute(null);
        Assert.Empty(vm.JobItems);
    });

    [AvaloniaFact]
    public void Transparent_RemoveAndClear_LeaveTheListAlone_WhileGenerating() => WithTransparent((vm, jobs) =>
    {
        vm.SelectedJobItem = jobs[0];
        vm.IsGenerating = true;

        vm.RemoveCommand.Execute(null);
        vm.ClearCommand.Execute(null);
        Assert.Equal(jobs, vm.JobItems);

        vm.IsGenerating = false;
        vm.ClearCommand.Execute(null);
        Assert.Empty(vm.JobItems);
    });
}
