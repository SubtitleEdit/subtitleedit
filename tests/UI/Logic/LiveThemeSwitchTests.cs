using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic;

/// <summary>
/// "Cycle theme" and an OS light/dark switch repaint the open main window without rebuilding it,
/// so a brush picked while the window was built must follow the theme. The grid lines and the
/// layer box did not: they kept the old theme's black or white and vanished in the new one.
/// </summary>
public class LiveThemeSwitchTests : IDisposable
{
    private readonly string _savedTheme = Se.Settings.Appearance.Theme;
    private readonly ThemeVariant? _savedVariant = Application.Current!.RequestedThemeVariant;
    private readonly List<(Window Window, MainViewModel Vm)> _windows = [];

    // The styles Program.cs adds at startup. On the application, as there: a theme's own resources
    // must win over the ones in this file, which they could not from a window's styles.
    private readonly Styles _appStyles = (Styles)AvaloniaXamlLoader.Load(new Uri("avares://SubtitleEdit/Styles.axaml"));

    public LiveThemeSwitchTests()
    {
        Application.Current!.Styles.Insert(1, _appStyles);
    }

    public void Dispose()
    {
        foreach (var (window, _) in _windows)
        {
            window.Close();
        }

        Application.Current!.Styles.Remove(_appStyles);
        Se.Settings.Appearance.Theme = _savedTheme;
        UiTheme.SetCurrentTheme();
        Application.Current.RequestedThemeVariant = _savedVariant;
    }

    [AvaloniaTheory]
    [InlineData(UiTheme.ThemeNameLight, UiTheme.ThemeNameDark)]
    [InlineData(UiTheme.ThemeNameDark, UiTheme.ThemeNameLight)]
    [InlineData(UiTheme.ThemeNameDark, UiTheme.ThemeNameNord)]
    [InlineData(UiTheme.ThemeNameSakura, UiTheme.ThemeNameBrownForest)]
    public void CycleTheme_LeavesTheMainWindowLikeAFreshOne(string from, string to)
    {
        SetTheme(to);
        var fresh = OpenMainWindow();

        SetTheme(from);
        var switched = OpenMainWindow();

        // The command steps to the next theme, so start it from the one before the target.
        var index = Array.IndexOf(UiTheme.CycleThemeNames, to);
        Se.Settings.Appearance.Theme = UiTheme.CycleThemeNames[(index + UiTheme.CycleThemeNames.Length - 1) % UiTheme.CycleThemeNames.Length];
        switched.Vm.CycleThemeCommand.Execute(null);

        Assert.Equal(to, Se.Settings.Appearance.Theme);
        AssertSameColors(fresh, switched);
    }

    [AvaloniaFact]
    public void SystemVariantSwitch_LeavesTheMainWindowLikeAFreshOne()
    {
        var app = Application.Current!;
        SetTheme(UiTheme.ThemeNameSystem);
        app.RequestedThemeVariant = ThemeVariant.Light;
        var switched = OpenMainWindow();

        app.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.Equal(UiTheme.ThemeNameDark, UiTheme.ThemeName);
        var fresh = OpenMainWindow();

        AssertSameColors(fresh, switched);
    }

    /// <summary>
    /// A brush belongs to the thread that creates it. One created on a background thread made every
    /// later theme switch throw, as the UI thread could not repaint it.
    /// </summary>
    [AvaloniaFact]
    public async Task BrushFirstReadOffTheUiThread_StillFollowsTheTheme()
    {
        const double opacity = 0.123; // not used by the app, so this is the first read
        SetTheme(UiTheme.ThemeNameLight);
        await Task.Run(() => UiUtil.GetTextColor(opacity));

        SetTheme(UiTheme.ThemeNameDark);
        var brush = Assert.IsAssignableFrom<ISolidColorBrush>(UiUtil.GetTextColor(opacity));
        Assert.Equal(Colors.White.R, brush.Color.R);

        SetTheme(UiTheme.ThemeNameLight);
        Assert.Equal(Colors.Black.R, brush.Color.R);
    }

