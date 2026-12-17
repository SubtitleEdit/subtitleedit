using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Tools.AiReview;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.ValueConverters;
using System.Globalization;

namespace UITests.Logic;

public class StudioThemeTests
{
    [AvaloniaFact]
    public void StatusBadgesStayReadableOverSelectedRowsAcrossThemes()
    {
        static void Check(object? text, object? fill)
        {
            var foreground = Assert.IsAssignableFrom<ISolidColorBrush>(text);
            var background = Assert.IsAssignableFrom<ISolidColorBrush>(fill);
            Assert.Equal(byte.MaxValue, background.Color.A);
            Assert.Equal(1d, background.Opacity);
            AssertContrast(foreground.Color, background.Color, 4.5);
        }

        var savedTheme = Se.Settings.Appearance.Theme;
        try
        {
            var converter = new BatchConvertStatusColorConverter();
            // Keep the same brushes as a realized row would when the theme changes.
            var badges = new System.Collections.Generic.List<(object? Text, object? Fill)>();
            var general = Se.Language.General;
            foreach (var status in new[] { general.Converted, general.Cancelled, general.NoSubtitlesFound })
            {
                badges.Add((converter.Convert(status, typeof(IBrush), null, CultureInfo.InvariantCulture),
                    converter.Convert(status, typeof(IBrush), "background", CultureInfo.InvariantCulture)));
            }

            foreach (var category in System.Enum.GetValues<ReviewCategory>())
            {
                var item = new ReviewSuggestionItem { Category = category };
                badges.Add((item.CategoryBrush, item.CategoryBackgroundBrush));
            }

            foreach (var theme in UiTheme.CycleThemeNames)
            {
                Se.Settings.Appearance.Theme = theme;
                UiTheme.SetCurrentTheme();
                foreach (var (text, fill) in badges)
                {
                    Check(text, fill);
                }
            }
        }
        finally
        {
            Se.Settings.Appearance.Theme = savedTheme;
            UiTheme.SetCurrentTheme();
        }
    }

    [AvaloniaTheory]
    [InlineData(UiTheme.ThemeNameLight, 0x61, 0xa9, 0xe2)]
    [InlineData(UiTheme.ThemeNameClassic, 0x59, 0xa0, 0xd2)]
    public void SelectedTimingErrorRemainsReadableOnHover(string theme, byte red, byte green, byte blue)
    {
        var savedTheme = Se.Settings.Appearance.Theme;
        try
        {
            Se.Settings.Appearance.Theme = theme;
            UiTheme.SetCurrentTheme();
            var values = new object?[] { new SolidColorBrush(Color.FromArgb(50, 255, 0, 0)), true };
            var fill = SelectedRowErrorBrushConverter.Instance.Convert(values, typeof(IBrush), null, CultureInfo.InvariantCulture);
            var text = ErrorCellForegroundConverter.Instance.Convert(values, typeof(IBrush), null, CultureInfo.InvariantCulture);
            var background = ColorLegibility.CompositeOver(Assert.IsAssignableFrom<ISolidColorBrush>(fill).Color, Color.FromRgb(red, green, blue));
            AssertContrast(Assert.IsAssignableFrom<ISolidColorBrush>(text).Color, background, 4.5);
        }
        finally
        {
            Se.Settings.Appearance.Theme = savedTheme;
            UiTheme.SetCurrentTheme();
        }
    }

    [AvaloniaTheory]
    [InlineData(UiTheme.ThemeNameDark)]
    [InlineData(UiTheme.ThemeNameNord)]
    public void SelectedRowHoverPreservesTextContrast(string theme)
    {
        var appearance = Se.Settings.Appearance;
        var savedTheme = appearance.Theme;
        try
        {
            appearance.Theme = theme;
            UiTheme.SetCurrentTheme();
            var hover = Assert.IsAssignableFrom<ISolidColorBrush>(FindResource("SystemControlHighlightListAccentMediumBrush"));
            AssertContrast(UiTheme.GetThemeForegroundColor(), hover.Color, 4.5);
        }
        finally
        {
            appearance.Theme = savedTheme;
            UiTheme.SetCurrentTheme();
        }
    }

