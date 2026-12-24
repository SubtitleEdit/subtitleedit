using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Features.Shared.PickFontName;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

public class TextBoxFontButtonTests
{
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void FontMenu_FormatsOnlyTheSelectionInTheLastFocusedEditor(bool original, bool size)
    {
        TextBoxButtonTestHelper.Run(Se.Language.Main.FontHint, (window, vm, button) =>
        {
            var target = original ? vm.EditTextBoxOriginal : vm.EditTextBox;
            var other = original ? vm.EditTextBox : vm.EditTextBoxOriginal;
            var before = other.Text;
            other.Focus();
            target.Focus();
            target.Select(0, 3);
            var text = target.Text!;
            Choose(window, button, size);
            if (!size)
            {
                ConfirmFont(window);
            }

            var attribute = size ? "size=\"32\"" : "face=\"Arial\"";
            Assert.Equal($"<font {attribute}>{text[..3]}</font>{text[3..]}", target.Text);
            Assert.Equal(before, other.Text);
        });
    }

    [AvaloniaTheory]
    [InlineData(false, "<font face=\"Arial\">One</font>")]
    [InlineData(true, @"{\fnArial\b1}One")]
    public void CancelFontPicker_LeavesFormattingIntact(bool ass, string text)
    {
        TextBoxButtonTestHelper.Run(Se.Language.Main.FontHint, (window, vm, button) =>
        {
            if (ass)
            {
                vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f.Name == "Advanced Sub Station Alpha");
                Dispatcher.UIThread.RunJobs();
            }

            vm.EditTextBox.Text = text;
            vm.EditTextBox.Focus();
            Choose(window, button, false);
            Assert.Single(window.OwnedWindows).Close();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(text, vm.EditTextBox.Text);
        });
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReadOnlyOriginal_DoesNotChangeEitherEditor(bool size)
    {
        TextBoxButtonTestHelper.Run(Se.Language.Main.FontHint, (window, vm, button) =>
        {
            vm.IsOriginalReadOnly = true;
            Dispatcher.UIThread.RunJobs();
            vm.EditTextBoxOriginal.Focus();
            Assert.True(vm.EditTextBoxOriginal.IsFocused);
            var original = vm.EditTextBoxOriginal.Text;
            var translation = vm.EditTextBox.Text;
            Choose(window, button, size);
            Assert.Empty(window.OwnedWindows);
            Assert.Equal(original, vm.EditTextBoxOriginal.Text);
            Assert.Equal(translation, vm.EditTextBox.Text);
        });
    }

    [AvaloniaTheory]
    [InlineData(true, @"{\b1\fs20}One", @"{\fs32}{\b1}One")]
    [InlineData(false, @"{\fnOther\b1}One", @"{\fnArial}{\b1}One")]
    public void FontMenu_PreservesBoldInCombinedAssBlock(bool size, string input, string expected)
    {
        TextBoxButtonTestHelper.Run(Se.Language.Main.FontHint, (window, vm, button) =>
        {
            vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f.Name == "Advanced Sub Station Alpha");
            Dispatcher.UIThread.RunJobs();
            vm.EditTextBox.Text = input;
            vm.EditTextBox.Focus();
            Choose(window, button, size);
            if (!size)
            {
                ConfirmFont(window);
            }

            Assert.Equal(expected, vm.EditTextBox.Text);
        });
    }

    private static void ConfirmFont(Window window)
    {
        var picker = Assert.IsType<PickFontNameViewModel>(Assert.Single(window.OwnedWindows).DataContext);
        picker.SelectedFontName = "Arial";
        picker.OkCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Choose(Window window, Button button, bool size)
    {
        TextBoxButtonTestHelper.Click(window, button);
        var flyout = Assert.IsType<MenuFlyout>(button.Flyout);
        Assert.True(flyout.IsOpen);
        var item = (MenuItem)flyout.Items[size ? 1 : 0]!;
        if (size)
        {
            item = item.Items.OfType<MenuItem>().Single(i => Equals(i.Header, "32"));
        }

        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData(@"{\b1\fs20}One", @"{\fs32}{\b1}One")]
    [InlineData(@"{note}{\fs20}One{\fs}Two", @"{\fs32}{note}OneTwo")]
    [InlineData(@"{\fscx90\fs+2\i1}One", @"{\fs32}{\fscx90\i1}One")]
    public void ApplyFontSizeTag_PreservesOtherAssOverrides(string input, string expected)
    {
        Assert.Equal(expected, FontTagHelper.ApplyFontSizeTag(input, 0, 0, 32, true));
    }

    [Fact]
    public void StripFontNameTags_PreservesOtherAssOverrides()
    {
        Assert.Equal(@"{\b1}One", FontTagHelper.StripFontNameTags(@"{\fnArial\b1}One", true));
    }

    [Fact]
    public void StripFontNameTags_RemovesFontFaceTagInSrt()
    {
        Assert.Equal("One", FontTagHelper.StripFontNameTags("<font face=\"Arial\">One</font>", false));
    }

    [Fact]
    public void PartialSizeChange_RestoresPreviousSizeAfterSelection()
    {
        const string input = @"{\fs20}One two";
        Assert.Equal(@"{\fs20}{\fs32}One{\fs20} two", FontTagHelper.ApplyFontSizeTag(input, 7, 3, 32, true));
    }

    [Fact]
    public void PartialSizeChange_ReplacesSelectedSizeTag()
    {
        const string input = "<font size=\"20\">One</font>";
        Assert.Equal("<font size=\"32\">One</font> two", FontTagHelper.ApplyFontSizeTag(input + " two", 0, input.Length, 32, false));
    }
}
