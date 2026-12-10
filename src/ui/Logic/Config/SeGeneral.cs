using Avalonia.Media;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Common.TextLengthCalculator;
using Nikse.SubtitleEdit.Core.Enums;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Nikse.SubtitleEdit.Logic.Config;

public class SeGeneral
{
    public string Version { get; set; }
    public string Language { get; set; }
    public int LayoutNumber { get; set; } = 0;
    public int? LayoutMigrationVersion { get; set; }

    public string CurrentProfile { get; set; }
    public List<RulesProfile> Profiles { get; set; }
    public int SubtitleLineMaximumPixelWidth { get; set; }
    public int SubtitleLineMaximumLength { get; set; } = 43;
    public int MaxNumberOfLines { get; set; }
    public bool SubtitleTextBoxLimitNewLines { get; set; } = true;
    public bool SubtitleTextBoxAutoWrapWhileTyping { get; set; }
    public double SubtitleMaximumCharactersPerSeconds { get; set; }
    public double SubtitleOptimalCharactersPerSeconds { get; set; }
    public double SubtitleMaximumWordsPerMinute { get; set; }
    public int UnbreakLinesShorterThan { get; set; }
    public string DialogStyle { get; set; }
    public string ContinuationStyle { get; set; }
    public string CpsLineLengthStrategy { get; set; }
    public string CpsLineLengthIgnoreTagsRegex { get; set; }

    public CustomContinuationStyle CustomContinuationStyle { get; set; }
    public bool FixContinuationStyleUncheckInsertsAllCaps { get; set; }
    public bool FixContinuationStyleUncheckInsertsItalic { get; set; }
    public bool FixContinuationStyleUncheckInsertsLowercase { get; set; }
    public bool FixContinuationStyleHideContinuationCandidatesWithoutName { get; set; }
    public bool FixContinuationStyleIgnoreLyrics { get; set; }


    /// <summary>
    /// The user's persisted frame-mode choice, stored as "UseFrameMode" in the settings file.
    /// Read <see cref="UseFrameMode"/> instead, so the temporary override is honored.
    /// </summary>
    [JsonPropertyName("UseFrameMode")]
    public bool UseFrameModePersisted { get; set; }

    /// <summary>
    /// Session-only frame mode, forced while a frame-based format (EBU STL) is the active
    /// format (#14076). Managed by the main view when the subtitle format changes; never saved.
    /// </summary>
    [JsonIgnore]
    public bool? UseFrameModeOverride { get; set; }

    [JsonIgnore]
    public bool UseFrameMode
    {
        get => UseFrameModeOverride ?? UseFrameModePersisted;
        set => UseFrameModePersisted = value;
    }

    /// <summary>
    /// In frame mode, show time codes as absolute frame numbers ("15230") instead of
    /// hh:mm:ss:ff, so a sync offset is a plain subtraction (#15603). Read
    /// <see cref="UseFrameNumbers"/> instead, which is only on while frame mode is.
    /// </summary>
    [JsonPropertyName("UseFrameNumbers")]
    public bool UseFrameNumbersPersisted { get; set; }

    [JsonIgnore]
    public bool UseFrameNumbers => UseFrameMode && UseFrameNumbersPersisted;

    /// <summary>
    /// In hh:mm:ss:ff frame mode, store a time as the video frame's own time instead of whole
    /// seconds plus the frame within the second (#16007). At 23.976/29.97 the hh:mm:ss:ff count
    /// restarts every second and drifts up to a frame from the video, so 00:01:58:22 is 118918 ms
    /// while the video frame - and the Blu-ray sup PTS - is at 118910 ms.
    /// </summary>
    public bool FrameModeSnapToVideoFrames { get; set; }

