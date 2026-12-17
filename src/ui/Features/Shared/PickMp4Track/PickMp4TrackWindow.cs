using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.ValueConverters;
using System;
using System.Globalization;

namespace Nikse.SubtitleEdit.Features.Shared.PickMp4Track;

public class PickMp4TrackWindow : Window
{
    private readonly PickMp4TrackViewModel _vm;

    public PickMp4TrackWindow(PickMp4TrackViewModel vm)
    {
        _vm = vm;
        vm.Window = this;
        UiUtil.InitializeWindow(this, GetType().Name);
        Title = vm.WindowTitle;
        Width = 1024;
        Height = 600;
        MinWidth = 800;
        MinHeight = 600;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Closing += delegate { UiUtil.SaveWindowPosition(this); };
        Loaded += delegate { UiUtil.RestoreWindowPosition(this); };
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Picker);
        DataContext = vm;

        var tracksView = EditorChrome.MakePickerListSection(Se.Language.Video.EmbeddedTracks, MakeTracksView(vm));
        // No "Number of subtitles" hint here - the tracks table has a Lines column.
        var subtitleView = EditorChrome.MakePickerListSection(Se.Language.General.Preview, MakeSubtitleView(vm));

        var buttonExport = EditorChrome.MakeTextToolButton("fa-solid fa-file-export", Se.Language.General.ExportDotDotDot, vm.ExportCommand);
        var buttonOk = EditorChrome.AsPrimary(UiUtil.MakeButtonOk(vm.OkCommand));
        var buttonCancel = UiUtil.MakeButtonCancel(vm.CancelCommand);

        Content = EditorChrome.MakeRoot(EditorChrome.MakeTwoPanes(tracksView, subtitleView), EditorChrome.MakeButtonBar(buttonExport, buttonCancel, buttonOk));

