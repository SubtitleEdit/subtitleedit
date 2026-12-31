using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Platform.Progress;
using Nikse.SubtitleEdit.Logic.ValueConverters;
using System;
using MenuItem = Avalonia.Controls.MenuItem;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

/// <summary>
/// Options on top, then the waveform, the found words next to the video with the choices for the
/// selected word below it, and progress and buttons at the bottom.
/// </summary>
public class RemoveSwearWordsWindow : Window
{
    private const string SegmentClass = "segment";

    // Red for what goes, amber for the one being looked at - as in the other waveforms.
    private static readonly Color WordTint = Color.FromArgb(150, 200, 70, 80);
    private static readonly Color CurrentTint = Color.FromArgb(210, 230, 160, 40);

    /// <summary>The swear word inside its sentence.</summary>
    private static readonly IBrush SwearWordBrush = EditorChrome.Themed(Color.FromRgb(0xFF, 0x8A, 0x80), Color.FromRgb(0xC0, 0x2B, 0x37));

    public RemoveSwearWordsWindow(RemoveSwearWordsViewModel vm)
    {
        UiUtil.InitializeWindow(this, GetType().Name);
        Closing += delegate { UiUtil.SaveWindowPosition(this); };
        Loaded += delegate { UiUtil.RestoreWindowPosition(this); };
        Title = UiUtil.MakeWindowTitle(Se.Language.Video.RemoveSwearWords.Title);
        CanResize = true;
        Width = 1180;
        Height = 780;
        MinWidth = 960;
        MinHeight = 640;
        EditorChrome.ApplyWindow(this, EditorWindowStyles.Dialog);
        AddStyles(Styles);
        vm.Window = this;
        DataContext = vm;

        var middle = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(new GridLength(2, GridUnitType.Star)) { MinHeight = 120 },
                new RowDefinition(new GridLength(5, GridUnitType.Star)) { MinHeight = 300 },
            },
        };
        middle.Add(BuildWaveform(vm), 0, 0);
        middle.Add(BuildWordsAndVideo(vm), 1, 0);

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto") };
        grid.Add(BuildOptions(vm), 0, 0);
        grid.Add(EditorChrome.MakePanel(middle), 1, 0);
        grid.Add(BuildProgressStrip(this, vm), 2, 0);
        grid.Add(BuildButtonBar(vm), 3, 0);
        Content = grid;

        // On the way down, so Space plays wherever the focus is; the rest waits for its turn, so
        // Escape closes an open drop-down before it closes the window.
        AddHandler(KeyDownEvent, (_, e) => vm.OnSpaceKeyDown(e), RoutingStrategies.Tunnel);
        KeyDown += (_, e) => vm.OnKeyDown(e);
        Loaded += (_, _) => vm.OnLoaded();
        Closing += (_, _) => vm.Dispose();
    }

    private static void AddStyles(Styles styles)
    {
        styles.Add(new Style(x => x.OfType<Grid>().Class("switch-row").Class(":disabled"))
        {
            Setters = { new Setter(OpacityProperty, 0.5) },
        });

        // Radio buttons as one row of joined buttons.
        styles.Add(new Style(x => x.OfType<RadioButton>().Class(SegmentClass))
        {
            Setters =
            {
                new Setter(BackgroundProperty, Brushes.Transparent),
                new Setter(ForegroundProperty, EditorChrome.DimTextBrush),
                new Setter(TemplateProperty, new FuncControlTemplate<RadioButton>((button, _) => new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(12, 5),
                    [!Border.BackgroundProperty] = button[!BackgroundProperty],
                    Child = new ContentPresenter
                    {
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        [!ContentPresenter.ContentProperty] = button[!ContentProperty],
                        [!ContentPresenter.ForegroundProperty] = button[!ForegroundProperty],
                    },
                })),
            },
        });
        styles.Add(new Style(x => x.OfType<RadioButton>().Class(SegmentClass).Class(":pointerover"))
        {
            Setters = { new Setter(BackgroundProperty, EditorChrome.HoverBrush) },
        });
        styles.Add(new Style(x => x.OfType<RadioButton>().Class(SegmentClass).Class(":checked"))
        {
            Setters =
            {
                new Setter(BackgroundProperty, EditorChrome.AccentFillBrush),
                new Setter(ForegroundProperty, EditorChrome.OnAccentBrush),
            },
        });
    }

    private static Control BuildOptions(RemoveSwearWordsViewModel vm)
    {
        var l = Se.Language.Video.RemoveSwearWords;

        var comboLanguage = MakeCombo(vm, nameof(vm.Languages), nameof(vm.SelectedLanguage), l.SpokenLanguage, 170);
        var buttonWordList = EditorChrome.MakeTextToolButton(IconNames.Pencil, l.WordListDotDotDot, vm.EditWordListCommand);
        buttonWordList.BindIsEnabled(vm, nameof(vm.IsIdle));

        var comboAudioTrack = MakeCombo(vm, nameof(vm.AudioTracks), nameof(vm.SelectedAudioTrack), l.AudioTrack, 260);
        var groupAudioTrack = Group(Label(l.AudioTrack), comboAudioTrack);
        groupAudioTrack.Bind(IsVisibleProperty, new Binding(nameof(vm.HasSeveralAudioTracks)) { Source = vm });

        var startEarlier = UiUtil.MakeNumericUpDownInt(0, 500, 60, 64, vm, nameof(vm.StartEarlierMilliseconds));
        startEarlier.Classes.Add("field");
        AutomationProperties.SetName(startEarlier, l.StartEarlier);

        var switchMild = SwitchRow(vm, nameof(vm.IncludeMildWords), l.IncludeMildWords);
        var switchIsolate = SwitchRow(vm, nameof(vm.IsolateSpeech), l.IsolateSpeech);
        var switchBackground = SwitchRow(vm, nameof(vm.KeepBackground), l.KeepBackground);

        if (Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(comboLanguage, l.SpokenLanguageHint);
            ToolTip.SetTip(startEarlier, l.StartEarlierHint);
            ToolTip.SetTip(switchMild, l.IncludeMildWordsHint);
            ToolTip.SetTip(switchIsolate, l.IsolateSpeechHint);
            ToolTip.SetTip(switchBackground, l.KeepBackgroundHint);
        }

        return new Border
        {
            Background = EditorChrome.PanelBrush,
            BorderBrush = EditorChrome.LineBrush,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 6),
            Child = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    Group(Label(l.SpokenLanguage), comboLanguage, buttonWordList),
                    groupAudioTrack,
                    Group(switchMild),
                    Group(switchIsolate),
                    Group(switchBackground),
                    Group(Label(l.StartEarlier), startEarlier),
                },
            },
        };
    }

    private static Control BuildWaveform(RemoveSwearWordsViewModel vm)
    {
        var l = Se.Language.Video.RemoveSwearWords;
        var visualizer = new AudioVisualizer
        {
            IsReadOnly = false,
            DrawGridLines = true,
            ShowParagraphFooter = false,
            WaveformGridColor = Se.Settings.Waveform.WaveformGridColor.FromHexToColor(),
            ParagraphBackground = WordTint,
            ParagraphSelectedBackground = CurrentTint,
            MinGapSeconds = 0,
        };
        vm.AudioVisualizer = visualizer;
        visualizer.OnDragStarted += (_, e) => vm.OnWaveformDragStarted(e.Paragraph);
        visualizer.OnDragEnded += (_, _) => vm.OnWaveformDragEnded();
        visualizer.PropertyChanged += (_, e) =>
        {
            if (e.Property == AudioVisualizer.StartPositionSecondsProperty ||
                e.Property == AudioVisualizer.ZoomFactorProperty ||
                e.Property == BoundsProperty)
            {
                vm.ReloadWaveform();
            }
        };

        // Filled before it opens - macOS shows an empty box otherwise.
        var menuAdd = new MenuItem { Header = l.AddMarkedAsWord, Command = vm.AddMarkedCommand };
        var menuPlay = new MenuItem { Header = l.PlayOriginal, Command = vm.PlayOriginalCommand };
        var flyout = new MenuFlyout();
        flyout.Items.Add(menuAdd);
        flyout.Items.Add(menuPlay);
        visualizer.MenuFlyout = flyout;
        visualizer.FlyoutMenuOpening += (_, e) =>
        {
            menuAdd.IsEnabled = visualizer.NewSelectionParagraph != null;
            menuPlay.IsEnabled = vm.SelectItemAt(e.PositionInSeconds) != null;
        };
        if (Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(menuAdd, l.AddMarkedAsWordHint);
        }

        // A plain frame: no rounded, clipping border around a waveform.
        return new Border
        {
            Margin = new Thickness(14, 12, 14, 0),
            BorderBrush = EditorChrome.LineBrush,
            BorderThickness = new Thickness(1),
            Background = Brushes.Black,
            Child = visualizer,
        };
    }

    private static Control BuildWordsAndVideo(RemoveSwearWordsViewModel vm)
    {
        vm.VideoPlayer = InitVideoPlayer.MakeVideoPlayer();
        vm.VideoPlayer.FullScreenIsVisible = false;

        var left = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 10 };
        left.Add(BuildWords(vm), 0, 0);
        left.Add(BuildSelectedWord(vm), 1, 0);

        // A plain frame: the native video surface on macOS disappears under a rounded, clipping one.
        var right = EditorChrome.MakeVideoFrame(vm.VideoPlayer);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,Auto,2*"), ColumnSpacing = 5, Margin = new Thickness(14, 12) };
        grid.ColumnDefinitions[0].MinWidth = 560;
        grid.ColumnDefinitions[2].MinWidth = 260;
        grid.Add(left, 0, 0);
        grid.Add(new GridSplitter { Width = 4, ResizeDirection = GridResizeDirection.Columns, Background = Brushes.Transparent }, 0, 1);
        grid.Add(right, 0, 2);
        return grid;
    }

    private static Control BuildWords(RemoveSwearWordsViewModel vm)
    {
        var l = Se.Language.Video.RemoveSwearWords;

        var badge = EditorChrome.MakeCountBadge(new Binding(nameof(vm.SelectionText)) { Source = vm }, EditorChrome.StrongTextBrush, EditorChrome.AccentSoftBrush);
        badge.Bind(IsVisibleProperty, new Binding(nameof(vm.HasItems)) { Source = vm });
        var title = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Children = { EditorChrome.MakeSectionHeader(l.Found), badge },
        };
        var forAll = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children =
            {
                Label(l.ForAll),
                MakeForAllButton(vm, l.Mute, SwearWordAction.Mute),
                MakeForAllButton(vm, l.Beep, SwearWordAction.Beep),
                MakeForAllButton(vm, l.ReplaceWithClonedVoice, SwearWordAction.Replace),
                EditorChrome.MakeToolbarSeparator(),
                EditorChrome.MakeSelectAllButton(vm.SelectAllCommand),
                EditorChrome.MakeSelectNoneButton(vm.SelectNoneCommand),
            },
        };
        forAll.Bind(IsVisibleProperty, new Binding(nameof(vm.HasItems)) { Source = vm });

        var tableView = TableViewExtras.MakeTableView(alwaysSelected: false, multiSelect: false);
        tableView.Width = double.NaN;
        tableView.Height = double.NaN;
        tableView.DataContext = vm;
        tableView.ItemsSource = vm.Items;
        tableView.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(vm.SelectedItem)) { Source = vm, Mode = BindingMode.TwoWay });
        AutomationProperties.SetName(tableView, l.Found);
        tableView.AcceptOnRowDoubleTap(vm.PlayOriginalCommand);
        vm.ScrollIntoView = item => tableView.ScrollIntoView(item);

        tableView.Columns.Add(new SeTableViewColumn
        {
            Header = string.Empty,
            CellTheme = UiUtil.TableViewNoPaddingCellTheme,
            HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
            CellTemplate = TableViewExtras.MakeCheckBoxCellTemplate<SwearWordItem>(nameof(SwearWordItem.IsSelected), nameof(SwearWordItem.Word)),
            Width = new GridLength(44),
        });
        tableView.Columns.Add(MakeColumn(Se.Language.General.Show, nameof(SwearWordItem.StartTime), new GridLength(110), () => new TextBlock
        {
            FontFeatures = new FontFeatureCollection { FontFeature.Parse("tnum") },
            [!TextBlock.TextProperty] = new Binding(nameof(SwearWordItem.StartTime)) { Converter = new TimeSpanToDisplayFullConverter() },
        }));
        tableView.Columns.Add(MakeColumn(l.Said, nameof(SwearWordItem.Word), new GridLength(130), () => new TextBlock
        {
            FontWeight = FontWeight.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            [!TextBlock.TextProperty] = new Binding(nameof(SwearWordItem.Word)),
        }));
        tableView.Columns.Add(MakeColumn(l.Sentence, nameof(SwearWordItem.SentenceBefore), new GridLength(1, GridUnitType.Star), () =>
        {
            var sentence = MakeSentence();
            sentence.TextTrimming = TextTrimming.CharacterEllipsis;
            return sentence;
        }));
        tableView.Columns.Add(MakeColumn(l.Action, nameof(SwearWordItem.ActionText), new GridLength(130), () => new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(9, 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            [!Border.BackgroundProperty] = new Binding(nameof(SwearWordItem.ActionBackground)),
            Child = new TextBlock
            {
                FontSize = EditorChrome.ScaledFont(12),
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                [!TextBlock.TextProperty] = new Binding(nameof(SwearWordItem.ActionText)),
                [!TextBlock.ForegroundProperty] = new Binding(nameof(SwearWordItem.ActionBrush)),
            },
        }));

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8 };
        grid.Add(EditorChrome.MakeHeaderRow(title, forAll), 0, 0);
        grid.Add(EditorChrome.MakeListFrame(tableView, overlay: BuildEmptyState(vm)), 1, 0);
        return grid;
    }

    private static Control BuildEmptyState(RemoveSwearWordsViewModel vm)
    {
        var icon = new Optris.Icons.Avalonia.Icon
        {
            Value = "mdi-account-voice",
            FontSize = 34,
            Foreground = EditorChrome.FaintTextBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var title = new TextBlock
        {
            FontSize = EditorChrome.ScaledFont(15),
            FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.EmptyTitle)) { Source = vm },
        };
        var hint = new TextBlock
        {
            Foreground = EditorChrome.DimTextBrush,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            MaxWidth = 340,
            [!TextBlock.TextProperty] = new Binding(nameof(vm.EmptyHint)) { Source = vm },
        };
        return new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(20, 40, 20, 20),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Children = { icon, title, hint },
            [!IsVisibleProperty] = new Binding("!" + nameof(vm.HasItems)) { Source = vm },
        };
    }

    private static Control BuildSelectedWord(RemoveSwearWordsViewModel vm)
    {
        var l = Se.Language.Video.RemoveSwearWords;

        var sentence = MakeSentence();
        sentence.TextTrimming = TextTrimming.CharacterEllipsis;
        sentence.FontSize = EditorChrome.ScaledFont(14);
        sentence.VerticalAlignment = VerticalAlignment.Center;

        var actions = new Border
        {
            Background = EditorChrome.FieldBrush,
            BorderBrush = EditorChrome.FieldBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(2),
            Child = new UniformGrid
            {
                Rows = 1,
                Children =
                {
                    MakeSegment(l.Mute, nameof(SwearWordItem.IsMute)),
                    MakeSegment(l.Beep, nameof(SwearWordItem.IsBeep)),
                    MakeSegment(l.ReplaceWithClonedVoice, nameof(SwearWordItem.IsReplace), l.ReplaceWithClonedVoiceHint),
                },
            },
        };

        actions.MinWidth = 260;

        var replacement = EditorChrome.MakeTextField(nameof(SwearWordItem.Replacement), l.Replacement);
        replacement.PlaceholderText = l.ReplacementHint;
        replacement.HorizontalAlignment = HorizontalAlignment.Stretch;
        replacement.VerticalAlignment = VerticalAlignment.Center;
        replacement.Bind(IsVisibleProperty, new Binding(nameof(SwearWordItem.IsReplace)));

        var comboEngine = MakeCombo(vm, nameof(vm.VoiceEngines), nameof(vm.SelectedVoiceEngine), l.ClonedVoice, 210);
        var switchSentence = SwitchRow(vm, nameof(vm.SpeakWholeSentence), l.SpeakWholeSentence);

        var buttonOriginal = EditorChrome.MakeActionButton(IconNames.Play, l.PlayOriginal, vm.PlayOriginalCommand);
        var buttonResult = EditorChrome.MakeActionButton(IconNames.PlayCircle, l.PlayResult, vm.PlayResultCommand);
        buttonResult.BindIsEnabled(vm, nameof(vm.IsIdle));
        if (Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(switchSentence, l.SpeakWholeSentenceHint);
            ToolTip.SetTip(buttonOriginal, $"{l.PlayOriginal} (Shift+F5)");
            ToolTip.SetTip(buttonResult, $"{l.PlayResultHint} (F5)");
        }

        // What it is, what to do with it, and - only for a replacement - how it is said.
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 6 };
        top.Add(sentence, 0, 0);
        top.Add(buttonOriginal, 0, 1);
        top.Add(buttonResult, 0, 2);

        var choice = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 10 };
        choice.Add(actions, 0, 0);
        choice.Add(replacement, 0, 1);

        var voice = new WrapPanel
        {
            Children = { Group(Label(l.ClonedVoice), comboEngine), Group(switchSentence) },
            [!IsVisibleProperty] = new Binding(nameof(SwearWordItem.IsReplace)),
        };

        return new Border
        {
            Background = EditorChrome.StatusBrush,
            BorderBrush = EditorChrome.LineBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 10),
            Child = new StackPanel
            {
                Spacing = 8,
                Children = { top, choice, voice },
                [!DataContextProperty] = new Binding(nameof(vm.SelectedItem)) { Source = vm },
            },
            [!IsVisibleProperty] = new Binding(nameof(vm.HasSelectedItem)) { Source = vm },
        };
    }

    private static RadioButton MakeSegment(string text, string property, string? hint = null)
    {
        var button = new RadioButton
        {
            Content = text,
            Classes = { SegmentClass },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.Hand),
            FontSize = EditorChrome.FieldFontSize,
            [!ToggleButton.IsCheckedProperty] = new Binding(property) { Mode = BindingMode.TwoWay },
        };
        if (hint != null && Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(button, hint);
        }

        return button;
    }

    private static Button MakeForAllButton(RemoveSwearWordsViewModel vm, string text, SwearWordAction action)
    {
        var button = new Button
        {
            Content = text,
            Command = vm.SetAllActionsCommand,
            CommandParameter = action,
            VerticalContentAlignment = VerticalAlignment.Center,
        }.AsFlatAction();
        AutomationProperties.SetName(button, $"{Se.Language.Video.RemoveSwearWords.ForAll} {text}");
        return button;
    }

    /// <summary>The sentence of the row it is in, with the swear word standing out.</summary>
    private static TextBlock MakeSentence()
    {
        var textBlock = new TextBlock();
        textBlock.DataContextChanged += (_, _) =>
        {
            var inlines = new InlineCollection();
            if (textBlock.DataContext is SwearWordItem item)
            {
                inlines.Add(new Run(item.SentenceBefore));
                inlines.Add(new Run(item.Word) { Foreground = SwearWordBrush, FontWeight = FontWeight.SemiBold });
                inlines.Add(new Run(item.SentenceAfter));
            }

            textBlock.Inlines = inlines;
        };
        return textBlock;
    }

    private static SeTableViewColumn MakeColumn(string header, string nameProperty, GridLength width, Func<Control> makeCell) => new()
    {
        Header = header,
        CellTheme = UiUtil.TableViewCellTheme,
        HeaderTheme = UiUtil.TableViewColumnHeaderTheme,
        NameBinding = new Binding(nameProperty),
        CellTemplate = new FuncDataTemplate<SwearWordItem>((_, _) =>
        {
            // Centred, as the check box makes the rows taller than a line of text.
            var cell = makeCell();
            cell.VerticalAlignment = VerticalAlignment.Center;
            return cell;
        }),
        Width = width,
    };

    internal static ComboBox MakeCombo(RemoveSwearWordsViewModel vm, string items, string selected, string name, double width)
    {
        var combo = new ComboBox
        {
            Width = width,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            [!ItemsControl.ItemsSourceProperty] = new Binding(items) { Source = vm },
            [!SelectingItemsControl.SelectedItemProperty] = new Binding(selected) { Source = vm, Mode = BindingMode.TwoWay },
        }.BindIsEnabled(vm, nameof(vm.IsIdle));
        AutomationProperties.SetName(combo, name);
        return combo;
    }

    internal static Grid SwitchRow(RemoveSwearWordsViewModel vm, string property, string text)
    {
        var toggle = EditorChrome.MakeSwitch(property, text, vm);
        var row = EditorChrome.MakeSwitchRow(toggle, text);
        row.Classes.Add("switch-row");
        row.Bind(IsEnabledProperty, new Binding(nameof(vm.IsIdle)) { Source = vm });
        return row;
    }

    private static TextBlock Label(string text) => EditorChrome.MakeDimLabel(text, new Thickness(0));

    private static StackPanel Group(params Control[] controls)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(0, 4, 16, 4),
            VerticalAlignment = VerticalAlignment.Center,
        };
        panel.Children.AddRange(controls);
        return panel;
    }

    private static Control BuildButtonBar(RemoveSwearWordsViewModel vm)
    {
        var l = Se.Language.Video.RemoveSwearWords;
        var buttonFind = UiUtil.MakeButton(l.FindSwearWords, vm.FindSwearWordsCommand).WithIconLeft("fa-solid fa-wand-magic-sparkles").BindIsEnabled(vm, nameof(vm.IsIdle));
        var buttonSave = UiUtil.MakeButton(l.SaveVideoDotDotDot, vm.SaveVideoCommand);
        buttonSave.Bind(IsEnabledProperty, new MultiBinding
        {
            Converter = Avalonia.Data.Converters.BoolConverters.And,
            Bindings = { new Binding(nameof(vm.IsIdle)) { Source = vm }, new Binding(nameof(vm.HasSelection)) { Source = vm } },
        });
        var updateText = UiUtil.MakeCheckBox(l.UpdateSubtitleText, vm, nameof(vm.UpdateSubtitleText)).BindIsEnabled(vm, nameof(vm.IsIdle));
        updateText.Bind(IsVisibleProperty, new Binding(nameof(vm.HasLoadedSubtitle)) { Source = vm });
        if (Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(updateText, l.UpdateSubtitleTextHint);
        }

        var buttonOk = UiUtil.MakeButtonOk(vm.OkCommand);
        buttonOk.Bind(IsVisibleProperty, new Binding(nameof(vm.UpdateSubtitleText)) { Source = vm });
        buttonOk.Bind(IsEnabledProperty, new MultiBinding
        {
            Converter = Avalonia.Data.Converters.BoolConverters.And,
            Bindings = { new Binding(nameof(vm.IsIdle)) { Source = vm }, new Binding(nameof(vm.HasSelectedWords)) { Source = vm } },
        });
        var buttonCancel = UiUtil.MakeButtonCancel(vm.CancelCommand);

        // The accent marks the next step: find the words, then save.
        void UpdateAccent()
        {
            buttonFind.Classes.Set("primary", !vm.HasItems);
            buttonSave.Classes.Set("primary", vm.HasItems && !vm.UpdateSubtitleText);
            buttonOk.Classes.Set("primary", vm.HasItems && vm.UpdateSubtitleText);
        }

        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(vm.HasItems) or nameof(vm.UpdateSubtitleText))
            {
                UpdateAccent();
            }
        };
        UpdateAccent();

        var status = EditorChrome.MakeStatusText(nameof(vm.StatusText), vm);
        status.Bind(IsVisibleProperty, new Binding(nameof(vm.IsIdle)) { Source = vm });
        return EditorChrome.MakeButtonBar(status, updateText, buttonFind, buttonCancel, buttonSave, buttonOk);
    }

    internal static Control BuildProgressStrip(Window window, RemoveSwearWordsViewModel vm)
    {
        var progress = UiUtil.MakeProgressBar(6);
        progress.Bind(RangeBase.ValueProperty, new Binding(nameof(vm.ProgressValue)) { Source = vm });
        progress.Bind(ProgressBar.IsIndeterminateProperty, new Binding(nameof(vm.IsProgressIndeterminate)) { Source = vm });
        progress.WithPlatformProgress(window, nameof(vm.IsBusy));

        var strip = EditorChrome.MakeProgressStrip(progress, nameof(vm.ProgressText), nameof(vm.IsBusy));
        strip.DataContext = vm;
        return strip;
    }
}