    public double DefaultFrameRate { get; set; }
    public double CurrentFrameRate { get; set; }
    public string DefaultSubtitleFormat { get; set; }
    public string DefaultSaveAsFormat { get; set; }
    public string FavoriteSubtitleFormats { get; set; }
    public string FavoriteLanguages { get; set; }
    public string DefaultEncoding { get; set; }
    public string SubtitleEnterKeyAction { get; set; }
    public string SubtitleSingleClickAction { get; set; }
    public string SubtitleDoubleClickAction { get; set; }
    public bool SubtitleGridCenterSelectedRow { get; set; }

    /// <summary>
    /// Where <see cref="SubtitleGridCenterSelectedRow"/> places the selected row, in percent of the
    /// grid height from the top: 50 is the middle, lower values keep more upcoming lines in view (#17363).
    /// </summary>
    public int SubtitleGridCenterSelectedRowPositionPercent { get; set; }

    /// <summary>
    /// "Copy text" (grid and waveform) puts an empty line between copied subtitles, like SE4.
    /// Off gives one subtitle per line.
    /// </summary>
    public bool CopyTextBlankLineBetweenSubtitles { get; set; } = true;
    public string SaveAsBehavior { get; set; }
    public string FileChangedOutsideAction { get; set; }
    public string SaveAsAppendLanguageCode { get; set; }
    public string DefaultSaveLocation { get; set; }
    public string DefaultSaveLocationCustomFolder { get; set; }
    public bool AutoConvertToUtf8 { get; set; }

    /// <summary>
    /// Only read while <see cref="AutoConvertToUtf8"/> is on: it selects the BOM variant, so
    /// "UTF-8 without BOM" stores true here and true in that switch too. Not a switch of its own
    /// (#9382).
    /// </summary>
    public bool AutoConvertToUtf8WithoutBom { get; set; }
    public bool AutoGuessAnsiEncoding { get; set; }
    public int MaxNumberOfLinesPlusAbort { get; set; }
    public int SubtitleMinimumDisplayMilliseconds { get; set; }
    public int SubtitleMaximumDisplayMilliseconds { get; set; }
    public MsOrFramesValue MinimumBetweenLines { get; set; } = new() { Milliseconds = 24, Frames = 2 };
    public int NewEmptyDefaultMs { get; set; }

    /// <summary>How much the time up/down controls change per step when the caret is on the
    /// milliseconds part, and how much the duration up/down changes per step. Frame mode always
    /// steps one frame (#12506).</summary>
    public int TimeCodeUpDownStepMs { get; set; }
    /// <summary>How far the "move selected lines X ms back/forward" shortcuts shift, in
    /// milliseconds (SE 4 had fixed 100 ms variants; #14789 asks for repeatable drift fixes).</summary>
    public int MoveSelectedLinesStepMs { get; set; }
    /// <summary>How far the "move start/end X ms back/forward" shortcuts move a line's start or
    /// end, in milliseconds - finer than a frame for hitting waveform edges. Visual Sync uses the
    /// same keys and step to move its video.</summary>
    public int MoveStartEndStepMs { get; set; }
    /// <summary>"Move selected lines (and following) X ms": when the move would run into the line
    /// before/after, shorten that line instead of overlapping it, like VisualSubSync (#15098).</summary>
    public bool MoveLinesShortenNeighbor { get; set; }
    /// <summary>Per-shortcut step for the "move lines, custom milliseconds" shortcuts (two slots
    /// per scope, each used by its back and forward commands). Configured via the gear button in
    /// Options > Shortcuts, like the custom video seek amounts.</summary>
    public int MoveSelectedLinesCustom1Ms { get; set; }
    public int MoveSelectedLinesCustom2Ms { get; set; }
    public int MoveSelectedLinesAndForwardCustom1Ms { get; set; }
    public int MoveSelectedLinesAndForwardCustom2Ms { get; set; }
    public int MoveAllLinesCustom1Ms { get; set; }
    public int MoveAllLinesCustom2Ms { get; set; }
    public bool PromptBeforeDelete { get; set; }
    public bool LockTimeCodes { get; set; }

