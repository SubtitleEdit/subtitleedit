using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Options.Shortcuts;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Logic;

public static class ShortcutsMain
{
    public static List<ShortCut> GetUsedShortcuts(MainViewModel vm)
    {
        var shortcuts = new List<ShortCut>();

        var keys = Se.Settings.Shortcuts
            .Where(p => !p.ActionName.Contains(' '))
            .GroupBy(p => p.ActionName)
            .Select(g => g.First())
            .ToDictionary(p => p.ActionName, p => p);

        foreach (var shortcut in GetAllAvailableShortcuts(vm))
        {
            if (keys.TryGetValue(shortcut.Name, out var match))
            {
                shortcuts.Add(new ShortCut(shortcut, match));
            }
        }

        return shortcuts;
    }

    public static List<ShortCut> GetAllShortcuts(MainViewModel vm)
    {
        var shortcuts = new List<ShortCut>();
        var keys = Se.Settings.Shortcuts
            .GroupBy(p => p.ActionName)
            .Select(g => g.First())
            .ToDictionary(p => p.ActionName, p => p);
        foreach (var shortcut in GetAllAvailableShortcuts(vm))
        {
            shortcuts.Add(keys.TryGetValue(shortcut.Name, out var match)
                ? new ShortCut(shortcut, match)
                : new ShortCut(shortcut));
        }

        return shortcuts;
    }

    private static void AddShortcut<T>(IList<AvailableShortcut> list, T command, string name, ShortcutCategory category)
    where T : IRelayCommand
    {
        list.Add(new AvailableShortcut(command, name, category));
    }

    private static void AddShortcut<T>(IList<AvailableShortcut> list, T command, string name, ShortcutCategory category, ShortcutGroup group)
    where T : IRelayCommand
    {
        list.Add(new AvailableShortcut(command, name, category) { Group = group });
    }

    // Built on first read rather than in the static initializer: LoadShortcuts() touches this
    // type during the MainViewModel ctor, which used to build all 362 entries (~5-10 ms) on the
    // start-up path, while the only reader is the Options > Shortcuts dialog. Lazy hands out the
    // same Dictionary instance every time, so callers that mutate it in place still work.
    private static readonly Lazy<Dictionary<string, string>> LazyCommandTranslationLookup =
        new Lazy<Dictionary<string, string>>(BuildCommandTranslations);

    public static Dictionary<string, string> CommandTranslationLookup => LazyCommandTranslationLookup.Value;

    // Rebuilds CommandTranslationLookup in place so callers keep their reference to
    // the same dictionary instance. Call after Se.Language has been swapped (e.g.,
    // user changed UI language) so cached display names pick up the new strings.
    public static void ReloadCommandTranslations()
    {
        var fresh = BuildCommandTranslations();
        CommandTranslationLookup.Clear();
        foreach (var kv in fresh)
        {
            CommandTranslationLookup[kv.Key] = kv.Value;
        }
    }

    /// <summary>
    /// Display name for a "surround with" slot: the configured tags when it has any, otherwise just
    /// the slot number - the extra slots from #14232 ship unconfigured.
    /// </summary>
    public static string GetSurroundWithTitle(int slotNumber)
    {
        var left = Se.Settings.GetSurroundLeft(slotNumber);
        var right = Se.Settings.GetSurroundRight(slotNumber);
        return GetSurroundWithTitle(slotNumber, left, right);
    }

    public static string GetSurroundWithTitle(int slotNumber, string left, string right)
    {
        if (string.IsNullOrEmpty(left) && string.IsNullOrEmpty(right))
        {
            return string.Format(Se.Language.Options.Shortcuts.SurroundWithNumberX, slotNumber.ToString());
        }

        return string.Format(Se.Language.Options.Shortcuts.SurroundWithXY, left, right);
    }

    /// <summary>
    /// Step of a "move lines, custom milliseconds" slot (#14789). One value per scope and slot,
    /// shared by the slot's back and forward commands so a nudge is symmetric.
    /// </summary>
    public static int GetMoveLinesCustomMs(MoveLinesScope scope, int slotNumber)
    {
        var g = Se.Settings.General;
        return (scope, slotNumber) switch
        {
            (MoveLinesScope.Selected, 1) => g.MoveSelectedLinesCustom1Ms,
            (MoveLinesScope.Selected, _) => g.MoveSelectedLinesCustom2Ms,
            (MoveLinesScope.SelectedAndForward, 1) => g.MoveSelectedLinesAndForwardCustom1Ms,
            (MoveLinesScope.SelectedAndForward, _) => g.MoveSelectedLinesAndForwardCustom2Ms,
            (MoveLinesScope.All, 1) => g.MoveAllLinesCustom1Ms,
            _ => g.MoveAllLinesCustom2Ms,
        };
    }

    public static void SetMoveLinesCustomMs(MoveLinesScope scope, int slotNumber, int ms)
    {
        var g = Se.Settings.General;
        switch (scope, slotNumber)
        {
            case (MoveLinesScope.Selected, 1): g.MoveSelectedLinesCustom1Ms = ms; break;
            case (MoveLinesScope.Selected, _): g.MoveSelectedLinesCustom2Ms = ms; break;
            case (MoveLinesScope.SelectedAndForward, 1): g.MoveSelectedLinesAndForwardCustom1Ms = ms; break;
            case (MoveLinesScope.SelectedAndForward, _): g.MoveSelectedLinesAndForwardCustom2Ms = ms; break;
            case (MoveLinesScope.All, 1): g.MoveAllLinesCustom1Ms = ms; break;
            default: g.MoveAllLinesCustom2Ms = ms; break;
        }
    }

    public static string GetMoveLinesCustomTitle(MoveLinesScope scope, int slotNumber, bool back)
    {
        return GetMoveLinesCustomTitle(scope, slotNumber, back, GetMoveLinesCustomMs(scope, slotNumber));
    }

    public static string GetMoveLinesCustomTitle(MoveLinesScope scope, int slotNumber, bool back, int ms)
    {
        var l = Se.Language.Options.Shortcuts;
        var format = (scope, back) switch
        {
            (MoveLinesScope.Selected, true) => l.MoveSelectedLinesCustomMsBack,
            (MoveLinesScope.Selected, false) => l.MoveSelectedLinesCustomMsForward,
            (MoveLinesScope.SelectedAndForward, true) => l.MoveSelectedLinesAndForwardCustomMsBack,
            (MoveLinesScope.SelectedAndForward, false) => l.MoveSelectedLinesAndForwardCustomMsForward,
            (MoveLinesScope.All, true) => l.MoveAllLinesCustomMsBack,
            _ => l.MoveAllLinesCustomMsForward,
        };
        return string.Format(format, ms, slotNumber);
    }

    /// <summary>Action name of a custom move slot command, e.g. "MoveAllLinesCustom2BackCommand".</summary>
    public static string GetMoveLinesCustomCommandName(MoveLinesScope scope, int slotNumber, bool back)
    {
        return $"{GetMoveLinesScopeName(scope)}Custom{slotNumber}{(back ? "Back" : "Forward")}Command";
    }

    /// <summary>
    /// Milliseconds of a "move lines" step: slot 0 is the global "X ms" step from Settings > General,
    /// 1 and 2 are the custom-milliseconds slots.
    /// </summary>
    public static int GetMoveLinesMs(MoveLinesScope scope, int slotNumber)
    {
        return slotNumber == 0 ? Se.Settings.General.MoveSelectedLinesStepMs : GetMoveLinesCustomMs(scope, slotNumber);
    }

    /// <summary>Action name of a move command, slot 0 being "X ms", e.g. "MoveAllLinesXMsBackCommand".</summary>
    public static string GetMoveLinesCommandName(MoveLinesScope scope, int slotNumber, bool back)
    {
        return slotNumber == 0
            ? $"{GetMoveLinesScopeName(scope)}XMs{(back ? "Back" : "Forward")}Command"
            : GetMoveLinesCustomCommandName(scope, slotNumber, back);
    }

    /// <summary>The move command for a scope and slot, slot 0 being "X ms" (see <see cref="GetMoveLinesMs"/>).</summary>
    public static IRelayCommand GetMoveLinesCommand(MainViewModel vm, MoveLinesScope scope, int slotNumber, bool back)
    {
        return (scope, slotNumber, back) switch
        {
            (MoveLinesScope.Selected, 0, true) => vm.MoveSelectedLinesXMsBackCommand,
            (MoveLinesScope.Selected, 0, false) => vm.MoveSelectedLinesXMsForwardCommand,
            (MoveLinesScope.Selected, 1, true) => vm.MoveSelectedLinesCustom1BackCommand,
            (MoveLinesScope.Selected, 1, false) => vm.MoveSelectedLinesCustom1ForwardCommand,
            (MoveLinesScope.Selected, _, true) => vm.MoveSelectedLinesCustom2BackCommand,
            (MoveLinesScope.Selected, _, false) => vm.MoveSelectedLinesCustom2ForwardCommand,
            (MoveLinesScope.SelectedAndForward, 0, true) => vm.MoveSelectedLinesAndForwardXMsBackCommand,
            (MoveLinesScope.SelectedAndForward, 0, false) => vm.MoveSelectedLinesAndForwardXMsForwardCommand,
            (MoveLinesScope.SelectedAndForward, 1, true) => vm.MoveSelectedLinesAndForwardCustom1BackCommand,
            (MoveLinesScope.SelectedAndForward, 1, false) => vm.MoveSelectedLinesAndForwardCustom1ForwardCommand,
            (MoveLinesScope.SelectedAndForward, _, true) => vm.MoveSelectedLinesAndForwardCustom2BackCommand,
            (MoveLinesScope.SelectedAndForward, _, false) => vm.MoveSelectedLinesAndForwardCustom2ForwardCommand,
            (MoveLinesScope.All, 0, true) => vm.MoveAllLinesXMsBackCommand,
            (MoveLinesScope.All, 0, false) => vm.MoveAllLinesXMsForwardCommand,
            (MoveLinesScope.All, 1, true) => vm.MoveAllLinesCustom1BackCommand,
            (MoveLinesScope.All, 1, false) => vm.MoveAllLinesCustom1ForwardCommand,
            (MoveLinesScope.All, _, true) => vm.MoveAllLinesCustom2BackCommand,
            _ => vm.MoveAllLinesCustom2ForwardCommand,
        };
    }

    private static string GetMoveLinesScopeName(MoveLinesScope scope)
    {
        return scope switch
        {
            MoveLinesScope.Selected => "MoveSelectedLines",
            MoveLinesScope.SelectedAndForward => "MoveSelectedLinesAndForward",
            _ => "MoveAllLines",
        };
    }

    /// <summary>
    /// Display name for a "search via" slot: the configured name when it has one, otherwise the
    /// URL, otherwise just the slot number - the extra slots ship unconfigured.
    /// </summary>
    public static string GetSearchViaTitle(int slotNumber)
    {
        var name = Se.Settings.GetCustomSearchName(slotNumber);
        var url = Se.Settings.GetCustomSearchUrl(slotNumber);
        return GetSearchViaTitle(slotNumber, name, url);
    }

