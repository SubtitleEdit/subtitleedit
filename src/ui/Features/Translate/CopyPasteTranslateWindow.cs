using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Layout;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.ValueConverters;

namespace Nikse.SubtitleEdit.Features.Translate;

/// <summary>
/// Translate via copy-paste in the editor look (see <see cref="EditorChrome"/>): block size and line
/// separator in a toolbar, the lines in the middle, Translate, Cancel and OK in the button bar.
/// </summary>
public class CopyPasteTranslateWindow : Window
{
    public CopyPasteTranslateWindow(CopyPasteTranslateViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        Closing += delegate { UiUtil.SaveWindowPosition(this); };
        Loaded += delegate { UiUtil.RestoreWindowPosition(this); };
        Title = UiUtil.MakeWindowTitle(Se.Language.Translate.TranslateViaCopyPaste);
        CanResize = true;
        Width = 900;
        Height = 800;
        MinWidth = 600;
        MinHeight = 400;
        vm.Window = this;
        DataContext = vm;

        EditorChrome.ApplyWindow(this, EditorWindowStyles.Dialog);

        var buttonTranslate = UiUtil.MakeButton(Se.Language.General.Translate, vm.TranslateCommand);
        buttonTranslate.Classes.Add("primary");
        var buttonOk = UiUtil.MakeButtonOk(vm.OkCommand);
        var buttonCancel = UiUtil.MakeButtonCancel(vm.CancelCommand);
        var buttonBar = EditorChrome.MakeButtonBar(null, buttonTranslate, buttonCancel, buttonOk);

        var listFrame = MakeSubtitlesView(vm);
        listFrame.Margin = new Thickness(14, 12);

        var grid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
        };
        grid.Add(MakeControlsView(vm), 0, 0);
        grid.Add(EditorChrome.MakePanel(listFrame), 1, 0);
        grid.Add(buttonBar, 2, 0);

        Content = grid;

        UiUtil.FocusOnFirstActivation(this, () => { TableViewExtras.FocusRow(vm.SubtitleGrid); }); // initial focus on an input, not an action button - a focused button clicks on bare Space
        KeyDown += vm.KeyDown;
    }

    private static Border MakeControlsView(CopyPasteTranslateViewModel vm)
    {
        var language = Se.Language.Translate;
        var provider = UiUtil.MakeComboBox(vm.Providers, vm, nameof(vm.SelectedProvider));
        provider.HorizontalAlignment = HorizontalAlignment.Stretch;
        provider.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        provider.ItemTemplate = new FuncDataTemplate<CopyPasteProvider>((item, _) =>
        {
            var row = new DockPanel { LastChildFill = true };
            if (item.CharacterLimit is int limit)
            {
                var description = string.Format(language.ProviderCharacterLimit, limit);
                var hint = EditorChrome.MakeDimLabel(description, new Thickness(10, 0, 0, 0));
                DockPanel.SetDock(hint, Dock.Right);
                row.Children.Add(hint);
            }

            row.Children.Add(new TextBlock { Text = item.ToString(), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            return row;
        });

        var open = EditorChrome.MakeTextToolButton(IconNames.Web, language.OpenWebsite, vm.OpenWebsiteCommand);
        open.Bind(ToolTip.TipProperty, new Binding($"{nameof(vm.SelectedProvider)}.{nameof(CopyPasteProvider.Url)}") { Source = vm });
        open.VerticalAlignment = VerticalAlignment.Bottom;
        var compactOpen = EditorChrome.CreateToolButton(IconNames.Web, language.OpenWebsite, vm.OpenWebsiteCommand, 32);
        compactOpen.VerticalAlignment = VerticalAlignment.Bottom;
        compactOpen.IsVisible = false;

        var size = UiUtil.MakeNumericUpDownInt(100, 500_000, SeAutoTranslate.DefaultCopyPasteMaxBlockSize, double.NaN, vm);
        // Keep a cleared field null so the active provider supplies the fallback.
        size.Bind(NumericUpDown.ValueProperty, new Binding(nameof(vm.MaxBlockSize)) { Source = vm, Mode = BindingMode.TwoWay });
        size.HorizontalAlignment = HorizontalAlignment.Stretch;
        size.Classes.Add("field");

        var separator = new TextBox();
        separator.Classes.Add("text");
        separator.Bind(TextBox.TextProperty, new Binding(nameof(vm.LineSeparator)) { Source = vm, Mode = BindingMode.TwoWay });

        var panel = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,Auto,1.3*,1.2*"), ColumnSpacing = 12 };
        panel.Add(LabeledField(language.Provider, provider), 0, 0);
        panel.Add(open, 0, 1);
        panel.Add(compactOpen, 0, 1);
        panel.SizeChanged += (_, e) =>
        {
            var compact = e.NewSize.Width < 700;
            compactOpen.IsVisible = compact;
            open.IsVisible = !compact;
        };
        panel.Add(LabeledField(language.MaxBlockSize, size), 0, 2);
        panel.Add(LabeledField(language.LineSeparator, separator), 0, 3);

        var toolbar = EditorChrome.MakeToolbar(panel);
        toolbar.Padding = new Thickness(14, 10, 14, 12);
        return toolbar;
    }

    private static StackPanel LabeledField(string label, Control field)
    {
        AutomationProperties.SetName(field, label);
        var caption = EditorChrome.MakeDimLabel(label, new Thickness(0));
        caption.TextWrapping = TextWrapping.Wrap;
        return new StackPanel
        {
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Bottom,
            Children = { caption, field }
        };
    }

    private static Border MakeSubtitlesView(CopyPasteTranslateViewModel vm)
    {
        vm.SubtitleGrid = TableViewExtras.MakeTableView(multiSelect: false);
        vm.SubtitleGrid.Height = double.NaN; // auto size inside scroll viewer
        AutomationProperties.SetName(vm.SubtitleGrid, Se.Language.General.Lines);
        vm.SubtitleGrid.ItemsSource = vm.Subtitles;
        vm.SubtitleGrid.DataContext = vm.Subtitles;

        var fullTimeConverter = new TimeSpanToDisplayFullConverter();
        var shortTimeConverter = new TimeSpanToDisplayShortConverter();

        vm.SubtitleGrid.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.NumberSymbol,
            Binding = new Binding(nameof(SubtitleLineViewModel.Number)),
            Width = new GridLength(50),
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        });
        vm.SubtitleGrid.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.Show,
            Binding = new Binding(nameof(SubtitleLineViewModel.StartTime)) { Converter = fullTimeConverter },
            Width = new GridLength(120),
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        });
        vm.SubtitleGrid.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.Duration,
            Binding = new Binding(nameof(SubtitleLineViewModel.Duration)) { Converter = shortTimeConverter },
            Width = new GridLength(120),
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        });
        vm.SubtitleGrid.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.Text,
            CellTemplate = TableViewExtras.MakeTextCellTemplate(nameof(SubtitleLineViewModel.OriginalText)),
            Width = new GridLength(1, GridUnitType.Star),
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        });
        vm.SubtitleGrid.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.Translation,
            CellTemplate = TableViewExtras.MakeTextCellTemplate(nameof(SubtitleLineViewModel.Text)),
            Width = new GridLength(1, GridUnitType.Star),
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        });

        vm.SubtitleGrid.Bind(TableView.SelectedItemProperty, new Binding(nameof(vm.SelectedSubtitle))
        {
            Source = vm,
            Mode = BindingMode.TwoWay
        });

        return EditorChrome.MakeListFrame(vm.SubtitleGrid);
    }
}
