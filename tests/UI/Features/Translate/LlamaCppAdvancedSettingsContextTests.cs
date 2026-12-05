using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Features.Translate.LlamaCppAdvanced;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Translate;

/// <summary>
/// The context fields of the advanced engines' settings window (previous lines, following lines,
/// max context characters) are built in code, so a dropped row or a wrong binding path would only
/// show up at run time. Set SHOT_DIR to save a screenshot of the window.
/// </summary>
public class LlamaCppAdvancedSettingsContextTests : IDisposable
{
    private readonly List<Window> _windows = new();
    private readonly int _savedFollowing = Se.Settings.AutoTranslate.LlamaCppAdvanced.FollowingLines;
    private readonly int _savedMaxContext = Se.Settings.AutoTranslate.LlamaCppAdvanced.MaxContextCharacters;

    public void Dispose()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }

        _windows.Clear();
        Se.Settings.AutoTranslate.LlamaCppAdvanced.FollowingLines = _savedFollowing;
        Se.Settings.AutoTranslate.LlamaCppAdvanced.MaxContextCharacters = _savedMaxContext;
        Se.Settings.AutoTranslate.LlamaCppAdvanced.WholeSubtitleAsContext = _savedWhole;
    }

    private readonly bool _savedWhole = Se.Settings.AutoTranslate.LlamaCppAdvanced.WholeSubtitleAsContext;

    private static NumericUpDown Field(Window window, string name) =>
        window.GetLogicalDescendants().OfType<NumericUpDown>().Single(n => AutomationProperties.GetName(n) == name);

    private (LlamaCppAdvancedSettingsViewModel Vm, Window Window) Open()
    {
        var vm = new LlamaCppAdvancedSettingsViewModel(new FileHelper());
        vm.Initialize();
        var window = new LlamaCppAdvancedSettingsWindow(vm);
        _windows.Add(window);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (vm, window);
    }

    [AvaloniaFact]
    public void ContextFields_ShowTheSavedValues()
    {
        Se.Settings.AutoTranslate.LlamaCppAdvanced.FollowingLines = 4;
        Se.Settings.AutoTranslate.LlamaCppAdvanced.MaxContextCharacters = 1500;

        var (_, window) = Open();

        Assert.Equal(4, Field(window, Se.Language.Translate.FollowingLinesAsContext).Value);
        Assert.Equal(1500, Field(window, Se.Language.Translate.MaxContextCharacters).Value);
        Assert.NotNull(Field(window, Se.Language.Translate.PreviousLinesAsContext));
        Save(window, "llamacpp-advanced-settings.png");
    }

    [AvaloniaFact]
    public void ContextFields_WriteBackToTheViewModel()
    {
        var (vm, window) = Open();

        Field(window, Se.Language.Translate.FollowingLinesAsContext).Value = 7;
        Field(window, Se.Language.Translate.MaxContextCharacters).Value = 2500;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(7, vm.FollowingLines);
        Assert.Equal(2500, vm.MaxContextCharacters);
    }

    [AvaloniaFact]
    public void WholeSubtitleSwitch_DisablesTheLineCounts()
    {
        Se.Settings.AutoTranslate.LlamaCppAdvanced.WholeSubtitleAsContext = false;
        var (vm, window) = Open();
        Assert.True(Field(window, Se.Language.Translate.FollowingLinesAsContext).IsEnabled);

        vm.WholeSubtitleAsContext = true;
        Dispatcher.UIThread.RunJobs();

        Assert.False(Field(window, Se.Language.Translate.PreviousLinesAsContext).IsEnabled);
        Assert.False(Field(window, Se.Language.Translate.FollowingLinesAsContext).IsEnabled);
        Assert.True(Field(window, Se.Language.Translate.MaxContextCharacters).IsEnabled);
        Save(window, "llamacpp-advanced-settings-whole.png");
    }

    private static void Save(Window window, string name)
    {
        var dir = Environment.GetEnvironmentVariable("SHOT_DIR");
        if (string.IsNullOrEmpty(dir))
        {
            return;
        }

        for (var i = 0; i < 5; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        window.CaptureRenderedFrame()!.Save(Path.Combine(dir, name), PngBitmapEncoderOptions.Default);
    }
}
