using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Platform.Progress;
using Nikse.SubtitleEdit.Logic.ValueConverters;
using System;
using System.Globalization;

namespace Nikse.SubtitleEdit.Features.Shared.PickMatroskaTrack;

public class PickMatroskaTrackWindow : Window
{
    public PickMatroskaTrackWindow(PickMatroskaTrackViewModel vm)
    {
        vm.Window = this;
        UiUtil.InitializeWindow(this, GetType().Name);
        Title = vm.WindowTitle;
        Width = 1024;
        Height = 600;
        MinWidth = 800;
        MinHeight = 600;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Closing += (_, e) =>
        {
            // The caller disposes the MKV as soon as the picker closes.
            if (vm.IsExporting)
            {
                e.Cancel = true;
                vm.ExportCommand.Cancel();
                return;
            }

            if (vm.DeferCloseForPreview())
            {
                e.Cancel = true;
                return;
            }

            UiUtil.SaveWindowPosition(this);
        };
        Loaded += delegate { UiUtil.RestoreWindowPosition(this); };
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Picker);
        DataContext = vm;

        var hint = string.Format(Se.Language.File.Import.ExportMultipleTracksHint, OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl");
        var tracksView = EditorChrome.MakePickerListSection(Se.Language.Video.EmbeddedTracks, MakeTracksView(vm), below: EditorChrome.MakeHint(hint));
        var labelSubtitleCount = EditorChrome.MakeBoundHint(nameof(vm.SubtitleCountText));
        var subtitleView = EditorChrome.MakePickerListSection(Se.Language.General.Preview, MakeSubtitleView(vm), labelSubtitleCount);

        var buttonExport = EditorChrome.MakeTextToolButton("fa-solid fa-file-export", Se.Language.General.ExportDotDotDot, vm.ExportCommand);
        buttonExport.WithBindIsVisible(nameof(vm.IsProgressVisible), InverseBooleanConverter.Instance);
        var progressBar = UiUtil.MakeProgressBar(6);
        progressBar.Bind(ProgressBar.ValueProperty, new Binding(nameof(vm.ProgressValue)));
        progressBar.Bind(ProgressBar.IsIndeterminateProperty, new Binding(nameof(vm.IsProgressIndeterminate)));
        progressBar.WithPlatformProgress(this, nameof(vm.IsProgressVisible));
        var progress = new StackPanel
        {
            Spacing = 4,
            Children = { EditorChrome.MakeBoundHint(nameof(vm.ProgressText)), progressBar },
        };
        progress.Bind(IsVisibleProperty, new Binding(nameof(vm.IsProgressVisible)));
        var exportPanel = new Grid { Children = { buttonExport, progress } };
        var buttonOk = EditorChrome.AsPrimary(UiUtil.MakeButtonOk(vm.OkCommand));
        var buttonCancel = UiUtil.MakeButtonCancel(vm.CancelCommand);

        Content = EditorChrome.MakeRoot(EditorChrome.MakeTwoPanes(tracksView, subtitleView), EditorChrome.MakeButtonBar(exportPanel, buttonCancel, buttonOk));

        //KeyDown += (_, e) => vm.OnKeyDown(e);
        AddHandler(KeyDownEvent, vm.OnKeyDownHandler, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: false);


        Loaded += (_, _) =>
        {
            Dispatcher.UIThread.InvokeAsync(() =>
            {
                vm.SelectAndScrollToRow(0);
                TableViewExtras.FocusRow(vm.TracksGrid);
            }, DispatcherPriority.Input);
        };
    }

