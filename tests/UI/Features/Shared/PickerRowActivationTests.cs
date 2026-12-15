using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Assa.AssaApplyCustomOverrideTags;
using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;
using Nikse.SubtitleEdit.Features.Files.ManualChosenEncoding;
using Nikse.SubtitleEdit.Features.Ocr;
using Nikse.SubtitleEdit.Features.Options.Shortcuts.CustomShortcuts;
using Nikse.SubtitleEdit.Features.Shared.CommandPalette;
using Nikse.SubtitleEdit.Features.Shared.PickFontName;
using Nikse.SubtitleEdit.Features.Shared.PickLanguage;
using Nikse.SubtitleEdit.Features.Shared.PickSubtitleFormat;

namespace UITests.Features.Shared;

public class PickerRowActivationTests
{
    [AvaloniaTheory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    public void FontPicker_AcceptsSecondFont(bool enter, int tab)
    {
        var vm = new PickFontNameViewModel
        {
            FontNames = ["First", "Second"],
            CollectedFontNames = ["Third", "Fourth"],
            SelectedTabIndex = tab,
        };
        var fonts = tab == 0 ? vm.FontNames : vm.CollectedFontNames;
        ActivateSecondRow(new PickFontNameWindow(vm), fonts, enter);
        Assert.True(vm.OkPressed);
        Assert.Equal(fonts[1], vm.SelectedFontName);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void EncodingPicker_AcceptsSecondEncoding(bool enter)
    {
        var vm = new ManualChosenEncodingViewModel();
        ActivateSecondRow(new ManualChosenEncodingWindow(vm), vm.Encodings, enter);
        Assert.True(vm.OkPressed);
        Assert.Same(vm.Encodings[1], vm.SelectedEncoding);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ModelPicker_AcceptsSecondModel(bool enter)
    {
        var vm = new PickOllamaModelViewModel { Models = ["First", "Second"] };
        ActivateSecondRow(new PickOllamaModelWindow(vm), vm.Models, enter);
        Assert.True(vm.OkPressed);
        Assert.Equal("Second", vm.SelectedModel);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void PickLanguage_AcceptsSecondRow(bool enter)
    {
        var vm = new PickLanguageViewModel();
        ActivateSecondRow(new PickLanguageWindow(vm), vm.Languages, enter);
        Assert.True(vm.OkPressed);
        Assert.Same(vm.Languages[1], vm.SelectedLanguage);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void PickSubtitleFormat_AcceptsSecondRow(bool enter)
    {
        var vm = new PickSubtitleFormatViewModel();
        ActivateSecondRow(new PickSubtitleFormatWindow(vm), vm.SubtitleFormatNames, enter);
        Assert.True(vm.OkPressed);
        Assert.Equal(vm.SubtitleFormatNames[1], vm.SelectedSubtitleFormatName);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void FindRule_AcceptsSecondRow(bool enter)
    {
        var vm = new FindRuleViewModel();
        vm.Rules = [new(false), new(false)];
        ActivateSecondRow(new FindRuleWindow(vm), vm.Rules, enter);
        Assert.True(vm.OkPressed);
        Assert.Same(vm.Rules[1], vm.SelectedRule);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AssaTagHistory_AcceptsSecondRow(bool enter)
    {
        using var settings = new SettingsScope("Assa.LastOverrideTags");
        var vm = new AssaTagHistoryViewModel();
        vm.OverrideTags = ["first", "second"];
        ActivateSecondRow(new AssaTagHistoryWindow(vm), vm.OverrideTags, enter);
        Assert.True(vm.OkPressed);
        Assert.Equal("second", vm.SelectedOverrideTag);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CustomShortcutStep_AcceptsSecondRow(bool enter)
    {
        var vm = new CustomShortcutStepViewModel();
        vm.Initialize(null, [new("BoldCommand", "Bold", "Text"), new("ItalicCommand", "Italic", "Text")]);
        ActivateSecondRow(new CustomShortcutStepWindow(vm), vm.FilteredCommands, enter);
        Assert.True(vm.OkPressed);
        Assert.Equal(vm.FilteredCommands[1].ActionName, vm.Step.ActionName);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void PromptUnknownWord_AcceptsSecondRow(bool enter)
    {
        var vm = new PromptUnknownWordViewModel();
        vm.Word = "original";
        vm.Suggestions = ["first", "second"];
        ActivateSecondRow(new PromptUnknownWordWindow(vm), vm.Suggestions, enter);
        Assert.True(vm.ChangeOncePressed);
        Assert.Equal("second", vm.Word);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CommandPalette_AcceptsSecondRow(bool enter)
    {
        var vm = new CommandPaletteViewModel();
        var first = new CommandPaletteItem("one", "First", "Test", "", new RelayCommand(() => { }));
        var second = new CommandPaletteItem("two", "Second", "Test", "", new RelayCommand(() => { }));
        vm.Initialize([first, second], searchSettingsItem: second);
        ActivateSecondRow(new CommandPaletteWindow(vm), vm.Items, enter);
        Assert.Same(second.Command, vm.SelectedCommand);
    }

    private static void ActivateSecondRow(Window window, object items, bool enter)
    {
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var list = window.GetVisualDescendants().OfType<SelectingItemsControl>()
                .Single(c => ReferenceEquals(c.ItemsSource, items));
            var row = list.ContainerFromIndex(1)!;
            var point = row.TranslatePoint(new Point(20, row.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Assert.Equal(1, list.SelectedIndex);
            Assert.True(window.IsVisible);
            if (enter)
            {
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
            }
            else
            {
                window.MouseDown(point, MouseButton.Left);
            }

            Dispatcher.UIThread.RunJobs();
            Assert.False(window.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }
}