    /// <summary>
    /// The Dark theme uses the OS accent, but its hovered selected row was always blue.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("#0078D7")] // Windows default
    [InlineData("#107C10")]
    [InlineData("#E81123")]
    [InlineData("#00B7C3")]
    [InlineData("#FFD700")] // too light for the dark theme's text: needs darkening the most
    public void DarkSelectedRowHover_FollowsTheAccentAndStaysReadable(string accentHex)
    {
        var app = Application.Current!;
        var accent = Color.Parse(accentHex);
        app.Resources["SystemAccentColor"] = accent;
        try
        {
            SetTheme(UiTheme.ThemeNameDark);

            var hover = GetColor("SystemControlHighlightListAccentMediumBrush");
            Assert.Equal(byte.MaxValue, hover.A);
            Assert.InRange(Math.Abs(hover.ToHsv().H - accent.ToHsv().H), 0, 5);
            Assert.True(UiTheme.GetContrastRatio(UiTheme.GetThemeForegroundColor(), hover) >= 4.5, hover.ToString());
        }
        finally
        {
            app.Resources.Remove("SystemAccentColor");
        }
    }

    /// <summary>
    /// The dimmed selection was the tan accent, so a selected row turned from green to brown when
    /// focus moved to the text box.
    /// </summary>
    [AvaloniaFact]
    public void BrownForest_DimmedSelectionKeepsTheSelectionColor()
    {
        SetTheme(UiTheme.ThemeNameBrownForest);
        var selection = UiTheme.GetStudioPalette(UiTheme.ThemeNameBrownForest)!.Selection;
        var (window, vm) = OpenMainWindow();
        var row = vm.SubtitleGrid.GetVisualDescendants().OfType<TableViewRow>().Single(r => r.IsSelected);
        var border = row.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "RootBorder");

        Assert.True(row.Focus());
        Assert.Equal(selection, Assert.IsAssignableFrom<ISolidColorBrush>(border.Background).Color);

        Assert.True(vm.EditTextBox.TextControl.Focus());
        var dimmed = Assert.IsAssignableFrom<ISolidColorBrush>(border.Background);
        Assert.Equal(selection, dimmed.Color);
        Assert.InRange(dimmed.Opacity, 0.5, 0.9);

        // Lists dim the same way
        Assert.Equal(selection, GetColor("ListBoxItemSelectedUnfocusedBackgroundBrush"));

