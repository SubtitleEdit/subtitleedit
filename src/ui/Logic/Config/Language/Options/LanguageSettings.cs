using Nikse.SubtitleEdit.Core.Enums;

namespace Nikse.SubtitleEdit.Logic.Config.Language.Options;

public class LanguageSettings
{
    public string DialogStyle { get; set; }

    public string DialogStyleDashSecondLineWithoutSpace { get; set; }
    public string DialogStyleDashSecondLineWithSpace { get; set; }
    public string DialogStyleDashBothLinesWithSpace { get; set; }
    public string DialogStyleDashBothLinesWithoutSpace { get; set; }

    public string ContinuationStyle { get; set; }
    public string ContinuationStyleNoneTrailingDots { get; set; }
    public string ContinuationStyleNoneLeadingTrailingDots { get; set; }
    public string ContinuationStyleNoneTrailingEllipsis { get; set; }
    public string ContinuationStyleNoneLeadingTrailingEllipsis { get; set; }
    public string ContinuationStyleOnlyTrailingDots { get; set; }
    public string ContinuationStyleLeadingTrailingDots { get; set; }
    public string ContinuationStyleOnlyTrailingEllipsis { get; set; }
    public string ContinuationStyleLeadingTrailingEllipsis { get; set; }
    public string ContinuationStyleLeadingTrailingDash { get; set; }
    public string ContinuationStyleLeadingTrailingDashDots { get; set; }

    public string CpsLineLengthStyle { get; set; }
    public string CpsLineLengthIgnoreTagsRegex { get; set; }
    public string CpsLineLengthStyleCalcAll { get; set; }
    public string CpsLineLengthStyleCalcNoSpaceCpsOnly { get; set; }
    public string CpsLineLengthStyleCalcNoSpace { get; set; }
    public string CpsLineLengthStyleCalcCjk { get; set; }
    public string CpsLineLengthStyleCalcCjkNoSpace { get; set; }
    public string CpsLineLengthStyleCalcIncludeCompositionCharacters { get; set; }
    public string CpsLineLengthStyleCalcIncludeCompositionCharactersNotSpace { get; set; }
    public string CpsLineLengthStyleCalcNoSpaceOrPunctuation { get; set; }
    public string CpsLineLengthStyleCalcNoSpaceOrPunctuationCpsOnly { get; set; }
    public string CpsLineLengthStyleCalcIgnoreArabicDiacritics { get; set; }
    public string CpsLineLengthStyleCalcIgnoreArabicDiacriticsNoSpace { get; set; }

    public string SearchSettingsDotDotDot { get; set; }
    public string Network { get; set; }
    public string FileTypeAssociations { get; set; }
    public string FileAssociationsRequireAdmin { get; set; }
    public string FileAssociationsRestricted { get; set; }
    public string FileAssociationsPendingX { get; set; }
    public string OpenWindowsFileAssociations { get; set; }
    public string TextBoxColorTags { get; set; }
    public string ShowUnicodeControlCharacters { get; set; }
    public string TextBoxLiveSpellCheck { get; set; }
    public string TextBoxCenterText { get; set; }
    public string TextBoxFontBold { get; set; }
    public string TextBoxFontSize { get; set; }
    public string SubtitleTextBoxAndGridFontName { get; set; }
    public string SubtitleGridFontSize { get; set; }
    public string SubtitleGridTextSingleLine { get; set; }
    public string SubtitleGridTextSingleLineSeparator { get; set; }
    public string SubtitleGridTextDisplay { get; set; }
    public string SubtitleGridTextDisplayClip { get; set; }
    public string SubtitleGridTextDisplayWrap { get; set; }
    public string SubtitleGridTextDisplayEllipsis { get; set; }
    public string SubtitleEditBoxPosition { get; set; }
    public string SubtitleEditBoxPositionBelow { get; set; }
    public string SubtitleEditBoxPositionInline { get; set; }
    public string SubtitleEditBoxPositionAbove { get; set; }
    public string ShowErrorsAndBookmarksPanel { get; set; }
    public string SubtitleGridLiveSpellCheck { get; set; }
    public string SubtitleGridCenterText { get; set; }
    public string SubtitleGridShowFormatting { get; set; }
    public string SubtitleGridFormattingIgnoreFontSize { get; set; }
    public string ShowUpDownStartTime { get; set; }
    public string ShowUpDownEndTime { get; set; }
    public string ShowUpDownDuration { get; set; }
    public string ShowUpDownLabels { get; set; }
    public string ShowButtonHints { get; set; }
    public string ShowTimeCodeModeInStatusBar { get; set; }
    public string ShowVideoOffsetInStatusBar { get; set; }
    public string GridCompactMode { get; set; }
    public string GridAlternatingRows { get; set; }
    public string GridAlternatingRowColor { get; set; }
    public string GridAlternatingRowColorDark { get; set; }
    public string UiFont { get; set; }
    public string IconTheme { get; set; }
    public string DarkThemeForegroundColor { get; set; }
    public string DarkThemeBackgroundColor { get; set; }
    public string ShowGridLines { get; set; }
    public string ShowHorizontalLineAboveToolbar { get; set; }
    public string BookmarkColor { get; set; }
    public string BookmarkColor2 { get; set; }
    public string BookmarkColor3 { get; set; }
    public string BookmarkColor4 { get; set; }
    public string BookmarkColor5 { get; set; }
    public string BookmarkColor6 { get; set; }
    public string SpellCheckHighlightColor { get; set; }
    public string SingleLineMaxLength { get; set; }
    public string OptimalCharsPerSec { get; set; }
    public string MaxWordsPerMin { get; set; }
    public string MinDurationMs { get; set; }
    public string MaxDurationMs { get; set; }
    public string MinGapMs { get; set; }
    public string MinGapFrames { get; set; }
    public string MinGapCalculateDotDotDot { get; set; }
    public string MinGapCalculateTitle { get; set; }
    public string MinGapCalculateFrames { get; set; }
    public string MinGapCalculateXFramesAtYGivesZMs { get; set; }
    public string MinGapCalculateUseXAsNewGap { get; set; }
    public string UnbreakSubtitlesShortThan { get; set; }
    public string AutoBreakLineEndingEarly { get; set; }
    public string AutoBreakCommaBreakEarly { get; set; }
    public string AutoBreakDashEarly { get; set; }
    public string AutoBreakUsePixelWidth { get; set; }
    public string AutoBreakPreferBottomHeavy { get; set; }
    public string AutoBreakPreferBottomPercent { get; set; }
    public string UseDoNotBreakAfterList { get; set; }
    public string UseTranslationPostProcessDictionary { get; set; }
    public string DoNotBreakAfterListRegionHint { get; set; }
    public string NewEmptyDefaultMs { get; set; }
    public string TimeCodeUpDownStepMs { get; set; }
    public string MoveSelectedLinesStepMs { get; set; }
    public string MoveStartEndStepMs { get; set; }
    public string MoveLinesShortenNeighbor { get; set; }
    public string PromptBeforeDelete { get; set; }
    public string RememberPositionAndSize { get; set; }
    public string TitleBarFullFileName { get; set; }
    public string ShowRecentFiles { get; set; }
    public string OpenLastFileOnStart { get; set; }
    public string RememberFindHistory { get; set; }
    public string AutoSave { get; set; }
    public string CheckSubtitleFileChangedOutside { get; set; }
    public string ConfirmOverwriteSubtitleFileChangedOutside { get; set; }
    public string AutoBackupOn { get; set; }
    public string AutoBackupIntervalMinutes { get; set; }
    public string AutoBackupDeleteAfterDays { get; set; }
    public string SettingsBackupOn { get; set; }
    public string SettingsBackupIntervalDays { get; set; }
    public string SettingsBackupMaxCount { get; set; }
    public string TargetEncodingOnOpen { get; set; }
    public string TargetEncodingAsIs { get; set; }
    public string AutoTrimWhiteSpace { get; set; }
    public string RemoveBlankLinesWhenOpening { get; set; }
    public string Utf8WithBom { get; set; }
    public string Utf8WithoutBom { get; set; }
    public string DefaultEncoding { get; set; }
    public string ColorDurationTooShort { get; set; }
    public string ColorDurationTooLong { get; set; }
    public string ColorTextTooLong { get; set; }
    public string ColorTextTooWide { get; set; }
    public string ColorTextTooManyLines { get; set; }
    public string ColorTextTooManyLinesX { get; set; }
    public string ColorTextAsterisk { get; set; }
    public string ColorCharactersPerSecond { get; set; }
    public string ColorWordsPerMinute { get; set; }
    public string ColorOverlap { get; set; }
    public string ColorGapTooShort { get; set; }
    public string ColorGapInRange { get; set; }
    public string ShowErrorDetailsOnHover { get; set; }
    public string GapRangeMs { get; set; }
    public string GapRangeFrames { get; set; }
    public string ErrorBackgroundColor { get; set; }
    public string CustomErrorRules { get; set; }
    public string CustomErrorRulesHighlight { get; set; }
    public string CustomErrorRulesHint { get; set; }
    public string CustomErrorRuleSelected { get; set; }
    public string CustomErrorRuleTest { get; set; }
    public string CustomErrorRuleTestMatch { get; set; }
    public string CustomErrorRuleTestNoMatch { get; set; }
    public string CustomErrorRulesOn { get; set; }
    public string CustomErrorRulesOff { get; set; }
    public string WaveformDrawGridLines { get; set; }
    public string WaveformUseSkiaRenderer { get; set; }
    public string WaveformShowNumberAndDuration { get; set; }
    public string WaveformShowCps { get; set; }
    public string WaveformShowBookmarks { get; set; }
    public string WaveformCenterVideoPositionAlsoWhenPaused { get; set; }
    public string WaveformSelectCurrentSubtitleWhilePaused { get; set; }
    public string WaveformRememberZoom { get; set; }
    public string WaveformShowToolbar { get; set; }
    public string WaveformShowToolbarEdit { get; set; }
    public string WaveformShowToolbarEditLabel { get; set; }
    public string WaveformSpectrogramCombinedWaveformHeight { get; set; }
    public string WaveformFocusTextboxAfterInsertNew { get; set; }
    public string WaveformInvertMouseWheel { get; set; }
    public string WaveformMouseWheelSetsVideoPosition { get; set; }
    public string WaveformMouseWheelVideoPositionStep { get; set; }
    public string WaveformMouseWheelStepOneFrame { get; set; }
    public string WaveformMouseWheelStepOneSecond { get; set; }
    public string WaveformMouseWheelStepMilliseconds { get; set; }
    public string WaveformSnapToShotChanges { get; set; }
    public string WaveformSnapToFrames { get; set; }
    public string WaveformSnapToShotChangesPixels { get; set; }
    public string WaveformSnapToShotChangeStartMaxSeconds { get; set; }
    public string WaveformSnapToShotChangeEndMaxSeconds { get; set; }
    public string WaveformSnapToShotChangeSameShotEndMaxSeconds { get; set; }
    public string WaveformGuessStartOffsetMs { get; set; }
    public string WaveformGuessEndOffsetMs { get; set; }
    public string WaveformShotChangesAutoGenerate { get; set; }
    public string WaveformTextFontSize { get; set; }
    public string WaveformTextFontBold { get; set; }
    public string WaveformTextColor { get; set; }
    public string WaveformOriginalTextColor { get; set; }
    public string TimelineTrackFontSize { get; set; }
    public string TimelineTrackBarColor { get; set; }
    public string WaveformColor { get; set; }
    public string WaveformBackgroundColor { get; set; }
    public string WaveformSelectedColor { get; set; }
    public string DownloadFfmpeg { get; set; }
    public string FixCommonErrorsSkipStep1 { get; set; }

