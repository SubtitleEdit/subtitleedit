using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Tools.BatchConvert;

public class BatchConvertFormatDropDownWidthTests : TestWithFreshSettings
{
    [AvaloniaFact]
    public void TargetFormatDropDown_KeepsItsWidthWhileScrolling()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        using var provider = services.BuildServiceProvider();
        var vm = provider.GetRequiredService<BatchConvertViewModel>();
        var window = new BatchConvertWindow(vm);
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var combo = window.GetVisualDescendants().OfType<ComboBox>()
                .First(c => AutomationProperties.GetName(c) == Se.Language.General.TargetFormat);
            combo.IsDropDownOpen = true;
            Dispatcher.UIThread.RunJobs();

            double WidthAt(int index)
            {
                combo.ScrollIntoView(index);
                Dispatcher.UIThread.RunJobs();
                var item = combo.ContainerFromIndex(index)!;
                item.UpdateLayout();
                return item.FindAncestorOfType<ScrollViewer>()!.Bounds.Width;
            }

            var first = WidthAt(0);
            var longest = vm.TargetFormats.MaxBy(name => name.Length);
            Assert.True(first > 0);
            Assert.Equal(first, WidthAt(vm.TargetFormats.IndexOf(longest!)));
            Assert.Equal(first, WidthAt(vm.TargetFormats.Count - 1));
            combo.IsDropDownOpen = false;
        }
        finally
        {
            window.Close();
        }
    }
}
