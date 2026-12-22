using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System.Reflection;

namespace UITests.Logic;

/// <summary>
/// Windows that open fitted to their content: a size is remembered only once the user picked one.
/// </summary>
public class RememberPositionWhenResizedTests
{
    private const string WindowName = "RememberPositionWhenResizedTestWindow";

    private static Window Open()
    {
        var window = new Window
        {
            Name = WindowName,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = true,
            Content = new Border { Width = 300, Height = 200 },
        };
        UiUtil.RememberPositionWhenResized(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // The headless platform has no window border to drag, and the hook the real ones report through
    // is internal to Avalonia.
    private static void RaiseUserResize(Window window, Size size)
    {
        var resized = typeof(ITopLevelImpl)
            .GetProperty("Resized", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .GetValue(window.PlatformImpl);
        ((Action<Size, WindowResizeReason>)resized!)(size, WindowResizeReason.User);
    }

    [AvaloniaFact]
    public void OnlyAResizedWindow_ComesBackAtItsSavedSize()
    {
        var rememberBefore = Se.Settings.General.RememberPositionAndSize;
        var positionsBefore = Se.Settings.General.WindowPositions.ToList();
        try
        {
            Se.Settings.General.RememberPositionAndSize = true;
            Se.Settings.General.WindowPositions.RemoveAll(p => p.WindowName == WindowName);

            Open().Close();
            Assert.DoesNotContain(Se.Settings.General.WindowPositions, p => p.WindowName == WindowName);

            var resized = Open();
            // Drag the right edge only: the height is still fitted to the content afterwards.
            RaiseUserResize(resized, new Size(520, 200));
            Dispatcher.UIThread.RunJobs();
            resized.Close();
            Assert.Single(Se.Settings.General.WindowPositions, p => p.WindowName == WindowName);

            var reopened = Open();
            Assert.Equal(520, reopened.ClientSize.Width);
            Assert.Equal(200, reopened.ClientSize.Height);
            reopened.Close();

            // Saved maximized, then un-maximized: must not come back maximized forever.
            Se.Settings.General.WindowPositions.Single(p => p.WindowName == WindowName).IsMaximized = true;
            var maximized = Open();
            Assert.Equal(WindowState.Maximized, maximized.WindowState);
            maximized.WindowState = WindowState.Normal;
            Dispatcher.UIThread.RunJobs();
            maximized.Close();
            Assert.False(Se.Settings.General.WindowPositions.Single(p => p.WindowName == WindowName).IsMaximized);
        }
        finally
        {
            Se.Settings.General.RememberPositionAndSize = rememberBefore;
            Se.Settings.General.WindowPositions.Clear();
            Se.Settings.General.WindowPositions.AddRange(positionsBefore);
        }
    }
}