    // Plugins
    public string ShowPluginsMenu { get; set; }

    // Network
    public string ProxyAddress { get; set; }
    public string Password { get; set; }
    public string ProxyDomain { get; set; }
    public string ProxyUseSystemCredentials { get; set; }
    public string ProxyBypassList { get; set; }
    public string ProxyBypassListHint { get; set; }

    // Updates
    public string Updates { get; set; }
    public string CheckForUpdatesOnStartup { get; set; }
    public string CheckForUpdatesChannel { get; set; }
    public string CheckForUpdatesChannelStable { get; set; }
    public string CheckForUpdatesChannelStableAndBeta { get; set; }

    public string DefaultFormat { get; set; }
    public string DefaultSaveAsFormat { get; set; }
    public string FavoriteSubtitleFormats { get; set; }
    public string FavoriteLanguages { get; set; }
    public string NVivoExportTenths { get; set; }
    public string WebVttUseXTimestampMap { get; set; }
    public string AssaAutoSetResolution { get; set; }
    public string AssaAutoSetResolutionPrompt { get; set; }

    public string VideoControls { get; set; }
    public string VideoControlsEdit { get; set; }
    public string VideoControlsPositionText { get; set; }
    public string VideoControlsVideoFileName { get; set; }
    public string VideoControlsPlayerName { get; set; }
    public string VideoControlsPreviousSubtitle { get; set; }
    public string VideoControlsNextSubtitle { get; set; }
    public string ShowFrameRateAfterVideoFileName { get; set; }
    public string ShowResolutionAfterVideoFileName { get; set; }
    public string FullscreenHideControls { get; set; }
    public string ShowSecondarySubtitleDialog { get; set; }
    public string RememberSecondarySubtitleFile { get; set; }
    public string AutoOpenVideoFile { get; set; }
    public string AutoDetectSmpteTiming { get; set; }
    public string DownloadMpv { get; set; }
    public string DownloadVlc { get; set; }
    public string AllowSingleLetterShortcutsInTextbox { get; set; }
    public string AllowTextNavigationShortcutsInTextbox { get; set; }
    public string SpellCheckEnglishTreatInApostropheAsIng { get; set; }
    public string GoToLineNumberSetsVideoPosition { get; set; }
    public string AdjustAllTimesRememberLineSelectionChoice { get; set; }
    public string MergeKeepEndTime { get; set; }
    public string MergeKeepEndTimeOnlyAssa { get; set; }
    public string MergeAutoBreak { get; set; }
    public string FilesAndLogs { get; set; }
    public string ShowErrorLogFile { get; set; }
    public string ShowToolsLogFile { get; set; }
    public string WriteToolsLog { get; set; }
    public string ShowSettingsFile { get; set; }
    public string ShowAssaLayer { get; set; }
    public string ShowActorBox { get; set; }
    public string WaveformCursorColor { get; set; }
    public string WaveformShotChangeColor { get; set; }
    public string WaveformGridColor { get; set; }
    public string WaveformParagraphLeftColor { get; set; }
    public string WaveformParagraphRightColor { get; set; }
    public string WaveformFancyHighColor { get; set; }
    public string WaveformFocusOnMouseOver { get; set; }

