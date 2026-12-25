using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Options.Settings;

public class ActorPreviewSettingsTests
{
    [AvaloniaFact]
    public async Task ActorOptionsPersistOnlyOnApply()
    {
        using var scope = new FreshSettings();
        var vm = new SettingsViewModel(new StubWindowService(), new FolderHelper());
        _ = new SettingsPage(vm);
        var section = vm.Sections.Single(s => s.Id == nameof(Se.Language.General.VideoPlayer)).Build();
        var choices = section.GetLogicalDescendants().OfType<ComboBox>().ToList();
        var labels = Se.Language.Options.Settings;
        var position = choices.Single(c => c.Items.Contains(labels.AboveSubtitle));
        var colors = choices.Single(c => c.Items.Contains(labels.ActorNameAndText));
        var size = section.GetLogicalDescendants().OfType<NumericUpDown>()
            .Single(n => (AutomationProperties.GetLabeledBy(n) as TextBlock)?.Text == labels.ActorNameSize);
        Assert.Equal(75m, size.Value);
        Assert.Equal(labels.ActorDisplayOff, position.SelectedItem);
        Assert.Equal(labels.ActorDisplayOff, colors.SelectedItem);

        position.SelectedItem = labels.BeforeSubtitle;
        colors.SelectedItem = labels.ActorNameAndText;
        size.Value = 85;
        Assert.Equal(ActorNamePosition.Off, Se.Settings.Video.PreviewActorName);
        await vm.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(ActorNamePosition.Before, Se.Settings.Video.PreviewActorName);
        Assert.Equal(ActorColorMode.Both, Se.Settings.Video.PreviewActorColors);
        Assert.Equal(85, Se.Settings.Video.PreviewActorNameSize);
    }
}
