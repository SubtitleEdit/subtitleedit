using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main.MainHelpers;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.ValueConverters;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

public static class InitMenu
{
    // The shared text size of all windows (#16276).
    private const double MenuFontSize = UiTheme.BaseFontSize;

    public static void Make(MainViewModel vm)
    {
        var l = Se.Language.Main.Menu;

        vm.MenuReopen = new MenuItem
        {
            Header = l.Reopen,
            Command = vm.CommandFileReopenCommand,
        };

        vm.MenuRecentVideos = new MenuItem
        {
            Header = Se.Language.Video.OpenRecentVideo,
        };

        UpdateRecentFiles(vm);
        UpdateRecentVideos(vm);

        var menu = vm.Menu;
        menu.DataContext = vm;
        menu.Items.Clear();
        menu.Opened += (s, e) => DisplayShortcuts(menu, vm);

        // In undocked mode the tool windows are topmost while SE is active (#11971), which
        // covers the menu popups - drop their topmost while a menu is open (#13187/#12899).
        // Ref-counted so a dialog opened from a menu item keeps the suppression alive after
        // the menu itself closes (#13325).
        WindowService.SuspendUndockedTopmostWhileOpen(menu);

        ApplyFontSize(menu);

        menu.Items.Add(new MenuItem
        {
            Name = nameof(l.File),
            Header = l.File,
            Items =
            {
                new MenuItem
                {
                    Header = l.New,
                    Command = vm.CommandFileNewCommand,
                },
                new MenuItem
                {
                    Header = l.NewKeepVideo,
                    Command = vm.CommandFileNewKeepVideoCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.IsVideoLoaded)),
                },
                new MenuItem
                {
                    Header = l.NewWindow,
                    Command = vm.CommandFileNewWindowCommand,
                },
                new MenuItem
                {
                    Header = l.CloseWindow,
                    Command = vm.CommandExitCommand,
                    IsVisible = OperatingSystem.IsLinux(),
                },
                new Separator(),
                new MenuItem
                {
                    Header = l.Open,
                    Command = vm.CommandFileOpenCommand,
                },
                new MenuItem
                {
                    Header = l.OpenKeepVideo,
                    Command = vm.CommandFileOpenKeepVideoCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.IsVideoLoaded)),
                },
                new MenuItem
                {
                    Header = l.OpenOriginal,
                    Command = vm.FileOpenOriginalCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnOriginalText)) { Converter = InverseBooleanConverter.Instance }
                },
                new MenuItem
                {
                    Header = l.EditOriginalSubtitle,
                    Command = vm.ToggleEditOriginalModeCommand,
                    ToggleType = MenuItemToggleType.CheckBox,
                    [!MenuItem.IsCheckedProperty] = new Binding(nameof(vm.IsEditOriginalMode)) { Mode = BindingMode.OneWay },
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnOriginalText))
                },
                new MenuItem
                {
                    Header = l.CloseOriginal,
                    Command = vm.FileCloseOriginalCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.ShowColumnOriginalText))
                },
                new MenuItem
                {
                    Header = l.CloseTranslation,
                    Command = vm.FileCloseTranslationCommand,
                    // Hidden for a read-only original: promoting a reference file to the working
                    // subtitle would save a truncated copy over it (issue #13449).
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.CanEditOriginal))
                },
                vm.MenuReopen,
                new MenuItem
                {
                    Header = l.RestoreAutoBackup,
                    Command = vm.ShowRestoreAutoBackupCommand,
                },
                new Separator(),
                new MenuItem
                {
                    Header = l.Save,
                    Command = vm.CommandFileSaveCommand,
                },
                new MenuItem
                {
                    Header = l.SaveAs,
                    Command = vm.CommandFileSaveAsCommand,
                },
                new MenuItem
                {
                    Header = l.SaveOriginal,
                    Command = vm.CommandFileSaveOriginalCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.CanEditOriginal))
                },
                new MenuItem
                {
                    Header = l.SaveOriginalAs,
                    Command = vm.CommandFileSaveOriginalAsCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.CanEditOriginal))
                },
                new Separator(),
                new MenuItem
                {
                    [!MenuItem.HeaderProperty] = new Binding(nameof(vm.FilePropertiesText)),
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.IsFilePropertiesVisible)),
                    Command = vm.FilePropertiesShowCommand,
                    DataContext = vm,
                },
                new MenuItem
                {
                    Header = l.OpenContainingFolder,
                    Command = vm.OpenContainingFolderCommand,
                },
                new MenuItem
                {
                    Header = l.Compare,
                    Command = vm.ShowCompareCommand,
                },
                new MenuItem
                {
                    Header = l.Statistics,
                    Command = vm.ShowStatisticsCommand,
                },
                new Separator(),
                new MenuItem
                {
                    Name = nameof(l.Import),
                    Header = l.Import,
                    Items =
                    {
                        new MenuItem
                        {
                            Header = Se.Language.File.Import.SubtitleWithManuallyChosenEncodingDotDotDot,
                            Command = vm.ShowImportSubtitleWithManuallyChosenEncodingCommand,
                        },
                        new Separator(),
                        new MenuItem
                        {
                            Header = Se.Language.File.Import.ImageBasedSubtitleForOcrDotDotDot,
                            Command = vm.ImportImageSubtitleForOcrCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Import.DvdSubtitlesDotDotDot,
                            Command = vm.ImportDvdSubtitlesCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Import.ImageBasedSubtitleForEditDotDotDot,
                            Command = vm.ImportImageSubtitleForEditCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Import.ImagesForOcrDotDotDot,
                            Command = vm.ImportImagesCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Import.PlainTextDotDotDot,
                            Command = vm.ImportPlainTextCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Import.CsvXlsxCustomColumnsDotDotDot,
                            Command = vm.ImportCsvXlsxCustomColumnsCommand,
                        },
                        new Separator(),
                        new MenuItem
                        {
                            Header = Se.Language.File.Import.TimeCodesDotDotDot,
                            Command = vm.ImportTimeCodesCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Import.FormattingDotDotDot,
                            Command = vm.ImportStylingCommand,
                        },
                    }
                },
                new MenuItem
                {
                    Name = nameof(l.Export),
                    Header = l.Export,
                    Items =
                    {
                        new MenuItem
                        {
                            Header = Se.Language.General.BluRaySup,
                            Command = vm.ExportBluRaySupCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.General.BdnXml,
                            Command = vm.ExportBdnXmlCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.General.BdnXml8Bit,
                            Command = vm.ExportBdnXml8BitCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.TitleExportImscImage,
                            Command = vm.ExportImscImageCommand,
                        },
                        new MenuItem
                        {
                            Header = new CapMakerPlus().Name,
                            Command = vm.ExportCapMakerPlusCommand,
                        },
                        new MenuItem
                        {
                            Header = CheetahCaption.NameOfFormat,
                            Command = vm.ExportCheetahCaptionCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.TitleExportCheetahCaptionOld,
                            Command = vm.ExportCheetahCaptionOldCommand,
                        },
                        new MenuItem
                        {
                            Header = Cavena890.NameOfFormat,
                            Command = vm.ExportCavena890Command,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.TitleExportDvbTeletext,
                            Command = vm.ExportDvbTeletextCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.TitleExportDCinemaInteropPng,
                            Command = vm.ExportDCinemaInteropPngCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.TitleExportDCinemaSmpte2014Png,
                            Command = vm.ExportDCinemaSmpte2014PngCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.TitleExportDCinemaSmpte2014PngMxf,
                            Command = vm.ExportDCinemaSmpte2014PngMxfCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.TitleExportDCinemaSmpte2014Mxf,
                            Command = vm.ExportDCinemaSmpte2014MxfCommand,
                        },
                        new MenuItem
                        {
                            Header = Ebu.NameOfFormat,
                            Command = vm.ExportEbuStlCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.TitleExportDostPng,
                            Command = vm.ExportDostPngCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.TitleExportDvdSup,
                            Command = vm.ExportDvdSupCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.TitleExportFcpImage,
                            Command = vm.ExportFcpPngCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.General.ImagesWithTimeCode,
                            Command = vm.ExportImagesWithTimeCodeCommand,
                        },
                        new MenuItem
                        {
                            Header = Pac.NameOfFormat,
                            Command = vm.ExportPacCommand,
                        },
                        new MenuItem
                        {
                            Header = new PacUnicode().Name,
                            Command = vm.ExportPacUnicodeCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.TitleExportVobSub,
                            Command = vm.ExportVobSubCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.TitleExportWebVttThumbnails,
                            Command = vm.ExportWebVttThumbnailsCommand,
                        },
                        new Separator(),
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.CustomTextFormatsDotDotDot,
                            Command = vm.ShowExportCustomTextFormatCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.PlainTextDotDotDot,
                            Command = vm.ShowExportPlainTextCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.DialogueListDotDotDot,
                            Command = vm.ShowExportDialogueListCommand,
                        },
                        new MenuItem
                        {
                            Header = Se.Language.File.Export.ForcedLinesOnlyDotDotDot,
                            Command = vm.SaveForcedLinesAsCommand,
                        },
                    }
                },
                new Separator(),
                new MenuItem
                {
                    Header = l.Exit,
                    Command = OperatingSystem.IsLinux() ? vm.CommandQuitApplicationCommand : vm.CommandExitCommand,
                }
            }
        });

        menu.Items.Add(new MenuItem
        {
            Name = nameof(l.Edit),
            Header = l.Edit,
            Items =
            {
                new MenuItem
                {
                    Header = l.Undo,
                    Command = vm.UndoCommand,
                },
                new MenuItem
                {
                    Header = l.Redo,
                    Command = vm.RedoCommand,
                },
                new MenuItem
                {
                    Header = l.ShowHistory,
                    Command = vm.ShowHistoryCommand,
                },
                new Separator(),
                new MenuItem
                {
                    Header = l.Find,
                    Command = vm.ShowFindCommand,
                },
                new MenuItem
                {
                    Header = l.FindNext,
                    Command = vm.FindNextCommand,
                },
                new MenuItem
                {
                    Header = l.Replace,
                    Command = vm.ShowReplaceCommand,
                },
                new MenuItem
                {
                    Header = l.MultipleReplace,
                    Command = vm.ShowMultipleReplaceCommand,
                },
                new MenuItem
                {
                    Header = l.GoToLineNumber,
                    Command = vm.ShowGoToLineCommand,
                },
                new MenuItem
                {
                    Header = l.CommandPalette,
                    Command = vm.ShowCommandPaletteCommand,
                },
                new Separator(),
                new MenuItem
                {
                    Header = l.RightToLeftMode,
                    Command = vm.RightToLeftToggleCommand,
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsRightToLeftEnabled)),
                    Icon = new Optris.Icons.Avalonia.Icon
                    {
                        Value = IconNames.CheckBold,
                        VerticalAlignment = VerticalAlignment.Center,
                    }
                },
                new MenuItem
                {
                    Header = l.RightToLeftMode,
                    Command = vm.RightToLeftToggleCommand,
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsRightToLeftEnabled)) { Converter = InverseBooleanConverter.Instance },
                },
                new MenuItem
                {
                    Header = l.FixRightToLeftViaUnicodeControlCharacters,
                    Command = vm.FixRightToLeftViaUnicodeControlCharactersCommand,
                },
                new MenuItem
                {
                    Header = l.RemoveUnicodeControlCharacters,
                    Command = vm.RemoveUnicodeControlCharactersCommand,
                },
                new MenuItem
                {
                    Header = l.ReverseRightToLeftStartEnd,
                    Command = vm.ReverseRightToLeftStartEndCommand,
                },
                new Separator(),
                new MenuItem
                {
                    Header = l.ModifySelectionDotDotDot,
                    Command = vm.ShowModifySelectionCommand,
                },
                new MenuItem
                {
                    Header = Se.Language.General.InvertSelection,
                    Command = vm.InverseSelectionCommand,
                },
                new MenuItem
                {
                    Header = Se.Language.General.SelectAll,
                    Command = vm.SelectAllLinesCommand,
                },
            }
        });

        var menuItemTools = new MenuItem
        {
            Name = nameof(l.Tools),
            Header = l.Tools,
        };
        menu.Items.Add(menuItemTools);
        var tools = new List<MenuItem>
        {
            new MenuItem
            {
                Header = l.AdjustDurations,
                Command = vm.ShowToolsAdjustDurationsCommand,
            },
            new MenuItem
            {
                Header = l.ApplyDurationLimits,
                Command = vm.ShowApplyDurationLimitsCommand,
            },
            new MenuItem
            {
                Header = l.BatchConvert,
                Command = vm.ShowToolsBatchConvertCommand,
            },
            new MenuItem
            {
                Header = l.BeautifyTimeCodes,
                Command = vm.ShowBeautifyTimeCodesCommand,
            },
            new MenuItem
            {
                Header = l.ImproveTimeCodes,
                Command = vm.ShowImproveTimeCodesCommand,
            },
            new MenuItem
            {
                Header = l.BridgeGaps,
                Command = vm.ShowBridgeGapsCommand,
            },
            new MenuItem
            {
                Header = l.ApplyMinGap,
                Command = vm.ShowApplyMinGapCommand,
            },
            new MenuItem
            {
                Header = l.ChangeCasing,
                Command = vm.ShowToolsChangeCasingCommand,
            },
            new MenuItem
            {
                Header = l.ChangeFormatting,
                Command = vm.ShowToolsChangeFormattingCommand,
            },
            new MenuItem
            {
                Header = l.FixCommonErrors,
                Command = vm.ShowToolsFixCommonErrorsCommand,
            },
            new MenuItem
            {
                Header = Se.Language.Tools.FixMarkup.Title + "...",
                Command = vm.ShowToolsFixMarkupCommand,
            },
            new MenuItem
            {
                Header = l.CheckAndFixNetflixErrors,
                Command = vm.ShowToolsFixNetflixErrorsCommand,
            },
            new MenuItem
            {
                Header = l.ListErrors,
                Command = vm.ListErrorsCommand,
            },
            new MenuItem
            {
                Header = l.AiReview,
                Command = vm.ShowToolsAiReviewCommand,
            },
            new MenuItem
            {
                Header = l.MakeEmptyTranslationFromCurrentSubtitle,
                Command = vm.ToolsMakeEmptyTranslationFromCurrentSubtitleCommand,
            },
            new MenuItem
            {
                Header = l.MergeLinesWithSameText,
                Command = vm.ShowToolsMergeLinesWithSameTextCommand,
            },
            new MenuItem
            {
                Header = l.MergeLinesWithSameTimeCodes,
                Command = vm.ShowToolsMergeLinesWithSameTimeCodesCommand,
            },
            new MenuItem
            {
                Header = l.SplitBreakLongLines,
                Command = vm.ShowToolsSplitBreakLongLinesCommand,
            },
            new MenuItem
            {
                Header = l.MergeShortLines,
                Command = vm.ShowToolsMergeShortLinesCommand,
            },
            new MenuItem
            {
                Header = l.MergeContinuationLines,
                Command = vm.ShowToolsMergeContinuationLinesCommand,
            },
            new MenuItem
            {
                Header = l.SnapAllTimesToFrames,
                Command = vm.SnapAllTimesToFramesCommand,
            },
            new MenuItem
            {
                Header = l.MergeTwoSubtitles,
                Command = vm.ShowToolsMergeTwoSubtitlesCommand,
            },
            new MenuItem
            {
                Header = l.SortSubtitles,
                Command = vm.ShowSortByCommand,
            },
            new MenuItem
            {
                Header = l.Renumber,
                Command = vm.ShowToolsRenumberCommand,
            },
            new MenuItem
            {
                Header = l.RemoveTextForHearingImpaired,
                Command = vm.ShowToolsRemoveTextForHearingImpairedCommand,
            },
            new MenuItem
            {
                Header = l.ConvertActors,
                Command = vm.ShowToolsConvertActorsCommand,
            },
            new MenuItem
            {
                Header = Se.Language.General.RenameActors + "...",
                Command = vm.RenameActorCommand,
                [!Visual.IsVisibleProperty] = new Binding(nameof(vm.HasFormatActor)) { Source = vm },
            },
            new MenuItem
            {
                Header = l.RemoveUnicodeCharacters,
                Command = vm.ShowToolsRemoveUnicodeCharactersCommand,
            },
        };
        foreach (var item in tools.OrderBy(p => p.Header?.ToString()?.Replace("_", string.Empty)))
        {
            menuItemTools.Items.Add(item);
        }
        menuItemTools.Items.Add(new Separator());
        menuItemTools.Items.Add(new MenuItem
        {
            Header = l.JoinSubtitles,
            Command = vm.ShowToolsJoinCommand,
        });
        menuItemTools.Items.Add(new MenuItem
        {
            Header = l.SplitSubtitle,
            Command = vm.ShowToolsSplitCommand,
        });

        vm.MenuPlugins.Header = Se.Language.Plugins.Title;
        vm.MenuPlugins.IsVisible = Se.Settings.Appearance.ShowPluginsMenu;
        UpdatePluginsMenu(vm);
        menu.Items.Add(vm.MenuPlugins);

        menu.Items.Add(new MenuItem
        {
            Name = nameof(l.SpellCheckTitle),
            Header = l.SpellCheckTitle,
            Items =
            {
                new MenuItem
                {
                    Header = l.SpellCheck,
                    Command = vm.ShowSpellCheckCommand,
                },
                new MenuItem
                {
                    Header = l.FindDoubleWords,
                    Command = vm.ShowFindDoubleWordsCommand,
                },
                new MenuItem
                {
                    Header = l.FindDoubleLines,
                    Command = vm.ShowFindDoubleLinesCommand,
                },
                new Separator(),
                new MenuItem
                {
                    Header = l.AddNameToNamesList,
                    Command = vm.ShowAddToNameListCommand,
                },
                new MenuItem
                {
                    Header = l.GetDictionaries,
                    Command = vm.ShowSpellCheckDictionariesCommand,
                },
            }
        });

        var menuItemAudioTracks = new MenuItem
        {
            Header = l.AudioTracks,
        };
        menuItemAudioTracks.Bind(MenuItem.IsVisibleProperty, new Binding(nameof(vm.IsAudioTracksVisible)));
        vm.AudioTraksMenuItem = menuItemAudioTracks;

        var videoMore = new List<MenuItem>
        {
            new MenuItem
            {
                Header = Se.Language.Video.Chapters.ChaptersDotDotDot,
                Command = vm.ShowVideoChaptersCommand,
            },
            new MenuItem
            {
                Header = Se.Language.Video.ReEncodeVideoForBetterSubtitlingDotDotDot,
                Command = vm.VideoReEncodeCommand,
            },
            new MenuItem
            {
                Header = Se.Language.Video.CutVideoDotDotDot,
                Command = vm.VideoCutCommand,
            },
            new MenuItem
            {
                // ACE-Step 1.5 (audio.cpp) music, looped to the video's length.
                Header = Se.Language.Video.BackgroundMusic.GenerateBackgroundMusicDotDotDot,
                Command = vm.ShowVideoBackgroundMusicCommand,
            },
            new MenuItem
            {
                Header = Se.Language.Video.RemoveSwearWords.RemoveSwearWordsDotDotDot,
                Command = vm.ShowVideoRemoveSwearWordsCommand,
            },
            new MenuItem
            {
                Header = Se.Language.Video.TranslateSpeech.TranslateSpeechDotDotDot,
                Command = vm.ShowVideoTranslateSpeechCommand,
            },
            new MenuItem
            {
                Header = Se.Language.Video.RemuxVideoDotDotDot,
                Command = vm.ShowVideoRemuxVideoCommand,
            },
            new MenuItem
            {
                Header = Se.Language.Video.SyncToAudioDotDotDot,
                Command = vm.ShowSyncToAudioCommand,
            },
            new MenuItem
            {
                // Finds who speaks in the video, clones each of them and assigns the cast, so the
                // whole thing can be dubbed in its own voices (#13698).
                Header = Se.Language.Video.TextToSpeech.AutoCastMenuItem,
                Command = vm.ShowVideoAutoCastFromVideoCommand,
            },
            new MenuItem
            {
                Header = Se.Language.Options.Shortcuts.ToggleWaveformToolbar,
                Command = vm.ToggleIsWaveformToolbarVisibleCommand,
                Icon = new Optris.Icons.Avalonia.Icon
                {
                    Value = IconNames.CheckBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsWaveformToolbarVisible)),
                }
            },
            new MenuItem
            {
                Header = Se.Language.Main.Menu.SetVideoOffset,
                [!MenuItem.HeaderProperty] = new Binding(nameof(vm.SetVideoOffsetText)),
                Command = vm.ShowVideoSetOffsetCommand,
            },
            new MenuItem
            {
                Header = l.SmpteTiming,
                Command = vm.ToggleSmpteTimingCommand,
                Icon = new Optris.Icons.Avalonia.Icon
                {
                    Value = IconNames.CheckBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsSmpteTimingEnabled)),
                }
            },
        };

        var menuItemVideoMore = new MenuItem
        {
            Name = nameof(Se.Language.General.More),
            Header = Se.Language.General.More,
            [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.IsVideoLoaded)),
        };

        foreach (var item in videoMore.OrderBy(p => p.Header?.ToString()?.TrimStart('_', ' ')))
        {
            menuItemVideoMore.Items.Add(item);
        }

        menu.Items.Add(new MenuItem
        {
            Name = nameof(l.Video),
            Header = l.Video,
            Items =
            {
                new MenuItem
                {
                    Header = l.OpenVideo,
                    Command = vm.CommandVideoOpenCommand,
                },
                new MenuItem
                {
                    Header = l.OpenVideoFromUrl,
                    Command = vm.ShowVideoOpenFromUrlCommand,
                },
                vm.MenuRecentVideos,
                new MenuItem
                {
                    Header = l.CloseVideoFile,
                    Command = vm.CommandVideoCloseCommand,
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsVideoLoaded)),
                },
                // Same spot and wording as SE4's Video menu, so it can be found by anyone
                // looking for it there (#14389). Only meaningful with a video to draw on.
                // Stays available while a second subtitle is shown: opening again replaces
                // it, so its style can be adjusted without removing it first (#13492).
                new MenuItem
                {
                    Header = Se.Language.Video.OpenSecondarySubtitleOnVideoPlayerDotDotDot,
                    Command = vm.OpenSecondarySubtitleCommand,
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsVideoLoaded)),
                },
                // Re-styles the current second subtitle without the file picker (#15110).
                // Shown whenever there is a second subtitle to edit.
                new MenuItem
                {
                    Header = Se.Language.Video.EditSecondarySubtitleSettingsDotDotDot,
                    Command = vm.EditSecondarySubtitleSettingsCommand,
                    [!Visual.IsVisibleProperty] = new Binding(nameof(vm.IsSubtitleSecondaryVisible)),
                },
                new MenuItem
                {
                    Header = Se.Language.Video.RemoveSecondarySubtitleOnVideoPlayer,
                    Command = vm.ClearSecondarySubtitleCommand,
                    [!Visual.IsVisibleProperty] = new MultiBinding
                    {
                        Converter = BoolConverters.And,
                        Bindings =
                        {
                            new Binding(nameof(vm.IsVideoLoaded)),
                            new Binding(nameof(vm.IsSubtitleSecondaryVisible)),
                        },
                    },
                },
                menuItemAudioTracks,
                new Separator(),
                new MenuItem
                {
                    Header = Se.Language.Video.GoToVideoPositionDotDotDot,
                    Command = vm.ShowGoToVideoPositionCommand,
                },
                new Separator(),
                new MenuItem
                {
                    Header = l.SpeechToText,
                    Command = vm.ShowSpeechToTextWhisperCommand,
                },
                new MenuItem
                {
                    Header = l.TextToSpeech,
                    Command = vm.ShowVideoTextToSpeechCommand,
                },
                new MenuItem
                {
                    Header = Se.Language.Video.TextToSpeech.SpeakFromCurrentLineDotDotDot,
                    Command = vm.SpeakFromCurrentLineCommand,
                },
                new MenuItem
                {
                    Header = Se.Language.Video.TextToSpeech.PlayWithSpeechDotDotDot,
                    Command = vm.PlayWithSpeechCommand,
                },
                new MenuItem
                {
                    Header = Se.Language.Video.TextToSpeech.VoiceManagerMenuItem,
                    Command = vm.ShowVideoVoiceManagerCommand,
                },
                new MenuItem
                {
                    Header = l.VideoOcr,
                    Command = vm.ShowVideoOcrCommand,
                },
                new Separator(),
                new MenuItem
                {
                    Header = l.GenerateBurnIn,
                    Command = vm.ShowVideoBurnInCommand,
                },
                new MenuItem
                {
                    Header = l.GenerateTransparent,
                    Command = vm.ShowVideoTransparentSubtitlesCommand,
                },
                new MenuItem
                {
                    Header = Se.Language.Video.GenerateBlankVideoDotDotDot,
                    Command = vm.VideoGenerateBlankCommand,
                },
                new MenuItem
                {
                    Header = Se.Language.Video.EmbedSubtitlesDotDotDot,
                    Command = vm.VideoEmbedCommand,
                },
                new MenuItem
                {
                    Header = Se.Language.Video.SyncAudioTrackDotDotDot,
                    Command = vm.ShowSyncAudioTrackCommand,
                },
                new Separator(),
                new MenuItem
                {
                    Header = l.GenerateImportShotChanges,
                    Command = vm.ShowShotChangesSubtitlesCommand,
                },
                new MenuItem
                {
                    Header = l.ListShotChanges,
                    Command = vm.ShowShotChangesListCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.ShowShotChangesListMenuItem)),
                },
                new Separator(),
                new MenuItem
                {
                    Header = l.UndockVideoControls,
                    Command = vm.VideoUndockControlsCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.AreVideoControlsUndocked)) {  Converter = InverseBooleanConverter.Instance },
                },
                new MenuItem
                {
                    Header = l.UndockVideoOnly,
                    Command = vm.VideoUndockVideoOnlyCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.AreVideoControlsUndocked)) {  Converter = InverseBooleanConverter.Instance },
                },
                new MenuItem
                {
                    Header = l.UndockWaveformOnly,
                    Command = vm.VideoUndockWaveformOnlyCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.AreVideoControlsUndocked)) {  Converter = InverseBooleanConverter.Instance },
                },
                // With one of the two undocked, the other can still be undocked on its own (#17329).
                new MenuItem
                {
                    Header = l.UndockVideo,
                    Command = vm.VideoUndockVideoOnlyCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.IsUndockModeWaveformOnly)),
                },
                new MenuItem
                {
                    Header = l.UndockWaveform,
                    Command = vm.VideoUndockWaveformOnlyCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.IsUndockModeVideoOnly)),
                },
                new MenuItem
                {
                    Header = l.ToggleSelectSubtitleWhilePlayingCurrentlyOn,
                    Command = vm.ToggleCurrentSubtitleWhilePlayingCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.SelectCurrentSubtitleWhilePlaying)),
                },
                new MenuItem
                {
                    Header = l.ToggleSelectSubtitleWhilePlayingCurrentlyOff,
                    Command = vm.ToggleCurrentSubtitleWhilePlayingCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.SelectCurrentSubtitleWhilePlaying)) {  Converter = InverseBooleanConverter.Instance },
                },
                new MenuItem
                {
                    Header = l.DockVideoControls,
                    Command = vm.VideoRedockControlsCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.AreVideoControlsUndocked)),
                },
                new MenuItem
                {
                    Header = l.DockVideo,
                    Command = vm.VideoDockVideoCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.IsUndockModeBoth)),
                },
                new MenuItem
                {
                    Header = l.DockWaveform,
                    Command = vm.VideoDockWaveformCommand,
                    [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.IsUndockModeBoth)),
                },

                menuItemVideoMore,
            },
        });

        menu.Items.Add(new MenuItem
        {
            Name = nameof(l.Synchronization),
            Header = l.Synchronization,
            Items =
            {
                new MenuItem
                {
                    Header = l.AdjustAllTimes,
                    Command = vm.ShowSyncAdjustAllTimesCommand,
                },
                new MenuItem
                {
                    Header = l.VisualSync,
                    Command = vm.ShowVisualSyncCommand,
                },
                new MenuItem
                {
                    Header = l.PointSync,
                    Command = vm.ShowPointSyncCommand,
                },
                new MenuItem
                {
                    Header = l.PointSyncViaOther,
                    Command = vm.ShowPointSyncViaOtherCommand,
                },
                new MenuItem
                {
                    Header = l.ChangeFrameRate,
                    Command = vm.ShowSyncChangeFrameRateCommand,
                },
                new MenuItem
                {
                    Header = l.ChangeSpeed,
                    Command = vm.ShowSyncChangeSpeedCommand,
                },
            }
        });

        menu.Items.Add(new MenuItem
        {
            Name = nameof(l.Translate),
            Header = l.Translate,
            Items =
            {
                new MenuItem
                {
                    Header = l.AutoTranslate,
                    Command = vm.ShowAutoTranslateCommand,
                },
                new MenuItem
                {
                    Header = l.TranslateViaCopyPaste,
                    Command = vm.ShowTranslateViaCopyPasteCommand,
                },
            }
        });

        menu.Items.Add(new MenuItem
        {
            Name = nameof(l.Options),
            Header = l.Options,
            Items =
            {
                new MenuItem
                {
                    Header = l.Settings,
                    Command = vm.CommandShowSettingsCommand,
                },
                new MenuItem
                {
                    Header = l.Shortcuts,
                    Command = vm.CommandShowSettingsShortcutsCommand,
                },
                new MenuItem
                {
                    Header = l.WordLists,
                    Command = vm.ShowWordListsCommand,
                },
                new MenuItem
                {
                    Header = l.ChooseLanguage,
                    Command = vm.CommandShowSettingsLanguageCommand,
                },
            },
        });

        menu.Items.Add(new MenuItem
        {
            Name = nameof(l.HelpTitle),
            Header = l.HelpTitle,
            Items =
            {
                new MenuItem
                {
                    Header = l.CheckForUpdates,
                    Command = vm.ShowCheckForUpdatesCommand,
                },
                new Separator(),
                new MenuItem
                {
                    Header = l.Help,
                    Command = vm.ShowHelpCommand,
                },
                new MenuItem
                {
                    Header = l.About,
                    Command = vm.ShowAboutCommand,
                },
            }
        });


        var assaTools = new List<MenuItem>
        {
            new MenuItem
            {
                Header = l.AssaProgressBar,
                Command = vm.ShowAssaGenerateProgressBarCommand,
            },
            new MenuItem
            {
                Header = l.AssaChangeResolution,
                Command = vm.ShowAssaChangeResolutionCommand,
            },
            new MenuItem
            {
                Header = l.AssaGenerateBackground,
                Command = vm.ShowAssaGenerateBackgroundCommand,
            },
            new MenuItem
            {
                Header = l.AssaImageColorPicker,
                Command = vm.ShowAssaImageColorPickerCommand,
            },
            new MenuItem
            {
                Header = l.AssaSetPosition,
                Command = vm.ShowAssaSetPositionCommand,
            },
            new MenuItem
            {
                Header = l.AssaApplyAdvancedEffects,
                Command = vm.ShowAssaApplyAdvancedEffectCommand,
            },
            new MenuItem
            {
                Header = l.AssaApplyCustomOverrideTags,
                Command = vm.ShowAssaApplyCustomOverrideTagsCommand,
            },
            new MenuItem
            {
                Header = l.AssaDraw,
                Command = vm.ShowAssaDrawCommand,
            },
            new MenuItem
            {
                Header = l.AssaFontCollector,
                Command = vm.ShowAssaFontCollectorCommand,
            },
            new MenuItem
            {
                Header = l.AssaProperties,
                Command = vm.ShowAssaPropertiesCommand,
            },
            new MenuItem
            {
                Header = l.AssaAttachments,
                Command = vm.ShowAssaAttachmentsCommand,
            },
            new MenuItem
            {
                Header = l.AssaStyles,
                Command = vm.ShowAssaStylesCommand,
            },
        };

        var menuItemAssaTools = new MenuItem
        {
            Name = nameof(l.AssaTools),
            Header = l.AssaTools,
            [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.IsFormatAssa)),
        };

        foreach (var item in assaTools.OrderBy(p => p.Header?.ToString()?.Replace("_", string.Empty)))
        {
            menuItemAssaTools.Items.Add(item);
        }

        menuItemAssaTools.Items.Add(new Separator());
        menuItemAssaTools.Items.Add(new MenuItem
        {
            Header = l.FilterLayersForDisplayDotDotDot,
            Command = vm.ShowPickLayerFilterCommand,
        });

        menu.Items.Add(menuItemAssaTools);

        var menuItemSsaTools = new MenuItem
        {
            Name = nameof(l.SsaTools),
            Header = l.SsaTools,
            [!MenuItem.IsVisibleProperty] = new Binding(nameof(vm.IsFormatSsa)),
        };
        menuItemSsaTools.Items.Add(new MenuItem
        {
            Header = l.AssaStyles,
            Command = vm.ShowSsaStylesCommand,
        });
        menuItemSsaTools.Items.Add(new MenuItem
        {
            Header = l.AssaProperties,
            Command = vm.ShowSsaPropertiesCommand,
        });
        menuItemSsaTools.Items.Add(new MenuItem
        {
            Header = l.AssaAttachments,
            Command = vm.ShowSsaAttachmentsCommand,
        });
        menu.Items.Add(menuItemSsaTools);

        foreach (var parent in menu.Items.OfType<MenuItem>().Where(i => i.Name != null))
        {
            FrequentMenuCommands.Watch(vm, parent, parent.Name!);
            foreach (var child in parent.Items.OfType<MenuItem>().Where(i => i.Name != null))
            {
                FrequentMenuCommands.Watch(vm, child, parent.Name + "/" + child.Name);
            }
        }
    }

    private static void PopulateRecentMenu<T>(
        MenuItem? menu,
        IReadOnlyList<T> items,
        Func<T, (string Header, string ToolTip, ICommand Command, object? Parameter)> itemFactory,
        string clearHeader,
        ICommand clearCommand)
    {
        if (menu == null)
        {
            return;
        }

        menu.Items.Clear();
        if (items.Count > 0)
        {
            foreach (var item in items)
            {
                var (header, tooltip, command, parameter) = itemFactory(item);
                var headerBlock = new TextBlock
                {
                    Text = header,
                    TextTrimming = TextTrimming.PrefixCharacterEllipsis,
                    MaxWidth = 600,
                };
                RightToLeftHelper.KeepLeftToRight(headerBlock);
                var menuItem = new MenuItem
                {
                    Header = headerBlock,
                    Command = command,
                    CommandParameter = parameter,
                    [ToolTip.TipProperty] = tooltip,
                };
                menu.Items.Add(menuItem);
            }

            menu.Items.Add(new Separator());
            var clearItem = new MenuItem
            {
                Header = clearHeader,
                Command = clearCommand,
            };
            menu.Items.Add(clearItem);
            menu.IsVisible = true;
        }
        else
        {
            menu.IsVisible = false;
        }
    }

    /// <summary>
    /// Drops the menu's font one notch below the theme default and tightens each item's
    /// vertical padding - a denser menu reads better when there are this many entries. Re-run
    /// after the settings dialog so a changed font scale (#14812) reaches the main menu without
    /// a restart; UI scale changes re-apply it via <see cref="UiTheme.SetLayoutScale"/>.
    /// </summary>
    public static void ApplyFontSize(Menu menu)
    {
        UiTheme.ApplyDenseMenuStyle(menu, MenuFontSize);
    }

    public static void UpdateRecentFiles(MainViewModel vm)
    {
        var files = Se.Settings.File.RecentFiles.Where(p => Se.Settings.File.ShowRecentFiles && !string.IsNullOrEmpty(p.SubtitleFileName) && System.IO.File.Exists(p.SubtitleFileName)).ToList();
        PopulateRecentMenu(
            vm.MenuReopen,
            files,
            file =>
            {
                var header = file.SubtitleFileName;
                if (!string.IsNullOrEmpty(file.SubtitleFileNameOriginal) && System.IO.File.Exists(file.SubtitleFileNameOriginal))
                {
                    header += " + ";
                    if (System.IO.Path.GetDirectoryName(file.SubtitleFileName) == System.IO.Path.GetDirectoryName(file.SubtitleFileNameOriginal))
                    {
                        header += System.IO.Path.GetFileName(file.SubtitleFileNameOriginal);
                    }
                    else
                    {
                        header += file.SubtitleFileNameOriginal;
                    }
                }
                return (header, header, vm.CommandFileReopenCommand, file);
            },
            Se.Language.Main.Menu.ClearRecentFiles,
            vm.CommandFileClearRecentFilesCommand);
    }

    public static void UpdateRecentVideos(MainViewModel vm)
    {
        var files = Se.Settings.Video.RecentFiles
            .Where(f => Se.Settings.File.ShowRecentFiles && !string.IsNullOrWhiteSpace(f))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        PopulateRecentMenu(
            vm.MenuRecentVideos,
            files,
            file => (file, file, vm.CommandVideoReopenCommand, file),
            Se.Language.Video.ClearRecentVideos,
            vm.CommandVideoClearRecentFilesCommand);
    }

    /// <summary>
    /// (Re)builds the contents of the Plugins menu. Safe to call at runtime, e.g. after
    /// the plugin manager installs, removes, enables, or disables a plugin.
    /// </summary>
    public static void UpdatePluginsMenu(MainViewModel vm)
    {
        vm.MenuPlugins.Items.Clear();

        var enabledPlugins = vm.PluginShortcutEntries;
        if (enabledPlugins.Count == 0)
        {
            vm.MenuPlugins.Items.Add(new MenuItem
            {
                Header = Se.Language.Plugins.NoPluginsInstalled,
                IsEnabled = false,
            });
        }
        else
        {
            // Per-plugin command so the gesture lookup in DisplayShortcuts (by command
            // reference) finds the plugin's own shortcut.
            foreach (var entry in enabledPlugins)
            {
                vm.MenuPlugins.Items.Add(new MenuItem
                {
                    Header = entry.Plugin.DisplayName.Replace("_", "__"), // a single "_" is an access-key marker
                    Command = entry.Command,
                    IsEnabled = entry.Plugin.CanRun,
                });
            }
        }

        vm.MenuPlugins.Items.Add(new Separator());
        vm.MenuPlugins.Items.Add(new MenuItem
        {
            Header = Se.Language.Plugins.ManagePlugins,
            Command = vm.ShowPluginManagerCommand,
        });
    }

    private static void DisplayShortcuts(Menu menu, MainViewModel vm)
    {
        List<ShortCut> availableShortcuts = ShortcutsMain.GetUsedShortcuts(vm);

        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            item.InputGesture = GetKeyGesture(availableShortcuts, item.Command);

            foreach (var subItem in item.Items.OfType<MenuItem>())
            {
                subItem.InputGesture = GetKeyGesture(availableShortcuts, subItem.Command);
            }
        }
    }

    private static KeyGesture? GetKeyGesture(List<ShortCut> availableShortcuts, System.Windows.Input.ICommand? command)
    {
        if (command is IRelayCommand relay)
        {
            foreach (var shortcut in availableShortcuts)
            {
                if (ReferenceEquals(shortcut.Action, relay))
                {
                    return ToKeyGesture(shortcut);
                }
            }
        }

        return null;
    }

    internal static KeyGesture? ToKeyGesture(ShortCut shortcut)
    {
        if (shortcut.Keys == null || shortcut.Keys.Count == 0)
        {
            return null;
        }

        var modifiers = KeyModifiers.None;
        Key? keyValue = null;

        foreach (var key in shortcut.Keys)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            var k = key.Trim();
            var kLower = k.ToLowerInvariant();

            // AltGr is how Windows delivers Ctrl+Alt from the right Alt key
            if (kLower == "altgr")
            {
                modifiers |= KeyModifiers.Control | KeyModifiers.Alt;
                continue;
            }

            // Support combined tokens like "CtrlShift"
            if (kLower.Contains("ctrl") || kLower.Contains("control"))
            {
                modifiers |= KeyModifiers.Control;
            }
            if (kLower.Contains("shift"))
            {
                modifiers |= KeyModifiers.Shift;
            }
            if (kLower.Contains("alt"))
            {
                modifiers |= KeyModifiers.Alt;
            }
            if (kLower.Contains("win") || kLower.Contains("meta"))
            {
                // Map Win/Command to Meta so it renders appropriately across platforms
                modifiers |= KeyModifiers.Meta;
            }

            // If the whole token is not just a modifier, try parse as a key
            var isModifierOnly =
                kLower is "ctrl" or "control" or "shift" or "alt" or "win" or "meta" ||
                kLower == "ctrlshift" || kLower == "ctrlalt" || kLower == "shiftalt" ||
                kLower == "ctrlshiftalt" || kLower == "winshift" || kLower == "winctrl" ||
                kLower == "winalt" || kLower == "winctrlshift" || kLower == "metashift" ||
                kLower == "metactrl" || kLower == "metaalt" || kLower == "metactrlshift";

            if (k is ShortcutManager.CommaSymbol or nameof(PhysicalKey.Comma))
            {
                keyValue = Key.OemComma;
                continue;
            }

            if (!isModifierOnly && Enum.TryParse<Key>(k, ignoreCase: true, out var parsedKey))
            {
                keyValue = parsedKey;
            }
        }

        if (keyValue == null)
        {
            return null;
        }

        return new KeyGesture(keyValue.Value, modifiers);
    }
}