    public string ResetAllSettings { get; set; }
    public string ResetShortcuts { get; set; }
    public string ResetRecentFiles { get; set; }
    public string ResetMultipleReplaceRules { get; set; }
    public string ResetAppearance { get; set; }
    public string ResetAutoTranslate { get; set; }
    public string ResetWindowPositionAndSize { get; set; }
    public string ResetSettingsTitle { get; set; }
    public string OpenRuleFile { get; set; }
    public string ExportProfiles { get; set; }
    public string SaveRuleProfilesFile { get; set; }
    public string RuleProfilesExportedX { get; set; }
    public string RuleProfilesImportedX { get; set; }
    public string UseSpecialStyleAfterLongGaps { get; set; }
    public string AddSpace { get; set; }
    public string ProcessIfEndsWithComma { get; set; }
    public string RemoveComma { get; set; }
    public string EditContinuationStyleCustom { get; set; }
    public string LongGapThreshold { get; set; }
    public string AfterLongGap { get; set; }
    public string ResetSyntaxColoring { get; set; }
    public string ResetWaveform { get; set; }
    public string ResetRules { get; set; }
    public string TimeCodeMode { get; set; }
    public string TimeCodeModeTime { get; set; }
    public string TimeCodeModeFrames { get; set; }
    public string TimeCodeModeFrameNumbers { get; set; }
    public string FrameModeSnapToVideoFrames { get; set; }
    public string TextBoxLimitNewLines { get; set; }
    public string TextBoxAutoWrapWhileTyping { get; set; }
    public string AllowCtrlShiftToChangeTextDirection { get; set; }
    public string MpvOpenGl { get; set; }
    public string MpvSoftwareRendering { get; set; }
    public string MpvMetalRendering { get; set; }
    public string MpvWidRendering { get; set; }
    public string WaveFormsAndSpectrogramFoldersContainsX { get; set; }
    public string DeleteWaveformAndSpectrogramFoldersQuestion { get; set; }
    public string WaveformGenerateSpectrogram { get; set; }
    public string WaveformAutoGenerate { get; set; }
    public string WaveformSpectrogramMode { get; set; }
    public string WaveformRightClickSelectsSubtitle { get; set; }
    public string WaveformDrawStyle { get; set; }
    public string WaveformExtractAudioFormat { get; set; }
    public string WaveformExtractAudioSampleRate { get; set; }
    public string WaveformExtractAudioSampleRateOriginal { get; set; }
    public string WaveformExtractAudioBitRate { get; set; }
    public string FfmpegUseCenterChannelOnly { get; set; }
    public string VlcWidRendering { get; set; }
    public string FfmpegSoftwareRendering { get; set; }
    public string DownloadFfmpegLibs { get; set; }
    public string SubtitleGridEnterKeyAction { get; set; }
    public string SubtitleSingleClickAction { get; set; }
    public string SubtitleDoubleClickAction { get; set; }
    public string SubtitleGridCenterSelectedRow { get; set; }
    public string SubtitleGridCenterSelectedRowPosition { get; set; }
    public string CopyTextBlankLineBetweenSubtitles { get; set; }
    public string SaveAsBehavior { get; set; }
    public string FileChangedOutsideAction { get; set; }
    public string FileChangedOutsideReloadWhenUnmodified { get; set; }
    public string FileChangedOutsideAlwaysAsk { get; set; }
    public string FileChangedOutsideNever { get; set; }
    public string DefaultSaveLocation { get; set; }
    public string DefaultSaveLocationSourceFileFolder { get; set; }
    public string DefaultSaveLocationLastUsedFolder { get; set; }
    public string DefaultSaveLocationVideoFileFolder { get; set; }
    public string DefaultSaveLocationSubtitleFileFolder { get; set; }
    public string DefaultSaveLocationCustomFolder { get; set; }
    public string SaveAsAppendLanguageCode { get; set; }
    public string GridGoToSubtitleAndSetVideoPosition { get; set; }
    public string GridGoToNextLine { get; set; }
    public string GridGoToSubtitleOnlyWaveformOnly { get; set; }
    public string GridGoToSubtitleAndPause { get; set; }
    public string GridGoToSubtitleAndPlay { get; set; }
    public string GridGoToSubtitleAndPauseAndFocusTextBox { get; set; }
    public string GridFocusTextBox { get; set; }
    public string GridGoToSubtitleAndPlayAndFocusTextBox { get; set; }
    public string SubtitleListActionVideoGoToPositionAndPlayCurrentAndPause { get; set; }
    public string SubtitleListActionVideoGoToPositionMinus1SecAndPause { get; set; }
    public string SubtitleListActionVideoGoToPositionMinusHalfSecAndPause { get; set; }
    public string SubtitleListActionVideoGoToPositionMinus1SecAndPlay { get; set; }
    public string SubtitleGridFormattingNone { get; set; }
    public string SubtitleGridFormattingShowFormatting { get; set; }
    public string SubtitleGridFormattingShowTags { get; set; }
    public string SubtitleGridFormattingHideTags { get; set; }
    public string SubtitleGridFormattingShowFormattingKeepTags { get; set; }
    public string WaveformParagraphBackgroundColor { get; set; }
    public string WaveformParagraphSelectedBackgroundColor { get; set; }
    public string WaveformAllowOverlap { get; set; }
    public string WaveformSetVideoPositionOnMoveStartEnd { get; set; }
    public string SaveAsBehaviorUseSubtitleVideoFilename { get; set; }
    public string SaveAsBehaviorUseVideoSubtitleFilename { get; set; }
    public string SaveAsBehaviorUseVideoFileName { get; set; }
    public string SaveAsBehaviorUseSubtitleFileName { get; set; }
    public string SaveAsAppendLanguageCodeTwoLetter { get; set; }
    public string SaveAsAppendLanguageCodeLanguageName { get; set; }
    public string SplitOddLineActionWeightTop { get; set; }
    public string SplitOddLineActionWeightBottom { get; set; }
    public string SplitOddLinesAction { get; set; }
    public string SplitAtVideoAndTextBoxPositionAllowEmptySecond { get; set; }
    public string SplitBehavior { get; set; }
    public string SplitBehaviorGapLeft { get; set; }
    public string SplitBehaviorGapCenter { get; set; }
    public string SplitBehaviorGapRight { get; set; }
    public string OcrUseWordSplitList { get; set; }
    public string OcrGuessUnknownWords { get; set; }
    public string SpellCheckRememberUseAlwaysList { get; set; }
    public string FixShortDisplayTimesAllowMoveStartTime { get; set; }
    public string SpeechToTextSelectedLinesPromptFirstTimeOnly { get; set; }
    public string MultipleReplaceShowDotDotDotButtons { get; set; }
    public string GridFocusTextboxAfterInsertNew { get; set; }
    public string UndoRedoGoToChangedLine { get; set; }
    public string MusicSymbol { get; set; }
    public string MusicSymbolsToReplace { get; set; }
    public string TextToSpeechPromptMergeContinuationLines { get; set; }
    public string TextToSpeechPromptSkipNoiseLines { get; set; }
    public string TextToSpeechPromptDetectSpeakers { get; set; }
    public string UseFocusedButtonBackgroundColor { get; set; }
    public string FocusedButtonBackgroundColor { get; set; }
    public string AccentColor { get; set; }
    public string UseCustomAccentColor { get; set; }
    public string AccentColorHint { get; set; }
    public string ForceCrLfOnSave { get; set; }
    public string LinuxClipboardUseExternalTool { get; set; }
    public string ShowFormatLimitWarning { get; set; }
    public string ShowEncodingWarning { get; set; }
    public string TextBoxButtonShowAutoBreak { get; set; }
    public string TextBoxButtonShowUnbreak { get; set; }
    public string TextBoxButtonShowItalic { get; set; }
    public string TextBoxButtonShowBold { get; set; }
    public string TextBoxButtonShowAlignment { get; set; }
    public string TextBoxButtonShowUnderline { get; set; }
    public string TextBoxButtonShowSplit { get; set; }
    public string TextBoxButtonShowColor { get; set; }
    public string TextBoxButtonShowFont { get; set; }
    public string TextBoxButtonShowRemoveFormatting { get; set; }
    public string TextBoxButtonShowAiAssistant { get; set; }
    public string TextBoxButtonShowRecordSpeech { get; set; }
    public string TextBoxUnicodeButtons { get; set; }
    public string WaveformSingleClickAction { get; set; }
    public string WaveformJumpPosition { get; set; }
    public string WaveformJumpOffsetPercent { get; set; }
    public string WaveformKeepIfVisible { get; set; }
    public string WaveformCenterSubtitle { get; set; }
    public string WaveformNearLeftEdge { get; set; }
    public string WaveformDoubleClickAction { get; set; }
    public string AllSettings { get; set; }
    public string UiScale { get; set; }
    public string UiFontSize { get; set; }
    public string WindowsRenderingMode { get; set; }
    public string WindowsRenderingModeDefault { get; set; }
    public string WindowsRenderingModeRedirectionSurface { get; set; }
    public string WindowsRenderingModeLowLatencySwapChain { get; set; }
    public string WindowsRenderingModeSoftware { get; set; }
    public string TextSelectionOpacity { get; set; }
    public string WaveformToolbarItems { get; set; }
    public string MatchIconColorToTheme { get; set; }
    public string AnimateEmptyVideoBackdrop { get; set; }
    public string HighlightFrequentMenuCommands { get; set; }
    public string HighlightFrequentMenuCommandsHint { get; set; }
    public string ShowActorName { get; set; }
    public string ActorNameSize { get; set; }
    public string UseActorColors { get; set; }
    public string AboveSubtitle { get; set; }
    public string BeforeSubtitle { get; set; }
    public string ActorNameOnly { get; set; }
    public string SubtitleTextOnly { get; set; }
    public string ActorNameAndText { get; set; }
    public string ActorDisplayOff { get; set; }
    public string SubtitlePreviewProperties { get; set; }
    public string UsePositionFromSubtitleFile { get; set; }
    public string MarginIsPartOfSubtitleArea { get; set; }
    public string TextJustify { get; set; }
    public string Deinterlace { get; set; }
    public string DeinterlaceOff { get; set; }
    public string DeinterlaceAuto { get; set; }
    public string DeinterlaceAlways { get; set; }
    public string PixelWidthInfo { get; set; }
    public string SpellCheckEngineHunSpelll { get; set; }
    public string SpellCheckEngineMsWord { get; set; }
    public string SpellCheckEngine { get; set; }
    public string WaveformColorThemesDotDotDot { get; set; }
    public string WaveformColorTheme { get; set; }
    public string WaveformSaveAsCustomTheme { get; set; }
    public string WaveformLoadThemeDotDotDot { get; set; }
    public string WaveformExportThemeDotDotDot { get; set; }
    public string WaveformSaveCustomThemeTitle { get; set; }
    public string WaveformThemeFileType { get; set; }
    public string InvalidWaveformTheme { get; set; }
    public string WaveformThemeHighContrast { get; set; }
    public string WaveformThemeOceanBlue { get; set; }
    public string WaveformThemeWarmSunset { get; set; }
    public string WaveformThemeForest { get; set; }
    public string WaveformThemeMidnightPurple { get; set; }
    public string WaveformThemeRetroAmber { get; set; }
    public string WaveformThemeIce { get; set; }

