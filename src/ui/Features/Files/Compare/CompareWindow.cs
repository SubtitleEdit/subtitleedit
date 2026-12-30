using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Controls;
using Nikse.SubtitleEdit.Features.Files.Compare;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Optris.Icons.Avalonia;
using System;
using System.Linq;

/// <summary>
/// Compare as a merge view: the current subtitle on the left, the reference on the right, one
/// aligned pair per row, and a gutter between them that pulls a line across. Only the current
/// side is ever edited - it is the editor's own subtitle, so Apply hands the result straight
/// back, while the reference stays the fixed thing it is compared against (#14358).
/// </summary>
public class CompareWindow : Window
{
    private const double GutterWidth = 52;
    private const string EditButtonClass = "compareEdit";
    private const string SegmentClass = "compareSegment";

    // Trims in the middle: the start of the name and its end (episode, language, extension) stay visible.
    private static readonly TextTrimming FileNameTrimming = new TextLeadingPrefixTrimming("\u2026", 24);

    private readonly CompareViewModel _vm;
    private readonly CompareOverviewRuler _ruler = new();
    private ScrollViewer? _scrollViewer;
    private (int Index, double Top)? _scrollAnchor;

    public CompareWindow(CompareViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        Title = UiUtil.RemoveAccessKey(Se.Language.File.Compare);
        Width = 1300;
        Height = 800;
        MinWidth = 900;
        MinHeight = 500;
        CanResize = true;
        vm.Window = this;
        DataContext = vm;
        _vm = vm;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Video);
        AddStyles(Styles);

