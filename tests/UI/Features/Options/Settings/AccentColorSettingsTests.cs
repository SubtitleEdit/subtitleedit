using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Options.Settings;

public class AccentColorSettingsTests
{
    [AvaloniaFact]
    public async Task CustomColorIsOptInAndSurvivesReturningToThemeDefaults()
    {
        using var scope = new FreshSettings();
        var vm = new SettingsViewModel(new StubWindowService(), new FolderHelper());
        _ = new SettingsPage(vm);
        var section = vm.Sections.Single(s => s.Id == nameof(Se.Language.General.Appearance)).Build();
        var toggle = section.GetLogicalDescendants().OfType<CheckBox>()
            .Single(c => Equals(c.Content, Se.Language.Options.Settings.UseCustomAccentColor));
        var panel = Assert.IsType<StackPanel>(toggle.Parent);
        var picker = panel.Children.OfType<Button>().Single(b => b is not CheckBox);
        Assert.False(toggle.IsChecked);
        Assert.False(picker.IsEnabled);
        Assert.Equal(Se.Language.Options.Settings.AccentColorHint, ToolTip.GetTip(panel));

        toggle.IsChecked = true;
        Assert.True(picker.IsEnabled);
        vm.DisplayedAccentColor = Colors.CornflowerBlue;
        vm.SelectedTheme = SettingsViewModel.MapThemeToTranslation(UiTheme.ThemeNameMidnightCinema);
        Assert.Equal(Colors.CornflowerBlue, vm.DisplayedAccentColor);
        await vm.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(Colors.CornflowerBlue, Se.Settings.Appearance.CustomAccentColor);

        toggle.IsChecked = false;
        Assert.False(picker.IsEnabled);
        Assert.Equal(UiTheme.MidnightCinemaAccentColor, vm.DisplayedAccentColor);
        await vm.ApplyCommand.ExecuteAsync(null);
        Assert.Null(Se.Settings.Appearance.CustomAccentColor);
        var reopened = new SettingsViewModel(new StubWindowService(), new FolderHelper());
        reopened.UseCustomAccentColor = true;
        Assert.Equal(Colors.CornflowerBlue, reopened.DisplayedAccentColor);
    }

    [AvaloniaFact]
    public void LowContrastAccentIsAdjustedOnlyForDisplayAndRemovedWhenDisabled()
    {
        try
        {
            using var scope = new FreshSettings();
            var appearance = Se.Settings.Appearance;
            appearance.Theme = UiTheme.ThemeNameBrownForest;
            appearance.UseCustomAccentColor = true;
            appearance.AccentColor = "#211C17";
            UiTheme.SetCurrentTheme();
            var app = Application.Current!;
            Assert.True(app.TryGetResource("SystemAccentColor", app.ActualThemeVariant, out var value));
            var adjusted = Assert.IsType<Color>(value);
            Assert.Equal(adjusted, EditorChrome.AccentColorValue);
            Assert.True(UiTheme.GetContrastRatio(adjusted, UiTheme.GetThemeBackgroundColor()) >= 3);
            Assert.Equal("#211C17", appearance.AccentColor);

            appearance.UseCustomAccentColor = false;
            UiTheme.SetCurrentTheme();
            Assert.True(app.TryGetResource("SystemAccentColor", app.ActualThemeVariant, out value));
            Assert.Equal(UiTheme.GetThemeAccentColor(appearance.Theme), Assert.IsType<Color>(value));
        }
        finally
        {
            UiTheme.SetCurrentTheme();
        }
    }
}