    /// <summary>
    /// Whether retiming a translation line moves the original line it shows by the same amounts,
    /// keeping any offset between the two. Off lets the original's time codes be edited on their own.
    /// </summary>
    public bool LockOriginalToTranslation { get; set; }

    /// <summary>
    /// SE4 parity: whether an original subtitle that does not line up 1:1 may be edited (and
    /// therefore saved back over its file). Off means it is shown read-only, which is what protects
    /// the lines with no counterpart here (#13449). Remembered from the import prompt.
    /// </summary>
    public bool AllowEditOfOriginalSubtitle { get; set; }

    /// <summary>
    /// Whether that same prompt defaults to showing the original's non-matching lines as extra rows.
    /// Off by default - the plain side-by-side view is the familiar one, and showing the extra rows
    /// locks time codes. Remembered from the prompt (#13449).
    /// </summary>
    public bool ShowOriginalNonMatchingLines { get; set; }
    public bool RememberPositionAndSize { get; set; }

    /// <summary>
    /// Show the subtitle file's full path in the main window title instead of only its name (#14982).
    /// </summary>
    public bool TitleBarFullFileName { get; set; }
    public bool UndockVideoControls { get; set; }

    /// <summary>
    /// What was undocked when <see cref="UndockVideoControls"/> is set: Both, VideoOnly or WaveformOnly (#17218).
    /// </summary>
    public string UndockMode { get; set; } = "Both";
    public List<SeWindowPosition> WindowPositions { get; set; } = new List<SeWindowPosition>();
    public bool AutoSave { get; set; }
    public bool CheckSubtitleFileChangedOutside { get; set; }
    public bool ConfirmOverwriteSubtitleFileChangedOutside { get; set; }
    public bool AutoBackupOn { get; set; }
    public int AutoBackupIntervalMinutes { get; set; }
    public int AutoBackupDeleteAfterDays { get; set; }
    public bool SettingsBackupOn { get; set; }
    public int SettingsBackupIntervalDays { get; set; }
    public int SettingsBackupMaxCount { get; set; }
    public bool ForceCrLfOnSave { get; set; }

    /// <summary>
    /// Linux only: copy text via xclip/wl-copy instead of Avalonia's X11 clipboard, which turns
    /// non-ASCII characters into '?' for apps requesting the X11 STRING target (issue #15488).
    /// Falls back to Avalonia when neither tool is installed.
    /// </summary>
    public bool LinuxClipboardUseExternalTool { get; set; } = true;

    /// <summary>
    /// Warn before saving in a format with hard line limits (e.g. SCC's 32 chars x 4 lines) when
    /// some subtitles exceed them and will be re-wrapped/truncated. Cleared via "Do not show again".
    /// </summary>
    public bool ShowFormatLimitWarning { get; set; } = true;

    /// <summary>
    /// Warn before saving with an encoding (e.g. Windows-1252) that cannot hold every character -
    /// those are written as '?' (#17497). Cleared via "Do not show again".
    /// </summary>
    public bool ShowEncodingWarning { get; set; } = true;

    public bool ColorDurationTooShort { get; set; }
    public bool ColorDurationTooLong { get; set; }
    public bool ColorTextTooLong { get; set; }
    public bool ColorTextTooWide { get; set; }
    public int ColorTextTooWidePixels { get; set; }
    public string ColorTextTooWideFontName { get; set; }
    public int ColorTextTooWideFontSize { get; set; }
    public bool ColorTextTooManyLines { get; set; }

    /// <summary>Flag text with an asterisk - e.g. a "*" placeholder left instead of a translation.</summary>
    public bool ColorTextAsterisk { get; set; }
    public bool ColorCharactersPerSecond { get; set; }
    public bool ColorWordsPerMinute { get; set; }
    public bool ColorTimeCodeOverlap { get; set; }
    public bool ColorGapTooShort { get; set; }

