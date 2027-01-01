using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Sync.ChangeSpeed;

namespace UITests.Features.Sync.ChangeSpeed;

public class ChangeSpeedWindowTests : TestWithFreshSettings
{
    [Fact]
    public void ReopeningAfterApplyingToSelectedLinesDefaultsToAllAndKeepsSpeed()
    {
        var vm = new ChangeSpeedViewModel();
        var appliedToSelection = false;
        vm.Initialize(true, (_, all, selected, forward) => appliedToSelection = !all && selected && !forward);
        vm.AdjustAll = false;
        vm.AdjustSelectedLines = true;
        vm.SpeedPercent = 99;
        vm.ApplyCommand.Execute(null);
        Assert.True(appliedToSelection);

        var reopened = new ChangeSpeedViewModel();
        reopened.Initialize(true, (_, _, _, _) => { });
        Assert.True(reopened.AdjustAll);
        Assert.False(reopened.AdjustSelectedLines);
        Assert.False(reopened.AdjustSelectedLinesAndForward);
        Assert.Equal(99, reopened.SpeedPercent);
    }

    [AvaloniaFact]
    public void EnterAppliesToAllLinesEvenWhenOneRowIsSelected()
    {
        var first = new SubtitleLineViewModel { StartTime = TimeSpan.FromSeconds(10), EndTime = TimeSpan.FromSeconds(15) };
        var second = new SubtitleLineViewModel { StartTime = TimeSpan.FromSeconds(20), EndTime = TimeSpan.FromSeconds(25) };
        var vm = new ChangeSpeedViewModel();
        vm.Initialize([first, second], [0]);
        var window = new ChangeSpeedWindow(vm);
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var buttons = window.GetVisualDescendants().OfType<Button>().ToList();
            var apply = Assert.Single(buttons, b => b.IsDefault);
            Assert.Same(vm.ApplyCommand, apply.Command);
            Assert.Contains("primary", apply.Classes);
            Assert.DoesNotContain("primary", buttons.Single(b => b.Command == vm.CloseCommand).Classes);
            Assert.True(vm.AdjustAll);

            var speed = window.GetVisualDescendants().OfType<NumericUpDown>().Single();
            var input = speed.GetVisualDescendants().OfType<TextBox>().Single();
            input.Focus();
            input.SelectAll();
            window.KeyTextInput("125");
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();

            Assert.True(window.IsVisible);
            Assert.Equal(TimeSpan.FromSeconds(8), first.StartTime);
            Assert.Equal(TimeSpan.FromSeconds(16), second.StartTime);
        }
        finally
        {
            window.Close();
        }
    }
}
