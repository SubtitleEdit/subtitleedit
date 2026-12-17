using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Nikse.SubtitleEdit.Controls;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Sync.TwoPointSync;

public class TwoPointSyncWindow : Window
{
    public TwoPointSyncWindow(TwoPointSyncViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        var language = Se.Language.Sync;
        Title = language.TwoPointSync;
        SizeToContent = SizeToContent.Height;
        Width = 660;
        MinWidth = 500;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.TimeCodes);
        DataContext = vm;
        vm.Window = this;

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto"),
            Margin = new Thickness(18, 12, 18, 18),
            ColumnSpacing = 12,
            RowSpacing = 8,
        };
        grid.Add(EditorChrome.MakeSectionHeader(language.SubtitleLine), 0, 1);
        grid.Add(EditorChrome.MakeSectionHeader(language.NewStart), 0, 2);

        TimeCodeUpDown AddRow(int row, string label, string index, string time)
        {
            var picker = new ComboBox
            {
                ItemsSource = vm.Choices,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Center,
                [!ComboBox.SelectedIndexProperty] = new Binding(index) { Mode = BindingMode.TwoWay },
            }.WithAccessibleName(label);
            var field = new TimeCodeUpDown
            {
                [!TimeCodeUpDown.ValueProperty] = new Binding(time) { Mode = BindingMode.TwoWay },
            }.WithAccessibleName(label + " " + language.NewStart);
            field.Classes.Add("field");
            grid.Add(EditorChrome.MakeDimLabel(label, new Thickness(0)), row, 0);
            grid.Add(picker, row, 1);
            return field;
        }

        var first = AddRow(1, language.FirstLine, nameof(vm.FirstIndex), nameof(vm.FirstTime));
        var last = AddRow(2, language.LastLine, nameof(vm.LastIndex), nameof(vm.LastTime));
        // Place both time fields together in the tab order, after the two line pickers.
        grid.Add(first, 1, 2);
        grid.Add(last, 2, 2);

        var error = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.Error)),
        };
        Content = EditorChrome.MakeRoot(grid, EditorChrome.MakeDockedCancelOkBar(error,
            UiUtil.MakeButtonCancel(vm.CancelCommand), UiUtil.MakeButtonOk(vm.OkCommand)));
        UiUtil.FocusOnFirstActivation(this, first.FocusTextBoxForTyping);
        KeyDown += (_, e) => UiUtil.CloseOnEscapeOrShowHelp(e, this, "features/point-sync", "two-point-sync");
    }
}
