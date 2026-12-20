using System.Runtime.InteropServices.JavaScript;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Styling;
using Avalonia.Themes.Fluent2;
using Avalonia.Controls.ApplicationLifetimes;

internal static class Program
{
    public static Task Main() => AppBuilder.Configure<App>()
        .WithInterFont()
        // File downloads use the browser directly. Reserve the editor scope for offline access.
        .StartBrowserAppAsync("timeline", new BrowserPlatformOptions { RegisterAvaloniaServiceWorker = false });
}

public sealed partial class App : Application
{
    private static readonly Waveform Timeline = new();

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new Fluent2Theme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime single)
        {
            single.MainView = Timeline;
        }

        base.OnFrameworkInitializationCompleted();
        _table = CreateList();
        _ = new AvaloniaView("grid") { Content = _table };
        Ready();
    }

    [JSImport("ready", "media")]
    private static partial void Ready();

    [JSExport]
    public static void Reset(double duration, int rate) => Timeline.Reset(duration, rate);

    [JSExport]
    public static void Peaks(int offset, double[] peaks) => Timeline.AddPeaks(offset, peaks);

    [JSExport]
    public static void Viewport(double start, double end) => Timeline.SetViewport(start, end);

    [JSExport]
    public static void Position(double seconds) => Timeline.SetPosition(seconds);
}
