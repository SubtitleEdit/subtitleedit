using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic;

/// <summary>
/// Midnight Cinema's row selection was Fluent's translucent amber, a mid brown the cream text
/// reached only 3.9:1 on (#17584). It now installs solid deep ambers.
/// </summary>
public class MidnightCinemaSelectionTests
{
    [AvaloniaFact]
    public void SelectedRowBrushes_AreReadable_AndRemovedOnThemeSwitch()
    {
        var appearance = Se.Settings.Appearance;
        var savedTheme = appearance.Theme;
        try
        {
            appearance.Theme = UiTheme.ThemeNameMidnightCinema;
            UiTheme.SetCurrentTheme();

            var foreground = UiTheme.GetThemeForegroundColor();
            AssertBrush("SystemControlHighlightListAccentLowBrush", UiTheme.MidnightCinemaSelectedRowColor, foreground, 7);
            AssertBrush("SystemControlHighlightListAccentMediumBrush", UiTheme.MidnightCinemaSelectedRowHoverColor, foreground, 4.5);
            AssertBrush("SystemControlHighlightListAccentHighBrush", UiTheme.MidnightCinemaSelectedRowPressedColor, foreground, 4.5);

            appearance.Theme = UiTheme.ThemeNameDark;
            UiTheme.SetCurrentTheme();
            Assert.NotEqual(UiTheme.MidnightCinemaSelectedRowColor,
                (FindResource("SystemControlHighlightListAccentLowBrush") as ISolidColorBrush)?.Color);
        }
        finally
        {
            appearance.Theme = savedTheme;
            UiTheme.SetCurrentTheme();
        }
    }

    private static void AssertBrush(string key, Color expected, Color foreground, double minimum)
    {
        var color = Assert.IsAssignableFrom<ISolidColorBrush>(FindResource(key)).Color;
        Assert.Equal(expected, color);
        var ratio = UiTheme.GetContrastRatio(foreground, color);
        Assert.True(ratio >= minimum, $"{key}: {ratio:F2}:1, expected at least {minimum}:1");
    }

    private static object? FindResource(string key) =>
        Application.Current!.TryGetResource(key, Application.Current.ActualThemeVariant, out var value) ? value : null;
}
