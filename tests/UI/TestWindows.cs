using Avalonia.Controls;
using Avalonia.Threading;

namespace UITests;

// Track windows before showing them so an early assertion cannot strand a dialog.
// Close nested dialogs first and let each modal task finish before closing its owner.
internal sealed class TestWindows : IDisposable
{
    private readonly Stack<Window> _windows = new();

    internal Window Track(Window window)
    {
        _windows.Push(window);
        return window;
    }

    public void Dispose()
    {
        // Assert.All continues cleanup even when one window refuses to close.
        Assert.All(_windows, window =>
        {
            if (window.PlatformImpl != null)
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
                Assert.False(window.IsVisible);
            }
        });
        _windows.Clear();
    }
}
