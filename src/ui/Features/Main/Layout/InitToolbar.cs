using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Plugins;
using System;
using System.IO;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

public static class InitToolbar
{
    // When the window is too narrow for both the icons and the right panel, the right
    // panel's items are hidden in this order so they never draw on top of the icons (#15462).
    private const int RankLabels = 1;
    private const int RankFrameRate = 2;
    private const int RankEncoding = 3;
    private const int RankFormatProperties = 4;
    private const int RankFormat = 5;

    public static Border Make(MainViewModel vm)
    {
        var toolbar = CreateToolbar(vm);

        // Exposed as a named tool bar, so a screen reader announces the group on entering it (#12087).
        // With every item switched off in Options > Settings > Toolbar the row is removed, like
        // SE 4 (#17771).
        return new Border
        {
            Child = toolbar,
            Classes = { UiTheme.MainToolbarClassName },
            IsVisible = HasItems(toolbar),
        }.WithAccessibleGroup(Se.Language.General.Toolbar, Avalonia.Automation.Peers.AutomationControlType.ToolBar, landmark: null);
    }

    private static ToolbarPanel CreateToolbar(MainViewModel vm)
    {

        var stackPanelLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 1,
            Margin = new Thickness(2),
            VerticalAlignment = VerticalAlignment.Top,
        };

        var appearance = Se.Settings.Appearance;
        var isLastSeparator = true;
        var languageHints = Se.Language.Main.Toolbar;
        var shortcuts = ShortcutsMain.GetUsedShortcuts(vm);

