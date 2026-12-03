using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText;

/// <summary>
/// Shows what post-processing found in a fresh transcription (issue #13973):
/// a header with the verdict, one summary card per issue type (click to
/// filter), and the affected lines in a table.
/// </summary>
public class SpeechToTextQualityReportWindow : Window
{
    private readonly SpeechToTextQualityReportViewModel _vm;

    public SpeechToTextQualityReportWindow(SpeechToTextQualityReportViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        Closing += delegate { UiUtil.SaveWindowPosition(this); };
        Loaded += delegate { UiUtil.RestoreWindowPosition(this); };
        Title = Se.Language.Video.AudioToText.QualityReportTitle;
        Width = 960;
        Height = 640;
        MinWidth = 720;
        MinHeight = 460;
        CanResize = true;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.SpeechToText);

        _vm = vm;
        vm.Window = this;
        DataContext = vm;

        var l = Se.Language.Video.AudioToText;

        // Header: title + one-line verdict
        var labelTitle = new TextBlock
        {
            Text = l.QualityReportTitle,
            FontSize = UiUtil.ScaledFontSize(18),
            FontWeight = FontWeight.SemiBold,
        };
        var labelSummary = new TextBlock
        {
            FontSize = UiUtil.ScaledFontSize(13),
            Foreground = EditorChrome.DimTextBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0),
            [!TextBlock.TextProperty] = new Binding(nameof(vm.Summary)),
        };
        var header = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Margin = new Thickness(0, 0, 0, 12),
            Children = { labelTitle, labelSummary },
        };

        // Summary cards - one per issue type, acting as filter buttons
        var cards = SummaryCard.MakeCardsPanel(vm.Cards, vm.SetFilterCommand);

        // Issue table
        var table = TableViewExtras.MakeTableView(alwaysSelected: false, multiSelect: false);
        table[!TableView.ItemsSourceProperty] = new Binding(nameof(vm.Items));
        table[!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(vm.SelectedItem)) { Mode = BindingMode.TwoWay };
        table.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.NumberSymbol,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(QualityReportDisplayItem.Number)),
            Width = new GridLength(60),
        });
        table.Columns.Add(new SeTableViewColumn
        {
            Header = l.QualityReportIssue,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<QualityReportDisplayItem>((item, _) =>
            {
                var dot = new Avalonia.Controls.Shapes.Ellipse
                {
                    Width = 9,
                    Height = 9,
                    VerticalAlignment = VerticalAlignment.Center,
                    [!Avalonia.Controls.Shapes.Shape.FillProperty] = new Binding(nameof(QualityReportDisplayItem.Brush)),
                };
                var text = new TextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    [!TextBlock.TextProperty] = new Binding(nameof(QualityReportDisplayItem.Category)),
                };
                return new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Margin = new Thickness(6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Children = { dot, text },
                };
            }),
            Width = new GridLength(170),
        });
        table.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.Show,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(QualityReportDisplayItem.Start)),
            Width = new GridLength(105),
        });
        table.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.Hide,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(QualityReportDisplayItem.End)),
            Width = new GridLength(105),
        });
        table.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.Detail,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(QualityReportDisplayItem.Detail)),
            Width = new GridLength(120),
        });
        table.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.Text,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(QualityReportDisplayItem.Text)),
            Width = new GridLength(1, GridUnitType.Star),
        });
        AutomationProperties.SetName(table, l.QualityReportTitle);
        var tableBorder = EditorChrome.MakeListFrame(table);

        // Tip under the table; "do not show again", Export and OK in the button bar
        var labelTip = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = EditorChrome.FieldFontSize,
            Foreground = EditorChrome.DimTextBrush,
            Margin = new Thickness(0, 10, 0, 0),
            [!TextBlock.TextProperty] = new Binding(nameof(vm.Tip)),
        };

        var switchDoNotShowAgain = EditorChrome.MakeSwitch(nameof(vm.DoNotShowAgain), l.QualityReportDoNotShowAgain, vm);
        var rowDoNotShowAgain = EditorChrome.MakeSwitchRow(switchDoNotShowAgain, UiUtil.MakeTextBlock(l.QualityReportDoNotShowAgain));
        rowDoNotShowAgain.VerticalAlignment = VerticalAlignment.Center;
        var buttonOk = EditorChrome.AsPrimary(UiUtil.MakeButtonOk(vm.OkCommand));
        var buttonExport = MakeExportButton(vm);
        // The export status belongs next to Export, so the two go in as one item - the bar
        // reverses its items on Windows (OK first), which would otherwise push the status to
        // the far right, past both buttons.
        var exportGroup = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { MakeExportStatusLabel(vm), EditorChrome.WithoutMargin(buttonExport) },
        };
        var buttonBar = EditorChrome.MakeButtonBar(rowDoNotShowAgain, exportGroup, buttonOk);

        var grid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) },
            },
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
            Margin = new Thickness(16, 14, 16, 14),
        };
        grid.Add(header, 0, 0);
        grid.Add(cards, 1, 0);
        grid.Add(tableBorder, 2, 0);
        grid.Add(labelTip, 3, 0);

        var root = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) },
            },
        };
        root.Add(grid, 0, 0);
        root.Add(buttonBar, 1, 0);

        Content = root;

        UiUtil.FocusOnFirstActivation(this, buttonOk); // hack to make OnKeyDown work
    }

    /// <summary>
    /// The same "Export..." as in List errors (discussion #12929 asked for the report as a text
    /// file). Every target exports the rows as shown, so an active card filter applies.
    /// </summary>
    private static Button MakeExportButton(SpeechToTextQualityReportViewModel vm)
    {
        var l = Se.Language.ErrorList;
        var button = UiUtil.MakeButton(Se.Language.General.ExportDotDotDot);
        button.Flyout = new MenuFlyout
        {
            Items =
            {
                new MenuItem
                {
                    Header = Se.Language.General.CopyToClipboard,
                    Command = vm.CopyToClipboardCommand,
                },
                new MenuItem
                {
                    Header = l.ExportAsText,
                    Command = vm.ExportTextCommand,
                },
                new MenuItem
                {
                    Header = l.ExportAsExcel,
                    Command = vm.ExportExcelCommand,
                },
                new MenuItem
                {
                    Header = l.ExportAsHtml,
                    Command = vm.ExportHtmlCommand,
                },
            },
        };

        return button.WithBindIsEnabled(nameof(vm.CanExport));
    }

    /// <summary>Says "Copied to clipboard" next to the buttons - a clipboard copy has nothing else to show.</summary>
    private static TextBlock MakeExportStatusLabel(SpeechToTextQualityReportViewModel vm)
    {
        return new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = EditorChrome.FieldFontSize,
            Foreground = EditorChrome.DimTextBrush,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.ExportStatus)),
        };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        _vm.OnKeyDown(e);
    }
}