    public LanguageSettings()
    {
        DialogStyle = "Dialog style";
        DialogStyleDashBothLinesWithSpace = "Dash both lines with space";
        DialogStyleDashBothLinesWithoutSpace = "Dash both lines without space";
        DialogStyleDashSecondLineWithSpace = "Dash second line with space";
        DialogStyleDashSecondLineWithoutSpace = "Dash second line without space";

        ContinuationStyle = "Continuation style";
        ContinuationStyleNoneTrailingDots = "None, dots for pauses (trailing only)";
        ContinuationStyleNoneLeadingTrailingDots = "None, dots for pauses";
        ContinuationStyleNoneTrailingEllipsis = "None, ellipsis for pauses (trailing only)";
        ContinuationStyleNoneLeadingTrailingEllipsis = "None, ellipsis for pauses";
        ContinuationStyleOnlyTrailingDots = "Dots (trailing only)";
        ContinuationStyleLeadingTrailingDots = "Dots";
        ContinuationStyleOnlyTrailingEllipsis = "Ellipsis (trailing only)";
        ContinuationStyleLeadingTrailingEllipsis = "Ellipsis";
        ContinuationStyleLeadingTrailingDash = "Dash";
        ContinuationStyleLeadingTrailingDashDots = "Dash, but dots for pauses";

        CpsLineLengthStyle = "Cps/line-length";
        CpsLineLengthIgnoreTagsRegex = "Ignore custom tags (regex)";
        CpsLineLengthStyleCalcAll = "Count all characters";
        CpsLineLengthStyleCalcNoSpaceCpsOnly = "Count all except space, cps only";
        CpsLineLengthStyleCalcNoSpace = "Count all except space";
        CpsLineLengthStyleCalcCjk = "CJK 1, Latin 0.5";
        CpsLineLengthStyleCalcCjkNoSpace = "CJK 1, Latin 0.5, space 0";
        CpsLineLengthStyleCalcIncludeCompositionCharacters = "Include composition characters";
        CpsLineLengthStyleCalcIncludeCompositionCharactersNotSpace = "Include composition characters, not space";
        CpsLineLengthStyleCalcNoSpaceOrPunctuation = "No space or punctuation ()[]-:;,.!?";
        CpsLineLengthStyleCalcNoSpaceOrPunctuationCpsOnly = "No space or punctuation, CPS only";
        CpsLineLengthStyleCalcIgnoreArabicDiacritics = "Ignore Arabic diacritics";
        CpsLineLengthStyleCalcIgnoreArabicDiacriticsNoSpace = "Ignore Arabic diacritics, no space";

        SearchSettingsDotDotDot = "Search for settings...";
        Network = "Network";
        FileTypeAssociations = "File type associations";
        FileAssociationsRequireAdmin = "Administrator privileges are required to change file associations.";
        FileAssociationsRestricted = "Security restrictions prevent changes to file associations.";
        FileAssociationsPendingX = "Choose the default app in Windows Settings for these file types: {0}";
        OpenWindowsFileAssociations = "Open Windows Settings to set file associations manually?";
        TextBoxCenterText = "Center text in subtitle text box";
        TextBoxColorTags = "Color tags (HTML/ASSA) in subtitle text box";
        ShowUnicodeControlCharacters = "Show Unicode control characters in the subtitle text box";
        TextBoxLiveSpellCheck = "Live spell check in subtitle text box";    
        TextBoxFontBold = "Bold text in subtitle text box";
        TextBoxFontSize = "Font size in subtitle text box";
        SubtitleTextBoxAndGridFontName = "UI font in subtitle text box and grid";
        SubtitleGridFontSize = "Font size in subtitle grid";
        SubtitleGridTextSingleLine = "Show subtitle text as single line in grid";
        SubtitleGridTextSingleLineSeparator = "Single line separator (e.g. <br />)";
        SubtitleGridTextDisplay = "Subtitle text fit in grid";
        SubtitleGridTextDisplayClip = "Clip (single line)";
        SubtitleGridTextDisplayWrap = "Wrap to fit window";
        SubtitleGridTextDisplayEllipsis = "Single line with ellipsis";
        SubtitleEditBoxPosition = "Subtitle text box position";
        SubtitleEditBoxPositionBelow = "Text box below grid";
        SubtitleEditBoxPositionInline = "Inline editing in grid";
        SubtitleEditBoxPositionAbove = "Text box above grid";
        ShowErrorsAndBookmarksPanel = "Show errors and bookmarks left of the subtitle grid";
        SubtitleGridLiveSpellCheck = "Live spell check in subtitle grid";
        SubtitleGridCenterText = "Center text in subtitle grid";
        SubtitleGridShowFormatting = "Show formatted (HTML/ASSA) text in subtitle grid";
        SubtitleGridFormattingIgnoreFontSize = "Ignore font size when showing formatting in subtitle grid";
        ShowUpDownStartTime = "Show up/down control for \"Show\"";
        ShowUpDownEndTime = "Show up/down control for \"Hide\"";
        ShowUpDownDuration = "Show up/down control for \"Duration\"";
        ShowUpDownLabels = "Show labels for up/down controls (Show/Hide/Duration)";
        ShowButtonHints = "Show button hints";
        ShowTimeCodeModeInStatusBar = "Show time code mode in status bar";
        ShowVideoOffsetInStatusBar = "Show video offset button in status bar";
        GridCompactMode = "Use compact mode for grids";
        GridAlternatingRows = "Use alternating row colors in grid";
        GridAlternatingRowColor = "Alternating row color (light theme)";
        GridAlternatingRowColorDark = "Alternating row color (dark theme)";
        UiFont = "UI font";
        IconTheme = "Icon theme";
        DarkThemeForegroundColor = "Dark theme foreground color";
        DarkThemeBackgroundColor = "Dark theme background color";
        ShowGridLines = "Show grid lines";
        ShowHorizontalLineAboveToolbar = "Show horizontal line above toolbar";
        BookmarkColor = "Bookmark color";
        BookmarkColor2 = "Bookmark color 2";
        BookmarkColor3 = "Bookmark color 3";
        BookmarkColor4 = "Bookmark color 4";
        BookmarkColor5 = "Bookmark color 5";
        BookmarkColor6 = "Bookmark color 6";
        SpellCheckHighlightColor = "Spell check highlight color";
        SingleLineMaxLength = "Single line max length";
        OptimalCharsPerSec = "Optimal chars/sec";
        MaxWordsPerMin = "Max words/min";
        MinDurationMs = "Min duration (ms)";
        MaxDurationMs = "Max duration (ms)";
        MinGapMs = "Min gap (ms)";
        MinGapFrames = "Min gap (frames)";
        MinGapCalculateDotDotDot = "Calculate minimum gap from a frame rate...";
        MinGapCalculateTitle = "Min. gap between subtitles in ms";
        MinGapCalculateFrames = "Min. gap in frames";
        MinGapCalculateXFramesAtYGivesZMs = "{0} frames at a frame rate of {1} gives {2} milliseconds.";
        MinGapCalculateUseXAsNewGap = "Use \"{0}\" milliseconds as new minimum gap?";
        UnbreakSubtitlesShortThan = "Unbreak subtitles shorter than";
        AutoBreakLineEndingEarly = "Auto-break early for end of sentence (.!?)";
        AutoBreakCommaBreakEarly = "Auto-break early for comma";
        AutoBreakDashEarly = "Auto-break early for dash or speaker names (dialogs)";
        AutoBreakUsePixelWidth = "Auto-break by pixel width";
        AutoBreakPreferBottomHeavy = "Auto-break prefer bottom heavy";
        AutoBreakPreferBottomPercent = "Auto-break bottom heavy percentage";
        UseDoNotBreakAfterList = "Use do-not-break-after list";
        UseTranslationPostProcessDictionary = "Auto-translate: show post-processing dictionary";
        DoNotBreakAfterListRegionHint = "Each list is used for all regions of its language, for example the Portuguese list for both Portugal (pt-PT) and Brazil (pt-BR).";
        NewEmptyDefaultMs = "Default new subtitle duration (ms)";
        TimeCodeUpDownStepMs = "Time up/down increment (ms)";
        MoveSelectedLinesStepMs = "Move selected lines shortcut step (ms)";
        MoveStartEndStepMs = "Move start/end shortcut step (ms)";
        MoveLinesShortenNeighbor = "Move lines: shorten previous/next line instead of overlapping it";
        PromptBeforeDelete = "Prompt before delete";
        RememberPositionAndSize = "Remember window position and size";
        TitleBarFullFileName = "Show full file path in title bar";
        ShowRecentFiles = "Show recent files (for reopen)";
        OpenLastFileOnStart = "Open last recent file on start";
        RememberFindHistory = "Remember find and replace history";
        AutoSave = "Auto-save (save the open file while editing)";
        CheckSubtitleFileChangedOutside = "Check for subtitle file changed by another program when activating window";
        ConfirmOverwriteSubtitleFileChangedOutside = "Ask before overwriting subtitle file changed by another program";
        AutoBackupOn = "Auto-backup";
        AutoBackupIntervalMinutes = "Auto-backup interval (minutes)";
        AutoBackupDeleteAfterDays = "Auto-backup retention (days)";
        SettingsBackupOn = "Auto-backup settings (Settings.json)";
        SettingsBackupIntervalDays = "Settings backup interval (days, 0 = every start)";
        SettingsBackupMaxCount = "Settings backups to keep";
        TargetEncodingOnOpen = "Target encoding auto-selected on open";
        TargetEncodingAsIs = "As is";
        AutoTrimWhiteSpace = "Auto-trim white-space";
        RemoveBlankLinesWhenOpening = "Remove blank lines when opening a subtitle";
        Utf8WithBom = "UTF-8 with BOM";
        Utf8WithoutBom = "UTF-8 without BOM";
        DefaultEncoding = "Default encoding";
        ColorDurationTooShort = "Color duration if too short";
        ColorDurationTooLong = "Color duration if too long";
        ColorTextTooLong = "Color text if too long";
        ColorTextTooWide = "Color text if too wide (pixels)";
        ColorTextTooManyLines = "Color text if more than 2 lines";
        ColorTextTooManyLinesX = "Color text if more than {0} lines";
        ColorTextAsterisk = "Color text with asterisk (*)";
        ColorCharactersPerSecond = "Color characters/sec if too high";
        ColorWordsPerMinute = "Color words/min if too high";
        ColorOverlap = "Color time code overlap";
        ColorGapTooShort = "Color if gap is too short";
        ColorGapInRange = "Color if gap is in range";
        ShowErrorDetailsOnHover = "Show error details on mouse hover";
        GapRangeMs = "Gap range (ms)";
        GapRangeFrames = "Gap range (frames)";
        ErrorBackgroundColor = "Error background color";
        CustomErrorRules = "Custom error rules";
        CustomErrorRulesHighlight = "Color lines matching a custom error rule";
        CustomErrorRulesHint = "A line whose text matches an enabled rule's regular expression is colored with the rule's color and counts as an error (List errors, Go to next error). The first matching rule decides the color.";
        CustomErrorRuleSelected = "Selected rule";
        CustomErrorRuleTest = "Test";
        CustomErrorRuleTestMatch = "The selected rule matches the sample text";
        CustomErrorRuleTestNoMatch = "The selected rule does not match the sample text";
        CustomErrorRulesOn = "Custom error rules: on";
        CustomErrorRulesOff = "Custom error rules: off";
        WaveformDrawGridLines = "Draw grid lines";
        WaveformUseSkiaRenderer = "Use Skia renderer";
        WaveformShowNumberAndDuration = "Show # + duration";
        WaveformShowCps = "Show chars/sec";
        WaveformShowBookmarks = "Show bookmarks";
        WaveformFocusOnMouseOver = "Focus on mouse over";
        WaveformCenterVideoPositionAlsoWhenPaused = "Keep playhead centered also while paused";
        WaveformSelectCurrentSubtitleWhilePaused = "Select current subtitle also while paused";
        WaveformRememberZoom = "Remember zoom (horizontal and vertical)";
        WaveformShowToolbar = "Show toolbar";
        WaveformShowToolbarEdit = "Edit toolbar...";
        WaveformShowToolbarEditLabel = "Toolbar items";
        WaveformSpectrogramCombinedWaveformHeight = "Waveform/spectrogram combined, waveform height %";
        WaveformFocusTextboxAfterInsertNew = "Focus text box after insert";
        WaveformInvertMouseWheel = "Invert mouse-wheel";
        WaveformMouseWheelSetsVideoPosition = "Mouse-wheel sets video position";
        WaveformMouseWheelVideoPositionStep = "Mouse-wheel video position step";
        WaveformMouseWheelStepOneFrame = "1 frame";
        WaveformMouseWheelStepOneSecond = "1 second";
        WaveformMouseWheelStepMilliseconds = "{0} ms";
        WaveformSnapToShotChanges = "Snap to shot changes (hold Shift to override)";
        WaveformSnapToFrames = "Snap to frames";
        WaveformSnapToShotChangesPixels = "Snap distance when dragging (pixels)";
        WaveformSnapToShotChangeStartMaxSeconds = "Snap to nearest shot change: max start distance (seconds)";
        WaveformSnapToShotChangeEndMaxSeconds = "Snap to nearest shot change: max end distance (seconds)";
        WaveformSnapToShotChangeSameShotEndMaxSeconds = "Snap to nearest shot change: max end distance when start and end share a cut (seconds)";
        WaveformGuessStartOffsetMs = "Guess start time from waveform: place start earlier by (ms)";
        WaveformGuessEndOffsetMs = "Guess end time from waveform: place end later by (ms)";
        WaveformShotChangesAutoGenerate = "Shot changes auto-generate";
        WaveformTextFontSize = "Waveform text font size";
        WaveformTextFontBold = "Waveform text font bold";
        WaveformTextColor = "Waveform text color";
        WaveformOriginalTextColor = "Waveform original text color";
        TimelineTrackFontSize = "Timeline track font size";
        TimelineTrackBarColor = "Timeline track bar color";
        WaveformColor = "Waveform color";
        WaveformBackgroundColor = "Waveform background color";
        WaveformSelectedColor = "Waveform selected color";
        DownloadFfmpeg = "Download ffmpeg";
        FixCommonErrorsSkipStep1 = "Fix common errors: skip step 1 (choose fixes)";

        // Plugins
        ShowPluginsMenu = "Show Plugins menu";

        // Network
        ProxyAddress = "Proxy address";
        Password = "Password";
        ProxyDomain = "Domain";
        ProxyUseSystemCredentials = "Use system credentials";
        ProxyBypassList = "Bypass proxy for";
        ProxyBypassListHint = "Semicolon separated host names that connect directly, e.g. \"internal.company.com;example.org\"";

        // Updates
        Updates = "Updates";
        CheckForUpdatesOnStartup = "Check for updates when the app starts";
        CheckForUpdatesChannel = "Notify about";
        CheckForUpdatesChannelStable = "Stable versions only";
        CheckForUpdatesChannelStableAndBeta = "Stable and beta versions";

        VideoControls = "Video controls";
        VideoControlsEdit = "Edit video controls...";
        VideoControlsPositionText = "Position / duration text";
        VideoControlsVideoFileName = "Video file name";
        VideoControlsPlayerName = "Video player name";
        VideoControlsPreviousSubtitle = "Previous subtitle";
        VideoControlsNextSubtitle = "Next subtitle";
        ShowFrameRateAfterVideoFileName = "Show frame rate after video file name";
        ShowResolutionAfterVideoFileName = "Show resolution after video file name";
        FullscreenHideControls = "Hide video controls in full-screen";
        ShowSecondarySubtitleDialog = "Show style dialog when opening a second subtitle file";
        RememberSecondarySubtitleFile = "Remember second subtitle file";
        AutoOpenVideoFile = "Auto-open video file when opening subtitle";
        AutoDetectSmpteTiming = "Auto-enable SMPTE timing for Timed Text files with non-drop SMPTE time codes";
        DownloadMpv = "Download mpv";
        DownloadVlc = "Download VLC";
        AllowSingleLetterShortcutsInTextbox = "Allow single-letter shortcuts in text box";
        AllowTextNavigationShortcutsInTextbox = "Allow shortcuts on text-navigation keys (Ctrl+Left/Right, Home/End) in text box";
        SpellCheckEnglishTreatInApostropheAsIng = "Spell check: Treat words ending in 'in'' as 'ing' (English only)";
        GoToLineNumberSetsVideoPosition = "Go-to-line-number also sets video position";
        AdjustAllTimesRememberLineSelectionChoice = "Adjust all times, remember line selection choice";
        MergeKeepEndTime = "Merge lines: keep end time (allow overlap with next subtitle)";
        MergeKeepEndTimeOnlyAssa = "Merge lines: keep end time only for \"Advanced Sub Station Alpha\"";
        MergeAutoBreak = "Merge lines: auto-break merged text (off keeps the lines' own line breaks)";
        DefaultFormat = "Default format";
        DefaultSaveAsFormat = "Default \"Save as\" format";
        FavoriteSubtitleFormats = "Favorite subtitle formats";
        NVivoExportTenths = "Round NVivo transcript timestamps to tenths of a second on export";
        WebVttUseXTimestampMap = "WebVTT: use X-TIMESTAMP-MAP (offset time codes on load)";
        AssaAutoSetResolution = "ASSA: set resolution (PlayResX/PlayResY) from the video when a video is opened";
        AssaAutoSetResolutionPrompt = "ASSA: ask before changing the resolution to match the video (otherwise resample automatically)";
        FavoriteLanguages = "Favorite languages";
        FilesAndLogs = "Files and logs";
        ShowErrorLogFile = "Show error log file";
        ShowToolsLogFile = "Show tools log file";
        WriteToolsLog = "Write tools log";
        ShowSettingsFile = "Show settings file";
        ShowAssaLayer = "Show ASSA layer box";
        ShowActorBox = "Show actor box";
        WaveformCursorColor = "Waveform cursor/head color";
        WaveformShotChangeColor = "Waveform shot change color";
        WaveformGridColor = "Waveform grid color";
        WaveformParagraphLeftColor = "Waveform left border color";
        WaveformParagraphRightColor = "Waveform right border color";
        WaveformFancyHighColor = "Waveform fancy high color";

        ResetAllSettings = "Reset all settings";
        ResetShortcuts = "Reset shortcuts";
        ResetRecentFiles = "Reset recent files";
        ResetMultipleReplaceRules = "Reset multiple replace rules";
        ResetAppearance = "Reset appearance";
        ResetAutoTranslate = "Reset auto-translate";
        ResetWindowPositionAndSize = "Reset window position and size";
        ResetSettingsTitle = "Reset settings";
        OpenRuleFile = "Open rule file";
        ExportProfiles = "Export profiles";
        SaveRuleProfilesFile = "Save rule profiles file";
        RuleProfilesExportedX = "{0} rule profiles exported";
        RuleProfilesImportedX = "{0} rule profiles imported";
        UseSpecialStyleAfterLongGaps = "Use special style after long gaps";
        AddSpace = "Add space";
        ProcessIfEndsWithComma = "Process if ends with comma";
        RemoveComma = "Remove comma";
        EditContinuationStyleCustom = "Edit custom continuation style";
        LongGapThreshold = "Long gap threshold (ms)";
        AfterLongGap = "After long gap:";
        ResetSyntaxColoring = "Reset syntax coloring";
        ResetWaveform = "Reset waveform";
        ResetRules = "Reset rules";
        TimeCodeMode = "Time code mode";
        TimeCodeModeTime = "Time (hh:mm:ss,zzz)";
        TimeCodeModeFrames = "Frames (hh:mm:ss:ff)";
        TimeCodeModeFrameNumbers = "Frame numbers";
        FrameModeSnapToVideoFrames = "Store times on video frames (not frames within each second)";
        TextBoxLimitNewLines = "Limit number of lines in subtitle text box";
        TextBoxAutoWrapWhileTyping = "Auto-wrap while typing";
        AllowCtrlShiftToChangeTextDirection = "Allow Ctrl+Shift to change text direction";
        MpvOpenGl = "libmpv - OpenGL";
        MpvWidRendering = "libmpv - Native Window ID rendering";
        MpvSoftwareRendering = "libmpv - Software rendering (slow)";
        MpvMetalRendering = "libmpv - Metal (needs restart)";
        VlcWidRendering = "libVLC - Native Window ID rendering";
        FfmpegSoftwareRendering = "FFmpeg";
        DownloadFfmpegLibs = "Download FFmpeg libraries (for the FFmpeg video player)";
        WaveFormsAndSpectrogramFoldersContainsX = "\"Waveforms\" and \"spectrogram\" folders contains {0}";
        DeleteWaveformAndSpectrogramFoldersQuestion = "Delete \"Waveforms\" and \"Spectrogram\" files?";
        WaveformGenerateSpectrogram = "Generate spectrogram";
        WaveformAutoGenerate = "Auto-generate waveform when opening a video";
        WaveformSpectrogramMode = "Spectrogram mode";
        WaveformRightClickSelectsSubtitle = "Select subtitle on right click";
        WaveformDrawStyle = "Waveform draw style";
        WaveformExtractAudioFormat = "Extract audio format";
        WaveformExtractAudioSampleRate = "Extract audio sample rate";
        WaveformExtractAudioSampleRateOriginal = "Original (keep source)";
        WaveformExtractAudioBitRate = "Extract audio bitrate (MP3/M4A)";
        FfmpegUseCenterChannelOnly = "Use only front center channel for 5.1 audio (FFmpeg)";
        SubtitleGridEnterKeyAction = "Subtitle grid Enter-key action";
        SubtitleSingleClickAction = "Subtitle grid single-click action";
        SubtitleDoubleClickAction = "Subtitle grid double-click action";
        SubtitleGridCenterSelectedRow = "Subtitle grid, center when selecting prev/next row";
        SubtitleGridCenterSelectedRowPosition = "Subtitle grid, centered row position (% from top, 50 = middle)";
        CopyTextBlankLineBetweenSubtitles = "Copy text, empty line between subtitles";
        SaveAsBehavior = "\"Save as\" behavior";
        FileChangedOutsideAction = "Subtitle file changed by another program";
        FileChangedOutsideReloadWhenUnmodified = "Reload if nothing is unsaved, otherwise ask";
        FileChangedOutsideAlwaysAsk = "Always ask";
        FileChangedOutsideNever = "Do nothing";
        DefaultSaveLocation = "Default save location";
        DefaultSaveLocationSourceFileFolder = "Folder of subtitle/video file";
        DefaultSaveLocationLastUsedFolder = "Last used folder";
        DefaultSaveLocationVideoFileFolder = "Video file folder";
        DefaultSaveLocationSubtitleFileFolder = "Subtitle file folder";
        DefaultSaveLocationCustomFolder = "Custom folder";
        SaveAsAppendLanguageCode = "\"Save as\" append language code";
        GridGoToSubtitleAndSetVideoPosition = "Go to subtitle and set video position";
        GridGoToNextLine = "Go to next line";
        GridGoToSubtitleOnlyWaveformOnly = "Go to subtitle only (waveform only)";
        GridGoToSubtitleAndPause = "Go to subtitle and pause";
        GridGoToSubtitleAndPlay = "Go to subtitle and play";
        GridGoToSubtitleAndPauseAndFocusTextBox = "Go to subtitle and pause and focus text box";
        GridFocusTextBox = "Focus text box (keep video position)";
        GridGoToSubtitleAndPlayAndFocusTextBox = "Go to subtitle and play and focus text box";
        SubtitleListActionVideoGoToPositionAndPlayCurrentAndPause = "Go to video position, play current, and pause";
        SubtitleListActionVideoGoToPositionMinus1SecAndPause = "Go to video position - 1 s and pause";
        SubtitleListActionVideoGoToPositionMinusHalfSecAndPause = "Go to video position - 0.5 s and pause";
        SubtitleListActionVideoGoToPositionMinus1SecAndPlay = "Go to video position - 1 s and play";
        SubtitleGridFormattingNone = "No formatting";
        SubtitleGridFormattingShowFormatting = "Show formatting";
        SubtitleGridFormattingShowTags = "Show tags";
        SubtitleGridFormattingHideTags = "Hide tags";
        SubtitleGridFormattingShowFormattingKeepTags = "Show formatting, keep non-visual tags";
        WaveformParagraphBackgroundColor = "Waveform subtitle background color";
        WaveformParagraphSelectedBackgroundColor = "Waveform selected subtitle background color";
        WaveformAllowOverlap = "Allow overlap (when moving/resizing)";
        WaveformSetVideoPositionOnMoveStartEnd = "Set video position when moving start/end";
        SaveAsBehaviorUseSubtitleVideoFilename = "Use subtitle/video file name";
        SaveAsBehaviorUseVideoSubtitleFilename = "Use video/subtitle file name";
        SaveAsBehaviorUseVideoFileName = "Use video file name";
        SaveAsBehaviorUseSubtitleFileName = "Use subtitle file name";
        SaveAsAppendLanguageCodeTwoLetter = "Two-letter";
        SaveAsAppendLanguageCodeLanguageName = "Language name";
        SplitOddLineActionWeightTop = "Weight top";
        SplitOddLineActionWeightBottom = "Weight bottom";
        SplitOddLinesAction = "Split odd lines action";
        SplitAtVideoAndTextBoxPositionAllowEmptySecond = "Split at video and text box position: cursor at the end keeps all text in the first line (second line empty)";
        SplitBehavior = "Split behavior (split at video position)";
        SplitBehaviorGapLeft = "Add gap to the left of split point";
        SplitBehaviorGapCenter = "Add gap in the center of split point";
        SplitBehaviorGapRight = "Add gap to the right of split point";
        OcrUseWordSplitList = "OCR: use word split list";
        OcrGuessUnknownWords = "OCR: try to guess unknown words";
        SpellCheckRememberUseAlwaysList = "Spell check: remember \"Use always\" list";
        FixShortDisplayTimesAllowMoveStartTime = "Fix common errors: fix short display times may move start time";
        SpeechToTextSelectedLinesPromptFirstTimeOnly = "Speech to text: selected lines, prompt for language/engine first time only";
        MultipleReplaceShowDotDotDotButtons = "Multiple replace: show context menu buttons";
        GridFocusTextboxAfterInsertNew = "Grid: focus text box after insert new subtitle";
        UndoRedoGoToChangedLine = "Undo/redo: go to changed line (and video position)";
        MusicSymbol = "Music symbol";
        MusicSymbolsToReplace = "Music symbols to replace (separated by comma)";
        TextToSpeechPromptMergeContinuationLines = "Text to speech: prompt to merge continuation lines";
        TextToSpeechPromptSkipNoiseLines = "Text to speech: prompt to skip sound/music lines";
        TextToSpeechPromptDetectSpeakers = "Text to speech: prompt to detect speaker names in the text";
        UseFocusedButtonBackgroundColor = "Use focused button background color";
        FocusedButtonBackgroundColor = "Focused button background color";
        AccentColor = "Accent color";
        UseCustomAccentColor = "Use custom color";
        AccentColorHint = "Used for selected rows, highlighted text and other interface elements. By default, the color follows your theme or system settings.";
        ForceCrLfOnSave = "Force CR+LF on save (text subtitle files)";
        LinuxClipboardUseExternalTool = "Copy text via xclip/wl-copy (keeps accented characters)";
        ShowFormatLimitWarning = "Warn on save when lines exceed the format's limits (e.g. SCC 32 chars/line)";
        ShowEncodingWarning = "Warn on save when characters cannot be saved in the selected encoding (e.g. ANSI)";
        TextBoxButtonShowAutoBreak = "Text box: show auto-break button";
        TextBoxButtonShowUnbreak = "Text box: show unbreak button";
        TextBoxButtonShowItalic = "Text box: show italic button";
        TextBoxButtonShowBold = "Text box: show bold button";
        TextBoxButtonShowAlignment = "Text box: show alignment button";
        TextBoxButtonShowUnderline = "Text box: show underline button";
        TextBoxButtonShowSplit = "Text box: show split button";
        TextBoxButtonShowColor = "Text box: show color button";
        TextBoxButtonShowFont = "Text box: show font button";
        TextBoxButtonShowRemoveFormatting = "Text box: show remove formatting button";
        TextBoxButtonShowAiAssistant = "Text box: show AI assistant button";
        TextBoxButtonShowRecordSpeech = "Text box: show record speech button (microphone to text)";
        TextBoxUnicodeButtons = "Unicode control buttons beside the subtitle text box";
        WaveformSingleClickAction = "Waveform single-click action";
        WaveformJumpPosition = "Waveform position when jumping to a subtitle";
        WaveformJumpOffsetPercent = "Subtitle start offset from left edge (%)";
        WaveformKeepIfVisible = "Keep position if visible, otherwise center";
        WaveformCenterSubtitle = "Always center subtitle";
        WaveformNearLeftEdge = "Align subtitle start near left edge";
        WaveformDoubleClickAction = "Waveform double-click action (after single-click action)";
        AllSettings = "All settings";
        UiScale = "UI scale (%)";
        UiFontSize = "UI font size";
        WindowsRenderingMode = "Window rendering";
        WindowsRenderingModeDefault = "Default (WinUI composition)";
        WindowsRenderingModeRedirectionSurface = "Redirection surface (try if the desktop flickers through)";
        WindowsRenderingModeLowLatencySwapChain = "Low-latency swap chain";
        WindowsRenderingModeSoftware = "Software (no GPU, no libmpv OpenGL)";
        TextSelectionOpacity = "Text selection opacity (%)";
        WaveformToolbarItems = "Waveform toolbar items";
        MatchIconColorToTheme = "Match icon color to theme foreground color";
        AnimateEmptyVideoBackdrop = "Animate empty video backdrop";
        HighlightFrequentMenuCommands = "Show frequent menu commands in bold";
        HighlightFrequentMenuCommandsHint = "Show up to three commands per menu in bold after five uses. Recent choices count more.";
        ShowActorName = "Show actor name";
        ActorNameSize = "Actor name size (%)";
        UseActorColors = "Use actor colors";
        AboveSubtitle = "Above subtitle";
        BeforeSubtitle = "Before subtitle";
        ActorNameOnly = "Actor name";
        SubtitleTextOnly = "Subtitle text";
        ActorNameAndText = "Both";
        ActorDisplayOff = "Off";
        SubtitlePreviewProperties = "Subtitle preview properties";
        UsePositionFromSubtitleFile = "Use position from subtitle file (TTML/PAC/EBU STL)";
        MarginIsPartOfSubtitleArea = "Margin is part of the subtitle area";
        TextJustify = "Justify lines";
        Deinterlace = "Deinterlace video";
        DeinterlaceOff = "Off";
        DeinterlaceAuto = "Auto (interlaced frames only)";
        DeinterlaceAlways = "Always";
        PixelWidthInfo = "Green lines = max-width limit   |   Red area = text exceeds limit";
        SpellCheckEngineHunSpelll = "Hunspell";
        SpellCheckEngineMsWord = "MS Word";
        SpellCheckEngine = "Spell check engine";
        WaveformColorThemesDotDotDot = "Waveform color themes...";
        WaveformColorTheme = "Color theme:";
        WaveformSaveAsCustomTheme = "Save as custom theme...";
        WaveformLoadThemeDotDotDot = "Load theme...";
        WaveformExportThemeDotDotDot = "Export theme...";
        WaveformSaveCustomThemeTitle = "Save custom theme";
        WaveformThemeFileType = "Subtitle Edit waveform theme";
        InvalidWaveformTheme = "Not a waveform theme file.";
        WaveformThemeHighContrast = "High Contrast";
        WaveformThemeOceanBlue = "Ocean Blue";
        WaveformThemeWarmSunset = "Warm Sunset";
        WaveformThemeForest = "Forest";
        WaveformThemeMidnightPurple = "Midnight Purple";
        WaveformThemeRetroAmber = "Retro Amber";
        WaveformThemeIce = "Ice";
    }