        // Switching away restores the system selection.
        SetTheme(UiTheme.ThemeNameDark);
        Assert.Equal(GetColor("SystemControlHighlightListAccentLowBrush"), GetColor("SubtitleGridSelectedUnfocusedBackgroundBrush"));
    }

    [AvaloniaTheory]
    [InlineData(UiTheme.ThemeNameLight, "#FFFFFF")]
    [InlineData(UiTheme.ThemeNameLight, "#000000")]
    [InlineData(UiTheme.ThemeNameClassic, "#ECE9D8")]
    [InlineData(UiTheme.ThemeNameDark, "#000000")]
    [InlineData(UiTheme.ThemeNameDark, "#FFFFFF")]
    [InlineData(UiTheme.ThemeNameDark, "#FFD700")]
    public void SystemAccent_KeepsSelectionsVisibleAndReadable(string theme, string hex)
    {
        var app = Application.Current!;
        var accent = Color.Parse(hex);
        app.Resources["SystemAccentColor"] = accent;
        var editor = new TextBox();
        var window = new Window { Content = editor };
        try
        {
            SetTheme(theme);
            window.Show();
            var background = UiTheme.GetThemeBackgroundColor();
            var foreground = UiTheme.GetThemeForegroundColor();
            Assert.Equal(accent, GetAccent());
            Assert.True(UiTheme.GetContrastRatio(EditorChrome.AccentColorValue, background) >= 3);

            var rowText = GetColor("TabularSurfaceRowForeground");
            var previous = 1.5;
            foreach (var shade in new[] { "Low", "Medium", "High" })
            {
                var fill = GetColor($"SystemControlHighlightListAccent{shade}Brush");
                var contrast = UiTheme.GetContrastRatio(fill, background);
                Assert.True(contrast > previous, $"{shade} {fill}: {contrast}");
                Assert.True(UiTheme.GetContrastRatio(fill, foreground) >= 4.5);
                var rendered = ColorLegibility.CompositeOver(rowText, fill);
                Assert.True(UiTheme.GetContrastRatio(fill, rendered) >= 4.5, $"{shade} {fill} with {rowText}");
                previous = contrast;
            }

            var selection = Assert.IsAssignableFrom<ISolidColorBrush>(editor.SelectionBrush);
            var text = Assert.IsAssignableFrom<ISolidColorBrush>(editor.SelectionForegroundBrush);
            Assert.True(UiTheme.GetContrastRatio(selection.Color, text.Color) >= 4.5);
            Assert.True(UiTheme.GetContrastRatio(selection.Color, background) >= 3);
        }
        finally
        {
            window.Close();
            app.Resources.Remove("SystemAccentColor");
        }
    }

    private static void SetTheme(string theme)
    {
        Se.Settings.Appearance.Theme = theme;
        UiTheme.SetCurrentTheme();
    }

    private static object? GetResource(string key)
    {
        var app = Application.Current!;
        Assert.True(app.TryGetResource(key, app.ActualThemeVariant, out var value), key);
        return value;
    }

    private static Color GetColor(string key) => Assert.IsAssignableFrom<ISolidColorBrush>(GetResource(key)).Color;

    private static Color GetAccent() => Assert.IsType<Color>(GetResource("SystemAccentColor"));

    private (Window Window, MainViewModel Vm) OpenMainWindow()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var window = new Window { Width = 1400, Height = 900 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var vm = (MainViewModel)view.DataContext!;
        window.SuppressSaveChangesPromptOnClose(vm);
        _windows.Add((window, vm));

        for (var i = 0; i < 3; i++)
        {
            vm.Subtitles.Add(new SubtitleLineViewModel
            {
                Number = i + 1,
                Text = "Line " + i,
                StartTime = TimeSpan.FromSeconds(i * 3),
                EndTime = TimeSpan.FromSeconds(i * 3 + 2),
            });
        }

        vm.SubtitleGrid.SelectedIndex = 1;
        vm.ShowLayer = true; // shown for ASSA files only
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return (window, vm);
    }

    private static void AssertSameColors((Window, MainViewModel) fresh, (Window, MainViewModel) switched)
    {
        // Buttons fade to their new color, so give the transitions time to end.
        var differences = new List<string>();
        for (var attempt = 0; attempt < 60; attempt++)
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            differences = Compare(GetVisibleColors(fresh), GetVisibleColors(switched));
            if (differences.Count == 0)
            {
                return;
            }

            Thread.Sleep(50);
        }

        Assert.Fail($"{differences.Count} controls differ from a fresh window:\n" + string.Join("\n", differences.Take(20)));
    }

    private static List<string> Compare(Dictionary<string, string> fresh, Dictionary<string, string> switched)
    {
        Assert.Contains(fresh, x => x.Key.Contains(nameof(TableViewCell)));
        Assert.Contains(fresh, x => x.Key.Contains(nameof(TableViewColumnHeader)));
        Assert.Contains(fresh, x => x.Key.Contains("SubtitleTimeControlsPanel") && x.Key.Contains(nameof(NumericUpDown)));
        Assert.Equal(fresh.Keys.Order(), switched.Keys.Order());

        return fresh.Where(x => switched[x.Key] != x.Value)
            .Select(x => $"{x.Key}\n  fresh:    {x.Value}\n  switched: {switched[x.Key]}")
            .ToList();
    }

    /// <summary>Background, border and text color of every visible control, by its path in the window.</summary>
    private static Dictionary<string, string> GetVisibleColors((Window Window, MainViewModel Vm) main)
    {
        // Only one window has the focus at a time, so give it to the same control in both.
        Assert.True(main.Vm.EditTextBox.TextControl.Focus());
        Dispatcher.UIThread.RunJobs();

        var colors = new Dictionary<string, string>();

        void Visit(Visual visual, string path)
        {
            var (background, border, foreground) = visual switch
            {
                TemplatedControl x => (x.Background, x.BorderBrush, x.Foreground),
                ContentPresenter x => (x.Background, x.BorderBrush, x.Foreground),
                Border x => (x.Background, x.BorderBrush, null),
                TextBlock x => (x.Background, null, x.Foreground),
                Panel x => (x.Background, null, null),
                _ => ((IBrush?)null, (IBrush?)null, (IBrush?)null),
            };
            colors[path] = $"background {Describe(background)}, border {Describe(border)}, text {Describe(foreground)}";

            var counts = new Dictionary<string, int>();
            foreach (var child in visual.GetVisualChildren())
            {
                // Avalonia's own backing for transparent windows; the window color covers it.
                if (!child.IsVisible || child is Control { Name: "PART_TransparencyFallback" })
                {
                    continue;
                }

                var name = child.GetType().Name + (child is Control { Name: { } n } ? "#" + n : "");
                counts[name] = counts.GetValueOrDefault(name) + 1;
                Visit(child, $"{path}/{name}[{counts[name]}]");
            }
        }

        Visit(main.Window, "");
        return colors;
    }

    private static string Describe(IBrush? brush) =>
        brush is ISolidColorBrush solid ? $"{solid.Color} at {solid.Opacity:0.##}" : brush?.GetType().Name ?? "none";
}
