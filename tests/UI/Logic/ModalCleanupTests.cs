using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

public class ModalCleanupTests
{
    [AvaloniaFact]
    public void Cleanup_CompletesNestedDialogs_AndTheNextModalIsCounted()
    {
        Task first, second;
        using (var windows = new TestWindows())
        {
            var owner = windows.Track(new Window());
            owner.Show();
            var dialog = windows.Track(new Window());
            first = WindowService.ShowModalAsync(owner, dialog);
            Dispatcher.UIThread.RunJobs();
            second = WindowService.ShowModalAsync(dialog, windows.Track(new Window()));
            Dispatcher.UIThread.RunJobs();
            Assert.True(WindowService.IsModalDialogOpen);
        }

        Assert.True(first.IsCompletedSuccessfully);
        Assert.True(second.IsCompletedSuccessfully);
        Assert.False(WindowService.IsModalDialogOpen);

        using (var windows = new TestWindows())
        {
            var owner = windows.Track(new Window());
            owner.Show();
            _ = WindowService.ShowModalAsync(owner, windows.Track(new Window()));
            Dispatcher.UIThread.RunJobs();
            Assert.True(WindowService.IsModalDialogOpen);
        }

        Assert.False(WindowService.IsModalDialogOpen);
    }
}
