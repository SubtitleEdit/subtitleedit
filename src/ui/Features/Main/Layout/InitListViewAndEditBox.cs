using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Nikse.SubtitleEdit.Controls;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Features.Shared.TextBoxUtils;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.ValueConverters;
using Optris.Icons.Avalonia;
using ScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility;
using MenuItem = Avalonia.Controls.MenuItem;
using ToggleButton = Avalonia.Controls.Primitives.ToggleButton;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

public static partial class InitListViewAndEditBox
{
    // The text box's own floor - unchanged, so the default layout looks exactly as before.
    private const double SubtitleTextBoxMinimumHeight = 92;
    // Starting floor for the edit section, replaced by a measured value on first layout (see
    // TrackEditSectionMinimumHeight). textEditGrid is "Auto,*,Auto": the "Text" header and the
    // "Line length / Total chars" panel sit above and below the box, and the floor has to cover
    // all three - sized to the box alone, the box (which cannot shrink past its own MinHeight)
    // overflows its row and draws over the labels underneath (#10271).
    private const double EditGridMinimumHeight = SubtitleTextBoxMinimumHeight;
    private const double EditGridMargin = 10;

    /// <summary>Name of the up/down column of the edit section.</summary>
    internal const string TimeControlsPanelName = "SubtitleTimeControlsPanel";
    // The subtitle grid row is Star, so without a floor the splitter can drag it away to
    // nothing and there is no handle left to drag back (#10271).
    private const double SubtitleGridMinimumHeight = 45;

    public static Grid MakeLayoutListViewAndEditBox(MainView mainPage, MainViewModel vm)
    {
        return MakeLayoutListViewAndEditBox(mainPage, vm, detachedEditBox: false, out _);
    }