    /// <summary>
    /// Color the gap when it falls inside [GapRangeMin, GapRangeMax] (inclusive) - the broadcast
    /// rule that a gap should be either closed (about 2 frames) or at least about 12 frames.
    /// </summary>
    public bool ColorGapInRange { get; set; }
    public MsOrFramesValue GapRangeMin { get; set; } = new() { Milliseconds = 120, Frames = 3 };
    public MsOrFramesValue GapRangeMax { get; set; } = new() { Milliseconds = 480, Frames = 12 };
    public string ErrorColor { get; set; }

    /// <summary>Show why a tinted grid cell is an error when the mouse hovers over it (#17188).</summary>
    public bool ShowErrorDetailsOnHover { get; set; }
    public bool ColorCustomErrorRules { get; set; }
    public List<SeCustomErrorRule> CustomErrorRules { get; set; } = new();

    public string FfmpegPath { get; set; }
    public bool FfmpegUseCenterChannelOnly { get; set; }
    public string LibMpvPath { get; set; }

    public string ProxyAddress { get; set; }
    public string ProxyUserName { get; set; }
    public string ProxyPassword { get; set; }
    public string ProxyDomain { get; set; }
    public bool ProxyUseDefaultCredentials { get; set; }
    public string ProxyBypassList { get; set; }

    public bool CheckForUpdatesOnStartup { get; set; } = true;

    // "Stable", "Beta" or empty = auto (users on a beta build get beta updates, stable users stable only)
    public string CheckForUpdatesChannel { get; set; } = string.Empty;

    public bool ShowColumnStartTime { get; set; }
    public bool ShowColumnEndTime { get; set; }
    public bool ShowColumnTeletext { get; set; }
    public bool TeletextAlignmentPreview { get; set; }
    public bool ShowColumnGap { get; set; }

    /// <summary>
    /// The "Shot in"/"Shot out" columns: signed distance from the cue to the nearest shot change,
    /// colored by the beautify time codes profile's zones. Off by default.
    /// </summary>
    public bool ShowColumnShotIn { get; set; }
    public bool ShowColumnShotOut { get; set; }
    public bool ShowColumnDuration { get; set; }
    public bool ShowColumnStyle { get; set; }
    public bool ShowColumnActor { get; set; }
    public bool ShowColumnCps { get; set; }
    public bool ShowColumnWpm { get; set; }
    public bool ShowColumnPixelWidth { get; set; }
    public bool ShowColumnLayer { get; set; }

    /// <summary>
    /// The forced-narrative column (#14322). Off by default - only dubbing/localization
    /// workflows that have to deliver a separate forced file need it.
    /// </summary>
    public bool ShowColumnForced { get; set; }

    /// <summary>
    /// The original image of each line after OCR (#17066), like the OCR window's image column.
    /// Only shown while the image source of the last OCR session is still kept; on by default.
    /// </summary>
    public bool ShowColumnOcrImage { get; set; }

    // Subtitle grid column widths (pixels) keyed by column key (DataGridColumn.Tag),
    // snapshotted on exit and restored on startup. The stretchy Text/OriginalText
    // columns are intentionally not stored so they keep filling the window (#11415).
    public Dictionary<string, double> SubtitleGridColumnWidths { get; set; } = new();

    // Subtitle grid column order as column keys (DataGridColumn.Tag), set from the
    // "Columns..." dialog (#14369). Empty = the built-in default order. Keys missing
    // from the list (columns added in a later version) keep their default position.
    public List<string> SubtitleGridColumnOrder { get; set; } = new();

    public bool SelectCurrentSubtitleWhilePlaying { get; set; }
    public bool WriteAn2Tag { get; set; }
    public bool AutoTrimWhiteSpace { get; set; }

    /// <summary>
    /// SE 4 parity (#13588): drop lines with no text when a subtitle file is opened or inserted.
    /// Off by default, like SE 4.
    /// </summary>
    public bool RemoveBlankLinesWhenOpening { get; set; }

