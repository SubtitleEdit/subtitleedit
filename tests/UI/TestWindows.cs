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

    // Raises the same platform callbacks the OS raises when it moves foreground between two
    // windows - Deactivated of the loser can fire before Activated of the winner, which is
    // the order the enforcement has to cope with. The callback properties' accessors are
    // internal to Avalonia, so go through reflection.
    internal static void RaisePlatformEvent(Window window, string callbackName)
    {
        var impl = window.PlatformImpl;
        var property = impl?.GetType()
            .GetProperties(System.Reflection.BindingFlags.Instance |
                           System.Reflection.BindingFlags.Public |
                           System.Reflection.BindingFlags.NonPublic)
            .FirstOrDefault(p => p.Name == callbackName || p.Name.EndsWith("." + callbackName));
        Assert.NotNull(property);

        (property.GetValue(impl) as Action)?.Invoke();
    }

    internal static void SimulateOsForegroundMove(Window from, Window to)
    {
        RaisePlatformEvent(from, "Deactivated");
        RaisePlatformEvent(to, "Activated");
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
