using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic;

public class StudioThemeTests
{
    [AvaloniaFact]
    public void BrownForestUsesItsOwnReadablePalette()
    {
        var appearance = Se.Settings.Appearance;
        var savedTheme = appearance.Theme;
        try
        {
            appearance.Theme = UiTheme.ThemeNameBrownForest;
            UiTheme.SetCurrentTheme();

            var palette = Assert.IsType<UiTheme.StudioPalette>(UiTheme.GetStudioPalette(appearance.Theme));
            Assert.Equal(ThemeVariant.Dark, Application.Current!.RequestedThemeVariant);
            Assert.Equal(palette.Background, UiTheme.GetThemeBackgroundColor());
            Assert.Equal(palette.Foreground, UiTheme.GetThemeForegroundColor());
            foreach (var surface in new[] { palette.Background, palette.Header, palette.Toolbar, palette.Menu, palette.Selection, palette.Stripe, palette.Field })
            {
                AssertContrast(palette.Foreground, surface, 7);
            }

            AssertContrast(palette.OnAccent, palette.Accent, 4.5);
            AssertContrast(palette.Accent, palette.Selection, 3);
            AssertContrast(palette.Accent, palette.Background, 3);
            AssertContrast(palette.Border, palette.Field, 3);
            Assert.Equal(palette.Field, EditorChrome.Palette.Field);
            Assert.Equal(palette.Border, EditorChrome.Palette.FieldBorder);
            Assert.Equal(palette.Selection, Assert.IsType<SolidColorBrush>(
                FindResource("SystemControlHighlightListAccentLowBrush")).Color);

            // Switching back must not leave the custom row selection brush installed.
            appearance.Theme = UiTheme.ThemeNameLight;
            UiTheme.SetCurrentTheme();
            Assert.NotEqual(palette.Selection, (FindResource("SystemControlHighlightListAccentLowBrush") as ISolidColorBrush)?.Color);
        }
        finally
        {
            appearance.Theme = savedTheme;
            UiTheme.SetCurrentTheme();
        }
    }

    [AvaloniaFact]
    public void BrownForestWaveformSubtitleFillsAreTranslucentInBothStates()
    {
        var appearance = Se.Settings.Appearance;
        var savedTheme = appearance.Theme;
        try
        {
            appearance.Theme = UiTheme.ThemeNameBrownForest;
            var waveform = new AudioVisualizer();
            WaveformColors.Current.ApplyTo(waveform);

            var normal = waveform.ParagraphBackground;
            var selected = waveform.ParagraphSelectedBackground;
            Assert.InRange(normal.A, 1, 254);
            Assert.InRange(selected.A, 1, 254);
            Assert.True(selected.A > normal.A);
            Assert.True(selected.G > selected.R);
        }
        finally
        {
            appearance.Theme = savedTheme;
        }
    }

    [AvaloniaTheory]
    [InlineData("Fjord", UiTheme.ThemeNameBrownForest)]
    [InlineData("Sandstone", UiTheme.ThemeNameLight)]
    public void RemovedThemeSettingsSelectASupportedTheme(string oldTheme, string currentTheme)
    {
        var appearance = Se.Settings.Appearance;
        var savedTheme = appearance.Theme;
        try
        {
            appearance.Theme = oldTheme;
            UiTheme.SetCurrentTheme();
            Assert.Equal(currentTheme, appearance.Theme);
            Assert.DoesNotContain(oldTheme, UiTheme.CycleThemeNames);
        }
        finally
        {
            appearance.Theme = savedTheme;
            UiTheme.SetCurrentTheme();
        }
    }

    private static void AssertContrast(Color foreground, Color background, double minimum)
    {
        var ratio = UiTheme.GetContrastRatio(foreground, background);
        Assert.True(ratio >= minimum, $"{foreground} on {background}: {ratio:F2}:1, expected at least {minimum}:1");
    }

    private static object? FindResource(string key) =>
        Application.Current!.TryGetResource(key, Application.Current.ActualThemeVariant, out var value) ? value : null;
}