    public long CurrentVideoOffsetInMs = 0;
    public bool CurrentVideoIsSmpte = false;

    /// <summary>
    /// Video offsets the user has applied, most recently used first, so the "Set video offset"
    /// dialog can offer them for one-click reuse instead of retyping the same time code every
    /// time (SE 4 parity). Capped at ten entries by the dialog.
    /// </summary>
    public List<long> VideoOffsetHistoryInMs { get; set; } = new List<long>();

    // The "Set video offset" switches, remembered so reopening the dialog (to Reset, say) does
    // not silently turn "Keep existing time codes" off and move the file's time codes (#17552).
    public bool VideoOffsetRelativeToCurrentVideoPosition { get; set; }
    public bool VideoOffsetKeepTimeCodes { get; set; }

    public SeGeneral()
    {
        Version = Se.Version;
        Language = "English";
        LayoutNumber = 0;
        SubtitleLineMaximumLength = 43;
        MaxNumberOfLines = 2;
        MaxNumberOfLinesPlusAbort = 1;
        UnbreakLinesShorterThan = 33;
        SubtitleMinimumDisplayMilliseconds = 1000;
        SubtitleMaximumDisplayMilliseconds = 8 * 1000;
        SubtitleMaximumCharactersPerSeconds = 25.0;
        SubtitleOptimalCharactersPerSeconds = 15.0;
        SubtitleMaximumWordsPerMinute = 400;
        DialogStyle = DialogType.DashBothLinesWithSpace.ToString();
        CpsLineLengthStrategy = nameof(CalcAll);
        CpsLineLengthIgnoreTagsRegex = string.Empty;
        ContinuationStyle = Core.Enums.ContinuationStyle.None.ToString();
        CustomContinuationStyle = new CustomContinuationStyle();
        FixContinuationStyleUncheckInsertsAllCaps = true;
        FixContinuationStyleUncheckInsertsItalic = true;
        FixContinuationStyleUncheckInsertsLowercase = true;
        FixContinuationStyleHideContinuationCandidatesWithoutName = true;
        FixContinuationStyleIgnoreLyrics = true;

        Profiles = new List<RulesProfile>();
        CurrentProfile = "Default";
        Profiles.Add(new RulesProfile
        {
            Name = CurrentProfile,
            SubtitleLineMaximumLength = SubtitleLineMaximumLength,
            MaxNumberOfLines = MaxNumberOfLines,
            MergeLinesShorterThan = UnbreakLinesShorterThan,
            SubtitleMaximumCharactersPerSeconds = (decimal)SubtitleMaximumCharactersPerSeconds,
            SubtitleOptimalCharactersPerSeconds = (decimal)SubtitleOptimalCharactersPerSeconds,
            SubtitleMaximumDisplayMilliseconds = SubtitleMaximumDisplayMilliseconds,
            SubtitleMinimumDisplayMilliseconds = SubtitleMinimumDisplayMilliseconds,
            SubtitleMaximumWordsPerMinute = (decimal)SubtitleMaximumWordsPerMinute,
            CpsLineLengthStrategy = CpsLineLengthStrategy,
            MinimumMillisecondsBetweenLines = MinimumBetweenLines.Milliseconds,
            DialogStyle = Enum.Parse<DialogType>(DialogStyle),
            ContinuationStyle = Enum.Parse<ContinuationStyle>(ContinuationStyle),
        });
        AddExtraProfiles(Profiles);

        UseFrameMode = false;
        DefaultFrameRate = 23.976;
        CurrentFrameRate = DefaultFrameRate;
        SubtitleLineMaximumPixelWidth = 576;
        DefaultSubtitleFormat = new SubRip().FriendlyName;
        DefaultEncoding = TextEncoding.Utf8WithBom;
        SubtitleEnterKeyAction = nameof(SubtitleEnterKeyActionType.GoToSubtitleAndSetVideoPosition);
        SubtitleSingleClickAction = nameof(SubtitleSingleClickActionType.None);
        SubtitleDoubleClickAction = nameof(SubtitleDoubleClickActionType.GoToSubtitleAndPause);
        SubtitleGridCenterSelectedRow = false;
        SubtitleGridCenterSelectedRowPositionPercent = 50;
        CopyTextBlankLineBetweenSubtitles = true;
        SaveAsBehavior = nameof(SaveAsBehaviourType.UseVideoFileNameThenSubtitleFileName);
        FileChangedOutsideAction = nameof(FileChangedOutsideActionType.ReloadWhenUnmodified);
        DefaultSaveLocation = nameof(DefaultSaveLocationType.SourceFileFolder);
        DefaultSaveLocationCustomFolder = string.Empty;
        SaveAsAppendLanguageCode = nameof(SaveAsLanguageAppendType.None);
        AutoConvertToUtf8 = false;
        AutoConvertToUtf8WithoutBom = false;
        AutoGuessAnsiEncoding = true;
        NewEmptyDefaultMs = 2000;
        TimeCodeUpDownStepMs = 100;
        MoveSelectedLinesStepMs = 100;
        MoveStartEndStepMs = 10;
        MoveSelectedLinesCustom1Ms = 10;
        MoveSelectedLinesCustom2Ms = 1000;
        MoveSelectedLinesAndForwardCustom1Ms = 10;
        MoveSelectedLinesAndForwardCustom2Ms = 1000;
        MoveAllLinesCustom1Ms = 10;
        MoveAllLinesCustom2Ms = 1000;
        PromptBeforeDelete = true;
        LockOriginalToTranslation = true;
        CheckSubtitleFileChangedOutside = true;
        ConfirmOverwriteSubtitleFileChangedOutside = true;
        AutoBackupOn = true;
        AutoBackupIntervalMinutes = 5;
        AutoBackupDeleteAfterDays = 90;
        SettingsBackupOn = true;
        SettingsBackupIntervalDays = 1;
        SettingsBackupMaxCount = 30;
        DefaultSaveAsFormat = new SubRip().FriendlyName;
        FavoriteSubtitleFormats = new SubRip().FriendlyName + ";" + new AdvancedSubStationAlpha().FriendlyName;
        FavoriteLanguages = string.Empty;
        CpsLineLengthStrategy = nameof(CalcAll);
        CpsLineLengthIgnoreTagsRegex = string.Empty;
        RememberPositionAndSize = true;

        ColorDurationTooShort = true;
        ColorDurationTooLong = true;
        ColorTextTooLong = true;
        ColorTextTooWide = false;
        ColorTextTooWidePixels = 1200;
        ColorTextTooWideFontName = "Arial";
        ColorTextTooWideFontSize = 40;
        ColorTextTooManyLines = true;
        ColorCharactersPerSecond = true;
        ColorWordsPerMinute = true;
        ColorTimeCodeOverlap = true;
        ColorGapTooShort = true;
        ErrorColor = Color.FromArgb(50, 255, 0, 0).FromColorToHex();
        ShowErrorDetailsOnHover = true;
        ColorCustomErrorRules = true;

        FfmpegPath = string.Empty;
        LibMpvPath = string.Empty;

        ProxyAddress = string.Empty;
        ProxyUserName = string.Empty;
        ProxyPassword = string.Empty;
        ProxyDomain = string.Empty;
        ProxyBypassList = string.Empty;

        ShowColumnStartTime = true;
        ShowColumnEndTime = true;
        ShowColumnGap = false;
        ShowColumnDuration = true;
        ShowColumnTeletext = true;
        ShowColumnOcrImage = true;
        TeletextAlignmentPreview = true;
    }

