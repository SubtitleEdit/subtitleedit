using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Translate;

internal static class OpenAiAdvancedProfileBar
{
    internal static Grid Make(OpenAiAdvancedProfilesViewModel vm)
    {
        var combo = new ComboBox
        {
            DataContext = vm,
            ItemsSource = vm.Names,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            MinHeight = 28,
        };
        AutomationProperties.SetName(combo, Se.Language.General.Profile);
        combo.Bind(ComboBox.SelectedItemProperty, new Binding(nameof(vm.SelectedName)) { Mode = BindingMode.TwoWay });

        var lang = Se.Language.Translate;
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,Auto"), ColumnSpacing = 4 };
        bar.Add(combo, 0, 0);
        bar.Add(EditorChrome.CreateToolButton("fa-solid fa-floppy-disk", lang.SaveProfile, vm.SaveCommand, 28), 0, 1);
        bar.Add(EditorChrome.CreateToolButton("fa-solid fa-copy", lang.SaveProfileAs, vm.SaveAsCommand, 28), 0, 2);
        bar.Add(EditorChrome.CreateToolButton("fa-solid fa-pen-to-square", lang.RenameProfile, vm.RenameCommand, 28), 0, 3);
        bar.Add(EditorChrome.CreateToolButton("fa-solid fa-trash-can", Se.Language.Tools.BeautifyTimeCodesProfile.DeleteProfile, vm.DeleteCommand, 28), 0, 4);
        return bar;
    }
}