    public static string GetSearchViaTitle(int slotNumber, string name, string url)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            return string.Format(Se.Language.Options.Shortcuts.SearchViaX, name);
        }

        if (!string.IsNullOrWhiteSpace(url))
        {
            return string.Format(Se.Language.Options.Shortcuts.SearchViaX, url);
        }

        return string.Format(Se.Language.Options.Shortcuts.SearchViaNumberX, slotNumber.ToString());
    }

    private static Dictionary<string, string> BuildCommandTranslations()
    {
        return new Dictionary<string, string>
    {
        { nameof(MainViewModel.DeleteSelectedLinesCommand), Se.Language.Options.Shortcuts.ListDeleteSelection },
        { nameof(MainViewModel.FillSelectedLinesWithClipboardCommand), Se.Language.Options.Shortcuts.FillSelectedLinesWithClipboard },
        { nameof(MainViewModel.DeleteSelectedLinesEverywhereCommand), Se.Language.Options.Shortcuts.DeleteSelectionEverywhere },
        { nameof(MainViewModel.RippleDeleteSelectedLinesCommand), Se.Language.Options.Shortcuts.RippleDeleteSelection },
        { nameof(MainViewModel.DuplicateSelectedLinesCommand), Se.Language.Options.Shortcuts.DuplicateSelectedLines},
        { nameof(MainViewModel.ShowOcrImageCommand), Se.Language.Options.Shortcuts.ShowOcrImage },
        { nameof(MainViewModel.ShowAlignmentPickerCommand), Se.Language.General.Alignment},
        { nameof(MainViewModel.DoAlignmentAn1Command), string.Format(Se.Language.General.AlignmentX, "an1")},
        { nameof(MainViewModel.DoAlignmentAn2Command), string.Format(Se.Language.General.AlignmentX, "an2")},
        { nameof(MainViewModel.DoAlignmentAn3Command), string.Format(Se.Language.General.AlignmentX, "an3")},
        { nameof(MainViewModel.DoAlignmentAn4Command), string.Format(Se.Language.General.AlignmentX, "an4")},
        { nameof(MainViewModel.DoAlignmentAn5Command), string.Format(Se.Language.General.AlignmentX, "an5")},
        { nameof(MainViewModel.DoAlignmentAn6Command), string.Format(Se.Language.General.AlignmentX, "an6")},
        { nameof(MainViewModel.DoAlignmentAn7Command), string.Format(Se.Language.General.AlignmentX, "an7")},
        { nameof(MainViewModel.DoAlignmentAn8Command), string.Format(Se.Language.General.AlignmentX, "an8")},
        { nameof(MainViewModel.DoAlignmentAn9Command), string.Format(Se.Language.General.AlignmentX, "an9")},
        { nameof(MainViewModel.AddOrEditBookmarkCommand), Se.Language.Options.Shortcuts.AddOrEditBookmark},
        { nameof(MainViewModel.ToggleBookmarkSelectedLinesNoTextCommand), Se.Language.Options.Shortcuts.ToggleBookmark},
        { nameof(MainViewModel.ToggleForcedSelectedLinesCommand), Se.Language.Options.Shortcuts.ToggleForcedSelectedLines},
        { nameof(MainViewModel.SaveForcedLinesAsCommand), Se.Language.General.SaveForcedLinesAs},
        { nameof(MainViewModel.ToggleShowColumnForcedCommand), Se.Language.General.ShowForcedColumn},
        { nameof(MainViewModel.CopyTextFromOriginalToTranslationCommand), Se.Language.Options.Shortcuts.CopyTextFromOriginalSelectedLines},
        { nameof(MainViewModel.CopyTextFromTranslationToOriginalCommand), Se.Language.Options.Shortcuts.CopyTextToOriginalSelectedLines},
        { nameof(MainViewModel.SwitchOriginalAndTranslationTextSelectedLinesCommand), Se.Language.Options.Shortcuts.SwitchOriginalAndTranslationSelectedLines},
        { nameof(MainViewModel.MergeOriginalIntoTranslationSelectedLinesCommand), Se.Language.Options.Shortcuts.MergeOriginalIntoTranslationSelectedLines},
        { nameof(MainViewModel.ListBookmarksCommand), Se.Language.General.BookmarksList},
        { nameof(MainViewModel.ClearBookmarksCommand), Se.Language.Options.Shortcuts.ClearBookmarks},
        { nameof(MainViewModel.GoToNextBookmarkCommand), Se.Language.Options.Shortcuts.GoToNextBookmark},
        { nameof(MainViewModel.GoToPreviousBookmarkCommand), Se.Language.Options.Shortcuts.GoToPreviousBookmark},
        { nameof(MainViewModel.GoToNextEmptyLineCommand), Se.Language.Options.Shortcuts.GoToNextEmptyLine},
        { nameof(MainViewModel.OpenDataFolderCommand), Se.Language.Options.Shortcuts.OpenSeDataFolder },
        { nameof(MainViewModel.SetupLikeSe4Command), Se.Language.General.SetUpLikeSubtitleEdit4 },
        { nameof(MainViewModel.ToggleIsWaveformToolbarVisibleCommand), Se.Language.Options.Shortcuts.ToggleWaveformToolbar },
        { nameof(MainViewModel.CycleThemeCommand), Se.Language.Options.Shortcuts.CycleTheme },
        { nameof(MainViewModel.ToggleSubtitleGridFormattingCommand), Se.Language.Options.Shortcuts.ToggleSubtitleGridFormatting },

        // File
        { nameof(MainViewModel.CommandFileOpenCommand), Se.Language.Options.Shortcuts.FileOpen },
        { nameof(MainViewModel.CommandFileOpenKeepVideoCommand), Se.Language.Options.Shortcuts.FileOpenKeepVideo },
        { nameof(MainViewModel.FileOpenOriginalCommand), Se.Language.Options.Shortcuts.FileOpenOriginal },
        { nameof(MainViewModel.FileCloseOriginalCommand), Se.Language.Options.Shortcuts.FileCloseOriginal },
        { nameof(MainViewModel.ToggleTranslationModeCommand), Se.Language.Options.Shortcuts.GeneralToggleTranslationMode },
        { nameof(MainViewModel.ToggleOriginalTextInPreviewCommand), Se.Language.Options.Shortcuts.GeneralToggleTranslationAndOriginalInPreviews },
        { nameof(MainViewModel.FileCloseTranslationCommand), Se.Language.Options.Shortcuts.FileCloseTranslation },
        { nameof(MainViewModel.CommandExitCommand), OperatingSystem.IsLinux() ? Se.Language.Main.Menu.CloseWindow : Se.Language.Options.Shortcuts.FileExit },
        { nameof(MainViewModel.CommandQuitApplicationCommand), Se.Language.Options.Shortcuts.FileExit },
        { nameof(MainViewModel.CommandFileNewCommand), Se.Language.General.New },
        { nameof(MainViewModel.CommandFileNewKeepVideoCommand), Se.Language.Options.Shortcuts.CommandFileNewKeepVideo },
        { nameof(MainViewModel.CommandFileSaveCommand), Se.Language.Options.Shortcuts.FileSave },
        { nameof(MainViewModel.CommandFileSaveAsCommand), Se.Language.Options.Shortcuts.FileSaveAs },
        { nameof(MainViewModel.CommandFileSaveOriginalCommand), Se.Language.Options.Shortcuts.FileSaveOriginal },
        { nameof(MainViewModel.CommandFileSaveOriginalAsCommand), Se.Language.Options.Shortcuts.FileSaveOriginalAs },
        { nameof(MainViewModel.ShowStatisticsCommand), Se.Language.Options.Shortcuts.FileStatistics },
        { nameof(MainViewModel.ShowCompareCommand), Se.Language.Options.Shortcuts.FileCompare },
        { nameof(MainViewModel.ShowRestoreAutoBackupCommand), Se.Language.Options.Shortcuts.RestoreAutoBackup },
        { nameof(MainViewModel.OpenContainingFolderCommand), Se.Language.General.OpenContainingFolder },
        { nameof(MainViewModel.CopySubtitlePathToClipboardCommand), Se.Language.Options.Shortcuts.CopySubtitlePathToClipboard },
        { nameof(MainViewModel.CopySubtitleOriginalPathToClipboardCommand), Se.Language.Options.Shortcuts.CopySubtitleOriginalPathToClipboard },
        { nameof(MainViewModel.ImportTimeCodesCommand), Se.Language.Options.Shortcuts.ImportTimeCodes },
        { nameof(MainViewModel.ShowImportSubtitleWithManuallyChosenEncodingCommand), Se.Language.Options.Shortcuts.ImportSubtitleWithManuallyChosenEncoding },
        { nameof(MainViewModel.ExportBluRaySupCommand), Se.Language.Options.Shortcuts.ExportBluRaySup },
        { nameof(MainViewModel.ShowExportCustomTextFormatCommand), Se.Language.Options.Shortcuts.ExportCustomTextFormat },
        { nameof(MainViewModel.ShowExportPlainTextCommand), Se.Language.Options.Shortcuts.ExportPlainText },
        { nameof(MainViewModel.CopyMsRelativeToCurrentSubtitleLineToClipboardCommand), Se.Language.Options.Shortcuts.CopyMsRelativeToCurrentSubtitleLineToClipboard },

        // Edit
        { nameof(MainViewModel.UndoCommand), Se.Language.General.Undo },
        { nameof(MainViewModel.RedoCommand), Se.Language.General.Redo },
        { nameof(MainViewModel.ShowHistoryCommand), Se.Language.General.ShowHistory },
        { nameof(MainViewModel.ShowFindCommand), Se.Language.General.Find },
        { nameof(MainViewModel.FindNextCommand), Se.Language.General.FindNext },
        { nameof(MainViewModel.FindPreviousCommand), Se.Language.Options.Shortcuts.EditFindPrevious },
        { nameof(MainViewModel.ShowReplaceCommand), Se.Language.General.Replace },
        { nameof(MainViewModel.ShowMultipleReplaceCommand), Se.Language.General.MultipleReplace },
        { nameof(MainViewModel.ShowGoToLineCommand), Se.Language.General.GoToLineNumber },
        { nameof(MainViewModel.ShowCommandPaletteCommand), Se.Language.Main.CommandPaletteTitle },
        { nameof(MainViewModel.RightToLeftToggleCommand), Se.Language.Options.Shortcuts.ToggleRightToLeft },
        { nameof(MainViewModel.ToggleUnicodeControlCharactersCommand), Se.Language.Options.Shortcuts.ToggleUnicodeControlCharacters },
        { nameof(MainViewModel.ReverseRightToLeftStartEndCommand), Se.Language.General.ReverseRightToLeftStartEnd },
        { nameof(MainViewModel.ShowModifySelectionCommand), Se.Language.Options.Shortcuts.ModifySelection },
        { nameof(MainViewModel.SelectAllLinesCommand), Se.Language.General.SelectAll },
        { nameof(MainViewModel.InverseSelectionCommand), Se.Language.Options.Shortcuts.ListInverseSelection },

        // Tools
        { nameof(MainViewModel.ShowToolsAdjustDurationsCommand), Se.Language.Options.Shortcuts.AdjustDurations },
        { nameof(MainViewModel.ShowApplyDurationLimitsCommand), Se.Language.Options.Shortcuts.ApplyDurationLimits },
        { nameof(MainViewModel.ShowToolsBatchConvertCommand), Se.Language.Options.Shortcuts.BatchConvert },
        { nameof(MainViewModel.ShowBridgeGapsCommand), Se.Language.General.BridgeGaps },
        { nameof(MainViewModel.ShowApplyMinGapCommand), Se.Language.Options.Shortcuts.ApplyMinGap },
        { nameof(MainViewModel.ShowToolsChangeCasingCommand), Se.Language.General.ChangeCasing },
        { nameof(MainViewModel.ShowToolsChangeFormattingCommand), Se.Language.General.ChangeFormatting },
        { nameof(MainViewModel.ShowToolsFixCommonErrorsCommand), Se.Language.General.FixCommonErrors },
        { nameof(MainViewModel.ShowToolsFixMarkupCommand), Se.Language.Tools.FixMarkup.Title },
        { nameof(MainViewModel.ShowToolsAiReviewCommand), Se.Language.Tools.AiReview.Title },
        { nameof(MainViewModel.ToolsMakeEmptyTranslationFromCurrentSubtitleCommand), Se.Language.Options.Shortcuts.MakeEmptyTranslationFromCurrentSubtitle },
        { nameof(MainViewModel.ShowToolsMergeLinesWithSameTextCommand), Se.Language.General.MergeLinesWithSameText },
        { nameof(MainViewModel.ShowToolsMergeLinesWithSameTimeCodesCommand), Se.Language.General.MergeLinesWithSameTimeCodes },
        { nameof(MainViewModel.ShowToolsSplitBreakLongLinesCommand), Se.Language.Options.Shortcuts.SplitBreakLongLines },
        { nameof(MainViewModel.ShowToolsMergeShortLinesCommand), Se.Language.Options.Shortcuts.MergeShortLines },
        { nameof(MainViewModel.ShowToolsMergeContinuationLinesCommand), Se.Language.Options.Shortcuts.MergeContinuationLines },
        { nameof(MainViewModel.SnapAllTimesToFramesCommand), Se.Language.Options.Shortcuts.SnapAllTimesToFrames },
        { nameof(MainViewModel.ShowToolsRemoveTextForHearingImpairedCommand), Se.Language.General.RemoveTextForHearingImpaired },
        { nameof(MainViewModel.ShowToolsJoinCommand), Se.Language.Options.Shortcuts.JoinSubtitles },
        { nameof(MainViewModel.ShowToolsSplitCommand), Se.Language.Options.Shortcuts.SplitSubtitle },
        { nameof(MainViewModel.ShowToolsConvertActorsCommand), Se.Language.Main.Menu.ConvertActors },
        { nameof(MainViewModel.ShowToolsMergeTwoSubtitlesCommand), MenuTextToName(Se.Language.Main.Menu.MergeTwoSubtitles) },
        { nameof(MainViewModel.ShowSortByCommand), MenuTextToName(Se.Language.Main.Menu.SortSubtitles) },
        { nameof(MainViewModel.ShowToolsRemoveUnicodeCharactersCommand), MenuTextToName(Se.Language.Main.Menu.RemoveUnicodeCharacters) },
        { nameof(MainViewModel.FilePropertiesShowCommand), Se.Language.Options.Shortcuts.FileFormatProperties },
        { nameof(MainViewModel.ShowAssaFontCollectorCommand), MenuTextToName(Se.Language.Main.Menu.AssaFontCollector) },

        // Spell check
        { nameof(MainViewModel.ShowSpellCheckCommand), Se.Language.Options.Shortcuts.SpellCheck },
        { nameof(MainViewModel.ShowSpellCheckDictionariesCommand), Se.Language.Options.Shortcuts.SpellCheckGetDictionary },
        { nameof(MainViewModel.CommandPickLiveSpellCheckDictionaryCommand), Se.Language.SpellCheck.PickLiveSpellCheckDictionary },

        // Video
        { nameof(MainViewModel.CommandVideoOpenCommand), Se.Language.Options.Shortcuts.OpenVideo },
        { nameof(MainViewModel.ShowVideoOpenFromUrlCommand), Se.Language.Options.Shortcuts.OpenVideoFromUrl },
        { nameof(MainViewModel.CommandVideoCloseCommand), Se.Language.Options.Shortcuts.CloseVideo },
        { nameof(MainViewModel.ShowSpeechToTextWhisperCommand), Se.Language.Options.Shortcuts.SpeechToText },
        { nameof(MainViewModel.ShowVideoTextToSpeechCommand), Se.Language.Options.Shortcuts.TextToSpeech },
        { nameof(MainViewModel.ShowVideoVoiceManagerCommand), Se.Language.Video.TextToSpeech.VoiceManagerTitle },
        { nameof(MainViewModel.SpeakFromCurrentLineCommand), Se.Language.Video.TextToSpeech.SpeakFromCurrentLineTitle },
        { nameof(MainViewModel.PlayWithSpeechCommand), Se.Language.Video.TextToSpeech.PlayWithSpeechTitle },
        { nameof(MainViewModel.ShowVideoOcrCommand), Se.Language.Options.Shortcuts.VideoOcr },
        { nameof(MainViewModel.ShowVideoBurnInCommand), Se.Language.Options.Shortcuts.BurnIn },
        { nameof(MainViewModel.ShowVideoTransparentSubtitlesCommand), Se.Language.Options.Shortcuts.GenerateTransparent },
        { nameof(MainViewModel.ShowShotChangesSubtitlesCommand),  Se.Language.General.GenerateImportShotChanges },
        { nameof(MainViewModel.VideoFullScreenCommand),  Se.Language.Options.Shortcuts.VideoFullScreen },
        { nameof(MainViewModel.VideoFullScreen2Command),  Se.Language.Options.Shortcuts.VideoFullScreen },
        { nameof(MainViewModel.ShowVideoSetOffsetCommand), Se.Language.General.SetVideoOffset },
        { nameof(MainViewModel.ShowVideoRemuxVideoCommand), MenuTextToName(Se.Language.Video.RemuxVideoDotDotDot) },
        { nameof(MainViewModel.ShowVideoBackgroundMusicCommand), Se.Language.Video.BackgroundMusic.Title },
        { nameof(MainViewModel.ShowVideoRemoveSwearWordsCommand), Se.Language.Video.RemoveSwearWords.Title },
        { nameof(MainViewModel.ShowVideoTranslateSpeechCommand), Se.Language.Video.TranslateSpeech.Title },
        { nameof(MainViewModel.ShowSyncToAudioCommand), Se.Language.Video.SyncToAudioTitle },
        { nameof(MainViewModel.ShowSyncAudioTrackCommand), Se.Language.Video.SyncAudioTrackTitle },

        // Sync
        { nameof(MainViewModel.ShowSyncAdjustAllTimesCommand),  Se.Language.Options.Shortcuts.AdjustAllTimes },
        { nameof(MainViewModel.ShowTwoPointSyncCommand), Se.Language.Sync.TwoPointSync },
        { nameof(MainViewModel.ShowVisualSyncCommand),  Se.Language.Options.Shortcuts.VisualSync },
        { nameof(MainViewModel.ShowSyncChangeFrameRateCommand),  Se.Language.General.ChangeFrameRate },
        { nameof(MainViewModel.ShowSyncChangeSpeedCommand),  Se.Language.General.ChangeSpeed },
        { nameof(MainViewModel.ShowPointSyncCommand),  Se.Language.Options.Shortcuts.ShowPointSync },
        { nameof(MainViewModel.ShowPointSyncViaOtherCommand),  Se.Language.Options.Shortcuts.ShowPointSyncViaOther },

        // Translate
        { nameof(MainViewModel.ShowAutoTranslateCommand), Se.Language.General.AutoTranslate },
        { nameof(MainViewModel.ShowTranslateViaCopyPasteCommand), Se.Language.Options.Shortcuts.TranslateViaCopyPaste },

        // Options
        { nameof(MainViewModel.CommandShowSettingsCommand), Se.Language.General.Settings },
        { nameof(MainViewModel.CommandShowSettingsShortcutsCommand), Se.Language.General.Shortcuts },
        { nameof(MainViewModel.ShowWordListsCommand), Se.Language.Options.Shortcuts.WordLists },
        { nameof(MainViewModel.CommandShowSettingsLanguageCommand), Se.Language.Options.Shortcuts.ChooseUiLanguage },


        { nameof(MainViewModel.ShowGoToVideoPositionCommand), Se.Language.Options.Shortcuts.GeneralGoToVideoPosition },
        { nameof(MainViewModel.ToggleLinesItalicOrSelectedTextCommand), Se.Language.Options.Shortcuts.GeneralToggleItalic },
        { nameof(MainViewModel.RecordSpeechToTextBoxCommand), Se.Language.Options.Shortcuts.GeneralRecordSpeechToTextBox },
        { nameof(MainViewModel.ToggleLinesBoldOrSelectedTextCommand), Se.Language.Options.Shortcuts.GeneralToggleBold },
        { nameof(MainViewModel.ToggleLinesUnderlineOrSelectedTextCommand), Se.Language.Options.Shortcuts.GeneralToggleUnderline },
        { nameof(MainViewModel.ToggleLinesBoxOrSelectedTextCommand), Se.Language.Options.Shortcuts.GeneralToggleBox },

        { nameof(MainViewModel.PlayCommand), Se.Language.General.Play },
        { nameof(MainViewModel.PlayNextCommand), Se.Language.General.PlayNext },
        { nameof(MainViewModel.PlayNextFromSelectionCommand), Se.Language.General.PlayNextFromSelection },
        { nameof(MainViewModel.PlayNextAndStopCommand), Se.Language.General.PlayNextAndStop },
        { nameof(MainViewModel.PlayNextAndLoopCommand), Se.Language.General.PlayNextAndLoop },
        { nameof(MainViewModel.PlayPreviousCommand), Se.Language.General.PlayPrevious },
        { nameof(MainViewModel.PlayPreviousFromSelectionCommand), Se.Language.General.PlayPreviousFromSelection },
        { nameof(MainViewModel.PlayPreviousAndStopCommand), Se.Language.General.PlayPreviousAndStop },
        { nameof(MainViewModel.PlayPreviousAndLoopCommand), Se.Language.General.PlayPreviousAndLoop },
        { nameof(MainViewModel.PauseCommand), Se.Language.General.Pause },
        { nameof(MainViewModel.TogglePlayPauseCommand), Se.Language.Options.Shortcuts.TogglePlayPause },
        { nameof(MainViewModel.TogglePlayPause2Command), Se.Language.Options.Shortcuts.TogglePlayPause },

        { nameof(MainViewModel.CommandShowLayoutCommand), Se.Language.Options.Shortcuts.GeneralChooseLayout },

        { nameof(MainViewModel.GoToNextLineCommand), Se.Language.Options.Shortcuts.GeneralGoToNextSubtitle },
        { nameof(MainViewModel.GoToNextSubtitlePlayTranslateCommand), Se.Language.Options.Shortcuts.GeneralGoToNextSubtitlePlayTranslate },
        { nameof(MainViewModel.GoToNextLineCursorAtEndCommand), Se.Language.Options.Shortcuts.GeneralGoToNextSubtitleCursorAtEnd },
        { nameof(MainViewModel.GoToPreviousLineCommand), Se.Language.Options.Shortcuts.GeneralGoToPrevSubtitle },
        { nameof(MainViewModel.GoToPrevSubtitlePlayTranslateCommand), Se.Language.Options.Shortcuts.GeneralGoToPrevSubtitlePlayTranslate },
        { nameof(MainViewModel.GoToFirstLineCommand), Se.Language.Options.Shortcuts.GeneralGoToFirstLine },
        { nameof(MainViewModel.GoToLastLineCommand), Se.Language.Options.Shortcuts.GeneralGoToLastLine },
        { nameof(MainViewModel.GoToNextLineAndSetVideoPositionCommand), Se.Language.Options.Shortcuts.GoToNextLineAndSetVideoPosition },
        { nameof(MainViewModel.GoToPreviousLineAndSetVideoPositionCommand), Se.Language.Options.Shortcuts.GoToPreviousLineAndSetVideoPosition },
        { nameof(MainViewModel.GoToPreviousLineFromVideoPositionCommand), Se.Language.Options.Shortcuts.GoToPreviousLineFromVideoPosition },
        { nameof(MainViewModel.GoToNextLineFromVideoPositionCommand), Se.Language.Options.Shortcuts.GoToNextLineFromVideoPosition },
        { nameof(MainViewModel.VideoGoToPreviousTimeCodeCommand), Se.Language.Options.Shortcuts.VideoGoToPreviousTimeCode },
        { nameof(MainViewModel.VideoGoToNextTimeCodeCommand), Se.Language.Options.Shortcuts.VideoGoToNextTimeCode },

        { nameof(MainViewModel.SaveLanguageFileCommand), Se.Language.Main.SaveLanguageFile },

        { nameof(MainViewModel.UnbreakCommand), Se.Language.General.Unbreak },
        { nameof(MainViewModel.AutoBreakCommand), Se.Language.General.AutoBreak },
        { nameof(MainViewModel.ToggleBreakCommand), Se.Language.Options.Shortcuts.GeneralToggleBreak },
        { nameof(MainViewModel.SplitCommand), Se.Language.General.SplitLine },
        { nameof(MainViewModel.AssistedSplitCommand), Se.Language.General.AssistedSplit },
        { nameof(MainViewModel.AssistedMoveCommand), Se.Language.General.AssistedMove },
        { nameof(MainViewModel.SplitAtVideoPositionCommand), Se.Language.General.SplitLineAtVideoPosition },
        { nameof(MainViewModel.SplitAtTextBoxCursorPositionCommand), Se.Language.General.SplitAtTextBoxCursorPosition },
        { nameof(MainViewModel.SplitAtVideoPositionAndTextBoxCursorPositionCommand), Se.Language.General.SplitLineAtVideoAndTextBoxPosition },
        { nameof(MainViewModel.SplitAtVideoPositionAndPlayCommand), Se.Language.Options.Shortcuts.SplitAtVideoPositionAndPlay },
        { nameof(MainViewModel.SplitAtTextBoxCursorPositionAndPlayCommand), Se.Language.Options.Shortcuts.SplitAtTextBoxCursorPositionAndPlay },
        { nameof(MainViewModel.SplitAtVideoPositionAndTextBoxCursorPositionAndPlayCommand), Se.Language.Options.Shortcuts.SplitAtVideoAndTextBoxPositionAndPlay },
        { nameof(MainViewModel.TextBoxDeleteForwardCommand), Se.Language.Options.Shortcuts.TextBoxDeleteForward },
        { nameof(MainViewModel.TextBoxCutCommand), Se.Language.Options.Shortcuts.TextBoxCut },
        { nameof(MainViewModel.TextBoxCut2Command), Se.Language.Options.Shortcuts.TextBoxCut2 },
        { nameof(MainViewModel.TextBoxPasteCommand), Se.Language.Options.Shortcuts.TextBoxPaste },
        { nameof(MainViewModel.TextBoxPaste2Command), Se.Language.Options.Shortcuts.TextBoxPaste2 },
        { nameof(MainViewModel.TextBoxPasteAndAutoBreakCommand), Se.Language.Options.Shortcuts.TextBoxPasteAndAutoBreak },
        { nameof(MainViewModel.TextBoxCopyCommand), Se.Language.Options.Shortcuts.TextBoxCopy },
        { nameof(MainViewModel.TextBoxCopy2Command), Se.Language.Options.Shortcuts.TextBoxCopy2 },
        { nameof(MainViewModel.TextBoxSelectAllCommand), Se.Language.Options.Shortcuts.TextBoxSelectAll },
        { nameof(MainViewModel.TextBoxRemoveAllFormattingCommand), Se.Language.Options.Shortcuts.TextBoxRemoveAllFormatting },
        { nameof(MainViewModel.TextBoxItalicCommand), Se.Language.Options.Shortcuts.TextBoxItalic },
        { nameof(MainViewModel.TextBoxBoldCommand), Se.Language.Options.Shortcuts.TextBoxBold },
        { nameof(MainViewModel.TextBoxUnderlineCommand), Se.Language.Options.Shortcuts.TextBoxUnderline },
        { nameof(MainViewModel.TextBoxBoxCommand), Se.Language.Options.Shortcuts.TextBoxBox },

        { nameof(MainViewModel.VideoOneFrameBackCommand), Se.Language.General.VideoOneFrameBack },
        { nameof(MainViewModel.VideoOneFrameForwardCommand),  Se.Language.General.VideoOneFrameForward },
        { nameof(MainViewModel.VideoOneFrameBackWithPlayCommand), Se.Language.General.VideoOneFrameBackWithPlay },
        { nameof(MainViewModel.VideoOneFrameForwardWithPlayCommand), Se.Language.General.VideoOneFrameForwardWithPlay },
        // Waveform toolbar seek buttons - reuse the button hint strings ("Seek video backward {0}")
        // with the shortcut placeholder blanked out, same as their automation names in InitWaveform.
        { nameof(MainViewModel.WaveformVideoSeekBackCommand), string.Format(Se.Language.Main.Waveform.SeekBackHint, string.Empty).TrimEnd() },
        { nameof(MainViewModel.WaveformVideoSeekForwardCommand), string.Format(Se.Language.Main.Waveform.SeekForwardHint, string.Empty).TrimEnd() },
        { nameof(MainViewModel.Video100MsBackCommand), Se.Language.General.Video100MsBack },
        { nameof(MainViewModel.Video100MsForwardCommand),  Se.Language.General.Video100MsForward },
        { nameof(MainViewModel.Video500MsBackCommand), Se.Language.General.Video500MsBack },
        { nameof(MainViewModel.Video500MsForwardCommand),  Se.Language.General.Video500MsForward },
        { nameof(MainViewModel.VideoOneSecondBackCommand), Se.Language.General.VideoOneSecondBack },
        { nameof(MainViewModel.VideoOneSecondForwardCommand),  Se.Language.General.VideoOneSecondForward },
        { nameof(MainViewModel.VideoMoveCustom1BackCommand),  string.Format(Se.Language.General.VideoCustom1BackX, Se.Settings.Video.MoveVideoPositionCustom1Back) },
        { nameof(MainViewModel.VideoMoveCustom1ForwardCommand),  string.Format(Se.Language.General.VideoCustom1ForwardX, Se.Settings.Video.MoveVideoPositionCustom1Forward) },
        { nameof(MainViewModel.VideoMoveCustom2BackCommand),  string.Format(Se.Language.General.VideoCustom2BackX, Se.Settings.Video.MoveVideoPositionCustom2Back) },
        { nameof(MainViewModel.VideoMoveCustom2ForwardCommand),  string.Format(Se.Language.General.VideoCustom2ForwardX, Se.Settings.Video.MoveVideoPositionCustom2Forward) },
        { nameof(MainViewModel.VideoMoveCustom3BackCommand),  string.Format(Se.Language.General.VideoCustom3BackX, Se.Settings.Video.MoveVideoPositionCustom3Back) },
        { nameof(MainViewModel.VideoMoveCustom3ForwardCommand),  string.Format(Se.Language.General.VideoCustom3ForwardX, Se.Settings.Video.MoveVideoPositionCustom3Forward) },
        { nameof(MainViewModel.VideoMoveCustom4BackCommand),  string.Format(Se.Language.General.VideoCustom4BackX, Se.Settings.Video.MoveVideoPositionCustom4Back) },
        { nameof(MainViewModel.VideoMoveCustom4ForwardCommand),  string.Format(Se.Language.General.VideoCustom4ForwardX, Se.Settings.Video.MoveVideoPositionCustom4Forward) },
        { nameof(MainViewModel.VideoMoveCustom1BackAndPauseCommand),  string.Format(Se.Language.General.VideoCustom1BackAndPauseX, Se.Settings.Video.MoveVideoPositionCustom1Back) },
        { nameof(MainViewModel.VideoMoveCustom1ForwardAndPauseCommand),  string.Format(Se.Language.General.VideoCustom1ForwardAndPauseX, Se.Settings.Video.MoveVideoPositionCustom1Forward) },
        { nameof(MainViewModel.VideoMoveCustom2BackAndPauseCommand),  string.Format(Se.Language.General.VideoCustom2BackAndPauseX, Se.Settings.Video.MoveVideoPositionCustom2Back) },
        { nameof(MainViewModel.VideoMoveCustom2ForwardAndPauseCommand),  string.Format(Se.Language.General.VideoCustom2ForwardAndPauseX, Se.Settings.Video.MoveVideoPositionCustom2Forward) },
        { nameof(MainViewModel.VideoMoveCustom3BackAndPauseCommand),  string.Format(Se.Language.General.VideoCustom3BackAndPauseX, Se.Settings.Video.MoveVideoPositionCustom3Back) },
        { nameof(MainViewModel.VideoMoveCustom3ForwardAndPauseCommand),  string.Format(Se.Language.General.VideoCustom3ForwardAndPauseX, Se.Settings.Video.MoveVideoPositionCustom3Forward) },
        { nameof(MainViewModel.VideoMoveCustom4BackAndPauseCommand),  string.Format(Se.Language.General.VideoCustom4BackAndPauseX, Se.Settings.Video.MoveVideoPositionCustom4Back) },
        { nameof(MainViewModel.VideoMoveCustom4ForwardAndPauseCommand),  string.Format(Se.Language.General.VideoCustom4ForwardAndPauseX, Se.Settings.Video.MoveVideoPositionCustom4Forward) },

        { nameof(MainViewModel.WaveformSetStartAndOffsetTheRestCommand),  Se.Language.General.SetStartAndOffsetTheRest },
        { nameof(MainViewModel.WaveformSetStartAndOffsetTheWholeSubtitleCommand),  Se.Language.General.SetStartAndOffsetTheWholeSubtitle },
        { nameof(MainViewModel.WaveformSetEndAndOffsetTheRestCommand),  Se.Language.General.SetEndAndOffsetTheRest },
        { nameof(MainViewModel.WaveformSetStartCommand),  Se.Language.General.SetStart },
        { nameof(MainViewModel.WaveformSetStartAndGoToNextCommand),  Se.Language.General.SetStartAndGoToNext },
        { nameof(MainViewModel.WaveformSetStartAndKeepDurationCommand),  Se.Language.General.SetStartAndKeepDuration },
        { nameof(MainViewModel.WaveformSetEndCommand),  Se.Language.General.SetEnd },
        { nameof(MainViewModel.WaveformSetEndAndGoToNextCommand),  Se.Language.General.SetEndAndGoToNext },
        { nameof(MainViewModel.WaveformSetEndAddNewAndGoToNewCommand),  Se.Language.General.SetEndAddNewAndGoToNew },
        { nameof(MainViewModel.WaveformSetEndAddNewAndGoToNewNoFocusTextBoxCommand),  Se.Language.General.SetEndAddNewAndGoToNewNoFocusTextBox },
        { nameof(MainViewModel.DoWaveformCenterCommand),  Se.Language.General.WaveformCenterOnVideoPosition },
        { nameof(MainViewModel.ToggleShotChangesAtVideoPositionCommand),  Se.Language.General.ToggleShotChangesAtVideoPosition },
        { nameof(MainViewModel.GoToPreviousShotChangeCommand),  Se.Language.General.GoToPreviousShotChange },
        { nameof(MainViewModel.GoToNextShotChangeCommand),  Se.Language.General.GoToNextShotChange },
        { nameof(MainViewModel.ShowVideoChaptersCommand),  Se.Language.General.Chapters },
        { nameof(MainViewModel.ToggleChapterAtVideoPositionCommand),  Se.Language.Video.Chapters.ToggleChapterAtVideoPosition },
        { nameof(MainViewModel.GoToPreviousChapterCommand),  Se.Language.Video.Chapters.GoToPreviousChapter },
        { nameof(MainViewModel.GoToNextChapterCommand),  Se.Language.Video.Chapters.GoToNextChapter },
        { nameof(MainViewModel.ExtendSelectedLinesToNextShotChangeOrNextSubtitleCommand),  Se.Language.General.ExtendSelectedLinesToNextShotChangeOrNextSubtitle },
        { nameof(MainViewModel.ExtendSelectedLinesToPreviousShotChangeCommand),  Se.Language.General.ExtendSelectedLinesToPreviousShotChange },
        { nameof(MainViewModel.SnapSelectedLinesToNearestShotChangeCommand),  Se.Language.General.SnapSelectedLinesToNearestShotChange },
        { nameof(MainViewModel.SnapSelectedLinesStartToNextShotChangeCommand),  Se.Language.General.SnapSelectedLinesStartToNextShotChange },
        { nameof(MainViewModel.SnapSelectedLinesEndToPreviousShotChangeCommand),  Se.Language.General.SnapSelectedLinesEndToPreviousShotChange },
        { nameof(MainViewModel.SetInCueToClosestShotChangeLeftGreenZoneCommand),  Se.Language.General.SetInCueToClosestShotChangeLeftGreenZone },
        { nameof(MainViewModel.SetInCueToClosestShotChangeRightGreenZoneCommand),  Se.Language.General.SetInCueToClosestShotChangeRightGreenZone },
        { nameof(MainViewModel.SetOutCueToClosestShotChangeLeftGreenZoneCommand),  Se.Language.General.SetOutCueToClosestShotChangeLeftGreenZone },
        { nameof(MainViewModel.SetOutCueToClosestShotChangeRightGreenZoneCommand),  Se.Language.General.SetOutCueToClosestShotChangeRightGreenZone },
        { nameof(MainViewModel.MoveAllShotChangeOneFrameBackCommand),  Se.Language.General.MoveAllShotChangeOneFrameBack },
        { nameof(MainViewModel.MoveAllShotChangeOneFrameForwardCommand),  Se.Language.General.MoveAllShotChangeOneFrameForward },
        { nameof(MainViewModel.ShowWaveformSeekSilenceCommand),  Se.Language.Options.Shortcuts.SeekSilence },
        { nameof(MainViewModel.SeekSilenceBackCommand),  Se.Language.Options.Shortcuts.SeekSilenceBack },
        { nameof(MainViewModel.SeekSilenceForwardCommand),  Se.Language.Options.Shortcuts.SeekSilenceForward },
        { nameof(MainViewModel.WaveformGuessStartCommand),  Se.Language.Options.Shortcuts.WaveformGuessStart },
        { nameof(MainViewModel.WaveformGuessEndCommand),  Se.Language.Options.Shortcuts.WaveformGuessEnd },
        { nameof(MainViewModel.WaveformGuessStartAndEndCommand),  Se.Language.Options.Shortcuts.WaveformGuessStartAndEnd },
        { nameof(MainViewModel.ShowShotChangesListCommand),  Se.Language.General.ShowShotChangesList },
        { nameof(MainViewModel.VideoUndockControlsCommand),  Se.Language.Options.Shortcuts.UndockVideoControls },
        { nameof(MainViewModel.VideoUndockVideoOnlyCommand),  Se.Language.Options.Shortcuts.UndockVideoOnly },
        { nameof(MainViewModel.VideoUndockWaveformOnlyCommand),  Se.Language.Options.Shortcuts.UndockWaveformOnly },
        { nameof(MainViewModel.VideoRedockControlsCommand),  Se.Language.Options.Shortcuts.RedockVideoControls },
        { nameof(MainViewModel.VideoGenerateBlankCommand),  Se.Language.Options.Shortcuts.GenerateBlankVideo },
        { nameof(MainViewModel.VideoReEncodeCommand),  Se.Language.Options.Shortcuts.ReencodeVideo},
        { nameof(MainViewModel.VideoCutCommand),  Se.Language.Options.Shortcuts.CutVideo},
        { nameof(MainViewModel.CutVideoSelectedLinesCommand),  Se.Language.Options.Shortcuts.CutVideoSelectedLines},
        { nameof(MainViewModel.ResetWaveformZoomAndSpeedCommand),  Se.Language.Waveform.ResetWaveformZoomAndSpeed },
        { nameof(MainViewModel.ExtendSelectedToPreviousCommand),  Se.Language.General.ExtendSelectedToPrevious },
        { nameof(MainViewModel.ExtendSelectedToNextCommand),  Se.Language.General.ExtendSelectedToNext },
        { nameof(MainViewModel.ExtendPreviousEndToSelectedStartCommand),  Se.Language.General.ExtendPreviousEndToSelectedStart },
        { nameof(MainViewModel.ExtendNextStartToSelectedEndCommand),  Se.Language.General.ExtendNextStartToSelectedEnd },
        { nameof(MainViewModel.ToggleLockTimeCodesCommand), Se.Language.Options.Shortcuts.ToggleLockTimeCodes },
        { nameof(MainViewModel.ToggleTimeCodeModeCommand), Se.Language.Options.Shortcuts.ToggleTimeCodeMode },
        { nameof(MainViewModel.ToggleScreenPrivacyCommand), Se.Language.Options.Shortcuts.ToggleScreenPrivacy },
        { nameof(MainViewModel.ShowHelpCommand), Se.Language.General.Help },
        { nameof(MainViewModel.ShowSourceViewCommand), Se.Language.Options.Shortcuts.SourceView },
        { nameof(MainViewModel.MergeWithLineBeforeCommand), Se.Language.General.MergeWithLineBeforeAndAutoBreak },
        { nameof(MainViewModel.MergeWithLineAfterCommand), Se.Language.General.MergeWithLineAfterAndAutoBreak },
        { nameof(MainViewModel.MergeWithLineBeforeKeepBreaksCommand), Se.Language.General.MergeWithLineBeforeKeepBreaks },
        { nameof(MainViewModel.MergeWithLineAfterKeepBreaksCommand), Se.Language.General.MergeWithLineAfterKeepBreaks },
        { nameof(MainViewModel.MergeWithLineAfterAndUnbreakCommand), Se.Language.General.MergeWithLineAfterAndUnbreak },
        { nameof(MainViewModel.MergeWithLineBeforeAsDialogCommand), Se.Language.Options.Shortcuts.MergeWithLineBeforeAsDialog },
        { nameof(MainViewModel.MergeWithLineAfterAsDialogCommand), Se.Language.Options.Shortcuts.MergeWithLineAfterAsDialog },
        { nameof(MainViewModel.ToggleDialogDashesCommand), Se.Language.Options.Shortcuts.ToggleDialogDashes },
        { nameof(MainViewModel.MoveStartOneFrameBackCommand), Se.Language.Options.Shortcuts.MoveStartOneFrameBack },
        { nameof(MainViewModel.MoveStartOneFrameForwardCommand), Se.Language.Options.Shortcuts.MoveStartOneFrameForward },
        { nameof(MainViewModel.MoveEndOneFrameBackCommand), Se.Language.Options.Shortcuts.MoveEndOneFrameBack },
        { nameof(MainViewModel.MoveEndOneFrameForwardCommand), Se.Language.Options.Shortcuts.MoveEndOneFrameForward },
        { nameof(MainViewModel.MoveStartOneFrameBackKeepGapPrevCommand), Se.Language.Options.Shortcuts.MoveStartOneFrameBackKeepGapPrev },
        { nameof(MainViewModel.MoveStartOneFrameForwardKeepGapPrevCommand), Se.Language.Options.Shortcuts.MoveStartOneFrameForwardKeepGapPrev },
        { nameof(MainViewModel.MoveEndOneFrameBackKeepGapNextCommand), Se.Language.Options.Shortcuts.MoveEndOneFrameBackKeepGapNext },
        { nameof(MainViewModel.MoveEndOneFrameForwardKeepGapNextCommand), Se.Language.Options.Shortcuts.MoveEndOneFrameForwardKeepGapNext },
        { nameof(MainViewModel.MoveStartXMsBackCommand), Se.Language.Options.Shortcuts.MoveStartXMsBack },
        { nameof(MainViewModel.MoveStartXMsForwardCommand), Se.Language.Options.Shortcuts.MoveStartXMsForward },
        { nameof(MainViewModel.MoveEndXMsBackCommand), Se.Language.Options.Shortcuts.MoveEndXMsBack },
        { nameof(MainViewModel.MoveEndXMsForwardCommand), Se.Language.Options.Shortcuts.MoveEndXMsForward },
        { nameof(MainViewModel.MoveStartXMsBackPushPreviousCommand), Se.Language.Options.Shortcuts.MoveStartXMsBackPushPrevious },
        { nameof(MainViewModel.MoveEndXMsForwardPushNextCommand), Se.Language.Options.Shortcuts.MoveEndXMsForwardPushNext },
        { nameof(MainViewModel.MoveSelectedLinesXMsBackCommand), Se.Language.Options.Shortcuts.MoveSelectedLinesXMsBack },
        { nameof(MainViewModel.MoveSelectedLinesXMsForwardCommand), Se.Language.Options.Shortcuts.MoveSelectedLinesXMsForward },
        { nameof(MainViewModel.MoveSelectedLinesAndForwardXMsBackCommand), Se.Language.Options.Shortcuts.MoveSelectedLinesAndForwardXMsBack },
        { nameof(MainViewModel.MoveSelectedLinesAndForwardXMsForwardCommand), Se.Language.Options.Shortcuts.MoveSelectedLinesAndForwardXMsForward },
        { nameof(MainViewModel.MoveAllLinesXMsBackCommand), Se.Language.Options.Shortcuts.MoveAllLinesXMsBack },
        { nameof(MainViewModel.MoveAllLinesXMsForwardCommand), Se.Language.Options.Shortcuts.MoveAllLinesXMsForward },
        { nameof(MainViewModel.MoveSelectedLinesOneFrameBackCommand), Se.Language.Options.Shortcuts.MoveSelectedLinesOneFrameBack },
        { nameof(MainViewModel.MoveSelectedLinesOneFrameForwardCommand), Se.Language.Options.Shortcuts.MoveSelectedLinesOneFrameForward },
        { nameof(MainViewModel.MoveSelectedLinesAndForwardOneFrameBackCommand), Se.Language.Options.Shortcuts.MoveSelectedLinesAndForwardOneFrameBack },
        { nameof(MainViewModel.MoveSelectedLinesAndForwardOneFrameForwardCommand), Se.Language.Options.Shortcuts.MoveSelectedLinesAndForwardOneFrameForward },
        { nameof(MainViewModel.MoveAllLinesOneFrameBackCommand), Se.Language.Options.Shortcuts.MoveAllLinesOneFrameBack },
        { nameof(MainViewModel.MoveAllLinesOneFrameForwardCommand), Se.Language.Options.Shortcuts.MoveAllLinesOneFrameForward },
        { nameof(MainViewModel.MoveSelectedLinesCustom1BackCommand), GetMoveLinesCustomTitle(MoveLinesScope.Selected, 1, back: true) },
        { nameof(MainViewModel.MoveSelectedLinesCustom1ForwardCommand), GetMoveLinesCustomTitle(MoveLinesScope.Selected, 1, back: false) },
        { nameof(MainViewModel.MoveSelectedLinesCustom2BackCommand), GetMoveLinesCustomTitle(MoveLinesScope.Selected, 2, back: true) },
        { nameof(MainViewModel.MoveSelectedLinesCustom2ForwardCommand), GetMoveLinesCustomTitle(MoveLinesScope.Selected, 2, back: false) },
        { nameof(MainViewModel.MoveSelectedLinesAndForwardCustom1BackCommand), GetMoveLinesCustomTitle(MoveLinesScope.SelectedAndForward, 1, back: true) },
        { nameof(MainViewModel.MoveSelectedLinesAndForwardCustom1ForwardCommand), GetMoveLinesCustomTitle(MoveLinesScope.SelectedAndForward, 1, back: false) },
        { nameof(MainViewModel.MoveSelectedLinesAndForwardCustom2BackCommand), GetMoveLinesCustomTitle(MoveLinesScope.SelectedAndForward, 2, back: true) },
        { nameof(MainViewModel.MoveSelectedLinesAndForwardCustom2ForwardCommand), GetMoveLinesCustomTitle(MoveLinesScope.SelectedAndForward, 2, back: false) },
        { nameof(MainViewModel.MoveAllLinesCustom1BackCommand), GetMoveLinesCustomTitle(MoveLinesScope.All, 1, back: true) },
        { nameof(MainViewModel.MoveAllLinesCustom1ForwardCommand), GetMoveLinesCustomTitle(MoveLinesScope.All, 1, back: false) },
        { nameof(MainViewModel.MoveAllLinesCustom2BackCommand), GetMoveLinesCustomTitle(MoveLinesScope.All, 2, back: true) },
        { nameof(MainViewModel.MoveAllLinesCustom2ForwardCommand), GetMoveLinesCustomTitle(MoveLinesScope.All, 2, back: false) },
        { nameof(MainViewModel.MergeSelectedLinesCommand), Se.Language.General.MergeSelectedLines },
        { nameof(MainViewModel.MergeSelectedLinesDialogCommand), Se.Language.General.MergeSelectedLinesDialog },
        { nameof(MainViewModel.MergeSelectedLinesBilingualCommand), Se.Language.Options.Shortcuts.GeneralMergeSelectedLinesBilingual },
        { nameof(MainViewModel.MergeSelectedLinesAndUnbreakCommand), Se.Language.Options.Shortcuts.GeneralMergeSelectedLinesAndUnbreak },
        { nameof(MainViewModel.MergeSelectedLinesAndUnbreakCjkCommand), Se.Language.Options.Shortcuts.GeneralMergeSelectedLinesAndUnbreakCjk },
        { nameof(MainViewModel.UnbreakNoSpaceCommand), Se.Language.Options.Shortcuts.GeneralUnbreakNoSpaceCjk },
        { nameof(MainViewModel.ShowColorPickerCommand), Se.Language.General.ChooseColorDotDotDot },
        { nameof(MainViewModel.FetchFirstWordFromNextSubtitleCommand), Se.Language.General.FetchFirstWordFromNextSubtitle },
        { nameof(MainViewModel.WaveformSetEndAndStartOfNextAfterGapCommand), Se.Language.Options.Shortcuts.WaveformSetEndAndStartOfNextAfterGap },
        { nameof(MainViewModel.WaveformSetEndAndStartOfNextAfterGapAndGoToNextCommand), Se.Language.Options.Shortcuts.WaveformSetEndAndStartOfNextAfterGapAndGoToNext },
        { nameof(MainViewModel.WaveformSetStartAndSetEndOfPreviousMinusGapCommand), Se.Language.Options.Shortcuts.WaveformSetStartAndSetEndOfPreviousMinusGap },
        { nameof(MainViewModel.CycleWaveformDrawStyleCommand), Se.Language.Options.Shortcuts.CycleWaveformDrawStyleCommand },
        { nameof(MainViewModel.WaveformHorizontalZoomInCommand), Se.Language.Options.Shortcuts.WaveformHorizontalZoomInCommand },
        { nameof(MainViewModel.WaveformHorizontalZoomOutCommand), Se.Language.Options.Shortcuts.WaveformHorizontalZoomOutCommand },
        { nameof(MainViewModel.WaveformVerticalZoomInCommand), Se.Language.Options.Shortcuts.WaveformVerticalZoomInCommand },
        { nameof(MainViewModel.WaveformVerticalZoomOutCommand), Se.Language.Options.Shortcuts.WaveformVerticalZoomOutCommand },
        { nameof(MainViewModel.MoveLastWordToNextSubtitleCommand), Se.Language.Options.Shortcuts.MoveLastWordToNextSubtitle },
        { nameof(MainViewModel.MoveFirstWordToPreviousSubtitleCommand), Se.Language.General.MoveFirstWordToPreviousSubtitle },
        { nameof(MainViewModel.MoveLastWordFromFirstLineDownCurrentSubtitleCommand), Se.Language.Options.Shortcuts.MoveLastWordFromFirstLineDownCurrentSubtitle },
        { nameof(MainViewModel.MoveFirstWordFromNextLineUpCurrentSubtitleCommand), Se.Language.Options.Shortcuts.MoveFirstWordFromNextLineUpCurrentSubtitle },
        { nameof(MainViewModel.MoveTextFromCursorToNextAndGoToNextCommand), Se.Language.Options.Shortcuts.MoveTextFromCursorToNextAndGoToNext },
        { nameof(MainViewModel.MoveTextFromCursorToNextAndGoToNextAndPlayCommand), Se.Language.Options.Shortcuts.MoveTextFromCursorToNextAndGoToNextAndPlay },
        { nameof(MainViewModel.MoveTextFromCursorToNextAndGoToNextAndPlayAndPauseCommand), Se.Language.Options.Shortcuts.MoveTextFromCursorToNextAndGoToNextAndPlayAndPause },
        { nameof(MainViewModel.MoveTextBeforeCursorToPreviousCommand), Se.Language.Options.Shortcuts.MoveTextBeforeCursorToPrevious },
        { nameof(MainViewModel.ShowCustomErrorRulesCommand), Se.Language.Options.Shortcuts.ShowCustomErrorRules },
        { nameof(MainViewModel.ToggleCustomErrorRulesCommand), Se.Language.Options.Shortcuts.ToggleCustomErrorRules },
        { nameof(MainViewModel.BreakAtFirstSpaceFromCursorCommand), Se.Language.Options.Shortcuts.BreakAtFirstSpaceFromCursor },
        { nameof(MainViewModel.BreakAtFirstSpaceFromCursorAndGoToNextCommand), Se.Language.Options.Shortcuts.BreakAtFirstSpaceFromCursorAndGoToNext },
        { nameof(MainViewModel.ToggleFocusGridAndWaveformCommand), Se.Language.Options.Shortcuts.ToggleFocusGridAndWaveform },
        { nameof(MainViewModel.ToggleFocusTextBoxAndWaveformCommand), Se.Language.Options.Shortcuts.ToggleFocusTextBoxAndWaveform },
        { nameof(MainViewModel.ToggleFocusTextBoxAndSubtitleGridCommand), Se.Language.Options.Shortcuts.ToggleFocusTextBoxAndGrid },
        { nameof(MainViewModel.SubtitleGridCutCommand), Se.Language.Options.Shortcuts.SubtitleGridCut },
        { nameof(MainViewModel.SubtitleGridCopyCommand), Se.Language.Options.Shortcuts.SubtitleGridCopy },
        { nameof(MainViewModel.SubtitleGridPasteCommand), Se.Language.Options.Shortcuts.SubtitleGridPaste },
        { nameof(MainViewModel.ColumnDeleteTextCommand), Se.Language.Options.Shortcuts.ListViewColumnDeleteText },
        { nameof(MainViewModel.ColumnDeleteTextAndShiftCellsUpCommand), Se.Language.Options.Shortcuts.ListViewColumnDeleteTextAndShiftUp },
        { nameof(MainViewModel.ColumnInsertEmptyTextAndShiftCellsDownCommand), Se.Language.Options.Shortcuts.ListViewColumnInsertText },
        { nameof(MainViewModel.ColumnPasteFromClipboardCommand), Se.Language.Options.Shortcuts.ListViewColumnPaste },
        { nameof(MainViewModel.ColumnTextUpCommand), Se.Language.Options.Shortcuts.ListViewColumnTextUp },
        { nameof(MainViewModel.ColumnTextDownCommand), Se.Language.Options.Shortcuts.ListViewColumnTextDown },
        { nameof(MainViewModel.ImportPlainTextCommand), Se.Language.Options.Shortcuts.FileImportPlainText },
        { nameof(MainViewModel.ExportEbuStlCommand), Se.Language.Options.Shortcuts.FileExportEbuStl },
        { nameof(MainViewModel.ExportPacCommand), Se.Language.Options.Shortcuts.FileExportPac },
        { nameof(MainViewModel.FixRightToLeftViaUnicodeControlCharactersCommand), Se.Language.Main.Menu.FixRightToLeftViaUnicodeControlCharacters },
        { nameof(MainViewModel.RemoveUnicodeControlCharactersCommand), Se.Language.Main.Menu.RemoveUnicodeControlCharacters },
        { nameof(MainViewModel.ShowToolsRenumberCommand), Se.Language.Main.Menu.Renumber },
        { nameof(MainViewModel.EvenlyDistributeSelectedLinesCommand), Se.Language.Main.Menu.EvenlyDistributeLines },
        { nameof(MainViewModel.AutoTranslateSelectedLinesCommand), Se.Language.Options.Shortcuts.AutoTranslateSelectedLines },
        { nameof(MainViewModel.AutoTranslateSelectedLinesNoPromptCommand), Se.Language.Options.Shortcuts.AutoTranslateSelectedLinesNoPrompt },
        { nameof(MainViewModel.ShowAssaChangeResolutionCommand), Se.Language.Options.Shortcuts.SetAssaResolution },
        { nameof(MainViewModel.ShowChooseProfileCommand), Se.Language.Options.Shortcuts.ChooseRuleProfile },
        { nameof(MainViewModel.TogglePlaybackSpeedCommand), Se.Language.Options.Shortcuts.TogglePlaybackSpeed },
        { nameof(MainViewModel.PlaybackSlowerCommand), Se.Language.Options.Shortcuts.PlaybackSpeedSlower },
        { nameof(MainViewModel.PlaybackFasterCommand), Se.Language.Options.Shortcuts.PlaybackSpeedFaster },
        { nameof(MainViewModel.VideoSetPositionCurrentSubtitleStartCommand), Se.Language.Options.Shortcuts.SetVideoPositionCurrentSubtitleStart },
        { nameof(MainViewModel.VideoGoToSubtitlePositionAndPauseCommand), Se.Language.Options.Shortcuts.GoToSubtitlePositionAndPause },
        { nameof(MainViewModel.VideoSetPositionCurrentSubtitleEndCommand), Se.Language.Options.Shortcuts.SetVideoPositionCurrentSubtitleEnd },
        { nameof(MainViewModel.ToggleAudioTracksCommand), Se.Language.Options.Shortcuts.ToggleAudioTracks },
        { nameof(MainViewModel.ListErrorsCommand), Se.Language.General.ListErrors },
        { nameof(MainViewModel.GoToPreviousErrorCommand), Se.Language.Options.Shortcuts.GoToPreviousError },
        { nameof(MainViewModel.GoToNextErrorCommand), Se.Language.Options.Shortcuts.GoToNextError },
        { nameof(MainViewModel.ShowAddToNameListCommand), Se.Language.Options.Shortcuts.AddNameToNameList },
        { nameof(MainViewModel.ShowFindDoubleWordsCommand), Se.Language.Options.Shortcuts.FindDoubleWords },
        { nameof(MainViewModel.ShowFindDoubleLinesCommand), Se.Language.Options.Shortcuts.FindDoubleLines },
        { nameof(MainViewModel.SetColor1Command), string.Format(Se.Language.Options.Shortcuts.ColorX, "1") },
        { nameof(MainViewModel.SetColor2Command), string.Format(Se.Language.Options.Shortcuts.ColorX, "2") },
        { nameof(MainViewModel.SetColor3Command), string.Format(Se.Language.Options.Shortcuts.ColorX, "3") },
        { nameof(MainViewModel.SetColor4Command), string.Format(Se.Language.Options.Shortcuts.ColorX, "4") },
        { nameof(MainViewModel.SetColor5Command), string.Format(Se.Language.Options.Shortcuts.ColorX, "5") },
        { nameof(MainViewModel.SetColor6Command), string.Format(Se.Language.Options.Shortcuts.ColorX, "6") },
        { nameof(MainViewModel.SetColor7Command), string.Format(Se.Language.Options.Shortcuts.ColorX, "7") },
        { nameof(MainViewModel.SetColor8Command), string.Format(Se.Language.Options.Shortcuts.ColorX, "8") },
        { nameof(MainViewModel.RemoveColorCommand), Se.Language.General.RemoveColor },
        { nameof(MainViewModel.SetActor1Command), string.Format(Se.Language.Options.Shortcuts.SetActorX, 1) },
        { nameof(MainViewModel.SetActor2Command), string.Format(Se.Language.Options.Shortcuts.SetActorX, 2) },
        { nameof(MainViewModel.SetActor3Command), string.Format(Se.Language.Options.Shortcuts.SetActorX, 3) },
        { nameof(MainViewModel.SetActor4Command), string.Format(Se.Language.Options.Shortcuts.SetActorX, 4) },
        { nameof(MainViewModel.SetActor5Command), string.Format(Se.Language.Options.Shortcuts.SetActorX, 5) },
        { nameof(MainViewModel.SetActor6Command), string.Format(Se.Language.Options.Shortcuts.SetActorX, 6) },
        { nameof(MainViewModel.SetActor7Command), string.Format(Se.Language.Options.Shortcuts.SetActorX, 7) },
        { nameof(MainViewModel.SetActor8Command), string.Format(Se.Language.Options.Shortcuts.SetActorX, 8) },
        { nameof(MainViewModel.SetActor9Command), string.Format(Se.Language.Options.Shortcuts.SetActorX, 9) },
        { nameof(MainViewModel.SetActor10Command), string.Format(Se.Language.Options.Shortcuts.SetActorX, 10) },
        { nameof(MainViewModel.ShowActorPickerCommand), Se.Language.General.SetActorDotDotDot },
        { nameof(MainViewModel.ShowStylePickerCommand), Se.Language.General.SetStyleDotDotDot },
        { nameof(MainViewModel.SetStyle1Command), string.Format(Se.Language.Options.Shortcuts.SetStyleX, 1) },
        { nameof(MainViewModel.SetStyle2Command), string.Format(Se.Language.Options.Shortcuts.SetStyleX, 2) },
        { nameof(MainViewModel.SetStyle3Command), string.Format(Se.Language.Options.Shortcuts.SetStyleX, 3) },
        { nameof(MainViewModel.SetStyle4Command), string.Format(Se.Language.Options.Shortcuts.SetStyleX, 4) },
        { nameof(MainViewModel.SetStyle5Command), string.Format(Se.Language.Options.Shortcuts.SetStyleX, 5) },
        { nameof(MainViewModel.SetStyle6Command), string.Format(Se.Language.Options.Shortcuts.SetStyleX, 6) },
        { nameof(MainViewModel.SetStyle7Command), string.Format(Se.Language.Options.Shortcuts.SetStyleX, 7) },
        { nameof(MainViewModel.SetStyle8Command), string.Format(Se.Language.Options.Shortcuts.SetStyleX, 8) },
        { nameof(MainViewModel.SetStyle9Command), string.Format(Se.Language.Options.Shortcuts.SetStyleX, 9) },
        { nameof(MainViewModel.SetStyle10Command), string.Format(Se.Language.Options.Shortcuts.SetStyleX, 10) },
        { nameof(MainViewModel.SetNewActorCommand), Se.Language.Options.Shortcuts.SetNewActor },
        { nameof(MainViewModel.RemoveActorCommand), Se.Language.General.Actor + " - " + Se.Language.General.Remove },
        { nameof(MainViewModel.SurroundWith1Command), GetSurroundWithTitle(1) },
        { nameof(MainViewModel.SurroundWith2Command), GetSurroundWithTitle(2) },
        { nameof(MainViewModel.SurroundWith3Command), GetSurroundWithTitle(3) },
        { nameof(MainViewModel.SurroundWith4Command), GetSurroundWithTitle(4) },
        { nameof(MainViewModel.SurroundWith5Command), GetSurroundWithTitle(5) },
        { nameof(MainViewModel.SurroundWith6Command), GetSurroundWithTitle(6) },
        { nameof(MainViewModel.SurroundWith7Command), GetSurroundWithTitle(7) },
        { nameof(MainViewModel.SurroundWith8Command), GetSurroundWithTitle(8) },
        { nameof(MainViewModel.CustomShortcut1Command), GetCustomShortcutTitle(1) },
        { nameof(MainViewModel.CustomShortcut2Command), GetCustomShortcutTitle(2) },
        { nameof(MainViewModel.CustomShortcut3Command), GetCustomShortcutTitle(3) },
        { nameof(MainViewModel.CustomShortcut4Command), GetCustomShortcutTitle(4) },
        { nameof(MainViewModel.CustomShortcut5Command), GetCustomShortcutTitle(5) },
        { nameof(MainViewModel.CustomShortcut6Command), GetCustomShortcutTitle(6) },
        { nameof(MainViewModel.CustomShortcut7Command), GetCustomShortcutTitle(7) },
        { nameof(MainViewModel.CustomShortcut8Command), GetCustomShortcutTitle(8) },
        { nameof(MainViewModel.InsertLineBeforeCommand), Se.Language.General.InsertBefore },
        { nameof(MainViewModel.InsertLineAfterCommand), Se.Language.General.InsertAfter },
        { nameof(MainViewModel.WaveformInsertNewSelectionCommand), Se.Language.Options.Shortcuts.WaveformInsertNewSelection },
        { nameof(MainViewModel.WaveformNewSelectionPasteFromClipboardCommand), Se.Language.Options.Shortcuts.WaveformNewSelectionPasteFromClipboard },
        { nameof(MainViewModel.WaveformInsertAtPositionAndFocusTextBoxCommand), Se.Language.General.InsertAtPositionAndFocusTextBox },
        { nameof(MainViewModel.WaveformInsertAtPositionNoFocusTextBoxCommand), Se.Language.General.InsertAtPositionNoFocusTextBox },
        { nameof(MainViewModel.WaveformPasteFromClipboardCommand), Se.Language.General.WaveformPasteFromClipboard },
        { nameof(MainViewModel.WaveformCopyToClipboardCommand), Se.Language.General.CopySubtitle },
        { nameof(MainViewModel.WaveformCopyTextToClipboardCommand), Se.Language.General.CopyTextOnly },
        { nameof(MainViewModel.FocusSelectedLineCommand), Se.Language.General.FocusSelectedLine },
        { nameof(MainViewModel.PlayFromStartOfVideoCommand), Se.Language.General.PlayFromStartOfVideo },
        { nameof(MainViewModel.VideoPlayFromJustBeforeTextCommand), Se.Language.General.PlayFromJustBeforeText },
        { nameof(MainViewModel.RemoveBlankLinesCommand), Se.Language.General.RemoveBlankLines },
        { nameof(MainViewModel.InsertSubtitleAtVideoPositionSetEndAtKeyUpCommand), Se.Language.General.NewSubtitleStartKeyDownSetEndKeyUp },
        { nameof(MainViewModel.SetSubtitleStartAtVideoPositionSetEndAtKeyUpAndGoToNextCommand), Se.Language.General.SetSubtitleStartAtVideoPositionSetEndAtKeyUpAndGoToNext },
        { nameof(MainViewModel.SpeechToTextSelectedLinesCommand), Se.Language.General.SpeechToTextSelectedLines },
        { nameof(MainViewModel.SpeechToTextSelectedLinesPromptForLangaugeAlwaysCommand), Se.Language.General.SpeechToTextSelectedLinesPromptAlways },
        { nameof(MainViewModel.SpeechToTextSelectedLinesPromptForLangaugeFirstTimeCommand), Se.Language.General.SpeechToTextSelectedLinesPromptFirstTime },
        { nameof(MainViewModel.PlaySelectedLinesWithoutLoopCommand), Se.Language.General.PlaySelectedLines },
        { nameof(MainViewModel.PlaySubtitleEndCommand), string.Format(Se.Language.General.PlaySubtitleEndX, SeWaveform.NormalizeSubtitleEndPreviewMs(Se.Settings.Waveform.SubtitleEndPreviewMs)) },
        { nameof(MainViewModel.PlaySelectedLinesWithLoopCommand), Se.Language.General.PlaySelectedLinesWithLoop },
        { nameof(MainViewModel.PlaySelectedLinesAndFocusWaveformCommand), Se.Language.General.PlaySelectedLinesAndFocusWaveform },
        { nameof(MainViewModel.PlaySelectedLinesWithLoopAndFocusWaveformCommand), Se.Language.General.PlaySelectedLinesWithLoopAndFocusWaveform },
        { nameof(MainViewModel.ToggleCasingCommand), Se.Language.Options.Shortcuts.SelectionToggleCasing },
        { nameof(MainViewModel.SelectionToLowerCommand), Se.Language.Options.Shortcuts.SelectionToLower },
        { nameof(MainViewModel.SelectionToUpperCommand), Se.Language.Options.Shortcuts.SelectionToUpper },
        { nameof(MainViewModel.SelectionToSentenceCaseCommand), Se.Language.Options.Shortcuts.SelectionToSentenceCase },
        { nameof(MainViewModel.GoogleItCommand), Se.Language.Options.Shortcuts.GoogleIt },
        { nameof(MainViewModel.CustomSearch1Command), GetSearchViaTitle(1) },
        { nameof(MainViewModel.CustomSearch2Command), GetSearchViaTitle(2) },
        { nameof(MainViewModel.CustomSearch3Command), GetSearchViaTitle(3) },
        { nameof(MainViewModel.CustomSearch4Command), GetSearchViaTitle(4) },
        { nameof(MainViewModel.CustomSearch5Command), GetSearchViaTitle(5) },
        { nameof(MainViewModel.ImportImageSubtitleForEditCommand), Se.Language.Options.Shortcuts.ImportImageSubtitleForEdit },
        { nameof(MainViewModel.ShowMediaInformationCommand), Se.Language.Options.Shortcuts.ShowMediaInformation },
        { nameof(MainViewModel.ShowSubtitleFormatPickerCommand), Se.Language.Options.Shortcuts.ChooseSubtitleFormat },
        { nameof(MainViewModel.TrimWhitespaceSelectedLinesCommand), Se.Language.Options.Shortcuts.TrimWhitespaceSelectedLines },
        { nameof(MainViewModel.FocusTextBoxCommand), Se.Language.Options.Shortcuts.FocusTextBox },
        { nameof(MainViewModel.FocusSubtitleListViewCommand), Se.Language.Options.Shortcuts.FocusSubtitleListView },
        { nameof(MainViewModel.FocusWaveformCommand), Se.Language.Options.Shortcuts.FocusWaveform },
        { nameof(MainViewModel.FocusOriginalTextBoxCommand), Se.Language.Options.Shortcuts.FocusOriginalTextBox },
        { nameof(MainViewModel.TextBoxGoToStartCommand), Se.Language.Options.Shortcuts.TextBoxGoToStart },
        { nameof(MainViewModel.TextBoxGoToEndCommand), Se.Language.Options.Shortcuts.TextBoxGoToEnd },
        { nameof(MainViewModel.SortByNumberCommand), Se.Language.Options.Shortcuts.SortByNumber },
        { nameof(MainViewModel.SortByStartTimeCommand), Se.Language.Options.Shortcuts.SortByStartTime },
        { nameof(MainViewModel.SortByEndTimeCommand), Se.Language.Options.Shortcuts.SortByEndTime },
        { nameof(MainViewModel.SortByDurationCommand), Se.Language.Options.Shortcuts.SortByDuration },
        { nameof(MainViewModel.SortByGapCommand), Se.Language.Options.Shortcuts.SortByGap },
        { nameof(MainViewModel.SortByTextCommand), Se.Language.Options.Shortcuts.SortByText },
        { nameof(MainViewModel.SortByTextTotalLengthCommand), Se.Language.Options.Shortcuts.SortByTextTotalLength },
        { nameof(MainViewModel.SortBySingleLineMaxLengthCommand), Se.Language.Options.Shortcuts.SortBySingleLineMaxLength },
        { nameof(MainViewModel.SortByCpsCommand), Se.Language.Options.Shortcuts.SortByCps },
        { nameof(MainViewModel.SortByWpmCommand), Se.Language.Options.Shortcuts.SortByWpm },
        { nameof(MainViewModel.SortByNumberOfLinesCommand), Se.Language.Options.Shortcuts.SortByNumberOfLines },
        { nameof(MainViewModel.SortByActorCommand), Se.Language.Options.Shortcuts.SortByActor },
        { nameof(MainViewModel.SortByStyleCommand), Se.Language.Options.Shortcuts.SortByStyle },
        { nameof(MainViewModel.VideoToggleBrightnessCommand), Se.Language.Options.Shortcuts.VideoToggleBrightness },
        { nameof(MainViewModel.VideoToggleContrastCommand), Se.Language.Options.Shortcuts.VideoToggleContrast },
        { nameof(MainViewModel.ShowPickLayerFilterCommand), Se.Language.General.FilterByLayer },
        { nameof(MainViewModel.ShowPickLayerCommand), Se.Language.General.PickLayer },
        { nameof(MainViewModel.CopyTextToClipboardCommand), Se.Language.Options.Shortcuts.CopyTextToClipboard },
        { nameof(MainViewModel.CopyTextFromOriginalToClipboardCommand), Se.Language.Options.Shortcuts.CopyTextFromOriginalToClipboard },
        { nameof(MainViewModel.CopyPlainTextToClipboardCommand), Se.Language.Options.Shortcuts.CopyPlainTextToClipboard },
        { nameof(MainViewModel.CopyPlainTextFromOriginalToClipboardCommand), Se.Language.Options.Shortcuts.CopyPlainTextFromOriginalToClipboard },
        { nameof(MainViewModel.ShowAssaImageColorPickerCommand), Se.Language.Assa.ImageColorPicker },
        { nameof(MainViewModel.ShowAssaSetPositionCommand), Se.Language.Assa.SetPosition },
        { nameof(MainViewModel.ShowAssaApplyCustomOverrideTagsCommand), Se.Language.Assa.ApplyOverrideTags },
        { nameof(MainViewModel.ShowAssaDrawCommand), Se.Language.Options.Shortcuts.AssaDraw },
        { nameof(MainViewModel.ShowAssaGenerateProgressBarCommand), Se.Language.Options.Shortcuts.AssaGenerateProgressBar },
        { nameof(MainViewModel.ShowAssaGenerateBackgroundCommand), Se.Language.Options.Shortcuts.AssaGenerateBackgroundBox },
        { nameof(MainViewModel.ShowAssaStylesCommand), Se.Language.Options.Shortcuts.AssaStyles },
        { nameof(MainViewModel.ShowAssaPropertiesCommand), Se.Language.Options.Shortcuts.AssaProperties },
        { nameof(MainViewModel.ShowAssaAttachmentsCommand), Se.Language.Options.Shortcuts.AssaAttachments },
        { nameof(MainViewModel.RecalculateDurationSelectedLinesCommand), Se.Language.Options.Shortcuts.RecalculateDurationSelectedLines },
        { nameof(MainViewModel.SetDurationMaxCpsSelectedLinesCommand), Se.Language.Options.Shortcuts.SetDurationMaxCpsSelectedLines },
        { nameof(MainViewModel.WaveformToggleWaveformSpectrogramHeightCommand), Se.Language.Options.Shortcuts.ToggleWaveformAndSpectrogramHeight },
        { nameof(MainViewModel.SpectrogramToggleStyleCommand), Se.Language.Options.Shortcuts.ToggleSpectrogramStyle },
        { nameof(MainViewModel.ShowBeautifyTimeCodesCommand), Se.Language.Tools.BeautifyTimeCodes.Title },
        { nameof(MainViewModel.RemoveFormattingAllCommand), Se.Language.General.RemoveAllFormatting },
        { nameof(MainViewModel.RemoveFormattingItalicCommand), Se.Language.General.RemoveItalic },
        { nameof(MainViewModel.ToggleEditOriginalModeCommand), Se.Language.Main.Menu.EditOriginalSubtitle },
        { nameof(MainViewModel.ToggleLockOriginalToTranslationCommand), Se.Language.Waveform.LockOriginalToTranslation },
        { nameof(MainViewModel.ToggleWaveformEditOriginalCommand), Se.Language.Waveform.EditOriginalTiming },
        { nameof(MainViewModel.ToggleWaveformTimelineTracksCommand), Se.Language.Waveform.ShowTimelineTracks },
        { nameof(MainViewModel.ToggleErrorsAndBookmarksPanelCommand), Se.Language.Options.Settings.ShowErrorsAndBookmarksPanel },
        { nameof(MainViewModel.WaveformShowOnlyWaveformCommand), Se.Language.Waveform.ShowOnlyWaveform },
        { nameof(MainViewModel.WaveformShowOnlySpectrogramCommand), Se.Language.Waveform.ShowOnlySpectrogram },
        { nameof(MainViewModel.WaveformShowWaveformAndSpectrogramCommand), Se.Language.Waveform.ShowWaveformAndSpectrogram },
        { nameof(MainViewModel.ShowWaveformGuessTimeCodesCommand), Se.Language.Waveform.GuessTimeCodes },
        { nameof(MainViewModel.ShowToolsFixNetflixErrorsCommand), Se.Language.Tools.NetflixCheckAndFix.Title },
        { nameof(MainViewModel.ShowImproveTimeCodesCommand), Se.Language.Tools.ImproveTimeCodes.Title },
        { nameof(MainViewModel.ZoomLayoutInCommand), Se.Language.Options.Shortcuts.LayoutZoomIn },
        { nameof(MainViewModel.ZoomLayoutOutCommand), Se.Language.Options.Shortcuts.LayoutZoomOut },
        { nameof(MainViewModel.OpenSecondarySubtitleCommand), Se.Language.Video.OpenSecondarySubtitleOnVideoPlayer },
        { nameof(MainViewModel.EditSecondarySubtitleSettingsCommand), Se.Language.Video.EditSecondarySubtitleSettings },
        { nameof(MainViewModel.ToggleCurrentSubtitleWhilePlayingCommand), Se.Language.Video.ToggleCurrentSubtitleWhilePlaying },
        { nameof(MainViewModel.ToggleSubtitlesOnVideoPlayerCommand), Se.Language.Video.ToggleSubtitlesOnVideoPlayer },
        { nameof(MainViewModel.CycleVideoFlipCommand), Se.Language.Video.CycleVideoFlip },
        { nameof(MainViewModel.ToggleSmpteTimingCommand), Se.Language.Main.Menu.SmpteTiming },
    };
    }

    /// <summary>
    /// The commands a custom shortcut step can run: every shortcut command except the custom
    /// shortcuts themselves, so one custom shortcut can never start another (or itself).
    /// </summary>
    public static List<AvailableShortcut> GetCommandsForCustomShortcuts(MainViewModel vm)
    {
        return GetAllAvailableShortcuts(vm)
            .Where(p => p.Group != ShortcutGroup.Custom)
            .ToList();
    }

    /// <summary>
    /// Display name for a custom shortcut slot: the slot number, plus the user's name for it.
    /// </summary>
    public static string GetCustomShortcutTitle(int slotNumber)
    {
        return GetCustomShortcutTitle(slotNumber, Se.Settings.GetCustomShortcut(slotNumber).Name);
    }

    public static string GetCustomShortcutTitle(int slotNumber, string? name)
    {
        var language = Se.Language.Options.Shortcuts;
        return string.IsNullOrWhiteSpace(name)
            ? string.Format(language.CustomShortcutNumberX, slotNumber)
            : string.Format(language.CustomShortcutNumberXY, slotNumber, name.Trim());
    }

    // "_Sort subtitles..." -> "Sort subtitles": reuses the translated menu text as a command name.
    // Chinese and Korean append the access key instead: "字型收集器(_F)...".
    internal static string MenuTextToName(string menuText)
    {
        var withoutAccessKey = Regex.Replace(menuText, @"\s*[(（]_\w[)）]", string.Empty);
        return withoutAccessKey.Replace("_", string.Empty).TrimEnd('.', '…');
    }

    public static string GetCommandDisplayName(string actionName)
    {
        return CommandTranslationLookup.TryGetValue(actionName, out var displayName)
            ? displayName
            : actionName;
    }

    private static List<AvailableShortcut> GetAllAvailableShortcuts(MainViewModel vm)
    {
        var shortcuts = new List<AvailableShortcut>();

        AddShortcut(shortcuts, vm.SelectAllLinesCommand, nameof(vm.SelectAllLinesCommand), ShortcutCategory.SubtitleGrid);
        AddShortcut(shortcuts, vm.InverseSelectionCommand, nameof(vm.InverseSelectionCommand), ShortcutCategory.SubtitleGrid);
        AddShortcut(shortcuts, vm.DeleteSelectedLinesCommand, nameof(vm.DeleteSelectedLinesCommand), ShortcutCategory.SubtitleGrid);
        AddShortcut(shortcuts, vm.DeleteSelectedLinesEverywhereCommand, nameof(vm.DeleteSelectedLinesEverywhereCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.RippleDeleteSelectedLinesCommand, nameof(vm.RippleDeleteSelectedLinesCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.DuplicateSelectedLinesCommand, nameof(vm.DuplicateSelectedLinesCommand), ShortcutCategory.SubtitleGrid);
        // The original image of the line after OCR (#17066) - also from the text box, where the
        // OCR'd text is being proofread.
        AddShortcut(shortcuts, vm.ShowOcrImageCommand, nameof(vm.ShowOcrImageCommand), ShortcutCategory.SubtitleGridAndTextBox);
        // Alignment works on the selected lines regardless of where focus is, so these are active in
        // the text box too - not only in the subtitle grid (discussion #11744).
        AddShortcut(shortcuts, vm.ShowAlignmentPickerCommand, nameof(vm.ShowAlignmentPickerCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.DoAlignmentAn1Command, nameof(vm.DoAlignmentAn1Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.DoAlignmentAn2Command, nameof(vm.DoAlignmentAn2Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.DoAlignmentAn3Command, nameof(vm.DoAlignmentAn3Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.DoAlignmentAn4Command, nameof(vm.DoAlignmentAn4Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.DoAlignmentAn5Command, nameof(vm.DoAlignmentAn5Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.DoAlignmentAn6Command, nameof(vm.DoAlignmentAn6Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.DoAlignmentAn7Command, nameof(vm.DoAlignmentAn7Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.DoAlignmentAn8Command, nameof(vm.DoAlignmentAn8Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.DoAlignmentAn9Command, nameof(vm.DoAlignmentAn9Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.AddOrEditBookmarkCommand, nameof(vm.AddOrEditBookmarkCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleBookmarkSelectedLinesNoTextCommand, nameof(vm.ToggleBookmarkSelectedLinesNoTextCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleForcedSelectedLinesCommand, nameof(vm.ToggleForcedSelectedLinesCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SaveForcedLinesAsCommand, nameof(vm.SaveForcedLinesAsCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleShowColumnForcedCommand, nameof(vm.ToggleShowColumnForcedCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.CopyTextFromOriginalToTranslationCommand, nameof(vm.CopyTextFromOriginalToTranslationCommand), ShortcutCategory.SubtitleGrid, ShortcutGroup.Translate);
        AddShortcut(shortcuts, vm.CopyTextFromTranslationToOriginalCommand, nameof(vm.CopyTextFromTranslationToOriginalCommand), ShortcutCategory.SubtitleGrid, ShortcutGroup.Translate);
        AddShortcut(shortcuts, vm.SwitchOriginalAndTranslationTextSelectedLinesCommand, nameof(vm.SwitchOriginalAndTranslationTextSelectedLinesCommand), ShortcutCategory.SubtitleGrid, ShortcutGroup.Translate);
        AddShortcut(shortcuts, vm.MergeOriginalIntoTranslationSelectedLinesCommand, nameof(vm.MergeOriginalIntoTranslationSelectedLinesCommand), ShortcutCategory.SubtitleGrid, ShortcutGroup.Translate);
        AddShortcut(shortcuts, vm.ListBookmarksCommand, nameof(vm.ListBookmarksCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ClearBookmarksCommand, nameof(vm.ClearBookmarksCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToNextBookmarkCommand, nameof(vm.GoToNextBookmarkCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToPreviousBookmarkCommand, nameof(vm.GoToPreviousBookmarkCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToNextEmptyLineCommand, nameof(vm.GoToNextEmptyLineCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.OpenDataFolderCommand, nameof(vm.OpenDataFolderCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleIsWaveformToolbarVisibleCommand, nameof(vm.ToggleIsWaveformToolbarVisibleCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.CycleThemeCommand, nameof(vm.CycleThemeCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleSubtitleGridFormattingCommand, nameof(vm.ToggleSubtitleGridFormattingCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetupLikeSe4Command, nameof(vm.SetupLikeSe4Command), ShortcutCategory.General);

        // File
        AddShortcut(shortcuts, vm.CommandFileOpenCommand, nameof(vm.CommandFileOpenCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.CommandExitCommand, nameof(vm.CommandExitCommand), ShortcutCategory.General, ShortcutGroup.File);
        if (OperatingSystem.IsLinux())
        {
            AddShortcut(shortcuts, vm.CommandQuitApplicationCommand, nameof(vm.CommandQuitApplicationCommand), ShortcutCategory.General, ShortcutGroup.File);
        }
        AddShortcut(shortcuts, vm.CommandFileNewCommand, nameof(vm.CommandFileNewCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.CommandFileNewKeepVideoCommand, nameof(vm.CommandFileNewKeepVideoCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.CommandFileSaveCommand, nameof(vm.CommandFileSaveCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.CommandFileSaveAsCommand, nameof(vm.CommandFileSaveAsCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.CommandFileSaveOriginalCommand, nameof(vm.CommandFileSaveOriginalCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.CommandFileSaveOriginalAsCommand, nameof(vm.CommandFileSaveOriginalAsCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ShowStatisticsCommand, nameof(vm.ShowStatisticsCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ShowCompareCommand, nameof(vm.ShowCompareCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ShowRestoreAutoBackupCommand, nameof(vm.ShowRestoreAutoBackupCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.OpenContainingFolderCommand, nameof(vm.OpenContainingFolderCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.CopySubtitlePathToClipboardCommand, nameof(vm.CopySubtitlePathToClipboardCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.CopySubtitleOriginalPathToClipboardCommand, nameof(vm.CopySubtitleOriginalPathToClipboardCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ImportTimeCodesCommand, nameof(vm.ImportTimeCodesCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ShowImportSubtitleWithManuallyChosenEncodingCommand, nameof(vm.ShowImportSubtitleWithManuallyChosenEncodingCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.CommandFileOpenKeepVideoCommand, nameof(vm.CommandFileOpenKeepVideoCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.FileOpenOriginalCommand, nameof(vm.FileOpenOriginalCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.FileCloseOriginalCommand, nameof(vm.FileCloseOriginalCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ToggleTranslationModeCommand, nameof(vm.ToggleTranslationModeCommand), ShortcutCategory.General, ShortcutGroup.Translate);
        AddShortcut(shortcuts, vm.ToggleOriginalTextInPreviewCommand, nameof(vm.ToggleOriginalTextInPreviewCommand), ShortcutCategory.General, ShortcutGroup.Translate);
        AddShortcut(shortcuts, vm.FileCloseTranslationCommand, nameof(vm.FileCloseTranslationCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ExportBluRaySupCommand, nameof(vm.ExportBluRaySupCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ShowExportCustomTextFormatCommand, nameof(vm.ShowExportCustomTextFormatCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ShowExportPlainTextCommand, nameof(vm.ShowExportPlainTextCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.CopyMsRelativeToCurrentSubtitleLineToClipboardCommand, nameof(vm.CopyMsRelativeToCurrentSubtitleLineToClipboardCommand), ShortcutCategory.General);

        AddShortcut(shortcuts, vm.UndoCommand, nameof(vm.UndoCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.RedoCommand, nameof(vm.RedoCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowHistoryCommand, nameof(vm.ShowHistoryCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowFindCommand, nameof(vm.ShowFindCommand), ShortcutCategory.General, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.FindNextCommand, nameof(vm.FindNextCommand), ShortcutCategory.General, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.FindPreviousCommand, nameof(vm.FindPreviousCommand), ShortcutCategory.General, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.ShowReplaceCommand, nameof(vm.ShowReplaceCommand), ShortcutCategory.General, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.ShowMultipleReplaceCommand, nameof(vm.ShowMultipleReplaceCommand), ShortcutCategory.General, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.ShowGoToLineCommand, nameof(vm.ShowGoToLineCommand), ShortcutCategory.General, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.ShowCommandPaletteCommand, nameof(vm.ShowCommandPaletteCommand), ShortcutCategory.General, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.RightToLeftToggleCommand, nameof(vm.RightToLeftToggleCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleUnicodeControlCharactersCommand, nameof(vm.ToggleUnicodeControlCharactersCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ReverseRightToLeftStartEndCommand, nameof(vm.ReverseRightToLeftStartEndCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowModifySelectionCommand, nameof(vm.ShowModifySelectionCommand), ShortcutCategory.General);

        AddShortcut(shortcuts, vm.ShowGoToVideoPositionCommand, nameof(vm.ShowGoToVideoPositionCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ToggleLinesItalicOrSelectedTextCommand, nameof(vm.ToggleLinesItalicOrSelectedTextCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.RecordSpeechToTextBoxCommand, nameof(vm.RecordSpeechToTextBoxCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.ToggleLinesBoldOrSelectedTextCommand, nameof(vm.ToggleLinesBoldOrSelectedTextCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.ToggleLinesUnderlineOrSelectedTextCommand, nameof(vm.ToggleLinesUnderlineOrSelectedTextCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.ToggleLinesBoxOrSelectedTextCommand, nameof(vm.ToggleLinesBoxOrSelectedTextCommand), ShortcutCategory.SubtitleGridAndTextBox);

        AddShortcut(shortcuts, vm.PlayCommand, nameof(vm.PlayCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlayNextCommand, nameof(vm.PlayNextCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlayNextFromSelectionCommand, nameof(vm.PlayNextFromSelectionCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlayNextAndStopCommand, nameof(vm.PlayNextAndStopCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlayNextAndLoopCommand, nameof(vm.PlayNextAndLoopCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlayPreviousCommand, nameof(vm.PlayPreviousCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlayPreviousFromSelectionCommand, nameof(vm.PlayPreviousFromSelectionCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlayPreviousAndStopCommand, nameof(vm.PlayPreviousAndStopCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlayPreviousAndLoopCommand, nameof(vm.PlayPreviousAndLoopCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PauseCommand, nameof(vm.PauseCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.TogglePlayPauseCommand, nameof(vm.TogglePlayPauseCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.TogglePlayPause2Command, nameof(vm.TogglePlayPause2Command), ShortcutCategory.General, ShortcutGroup.Video);

        AddShortcut(shortcuts, vm.CommandShowLayoutCommand, nameof(vm.CommandShowLayoutCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowAutoTranslateCommand, nameof(vm.ShowAutoTranslateCommand), ShortcutCategory.General, ShortcutGroup.Translate);
        AddShortcut(shortcuts, vm.ShowTranslateViaCopyPasteCommand, nameof(vm.ShowTranslateViaCopyPasteCommand), ShortcutCategory.General, ShortcutGroup.Translate);
        AddShortcut(shortcuts, vm.CommandShowSettingsCommand, nameof(vm.CommandShowSettingsCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.CommandShowSettingsShortcutsCommand, nameof(vm.CommandShowSettingsShortcutsCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowWordListsCommand, nameof(vm.ShowWordListsCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.CommandShowSettingsLanguageCommand, nameof(vm.CommandShowSettingsLanguageCommand), ShortcutCategory.General);

        AddShortcut(shortcuts, vm.GoToPreviousLineCommand, nameof(vm.GoToPreviousLineCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToNextLineCommand, nameof(vm.GoToNextLineCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToNextLineCursorAtEndCommand, nameof(vm.GoToNextLineCursorAtEndCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToPrevSubtitlePlayTranslateCommand, nameof(vm.GoToPrevSubtitlePlayTranslateCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.GoToNextSubtitlePlayTranslateCommand, nameof(vm.GoToNextSubtitlePlayTranslateCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.GoToFirstLineCommand, nameof(vm.GoToFirstLineCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToLastLineCommand, nameof(vm.GoToLastLineCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToPreviousLineAndSetVideoPositionCommand, nameof(vm.GoToPreviousLineAndSetVideoPositionCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToNextLineAndSetVideoPositionCommand, nameof(vm.GoToNextLineAndSetVideoPositionCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToPreviousLineFromVideoPositionCommand, nameof(vm.GoToPreviousLineFromVideoPositionCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToNextLineFromVideoPositionCommand, nameof(vm.GoToNextLineFromVideoPositionCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.VideoGoToPreviousTimeCodeCommand, nameof(vm.VideoGoToPreviousTimeCodeCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoGoToNextTimeCodeCommand, nameof(vm.VideoGoToNextTimeCodeCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.SaveLanguageFileCommand, nameof(vm.SaveLanguageFileCommand), ShortcutCategory.General);

        AddShortcut(shortcuts, vm.UnbreakCommand, nameof(vm.UnbreakCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.UnbreakNoSpaceCommand, nameof(vm.UnbreakNoSpaceCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.AutoBreakCommand, nameof(vm.AutoBreakCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleBreakCommand, nameof(vm.ToggleBreakCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SplitCommand, nameof(vm.SplitCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.AssistedSplitCommand, nameof(vm.AssistedSplitCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.AssistedMoveCommand, nameof(vm.AssistedMoveCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SplitAtVideoPositionCommand, nameof(vm.SplitAtVideoPositionCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SplitAtTextBoxCursorPositionCommand, nameof(vm.SplitAtTextBoxCursorPositionCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.SplitAtVideoPositionAndTextBoxCursorPositionCommand, nameof(vm.SplitAtVideoPositionAndTextBoxCursorPositionCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SplitAtVideoPositionAndPlayCommand, nameof(vm.SplitAtVideoPositionAndPlayCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SplitAtTextBoxCursorPositionAndPlayCommand, nameof(vm.SplitAtTextBoxCursorPositionAndPlayCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.SplitAtVideoPositionAndTextBoxCursorPositionAndPlayCommand, nameof(vm.SplitAtVideoPositionAndTextBoxCursorPositionAndPlayCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.TextBoxDeleteForwardCommand, nameof(vm.TextBoxDeleteForwardCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.TextBoxCutCommand, nameof(vm.TextBoxCutCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.TextBoxCut2Command, nameof(vm.TextBoxCut2Command), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.TextBoxPasteCommand, nameof(vm.TextBoxPasteCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.TextBoxPaste2Command, nameof(vm.TextBoxPaste2Command), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.TextBoxPasteAndAutoBreakCommand, nameof(vm.TextBoxPasteAndAutoBreakCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.TextBoxCopyCommand, nameof(vm.TextBoxCopyCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.TextBoxCopy2Command, nameof(vm.TextBoxCopy2Command), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.TextBoxSelectAllCommand, nameof(vm.TextBoxSelectAllCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.TextBoxRemoveAllFormattingCommand, nameof(vm.TextBoxRemoveAllFormattingCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.TextBoxItalicCommand, nameof(vm.TextBoxItalicCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.TextBoxBoldCommand, nameof(vm.TextBoxBoldCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.TextBoxUnderlineCommand, nameof(vm.TextBoxUnderlineCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.BreakAtFirstSpaceFromCursorCommand, nameof(vm.BreakAtFirstSpaceFromCursorCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.BreakAtFirstSpaceFromCursorAndGoToNextCommand, nameof(vm.BreakAtFirstSpaceFromCursorAndGoToNextCommand), ShortcutCategory.TextBox);

        // Tools
        AddShortcut(shortcuts, vm.ShowBridgeGapsCommand, nameof(vm.ShowBridgeGapsCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsAdjustDurationsCommand, nameof(vm.ShowToolsAdjustDurationsCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowApplyDurationLimitsCommand, nameof(vm.ShowApplyDurationLimitsCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsBatchConvertCommand, nameof(vm.ShowToolsBatchConvertCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowApplyMinGapCommand, nameof(vm.ShowApplyMinGapCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsChangeCasingCommand, nameof(vm.ShowToolsChangeCasingCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsChangeFormattingCommand, nameof(vm.ShowToolsChangeFormattingCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsFixCommonErrorsCommand, nameof(vm.ShowToolsFixCommonErrorsCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsFixMarkupCommand, nameof(vm.ShowToolsFixMarkupCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsAiReviewCommand, nameof(vm.ShowToolsAiReviewCommand), ShortcutCategory.General, ShortcutGroup.Ai);
        AddShortcut(shortcuts, vm.ToolsMakeEmptyTranslationFromCurrentSubtitleCommand, nameof(vm.ToolsMakeEmptyTranslationFromCurrentSubtitleCommand), ShortcutCategory.General, ShortcutGroup.Translate);
        AddShortcut(shortcuts, vm.ShowToolsMergeLinesWithSameTextCommand, nameof(vm.ShowToolsMergeLinesWithSameTextCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsMergeLinesWithSameTimeCodesCommand, nameof(vm.ShowToolsMergeLinesWithSameTimeCodesCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsSplitBreakLongLinesCommand, nameof(vm.ShowToolsSplitBreakLongLinesCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsMergeShortLinesCommand, nameof(vm.ShowToolsMergeShortLinesCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsMergeContinuationLinesCommand, nameof(vm.ShowToolsMergeContinuationLinesCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.SnapAllTimesToFramesCommand, nameof(vm.SnapAllTimesToFramesCommand), ShortcutCategory.General, ShortcutGroup.Sync);
        AddShortcut(shortcuts, vm.ShowToolsRemoveTextForHearingImpairedCommand, nameof(vm.ShowToolsRemoveTextForHearingImpairedCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsJoinCommand, nameof(vm.ShowToolsJoinCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsSplitCommand, nameof(vm.ShowToolsSplitCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsConvertActorsCommand, nameof(vm.ShowToolsConvertActorsCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsMergeTwoSubtitlesCommand, nameof(vm.ShowToolsMergeTwoSubtitlesCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowSortByCommand, nameof(vm.ShowSortByCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsRemoveUnicodeCharactersCommand, nameof(vm.ShowToolsRemoveUnicodeCharactersCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.FilePropertiesShowCommand, nameof(vm.FilePropertiesShowCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ShowAssaFontCollectorCommand, nameof(vm.ShowAssaFontCollectorCommand), ShortcutCategory.General);

        // Spell check
        AddShortcut(shortcuts, vm.ShowSpellCheckCommand, nameof(vm.ShowSpellCheckCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowSpellCheckDictionariesCommand, nameof(vm.ShowSpellCheckDictionariesCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.CommandPickLiveSpellCheckDictionaryCommand, nameof(vm.CommandPickLiveSpellCheckDictionaryCommand), ShortcutCategory.General, ShortcutGroup.Tools);

        // Video
        AddShortcut(shortcuts, vm.CommandVideoOpenCommand, nameof(vm.CommandVideoOpenCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowVideoOpenFromUrlCommand, nameof(vm.ShowVideoOpenFromUrlCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.CommandVideoCloseCommand, nameof(vm.CommandVideoCloseCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowSpeechToTextWhisperCommand, nameof(vm.ShowSpeechToTextWhisperCommand), ShortcutCategory.General, ShortcutGroup.Ai);
        AddShortcut(shortcuts, vm.ShowVideoTextToSpeechCommand, nameof(vm.ShowVideoTextToSpeechCommand), ShortcutCategory.General, ShortcutGroup.Ai);
        AddShortcut(shortcuts, vm.ShowVideoVoiceManagerCommand, nameof(vm.ShowVideoVoiceManagerCommand), ShortcutCategory.General, ShortcutGroup.Ai);
        AddShortcut(shortcuts, vm.SpeakFromCurrentLineCommand, nameof(vm.SpeakFromCurrentLineCommand), ShortcutCategory.General, ShortcutGroup.Ai);
        AddShortcut(shortcuts, vm.PlayWithSpeechCommand, nameof(vm.PlayWithSpeechCommand), ShortcutCategory.General, ShortcutGroup.Ai);
        AddShortcut(shortcuts, vm.ShowVideoOcrCommand, nameof(vm.ShowVideoOcrCommand), ShortcutCategory.General, ShortcutGroup.Ai);
        AddShortcut(shortcuts, vm.ShowVideoBurnInCommand, nameof(vm.ShowVideoBurnInCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowVideoTransparentSubtitlesCommand, nameof(vm.ShowVideoTransparentSubtitlesCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowShotChangesSubtitlesCommand, nameof(vm.ShowShotChangesSubtitlesCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowShotChangesListCommand, nameof(vm.ShowShotChangesListCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoUndockControlsCommand, nameof(vm.VideoUndockControlsCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoUndockVideoOnlyCommand, nameof(vm.VideoUndockVideoOnlyCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoUndockWaveformOnlyCommand, nameof(vm.VideoUndockWaveformOnlyCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoRedockControlsCommand, nameof(vm.VideoRedockControlsCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoGenerateBlankCommand, nameof(vm.VideoGenerateBlankCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoReEncodeCommand, nameof(vm.VideoReEncodeCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoCutCommand, nameof(vm.VideoCutCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.CutVideoSelectedLinesCommand, nameof(vm.CutVideoSelectedLinesCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoFullScreenCommand, nameof(vm.VideoFullScreenCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoFullScreen2Command, nameof(vm.VideoFullScreen2Command), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowVideoSetOffsetCommand, nameof(vm.ShowVideoSetOffsetCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowVideoRemuxVideoCommand, nameof(vm.ShowVideoRemuxVideoCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowVideoBackgroundMusicCommand, nameof(vm.ShowVideoBackgroundMusicCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowVideoRemoveSwearWordsCommand, nameof(vm.ShowVideoRemoveSwearWordsCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowVideoTranslateSpeechCommand, nameof(vm.ShowVideoTranslateSpeechCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowSyncToAudioCommand, nameof(vm.ShowSyncToAudioCommand), ShortcutCategory.General, ShortcutGroup.Sync);
        AddShortcut(shortcuts, vm.ShowSyncAudioTrackCommand, nameof(vm.ShowSyncAudioTrackCommand), ShortcutCategory.General, ShortcutGroup.Sync);

        AddShortcut(shortcuts, vm.ShowSyncAdjustAllTimesCommand, nameof(vm.ShowSyncAdjustAllTimesCommand), ShortcutCategory.General, ShortcutGroup.Sync);
        AddShortcut(shortcuts, vm.ShowTwoPointSyncCommand, nameof(vm.ShowTwoPointSyncCommand), ShortcutCategory.General, ShortcutGroup.Sync);
        AddShortcut(shortcuts, vm.ShowVisualSyncCommand, nameof(vm.ShowVisualSyncCommand), ShortcutCategory.General, ShortcutGroup.Sync);
        AddShortcut(shortcuts, vm.ShowSyncChangeFrameRateCommand, nameof(vm.ShowSyncChangeFrameRateCommand), ShortcutCategory.General, ShortcutGroup.Sync);
        AddShortcut(shortcuts, vm.ShowSyncChangeSpeedCommand, nameof(vm.ShowSyncChangeSpeedCommand), ShortcutCategory.General, ShortcutGroup.Sync);
        AddShortcut(shortcuts, vm.ShowPointSyncCommand, nameof(vm.ShowPointSyncCommand), ShortcutCategory.General, ShortcutGroup.Sync);
        AddShortcut(shortcuts, vm.ShowPointSyncViaOtherCommand, nameof(vm.ShowPointSyncViaOtherCommand), ShortcutCategory.General, ShortcutGroup.Sync);

        AddShortcut(shortcuts, vm.VideoOneFrameBackCommand, nameof(vm.VideoOneFrameBackCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoOneFrameForwardCommand, nameof(vm.VideoOneFrameForwardCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoOneFrameBackWithPlayCommand, nameof(vm.VideoOneFrameBackWithPlayCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoOneFrameForwardWithPlayCommand, nameof(vm.VideoOneFrameForwardWithPlayCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.WaveformVideoSeekBackCommand, nameof(vm.WaveformVideoSeekBackCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.WaveformVideoSeekForwardCommand, nameof(vm.WaveformVideoSeekForwardCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.Video100MsBackCommand, nameof(vm.Video100MsBackCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.Video100MsForwardCommand, nameof(vm.Video100MsForwardCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.Video500MsBackCommand, nameof(vm.Video500MsBackCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.Video500MsForwardCommand, nameof(vm.Video500MsForwardCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoOneSecondBackCommand, nameof(vm.VideoOneSecondBackCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoOneSecondForwardCommand, nameof(vm.VideoOneSecondForwardCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom1BackCommand, nameof(vm.VideoMoveCustom1BackCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom1ForwardCommand, nameof(vm.VideoMoveCustom1ForwardCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom2BackCommand, nameof(vm.VideoMoveCustom2BackCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom2ForwardCommand, nameof(vm.VideoMoveCustom2ForwardCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom3BackCommand, nameof(vm.VideoMoveCustom3BackCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom3ForwardCommand, nameof(vm.VideoMoveCustom3ForwardCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom4BackCommand, nameof(vm.VideoMoveCustom4BackCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom4ForwardCommand, nameof(vm.VideoMoveCustom4ForwardCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom1BackAndPauseCommand, nameof(vm.VideoMoveCustom1BackAndPauseCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom1ForwardAndPauseCommand, nameof(vm.VideoMoveCustom1ForwardAndPauseCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom2BackAndPauseCommand, nameof(vm.VideoMoveCustom2BackAndPauseCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom2ForwardAndPauseCommand, nameof(vm.VideoMoveCustom2ForwardAndPauseCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom3BackAndPauseCommand, nameof(vm.VideoMoveCustom3BackAndPauseCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom3ForwardAndPauseCommand, nameof(vm.VideoMoveCustom3ForwardAndPauseCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom4BackAndPauseCommand, nameof(vm.VideoMoveCustom4BackAndPauseCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoMoveCustom4ForwardAndPauseCommand, nameof(vm.VideoMoveCustom4ForwardAndPauseCommand), ShortcutCategory.General, ShortcutGroup.Video);

        AddShortcut(shortcuts, vm.WaveformSetStartAndOffsetTheRestCommand, nameof(vm.WaveformSetStartAndOffsetTheRestCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformSetStartAndOffsetTheWholeSubtitleCommand, nameof(vm.WaveformSetStartAndOffsetTheWholeSubtitleCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformSetEndAndOffsetTheRestCommand, nameof(vm.WaveformSetEndAndOffsetTheRestCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformSetStartCommand, nameof(vm.WaveformSetStartCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformSetStartAndGoToNextCommand, nameof(vm.WaveformSetStartAndGoToNextCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformSetStartAndKeepDurationCommand, nameof(vm.WaveformSetStartAndKeepDurationCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformSetEndCommand, nameof(vm.WaveformSetEndCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformSetEndAndGoToNextCommand, nameof(vm.WaveformSetEndAndGoToNextCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformSetEndAddNewAndGoToNewCommand, nameof(vm.WaveformSetEndAddNewAndGoToNewCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformSetEndAddNewAndGoToNewNoFocusTextBoxCommand, nameof(vm.WaveformSetEndAddNewAndGoToNewNoFocusTextBoxCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.DoWaveformCenterCommand, nameof(vm.DoWaveformCenterCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformSetEndAndStartOfNextAfterGapCommand, nameof(vm.WaveformSetEndAndStartOfNextAfterGapCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformSetEndAndStartOfNextAfterGapAndGoToNextCommand, nameof(vm.WaveformSetEndAndStartOfNextAfterGapAndGoToNextCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformSetStartAndSetEndOfPreviousMinusGapCommand, nameof(vm.WaveformSetStartAndSetEndOfPreviousMinusGapCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.CycleWaveformDrawStyleCommand, nameof(vm.CycleWaveformDrawStyleCommand), ShortcutCategory.General, ShortcutGroup.Waveform);
        AddShortcut(shortcuts, vm.WaveformHorizontalZoomInCommand, nameof(vm.WaveformHorizontalZoomInCommand), ShortcutCategory.Waveform);
        AddShortcut(shortcuts, vm.WaveformHorizontalZoomOutCommand, nameof(vm.WaveformHorizontalZoomOutCommand), ShortcutCategory.Waveform);
        AddShortcut(shortcuts, vm.WaveformVerticalZoomInCommand, nameof(vm.WaveformVerticalZoomInCommand), ShortcutCategory.Waveform);
        AddShortcut(shortcuts, vm.WaveformVerticalZoomOutCommand, nameof(vm.WaveformVerticalZoomOutCommand), ShortcutCategory.Waveform);
        // General, not Waveform: it acts on the video position, not on anything the waveform has
        // selected, and every other shot change command is General too. As a Waveform shortcut it
        // only fired while the waveform had keyboard focus, which it often never gets (#11744).
        AddShortcut(shortcuts, vm.ToggleShotChangesAtVideoPositionCommand, nameof(vm.ToggleShotChangesAtVideoPositionCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowWaveformSeekSilenceCommand, nameof(vm.ShowWaveformSeekSilenceCommand), ShortcutCategory.Waveform);
        AddShortcut(shortcuts, vm.SeekSilenceBackCommand, nameof(vm.SeekSilenceBackCommand), ShortcutCategory.Waveform);
        AddShortcut(shortcuts, vm.SeekSilenceForwardCommand, nameof(vm.SeekSilenceForwardCommand), ShortcutCategory.Waveform);
        // General, not Waveform: "guess start/end" act on the selected line, not on a waveform
        // selection, and as Waveform shortcuts they only fired while the waveform had keyboard
        // focus - which it rarely has, so the shortcut seemed to work "one time in ten" (#14472).
        // SE 4 dispatched "guess start" from the main form regardless of focus.
        AddShortcut(shortcuts, vm.WaveformGuessStartCommand, nameof(vm.WaveformGuessStartCommand), ShortcutCategory.General, ShortcutGroup.Waveform);
        AddShortcut(shortcuts, vm.WaveformGuessEndCommand, nameof(vm.WaveformGuessEndCommand), ShortcutCategory.General, ShortcutGroup.Waveform);
        AddShortcut(shortcuts, vm.WaveformGuessStartAndEndCommand, nameof(vm.WaveformGuessStartAndEndCommand), ShortcutCategory.General, ShortcutGroup.Waveform);
        AddShortcut(shortcuts, vm.GoToPreviousShotChangeCommand, nameof(vm.GoToPreviousShotChangeCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.GoToNextShotChangeCommand, nameof(vm.GoToNextShotChangeCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowVideoChaptersCommand, nameof(vm.ShowVideoChaptersCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ToggleChapterAtVideoPositionCommand, nameof(vm.ToggleChapterAtVideoPositionCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.GoToPreviousChapterCommand, nameof(vm.GoToPreviousChapterCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.GoToNextChapterCommand, nameof(vm.GoToNextChapterCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ExtendSelectedLinesToNextShotChangeOrNextSubtitleCommand, nameof(vm.ExtendSelectedLinesToNextShotChangeOrNextSubtitleCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ExtendSelectedLinesToPreviousShotChangeCommand, nameof(vm.ExtendSelectedLinesToPreviousShotChangeCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SnapSelectedLinesToNearestShotChangeCommand, nameof(vm.SnapSelectedLinesToNearestShotChangeCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SnapSelectedLinesStartToNextShotChangeCommand, nameof(vm.SnapSelectedLinesStartToNextShotChangeCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SnapSelectedLinesEndToPreviousShotChangeCommand, nameof(vm.SnapSelectedLinesEndToPreviousShotChangeCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetInCueToClosestShotChangeLeftGreenZoneCommand, nameof(vm.SetInCueToClosestShotChangeLeftGreenZoneCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetInCueToClosestShotChangeRightGreenZoneCommand, nameof(vm.SetInCueToClosestShotChangeRightGreenZoneCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetOutCueToClosestShotChangeLeftGreenZoneCommand, nameof(vm.SetOutCueToClosestShotChangeLeftGreenZoneCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetOutCueToClosestShotChangeRightGreenZoneCommand, nameof(vm.SetOutCueToClosestShotChangeRightGreenZoneCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveAllShotChangeOneFrameBackCommand, nameof(vm.MoveAllShotChangeOneFrameBackCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.MoveAllShotChangeOneFrameForwardCommand, nameof(vm.MoveAllShotChangeOneFrameForwardCommand), ShortcutCategory.General, ShortcutGroup.Video);

        AddShortcut(shortcuts, vm.ResetWaveformZoomAndSpeedCommand, nameof(vm.ResetWaveformZoomAndSpeedCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ExtendSelectedToPreviousCommand, nameof(vm.ExtendSelectedToPreviousCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ExtendSelectedToNextCommand, nameof(vm.ExtendSelectedToNextCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ExtendPreviousEndToSelectedStartCommand, nameof(vm.ExtendPreviousEndToSelectedStartCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ExtendNextStartToSelectedEndCommand, nameof(vm.ExtendNextStartToSelectedEndCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleLockTimeCodesCommand, nameof(vm.ToggleLockTimeCodesCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleTimeCodeModeCommand, nameof(vm.ToggleTimeCodeModeCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleScreenPrivacyCommand, nameof(vm.ToggleScreenPrivacyCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowHelpCommand, nameof(vm.ShowHelpCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowSourceViewCommand, nameof(vm.ShowSourceViewCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MergeWithLineBeforeCommand, nameof(vm.MergeWithLineBeforeCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MergeWithLineAfterCommand, nameof(vm.MergeWithLineAfterCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MergeSelectedLinesCommand, nameof(vm.MergeSelectedLinesCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MergeWithLineBeforeKeepBreaksCommand, nameof(vm.MergeWithLineBeforeKeepBreaksCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MergeWithLineAfterKeepBreaksCommand, nameof(vm.MergeWithLineAfterKeepBreaksCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MergeWithLineAfterAndUnbreakCommand, nameof(vm.MergeWithLineAfterAndUnbreakCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MergeWithLineBeforeAsDialogCommand, nameof(vm.MergeWithLineBeforeAsDialogCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MergeWithLineAfterAsDialogCommand, nameof(vm.MergeWithLineAfterAsDialogCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleDialogDashesCommand, nameof(vm.ToggleDialogDashesCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.MoveStartOneFrameBackCommand, nameof(vm.MoveStartOneFrameBackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveStartOneFrameForwardCommand, nameof(vm.MoveStartOneFrameForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveEndOneFrameBackCommand, nameof(vm.MoveEndOneFrameBackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveEndOneFrameForwardCommand, nameof(vm.MoveEndOneFrameForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveStartOneFrameBackKeepGapPrevCommand, nameof(vm.MoveStartOneFrameBackKeepGapPrevCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveStartOneFrameForwardKeepGapPrevCommand, nameof(vm.MoveStartOneFrameForwardKeepGapPrevCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveEndOneFrameBackKeepGapNextCommand, nameof(vm.MoveEndOneFrameBackKeepGapNextCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveEndOneFrameForwardKeepGapNextCommand, nameof(vm.MoveEndOneFrameForwardKeepGapNextCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveStartXMsBackCommand, nameof(vm.MoveStartXMsBackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveStartXMsForwardCommand, nameof(vm.MoveStartXMsForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveEndXMsBackCommand, nameof(vm.MoveEndXMsBackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveEndXMsForwardCommand, nameof(vm.MoveEndXMsForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveStartXMsBackPushPreviousCommand, nameof(vm.MoveStartXMsBackPushPreviousCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveEndXMsForwardPushNextCommand, nameof(vm.MoveEndXMsForwardPushNextCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesXMsBackCommand, nameof(vm.MoveSelectedLinesXMsBackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesXMsForwardCommand, nameof(vm.MoveSelectedLinesXMsForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesAndForwardXMsBackCommand, nameof(vm.MoveSelectedLinesAndForwardXMsBackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesAndForwardXMsForwardCommand, nameof(vm.MoveSelectedLinesAndForwardXMsForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveAllLinesXMsBackCommand, nameof(vm.MoveAllLinesXMsBackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveAllLinesXMsForwardCommand, nameof(vm.MoveAllLinesXMsForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesOneFrameBackCommand, nameof(vm.MoveSelectedLinesOneFrameBackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesOneFrameForwardCommand, nameof(vm.MoveSelectedLinesOneFrameForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesAndForwardOneFrameBackCommand, nameof(vm.MoveSelectedLinesAndForwardOneFrameBackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesAndForwardOneFrameForwardCommand, nameof(vm.MoveSelectedLinesAndForwardOneFrameForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveAllLinesOneFrameBackCommand, nameof(vm.MoveAllLinesOneFrameBackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveAllLinesOneFrameForwardCommand, nameof(vm.MoveAllLinesOneFrameForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesCustom1BackCommand, nameof(vm.MoveSelectedLinesCustom1BackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesCustom1ForwardCommand, nameof(vm.MoveSelectedLinesCustom1ForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesCustom2BackCommand, nameof(vm.MoveSelectedLinesCustom2BackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesCustom2ForwardCommand, nameof(vm.MoveSelectedLinesCustom2ForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesAndForwardCustom1BackCommand, nameof(vm.MoveSelectedLinesAndForwardCustom1BackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesAndForwardCustom1ForwardCommand, nameof(vm.MoveSelectedLinesAndForwardCustom1ForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesAndForwardCustom2BackCommand, nameof(vm.MoveSelectedLinesAndForwardCustom2BackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveSelectedLinesAndForwardCustom2ForwardCommand, nameof(vm.MoveSelectedLinesAndForwardCustom2ForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveAllLinesCustom1BackCommand, nameof(vm.MoveAllLinesCustom1BackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveAllLinesCustom1ForwardCommand, nameof(vm.MoveAllLinesCustom1ForwardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveAllLinesCustom2BackCommand, nameof(vm.MoveAllLinesCustom2BackCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveAllLinesCustom2ForwardCommand, nameof(vm.MoveAllLinesCustom2ForwardCommand), ShortcutCategory.General);

        AddShortcut(shortcuts, vm.MergeSelectedLinesDialogCommand, nameof(vm.MergeSelectedLinesDialogCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MergeSelectedLinesBilingualCommand, nameof(vm.MergeSelectedLinesBilingualCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MergeSelectedLinesAndUnbreakCommand, nameof(vm.MergeSelectedLinesAndUnbreakCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MergeSelectedLinesAndUnbreakCjkCommand, nameof(vm.MergeSelectedLinesAndUnbreakCjkCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowColorPickerCommand, nameof(vm.ShowColorPickerCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.FetchFirstWordFromNextSubtitleCommand, nameof(vm.FetchFirstWordFromNextSubtitleCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveLastWordToNextSubtitleCommand, nameof(vm.MoveLastWordToNextSubtitleCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveFirstWordToPreviousSubtitleCommand, nameof(vm.MoveFirstWordToPreviousSubtitleCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveLastWordFromFirstLineDownCurrentSubtitleCommand, nameof(vm.MoveLastWordFromFirstLineDownCurrentSubtitleCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveFirstWordFromNextLineUpCurrentSubtitleCommand, nameof(vm.MoveFirstWordFromNextLineUpCurrentSubtitleCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveTextFromCursorToNextAndGoToNextCommand, nameof(vm.MoveTextFromCursorToNextAndGoToNextCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveTextFromCursorToNextAndGoToNextAndPlayCommand, nameof(vm.MoveTextFromCursorToNextAndGoToNextAndPlayCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveTextFromCursorToNextAndGoToNextAndPlayAndPauseCommand, nameof(vm.MoveTextFromCursorToNextAndGoToNextAndPlayAndPauseCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.MoveTextBeforeCursorToPreviousCommand, nameof(vm.MoveTextBeforeCursorToPreviousCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowCustomErrorRulesCommand, nameof(vm.ShowCustomErrorRulesCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleCustomErrorRulesCommand, nameof(vm.ToggleCustomErrorRulesCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleFocusGridAndWaveformCommand, nameof(vm.ToggleFocusGridAndWaveformCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleFocusTextBoxAndWaveformCommand, nameof(vm.ToggleFocusTextBoxAndWaveformCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleFocusTextBoxAndSubtitleGridCommand, nameof(vm.ToggleFocusTextBoxAndSubtitleGridCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SubtitleGridCutCommand, nameof(vm.SubtitleGridCutCommand), ShortcutCategory.SubtitleGrid);
        AddShortcut(shortcuts, vm.SubtitleGridCopyCommand, nameof(vm.SubtitleGridCopyCommand), ShortcutCategory.SubtitleGrid);
        AddShortcut(shortcuts, vm.SubtitleGridPasteCommand, nameof(vm.SubtitleGridPasteCommand), ShortcutCategory.SubtitleGrid);
        // Column commands work on the grid selection, not on the caret, so they are safe to run with
        // either the grid or a text box focused. In SE4 they were context menu "ShortcutKeys", which
        // WinForms dispatched form-wide via ToolStripManager, so they always fired regardless of
        // focus (#13622) - "SubtitleGridAndTextBox" restores that.
        AddShortcut(shortcuts, vm.ColumnDeleteTextCommand, nameof(vm.ColumnDeleteTextCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.ColumnDeleteTextAndShiftCellsUpCommand, nameof(vm.ColumnDeleteTextAndShiftCellsUpCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.ColumnInsertEmptyTextAndShiftCellsDownCommand, nameof(vm.ColumnInsertEmptyTextAndShiftCellsDownCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.ColumnPasteFromClipboardCommand, nameof(vm.ColumnPasteFromClipboardCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.ColumnTextUpCommand, nameof(vm.ColumnTextUpCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.ColumnTextDownCommand, nameof(vm.ColumnTextDownCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.ImportPlainTextCommand, nameof(vm.ImportPlainTextCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ExportEbuStlCommand, nameof(vm.ExportEbuStlCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ExportPacCommand, nameof(vm.ExportPacCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.FixRightToLeftViaUnicodeControlCharactersCommand, nameof(vm.FixRightToLeftViaUnicodeControlCharactersCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.RemoveUnicodeControlCharactersCommand, nameof(vm.RemoveUnicodeControlCharactersCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowToolsRenumberCommand, nameof(vm.ShowToolsRenumberCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.EvenlyDistributeSelectedLinesCommand, nameof(vm.EvenlyDistributeSelectedLinesCommand), ShortcutCategory.SubtitleGrid);
        AddShortcut(shortcuts, vm.AutoTranslateSelectedLinesCommand, nameof(vm.AutoTranslateSelectedLinesCommand), ShortcutCategory.General, ShortcutGroup.Translate);
        AddShortcut(shortcuts, vm.AutoTranslateSelectedLinesNoPromptCommand, nameof(vm.AutoTranslateSelectedLinesNoPromptCommand), ShortcutCategory.General, ShortcutGroup.Translate);
        AddShortcut(shortcuts, vm.ShowAssaChangeResolutionCommand, nameof(vm.ShowAssaChangeResolutionCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowChooseProfileCommand, nameof(vm.ShowChooseProfileCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.TogglePlaybackSpeedCommand, nameof(vm.TogglePlaybackSpeedCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlaybackSlowerCommand, nameof(vm.PlaybackSlowerCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlaybackFasterCommand, nameof(vm.PlaybackFasterCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoSetPositionCurrentSubtitleStartCommand, nameof(vm.VideoSetPositionCurrentSubtitleStartCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoGoToSubtitlePositionAndPauseCommand, nameof(vm.VideoGoToSubtitlePositionAndPauseCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoSetPositionCurrentSubtitleEndCommand, nameof(vm.VideoSetPositionCurrentSubtitleEndCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ToggleAudioTracksCommand, nameof(vm.ToggleAudioTracksCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ListErrorsCommand, nameof(vm.ListErrorsCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToPreviousErrorCommand, nameof(vm.GoToPreviousErrorCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.GoToNextErrorCommand, nameof(vm.GoToNextErrorCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ToggleErrorsAndBookmarksPanelCommand, nameof(vm.ToggleErrorsAndBookmarksPanelCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowAddToNameListCommand, nameof(vm.ShowAddToNameListCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowFindDoubleWordsCommand, nameof(vm.ShowFindDoubleWordsCommand), ShortcutCategory.General, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.ShowFindDoubleLinesCommand, nameof(vm.ShowFindDoubleLinesCommand), ShortcutCategory.General, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.SetColor1Command, nameof(vm.SetColor1Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SetColor2Command, nameof(vm.SetColor2Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SetColor3Command, nameof(vm.SetColor3Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SetColor4Command, nameof(vm.SetColor4Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SetColor5Command, nameof(vm.SetColor5Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SetColor6Command, nameof(vm.SetColor6Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SetColor7Command, nameof(vm.SetColor7Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SetColor8Command, nameof(vm.SetColor8Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.RemoveColorCommand, nameof(vm.RemoveColorCommand), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SetActor1Command, nameof(vm.SetActor1Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetActor2Command, nameof(vm.SetActor2Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetActor3Command, nameof(vm.SetActor3Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetActor4Command, nameof(vm.SetActor4Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetActor5Command, nameof(vm.SetActor5Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetActor6Command, nameof(vm.SetActor6Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetActor7Command, nameof(vm.SetActor7Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetActor8Command, nameof(vm.SetActor8Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetActor9Command, nameof(vm.SetActor9Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetActor10Command, nameof(vm.SetActor10Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowActorPickerCommand, nameof(vm.ShowActorPickerCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowStylePickerCommand, nameof(vm.ShowStylePickerCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetStyle1Command, nameof(vm.SetStyle1Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetStyle2Command, nameof(vm.SetStyle2Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetStyle3Command, nameof(vm.SetStyle3Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetStyle4Command, nameof(vm.SetStyle4Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetStyle5Command, nameof(vm.SetStyle5Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetStyle6Command, nameof(vm.SetStyle6Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetStyle7Command, nameof(vm.SetStyle7Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetStyle8Command, nameof(vm.SetStyle8Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetStyle9Command, nameof(vm.SetStyle9Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetStyle10Command, nameof(vm.SetStyle10Command), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetNewActorCommand, nameof(vm.SetNewActorCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.RemoveActorCommand, nameof(vm.RemoveActorCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SurroundWith1Command, nameof(vm.SurroundWith1Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SurroundWith2Command, nameof(vm.SurroundWith2Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SurroundWith3Command, nameof(vm.SurroundWith3Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SurroundWith4Command, nameof(vm.SurroundWith4Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SurroundWith5Command, nameof(vm.SurroundWith5Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SurroundWith6Command, nameof(vm.SurroundWith6Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SurroundWith7Command, nameof(vm.SurroundWith7Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.SurroundWith8Command, nameof(vm.SurroundWith8Command), ShortcutCategory.SubtitleGridAndTextBox);
        AddShortcut(shortcuts, vm.InsertLineBeforeCommand, nameof(vm.InsertLineBeforeCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.InsertLineAfterCommand, nameof(vm.InsertLineAfterCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformInsertNewSelectionCommand, nameof(vm.WaveformInsertNewSelectionCommand), ShortcutCategory.Waveform);
        AddShortcut(shortcuts, vm.WaveformNewSelectionPasteFromClipboardCommand, nameof(vm.WaveformNewSelectionPasteFromClipboardCommand), ShortcutCategory.Waveform);
        AddShortcut(shortcuts, vm.WaveformInsertAtPositionAndFocusTextBoxCommand, nameof(vm.WaveformInsertAtPositionAndFocusTextBoxCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformInsertAtPositionNoFocusTextBoxCommand, nameof(vm.WaveformInsertAtPositionNoFocusTextBoxCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.WaveformPasteFromClipboardCommand, nameof(vm.WaveformPasteFromClipboardCommand), ShortcutCategory.Waveform);
        AddShortcut(shortcuts, vm.WaveformCopyToClipboardCommand, nameof(vm.WaveformCopyToClipboardCommand), ShortcutCategory.Waveform);
        AddShortcut(shortcuts, vm.WaveformCopyTextToClipboardCommand, nameof(vm.WaveformCopyTextToClipboardCommand), ShortcutCategory.Waveform);
        AddShortcut(shortcuts, vm.FocusSelectedLineCommand, nameof(vm.FocusSelectedLineCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.PlayFromStartOfVideoCommand, nameof(vm.PlayFromStartOfVideoCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoPlayFromJustBeforeTextCommand, nameof(vm.VideoPlayFromJustBeforeTextCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.RemoveBlankLinesCommand, nameof(vm.RemoveBlankLinesCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.InsertSubtitleAtVideoPositionSetEndAtKeyUpCommand, nameof(vm.InsertSubtitleAtVideoPositionSetEndAtKeyUpCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetSubtitleStartAtVideoPositionSetEndAtKeyUpAndGoToNextCommand, nameof(vm.SetSubtitleStartAtVideoPositionSetEndAtKeyUpAndGoToNextCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SpeechToTextSelectedLinesCommand, nameof(vm.SpeechToTextSelectedLinesCommand), ShortcutCategory.General, ShortcutGroup.Ai);
        AddShortcut(shortcuts, vm.SpeechToTextSelectedLinesPromptForLangaugeAlwaysCommand, nameof(vm.SpeechToTextSelectedLinesPromptForLangaugeAlwaysCommand), ShortcutCategory.General, ShortcutGroup.Ai);
        AddShortcut(shortcuts, vm.SpeechToTextSelectedLinesPromptForLangaugeFirstTimeCommand, nameof(vm.SpeechToTextSelectedLinesPromptForLangaugeFirstTimeCommand), ShortcutCategory.General, ShortcutGroup.Ai);
        AddShortcut(shortcuts, vm.PlaySelectedLinesWithoutLoopCommand, nameof(vm.PlaySelectedLinesWithoutLoopCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlaySubtitleEndCommand, nameof(vm.PlaySubtitleEndCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlaySelectedLinesWithLoopCommand, nameof(vm.PlaySelectedLinesWithLoopCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlaySelectedLinesAndFocusWaveformCommand, nameof(vm.PlaySelectedLinesAndFocusWaveformCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.PlaySelectedLinesWithLoopAndFocusWaveformCommand, nameof(vm.PlaySelectedLinesWithLoopAndFocusWaveformCommand), ShortcutCategory.General, ShortcutGroup.Video);
        // "Cycle casing" also works on selected lines in the grid, but it belongs next to the two
        // other casing actions when browsing shortcuts - the group is display-only (#13093).
        AddShortcut(shortcuts, vm.ToggleCasingCommand, nameof(vm.ToggleCasingCommand), ShortcutCategory.SubtitleGridAndTextBox, ShortcutGroup.TextBox);
        AddShortcut(shortcuts, vm.SelectionToLowerCommand, nameof(vm.SelectionToLowerCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.SelectionToUpperCommand, nameof(vm.SelectionToUpperCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.SelectionToSentenceCaseCommand, nameof(vm.SelectionToSentenceCaseCommand), ShortcutCategory.TextBox);
        AddShortcut(shortcuts, vm.GoogleItCommand, nameof(vm.GoogleItCommand), ShortcutCategory.TextBox, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.CustomSearch1Command, nameof(vm.CustomSearch1Command), ShortcutCategory.TextBox, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.CustomSearch2Command, nameof(vm.CustomSearch2Command), ShortcutCategory.TextBox, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.CustomSearch3Command, nameof(vm.CustomSearch3Command), ShortcutCategory.TextBox, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.CustomSearch4Command, nameof(vm.CustomSearch4Command), ShortcutCategory.TextBox, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.CustomSearch5Command, nameof(vm.CustomSearch5Command), ShortcutCategory.TextBox, ShortcutGroup.Search);
        AddShortcut(shortcuts, vm.ImportImageSubtitleForEditCommand, nameof(vm.ImportImageSubtitleForEditCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.ShowMediaInformationCommand, nameof(vm.ShowMediaInformationCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowSubtitleFormatPickerCommand, nameof(vm.ShowSubtitleFormatPickerCommand), ShortcutCategory.General, ShortcutGroup.File);
        AddShortcut(shortcuts, vm.TrimWhitespaceSelectedLinesCommand, nameof(vm.TrimWhitespaceSelectedLinesCommand), ShortcutCategory.SubtitleGrid);
        AddShortcut(shortcuts, vm.FocusTextBoxCommand, nameof(vm.FocusTextBoxCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.FocusSubtitleListViewCommand, nameof(vm.FocusSubtitleListViewCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.FocusWaveformCommand, nameof(vm.FocusWaveformCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.FocusOriginalTextBoxCommand, nameof(vm.FocusOriginalTextBoxCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.TextBoxGoToStartCommand, nameof(vm.TextBoxGoToStartCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.TextBoxGoToEndCommand, nameof(vm.TextBoxGoToEndCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortByNumberCommand, nameof(vm.SortByNumberCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortByStartTimeCommand, nameof(vm.SortByStartTimeCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortByEndTimeCommand, nameof(vm.SortByEndTimeCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortByDurationCommand, nameof(vm.SortByDurationCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortByGapCommand, nameof(vm.SortByGapCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortByTextCommand, nameof(vm.SortByTextCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortByTextTotalLengthCommand, nameof(vm.SortByTextTotalLengthCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortBySingleLineMaxLengthCommand, nameof(vm.SortBySingleLineMaxLengthCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortByCpsCommand, nameof(vm.SortByCpsCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortByWpmCommand, nameof(vm.SortByWpmCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortByNumberOfLinesCommand, nameof(vm.SortByNumberOfLinesCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortByActorCommand, nameof(vm.SortByActorCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SortByStyleCommand, nameof(vm.SortByStyleCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.VideoToggleBrightnessCommand, nameof(vm.VideoToggleBrightnessCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.VideoToggleContrastCommand, nameof(vm.VideoToggleContrastCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ShowPickLayerFilterCommand, nameof(vm.ShowPickLayerFilterCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowPickLayerCommand, nameof(vm.ShowPickLayerCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.CopyTextToClipboardCommand, nameof(vm.CopyTextToClipboardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.CopyTextFromOriginalToClipboardCommand, nameof(vm.CopyTextFromOriginalToClipboardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.CopyPlainTextToClipboardCommand, nameof(vm.CopyPlainTextToClipboardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.CopyPlainTextFromOriginalToClipboardCommand, nameof(vm.CopyPlainTextFromOriginalToClipboardCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowAssaImageColorPickerCommand, nameof(vm.ShowAssaImageColorPickerCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowAssaSetPositionCommand, nameof(vm.ShowAssaSetPositionCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowAssaApplyCustomOverrideTagsCommand, nameof(vm.ShowAssaApplyCustomOverrideTagsCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowAssaDrawCommand, nameof(vm.ShowAssaDrawCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowAssaGenerateProgressBarCommand, nameof(vm.ShowAssaGenerateProgressBarCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowAssaGenerateBackgroundCommand, nameof(vm.ShowAssaGenerateBackgroundCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowAssaStylesCommand, nameof(vm.ShowAssaStylesCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowAssaPropertiesCommand, nameof(vm.ShowAssaPropertiesCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowAssaAttachmentsCommand, nameof(vm.ShowAssaAttachmentsCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.RecalculateDurationSelectedLinesCommand, nameof(vm.RecalculateDurationSelectedLinesCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SetDurationMaxCpsSelectedLinesCommand, nameof(vm.SetDurationMaxCpsSelectedLinesCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.FillSelectedLinesWithClipboardCommand, nameof(vm.FillSelectedLinesWithClipboardCommand), ShortcutCategory.SubtitleGrid);
        AddShortcut(shortcuts, vm.WaveformToggleWaveformSpectrogramHeightCommand, nameof(vm.WaveformToggleWaveformSpectrogramHeightCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.SpectrogramToggleStyleCommand, nameof(vm.SpectrogramToggleStyleCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ShowBeautifyTimeCodesCommand, nameof(vm.ShowBeautifyTimeCodesCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.RemoveFormattingAllCommand, nameof(vm.RemoveFormattingAllCommand), ShortcutCategory.SubtitleGrid);
        AddShortcut(shortcuts, vm.RemoveFormattingItalicCommand, nameof(vm.RemoveFormattingItalicCommand), ShortcutCategory.SubtitleGrid);
        AddShortcut(shortcuts, vm.ToggleEditOriginalModeCommand, nameof(vm.ToggleEditOriginalModeCommand), ShortcutCategory.General, ShortcutGroup.Translate);
        AddShortcut(shortcuts, vm.ToggleLockOriginalToTranslationCommand, nameof(vm.ToggleLockOriginalToTranslationCommand), ShortcutCategory.General, ShortcutGroup.Waveform);
        AddShortcut(shortcuts, vm.ToggleWaveformEditOriginalCommand, nameof(vm.ToggleWaveformEditOriginalCommand), ShortcutCategory.General, ShortcutGroup.Waveform);
        AddShortcut(shortcuts, vm.ToggleWaveformTimelineTracksCommand, nameof(vm.ToggleWaveformTimelineTracksCommand), ShortcutCategory.General, ShortcutGroup.Waveform);
        AddShortcut(shortcuts, vm.WaveformShowOnlyWaveformCommand, nameof(vm.WaveformShowOnlyWaveformCommand), ShortcutCategory.General, ShortcutGroup.Waveform);
        AddShortcut(shortcuts, vm.WaveformShowOnlySpectrogramCommand, nameof(vm.WaveformShowOnlySpectrogramCommand), ShortcutCategory.General, ShortcutGroup.Waveform);
        AddShortcut(shortcuts, vm.WaveformShowWaveformAndSpectrogramCommand, nameof(vm.WaveformShowWaveformAndSpectrogramCommand), ShortcutCategory.General, ShortcutGroup.Waveform);
        AddShortcut(shortcuts, vm.ShowWaveformGuessTimeCodesCommand, nameof(vm.ShowWaveformGuessTimeCodesCommand), ShortcutCategory.General, ShortcutGroup.Waveform);
        AddShortcut(shortcuts, vm.ShowToolsFixNetflixErrorsCommand, nameof(vm.ShowToolsFixNetflixErrorsCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ShowImproveTimeCodesCommand, nameof(vm.ShowImproveTimeCodesCommand), ShortcutCategory.General, ShortcutGroup.Tools);
        AddShortcut(shortcuts, vm.ZoomLayoutInCommand, nameof(vm.ZoomLayoutInCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.ZoomLayoutOutCommand, nameof(vm.ZoomLayoutOutCommand), ShortcutCategory.General);
        AddShortcut(shortcuts, vm.OpenSecondarySubtitleCommand, nameof(vm.OpenSecondarySubtitleCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.EditSecondarySubtitleSettingsCommand, nameof(vm.EditSecondarySubtitleSettingsCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ToggleCurrentSubtitleWhilePlayingCommand, nameof(vm.ToggleCurrentSubtitleWhilePlayingCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ToggleSubtitlesOnVideoPlayerCommand, nameof(vm.ToggleSubtitlesOnVideoPlayerCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.CycleVideoFlipCommand, nameof(vm.CycleVideoFlipCommand), ShortcutCategory.General, ShortcutGroup.Video);
        AddShortcut(shortcuts, vm.ToggleSmpteTimingCommand, nameof(vm.ToggleSmpteTimingCommand), ShortcutCategory.General, ShortcutGroup.Video);

        // One entry per enabled plugin (SE 4 had the same: Options > Shortcuts > Plugins).
        // The display name is the plugin name itself, registered the same way the
        // surround-with / search-via slots publish their dynamic titles.
        foreach (var entry in vm.PluginShortcutEntries)
        {
            CommandTranslationLookup[entry.ActionName] = entry.Plugin.DisplayName;
            AddShortcut(shortcuts, entry.Command, entry.ActionName, ShortcutCategory.General, ShortcutGroup.Plugins);
        }

        // User-built shortcut slots: steps run by MainViewModel.RunCustomShortcut. The user picks
        // where each one is active, unlike the built-in commands whose area is fixed.
        AddShortcut(shortcuts, vm.CustomShortcut1Command, nameof(vm.CustomShortcut1Command), Se.Settings.GetCustomShortcut(1).GetActiveIn(), ShortcutGroup.Custom);
        AddShortcut(shortcuts, vm.CustomShortcut2Command, nameof(vm.CustomShortcut2Command), Se.Settings.GetCustomShortcut(2).GetActiveIn(), ShortcutGroup.Custom);
        AddShortcut(shortcuts, vm.CustomShortcut3Command, nameof(vm.CustomShortcut3Command), Se.Settings.GetCustomShortcut(3).GetActiveIn(), ShortcutGroup.Custom);
        AddShortcut(shortcuts, vm.CustomShortcut4Command, nameof(vm.CustomShortcut4Command), Se.Settings.GetCustomShortcut(4).GetActiveIn(), ShortcutGroup.Custom);
        AddShortcut(shortcuts, vm.CustomShortcut5Command, nameof(vm.CustomShortcut5Command), Se.Settings.GetCustomShortcut(5).GetActiveIn(), ShortcutGroup.Custom);
        AddShortcut(shortcuts, vm.CustomShortcut6Command, nameof(vm.CustomShortcut6Command), Se.Settings.GetCustomShortcut(6).GetActiveIn(), ShortcutGroup.Custom);
        AddShortcut(shortcuts, vm.CustomShortcut7Command, nameof(vm.CustomShortcut7Command), Se.Settings.GetCustomShortcut(7).GetActiveIn(), ShortcutGroup.Custom);
        AddShortcut(shortcuts, vm.CustomShortcut8Command, nameof(vm.CustomShortcut8Command), Se.Settings.GetCustomShortcut(8).GetActiveIn(), ShortcutGroup.Custom);

        return shortcuts;
    }

    /// <summary>
    /// Default bindings suggested by plugin manifests ("shortcut": "Control+Shift+P"). Only
    /// applied when the user has no binding for that plugin yet and the chord is not already
    /// taken by any other shortcut, so a third-party manifest can never hijack a built-in key.
    /// </summary>
    private static void AddPluginDefaultShortcuts(MainViewModel? vm, List<SeShortCut> defaults)
    {
        if (vm == null)
        {
            // Tests call GetDefaultShortcuts(null!) - the built-in list only needs nameof().
            return;
        }

        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var existing in defaults.Concat(Se.Settings.Shortcuts))
        {
            if (existing.Keys.Count > 0)
            {
                taken.Add(MakeChordKey(existing.Keys));
            }
        }

        foreach (var entry in vm.PluginShortcutEntries)
        {
            var keys = ParseManifestShortcut(entry.Plugin.Manifest.Shortcut);
            if (keys == null || !taken.Add(MakeChordKey(keys)))
            {
                continue;
            }

            defaults.Add(new SeShortCut(entry.ActionName, keys, ShortcutCategory.General));
        }
    }

    internal static string MakeChordKey(List<string> keys)
    {
        return string.Join("+", keys
            .Select(ShortcutManager.NormalizeKeyToken)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Parses "Control+Shift+P" / "Ctrl+Alt+F5" into the stored key token list. Returns null
    /// for anything that is not modifiers plus exactly one Avalonia <see cref="Avalonia.Input.Key"/>.
    /// </summary>
    public static List<string>? ParseManifestShortcut(string? shortcut)
    {
        if (string.IsNullOrWhiteSpace(shortcut))
        {
            return null;
        }

        var keys = new List<string>();
        var mainKeys = 0;
        foreach (var raw in shortcut.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var token = raw.ToLowerInvariant() switch
            {
                "ctrl" or "control" => "Control",
                "shift" => "Shift",
                "alt" or "option" => "Alt",
                "win" or "meta" or "cmd" or "command" => "Win",
                _ => null,
            };

            if (token == null)
            {
                if (!Enum.TryParse<Avalonia.Input.Key>(raw, ignoreCase: true, out var key) || key == Avalonia.Input.Key.None)
                {
                    return null;
                }

                token = key.ToString();
                mainKeys++;
            }

            if (!keys.Contains(token, StringComparer.OrdinalIgnoreCase))
            {
                keys.Add(token);
            }
        }

        return mainKeys == 1 ? keys : null;
    }

    public static List<SeShortCut> GetDefaultShortcuts(MainViewModel vm)
    {
        return GetDefaultShortcuts(vm, OperatingSystem.IsMacOS(), OperatingSystem.IsLinux());
    }

    internal static List<SeShortCut> GetDefaultShortcuts(MainViewModel vm, bool isMacOS, bool isLinux = false)
    {
        var defaults = GetBuiltInDefaultShortcuts(vm, isMacOS);
        if (isLinux)
        {
            defaults.AddRange(LinuxDesktopDefaults.Select(def => new SeShortCut(def.ActionName, [.. def.Keys], ShortcutCategory.General)));
        }
        AddPluginDefaultShortcuts(vm, defaults);
        return defaults;
    }

    private static readonly (string ActionName, string[] Keys)[] LinuxDesktopDefaults =
    [
        (nameof(MainViewModel.CommandShowSettingsCommand), ["Ctrl", ShortcutManager.CommaSymbol]),
        (nameof(MainViewModel.CommandShowSettingsShortcutsCommand), ["Ctrl", ShortcutManager.QuestionMarkSymbol]),
        (nameof(MainViewModel.CommandExitCommand), ["Ctrl", "W"]),
        (nameof(MainViewModel.CommandQuitApplicationCommand), ["Ctrl", "Q"]),
    ];

    internal static bool IsLinuxDesktopDefault(string actionName) =>
        LinuxDesktopDefaults.Any(def => def.ActionName == actionName);

    /// <summary>
    /// macOS defaults that differ from Windows/Linux beyond Ctrl becoming Cmd, so the standard
    /// macOS shortcuts keep working (#14941): Cmd+H hides the app, Cmd+Space opens Spotlight,
    /// F11 shows the desktop, Cmd+G/Cmd+Shift+G are find next/previous and Cmd+Shift+Z is redo.
    /// Apple keyboards also have no Insert key and their Delete key is a backspace, and Option+letter
    /// types a character, so it must not be a default (Option+Shift+E is È on Italian layouts, #14508).
    /// Se.MigrateShortcuts moves persisted settings still on the old defaults (version 4).
    /// </summary>
    internal static readonly (string ActionName, string[] OldKeys, string[] NewKeys)[] MacOsDefaultChanges =
    [
        (nameof(MainViewModel.ShowReplaceCommand), ["Win", "H"], ["Win", "Alt", "F"]),
        (nameof(MainViewModel.TogglePlayPause2Command), ["Win", nameof(Avalonia.Input.Key.Space)], []),
        (nameof(MainViewModel.WaveformSetStartCommand), [nameof(Avalonia.Input.Key.F11)], [nameof(Avalonia.Input.Key.F9)]),
        (nameof(MainViewModel.FindNextCommand), [nameof(Avalonia.Input.Key.F3)], ["Win", "G"]),
        (nameof(MainViewModel.FindPreviousCommand), ["Shift", nameof(Avalonia.Input.Key.F3)], ["Win", "Shift", "G"]),
        (nameof(MainViewModel.ShowGoToLineCommand), ["Win", "G"], ["Ctrl", "G"]),
        (nameof(MainViewModel.ShowAutoTranslateCommand), ["Win", "Shift", "G"], ["Win", "Shift", "T"]),
        (nameof(MainViewModel.RedoCommand), ["Win", "Y"], ["Win", "Shift", "Z"]),
        (nameof(MainViewModel.InsertLineAfterCommand), ["Alt", nameof(Avalonia.Input.Key.Insert)], ["Win", "Alt", "I"]),
        (nameof(MainViewModel.InsertLineBeforeCommand), ["Win", "Shift", nameof(Avalonia.Input.Key.Insert)], ["Win", "Alt", "Shift", "I"]),
        (nameof(MainViewModel.DeleteSelectedLinesCommand), ["Delete"], ["Win", nameof(Avalonia.Input.Key.Back)]),
        (nameof(MainViewModel.ExtendSelectedToPreviousCommand), ["Alt", "Shift", nameof(Avalonia.Input.Key.E)], ["Win", "Alt", "Shift", nameof(Avalonia.Input.Key.E)]),
    ];

    private static List<SeShortCut> GetBuiltInDefaultShortcuts(MainViewModel vm, bool isMacOS)
    {
        var cmd = isMacOS ? "Win" : "Ctrl";

        List<SeShortCut> defaults =
        [
            new(nameof(vm.UndoCommand), [cmd, "Z"]),
            new(nameof(vm.RedoCommand), [cmd, "Y"]),
            new(nameof(vm.ShowGoToLineCommand), [cmd, "G"]),
            new(nameof(vm.ShowCommandPaletteCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.K)], ShortcutCategory.General),
            new(nameof(vm.AddOrEditBookmarkCommand), [cmd, "Shift", "B"]),
            new(nameof(vm.GoToPreviousLineCommand), ["Alt", "Up"]),
            new(nameof(vm.GoToNextLineCommand), ["Alt", "Down"]),
            // Go to first/last line (also sets the video position by default, #13194).
            new(nameof(vm.GoToFirstLineCommand), [cmd, nameof(Avalonia.Input.Key.Home)], ShortcutCategory.General),
            new(nameof(vm.GoToLastLineCommand), [cmd, nameof(Avalonia.Input.Key.End)], ShortcutCategory.General),
            new(nameof(vm.SelectAllLinesCommand), [cmd, "A"], ShortcutCategory.SubtitleGrid),
            new(nameof(vm.InverseSelectionCommand), [cmd, "Shift", "I"], ShortcutCategory.SubtitleGrid),
            new(nameof(vm.ToggleLinesItalicOrSelectedTextCommand), [cmd, "I"], ShortcutCategory.SubtitleGrid),
            new(nameof(vm.DeleteSelectedLinesCommand), ["Delete"], ShortcutCategory.SubtitleGrid),
            new(nameof(vm.ShowOcrImageCommand), [cmd, nameof(Avalonia.Input.Key.P)], ShortcutCategory.SubtitleGridAndTextBox), // like the OCR window (#17066)
            new(nameof(vm.ShowFindCommand), [cmd, "F"], ShortcutCategory.General),
            new(nameof(vm.FindNextCommand), [nameof(Avalonia.Input.Key.F3)], ShortcutCategory.General),
            new(nameof(vm.FindPreviousCommand), ["Shift", nameof(Avalonia.Input.Key.F3)], ShortcutCategory.General),
            new(nameof(vm.ShowReplaceCommand), [cmd, "H"], ShortcutCategory.General),
            new(nameof(vm.ShowMultipleReplaceCommand), [cmd, "Shift", "R"], ShortcutCategory.General),
            // On macOS the plain Option+Shift+Cmd+D chord never reaches the app (#14508), so add
            // Control there; on Windows/Linux the three-modifier default stays as before.
            new(nameof(vm.OpenDataFolderCommand), isMacOS
                ? ["Ctrl", cmd, "Alt", "Shift", "D"]
                : [cmd, "Alt", "Shift", "D"], ShortcutCategory.General),
            new(nameof(vm.SaveLanguageFileCommand), [cmd, "Alt", "Shift", "L"], ShortcutCategory.General),
            new(nameof(vm.CommandFileNewCommand), [cmd, "N"], ShortcutCategory.General),
            new(nameof(vm.CommandFileOpenCommand), [cmd, "O"], ShortcutCategory.General),
            new(nameof(vm.CommandFileSaveCommand), [cmd, "S"], ShortcutCategory.General),
            new(nameof(vm.TogglePlayPauseCommand), [nameof(Avalonia.Input.Key.Space)], ShortcutCategory.General),
            new(nameof(vm.TogglePlayPause2Command), [cmd, nameof(Avalonia.Input.Key.Space)], ShortcutCategory.General),
            new(nameof(vm.VideoOneSecondBackCommand), [nameof(Avalonia.Input.Key.Left)], ShortcutCategory.General),
            new(nameof(vm.VideoOneSecondForwardCommand), [nameof(Avalonia.Input.Key.Right)], ShortcutCategory.General),
            new(nameof(vm.ShowHelpCommand), [nameof(Avalonia.Input.Key.F1)], ShortcutCategory.General),
            new(nameof(vm.ShowSourceViewCommand), [nameof(Avalonia.Input.Key.F2)], ShortcutCategory.General),
            // Forward delete for Apple keyboards, where the Delete key is only a backspace.
            // Default on macOS only: on PC keyboards Shift is often still held right after
            // typing an uppercase letter, and there Shift+Backspace must stay a backspace.
            .. isMacOS
                ? new SeShortCut[] { new(nameof(vm.TextBoxDeleteForwardCommand), ["Shift", nameof(Avalonia.Input.Key.Back)], ShortcutCategory.TextBox) }
                : [],
            // Shift+Delete cut is not in Avalonia's native keymap (unlike Ctrl+Insert copy and
            // Shift+Insert paste), so the Windows-standard gesture needs a default binding, while
            // the copy/paste alternatives stay unbound by default (#13711).
            new(nameof(vm.TextBoxCut2Command), ["Shift", nameof(Avalonia.Input.Key.Delete) ], ShortcutCategory.TextBox),
            new(nameof(vm.TextBoxCutCommand), [cmd, nameof(Avalonia.Input.Key.X)], ShortcutCategory.TextBox),
            new(nameof(vm.TextBoxPasteCommand), [cmd, nameof(Avalonia.Input.Key.V)], ShortcutCategory.TextBox),
            new(nameof(vm.TextBoxCopyCommand), [cmd, nameof(Avalonia.Input.Key.C)], ShortcutCategory.TextBox),
            new(nameof(vm.TextBoxSelectAllCommand), [cmd, nameof(Avalonia.Input.Key.A)], ShortcutCategory.TextBox),
            new(nameof(vm.SubtitleGridCutCommand), [cmd, nameof(Avalonia.Input.Key.X)], ShortcutCategory.SubtitleGrid),
            new(nameof(vm.SubtitleGridPasteCommand), [cmd, nameof(Avalonia.Input.Key.V)], ShortcutCategory.SubtitleGrid),
            new(nameof(vm.SubtitleGridCopyCommand), [cmd, nameof(Avalonia.Input.Key.C)], ShortcutCategory.SubtitleGrid),
            new(nameof(vm.ListErrorsCommand), [cmd, nameof(Avalonia.Input.Key.F8)], ShortcutCategory.SubtitleGrid),
            new(nameof(vm.GoToPreviousErrorCommand), ["Shift", nameof(Avalonia.Input.Key.F8)], ShortcutCategory.SubtitleGrid),
            new(nameof(vm.GoToNextErrorCommand), [nameof(Avalonia.Input.Key.F8)], ShortcutCategory.SubtitleGrid),
            new(nameof(vm.ShowSpellCheckCommand), ["Alt", nameof(Avalonia.Input.Key.F7)], ShortcutCategory.SubtitleGrid),
            new(nameof(vm.ShowToolsChangeCasingCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.C)], ShortcutCategory.General),
            new(nameof(vm.ShowToolsFixCommonErrorsCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.F)], ShortcutCategory.General),
            new(nameof(vm.ShowToolsAiReviewCommand), [cmd, "Alt", nameof(Avalonia.Input.Key.R)], ShortcutCategory.General),
            new(nameof(vm.ShowToolsBatchConvertCommand), [cmd, nameof(Avalonia.Input.Key.B)], ShortcutCategory.General),
            new(nameof(vm.ShowToolsRemoveTextForHearingImpairedCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.H)], ShortcutCategory.General),
            new(nameof(vm.ShowSyncAdjustAllTimesCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.A)], ShortcutCategory.General),
            new(nameof(vm.WaveformPasteFromClipboardCommand), [cmd, nameof(Avalonia.Input.Key.V)], ShortcutCategory.Waveform),
            new(nameof(vm.WaveformCopyToClipboardCommand), [cmd, nameof(Avalonia.Input.Key.C)], ShortcutCategory.Waveform),
            new(nameof(vm.FillSelectedLinesWithClipboardCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.V)], ShortcutCategory.SubtitleGrid),

            // Tools / dialogs (V4 defaults)
            new(nameof(vm.CommandFileSaveAsCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.S)], ShortcutCategory.General),
            new(nameof(vm.MergeSelectedLinesCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.M)], ShortcutCategory.General),
            new(nameof(vm.ShowAutoTranslateCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.G)], ShortcutCategory.General),
            new(nameof(vm.AutoTranslateSelectedLinesCommand), [cmd, "Alt", "Shift", nameof(Avalonia.Input.Key.T)], ShortcutCategory.General),
            new(nameof(vm.ShowTwoPointSyncCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.D2)], ShortcutCategory.General),
            new(nameof(vm.ShowPointSyncCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.P)], ShortcutCategory.General),
            new(nameof(vm.ShowFindDoubleWordsCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.D)], ShortcutCategory.General),
            new(nameof(vm.ShowAddToNameListCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.L)], ShortcutCategory.General),
            new(nameof(vm.RightToLeftToggleCommand), [cmd, "Shift", "Alt", nameof(Avalonia.Input.Key.R)], ShortcutCategory.General),

            // Timing / creation (V4 defaults)
            // Note: WaveformSetEndAndGoToNext deliberately ships without its V4 default (F10).
            // Bare F10 activates the main menu bar (Windows standard, #11745), and a registered
            // single-key F10 shortcut suppresses that (#12504) - so a shipped F10 default would
            // permanently kill F10 menu activation for everyone (#13083). Users who want the V4
            // behavior can still assign F10 to the action themselves; that user-defined shortcut
            // then wins over the menu toggle. Se.MigrateShortcuts clears the old persisted default.
            new(nameof(vm.WaveformSetStartCommand), [nameof(Avalonia.Input.Key.F11)], ShortcutCategory.General),
            new(nameof(vm.WaveformSetEndCommand), [nameof(Avalonia.Input.Key.F12)], ShortcutCategory.General),
            // V4 default (#15800). macOS already has F9 on "set start" (MacOsDefaultChanges).
            .. isMacOS
                ? []
                : new SeShortCut[] { new(nameof(vm.WaveformSetStartAndOffsetTheRestCommand), [nameof(Avalonia.Input.Key.F9)], ShortcutCategory.General) },
            new(nameof(vm.InsertLineAfterCommand), ["Alt", nameof(Avalonia.Input.Key.Insert)], ShortcutCategory.General),
            new(nameof(vm.InsertLineBeforeCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.Insert)], ShortcutCategory.General),
            new(nameof(vm.AutoBreakCommand), [cmd, "Alt", nameof(Avalonia.Input.Key.B)], ShortcutCategory.General),
            new(nameof(vm.PlaySelectedLinesWithoutLoopCommand), [nameof(Avalonia.Input.Key.F5)], ShortcutCategory.General),
            new(nameof(vm.ExtendSelectedToNextCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.E)], ShortcutCategory.General),
            new(nameof(vm.ToggleTranslationModeCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.O)], ShortcutCategory.General),
            new(nameof(vm.ExtendSelectedToPreviousCommand), ["Alt", "Shift", nameof(Avalonia.Input.Key.E)], ShortcutCategory.General),

            // Text casing / split (V4 defaults)
            new(nameof(vm.SelectionToLowerCommand), [cmd, nameof(Avalonia.Input.Key.U)], ShortcutCategory.General),
            new(nameof(vm.SelectionToUpperCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.U)], ShortcutCategory.General),
            new(nameof(vm.ToggleCasingCommand), [cmd, "Shift", nameof(Avalonia.Input.Key.F3)], ShortcutCategory.General),
            new(nameof(vm.SplitAtTextBoxCursorPositionCommand), [cmd, "Alt", nameof(Avalonia.Input.Key.V)], ShortcutCategory.General),

            // Video / waveform / navigation (V4 defaults)
            new(nameof(vm.FocusSelectedLineCommand), [cmd, nameof(Avalonia.Input.Key.L)], ShortcutCategory.General),
            new(nameof(vm.Video500MsBackCommand), ["Alt", nameof(Avalonia.Input.Key.Left)], ShortcutCategory.General),
            new(nameof(vm.Video500MsForwardCommand), ["Alt", nameof(Avalonia.Input.Key.Right)], ShortcutCategory.General),
            new(nameof(vm.VideoFullScreenCommand), ["Alt", nameof(Avalonia.Input.Key.Return)], ShortcutCategory.General),
            new(nameof(vm.VideoFullScreen2Command), ["Alt", "NumPadReturn"], ShortcutCategory.General),
            new(nameof(vm.CycleWaveformDrawStyleCommand), ["Ctrl", "Shift", nameof(Avalonia.Input.Key.W)], ShortcutCategory.General),
            new(nameof(vm.WaveformVerticalZoomInCommand), ["Shift", nameof(Avalonia.Input.Key.Add)], ShortcutCategory.General),
            new(nameof(vm.WaveformVerticalZoomOutCommand), ["Shift", nameof(Avalonia.Input.Key.Subtract)], ShortcutCategory.General),
            new(nameof(vm.PauseCommand), [cmd, "Alt", nameof(Avalonia.Input.Key.P)], ShortcutCategory.General),
            new(nameof(vm.SetupLikeSe4Command), [cmd, nameof(Avalonia.Input.Key.D4)], ShortcutCategory.General),
        ];

        if (isMacOS)
        {
            foreach (var change in MacOsDefaultChanges)
            {
                var index = defaults.FindIndex(s => s.ActionName == change.ActionName);
                if (change.NewKeys.Length == 0)
                {
                    defaults.RemoveAt(index);
                }
                else
                {
                    defaults[index].Keys = [.. change.NewKeys];
                }
            }
        }

        return defaults;
    }

    public class AvailableShortcut
    {
        public string Name { get; set; }
        public ShortcutCategory Category { get; set; }
        public ShortcutGroup Group { get; set; }

        public AvailableShortcut(IRelayCommand relayCommand, string shortcutName)
        {
            Name = shortcutName;
            RelayCommand = relayCommand;
            Category = ShortcutCategory.General;
            Group = ShortcutGroupUi.FromCategory(ShortcutCategory.General);
        }

        public AvailableShortcut(IRelayCommand relayCommand, string shortcutName, ShortcutCategory category)
        {
            Name = shortcutName;
            RelayCommand = relayCommand;
            Category = category;
            Group = ShortcutGroupUi.FromCategory(category);
        }

        public IRelayCommand RelayCommand { get; set; }
    }
}

/// <summary>Which lines a "move lines X ms" shortcut shifts (#14789).</summary>
public enum MoveLinesScope
{
    Selected,
    SelectedAndForward,
    All,
}