    public static void AddExtraProfiles(List<RulesProfile> profiles)
    {
        profiles.Add(new RulesProfile
        {
            Name = "Netflix (English)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 20,
            SubtitleOptimalCharactersPerSeconds = 15,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 833,
            SubtitleMaximumWordsPerMinute = 240,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashBothLinesWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.NoneLeadingTrailingEllipsis
        });
        profiles.Add(new RulesProfile
        {
            Name = "Netflix (Other languages)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 17,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 833,
            SubtitleMaximumWordsPerMinute = 204,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.NoneLeadingTrailingEllipsis
        });
        profiles.Add(new RulesProfile
        {
            Name = "Netflix (Dutch)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 17,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 833,
            SubtitleMaximumWordsPerMinute = 204,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashSecondLineWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.LeadingTrailingEllipsis
        });
        profiles.Add(new RulesProfile
        {
            Name = "Netflix (Simplified Chinese)",
            SubtitleLineMaximumLength = 16,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 17,
            SubtitleMaximumCharactersPerSeconds = 9,
            SubtitleOptimalCharactersPerSeconds = 9,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 833,
            SubtitleMaximumWordsPerMinute = 100,
            CpsLineLengthStrategy = "CalcAll",
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashBothLinesWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.LeadingTrailingEllipsis
        });
        profiles.Add(new RulesProfile
        {
            Name = "Amazon Prime (English/Spanish/French)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 17,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 1000,
            SubtitleMaximumWordsPerMinute = 204,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.NoneLeadingTrailingEllipsis,
        });
        profiles.Add(new RulesProfile
        {
            Name = "Amazon Prime (Arabic)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 20,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 1000,
            SubtitleMaximumWordsPerMinute = 240,
            CpsLineLengthStrategy = typeof(CalcAll).Name,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.NoneLeadingTrailingEllipsis,
        });
        profiles.Add(new RulesProfile
        {
            Name = "Amazon Prime (Danish)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 17,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 1000,
            SubtitleMaximumWordsPerMinute = 204,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashBothLinesWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.NoneLeadingTrailingEllipsis,
        });
        profiles.Add(new RulesProfile
        {
            Name = "Amazon Prime (Dutch)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 17,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 1000,
            SubtitleMaximumWordsPerMinute = 204,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 83, // 2 frames for 23.976 fps videos
            DialogStyle = DialogType.DashSecondLineWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.OnlyTrailingEllipsis,
        });
        profiles.Add(new RulesProfile
        {
            Name = "TikTok/YouTube-shorts (9:16)",
            SubtitleLineMaximumLength = 24,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 0,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5000,
            SubtitleMinimumDisplayMilliseconds = 700,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 0,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            // One to three words per cue, the common Shorts/TikTok caption style (issue #15295).
            Name = "TikTok/YouTube-shorts (1-3 words)",
            SubtitleLineMaximumLength = 15,
            MaxNumberOfLines = 1,
            MergeLinesShorterThan = 16,
            SubtitleMaximumCharactersPerSeconds = 30,
            SubtitleOptimalCharactersPerSeconds = 20,
            SubtitleMaximumDisplayMilliseconds = 3000,
            SubtitleMinimumDisplayMilliseconds = 300,
            SubtitleMaximumWordsPerMinute = 400,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 0,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "Arte (German/English)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 20,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 10000,
            SubtitleMinimumDisplayMilliseconds = 1000,
            SubtitleMaximumWordsPerMinute = 240,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 200, // 5 frames for 25 fps videos
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "Dutch professional subtitles (23.976/24 fps)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 15,
            SubtitleOptimalCharactersPerSeconds = 11,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 1400,
            SubtitleMaximumWordsPerMinute = 180,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 125,
            DialogStyle = DialogType.DashSecondLineWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.OnlyTrailingDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "Dutch professional subtitles (25 fps)",
            SubtitleLineMaximumLength = 42,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 43,
            SubtitleMaximumCharactersPerSeconds = 15,
            SubtitleOptimalCharactersPerSeconds = 11,
            SubtitleMaximumDisplayMilliseconds = 7000,
            SubtitleMinimumDisplayMilliseconds = 1400,
            SubtitleMaximumWordsPerMinute = 180,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 120,
            DialogStyle = DialogType.DashSecondLineWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.OnlyTrailingDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "Dutch fansubs (23.976/24 fps)",
            SubtitleLineMaximumLength = 45,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 46,
            SubtitleMaximumCharactersPerSeconds = 22.5m,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7007,
            SubtitleMinimumDisplayMilliseconds = 1200,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 125,
            DialogStyle = DialogType.DashSecondLineWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.OnlyTrailingDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "Dutch fansubs (25 fps)",
            SubtitleLineMaximumLength = 45,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 46,
            SubtitleMaximumCharactersPerSeconds = 22.5m,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7000,
            SubtitleMinimumDisplayMilliseconds = 1200,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 120,
            DialogStyle = DialogType.DashSecondLineWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.OnlyTrailingDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "Danish professional subtitles (23.976/24 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 15,
            SubtitleOptimalCharactersPerSeconds = 10,
            SubtitleMaximumDisplayMilliseconds = 8008,
            SubtitleMinimumDisplayMilliseconds = 2002,
            SubtitleMaximumWordsPerMinute = 180,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 125,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.LeadingTrailingDashDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "Danish professional subtitles (25 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 15,
            SubtitleOptimalCharactersPerSeconds = 10,
            SubtitleMaximumDisplayMilliseconds = 8000,
            SubtitleMinimumDisplayMilliseconds = 2000,
            SubtitleMaximumWordsPerMinute = 180,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 120,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.LeadingTrailingDashDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "SDI (Dutch)",
            SubtitleLineMaximumLength = 37,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 38,
            SubtitleMaximumCharactersPerSeconds = 18.75m,
            SubtitleOptimalCharactersPerSeconds = 12,
            SubtitleMaximumDisplayMilliseconds = 7000,
            SubtitleMinimumDisplayMilliseconds = 1320,
            SubtitleMaximumWordsPerMinute = 225,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 160,
            DialogStyle = DialogType.DashSecondLineWithoutSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.OnlyTrailingDots
        });
        profiles.Add(new RulesProfile
        {
            Name = "SW2 (French) (23.976/24 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5005,
            SubtitleMinimumDisplayMilliseconds = 792,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 125,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "SW2 (French) (25 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5000,
            SubtitleMinimumDisplayMilliseconds = 800,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 120,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "SW3 (French) (23.976/24 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5005,
            SubtitleMinimumDisplayMilliseconds = 792,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 167,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "SW3 (French) (25 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5000,
            SubtitleMinimumDisplayMilliseconds = 800,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 160,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "SW4 (French) (23.976/24 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5005,
            SubtitleMinimumDisplayMilliseconds = 792,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 250,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
        profiles.Add(new RulesProfile
        {
            Name = "SW4 (French) (25 fps)",
            SubtitleLineMaximumLength = 40,
            MaxNumberOfLines = 2,
            MergeLinesShorterThan = 41,
            SubtitleMaximumCharactersPerSeconds = 25,
            SubtitleOptimalCharactersPerSeconds = 18,
            SubtitleMaximumDisplayMilliseconds = 5000,
            SubtitleMinimumDisplayMilliseconds = 800,
            SubtitleMaximumWordsPerMinute = 300,
            CpsLineLengthStrategy = string.Empty,
            MinimumMillisecondsBetweenLines = 240,
            DialogStyle = DialogType.DashBothLinesWithSpace,
            ContinuationStyle = Core.Enums.ContinuationStyle.None
        });
    }

    internal bool IsLanguageRightToLeft() => IsLanguageRightToLeft(Language);

    internal static bool IsLanguageRightToLeft(string? language) => language is
        "Arabic" or
        "Dari" or
        "Hebrew" or
        "Kurdish" or
        "Pashto" or
        "Persian" or
        "Sindhi" or
        "Urdu" or
        "Yiddish";
}