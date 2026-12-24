using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

/// <summary>The swear words of a language and what to say instead, edited right in the list.</summary>
public class SwearWordListWindow : Window
{
    public SwearWordListWindow(SwearWordListViewModel vm)
    {
        var l = Se.Language.Video.RemoveSwearWords;
        UiUtil.InitializeWindow(this, GetType().Name);
        Closing += delegate { UiUtil.SaveWindowPosition(this); };
        Loaded += delegate { UiUtil.RestoreWindowPosition(this); };
        Title = l.WordListTitle;
        CanResize = true;
        Width = 620;
        Height = 640;
        MinWidth = 500;
        MinHeight = 420;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Dialog | EditorWindowStyles.TextFields);
        vm.Window = this;
        DataContext = vm;

        var comboLanguage = new ComboBox
        {
            MinWidth = 220,
            VerticalAlignment = VerticalAlignment.Center,
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(vm.Languages)),
            [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(vm.SelectedLanguage)) { Mode = BindingMode.TwoWay },
        };
        AutomationProperties.SetName(comboLanguage, Se.Language.General.Language);
        var languageRow = EditorChrome.MakeInlineRow(EditorChrome.MakeDimLabel(Se.Language.General.Language, new Thickness(0)), comboLanguage);

        var tableView = TableViewExtras.MakeTableView(alwaysSelected: false, multiSelect: false);
        tableView.Width = double.NaN;
        tableView.Height = double.NaN;
        tableView.ItemsSource = vm.Words;
        tableView.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(vm.SelectedWord)) { Source = vm, Mode = BindingMode.TwoWay });
        AutomationProperties.SetName(tableView, l.WordListTitle);
        vm.ScrollIntoView = word => tableView.ScrollIntoView(word);
        tableView.Columns.Add(MakeTextColumn(l.SwearWord, nameof(SwearWordListItem.Text)));
        tableView.Columns.Add(MakeTextColumn(l.Replacement, nameof(SwearWordListItem.Replacement)));
        tableView.Columns.Add(new SeTableViewColumn
        {
            Header = l.MildWord,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = TableViewExtras.MakeCheckBoxCellTemplate<SwearWordListItem>(nameof(SwearWordListItem.IsMild), nameof(SwearWordListItem.Text)),
            Width = new GridLength(70),
        });

        var actions = EditorChrome.MakeInlineRow(
            EditorChrome.MakeTextToolButton(IconNames.Plus, l.AddWord, vm.AddCommand),
            EditorChrome.MakeTextToolButton(IconNames.Trash, Se.Language.General.Remove, vm.RemoveCommand),
            EditorChrome.MakeTextToolButton(IconNames.Replay, l.ResetToDefault, vm.ResetToDefaultCommand));

        var content = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"),
            RowSpacing = 10,
            Margin = new Thickness(14, 12),
        };
        content.Add(languageRow, 0, 0);
        content.Add(EditorChrome.MakeWrappingDimLabel(l.WordListInfo), 1, 0);
        content.Add(EditorChrome.MakeListFrame(tableView), 2, 0);
        content.Add(actions, 3, 0);

        Content = EditorChrome.MakeCancelOkRoot(content, null, UiUtil.MakeButtonCancel(vm.CancelCommand), UiUtil.MakeButtonOk(vm.OkCommand));
        UiUtil.FocusOnFirstActivation(this, comboLanguage);
        KeyDown += (_, e) => vm.OnKeyDown(e);
    }

    private static SeTableViewColumn MakeTextColumn(string header, string property) => new()
    {
        Header = header,
        CellTheme = UiUtil.TableViewNoPaddingCellTheme,
        HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        NameBinding = new Binding(property),
        CellTemplate = new FuncDataTemplate<SwearWordListItem>((_, _) =>
        {
            var textBox = EditorChrome.MakeTextField(property, header);
            textBox.HorizontalAlignment = HorizontalAlignment.Stretch;
            textBox.Margin = new Thickness(4, 2);
            return textBox;
        }),
        Width = new GridLength(1, GridUnitType.Star),
    };
}
