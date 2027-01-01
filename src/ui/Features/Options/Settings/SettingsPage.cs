using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Controls;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Help.CheckForUpdates;
using Nikse.SubtitleEdit.Features.Main.MainHelpers;
using Nikse.SubtitleEdit.Features.Shared.PickLanguage;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Plugins;
using Nikse.SubtitleEdit.Logic.ValueConverters;
using Optris.Icons.Avalonia;
using System;
using System.Collections.Generic;
using System.Linq;
using Nikse.SubtitleEdit.Features.Main.Layout;

namespace Nikse.SubtitleEdit.Features.Options.Settings;

public class SettingsPage : UserControl
{
    private const double SidePanelMinWidth = 210;
    private const double SidePanelMaxWidth = 280;
    private const string StretchInGroupClass = "stretch-in-group";

    private readonly TextBox _searchBox;
    private readonly StackPanel _contentPanel;
    private readonly SettingsViewModel _vm;
    private readonly Dictionary<SettingsSection, Button> _menuButtons = new();
    private readonly Border _sidePanel;
    private readonly Border _contentBorder;
    private readonly Border _buttonBar;

    // The app theme the chrome brushes and the sections were built for. Attaching the page to
    // its window also raises ActualThemeVariantChanged (the default variant resolves to the
    // window's), which must not rebuild everything a second time on every open.
    private string? _appliedFilter;
    private ThemeVariant? _builtThemeVariant = Application.Current?.ActualThemeVariant;

