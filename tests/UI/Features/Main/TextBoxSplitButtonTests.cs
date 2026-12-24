using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

public class TextBoxSplitButtonTests
{
    [AvaloniaFact]
    public void SplitMenu_HasOnlyTheSplitItems_WithLiveSpellCheckOn()
    {
        TextBoxButtonTestHelper.Run(Se.Language.Main.SplitHint, (window, vm, button) =>
        {
            TextBoxButtonTestHelper.Click(window, vm.EditTextBox.ContentControl);
            TextBoxButtonTestHelper.Click(window, button);

            var flyout = (MenuFlyout)button.Flyout!;
            Assert.True(flyout.IsOpen);
            Assert.Equal(
                new object?[] { Se.Language.General.SplitLineAtVideoAndTextBoxPosition, Se.Language.General.SplitLineAtTextBoxCursorPosition },
                flyout.Items.Select(i => (i as MenuItem)?.Header));
            Assert.False(((MenuItem)flyout.Items[0]!).IsVisible); // no video loaded
        });
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void KeyboardSplit_UsesTheTextBoxThatLastHadFocus(bool original)
    {
        TextBoxButtonTestHelper.Run(Se.Language.Main.SplitHint, (window, vm, button) =>
        {
            var flyout = (MenuFlyout)button.Flyout!;

            // Open once with the mouse from the other box - that must not decide the next split.
            (original ? vm.EditTextBox : vm.EditTextBoxOriginal).Focus();
            Dispatcher.UIThread.RunJobs();
            TextBoxButtonTestHelper.Click(window, button);
            Assert.True(flyout.IsOpen);
            flyout.Hide();
            Dispatcher.UIThread.RunJobs();

            var box = original ? vm.EditTextBoxOriginal : vm.EditTextBox;
            box.Focus();
            box.Select(3, 0);
            Dispatcher.UIThread.RunJobs();
            Assert.True(box.IsFocused);

            button.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.True(flyout.IsOpen);

            ((MenuItem)flyout.Items[1]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(2, vm.Subtitles.Count);
            Assert.Equal(!original, vm.Subtitles[0].Text == "One");
            Assert.Equal(original, vm.Subtitles[0].OriginalText == "Uno");
        });
    }
}