    [AvaloniaFact]
    public void ButtonContentFollowsHoverAndDisabledColorsAcrossThemes()
    {
        var appearance = Se.Settings.Appearance;
        var savedTheme = appearance.Theme;
        try
        {
            foreach (var theme in UiTheme.CycleThemeNames)
            {
                appearance.Theme = theme;
                UiTheme.SetCurrentTheme();
                var window = new Window();
                try
                {
                    EditorChrome.ApplyWindow(window, EditorWindowStyles.ToolToggles | EditorWindowStyles.MuteDisabledPrimary);
                    var label = new TextBlock { Text = "Enable VAD" };
                    var toggle = new ToggleButton { Classes = { "tool" }, Content = label, IsChecked = true };
                    var primary = new Button { Classes = { "primary" }, Content = "Apply" }.WithIconRight("fa-solid fa-arrow-right");
                    window.Content = new StackPanel { Children = { toggle, primary } };
                    window.Show();

                    ((IPseudoClasses)toggle.Classes).Set(":pointerover", true);
                    Assert.Same(EditorChrome.OnAccentBrush, label.Foreground);
                    ((IPseudoClasses)toggle.Classes).Set(":pointerover", false);
                    toggle.IsEnabled = false;
                    primary.IsEnabled = false;
                    Assert.Same(EditorChrome.StrongTextBrush, label.Foreground);
                    var panel = Assert.IsType<StackPanel>(primary.Content);
                    var text = Assert.IsAssignableFrom<TextBlock>(panel.Children[0]);
                    Assert.Same(EditorChrome.DimTextBrush, text.Foreground);
                    var foreground = Assert.IsAssignableFrom<ISolidColorBrush>(text.Foreground);
                    var background = Assert.IsAssignableFrom<ISolidColorBrush>(EditorChrome.HoverBrush);
                    Assert.True(UiTheme.GetContrastRatio(foreground.Color, background.Color) >= 4.5, theme);
                    toggle.IsEnabled = true;
                    primary.IsEnabled = true;
                    Assert.Same(EditorChrome.OnAccentBrush, label.Foreground);
                    Assert.Same(EditorChrome.OnAccentBrush, text.Foreground);
                }
                finally
                {
                    window.Close();
                }
            }
        }
        finally
        {
            appearance.Theme = savedTheme;
            UiTheme.SetCurrentTheme();
        }
    }

    [AvaloniaFact]
    public void BrownForest_SelectedToolLabelsAndIconsFollowTheAccent()
    {
        var appearance = Se.Settings.Appearance;
        var savedTheme = appearance.Theme;
        var window = new Window();
        try
        {
            appearance.Theme = UiTheme.ThemeNameBrownForest;
            UiTheme.SetCurrentTheme();
            EditorChrome.ApplyWindow(window, EditorWindowStyles.ToolToggles);
            var single = new TextBlock { Text = "Single mode" };
            var batch = new TextBlock { Text = "Batch mode" };
            var icon = new Optris.Icons.Avalonia.Icon { Value = "fa-solid fa-font" };
            var first = new Button { Classes = { "tool", "active" }, Content = single };
            var second = new Button { Classes = { "tool" }, Content = new StackPanel { Children = { icon, batch } } };
            var label = new TextBlock { Text = "B" };
            var toggle = new ToggleButton { Classes = { "tool" }, Content = label };
            var primary = new Button { Classes = { "primary" }, Content = "Apply" }.WithIconRight("fa-solid fa-arrow-right");
            window.Content = new StackPanel { Children = { first, second, toggle, primary } };
            window.Show();

            var panel = Assert.IsType<StackPanel>(primary.Content);
            Assert.Same(EditorChrome.OnAccentBrush, Assert.IsAssignableFrom<TextBlock>(panel.Children[0]).Foreground);
            Assert.Equal(Colors.Black, Assert.IsAssignableFrom<ISolidColorBrush>(single.Foreground).Color);
            Assert.NotSame(EditorChrome.OnAccentBrush, batch.Foreground);
            first.Classes.Remove("active");
            second.Classes.Add("active");
            toggle.IsChecked = true;

            Assert.NotSame(EditorChrome.OnAccentBrush, single.Foreground);
            Assert.Same(EditorChrome.OnAccentBrush, batch.Foreground);
            Assert.Same(EditorChrome.OnAccentBrush, icon.Foreground);
            Assert.Same(EditorChrome.OnAccentBrush, label.Foreground);
            toggle.IsChecked = false;
            Assert.NotSame(EditorChrome.OnAccentBrush, label.Foreground);
        }
        finally
        {
            window.Close();
            appearance.Theme = savedTheme;
            UiTheme.SetCurrentTheme();
        }
    }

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