    public SettingsPage(SettingsViewModel vm)
    {
        _vm = vm;
        _vm.Sections = CreateSections();
        _vm.SelectedSection ??= _vm.Sections.FirstOrDefault(section => section.Id == vm.InitialSectionId)
            ?? _vm.Sections.FirstOrDefault();

        _searchBox = new TextBox
        {
            Text = vm.InitialSearchText,
            PlaceholderText = Se.Language.Options.Settings.SearchSettingsDotDotDot,
            Margin = new Thickness(10, 12, 10, 8),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            // The placeholder text is not exposed as the UIA Name, so screen readers announce a
            // bare "edit" without this (#12087).
            [AutomationProperties.NameProperty] = Se.Language.Options.Settings.SearchSettingsDotDotDot,
        }.WithSearchAndClearIcons();
        _searchBox.Classes.Add("text");

        _contentPanel = new StackPanel
        {
            Orientation = Orientation.Vertical,
        };

        var scrollViewer = new ScrollViewer
        {
            Content = _contentPanel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        _vm.ScrollView = scrollViewer;
        _contentBorder = EditorChrome.MakePanel(scrollViewer);

        // One menu item per section - built from the sections so title, icon and color always
        // match the section headers in the scroll view (and the Windows-only sections follow).
        var menu = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 2,
            Margin = new Thickness(8, 0, 8, 10),
        };
        foreach (var section in _vm.Sections)
        {
            var menuItem = MakeMenuItem(section, vm.ScrollToSectionCommand);
            _menuButtons[section] = menuItem;
            menu.Children.Add(menuItem);
        }

        // Side panel: the search box on top, the categories below (they scroll on a short screen)
        var menuScrollViewer = new ScrollViewer
        {
            Content = menu,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        var sideGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
        };
        sideGrid.Add(_searchBox, 0, 0);
        sideGrid.Add(menuScrollViewer, 1, 0);
        _sidePanel = new Border
        {
            Child = sideGrid,
            MinWidth = SidePanelMinWidth,
            MaxWidth = SidePanelMaxWidth,
            BorderThickness = new Thickness(0, 0, 1, 0),
        };

        var grid = new Grid
        {
            RowDefinitions = new RowDefinitions("*,Auto"),
            ColumnDefinitions = new ColumnDefinitions("Auto,*")
        };

        // The side panel (with the search box) first, so it is first in the tab order
        grid.Add(_sidePanel, 0, 0);
        grid.Add(_contentBorder, 0, 1);

        var buttonReset = new SeSplitButton
        {
            Content = Se.Language.General.Reset,
            Command = vm.ResetAllSettingsCommand,
            Flyout = new MenuFlyout
            {
                Items =
                {
                    new Avalonia.Controls.MenuItem
                    {
                        Header = Se.Language.General.ImportDotDotDot,
                        Command = vm.ImportSettingsCommand,
                    },
                    new Avalonia.Controls.MenuItem
                    {
                        Header = Se.Language.General.ExportDotDotDot,
                        Command = vm.ExportSettingsCommand,
                    },
                }
            }
        };

        var buttonApply = UiUtil.MakeButton(Se.Language.General.Apply, vm.ApplyCommand);
        var buttonOk = UiUtil.MakeButtonOk(vm.CommandOkCommand);
        buttonOk.Classes.Add("primary");
        var buttonCancel = UiUtil.MakeButtonCancel(vm.CommandCancelCommand);

        // Reset (with import/export) on the left, Apply, Cancel and the accent OK on the right
        _buttonBar = SettingsChrome.MakeButtonBar(buttonReset, buttonApply, buttonCancel, buttonOk);
        grid.Add(_buttonBar, 1, 0, 1, 2);

        Content = grid;
        ApplyChromeBrushes();

        UpdateVisibleSections(vm.InitialSearchText);
        _searchBox.CaretIndex = vm.InitialSearchText.Length; // keep typing after the text from the command palette

        // Search updates immediately, without the category navigation fade.
        // Setting Text above raises TextChanged later - skip it when the filter is unchanged, so
        // opening the window does not rebuild the sections it just built.
        _searchBox.TextChanged += (_, e) =>
        {
            var filter = _searchBox.Text ?? string.Empty;
            if (filter != _appliedFilter)
            {
                UpdateVisibleSections(filter);
            }
        };
        ActualThemeVariantChanged += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            var themeVariant = Application.Current?.ActualThemeVariant;
            if (themeVariant == _builtThemeVariant)
            {
                return;
            }

            _builtThemeVariant = themeVariant;

            // The editor brushes are picked when used - follow a theme changed with Apply.
            if (TopLevel.GetTopLevel(this) is Window window)
            {
                SettingsChrome.Apply(window);
            }

            ApplyChromeBrushes();
            RefreshSections();
        });
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.SelectedSection))
            {
                if (_vm.DeferSectionRefresh)
                {
                    UpdateMenuHighlight();
                }
                else
                {
                    RefreshSections();
                }
            }
        };
    }

    private void ApplyChromeBrushes()
    {
        _sidePanel.BorderBrush = EditorChrome.LineBrush;
        _contentBorder.Background = EditorChrome.PanelBrush;
        _buttonBar.Background = EditorChrome.ButtonBarBrush;
        _buttonBar.BorderBrush = EditorChrome.LineBrush;
    }

    public void RefreshSections()
    {
        UpdateVisibleSections(_searchBox.Text ?? string.Empty);
    }

    public void FocusSearchBox()
    {
        _searchBox.Focus();
    }

    private static Button MakeMenuItem(SettingsSection section, IRelayCommand command)
    {
        var label = new TextBlock
        {
            Text = section.Title,
            FontSize = EditorChrome.FieldFontSize,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        // Icon on a colored rounded square, matching the section header in the scroll view.
        var image = new ContentControl
        {
            FontSize = EditorChrome.ScaledFont(11),
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Attached.SetIcon(image, section.IconName);
        // Keep the glyph white on the colored square in the dark theme too (#12717).
        image.Classes.Add(UiTheme.IconOnAccentClassName);
        var glyph = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(5),
            Background = section.Brush,
            VerticalAlignment = VerticalAlignment.Center,
            Child = image,
        };

        var content = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(new GridLength(1, GridUnitType.Star)) },
        };
        content.Add(glyph, 0, 0);
        content.Add(label, 0, 1);

        var link = new Button
        {
            Content = content,
            Command = command,
            CommandParameter = section.Title,
            // The content is an icon + label panel, so the button gets no computed UIA Name and a
            // screen reader would announce a nameless button (#12087).
            [AutomationProperties.NameProperty] = section.Title,
        };
        link.Classes.Add(SettingsChrome.NavClass);

        return link;
    }

    /// <summary>
    /// One category at a time, like SE4: with no search filter only the selected section is in
    /// the content area, so Tab stays within a category and the next Tab after its last setting
    /// reaches the buttons, not the first setting of an unannounced next category (#12087).
    /// A search shows every section with a match, whichever category is selected.
    /// </summary>
    private void UpdateVisibleSections(string filter)
    {
        _appliedFilter = filter;
        _contentPanel.Children.Clear();
        var showAllSections = !string.IsNullOrWhiteSpace(filter);

        foreach (var section in _vm.Sections)
        {
            section.Filter(filter);
            if (section.IsVisible && (showAllSections || section == _vm.SelectedSection))
            {
                _contentPanel.Children.Add(section.Build(first: _contentPanel.Children.Count == 0));
            }
            else
            {
                section.Panel = null; // not in the tree - nothing to scroll to or focus
            }
        }

        UpdateMenuHighlight();
    }

    /// <summary>
    /// The selected category is highlighted. While searching it is only when it has a match -
    /// otherwise the first category with a match is (none when nothing matches), so the side
    /// panel does not point at a category that is not in the results.
    /// </summary>
    private void UpdateMenuHighlight()
    {
        var highlighted = _vm.SelectedSection;
        if (!string.IsNullOrWhiteSpace(_searchBox.Text) && highlighted is not { IsVisible: true })
        {
            highlighted = _vm.Sections.FirstOrDefault(section => section.IsVisible);
        }

        foreach (var (section, button) in _menuButtons)
        {
            var isSelected = section == highlighted;
            button.Classes.Set(SettingsChrome.SelectedClass, isSelected);

            // The highlight is visual only - tell screen readers which category is shown (#12087).
            // NVDA reads the help text as the description, Narrator reads the item status.
            var status = isSelected ? Se.Language.General.Selected : null;
            AutomationProperties.SetItemStatus(button, status);
            AutomationProperties.SetHelpText(button, status);
        }
    }

    private static SettingsItem MakeToolbarSetting(ToolbarSettingItem item)
    {
        if (item.ImageName == null)
        {
            return new SettingsItem(item.Name, () => EditorChrome.MakeSwitch(nameof(item.IsVisible), null, item))
            {
                IsFullWidth = true,
                IsSwitch = true,
            };
        }

        return new SettingsItem(item.Name, () => MakeToolbarTile(item.Name, InitToolbar.MakeImage(item.ImageName), item));
    }

    /// <summary>
    /// A plugin's toolbar tile: the same on/off tile as the built-in buttons, plus a small
    /// button in the corner that opens the icon picker (the theme's plugin icons, and the
    /// plugin's own icon when it ships one).
    /// </summary>
    private static SettingsItem MakePluginToolbarSetting(PluginToolbarSettingItem item)
    {
        return new SettingsItem(item.Name, () =>
        {
            var iconHost = new ContentControl
            {
                Width = 32,
                Height = 32,
                HorizontalAlignment = HorizontalAlignment.Center,
                Content = PluginToolbarIcons.MakeImage(item.Plugin, item.IconName),
            };
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(item.IconName))
                {
                    iconHost.Content = PluginToolbarIcons.MakeImage(item.Plugin, item.IconName);
                }
            };

            var tile = MakeToolbarTile(item.Name, iconHost, item);
            var chooseText = string.Format(Se.Language.Plugins.ChooseToolbarIconForX, item.Name);

            // Filled before it can open: items added while a flyout opens render as an empty box on macOS.
            var choices = new WrapPanel { MaxWidth = 6 * 48 };
            var flyout = new Flyout { Content = choices, Placement = PlacementMode.Bottom };
            var number = 1;
            foreach (var iconName in item.IconChoices)
            {
                var label = iconName == PluginToolbarIcons.Custom
                    ? Se.Language.Plugins.PluginOwnIcon
                    : string.Format(Se.Language.Plugins.ToolbarIconX, number++);
                var image = PluginToolbarIcons.MakeImage(item.Plugin, iconName);
                image.Width = 32;
                image.Height = 32;
                var choice = new ToggleButton
                {
                    Content = image,
                    Width = 44,
                    Height = 44,
                    Margin = new Thickness(2),
                    Padding = new Thickness(4),
                    IsChecked = item.IconName == iconName,
                    [AutomationProperties.NameProperty] = label,
                };
                if (Se.Settings.Appearance.ShowHints)
                {
                    ToolTip.SetTip(choice, label);
                }

                choice.Click += (_, _) =>
                {
                    item.IconName = iconName;
                    foreach (var other in choices.Children.OfType<ToggleButton>())
                    {
                        other.IsChecked = other == choice;
                    }

                    flyout.Hide();
                };
                choices.Children.Add(choice);
            }

            var chooseButton = new Button
            {
                Content = new Icon { Value = IconNames.Pencil, FontSize = 12 },
                Padding = new Thickness(4),
                Margin = new Thickness(4),
                MinWidth = 0,
                MinHeight = 0,
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Flyout = flyout,
                [AutomationProperties.NameProperty] = chooseText,
            };
            if (Se.Settings.Appearance.ShowHints)
            {
                ToolTip.SetTip(chooseButton, chooseText);
            }

            return new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Children = { tile, chooseButton },
            };
        });
    }

    private static ToggleButton MakeToolbarTile(string name, Control icon, object item)
    {
        icon.Width = 32;
        icon.Height = 32;
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;

        var check = new TextBlock
        {
            Text = "✓",
            FontSize = UiUtil.ScaledFontSize(16),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
        };
        check.Bind(IsVisibleProperty, new Binding(nameof(ToolbarSettingItem.IsVisible)) { Source = item });

        var content = new StackPanel
        {
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                icon,
                new TextBlock
                {
                    Text = name,
                    FontSize = UiUtil.ScaledFontSize(12),
                    LineHeight = 15,
                    MaxLines = 2,
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextAlignment = TextAlignment.Center,
                },
            },
        };
        var toggle = new ToggleButton
        {
            Width = 120,
            Height = 85,
            Margin = new Thickness(0, 0, 8, 8),
            Padding = new Thickness(8),
            CornerRadius = new CornerRadius(8),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Content = new Grid { Children = { content, check } },
            [AutomationProperties.NameProperty] = name,
        };
        if (Se.Settings.Appearance.ShowHints)
        {
            ToolTip.SetTip(toggle, name);
        }

        toggle.Bind(ToggleButton.IsCheckedProperty, new Binding(nameof(ToolbarSettingItem.IsVisible))
        {
            Source = item,
            Mode = BindingMode.TwoWay,
        });

        // Tiles in the editor colors: field color with a line, the shown ones in the soft accent
        var accent = EditorChrome.AccentBrush;
        var background = EditorChrome.FieldBrush;
        var selectedBackground = EditorChrome.AccentSoftBrush;
        toggle.BorderThickness = new Thickness(1);
        var lightResources = new ResourceDictionary();
        var darkResources = new ResourceDictionary();
        toggle.Resources.ThemeDictionaries[ThemeVariant.Light] = lightResources;
        toggle.Resources.ThemeDictionaries[ThemeVariant.Dark] = darkResources;
        check.Foreground = accent;
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
        {
            toggle.Resources["ToggleButtonBackground" + state] = state switch
            {
                "PointerOver" => EditorChrome.HoverBrush,
                "Pressed" => EditorChrome.PressedBrush,
                _ => background,
            };
            toggle.Resources["ToggleButtonBackgroundChecked" + state] = selectedBackground;
            lightResources["ToggleButtonForeground" + state] = Brushes.Black;
            lightResources["ToggleButtonForegroundChecked" + state] = Brushes.Black;
            darkResources["ToggleButtonForeground" + state] = Brushes.White;
            darkResources["ToggleButtonForegroundChecked" + state] = Brushes.White;
            toggle.Resources["ToggleButtonBorderBrush" + state] = state == "PointerOver" ? EditorChrome.SeparatorBrush : EditorChrome.LineBrush;
            toggle.Resources["ToggleButtonBorderBrushChecked" + state] = accent;
        }

        return toggle;
    }

    private List<SettingsSection> CreateSections()
    {
        var sections = new List<SettingsSection>();

        sections.Add(new SettingsSection(nameof(Se.Language.General.Rules), Se.Language.General.Rules, IconNames.PoliceBadge, "#e0705a",
        [
            new SettingsItem(Se.Language.General.Profiles, () => new StackPanel
            {
                DataContext = _vm,
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children =
                {
                    MakeProfileComboBox(),
                    UiUtil.MakeButtonBrowse(_vm.EditProfilesCommand, accessibleName: Se.Language.General.Profiles),
                }
            }),

            new SettingsItem(Se.Language.Options.Settings.SingleLineMaxLength, () => MakeNumericUpDownInt(nameof(_vm.SingleLineMaxLength), _vm.NumericRuleValueChanged)),
            new SettingsItem(Se.Language.Options.Settings.OptimalCharsPerSec, () => MakeNumericUpDown(nameof(_vm.OptimalCharsPerSec), _vm.NumericRuleValueChanged)),
            new SettingsItem(Se.Language.General.MaxCharsPerSec, () => MakeNumericUpDown(nameof(_vm.MaxCharsPerSec), _vm.NumericRuleValueChanged)),
            new SettingsItem(Se.Language.Options.Settings.MaxWordsPerMin, () => MakeNumericUpDown(nameof(_vm.MaxWordsPerMin), _vm.NumericRuleValueChanged)),
            new SettingsItem(Se.Language.Options.Settings.MinDurationMs, () => MakeNumericUpDownInt(nameof(_vm.MinDurationMs), _vm.NumericRuleValueChanged)),
            new SettingsItem(Se.Language.Options.Settings.MaxDurationMs, () => MakeNumericUpDownInt(nameof(_vm.MaxDurationMs), _vm.NumericRuleValueChanged)),
            new SettingsItem(Se.Language.Options.Settings.MinGapMs + " " + Se.Language.Options.Settings.MinGapFrames, _vm, nameof(_vm.MinGapLabel), () => new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Children =
                {
                    MakeNumericUpDownInt(nameof(_vm.MinGapMs), _vm.NumericRuleValueChanged)
                        .WithBindIsVisible(_vm, nameof(_vm.IsMsMode)),
                    UiUtil.MakeButtonBrowse(_vm.CalculateMinGapMsCommand,
                            accessibleName: Se.Language.Options.Settings.MinGapCalculateDotDotDot)
                        .WithBindIsVisible(_vm, nameof(_vm.IsMsMode)),
                    MakeNumericUpDownInt(nameof(_vm.MinGapFrames), _vm.NumericRuleValueChanged)
                        .WithBindIsVisible(_vm, nameof(_vm.UseFrameMode)),
                }
            })
            {
                EnglishLabel = EnglishLabelLookup.English.Options.Settings.MinGapMs + " " + EnglishLabelLookup.English.Options.Settings.MinGapFrames,
            },
            new SettingsItem(Se.Language.General.MaxNumberOfLines,() => MakeNumericUpDownInt(nameof(_vm.MaxLines), _vm.NumericRuleValueChanged)),
            new SettingsItem(Se.Language.Options.Settings.UnbreakSubtitlesShortThan, () => MakeNumericUpDownInt(nameof(_vm.UnbreakLinesShorterThan), _vm.NumericRuleValueChanged)),

            new SettingsItem(Se.Language.Options.Settings.DialogStyle, () => MakeComboBoxDialogStyle()),
            new SettingsItem(Se.Language.Options.Settings.ContinuationStyle, () => new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Children =
                {
                    MakComboBoxContinuationStyleComboBox(),
                    UiUtil.MakeButtonBrowse(_vm.ShowEditCustomContinuationStyleCommand, accessibleName: Se.Language.Options.Settings.EditContinuationStyleCustom)
                        .WithBindIsVisible(_vm, nameof(_vm.IsEditCustomContinuationStyleVisible))
                }
            }),
            new SettingsItem(Se.Language.Options.Settings.CpsLineLengthStyle, () => MakeComboBoxCpsLineLengthStyle()),
            new SettingsItem(Se.Language.Options.Settings.CpsLineLengthIgnoreTagsRegex, () => UiUtil.MakeEditableComboBox(250, IgnoreTagsRegexPresets, _vm, nameof(_vm.CpsLineLengthIgnoreTagsRegex))),
        ]));

        sections.Add(new SettingsSection(nameof(Se.Language.General.General), Se.Language.General.General, IconNames.Cogs, "#8494a4",
        [
            MakeNumericSettingInt(Se.Language.Options.Settings.NewEmptyDefaultMs, nameof(_vm.NewEmptyDefaultMs)),
            MakeNumericSettingInt(Se.Language.Options.Settings.TimeCodeUpDownStepMs, nameof(_vm.TimeCodeUpDownStepMs), 1, 5000),
            MakeNumericSettingInt(Se.Language.Options.Settings.MoveSelectedLinesStepMs, nameof(_vm.MoveSelectedLinesStepMs), 1, 60000),
            MakeNumericSettingInt(Se.Language.Options.Settings.MoveStartEndStepMs, nameof(_vm.MoveStartEndStepMs), 1, 5000),
            MakeCheckboxSetting(Se.Language.Options.Settings.MoveLinesShortenNeighbor, nameof(_vm.MoveLinesShortenNeighbor)),
            MakeCheckboxSetting(Se.Language.Options.Settings.PromptBeforeDelete, nameof(_vm.PromptBeforeDelete)),
            new SettingsItem(Se.Language.Options.Settings.TimeCodeMode, () => MakeComboBoxTimeCodeMode()),
            MakeCheckboxSetting(Se.Language.Options.Settings.FrameModeSnapToVideoFrames, nameof(_vm.FrameModeSnapToVideoFrames),
                new Binding(nameof(_vm.IsFramesTimeCodeMode)) { Source = _vm }),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxLimitNewLines, nameof(_vm.TextBoxLimitNewLines)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxAutoWrapWhileTyping, nameof(_vm.TextBoxAutoWrapWhileTyping)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AllowCtrlShiftToChangeTextDirection, nameof(_vm.AllowCtrlShiftToChangeTextDirection)),
            MakeCheckboxSetting(Se.Language.General.LockTimeCodes, nameof(_vm.LockTimeCodes)),
            MakeCheckboxSetting(Se.Language.Options.Settings.RememberPositionAndSize, nameof(_vm.RememberPositionAndSize)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TitleBarFullFileName, nameof(_vm.TitleBarFullFileName)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowRecentFiles, nameof(_vm.ShowRecentFiles)),
            MakeCheckboxSetting(Se.Language.Options.Settings.OpenLastFileOnStart, nameof(_vm.OpenLastFileOnStart),
                new Binding(nameof(_vm.ShowRecentFiles)) { Source = _vm }),
            MakeCheckboxSetting(Se.Language.Options.Settings.RememberFindHistory, nameof(_vm.RememberFindHistory)),
            // (#9382) One row, three values: leave the save encoding alone, or preset it to one of
            // the two UTF-8 variants. A switch plus a second control would be the only mixed row in
            // the window - every other row is either a switch with a button or a named value, and so
            // the label has to read as one or the other. "auto-selected" names the action outright:
            // the past participle of "set" is spelled like the imperative, so "encoding set on open"
            // also parses as an instruction.
            new SettingsItem(Se.Language.Options.Settings.TargetEncodingOnOpen, () => new ComboBox
            {
                MinWidth = 170,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.TargetEncodingOptions)),
                [!SelectingItemsControl.SelectedItemProperty] =
                    new Binding(nameof(_vm.SelectedTargetEncoding)) { Mode = BindingMode.TwoWay },
                ItemTemplate = new FuncDataTemplate<string>((name, _) =>
                    new TextBlock { Text = EncodingHelper.GetEncodingLabel(name) }),
            })
            {
                // Search text only (#15945). EnglishLabel replaces the automatic English lookup, so
                // it has to carry everything this row is known by: the label the docs use, both
                // variant names, and the wording from before the row was renamed - otherwise a
                // translated UI cannot find the row by its documented name.
                EnglishLabel = string.Join(
                    " ",
                    EnglishLabelLookup.English.Options.Settings.TargetEncodingOnOpen,
                    TextEncoding.Utf8WithBom,
                    TextEncoding.Utf8WithoutBom,
                    "Auto-convert encoding to UTF-8 with or without BOM on open"),
            },
            MakeCheckboxSetting(Se.Language.Options.Settings.ForceCrLfOnSave, nameof(_vm.ForceCrLfOnSave)),
            new SettingsItem(Se.Language.Options.Settings.FileChangedOutsideAction, () => new ComboBox
            {
                MinWidth = 250,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.FileChangedOutsideActions)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedFileChangedOutsideAction))
                {
                    Mode = BindingMode.TwoWay,
                },
                ItemTemplate = new FuncDataTemplate<FileChangedOutsideActionDisplay>((f, _) =>
                    new TextBlock { Text = f?.Name }, true),
            }),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowFormatLimitWarning, nameof(_vm.ShowFormatLimitWarning)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowEncodingWarning, nameof(_vm.ShowEncodingWarning)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AutoTrimWhiteSpace, nameof(_vm.AutoTrimWhiteSpace)),
            MakeCheckboxSetting(Se.Language.Options.Settings.RemoveBlankLinesWhenOpening, nameof(_vm.RemoveBlankLinesWhenOpening)),
            new SettingsItem(!OperatingSystem.IsLinux(), Se.Language.Options.Settings.LinuxClipboardUseExternalTool,
                () => EditorChrome.MakeSwitch(nameof(_vm.LinuxClipboardUseExternalTool), null, _vm)) { IsSwitch = true },
            new SettingsItem(Se.Language.Options.Settings.DefaultEncoding, () => new ComboBox
            {
                Width = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.Encodings)),
                [!SelectingItemsControl.SelectedItemProperty] =
                    new Binding(nameof(_vm.DefaultEncoding)) { Mode = BindingMode.TwoWay },
                ItemTemplate = new FuncDataTemplate<TextEncoding>((encoding, _) =>
                    new TextBlock { Text = EncodingHelper.GetEncodingLabel(encoding?.DisplayName) })
            }),
            new SettingsItem(Se.Language.Options.Settings.SubtitleGridEnterKeyAction, () => new ComboBox
            {
                MinWidth = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.SubtitleEnterKeyActionTypes)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedSubtitleEnterKeyActionType))
                {
                    Mode = BindingMode.TwoWay,
                }
            }),
            new SettingsItem(Se.Language.Options.Settings.SubtitleSingleClickAction, () => new ComboBox
            {
                MinWidth = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.SubtitleSingleClickActionTypes)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedSubtitleSingleClickActionType))
                {
                    Mode = BindingMode.TwoWay,
                }
            }),
            new SettingsItem(Se.Language.Options.Settings.SubtitleDoubleClickAction, () => new ComboBox
            {
                MinWidth = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.SubtitleDoubleClickActionTypes)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedSubtitleDoubleClickActionType))
                {
                    Mode = BindingMode.TwoWay,
                }
            }),
            MakeCheckboxSetting(Se.Language.Options.Settings.SubtitleGridCenterSelectedRow, nameof(_vm.SubtitleGridCenterSelectedRow)),
            new SettingsItem(Se.Language.Options.Settings.SubtitleGridCenterSelectedRowPosition, () =>
            {
                var nud = MakeNumericUpDownInt(nameof(_vm.SubtitleGridCenterSelectedRowPositionPercent), 0, 100);
                nud[!Control.IsEnabledProperty] = new Binding(nameof(_vm.SubtitleGridCenterSelectedRow)) { Source = _vm };
                return nud;
            }),
            MakeCheckboxSetting(Se.Language.Options.Settings.CopyTextBlankLineBetweenSubtitles, nameof(_vm.CopyTextBlankLineBetweenSubtitles)),

            new SettingsItem(Se.Language.Options.Settings.SaveAsBehavior, () => new ComboBox
            {
                MinWidth = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.SaveAsBehaviorTypes)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedSaveAsBehaviorType))
                {
                    Mode = BindingMode.TwoWay,
                }
            }),

            new SettingsItem(Se.Language.Options.Settings.SaveAsAppendLanguageCode, () => new ComboBox
            {
                MinWidth = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.SaveAsAppendLanguageCode)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedSaveAsAppendLanguageCode))
                {
                    Mode = BindingMode.TwoWay,
                }
            }),

            new SettingsItem(Se.Language.Options.Settings.DefaultSaveLocation, () => new ComboBox
            {
                MinWidth = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.DefaultSaveLocationTypes)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedDefaultSaveLocationType))
                {
                    Mode = BindingMode.TwoWay,
                }
            }),

            new SettingsItem(Se.Language.Options.Settings.DefaultSaveLocationCustomFolder, () => new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                [!Control.IsEnabledProperty] = new Binding(nameof(_vm.IsDefaultSaveLocationCustomFolderEnabled)) { Source = _vm },
                Children =
                {
                    UiUtil.MakeTextBox(250, _vm, nameof(_vm.DefaultSaveLocationCustomFolder)).KeepLeftToRight(),
                    UiUtil.MakeButtonBrowse(_vm.BrowseDefaultSaveLocationFolderCommand, accessibleName: Se.Language.Options.Settings.DefaultSaveLocationCustomFolder),
                }
            }),

            MakeSeparator(),
            MakeCheckboxSetting(Se.Language.Options.Settings.AutoSave, nameof(_vm.AutoSave)),
            MakeCheckboxSetting(Se.Language.Options.Settings.CheckSubtitleFileChangedOutside, nameof(_vm.CheckSubtitleFileChangedOutside)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ConfirmOverwriteSubtitleFileChangedOutside, nameof(_vm.ConfirmOverwriteSubtitleFileChangedOutside)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AutoBackupOn, nameof(_vm.AutoBackupOn)),
            MakeNumericSettingInt(Se.Language.Options.Settings.AutoBackupIntervalMinutes, nameof(_vm.AutoBackupIntervalMinutes), 1),
            MakeNumericSettingInt(Se.Language.Options.Settings.AutoBackupDeleteAfterDays, nameof(_vm.AutoBackupDeleteAfterDays), 1),
            MakeSeparator(),
            MakeCheckboxSetting(Se.Language.Options.Settings.SettingsBackupOn, nameof(_vm.SettingsBackupOn)),
            MakeNumericSettingInt(Se.Language.Options.Settings.SettingsBackupIntervalDays, nameof(_vm.SettingsBackupIntervalDays), 0),
            MakeNumericSettingInt(Se.Language.Options.Settings.SettingsBackupMaxCount, nameof(_vm.SettingsBackupMaxCount), 1),
        ]));

        sections.Add(new SettingsSection(nameof(Se.Language.General.SubtitleFormats), Se.Language.General.SubtitleFormats, IconNames.ClosedCaption, "#7fa8f0",
        [
            new SettingsItem(Se.Language.Options.Settings.DefaultFormat, () => new ComboBox
            {
                Width = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.DefaultSubtitleFormats)),
                [!SelectingItemsControl.SelectedItemProperty] =
                    new Binding(nameof(_vm.SelectedDefaultSubtitleFormat)) { Mode = BindingMode.TwoWay },
            }),

            new SettingsItem(Se.Language.Options.Settings.DefaultSaveAsFormat, () => new ComboBox
            {
                Width = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.SaveSubtitleFormats)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedSaveSubtitleFormat))
                    { Mode = BindingMode.TwoWay },
                ItemTemplate = new FuncDataTemplate<string>((name, _) =>
                    new TextBlock { Text = name == "Auto" ? Se.Language.General.Auto : name }),
            }),

            new SettingsItem(Se.Language.Options.Settings.FavoriteSubtitleFormats, () => MakeFavoritesGrid(_vm)),
            new SettingsItem(Se.Language.Options.Settings.FavoriteLanguages, () => MakeLanguageFavoritesGrid(_vm)),
            MakeCheckboxSetting(Se.Language.Options.Settings.NVivoExportTenths, nameof(_vm.NVivoExportTenths)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WebVttUseXTimestampMap, nameof(_vm.WebVttUseXTimestampMap)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AssaAutoSetResolution, nameof(_vm.AssaAutoSetResolution)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AssaAutoSetResolutionPrompt, nameof(_vm.AssaAutoSetResolutionPrompt),
                new Binding(nameof(_vm.AssaAutoSetResolution)) { Source = _vm }),
        ]));

        sections.Add(new SettingsSection(nameof(Se.Language.General.SyntaxColoring), Se.Language.General.SyntaxColoring, IconNames.Palette, "#d966a0",
        [
            MakeCheckboxSetting(Se.Language.Options.Settings.ColorDurationTooShort, nameof(_vm.ColorDurationTooShort)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ColorDurationTooLong, nameof(_vm.ColorDurationTooLong)),
            MakeSeparator(),
            MakeCheckboxSetting(Se.Language.Options.Settings.ColorTextTooLong, nameof(_vm.ColorTextTooLong)),

            new SettingsItem(Se.Language.Options.Settings.ColorTextTooWide, () => EditorChrome.MakeSwitch(nameof(_vm.ColorTextTooWide), null, _vm))
            {
                IsSwitch = true,
                TrailingFactory = () => UiUtil.MakeButtonBrowse(_vm.EditTextTooWideSettingsCommand, accessibleName: Se.Language.Options.Settings.ColorTextTooWide),
            },

            MakeCheckboxSetting(Se.Language.Options.Settings.ColorTextTooManyLines, nameof(_vm.ColorTextTooManyLines),
                labelBindingPath: nameof(_vm.ColorTextTooManyLinesLabel)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ColorTextAsterisk, nameof(_vm.ColorTextAsterisk)),
            MakeSeparator(),
            MakeCheckboxSetting(Se.Language.Options.Settings.ColorCharactersPerSecond, nameof(_vm.ColorCharactersPerSecond)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ColorWordsPerMinute, nameof(_vm.ColorWordsPerMinute)),
            MakeSeparator(),
            MakeCheckboxSetting(Se.Language.Options.Settings.ColorOverlap, nameof(_vm.ColorOverlap)),
            MakeSeparator(),
            MakeCheckboxSetting(Se.Language.Options.Settings.ColorGapTooShort, nameof(_vm.ColorGapTooShort)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ColorGapInRange, nameof(_vm.ColorGapInRange)),
            new SettingsItem(Se.Language.Options.Settings.GapRangeMs + " " + Se.Language.Options.Settings.GapRangeFrames, _vm, nameof(_vm.GapRangeLabel), () => new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                [!Control.IsEnabledProperty] = new Binding(nameof(_vm.ColorGapInRange)) { Source = _vm },
                Children =
                {
                    MakeNumericUpDownInt(nameof(_vm.GapRangeMinMs), 0, 10_000).WithBindIsVisible(_vm, nameof(_vm.IsMsMode)),
                    MakeNumericUpDownInt(nameof(_vm.GapRangeMinFrames), 0, 1_000).WithBindIsVisible(_vm, nameof(_vm.UseFrameMode)),
                    new TextBlock { Text = "-", VerticalAlignment = VerticalAlignment.Center },
                    MakeNumericUpDownInt(nameof(_vm.GapRangeMaxMs), 0, 10_000).WithBindIsVisible(_vm, nameof(_vm.IsMsMode)),
                    MakeNumericUpDownInt(nameof(_vm.GapRangeMaxFrames), 0, 1_000).WithBindIsVisible(_vm, nameof(_vm.UseFrameMode)),
                }
            })
            {
                EnglishLabel = EnglishLabelLookup.English.Options.Settings.GapRangeMs + " " + EnglishLabelLookup.English.Options.Settings.GapRangeFrames,
            },
            MakeSeparator(),
            new SettingsItem(Se.Language.Options.Settings.CustomErrorRules, () => EditorChrome.MakeSwitch(nameof(_vm.ColorCustomErrorRules), null, _vm))
            {
                IsSwitch = true,
                TrailingFactory = () => UiUtil.MakeButtonBrowse(_vm.EditCustomErrorRulesCommand, accessibleName: Se.Language.Options.Settings.CustomErrorRules),
            },
            MakeSeparator(),
            new SettingsItem(Se.Language.Options.Settings.ErrorBackgroundColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.ErrorColor))),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowErrorDetailsOnHover, nameof(_vm.ShowErrorDetailsOnHover)),
        ]));

        sections.Add(new SettingsSection(nameof(Se.Language.General.VideoPlayer), Se.Language.General.VideoPlayer, IconNames.PlayBox, "#a78bfa",
        [
            new SettingsItem(Se.Language.General.VideoPlayer, MakeVideoPlayerComboBox),
            new SettingsItem(Se.Language.Options.Settings.VideoControls,
                () => UiUtil.MakeButton(Se.Language.Options.Settings.VideoControlsEdit, _vm.EditVideoControlsCommand)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowFrameRateAfterVideoFileName, nameof(_vm.ShowFrameRateAfterVideoFileName)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowResolutionAfterVideoFileName, nameof(_vm.ShowResolutionAfterVideoFileName)),
            MakeCheckboxSetting(Se.Language.Options.Settings.FullscreenHideControls, nameof(_vm.FullscreenHideControls)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AutoOpenVideoFile, nameof(_vm.AutoOpenVideoFile)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AutoDetectSmpteTiming, nameof(_vm.AutoDetectSmpteTiming)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowSecondarySubtitleDialog, nameof(_vm.ShowSecondarySubtitleDialog)),
            MakeCheckboxSetting(Se.Language.Options.Settings.RememberSecondarySubtitleFile, nameof(_vm.RememberSecondarySubtitleFile)),
            new SettingsItem(Se.Language.Options.Settings.Deinterlace,
                () => UiUtil.MakeComboBox(_vm.MpvDeinterlaceItems, _vm, nameof(_vm.MpvSelectedDeinterlace))),
            new SettingsItem(Se.Language.Options.Settings.SubtitlePreviewProperties, () => MakeMpvPreviewSettings(_vm))
            {
                SearchTerms =
                [
                    Se.Language.General.FontName,
                    Se.Language.General.FontSize,
                    Se.Language.General.Bold,
                    Se.Language.General.Alignment,
                    Se.Language.Options.Settings.ShowActorName,
                    Se.Language.Options.Settings.ActorNameSize,
                    Se.Language.Options.Settings.UseActorColors,
                    Se.Language.Options.Settings.TextJustify,
                    Se.Language.Options.Settings.UsePositionFromSubtitleFile,
                    Se.Language.General.Margin,
                    Se.Language.Options.Settings.MarginIsPartOfSubtitleArea,
                    Se.Language.Assa.Primary,
                    Se.Language.General.Outline,
                    Se.Language.General.Shadow,
                    Se.Language.General.BorderStyle,
                    Se.Language.General.OutlineWidth,
                    Se.Language.General.ShadowWidth,
                ],
            },
            new SettingsItem(!_vm.IsLibMpvDownloadVisible, Se.Language.Options.Settings.DownloadMpv, () => new StackPanel
            {
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 10,
                        Children =
                        {
                            MakeDownloadButton(Se.Language.Options.Settings.DownloadMpv, _vm.DownloadLibMpvCommand, nameof(_vm.LibMpvStatus), nameof(_vm.LibMpvButtonText)),
                            new TextBlock
                            {
                                DataContext = _vm,
                                [!TextBlock.TextProperty] = new Binding(nameof(_vm.LibMpvStatus)),
                                Margin = new Thickness(0, 0, 0, 0),
                                VerticalAlignment = VerticalAlignment.Center,
                                HorizontalAlignment = HorizontalAlignment.Left,
                            }
                        }
                    },
                    new TextBlock
                    {
                        DataContext = _vm,
                        [!TextBlock.TextProperty] = new Binding(nameof(_vm.LibMpvPath)),
                        Margin = new Thickness(0, 4, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Foreground = EditorChrome.FaintTextBrush,
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = UiUtil.ScaledFontSize(10),
                    }
                },
            }),
            new SettingsItem(!_vm.IsLibVlcDownloadVisible, Se.Language.Options.Settings.DownloadVlc, () => new StackPanel
            {
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 10,
                        Children =
                        {
                            MakeDownloadButton(Se.Language.Options.Settings.DownloadVlc, _vm.DownloadLibVlcCommand, nameof(_vm.LibVlcStatus)),
                            new TextBlock
                            {
                                DataContext = _vm,
                                [!TextBlock.TextProperty] = new Binding(nameof(_vm.LibVlcStatus)),
                                Margin = new Thickness(0, 0, 0, 0),
                                VerticalAlignment = VerticalAlignment.Center,
                                HorizontalAlignment = HorizontalAlignment.Left,
                            }
                        }
                    },
                },
            }),
            new SettingsItem(!_vm.IsFfmpegLibsDownloadVisible, Se.Language.Options.Settings.DownloadFfmpegLibs, () => new StackPanel
            {
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 10,
                        Children =
                        {
                            MakeDownloadButton(Se.Language.Options.Settings.DownloadFfmpegLibs, _vm.DownloadFfmpegLibsCommand, nameof(_vm.FfmpegLibsStatus)),
                            new TextBlock
                            {
                                DataContext = _vm,
                                [!TextBlock.TextProperty] = new Binding(nameof(_vm.FfmpegLibsStatus)),
                                VerticalAlignment = VerticalAlignment.Center,
                                HorizontalAlignment = HorizontalAlignment.Left,
                            }
                        }
                    },
                },
            }),

        ]));

        sections.Add(new SettingsSection(nameof(Se.Language.General.WaveformSpectrogram), Se.Language.General.WaveformSpectrogram, IconNames.Waveform, "#f0b429",
        [
            new SettingsItem(Se.Language.Options.Settings.WaveformDrawStyle,
                () => UiUtil.MakeComboBox(_vm.WaveformDrawStyles, _vm, nameof(_vm.SelectedWaveformDrawStyle))),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformAutoGenerate, nameof(_vm.WaveformAutoGenerate)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformGenerateSpectrogram, nameof(_vm.WaveformGenerateSpectrogram)),
            new SettingsItem(Se.Language.Options.Settings.WaveformSpectrogramMode,
                () => UiUtil.MakeComboBox(_vm.WaveformSpectrogramStyles, _vm, nameof(_vm.SelectedWaveformSpectrogramStyle))),
            MakeNumericSettingInt(Se.Language.Options.Settings.WaveformSpectrogramCombinedWaveformHeight, nameof(_vm.WaveformSpectrogramCombinedWaveformHeight), 10, 90),

            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformShowToolbar, nameof(_vm.WaveformShowToolbar)),
            new SettingsItem(Se.Language.Options.Settings.WaveformShowToolbarEditLabel,
                () => UiUtil.MakeButton(Se.Language.Options.Settings.WaveformShowToolbarEdit, _vm.EditWaveformToolbarPropertiesCommand)),
            MakeCheckboxSetting(Se.Language.Waveform.ShowOriginalSubtitle, nameof(_vm.WaveformShowOriginalSubtitle)),
            MakeCheckboxSetting(Se.Language.Waveform.ShowTimelineTracks, nameof(_vm.WaveformShowTimelineTracks)),
            MakeCheckboxSetting(Se.Language.Waveform.TimelineShowThumbnails, nameof(_vm.WaveformTimelineShowThumbnails)),
            new SettingsItem(Se.Language.Waveform.TimelineThumbnailHeight, () => UiUtil.MakeNumericUpDownInt(
                SeWaveform.MinThumbnailHeight, SeWaveform.MaxThumbnailHeight, SeWaveform.DefaultThumbnailHeight, 120, _vm, nameof(_vm.WaveformTimelineThumbnailHeight))),
            new SettingsItem(Se.Language.Options.Settings.TimelineTrackFontSize, () => UiUtil.MakeNumericUpDownInt(
                TimelineTracks.MinFontSize, TimelineTracks.MaxFontSize, TimelineTracks.DefaultFontSize, 120, _vm, nameof(_vm.TimelineTrackFontSize))),
            new SettingsItem(Se.Language.Options.Settings.TimelineTrackBarColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.TimelineTrackBarColor))),

            new SettingsItem(Se.Language.Options.Settings.WaveformSingleClickAction, () => new ComboBox
            {
                MinWidth = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.WaveformSingleClickActionTypes)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedWaveformSingleClickActionType))
                {
                    Mode = BindingMode.TwoWay,
                }
            }),

            new SettingsItem(Se.Language.Options.Settings.WaveformDoubleClickAction, () => new ComboBox
            {
                MinWidth = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.WaveformDoubleClickActionTypes)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedWaveformDoubleClickActionType))
                {
                    Mode = BindingMode.TwoWay,
                }
            }),

            new SettingsItem(Se.Language.Options.Settings.WaveformJumpPosition, () => new ComboBox
            {
                DataContext = _vm,
                ItemsSource = new[]
                {
                    Se.Language.Options.Settings.WaveformKeepIfVisible,
                    Se.Language.Options.Settings.WaveformCenterSubtitle,
                    Se.Language.Options.Settings.WaveformNearLeftEdge,
                },
                [!SelectingItemsControl.SelectedIndexProperty] = new Binding(nameof(_vm.WaveformJumpPositionIndex))
                {
                    Mode = BindingMode.TwoWay,
                }
            }),

            new SettingsItem(Se.Language.Options.Settings.WaveformJumpOffsetPercent, () =>
            {
                var offset = MakeNumericUpDownInt(nameof(_vm.WaveformJumpOffsetPercent), 0, SeWaveform.MaximumJumpOffsetPercent);
                offset[!Control.IsEnabledProperty] = new Binding(nameof(_vm.IsWaveformJumpOffsetEnabled)) { Source = _vm };
                return offset;
            }),

            new SettingsItem(Se.Language.Options.Settings.WaveformExtractAudioFormat,
                () => UiUtil.MakeComboBox(_vm.WaveformExtractAudioFormats, _vm, nameof(_vm.SelectedWaveformExtractAudioFormat))),
            new SettingsItem(Se.Language.Options.Settings.WaveformExtractAudioSampleRate,
                () => UiUtil.MakeComboBox(_vm.WaveformExtractAudioSampleRates, _vm, nameof(_vm.SelectedWaveformExtractAudioSampleRate))),
            new SettingsItem(Se.Language.Options.Settings.WaveformExtractAudioBitRate,
                () => UiUtil.MakeComboBox(_vm.WaveformExtractAudioBitRates, _vm, nameof(_vm.SelectedWaveformExtractAudioBitRate))),
            // SE 4 parity (#14804): waveform, speech to text and audio clips take only the front
            // center (dialogue) channel when the picked track is 5.1/7.1; other layouts are unaffected.
            MakeCheckboxSetting(Se.Language.Options.Settings.FfmpegUseCenterChannelOnly, nameof(_vm.FfmpegUseCenterChannelOnly)),

            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformRightClickSelectsSubtitle, nameof(_vm.WaveformRightClickSelectsSubtitle)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformAllowOverlap, nameof(_vm.WaveformAllowOverlap)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformSetVideoPositionOnMoveStartEnd, nameof(_vm.WaveformSetVideoPositionOnMoveStartEnd)),
            new SettingsItem(Se.Language.Options.Settings.WaveformSnapToShotChanges, () => EditorChrome.MakeSwitch(nameof(_vm.WaveformSnapToShotChanges), null, _vm))
            {
                IsSwitch = true,
                TrailingFactory = () => UiUtil.MakeButton(_vm.EditBeautifyTimeCodesProfileCommand, IconNames.Cogs, Se.Language.Tools.BeautifyTimeCodesProfile.Title),
            },
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformSnapToFrames, nameof(_vm.WaveformSnapToFrames)),
            new SettingsItem(Se.Language.Options.Settings.WaveformSnapToShotChangesPixels, () => UiUtil.MakeNumericUpDownInt(
                1, 100, 8, 120, _vm, nameof(_vm.WaveformSnapToShotChangesPixels))),
            new SettingsItem(Se.Language.Options.Settings.WaveformSnapToShotChangeStartMaxSeconds, () => UiUtil.MakeNumericUpDownOneDecimal(
                0, 10, 120, _vm, nameof(_vm.WaveformSnapToShotChangeStartMaxSeconds), defaultValue: 1.0m)),
            new SettingsItem(Se.Language.Options.Settings.WaveformSnapToShotChangeEndMaxSeconds, () => UiUtil.MakeNumericUpDownOneDecimal(
                0, 10, 120, _vm, nameof(_vm.WaveformSnapToShotChangeEndMaxSeconds), defaultValue: 1.5m)),
            new SettingsItem(Se.Language.Options.Settings.WaveformSnapToShotChangeSameShotEndMaxSeconds, () => UiUtil.MakeNumericUpDownOneDecimal(
                0, 10, 120, _vm, nameof(_vm.WaveformSnapToShotChangeSameShotEndMaxSeconds), defaultValue: 0.5m)),
            new SettingsItem(Se.Language.Options.Settings.WaveformGuessStartOffsetMs, () => UiUtil.MakeNumericUpDownInt(
                0, 1000, 0, 120, _vm, nameof(_vm.WaveformGuessStartOffsetMs))),
            new SettingsItem(Se.Language.Options.Settings.WaveformGuessEndOffsetMs, () => UiUtil.MakeNumericUpDownInt(
                0, 1000, 0, 120, _vm, nameof(_vm.WaveformGuessEndOffsetMs))),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformShotChangesAutoGenerate, nameof(_vm.WaveformShotChangesAutoGenerate)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformFocusOnMouseOver, nameof(_vm.WaveformFocusOnMouseOver)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformFocusTextboxAfterInsertNew, nameof(_vm.WaveformFocusTextboxAfterInsertNew)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformInvertMouseWheel, nameof(_vm.WaveformInvertMouseWheel)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformMouseWheelSetsVideoPosition, nameof(_vm.WaveformMouseWheelSetsVideoPosition)),
            new SettingsItem(Se.Language.Options.Settings.WaveformMouseWheelVideoPositionStep,
                () => UiUtil.MakeComboBox(_vm.WaveformMouseWheelVideoPositionSteps, _vm, nameof(_vm.SelectedWaveformMouseWheelVideoPositionStep))),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformCenterVideoPositionAlsoWhenPaused, nameof(_vm.WaveformCenterVideoPositionAlsoWhenPaused)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformSelectCurrentSubtitleWhilePaused, nameof(_vm.WaveformSelectCurrentSubtitleWhilePaused)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformRememberZoom, nameof(_vm.WaveformRememberZoom)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformDrawGridLines, nameof(_vm.WaveformDrawGridLines)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformUseSkiaRenderer, nameof(_vm.WaveformUseSkiaRenderer)),
            // SE 4 parity: the per-paragraph footer in the waveform ("#43  01:10" and the
            // chars/sec line above it) can be turned off - some users find it noisy (#14707).
            // Own strings: General.Show is the start-time column header, not the verb (#16672).
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformShowNumberAndDuration, nameof(_vm.WaveformShowNumberAndDuration)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformShowCps, nameof(_vm.WaveformShowCps)),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformShowBookmarks, nameof(_vm.WaveformShowBookmarks)),
            new SettingsItem(Se.Language.Options.Settings.WaveformTextFontSize, () => UiUtil.MakeNumericUpDownInt(
                10 ,
                100,
                12,
                120,
                _vm,
                nameof(_vm.WaveformTextFontSize))),
            MakeCheckboxSetting(Se.Language.Options.Settings.WaveformTextFontBold, nameof(_vm.WaveformTextFontBold)),
            new SettingsItem(string.Empty, () => UiUtil.MakeButton(Se.Language.Options.Settings.WaveformColorThemesDotDotDot, _vm.OpenWaveformThemesCommand)),
            new SettingsItem(Se.Language.Options.Settings.WaveformTextColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformTextColor))),
            new SettingsItem(Se.Language.Options.Settings.WaveformOriginalTextColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformOriginalTextColor))),
            new SettingsItem(Se.Language.Options.Settings.WaveformColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformColor))),
            new SettingsItem(Se.Language.Options.Settings.WaveformParagraphBackgroundColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformParagraphBackgroundColor))),
            new SettingsItem(Se.Language.Options.Settings.WaveformBackgroundColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformBackgroundColor))),
            new SettingsItem(Se.Language.Options.Settings.WaveformParagraphSelectedBackgroundColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformParagraphSelectedBackgroundColor))),
            new SettingsItem(Se.Language.Options.Settings.WaveformSelectedColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformSelectedColor))),
            new SettingsItem(Se.Language.Options.Settings.WaveformCursorColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformCursorColor))),
            new SettingsItem(Se.Language.Options.Settings.WaveformShotChangeColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformShotChangeColor))),
            new SettingsItem(Se.Language.Options.Settings.WaveformGridColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformGridColor))),
            new SettingsItem(Se.Language.Options.Settings.WaveformParagraphLeftColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformParagraphLeftColor))),
            new SettingsItem(Se.Language.Options.Settings.WaveformParagraphRightColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformParagraphRightColor))),
            new SettingsItem(Se.Language.Options.Settings.WaveformFancyHighColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.WaveformFancyHighColor))),
            MakeCheckboxSetting(Se.Language.General.OpenAiCompatibleSttAutoTranscribeOnAudioSelection, nameof(_vm.OpenAiCompatibleSttAutoTranscribeOnAudioSelection)),
            new SettingsItem(Se.Language.Options.Settings.DownloadFfmpeg, () => new StackPanel
            {
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 10,
                        Children =
                        {
                            MakeDownloadButton(Se.Language.Options.Settings.DownloadFfmpeg, _vm.DownloadFfmpegCommand, nameof(_vm.FfmpegStatus)),
                            new TextBlock
                            {
                                DataContext = _vm,
                                [!TextBlock.TextProperty] = new Binding(nameof(_vm.FfmpegStatus)),
                                Margin = new Thickness(0, 0, 0, 0),
                                VerticalAlignment = VerticalAlignment.Center,
                                HorizontalAlignment = HorizontalAlignment.Left,
                            }
                        }
                    },
                    new TextBlock
                    {
                        DataContext = _vm,
                        [!TextBlock.TextProperty] = new Binding(nameof(_vm.FfmpegPath)),
                        Margin = new Thickness(0, 4, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Foreground = EditorChrome.FaintTextBrush,
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = UiUtil.ScaledFontSize(10),
                    }
                }
            }),
            new SettingsItem(Se.Language.General.DiskSpace, () => new StackPanel
            {
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Vertical,
                        Children =
                        {
                            UiUtil.MakeLabel().WithBindText(_vm, nameof(_vm.WaveformSpaceInfo)),
                            UiUtil.MakeButton(Se.Language.General.Delete, _vm.EmptyWaveformsAndSpectrogramsCommand).WithLeftAlignment(),
                        }
                    },
                }
            }),
        ]));

        sections.Add(new SettingsSection(nameof(Se.Language.General.Tools), Se.Language.General.Tools, IconNames.Tools, "#f0885a",
        [
            MakeCheckboxSetting(Se.Language.Options.Settings.AllowSingleLetterShortcutsInTextbox, nameof(_vm.AllowSingleLetterShortcutsInTextbox)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AllowTextNavigationShortcutsInTextbox, nameof(_vm.AllowTextNavigationShortcutsInTextbox)),
            MakeCheckboxSetting(Se.Language.Options.Settings.GoToLineNumberSetsVideoPosition, nameof(_vm.GoToLineNumberAlsoSetVideoPosition)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AdjustAllTimesRememberLineSelectionChoice, nameof(_vm.AdjustAllTimesRememberLineSelectionChoice)),
            MakeCheckboxSetting(Se.Language.Options.Settings.MergeKeepEndTime, nameof(_vm.MergeKeepEndTime)),
            MakeCheckboxSetting(Se.Language.Options.Settings.MergeKeepEndTimeOnlyAssa, nameof(_vm.MergeKeepEndTimeOnlyAssa),
                new Binding(nameof(_vm.MergeKeepEndTime)) { Source = _vm }),
            MakeCheckboxSetting(Se.Language.Options.Settings.MergeAutoBreak, nameof(_vm.MergeAutoBreak)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AutoBreakLineEndingEarly, nameof(_vm.AutoBreakLineEndingEarly)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AutoBreakCommaBreakEarly, nameof(_vm.AutoBreakCommaBreakEarly)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AutoBreakDashEarly, nameof(_vm.AutoBreakDashEarly)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AutoBreakUsePixelWidth, nameof(_vm.AutoBreakUsePixelWidth)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AutoBreakPreferBottomHeavy, nameof(_vm.AutoBreakPreferBottomHeavy),
                new Binding(nameof(_vm.AutoBreakUsePixelWidth)) { Source = _vm }),
            new SettingsItem(Se.Language.Options.Settings.AutoBreakPreferBottomPercent, () =>
            {
                var nud = MakeNumericUpDownInt(nameof(_vm.AutoBreakPreferBottomPercent), 0, 50);
                // The engine reads the percent only when both pixel width AND prefer-bottom-heavy
                // are on (TextSplit), so enable it only when editing it can have an effect.
                nud[!Control.IsEnabledProperty] = new MultiBinding
                {
                    Converter = BoolConverters.And,
                    Bindings =
                    {
                        new Binding(nameof(_vm.AutoBreakUsePixelWidth)) { Source = _vm },
                        new Binding(nameof(_vm.AutoBreakPreferBottomHeavy)) { Source = _vm },
                    },
                };
                return nud;
            }),
            new SettingsItem(Se.Language.Options.Settings.UseDoNotBreakAfterList, () => EditorChrome.MakeSwitch(nameof(_vm.UseNoLineBreakAfter), null, _vm))
            {
                IsSwitch = true,
                TrailingFactory = () => UiUtil.MakeButton(Se.Language.General.Edit, _vm.EditDoNotBreakAfterListCommand),
            },
            new SettingsItem(Se.Language.Options.Settings.UseTranslationPostProcessDictionary, () => EditorChrome.MakeSwitch(nameof(_vm.ShowPostProcessDictionary), null, _vm))
            {
                IsSwitch = true,
                TrailingFactory = () => UiUtil.MakeButton(Se.Language.Translate.PostProcessEditDictionary, _vm.EditPostProcessDictionaryCommand),
            },
            new SettingsItem(Se.Language.Options.Settings.SplitOddLinesAction, () => new ComboBox
            {
                MinWidth = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.SplitOddNumberOfLinesActions)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedSplitOddNumberOfLinesAction))
                {
                    Mode = BindingMode.TwoWay,
                }
            }),
            MakeCheckboxSetting(Se.Language.Options.Settings.SplitAtVideoAndTextBoxPositionAllowEmptySecond, nameof(_vm.SplitAtVideoAndTextBoxPositionAllowEmptySecond)),
            new SettingsItem(Se.Language.Options.Settings.SplitBehavior, () => new ComboBox
            {
                MinWidth = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.SplitBehaviors)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedSplitBehavior))
                {
                    Mode = BindingMode.TwoWay,
                }
            }),
            new SettingsItem(Se.Language.Options.Settings.SpellCheckEngine, () => new ComboBox
            {
                MinWidth = 200,
                DataContext = _vm,
                [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.SpellCheckEngines)),
                [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedSpellCheckEngine))
                {
                    Mode = BindingMode.TwoWay,
                }
            }),
            MakeCheckboxSetting(Se.Language.Options.Settings.SpellCheckEnglishTreatInApostropheAsIng, nameof(_vm.SpellCheckEnglishTreatInApostropheAsIng)),
            MakeCheckboxSetting(Se.Language.Options.Settings.SpellCheckRememberUseAlwaysList, nameof(_vm.SpellCheckRememberUseAlwaysList)),
            MakeCheckboxSetting(Se.Language.Options.Settings.OcrUseWordSplitList, nameof(_vm.OcrUseWordSplitList)),
            MakeCheckboxSetting(Se.Language.Options.Settings.OcrGuessUnknownWords, nameof(_vm.OcrGuessUnknownWords)),
            MakeCheckboxSetting(Se.Language.Options.Settings.SpeechToTextSelectedLinesPromptFirstTimeOnly, nameof(_vm.SpeechToTextSelectedLinesPromptFistTimeOnly)),
            MakeCheckboxSetting(Se.Language.Options.Settings.MultipleReplaceShowDotDotDotButtons, nameof(_vm.MultipleReplaceShowDotDotDotButtons)),
            MakeCheckboxSetting(Se.Language.Options.Settings.GridFocusTextboxAfterInsertNew, nameof(_vm.GridFocusTextboxAfterInsertNew)),
            MakeCheckboxSetting(Se.Language.Options.Settings.UndoRedoGoToChangedLine, nameof(_vm.UndoRedoGoToChangedLine)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextToSpeechPromptMergeContinuationLines, nameof(_vm.TextToSpeechPromptMergeContinuationLines)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextToSpeechPromptSkipNoiseLines, nameof(_vm.TextToSpeechPromptSkipNoiseLines)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextToSpeechPromptDetectSpeakers, nameof(_vm.TextToSpeechPromptDetectSpeakers)),
            MakeCheckboxSetting(Se.Language.Options.Settings.FixCommonErrorsSkipStep1, nameof(_vm.FixCommonErrorsSkipStep1)),
            MakeCheckboxSetting(Se.Language.Options.Settings.FixShortDisplayTimesAllowMoveStartTime, nameof(_vm.FixShortDisplayTimesAllowMoveStartTime)),
            new SettingsItem(Se.Language.Options.Settings.MusicSymbol,
                () => UiUtil.MakeTextBox(120, _vm, nameof(_vm.MusicSymbol))),
            new SettingsItem(Se.Language.Options.Settings.MusicSymbolsToReplace,
                () => UiUtil.MakeTextBox(300, _vm, nameof(_vm.MusicSymbolReplace))),
        ]));

        sections.Add(new SettingsSection(nameof(Se.Language.General.Appearance), Se.Language.General.Appearance, IconNames.EyeSettings, "#4fc3e8",
        [
            new SettingsItem(Se.Language.General.Theme, () => ThemePicker.Make(_vm)),
            MakeCheckboxSetting(Se.Language.Options.Settings.AnimateEmptyVideoBackdrop, nameof(_vm.AnimateEmptyVideoBackdrop)),
            new SettingsItem(Se.Language.Options.Settings.HighlightFrequentMenuCommands, () =>
            {
                var toggle = EditorChrome.MakeSwitch(nameof(_vm.HighlightFrequentMenuCommands), null, _vm);
                ToolTip.SetTip(toggle, Se.Language.Options.Settings.HighlightFrequentMenuCommandsHint);
                return toggle;
            })
            {
                IsSwitch = true,
                TrailingFactory = () => UiUtil.MakeButton(Se.Language.General.ClearHistory, _vm.ClearMenuHistoryCommand),
                SearchTerms = ["Highlight frequently used menu commands", Se.Language.General.ClearHistory],
            },
            new SettingsItem(Se.Language.Options.Settings.IconTheme, () => UiUtil.MakeComboBox(_vm.IconThemes, _vm, nameof(_vm.SelectedIconTheme))),
            MakeCheckboxSetting(Se.Language.Options.Settings.MatchIconColorToTheme, nameof(_vm.MatchIconColorToTheme)),
            new SettingsItem(Se.Language.Options.Settings.UiScale, () => UiUtil.MakeNumericUpDownInt(
                (int)Math.Round(UiTheme.MinScale * 100.0, MidpointRounding.AwayFromZero) ,
                (int)Math.Round(UiTheme.MaxScale * 100.0, MidpointRounding.AwayFromZero),
                100,
                120,
                _vm,
                nameof(_vm.LayoutScale))),
            new SettingsItem(Se.Language.Options.Settings.UiFontSize, () => UiUtil.MakeNumericUpDownInt(
                UiTheme.MinFontSize,
                UiTheme.MaxFontSize,
                (int)UiTheme.BaseFontSize,
                120,
                _vm,
                nameof(_vm.UiFontSize))),
            new SettingsItem(Se.Language.Options.Settings.TextSelectionOpacity, () => UiUtil.MakeNumericUpDownInt(
                UiTheme.MinTextSelectionOpacity,
                100,
                100,
                120,
                _vm,
                nameof(_vm.TextSelectionOpacity))),
            new SettingsItem(Se.Language.Options.Settings.DarkThemeForegroundColor, () => new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    UiUtil.MakeColorPickerButton(_vm, nameof(_vm.DarkModeForegroundColor)),
                    UiUtil.MakeLabel(Se.Language.General.RequiresRestart).WithMarginLeft(5).WithOpacity(0.6),
                }
            }),
            new SettingsItem(Se.Language.Options.Settings.DarkThemeBackgroundColor, () => new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    UiUtil.MakeColorPickerButton(_vm, nameof(_vm.DarkModeBackgroundColor)),
                    UiUtil.MakeLabel(Se.Language.General.RequiresRestart).WithMarginLeft(5).WithOpacity(0.6),
                }
            }),
            MakeCheckboxSetting(Se.Language.Options.Settings.UseFocusedButtonBackgroundColor, nameof(_vm.UseFocusedButtonBackgroundColor)),
            new SettingsItem(Se.Language.Options.Settings.FocusedButtonBackgroundColor, () => new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    UiUtil.MakeColorPickerButton(_vm, nameof(_vm.FocusedButtonBackgroundColor)),
                    UiUtil.MakeLabel(Se.Language.General.RequiresRestart).WithMarginLeft(5).WithOpacity(0.6),
                }
            }),
            new SettingsItem(Se.Language.Options.Settings.AccentColor, () =>
            {
                var picker = UiUtil.MakeColorPickerButton(_vm, nameof(_vm.DisplayedAccentColor), showAlpha: false);
                picker[!Control.IsEnabledProperty] = new Binding(nameof(_vm.UseCustomAccentColor)) { Source = _vm };
                var panel = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        picker,
                        UiUtil.MakeCheckBox(Se.Language.Options.Settings.UseCustomAccentColor, _vm, nameof(_vm.UseCustomAccentColor)),
                    }
                };
                ToolTip.SetTip(panel, Se.Language.Options.Settings.AccentColorHint);
                return panel;
            }),
            new SettingsItem(Se.Language.Options.Settings.UiFont, () => MakeFontComboBox(nameof(_vm.SelectedFontName))),
            new SettingsItem(Se.Language.Options.Settings.SubtitleTextBoxAndGridFontName,
                () => MakeFontComboBox(nameof(_vm.SubtitleTextBoxAndGridFontName))),
            MakeNumericSetting(Se.Language.Options.Settings.SubtitleGridFontSize, nameof(_vm.SubtitleGridFontSize)),
            MakeCheckboxSetting(Se.Language.Options.Settings.SubtitleGridTextSingleLine, nameof(_vm.SubtitleGridTextSingleLine)),
            new SettingsItem(Se.Language.Options.Settings.SubtitleGridTextSingleLineSeparator,
                () => UiUtil.MakeTextBox(150, _vm, nameof(_vm.SubtitleGridTextSingleLineSeparator))),
            new SettingsItem(Se.Language.Options.Settings.SubtitleGridTextDisplay, () => UiUtil.MakeComboBox(_vm.SubtitleGridTextDisplayModes, _vm, nameof(_vm.SelectedSubtitleGridTextDisplayMode))),
            new SettingsItem(Se.Language.Options.Settings.SubtitleEditBoxPosition, () => UiUtil.MakeComboBox(_vm.SubtitleEditBoxPositions, _vm, nameof(_vm.SelectedSubtitleEditBoxPosition))),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowErrorsAndBookmarksPanel, nameof(_vm.ShowErrorsAndBookmarksPanel)),
            new SettingsItem(Se.Language.Options.Settings.SubtitleGridShowFormatting, () => UiUtil.MakeComboBox(_vm.SubtitleGridFormattings, _vm, nameof(_vm.SubtitleGridFormatting))),
            MakeCheckboxSetting(Se.Language.Options.Settings.SubtitleGridFormattingIgnoreFontSize, nameof(_vm.SubtitleGridFormattingIgnoreFontSize)),
            MakeCheckboxSetting(Se.Language.Options.Settings.SubtitleGridLiveSpellCheck, nameof(_vm.SubtitleGridLiveSpellCheck)),
            MakeCheckboxSetting(Se.Language.Options.Settings.SubtitleGridCenterText, nameof(_vm.SubtitleGridCenterText)),
            MakeNumericSetting(Se.Language.Options.Settings.TextBoxFontSize, nameof(_vm.TextBoxFontSize)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxFontBold, nameof(_vm.TextBoxFontBold)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxColorTags, nameof(_vm.TextBoxColorTags)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowUnicodeControlCharacters, nameof(_vm.ShowUnicodeControlCharacters)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxLiveSpellCheck, nameof(_vm.TextBoxLiveSpellCheck)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxCenterText, nameof(_vm.TextBoxCenterText)),

            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxButtonShowAutoBreak, nameof(_vm.TextBoxButtonShowAutoBreak)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxButtonShowUnbreak, nameof(_vm.TextBoxButtonShowUnbreak)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxButtonShowItalic, nameof(_vm.TextBoxButtonShowItalic)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxButtonShowBold, nameof(_vm.TextBoxButtonShowBold)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxButtonShowUnderline, nameof(_vm.TextBoxButtonShowUnderline)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxButtonShowAlignment, nameof(_vm.TextBoxButtonShowAlignment)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxButtonShowSplit, nameof(_vm.TextBoxButtonShowSplit)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxButtonShowColor, nameof(_vm.TextBoxButtonShowColor)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxButtonShowFont, nameof(_vm.TextBoxButtonShowFont)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxButtonShowRemoveFormatting, nameof(_vm.TextBoxButtonShowRemoveFormatting)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxButtonShowAiAssistant, nameof(_vm.TextBoxButtonShowAiAssistant)),
            MakeCheckboxSetting(Se.Language.Options.Settings.TextBoxButtonShowRecordSpeech, nameof(_vm.TextBoxButtonShowRecordSpeech)),
            new SettingsItem(Se.Language.Options.Settings.TextBoxUnicodeButtons, () =>
            {
                CheckBox MakeChoice(string key, object label, string hint)
                {
                    var check = new CheckBox
                    {
                        Content = label,
                        IsChecked = _vm.TextBoxUnicodeButtons.Contains(key),
                    };
                    ToolTip.SetTip(check, hint);
                    check.IsCheckedChanged += (_, _) =>
                    {
                        if (check.IsChecked == true)
                        {
                            _vm.TextBoxUnicodeButtons.Add(key);
                        }
                        else
                        {
                            _vm.TextBoxUnicodeButtons.Remove(key);
                        }
                    };
                    return check;
                }

                var buttons = new WrapPanel();
                foreach (var choice in BidiControlButton.Choices)
                {
                    var check = MakeChoice(choice.Label, choice.Label, choice.Hint);
                    check.Width = 80;
                    buttons.Children.Add(check);
                }

                var toggle = Se.Language.Options.Shortcuts.ToggleUnicodeControlCharacters;
                var label = new TextBlock
                {
                    Text = $"{BidiControlButton.VisibilitySymbol} {toggle}",
                    TextWrapping = TextWrapping.Wrap,
                };
                var visibility = MakeChoice(BidiControlButton.VisibilityKey, label, toggle);
                AutomationProperties.SetName(visibility, toggle);
                return new StackPanel { MaxWidth = 320, Children = { buttons, visibility } };
            })
            {
                SearchTerms = BidiControlButton.Choices.Select(c => c.Label)
                    .Append(Se.Language.Options.Shortcuts.ToggleUnicodeControlCharacters)
                    .Append(BidiControlButton.VisibilitySymbol).ToArray(),
            },

            MakeCheckboxSetting(Se.Language.Options.Settings.ShowUpDownStartTime, nameof(_vm.ShowUpDownStartTime)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowUpDownEndTime, nameof(_vm.ShowUpDownEndTime)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowUpDownDuration, nameof(_vm.ShowUpDownDuration)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowUpDownLabels, nameof(_vm.ShowUpDownLabels)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowButtonHints, nameof(_vm.ShowButtonHints)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowTimeCodeModeInStatusBar, nameof(_vm.ShowTimeCodeModeInStatusBar)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowVideoOffsetInStatusBar, nameof(_vm.ShowVideoOffsetInStatusBar)),
            MakeCheckboxSetting(Se.Language.Options.Settings.GridCompactMode, nameof(_vm.GridCompactMode)),
            MakeCheckboxSetting(Se.Language.Options.Settings.GridAlternatingRows, nameof(_vm.GridAlternatingRows)),
            new SettingsItem(Se.Language.Options.Settings.GridAlternatingRowColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.GridAlternatingRowColor))),
            new SettingsItem(Se.Language.Options.Settings.GridAlternatingRowColorDark, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.GridAlternatingRowColorDark))),
            new SettingsItem(Se.Language.Options.Settings.ShowGridLines, () => UiUtil.MakeComboBox(_vm.GridLinesVisibilities, _vm, nameof(_vm.SelectedGridLinesVisibility))),
            new SettingsItem(Se.Language.Options.Settings.BookmarkColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.BookmarkColor))),
            new SettingsItem(Se.Language.Options.Settings.BookmarkColor2, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.BookmarkColor2))),
            new SettingsItem(Se.Language.Options.Settings.BookmarkColor3, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.BookmarkColor3))),
            new SettingsItem(Se.Language.Options.Settings.BookmarkColor4, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.BookmarkColor4))),
            new SettingsItem(Se.Language.Options.Settings.BookmarkColor5, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.BookmarkColor5))),
            new SettingsItem(Se.Language.Options.Settings.BookmarkColor6, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.BookmarkColor6))),
            new SettingsItem(Se.Language.Options.Settings.SpellCheckHighlightColor, () => UiUtil.MakeColorPickerButton(_vm, nameof(_vm.SpellCheckHighlightColor))),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowAssaLayer, nameof(_vm.ShowAssaLayer)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowActorBox, nameof(_vm.ShowActorBox)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowHorizontalLineAboveToolbar, nameof(_vm.ShowHorizontalLineAboveToolbar)),
            MakeCheckboxSetting(Se.Language.Options.Settings.ShowPluginsMenu, nameof(_vm.ShowPluginsMenu)),
            new SettingsItem(!OperatingSystem.IsWindows(), Se.Language.Options.Settings.WindowsRenderingMode, () => new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    new ComboBox
                    {
                        MinWidth = 250,
                        DataContext = _vm,
                        [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.WindowsRenderingModes)),
                        [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedWindowsRenderingMode))
                        {
                            Mode = BindingMode.TwoWay,
                        },
                        ItemTemplate = new FuncDataTemplate<WindowsRenderingModeDisplay>((f, _) =>
                            new TextBlock { Text = f?.Name }, true),
                    },
                    UiUtil.MakeLabel(Se.Language.General.RequiresRestart).WithMarginLeft(5).WithOpacity(0.6),
                }
            }),
        ]));

        sections.Add(new SettingsSection(nameof(Se.Language.General.Toolbar), Se.Language.General.Toolbar, IconNames.DotsHorizontal, "#58c9b4",
            _vm.ToolbarItems.Select(MakeToolbarSetting).Concat(_vm.PluginToolbarItems.Select(MakePluginToolbarSetting))) { WrapItems = true });

        sections.Add(new SettingsSection(nameof(Se.Language.Options.Settings.Network), Se.Language.Options.Settings.Network, IconNames.Network, "#6bb84e",
        [
            new SettingsItem(Se.Language.Options.Settings.ProxyAddress, () => UiUtil.MakeTextBox(250, _vm, nameof(_vm.ProxyAddress))),
            MakeCheckboxSetting(Se.Language.Options.Settings.ProxyUseSystemCredentials, nameof(_vm.ProxyUseDefaultCredentials)),
            new SettingsItem(Se.Language.General.UserName, () => MakeProxyCredentialTextBox(nameof(_vm.ProxyUserName))),
            new SettingsItem(Se.Language.Options.Settings.Password, () => MakeProxyCredentialTextBox(nameof(_vm.ProxyPassword))),
            new SettingsItem(Se.Language.Options.Settings.ProxyDomain, () => MakeProxyCredentialTextBox(nameof(_vm.ProxyDomain))),
            new SettingsItem(Se.Language.Options.Settings.ProxyBypassList, () =>
            {
                var textBox = UiUtil.MakeTextBox(250, _vm, nameof(_vm.ProxyBypassList));
                if (Se.Settings.Appearance.ShowHints)
                {
                    ToolTip.SetTip(textBox, Se.Language.Options.Settings.ProxyBypassListHint);
                }

                return textBox;
            }),
        ]));

        var updateItems = new List<SettingsItem>();
        if (!UpdateCheckService.IsStoreManagedInstall)
        {
            // Store-managed installs (Flatpak) update through the store, so the startup check is hidden there.
            updateItems.Add(MakeCheckboxSetting(Se.Language.Options.Settings.CheckForUpdatesOnStartup, nameof(_vm.CheckForUpdatesOnStartup)));
        }

        updateItems.Add(new SettingsItem(Se.Language.Options.Settings.CheckForUpdatesChannel, () => new ComboBox
        {
            MinWidth = 200,
            DataContext = _vm,
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.UpdateChannels)),
            [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedUpdateChannel))
            {
                Mode = BindingMode.TwoWay,
            }
        }));

        sections.Add(new SettingsSection(nameof(Se.Language.Options.Settings.Updates), Se.Language.Options.Settings.Updates, IconNames.CloudDownload, "#d0a24e", updateItems));

        if (_vm.IsFileTypeAssociationsVisible)
        {
            sections.Add(new SettingsSection(nameof(Se.Language.Options.Settings.FileTypeAssociations), Se.Language.Options.Settings.FileTypeAssociations, IconNames.FileCog, "#b98a5a",
            [
                new SettingsItem(string.Empty, () => new ItemsControl
                {
                    DataContext = _vm,
                    // The row has no label, so the list and its check boxes are named here -
                    // NVDA announced "list" and then nameless "check box, checked" (#12087).
                    [AutomationProperties.NameProperty] = Se.Language.Options.Settings.FileTypeAssociations,
                    [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.FileTypeAssociations)),
                    ItemTemplate = new FuncDataTemplate<FileTypeAssociationViewModel>((fileType, _) =>
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 10,
                            Children =
                            {
                                new CheckBox
                                {
                                    [AutomationProperties.NameProperty] = fileType.Extension,
                                    [!ToggleButton.IsCheckedProperty] = new Binding(nameof(FileTypeAssociationViewModel.IsAssociated))
                                    {
                                        Source = fileType, Mode = BindingMode.TwoWay
                                    },
                                },
                                new Image
                                {
                                    Source = new Avalonia.Media.Imaging.Bitmap(
                                        AssetLoader.Open(new Uri(fileType.IconPath))),
                                    Width = 32,
                                    Height = 32,
                                    Margin = new Thickness(2),
                                },
                                new TextBlock
                                {
                                    Text = fileType.Extension,
                                    VerticalAlignment = VerticalAlignment.Center,
                                }
                            }
                        }, true)
                })
            ]));
        }

        sections.Add(new SettingsSection(nameof(Se.Language.Options.Settings.FilesAndLogs), Se.Language.Options.Settings.FilesAndLogs, IconNames.FileMultiple, "#5fa8e0",
        [
            new SettingsItem(Se.Language.Options.Settings.ShowErrorLogFile,
                () => UiUtil.MakeLink(Se.GetErrorLogFilePath(), _vm.ShowErrorLogFileCommand).WithBindEnabed(_vm, nameof(_vm.ExistsErrorLogFile)).WithEllipsis()),
            new SettingsItem(Se.Language.Options.Settings.ShowToolsLogFile,
                () => UiUtil.MakeLink(Se.GetToolsLogFilePath(), _vm.ShowToolsLogFileCommand).WithBindEnabed(_vm, nameof(_vm.ExistsToolsLogFile)).WithEllipsis()),
            new SettingsItem(Se.Language.Options.Settings.WriteToolsLog,
                () => EditorChrome.MakeSwitch(nameof(_vm.WriteToolsLog), null, _vm)) { IsSwitch = true },
            new SettingsItem(Se.Language.Options.Settings.ShowSettingsFile,
                () => UiUtil.MakeLink(Se.GetSettingsFilePath(), _vm.ShowSettingsFileCommand).WithBindEnabed(_vm, nameof(_vm.ExistsSettingsFile)).WithEllipsis()),
        ]));


        return sections;
    }

    private Grid MakeFavoritesGrid(SettingsViewModel vm)
    {
        // List of favorite formats, with buttons to add/remove/move-up/move-down
        var listBox = new ListBox
        {
            DataContext = vm,
            [AutomationProperties.NameProperty] = Se.Language.Options.Settings.FavoriteSubtitleFormats,
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(vm.FavoriteSubtitleFormats)),
            [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(vm.SelectedFavoriteSubtitleFormat)) { Mode = BindingMode.TwoWay },
            ItemTemplate = new FuncDataTemplate<string>((f, _) =>
                new TextBlock { Text = f }, true)
        };

        return MakeFavoritesList(listBox, Se.Language.Options.Settings.FavoriteSubtitleFormats,
            vm.AddFavoriteSubtitleFormatCommand,
            vm.RemoveFavoriteSubtitleFormatCommand,
            vm.MoveUpFavoriteSubtitleFormatCommand,
            vm.MoveDownFavoriteSubtitleFormatCommand);
    }

    private Grid MakeLanguageFavoritesGrid(SettingsViewModel vm)
    {
        // List of favorite languages, with buttons to add/remove/move-up/move-down
        var listBox = new ListBox
        {
            DataContext = vm,
            [AutomationProperties.NameProperty] = Se.Language.Options.Settings.FavoriteLanguages,
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(vm.FavoriteLanguages)),
            [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(vm.SelectedFavoriteLanguage)) { Mode = BindingMode.TwoWay },
            ItemTemplate = new FuncDataTemplate<PickLanguageDisplay>((l, _) =>
                new TextBlock { Text = l?.ToString() }, true)
        };

        return MakeFavoritesList(listBox, Se.Language.Options.Settings.FavoriteLanguages,
            vm.AddFavoriteLanguageCommand,
            vm.RemoveFavoriteLanguageCommand,
            vm.MoveUpFavoriteLanguageCommand,
            vm.MoveDownFavoriteLanguageCommand);
    }

    /// <summary>
    /// A favorites list in a field frame with a column of icon buttons beside it.
    /// </summary>
    private static Grid MakeFavoritesList(ListBox listBox, string listName, IRelayCommand add, IRelayCommand remove, IRelayCommand moveUp, IRelayCommand moveDown)
    {
        listBox.Height = 200;
        listBox.Background = Brushes.Transparent;

        var buttonAdd = EditorChrome.CreateToolButton("fa-solid fa-plus", Se.Language.General.Add, add, 28);
        var buttonRemove = EditorChrome.CreateToolButton("fa-solid fa-minus", Se.Language.General.Remove, remove, 28);
        var buttonMoveUp = EditorChrome.CreateToolButton("fa-solid fa-arrow-up", Se.Language.General.MoveUp, moveUp, 28);
        var buttonMoveDown = EditorChrome.CreateToolButton("fa-solid fa-arrow-down", Se.Language.General.MoveDown, moveDown, 28);
        NameListButtons(listName,
            (buttonAdd, Se.Language.General.Add),
            (buttonRemove, Se.Language.General.Remove),
            (buttonMoveUp, Se.Language.General.MoveUp),
            (buttonMoveDown, Se.Language.General.MoveDown));

        var buttonStack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 2,
            Children = { buttonAdd, buttonRemove, buttonMoveUp, buttonMoveDown }
        };

        // The list is 250 wide where there is room and shrinks with a narrow window, the
        // buttons stay beside it
        var grid = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 250 },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };
        grid.Add(EditorChrome.MakeListFrame(listBox), 0, 0);
        grid.Add(buttonStack, 0, 1);

        return grid;
    }

    /// <summary>
    /// Names the Add/Remove/Move buttons next to a list after that list ("Favorite languages:
    /// Add"). An empty list is not a tab stop, so a screen reader user tabbing from one favorites
    /// list to the next heard a second "Add, Remove, Move up, Move down" with nothing saying
    /// which list it belonged to (#12087).
    /// </summary>
    private static void NameListButtons(string listName, params (Button Button, string Text)[] buttons)
    {
        foreach (var (button, text) in buttons)
        {
            AutomationProperties.SetName(button, $"{listName}: {text}");
        }
    }

    /// <summary>
    /// A "Download" button named after its setting ("Download mpv") with the install status
    /// ("Not installed", a version) as its description - the caption alone told a screen reader
    /// user nothing about what would be downloaded (#12087).
    /// </summary>
    private Button MakeDownloadButton(string settingName, IRelayCommand command, string statusProperty, string? textProperty = null)
    {
        var button = UiUtil.MakeButton(Se.Language.General.Download, command);
        if (textProperty != null)
        {
            button.Bind(Button.ContentProperty, new Binding(textProperty) { Source = _vm });
        }

        AutomationProperties.SetName(button, settingName);
        button.Bind(AutomationProperties.HelpTextProperty, new Binding(statusProperty) { Source = _vm });
        return button;
    }

    private ComboBox MakeFontComboBox(string selectedFontProperty)
    {
        var comboBox = UiUtil.MakeComboBox(_vm.FontNames, _vm, selectedFontProperty);
        // Localize only the display text so the stored font values stay language-independent.
        comboBox.ItemTemplate = new FuncDataTemplate<string>((font, _) => new TextBlock
        {
            Text = font switch
            {
                "Default" => Se.Language.General.Default,
                "System Font" => Se.Language.General.System,
                _ => font,
            },
        });
        return comboBox;
    }

    private Control MakeMpvPreviewSettings(SettingsViewModel vm)
    {
        var labelFontName = SettingsChrome.MakeLabel(Se.Language.General.FontName);
        var comboBoxFontName = UiUtil.MakeComboBox(vm.Fonts, vm, nameof(vm.MpvPreviewFontName)).WithMinWidth(150).WithLabeledBy(labelFontName);
        comboBoxFontName.Classes.Add(StretchInGroupClass);

        var labelFontSize = SettingsChrome.MakeLabel(Se.Language.General.FontSize);
        var numericUpDownFontSize = UiUtil.MakeNumericUpDownOneDecimal(1, 1000, 130, vm, nameof(vm.MpvPreviewFontSize)).WithLabeledBy(labelFontSize);
        numericUpDownFontSize.Increment = 1;

        var switchBold = SettingsChrome.MakeSwitchRow(EditorChrome.MakeSwitch(nameof(vm.MpvPreviewFontBold), null, vm), Se.Language.General.Bold);

        var labelAlignment = SettingsChrome.MakeLabel(Se.Language.General.Alignment);
        var comboBoxAlignment = UiUtil.MakeComboBox(vm.MpvPreviewFontAlignments, vm, nameof(vm.MpvPreviewSelectedFontAlignment)).WithLabeledBy(labelAlignment);
        comboBoxAlignment.Classes.Add(StretchInGroupClass);

        var labelJustify = SettingsChrome.MakeLabel(Se.Language.Options.Settings.TextJustify);
        var comboBoxJustify = UiUtil.MakeComboBox(vm.MpvPreviewJustifyItems, vm, nameof(vm.MpvPreviewSelectedJustify)).WithLabeledBy(labelJustify);
        comboBoxJustify.Classes.Add(StretchInGroupClass);

        var switchUsePositionFromFile = SettingsChrome.MakeSwitchRow(
            EditorChrome.MakeSwitch(nameof(vm.MpvPreviewUsePositionFromFile), null, vm), Se.Language.Options.Settings.UsePositionFromSubtitleFile);

        var labelMargin = SettingsChrome.MakeLabel($"{Se.Language.General.Margin} ({Se.Language.General.Vertical})");
        var numericUpDownMargin = UiUtil.MakeNumericUpDownOneDecimal(0, 1000, 130, vm, nameof(vm.MpvPreviewMarginVertical)).WithLabeledBy(labelMargin);
        numericUpDownMargin.Increment = 1;

        var labelMarginHorizontal = SettingsChrome.MakeLabel($"{Se.Language.General.Margin} ({Se.Language.General.Horizontal})");
        var numericUpDownMarginHorizontal = UiUtil.MakeNumericUpDownOneDecimal(0, 1000, 130, vm, nameof(vm.MpvPreviewMarginHorizontal)).WithLabeledBy(labelMarginHorizontal);
        numericUpDownMarginHorizontal.Increment = 1;

        var switchMarginIsPartOfSubtitleArea = SettingsChrome.MakeSwitchRow(
            EditorChrome.MakeSwitch(nameof(vm.MpvPreviewMarginIsPartOfSubtitleArea), null, vm), Se.Language.Options.Settings.MarginIsPartOfSubtitleArea);

        var labelColorPrimary = SettingsChrome.MakeLabel(Se.Language.Assa.Primary);
        var colorPickerPrimary = UiUtil.MakeColorPickerButton(vm, nameof(vm.MpvPreviewColorPrimary));

        var labelColorOutline = SettingsChrome.MakeLabel(Se.Language.General.Outline);
        var colorPickerOutline = UiUtil.MakeColorPickerButton(vm, nameof(vm.MpvPreviewColorOutline));

        var labelColorShadow = SettingsChrome.MakeLabel(Se.Language.General.Shadow);
        var colorPickerShadow = UiUtil.MakeColorPickerButton(vm, nameof(vm.MpvPreviewColorShadow));

        var labelBorderStyle = SettingsChrome.MakeLabel(Se.Language.General.BorderStyle);
        var comboBoxBorderType = UiUtil.MakeComboBox(vm.MpvPreviewBorderTypes, vm, nameof(vm.MpvPreviewSelectedBorderType)).WithLabeledBy(labelBorderStyle);
        comboBoxBorderType.Classes.Add(StretchInGroupClass);

        var labelOutlineWidth = SettingsChrome.MakeLabel(Se.Language.General.OutlineWidth);
        var numericUpDownOutlineWidth = UiUtil.MakeNumericUpDownOneDecimal(0, 100, 130, vm, nameof(vm.MpvPreviewOutlineWidth)).WithLabeledBy(labelOutlineWidth);
        numericUpDownOutlineWidth.Increment = 0.5m;

        var labelShadowWidth = SettingsChrome.MakeLabel(Se.Language.General.ShadowWidth);
        var numericUpDownShadowWidth = UiUtil.MakeNumericUpDownOneDecimal(0, 100, 130, vm, nameof(vm.MpvPreviewShadowWidth)).WithLabeledBy(labelShadowWidth);
        numericUpDownShadowWidth.Increment = 0.5m;

        // The fields take the rest of the group (a star column), so on a narrow window the combo
        // boxes shrink with it instead of being cut off at the right edge.
        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
            ColumnSpacing = 12,
            RowSpacing = 6,
        };
        for (var i = 0; i < 18; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Auto) });
        }

        grid.Add(labelFontName, 0);
        grid.Add(comboBoxFontName, 0, 1);

        grid.Add(labelFontSize, 1);
        grid.Add(numericUpDownFontSize, 1, 1);

        grid.Add(switchBold, 2, 1);

        grid.Add(labelAlignment, 3);
        grid.Add(comboBoxAlignment, 3, 1);

        grid.Add(labelJustify, 4);
        grid.Add(comboBoxJustify, 4, 1);

        grid.Add(switchUsePositionFromFile, 5, 0, 1, 2);

        grid.Add(labelMargin, 6);
        grid.Add(numericUpDownMargin, 6, 1);

        grid.Add(labelMarginHorizontal, 7);
        grid.Add(numericUpDownMarginHorizontal, 7, 1);

        grid.Add(switchMarginIsPartOfSubtitleArea, 8, 0, 1, 2);

        grid.Add(labelColorPrimary, 9);
        grid.Add(colorPickerPrimary, 9, 1);

        grid.Add(labelColorOutline, 10);
        grid.Add(colorPickerOutline, 10, 1);

        grid.Add(labelColorShadow, 11);
        grid.Add(colorPickerShadow, 11, 1);

        grid.Add(labelBorderStyle, 12);
        grid.Add(comboBoxBorderType, 12, 1);

        grid.Add(labelOutlineWidth, 13);
        grid.Add(numericUpDownOutlineWidth, 13, 1);

        grid.Add(labelShadowWidth, 14);
        grid.Add(numericUpDownShadowWidth, 14, 1);

        var settings = Se.Language.Options.Settings;
        AddActorChoice(15, settings.ShowActorName, nameof(vm.PreviewActorNameIndex),
            [settings.ActorDisplayOff, settings.AboveSubtitle, settings.BeforeSubtitle]);

        var sizeLabel = SettingsChrome.MakeLabel(settings.ActorNameSize);
        grid.Add(sizeLabel, 16);
        grid.Add(UiUtil.MakeNumericUpDownInt(60, 100, 75, 130, vm, nameof(vm.PreviewActorNameSize)).WithLabeledBy(sizeLabel), 16, 1);

        AddActorChoice(17, settings.UseActorColors, nameof(vm.PreviewActorColorsIndex),
            [settings.ActorDisplayOff, settings.ActorNameOnly, settings.SubtitleTextOnly, settings.ActorNameAndText]);

        void AddActorChoice(int row, string caption, string property, string[] items)
        {
            var label = SettingsChrome.MakeLabel(caption);
            var choice = new ComboBox
            {
                ItemsSource = items,
                [!SelectingItemsControl.SelectedIndexProperty] = new Binding(property) { Source = vm, Mode = BindingMode.TwoWay },
            }.WithLabeledBy(label);
            choice.Classes.Add(StretchInGroupClass);
            grid.Add(label, row);
            grid.Add(choice, row, 1);
        }

        foreach (var child in grid.Children)
        {
            if (child is not Grid)
            {
                // The combo boxes as wide as the widest of them, the rest as wide as they are
                if (child.Classes.Contains(StretchInGroupClass))
                {
                    child.MinWidth = 0;
                    child.HorizontalAlignment = HorizontalAlignment.Stretch;
                }
                else
                {
                    child.HorizontalAlignment = HorizontalAlignment.Left;
                }

                child.VerticalAlignment = VerticalAlignment.Center;
            }
        }

        return SettingsChrome.MakeGroupFrame(grid);
    }

    private ComboBox MakeVideoPlayerComboBox()
    {
        var cb = new ComboBox
        {
            Width = 300,
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.VideoPlayers)),
            [!SelectingItemsControl.SelectedItemProperty] =
                new Binding(nameof(_vm.SelectedVideoPlayer)),
            DataContext = _vm,
            ItemTemplate = new FuncDataTemplate<object>((item, _) =>
                new TextBlock
                {
                    [!TextBlock.TextProperty] = new Binding(nameof(VideoPlayerItem.Name)),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                }, true)
        };

        cb.SelectionChanged += (s, e) => _vm.VideoPlayerChanged();

        return cb;
    }

    /// <summary>
    /// Starting points for the "ignore custom tags" pattern (#16163): a client platform's own
    /// markup like &lt;=title&gt;, &lt;@&gt; or &lt;?note&gt;, and every angle-bracket tag SE
    /// does not strip itself. The field stays free text, so any other pattern can be typed.
    /// </summary>
    private static readonly string[] IgnoreTagsRegexPresets =
    [
        string.Empty,
        "<[=?@][^<>]*>",
        @"<[^\s<>][^<>]*>",
    ];

    private ComboBox MakeComboBoxCpsLineLengthStyle()
    {
        var comboBoxCpsLineLengthStyle = new ComboBox
        {
            Width = 250,
            DataContext = _vm,
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.CpsLineLengthStrategies)),
            [!SelectingItemsControl.SelectedItemProperty] =
                new Binding(nameof(_vm.CpsLineLengthStrategy)) { Mode = BindingMode.TwoWay },
            ItemTemplate = new FuncDataTemplate<FormatViewModel>((f, _) =>
                new TextBlock { Text = f?.Name }, true)
        };
        comboBoxCpsLineLengthStyle.SelectionChanged += (s, e) => _vm.RuleValueChanged();
        return comboBoxCpsLineLengthStyle;
    }

    private ComboBox MakeComboBoxTimeCodeMode()
    {
        return new ComboBox
        {
            Width = 250,
            DataContext = _vm,
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.TimeCodeModes)),
            [!SelectingItemsControl.SelectedItemProperty] =
                new Binding(nameof(_vm.SelectedTimeCodeMode)) { Mode = BindingMode.TwoWay },
            ItemTemplate = new FuncDataTemplate<TimeCodeModeDisplay>((f, _) =>
                new TextBlock { Text = f?.Name }, true)
        };
    }

    private ComboBox MakeComboBoxDialogStyle()
    {
        var comboBoxDialogStyle = new ComboBox
        {
            Width = 250,
            DataContext = _vm,
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.DialogStyles)),
            [!SelectingItemsControl.SelectedItemProperty] =
                new Binding(nameof(_vm.DialogStyle)) { Mode = BindingMode.TwoWay },
            ItemTemplate = new FuncDataTemplate<FormatViewModel>((f, _) =>
                new TextBlock { Text = f?.Name }, true)
        };
        comboBoxDialogStyle.SelectionChanged += (s, e) => _vm.RuleValueChanged();
        return comboBoxDialogStyle;
    }

    private ComboBox MakeProfileComboBox()
    {
        var comboBoxProfile = new ComboBox
        {
            Width = 250,
            DataContext = _vm,
            ItemTemplate = new FuncDataTemplate<string>((name, _) =>
                new TextBlock { Text = name == "Default" ? Se.Language.General.Default : name }),
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.Profiles)),
            [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(_vm.SelectedProfile)) { Mode = BindingMode.TwoWay }
        };
        comboBoxProfile.SelectionChanged += (s, e) => _vm.ProfileChanged();
        return comboBoxProfile;
    }

    private ComboBox MakComboBoxContinuationStyleComboBox()
    {
        var comboBoxContinuationStyle = new ComboBox
        {
            Width = 250,
            DataContext = _vm,
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(_vm.ContinuationStyles)),
            [!SelectingItemsControl.SelectedItemProperty] =
                new Binding(nameof(_vm.ContinuationStyle)) { Mode = BindingMode.TwoWay },
            ItemTemplate = new FuncDataTemplate<FormatViewModel>((f, _) =>
                new TextBlock { Text = f?.Name }, true)
        };
        comboBoxContinuationStyle.SelectionChanged += (s, e) => _vm.ContinuationStyleChanged();

        return comboBoxContinuationStyle;
    }

    private static SettingsItem MakeSeparator()
    {
        return new SettingsItem(string.Empty, () => new Label()) { IsSeparator = true };
    }

    private SettingsItem MakeNumericSetting(string label, string bindingProperty)
    {
        return new SettingsItem(label, () => MakeNumericUpDown(bindingProperty));
    }

    private NumericUpDown MakeNumericUpDown(string bindingProperty)
    {
        return new NumericUpDown
        {
            Width = 150,
            [!NumericUpDown.ValueProperty] = new Binding(bindingProperty) { Source = _vm, Mode = BindingMode.TwoWay },
        };
    }

    private SettingsItem MakeNumericSettingInt(string label, string bindingProperty, int? minValue = null, int? maxValue = null)
    {
        return new SettingsItem(label, () => MakeNumericUpDownInt(bindingProperty, minValue, maxValue));
    }

    private NumericUpDown MakeNumericUpDownInt(string bindingProperty, int? minValue = null, int? maxValue = null)
    {
        var nud = new NumericUpDown
        {
            Width = 150,
            FormatString = "F0",
            [!NumericUpDown.ValueProperty] = new Binding(bindingProperty) { Source = _vm, Mode = BindingMode.TwoWay },
        };

        if (minValue.HasValue)
        {
            nud.Minimum = minValue.Value;
        }

        if (maxValue.HasValue)
        {
            nud.Maximum = maxValue.Value;
        }

        return nud;
    }

    private NumericUpDown MakeNumericUpDownInt(string bindingProperty, Action valueChanged)
    {
        var numericUpDown = new NumericUpDown
        {
            Width = 150,
            FormatString = "F0",
            [!NumericUpDown.ValueProperty] = new Binding(bindingProperty) { Source = _vm, Mode = BindingMode.TwoWay },
        };

        numericUpDown.ValueChanged += (s, e) => valueChanged.Invoke();
        return numericUpDown;
    }

    private TextBox MakeProxyCredentialTextBox(string bindingProperty)
    {
        var textBox = UiUtil.MakeTextBox(250, _vm, bindingProperty);
        textBox[!Control.IsEnabledProperty] = new Binding(nameof(_vm.ProxyUseDefaultCredentials))
        {
            Source = _vm,
            Converter = InverseBooleanConverter.Instance,
        };

        return textBox;
    }

    private NumericUpDown MakeNumericUpDown(string bindingProperty, Action valueChanged)
    {
        var numericUpDown = new NumericUpDown
        {
            Width = 150,
            [!NumericUpDown.ValueProperty] = new Binding(bindingProperty) { Source = _vm, Mode = BindingMode.TwoWay },
        };

        numericUpDown.ValueChanged += (s, e) => valueChanged.Invoke();
        return numericUpDown;
    }

    private SettingsItem MakeCheckboxSetting(string label, string bindingProperty, Binding? bindingEnabled = null, string? labelBindingPath = null)
    {
        Control Factory()
        {
            var cb = EditorChrome.MakeSwitch(bindingProperty, null, _vm);

            if (bindingEnabled != null)
            {
                cb[!Control.IsEnabledProperty] = bindingEnabled;
            }

            return cb;
        }

        return labelBindingPath != null
            ? new SettingsItem(label, _vm, labelBindingPath, Factory) { IsSwitch = true }
            : new SettingsItem(label, Factory) { IsSwitch = true };
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);

        Dispatcher.UIThread.Invoke(() =>
        {
            _searchBox.Focus(); // hack to make OnKeyDown work
        });
    }
}
