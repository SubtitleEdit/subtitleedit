using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Features.Main;

/// <summary>
/// A closed editor window (File > New window) must be garbage collected. It used to stay in memory
/// with its subtitle, undo history and controls until the app exited, held by the service container
/// (through the undo manager), the shared OCR image source and the undocked topmost callback.
/// </summary>
public class ClosedMainWindowIsReleasedTests : IDisposable
{
    private readonly MainLayoutScope _layout = new();

    public void Dispose() => _layout.Dispose();

    [AvaloniaFact]
    public async Task ClosedMainWindows_AreGarbageCollected()
    {
        // One container for all windows, like the app.
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var closed = new List<(WeakReference Window, WeakReference ViewModel)>();
        for (var i = 0; i < 3; i++)
        {
            closed.Add(OpenAndClose());
        }

        // Startup work of a window runs for a second or so after it opens.
        for (var i = 0; i < 100 && closed.Any(p => p.Window.IsAlive || p.ViewModel.IsAlive); i++)
        {
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.Equal(0, closed.Count(p => p.ViewModel.IsAlive));
        Assert.Equal(0, closed.Count(p => p.Window.IsAlive));
        GC.KeepAlive(Locator.Services);
    }

    [AvaloniaFact]
    public void ActivatedMainWindow_ProvidesTheFileNameForDialogTitles()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();
        var first = Locator.Services.GetRequiredService<MainViewModel>();
        var second = Locator.Services.GetRequiredService<MainViewModel>();
        SetFileName(first, "first.srt");
        SetFileName(second, "second.srt");
        Assert.Equal("second.srt", UiUtil.CurrentSubtitleFileNameProvider?.Invoke());

        first.OnWindowActivated(null, EventArgs.Empty);
        Assert.Equal("first.srt", UiUtil.CurrentSubtitleFileNameProvider?.Invoke());

        second.ReleaseAfterClosed();
        Assert.Equal("first.srt", UiUtil.CurrentSubtitleFileNameProvider?.Invoke());

        first.ReleaseAfterClosed();
        Assert.Null(UiUtil.CurrentSubtitleFileNameProvider);
    }

    private static void SetFileName(MainViewModel vm, string fileName) =>
        typeof(MainViewModel).GetField("_subtitleFileName", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(vm, fileName);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference, WeakReference) OpenAndClose()
    {
        var window = new Window { Width = 1400, Height = 900 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var vm = (MainViewModel)view.DataContext!;
        window.SuppressSaveChangesPromptOnClose(vm);
        vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(p => p is AdvancedSubStationAlpha); // registers one more callback
        vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph("Line", 0, 1500), null!) { Number = 1 });
        Dispatcher.UIThread.RunJobs();
        window.Close();
        Dispatcher.UIThread.RunJobs();
        return (new WeakReference(window), new WeakReference(vm));
    }
}