        if (appearance.ToolbarShowFileNew)
        {
            var shortcut = shortcuts.FirstOrDefault(s => s.Name == nameof(vm.CommandFileNewCommand));
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("New"),
                Command = vm.CommandFileNewCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.NewHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.NewHint, shortcuts, nameof(vm.CommandFileNewCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowFileOpen)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("Open"),
                Command = vm.CommandFileOpenCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.OpenHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.OpenHint, shortcuts, nameof(vm.CommandFileOpenCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowVideoFileOpen)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("OpenVideo"),
                Command = vm.CommandVideoOpenCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.OpenVideoHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.OpenVideoHint, shortcuts, nameof(vm.CommandVideoOpenCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowSave)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("Save"),
                Command = vm.CommandFileSaveCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.SaveHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SaveHint, shortcuts, nameof(vm.CommandFileSaveCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowSaveAs)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("SaveAs"),
                Command = vm.CommandFileSaveAsCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.SaveAsHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SaveAsHint, shortcuts, nameof(vm.CommandFileSaveAsCommand)),
            });
            isLastSeparator = false;
        }

        if (!isLastSeparator)
        {
            stackPanelLeft.Children.Add(MakeSeparator());
            isLastSeparator = true;
        }

        if (appearance.ToolbarShowFind)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("Find"),
                Command = vm.ShowFindCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.FindHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.FindHint, shortcuts, nameof(vm.ShowFindCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowReplace)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("Replace"),
                Command = vm.ShowReplaceCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.ReplaceHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.ReplaceHint, shortcuts, nameof(vm.ShowReplaceCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowMultipleReplace)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("MultipleReplace"),
                Command = vm.ShowMultipleReplaceCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.MultipleReplaceHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.MultipleReplaceHint, shortcuts, nameof(vm.ShowMultipleReplaceCommand)),
            });
            isLastSeparator = false;
        }


        if (!isLastSeparator)
        {
            stackPanelLeft.Children.Add(MakeSeparator());
            isLastSeparator = true;
        }

        if (appearance.ToolbarShowSpellCheck)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("SpellCheck"),
                Command = vm.ShowSpellCheckCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.SpellCheckHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SpellCheckHint, shortcuts, nameof(vm.ShowSpellCheckCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowFixCommonErrors)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("FixCommonErrors"),
                Command = vm.ShowToolsFixCommonErrorsCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.FixCommonErrorsHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.FixCommonErrorsHint, shortcuts, nameof(vm.ShowToolsFixCommonErrorsCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowRemoveTextForHi)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("RemoveTextForHi"),
                Command = vm.ShowToolsRemoveTextForHearingImpairedCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.RemoveTextForHiHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.RemoveTextForHiHint, shortcuts, nameof(vm.ShowToolsRemoveTextForHearingImpairedCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowVisualSync)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("VisualSync"),
                Command = vm.ShowVisualSyncCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.VisualSyncHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.VisualSyncHint, shortcuts, nameof(vm.ShowVisualSyncCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowPointSync)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("PointSync"),
                Command = vm.ShowPointSyncViaOtherCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.PointSyncHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.PointSyncHint, shortcuts, nameof(vm.ShowPointSyncViaOtherCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowAdjustAllTimes)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("AdjustAllTimes"),
                Command = vm.ShowSyncAdjustAllTimesCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.AdjustAllTimesHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.AdjustAllTimesHint, shortcuts, nameof(vm.ShowSyncAdjustAllTimesCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowBeautifyTimeCodes)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("BeautifyTimeCodes"),
                Command = vm.ShowBeautifyTimeCodesCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.BeautifyTimeCodesHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.BeautifyTimeCodesHint, shortcuts, nameof(vm.ShowBeautifyTimeCodesCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowBurnIn)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("BurnIn"),
                Command = vm.ShowVideoBurnInCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.BurnInHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.BurnInHint, shortcuts, nameof(vm.ShowVideoBurnInCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowAutoTranslate)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("AutoTranslate"),
                Command = vm.ToolbarAutoTranslateCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.AutoTranslateHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.AutoTranslateHint, shortcuts, nameof(vm.ShowAutoTranslateCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowSpeechToText)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("SpeechToText"),
                Command = vm.ToolbarSpeechToTextCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.SpeechToTextHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SpeechToTextHint, shortcuts, nameof(vm.ShowSpeechToTextWhisperCommand)),
            });
            isLastSeparator = false;
        }


        if (appearance.ToolbarShowSettings)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("Settings"),
                Command = vm.CommandShowSettingsCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.SettingsHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SettingsHint, shortcuts, nameof(vm.CommandShowSettingsCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowLayout)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("Layout"),
                Command = vm.CommandShowLayoutCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.LayoutHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.LayoutHint, shortcuts, nameof(vm.CommandShowLayoutCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowSourceView)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("SourceView"),
                Command = vm.ShowSourceViewCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = Se.Language.Options.Shortcuts.SourceView,
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(Se.Language.Options.Shortcuts.SourceView + " {0}", shortcuts, nameof(vm.ShowSourceViewCommand)),
            });
            isLastSeparator = false;
        }

        if (appearance.ToolbarShowHelp)
        {
            if (!isLastSeparator)
            {
                stackPanelLeft.Children.Add(MakeSeparator());
                isLastSeparator = true;
            }

            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("Help"),
                Command = vm.ShowHelpCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.HelpHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.HelpHint, shortcuts, nameof(vm.ShowHelpCommand)),
            });
            isLastSeparator = false;
        }

        isLastSeparator = AddPluginButtons(vm, stackPanelLeft, shortcuts, isLastSeparator);

        // The format specific icons below only appear for ASSA/SSA/WebVTT, and each one can be
        // hidden from settings just like the icons above. A format only gets its separator when
        // at least one of its own icons is still enabled.
        var showAssaIcons = appearance.ToolbarShowStyleManager || appearance.ToolbarShowProperties ||
                            appearance.ToolbarShowAttachments || appearance.ToolbarShowAssaDraw;
        var showSsaIcons = appearance.ToolbarShowStyleManager || appearance.ToolbarShowProperties ||
                           appearance.ToolbarShowAttachments;
        var showWebVttIcons = appearance.ToolbarShowStyleManager;

        if (!isLastSeparator)
        {
            if (showAssaIcons)
            {
                var assaSeparator = MakeSeparator();
                stackPanelLeft.Children.Add(assaSeparator);
                assaSeparator.DataContext = vm;
                assaSeparator.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsFormatAssa)) { Mode = BindingMode.OneWay });
            }

            if (showSsaIcons)
            {
                var ssaSeparator = MakeSeparator();
                stackPanelLeft.Children.Add(ssaSeparator);
                ssaSeparator.DataContext = vm;
                ssaSeparator.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsFormatSsa)) { Mode = BindingMode.OneWay });
            }

            if (showWebVttIcons)
            {
                var webVttSeparator = MakeSeparator();
                stackPanelLeft.Children.Add(webVttSeparator);
                webVttSeparator.DataContext = vm;
                webVttSeparator.Bind(Visual.IsVisibleProperty, new Binding(nameof(vm.IsFormatWebVtt)) { Mode = BindingMode.OneWay });
            }

            isLastSeparator = true;
        }

        if (appearance.ToolbarShowStyleManager)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("AssaStyle"),
                Command = vm.ShowYttStylesCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.YttStylesHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.YttStylesHint, shortcuts, nameof(vm.ShowYttStylesCommand)),
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsFormatYtt))
                {
                    Source = vm,
                },
            });

            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("AssaStyle"),
                Command = vm.ShowWebVttStylesCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.WebVttStylesHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.WebVttStylesHint, shortcuts, nameof(vm.ShowWebVttStylesCommand)),
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsFormatWebVtt))
                {
                    Source = vm,
                },
            });

            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("AssaStyle"),
                Command = vm.ShowAssaStylesCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.AssaStylesHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.AssaStylesHint, shortcuts, nameof(vm.ShowAssaStylesCommand)),
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsFormatAssa))
                {
                    Source = vm,
                },
            });

            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("AssaStyle"),
                Command = vm.ShowSsaStylesCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.SsaStylesHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SsaStylesHint, shortcuts, nameof(vm.ShowSsaStylesCommand)),
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsFormatSsa))
                {
                    Source = vm,
                },
            });
        }

        if (appearance.ToolbarShowProperties)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("AssaProperties"),
                Command = vm.ShowSsaPropertiesCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.SsaPropertiesHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SsaPropertiesHint, shortcuts, nameof(vm.ShowSsaPropertiesCommand)),
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsFormatSsa))
                {
                    Source = vm,
                },
            });
        }

        if (appearance.ToolbarShowAttachments)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("AssaAttachments"),
                Command = vm.ShowSsaAttachmentsCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.SsaAttachmentsHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.SsaAttachmentsHint, shortcuts, nameof(vm.ShowSsaAttachmentsCommand)),
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsFormatSsa))
                {
                    Source = vm,
                },
            });
        }

        if (appearance.ToolbarShowProperties)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("AssaProperties"),
                Command = vm.ShowAssaPropertiesCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.AssaPropertiesHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.AssaPropertiesHint, shortcuts, nameof(vm.ShowAssaPropertiesCommand)),
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsFormatAssa))
                {
                    Source = vm,
                },
            });
        }

        if (appearance.ToolbarShowAttachments)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("AssaAttachments"),
                Command = vm.ShowAssaAttachmentsCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.AssaAttachmentsHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.AssaAttachmentsHint, shortcuts, nameof(vm.ShowAssaAttachmentsCommand)),
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsFormatAssa))
                {
                    Source = vm,
                },
            });
        }

        if (appearance.ToolbarShowAssaDraw)
        {
            stackPanelLeft.Children.Add(new Button
            {
                Content = MakeImage("AssaDraw"),
                Command = vm.ShowAssaDrawCommand,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.AssaDrawHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.AssaDrawHint, shortcuts, nameof(vm.ShowAssaDrawCommand)),
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsFormatAssa))
                {
                    Source = vm,
                },
            });
        }

        var stackPanelRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 1,
            Margin = new Thickness(2, 6, 8, 6),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var toolbarPanel = new ToolbarPanel(stackPanelLeft, stackPanelRight);

        if (appearance.ToolbarShowFormat)
        {
            AddFormatControls(vm, toolbarPanel, stackPanelRight);
        }

        if (appearance.ToolbarShowEncoding)
        {
            var labelEncoding = new TextBlock
            {
                Text = Se.Language.General.Encoding,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 3, 0),
            };
            stackPanelRight.Children.Add(labelEncoding);
            toolbarPanel.AddCollapsible(labelEncoding, RankLabels);
            var comboBoxEncoding = new ComboBox
            {
                Width = 200,
                [AutomationProperties.NameProperty] = Se.Language.General.Encoding,
                [!ComboBox.ItemsSourceProperty] = new Binding(nameof(vm.Encodings)),
                [!ComboBox.SelectedItemProperty] = new Binding(nameof(vm.SelectedEncoding)),
                ItemTemplate = new FuncDataTemplate<TextEncoding>((encoding, _) =>
                    new TextBlock { Text = EncodingHelper.GetEncodingLabel(encoding?.DisplayName) }),
                DataContext = vm,
            };
            WindowService.SuspendUndockedTopmostWhileOpen(comboBoxEncoding);
            stackPanelRight.Children.Add(comboBoxEncoding);
            toolbarPanel.AddCollapsible(comboBoxEncoding, RankEncoding);
        }

        if (appearance.ToolbarShowFrameRate)
        {
            var labelFrameRate = new TextBlock
            {
                Text = Se.Language.General.FrameRate,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 3, 0),
            };
            stackPanelRight.Children.Add(labelFrameRate);
            toolbarPanel.AddCollapsible(labelFrameRate, RankLabels);
            // Editable like SE 4, so any rate can be typed - e.g. 1, 2, 5, 10 or 15 fps (#15806).
            // A typed rate is applied on Enter or when focus leaves the combo box.
            var comboBoxFrameRate = new ComboBox
            {
                Width = 110,
                IsEditable = true,
                [AutomationProperties.NameProperty] = Se.Language.General.FrameRate,
                [!ComboBox.ItemsSourceProperty] = new Binding(nameof(vm.FrameRates)),
                [!ComboBox.SelectedItemProperty] = new Binding(nameof(vm.SelectedFrameRate)),
                DataContext = vm,
            };
            WindowService.SuspendUndockedTopmostWhileOpen(comboBoxFrameRate);
            stackPanelRight.Children.Add(comboBoxFrameRate);
            toolbarPanel.AddCollapsible(comboBoxFrameRate, RankFrameRate);
            comboBoxFrameRate.SelectionChanged += vm.ComboBoxFrameRateSelectionChanged;
            UiUtil.OnEditableComboBoxCommit(comboBoxFrameRate, () =>
            {
                vm.CommitTypedFrameRate(comboBoxFrameRate.Text);
                comboBoxFrameRate.Text = vm.SelectedFrameRate; // shows the applied rate, or restores it after invalid input
            }, handleEnter: true);
            comboBoxFrameRate.AddHandler(InputElement.KeyDownEvent, (_, e) =>
            {
                if (e.Key == Key.Escape && !comboBoxFrameRate.IsDropDownOpen && comboBoxFrameRate.Text != vm.SelectedFrameRate)
                {
                    vm.SetSelectedFrameRate(Se.Settings.General.CurrentFrameRate);
                    comboBoxFrameRate.Text = vm.SelectedFrameRate;
                    e.Handled = true;
                }
            }, RoutingStrategies.Bubble, handledEventsToo: true);

            // SE 4 had a "..." button right next to the combo box for reading the frame rate
            // out of a video file without opening it in the player.
            var buttonFrameRateFromVideo = new Button
            {
                Content = "...",
                Command = vm.GetFrameRateFromVideoFileCommand,
                Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center,
                [AutomationProperties.NameProperty] = UiUtil.AccessibleNameFromHint(languageHints.GetFrameRateFromVideoFileHint),
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(languageHints.GetFrameRateFromVideoFileHint, shortcuts),
            };
            stackPanelRight.Children.Add(buttonFrameRateFromVideo);
            toolbarPanel.AddCollapsible(buttonFrameRateFromVideo, RankFrameRate);
        }

        toolbarPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
        toolbarPanel.VerticalAlignment = VerticalAlignment.Center;

        // SE 4 drew toolbar icons as flat, borderless buttons. The Classic theme's
        // global Button style (UiTheme.ApplyWindowsClassicGray) adds a 1px border to
        // every button; this style is scoped to the toolbar panel so it strips the
        // border from the toolbar buttons only - buttons elsewhere keep their border.
        // Pastel's and Sakura's Button styles color the border too, which boxes in every icon.
        if (UiTheme.ThemeName is UiTheme.ThemeNameClassic or UiTheme.ThemeNamePastel or UiTheme.ThemeNameSakura)
        {
            toolbarPanel.Styles.Add(new Style(x => x.OfType<Button>())
            {
                Setters =
                {
                    new Setter(Button.BorderThicknessProperty, new Thickness(0)),
                    new Setter(Button.BorderBrushProperty, Brushes.Transparent),
                },
            });
        }

        return toolbarPanel;
    }

    private static void AddFormatControls(MainViewModel vm, ToolbarPanel toolbarPanel, StackPanel stackPanelRight)
    {
        // One properties/options button for every format with format-specific settings (EBU STL
        // options, DCinema/timed-text/WebVTT properties, ...) - the same dialogs as the File menu's
        // "<format> properties..." item. Placed left of the format selector: the right-aligned
        // panel grows leftwards, so the selector keeps its position when the button appears.
        // Unlike the icons on the left, this one stands among text labels and combo boxes rather
        // than among other icons, where the untouched 32 px artwork reads as oversized - size it
        // to the controls beside it.
        var formatPropertiesImage = MakeImage("Settings");
        formatPropertiesImage.Width = 22;
        formatPropertiesImage.Height = 22;

        var formatPropertiesButton = new Button
        {
            Content = formatPropertiesImage,
            Command = vm.FilePropertiesShowCommand,
            Background = Brushes.Transparent,
            [!AutomationProperties.NameProperty] = new Binding(nameof(vm.FilePropertiesText)) { Source = vm },
            [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsFilePropertiesVisible)) { Source = vm },
        };
        if (Se.Settings.Appearance.ShowHints)
        {
            formatPropertiesButton[!ToolTip.TipProperty] = new Binding(nameof(vm.FilePropertiesText)) { Source = vm };
        }
        // Wrapped, as the button's own visibility is bound to the current format.
        var formatPropertiesHost = new Panel { Children = { formatPropertiesButton } };
        stackPanelRight.Children.Add(formatPropertiesHost);
        toolbarPanel.AddCollapsible(formatPropertiesHost, RankFormatProperties);

        // subtitle formats
        var labelFormat = new TextBlock
        {
            Text = Se.Language.General.Format,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(5, 0, 3, 0),
        };
        stackPanelRight.Children.Add(labelFormat);
        toolbarPanel.AddCollapsible(labelFormat, RankLabels);
        var comboBoxSubtitleFormat = new ComboBox
        {
            Width = 200,
            [AutomationProperties.NameProperty] = Se.Language.General.Format,
            [!ComboBox.ItemsSourceProperty] = new Binding(nameof(vm.SubtitleFormats)),
            [!ComboBox.SelectedItemProperty] = new Binding(nameof(vm.SelectedSubtitleFormat)),
            DataContext = vm,
            ItemTemplate = new FuncDataTemplate<object>((item, _) =>
                new TextBlock
                {
                    [!TextBlock.TextProperty] = new Binding(nameof(SubtitleFormat.Name)),
                    // No fixed width: it cut long names off in the drop-down too, e.g.
                    // "DVD Studio Pro with one space" (#15901). The closed box trims instead.
                    TextTrimming = TextTrimming.CharacterEllipsis,
                }, true)
        };
        WindowService.SuspendUndockedTopmostWhileOpen(comboBoxSubtitleFormat);
        comboBoxSubtitleFormat.SelectionChanged += vm.ComboBoxSubtitleFormatChanged;
        comboBoxSubtitleFormat.KeyDown += vm.ComboBoxSubtitleFormatKeyDown;
        // Tunnel phase so we see the event before ComboBox consumes a left-click to open
        // its dropdown (matters for Mac Ctrl+Click, which Avalonia delivers as left+Ctrl).
        comboBoxSubtitleFormat.AddHandler(InputElement.PointerPressedEvent,
            vm.ComboBoxSubtitleFormatPointerPressed,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);
        stackPanelRight.Children.Add(comboBoxSubtitleFormat);
        toolbarPanel.AddCollapsible(comboBoxSubtitleFormat, RankFormat);
    }

    // Public so other windows (e.g. the spell-check completed dialog) can reuse the exact same
    // themed/recolored toolbar icons using the current theme folder.
    public static Image MakeImage(string image)
    {
        try
        {
            return MakeThemeImage(image);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            // The unpacked theme folder can lag behind the app (an icon added between releases
            // without a version bump made every startup crash here, since version.txt said the
            // folder was current). Repair by re-unpacking Themes.zip and retry once; if the icon
            // is still missing, show a blank image rather than killing the MainView build.
            var filePath = Path.Combine(UiTheme.ImageFolder, image);
            if (Logic.Initializers.ThemeInitializer.TryRepair(filePath))
            {
                try
                {
                    return MakeThemeImage(image);
                }
                catch (Exception retryException)
                {
                    Se.LogError(retryException, $"Theme image \"{filePath}\" still missing after re-unpacking Themes.zip");
                }
            }
            else
            {
                Se.LogError(e, $"Could not load theme image \"{filePath}\"");
            }

            return new Image { Stretch = Stretch.Uniform };
        }
    }

    private static Image MakeThemeImage(string image)
    {
        var result = new Image
        {
            Source = ThemeIcon.LoadForTheme(UiTheme.ImageFolder, image),
            Stretch = Stretch.Uniform,
        };

        if (ThemeIcon.IsSvg(UiTheme.ImageFolder, image))
        {
            result.Width = ThemeIcon.LayoutSize;
            result.Height = ThemeIcon.LayoutSize;
        }

        return result;
    }

    /// <summary>
    /// One button per enabled plugin switched on in Options > Settings > Toolbar, in Plugins-menu
    /// order, behind their own separator. They run the same command as the Plugins menu entry, so
    /// the shortcut in the tooltip and the "No subtitle loaded" check behave the same.
    /// </summary>
    private static bool AddPluginButtons(MainViewModel vm, StackPanel panel, System.Collections.Generic.List<ShortCut> shortcuts, bool isLastSeparator)
    {
        var settings = Se.Settings.Plugins;
        if (settings.ToolbarPluginNames.Count == 0)
        {
            return isLastSeparator;
        }

        var addedAny = false;
        foreach (var entry in vm.PluginShortcutEntries)
        {
            var plugin = entry.Plugin;
            if (!plugin.CanRun || !settings.ToolbarPluginNames.Contains(plugin.Manifest.Name))
            {
                continue;
            }

            if (!isLastSeparator && !addedAny)
            {
                panel.Children.Add(MakeSeparator());
            }

            addedAny = true;
            var hint = string.IsNullOrWhiteSpace(plugin.DisplayDescription)
                ? plugin.DisplayName
                : plugin.DisplayName + Environment.NewLine + plugin.DisplayDescription;
            hint = hint.Replace("{", "{{").Replace("}", "}}") + " {0}";
            panel.Children.Add(new Button
            {
                Content = PluginToolbarIcons.MakeImage(plugin, PluginToolbarIcons.GetIconName(plugin, settings.ToolbarIcons)),
                Command = entry.Command,
                Background = Brushes.Transparent,
                [AutomationProperties.NameProperty] = plugin.DisplayName,
                [ToolTip.TipProperty] = UiUtil.MakeToolTip(hint, shortcuts, entry.ActionName),
            });
            isLastSeparator = false;
        }

        return isLastSeparator;
    }

    /// <summary>
    /// True when the toolbar holds at least one icon or combo box. Format specific icons count
    /// even while the current format hides them, so the row does not jump when the format changes.
    /// </summary>
    public static bool HasItems(Control toolbar)
    {
        return toolbar is Panel panel && panel.Children.OfType<Panel>().Any(p => p.Children.Count > 0);
    }

    private static Border MakeSeparator()
    {
        return new Border
        {
            Width = 1,
            Background = Brushes.Gray,
            Margin = new Thickness(5, 5, 5, 5),
        };
    }
}
