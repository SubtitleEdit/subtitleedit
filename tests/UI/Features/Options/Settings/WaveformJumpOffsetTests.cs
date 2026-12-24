using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Options.Settings;

public class WaveformJumpOffsetTests
{
    [AvaloniaFact]
    public async Task OffsetIsEditableOnlyForLeftAlignmentAndSavedOnApply()
    {
        using var scope = new FreshSettings();
        var vm = new SettingsViewModel(new StubWindowService(), new FolderHelper());
        _ = new SettingsPage(vm);
        var section = vm.Sections.Single(s => s.Id == nameof(Se.Language.General.WaveformSpectrogram)).Build();
        var mode = section.GetLogicalDescendants().OfType<ComboBox>()
            .Single(c => c.Items.Contains(Se.Language.Options.Settings.WaveformNearLeftEdge));
        var offset = section.GetLogicalDescendants().OfType<NumericUpDown>()
            .Single(n => (AutomationProperties.GetLabeledBy(n) as TextBlock)?.Text == Se.Language.Options.Settings.WaveformJumpOffsetPercent);
        Assert.Equal(0m, offset.Minimum);
        Assert.Equal(90m, offset.Maximum);
        Assert.False(offset.IsEnabled);
        Assert.Equal(7m, offset.Value);

        mode.SelectedIndex = (int)WaveformJumpPosition.NearLeftEdge;
        Assert.True(offset.IsEnabled);
        offset.Value = 35;
        mode.SelectedIndex = (int)WaveformJumpPosition.CenterSubtitle;
        Assert.False(offset.IsEnabled);
        Assert.Equal(7, Se.Settings.Waveform.JumpOffsetPercent);

        await vm.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(35, Se.Settings.Waveform.JumpOffsetPercent);
        Assert.Equal(WaveformJumpPosition.CenterSubtitle, Se.Settings.Waveform.JumpPosition);
    }
}
