using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Logic.Config;
using UITests;

namespace Tests.Features.Main;

public class WaveformToolbarAppearanceTests
{
    [AvaloniaFact]
    public void SpeedAndSeekAmount_AreVisibleBeforeHover()
    {
        static bool IsVisible(IBrush? brush) => brush is { Opacity: > 0 } and not ISolidColorBrush { Color.A: 0 };

        using var settings = new FreshSettings();
        Se.Settings.Waveform.ShowToolbar = true;
        Se.Settings.Waveform.ToolbarItems.Single(i => i.Type == SeWaveformToolbarItemType.VideoSeek).IsVisible = true;

        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        using var provider = services.BuildServiceProvider();
        var window = new Window { Width = 1200, Height = 250 };
        var vm = provider.GetRequiredService<MainViewModel>();
        try
        {
            var waveform = InitWaveform.MakeWaveform(vm);
            window.DataContext = vm;
            window.Content = waveform;
            window.Show();
            window.UpdateLayout();

            var pickers = waveform.GetLogicalDescendants().OfType<ComboBox>().ToList();
            var seek = string.Format(Se.Language.Main.Waveform.SeekAmountHint, string.Empty).TrimEnd();
            foreach (var name in new[] { Se.Language.General.PlaybackSpeed, seek })
            {
                var picker = pickers.Single(c => AutomationProperties.GetName(c) == name);
                Assert.True(picker.IsEffectivelyVisible);
                Assert.True(IsVisible(picker.Background), $"{name} needs a visible background");
                Assert.True(picker.BorderThickness.Top > 0 && IsVisible(picker.BorderBrush), $"{name} needs a visible border");
            }
        }
        finally
        {
            window.Close();
            vm.ReleaseAfterClosed();
        }
    }
}