        UiUtil.FocusOnFirstActivation(this, () => TableViewExtras.FocusRow(vm.TracksGrid));
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        _vm.SelectAndScrollToRow(0);
    }

    private TableView MakeTracksView(PickMp4TrackViewModel vm)
    {
        var dataGridTracks = TableViewExtras.MakeTableView(multiSelect: false);
        dataGridTracks.WithAccessibleName(Se.Language.General.SelectSubtitle);
        dataGridTracks.Width = double.NaN;
        dataGridTracks.Height = double.NaN;
        dataGridTracks.DataContext = _vm;
        dataGridTracks.ItemsSource = _vm.Tracks;

        // Content-sized (Auto) on the DataGrid; TableView treats Auto as star, so the
        // narrow columns get fixed widths and Name becomes the star column. The tracks pane
        // is only ~480 px at the default window size, and the star column gets what the fixed
        // ones leave - at 600 px of fixed columns Name vanished (#16730). There is no VobSub
        // column (Format says "VobSub (mp4s)") and no Start column
        // (a byte offset into the file, meaningless to the user).
        var handlerColumn = new SeTableViewColumn
        {
            // Localized, and not the raw C# property name: this dialog showed "HandlerName" and
            // "IsVobSubSubtitle" to the user as column headers. The Matroska track picker beside
            // it uses Se.Language for every header. Format (the stsd sample entry) replaced the
            // handler type ("sbtl"), which every text track shared.
            Header = Se.Language.General.Format,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(Mp4TrackInfoDisplay.Format)),
            Width = new GridLength(100),
        };
        var nameColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Name,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(Mp4TrackInfoDisplay.Name)),
            Width = new GridLength(1, GridUnitType.Star),
        };
        var languageColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Language,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(Mp4TrackInfoDisplay.Language)),
            Width = new GridLength(100),
        };
        var durationColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Duration,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(Mp4TrackInfoDisplay.Duration)) { Converter = new TimeSpanToDisplayFullConverter() },
            Width = new GridLength(100),
        };
        var lineCountColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Lines,
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            Binding = new Binding(nameof(Mp4TrackInfoDisplay.LineCount)) { StringFormat = "{0:N0}" },
            Width = new GridLength(60),
        };

        dataGridTracks.Columns.Add(handlerColumn);
        dataGridTracks.Columns.Add(languageColumn);
        dataGridTracks.Columns.Add(nameColumn);
        dataGridTracks.Columns.Add(durationColumn);
        dataGridTracks.Columns.Add(lineCountColumn);

        dataGridTracks.Bind(TableView.SelectedItemProperty, new Binding(nameof(_vm.SelectedTrack)));
        dataGridTracks.SelectionChanged += vm.TracksGridSelectionChanged;
        dataGridTracks.AcceptOnRowDoubleTapOrEnter(vm.OkCommand);
        vm.TracksGrid = dataGridTracks;

        // Track order is presentation-only (OK uses the selected item), so the
        // in-place header sorter is safe.
        new TableViewHeaderSorter(dataGridTracks, ignoreDoubleTap: true)
            .AddSortable<Mp4TrackInfoDisplay, string>(handlerColumn, x => x.Format)
            .AddSortable<Mp4TrackInfoDisplay, string>(languageColumn, x => x.Language)
            .AddSortable<Mp4TrackInfoDisplay, string>(nameColumn, x => x.Name)
            .AddSortable<Mp4TrackInfoDisplay, TimeSpan>(durationColumn, x => x.Duration)
            .AddSortable<Mp4TrackInfoDisplay, int>(lineCountColumn, x => x.LineCount);

        // Fit the narrow columns to their content so Name (the star column) gets the rest.
        var trackDurationConverter = new TimeSpanToDisplayFullConverter();
        TableViewExtras.AutoFitColumnsOnItemsChanged(dataGridTracks, _vm.Tracks,
            (handlerColumn, x => x.Format),
            (languageColumn, x => x.Language),
            (durationColumn, x => trackDurationConverter.Convert(x.Duration, typeof(string), null, CultureInfo.CurrentCulture) as string),
            (lineCountColumn, x => x.LineCount.ToString("N0", CultureInfo.CurrentCulture)));

        return dataGridTracks;
    }

    private TableView MakeSubtitleView(PickMp4TrackViewModel vm)
    {
        var fullTimeConverter = new TimeSpanToDisplayFullConverter();
        var shortTimeConverter = new TimeSpanToDisplayShortConverter();
        var dataGridSubtitle = TableViewExtras.MakeTableView(multiSelect: false);
        dataGridSubtitle.WithAccessibleName(Se.Language.General.Preview);
        dataGridSubtitle.Width = double.NaN;
        dataGridSubtitle.Height = double.NaN;
        dataGridSubtitle.DataContext = _vm;
        dataGridSubtitle.ItemsSource = _vm.Rows;

        // No sorter here: the preview shows subtitle cues in subtitle order.
        dataGridSubtitle.Columns.AddRange(new TableViewColumn[]
        {
                new SeTableViewColumn
                {
                    Header = Se.Language.General.NumberSymbol,
                    CellTheme = UiUtil.TableViewCellTheme,
                    HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
                    Binding = new Binding(nameof(Mp4SubtitleCueDisplay.Number)),
                    Width = new GridLength(60),
                },
                new SeTableViewColumn
                {
                    Header = Se.Language.General.Show,
                    CellTheme = UiUtil.TableViewCellTheme,
                    HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
                    Binding = new Binding(nameof(Mp4SubtitleCueDisplay.Show)) { Converter = fullTimeConverter },
                    Width = new GridLength(120),
                },
                new SeTableViewColumn
                {
                    Header = Se.Language.General.Duration,
                    CellTheme = UiUtil.TableViewCellTheme,
                    HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
                    Binding = new Binding(nameof(Mp4SubtitleCueDisplay.Duration)) { Converter = shortTimeConverter },
                    Width = new GridLength(90),
                },
                new SeTableViewColumn
                {
                    Header = Se.Language.General.TextOrImage,
                    CellTheme = UiUtil.TableViewCellTheme,
                    HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
                    Width = new GridLength(1, GridUnitType.Star),
                    NameBinding = new Binding(nameof(Mp4SubtitleCueDisplay.Text)),
                    CellTemplate = new FuncDataTemplate<Mp4SubtitleCueDisplay>((item, _) =>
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
        TableViewExtras.AutoFitColumnsOnItemsChanged(dataGridSubtitle, _vm.Rows,
            (dataGridSubtitle.Columns[0], x => x.Number.ToString(CultureInfo.CurrentCulture)),
            (dataGridSubtitle.Columns[1], x => fullTimeConverter.Convert(x.Show, typeof(string), null, CultureInfo.CurrentCulture) as string),
            (dataGridSubtitle.Columns[2], x => shortTimeConverter.Convert(x.Duration, typeof(string), null, CultureInfo.CurrentCulture) as string));

        return dataGridSubtitle;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        _vm.OnKeyDown(e);
    }
}