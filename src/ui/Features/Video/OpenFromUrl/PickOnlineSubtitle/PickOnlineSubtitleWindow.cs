using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Media;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.ValueConverters;

namespace Nikse.SubtitleEdit.Features.Video.OpenFromUrl.PickOnlineSubtitle;

public class PickOnlineSubtitleWindow : Window
{
    public PickOnlineSubtitleWindow(PickOnlineSubtitleViewModel vm)
    {
        vm.Window = this;
        UiUtil.InitializeWindow(this, GetType().Name);
        Closing += delegate { UiUtil.SaveWindowPosition(this); };
        Loaded += delegate { UiUtil.RestoreWindowPosition(this); };
        Title = Se.Language.Video.PickOnlineSubtitleTitle;
        Width = 1024;
        Height = 600;
        MinWidth = 800;
        MinHeight = 500;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.VideoTool);
        DataContext = vm;

        var tracksView = MakeTracksView(vm);
        var previewView = MakePreviewView(vm);

        var buttonSave = UiUtil.MakeButton(Se.Language.General.SaveDotDotDot, vm.SaveCommand);
        buttonSave.Bind(IsEnabledProperty, new Binding(nameof(vm.IsOkEnabled)));
        var buttonOk = UiUtil.MakeButtonOk(vm.OkCommand).AsPrimary();
        buttonOk.Bind(IsEnabledProperty, new Binding(nameof(vm.IsOkEnabled)));
        var buttonCancel = UiUtil.MakeButtonCancel(vm.CancelCommand);

        // The track list and the preview side by side, the status in the button bar
        var splitGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
            Background = EditorChrome.PanelBrush,
        };
        splitGrid.Add(EditorChrome.MakeListPane(Se.Language.Video.PickOnlineSubtitleTitle, tracksView, margin: new Thickness(14, 12, 7, 14)), 0, 0);
        splitGrid.Add(EditorChrome.MakeListPane(Se.Language.General.Preview, previewView, margin: new Thickness(7, 12, 14, 14)), 0, 1);

        var outer = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) },
            },
        };
        outer.Add(splitGrid, 0);
        // Save stays left of Cancel/OK on every platform (it is not part of that pair).
        outer.Add(EditorChrome.MakeButtonBar(MakeStatusText(vm), EditorChrome.MakeButtonGroup([buttonSave], buttonCancel, buttonOk)), 1);

        Content = outer;

        AddHandler(KeyDownEvent, vm.OnKeyDownHandler, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: false);
    }

    private static Border MakeTracksView(PickOnlineSubtitleViewModel vm)
    {
        var dataGridTracks = TableViewExtras.MakeTableView(multiSelect: false);
        dataGridTracks.Width = double.NaN;
        dataGridTracks.Height = double.NaN;
        dataGridTracks.DataContext = vm;
        dataGridTracks.ItemsSource = vm.Tracks;
        dataGridTracks.WithAccessibleName(Se.Language.Video.PickOnlineSubtitleTitle); // the window title names the pick list (#12087)

        var columnLanguage = new SeTableViewColumn
        {
            Header = Se.Language.General.Language,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(OnlineSubtitleTrackDisplay.Language)),
            Width = new GridLength(1.6, GridUnitType.Star),
        };
        var columnName = new SeTableViewColumn
        {
            Header = Se.Language.General.Name,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(OnlineSubtitleTrackDisplay.Name)),
            Width = new GridLength(1, GridUnitType.Star),
        };
        var columnFormat = new SeTableViewColumn
        {
            Header = Se.Language.General.Format,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(OnlineSubtitleTrackDisplay.Format)),
            Width = new GridLength(0.6, GridUnitType.Star),
        };
        dataGridTracks.Columns.Add(columnLanguage);
        dataGridTracks.Columns.Add(columnName);
        dataGridTracks.Columns.Add(columnFormat);

        // Header sorting is safe here: the list is a pick list of search results whose
        // order is presentation-only - the chosen subtitle is consumed via SelectedTrack,
        // never via the collection's order or indexes.
        var sorter = new TableViewHeaderSorter(dataGridTracks, ignoreDoubleTap: true);
        sorter.AddSortable<OnlineSubtitleTrackDisplay, string>(columnLanguage, x => x.Language)
              .AddSortable<OnlineSubtitleTrackDisplay, string>(columnName, x => x.Name)
              .AddSortable<OnlineSubtitleTrackDisplay, string>(columnFormat, x => x.Format);

        dataGridTracks.Bind(TableView.SelectedItemProperty, new Binding(nameof(vm.SelectedTrack)) { Mode = BindingMode.TwoWay });
        dataGridTracks.DoubleTapped += (_, e) =>
        {
            // A double click on a column header (sorting) must not count as "pick".
            if (vm.IsOkEnabled && !TableViewExtras.IsInColumnHeader(e.Source as Avalonia.Visual))
            {
                vm.OkCommand.Execute(null);
            }
        };
        vm.TracksGrid = dataGridTracks;

        return EditorChrome.MakeListFrame(dataGridTracks);
    }

    private static Border MakePreviewView(PickOnlineSubtitleViewModel vm)
    {
        var fullTimeConverter = new TimeSpanToDisplayFullConverter();
        var shortTimeConverter = new TimeSpanToDisplayShortConverter();

        // No header sorting: this is a read-only preview of the subtitle's cues in
        // subtitle order.
        var dataGridPreview = TableViewExtras.MakeTableView(multiSelect: false);
        dataGridPreview.Width = double.NaN;
        dataGridPreview.Height = double.NaN;
        dataGridPreview.DataContext = vm;
        dataGridPreview.ItemsSource = vm.PreviewRows;
        dataGridPreview.WithAccessibleName(Se.Language.General.Preview);
        dataGridPreview.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.NumberSymbol,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(OnlineSubtitleCueDisplay.Number)),
            Width = new GridLength(60), // was content-sized (Auto) on the DataGrid
        });
        dataGridPreview.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.Show,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(OnlineSubtitleCueDisplay.Show)) { Converter = fullTimeConverter },
            Width = new GridLength(120), // was content-sized (Auto) on the DataGrid
        });
        dataGridPreview.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.Duration,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(OnlineSubtitleCueDisplay.Duration)) { Converter = shortTimeConverter },
            Width = new GridLength(90), // was content-sized (Auto) on the DataGrid
        });
        dataGridPreview.Columns.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.Text,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(OnlineSubtitleCueDisplay.Text)),
            Width = new GridLength(1, GridUnitType.Star),
        });

        return EditorChrome.MakeListFrame(dataGridPreview);
    }

    private static TextBlock MakeStatusText(PickOnlineSubtitleViewModel vm)
    {
        var statusText = EditorChrome.MakeBoundHint(nameof(vm.StatusText), 12);
        statusText.TextWrapping = TextWrapping.NoWrap;
        return statusText;
    }
}
