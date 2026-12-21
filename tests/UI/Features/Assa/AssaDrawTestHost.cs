using Nikse.SubtitleEdit.Features.Assa.AssaDraw;

namespace UITests.Features.Assa;

internal static class AssaDrawTestHost
{
    // Closing a modified drawing opens a discard prompt that no headless user can answer.
    // It would keep WindowService.IsModalDialogOpen true for later focus tests (#15647).
    // OK only returns the drawing to the test and runs the window's normal cleanup.
    internal static void CloseAfterTest(this AssaDrawWindow window, Action? cleanup = null)
    {
        try
        {
            var vm = Assert.IsType<AssaDrawViewModel>(window.DataContext);
            vm.OkCommand.Execute(null);
            Assert.False(window.IsVisible, "ASSA Draw stayed open after test cleanup.");
        }
        finally
        {
            cleanup?.Invoke();
        }
    }
}
