using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Options.Settings;

public class NVivoExportSettingsTests
{
    [AvaloniaFact]
    public async Task TenthsAreOptInAndApplyToTheNextExport()
    {
        using var scope = new FreshSettings();
        var vm = new SettingsViewModel(new StubWindowService(), new FolderHelper());
        _ = new SettingsPage(vm);
        var section = vm.Sections.Single(s => s.Id == nameof(Se.Language.General.SubtitleFormats)).Build();
        var toggle = section.GetLogicalDescendants().OfType<ToggleSwitch>().Single(t =>
            (AutomationProperties.GetLabeledBy(t) as TextBlock)?.Text == Se.Language.Options.Settings.NVivoExportTenths);
        Assert.False(toggle.IsChecked);
        var format = new NVivoTranscript();
        var source = new Subtitle { Paragraphs = { new Paragraph("One", 1250, 2345) { Actor = "HOST:" } } };
        toggle.IsChecked = true;
        Assert.Equal("00:01.250\tHOST:\tOne", format.ToText(source, ""));
        await vm.ApplyCommand.ExecuteAsync(null);

        var saved = JsonSerializer.Deserialize(File.ReadAllText(Se.GetSettingsFilePath()), SeJsonContext.Default.Se)!;
        Assert.True(saved.Formats.NVivoExportTenths);
        Assert.Equal("00:00:01.3\tHOST:\tOne", format.ToText(source, ""));

        var reopened = new SettingsViewModel(new StubWindowService(), new FolderHelper());
        Assert.True(reopened.NVivoExportTenths);
        reopened.NVivoExportTenths = false;
        await reopened.ApplyCommand.ExecuteAsync(null);
        Assert.Equal("00:01.250\tHOST:\tOne", format.ToText(source, ""));
    }
}