    /// <summary>
    /// Builds the subtitle grid and the edit box. With <paramref name="detachedEditBox"/> the
    /// edit box is returned via <paramref name="editSection"/> instead of being docked below
    /// the grid, so a layout can place it elsewhere (layout 10 puts it under the waveform,
    /// like SE4/Aegisub - issue #13940).
    /// </summary>
    internal static Grid MakeLayoutListViewAndEditBox(MainView mainPage, MainViewModel vm, bool detachedEditBox, out Grid editSection)
    {
        mainPage.DataContext = vm;

        // The widths were only stored on exit, so every rebuild (Options/OK, layout switch,
        // re-dock) restored the widths of the last session and dropped the ones the user had
        // dragged since (#17217). Carry the outgoing grid's widths over to the new one.
        SaveSubtitleGridColumnWidths(vm.SubtitleGridColumnManager);

        // Unhook events from the old SubtitleGrid if it exists
        if (vm.SubtitleGrid != null)
        {
            vm.SubtitleGrid.SelectionChanged -= vm.SubtitleGrid_SelectionChanged;
            vm.SubtitleGrid.Tapped -= vm.OnSubtitleGridSingleTapped;
            vm.SubtitleGrid.DoubleTapped -= vm.OnSubtitleGridDoubleTapped;

            if (vm.SubtitleGridDropHost != null)
            {
                vm.SubtitleGridDropHost.PointerPressed -= vm.SubtitleGrid_PointerPressed;
                vm.SubtitleGridDropHost.RemoveHandler(InputElement.DoubleTappedEvent, vm.SubtitleGridDropHost_DoubleTapped);
                vm.SubtitleGridDropHost.RemoveHandler(InputElement.PointerPressedEvent, vm.SubtitleGrid_PointerPressed);
                vm.SubtitleGridDropHost.RemoveHandler(InputElement.PointerReleasedEvent, vm.SubtitleGrid_PointerReleased);
                vm.SubtitleGridDropHost.RemoveHandler(InputElement.PointerMovedEvent, vm.SubtitleGrid_PointerMoved);
                vm.SubtitleGridDropHost.ContextFlyout = null;
                vm.SubtitleGridDropHost = null;
            }

            // Clear the grid to help with garbage collection
            vm.SubtitleGrid.ItemsSource = null;
        }

        vm.SubtitleGridAlternatingRowBrush = null;

        // A layout with its own (detached) text box keeps it where the layout puts it; the
        // position setting only moves a text box docked with the grid.
        var editBoxPosition = detachedEditBox ? SubtitleEditBoxPosition.Below : SubtitleEditBoxPositionDisplay.FromSettings();
        var gridRowIndex = editBoxPosition == SubtitleEditBoxPosition.Above ? 1 : 0;
        var editRowIndex = editBoxPosition == SubtitleEditBoxPosition.Above ? 0 : 1;

        var mainGrid = new Grid();
        var subtitleGridRow = new RowDefinition(GridLength.Star) { MinHeight = SubtitleGridMinimumHeight };
        if (detachedEditBox || editBoxPosition == SubtitleEditBoxPosition.Inline)
        {
            mainGrid.RowDefinitions.Add(subtitleGridRow);
        }
        else if (editBoxPosition == SubtitleEditBoxPosition.Above)
        {
            mainGrid.RowDefinitions.Add(MakeEditSectionRow(vm));
            mainGrid.RowDefinitions.Add(subtitleGridRow);
        }
        else
        {
            // GridSplitter constrains the row definition, so include editGrid's outer
            // margin to preserve the text box's 92 px minimum at the drag limit.
            mainGrid.RowDefinitions.Add(subtitleGridRow);
            mainGrid.RowDefinitions.Add(MakeEditSectionRow(vm));
        }

        // TableView (Avalonia 12.1) pilot #3, after Show history (#12704) and the OCR grid
        // (#13001): the main subtitle grid. TableView rows are ListBoxItems, so keyboard
        // focus moves to the current row and UI Automation exposes it to screen readers -
        // the DataGrid kept focus on itself, which made the grid unusable with a screen
        // reader (issue #13015). Grid lines come from the TableView cell themes; sorting
        // was already disabled on the DataGrid and TableView has none.
        var subtitleGrid = TableViewExtras.MakeTableView();
        subtitleGrid.Classes.Add("subtitle-grid");

        // TableView itself is not focusable by default, and with no rows there is no focusable
        // row container either - so an empty grid left the window without any focusable content.
        // Keyboard focus then either stayed on the window root (Avalonia's AccessKeyHandler
        // ignores all keys in that state, so Alt appeared dead and no access keys were
        // underlined) or, once it reached the menu bar, could never leave it again because the
        // menu deactivation had no focus target to restore to (#13111). The grid is both the
        // startup focus target and that deactivation fallback, so it must be able to hold focus
        // even with no rows - like an empty list view on Windows.
        subtitleGrid.Focusable = true;

        // Without a name a screen reader announced the main grid as a bare "list" (#12087).
        AutomationProperties.SetName(subtitleGrid, Se.Language.General.Subtitles);

        subtitleGrid.Height = double.NaN;
        subtitleGrid.Margin = new Thickness(Se.Settings.Appearance.GridCompactMode ? 0 : 2);
        subtitleGrid.ItemsSource = vm.Subtitles;
        subtitleGrid.DataContext = vm.Subtitles;
        subtitleGrid.FontSize = Se.Settings.Appearance.SubtitleGridFontSize;

        // Keep the vertical scrollbar at its full width instead of the thin
        // expand-on-hover overlay: it then reserves its own layout space, so it never
        // covers the outermost text column (the DataGrid needed an empty trailing
        // gutter column for this, issue #12351) and it is an easier drag target.
        ScrollViewer.SetAllowAutoHide(subtitleGrid, false);

        vm.SubtitleGrid = subtitleGrid;
        vm.SubtitleGridDragSelect = new TableViewDragSelect(subtitleGrid, vm.ApplyDragSelectRange);

        // Keep the view on the row being edited when a row changes height (#13619). Rows are
        // one or two text lines, and the virtualizing panel re-estimates its pixel extent from
        // the average realized row height - so breaking a line into two grew the estimate and
        // scrolled the grid tens of rows away from the line the user was editing.
        TableViewScrollAnchor.Attach(subtitleGrid);

        // hack to make drag and drop work on the grid - also on empty rows
        var dropHost = new Border
        {
            Background = Brushes.Transparent,
            // Index-mapped scrollbar (#13579): hides the grid's native pixel-mapped vertical
            // bar and docks a row-index one beside it, so the thumb no longer jitters with
            // the virtualization panel's extent re-estimates on variable-height rows.
            Child = new TableViewIndexScrollBar(vm.SubtitleGrid)
        };
        vm.SubtitleGridDropHost = dropHost;
        DragDrop.SetAllowDrop(dropHost, true);
        dropHost.AddHandler(DragDrop.DragOverEvent, vm.SubtitleGridOnDragOver, RoutingStrategies.Bubble);
        dropHost.AddHandler(DragDrop.DropEvent, vm.SubtitleGridOnDrop, RoutingStrategies.Bubble);

        vm.SubtitleGrid.Tapped += vm.OnSubtitleGridSingleTapped;
        dropHost.AddHandler(InputElement.DoubleTappedEvent, vm.SubtitleGridDropHost_DoubleTapped, RoutingStrategies.Bubble, handledEventsToo: true);

        var fullTimeConverter = new TimeSpanToDisplayFullConverter { GetExactFrameGrid = () => vm.ExactFrameGrid };
        var shortTimeConverter = new TimeSpanToDisplayShortConverter();
        MultiBinding DurationBinding() => TimeSpanToDisplayShortConverter.IntervalBinding(
            nameof(SubtitleLineViewModel.StartTime), nameof(SubtitleLineViewModel.Duration), shortTimeConverter, () => vm.ExactFrameGrid);
        var doubleRoundedConverter = new DoubleToOneDecimalConverter();
        var cpsWmpConverter = new DoubleToOneDecimalHideMaxConverter();
        var notNullConverter = new NotNullConverter();
        var nullToOpacityConverter = new NullToOpacityConverter();
        var syntaxHighlightingConverter = new TextWithSubtitleSyntaxHighlightingConverter();
        // The original column gets its own converter that is never armed with the spell checker:
        // the live dictionary is the working subtitle's, and in translation mode the original is
        // another language, so every French word was underlined against the Arabic dictionary
        // (issue #16211). The original edit text box is not spell checked either.
        var originalSyntaxHighlightingConverter = new TextWithSubtitleSyntaxHighlightingConverter();
        var textToFlowDirectionConverter = new TextToFlowDirectionConverter();
        vm.SubtitleDataGridSyntaxHighlighting = syntaxHighlightingConverter;
        // How the Text/Original cells fit their text to the window (feature #11590). Read once here;
        // the grid is rebuilt when settings are applied, so a changed mode takes effect then.
        var gridTextDisplayMode = SubtitleGridTextDisplayModeDisplay.FromSettings();
        var gapConverter = new DoubleToDisplayShortConverter();
        var inverseBooleanConverter = InverseBooleanConverter.Instance;
        var bookmarkColorConverter = new BookmarkColorToBrushConverter();
        var booleanToGridLengthConverter = new BooleanToGridLengthConverter();
        var booleanAndConverter = BooleanAndConverter.Instance;

        // Optional alternating row background (Options > Settings > Appearance)
        SolidColorBrush? alternatingRowBrush = null;
        if (Se.Settings.Appearance.GridAlternatingRows)
        {
            var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
            var altColorHex = UiTheme.GetGridAlternatingRowColorHex(isDark);
            try
            {
                if (!string.IsNullOrWhiteSpace(altColorHex))
                {
                    alternatingRowBrush = new SolidColorBrush(altColorHex.FromHexToColor());
                    vm.SubtitleGridAlternatingRowBrush = alternatingRowBrush;
                }
            }
            catch
            {
                alternatingRowBrush = null;
            }
        }

        // Collapse hidden rows (style bindings evaluate against the row's item).
        TableViewExtras.BindRowProperty(vm.SubtitleGrid, Visual.IsVisibleProperty,
            new Binding(nameof(SubtitleLineViewModel.IsHidden)) { Converter = inverseBooleanConverter });

        // Expose "number: text, start - end, duration" as the row's accessible name so
        // screen readers announce the full row like SE4's list view did (issues #13015,
        // #12087). Text stays right after the number so browsing by content is fast; the
        // time codes follow for review. The error summary is appended because the grid's
        // cell tints are the only other signal for rule violations, and color never
        // reaches the accessibility tree.
        TableViewExtras.BindRowProperty(vm.SubtitleGrid, AutomationProperties.NameProperty,
            new MultiBinding
            {
                StringFormat = "{0}: {1}, {2} - {3}, {4}{5}",
                Bindings =
                {
                    new Binding(nameof(SubtitleLineViewModel.Number)),
                    new Binding(nameof(SubtitleLineViewModel.Text)),
                    new Binding(nameof(SubtitleLineViewModel.StartTime)) { Converter = fullTimeConverter, Mode = BindingMode.OneWay },
                    new Binding(nameof(SubtitleLineViewModel.EndTime)) { Converter = fullTimeConverter, Mode = BindingMode.OneWay },
                    DurationBinding(),
                    new Binding(nameof(SubtitleLineViewModel.AccessibleErrorText)),
                },
            });

        // Tint every other row. Selection still wins because :selected has priority.
        if (alternatingRowBrush != null)
        {
            TableViewExtras.ApplyAlternatingRows(vm.SubtitleGrid, alternatingRowBrush);
        }

        var columnManager = new TableViewColumnManager(vm.SubtitleGrid);
        vm.SubtitleGridColumnManager = columnManager;

        columnManager.Add(new SeTableViewColumn
        {
            Header = Se.Language.General.NumberSymbol,
            Tag = SubtitleGridColumnKeys.Number,
            Width = new GridLength(50),
            MinWidth = 40,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, namescope) =>
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                         new Icon
                         {
                            Value = IconNames.Bookmark,
                            [!Icon.ForegroundProperty] = new Binding(nameof(SubtitleLineViewModel.BookmarkColor)) { Converter = bookmarkColorConverter },
                            VerticalAlignment = VerticalAlignment.Center,
                            IsHitTestVisible = false,
                            [!Visual.OpacityProperty] = new Binding(nameof(SubtitleLineViewModel.Bookmark)) { Converter = nullToOpacityConverter },
                         },
                         // NumberDisplay, not Number: a reference-only row is not part of the
                         // working subtitle and shows no number (#13449).
                         new TextBlock
                         {
                             VerticalAlignment = VerticalAlignment.Center,
                             Padding = new Thickness(0, 1),
                             [!TextBlock.TextProperty] = new Binding(nameof(SubtitleLineViewModel.NumberDisplay)),
                         }
                    }
                })
        });

        var startColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Show,
            Tag = SubtitleGridColumnKeys.Start,
            Width = new GridLength(120),
            MinWidth = 100,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) =>
            {
                var border = MakeErrorCell(nameof(SubtitleLineViewModel.StartTimeBackgroundBrush), SubtitleGridErrorCell.StartTime);
                var textBlock = new TextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    [!TextBlock.TextProperty] = new Binding(nameof(SubtitleLineViewModel.StartTime)) { Converter = fullTimeConverter, Mode = BindingMode.OneWay },
                };
                border.Child = textBlock;
                return border;
            }),
        };
        columnManager.Add(startColumn);
        startColumn.Bind(SeTableViewColumn.IsVisibleProperty, new Binding(nameof(vm.ShowColumnStartTime))
        {
            Mode = BindingMode.OneWay,
            Source = vm
        });

        var hideColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Hide,
            Tag = SubtitleGridColumnKeys.End,
            Width = new GridLength(120),
            MinWidth = 100,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) =>
            {
                var border = MakeErrorCell(nameof(SubtitleLineViewModel.EndTimeBackgroundBrush), SubtitleGridErrorCell.EndTime);
                var textBlock = new TextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    [!TextBlock.TextProperty] = new Binding(nameof(SubtitleLineViewModel.EndTime)) { Converter = fullTimeConverter, Mode = BindingMode.OneWay },
                };
                border.Child = textBlock;
                return border;
            }),
        };
        columnManager.Add(hideColumn);
        hideColumn.Bind(SeTableViewColumn.IsVisibleProperty, new Binding(nameof(vm.ShowColumnEndTime))
        {
            Mode = BindingMode.OneWay,
            Source = vm
        });

        // The DataGrid sized this column to content (Auto); TableView's layout treats
        // Auto as star, so use a fixed width that fits the "8:88,888" duration format.
        var columnDuration = new SeTableViewColumn
        {
            Header = Se.Language.General.Duration,
            Tag = SubtitleGridColumnKeys.Duration,
            Width = new GridLength(90),
            MinWidth = 60,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) =>
            {
                var border = MakeErrorCell(nameof(SubtitleLineViewModel.DurationBackgroundBrush), SubtitleGridErrorCell.Duration);

                var textBlock = new TextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    [!TextBlock.TextProperty] = DurationBinding(),
                };

                border.Child = textBlock;
                return border;
            })
        };
        columnManager.Add(columnDuration);
        columnDuration.Bind(SeTableViewColumn.IsVisibleProperty, new Binding(nameof(vm.ShowColumnDuration))
        {
            Mode = BindingMode.OneWay,
            Source = vm,
        });
        var teletextColumn = new SeTableViewColumn
        {
            Header = "TT",
            Tag = SubtitleGridColumnKeys.Teletext,
            Width = new GridLength(70),
            MinWidth = 60,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) => new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                [!TextBlock.TextProperty] = new Binding(nameof(SubtitleLineViewModel.TeletextDisplay))
                {
                    Mode = BindingMode.OneWay,
                },
            }),
        };
        columnManager.Add(teletextColumn);
        teletextColumn.Bind(SeTableViewColumn.IsVisibleProperty, new Binding(nameof(vm.IsTeletextColumnVisible))
        {
            Mode = BindingMode.OneWay,
            Source = vm,
        });

        // Forced narrative: a check mark shown only on marked lines, like the bookmark icon in
        // the number column - the mark is set with the toggle command, not by clicking the cell
        // (#14322).
        var forcedColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Forced,
            Tag = SubtitleGridColumnKeys.Forced,
            Width = new GridLength(70),
            MinWidth = 50,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) => new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false,
                [AutomationProperties.NameProperty] = Se.Language.General.Forced,
                [!Visual.IsVisibleProperty] = new Binding(nameof(SubtitleLineViewModel.Forced))
                {
                    Mode = BindingMode.OneWay,
                },
            }),
        };
        columnManager.Add(forcedColumn);
        forcedColumn.Bind(SeTableViewColumn.IsVisibleProperty, new Binding(nameof(vm.ShowColumnForced))
        {
            Mode = BindingMode.OneWay,
            Source = vm,
        });

        // Read once per grid build, like the grid font: ApplySettings rebuilds the layout, so
        // toggling the setting takes effect as soon as Settings is closed (#14316).
        var gridTextAlignment = Se.Settings.Appearance.SubtitleGridCenterText
            ? TextAlignment.Center
            : TextAlignment.Start;

        // The original image of each line after OCR (#17066), like the OCR window's image column:
        // decoded fresh per realized row (nothing cached), cropped to the text, on the shared image
        // preview backdrop so light text on transparency shows on a light grid. Only shown while
        // the image source of the last OCR session is kept.
        var ocrImageBackground = ImagePreviewBackground.CreateBrush();
        var ocrImageColumn = new SeTableViewColumn
        {
            Header = Se.Language.Ocr.OcrImage,
            Tag = SubtitleGridColumnKeys.OcrImage,
            // Star-sized like the OCR window's image column (#10533): it shares the width with the
            // Text column instead of pushing it out of a narrow grid next to the video player.
            Width = new GridLength(1, GridUnitType.Star),
            MinWidth = 60,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) =>
            {
                var panel = new Panel { Margin = new Thickness(3) };

                // FuncDataTemplate gets null items while the grid swaps its ItemsSource.
                var bitmap = value == null ? null : vm.GetOcrImage(value);
                if (bitmap != null)
                {
                    panel.Children.Add(new Border
                    {
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Center,
                        Background = ocrImageBackground,
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(3),
                        Child = new Image
                        {
                            Source = bitmap,
                            Stretch = Stretch.Uniform,
                            MaxHeight = OcrImageColumnMaxImageHeight,
                        },
                    });
                }

                return panel;
            }),
        };
        columnManager.Add(ocrImageColumn);
        ocrImageColumn.Bind(SeTableViewColumn.IsVisibleProperty, new MultiBinding
        {
            Converter = booleanAndConverter,
            Bindings =
            {
                new Binding(nameof(vm.HasOcrImageSource)) { Source = vm, Mode = BindingMode.OneWay },
                new Binding(nameof(vm.ShowColumnOcrImage)) { Source = vm, Mode = BindingMode.OneWay },
            },
        });

        var textColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Text,
            Tag = SubtitleGridColumnKeys.Text,
            Width = new GridLength(1, GridUnitType.Star),
            MinWidth = 100,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) =>
            {
                var border = MakeErrorCell(nameof(SubtitleLineViewModel.TextBackgroundBrush), SubtitleGridErrorCell.Text);

                var textBlock = new SubtitleGridTextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    [!TextBlock.TextAlignmentProperty] = new MultiBinding
                    {
                        Converter = TeletextAlignmentPreviewConverter.Instance,
                        // The alignment to use when the teletext preview is not overriding it.
                        ConverterParameter = gridTextAlignment,
                        Bindings =
                        {
                            new Binding(nameof(vm.IsTeletextPreviewActive)) { Source = vm, Mode = BindingMode.OneWay },
                            new Binding(nameof(SubtitleLineViewModel.TeletextTextAlignment)) { Mode = BindingMode.OneWay },
                        },
                    },
                    // Lets the subtitle grid context menu find the word under the pointer (live spell check)
                    Tag = SubtitleGridColumnKeys.Text,
                    [!Visual.EffectProperty] = new Binding(nameof(vm.SubtitleTextEffect)) { Source = vm, Mode = BindingMode.OneWay },
                    [!TextBlock.InlinesProperty] = new Binding(nameof(SubtitleLineViewModel.Text)) { Converter = syntaxHighlightingConverter, Mode = BindingMode.OneWay },
                    [!TextBlock.FlowDirectionProperty] = new Binding(nameof(SubtitleLineViewModel.Text)) { Converter = textToFlowDirectionConverter, Mode = BindingMode.OneWay },
                };
                SubtitleGridTextDisplayModeDisplay.ApplyTo(textBlock, gridTextDisplayMode);
                RtlItalicOverhang.Attach(textBlock);

                if (!string.IsNullOrEmpty(Se.Settings.Appearance.SubtitleTextBoxAndGridFontName))
                {
                    textBlock.FontFamily = FontFamilyHelper.Make(Se.Settings.Appearance.SubtitleTextBoxAndGridFontName);
                }

                border.Child = textBlock;
                return border;
            })
        };
        columnManager.Add(textColumn);

        var originalColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.OriginalText,
            Tag = SubtitleGridColumnKeys.OriginalText,
            Width = new GridLength(1, GridUnitType.Star), // Stretch text column
            MinWidth = 100,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) =>
            {
                var border = new Border
                {
                    Padding = new Thickness(4, 2),
                };

                var textBlock = new SubtitleGridTextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    TextAlignment = gridTextAlignment,

                    // Lets the subtitle grid context menu tell this cell from a Text cell
                    Tag = SubtitleGridColumnKeys.OriginalText,
                    [!Visual.EffectProperty] = new Binding(nameof(vm.SubtitleTextEffect)) { Source = vm, Mode = BindingMode.OneWay },
                    [!TextBlock.InlinesProperty] = new Binding(nameof(SubtitleLineViewModel.OriginalText)) { Converter = originalSyntaxHighlightingConverter, Mode = BindingMode.OneWay },
                    [!TextBlock.FlowDirectionProperty] = new Binding(nameof(SubtitleLineViewModel.OriginalText)) { Converter = textToFlowDirectionConverter, Mode = BindingMode.OneWay },
                };
                SubtitleGridTextDisplayModeDisplay.ApplyTo(textBlock, gridTextDisplayMode);
                RtlItalicOverhang.Attach(textBlock);

                if (!string.IsNullOrEmpty(Se.Settings.Appearance.SubtitleTextBoxAndGridFontName))
                {
                    textBlock.FontFamily = FontFamilyHelper.Make(Se.Settings.Appearance.SubtitleTextBoxAndGridFontName);
                }

                border.Child = textBlock;
                return border;
            })
        };
        originalColumn.Bind(SeTableViewColumn.IsVisibleProperty, new Binding(nameof(vm.ShowColumnOriginalText))
        {
            Mode = BindingMode.OneWay,
            Source = vm
        });
        columnManager.Add(originalColumn);

        var styleColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Style,
            Tag = SubtitleGridColumnKeys.Style,
            Binding = new Binding(nameof(SubtitleLineViewModel.Style)),
            Width = new GridLength(120),
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        };

        var styleColumnMultiBinding = new MultiBinding
        {
            Converter = booleanAndConverter,
            Bindings =
            {
                new Binding(nameof(vm.IsFormatAssaOrSsa)) { Source = vm, Mode = BindingMode.OneWay },
                new Binding(nameof(vm.ShowColumnStyle)) { Source = vm, Mode = BindingMode.OneWay }
            }
        };
        styleColumn.Bind(SeTableViewColumn.IsVisibleProperty, styleColumnMultiBinding);
        columnManager.Add(styleColumn);

        // WebVTT has styles too, but as cue classes inside the cue text instead of a field on
        // the line - so it needs a column of its own, shown in place of the ASSA one.
        var webVttStyleColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Style,
            Tag = SubtitleGridColumnKeys.WebVttStyle,
            Binding = new Binding(nameof(SubtitleLineViewModel.WebVttStyle)) { Mode = BindingMode.OneWay },
            Width = new GridLength(120),
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        };
        webVttStyleColumn.Bind(SeTableViewColumn.IsVisibleProperty, new MultiBinding
        {
            Converter = booleanAndConverter,
            Bindings =
            {
                new Binding(nameof(vm.IsFormatWebVtt)) { Source = vm, Mode = BindingMode.OneWay },
                new Binding(nameof(vm.ShowColumnStyle)) { Source = vm, Mode = BindingMode.OneWay }
            }
        });
        columnManager.Add(webVttStyleColumn);

        var columnGap = new SeTableViewColumn
        {
            Header = Se.Language.General.Gap,
            Tag = SubtitleGridColumnKeys.Gap,
            Width = new GridLength(100),
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) =>
            {
                var border = MakeErrorCell(nameof(SubtitleLineViewModel.GapBackgroundBrush), SubtitleGridErrorCell.Gap);

                var textBlock = new TextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    [!TextBlock.TextProperty] = TimeSpanToDisplayShortConverter.IntervalBinding(
                        nameof(SubtitleLineViewModel.EndTime), nameof(SubtitleLineViewModel.Gap), gapConverter, () => vm.ExactFrameGrid),
                };

                border.Child = textBlock;
                return border;
            })
        };
        columnGap.Bind(SeTableViewColumn.IsVisibleProperty, new Binding(nameof(vm.ShowColumnGap))
        {
            Mode = BindingMode.OneWay,
            Source = vm,
        });
        columnManager.Add(columnGap);

        // Signed distance from the in/out cue to the nearest shot change (frames in frame mode,
        // otherwise milliseconds), tinted when Beautify time codes would move the cue.
        columnManager.Add(MakeShotChangeOffsetColumn(vm, SubtitleGridColumnKeys.ShotIn, Se.Language.General.ShotIn,
            nameof(SubtitleLineViewModel.ShotInDisplay), nameof(SubtitleLineViewModel.ShotInBackgroundBrush), nameof(vm.ShowColumnShotIn)));
        columnManager.Add(MakeShotChangeOffsetColumn(vm, SubtitleGridColumnKeys.ShotOut, Se.Language.General.ShotOut,
            nameof(SubtitleLineViewModel.ShotOutDisplay), nameof(SubtitleLineViewModel.ShotOutBackgroundBrush), nameof(vm.ShowColumnShotOut)));

        var actorColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Actor,
            Tag = SubtitleGridColumnKeys.Actor,
            Binding = new Binding(nameof(SubtitleLineViewModel.Actor)) { Mode = BindingMode.OneWay },
            Width = new GridLength(120),
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        };
        columnManager.Add(actorColumn);
        actorColumn.Bind(SeTableViewColumn.IsVisibleProperty, new MultiBinding
        {
            Converter = booleanAndConverter,
            Bindings =
            {
                new Binding(nameof(vm.IsFormatWebVtt)) { Source = vm, Mode = BindingMode.OneWay, Converter = inverseBooleanConverter },
                new Binding(nameof(vm.HasFormatActor)) { Source = vm, Mode = BindingMode.OneWay },
                new Binding(nameof(vm.ShowColumnActor)) { Source = vm, Mode = BindingMode.OneWay },
            }
        });

        // WebVTT's counterpart of the actor is the "<v Name>" voice inside the cue text; it
        // replaces the Actor column while a WebVTT file is open, sharing its show/hide toggle.
        var webVttVoiceColumn = new SeTableViewColumn
        {
            Header = Se.Language.File.WebVtt.Voice,
            Tag = SubtitleGridColumnKeys.WebVttVoice,
            Binding = new Binding(nameof(SubtitleLineViewModel.WebVttVoice)) { Mode = BindingMode.OneWay },
            Width = new GridLength(120),
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        };
        columnManager.Add(webVttVoiceColumn);
        webVttVoiceColumn.Bind(SeTableViewColumn.IsVisibleProperty, new MultiBinding
        {
            Converter = booleanAndConverter,
            Bindings =
            {
                new Binding(nameof(vm.IsFormatWebVtt)) { Source = vm, Mode = BindingMode.OneWay },
                new Binding(nameof(vm.ShowColumnActor)) { Source = vm, Mode = BindingMode.OneWay },
            }
        });

        var cpsColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Cps,
            Tag = SubtitleGridColumnKeys.Cps,
            Width = new GridLength(100),
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) =>
            {
                var border = MakeErrorCell(nameof(SubtitleLineViewModel.CpsBackgroundBrush), SubtitleGridErrorCell.Cps);

                var textBlock = new TextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    [!TextBlock.TextProperty] = new Binding(nameof(SubtitleLineViewModel.CharactersPerSecond)) { Converter = cpsWmpConverter, Mode = BindingMode.OneWay },
                };

                border.Child = textBlock;
                return border;
            })
        };
        columnManager.Add(cpsColumn);
        cpsColumn.Bind(SeTableViewColumn.IsVisibleProperty, new Binding(nameof(vm.ShowColumnCps))
        {
            Mode = BindingMode.OneWay,
            Source = vm,
        });
        
        var wpmColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Wpm,
            Tag = SubtitleGridColumnKeys.Wpm,
            Width = new GridLength(100),
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) =>
            {
                var border = MakeErrorCell(nameof(SubtitleLineViewModel.WpmBackgroundBrush), SubtitleGridErrorCell.Wpm);

                var textBlock = new TextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    [!TextBlock.TextProperty] = new Binding(nameof(SubtitleLineViewModel.WordsPerMinute)) { Converter = cpsWmpConverter, Mode = BindingMode.OneWay },
                };

                border.Child = textBlock;
                return border;
            })
        };
        columnManager.Add(wpmColumn);
        wpmColumn.Bind(SeTableViewColumn.IsVisibleProperty, new Binding(nameof(vm.ShowColumnWpm))
        {
            Mode = BindingMode.OneWay,
            Source = vm,
        });
        
        var pixelWidthColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.PixelWidth,
            Tag = SubtitleGridColumnKeys.PixelWidth,
            Width = new GridLength(100),
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) =>
            {
                var border = MakeErrorCell(nameof(SubtitleLineViewModel.PixelWidthBackgroundBrush), SubtitleGridErrorCell.PixelWidth);
                border.Child = new TextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    [!TextBlock.TextProperty] = new Binding(nameof(SubtitleLineViewModel.PixelWidth)) { Mode = BindingMode.OneWay },
                };
                return border;
            })
        };
        columnManager.Add(pixelWidthColumn);
        pixelWidthColumn.Bind(SeTableViewColumn.IsVisibleProperty, new Binding(nameof(vm.ShowColumnPixelWidth))
        {
            Mode = BindingMode.OneWay,
            Source = vm,
        });

        var layerColumn = new SeTableViewColumn
        {
            Header = Se.Language.General.Layer,
            Tag = SubtitleGridColumnKeys.Layer,
            Binding = new Binding(nameof(SubtitleLineViewModel.Layer)),
            Width = new GridLength(23),
            CellTheme = UiUtil.TableViewCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        };
        columnManager.Add(layerColumn);
        layerColumn.Bind(SeTableViewColumn.IsVisibleProperty, new Binding(nameof(vm.ShowColumnLayer))
        {
            Mode = BindingMode.OneWay,
            Source = vm,
        });

        DimReferenceOnlyCells(columnManager);

        columnManager.ApplyOrder(Se.Settings.General.SubtitleGridColumnOrder);
        RestoreSubtitleGridColumnWidths(columnManager);

        vm.SubtitleGrid.DataContext = vm.Subtitles;
        vm.SubtitleGrid.SelectionChanged += vm.SubtitleGrid_SelectionChanged;


        // Set up two-way binding for SelectedItem
        vm.SubtitleGrid[!TableView.SelectedItemProperty] = new Binding(nameof(vm.SelectedSubtitle))
        {
            Mode = BindingMode.TwoWay,
            Source = vm,
        };

        // SelectedIndex flows grid -> view model only. The view model drives the grid through
        // SelectedItem above and only ever writes SelectedSubtitleIndex alongside it, and a TwoWay
        // binding here echoed every grid-originated index change straight back: removing a row
        // above a multi-selection shifts the grid's SelectedIndex, the echo re-assigned that same
        // index, and SelectionModel.SelectedIndex's setter is Clear()+Select() even for an unchanged
        // value - the whole selection collapsed to one row (merge selected lines with a reference
        // row above the selection silently merged nothing).
        vm.SubtitleGrid[!TableView.SelectedIndexProperty] = new Binding(nameof(vm.SelectedSubtitleIndex))
        {
            Mode = BindingMode.OneWayToSource,
            Source = vm,
        };

        Grid.SetRow(dropHost, gridRowIndex);
        mainGrid.Children.Add(dropHost);

        // Create a Flyout for the DataGrid
        var flyout = new MenuFlyout();

        flyout.Opening += vm.SubtitleContextOpening;

        // The original image of the line after OCR (#17066), like "Show image" in the OCR window.
        var showOcrImageMenuItem = new MenuItem
        {
            Header = Se.Language.Main.ShowOcrImage,
            Command = vm.ShowOcrImageCommand,
            DataContext = vm,
            Icon = new Icon { Value = IconNames.Image, VerticalAlignment = VerticalAlignment.Center },
        };
        showOcrImageMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsShowOcrImageMenuItemVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(showOcrImageMenuItem);
        var sepOcrImage = new Separator { DataContext = vm };
        sepOcrImage.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsShowOcrImageMenuItemVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(sepOcrImage);

        var assaStylesMenuItem = new MenuItem
        {
            Header = Se.Language.General.Styles,
            DataContext = vm,
        };
        assaStylesMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.AreAssaContentMenuItemsVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(assaStylesMenuItem);
        vm.MenuItemStyles = assaStylesMenuItem;

        var assaActorsMenuItem = new MenuItem
        {
            Header = Se.Language.General.Actors,
            DataContext = vm,
        };
        assaActorsMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.AreAssaContentMenuItemsVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(assaActorsMenuItem);
        vm.MenuItemActors = assaActorsMenuItem;

        var sepAssa = new Separator { DataContext = vm };
        sepAssa.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.AreAssaContentMenuItemsVisible)));
        flyout.Items.Add(sepAssa);

        // WebVTT counterpart of the ASSA styles/actors block: cue classes and <v> voices.
        var webVttStylesMenuItem = new MenuItem
        {
            Header = Se.Language.General.Styles,
            DataContext = vm,
            Command = vm.SetWebVttStylesForSelectedLinesCommand,
        };
        webVttStylesMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.AreWebVttContentMenuItemsVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(webVttStylesMenuItem);

        var webVttVoicesMenuItem = new MenuItem
        {
            Header = Se.Language.File.WebVtt.Voices,
            DataContext = vm,
        };
        webVttVoicesMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.AreWebVttContentMenuItemsVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(webVttVoicesMenuItem);
        vm.MenuItemWebVttVoices = webVttVoicesMenuItem;

        var webVttBrowserPreviewMenuItem = new MenuItem
        {
            Header = Se.Language.File.WebVtt.BrowserPreview,
            DataContext = vm,
            Command = vm.ShowWebVttBrowserPreviewCommand,
        };
        webVttBrowserPreviewMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsWebVttBrowserPreviewVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(webVttBrowserPreviewMenuItem);

        var sepWebVtt = new Separator { DataContext = vm };
        sepWebVtt.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.AreWebVttContentMenuItemsVisible)));
        flyout.Items.Add(sepWebVtt);

        // YouTube timed text: line pen, position and window style (filled on opening)
        var yttMenuItem = new MenuItem
        {
            Header = Se.Language.File.Ytt.YouTube,
            DataContext = vm,
        };
        yttMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.AreYttContentMenuItemsVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(yttMenuItem);
        vm.MenuItemYtt = yttMenuItem;

        var sepYtt = new Separator { DataContext = vm };
        sepYtt.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.AreYttContentMenuItemsVisible)));
        flyout.Items.Add(sepYtt);

        var showStartTimeMenuItem = new MenuItem
        {
            Header = string.Format(Se.Language.General.ShowXColumn, Se.Language.General.Show),
            Command = vm.ToggleShowColumnStartTimeCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnStartTime)),
            }
        };
        showStartTimeMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(showStartTimeMenuItem);
        
        var showEndTimeMenuItem = new MenuItem
        {
            Header = string.Format(Se.Language.General.ShowXColumn, Se.Language.General.Hide),
            Command = vm.ToggleShowColumnEndTimeCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnEndTime)),
            }
        };
        showEndTimeMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(showEndTimeMenuItem);

        var showDurationMenuItem = new MenuItem
        {
            Header = Se.Language.General.ShowDurationColumn,
            Command = vm.ToggleShowColumnDurationCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnDuration)),
            }
        };
        showDurationMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(showDurationMenuItem);

        var showGapMenuItem = new MenuItem
        {
            Header = Se.Language.General.ShowGapColumn,
            Command = vm.ToggleShowColumnGapCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnGap)),
            }
        };
        showGapMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(showGapMenuItem);

        var showShotInMenuItem = new MenuItem
        {
            Header = Se.Language.General.ShowShotInColumn,
            Command = vm.ToggleShowColumnShotInCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnShotIn)),
            }
        };
        showShotInMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(showShotInMenuItem);

        var showShotOutMenuItem = new MenuItem
        {
            Header = Se.Language.General.ShowShotOutColumn,
            Command = vm.ToggleShowColumnShotOutCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnShotOut)),
            }
        };
        showShotOutMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(showShotOutMenuItem);

        var showStyleMenuItem = new MenuItem
        {
            Header = Se.Language.General.ShowStyleColumn,
            Command = vm.ToggleShowColumnStyleCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnStyle)),
            }
        };
        var showStyleColumnMultiBinding = new MultiBinding
        {
            Converter = booleanAndConverter,
            Bindings =
            {
                new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)) { Source = vm, Mode = BindingMode.OneWay },
                new Binding(nameof(vm.HasFormatStyle)) { Source = vm, Mode = BindingMode.OneWay }
            }
        };
        showStyleMenuItem.Bind(Visual.IsVisibleProperty, showStyleColumnMultiBinding);

        flyout.Items.Add(showStyleMenuItem);

        var showActorMenuItem = new MenuItem
        {
            // "Actor" for most formats, "Voice" for WebVTT - the two columns share this toggle.
            [!MenuItem.HeaderProperty] = new Binding(nameof(vm.ShowActorColumnMenuHeader)),
            Command = vm.ToggleShowColumnActorCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnActor)),
            }
        };
        showActorMenuItem.Bind(Visual.IsVisibleProperty, new MultiBinding
        {
            Converter = booleanAndConverter,
            Bindings =
            {
                new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)) { Source = vm, Mode = BindingMode.OneWay },
                new Binding(nameof(vm.HasFormatActor)) { Source = vm, Mode = BindingMode.OneWay },
            }
        });
        flyout.Items.Add(showActorMenuItem);

        var showCpsMenuItem = new MenuItem
        {
            Header = Se.Language.General.ShowCpsColumn,
            Command = vm.ToggleShowColumnCpsCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnCps)),
            }
        };
        showCpsMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(showCpsMenuItem);

        var showWpmMenuItem = new MenuItem
        {
            Header = Se.Language.General.ShowWpmColumn,
            Command = vm.ToggleShowColumnWpmCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnWpm)),
            }
        };
        showWpmMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(showWpmMenuItem);
        
        var showPixelWidthMenuItem = new MenuItem
        {
            Header = Se.Language.General.ShowPixelWidthColumn,
            Command = vm.ToggleShowColumnPixelWidthCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnPixelWidth)),
            }
        };
        showPixelWidthMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(showPixelWidthMenuItem);

        var showForcedMenuItem = new MenuItem
        {
            Header = Se.Language.General.ShowForcedColumn,
            Command = vm.ToggleShowColumnForcedCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnForced)),
            }
        };
        showForcedMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(showForcedMenuItem);

        var showOcrImageColumnMenuItem = new MenuItem
        {
            Header = Se.Language.General.ShowOcrImageColumn,
            Command = vm.ToggleShowColumnOcrImageCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnOcrImage)),
            }
        };
        showOcrImageColumnMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsShowOcrImageColumnMenuItemVisible)) { Mode = BindingMode.OneWay });
        flyout.Items.Add(showOcrImageColumnMenuItem);

        var showLayerMenuItem = new MenuItem
        {
            Header = Se.Language.General.ShowLayerColumn,
            Command = vm.ToggleShowColumnLayerCommand,
            DataContext = vm,
            Icon = new Icon
            {
                Value = IconNames.CheckBold,
                VerticalAlignment = VerticalAlignment.Center,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnLayer)),
            }
        };
        showLayerMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.ShowColumnLayerFlyoutMenuItem)) { Source = vm, Mode = BindingMode.OneWay });
        flyout.Items.Add(showLayerMenuItem);

        var columnsSeparator = new Separator { DataContext = vm };
        columnsSeparator.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)));
        flyout.Items.Add(columnsSeparator);

        // Show/hide plus reordering in one dialog (#14369) - the toggles above only cover
        // visibility, and the TableView has no column dragging.
        var columnsMenuItem = new MenuItem
        {
            Header = Se.Language.General.ColumnsDotDotDot,
            Command = vm.ShowGridColumnsDialogCommand,
            DataContext = vm,
        };
        columnsMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridFlyoutHeaderVisible)));
        flyout.Items.Add(columnsMenuItem);


        var deleteMenuItem = new MenuItem { Header = Se.Language.General.Delete, DataContext = vm };
        deleteMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        deleteMenuItem.Command = vm.DeleteSelectedLinesCommand;
        flyout.Items.Add(deleteMenuItem);

        var insertBeforeMenuItem = new MenuItem { Header = Se.Language.General.InsertBefore, DataContext = vm };
        insertBeforeMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        insertBeforeMenuItem.Command = vm.InsertLineBeforeCommand;
        flyout.Items.Add(insertBeforeMenuItem);

        var insertAfterMenuItem = new MenuItem { Header = Se.Language.General.InsertAfter, DataContext = vm };
        insertAfterMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        insertAfterMenuItem.Command = vm.InsertLineAfterCommand;
        flyout.Items.Add(insertAfterMenuItem);

        var duplicateMenuItem = new MenuItem { Header = Se.Language.Options.Shortcuts.DuplicateSelectedLines, DataContext = vm };
        duplicateMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        duplicateMenuItem.Command = vm.DuplicateSelectedLinesCommand;
        flyout.Items.Add(duplicateMenuItem);

        var insertLineMenuItem = new MenuItem { Header = Se.Language.General.InsertLine, DataContext = vm };
        insertLineMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsInsertLineNoSelectionVisible)));
        insertLineMenuItem.Command = vm.InsertLineAtEndCommand;
        flyout.Items.Add(insertLineMenuItem);

        var insertSubtitleFileAfterLineMenuItem = new MenuItem { Header = Se.Language.General.InsertSubtitleAfterCurrentLine, DataContext = vm };
        insertSubtitleFileAfterLineMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsInsertSubtitleFileAfterLineVisible)));
        insertSubtitleFileAfterLineMenuItem.Command = vm.InsertSubtitleFileAfterThisLineCommand;
        flyout.Items.Add(insertSubtitleFileAfterLineMenuItem);

        // SE4 had "Copy as text to clipboard" right here - without it the copy commands are only
        // reachable via shortcuts, and the text-only ones have no default shortcut at all
        var copyToClipboardMenuItem = new MenuItem { Header = Se.Language.General.CopyToClipboard, DataContext = vm };
        copyToClipboardMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        copyToClipboardMenuItem.Command = vm.SubtitleGridCopyCommand;
        flyout.Items.Add(copyToClipboardMenuItem);

        var copyTextToClipboardMenuItem = new MenuItem { Header = Se.Language.General.CopyTextToClipboard, DataContext = vm };
        copyTextToClipboardMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        copyTextToClipboardMenuItem.Command = vm.CopyTextToClipboardCommand;
        flyout.Items.Add(copyTextToClipboardMenuItem);

        var copyOriginalTextToClipboardMenuItem = new MenuItem { Header = Se.Language.Options.Shortcuts.CopyTextFromOriginalToClipboard, DataContext = vm };
        copyOriginalTextToClipboardMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.ShowColumnOriginalText)));
        copyOriginalTextToClipboardMenuItem.Command = vm.CopyTextFromOriginalToClipboardCommand;
        flyout.Items.Add(copyOriginalTextToClipboardMenuItem);

        var copyOriginal = new MenuItem { Header = Se.Language.Main.CopyTextFromOriginalToCurrent, Command = vm.ColumnCopyTextFromOriginalToCurrentCommand };
        copyOriginal.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.ShowColumnOriginalText)));

        var columnMenuItem = new MenuItem
        {
            Header = Se.Language.General.Column,
            DataContext = vm,
            Items =
            {
                new MenuItem { Header = Se.Language.Main.DeleteText, Command = vm.ColumnDeleteTextCommand },
                new MenuItem { Header = Se.Language.Main.DeleteTextAndShiftCellsUp, Command = vm.ColumnDeleteTextAndShiftCellsUpCommand},
                new MenuItem { Header = Se.Language.Main.InsertEmptyTextAndShiftCellsDown, Command = vm.ColumnInsertEmptyTextAndShiftCellsDownCommand },
                new MenuItem { Header = Se.Language.Main.InsertTextFromSubtitleDotDotDot, Command = vm.ColumnInsertTextFromSubtitleCommand },
                copyOriginal,
                new MenuItem { Header = Se.Language.Main.PasteFromClipboardDotDotDot, Command = vm.ColumnPasteFromClipboardCommand},
                new MenuItem { Header = Se.Language.Main.TextUp, Command = vm.ColumnTextUpCommand },
                new MenuItem { Header = Se.Language.Main.TextDown, Command = vm.ColumnTextDownCommand },
            }
        };
        columnMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(columnMenuItem);

        var sep1 = new Separator { DataContext = vm };
        sep1.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(sep1);

        var splitMenuItem = new MenuItem { Header = Se.Language.General.SplitLine, DataContext = vm };
        splitMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        splitMenuItem.Command = vm.SplitCommand;
        flyout.Items.Add(splitMenuItem);

        var assistedSplitMenuItem = new MenuItem { Header = Se.Language.General.AssistedSplitDotDotDot, DataContext = vm };
        assistedSplitMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        assistedSplitMenuItem.Command = vm.AssistedSplitCommand;
        flyout.Items.Add(assistedSplitMenuItem);

        var assistedMoveMenuItem = new MenuItem { Header = Se.Language.General.AssistedMoveDotDotDot, DataContext = vm };
        assistedMoveMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        assistedMoveMenuItem.Command = vm.AssistedMoveCommand;
        flyout.Items.Add(assistedMoveMenuItem);

        var mergePreviousMenuItem = new MenuItem { Header = Se.Language.General.MergeBefore, DataContext = vm };
        mergePreviousMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsMergeWithNextOrPreviousVisible)));
        mergePreviousMenuItem.Command = vm.MergeWithLineBeforeCommand;
        flyout.Items.Add(mergePreviousMenuItem);

        var mergeNextMenuItem = new MenuItem { Header = Se.Language.General.MergeAfter, DataContext = vm };
        mergeNextMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsMergeWithNextOrPreviousVisible)));
        mergeNextMenuItem.Command = vm.MergeWithLineAfterCommand;
        flyout.Items.Add(mergeNextMenuItem);

        var mergeSelectedMenuItem = new MenuItem { Header = Se.Language.General.MergeSelected, DataContext = vm };
        mergeSelectedMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        mergeSelectedMenuItem.Command = vm.MergeSelectedLinesCommand;
        flyout.Items.Add(mergeSelectedMenuItem);
        vm.MenuItemMerge = mergeSelectedMenuItem;

        var mergeSelectedAsDialogMenuItem = new MenuItem { Header = Se.Language.General.MergeSelectedAsDialog, DataContext = vm };
        mergeSelectedAsDialogMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        mergeSelectedAsDialogMenuItem.Command = vm.MergeSelectedLinesDialogCommand;
        flyout.Items.Add(mergeSelectedAsDialogMenuItem);
        vm.MenuItemMergeAsDialog = mergeSelectedAsDialogMenuItem;

        var extendToLineBeforeMenuItem = new MenuItem { Header = Se.Language.General.ExtendBefore, DataContext = vm };
        extendToLineBeforeMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        extendToLineBeforeMenuItem.Command = vm.ExtendSelectedToPreviousCommand;
        flyout.Items.Add(extendToLineBeforeMenuItem);
        vm.MenuItemExtendToLineBefore = extendToLineBeforeMenuItem;

        var extendToLineAfterMenuItem = new MenuItem { Header = Se.Language.General.ExtendAfter, DataContext = vm };
        extendToLineAfterMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        extendToLineAfterMenuItem.Command = vm.ExtendSelectedToNextCommand;
        flyout.Items.Add(extendToLineAfterMenuItem);
        vm.MenuItemExtendToLineAfter = extendToLineAfterMenuItem;

        var sep2 = new Separator { DataContext = vm };
        sep2.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(sep2);

        var RemoveFormattingMenuItem = new MenuItem
        {
            Header = Se.Language.General.RemoveFormatting,
            DataContext = vm,
            Items =
            {
                new MenuItem
                {
                    Header = Se.Language.General.RemoveAllFormatting,
                    Command = vm.RemoveFormattingAllCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.General.RemoveBold,
                    Command = vm.RemoveFormattingBoldCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.General.RemoveItalic,
                    Command = vm.RemoveFormattingItalicCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.General.RemoveUnderline,
                    Command = vm.RemoveFormattingUnderlineCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.General.RemoveColor,
                    Command = vm.RemoveFormattingColorCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.General.RemoveFontName,
                    Command = vm.RemoveFormattingFontNameCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.General.RemoveFontSize,
                    Command = vm.RemoveFormattingFontSizeCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.General.RemoveAlignment,
                    Command = vm.RemoveFormattingAligmentCommand,
                    DataContext = vm,
                },
            }
        };
        RemoveFormattingMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(RemoveFormattingMenuItem);


        var italicMenuItem = new MenuItem
        {
            Header = Se.Language.General.Italic,
            Command = vm.ToggleLinesItalicCommand,
            DataContext = vm,
        };
        italicMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(italicMenuItem);

        var boldMenuItem = new MenuItem
        {
            Header = Se.Language.General.Bold,
            Command = vm.ToggleLinesBoldCommand,
            DataContext = vm,
        };
        boldMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(boldMenuItem);

        // EBU STL only (teletext boxing) - hidden for every other format, as in SE4.
        var boxMenuItem = new MenuItem
        {
            Header = Se.Language.General.Box,
            Command = vm.ToggleLinesBoxCommand,
            DataContext = vm,
        };
        boxMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsBoxMenuItemVisible)));
        flyout.Items.Add(boxMenuItem);

        var colorMenuItem = new MenuItem
        {
            Header = Se.Language.General.ColorDotDotDot,
            Command = vm.ShowColorPickerCommand,
            DataContext = vm,
        };
        colorMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(colorMenuItem);

        var fontNameMenuItem = new MenuItem
        {
            Header = Se.Language.General.FontNameDotDotDot,
            Command = vm.ShowFontNamePickerCommand,
            DataContext = vm,
        };
        fontNameMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(fontNameMenuItem);


        var alignmentMenuItem = new MenuItem
        {
            Header = Se.Language.General.AlignmentDotDotDot,
            Command = vm.ShowAlignmentPickerCommand,
            DataContext = vm,
        };
        alignmentMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(alignmentMenuItem);

        var bookmarkMenuItem = new MenuItem
        {
            Header = Se.Language.General.BookmarkDotDotDot,
            Command = vm.AddOrEditBookmarkCommand,
            DataContext = vm,
        };
        bookmarkMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(bookmarkMenuItem);

        var toggleForcedMenuItem = new MenuItem
        {
            Header = Se.Language.General.ToggleForced,
            Command = vm.ToggleForcedSelectedLinesCommand,
            DataContext = vm,
        };
        toggleForcedMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(toggleForcedMenuItem);

        var menuItemSelectedLines = new MenuItem
        {
            Header = Se.Language.General.SelectedLines,
            DataContext = vm,
            Items =
            {
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.SpeechToText,
                    Command = vm.SpeechToTextSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.TextToSpeech,
                    Command = vm.ShowVideoTextToSpeechSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.AutoTranslate,
                    Command = vm.AutoTranslateSelectedLinesCommand,
                    DataContext = vm,
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowAutoTranslateSelectedLines)),
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.ChangeCasing,
                    Command = vm.ChangeCasingSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.ChangeFormatting,
                    Command = vm.ShowToolsChangeFormattingSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.SetLayer,
                    Command = vm.ShowPickLayerCommand,
                    DataContext = vm,
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowLayer)),
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.FixCommonErrors,
                    Command = vm.FixCommonErrorsSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.AiReview,
                    Command = vm.AiReviewSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.MultipleReplace,
                    Command = vm.MultipleReplaceSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.AdjustDurations,
                    Command = vm.ShowToolsAdjustDurationsSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.ApplyDurationLimits,
                    Command = vm.ShowApplyDurationLimitsSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.BridgeGaps,
                    Command = vm.ShowBridgeGapsSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.BeautifyTimeCodes,
                    Command = vm.ShowBeautifyTimeCodesSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.ShowSelectedLinesEarlierLater,
                    Command = vm.ShowSyncAdjustAllTimesSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.VisualSync,
                    Command = vm.ShowVisualSyncSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.RemoveTextForHearingImpaired,
                    Command = vm.RemoveTextForHearingImpairedSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.RemoveUnicodeCharacters,
                    Command = vm.ShowToolsRemoveUnicodeCharactersSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.ConvertActors,
                    Command = vm.ShowToolsConvertActorsSelectedLinesCommand,
                    DataContext = vm,
                },
                new Separator { DataContext = vm },
                new MenuItem
                {
                    Header = Se.Language.General.Unbreak,
                    Command = vm.UnbreakCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.General.AutoBreak,
                    Command = vm.AutoBreakCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.SplitBreakLongLines,
                    Command = vm.ShowToolsSplitBreakLongLinesSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.EvenlyDistributeLines,
                    Command = vm.EvenlyDistributeSelectedLinesCommand,
                    DataContext = vm,
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.HasMultipleLinesSelected)),
                },
                new Separator { DataContext = vm },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.FillSelectedLinesWithClipboard,
                    Command = vm.FillSelectedLinesWithClipboardCommand,
                    DataContext = vm,
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.HasMultipleLinesSelected)),
                },
                new MenuItem
                {
                    [!MenuItem.HeaderProperty] = new Binding(nameof(vm.SurroundWith1Text)),
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsSurroundWith1Visible)),
                    Command = vm.SurroundWith1Command,
                    DataContext = vm,
                },
                new MenuItem
                {
                    [!MenuItem.HeaderProperty] = new Binding(nameof(vm.SurroundWith2Text)),
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsSurroundWith2Visible)),
                    Command = vm.SurroundWith2Command,
                    DataContext = vm,
                },
                new MenuItem
                {
                    [!MenuItem.HeaderProperty] = new Binding(nameof(vm.SurroundWith3Text)),
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsSurroundWith3Visible)),
                    Command = vm.SurroundWith3Command,
                    DataContext = vm,
                },
                new MenuItem
                {
                    [!MenuItem.HeaderProperty] = new Binding(nameof(vm.SurroundWith4Text)),
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsSurroundWith4Visible)),
                    Command = vm.SurroundWith4Command,
                    DataContext = vm,
                },
                new MenuItem
                {
                    [!MenuItem.HeaderProperty] = new Binding(nameof(vm.SurroundWith5Text)),
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsSurroundWith5Visible)),
                    Command = vm.SurroundWith5Command,
                    DataContext = vm,
                },
                new MenuItem
                {
                    [!MenuItem.HeaderProperty] = new Binding(nameof(vm.SurroundWith6Text)),
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsSurroundWith6Visible)),
                    Command = vm.SurroundWith6Command,
                    DataContext = vm,
                },
                new MenuItem
                {
                    [!MenuItem.HeaderProperty] = new Binding(nameof(vm.SurroundWith7Text)),
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsSurroundWith7Visible)),
                    Command = vm.SurroundWith7Command,
                    DataContext = vm,
                },
                new MenuItem
                {
                    [!MenuItem.HeaderProperty] = new Binding(nameof(vm.SurroundWith8Text)),
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsSurroundWith8Visible)),
                    Command = vm.SurroundWith8Command,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Video.CutVideoDotDotDot,
                    Command = vm.CutVideoSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.GenerateBurnIn,
                    Command = vm.ShowVideoBurnInSelectedLinesCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.Statistics,
                    Command = vm.StatisticsSelectedLinesCommand,
                    DataContext = vm,
                },
                new Separator { DataContext = vm },
                new MenuItem
                {
                    Header = Se.Language.Main.Menu.SaveAs,
                    Command = vm.SaveSelectedLinesAsCommand,
                    DataContext = vm,
                },
            }
        };
        menuItemSelectedLines.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(menuItemSelectedLines);

        // One command for both: while reading, it stops.
        var speakFromCurrentLineMenuItem = new MenuItem
        {
            Header = Se.Language.Video.TextToSpeech.SpeakFromCurrentLineDotDotDot,
            Command = vm.SpeakFromCurrentLineCommand,
            DataContext = vm,
        };
        speakFromCurrentLineMenuItem.Bind(Visual.IsVisibleProperty, new MultiBinding
        {
            Converter = BoolConverters.And,
            Bindings =
            {
                new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)),
                new Binding(nameof(vm.IsSpeakingFromLine)) { Converter = BoolConverters.Not },
            },
        });
        flyout.Items.Add(speakFromCurrentLineMenuItem);

        var stopSpeakingMenuItem = new MenuItem
        {
            Header = Se.Language.Video.TextToSpeech.StopSpeaking,
            Command = vm.SpeakFromCurrentLineCommand,
            DataContext = vm,
        };
        stopSpeakingMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSpeakingFromLine)));
        flyout.Items.Add(stopSpeakingMenuItem);

        var saveForcedLinesAsMenuItem = new MenuItem
        {
            Header = Se.Language.General.SaveForcedLinesAs,
            Command = vm.SaveForcedLinesAsCommand,
            DataContext = vm,
        };
        saveForcedLinesAsMenuItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsSubtitleGridDataMenuVisible)));
        flyout.Items.Add(saveForcedLinesAsMenuItem);


        // Set the ContextFlyout on the drop host so right-clicks on empty space also show the menu
        dropHost.ContextFlyout = flyout;
        FrequentMenuCommands.Watch(vm, flyout, "SubtitleGrid");
        FrequentMenuCommands.Watch(vm, columnMenuItem, "SubtitleGrid/Column");
        FrequentMenuCommands.Watch(vm, RemoveFormattingMenuItem, "SubtitleGrid/RemoveFormatting");
        FrequentMenuCommands.Watch(vm, menuItemSelectedLines, "SubtitleGrid/SelectedLines");
        // In undocked mode the tool windows are topmost while SE is active (#11971), which
        // covers this context menu and its cascaded submenus (#13325).
        WindowService.SuspendUndockedTopmostWhileOpen(flyout);
        dropHost.AddHandler(InputElement.PointerPressedEvent, vm.SubtitleGrid_PointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        dropHost.AddHandler(InputElement.PointerReleasedEvent, vm.SubtitleGrid_PointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        dropHost.AddHandler(InputElement.PointerMovedEvent, vm.SubtitleGrid_PointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);

        // Edit area - restructured with time controls on left, multiline text on right
        var editGrid = new Grid
        {
            Margin = new Thickness(EditGridMargin),
            MinHeight = EditGridMinimumHeight,
            ColumnDefinitions = new ColumnDefinitions("Auto, *"), // Two columns: left for time controls, right for text
            // Star so the section grows when the user drags the splitter above it (#10271):
            // with Auto, the extra pixel height from the splitter only added dead space below
            // the fixed-height text box.
            RowDefinitions = new RowDefinitions("*")
        };

        // A named region for the current line's times, text and buttons (#12087).
        editGrid.WithAccessibleGroup(Se.Language.General.EditSubtitle);

        // Left panel for time controls
        var timeControlsPanel = new StackPanel
        {
            Name = TimeControlsPanelName,
            Spacing = 6,
            Margin = new Thickness(0, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        
        var timeFieldHeight = Math.Max(28, EditorChrome.FieldHeight);

        // Start Time controls
        var startTimePanel = new StackPanel
        {
            Spacing = 0,
            Orientation = Orientation.Vertical,
            Margin = new Thickness(0, 0, 10, vm.ShowUpDownLabels ? 0 : 2),
        }.WithBindVisible(vm, nameof(vm.ShowUpDownStartTime));
        var startTimeLabel = new TextBlock
        {
            Text = Se.Language.General.Show,
            FontWeight = FontWeight.Bold
        }.WithBindVisible(vm, nameof(vm.ShowUpDownLabels));
        startTimePanel.Children.Add(startTimeLabel);
        var timeCodeUpDown = new TimeCodeUpDown
        {
            IsCompact = true,
            Height = timeFieldHeight,
            DataContext = vm,
            UseVideoOffset = true,
            GetExactFrameGrid = () => vm.ExactFrameGrid,
            [AutomationProperties.NameProperty] = Se.Language.General.StartTime,
        };
        // With a separate end-time editor, moving start should keep the end fixed
        // (StartTimeOnly). Without one, moving start drags the whole line keeping
        // its duration (StartTimeKeepDuration).
        var startTimeBindingName = nameof(vm.SelectedSubtitle) + "." + (Se.Settings.Appearance.ShowUpDownEndTime
            ? nameof(SubtitleLineViewModel.StartTimeOnly)
            : nameof(SubtitleLineViewModel.StartTimeKeepDuration));
        timeCodeUpDown[!TimeCodeUpDown.ValueProperty] = new Binding(startTimeBindingName)
        {
            Mode = BindingMode.TwoWay,
        };

        if (!vm.ShowUpDownLabels && Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(timeCodeUpDown, Se.Language.General.Show);
        }
        timeCodeUpDown.Bind(TimeCodeUpDown.IsEnabledProperty, new Binding(nameof(vm.AreTimeCodesEditable)) { Mode = BindingMode.OneWay });
        startTimePanel.Children.Add(timeCodeUpDown);
        timeCodeUpDown.ValueChanged += vm.StartTimeChanged;
        vm.EditBoxStartTimeUpDown = timeCodeUpDown;
        timeControlsPanel.Children.Add(startTimePanel);


        // End Time controls
        var endTimePanel = new StackPanel
        {
            Spacing = 0,
            Orientation = Orientation.Vertical,
            Margin = new Thickness(0, 0, 10, vm.ShowUpDownLabels ? 0 : 2),
        }.WithBindVisible(vm, nameof(vm.ShowUpDownEndTime));
        var endTimeLabel = new TextBlock
        {
            Text = Se.Language.General.Hide,
            FontWeight = FontWeight.Bold
        }.WithBindVisible(vm, nameof(vm.ShowUpDownLabels));
        endTimePanel.Children.Add(endTimeLabel);
        var endCodeUpDown = new TimeCodeUpDown
        {
            IsCompact = true,
            Height = timeFieldHeight,
            DataContext = vm,
            // Like the start time above: the row holds a video-relative time, the box shows
            // (and reads back) "time code + video offset", so it matches the grid's Hide column.
            UseVideoOffset = true,
            GetExactFrameGrid = () => vm.ExactFrameGrid,
            [AutomationProperties.NameProperty] = Se.Language.General.EndTime,
            [!TimeCodeUpDown.ValueProperty] = new Binding($"{nameof(vm.SelectedSubtitle)}.{nameof(SubtitleLineViewModel.EndTime)}")
            {
                Mode = BindingMode.TwoWay,
            }
        };
        if (!vm.ShowUpDownLabels && Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(endCodeUpDown, Se.Language.General.Hide);
        }
        endCodeUpDown.Bind(TimeCodeUpDown.IsEnabledProperty, new Binding(nameof(vm.AreTimeCodesEditable)) { Mode = BindingMode.OneWay });
        endTimePanel.Children.Add(endCodeUpDown);
        endCodeUpDown.ValueChanged += vm.EndTimeChanged;
        vm.EditBoxEndTimeUpDown = endCodeUpDown;
        timeControlsPanel.Children.Add(endTimePanel);

        // Duration display
        var durationPanel = new StackPanel
        {
            Spacing = 0,
            Orientation = Orientation.Vertical,
            Margin = new Thickness(0, 0, 10, vm.ShowUpDownLabels ? 0 : 2),
        }.WithBindVisible(vm, nameof(vm.ShowUpDownDuration));
        var durationLabel = new TextBlock
        {
            Text = Se.Language.General.Duration,
            FontWeight = FontWeight.Bold,
        }.WithBindVisible(vm, nameof(vm.ShowUpDownLabels));
        durationPanel.Children.Add(durationLabel);
        var durationUpDown = new SecondsUpDown
        {
            GetExactFrameGrid = () => vm.ExactFrameGrid,
            [!SecondsUpDown.FrameStartProperty] = new Binding($"{nameof(vm.SelectedSubtitle)}.{nameof(SubtitleLineViewModel.StartTime)}"),
            IsCompact = true,
            Height = timeFieldHeight,
            DataContext = vm,
            [AutomationProperties.NameProperty] = Se.Language.General.Duration,
            [!SecondsUpDown.ValueProperty] = new Binding($"{nameof(vm.SelectedSubtitle)}.{nameof(SubtitleLineViewModel.Duration)}")
            {
                Mode = BindingMode.TwoWay,
            },
            [!SecondsUpDown.BackgroundProperty] = new Binding($"{nameof(vm.SelectedSubtitle)}.{nameof(SubtitleLineViewModel.DurationBackgroundBrush)}")
        };
        if (!vm.ShowUpDownLabels && Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(durationUpDown, Se.Language.General.Duration);
        }
        durationUpDown.Bind(SecondsUpDown.IsEnabledProperty, new Binding(nameof(vm.AreTimeCodesEditable)) { Mode = BindingMode.OneWay });
        durationUpDown.ValueChanged += (_, _) => vm.DurationChanged();
        vm.EditBoxDurationUpDown = durationUpDown;
        durationPanel.Children.Add(durationUpDown);
        timeControlsPanel.Children.Add(durationPanel);

        // Fit the three time fields once per layout, including their labels and spacing.
        // Leave the drag minimum to the text column so a shorter panel can still scroll.
        void FitTimeFields(object? sender, EventArgs e)
        {
            if (durationPanel.Bounds.Height <= 0 || editGrid.Parent is not Grid host)
            {
                return;
            }

            durationPanel.LayoutUpdated -= FitTimeFields;
            var row = host.RowDefinitions[Grid.GetRow(editGrid)];
            var height = Math.Ceiling(durationPanel.Bounds.Bottom + EditGridMargin * 2);
            if (vm.PreferredEditSectionHeight == null && row.Height.IsAbsolute && row.Height.Value < height)
            {
                row.Height = new GridLength(height);
            }
        }

        if (vm.ShowUpDownStartTime && vm.ShowUpDownEndTime && vm.ShowUpDownDuration)
        {
            durationPanel.LayoutUpdated += FitTimeFields;
        }


        // Layer display
        var panelLayer = new StackPanel
        {
            Spacing = 0,
            Orientation = Orientation.Vertical,
            [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowLayer)),
            Margin = new Thickness(0, 0, 10, 0),
        };
        var labelLayer = new TextBlock
        {
            Text = Se.Language.General.Layer,
            FontWeight = FontWeight.Bold,
        }.WithBindVisible(vm, nameof(vm.ShowUpDownLabels));
        panelLayer.Children.Add(labelLayer);
        var upDownLayer = UiUtil.MakeNumericUpDownInt(int.MinValue, int.MaxValue, 0, double.NaN, vm, $"{nameof(vm.SelectedSubtitle)}.{nameof(SubtitleLineViewModel.Layer)}");
        AutomationProperties.SetName(upDownLayer, Se.Language.General.Layer);
        upDownLayer.HorizontalAlignment = HorizontalAlignment.Stretch;
        CompactSpinner.Attach(upDownLayer);
        if (!vm.ShowUpDownLabels && Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(upDownLayer, Se.Language.General.Layer);
        }
        panelLayer.Children.Add(upDownLayer);
        timeControlsPanel.Children.Add(panelLayer);

        timeControlsPanel.Children.Add(MakeEditBoxActorPanel(vm));

        if (!Se.Settings.Appearance.ShowUpDownStartTime ||
            !Se.Settings.Appearance.ShowUpDownEndTime || 
            !Se.Settings.Appearance.ShowUpDownDuration)
        {
            if (Se.Settings.Appearance.ShowUpDownLabels)
            {
                timeControlsPanel.Margin = new Thickness(0, 4, 0, 0);
            }
            else
            {
                //TODO: find better way to top-align with textbox
                timeControlsPanel.Margin = new Thickness(0, 18, 0, 0);
            }
        }
        
        // Keep the splitter's minimum tied to the text editor even when Layer and Actor are visible.
        var timeControlsScroll = new ScrollViewer
        {
            Content = timeControlsPanel,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        // Reserve the scrollbar's width on overflow so it never covers the field borders.
        ScrollViewer.SetAllowAutoHide(timeControlsScroll, false);

        // Intercept the wheel before the spinners change a timestamp while scrolling.
        timeControlsScroll.AddHandler(InputElement.PointerWheelChangedEvent, (_, e) =>
        {
            if (timeControlsScroll.Extent.Height > timeControlsScroll.Viewport.Height)
            {
                const double wheelStep = 50;
                timeControlsScroll.Offset = new Vector(0, timeControlsScroll.Offset.Y - e.Delta.Y * wheelStep);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        Grid.SetColumn(timeControlsScroll, 0);
        editGrid.Children.Add(timeControlsScroll);

        // Right panel for text editing (show/duration is to the left)
        var textEditGrid = new Grid
        {
            // RightToLeftHelper mirrors this grid by name so the current/original
            // text boxes keep matching the mirrored subtitle grid columns.
            Name = "SubtitleTextEditGrid",
            ColumnDefinitions = new ColumnDefinitions("*,*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
        };

        var textLabel = new TextBlock
        {
            Text = Se.Language.General.Text,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var bookmarkIcon = new Icon
        {
            DataContext = vm,
            Value = IconNames.Bookmark,
            [!Icon.ForegroundProperty] = new Binding(nameof(vm.SelectedSubtitle) + "." + nameof(SubtitleLineViewModel.BookmarkColor)) { Converter = new BookmarkColorToBrushConverter() },
            [!Visual.IsVisibleProperty] = new Binding(nameof(vm.SelectedSubtitle) + "." + nameof(SubtitleLineViewModel.Bookmark)) { Converter = notNullConverter, FallbackValue = false },
            Margin = new Thickness(6, 0, 0, 1),
            VerticalAlignment = VerticalAlignment.Center,
        };
        bookmarkIcon.PointerPressed += (_, __) =>
        {
            if (vm.AddOrEditBookmarkCommand.CanExecute(null))
            {
                vm.AddOrEditBookmarkCommand.Execute(null);
            }
        };
        var bookmarkLabel = new TextBlock
        {
            FontSize = UiUtil.ScaledFontSize(10),
            [UiUtil.DesignFontSizeProperty] = 10,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(3, 0, 6, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            DataContext = vm,
            [!TextBlock.ForegroundProperty] = new Binding(nameof(vm.SelectedSubtitle) + "." + nameof(SubtitleLineViewModel.BookmarkColor)) { Converter = bookmarkColorConverter },
            [!TextBlock.TextProperty] = new Binding(nameof(vm.SelectedSubtitle) + "." + nameof(SubtitleLineViewModel.Bookmark))
            {
                Converter = new FuncValueConverter<string?, string>(note => note?.ReplaceLineEndings(" ").Trim() ?? string.Empty),
            },
            [!Visual.IsVisibleProperty] = new Binding(nameof(vm.SelectedSubtitle) + "." + nameof(SubtitleLineViewModel.Bookmark)) { Converter = notNullConverter, FallbackValue = false },
        };
        if (Se.Settings.Appearance.ShowHints)
        {
            // Keep the full note accessible even when only the icon fits.
            bookmarkIcon.Bind(ToolTip.TipProperty, new Binding(nameof(vm.SelectedSubtitle) + "." + nameof(SubtitleLineViewModel.Bookmark)));
            bookmarkLabel.Bind(ToolTip.TipProperty, new Binding(nameof(vm.SelectedSubtitle) + "." + nameof(SubtitleLineViewModel.Bookmark)));
        }
        bookmarkLabel.PointerPressed += (_, __) =>
        {
            if (vm.AddOrEditBookmarkCommand.CanExecute(null))
            {
                vm.AddOrEditBookmarkCommand.Execute(null);
            }
        };

        var textCharsSecLabel = new TextBlock
        {
            TextTrimming = TextTrimming.LeadingCharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            FontSize = UiUtil.ScaledFontSize(12),
            [UiUtil.DesignFontSizeProperty] = 12,
            Padding = new Thickness(2, 2, 2, 2),
        };
        textCharsSecLabel.Bind(TextBlock.TextProperty, new Binding(nameof(vm.EditTextCharactersPerSecond))
        {
            Mode = BindingMode.OneWay
        });
        textCharsSecLabel.Bind(TextBlock.BackgroundProperty, new Binding(nameof(vm.EditTextCharactersPerSecondBackground))
        {
            Mode = BindingMode.OneWay
        });
        ErrorCellForegroundConverter.FollowBackground(textCharsSecLabel);
        // Reserve the counter before laying out the note. Let the available
        // width decide when a bookmark needs an ellipsis (#18085).
        DockPanel.SetDock(textCharsSecLabel, Dock.Right);
        textEditGrid.Children.Add(new DockPanel
        {
            Children = { textLabel, bookmarkIcon, textCharsSecLabel, bookmarkLabel },
        });

        var textEditor = MakeTextBox(vm);

        textEditGrid.Children.Add(textEditor);
        Grid.SetRow(textEditor, 1);

        var textTotalLengthLabel = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            FontSize = UiUtil.ScaledFontSize(12),
            [UiUtil.DesignFontSizeProperty] = 12,
            Padding = new Thickness(2, 2, 2, 2),
        };
        textTotalLengthLabel.Bind(TextBlock.TextProperty, new Binding(nameof(vm.EditTextTotalLength))
        {
            Mode = BindingMode.OneWay
        });
        textTotalLengthLabel.Bind(TextBlock.BackgroundProperty, new Binding(nameof(vm.EditTextTotalLengthBackground))
        {
            Mode = BindingMode.OneWay
        });
        ErrorCellForegroundConverter.FollowBackground(textTotalLengthLabel);
        textEditGrid.Children.Add(textTotalLengthLabel);
        Grid.SetRow(textTotalLengthLabel, 2);


        var panelSingleLineLengths = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Orientation = Orientation.Horizontal,
        };
        vm.PanelSingleLineLengths = panelSingleLineLengths;
        textEditGrid.Children.Add(panelSingleLineLengths);
        Grid.SetRow(panelSingleLineLengths, 2);

        // Create a Flyout for the subtitle text box.
        // The TextBox may have TextAlignment=Center; that inherited property would otherwise flow
        // into the flyout's menu items. Override it at the presenter level so items are always left-aligned.
        var flyoutTextBoxPresenterTheme = new ControlTheme(typeof(MenuFlyoutPresenter))
        {
            BasedOn = Application.Current?.FindResource(typeof(MenuFlyoutPresenter)) as ControlTheme,
            Setters =
            {
                new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Left),
            }
        };
        var flyoutTextBox = new MenuFlyout
        {
            Placement = PlacementMode.Pointer,
            FlyoutPresenterTheme = flyoutTextBoxPresenterTheme,
        };
        textEditor.ContextFlyout = flyoutTextBox;
        flyoutTextBox.Opening += vm.TextBoxContextOpening;
        // Keep the undocked tool windows from covering the text box context menu (#13325).
        WindowService.SuspendUndockedTopmostWhileOpen(flyoutTextBox);

        var cutMenuItem = new MenuItem { Header = Se.Language.General.Cut };
        cutMenuItem.Command = vm.TextBoxCutCommand;
        flyoutTextBox.Items.Add(cutMenuItem);

        var copyMenuItem = new MenuItem { Header = Se.Language.General.Copy };
        copyMenuItem.Command = vm.TextBoxCopyCommand;
        flyoutTextBox.Items.Add(copyMenuItem);

        var pasteMenuItem = new MenuItem { Header = Se.Language.General.Paste };
        pasteMenuItem.Command = vm.TextBoxPasteCommand;
        flyoutTextBox.Items.Add(pasteMenuItem);

        // Paste text copied from a PDF without its line breaks, then auto-break (#17137).
        var pasteAndAutoBreakMenuItem = new MenuItem { Header = Se.Language.General.PasteAndAutoBreak };
        pasteAndAutoBreakMenuItem.Command = vm.TextBoxPasteAndAutoBreakCommand;
        flyoutTextBox.Items.Add(pasteAndAutoBreakMenuItem);

        flyoutTextBox.Items.Add(new Separator());

        // Keep the SE4 order here: "at cursor/video position" first, then "at cursor position".
        // Swapping them broke muscle memory for people coming from SE4 (see issue #12888).
        var menuItemTextBoxSplitAtCursorAndVideoPosition = new MenuItem { Header = Se.Language.General.SplitLineAtVideoAndTextBoxPosition };
        menuItemTextBoxSplitAtCursorAndVideoPosition.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsTextBoxSplitAtCursorAndVideoPositionVisible)));
        menuItemTextBoxSplitAtCursorAndVideoPosition.Command = vm.SplitAtVideoPositionAndTextBoxCursorPositionCommand;
        flyoutTextBox.Items.Add(menuItemTextBoxSplitAtCursorAndVideoPosition);

        var menuItemTextBoxSplitAtCursor = new MenuItem { Header = Se.Language.General.SplitLineAtTextBoxCursorPosition };
        menuItemTextBoxSplitAtCursor.Command = vm.SplitAtTextBoxCursorPositionCommand;
        flyoutTextBox.Items.Add(menuItemTextBoxSplitAtCursor);

        flyoutTextBox.Items.Add(new Separator());

        var menuItemTextBoxRemoveAllFormatting = new MenuItem { Header = Se.Language.General.RemoveAllFormatting };
        menuItemTextBoxRemoveAllFormatting.Command = vm.TextBoxRemoveAllFormattingCommand;
        flyoutTextBox.Items.Add(menuItemTextBoxRemoveAllFormatting);

        var menuItemTextBoxBold = new MenuItem { Header = Se.Language.General.Bold };
        menuItemTextBoxBold.Command = vm.TextBoxBoldCommand;
        flyoutTextBox.Items.Add(menuItemTextBoxBold);

        var menuItemTextBoxItalic = new MenuItem { Header = Se.Language.General.Italic };
        menuItemTextBoxItalic.Command = vm.TextBoxItalicCommand;
        flyoutTextBox.Items.Add(menuItemTextBoxItalic);

        var menuItemTextBoxUnderline = new MenuItem { Header = Se.Language.General.Underline };
        menuItemTextBoxUnderline.Command = vm.TextBoxUnderlineCommand;
        flyoutTextBox.Items.Add(menuItemTextBoxUnderline);

        // EBU STL only (teletext boxing) - hidden for every other format, as in SE4.
        var menuItemTextBoxBox = new MenuItem { Header = Se.Language.General.Box, DataContext = vm };
        menuItemTextBoxBox.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsFormatEbu)));
        menuItemTextBoxBox.Command = vm.TextBoxBoxCommand;
        flyoutTextBox.Items.Add(menuItemTextBoxBox);

        var menuItemTextBoxFontName = new MenuItem { Header = Se.Language.General.FontNameDotDotDot };
        menuItemTextBoxFontName.Command = vm.TextBoxFontNameCommand;
        flyoutTextBox.Items.Add(menuItemTextBoxFontName);

        var menuItemTextBoxColor = new MenuItem { Header = Se.Language.General.Color };
        menuItemTextBoxColor.Command = vm.TextBoxColorCommand;
        flyoutTextBox.Items.Add(menuItemTextBoxColor);

        flyoutTextBox.Items.Add(new Separator());

        // Casing was shortcut-only, which made people think it had been removed (#13093).
        var menuItemTextBoxCasing = new MenuItem { Header = Se.Language.General.Casing };
        menuItemTextBoxCasing.Items.Add(new MenuItem
        {
            Header = Se.Language.General.ToggleCasing,
            Command = vm.ToggleCasingCommand,
        });
        menuItemTextBoxCasing.Items.Add(new MenuItem
        {
            Header = Se.Language.General.SelectionToUppercase,
            Command = vm.SelectionToUpperCommand,
        });
        menuItemTextBoxCasing.Items.Add(new MenuItem
        {
            Header = Se.Language.General.SelectionToLowercase,
            Command = vm.SelectionToLowerCommand,
        });
        menuItemTextBoxCasing.Items.Add(new MenuItem
        {
            Header = Se.Language.General.SelectionToSentenceCase,
            Command = vm.SelectionToSentenceCaseCommand,
        });
        menuItemTextBoxCasing.Items.Add(new Separator());
        menuItemTextBoxCasing.Items.Add(new MenuItem
        {
            Header = Se.Language.Main.Menu.ChangeCasing,
            Command = vm.ChangeCasingSelectedLinesCommand,
        });
        flyoutTextBox.Items.Add(menuItemTextBoxCasing);

        flyoutTextBox.Items.Add(new Separator());

        var unicodeSymbols = Se.Settings.Tools.UnicodeSymbolsToInsert.Split(';', System.StringSplitOptions.RemoveEmptyEntries);
        if (unicodeSymbols.Length > 0)
        {
            var unicodeMenuItem = new MenuItem { Header = Se.Language.Main.InsertUnicodeSymbol };
            foreach (var symbol in unicodeSymbols)
            {
                var symbolItem = new MenuItem { Header = symbol };
                symbolItem.Command = vm.TextBoxInsertUnicodeSymbolCommand;
                symbolItem.CommandParameter = symbol;
                unicodeMenuItem.Items.Add(symbolItem);
            }
            flyoutTextBox.Items.Add(unicodeMenuItem);
        }

        flyoutTextBox.Items.Add(new Separator());

        // macOS-only "Look up" (#14277): every macOS text field has it in the system context menu,
        // and it is the shortest way into the dictionaries/thesauri the user has installed. It sits
        // above "Google it", where macOS puts it (Look Up, then Search with Google).
        if (OperatingSystem.IsMacOS())
        {
            var menuItemTextBoxLookUp = new MenuItem
            {
                [!MenuItem.HeaderProperty] = new Binding(nameof(vm.TextBoxLookUpHeader)),
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsTextBoxLookUpVisible)),
                Command = vm.LookUpInDictionaryCommand,
                Icon = new Icon
                {
                    Value = IconNames.BookAlphabet,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            flyoutTextBox.Items.Add(menuItemTextBoxLookUp);
        }

        // Shown only with a selection - the command searches the selected text and does nothing
        // without one. It had no default shortcut and was in no menu, so it was unreachable
        // unless you imported SE4 shortcuts (same invisibility as casing, #13093).
        var menuItemTextBoxGoogleIt = new MenuItem
        {
            Header = Se.Language.General.GoogleIt,
            Command = vm.GoogleItCommand,
            Icon = new Icon
            {
                Value = IconNames.Web,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        menuItemTextBoxGoogleIt.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsTextBoxGoogleItVisible)));
        flyoutTextBox.Items.Add(menuItemTextBoxGoogleIt);

        // The configurable "search via" slots (name + URL, set in Options > Shortcuts). They live in
        // a submenu so a handful of search engines do not push the rest of the menu down, and the
        // whole submenu is hidden while no slot has a URL.
        var menuItemTextBoxSearchVia = new MenuItem
        {
            Header = Se.Language.Options.Shortcuts.SearchVia,
            Icon = new Icon
            {
                Value = IconNames.Find,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        menuItemTextBoxSearchVia.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsCustomSearchVisible)));
        AddCustomSearchMenuItem(menuItemTextBoxSearchVia, vm, nameof(vm.CustomSearch1Text), nameof(vm.IsCustomSearch1Visible), vm.CustomSearch1Command);
        AddCustomSearchMenuItem(menuItemTextBoxSearchVia, vm, nameof(vm.CustomSearch2Text), nameof(vm.IsCustomSearch2Visible), vm.CustomSearch2Command);
        AddCustomSearchMenuItem(menuItemTextBoxSearchVia, vm, nameof(vm.CustomSearch3Text), nameof(vm.IsCustomSearch3Visible), vm.CustomSearch3Command);
        AddCustomSearchMenuItem(menuItemTextBoxSearchVia, vm, nameof(vm.CustomSearch4Text), nameof(vm.IsCustomSearch4Visible), vm.CustomSearch4Command);
        AddCustomSearchMenuItem(menuItemTextBoxSearchVia, vm, nameof(vm.CustomSearch5Text), nameof(vm.IsCustomSearch5Visible), vm.CustomSearch5Command);
        flyoutTextBox.Items.Add(menuItemTextBoxSearchVia);

        var menuItemTextBoxAiAssistant = new MenuItem
        {
            Header = Se.Language.Tools.AiAssistant.Title,
            Command = vm.ShowAiAssistantCommand,
            Icon = new Icon
            {
                Value = IconNames.Robot,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        flyoutTextBox.Items.Add(menuItemTextBoxAiAssistant);
        FrequentMenuCommands.Watch(vm, flyoutTextBox, "TextBox");
        FrequentMenuCommands.Watch(vm, menuItemTextBoxCasing, "TextBox/Casing");
        FrequentMenuCommands.Watch(vm, menuItemTextBoxSearchVia, "TextBox/SearchVia");


        // translation mode (original text)
        var textLabelOriginal = new TextBlock
        {
            FontWeight = FontWeight.Bold,
            Margin = new Thickness(3, 0, 0, 0),
        };
        textEditGrid.Add(textLabelOriginal, 0, 1);
        // The label doubles as the read-only indicator - it says "Original text (read-only)"
        // when the original was opened as a reference (issue #13449).
        textLabelOriginal.Bind(TextBlock.TextProperty, new Binding(nameof(vm.OriginalTextLabel))
        {
            Mode = BindingMode.OneWay,
            Source = vm
        });
        textLabelOriginal.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.ShowColumnOriginalText))
        {
            Mode = BindingMode.OneWay,
            Source = vm
        });

        var textCharsSecLabelOriginal = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            FontSize = UiUtil.ScaledFontSize(12),
            [UiUtil.DesignFontSizeProperty] = 12,
            Padding = new Thickness(2, 2, 2, 2),
        };
        textCharsSecLabelOriginal.Bind(TextBlock.TextProperty, new Binding(nameof(vm.EditTextCharactersPerSecondOriginal))
        {
            Mode = BindingMode.OneWay
        });
        textCharsSecLabelOriginal.Bind(TextBlock.BackgroundProperty, new Binding(nameof(vm.EditTextCharactersPerSecondBackgroundOriginal))
        {
            Mode = BindingMode.OneWay
        });
        ErrorCellForegroundConverter.FollowBackground(textCharsSecLabelOriginal);
        textEditGrid.Add(textCharsSecLabelOriginal, 0, 1);
        textCharsSecLabelOriginal.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.ShowColumnOriginalText))
        {
            Mode = BindingMode.OneWay,
            Source = vm
        });

        var textBoxOriginal = MakeTextBoxOriginal(vm);
        // A small gap between the two text boxes so their borders do not touch (the
        // margin is flipped when the grid is mirrored for right to left).
        textBoxOriginal.Margin = new Thickness(2, 0, 0, 0);
        textEditGrid.Add(textBoxOriginal, 1, 1);
        textBoxOriginal.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.ShowColumnOriginalText))
        {
            Mode = BindingMode.OneWay,
            Source = vm
        });

        var textTotalLengthLabelOriginal = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            FontSize = UiUtil.ScaledFontSize(12),
            [UiUtil.DesignFontSizeProperty] = 12,
            Padding = new Thickness(2, 2, 2, 2),
        };
        textTotalLengthLabelOriginal.Bind(TextBlock.TextProperty, new Binding(nameof(vm.EditTextTotalLengthOriginal))
        {
            Mode = BindingMode.OneWay
        });
        textTotalLengthLabelOriginal.Bind(TextBlock.BackgroundProperty, new Binding(nameof(vm.EditTextTotalLengthBackgroundOriginal))
        {
            Mode = BindingMode.OneWay
        });
        ErrorCellForegroundConverter.FollowBackground(textTotalLengthLabelOriginal);
        textEditGrid.Add(textTotalLengthLabelOriginal, 2, 1);
        textTotalLengthLabelOriginal.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.ShowColumnOriginalText))
        {
            Mode = BindingMode.OneWay,
            Source = vm
        });


        var panelSingleLineLengthsOriginal = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Orientation = Orientation.Horizontal,
        };
        vm.PanelSingleLineLengthsOriginal = panelSingleLineLengthsOriginal;
        textEditGrid.Add(panelSingleLineLengthsOriginal, 2, 1);
        panelSingleLineLengthsOriginal.DataContext = vm;
        panelSingleLineLengthsOriginal.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.ShowColumnOriginalText))
        {
            Mode = BindingMode.OneWay,
            Source = vm
        });
        // no seed label here - SubtitleTextInfoHelper.FillLineLengthPanel writes the
        // "Single line length" label into index 0 itself (and reuses the text blocks)

        var buttonPanel = new WrapPanel
        {
            Orientation = Orientation.Vertical,
            ItemSpacing = 3,
            LineSpacing = 3,
        };

        if (Se.Settings.Appearance.TextBoxShowButtonAutoBreak)
        {
            var autoBreakButton = UiUtil.MakeButton(vm.AutoBreakCommand, IconNames.ScaleBalance, Se.Language.Main.AutoBreakHint);
            buttonPanel.Children.Add(autoBreakButton);
        }

        if (Se.Settings.Appearance.TextBoxShowButtonUnbreak)
        {
            var unbreakButton = UiUtil.MakeButton(vm.UnbreakCommand, IconNames.SetMerge, Se.Language.Main.UnbreakHint);
            buttonPanel.Children.Add(unbreakButton);
        }

        if (Se.Settings.Appearance.TextBoxShowButtonItalic)
        {
            var italicButton = UiUtil.MakeButton(vm.ToggleLinesItalicOrSelectedTextCommand, IconNames.Italic, Se.Language.Main.ItalicHint);
            buttonPanel.Children.Add(italicButton);
        }

        if (Se.Settings.Appearance.TextBoxShowButtonBold)
        {
            var boldButton = UiUtil.MakeButton(vm.ToggleLinesBoldOrSelectedTextCommand, IconNames.Bold, Se.Language.Main.BoldHint);
            buttonPanel.Children.Add(boldButton);
        }

        if (Se.Settings.Appearance.TextBoxShowButtonUnderline)
        {
            var underlineButton = UiUtil.MakeButton(vm.ToggleLinesUnderlineOrSelectedTextCommand, IconNames.Underline, Se.Language.Main.UnderlineHint);
            buttonPanel.Children.Add(underlineButton);
        }

        if (Se.Settings.Appearance.TextBoxShowButtonAlignment)
        {
            var alignmentButton = UiUtil.MakeButton(vm.ShowAlignmentPickerCommand, IconNames.AlignHorizontalCenter, Se.Language.Main.AlignmentHint);
            buttonPanel.Children.Add(alignmentButton);
        }

        // A flyout takes focus before its menu item runs. Remember which editor opened it.
        var originalLastFocused = false;
        if (Se.Settings.Appearance.TextBoxShowButtonSplit || Se.Settings.Appearance.TextBoxShowButtonFont)
        {
            void TrackFocus(object? sender, RoutedEventArgs e) => originalLastFocused = vm.EditTextBoxOriginal.IsFocused;
            textEditor.AddHandler(InputElement.GotFocusEvent, TrackFocus, handledEventsToo: true);
            textBoxOriginal.AddHandler(InputElement.GotFocusEvent, TrackFocus, handledEventsToo: true);
            subtitleGrid.AddHandler(InputElement.GotFocusEvent, TrackFocus, handledEventsToo: true);
        }

        if (Se.Settings.Appearance.TextBoxShowButtonSplit)
        {
            var splitFlyout = new MenuFlyout();
            // Not TextBoxContextOpening: that also adds the spell check and YouTube items.
            splitFlyout.Opening += (_, _) => vm.UpdateTextBoxSplitAtVideoPositionVisible();
            WindowService.SuspendUndockedTopmostWhileOpen(splitFlyout);
            var splitVideoItem = new MenuItem { Header = Se.Language.General.SplitLineAtVideoAndTextBoxPosition };
            splitVideoItem.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsTextBoxSplitAtCursorAndVideoPositionVisible)) { Source = vm });
            var splitCursorItem = new MenuItem { Header = Se.Language.General.SplitLineAtTextBoxCursorPosition };
            splitFlyout.Items.Add(splitVideoItem);
            splitFlyout.Items.Add(splitCursorItem);
            var splitButton = UiUtil.MakeButton((CommunityToolkit.Mvvm.Input.IRelayCommand?)null, IconNames.ViewSplitVertical, Se.Language.Main.SplitHint);

            void Split(System.Windows.Input.ICommand command)
            {
                if (originalLastFocused)
                {
                    vm.EditTextBoxOriginal.Focus();
                }

                if (command.CanExecute(null))
                {
                    command.Execute(null);
                }
            }

            splitVideoItem.Click += (_, _) => Split(vm.SplitAtVideoPositionAndTextBoxCursorPositionCommand);
            splitCursorItem.Click += (_, _) => Split(vm.SplitAtTextBoxCursorPositionCommand);
            splitButton.Flyout = splitFlyout;
            buttonPanel.Children.Add(splitButton);
        }

        if (Se.Settings.Appearance.TextBoxShowButtonColor)
        {
            var colorButton = UiUtil.MakeButton(vm.ShowColorPickerOrSelectedTextCommand, IconNames.Palette, Se.Language.Main.ColorHint);
            buttonPanel.Children.Add(colorButton);
        }

        if (Se.Settings.Appearance.TextBoxShowButtonFont)
        {
            var fontFlyout = new MenuFlyout();
            WindowService.SuspendUndockedTopmostWhileOpen(fontFlyout);
            ITextBoxWrapper? GetTargetEditor()
            {
                var target = originalLastFocused ? vm.EditTextBoxOriginal : vm.EditTextBox;
                return target.IsReadOnly || (originalLastFocused && !vm.CanEditOriginal) ? null : target;
            }

            var fontNameItem = new MenuItem { Header = Se.Language.General.FontNameDotDotDot };
            fontNameItem.Click += async (_, _) => await vm.TextBoxFontNameForTarget(GetTargetEditor());
            var fontSizeMenu = new MenuItem { Header = Se.Language.General.FontSize };
            foreach (var size in new[] { 8, 10, 12, 14, 16, 18, 20, 22, 24, 26, 28, 30, 32, 36, 40, 42, 48, 56, 64, 72, 80, 90, 100, 120, 144 })
            {
                var sizeItem = new MenuItem { Header = size.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                sizeItem.Click += (_, _) =>
                {
                    if (GetTargetEditor() is { } target)
                    {
                        vm.TextBoxFontSizeForTarget(target, size);
                    }
                };
                fontSizeMenu.Items.Add(sizeItem);
            }
            fontFlyout.Items.Add(fontNameItem);
            fontFlyout.Items.Add(fontSizeMenu);
            var fontButton = UiUtil.MakeButton((CommunityToolkit.Mvvm.Input.IRelayCommand?)null, IconNames.FormatSize, Se.Language.Main.FontHint);
            fontButton.Flyout = fontFlyout;
            buttonPanel.Children.Add(fontButton);
        }

        if (Se.Settings.Appearance.TextBoxShowButtonRemoveFormatting)
        {
            var removeFormattingButton = UiUtil.MakeButton(vm.RemoveFormattingAllCommand, IconNames.FormatClear, Se.Language.Main.RemoveFormattingHint);
            buttonPanel.Children.Add(removeFormattingButton);
        }

        if (Se.Settings.Appearance.TextBoxShowButtonAiAssistant)
        {
            var aiAssistantButton = UiUtil.MakeButton(vm.ShowAiAssistantCommand, IconNames.Robot, Se.Language.Tools.AiAssistant.Hint);
            buttonPanel.Children.Add(aiAssistantButton);
        }

        if (Se.Settings.Appearance.TextBoxShowButtonRecordSpeech)
        {
            var recordSpeechButton = UiUtil.MakeButton(vm.RecordSpeechToTextBoxCommand, IconNames.Microphone, Se.Language.Main.RecordSpeechHint);
            vm.RecordSpeechToTextBoxButton = recordSpeechButton;
            vm.UpdateRecordSpeechButtonState();
            buttonPanel.Children.Add(recordSpeechButton);
        }

        if (Se.Settings.Appearance.TextBoxUnicodeButtons.Contains(BidiControlButton.VisibilityKey))
        {
            var hint = Se.Language.Options.Shortcuts.ToggleUnicodeControlCharacters;
            var toggle = new ToggleButton
            {
                Content = BidiControlButton.VisibilitySymbol,
                Focusable = false,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Command = vm.ToggleUnicodeControlCharactersCommand,
                [!ToggleButton.IsCheckedProperty] = new Binding(nameof(vm.ShowUnicodeControlCharacters))
                {
                    Source = vm,
                    Mode = BindingMode.OneWay,
                },
            };
            AutomationProperties.SetName(toggle, hint);
            if (Se.Settings.Appearance.ShowHints)
            {
                ToolTip.SetTip(toggle, hint);
            }

            buttonPanel.Children.Add(toggle);
        }

        foreach (var choice in BidiControlButton.Choices)
        {
            if (!Se.Settings.Appearance.TextBoxUnicodeButtons.Contains(choice.Label))
            {
                continue;
            }

            var button = new Button
            {
                Content = choice.Label,
                Focusable = false, // Keep the active editor and its selection.
                Padding = new Thickness(5, 4),
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            AutomationProperties.SetName(button, choice.Hint);
            if (Se.Settings.Appearance.ShowHints)
            {
                ToolTip.SetTip(button, choice.Hint);
            }

            button.Click += (_, _) => choice.Insert(vm.EditTextBoxOriginal.IsFocused ? vm.EditTextBoxOriginal : vm.EditTextBox);
            buttonPanel.Children.Add(button);
        }

        // The grid mirrors margins on its direct children in right-to-left mode.
        textEditGrid.Add(new Border { Child = buttonPanel, Margin = new Thickness(6, 3, 3, 3) }, 1, 2);

        Grid.SetColumn(textEditGrid, 1);
        editGrid.Children.Add(textEditGrid);

        editSection = editGrid;
        if (!detachedEditBox && editBoxPosition == SubtitleEditBoxPosition.Inline)
        {
            // Inline editing (prototype): no docked edit section. The text boxes are lifted out
            // of the (unparented) edit section and floated over the Text / Original text cells
            // of the selected row.
            textEditGrid.Children.Remove(textEditor);
            textEditGrid.Children.Remove(textBoxOriginal);
            AttachInlineTextEditor(vm, mainGrid, subtitleGrid, textEditor, textBoxOriginal);
        }
        else if (!detachedEditBox)
        {
            Grid.SetRow(editGrid, editRowIndex);
            mainGrid.Children.Add(editGrid);

            AttachEditBoxSplitter(vm, mainGrid, editRowIndex, textEditGrid, editBoxPosition == SubtitleEditBoxPosition.Above);
        }


        var originalEditColumn = textEditGrid.ColumnDefinitions[1];
        originalEditColumn.Bind(ColumnDefinition.WidthProperty, new Binding(nameof(vm.ShowColumnOriginalText))
        {
            Mode = BindingMode.OneWay,
            Source = vm,
            Converter = booleanToGridLengthConverter
        });

        if (detachedEditBox || editBoxPosition != SubtitleEditBoxPosition.Inline)
        {
            void SyncEditorOrder()
            {
                var columns = columnManager.Columns;
                var originalFirst = columns.TakeWhile(column => column != textColumn).Contains(originalColumn);
                var isMirrored = MainHelpers.RightToLeftHelper.IsTextEditGridMirrored(textEditGrid);
                var firstEditorColumn = isMirrored ? 1 : 0;
                var originalOnLeft = originalFirst != isMirrored;
                var originalIndex = originalOnLeft ? firstEditorColumn : firstEditorColumn + 1;
                var previousOriginalIndex = Grid.GetColumn(textBoxOriginal);
                if (previousOriginalIndex == originalIndex)
                {
                    return;
                }

                // Move the definition with its visibility binding. Spanning controls such as
                // the QC chips still cover both editors and keep their original placement.
                textEditGrid.ColumnDefinitions.RemoveAt(previousOriginalIndex);
                textEditGrid.ColumnDefinitions.Insert(originalIndex, originalEditColumn);
                foreach (var child in textEditGrid.Children)
                {
                    var column = Grid.GetColumn(child);
                    if (Grid.GetColumnSpan(child) == 1 && (column == originalIndex || column == previousOriginalIndex))
                    {
                        Grid.SetColumn(child, column == originalIndex ? previousOriginalIndex : originalIndex);
                    }
                }

                textLabelOriginal.Margin = originalOnLeft ? new Thickness(0, 0, 3, 0) : new Thickness(3, 0, 0, 0);
                textBoxOriginal.Margin = originalOnLeft ? new Thickness(0, 0, 2, 0) : new Thickness(2, 0, 0, 0);
            }

            SyncEditorOrder();
            columnManager.OrderChanged += SyncEditorOrder;
        }

        return mainGrid;
    }

    /// <summary>
    /// Adds the vertical-resize splitter for a detached edit section (layout 10: waveform in
    /// row 0, edit box in row 1 of <paramref name="hostGrid"/>). Same overlay-splitter and
    /// minimum-height tracking as the docked layout, so the text box cannot be dragged small
    /// enough to overpaint its labels (#10271).
    /// </summary>
    internal static void AttachDetachedEditBoxSplitter(MainViewModel vm, Grid hostGrid, Grid editSection)
    {
        hostGrid.RowDefinitions[1] = MakeEditSectionRow(vm);
        var textEditGrid = editSection.Children.OfType<Grid>().First(g => g.Name == "SubtitleTextEditGrid");
        AttachEditBoxSplitter(vm, hostGrid, 1, textEditGrid, above: false);
    }

    private static void AttachEditBoxSplitter(MainViewModel vm, Grid host, int index, Grid textEditGrid, bool above)
    {
        var row = host.RowDefinitions[index];
        TrackEditSectionMinimumHeight(vm, row, textEditGrid);

        // Overlay the boundary so the larger hit target costs no grid or editor space.
        const int grip = 8;
        var splitter = new GridSplitter
        {
            Height = grip,
            ResizeDirection = GridResizeDirection.Rows,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = above ? VerticalAlignment.Bottom : VerticalAlignment.Top,
            Margin = above ? new Thickness(0, 0, 0, -grip / 2) : new Thickness(0, -grip / 2, 0, 0),
            Template = new FuncControlTemplate<GridSplitter>((_, _) =>
            {
                var line = new Border
                {
                    Height = 1,
                    Background = EditorChrome.SeparatorBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                var target = new Border { Background = Brushes.Transparent, Child = line };
                target.PointerEntered += (_, _) =>
                {
                    line.Background = EditorChrome.AccentBrush;
                    line.Height = 3;
                };
                target.PointerExited += (_, _) =>
                {
                    line.Background = EditorChrome.SeparatorBrush;
                    line.Height = 1;
                };
                return target;
            }),
        };

        double before = 0;
        void RememberChange()
        {
            if (row.Height.IsAbsolute && row.Height.Value != before)
            {
                vm.PreferredEditSectionHeight = row.Height.Value;
            }
        }

        splitter.DragStarted += (_, _) => before = row.Height.Value;
        splitter.DragCompleted += (_, _) => RememberChange();
        splitter.AddHandler(InputElement.KeyDownEvent, (_, _) => before = row.Height.Value, RoutingStrategies.Tunnel);
        splitter.AddHandler(InputElement.KeyDownEvent, (_, _) => RememberChange(), RoutingStrategies.Bubble, handledEventsToo: true);
        Grid.SetRow(splitter, index);
        host.Children.Add(splitter);
    }

    /// <summary>
    /// A cell border tinted by <paramref name="brushProperty"/> that, on hover, explains why it is
    /// tinted (#17188). The text is built only when the tooltip is about to open - never per row
    /// bind - and the tooltip is cancelled for clean cells or when the setting is off.
    /// </summary>
    internal static Border MakeErrorCell(string brushProperty, SubtitleGridErrorCell cell)
    {
        var border = MakeErrorCell(brushProperty);

        // A non-null placeholder, or the tooltip service never raises the opening event.
        ToolTip.SetTip(border, string.Empty);
        ToolTip.AddToolTipOpeningHandler(border, (_, e) =>
        {
            var details = Se.Settings.General.ShowErrorDetailsOnHover && border.DataContext is SubtitleLineViewModel line
                ? line.GetCellErrorDetails(cell)
                : string.Empty;

            if (details.Length == 0)
            {
                e.Cancel = true;
                return;
            }

            ToolTip.SetTip(border, details);
        });

        return border;
    }

    // Background for a grid cell tinted with the error color. The row's IsSelected goes along
    // so a selected row can show a stronger red - the faint default tint turns gray on top of
    // the selection color, hiding the error on the very line being fixed.
    internal static Border MakeErrorCell(string brushProperty)
    {
        var border = new Border
        {
            Padding = new Thickness(4, 2),
            [!Border.BackgroundProperty] = MakeErrorCellBinding(brushProperty, SelectedRowErrorBrushConverter.Instance),
        };

        // A binding directly on Foreground falls back to black after the error clears
        // (#17612). Keep the binding on a separate property so ClearValue restores both
        // inherited colors and themes that style TextBlock.Foreground directly.
        border.PropertyChanged += (_, e) =>
        {
            if (e.Property == Decorator.ChildProperty && e.NewValue is TextBlock textBlock)
            {
                textBlock[!ErrorForegroundProperty] = MakeErrorCellBinding(brushProperty, ErrorCellForegroundConverter.Instance);
            }
        };

        return border;
    }

    private static readonly AttachedProperty<IBrush?> ErrorForegroundProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, IBrush?>("ErrorForeground", typeof(InitListViewAndEditBox));

    static InitListViewAndEditBox()
    {
        ErrorForegroundProperty.Changed.AddClassHandler<TextBlock>((text, e) =>
        {
            if (e.NewValue is IBrush brush)
            {
                text.Foreground = brush;
            }
            else
            {
                text.ClearValue(TextBlock.ForegroundProperty);
            }
        });
    }

    private static MultiBinding MakeErrorCellBinding(string brushProperty, IMultiValueConverter converter)
    {
        return new MultiBinding
        {
            Converter = converter,
            Bindings =
            {
                new Binding(brushProperty) { Mode = BindingMode.OneWay },
                new Binding(nameof(TableViewRow.IsSelected))
                {
                    Mode = BindingMode.OneWay,
                    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(TableViewRow) },
                },
            },
        };
    }

    // One entry of the "search via" submenu. The header and the visibility are bound rather than
    // set, so renaming a slot in Options > Shortcuts shows up without rebuilding the menu.
    /// <summary>
    /// Dims reference-only rows so they are visibly not part of the working subtitle (#13449) -
    /// every cell except the Original one. That cell holds the only text such a row has, the
    /// line still to be translated, so fading it with the rest of the row made exactly the text
    /// the translator has to read low-contrast and hard on the eyes (#17363).
    /// </summary>
    private static void DimReferenceOnlyCells(TableViewColumnManager columnManager)
    {
        var converter = new ReferenceOnlyRowOpacityConverter();
        foreach (var column in columnManager.Columns)
        {
            if (column.CellTheme is not { TargetType: { } targetType } cellTheme ||
                (column as SeTableViewColumn)?.Tag as string == SubtitleGridColumnKeys.OriginalText)
            {
                continue;
            }

            column.CellTheme = new ControlTheme(targetType)
            {
                BasedOn = cellTheme,
                Setters =
                {
                    new Setter(Visual.OpacityProperty,
                        new Binding(nameof(SubtitleLineViewModel.IsReferenceOnly)) { Converter = converter }),
                },
            };
        }
    }

    private static SeTableViewColumn MakeShotChangeOffsetColumn(
        MainViewModel vm,
        string key,
        string header,
        string textProperty,
        string brushProperty,
        string visibleProperty)
    {
        var column = new SeTableViewColumn
        {
            Header = header,
            Tag = key,
            Width = new GridLength(70),
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = new FuncDataTemplate<SubtitleLineViewModel>((value, nameScope) =>
            {
                var border = MakeErrorCell(brushProperty, brushProperty == nameof(SubtitleLineViewModel.ShotInBackgroundBrush) ? SubtitleGridErrorCell.ShotIn : SubtitleGridErrorCell.ShotOut);

                border.Child = new TextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    [!TextBlock.TextProperty] = new Binding(textProperty) { Mode = BindingMode.OneWay },
                };

                return border;
            })
        };
        column.Bind(SeTableViewColumn.IsVisibleProperty, new Binding(visibleProperty)
        {
            Mode = BindingMode.OneWay,
            Source = vm,
        });

        return column;
    }

    private static void AddCustomSearchMenuItem(MenuItem parent, MainViewModel vm, string textProperty, string visibleProperty, ICommand command)
    {
        var item = new MenuItem
        {
            [!MenuItem.HeaderProperty] = new Binding(textProperty),
            [!Visual.IsVisibleProperty] = new Binding(visibleProperty),
            Command = command,
            DataContext = vm,
        };
        parent.Items.Add(item);
    }

    // Stable keys (DataGridColumn.Tag) used to snapshot/restore subtitle grid column
    // widths across restarts. Headers are localized, so they can't be used as keys (#11415).
    internal static class SubtitleGridColumnKeys
    {
        public const string Number = "Number";
        public const string Start = "Start";
        public const string End = "End";
        public const string Duration = "Duration";
        public const string Teletext = "Teletext";
        public const string Forced = "Forced";
        public const string Text = "Text";
        public const string OriginalText = "OriginalText";
        public const string Style = "Style";
        public const string WebVttStyle = "WebVttStyle";
        public const string Gap = "Gap";
        public const string ShotIn = "ShotIn";
        public const string ShotOut = "ShotOut";
        public const string Actor = "Actor";
        public const string WebVttVoice = "WebVttVoice";
        public const string Cps = "Cps";
        public const string Wpm = "Wpm";
        public const string PixelWidth = "PixelWidth";
        public const string Layer = "Layer";
        public const string OcrImage = "OcrImage";
    }

    // Same height cap as the OCR window's thumbnails at their default zoom.
    private const double OcrImageColumnMaxImageHeight = 100;

    // The stretchy text/image columns keep filling the window, so their width is never stored.
    private static bool IsStretchyColumn(string key)
        => key == SubtitleGridColumnKeys.Text || key == SubtitleGridColumnKeys.OriginalText || key == SubtitleGridColumnKeys.OcrImage;

    private static void RestoreSubtitleGridColumnWidths(TableViewColumnManager columnManager)
    {
        var saved = Se.Settings.General.SubtitleGridColumnWidths;
        if (saved == null || saved.Count == 0)
        {
            return;
        }

        foreach (var column in System.Linq.Enumerable.OfType<SeTableViewColumn>(columnManager.Columns))
        {
            if (column.Tag is string key
                && !IsStretchyColumn(key)
                && saved.TryGetValue(key, out var width)
                && width > 0)
            {
                column.Width = new GridLength(Math.Max(width, column.MinWidth));
            }
        }
    }

    // Snapshot the current (actual) width of each fixed column so it can be restored on
    // the next launch. Called on exit. Hidden columns report ActualWidth 0 and are skipped,
    // keeping their previously stored width.
    public static void SaveSubtitleGridColumnWidths(TableViewColumnManager? columnManager)
    {
        if (columnManager == null)
        {
            return;
        }

        var widths = Se.Settings.General.SubtitleGridColumnWidths ??= new();
        foreach (var column in System.Linq.Enumerable.OfType<SeTableViewColumn>(columnManager.Columns))
        {
            if (column.Tag is string key
                && !IsStretchyColumn(key)
                && column.ActualWidth > 0)
            {
                widths[key] = column.ActualWidth;
            }
        }
    }

    private static Avalonia.Controls.Control MakeTextBox(MainViewModel vm)
    {
        vm.EditTextBox.ContentControl.RemoveControlFromParent();

        var textBox = MakeSubtitleTextBox(vm.GetDetectedLanguageCode);
        textBox.Bind(SyntaxHighlightingTextPresenter.ShowBidiMarkersProperty,
            new Binding(nameof(vm.ShowUnicodeControlCharacters)) { Source = vm, Mode = BindingMode.OneWay });
        textBox[!TextBox.TextProperty] = new Binding(nameof(vm.SelectedSubtitle) + "." + nameof(SubtitleLineViewModel.Text))
        {
            Mode = BindingMode.TwoWay
        };
        textBox[AutomationProperties.NameProperty] = Se.Language.General.Text;
        textBox[!Visual.EffectProperty] = new Binding(nameof(vm.SubtitleTextEffect)) { Source = vm, Mode = BindingMode.OneWay };

        // A reference-only row IS editable: typing the missing translation into it is how the line
        // is adopted from the reference - the first character promotes the row to an ordinary
        // working line (see MainViewModel.SubtitleTextChanged, #13594).
        //
        // In "Edit original" mode, though, the original is the file being worked on, so the
        // working text box goes read-only to keep the two sides apart.
        textBox.Bind(TextBox.IsReadOnlyProperty, new Binding(nameof(vm.IsEditOriginalMode))
        {
            Mode = BindingMode.OneWay,
            Source = vm
        });

        textBox.TextChanged += vm.SubtitleTextChanged;
        TextBoxAutoWrap.Attach(textBox, vm.GetDetectedLanguageCode);
        textBox.GotFocus += (_, _) => vm.SubtitleTextBoxGotFocus();
        textBox.AddHandler(InputElement.PointerPressedEvent, (_, e) => vm.StoreTextEditorPointerArgs(e), RoutingStrategies.Tunnel);

        SetupMacContextMenuForTextBox(textBox, vm);
        MainHelpers.RightToLeftHelper.FollowContentDirection(textBox);

        vm.EditTextBox = new TextBoxWrapper(textBox);
        return textBox;
    }

    /// <summary>
    /// Makes the subtitle edit text box - a <see cref="SyntaxHighlightingTextBox"/> when
    /// "Color tags" is on, else a normal TextBox.
    /// </summary>

    /// <summary>
    /// The row that hosts the edit section. It is a fixed Pixel row, not Auto: an Auto row takes
    /// the desired height of its content, and the wrapping text box has no height cap, so pasting
    /// a long text made the whole section grow downward into the subtitle grid (#14834). A Pixel
    /// row clips the box to the row and it scrolls internally instead, as in SE4. The splitter
    /// still resizes it (it only ever produced Pixel rows anyway - Auto became Pixel on the first
    /// drag, which is why the growth stopped after one resize). Seeded with the floor; the first
    /// layout pass replaces both with the measured value (TrackEditSectionMinimumHeight), based on
    /// the text column. The time controls scroll independently.
    /// </summary>
    private static RowDefinition MakeEditSectionRow(MainViewModel vm)
    {
        var floor = EditGridMinimumHeight + EditGridMargin * 2;
        vm.EditSectionRow = new RowDefinition(new GridLength(vm.PreferredEditSectionHeight ?? floor)) { MinHeight = floor };
        return vm.EditSectionRow;
    }

    /// <summary>
    /// Optional "Actor" drop-down under Show/Hide/Duration/Layer (#16797), for formats that carry
    /// an actor. One editable combo box both picks and creates: the arrow (or Down/F4) lists the
    /// actors in the file, typing completes inline ("Jo" + Enter = "John"), and a name that
    /// matches nothing becomes a new actor. The value is written on Enter, on picking from the list or
    /// when focus leaves - not per keystroke - to every line that was selected when typing
    /// started, so changing the selection mid-edit cannot move the name to another line.
    /// </summary>
    private static StackPanel MakeEditBoxActorPanel(MainViewModel vm)
    {
        var panel = new StackPanel
        {
            Spacing = 0,
            Orientation = Orientation.Vertical,
            [!Visual.IsVisibleProperty] = new Binding(nameof(vm.ShowActorBox)),
            Margin = new Thickness(0, 0, 10, 0),
        };
        panel.Children.Add(new TextBlock
        {
            Text = Se.Language.General.Actor,
            FontWeight = FontWeight.Bold,
        }.WithBindVisible(vm, nameof(vm.ShowUpDownLabels)));

        var box = new ComboBox
        {
            IsEditable = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            MaxDropDownHeight = 300,
        }.WithAccessibleName(Se.Language.General.Actor);
        if (!vm.ShowUpDownLabels && Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(box, Se.Language.General.Actor);
        }

        // Replaced in place, never re-assigned: a new ItemsSource would reset the typed text.
        var actors = new ObservableCollection<string>();
        box.ItemsSource = actors;

        var syncing = false;
        List<SubtitleLineViewModel>? targets = null; // non-null while the user has uncommitted text
        SubtitleLineViewModel? watchedLine = null;
        TextBox? textBox = null;

        void SetText(string text)
        {
            syncing = true;
            box.Text = text;
            syncing = false;
        }

        void RefreshActors()
        {
            var current = vm.GetActorsInSubtitle();
            if (current.SequenceEqual(actors))
            {
                return;
            }

            var text = box.Text;
            syncing = true;
            actors.Clear();
            foreach (var actor in current)
            {
                actors.Add(actor);
            }

            box.Text = text;
            syncing = false;
        }

        void ShowCurrentActor()
        {
            if (targets == null)
            {
                SetText(vm.SelectedSubtitle?.Actor ?? string.Empty);
            }
        }

        void Commit()
        {
            var lines = targets;
            targets = null;
            if (lines != null)
            {
                var actor = (box.Text ?? string.Empty).Trim();
                foreach (var line in lines.Where(line => line.Actor != actor))
                {
                    line.Actor = actor;
                }
            }

            ShowCurrentActor();
        }

        void OnLinePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SubtitleLineViewModel.Actor))
            {
                ShowCurrentActor();
            }
        }

        void WatchSelectedLine()
        {
            if (watchedLine != null)
            {
                watchedLine.PropertyChanged -= OnLinePropertyChanged;
            }

            watchedLine = vm.SelectedSubtitle;
            if (watchedLine != null)
            {
                watchedLine.PropertyChanged += OnLinePropertyChanged;
            }
        }

        void OnVmPropertyChanging(object? sender, System.ComponentModel.PropertyChangingEventArgs e)
        {
            if (e.PropertyName == nameof(vm.SelectedSubtitle) && targets != null)
            {
                Commit();
            }
        }

        void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(vm.SelectedSubtitle))
            {
                WatchSelectedLine();
                ShowCurrentActor();
            }
        }

        box.AttachedToVisualTree += (_, _) =>
        {
            vm.PropertyChanging += OnVmPropertyChanging;
            vm.PropertyChanged += OnVmPropertyChanged;
            WatchSelectedLine();
            ShowCurrentActor();
        };
        box.DetachedFromVisualTree += (_, _) =>
        {
            vm.PropertyChanging -= OnVmPropertyChanging;
            vm.PropertyChanged -= OnVmPropertyChanged;
            if (watchedLine != null)
            {
                watchedLine.PropertyChanged -= OnLinePropertyChanged;
                watchedLine = null;
            }
        };

        box.PropertyChanged += (_, e) =>
        {
            if (e.Property != ComboBox.TextProperty || syncing || targets != null)
            {
                return;
            }

            var selected = vm.SubtitleGridSelectedItems;
            if (selected.Count == 0 && vm.SelectedSubtitle != null)
            {
                selected.Add(vm.SelectedSubtitle);
            }

            targets = selected;
        };

        box.GotFocus += (_, _) => RefreshActors();
        box.DropDownOpened += (_, _) => RefreshActors();

        // Inline completion: typing "Jo" fills in "John" with "hn" selected, so Enter picks
        // John and typing on replaces the suggestion (a new actor).
        box.TemplateApplied += (_, e) =>
        {
            textBox = e.NameScope.Find<TextBox>("PART_EditableTextBox");
            textBox?.AddHandler(InputElement.TextInputEvent, (_, _) =>
            {
                var typed = textBox.Text ?? string.Empty;
                if (typed.Length == 0 || textBox.CaretIndex != typed.Length || textBox.SelectionStart != textBox.SelectionEnd)
                {
                    return;
                }

                var match = actors.FirstOrDefault(actor =>
                    actor.Length > typed.Length && actor.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase));
                if (match == null)
                {
                    return;
                }

                textBox.Text = typed + match.Substring(typed.Length);
                textBox.SelectionStart = typed.Length;
                textBox.SelectionEnd = textBox.Text.Length;
            }, RoutingStrategies.Bubble, handledEventsToo: true);
        };

        box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            // Down/F4 opens the list rather than stepping through actors one commit at a time.
            if ((e.Key == Key.Down || e.Key == Key.F4) && e.KeyModifiers == KeyModifiers.None && !box.IsDropDownOpen)
            {
                box.IsDropDownOpen = true;
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (box.IsDropDownOpen || e.KeyModifiers != KeyModifiers.None)
            {
                return;
            }

            if (e.Key == Key.Enter)
            {
                Commit();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && targets != null)
            {
                targets = null; // revert to the line's actor
                ShowCurrentActor();
                e.Handled = true;
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);

        box.DropDownClosed += (_, _) =>
        {
            // A pick from the list is final, like Enter.
            if (targets != null && box.SelectedItem is string picked && picked == box.Text)
            {
                Commit();
            }
        };

        box.LostFocus += (_, _) =>
        {
            if (!box.IsKeyboardFocusWithin && !box.IsDropDownOpen && targets != null)
            {
                Commit();
            }
        };

        panel.Children.Add(box);
        return panel;
    }

    /// <summary>
    /// Keeps the edit section's drag floor equal to what the section actually needs: the text
    /// box's own minimum plus the "Text" header and the "Line length / Total chars" panel that
    /// sit above and below it. Those two rows are Auto, so their height follows the UI font -
    /// a hard-coded allowance goes stale as soon as the font size changes, and if it is too
    /// small the text box (which cannot shrink past its MinHeight) overflows its row and draws
    /// over the labels (#10271). Measured rather than stored: this is a derived layout fact,
    /// not something a user should configure.
    /// </summary>
    private static void TrackEditSectionMinimumHeight(MainViewModel vm, RowDefinition row, Grid textEditGrid)
    {
        textEditGrid.LayoutUpdated += (_, _) =>
        {
            if (textEditGrid.RowDefinitions.Count < 3)
            {
                return;
            }

            // Every row but the text box's own (the star row) holds labels; layout 14 adds a
            // row for its tag chips on top, so the rows are not counted by index.
            var labelRows = textEditGrid.RowDefinitions.Where(r => !r.Height.IsStar).Sum(r => r.ActualHeight);
            if (labelRows <= 0)
            {
                return;
            }

            var needed = SubtitleTextBoxMinimumHeight + labelRows + EditGridMargin * 2;
            // Only react to a real change - assigning MinHeight re-triggers layout, so an
            // unconditional write here would spin.
            if (Math.Abs(row.MinHeight - needed) > 0.5)
            {
                // Only lift the automatic seed. MinHeight constrains the displayed size
                // without replacing a smaller manual preference after a font change.
                if (vm.PreferredEditSectionHeight == null && row.Height.IsAbsolute &&
                    row.Height.Value <= row.MinHeight + 0.5 && row.Height.Value < needed)
                {
                    row.Height = new GridLength(needed, GridUnitType.Pixel);
                }

                row.MinHeight = needed;
            }
        };
    }

    private static TextBox MakeSubtitleTextBox(Func<string> getLanguageCode)
    {
        var appearance = Se.Settings.Appearance;

        var textBox = appearance.SubtitleTextBoxColorTags
            ? new SyntaxHighlightingTextBox()
            : new TextBox();

        textBox.AcceptsReturn = true;
        textBox.TextWrapping = TextWrapping.Wrap;
        // MinHeight keeps the default layout; no fixed Height so the text box grows with the
        // resizable edit section (#10271).
        textBox.MinHeight = SubtitleTextBoxMinimumHeight;
        textBox.FontSize = appearance.SubtitleTextBoxFontSize;
        textBox.FontWeight = appearance.SubtitleTextBoxFontBold ? FontWeight.Bold : FontWeight.Normal;
        textBox.IsUndoEnabled = false;
        textBox.ClearSelectionOnLostFocus = false;

        // Give the vertical scrollbar its own column instead of overlaying the text: an
        // auto-hiding scrollbar is drawn on top of the end of each wrapped line, hiding the
        // last letters and stealing the clicks meant to select them (#15033).
        ScrollViewer.SetAllowAutoHide(textBox, false);

        // Pasted text goes straight into the paragraph via the two-way binding, so its line
        // breaks must be SE's own - see TextBoxPasteNormalizer (#13591). Text wrapped by its
        // source (a PDF) is joined and auto-broken again (#17137).
        TextBoxPasteNormalizer.NormalizeLineBreaksOnPaste(textBox, getLanguageCode);

        // Drag a selection out of one edit box and drop it into the other, or move it within
        // the same box - as SE4's edit boxes allowed (#14534).
        TextBoxTextDragDrop.Attach(textBox);

        // Up on the first line goes to the start, Down on the last line to the end (#17555).
        TextBoxVerticalEdgeNavigation.Attach(textBox);

        // A command replacing the text must not leave the old selection range behind - the
        // next "surround with" would then only work on that stale part (#17052).
        TextBoxStaleSelectionGuard.Attach(textBox);

        if (appearance.SubtitleTextBoxCenterText)
        {
            textBox.TextAlignment = TextAlignment.Center;
        }

        if (!string.IsNullOrEmpty(appearance.SubtitleTextBoxAndGridFontName))
        {
            textBox.FontFamily = FontFamilyHelper.Make(appearance.SubtitleTextBoxAndGridFontName);
        }

        return textBox;
    }

    private static Avalonia.Controls.Control MakeTextBoxOriginal(MainViewModel vm)
    {
        // The original is in its own language - auto-break pasted text with that one (#17137).
        var textBox = MakeSubtitleTextBox(vm.GetOriginalLanguageCode);
        textBox.Bind(SyntaxHighlightingTextPresenter.ShowBidiMarkersProperty,
            new Binding(nameof(vm.ShowUnicodeControlCharacters)) { Source = vm, Mode = BindingMode.OneWay });
        textBox[!TextBox.TextProperty] = new Binding(nameof(vm.SelectedSubtitle) + "." + nameof(SubtitleLineViewModel.OriginalText))
        {
            Mode = BindingMode.TwoWay
        };
        textBox[!Visual.EffectProperty] = new Binding(nameof(vm.SubtitleTextEffect)) { Source = vm, Mode = BindingMode.OneWay };

        // An original opened as a read-only reference must not be typed into (issue #13449).
        textBox.Bind(TextBox.IsReadOnlyProperty, new Binding(nameof(vm.IsOriginalReadOnly))
        {
            Mode = BindingMode.OneWay,
            Source = vm
        });

        // The cached language is the working subtitle's; the original's would need its own
        // detection, and only the rare far-too-long auto-break uses it.
        TextBoxAutoWrap.Attach(textBox, () => string.Empty);
        SetupMacContextMenuForTextBox(textBox, vm);
        MainHelpers.RightToLeftHelper.FollowContentDirection(textBox);

        vm.EditTextBoxOriginal = new TextBoxWrapper(textBox);
        return textBox;
    }

    /// <summary>
    /// On macOS, Ctrl+Click is the right-click / context menu gesture.
    /// Avalonia's TextBox may treat Ctrl+Click as a text-selection modifier, preventing the
    /// ContextFlyout from opening. We intercept in the tunnel phase (before the TextBox) to
    /// mark the event as handled, and then open the context menu on pointer release.
    /// </summary>
    private static void SetupMacContextMenuForTextBox(TextBox textBox, MainViewModel vm)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        // Tunnel phase fires before TextBox's built-in pointer handling.
        textBox.AddHandler(
            InputElement.PointerPressedEvent,
            (_, e) =>
            {
                var point = e.GetCurrentPoint(textBox);
                if (point.Properties.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Control))
                {
                    // Block TextBox from treating this as a selection modifier.
                    e.Handled = true;
                }
            },
            RoutingStrategies.Tunnel);

        // Show the context menu on release.
        textBox.AddHandler(
            InputElement.PointerReleasedEvent,
            (_, e) =>
            {
                if (e.InitialPressMouseButton == MouseButton.Left &&
                    e.KeyModifiers.HasFlag(KeyModifiers.Control) &&
                    !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                {
                    vm.ControlMacPointerReleased(textBox, e);
                }
            },
            RoutingStrategies.Tunnel);
    }
}
