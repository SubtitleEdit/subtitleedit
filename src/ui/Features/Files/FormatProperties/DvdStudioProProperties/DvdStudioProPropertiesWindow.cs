using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Files.FormatProperties.DvdStudioProProperties;

/// <summary>
/// DVD Studio Pro properties in the editor look (see <see cref="FormatPropertiesChrome"/>): the
/// free-text .STL header, as in SE 4 (#17396).
/// </summary>
public class DvdStudioProPropertiesWindow : Window
{
    public DvdStudioProPropertiesWindow(DvdStudioProPropertiesViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        Title = string.Format(Se.Language.File.XProperties, vm.FormatName);
        Width = 560;
        Height = 520;
        MinWidth = 400;
        MinHeight = 300;
        CanResize = true;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Form);
        vm.Window = this;
        DataContext = vm;
        Closing += delegate { UiUtil.SaveWindowPosition(this); };
        Loaded += delegate { UiUtil.RestoreWindowPosition(this); };

        var textBoxHeader = EditorChrome.AsTextArea(new TextBox
        {
            AcceptsReturn = true,
            AcceptsTab = false,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Consolas, Menlo, DejaVu Sans Mono, monospace"),
            MinHeight = 300,
            Width = double.NaN,
            Height = double.NaN,
        }).WithAccessibleName(Se.Language.General.Header);
        textBoxHeader.Bind(TextBox.TextProperty, new Binding(nameof(vm.Header)) { Source = vm, Mode = BindingMode.TwoWay });

        var buttonReset = FormatPropertiesChrome.MakeAction("fa-solid fa-rotate-left", Se.Language.General.Reset, vm.ResetCommand);
        var buttonBar = EditorChrome.MakeDockedCancelOkBar(
            FormatPropertiesChrome.MakeActions(buttonReset),
            UiUtil.MakeButtonCancel(vm.CancelCommand),
            UiUtil.MakeButtonOk(vm.OkCommand));

        Content = FormatPropertiesChrome.MakeContentRoot(
            EditorChrome.MakeEditorSection(Se.Language.General.Header, textBoxHeader, first: true, fill: true),
            buttonBar);

        UiUtil.FocusOnFirstActivation(this, textBoxHeader); // initial focus on an input, not an action button - a focused button clicks on bare Space
        KeyDown += (_, e) => vm.OnKeyDown(e);
    }
}