    private static TableView MakeTracksView(PickMatroskaTrackViewModel vm)
    {
        var booleanToCheckMarkConverter = new BooleanToCheckMarkConverter();
        var dataGridTracks = TableViewExtras.MakeTableView();
        dataGridTracks.Bind(IsEnabledProperty, new Binding(nameof(vm.IsExporting)) { Converter = InverseBooleanConverter.Instance });
        dataGridTracks.WithAccessibleName(Se.Language.General.SelectSubtitle);
        dataGridTracks.Width = double.NaN;
        dataGridTracks.Height = double.NaN;
        dataGridTracks.DataContext = vm;
        dataGridTracks.ItemsSource = vm.Tracks;

        // Content-sized (Auto) on the DataGrid; TableView treats Auto as star, so the
        // narrow columns get fixed widths and Name becomes the star column (the old
        // grid's star was on the trailing Forced column, which only fills space).
        var numberColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.NumberSymbol,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(MatroskaTrackInfoDisplay.TrackNumber)),
            Width = new GridLength(60),
        };
        var nameColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Name,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(MatroskaTrackInfoDisplay.Name)),
            Width = new GridLength(1, GridUnitType.Star),
        };
        var languageColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Language,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(MatroskaTrackInfoDisplay.Language)),
            Width = new GridLength(100),
        };
        var codecColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Codec,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(MatroskaTrackInfoDisplay.Codec)),
            Width = new GridLength(140),
        };
        var defaultColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Default,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(MatroskaTrackInfoDisplay.IsDefault)) { Mode = BindingMode.OneWay, Converter = booleanToCheckMarkConverter },
            Width = new GridLength(80),
        };
        var forcedColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Forced,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(MatroskaTrackInfoDisplay.IsForced)) { Mode = BindingMode.OneWay, Converter = booleanToCheckMarkConverter },
            Width = new GridLength(80),
        };

        dataGridTracks.Columns.Add(numberColumn);
        dataGridTracks.Columns.Add(nameColumn);
        dataGridTracks.Columns.Add(languageColumn);
        dataGridTracks.Columns.Add(codecColumn);
        dataGridTracks.Columns.Add(defaultColumn);
        dataGridTracks.Columns.Add(forcedColumn);

        dataGridTracks.Bind(TableView.SelectedItemProperty, new Binding(nameof(vm.SelectedTrack)));
        dataGridTracks.SelectionChanged += vm.TracksGridSelectionChanged;
        dataGridTracks.AcceptOnRowDoubleTapOrEnter(vm.OkCommand);
        vm.TracksGrid = dataGridTracks;

        // Track order is presentation-only (OK uses the selected item), so the
        // in-place header sorter is safe.
        new TableViewHeaderSorter(dataGridTracks, ignoreDoubleTap: true)
            .AddSortable<MatroskaTrackInfoDisplay, int>(numberColumn, x => x.TrackNumber)
            .AddSortable<MatroskaTrackInfoDisplay, string>(nameColumn, x => x.Name)
            .AddSortable<MatroskaTrackInfoDisplay, string>(languageColumn, x => x.Language)
            .AddSortable<MatroskaTrackInfoDisplay, string>(codecColumn, x => x.Codec)
            .AddSortable<MatroskaTrackInfoDisplay, bool>(defaultColumn, x => x.IsDefault)
            .AddSortable<MatroskaTrackInfoDisplay, bool>(forcedColumn, x => x.IsForced);

        // Fit the narrow columns to their content so Name (the star column) is not squeezed to "...".
        TableViewExtras.AutoFitColumnsOnItemsChanged(dataGridTracks, vm.Tracks,
            (numberColumn, x => x.TrackNumber.ToString(CultureInfo.CurrentCulture)),
            (languageColumn, x => x.Language),
            (codecColumn, x => x.Codec),
            (defaultColumn, x => x.IsDefault ? "✔" : string.Empty),
            (forcedColumn, x => x.IsForced ? "✔" : string.Empty));

        return dataGridTracks;
    }

    private static TableView MakeSubtitleView(PickMatroskaTrackViewModel vm)
    {
        var fullTimeConverter = new TimeSpanToDisplayFullConverter();
        var shortTimeConverter = new TimeSpanToDisplayShortConverter();
        var dataGridSubtitle = TableViewExtras.MakeTableView(multiSelect: false);
        dataGridSubtitle.WithAccessibleName(Se.Language.General.Preview);
        dataGridSubtitle.Width = double.NaN;
        dataGridSubtitle.Height = double.NaN;
        dataGridSubtitle.DataContext = vm;
        dataGridSubtitle.ItemsSource = vm.Rows;

        // No sorter here: the preview shows subtitle cues in subtitle order.
        dataGridSubtitle.Columns.AddRange(new TableViewColumn[]
        {
                new SeTableViewColumn
                {
                    Header = Se.Language.General.NumberSymbol,
                    CellTheme = UiUtil.TableViewCellTheme,
                    HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
                    Binding = new Binding(nameof(MatroskaSubtitleCueDisplay.Number)),
                    Width = new GridLength(60),
                },
                new SeTableViewColumn
                {
                    Header = Se.Language.General.Show,
                    CellTheme = UiUtil.TableViewCellTheme,
                    HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
                    Binding = new Binding(nameof(MatroskaSubtitleCueDisplay.Show)) { Converter = fullTimeConverter },
                    Width = new GridLength(120),
                },
                new SeTableViewColumn
                {
                    Header = Se.Language.General.Duration,
                    CellTheme = UiUtil.TableViewCellTheme,
                    HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
                    Binding = new Binding(nameof(MatroskaSubtitleCueDisplay.Duration)) { Converter = shortTimeConverter },
                    Width = new GridLength(90),
                },
                new SeTableViewColumn
                {
                    Header = Se.Language.General.TextOrImage,
                    CellTheme = UiUtil.TableViewCellTheme,
                    HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
                    Width = new GridLength(1, GridUnitType.Star),
                    NameBinding = new Binding(nameof(MatroskaSubtitleCueDisplay.Text)),
                    CellTemplate = new FuncDataTemplate<MatroskaSubtitleCueDisplay>((item, _) =>
                    {
                        var stackPanel = new StackPanel
                        {
                            Orientation = Orientation.Vertical,
                            Spacing = 5
                        };

                        // Add text if available
                        if (!string.IsNullOrEmpty(item.Text))
                        {
                            var textBlock = new TextBlock
                            {
                                Text = item.Text,
                                TextWrapping = Avalonia.Media.TextWrapping.Wrap
                            };
                            stackPanel.Children.Add(textBlock);
                        }

                        // Add image if available
                        if (item.Image != null)
                        {
                            var image = new Image
                            {
                                Source = item.Image.Source,
                                MaxHeight = 100, // Adjust as needed
                                MaxWidth = 200,  // Adjust as needed
                                Stretch = Avalonia.Media.Stretch.Uniform
                            };
                            stackPanel.Children.Add(image);
                        }

                        return stackPanel;
                    })
                },
        });

        // Fit #, Show and Duration to the loaded cues so the Text column gets the rest of the pane.
        TableViewExtras.AutoFitColumnsOnItemsChanged(dataGridSubtitle, vm.Rows,
            (dataGridSubtitle.Columns[0], x => x.Number.ToString(CultureInfo.CurrentCulture)),
            (dataGridSubtitle.Columns[1], x => fullTimeConverter.Convert(x.Show, typeof(string), null, CultureInfo.CurrentCulture) as string),
            (dataGridSubtitle.Columns[2], x => shortTimeConverter.Convert(x.Duration, typeof(string), null, CultureInfo.CurrentCulture) as string));

        return dataGridSubtitle;
    }
}