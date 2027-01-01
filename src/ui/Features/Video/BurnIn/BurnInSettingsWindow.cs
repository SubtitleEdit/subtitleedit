using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Nikse.SubtitleEdit.Features.Main.MainHelpers;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Video.BurnIn;

public class BurnInSettingsWindow : Window
{
    private readonly BurnInSettingsViewModel _vm;
    
    public BurnInSettingsWindow(BurnInSettingsViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        Title = Se.Language.Video.OutputSettingsTitle;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Video);
        
        _vm = vm;
        vm.Window = this;
        DataContext = vm;

        var checkBoxUseSourceFolder = new RadioButton
        {
            Content = Se.Language.General.UseSourceFolder,
            FontSize = EditorChrome.FieldFontSize,
            IsChecked = vm.UseSourceFolder,
            VerticalAlignment = VerticalAlignment.Center,
            [!Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty] = new Binding(nameof(vm.UseSourceFolder)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },  
        };

        var checkBoxUseOutputFolder = new RadioButton
        {
            Content = Se.Language.General.UseOutputFolder,
            FontSize = EditorChrome.FieldFontSize,
            IsChecked = vm.UseOutputFolder,
            VerticalAlignment = VerticalAlignment.Center,
            [!Avalonia.Controls.Primitives.ToggleButton.IsCheckedProperty] = new Binding(nameof(vm.UseOutputFolder)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },  
        };

        var textBoxOutputFolder = new TextBox
        {
            Text = vm.OutputFolder,
            VerticalAlignment = VerticalAlignment.Center,
            [!TextBox.TextProperty] = new Binding(nameof(vm.OutputFolder)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },  
            [!Control.IsEnabledProperty] = new Binding(nameof(vm.UseOutputFolder)) { Mode = BindingMode.OneWay },
            Width = 400,
        };
        textBoxOutputFolder.KeepLeftToRight();
        textBoxOutputFolder.Classes.Add("text");
        Avalonia.Automation.AutomationProperties.SetName(textBoxOutputFolder, Se.Language.General.OutputFolder);

        var buttonBrowse = EditorChrome.CreateToolButton("fa-solid fa-folder-open", Se.Language.General.UseOutputFolder, vm.BrowseOutputFolderCommand, 28);

        var panelOutputFolder = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 4,
            Margin = new Thickness(28, 0, 0, 0), // under the radio button's text
            Children =
            {
                textBoxOutputFolder,
                buttonBrowse
            }
        };  

        var textBoxSuffix = new TextBox
        {
            VerticalAlignment = VerticalAlignment.Center,
            Width = 200,
            HorizontalAlignment = HorizontalAlignment.Left,
            [!TextBox.TextProperty] = new Binding(nameof(vm.Suffix)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
        };
        textBoxSuffix.Classes.Add("text");
        Avalonia.Automation.AutomationProperties.SetName(textBoxSuffix, Se.Language.Video.OutputFileNameSuffix);

        var labelSuffixExample = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.7,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.SuffixExample)) { Mode = BindingMode.OneWay },
        };

        var rowsFileName = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                textBoxSuffix,
                labelSuffixExample,
            },
        };

        var buttonOk = UiUtil.MakeButtonOk(vm.OkCommand);
        buttonOk.Classes.Add("primary");
        var buttonCancel = UiUtil.MakeButtonCancel(vm.CancelCommand);
        var panelButtons = EditorChrome.MakeButtonBar(null, buttonCancel, buttonOk);

        var rows = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                checkBoxUseSourceFolder,
                checkBoxUseOutputFolder,
                panelOutputFolder,
            },
        };

        var grid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) },
            },
        };

        var sections = new StackPanel
        {
            Children =
            {
                EditorChrome.MakeEditorSection(Se.Language.General.OutputFolder, rows, first: true),
                EditorChrome.MakeEditorSection(Se.Language.Video.OutputFileNameSuffix, rowsFileName),
            },
        };

        grid.Add(EditorChrome.MakePanel(sections), 0);
        grid.Add(panelButtons, 1);

        Content = grid;

        UiUtil.FocusOnFirstActivation(this, checkBoxUseSourceFolder); // initial focus on an input, not an action button - a focused button clicks on bare Space
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        _vm.OnKeyDown(e);
    }
}
