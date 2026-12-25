using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Edit;

public class MultipleReplaceLayoutTests
{
    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private static MultipleReplaceViewModel Open()
    {
        var vm = new MultipleReplaceViewModel(new WindowService(new NullServiceProvider()), new FileHelper());
        vm.Initialize(new Subtitle());
        var window = new MultipleReplaceWindow(vm) { Width = 1600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        return vm;
    }

    [AvaloniaFact]
    public void CompactDefaultsAdaptToNarrowWindowWithoutSavingAutomaticWidths()
    {
        var previous = Se.Settings;
        Se.Settings = new Se();
        try
        {
            var vm = Open();
            try
            {
                Assert.Equal(220, vm.RulesTable.Columns[3].ActualWidth);
                Assert.Equal(220, vm.RulesTable.Columns[4].ActualWidth);
                Assert.True(vm.RulesTable.Columns[6].ActualWidth > 220);
                Assert.Equal(300, vm.FixesTable!.Columns[2].ActualWidth);
                Assert.Equal(300, vm.FixesTable.Columns[3].ActualWidth);

                vm.Window!.Width = 850;
                Dispatcher.UIThread.RunJobs();
                vm.Window.UpdateLayout();
                Assert.True(vm.RulesTable.Columns[3].Width.IsStar);
                Assert.True(vm.FixesTable.Columns[2].Width.IsStar);
            }
            finally
            {
                vm.Window!.Close();
            }

            Assert.Empty(Se.Settings.Edit.MultipleReplace.ColumnWidths);
        }
        finally
        {
            Se.Settings = previous;
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void CustomWidthsFollowRememberWindowSetting(bool remember)
    {
        var previous = Se.Settings;
        Se.Settings = new Se();
        try
        {
            Se.Settings.General.RememberPositionAndSize = remember;
            var widths = Se.Settings.Edit.MultipleReplace.ColumnWidths;
            widths["RuleNumber"] = 91;
            var vm = Open();
            try
            {
                Assert.Equal(remember ? 91 : 56, vm.RulesTable.Columns[2].ActualWidth);
                vm.RulesTable.Columns[2].Width = new GridLength(56);
                vm.RulesTable.Columns[3].Width = new GridLength(357);
                vm.FixesTable!.Columns[3].Width = new GridLength(385);
                vm.Window!.Width = 1400;
                Dispatcher.UIThread.RunJobs();
            }
            finally
            {
                vm.Window!.Close();
            }

            vm = Open();
            try
            {
                Assert.Equal(remember ? 357 : 220, vm.RulesTable.Columns[3].ActualWidth);
                Assert.Equal(remember ? 385 : 300, vm.FixesTable!.Columns[3].ActualWidth);
                Assert.Equal(remember ? 2 : 1, widths.Count);
                Assert.Equal(!remember, widths.ContainsKey("RuleNumber"));
            }
            finally
            {
                vm.Window!.Close();
            }
        }
        finally
        {
            Se.Settings = previous;
        }
    }
}