    public string GetContinuationStyleName(ContinuationStyle continuationStyle)
    {
        return continuationStyle switch
        {
            Core.Enums.ContinuationStyle.NoneTrailingDots => ContinuationStyleNoneTrailingDots,
            Core.Enums.ContinuationStyle.NoneLeadingTrailingDots => ContinuationStyleNoneLeadingTrailingDots,
            Core.Enums.ContinuationStyle.NoneTrailingEllipsis => ContinuationStyleNoneTrailingEllipsis,
            Core.Enums.ContinuationStyle.NoneLeadingTrailingEllipsis => ContinuationStyleNoneLeadingTrailingEllipsis,
            Core.Enums.ContinuationStyle.OnlyTrailingDots => ContinuationStyleOnlyTrailingDots,
            Core.Enums.ContinuationStyle.LeadingTrailingDots => ContinuationStyleLeadingTrailingDots,
            Core.Enums.ContinuationStyle.OnlyTrailingEllipsis => ContinuationStyleOnlyTrailingEllipsis,
            Core.Enums.ContinuationStyle.LeadingTrailingEllipsis => ContinuationStyleLeadingTrailingEllipsis,
            Core.Enums.ContinuationStyle.LeadingTrailingDash => ContinuationStyleLeadingTrailingDash,
            Core.Enums.ContinuationStyle.LeadingTrailingDashDots => ContinuationStyleLeadingTrailingDashDots,
            Core.Enums.ContinuationStyle.Custom => Se.Language.General.Custom,
            _ => Se.Language.General.None,
        };
    }
}
