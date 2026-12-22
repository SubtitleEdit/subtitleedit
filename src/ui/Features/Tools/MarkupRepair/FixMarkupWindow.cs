using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Nikse.SubtitleEdit.Features.Files.Compare;
using Avalonia.Input;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Tools.MarkupRepair;

public class FixMarkupWindow : Window
{
    public FixMarkupWindow(FixMarkupViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        Closing += delegate { UiUtil.SaveWindowPosition(this); };
        Loaded += delegate { UiUtil.RestoreWindowPosition(this); };
        Title = UiUtil.MakeWindowTitle(Se.Language.Tools.FixMarkup.Title);
        Width = 960;
        Height = 620;
        MinWidth = 680;
        MinHeight = 440;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Dialog);
        DataContext = vm;
        vm.Window = this;

        var options = new UniformGrid { Columns = 2, Margin = new Thickness(14, 6, 14, 6) };
        foreach (var row in vm.Options.MakeRows())
        {
            row.Margin = new Thickness(0, 4, 12, 4);
            options.Children.Add(row);
        }

        var l = Se.Language.General;
        var grid = TableViewExtras.MakeTableView().WithAccessibleName(Se.Language.Tools.FixCommonErrors.Fixes);
        grid.Width = double.NaN;
        grid.Height = double.NaN;
        grid.ItemsSource = vm.Rows;
        grid.Columns.Add(new SeTableViewColumn
        {
            Header = l.Apply,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Width = new GridLength(65),
            CellTemplate = TableViewExtras.MakeCheckBoxCellTemplate<MarkupRow>("Selection.IsSelected", nameof(MarkupRow.Before)),
        });
        grid.Columns.Add(new SeTableViewColumn
        {
            Header = "#",
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(MarkupRow.Number)),
            Width = new GridLength(64),
        });
        grid.Columns.Add(DiffColumn(l.Before, true));
        grid.Columns.Add(DiffColumn(l.After, false));
        TableViewExtras.AddSpaceToggle<MarkupRow>(grid, r => r.Selection.IsSelected, (r, value) => r.Selection.IsSelected = value);

        var actions = EditorChrome.MakeListActions(EditorChrome.MakeSelectAllButton(vm.SelectAllCommand),
            EditorChrome.MakeSelectNoneButton(vm.SelectNoneCommand));
        var list = EditorChrome.MakeListSection(Se.Language.Tools.FixCommonErrors.Fixes, grid, actions);
        Content = EditorChrome.MakeCancelOkRoot(EditorChrome.MakeOptionsAndLists(options, list),
            EditorChrome.MakeStatusText(nameof(vm.StatusText), vm), UiUtil.MakeButtonCancel(vm.CancelCommand), UiUtil.MakeButtonOk(vm.OkCommand));
        UiUtil.FocusOnFirstActivation(this, () => TableViewExtras.FocusRow(grid));
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
    }

    private static SeTableViewColumn DiffColumn(string header, bool before) => new()
    {
        Header = header,
        CellTheme = UiUtil.TableViewNoPaddingCellTheme,
        HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        CellTemplate = new FuncDataTemplate<MarkupRow>((row, _) =>
        {
            var diff = TextDiffHighlighter.CompareReplacement(row.Before, row.After);
            return new Border { Padding = new Thickness(4), Child = before ? diff.before : diff.after };
        }),
        Width = GridLength.Star,
    };
}
