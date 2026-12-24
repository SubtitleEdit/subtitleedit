using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Features.Options.Settings.WaveformToolbarItems;
using Nikse.SubtitleEdit.Logic.Config;
using Item = Nikse.SubtitleEdit.Logic.Config.SeWaveformToolbarItemType;

namespace UITests.Features.Options;

public class WaveformToolbarDialogTests
{
    [AvaloniaFact]
    public void SelectionExplainsConditionalButtonsAndDisablesUnusedFields()
    {
        using var scope = new FreshSettings();
        var vm = new WaveformToolbarItemsViewModel();
        vm.Initialize(new SeWaveform().ToolbarItems);
        var dialog = new WaveformToolbarItemsWindow(vm);
        try
        {
            dialog.Show();
            void Select(Item type) => vm.SelectedToolbarItem = vm.ToolbarItems.Single(item => item.Type == type);
            var fields = dialog.GetVisualDescendants().OfType<NumericUpDown>().Where(n => n.IsEffectivelyVisible).ToArray();
            Assert.Equal(3, fields.Length);

            Select(Item.TimelineTrackGrouping);
            var hint = Assert.Single(dialog.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text?.Contains(Se.Language.Waveform.ShowTimelineTracks) == true);
            Select(Item.EditOriginalTiming);
            Assert.Equal(Se.Language.Waveform.EditOriginalTimingToolbarHint, hint.Text);
            Select(Item.LineBreak1);
            Assert.True(string.IsNullOrEmpty(hint.Text));
            Assert.All(fields, field => Assert.False(field.IsEffectivelyEnabled));
            Select(Item.VideoPositionSlider);
            Assert.False(fields[0].IsEffectivelyEnabled);
            Assert.All(fields.Skip(1), field => Assert.True(field.IsEffectivelyEnabled));
            Select(Item.Play);
            Assert.All(fields, field => Assert.True(field.IsEffectivelyEnabled));
            vm.OkCommand.Execute(null);
            Assert.False(vm.HasChanges);
        }
        finally
        {
            if (dialog.IsVisible)
            {
                dialog.Close();
            }
        }
    }
}
