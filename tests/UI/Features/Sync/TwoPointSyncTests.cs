using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Options.Shortcuts;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Sync.TwoPointSync;

namespace UITests.Features.Sync;

public class TwoPointSyncTests
{
    private static List<SubtitleLineViewModel> Lines() => [.. new[] { 2, 6, 10 }.Select(seconds =>
        new SubtitleLineViewModel { StartTime = TimeSpan.FromSeconds(seconds), EndTime = TimeSpan.FromSeconds(seconds + 1) })];

    [Theory]
    [InlineData(true, KeyModifiers.Meta)]
    [InlineData(false, KeyModifiers.Control)]
    public void ShortcutOpensTwoPointSync(bool mac, KeyModifiers modifier)
    {
        var binding = ShortcutsMain.GetDefaultShortcuts(null!, mac)
            .Single(s => s.ActionName == nameof(MainViewModel.ShowTwoPointSyncCommand));
        var manager = new ShortcutManager();
        var command = new RelayCommand(() => { });
        manager.RegisterShortcut(new ShortCut(binding.ActionName, binding.Keys, ShortcutCategory.General, command));
        var key = new KeyEventArgs { Key = Key.D2, KeyModifiers = modifier | KeyModifiers.Shift };
        manager.OnKeyPressed(null, key);
        Assert.Same(command, manager.CheckShortcuts(key, ShortcutCategory.General.ToString()));
    }

    [AvaloniaFact]
    public void DefaultsToFirstAndLastAndOnlyResetsChangedLine()
    {
        var vm = new TwoPointSyncViewModel();
        vm.Initialize(Lines());
        var window = new TwoPointSyncWindow(vm);
        try
        {
            window.Show();
            var pickers = window.GetVisualDescendants().OfType<ComboBox>().ToList();
            Assert.Equal(0, pickers[0].SelectedIndex);
            Assert.Equal(2, pickers[1].SelectedIndex);
            Assert.Equal(TimeSpan.FromSeconds(10), vm.LastTime);
            vm.FirstTime = TimeSpan.FromMilliseconds(2340);
            pickers[1].SelectedIndex = 1;
            Assert.Equal(TimeSpan.FromSeconds(6), vm.LastTime);
            Assert.Equal(TimeSpan.FromMilliseconds(2340), vm.FirstTime);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void AdjustsAllLinesWithoutChangingOriginals()
    {
        var lines = Lines();
        var vm = new TwoPointSyncViewModel();
        vm.Initialize(lines);
        vm.FirstTime = TimeSpan.FromMilliseconds(2340);
        vm.LastTime = TimeSpan.FromMilliseconds(10800);
        vm.OkCommand.Execute(null);
        Assert.Equal(new double[] { 2340, 6570, 10800 }, vm.Result!.Select(l => l.StartTime.TotalMilliseconds));
        Assert.Equal(TimeSpan.FromSeconds(6), lines[1].StartTime);
    }

    [AvaloniaFact]
    public void RejectsSameLineAndReversedTimes()
    {
        var vm = new TwoPointSyncViewModel();
        vm.Initialize(Lines());
        vm.LastIndex = 0;
        vm.OkCommand.Execute(null);
        Assert.Null(vm.Result);
        vm.LastIndex = 2;
        vm.LastTime = TimeSpan.FromSeconds(1);
        vm.OkCommand.Execute(null);
        Assert.Null(vm.Result);
        Assert.NotEmpty(vm.Error);
    }
}
