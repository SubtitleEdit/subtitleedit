using Avalonia.Threading;
using Nikse.SubtitleEdit.Features.Files.Compare;

namespace UITests.Features.Files.Compare;

internal static class CompareTestHost
{
    internal static void CloseAfterTest(this CompareWindow window)
    {
        // Apply returns the edits to the test without leaving a discard prompt open.
        // Compare posts its close to the dispatcher, so finish it before restoring settings.
        var vm = Assert.IsType<CompareViewModel>(window.DataContext);
        vm.OkCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.IsVisible, "Compare stayed open after test cleanup.");
    }
}
