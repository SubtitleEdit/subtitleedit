using Avalonia.Media;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Logic.Plugins;

/// <summary>
/// Builds <see cref="PluginThemeColors"/> for the currently active Subtitle Edit theme.
/// Dark colors come from <see cref="SeAppearance"/> (Nord and Midnight Cinema have their own); Classic/Pastel/Sakura/Light use the same
/// hard-coded palettes as <see cref="UiTheme"/>.
/// </summary>
internal static class PluginThemeColorsFactory
{
    public static PluginThemeColors Build()
    {
        var appearance = Se.Settings.Appearance;
        var themeName = UiTheme.ThemeName;
        var isDark = UiTheme.IsDarkThemeEnabled();

        Color background;
        Color foreground;

        var palette = UiTheme.GetStudioPalette(themeName);
        if (palette != null)
        {
            background = palette.Background;
            foreground = palette.Foreground;
        }
        else if (isDark)
        {
            background = UiTheme.GetDarkThemeBackgroundColor();
            foreground = UiTheme.GetDarkThemeForegroundColor();
        }
        else if (themeName == UiTheme.ThemeNameClassic)
        {
            background = Color.FromRgb(236, 233, 216);
            foreground = Color.FromRgb(0, 0, 0);
        }
        else if (themeName == UiTheme.ThemeNamePastel)
        {
            background = Color.FromRgb(240, 235, 255);
            foreground = Color.FromRgb(0, 0, 0);
        }
        else if (themeName == UiTheme.ThemeNameSakura)
        {
            background = UiTheme.SakuraBackgroundColor;
            foreground = UiTheme.SakuraForegroundColor;
        }
        else
        {
            background = Color.FromRgb(255, 255, 255);
            foreground = Color.FromRgb(0, 0, 0);
        }

        // A plugin paints its window with these colors. A custom dark background with alpha
        // below 255 (from the color picker or an SE 4 settings import) makes a Windows plugin
        // window see-through, showing SE's grid and video behind its controls (#17522), so
        // plugins always get opaque colors.
        background = Opaque(background);
        foreground = Opaque(foreground);
        var accent = appearance.CustomAccentColor is { } custom
            ? UiTheme.GetVisibleAccent(custom, background)
            : UiTheme.GetThemeAccentColor(themeName);

        return new PluginThemeColors
        {
            IsDark = isDark,
            BackgroundColor = background.FromColorToHex(),
            ForegroundColor = foreground.FromColorToHex(),
            AccentColor = accent?.FromColorToHex() ?? appearance.FocusedButtonBackgroundColor,
            BackgroundColorLighter = UiUtil.LightenColor(background, 5).FromColorToHex(),
            BackgroundColorHeader = (palette?.Header ?? UiUtil.LightenColor(background, 15)).FromColorToHex(),
            BookmarkColor = appearance.BookmarkColor,
        };
    }

    private static Color Opaque(Color color) => Color.FromRgb(color.R, color.G, color.B);
}
