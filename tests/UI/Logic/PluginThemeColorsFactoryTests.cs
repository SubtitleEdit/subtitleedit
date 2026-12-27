using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Plugins;

namespace UITests.Logic;

/// <summary>
/// Plugins paint their window with the theme colors SE sends. A dark background with alpha
/// below 255 made every plugin window see-through on Windows (#17522).
/// </summary>
public class PluginThemeColorsFactoryTests
{
    [AvaloniaFact]
    public void Build_DarkThemeWithTranslucentBackground_SendsOpaqueColors()
    {
        var appearance = Se.Settings.Appearance;
        var savedTheme = appearance.Theme;
        var savedBackground = appearance.DarkModeBackgroundColor;
        var savedForeground = appearance.DarkModeForegroundColor;
        try
        {
            appearance.Theme = UiTheme.ThemeNameDark;
            appearance.DarkModeBackgroundColor = "#00212121";
            appearance.DarkModeForegroundColor = "#80DCDCDC";

            var colors = PluginThemeColorsFactory.Build();

            Assert.True(colors.IsDark);
            Assert.Equal("#FF212121", colors.BackgroundColor);
            Assert.Equal("#FFDCDCDC", colors.ForegroundColor);
            Assert.StartsWith("#FF", colors.BackgroundColorLighter);
            Assert.StartsWith("#FF", colors.BackgroundColorHeader);
        }
        finally
        {
            appearance.Theme = savedTheme;
            appearance.DarkModeBackgroundColor = savedBackground;
            appearance.DarkModeForegroundColor = savedForeground;
        }
    }

    /// <summary>
    /// Themes with a palette of their own send its accent, not the blue of the focused button setting.
    /// </summary>
    [AvaloniaTheory]
    [InlineData(UiTheme.ThemeNameNord, "#FF5E81AC")]
    [InlineData(UiTheme.ThemeNamePastel, "#FF8E6FD8")]
    [InlineData(UiTheme.ThemeNameMidnightCinema, "#FFE8A33D")]
    [InlineData(UiTheme.ThemeNameSakura, "#FFD9466F")]
    [InlineData(UiTheme.ThemeNameBrownForest, "#FFE5B77E")]
    [InlineData(UiTheme.ThemeNameLight, "#63123456")]
    [InlineData(UiTheme.ThemeNameDark, "#63123456")]
    [InlineData(UiTheme.ThemeNameClassic, "#63123456")]
    public void Build_SendsTheAccentOfTheTheme(string theme, string expected)
    {
        var appearance = Se.Settings.Appearance;
        var savedTheme = appearance.Theme;
        var savedAccent = appearance.FocusedButtonBackgroundColor;
        try
        {
            appearance.Theme = theme;
            appearance.FocusedButtonBackgroundColor = "#63123456";

            Assert.Equal(expected, PluginThemeColorsFactory.Build().AccentColor);
        }
        finally
        {
            appearance.Theme = savedTheme;
            appearance.FocusedButtonBackgroundColor = savedAccent;
        }
    }
}
