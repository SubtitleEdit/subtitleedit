using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Options.Settings;

public class UnicodeButtonSettingsTests
{
    [AvaloniaFact]
    public async Task VisibilityButtonCanBeEnabledIndependentlyOfMarkersAndInsertionButtons()
    {
        using var scope = new FreshSettings();
        var vm = new SettingsViewModel(new StubWindowService(), new FolderHelper());
        _ = new SettingsPage(vm);
        var section = vm.Sections.Single(s => s.Id == nameof(Se.Language.General.Appearance)).Build();
        var toggle = section.GetLogicalDescendants().OfType<CheckBox>().Single(c =>
            AutomationProperties.GetName(c) == Se.Language.Options.Shortcuts.ToggleUnicodeControlCharacters);

        Assert.False(toggle.IsChecked);
        toggle.IsChecked = true;
        Assert.Empty(Se.Settings.Appearance.TextBoxUnicodeButtons);
        await vm.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(BidiControlButton.VisibilityKey, Assert.Single(Se.Settings.Appearance.TextBoxUnicodeButtons));
        Assert.False(Se.Settings.Appearance.ShowUnicodeControlCharacters);
    }
}