        // The two file headers and the aligned rows; the rows give up height first, so the status
        // strip and the button bar stay reachable on a short screen.
        var body = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto), // the two file headers
                new RowDefinition(GridLength.Star), // the aligned rows
            },
            Margin = new Thickness(12, 10, 12, 10),
            RowSpacing = 8,
        };
        body.Add(MakeHeaders(vm), 0);
        body.Add(MakeRowsArea(vm), 1);

        var grid = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto), // filter tabs + options + navigation
                new RowDefinition(GridLength.Star), // headers + rows
                new RowDefinition(GridLength.Auto), // sync points hint + actions, status text + legend
                new RowDefinition(GridLength.Auto), // pending changes + buttons
            },
        };

        grid.Add(EditorChrome.MakeToolbar(MakeToolbar(vm)), 0);
        grid.Add(body, 1);
        grid.Add(MakeStatusStrip(vm), 2);
        grid.Add(MakeBottomBar(vm), 3);

        Content = grid;

        UiUtil.FocusOnFirstActivation(this, () =>
        {
            Dispatcher.UIThread.Post(() => vm.RowsView?.Focus()); // an input, not an action button - a focused button clicks on bare Space
        });

        // Tunnel, so Ctrl+Enter and Escape reach the edit commands before the line's text box takes them.
        AddHandler(KeyDownEvent, vm.KeyDown, RoutingStrategies.Tunnel);

        vm.RowsRebuilt += (_, _) =>
        {
            _ruler.SetRows(vm.Rows);
            _scrollAnchor = null; // a row index from before the rebuild may be another line now
        };
        _ruler.ScrollRequested += (_, fraction) => ScrollToFraction(fraction);

        // Activating the window gives focus back to the row that had it - when the list was
        // wheel-scrolled away from that row, the list jumped to an estimate of where it is (#15843).
        // That scroll comes after Activated, so the place from the last scroll is still the user's.
        Activated += delegate
        {
            var anchor = _scrollAnchor;
            if (anchor != null)
            {
                Dispatcher.UIThread.Post(() => vm.RestoreScrollAnchor(anchor), DispatcherPriority.Background);
            }
        };

        Closing += vm.WindowClosing;

        // Closing, not Closed: after Closed the window has no platform handle, so its screen
        // and position can't be read and nothing got saved. (#15393)
        Closing += delegate { UiUtil.SaveWindowPosition(this); };
        Closed += delegate
        {
            vm.SaveSettings(); // the compare options are remembered between sessions (#14299)
        };
        Loaded += delegate
        {
            UiUtil.RestoreWindowPosition(this);
            HookScrollViewer();
        };
    }

    /// <summary>
    /// The filter tabs as a segmented control in the editor accent, and the selected row in the
    /// soft accent - the row cards keep their own diff colors on top of it.
    /// </summary>
    private static void AddStyles(Styles styles)
    {
        static Style Presenter(Func<Selector?, Selector> selector, params (AvaloniaProperty Property, object Value)[] setters)
        {
            var style = new Style(x => selector(x).Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"));
            foreach (var (property, value) in setters)
            {
                style.Setters.Add(new Setter(property, value));
            }

            return style;
        }

        styles.Add(Presenter(x => x.OfType<ToggleButton>().Class(SegmentClass),
            (ContentPresenter.BackgroundProperty, Brushes.Transparent)));
        styles.Add(Presenter(x => x.OfType<ToggleButton>().Class(SegmentClass).Class(":pointerover"),
            (ContentPresenter.BackgroundProperty, EditorChrome.HoverBrush), (ContentPresenter.ForegroundProperty, EditorChrome.StrongTextBrush)));
        styles.Add(Presenter(x => x.OfType<ToggleButton>().Class(SegmentClass).Class(":checked"),
            (ContentPresenter.BackgroundProperty, EditorChrome.AccentFillBrush), (ContentPresenter.ForegroundProperty, EditorChrome.OnAccentBrush)));
        styles.Add(Presenter(x => x.OfType<ToggleButton>().Class(SegmentClass).Class(":checked").Class(":pointerover"),
            (ContentPresenter.BackgroundProperty, EditorChrome.AccentFillHoverBrush), (ContentPresenter.ForegroundProperty, EditorChrome.OnAccentBrush)));

        styles.Add(Presenter(x => x.OfType<ListBoxItem>().Class(":pointerover"),
            (ContentPresenter.BackgroundProperty, EditorChrome.HoverBrush)));
        styles.Add(Presenter(x => x.OfType<ListBoxItem>().Class(":selected"),
            (ContentPresenter.BackgroundProperty, EditorChrome.AccentSoftBrush)));
        styles.Add(Presenter(x => x.OfType<ListBoxItem>().Class(":selected").Class(":pointerover"),
            (ContentPresenter.BackgroundProperty, EditorChrome.AccentSoftBrush)));
    }

    private Control MakeToolbar(CompareViewModel vm)
    {
        var tabs = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Children =
            {
                MakeTab(Se.Language.General.All, nameof(vm.AllCount), CompareVisualType.All, vm.ShowAllCommand),
                MakeTab(Se.Language.File.CompareDifferences, nameof(vm.DifferenceCount), CompareVisualType.ShowOnlyDifferences, vm.ShowDifferencesCommand),
                MakeTab(Se.Language.File.CompareTextDifferences, nameof(vm.TextDifferenceCount), CompareVisualType.ShowOnlyDifferencesInText, vm.ShowTextDifferencesCommand),
                MakeTab(Se.Language.File.CompareOtherDifferences, nameof(vm.OtherDifferenceCount), CompareVisualType.ShowOnlyOtherDifferences, vm.ShowOtherDifferencesCommand),
                MakeTab(Se.Language.File.CompareGaps, nameof(vm.GapCount), CompareVisualType.ShowGaps, vm.ShowGapsCommand),
            },
        };

        var segmented = new Border
        {
            Background = EditorChrome.FieldBrush,
            BorderBrush = EditorChrome.FieldBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = tabs,
        };

        // Wraps rather than clips when the window is too narrow for all the options.
        var options = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            ItemSpacing = 18,
            LineSpacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 0, 0),
            Children =
            {
                MakeOption(vm, Se.Language.File.IgnoreWhitespace, Se.Language.File.IgnoreWhitespaceHint, nameof(vm.IgnoreWhiteSpace)),
                MakeOption(vm, Se.Language.File.IgnoreFormatting, Se.Language.File.IgnoreFormattingHint, nameof(vm.IgnoreFormatting)),
                MakeOption(vm, Se.Language.File.IgnoreNumbering, Se.Language.File.IgnoreNumberingHint, nameof(vm.IgnoreNumbering)),
                MakeTimeToleranceOption(vm),
            },
        };

        var buttonPrevious = EditorChrome.CreateToolButton(IconNames.ChevronLeft, Se.Language.File.PreviousDifference + " (Shift+F8)", vm.PreviousDifferenceCommand);
        var buttonNext = EditorChrome.CreateToolButton(IconNames.ChevronRight, Se.Language.File.NextDifference + " (F8)", vm.NextDifferenceCommand);
        var navigation = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { EditorChrome.MakeToolbarSeparator(), buttonPrevious, buttonNext },
        };

        var bar = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
        };
        bar.Add(segmented, 0);
        bar.Add(options, 0, 1);
        bar.Add(navigation, 0, 2);
        return bar;
    }

    private ToggleButton MakeTab(string label, string countPath, CompareVisualType type, System.Windows.Input.ICommand command)
    {
        var count = new Border
        {
            Background = UiUtil.GetTextColor(0.12),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                FontSize = UiUtil.ScaledFontSize(11),
                [!TextBlock.TextProperty] = new Binding(countPath),
            },
        };

        var tab = new ToggleButton
        {
            Command = command,
            Padding = new Thickness(12, 4),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(0),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 7,
                Children = { new TextBlock { Text = label, FontSize = EditorChrome.FieldFontSize, VerticalAlignment = VerticalAlignment.Center }, count },
            },
            [!ToggleButton.IsCheckedProperty] = new Binding(nameof(CompareViewModel.SelectedCompareVisual))
            {
                Mode = BindingMode.OneWay,
                Converter = new FuncValueConverter<CompareVisual?, bool>(v => v?.Type == type),
            },
        };

        tab.Classes.Add(SegmentClass);
        AutomationProperties.SetName(tab, label);
        if (type == CompareVisualType.ShowOnlyOtherDifferences)
        {
            AddHint(tab, Se.Language.File.CompareOtherDifferencesHint);
        }
        else if (type == CompareVisualType.ShowGaps)
        {
            AddHint(tab, Se.Language.File.CompareGapsHint);
        }

        return tab;
    }

    private static Control MakeOption(CompareViewModel vm, string text, string hint, string propertyPath)
    {
        var toggle = EditorChrome.MakeSwitch(propertyPath, text);
        toggle.IsCheckedChanged += vm.CheckBoxChanged;
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { toggle, new TextBlock { Text = text, FontSize = EditorChrome.FieldFontSize, VerticalAlignment = VerticalAlignment.Center } },
        };
        AddHint(row, hint);
        return row;
    }

    private static Control MakeTimeToleranceOption(CompareViewModel vm)
    {
        var label = new TextBlock { Text = Se.Language.File.IgnoreTimeDifferenceMs, FontSize = EditorChrome.FieldFontSize, VerticalAlignment = VerticalAlignment.Center };
        var numericUpDown = UiUtil.MakeNumericUpDownInt(0, 10_000, 0, 72, vm, nameof(vm.IgnoreTimeDifferenceMs));
        numericUpDown.Classes.Add("field");
        numericUpDown.Increment = 10;
        numericUpDown.ValueChanged += vm.CheckBoxChanged;
        AutomationProperties.SetName(numericUpDown, Se.Language.File.IgnoreTimeDifferenceMs);

        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { label, numericUpDown },
        };
        AddHint(panel, Se.Language.File.IgnoreTimeDifferenceMsHint);
        return panel;
    }

    private Control MakeHeaders(CompareViewModel vm)
    {
        // Left: the current subtitle, editable while it is still the editor's own.
        var labelLeftFileName = new TextBlock
        {
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = FileNameTrimming,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.LeftFileNameDisplay)),
            [!ToolTip.TipProperty] = new Binding(nameof(vm.LeftFileName)),
        };
        var labelLeftHasChanges = UiUtil.MakeLabel("*").WithBindVisible(vm, nameof(vm.LeftFileNameHasChanges));
        var pillLeft = MakePill(IconNames.Pencil, nameof(vm.LeftSideLabel), highlighted: true)
            .WithBindIsVisible(nameof(vm.IsLeftEditable));
        AddHint(pillLeft, Se.Language.File.CompareEditableHint);
        var pillLeftReadOnly = MakePill(IconNames.Lock, nameof(vm.LeftSideLabel), highlighted: false)
            .WithBindIsVisible(nameof(vm.IsLeftEditable), new FuncValueConverter<bool, bool>(v => !v));
        var buttonLeftBrowse = EditorChrome.CreateToolButton(IconNames.FolderOpen, Se.Language.General.OpenOriginalSubtitleFileTitle, vm.PickLeftSubtitleFileCommand, 28);

        var left = MakeHeaderCard(
            MakeIcon(IconNames.FileOutline, 0.9),
            labelLeftFileName,
            labelLeftHasChanges,
            MakeCaption(Se.Language.File.CompareCurrent),
            pillLeft,
            pillLeftReadOnly,
            buttonLeftBrowse);

        // Right: the reference, which is only ever read.
        var labelRightFileName = new TextBlock
        {
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = FileNameTrimming,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.RightFileNameDisplay)),
            [!ToolTip.TipProperty] = new Binding(nameof(vm.RightFileName)),
        };
        var pillRight = MakePill(IconNames.Lock, string.Empty, highlighted: false, fixedText: Se.Language.File.CompareReadOnly);
        // A short label, the file name in the hint: the whole name made the button so wide that the
        // "Reference" caption was pushed under the read-only pill (#15619).
        var buttonRightReload = EditorChrome.MakeActionButton(IconNames.Refresh, Se.Language.File.CompareLoadSavedFile, vm.ReloadRightFromFileCommand)
            .WithBindIsVisible(nameof(vm.IsReloadFromFileVisible));
        buttonRightReload.Height = 28;
        AddHint(buttonRightReload, vm.ReloadFromFileHint);
        if (Se.Settings.Appearance.ShowHints)
        {
            buttonRightReload[!ToolTip.TipProperty] = new Binding(nameof(vm.ReloadFromFileHint));
        }
        var buttonRightBrowse = EditorChrome.CreateToolButton(IconNames.FolderOpen, Se.Language.General.OpenSubtitleFileTitle, vm.PickRightSubtitleFileCommand, 28);

        var right = MakeHeaderCard(
            MakeIcon(IconNames.FileOutline, 0.6),
            labelRightFileName,
            new Control(),
            MakeCaption(Se.Language.File.CompareReference),
            pillRight,
            buttonRightReload,
            buttonRightBrowse);

        var headers = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GutterWidth, GridUnitType.Pixel),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(_ruler.Width + 6, GridUnitType.Pixel),
            },
        };
        headers.Add(MakeDropHost(left, vm.FileGridOnDropLeft), 0);
        headers.Add(MakeDropHost(right, vm.FileGridOnDropRight), 0, 2);
        return headers;
    }

    private static Border MakeHeaderCard(Control icon, TextBlock fileName, Control hasChanges, Control caption, params Control[] trailing)
    {
        // A grid rather than a horizontal stack panel: a stack panel measures the name with
        // unlimited width, so it was never trimmed, just cut off by the card (#15384). Left
        // aligned, the star column still shrinks to a short name, keeping the caption beside it.
        var namePanel = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto),
            },
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true, // a card too narrow for icon + caption clips them instead of drawing under the pills
        };
        // Margins, not column spacing, so a hidden "*" leaves no gap.
        icon.Margin = new Thickness(0, 0, 6, 0);
        hasChanges.Margin = new Thickness(6, 0, 0, 0);
        caption.Margin = new Thickness(6, 0, 0, 0);
        namePanel.Add(icon, 0);
        namePanel.Add(fileName, 0, 1);
        namePanel.Add(hasChanges, 0, 2);
        namePanel.Add(caption, 0, 3);

        var trailingPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
        };
        foreach (var control in trailing)
        {
            trailingPanel.Children.Add(control);
        }

        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
            MinHeight = 32,
        };
        grid.Add(namePanel, 0);
        grid.Add(trailingPanel, 0, 1);

        return new Border
        {
            Background = EditorChrome.PanelBrush,
            BorderBrush = EditorChrome.LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 4, 4, 4),
            Child = grid,
        };
    }

    private static Border MakePill(string iconName, string textPath, bool highlighted, string? fixedText = null)
    {
        var text = new TextBlock
        {
            FontSize = UiUtil.ScaledFontSize(11),
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (fixedText != null)
        {
            text.Text = fixedText;
        }
        else
        {
            text.Bind(TextBlock.TextProperty, new Binding(textPath));
        }

        var icon = MakeIcon(iconName, 0.85);
        icon.FontSize = UiUtil.ScaledFontSize(11);

        return new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1),
            BorderBrush = highlighted ? EditorChrome.AccentBrush : EditorChrome.FieldBorderBrush,
            Background = highlighted ? EditorChrome.AccentSoftBrush : EditorChrome.FieldBrush,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                Children = { icon, text },
            },
        };
    }

    private Control MakeRowsArea(CompareViewModel vm)
    {
        var listBox = new ListBox
        {
            SelectionMode = SelectionMode.Single,
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            ItemTemplate = new FuncDataTemplate<CompareRow>((_, _) => MakeRow(vm), supportsRecycling: true),
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(vm.Rows)),
            [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(vm.SelectedRow)) { Mode = BindingMode.TwoWay },
        };
        AutomationProperties.SetName(listBox, Se.Language.File.Compare);
        ScrollViewer.SetHorizontalScrollBarVisibility(listBox, ScrollBarVisibility.Disabled);

        listBox.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(ListBoxItem.PaddingProperty, new Thickness(0)),
                new Setter(ListBoxItem.MinHeightProperty, 0d),
                new Setter(ListBoxItem.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch),
            },
        });

        // The pencil only shows on the selected row, so a long list does not turn into a column of buttons.
        listBox.Styles.Add(new Style(x => x.OfType<Button>().Class(EditButtonClass))
        {
            Setters =
            {
                new Setter(OpacityProperty, 0d),
                new Setter(IsHitTestVisibleProperty, false),
            },
        });
        listBox.Styles.Add(new Style(x => x.OfType<ListBoxItem>().Class(":selected").Descendant().OfType<Button>().Class(EditButtonClass))
        {
            Setters =
            {
                new Setter(OpacityProperty, 1d),
                new Setter(IsHitTestVisibleProperty, true),
            },
        });

        listBox.DoubleTapped += (_, e) =>
        {
            if (e.Source is Visual source &&
                (source.FindAncestorOfType<TextBox>(includeSelf: true) != null ||
                 source.FindAncestorOfType<SelectableTextBlock>(includeSelf: true) != null))
            {
                return;
            }

            if (vm.SelectedRow is { IsEditing: false } row)
            {
                vm.BeginEditCommand.Execute(row);
            }
        };

        listBox.ContextFlyout = MakeRowContextFlyout(vm);
        UiUtil.AttachMacContextFlyoutHandler(listBox); // Ctrl+Click on macOS

        // Select the row before its menu opens or the reference text consumes the press.
        // A macOS Ctrl+Click must not reach the list, where it would deselect the row.
        listBox.AddHandler(PointerPressedEvent, (_, e) =>
        {
            var properties = e.GetCurrentPoint(listBox).Properties;
            var source = e.Source as Visual;
            var isMacCtrlClick = OperatingSystem.IsMacOS() && properties.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Control);
            var isReferenceTextPress = properties.IsLeftButtonPressed &&
                source?.FindAncestorOfType<SelectableTextBlock>(includeSelf: true) != null;
            if (!properties.IsRightButtonPressed && !isMacCtrlClick && !isReferenceTextPress)
            {
                return;
            }

            if (source?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is CompareRow row)
            {
                vm.SelectedRow = row;
            }

            if (isMacCtrlClick)
            {
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        vm.RowsView = listBox;

        var listBorder = EditorChrome.MakeListFrame(listBox);

        var area = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
            ColumnSpacing = 6,
        };
        area.Add(MakeDropHost(listBorder, null), 0);
        area.Add(_ruler, 0, 1);
        return area;
    }

    /// <summary>
    /// The row menu. First what the gutter arrow does, plus taking only the text or only the
    /// timing (#15621) - a right-click (Ctrl+Click on macOS) on the arrow opens this menu too.
    /// Then sync points (#15394): right-click a current line and a reference line - in either
    /// order - to make them a pair; the comparison is then lined up above and below it separately.
    /// Acts on the selected row, which a right-click selects, so the menu key works too.
    /// </summary>
    private static MenuFlyout MakeRowContextFlyout(CompareViewModel vm)
    {
        Avalonia.Controls.MenuItem MakeItem(string header, System.Windows.Input.ICommand command, string? isVisiblePath, string? iconName = null)
        {
            var item = new Avalonia.Controls.MenuItem
            {
                Header = header,
                DataContext = vm,
                Command = command,
                [!Avalonia.Controls.MenuItem.CommandParameterProperty] = new Binding(nameof(vm.SelectedRow)),
            };

            if (isVisiblePath != null)
            {
                item.Bind(IsVisibleProperty, new Binding(isVisiblePath));
            }

            if (iconName != null)
            {
                item.Icon = new Icon { Value = iconName, VerticalAlignment = VerticalAlignment.Center };
            }

            return item;
        }

        string RowPath(string property) => $"{nameof(vm.SelectedRow)}.{property}";

        var take = MakeItem(string.Empty, vm.TakeReferenceCommand, RowPath(nameof(CompareRow.CanTakeReference)), IconNames.ArrowLeft);
        take.Bind(HeaderedSelectingItemsControl.HeaderProperty, new Binding(RowPath(nameof(CompareRow.TakeReferenceHint))));
        var takeText = MakeItem(Se.Language.File.CompareTakeText, vm.TakeReferenceTextCommand, RowPath(nameof(CompareRow.CanTakeText)));
        var takeTextKeepFormatting = MakeItem(Se.Language.File.CompareTakeTextKeepFormatting, vm.TakeReferenceTextKeepFormattingCommand, RowPath(nameof(CompareRow.CanTakeTextKeepFormatting)));
        var takeTiming = MakeItem(Se.Language.File.CompareTakeTiming, vm.TakeReferenceTimingCommand, RowPath(nameof(CompareRow.CanTakeTiming)));
        var takeSeparator = new Separator { [!IsVisibleProperty] = new Binding(RowPath(nameof(CompareRow.HasTakeActions))) { FallbackValue = false } };
        takeSeparator.DataContext = vm;

        var pickCurrent = MakeItem(string.Empty, vm.PickSyncCurrentCommand, $"{nameof(vm.SelectedRow)}.{nameof(CompareRow.HasLeft)}", IconNames.LinkVariant);
        pickCurrent.Bind(HeaderedSelectingItemsControl.HeaderProperty, new Binding(nameof(vm.PickSyncCurrentHeader)));
        var pickReference = MakeItem(string.Empty, vm.PickSyncReferenceCommand, $"{nameof(vm.SelectedRow)}.{nameof(CompareRow.HasRight)}", IconNames.LinkVariant);
        pickReference.Bind(HeaderedSelectingItemsControl.HeaderProperty, new Binding(nameof(vm.PickSyncReferenceHeader)));
        var clear = MakeItem(string.Empty, vm.ClearSyncPointsCommand, nameof(vm.HasSyncPoints));
        clear.Bind(HeaderedSelectingItemsControl.HeaderProperty, new Binding(nameof(vm.ClearSyncPointsText)));

        return new MenuFlyout
        {
            Items =
            {
                take,
                takeText,
                takeTextKeepFormatting,
                takeTiming,
                takeSeparator,
                pickCurrent,
                pickReference,
                MakeItem(Se.Language.File.CompareSyncRemove, vm.RemoveSyncPointCommand, $"{nameof(vm.SelectedRow)}.{nameof(CompareRow.IsSyncPoint)}"),
                clear,
            },
        };
    }

    /// <summary>One row: the current card, the gutter with the action between them, the reference card.</summary>
    private static Control MakeRow(CompareViewModel vm)
    {
        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GutterWidth, GridUnitType.Pixel),
                new ColumnDefinition(GridLength.Star),
            },
        };

        grid.Add(MakeLeftCard(vm), 0);
        grid.Add(MakeGutter(vm), 0, 1);
        grid.Add(MakeRightCard(), 0, 2);

        return new Border
        {
            BorderBrush = EditorChrome.LineBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = grid,
        };
    }

    private static Control MakeLeftCard(CompareViewModel vm)
    {
        var editButton = new Button
        {
            Padding = new Thickness(6, 2),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Command = vm.BeginEditCommand,
            [!Button.CommandParameterProperty] = new Binding("."),
            [!IsVisibleProperty] = new Binding(nameof(CompareRow.CanEdit)),
        };
        editButton.Classes.Add(EditButtonClass);
        Attached.SetIcon(editButton, IconNames.Pencil);
        AutomationProperties.SetName(editButton, Se.Language.File.CompareEditLine);
        AddHint(editButton, Se.Language.File.CompareEditLine + " (F2)");

        var header = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
        };
        header.Add(MakeMeta(nameof(CompareRow.Left), nameof(CompareRow.LeftDurationDisplay), showEdited: true), 0);
        header.Add(editButton, 0, 1);

        var text = MakeTextHost(nameof(CompareRow.Left));
        text.Bind(IsVisibleProperty, new Binding(nameof(CompareRow.IsEditing)) { Converter = new FuncValueConverter<bool, bool>(v => !v) });

        var content = new StackPanel
        {
            Spacing = 2,
            Children = { header, text, MakeEditor(vm) },
        };

        return new Border
        {
            Padding = new Thickness(10, 5, 6, 7),
            BorderThickness = new Thickness(3, 0, 0, 0),
            [!Border.BackgroundProperty] = new Binding(nameof(CompareRow.LeftCardBrush)),
            [!Border.BorderBrushProperty] = new Binding(nameof(CompareRow.EditedBrush)),
            Child = new Panel
            {
                Children =
                {
                    MakeMissingMarker(nameof(CompareRow.IsMissingLeft)),
                    new Panel { Children = { content }, [!IsVisibleProperty] = new Binding(nameof(CompareRow.HasLeft)) },
                },
            },
        };
    }

    private static Control MakeRightCard()
    {
        var content = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                MakeMeta(nameof(CompareRow.Right), nameof(CompareRow.RightDurationDisplay), showEdited: false),
                MakeTextHost(nameof(CompareRow.Right)),
            },
            [!IsVisibleProperty] = new Binding(nameof(CompareRow.HasRight)),
        };

        return new Border
        {
            Padding = new Thickness(10, 5, 10, 7),
            [!Border.BackgroundProperty] = new Binding(nameof(CompareRow.RightCardBrush)),
            Child = new Panel { Children = { MakeMissingMarker(nameof(CompareRow.IsMissingRight)), content } },
        };
    }

    /// <summary>Where one side has no line, a thin line in the "only in one file" color marks the gap.</summary>
    private static Control MakeMissingMarker(string isVisiblePath)
    {
        return new Border
        {
            Height = 2,
            CornerRadius = new CornerRadius(1),
            Margin = new Thickness(0, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = CompareColors.OnlyInOneFileRow,
            [!IsVisibleProperty] = new Binding(isVisiblePath),
        };
    }

    /// <summary>
    /// "12   00:00:01,250 → 00:00:03,480   2.23s", with a differing number marked. Differing times
    /// are not filled - the reference shows how far off they are instead (#15622).
    /// </summary>
    private static readonly IBrush EditedTextBrush = EditorChrome.Themed(Color.Parse("#c8a9ff"), Color.Parse("#552396"));

    private static Control MakeMeta(string side, string durationPath, bool showEdited)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                MakeMetaCell($"{side}.{nameof(CompareItem.NumberDisplay)}", $"{side}.{nameof(CompareItem.NumberBackgroundBrush)}", FontWeight.SemiBold, 22),
                MakeMetaCell($"{side}.{nameof(CompareItem.StartTimeDisplay)}", null),
                new TextBlock { Text = "→", Foreground = EditorChrome.RowDetailBrush, FontSize = UiUtil.ScaledFontSize(11), VerticalAlignment = VerticalAlignment.Center },
                MakeMetaCell($"{side}.{nameof(CompareItem.EndTimeDisplay)}", null),
                new TextBlock
                {
                    Foreground = EditorChrome.RowDetailBrush,
                    FontSize = UiUtil.ScaledFontSize(11),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(4, 0, 0, 0),
                    [!TextBlock.TextProperty] = new Binding(durationPath),
                },
            },
        };

        if (!showEdited)
        {
            var delta = new TextBlock
            {
                Foreground = EditorChrome.RowDetailBrush,
                FontSize = UiUtil.ScaledFontSize(11),
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                [!TextBlock.TextProperty] = new Binding(nameof(CompareRow.TimingDeltaDisplay)),
                [!IsVisibleProperty] = new Binding(nameof(CompareRow.HasTimingDelta)),
            };
            AddHint(delta, Se.Language.File.CompareTimingDeltaHint);
            panel.Children.Add(delta);
        }

        // The half of a sync point that waits for its other half.
        panel.Children.Add(new Icon
        {
            Value = IconNames.LinkVariant,
            FontSize = UiUtil.ScaledFontSize(13),
            Foreground = EditedTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
            [!IsVisibleProperty] = new Binding(side == nameof(CompareRow.Left) ? nameof(CompareRow.IsLeftSyncPending) : nameof(CompareRow.IsRightSyncPending)),
        });

        if (showEdited)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "● " + Se.Language.File.CompareEdited,
                Foreground = EditedTextBrush,
                FontSize = UiUtil.ScaledFontSize(11),
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                [!IsVisibleProperty] = new Binding(nameof(CompareRow.IsEdited)),
            });
        }

        return panel;
    }

    private static Border MakeMetaCell(string textPath, string? backgroundPath, FontWeight? weight = null, double minWidth = 0)
    {
        var cell = new Border
        {
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(3, 0),
            MinWidth = minWidth,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Foreground = EditorChrome.RowDetailBrush,
                FontSize = UiUtil.ScaledFontSize(11),
                FontWeight = weight ?? FontWeight.Normal,
                [!TextBlock.TextProperty] = new Binding(textPath),
            },
        };

        if (backgroundPath != null)
        {
            cell.Bind(Border.BackgroundProperty, new Binding(backgroundPath));
        }

        return cell;
    }

    /// <summary>
    /// Hosts the item's diff-highlighted text panel. The panel is a control owned by the item, so
    /// a recycled row has to let go of the previous one before it can show the next.
    /// </summary>
    private static ContentControl MakeTextHost(string side)
    {
        var host = new ContentControl
        {
            FontSize = UiUtil.ScaledFontSize(14),
            Margin = new Thickness(3, 0, 0, 0),
        };

        host.DataContextChanged += (_, _) =>
        {
            host.Content = null;
            if (host.DataContext is CompareRow row)
            {
                var panel = side == nameof(CompareRow.Left) ? row.Left.TextPanel : row.Right.TextPanel;
                if (panel.Parent is ContentControl oldHost)
                {
                    oldHost.Content = null;
                }
                else if (panel.Parent is Panel oldParent)
                {
                    oldParent.Children.Remove(panel);
                }

                host.Content = panel;
            }
        };

        return host;
    }

    /// <summary>The inline editor for the current line: timing, text, and the two take-from-reference shortcuts.</summary>
    private static Control MakeEditor(CompareViewModel vm)
    {
        var start = new TimeCodeUpDown
        {
            [!TimeCodeUpDown.ValueProperty] = new Binding(nameof(CompareRow.EditStart)) { Mode = BindingMode.TwoWay },
        };
        AutomationProperties.SetName(start, Se.Language.General.Show);
        var end = new TimeCodeUpDown
        {
            [!TimeCodeUpDown.ValueProperty] = new Binding(nameof(CompareRow.EditEnd)) { Mode = BindingMode.TwoWay },
        };
        AutomationProperties.SetName(end, Se.Language.General.Hide);

        var times = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                MakeCaption(Se.Language.General.Show), start,
                MakeCaption(Se.Language.General.Hide), end,
            },
        };

        var textBox = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 56,
            FontSize = UiUtil.ScaledFontSize(14),
            [!TextBox.TextProperty] = new Binding(nameof(CompareRow.EditText)) { Mode = BindingMode.TwoWay },
        };
        AutomationProperties.SetName(textBox, Se.Language.General.Text);

        var buttonSave = UiUtil.MakeButton(Se.Language.General.Ok, vm.CommitEditCommand).WithIconLeft(IconNames.Check);
        buttonSave.Classes.Add("primary");
        buttonSave.Bind(Button.CommandParameterProperty, new Binding("."));
        var buttonCancel = UiUtil.MakeButton(Se.Language.General.Cancel, vm.CancelEditCommand);
        buttonCancel.Bind(Button.CommandParameterProperty, new Binding("."));
        var buttonTakeText = UiUtil.MakeButton(Se.Language.File.CompareTakeText, vm.TakeReferenceTextCommand).WithIconLeft(IconNames.ArrowLeft);
        buttonTakeText.Bind(Button.CommandParameterProperty, new Binding("."));
        buttonTakeText.Bind(IsVisibleProperty, new Binding(nameof(CompareRow.CanTakeFromPair)));
        var buttonTakeTextKeepFormatting = UiUtil.MakeButton(Se.Language.File.CompareTakeTextKeepFormatting, vm.TakeReferenceTextKeepFormattingCommand).WithIconLeft(IconNames.ArrowLeft);
        buttonTakeTextKeepFormatting.Bind(Button.CommandParameterProperty, new Binding("."));
        buttonTakeTextKeepFormatting.Bind(IsVisibleProperty, new Binding(nameof(CompareRow.CanTakeTextKeepFormatting)));
        var buttonTakeTiming = UiUtil.MakeButton(Se.Language.File.CompareTakeTiming, vm.TakeReferenceTimingCommand).WithIconLeft(IconNames.ArrowLeft);
        buttonTakeTiming.Bind(Button.CommandParameterProperty, new Binding("."));
        buttonTakeTiming.Bind(IsVisibleProperty, new Binding(nameof(CompareRow.CanTakeFromPair)));

        var hint = MakeCaption(Se.Language.File.CompareEditHint);
        hint.Margin = new Thickness(6, 0, 0, 0);

        // Wraps, so on a narrow card the shortcut hint goes to its own line instead of under the gutter.
        var buttons = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            ItemSpacing = 6,
            LineSpacing = 4,
            Children = { buttonSave, buttonCancel, buttonTakeText, buttonTakeTextKeepFormatting, buttonTakeTiming, hint },
        };

        var editor = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 4, 0, 2),
            Children = { times, textBox, buttons },
            [!IsVisibleProperty] = new Binding(nameof(CompareRow.IsEditing)),
        };

        // Straight into the text when the editor opens, caret at the end.
        editor.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && editor.IsVisible)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    textBox.Focus();
                    textBox.CaretIndex = textBox.Text?.Length ?? 0;
                });
            }
        };

        return editor;
    }

    /// <summary>The band between the cards, carrying the one action that fits the pair.</summary>
    private static Control MakeGutter(CompareViewModel vm)
    {
        var take = MakeGutterButton(vm.TakeReferenceCommand, IconNames.ArrowLeft, nameof(CompareRow.CanTakeReference));
        AutomationProperties.SetName(take, Se.Language.File.CompareTakeFromReference);
        if (Se.Settings.Appearance.ShowHints)
        {
            take.Bind(ToolTip.TipProperty, new Binding(nameof(CompareRow.TakeReferenceHint)));
        }

        var delete = MakeGutterButton(vm.DeleteCurrentLineCommand, IconNames.Trash, nameof(CompareRow.CanDeleteCurrent));
        AutomationProperties.SetName(delete, Se.Language.File.CompareDeleteFromCurrent);
        AddHint(delete, Se.Language.File.CompareDeleteFromCurrent);

        var syncPoint = new Icon
        {
            Value = IconNames.LinkVariant,
            FontSize = UiUtil.ScaledFontSize(14),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 4, 0, 0),
            [!IsVisibleProperty] = new Binding(nameof(CompareRow.IsSyncPoint)),
        };
        AutomationProperties.SetName(syncPoint, Se.Language.File.CompareSyncPoint);
        AddHint(syncPoint, Se.Language.File.CompareSyncPointHint);

        return new Border
        {
            [!Border.BackgroundProperty] = new Binding(nameof(CompareRow.GutterBrush)),
            Child = new Panel { Children = { syncPoint, take, delete } },
        };
    }

    private static Button MakeGutterButton(System.Windows.Input.ICommand command, string iconName, string isVisiblePath)
    {
        var button = new Button
        {
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Command = command,
            [!Button.CommandParameterProperty] = new Binding("."),
            [!IsVisibleProperty] = new Binding(isVisiblePath),
        };
        Attached.SetIcon(button, iconName);
        return button;
    }

    /// <summary>The sync points bar above the status text and the color legend, on the status color.</summary>
    private Control MakeStatusStrip(CompareViewModel vm)
    {
        return new Border
        {
            Background = EditorChrome.StatusBrush,
            BorderBrush = EditorChrome.LineBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 6),
            Child = new StackPanel
            {
                Spacing = 6,
                Children = { MakeSyncBar(vm), MakeStatusBar(vm) },
            },
        };
    }

    private Control MakeStatusBar(CompareViewModel vm)
    {
        var statusText = new TextBlock
        {
            FontSize = EditorChrome.FieldFontSize,
            Foreground = EditorChrome.DimTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.StatusText)),
        };

        var legend = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                MakeLegendSwatch(CompareColors.OnlyInOneFile, Se.Language.File.CompareOnlyInOneFile),
                MakeLegendSwatch(CompareColors.TextOrTimeDifference, Se.Language.File.CompareTextOrTimeDifference),
                MakeLegendSwatch(CompareColors.NumberDifference, Se.Language.File.CompareNumberDifference),
                MakeLegendSwatch(((ISolidColorBrush)CompareColors.Edited).Color, Se.Language.File.CompareEdited),
            },
        };

        return MakeTwoColumnBar(statusText, legend);
    }

    /// <summary>
    /// Sync points (#15394), shown while one is being picked or any exist: what to do next, Sync
    /// for the selected row, Cancel, and Clear. A row of its own, so the hint has the full width.
    /// </summary>
    private static Control MakeSyncBar(CompareViewModel vm)
    {
        var hint = new TextBlock
        {
            FontWeight = FontWeight.SemiBold,
            Foreground = EditedTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.SyncPointHint)),
            [!IsVisibleProperty] = new Binding(nameof(vm.HasSyncPointHint)),
        };

        var buttonApply = EditorChrome.MakeActionButton(IconNames.LinkVariant, UiUtil.RemoveAccessKey(Se.Language.File.CompareSyncApply), vm.ApplySyncCommand)
            .WithBindIsVisible(nameof(vm.HasSyncPointHint));
        buttonApply.Bind(Button.IsEnabledProperty, new Binding(nameof(vm.CanApplySync)));
        var buttonCancel = EditorChrome.MakeActionButton(IconNames.Close, UiUtil.RemoveAccessKey(Se.Language.General.Cancel), vm.CancelSyncPickCommand)
            .WithBindIsVisible(nameof(vm.HasSyncPointHint));
        AddHint(buttonCancel, Se.Language.General.Cancel + " (Esc)");
        var buttonClear = UiUtil.MakeButton(string.Empty, vm.ClearSyncPointsCommand)
            .WithIconLeftBindText(IconNames.Close, nameof(vm.ClearSyncPointsText))
            .WithBindIsVisible(nameof(vm.HasSyncPoints));
        buttonClear.Classes.Add("tool");
        buttonClear.Height = 30;
        buttonClear.Padding = new Thickness(10, 0);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { buttonApply, buttonCancel, buttonClear },
        };

        var bar = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
            ColumnSpacing = 12,
            [!IsVisibleProperty] = new Binding(nameof(vm.HasSyncBar)),
        };
        var message = new TextBlock
        {
            FontSize = EditorChrome.FieldFontSize,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.SyncPointMessage)),
            [!IsVisibleProperty] = new Binding(nameof(vm.HasSyncPointMessage)),
        };

        bar.Add(new Panel { Children = { hint, message } }, 0);
        bar.Add(buttons, 0, 1);
        return bar;
    }

    private Control MakeBottomBar(CompareViewModel vm)
    {
        // Pending changes: how many, the latest one, and a way back.
        var badge = new Border
        {
            Background = CompareColors.Edited,
            CornerRadius = new CornerRadius(10),
            MinWidth = 20,
            Padding = new Thickness(6, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Foreground = Brushes.White,
                FontWeight = FontWeight.Bold,
                FontSize = UiUtil.ScaledFontSize(11),
                HorizontalAlignment = HorizontalAlignment.Center,
                [!TextBlock.TextProperty] = new Binding(nameof(vm.PendingChangeCount)),
            },
        };
        var pendingText = new TextBlock
        {
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.PendingChangesText)),
        };
        var lastChange = new TextBlock
        {
            Foreground = EditorChrome.DimTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 360,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.LastChangeText)),
        };
        var buttonUndo = EditorChrome.MakeActionButton(IconNames.Undo, UiUtil.RemoveAccessKey(Se.Language.General.Undo), vm.UndoCommand);
        AddHint(buttonUndo, Se.Language.General.Undo + " (Ctrl+Z)");

        var tray = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { badge, pendingText, lastChange, buttonUndo },
            [!IsVisibleProperty] = new Binding(nameof(vm.HasPendingChanges)),
        };

        // Bound like before: with only one side loaded the lists are never padded to equal length,
        // and Export indexes the right-hand list by the left-hand count.
        var buttonExport = UiUtil.MakeButton(Se.Language.General.Export, vm.ExportCommand)
            .WithIconLeft(IconNames.Export)
            .WithBindIsVisible(nameof(vm.IsExportVisible));
        var buttonCancel = UiUtil.MakeButtonCancel(vm.CancelCommand);
        var buttonOk = UiUtil.MakeButtonOk(vm.OkCommand).WithBindContent(nameof(vm.OkButtonText));
        buttonOk.Classes.Add("primary");

        return EditorChrome.MakeButtonBar(tray, buttonExport, buttonCancel, buttonOk);
    }

    private void HookScrollViewer()
    {
        _scrollViewer = _vm.RowsView?.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        if (_scrollViewer == null)
        {
            return;
        }

        _scrollViewer.ScrollChanged += (_, _) =>
        {
            UpdateRulerViewport();
            _scrollAnchor = _vm.GetScrollAnchor();
        };
        _scrollViewer.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.ExtentProperty || e.Property == ScrollViewer.ViewportProperty)
            {
                UpdateRulerViewport();
            }
        };
        _ruler.SetRows(_vm.Rows);
        UpdateRulerViewport();
    }

    private void UpdateRulerViewport()
    {
        if (_scrollViewer == null || _scrollViewer.Extent.Height <= 0)
        {
            return;
        }

        var extent = _scrollViewer.Extent.Height;
        _ruler.SetViewport(_scrollViewer.Offset.Y / extent, _scrollViewer.Viewport.Height / extent);
    }

    private void ScrollToFraction(double fraction)
    {
        if (_scrollViewer == null)
        {
            return;
        }

        var extent = _scrollViewer.Extent.Height;
        var viewport = _scrollViewer.Viewport.Height;
        var y = Math.Clamp(fraction * extent - viewport / 2, 0, Math.Max(0, extent - viewport));
        _scrollViewer.Offset = new Vector(_scrollViewer.Offset.X, y);
    }

    /// <summary>Takes a dropped subtitle file: a header takes it for its own side, the list for the side it was dropped on.</summary>
    private Border MakeDropHost(Control child, EventHandler<DragEventArgs>? onDrop)
    {
        var host = new Border
        {
            Background = Brushes.Transparent,
            Child = child,
        };
        DragDrop.SetAllowDrop(host, true);
        host.AddHandler(DragDrop.DragOverEvent, _vm.FileGridOnDragOver, RoutingStrategies.Bubble);
        host.AddHandler(DragDrop.DropEvent, (object? sender, DragEventArgs e) =>
        {
            if (onDrop != null)
            {
                onDrop(sender, e);
            }
            else if (e.GetPosition(host).X < host.Bounds.Width / 2)
            {
                _vm.FileGridOnDropLeft(sender, e);
            }
            else
            {
                _vm.FileGridOnDropRight(sender, e);
            }
        }, RoutingStrategies.Bubble);
        return host;
    }

    /// <summary>Left group and right group in one row, so a wide left group cannot overlap the buttons.</summary>
    private static Grid MakeTwoColumnBar(Control left, Control right)
    {
        var bar = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
        };

        bar.Add(left, 0);
        bar.Add(right, 0, 1);

        return bar;
    }

    private static ContentControl MakeIcon(string iconName, double opacity = 0.75)
    {
        var icon = new ContentControl
        {
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = opacity,
        };

        Attached.SetIcon(icon, iconName);

        return icon;
    }

    private static TextBlock MakeCaption(string text)
    {
        return new TextBlock
        {
            Text = text,
            Foreground = EditorChrome.RowDetailBrush,
            FontSize = UiUtil.ScaledFontSize(12),
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    private static void AddHint(Control control, string hint)
    {
        if (Se.Settings.Appearance.ShowHints)
        {
            UiUtil.AttachHoverTooltip(control, hint);
        }
    }

    private static Control MakeLegendSwatch(Color color, string label)
    {
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 0, 0),
            Children =
            {
                new Border
                {
                    Width = 12,
                    Height = 12,
                    CornerRadius = new CornerRadius(3),
                    Background = new SolidColorBrush(color),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0x60, 0x60, 0x60)),
                    BorderThickness = new Thickness(1),
                    VerticalAlignment = VerticalAlignment.Center,
                },
                new TextBlock
                {
                    Text = label,
                    Foreground = EditorChrome.DimTextBrush,
                    FontSize = UiUtil.ScaledFontSize(12),
                    VerticalAlignment = VerticalAlignment.Center,
                },
            },
        };
    }
}
