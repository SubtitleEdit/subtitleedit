using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Enums;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Assa;
using Nikse.SubtitleEdit.Features.Help.CheckForUpdates;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Features.Options.CustomErrorRules;
using Nikse.SubtitleEdit.Features.Options.DoNotBreakAfterList;
using Nikse.SubtitleEdit.Features.Options.WordLists;
using Nikse.SubtitleEdit.Features.Options.Settings.MinGapCalculate;
using Nikse.SubtitleEdit.Features.Options.Settings.SyntaxColorTooWideSettings;
using Nikse.SubtitleEdit.Features.Tools.BeautifyTimeCodes.Profile;
using Nikse.SubtitleEdit.Features.Options.Settings.WaveformThemes;
using Nikse.SubtitleEdit.Features.Options.Settings.VideoControlsItems;
using Nikse.SubtitleEdit.Features.Options.Settings.WaveformToolbarItems;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.PickLanguage;
using Nikse.SubtitleEdit.Features.Shared.PickSubtitleFormat;
using Nikse.SubtitleEdit.Features.SpellCheck;
using Nikse.SubtitleEdit.Features.Video.BurnIn;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using Nikse.SubtitleEdit.UiLogic;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using DownloadFfmpegViewModel = Nikse.SubtitleEdit.Features.Shared.DownloadFfmpegViewModel;
using DownloadLibMpvViewModel = Nikse.SubtitleEdit.Features.Shared.DownloadLibMpvViewModel;
using Nikse.SubtitleEdit.UiLogic.Common;

namespace Nikse.SubtitleEdit.Features.Options.Settings;

public partial class SettingsViewModel : ObservableObject
{
    [ObservableProperty] private ObservableCollection<string> _profiles;
    [ObservableProperty] private string _selectedProfile;
    [ObservableProperty] private int? _singleLineMaxLength;
    [ObservableProperty] private double? _optimalCharsPerSec;
    [ObservableProperty] private double? _maxCharsPerSec;
    [ObservableProperty] private double? _maxWordsPerMin;
    [ObservableProperty] private int? _minDurationMs;
    [ObservableProperty] private int? _maxDurationMs;
    [ObservableProperty] private int? _minGapMs;

    [ObservableProperty] private int? _minGapFrames;
    [ObservableProperty] private int? _maxLines;
    [ObservableProperty] private string _colorTextTooManyLinesLabel = string.Empty;
    [ObservableProperty] private int? _unbreakLinesShorterThan;
    [ObservableProperty] private bool _autoBreakLineEndingEarly;
    [ObservableProperty] private bool _autoBreakCommaBreakEarly;
    [ObservableProperty] private bool _autoBreakDashEarly;
    [ObservableProperty] private bool _autoBreakUsePixelWidth;
    [ObservableProperty] private bool _autoBreakPreferBottomHeavy;
    [ObservableProperty] private int _autoBreakPreferBottomPercent;
    [ObservableProperty] private bool _useNoLineBreakAfter;
    [ObservableProperty] private bool _showPostProcessDictionary;

    // "Color text if more than N lines" must track the live "Max number of lines"
    // value instead of a hardcoded "2" (#12028), including while typing (nullable/
    // out-of-range values fall back to the coloring logic's own default of 2).
    partial void OnMaxLinesChanged(int? value)
    {
        var lineCount = value is > 0 ? value.Value : 2;
        ColorTextTooManyLinesLabel = string.Format(Se.Language.Options.Settings.ColorTextTooManyLinesX, lineCount);
    }
    [ObservableProperty] private ObservableCollection<DialogStyleDisplay> _dialogStyles;
    [ObservableProperty] private DialogStyleDisplay _dialogStyle;
    [ObservableProperty] private ObservableCollection<ContinuationStyleDisplay> _continuationStyles;
    [ObservableProperty] private ContinuationStyleDisplay _continuationStyle;
    [ObservableProperty] private ObservableCollection<CpsLineLengthStrategyDisplay> _cpsLineLengthStrategies;
    [ObservableProperty] private CpsLineLengthStrategyDisplay _cpsLineLengthStrategy;
    [ObservableProperty] private string _cpsLineLengthIgnoreTagsRegex = string.Empty;
    [ObservableProperty] private ObservableCollection<string> _fonts;
    [ObservableProperty] private string _mpvPreviewFontName;
    [ObservableProperty] private int _mpvPreviewFontSize;
    [ObservableProperty] private bool _mpvPreviewFontBold;
    [ObservableProperty] private ObservableCollection<AlignmentItem> __mpvPreviewFontAlignments;
    [ObservableProperty] private AlignmentItem _mpvPreviewSelectedFontAlignment;
    [ObservableProperty] private int _previewActorNameIndex;
    [ObservableProperty] private int _previewActorNameSize;
    [ObservableProperty] private int _previewActorColorsIndex;
    [ObservableProperty] private ObservableCollection<MpvJustifyDisplay> _mpvPreviewJustifyItems;
    [ObservableProperty] private MpvJustifyDisplay _mpvPreviewSelectedJustify;
    [ObservableProperty] private ObservableCollection<MpvDeinterlaceDisplay> _mpvDeinterlaceItems;
    [ObservableProperty] private MpvDeinterlaceDisplay _mpvSelectedDeinterlace;
    [ObservableProperty] private int _mpvPreviewMarginVertical;
    [ObservableProperty] private int _mpvPreviewMarginHorizontal;
    [ObservableProperty] private bool _mpvPreviewUsePositionFromFile;
    [ObservableProperty] private bool _mpvPreviewMarginIsPartOfSubtitleArea;
    [ObservableProperty] private Color _mpvPreviewColorPrimary;
    [ObservableProperty] private Color _mpvPreviewColorOutline;
    [ObservableProperty] private Color _mpvPreviewColorShadow;
    [ObservableProperty] private ObservableCollection<BorderStyleItem> _mpvPreviewBorderTypes;
    [ObservableProperty] private BorderStyleItem _mpvPreviewSelectedBorderType;
    [ObservableProperty] private decimal _mpvPreviewOutlineWidth;
    [ObservableProperty] private decimal _mpvPreviewShadowWidth;

    [ObservableProperty] private int? _newEmptyDefaultMs;
    [ObservableProperty] private int? _timeCodeUpDownStepMs;
    [ObservableProperty] private int? _moveSelectedLinesStepMs;
    [ObservableProperty] private int? _moveStartEndStepMs;
    [ObservableProperty] private bool _moveLinesShortenNeighbor;
    [ObservableProperty] private bool _promptBeforeDelete;
    [ObservableProperty] private bool _lockTimeCodes;
    [ObservableProperty] private bool _rememberPositionAndSize;
    [ObservableProperty] private bool _titleBarFullFileName;
    [ObservableProperty] private bool _showRecentFiles;
    [ObservableProperty] private bool _openLastFileOnStart;
    [ObservableProperty] private bool _rememberFindHistory;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMsMode))]
    [NotifyPropertyChangedFor(nameof(MinGapLabel))]
    [NotifyPropertyChangedFor(nameof(GapRangeLabel))]
    private bool _useFrameMode;

    [ObservableProperty] private ObservableCollection<TimeCodeModeDisplay> _timeCodeModes;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFramesTimeCodeMode))]
    private TimeCodeModeDisplay _selectedTimeCodeMode;

    [ObservableProperty] private bool _frameModeSnapToVideoFrames;

    public bool IsFramesTimeCodeMode => SelectedTimeCodeMode?.Mode == TimeCodeMode.Frames;

    // Frames and frame numbers are both frame mode (frame stepping, snapping, min gap in frames);
    // frame numbers only changes how a time code is shown and typed.
    partial void OnSelectedTimeCodeModeChanged(TimeCodeModeDisplay value)
    {
        UseFrameMode = value != null && value.Mode != TimeCodeMode.Time;
    }

    // The gap is kept in both units and the mode picks one, so switching mode recalculates the
    // new mode's value from the old one - here and in every profile, which is what OK then saves.
    partial void OnUseFrameModeChanged(bool value)
    {
        if (_isLoadingSettings)
        {
            return;
        }

        _skipRuleValueChanged = true;
        try
        {
            if (value)
            {
                MinGapFrames = MinGapMs.HasValue ? SubtitleFormat.MillisecondsToFrames(MinGapMs.Value) : MinGapFrames;
            }
            else
            {
                MinGapMs = MinGapFrames.HasValue ? SubtitleFormat.FramesToMilliseconds(MinGapFrames.Value) : MinGapMs;
            }

            foreach (var profile in _profilesForEdit)
            {
                if (value && profile.MinGapMs.HasValue)
                {
                    profile.MinGapFrames = SubtitleFormat.MillisecondsToFrames(profile.MinGapMs.Value);
                }
                else if (!value && profile.MinGapFrames.HasValue)
                {
                    profile.MinGapMs = SubtitleFormat.FramesToMilliseconds(profile.MinGapFrames.Value);
                }
            }
        }
        finally
        {
            _skipRuleValueChanged = false;
        }
    }

    public bool IsMsMode => !UseFrameMode;
    public string MinGapLabel => UseFrameMode
        ? Se.Language.Options.Settings.MinGapFrames
        : Se.Language.Options.Settings.MinGapMs;
    public string GapRangeLabel => UseFrameMode
        ? Se.Language.Options.Settings.GapRangeFrames
        : Se.Language.Options.Settings.GapRangeMs;
    [ObservableProperty] private bool _textBoxLimitNewLines;
    [ObservableProperty] private bool _textBoxAutoWrapWhileTyping;
    [ObservableProperty] private bool _allowCtrlShiftToChangeTextDirection;
    [ObservableProperty] private bool _autoSave;
    [ObservableProperty] private bool _checkSubtitleFileChangedOutside;
    [ObservableProperty] private bool _confirmOverwriteSubtitleFileChangedOutside;
    [ObservableProperty] private bool _autoBackupOn;
    [ObservableProperty] private int? _autoBackupIntervalMinutes;
    [ObservableProperty] private int? _autoBackupDeleteAfterDays;
    [ObservableProperty] private bool _settingsBackupOn;
    [ObservableProperty] private int? _settingsBackupIntervalDays;
    [ObservableProperty] private int? _settingsBackupMaxCount;

    [ObservableProperty] private ObservableCollection<string> _defaultSubtitleFormats;
    [ObservableProperty] private string _selectedDefaultSubtitleFormat;

    [ObservableProperty] private ObservableCollection<string> _saveSubtitleFormats;
    [ObservableProperty] private string _selectedSaveSubtitleFormat;

    [ObservableProperty] private ObservableCollection<string> _favoriteSubtitleFormats;
    [ObservableProperty] private string? _selectedFavoriteSubtitleFormat;

    [ObservableProperty] private bool _nVivoExportTenths;
    [ObservableProperty] private bool _webVttUseXTimestampMap;
    [ObservableProperty] private bool _assaAutoSetResolution;
    [ObservableProperty] private bool _assaAutoSetResolutionPrompt;

    [ObservableProperty] private ObservableCollection<PickLanguageDisplay> _favoriteLanguages;
    [ObservableProperty] private PickLanguageDisplay? _selectedFavoriteLanguage;

    [ObservableProperty] private ObservableCollection<TextEncoding> _encodings;
    [ObservableProperty] private TextEncoding _defaultEncoding;
    [ObservableProperty] private ObservableCollection<string> _targetEncodingOptions;
    [ObservableProperty] private string _selectedTargetEncoding;
    [ObservableProperty] private bool _forceCrLfOnSave;
    [ObservableProperty] private bool _linuxClipboardUseExternalTool;
    [ObservableProperty] private bool _showFormatLimitWarning;
    [ObservableProperty] private bool _showEncodingWarning;
    [ObservableProperty] private bool _autoTrimWhiteSpace;
    [ObservableProperty] private bool _removeBlankLinesWhenOpening;

    [ObservableProperty] private ObservableCollection<string> _subtitleEnterKeyActionTypes;
    [ObservableProperty] private string _selectedSubtitleEnterKeyActionType;

    [ObservableProperty] private ObservableCollection<string> _subtitleSingleClickActionTypes;
    [ObservableProperty] private string _selectedSubtitleSingleClickActionType;

    [ObservableProperty] private ObservableCollection<string> _subtitleDoubleClickActionTypes;
    [ObservableProperty] private string _selectedSubtitleDoubleClickActionType;

    [ObservableProperty] private bool _subtitleGridCenterSelectedRow;
    [ObservableProperty] private int? _subtitleGridCenterSelectedRowPositionPercent;
    [ObservableProperty] private bool _copyTextBlankLineBetweenSubtitles;

    [ObservableProperty] private ObservableCollection<string> _saveAsBehaviorTypes;
    [ObservableProperty] private ObservableCollection<string> _defaultSaveLocationTypes;
    [ObservableProperty] private string _selectedDefaultSaveLocationType;
    [ObservableProperty] private string _defaultSaveLocationCustomFolder = string.Empty;
    [ObservableProperty] private bool _isDefaultSaveLocationCustomFolderEnabled;
    [ObservableProperty] private string _selectedSaveAsBehaviorType;
    [ObservableProperty] private ObservableCollection<FileChangedOutsideActionDisplay> _fileChangedOutsideActions;
    [ObservableProperty] private FileChangedOutsideActionDisplay _selectedFileChangedOutsideAction;

    [ObservableProperty] private ObservableCollection<string> _saveAsAppendLanguageCode;
    [ObservableProperty] private string _selectedSaveAsAppendLanguageCode;

    [ObservableProperty] private bool _allowSingleLetterShortcutsInTextbox;
    [ObservableProperty] private bool _allowTextNavigationShortcutsInTextbox;
    [ObservableProperty] private bool _goToLineNumberAlsoSetVideoPosition;
    [ObservableProperty] private bool _adjustAllTimesRememberLineSelectionChoice;
    [ObservableProperty] private bool _mergeKeepEndTime;
    [ObservableProperty] private bool _mergeKeepEndTimeOnlyAssa;
    [ObservableProperty] private bool _mergeAutoBreak;
    [ObservableProperty] private ObservableCollection<string> _splitOddNumberOfLinesActions;
    [ObservableProperty] private string _selectedSplitOddNumberOfLinesAction;
    [ObservableProperty] private bool _splitAtVideoAndTextBoxPositionAllowEmptySecond;
    [ObservableProperty] private ObservableCollection<string> _splitBehaviors;
    [ObservableProperty] private string _selectedSplitBehavior;
    [ObservableProperty] private bool _ocrUseWordSplitList;
    [ObservableProperty] private bool _spellCheckRememberUseAlwaysList;
    [ObservableProperty] private bool _fixShortDisplayTimesAllowMoveStartTime;
    [ObservableProperty] private bool _ocrGuessUnknownWords;
    [ObservableProperty] private bool _speechToTextSelectedLinesPromptFistTimeOnly;
    [ObservableProperty] private bool _multipleReplaceShowDotDotDotButtons;
    [ObservableProperty] private bool _gridFocusTextboxAfterInsertNew;
    [ObservableProperty] private bool _undoRedoGoToChangedLine;
    [ObservableProperty] private bool _textToSpeechPromptMergeContinuationLines;
    [ObservableProperty] private bool _textToSpeechPromptSkipNoiseLines;
    [ObservableProperty] private bool _textToSpeechPromptDetectSpeakers;
    [ObservableProperty] private bool _openAiCompatibleSttAutoTranscribeOnAudioSelection;

    [ObservableProperty] private ObservableCollection<string> _spellCheckEngines;
    [ObservableProperty] private string _selectedSpellCheckEngine;

    [ObservableProperty] private bool _showUpDownStartTime;
    [ObservableProperty] private bool _showUpDownEndTime;
    [ObservableProperty] private bool _showUpDownDuration;
    [ObservableProperty] private bool _showUpDownLabels;
    [ObservableProperty] private bool _showTimeCodeModeInStatusBar;
    [ObservableProperty] private bool _showVideoOffsetInStatusBar;

    public IReadOnlyList<ToolbarSettingItem> ToolbarItems { get; } = ToolbarSettingItem.CreateItems();
    public IReadOnlyList<PluginToolbarSettingItem> PluginToolbarItems { get; } = CreatePluginToolbarItems();

    private static IReadOnlyList<PluginToolbarSettingItem> CreatePluginToolbarItems()
    {
        try
        {
            return PluginToolbarSettingItem.CreateItems(new Logic.Plugins.PluginCatalog().GetPlugins(), Se.Settings.Plugins);
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Failed to load plugins for toolbar settings");
            return [];
        }
    }

    [ObservableProperty] private bool _fixCommonErrorsSkipStep1;

    [ObservableProperty] private bool _showPluginsMenu;

    [ObservableProperty] private bool _textBoxButtonShowAutoBreak;
    [ObservableProperty] private bool _textBoxButtonShowUnbreak;
    [ObservableProperty] private bool _textBoxButtonShowItalic;
    [ObservableProperty] private bool _textBoxButtonShowBold;
    [ObservableProperty] private bool _textBoxButtonShowAlignment;
    [ObservableProperty] private bool _textBoxButtonShowUnderline;
    [ObservableProperty] private bool _textBoxButtonShowSplit;
    [ObservableProperty] private bool _textBoxButtonShowColor;
    [ObservableProperty] private bool _textBoxButtonShowFont;
    [ObservableProperty] private bool _textBoxButtonShowRemoveFormatting;
    [ObservableProperty] private bool _textBoxButtonShowAiAssistant;
    [ObservableProperty] private bool _textBoxButtonShowRecordSpeech;
    internal HashSet<string> TextBoxUnicodeButtons { get; private set; } = [];

    [ObservableProperty] private bool _colorDurationTooShort;
    [ObservableProperty] private bool _colorDurationTooLong;
    [ObservableProperty] private bool _colorTextTooLong;
    [ObservableProperty] private bool _colorTextTooWide;
    [ObservableProperty] private int _colorTextTooWidePixels;
    [ObservableProperty] private int _colorTextTooWideFontSize;
    [ObservableProperty] private string _colorTextTooWideFontName;
    [ObservableProperty] private bool _colorTextTooManyLines;
    [ObservableProperty] private bool _colorCharactersPerSecond;
    [ObservableProperty] private bool _colorWordsPerMinute;
    [ObservableProperty] private bool _colorOverlap;
    [ObservableProperty] private bool _colorGapTooShort;
    [ObservableProperty] private bool _colorGapInRange;
    [ObservableProperty] private bool _colorTextAsterisk;
    [ObservableProperty] private bool _showErrorDetailsOnHover;
    [ObservableProperty] private int? _gapRangeMinMs;
    [ObservableProperty] private int? _gapRangeMaxMs;
    [ObservableProperty] private int? _gapRangeMinFrames;
    [ObservableProperty] private int? _gapRangeMaxFrames;
    [ObservableProperty] private bool _colorCustomErrorRules;
    private List<SeCustomErrorRule> _customErrorRules = new();
    [ObservableProperty] private Color _errorColor;

    [ObservableProperty] private ObservableCollection<VideoPlayerItem> _videoPlayers;
    [ObservableProperty] private VideoPlayerItem _selectedVideoPlayer;
    [ObservableProperty] private bool _showFrameRateAfterVideoFileName;
    [ObservableProperty] private bool _showResolutionAfterVideoFileName;
    [ObservableProperty] private bool _fullscreenHideControls;
    [ObservableProperty] private bool _autoOpenVideoFile;
    [ObservableProperty] private bool _autoDetectSmpteTiming;
    [ObservableProperty] private bool _showSecondarySubtitleDialog;
    [ObservableProperty] private bool _rememberSecondarySubtitleFile;

    [ObservableProperty] private bool _waveformDrawGridLines;
    [ObservableProperty] private bool _waveformUseSkiaRenderer;
    [ObservableProperty] private bool _waveformShowNumberAndDuration;
    [ObservableProperty] private bool _waveformShowCps;
    [ObservableProperty] private bool _waveformShowBookmarks;
    [ObservableProperty] private bool _waveformFocusOnMouseOver;
    [ObservableProperty] private bool _waveformCenterVideoPosition;
    [ObservableProperty] private bool _waveformCenterVideoPositionAlsoWhenPaused;
    [ObservableProperty] private bool _waveformSelectCurrentSubtitleWhilePaused;
    [ObservableProperty] private bool _waveformRememberZoom;

    [ObservableProperty] private ObservableCollection<string> _waveformDrawStyles;
    [ObservableProperty] private string _selectedWaveformDrawStyle;

    [ObservableProperty] private bool _waveformGenerateSpectrogram;
    [ObservableProperty] private bool _waveformAutoGenerate;
    [ObservableProperty] private ObservableCollection<string> _waveformSpectrogramStyles;
    [ObservableProperty] private string _selectedWaveformSpectrogramStyle;

    [ObservableProperty] private int _waveformSpectrogramCombinedWaveformHeight;

    [ObservableProperty] private bool _waveformShowToolbar;
    [ObservableProperty] private bool _waveformShowOriginalSubtitle;
    [ObservableProperty] private bool _waveformShowTimelineTracks;
    [ObservableProperty] private bool _waveformTimelineShowThumbnails;
    [ObservableProperty] private int _waveformTimelineThumbnailHeight;

    [ObservableProperty] private bool _waveformFocusTextboxAfterInsertNew;
    [ObservableProperty] private string _waveformSpaceInfo;
    [ObservableProperty] private string _libMpvPath;
    [ObservableProperty] private string _libMpvStatus;
    [ObservableProperty] private string _libMpvButtonText = Se.Language.General.Download;
    private int _libMpvStatusRequest;
    [ObservableProperty] private string _libVlcStatus;
    [ObservableProperty] private bool _isLibMpvDownloadVisible;
    [ObservableProperty] private bool _isLibVlcDownloadVisible;
    [ObservableProperty] private string _ffmpegLibsStatus;
    [ObservableProperty] private bool _isFfmpegLibsDownloadVisible;
    [ObservableProperty] private bool _isFileTypeAssociationsVisible;
    [ObservableProperty] private string _ffmpegPath;
    [ObservableProperty] private string _ffmpegStatus;
    [ObservableProperty] private string _proxyAddress = string.Empty;
    [ObservableProperty] private string _proxyUserName = string.Empty;
    [ObservableProperty] private string _proxyPassword = string.Empty;
    [ObservableProperty] private string _proxyDomain = string.Empty;
    [ObservableProperty] private bool _proxyUseDefaultCredentials;
    [ObservableProperty] private string _proxyBypassList = string.Empty;
    [ObservableProperty] private bool _checkForUpdatesOnStartup;
    [ObservableProperty] private ObservableCollection<string> _updateChannels;
    [ObservableProperty] private string _selectedUpdateChannel;
    private string _loadedUpdateChannel = string.Empty;
    [ObservableProperty] private int _waveformTextFontSize;
    [ObservableProperty] private bool _waveformTextFontBold;
    [ObservableProperty] private Color _waveformTextColor;
    [ObservableProperty] private Color _waveformOriginalTextColor;
    [ObservableProperty] private Color _waveformColor;
    [ObservableProperty] private Color _waveformBackgroundColor;
    [ObservableProperty] private Color _waveformParagraphBackgroundColor;
    [ObservableProperty] private Color _timelineTrackBarColor;
    [ObservableProperty] private int _timelineTrackFontSize;
    [ObservableProperty] private Color _waveformSelectedColor;
    [ObservableProperty] private Color _waveformParagraphSelectedBackgroundColor;
    [ObservableProperty] private Color _waveformCursorColor;
    [ObservableProperty] private Color _waveformShotChangeColor;
    [ObservableProperty] private Color _waveformGridColor;
    [ObservableProperty] private Color _waveformParagraphLeftColor;
    [ObservableProperty] private Color _waveformParagraphRightColor;
    [ObservableProperty] private Color _waveformFancyHighColor;
    [ObservableProperty] private bool _waveformInvertMouseWheel;
    [ObservableProperty] private bool _waveformMouseWheelSetsVideoPosition;
    [ObservableProperty] private bool _waveformSnapToShotChanges;
    [ObservableProperty] private bool _waveformSnapToFrames;
    [ObservableProperty] private int _waveformSnapToShotChangesPixels;
    [ObservableProperty] private decimal _waveformSnapToShotChangeStartMaxSeconds;
    [ObservableProperty] private decimal _waveformSnapToShotChangeEndMaxSeconds;
    [ObservableProperty] private decimal _waveformSnapToShotChangeSameShotEndMaxSeconds;
    [ObservableProperty] private int _waveformGuessStartOffsetMs;
    [ObservableProperty] private int _waveformGuessEndOffsetMs;
    [ObservableProperty] private bool _waveformShotChangesAutoGenerate;
    [ObservableProperty] private bool _waveformAllowOverlap;
    [ObservableProperty] private bool _waveformSetVideoPositionOnMoveStartEnd;

    [ObservableProperty] private ObservableCollection<string> _waveformSingleClickActionTypes;
    [ObservableProperty] private string _selectedWaveformSingleClickActionType;

    [ObservableProperty] private ObservableCollection<string> _waveformDoubleClickActionTypes;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaveformJumpOffsetEnabled))]
    private int _waveformJumpPositionIndex;
    [ObservableProperty] private int _waveformJumpOffsetPercent;
    public bool IsWaveformJumpOffsetEnabled => WaveformJumpPositionIndex == (int)WaveformJumpPosition.NearLeftEdge;
    [ObservableProperty] private string _selectedWaveformDoubleClickActionType;

    [ObservableProperty] private ObservableCollection<string> _waveformMouseWheelVideoPositionSteps;
    [ObservableProperty] private string _selectedWaveformMouseWheelVideoPositionStep;

    // Selectable wheel step sizes (ms). 0 = one frame.
    private static readonly int[] MouseWheelStepValuesMs = { 0, 100, 200, 300, 400, 500, 600, 700, 800, 900, 1000 };

    private static string FormatMouseWheelStep(int ms)
    {
        if (ms <= 0)
        {
            return Se.Language.Options.Settings.WaveformMouseWheelStepOneFrame;
        }

        return ms >= 1000
            ? Se.Language.Options.Settings.WaveformMouseWheelStepOneSecond
            : string.Format(CultureInfo.InvariantCulture, Se.Language.Options.Settings.WaveformMouseWheelStepMilliseconds, ms);
    }

    private static int ParseMouseWheelStep(string display)
    {
        foreach (var ms in MouseWheelStepValuesMs)
        {
            if (FormatMouseWheelStep(ms) == display)
            {
                return ms;
            }
        }

        return 500;
    }
    [ObservableProperty] private ObservableCollection<string> _waveformExtractAudioFormats;
    [ObservableProperty] private string _selectedWaveformExtractAudioFormat;
    [ObservableProperty] private ObservableCollection<string> _waveformExtractAudioSampleRates;
    [ObservableProperty] private string _selectedWaveformExtractAudioSampleRate;
    [ObservableProperty] private ObservableCollection<string> _waveformExtractAudioBitRates;
    [ObservableProperty] private string _selectedWaveformExtractAudioBitRate;
    [ObservableProperty] private bool _ffmpegUseCenterChannelOnly;

    [ObservableProperty] private bool _waveformRightClickSelectsSubtitle;
    [ObservableProperty] private ObservableCollection<string> _themes;
    [NotifyPropertyChangedFor(nameof(DisplayedAccentColor))]
    [ObservableProperty] private string _selectedTheme;
    [ObservableProperty] private ObservableCollection<string> _iconThemes;
    [ObservableProperty] private string _selectedIconTheme;
    [ObservableProperty] private bool _matchIconColorToTheme;
    [ObservableProperty] private bool _animateEmptyVideoBackdrop;
    [ObservableProperty] private bool _highlightFrequentMenuCommands;
    private bool _clearMenuHistoryOnSave;
    [ObservableProperty] private int _layoutScale;
    [ObservableProperty] private int _uiFontSize;
    [ObservableProperty] private int _textSelectionOpacity;
    [ObservableProperty] private ObservableCollection<string> _fontNames;
    [ObservableProperty] private string _selectedFontName;
    [ObservableProperty] private double _subtitleGridFontSize;
    [ObservableProperty] private bool _subtitleGridTextSingleLine;
    [ObservableProperty] private string _subtitleGridTextSingleLineSeparator = string.Empty;
    [ObservableProperty] private ObservableCollection<string> _subtitleGridFormattings;
    [ObservableProperty] private string _subtitleGridFormatting;
    [ObservableProperty] private string _subtitleTextBoxAndGridFontName;
    [ObservableProperty] private double _textBoxFontSize;
    [ObservableProperty] private bool _textBoxFontBold;
    [ObservableProperty] private bool _textBoxColorTags;
    [ObservableProperty] private bool _showUnicodeControlCharacters;
    [ObservableProperty] private bool _textBoxLiveSpellCheck;
    [ObservableProperty] private bool _subtitleGridLiveSpellCheck;
    [ObservableProperty] private bool _subtitleGridFormattingIgnoreFontSize;
    [ObservableProperty] private bool _subtitleGridCenterText;
    [ObservableProperty] private bool _textBoxCenterText;
    [ObservableProperty] private bool _showButtonHints;
    [ObservableProperty] private bool _gridCompactMode;
    [ObservableProperty] private bool _showErrorsAndBookmarksPanel;
    [ObservableProperty] private bool _gridAlternatingRows;
    [ObservableProperty] private bool _showAssaLayer;
    [ObservableProperty] private bool _showActorBox;
    [ObservableProperty] private bool _showHorizontalLineAboveToolbar;
    [ObservableProperty] private ObservableCollection<GridLinesVisibilityDisplay> _gridLinesVisibilities;
    [ObservableProperty] private GridLinesVisibilityDisplay _selectedGridLinesVisibility;
    [ObservableProperty] private ObservableCollection<WindowsRenderingModeDisplay> _windowsRenderingModes;
    [ObservableProperty] private WindowsRenderingModeDisplay _selectedWindowsRenderingMode;
    [ObservableProperty] private ObservableCollection<SubtitleGridTextDisplayModeDisplay> _subtitleGridTextDisplayModes;
    [ObservableProperty] private SubtitleGridTextDisplayModeDisplay _selectedSubtitleGridTextDisplayMode;
    [ObservableProperty] private ObservableCollection<SubtitleEditBoxPositionDisplay> _subtitleEditBoxPositions;
    [ObservableProperty] private SubtitleEditBoxPositionDisplay _selectedSubtitleEditBoxPosition;
    [ObservableProperty] private Color _darkModeForegroundColor;
    [ObservableProperty] private Color _darkModeBackgroundColor;
    [ObservableProperty] private bool _useFocusedButtonBackgroundColor;
    [ObservableProperty] private Color _focusedButtonBackgroundColor;
    [NotifyPropertyChangedFor(nameof(DisplayedAccentColor))]
    [ObservableProperty] private bool _useCustomAccentColor;
    [NotifyPropertyChangedFor(nameof(DisplayedAccentColor))]
    [ObservableProperty] private Color _accentColor;

    public Color DisplayedAccentColor
    {
        get => UseCustomAccentColor ? AccentColor : UiTheme.GetDefaultAccentColor(MapThemeFromTranslation(SelectedTheme));
        set => AccentColor = value;
    }

    [ObservableProperty] private Color _bookmarkColor;
    [ObservableProperty] private Color _bookmarkColor2;
    [ObservableProperty] private Color _bookmarkColor3;
    [ObservableProperty] private Color _bookmarkColor4;
    [ObservableProperty] private Color _bookmarkColor5;
    [ObservableProperty] private Color _bookmarkColor6;
    [ObservableProperty] private Color _spellCheckHighlightColor;
    [ObservableProperty] private Color _gridAlternatingRowColor;
    [ObservableProperty] private Color _gridAlternatingRowColorDark;
    [ObservableProperty] private bool _isEditCustomContinuationStyleVisible;
    [ObservableProperty] private bool _isMpvChosen;

    [ObservableProperty] private bool _existsErrorLogFile;
    [ObservableProperty] private bool _spellCheckEnglishTreatInApostropheAsIng;
    [ObservableProperty] private bool _existsToolsLogFile;
    [ObservableProperty] private bool _existsSettingsFile;
    [ObservableProperty] private bool _writeToolsLog;
    [ObservableProperty] private string _musicSymbol = string.Empty;
    [ObservableProperty] private string _musicSymbolReplace = string.Empty;

    private CustomContinuationStyle _editCustomContinuationStyle = new();

    public ObservableCollection<FileTypeAssociationViewModel> FileTypeAssociations { get; set; } = new()
    {
        new() { Extension = ".ass", IconPath = "avares://SubtitleEdit/Assets/FileTypes/ass.ico" },
        new() { Extension = ".dfxp", IconPath = "avares://SubtitleEdit/Assets/FileTypes/dfxp.ico" },
        new() { Extension = ".itt", IconPath = "avares://SubtitleEdit/Assets/FileTypes/itt.ico" },
        new() { Extension = ".lrc", IconPath = "avares://SubtitleEdit/Assets/FileTypes/lrc.ico" },
        new() { Extension = ".sbv", IconPath = "avares://SubtitleEdit/Assets/FileTypes/sbv.ico" },
        new() { Extension = ".smi", IconPath = "avares://SubtitleEdit/Assets/FileTypes/smi.ico" },
        new() { Extension = ".srt", IconPath = "avares://SubtitleEdit/Assets/FileTypes/srt.ico" },
        new() { Extension = ".ssa", IconPath = "avares://SubtitleEdit/Assets/FileTypes/ssa.ico" },
        new() { Extension = ".stl", IconPath = "avares://SubtitleEdit/Assets/FileTypes/stl.ico" },
        new() { Extension = ".sub", IconPath = "avares://SubtitleEdit/Assets/FileTypes/sub.ico" },
        new() { Extension = ".sup", IconPath = "avares://SubtitleEdit/Assets/FileTypes/sup.ico" },
        new() { Extension = ".vtt", IconPath = "avares://SubtitleEdit/Assets/FileTypes/vtt.ico" },
    };

    public bool OkPressed { get; set; }

    /// <summary>
    /// The settings as they stood after the last Apply, or null when Apply was never pressed.
    /// The caller compares the settings at OK against this so that an Apply followed by OK does
    /// not apply - and rebuild - everything twice (issue #14218).
    /// </summary>
    public string? AppliedSettingsSnapshot { get; private set; }
    private string? _initialSettingsSnapshot;

    /// <summary>
    /// True once an import has replaced (and saved) the settings. They are live from then on even
    /// if the dialog is cancelled, so the main window still has to apply them (#15944). Unlike
    /// <see cref="SettingsReplaced"/> this stays true after an Apply: it only tells the main window
    /// to compare the settings at close, and that comparison skips whatever Apply already applied.
    /// </summary>
    public bool SettingsImported { get; private set; }

    /// <summary>
    /// True while an import or reset has replaced settings that still need to be applied.
    /// The main window then restores the saved layout and waveform zoom (#16213). Apply consumes
    /// it, so a later Apply or OK keeps the on-screen panel sizes again.
    /// </summary>
    public bool SettingsReplaced { get; private set; }

    public Window? Window { get; internal set; }
    public ScrollViewer ScrollView { get; internal set; }
    public List<SettingsSection> Sections { get; internal set; }

    /// <summary>
    /// The category shown in the content area. With no search filter the page shows only this
    /// section, so Tab stays within one category and its heading is the first thing announced
    /// when it is entered - one long page of every setting gave a screen reader user no way to
    /// tell where a section ended or to get back to the categories (#12087).
    /// </summary>
    [ObservableProperty] private SettingsSection? _selectedSection;

    private readonly IWindowService _windowService;
    private readonly IFolderHelper _folderHelper;
    private MainViewModel? _mainViewModel;
    private List<ProfileDisplay> _profilesForEdit;
    private bool _skipRuleValueChanged = false;
    private bool _isLoadingSettings;
    private List<SeWaveformToolbarItem> _waveformToolbarItems = new List<SeWaveformToolbarItem>();
    private List<SeVideoControlsItem> _videoControlsItems = new List<SeVideoControlsItem>();

    public SettingsViewModel(IWindowService windowService, IFolderHelper folderHelper)
    {
        _windowService = windowService;
        _folderHelper = folderHelper;

        Profiles = new ObservableCollection<string>();
        SelectedProfile = "Default";
        DialogStyles = new ObservableCollection<DialogStyleDisplay>(DialogStyleDisplay.List());
        TimeCodeModes = new ObservableCollection<TimeCodeModeDisplay>(TimeCodeModeDisplay.List());
        SelectedTimeCodeMode = TimeCodeModes.First();
        ContinuationStyles = new ObservableCollection<ContinuationStyleDisplay>(ContinuationStyleDisplay.List());
        CpsLineLengthStrategies = new ObservableCollection<CpsLineLengthStrategyDisplay>(CpsLineLengthStrategyDisplay.List());
        SubtitleTextBoxAndGridFontName = "Default";
        DialogStyle = DialogStyles.First();
        ContinuationStyle = ContinuationStyles.First();
        CpsLineLengthStrategy = CpsLineLengthStrategies.First();
        // The video preview font is drawn by libass (mpv/VLC), which matches Win32 face names -
        // list every face like SE4 did, so e.g. "Arial Light" is not folded into "Arial" (issue #15682).
        Fonts = new ObservableCollection<string>(FontHelper.GetLibAssaFonts());
        MpvPreviewBorderTypes = new ObservableCollection<BorderStyleItem>(BorderStyleItem.List());
        MpvPreviewFontAlignments = new ObservableCollection<AlignmentItem>(AlignmentItem.Alignments);
        MpvPreviewSelectedFontAlignment = MpvPreviewFontAlignments[7];
        MpvPreviewJustifyItems = new ObservableCollection<MpvJustifyDisplay>(MpvJustifyDisplay.GetAll());
        MpvPreviewSelectedJustify = MpvPreviewJustifyItems[0];
        MpvDeinterlaceItems = new ObservableCollection<MpvDeinterlaceDisplay>(MpvDeinterlaceDisplay.GetAll());
        MpvSelectedDeinterlace = MpvDeinterlaceItems.First(p => p.Code == "auto");
        LibVlcStatus = string.Empty;
        FfmpegLibsStatus = string.Empty;

        UpdateChannels =
        [
            Se.Language.Options.Settings.CheckForUpdatesChannelStable,
            Se.Language.Options.Settings.CheckForUpdatesChannelStableAndBeta,
        ];
        SelectedUpdateChannel = UpdateChannels[0];

        Themes = [Se.Language.General.System, Se.Language.General.Light, Se.Language.General.Dark, Se.Language.General.Classic, "Pastel", "Nord", "Midnight Cinema", "Sakura", UiTheme.ThemeNameBrownForest];
        SelectedTheme = Themes[0];

        // Themes.zip is unpacked into the data folder at start-up; if that failed (or has not run)
        // the folder is missing, which must not take the whole Settings window down with it.
        var iconFolders = Directory.Exists(Se.ThemesFolder)
            ? Directory.GetDirectories(Se.ThemesFolder)
                // A folder unpacked before its theme had icons holds only background art - not an icon set to pick
                .Where(p => ThemeIcon.Exists(p, "Open"))
                .Select(p => Path.GetFileName(p)).ToList()
            : new List<string>();
        iconFolders.Insert(0, Se.Language.General.Auto);
        IconThemes = new ObservableCollection<string>(iconFolders);
        SelectedIconTheme = IconThemes[0];

        FontNames = new ObservableCollection<string>(FontHelper.GetSystemFonts());
        FontNames.Insert(0, OperatingSystem.IsMacOS() ? "System Font" : "Default");
        SelectedFontName = FontNames.First();

        ScrollView = new ScrollViewer();
        Sections = new List<SettingsSection>();

        VideoPlayers = new ObservableCollection<VideoPlayerItem>(VideoPlayerItem.ListVideoPlayerItem());
        SelectedVideoPlayer = VideoPlayers[0];

        SubtitleGridFormattings = new ObservableCollection<string>
        {
            Se.Language.Options.Settings.SubtitleGridFormattingNone,
            Se.Language.Options.Settings.SubtitleGridFormattingShowFormatting,
            Se.Language.Options.Settings.SubtitleGridFormattingShowTags,
            Se.Language.Options.Settings.SubtitleGridFormattingHideTags,
            Se.Language.Options.Settings.SubtitleGridFormattingShowFormattingKeepTags,
        };
        SubtitleGridFormatting = SubtitleGridFormattings[0];

        WaveformDrawStyles = new ObservableCollection<string>(
            Enum.GetValues<WaveformDrawStyle>().Select(InitWaveform.GetWaveformDrawStyleName));
        SelectedWaveformDrawStyle = WaveformDrawStyles[0];

        WaveformSpectrogramStyles = new ObservableCollection<string>(
            Enum.GetValues<SeSpectrogramStyle>().Select(SpectrogramStyles.GetName));
        SelectedWaveformSpectrogramStyle = WaveformSpectrogramStyles[0];

        WaveformSingleClickActionTypes =
        [
            Se.Language.Waveform.SetVideoPositionAndPauseAndSelectSubtitle,
            Se.Language.Waveform.SetVideopositionAndPauseAndSelectSubtitleAndCenter,
            Se.Language.Waveform.SetVideoPositionAndPause,
            Se.Language.Waveform.SetVideopositionAndPauseAndCenter,
            Se.Language.Waveform.SetVideoposition,
        ];
        SelectedWaveformSingleClickActionType = WaveformSingleClickActionTypes[0];

        WaveformDoubleClickActionTypes =
        [
            Se.Language.General.None,
            Se.Language.General.SelectSubtitle,
            Se.Language.General.Center,
            Se.Language.General.Pause,
            Se.Language.General.Play,
        ];
        SelectedWaveformDoubleClickActionType = WaveformDoubleClickActionTypes[0];

        WaveformExtractAudioFormats = new ObservableCollection<string>(
            ExtractAudioFormatOrder.Select(ExtractAudioFormatToLabel));
        SelectedWaveformExtractAudioFormat = WaveformExtractAudioFormats[0];
        WaveformExtractAudioSampleRates = new ObservableCollection<string>
        {
            Se.Language.Options.Settings.WaveformExtractAudioSampleRateOriginal,
            "48000",
            "44100",
            "32000",
            "16000",
        };
        SelectedWaveformExtractAudioSampleRate = WaveformExtractAudioSampleRates[0];
        WaveformExtractAudioBitRates = new ObservableCollection<string> { "96k", "128k", "192k", "256k", "320k" };
        SelectedWaveformExtractAudioBitRate = "192k";

        WaveformMouseWheelVideoPositionSteps = new ObservableCollection<string>();
        foreach (var ms in MouseWheelStepValuesMs)
        {
            WaveformMouseWheelVideoPositionSteps.Add(FormatMouseWheelStep(ms));
        }
        SelectedWaveformMouseWheelVideoPositionStep = FormatMouseWheelStep(500);

        var subtitleFormats = SubtitleFormat.AllSubtitleFormats;
        var defaultSubtitleFormats = new List<string>();
        var saveSubtitleFormats = new List<string> { "Auto" };
        foreach (var format in subtitleFormats)
        {
            if (format.Name.StartsWith("Unknown", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            defaultSubtitleFormats.Add(format.FriendlyName);
            saveSubtitleFormats.Add(format.FriendlyName);
        }

        DefaultSubtitleFormats = new ObservableCollection<string>(defaultSubtitleFormats);
        SaveSubtitleFormats = new ObservableCollection<string>(saveSubtitleFormats);
        FavoriteSubtitleFormats = new ObservableCollection<string>();
        FavoriteLanguages = new ObservableCollection<PickLanguageDisplay>();
        SelectedDefaultSubtitleFormat = DefaultSubtitleFormats.First();
        SelectedSaveSubtitleFormat = SaveSubtitleFormats.First();
        Encodings = new ObservableCollection<TextEncoding>(EncodingHelper.GetEncodings());
        DefaultEncoding = Encodings.First();

        // (#9382) One row, three values: leave the save encoding alone, or preset it to one of the
        // two UTF-8 variants when a file is opened. Both variants are UTF-8, so the choice can never
        // make a character the target cannot hold.
        TargetEncodingOptions = new ObservableCollection<string>
        {
            Se.Language.Options.Settings.TargetEncodingAsIs,
            TextEncoding.Utf8WithBom,
            TextEncoding.Utf8WithoutBom,
        };
        SelectedTargetEncoding = TargetEncodingOptions[0];

        SubtitleEnterKeyActionTypes =
        [
            Se.Language.Options.Settings.GridGoToSubtitleAndSetVideoPosition,
            Se.Language.Options.Settings.GridGoToNextLine,
        ];
        SelectedSubtitleEnterKeyActionType = SubtitleEnterKeyActionTypes[0];

        SubtitleSingleClickActionTypes =
        [
            Se.Language.General.None,
            Se.Language.Options.Settings.GridFocusTextBox,
            Se.Language.Options.Settings.GridGoToSubtitleOnlyWaveformOnly,
            Se.Language.Options.Settings.GridGoToSubtitleAndPause,
            Se.Language.Options.Settings.GridGoToSubtitleAndPlay,
            Se.Language.Options.Settings.GridGoToSubtitleAndSetVideoPosition,
            Se.Language.Options.Settings.GridGoToSubtitleAndPauseAndFocusTextBox,
            Se.Language.Options.Settings.GridGoToSubtitleAndPlayAndFocusTextBox
        ];
        SelectedSubtitleSingleClickActionType = SubtitleSingleClickActionTypes[0];

        SubtitleDoubleClickActionTypes =
        [
            Se.Language.General.None,
            Se.Language.Options.Settings.GridGoToSubtitleAndPause,
            Se.Language.Options.Settings.GridGoToSubtitleAndPlay,
            Se.Language.Options.Settings.GridGoToSubtitleAndSetVideoPosition,
            Se.Language.Options.Settings.GridGoToSubtitleAndPauseAndFocusTextBox,
            Se.Language.Options.Settings.GridGoToSubtitleAndPlayAndFocusTextBox,
            Se.Language.Options.Settings.SubtitleListActionVideoGoToPositionAndPlayCurrentAndPause,
            Se.Language.Options.Settings.SubtitleListActionVideoGoToPositionMinus1SecAndPause,
            Se.Language.Options.Settings.SubtitleListActionVideoGoToPositionMinusHalfSecAndPause,
            Se.Language.Options.Settings.SubtitleListActionVideoGoToPositionMinus1SecAndPlay
        ];
        SelectedSubtitleDoubleClickActionType = SubtitleDoubleClickActionTypes[0];

        SaveAsBehaviorTypes =
        [
            Se.Language.Options.Settings.SaveAsBehaviorUseSubtitleVideoFilename,
            Se.Language.Options.Settings.SaveAsBehaviorUseVideoSubtitleFilename,
            Se.Language.Options.Settings.SaveAsBehaviorUseVideoFileName,
            Se.Language.Options.Settings.SaveAsBehaviorUseSubtitleFileName,
            Se.Language.General.Name,
        ];
        SelectedSaveAsBehaviorType = SaveAsBehaviorTypes[0];
        FileChangedOutsideActions = new ObservableCollection<FileChangedOutsideActionDisplay>(FileChangedOutsideActionDisplay.List());
        SelectedFileChangedOutsideAction = FileChangedOutsideActions[0];

        DefaultSaveLocationTypes =
        [
            Se.Language.Options.Settings.DefaultSaveLocationSourceFileFolder,
            Se.Language.Options.Settings.DefaultSaveLocationLastUsedFolder,
            Se.Language.Options.Settings.DefaultSaveLocationVideoFileFolder,
            Se.Language.Options.Settings.DefaultSaveLocationSubtitleFileFolder,
            Se.Language.Options.Settings.DefaultSaveLocationCustomFolder,
        ];
        SelectedDefaultSaveLocationType = DefaultSaveLocationTypes[0];

        SaveAsAppendLanguageCode =
        [
            Se.Language.General.None,
            Se.Language.Options.Settings.SaveAsAppendLanguageCodeTwoLetter,
            Se.Language.General.ThreeLetterLanguageCode,
            Se.Language.General.ThreeLetterLanguageCodeBibliographic,
            Se.Language.Options.Settings.SaveAsAppendLanguageCodeLanguageName,
        ];
        SelectedSaveAsAppendLanguageCode = SaveAsAppendLanguageCode[0];

        SplitOddNumberOfLinesActions =
        [
            Se.Language.General.Smart,
            Se.Language.Options.Settings.SplitOddLineActionWeightTop,
            Se.Language.Options.Settings.SplitOddLineActionWeightBottom,
        ];
        SelectedSplitOddNumberOfLinesAction = SplitOddNumberOfLinesActions[0];

        SplitBehaviors =
        [
            Se.Language.Options.Settings.SplitBehaviorGapLeft,
            Se.Language.Options.Settings.SplitBehaviorGapCenter,
            Se.Language.Options.Settings.SplitBehaviorGapRight,
        ];
        SelectedSplitBehavior = SplitBehaviors[0];

        SpellCheckEngines = [Se.Language.Options.Settings.SpellCheckEngineHunSpelll];
        if (WordSpellCheck.IsWordInstalled())
        {
            SpellCheckEngines.Add(Se.Language.Options.Settings.SpellCheckEngineMsWord);
        }
        SelectedSpellCheckEngine = SpellCheckEngines[0];

        WaveformSpaceInfo = string.Empty;
        IsMpvChosen = true;

        GridLinesVisibilities = new ObservableCollection<GridLinesVisibilityDisplay>(GridLinesVisibilityDisplay.GetAll());
        SelectedGridLinesVisibility = GridLinesVisibilities[0];
        WindowsRenderingModes = new ObservableCollection<WindowsRenderingModeDisplay>(WindowsRenderingModeDisplay.List());
        SelectedWindowsRenderingMode = WindowsRenderingModes[0];

        SubtitleGridTextDisplayModes = new ObservableCollection<SubtitleGridTextDisplayModeDisplay>(SubtitleGridTextDisplayModeDisplay.GetAll());
        SelectedSubtitleGridTextDisplayMode = SubtitleGridTextDisplayModes[0];
        SubtitleEditBoxPositions = new ObservableCollection<SubtitleEditBoxPositionDisplay>(SubtitleEditBoxPositionDisplay.GetAll());
        SelectedSubtitleEditBoxPosition = SubtitleEditBoxPositions[0];

        ErrorColor = Color.FromArgb(50, 255, 0, 0);
        ColorTextTooWideFontName = "Arial";

        FfmpegStatus = Se.Language.General.NotInstalled;
        FfmpegPath = string.Empty;

        LibMpvStatus = Se.Language.General.NotInstalled;
        LibMpvPath = string.Empty;
        IsLibMpvDownloadVisible = OperatingSystem.IsWindows();
        IsLibVlcDownloadVisible = OperatingSystem.IsWindows();
        IsFfmpegLibsDownloadVisible = OperatingSystem.IsWindows();
        IsFileTypeAssociationsVisible = OperatingSystem.IsWindows();

        MpvPreviewFontName = FontNames.First();
        MpvPreviewSelectedBorderType = MpvPreviewBorderTypes.First();

        _profilesForEdit = new List<ProfileDisplay>();

        _editCustomContinuationStyle = new CustomContinuationStyle();

        LoadSettings();
    }

    private void LoadSettings()
    {
        _isLoadingSettings = true;
        try
        {
            LoadSettingsInner();
        }
        finally
        {
            _isLoadingSettings = false;
        }
    }

    private void LoadSettingsInner()
    {
        var general = Se.Settings.General;
        var appearance = Se.Settings.Appearance;

        _profilesForEdit.Clear();
        foreach (var profile in general.Profiles)
        {
            var pd = new ProfileDisplay
            {
                Name = profile.Name,
                SingleLineMaxLength = profile.SubtitleLineMaximumLength,
                OptimalCharsPerSec = (double)profile.SubtitleOptimalCharactersPerSeconds,
                MaxCharsPerSec = (double)profile.SubtitleMaximumCharactersPerSeconds,
                MaxWordsPerMin = (double)profile.SubtitleMaximumWordsPerMinute,
                MinDurationMs = profile.SubtitleMinimumDisplayMilliseconds,
                MaxDurationMs = profile.SubtitleMaximumDisplayMilliseconds,
                MinGapMs = profile.MinimumMillisecondsBetweenLines,
                MinGapFrames = profile.GetMinimumFramesBetweenLines(),
                MaxLines = profile.MaxNumberOfLines,
                UnbreakLinesShorterThan = profile.MergeLinesShorterThan,
                DialogStyle = DialogStyles.FirstOrDefault(p => p.Code == profile.DialogStyle.ToString()) ?? DialogStyles.First(),
                ContinuationStyle = ContinuationStyles.FirstOrDefault(p => p.Code == profile.ContinuationStyle.ToString()) ?? ContinuationStyles.First(),
                CpsLineLengthStrategy = CpsLineLengthStrategies.FirstOrDefault(p => p.Code == profile.CpsLineLengthStrategy) ?? CpsLineLengthStrategies.First(),
                CustomContinuationStyle = new CustomContinuationStyle(profile.CustomContinuationStyle)
            };
            _profilesForEdit.Add(pd);
        }

        Profiles.Clear();
        foreach (var profile in Se.Settings.General.Profiles)
        {
            Profiles.Add(profile.Name);
        }

        if (Profiles.Count == 0)
        {
            Profiles.Add("Default");
        }

        SelectedProfile = general.CurrentProfile;
        if (!Profiles.Contains(SelectedProfile))
        {
            SelectedProfile = Profiles.First();
        }

        SingleLineMaxLength = general.SubtitleLineMaximumLength;
        OptimalCharsPerSec = general.SubtitleOptimalCharactersPerSeconds;
        MaxCharsPerSec = general.SubtitleMaximumCharactersPerSeconds;
        MaxWordsPerMin = general.SubtitleMaximumWordsPerMinute;
        MinDurationMs = general.SubtitleMinimumDisplayMilliseconds;
        MaxDurationMs = general.SubtitleMaximumDisplayMilliseconds;
        MinGapMs = general.MinimumBetweenLines.Milliseconds;
        MinGapFrames = general.MinimumBetweenLines.Frames;
        MaxLines = general.MaxNumberOfLines;
        UnbreakLinesShorterThan = general.UnbreakLinesShorterThan;
        AutoBreakLineEndingEarly = Se.Settings.Tools.AutoBreakLineEndingEarly;
        AutoBreakCommaBreakEarly = Se.Settings.Tools.AutoBreakCommaBreakEarly;
        AutoBreakDashEarly = Se.Settings.Tools.AutoBreakDashEarly;
        AutoBreakUsePixelWidth = Se.Settings.Tools.AutoBreakUsePixelWidth;
        AutoBreakPreferBottomHeavy = Se.Settings.Tools.AutoBreakPreferBottomHeavy;
        AutoBreakPreferBottomPercent = (int)Math.Round(Se.Settings.Tools.AutoBreakPreferBottomPercent, MidpointRounding.AwayFromZero);
        UseNoLineBreakAfter = Se.Settings.Tools.UseNoLineBreakAfter;
        ShowPostProcessDictionary = Se.Settings.AutoTranslate.ShowPostProcessDictionary;
        DialogStyle = DialogStyles.FirstOrDefault(p => p.Code == general.DialogStyle) ?? DialogStyles.First();
        ContinuationStyle = ContinuationStyles.FirstOrDefault(p => p.Code == general.ContinuationStyle) ?? ContinuationStyles.First();
        IsEditCustomContinuationStyleVisible = ContinuationStyle?.Code == nameof(Core.Enums.ContinuationStyle.Custom);
        CpsLineLengthStrategy = CpsLineLengthStrategies.FirstOrDefault(p => p.Code == general.CpsLineLengthStrategy) ?? CpsLineLengthStrategies.First();
        CpsLineLengthIgnoreTagsRegex = general.CpsLineLengthIgnoreTagsRegex ?? string.Empty;

        // The persisted choice, not the effective value - EBU STL may have frame mode forced on
        // temporarily, and that must not stick just because the settings dialog was OK'ed.
        var timeCodeMode = !general.UseFrameModePersisted
            ? TimeCodeMode.Time
            : general.UseFrameNumbersPersisted ? TimeCodeMode.FrameNumbers : TimeCodeMode.Frames;
        SelectedTimeCodeMode = TimeCodeModes.First(p => p.Mode == timeCodeMode);
        FrameModeSnapToVideoFrames = general.FrameModeSnapToVideoFrames;
        TextBoxLimitNewLines = general.SubtitleTextBoxLimitNewLines;
        TextBoxAutoWrapWhileTyping = general.SubtitleTextBoxAutoWrapWhileTyping;
        AllowCtrlShiftToChangeTextDirection = general.AllowCtrlShiftToChangeTextDirection;
        NewEmptyDefaultMs = general.NewEmptyDefaultMs;
        TimeCodeUpDownStepMs = general.TimeCodeUpDownStepMs;
        MoveSelectedLinesStepMs = general.MoveSelectedLinesStepMs;
        MoveStartEndStepMs = general.MoveStartEndStepMs;
        MoveLinesShortenNeighbor = general.MoveLinesShortenNeighbor;
        PromptBeforeDelete = general.PromptBeforeDelete;
        LockTimeCodes = general.LockTimeCodes;
        RememberPositionAndSize = general.RememberPositionAndSize;
        TitleBarFullFileName = general.TitleBarFullFileName;
        ShowRecentFiles = Se.Settings.File.ShowRecentFiles;
        OpenLastFileOnStart = Se.Settings.File.OpenLastFileOnStart;
        RememberFindHistory = Se.Settings.Tools.RememberFindHistory;
        AutoSave = general.AutoSave;
        CheckSubtitleFileChangedOutside = general.CheckSubtitleFileChangedOutside;
        ConfirmOverwriteSubtitleFileChangedOutside = general.ConfirmOverwriteSubtitleFileChangedOutside;
        AutoBackupOn = general.AutoBackupOn;
        AutoBackupIntervalMinutes = general.AutoBackupIntervalMinutes;
        AutoBackupDeleteAfterDays = general.AutoBackupDeleteAfterDays;
        SettingsBackupOn = general.SettingsBackupOn;
        SettingsBackupIntervalDays = general.SettingsBackupIntervalDays;
        SettingsBackupMaxCount = general.SettingsBackupMaxCount;
        DefaultEncoding = Encodings.FirstOrDefault(e => e.DisplayName == general.DefaultEncoding) ?? Encodings.First();
        SelectedSubtitleEnterKeyActionType = MapFromSelectedSubtitleEnterKeyAction(Se.Settings.General.SubtitleEnterKeyAction);
        SelectedSubtitleSingleClickActionType = MapFromSelectedSubtitleSingleClickAction(Se.Settings.General.SubtitleSingleClickAction);
        SelectedSubtitleDoubleClickActionType = MapFromSelectedSubtitleDoubleClickAction(Se.Settings.General.SubtitleDoubleClickAction);
        SubtitleGridCenterSelectedRow = Se.Settings.General.SubtitleGridCenterSelectedRow;
        SubtitleGridCenterSelectedRowPositionPercent = Se.Settings.General.SubtitleGridCenterSelectedRowPositionPercent;
        CopyTextBlankLineBetweenSubtitles = Se.Settings.General.CopyTextBlankLineBetweenSubtitles;
        SelectedSaveAsBehaviorType = MapFromSelectedSaveAsBehavior(Se.Settings.General.SaveAsBehavior);
        SelectedFileChangedOutsideAction = FileChangedOutsideActions.FirstOrDefault(p => p.Action.ToString() == general.FileChangedOutsideAction) ?? FileChangedOutsideActions[0];
        SelectedSaveAsAppendLanguageCode = MapFromSelectedSaveAsAppendLanguageCode(Se.Settings.General.SaveAsAppendLanguageCode);
        SelectedDefaultSaveLocationType = MapFromDefaultSaveLocation(Se.Settings.General.DefaultSaveLocation);
        DefaultSaveLocationCustomFolder = Se.Settings.General.DefaultSaveLocationCustomFolder ?? string.Empty;
        // The stored settings are still the SE4 switch plus the BOM variant, so an old configuration
        // maps onto the three visible values without a migration step.
        SelectedTargetEncoding = !general.AutoConvertToUtf8
            ? TargetEncodingOptions[0]
            : general.AutoConvertToUtf8WithoutBom ? TextEncoding.Utf8WithoutBom : TextEncoding.Utf8WithBom;
        ForceCrLfOnSave = general.ForceCrLfOnSave;
        LinuxClipboardUseExternalTool = general.LinuxClipboardUseExternalTool;
        ShowFormatLimitWarning = general.ShowFormatLimitWarning;
        ShowEncodingWarning = general.ShowEncodingWarning;
        AutoTrimWhiteSpace = general.AutoTrimWhiteSpace;
        RemoveBlankLinesWhenOpening = general.RemoveBlankLinesWhenOpening;

        SelectedDefaultSubtitleFormat = general.DefaultSubtitleFormat;
        if (!DefaultSubtitleFormats.Contains(SelectedDefaultSubtitleFormat))
        {
            SelectedDefaultSubtitleFormat = DefaultSubtitleFormats.FirstOrDefault() ?? string.Empty;
        }

        SelectedSaveSubtitleFormat = general.DefaultSaveAsFormat;
        if (!SaveSubtitleFormats.Contains(SelectedSaveSubtitleFormat))
        {
            SelectedSaveSubtitleFormat = SaveSubtitleFormats.FirstOrDefault() ?? string.Empty;
        }

        NVivoExportTenths = Se.Settings.Formats.NVivoExportTenths;
        WebVttUseXTimestampMap = Se.Settings.Formats.WebVttUseXTimestampMap;
        AssaAutoSetResolution = Se.Settings.Assa.AutoSetResolution;
        AssaAutoSetResolutionPrompt = Se.Settings.Assa.AutoSetResolutionPrompt;

        // Clear unconditionally, the way FavoriteLanguages does below: LoadSettings runs again
        // after importing a settings file, so with the Clear() inside the guard an import that
        // has no favorites left the old ones in place - and OK wrote them straight back.
        FavoriteSubtitleFormats.Clear();
        if (!string.IsNullOrEmpty(general.FavoriteSubtitleFormats))
        {
            var favoriteFormats = general.FavoriteSubtitleFormats.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var format in favoriteFormats)
            {
                if (SaveSubtitleFormats.Contains(format))
                {
                    FavoriteSubtitleFormats.Add(format);
                }
            }
        }

        FavoriteLanguages.Clear();
        foreach (var code in LanguageFavorites.ParseCodes(general.FavoriteLanguages))
        {
            var iso = Iso639Dash2LanguageCode.List.FirstOrDefault(l =>
                string.Equals(l.TwoLetterCode, code, StringComparison.OrdinalIgnoreCase));
            FavoriteLanguages.Add(new PickLanguageDisplay
            {
                Code = code,
                Name = iso?.EnglishName ?? code,
            });
        }

        AllowSingleLetterShortcutsInTextbox = Se.Settings.Tools.AllowSingleLetterShortcutsInTextbox;
        AllowTextNavigationShortcutsInTextbox = Se.Settings.Tools.AllowTextNavigationShortcutsInTextbox;
        SpellCheckEnglishTreatInApostropheAsIng = Se.Settings.Tools.SpellCheckEnglishTreatInApostropheAsIng;
        GoToLineNumberAlsoSetVideoPosition = Se.Settings.Tools.GoToLineNumberAlsoSetVideoPosition;
        AdjustAllTimesRememberLineSelectionChoice = Se.Settings.Synchronization.AdjustAllTimesRememberLineSelectionChoice;
        MergeKeepEndTime = Se.Settings.Tools.MergeKeepEndTime;
        MergeKeepEndTimeOnlyAssa = Se.Settings.Tools.MergeKeepEndTimeOnlyAssa;
        MergeAutoBreak = Se.Settings.Tools.MergeAutoBreak;
        SelectedSplitOddNumberOfLinesAction = MapFromSplitOddActionToLanguageCode(Se.Settings.Tools.SplitOddLinesAction);
        SplitAtVideoAndTextBoxPositionAllowEmptySecond = Se.Settings.Tools.SplitAtVideoAndTextBoxPositionAllowEmptySecond;
        SelectedSplitBehavior = SplitBehaviors[(int)SplitManager.GetSplitBehavior()];
        SelectedSpellCheckEngine = MapFromSpellCheckEngine(Se.Settings.SpellCheck.SpellCheckProvider);
        OcrUseWordSplitList = Se.Settings.Ocr.UseWordSplitList;
        SpellCheckRememberUseAlwaysList = Se.Settings.Tools.SpellCheckRememberUseAlwaysList;
        FixShortDisplayTimesAllowMoveStartTime = Se.Settings.Tools.FixShortDisplayTimesAllowMoveStartTime;
        OcrGuessUnknownWords = Se.Settings.Ocr.DoTryToGuessUnknownWords;
        SpeechToTextSelectedLinesPromptFistTimeOnly = Se.Settings.Tools.SpeechToTextSelectedLinesPromptFirstTimeOnly;
        MultipleReplaceShowDotDotDotButtons = Se.Settings.Tools.MultipleReplaceShowDotDotDotButtons;
        GridFocusTextboxAfterInsertNew = Se.Settings.Tools.GridFocusTextboxAfterInsertNew;
        UndoRedoGoToChangedLine = Se.Settings.Tools.UndoRedoGoToChangedLine;
        TextToSpeechPromptMergeContinuationLines = Se.Settings.Tools.TextToSpeechPromptMergeContinuationLines;
        TextToSpeechPromptSkipNoiseLines = Se.Settings.Tools.TextToSpeechPromptSkipNoiseLines;
        TextToSpeechPromptDetectSpeakers = Se.Settings.Tools.TextToSpeechPromptDetectSpeakers;
        OpenAiCompatibleSttAutoTranscribeOnAudioSelection = Se.Settings.Tools.OpenAiCompatibleSttAutoTranscribeOnAudioSelection;
        FixCommonErrorsSkipStep1 = Se.Settings.Tools.FixCommonErrors.SkipStep1;
        MusicSymbol = Se.Settings.Tools.MusicSymbol;
        MusicSymbolReplace = Se.Settings.Tools.MusicSymbolReplace;

        SelectedTheme = MapThemeToTranslation(appearance.Theme);
        SelectedIconTheme = IconThemes.FirstOrDefault(p => p == appearance.IconTheme) ?? IconThemes.First();
        MatchIconColorToTheme = appearance.MatchIconColorToTheme;
        AnimateEmptyVideoBackdrop = appearance.AnimateEmptyVideoBackdrop;
        HighlightFrequentMenuCommands = appearance.HighlightFrequentMenuCommands;
        _clearMenuHistoryOnSave = false;
        ClearMenuHistoryCommand.NotifyCanExecuteChanged();
        LayoutScale = (int)Math.Round(appearance.LayoutScale * 100.0, MidpointRounding.AwayFromZero);
        UiFontSize = UiTheme.FontSizeFromScale(appearance.FontScale);
        TextSelectionOpacity = appearance.TextSelectionOpacity;
        if (OperatingSystem.IsMacOS())
        {
            SelectedFontName = MapMacOsFontNameForDisplay(appearance.FontName, FontNames);
        }
        else
        {
            SelectedFontName = FontNames.FirstOrDefault(p => p == appearance.FontName) ?? FontNames.First();
        }
        foreach (var item in ToolbarItems)
        {
            item.Load(appearance);
        }

        foreach (var item in PluginToolbarItems)
        {
            item.Load(Se.Settings.Plugins);
        }
        ShowPluginsMenu = appearance.ShowPluginsMenu;
        SubtitleGridFontSize = appearance.SubtitleGridFontSize;
        SubtitleGridTextSingleLine = appearance.SubtitleGridTextSingleLine;
        SubtitleGridTextSingleLineSeparator = appearance.SubtitleGridTextSingleLineSeparator;
        SubtitleGridFormatting = MapGridFormattingToText(appearance.SubtitleGridFormattingType);
        SubtitleGridLiveSpellCheck = appearance.SubtitleGridLiveSpellCheck;
        SubtitleGridFormattingIgnoreFontSize = appearance.SubtitleGridFormattingIgnoreFontSize;
        SubtitleGridCenterText = appearance.SubtitleGridCenterText;
        SubtitleTextBoxAndGridFontName = appearance.SubtitleTextBoxAndGridFontName;
        TextBoxFontSize = appearance.SubtitleTextBoxFontSize;
        TextBoxFontBold = appearance.SubtitleTextBoxFontBold;
        TextBoxColorTags = appearance.SubtitleTextBoxColorTags;
        ShowUnicodeControlCharacters = appearance.ShowUnicodeControlCharacters;
        TextBoxLiveSpellCheck = appearance.SubtitleTextBoxLiveSpellCheck;
        TextBoxCenterText = appearance.SubtitleTextBoxCenterText;
        TextBoxButtonShowAutoBreak = appearance.TextBoxShowButtonAutoBreak;
        TextBoxButtonShowUnbreak = appearance.TextBoxShowButtonUnbreak;
        TextBoxButtonShowItalic = appearance.TextBoxShowButtonItalic;
        TextBoxButtonShowBold = appearance.TextBoxShowButtonBold;
        TextBoxButtonShowAlignment = appearance.TextBoxShowButtonAlignment;
        TextBoxButtonShowUnderline = appearance.TextBoxShowButtonUnderline;
        TextBoxButtonShowSplit = appearance.TextBoxShowButtonSplit;
        TextBoxButtonShowColor = appearance.TextBoxShowButtonColor;
        TextBoxButtonShowFont = appearance.TextBoxShowButtonFont;
        TextBoxButtonShowRemoveFormatting = appearance.TextBoxShowButtonRemoveFormatting;
        TextBoxButtonShowAiAssistant = appearance.TextBoxShowButtonAiAssistant;
        TextBoxButtonShowRecordSpeech = appearance.TextBoxShowButtonRecordSpeech;
        TextBoxUnicodeButtons = [.. appearance.TextBoxUnicodeButtons];
        ShowButtonHints = appearance.ShowHints;
        GridCompactMode = appearance.GridCompactMode;
        ShowErrorsAndBookmarksPanel = appearance.ShowErrorsAndBookmarksPanel;
        GridAlternatingRows = appearance.GridAlternatingRows;
        ShowAssaLayer = appearance.ShowLayer;
        ShowActorBox = appearance.ShowActor;
        ShowHorizontalLineAboveToolbar = appearance.ShowHorizontalLineAboveToolbar;
        SelectedGridLinesVisibility = GridLinesVisibilities.FirstOrDefault(p => p.Type.ToString() == appearance.GridLinesAppearance) ?? GridLinesVisibilities[0];
        SelectedWindowsRenderingMode = WindowsRenderingModes.FirstOrDefault(p => p.Mode.ToString() == appearance.WindowsRenderingMode) ?? WindowsRenderingModes[0];
        SelectedSubtitleGridTextDisplayMode = SubtitleGridTextDisplayModes.FirstOrDefault(p => p.Mode.ToString() == appearance.SubtitleGridTextDisplay) ?? SubtitleGridTextDisplayModes[0];
        SelectedSubtitleEditBoxPosition = SubtitleEditBoxPositions.FirstOrDefault(p => p.Position.ToString() == appearance.SubtitleEditBoxPosition) ?? SubtitleEditBoxPositions[0];
        DarkModeBackgroundColor = appearance.DarkModeBackgroundColor.FromHexToColor();
        DarkModeForegroundColor = appearance.DarkModeForegroundColor.FromHexToColor();
        UseFocusedButtonBackgroundColor = appearance.UseFocusedButtonBackgroundColor;
        FocusedButtonBackgroundColor = appearance.FocusedButtonBackgroundColor.FromHexToColor();
        UseCustomAccentColor = appearance.UseCustomAccentColor;
        AccentColor = Color.TryParse(appearance.AccentColor, out var accent) ? accent : EditorChrome.FallbackAccent;
        BookmarkColor = appearance.BookmarkColor.FromHexToColor();
        BookmarkColor2 = appearance.BookmarkColor2.FromHexToColor();
        BookmarkColor3 = appearance.BookmarkColor3.FromHexToColor();
        BookmarkColor4 = BookmarkColors.GetHex(3).FromHexToColor();
        BookmarkColor5 = BookmarkColors.GetHex(4).FromHexToColor();
        BookmarkColor6 = BookmarkColors.GetHex(5).FromHexToColor();
        SpellCheckHighlightColor = appearance.SpellCheckHighlightColor.FromHexToColor();
        GridAlternatingRowColor = appearance.GridAlternatingRowColor.FromHexToColor();
        GridAlternatingRowColorDark = appearance.GridAlternatingRowColorDark.FromHexToColor();
        ShowUpDownStartTime = appearance.ShowUpDownStartTime;
        ShowTimeCodeModeInStatusBar = appearance.ShowTimeCodeModeInStatusBar;
        ShowVideoOffsetInStatusBar = appearance.ShowVideoOffsetInStatusBar;
        ShowUpDownEndTime = appearance.ShowUpDownEndTime;
        ShowUpDownDuration = appearance.ShowUpDownDuration;
        ShowUpDownLabels = appearance.ShowUpDownLabels;

        WaveformDrawGridLines = Se.Settings.Waveform.DrawGridLines;
        WaveformUseSkiaRenderer = Se.Settings.Waveform.UseSkiaRenderer;
        WaveformShowNumberAndDuration = Se.Settings.Waveform.WaveformShowNumberAndDuration;
        WaveformShowCps = Se.Settings.Waveform.WaveformShowCps;
        WaveformShowBookmarks = Se.Settings.Waveform.WaveformShowBookmarks;
        WaveformFocusOnMouseOver = Se.Settings.Waveform.FocusOnMouseOver;
        WaveformCenterVideoPosition = Se.Settings.Waveform.CenterVideoPosition;
        WaveformCenterVideoPositionAlsoWhenPaused = Se.Settings.Waveform.CenterVideoPositionAlsoWhenPaused;
        WaveformSelectCurrentSubtitleWhilePaused = Se.Settings.Waveform.SelectCurrentSubtitleWhilePaused;
        WaveformRememberZoom = Se.Settings.Waveform.RememberZoom;
        WaveformShowToolbar = Se.Settings.Waveform.ShowToolbar;
        WaveformShowOriginalSubtitle = Se.Settings.Waveform.ShowOriginalSubtitle;
        WaveformShowTimelineTracks = Se.Settings.Waveform.ShowTimelineTracks;
        WaveformTimelineShowThumbnails = Se.Settings.Waveform.TimelineShowThumbnails;
        WaveformTimelineThumbnailHeight = Se.Settings.Waveform.TimelineThumbnailHeight;

        SelectedWaveformDrawStyle = InitWaveform.GetWaveformDrawStyleName(
            InitWaveform.GetWaveformDrawStyle(Se.Settings.Waveform.WaveformDrawStyle));

        WaveformGenerateSpectrogram = Se.Settings.Waveform.GenerateSpectrogram;
        WaveformAutoGenerate = Se.Settings.Waveform.WaveformAutoGenerate;
        SelectedWaveformSpectrogramStyle = SpectrogramStyles.GetName(
            SpectrogramStyles.Parse(Se.Settings.Waveform.SpectrogramStyle));

        WaveformSpectrogramCombinedWaveformHeight = Se.Settings.Waveform.SpectrogramCombinedWaveformHeight;

        WaveformShowToolbar = Se.Settings.Waveform.ShowToolbar;
        _waveformToolbarItems = new List<SeWaveformToolbarItem>();
        foreach (var item in Se.Settings.Waveform.ToolbarItems)
        {
            _waveformToolbarItems.Add(new SeWaveformToolbarItem(item));
        }

        WaveformFocusTextboxAfterInsertNew = Se.Settings.Waveform.FocusTextBoxAfterInsertNew;
        WaveformTextFontSize = Se.Settings.Waveform.WaveformTextFontSize;
        WaveformTextFontBold = Se.Settings.Waveform.WaveformTextFontBold;
        WaveformTextColor = Se.Settings.Waveform.WaveformTextColor.FromHexToColor();
        WaveformOriginalTextColor = string.IsNullOrEmpty(Se.Settings.Waveform.WaveformOriginalTextColor)
            ? WaveformTextColor
            : Se.Settings.Waveform.WaveformOriginalTextColor.FromHexToColor();
        WaveformColor = Se.Settings.Waveform.WaveformColor.FromHexToColor();
        WaveformBackgroundColor = Se.Settings.Waveform.WaveformBackgroundColor.FromHexToColor();
        WaveformParagraphBackgroundColor = Se.Settings.Waveform.ParagraphBackground.FromHexToColor();
        TimelineTrackBarColor = string.IsNullOrEmpty(Se.Settings.Waveform.TimelineTrackBarColor)
            ? WaveformParagraphBackgroundColor
            : Se.Settings.Waveform.TimelineTrackBarColor.FromHexToColor();
        TimelineTrackFontSize = Se.Settings.Waveform.TimelineTrackFontSize;
        WaveformSelectedColor = Se.Settings.Waveform.WaveformSelectedColor.FromHexToColor();
        WaveformParagraphSelectedBackgroundColor = Se.Settings.Waveform.ParagraphSelectedBackground.FromHexToColor();
        WaveformCursorColor = Se.Settings.Waveform.WaveformCursorColor.FromHexToColor();
        WaveformShotChangeColor = Se.Settings.Waveform.WaveformShotChangeColor.FromHexToColor();
        WaveformGridColor = Se.Settings.Waveform.WaveformGridColor.FromHexToColor();
        WaveformParagraphLeftColor = Se.Settings.Waveform.WaveformParagraphLeftColor.FromHexToColor();
        WaveformParagraphRightColor = Se.Settings.Waveform.WaveformParagraphRightColor.FromHexToColor();
        WaveformFancyHighColor = Se.Settings.Waveform.WaveformFancyHighColor.FromHexToColor();
        WaveformInvertMouseWheel = Se.Settings.Waveform.InvertMouseWheel;
        WaveformMouseWheelSetsVideoPosition = Se.Settings.Waveform.MouseWheelSetsVideoPosition;
        var mouseWheelStepDisplay = FormatMouseWheelStep(Se.Settings.Waveform.MouseWheelVideoPositionStepMs);
        SelectedWaveformMouseWheelVideoPositionStep = WaveformMouseWheelVideoPositionSteps.Contains(mouseWheelStepDisplay)
            ? mouseWheelStepDisplay
            : FormatMouseWheelStep(500);
        WaveformSnapToShotChanges = Se.Settings.Waveform.SnapToShotChanges;
        WaveformSnapToFrames = Se.Settings.Waveform.SnapToFrames;
        WaveformSnapToShotChangesPixels = Se.Settings.Waveform.SnapToShotChangesPixels;
        WaveformSnapToShotChangeStartMaxSeconds = (decimal)Se.Settings.Waveform.SnapToShotChangeStartMaxSeconds;
        WaveformSnapToShotChangeEndMaxSeconds = (decimal)Se.Settings.Waveform.SnapToShotChangeEndMaxSeconds;
        WaveformSnapToShotChangeSameShotEndMaxSeconds = (decimal)Se.Settings.Waveform.SnapToShotChangeSameShotEndMaxSeconds;
        WaveformGuessStartOffsetMs = Se.Settings.Waveform.GuessStartOffsetMs;
        WaveformGuessEndOffsetMs = Se.Settings.Waveform.GuessEndOffsetMs;
        WaveformShotChangesAutoGenerate = Se.Settings.Waveform.ShotChangesAutoGenerate;
        WaveformAllowOverlap = Se.Settings.Waveform.AllowOverlap;
        WaveformSetVideoPositionOnMoveStartEnd = Se.Settings.Waveform.SetVideoPositionOnMoveStartEnd;

        SelectedWaveformSingleClickActionType = MapWaveformSingleClickToTranslation(Se.Settings.Waveform.SingleClickAction);
        WaveformJumpPositionIndex = (int)Se.Settings.Waveform.JumpPosition;
        WaveformJumpOffsetPercent = Se.Settings.Waveform.JumpOffsetPercent;
        SelectedWaveformDoubleClickActionType = MapWaveformDoubleClickToTranslation(Se.Settings.Waveform.DoubleClickAction);

        SelectedWaveformExtractAudioFormat = ExtractAudioFormatToLabel(Se.Settings.Waveform.ExtractAudioFormat);
        SelectedWaveformExtractAudioSampleRate = Se.Settings.Waveform.ExtractAudioSampleRate <= 0
            ? WaveformExtractAudioSampleRates[0]
            : Se.Settings.Waveform.ExtractAudioSampleRate.ToString(CultureInfo.InvariantCulture);
        SelectedWaveformExtractAudioBitRate = string.IsNullOrEmpty(Se.Settings.Waveform.ExtractAudioBitRate)
            ? "192k"
            : Se.Settings.Waveform.ExtractAudioBitRate;
        FfmpegUseCenterChannelOnly = Se.Settings.General.FfmpegUseCenterChannelOnly;

        WaveformRightClickSelectsSubtitle = Se.Settings.Waveform.RightClickSelectsSubtitle;

        ColorDurationTooLong = general.ColorDurationTooLong;
        ColorDurationTooShort = general.ColorDurationTooShort;
        ColorTextTooLong = general.ColorTextTooLong;
        ColorTextTooWide = general.ColorTextTooWide;
        ColorTextTooWidePixels = general.ColorTextTooWidePixels;
        ColorTextTooWideFontName = general.ColorTextTooWideFontName;
        ColorTextTooWideFontSize = general.ColorTextTooWideFontSize;
        ColorTextTooManyLines = general.ColorTextTooManyLines;
        ColorCharactersPerSecond = general.ColorCharactersPerSecond;
        ColorWordsPerMinute = general.ColorWordsPerMinute;
        ColorOverlap = general.ColorTimeCodeOverlap;
        ColorGapTooShort = general.ColorGapTooShort;
        ColorGapInRange = general.ColorGapInRange;
        ColorTextAsterisk = general.ColorTextAsterisk;
        ShowErrorDetailsOnHover = general.ShowErrorDetailsOnHover;
        GapRangeMinMs = general.GapRangeMin.Milliseconds;
        GapRangeMaxMs = general.GapRangeMax.Milliseconds;
        GapRangeMinFrames = general.GapRangeMin.Frames;
        GapRangeMaxFrames = general.GapRangeMax.Frames;
        ErrorColor = general.ErrorColor.FromHexToColor();
        ColorCustomErrorRules = general.ColorCustomErrorRules;
        _customErrorRules = general.CustomErrorRules.Select(CopyCustomErrorRule).ToList();

        _editCustomContinuationStyle = new CustomContinuationStyle(general.CustomContinuationStyle);

        var video = Se.Settings.Video;
        var playerName = InitVideoPlayer.ResolvePlayerName(video.VideoPlayer, Program.IsWayland);
        var videoPlayer = VideoPlayers.FirstOrDefault(p => p.Code.Equals(playerName, StringComparison.OrdinalIgnoreCase));
        if (videoPlayer != null)
        {
            SelectedVideoPlayer = videoPlayer;
        }

        _videoControlsItems = SeVideoControlsItem.Normalize(video.ControlsItems);
        ShowFrameRateAfterVideoFileName = video.ShowFrameRateAfterVideoFileName;
        ShowResolutionAfterVideoFileName = video.ShowResolutionAfterVideoFileName;
        FullscreenHideControls = video.FullscreenHideControls;
        AutoOpenVideoFile = video.AutoOpen;
        AutoDetectSmpteTiming = video.AutoDetectSmpteTiming;
        ShowSecondarySubtitleDialog = video.SecondarySubtitleShowDialog;
        RememberSecondarySubtitleFile = video.SecondarySubtitleRememberFile;

        if (!string.IsNullOrEmpty(video.MpvPreviewFontName) && !Fonts.Contains(video.MpvPreviewFontName) &&
            FontHelper.GetSystemFonts().Contains(video.MpvPreviewFontName))
        {
            // An installed family saved before the list held face names (e.g. "Hiragino Sans" on
            // macOS has no face of that name) - list it, so the combo box does not show blank.
            Fonts.Insert(0, video.MpvPreviewFontName);
        }

        MpvPreviewFontName = video.MpvPreviewFontName;
        PreviewActorNameIndex = (int)video.PreviewActorName;
        PreviewActorNameSize = video.PreviewActorNameSize;
        PreviewActorColorsIndex = (int)video.PreviewActorColors;
        MpvPreviewFontSize = video.MpvPreviewFontSize;
        MpvPreviewFontBold = video.MpvPreviewFontBold;
        MpvPreviewMarginVertical = video.MpvPreviewMarginVertical;
        MpvPreviewMarginHorizontal = video.MpvPreviewMarginHorizontal;
        MpvPreviewUsePositionFromFile = video.MpvPreviewUsePositionFromFile;
        MpvPreviewMarginIsPartOfSubtitleArea = video.MpvPreviewMarginIsPartOfSubtitleArea;
        MpvPreviewSelectedFontAlignment = MpvPreviewFontAlignments.FirstOrDefault(p => p.Code == video.MpvPreviewAlignment) ?? MpvPreviewFontAlignments[7];
        MpvPreviewSelectedJustify = MpvPreviewJustifyItems.FirstOrDefault(p => p.Code == video.MpvPreviewJustify) ?? MpvPreviewJustifyItems[0];
        MpvSelectedDeinterlace = MpvDeinterlaceItems.FirstOrDefault(p => p.Code == video.MpvDeinterlace) ?? MpvDeinterlaceItems.First(p => p.Code == "auto");
        MpvPreviewOutlineWidth = video.MpvPreviewOutlineWidth;
        MpvPreviewShadowWidth = video.MpvPreviewShadowWidth;
        MpvPreviewColorPrimary = video.MpvPreviewColorPrimary.FromHexToColor();
        MpvPreviewColorOutline = video.MpvPreviewColorOutline.FromHexToColor();
        MpvPreviewColorShadow = video.MpvPreviewColorShadow.FromHexToColor();
        MpvPreviewSelectedBorderType = MpvPreviewBorderTypes.FirstOrDefault(p => p.Style == (BorderStyleType)video.MpvPreviewBorderType) ?? MpvPreviewBorderTypes.First();

        FfmpegPath = Se.Settings.General.FfmpegPath;
        LibMpvPath = Se.Settings.General.LibMpvPath;
        ProxyAddress = Se.Settings.General.ProxyAddress ?? string.Empty;
        ProxyUserName = Se.Settings.General.ProxyUserName ?? string.Empty;
        ProxyPassword = Se.Settings.General.ProxyPassword ?? string.Empty;
        ProxyDomain = Se.Settings.General.ProxyDomain ?? string.Empty;
        ProxyUseDefaultCredentials = Se.Settings.General.ProxyUseDefaultCredentials;
        ProxyBypassList = Se.Settings.General.ProxyBypassList ?? string.Empty;
        CheckForUpdatesOnStartup = Se.Settings.General.CheckForUpdatesOnStartup;
        SelectedUpdateChannel = UpdateCheckService.ChannelDisplayName();
        _loadedUpdateChannel = SelectedUpdateChannel;
        SetFfmpegStatus();
        SetLibMpvStatus();
        SetLibVlcStatus();
        SetFfmpegLibsStatus();
        LoadFileTypeAssociations();

        ExistsErrorLogFile = File.Exists(Se.GetErrorLogFilePath());
        ExistsToolsLogFile = File.Exists(Se.GetToolsLogFilePath());
        ExistsSettingsFile = File.Exists(Se.GetSettingsFilePath());

        WriteToolsLog = Se.Settings.Tools.WriteToolsLog;
    }

    internal static string MapMacOsFontNameForDisplay(string fontName, IReadOnlyList<string> fontNames)
    {
        if (fontName == ".AppleSystemUIFont")
        {
            return "System Font";
        }

        if (fontName == "Default")
        {
            return "Helvetica Neue";
        }

        return fontNames.FirstOrDefault(p => p == fontName) ?? fontNames.First();
    }

    // Display label <-> stored extension for the waveform "Extract audio" format.
    // ExtractAudioFormatOrder fixes the dropdown order (and thus the default at index 0);
    // a Dictionary's enumeration order is not contractually guaranteed.
    private static readonly string[] ExtractAudioFormatOrder = { "wav", "mp3", "m4a", "flac" };

    private static readonly Dictionary<string, string> ExtractAudioFormatLabels = new()
    {
        { "wav", "WAV" },
        { "mp3", "MP3" },
        { "m4a", "M4A (AAC)" },
        { "flac", "FLAC" },
    };

    private string ExtractAudioFormatToLabel(string format)
    {
        return ExtractAudioFormatLabels.TryGetValue(format.Trim().ToLowerInvariant(), out var label)
            ? label
            : ExtractAudioFormatLabels["wav"];
    }

    private string ExtractAudioLabelToFormat(string label)
    {
        foreach (var kvp in ExtractAudioFormatLabels)
        {
            if (kvp.Value == label)
            {
                return kvp.Key;
            }
        }

        return "wav";
    }

    private static readonly Dictionary<string, string> _waveformSingleClickActionToTextMap = BuildWaveformSingleClickActionToTextMap();

    private static Dictionary<string, string> BuildWaveformSingleClickActionToTextMap() => new Dictionary<string, string>
    {
        { WaveformSingleClickActionType.SetVideoPositionAndPauseAndSelectSubtitle.ToString(), Se.Language.Waveform.SetVideoPositionAndPauseAndSelectSubtitle },
        { WaveformSingleClickActionType.SetVideopositionAndPauseAndSelectSubtitleAndCenter.ToString(), Se.Language.Waveform.SetVideopositionAndPauseAndSelectSubtitleAndCenter },
        { WaveformSingleClickActionType.SetVideoPositionAndPause.ToString(), Se.Language.Waveform.SetVideoPositionAndPause },
        { WaveformSingleClickActionType.SetVideopositionAndPauseAndCenter.ToString(), Se.Language.Waveform.SetVideopositionAndPauseAndCenter },
        { WaveformSingleClickActionType.SetVideoposition.ToString(), Se.Language.Waveform.SetVideoposition },
    };

    private static Dictionary<string, string> WaveformSingleClickTextToActionMap => ReverseTranslationMap(_waveformSingleClickActionToTextMap);

    private string MapWaveformSingleClickToTranslation(string singleClickAction)
    {
        if (string.IsNullOrEmpty(singleClickAction))
        {
            return Se.Language.Waveform.SetVideoPositionAndPauseAndSelectSubtitle;
        }

        return _waveformSingleClickActionToTextMap.TryGetValue(singleClickAction, out var text)
            ? text
            : Se.Language.Waveform.SetVideoPositionAndPauseAndSelectSubtitle;
    }

    private static readonly Dictionary<string, string> _waveformDoubleClickActionToTextMap = BuildWaveformDoubleClickActionToTextMap();

    private static Dictionary<string, string> BuildWaveformDoubleClickActionToTextMap() => new Dictionary<string, string>
    {
        { WaveformDoubleClickActionType.None.ToString(), Se.Language.General.None },
        { WaveformDoubleClickActionType.SelectSubtitle.ToString(), Se.Language.General.SelectSubtitle },
        { WaveformDoubleClickActionType.Center.ToString(), Se.Language.General.Center },
        { WaveformDoubleClickActionType.Pause.ToString(), Se.Language.General.Pause },
        { WaveformDoubleClickActionType.Play.ToString(), Se.Language.General.Play },
    };

    private static Dictionary<string, string> WaveformDoubleClickTextToActionMap => ReverseTranslationMap(_waveformDoubleClickActionToTextMap);

    private string MapWaveformDoubleClickToTranslation(string doubleClickAction)
    {
        if (string.IsNullOrEmpty(doubleClickAction))
        {
            return Se.Language.General.None;
        }

        return _waveformDoubleClickActionToTextMap.TryGetValue(doubleClickAction, out var text)
            ? text
            : Se.Language.General.None;
    }

    private static string MapFromSpellCheckEngine(string engine)
    {
        if (engine == SeSpellCheck.SpellCheckHunspell)
        {
            return Se.Language.Options.Settings.SpellCheckEngineHunSpelll;
        }

        if (engine == SeSpellCheck.SpellCheckMsWord)
        {
            return Se.Language.Options.Settings.SpellCheckEngineMsWord;
        }

        return Se.Language.Options.Settings.SpellCheckEngineHunSpelll;
    }

    private static string MapFromSplitOddActionToLanguageCode(string splitAction)
    {
        if (splitAction == nameof(SplitOddLinesActionType.WeightTop))
        {
            return Se.Language.Options.Settings.SplitOddLineActionWeightTop;
        }

        if (splitAction == nameof(SplitOddLinesActionType.WeightBottom))
        {
            return Se.Language.Options.Settings.SplitOddLineActionWeightBottom;
        }

        return Se.Language.General.Smart;
    }

    private static string MapFromSelectedSaveAsBehavior(string saveAsBehavior)
    {
        if (saveAsBehavior == nameof(SaveAsBehaviourType.UseSubtitleFileNameThenVideoFileName))
        {
            return Se.Language.Options.Settings.SaveAsBehaviorUseSubtitleVideoFilename;
        }

        if (saveAsBehavior == nameof(SaveAsBehaviourType.UseVideoFileNameThenSubtitleFileName))
        {
            return Se.Language.Options.Settings.SaveAsBehaviorUseVideoSubtitleFilename;
        }

        if (saveAsBehavior == nameof(SaveAsBehaviourType.UseVideoFileName))
        {
            return Se.Language.Options.Settings.SaveAsBehaviorUseVideoFileName;
        }

        if (saveAsBehavior == nameof(SaveAsBehaviourType.UseSubtitleFileName))
        {
            return Se.Language.Options.Settings.SaveAsBehaviorUseSubtitleFileName;
        }

        // The remaining value is New, whose combo box entry is "Name". Returning "Default" - a
        // string not in SaveAsBehaviorTypes - left the dropdown blank after reopening Settings,
        // and the two-way binding then wrote the cleared selection back.
        return Se.Language.General.Name;
    }

    private static string MapFromDefaultSaveLocation(string defaultSaveLocation)
    {
        if (defaultSaveLocation == nameof(DefaultSaveLocationType.LastUsedFolder))
        {
            return Se.Language.Options.Settings.DefaultSaveLocationLastUsedFolder;
        }

        if (defaultSaveLocation == nameof(DefaultSaveLocationType.VideoFileFolder))
        {
            return Se.Language.Options.Settings.DefaultSaveLocationVideoFileFolder;
        }

        if (defaultSaveLocation == nameof(DefaultSaveLocationType.SubtitleFileFolder))
        {
            return Se.Language.Options.Settings.DefaultSaveLocationSubtitleFileFolder;
        }

        if (defaultSaveLocation == nameof(DefaultSaveLocationType.CustomFolder))
        {
            return Se.Language.Options.Settings.DefaultSaveLocationCustomFolder;
        }

        return Se.Language.Options.Settings.DefaultSaveLocationSourceFileFolder;
    }

    private static string MapToDefaultSaveLocation(string selectedDefaultSaveLocationType)
    {
        if (selectedDefaultSaveLocationType == Se.Language.Options.Settings.DefaultSaveLocationLastUsedFolder)
        {
            return nameof(DefaultSaveLocationType.LastUsedFolder);
        }

        if (selectedDefaultSaveLocationType == Se.Language.Options.Settings.DefaultSaveLocationVideoFileFolder)
        {
            return nameof(DefaultSaveLocationType.VideoFileFolder);
        }

        if (selectedDefaultSaveLocationType == Se.Language.Options.Settings.DefaultSaveLocationSubtitleFileFolder)
        {
            return nameof(DefaultSaveLocationType.SubtitleFileFolder);
        }

        if (selectedDefaultSaveLocationType == Se.Language.Options.Settings.DefaultSaveLocationCustomFolder)
        {
            return nameof(DefaultSaveLocationType.CustomFolder);
        }

        return nameof(DefaultSaveLocationType.SourceFileFolder);
    }

    partial void OnSelectedDefaultSaveLocationTypeChanged(string value)
    {
        IsDefaultSaveLocationCustomFolderEnabled = value == Se.Language.Options.Settings.DefaultSaveLocationCustomFolder;
    }

    [RelayCommand]
    private async Task BrowseDefaultSaveLocationFolder()
    {
        if (Window == null)
        {
            return;
        }

        var folder = await _folderHelper.PickFolderAsync(Window, Se.Language.Options.Settings.DefaultSaveLocation);
        if (!string.IsNullOrEmpty(folder))
        {
            DefaultSaveLocationCustomFolder = folder;
        }
    }

    private static string MapFromSelectedSaveAsAppendLanguageCode(string languageAppendType)
    {
        if (languageAppendType == nameof(SaveAsLanguageAppendType.TwoLetterLanguageCode))
        {
            return Se.Language.Options.Settings.SaveAsAppendLanguageCodeTwoLetter;
        }

        if (languageAppendType == nameof(SaveAsLanguageAppendType.ThreeLEtterLanguageCode))
        {
            return Se.Language.General.ThreeLetterLanguageCode;
        }

        if (languageAppendType == nameof(SaveAsLanguageAppendType.ThreeLetterLanguageCodeBibliographic))
        {
            return Se.Language.General.ThreeLetterLanguageCodeBibliographic;
        }

        if (languageAppendType == nameof(SaveAsLanguageAppendType.FullLanguageName))
        {
            return Se.Language.Options.Settings.SaveAsAppendLanguageCodeLanguageName;
        }

        return Se.Language.General.None;
    }

    private static string MapThemeFromTranslation(string translation)
    {
        if (UiTheme.GetStudioPalette(translation) != null)
        {
            return translation;
        }

        if (translation == Se.Language.General.System)
        {
            return UiTheme.ThemeNameSystem;
        }
        else if (translation == Se.Language.General.Light)
        {
            return UiTheme.ThemeNameLight;
        }
        else if (translation == Se.Language.General.Dark)
        {
            return UiTheme.ThemeNameDark;
        }
        else if (translation == Se.Language.General.Classic)
        {
            return UiTheme.ThemeNameClassic;
        }
        else if (translation == "Pastel")
        {
            return UiTheme.ThemeNamePastel;
        }
        else if (translation == "Nord")
        {
            return UiTheme.ThemeNameNord;
        }
        else if (translation == "Midnight Cinema")
        {
            return UiTheme.ThemeNameMidnightCinema;
        }
        else if (translation == "Sakura")
        {
            return UiTheme.ThemeNameSakura;
        }
        else
        {
            return UiTheme.ThemeNameSystem;
        }
    }

    internal static string MapThemeToTranslation(string theme)
    {
        if (UiTheme.GetStudioPalette(theme) != null)
        {
            return theme;
        }

        if (theme == UiTheme.ThemeNameSystem)
        {
            return Se.Language.General.System;
        }
        else if (theme == UiTheme.ThemeNameLight)
        {
            return Se.Language.General.Light;
        }
        else if (theme == UiTheme.ThemeNameDark)
        {
            return Se.Language.General.Dark;
        }
        else if (theme == UiTheme.ThemeNameClassic)
        {
            return Se.Language.General.Classic;
        }
        else if (theme == UiTheme.ThemeNamePastel)
        {
            return "Pastel";
        }
        else if (theme == UiTheme.ThemeNameNord)
        {
            return "Nord";
        }
        else if (theme == UiTheme.ThemeNameMidnightCinema)
        {
            return "Midnight Cinema";
        }
        else if (theme == UiTheme.ThemeNameSakura)
        {
            return "Sakura";
        }
        else
        {
            return Se.Language.General.System;
        }
    }

    private static string MapGridFormattingToText(int subtitleGridFormattingType)
    {
        if (subtitleGridFormattingType == (int)SubtitleGridFormattingTypes.ShowFormatting)
        {
            return Se.Language.Options.Settings.SubtitleGridFormattingShowFormatting;
        }
        else if (subtitleGridFormattingType == (int)SubtitleGridFormattingTypes.ShowTags)
        {
            return Se.Language.Options.Settings.SubtitleGridFormattingShowTags;
        }
        else if (subtitleGridFormattingType == (int)SubtitleGridFormattingTypes.HideTags)
        {
            return Se.Language.Options.Settings.SubtitleGridFormattingHideTags;
        }
        else if (subtitleGridFormattingType == (int)SubtitleGridFormattingTypes.ShowFormattingKeepTags)
        {
            return Se.Language.Options.Settings.SubtitleGridFormattingShowFormattingKeepTags;
        }
        else
        {
            return Se.Language.Options.Settings.SubtitleGridFormattingNone;
        }
    }

    private static int MapGridFormattingToCode(string translation)
    {
        if (translation == Se.Language.Options.Settings.SubtitleGridFormattingShowFormatting)
        {
            return (int)SubtitleGridFormattingTypes.ShowFormatting;
        }
        else if (translation == Se.Language.Options.Settings.SubtitleGridFormattingShowTags)
        {
            return (int)SubtitleGridFormattingTypes.ShowTags;
        }
        else if (translation == Se.Language.Options.Settings.SubtitleGridFormattingHideTags)
        {
            return (int)SubtitleGridFormattingTypes.HideTags;
        }
        else if (translation == Se.Language.Options.Settings.SubtitleGridFormattingShowFormattingKeepTags)
        {
            return (int)SubtitleGridFormattingTypes.ShowFormattingKeepTags;
        }
        else
        {
            return (int)SubtitleGridFormattingTypes.NoFormatting;
        }
    }

    private static readonly Dictionary<string, string> _keyEnterActionToTextMap = BuildKeyEnterActionToTextMap();

    private static Dictionary<string, string> BuildKeyEnterActionToTextMap() => new Dictionary<string, string>
    {
        { SubtitleEnterKeyActionType.GoToSubtitleAndSetVideoPosition.ToString(), Se.Language.Options.Settings.GridGoToSubtitleAndSetVideoPosition },
        { SubtitleEnterKeyActionType.GoToNextLine.ToString(), Se.Language.Options.Settings.GridGoToNextLine },
    };

    private static Dictionary<string, string> KeyEnterTextToActionMap => ReverseTranslationMap(_keyEnterActionToTextMap);

    private static string MapFromSelectedSubtitleEnterKeyAction(string action)
    {
        if (string.IsNullOrEmpty(action))
        {
            return Se.Language.General.None;
        }

        return _keyEnterActionToTextMap.TryGetValue(action, out var text)
            ? text
            : Se.Language.General.None; ;
    }

    public static string MapToSelectedSubtitleEnterKeyAction(string text)
    {
        // SubtitleEnterKeyActionType has no None member (this was copy/pasted from the
        // single-click mapper above), so falling back to it persisted a token nothing can map
        // back, leaving the dropdown blank. Fall back to the setting's own default instead.
        if (string.IsNullOrEmpty(text))
        {
            return nameof(SubtitleEnterKeyActionType.GoToSubtitleAndSetVideoPosition);
        }

        return KeyEnterTextToActionMap.TryGetValue(text, out var action)
            ? action
            : nameof(SubtitleEnterKeyActionType.GoToSubtitleAndSetVideoPosition);
    }

    private static readonly Dictionary<string, string> _singleClickActionToTextMap = BuildSingleClickActionToTextMap();

    private static Dictionary<string, string> BuildSingleClickActionToTextMap() => new Dictionary<string, string>
    {
        { SubtitleSingleClickActionType.None.ToString(), Se.Language.General.None },
        { SubtitleSingleClickActionType.GoToWaveformOnlyNoVideoPosition.ToString(), Se.Language.Options.Settings.GridGoToSubtitleOnlyWaveformOnly },
        { SubtitleSingleClickActionType.GoToSubtitleAndPause.ToString(), Se.Language.Options.Settings.GridGoToSubtitleAndPause },
        { SubtitleSingleClickActionType.GoToSubtitleAndPlay.ToString(), Se.Language.Options.Settings.GridGoToSubtitleAndPlay },
        { SubtitleSingleClickActionType.GoToSubtitleAndSetVideoPosition.ToString(), Se.Language.Options.Settings.GridGoToSubtitleAndSetVideoPosition },
        { SubtitleSingleClickActionType.GoToSubtitleAndPauseAndFocusTextBox.ToString(), Se.Language.Options.Settings.GridGoToSubtitleAndPauseAndFocusTextBox },
        { SubtitleSingleClickActionType.GoToSubtitleAndPlayAndFocusTextBox.ToString(), Se.Language.Options.Settings.GridGoToSubtitleAndPlayAndFocusTextBox },
        { SubtitleSingleClickActionType.FocusTextBox.ToString(), Se.Language.Options.Settings.GridFocusTextBox },
    };

    private static Dictionary<string, string> SingleClickTextToActionMap => ReverseTranslationMap(_singleClickActionToTextMap);

    private static string MapFromSelectedSubtitleSingleClickAction(string action)
    {
        if (string.IsNullOrEmpty(action))
        {
            return Se.Language.General.None;
        }

        return _singleClickActionToTextMap.TryGetValue(action, out var text)
            ? text
            : Se.Language.General.None; ;
    }

    public static string MapToSelectedSubtitleSingleClickAction(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return SubtitleSingleClickActionType.None.ToString();
        }

        return SingleClickTextToActionMap.TryGetValue(text, out var action)
            ? action
            : SubtitleSingleClickActionType.None.ToString();
    }

    private static readonly Dictionary<string, string> _actionToTextMap = BuildDoubleClickActionToTextMap();

    private static Dictionary<string, string> BuildDoubleClickActionToTextMap() => new Dictionary<string, string>
    {
        { SubtitleDoubleClickActionType.None.ToString(), Se.Language.General.None },
        { SubtitleDoubleClickActionType.GoToSubtitleAndPause.ToString(), Se.Language.Options.Settings.GridGoToSubtitleAndPause },
        { SubtitleDoubleClickActionType.GoToSubtitleAndPlay.ToString(), Se.Language.Options.Settings.GridGoToSubtitleAndPlay },
        { SubtitleDoubleClickActionType.GoToSubtitleOnly.ToString(), Se.Language.Options.Settings.GridGoToSubtitleAndSetVideoPosition },
        { SubtitleDoubleClickActionType.GoToSubtitleAndPauseAndFocusTextBox.ToString(), Se.Language.Options.Settings.GridGoToSubtitleAndPauseAndFocusTextBox },
        { SubtitleDoubleClickActionType.GoToSubtitleAndPlayAndFocusTextBox.ToString(), Se.Language.Options.Settings.GridGoToSubtitleAndPlayAndFocusTextBox },
        { SubtitleDoubleClickActionType.GoToSubtitleAndPlayCurrentAndPause.ToString(), Se.Language.Options.Settings.SubtitleListActionVideoGoToPositionAndPlayCurrentAndPause },
        { SubtitleDoubleClickActionType.GoToSubtitleMinus1SecAndPause.ToString(), Se.Language.Options.Settings.SubtitleListActionVideoGoToPositionMinus1SecAndPause },
        { SubtitleDoubleClickActionType.GoToSubtitleMinusHalfSecAndPause.ToString(), Se.Language.Options.Settings.SubtitleListActionVideoGoToPositionMinusHalfSecAndPause },
        { SubtitleDoubleClickActionType.GoToSubtitleMinus1SecAndPlay.ToString(), Se.Language.Options.Settings.SubtitleListActionVideoGoToPositionMinus1SecAndPlay },
    };

    // Rebuilds the static language-dependent maps in place so callers keep their reference.
    // Call after Se.Language has been swapped (UI language change).
    public static void ReloadLanguageMaps()
    {
        Refill(_waveformSingleClickActionToTextMap, BuildWaveformSingleClickActionToTextMap());
        Refill(_waveformDoubleClickActionToTextMap, BuildWaveformDoubleClickActionToTextMap());
        Refill(_keyEnterActionToTextMap, BuildKeyEnterActionToTextMap());
        Refill(_singleClickActionToTextMap, BuildSingleClickActionToTextMap());
        Refill(_actionToTextMap, BuildDoubleClickActionToTextMap());
    }

    private static void Refill(Dictionary<string, string> target, Dictionary<string, string> source)
    {
        target.Clear();
        foreach (var kv in source)
        {
            target[kv.Key] = kv.Value;
        }
    }

    // Reverse a code->translated-text map into translated-text->code. A plain
    // ToDictionary(x => x.Value, ...) throws ArgumentException when a translation gives two
    // actions the same text (or leaves one empty), which aborts the whole settings save for
    // that language (#12180). Skip empty translations and keep the first code for a duplicate
    // so a bad translation can never block saving.
    private static Dictionary<string, string> ReverseTranslationMap(Dictionary<string, string> codeToText)
    {
        var result = new Dictionary<string, string>();
        foreach (var kv in codeToText)
        {
            if (!string.IsNullOrEmpty(kv.Value) && !result.ContainsKey(kv.Value))
            {
                result[kv.Value] = kv.Key;
            }
        }

        return result;
    }

    private static Dictionary<string, string> TextToActionMap => ReverseTranslationMap(_actionToTextMap);

    private static string MapFromSelectedSubtitleDoubleClickAction(string action)
    {
        if (string.IsNullOrEmpty(action))
        {
            return Se.Language.Options.Settings.GridGoToSubtitleAndPause;
        }

        return _actionToTextMap.TryGetValue(action, out var text)
            ? text
            : Se.Language.Options.Settings.GridGoToSubtitleAndPause;
    }

    public static string MapToSelectedSubtitleDoubleClickAction(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return SubtitleDoubleClickActionType.GoToSubtitleAndPause.ToString();
        }

        return TextToActionMap.TryGetValue(text, out var action)
            ? action
            : SubtitleDoubleClickActionType.GoToSubtitleAndPause.ToString();
    }

    private bool CanClearMenuHistory() =>
        !_clearMenuHistoryOnSave && Se.Settings.General.MenuCommandHistory?.Count > 0;

    [RelayCommand(CanExecute = nameof(CanClearMenuHistory))]
    private void ClearMenuHistory()
    {
        // Stage this alongside the switch so Cancel leaves the history untouched.
        _clearMenuHistoryOnSave = true;
        ClearMenuHistoryCommand.NotifyCanExecuteChanged();
    }

    private void SaveSettings()
    {
        // The profiles below are rebuilt from _profilesForEdit, so make sure the selected
        // profile holds the rule values that are about to become the active ones.
        RuleValueChanged();

        var general = Se.Settings.General;
        var appearance = Se.Settings.Appearance;
        var video = Se.Settings.Video;

        general.SubtitleLineMaximumLength = SingleLineMaxLength ?? general.SubtitleLineMaximumLength;
        general.SubtitleOptimalCharactersPerSeconds = OptimalCharsPerSec ?? general.SubtitleOptimalCharactersPerSeconds;
        general.SubtitleMaximumCharactersPerSeconds = MaxCharsPerSec ?? general.SubtitleMaximumCharactersPerSeconds;
        general.SubtitleMaximumWordsPerMinute = MaxWordsPerMin ?? general.SubtitleMaximumWordsPerMinute;
        general.SubtitleMinimumDisplayMilliseconds = MinDurationMs ?? general.SubtitleMinimumDisplayMilliseconds;
        general.SubtitleMaximumDisplayMilliseconds = MaxDurationMs ?? general.SubtitleMaximumDisplayMilliseconds;
        general.MinimumBetweenLines.Milliseconds = MinGapMs ?? general.MinimumBetweenLines.Milliseconds;
        general.MinimumBetweenLines.Frames = MinGapFrames ?? general.MinimumBetweenLines.Frames;
        general.MaxNumberOfLines = MaxLines ?? general.MaxNumberOfLines;
        general.UnbreakLinesShorterThan = UnbreakLinesShorterThan ?? general.UnbreakLinesShorterThan;
        Se.Settings.Tools.AutoBreakLineEndingEarly = AutoBreakLineEndingEarly;
        Se.Settings.Tools.AutoBreakCommaBreakEarly = AutoBreakCommaBreakEarly;
        Se.Settings.Tools.AutoBreakDashEarly = AutoBreakDashEarly;
        Se.Settings.Tools.AutoBreakUsePixelWidth = AutoBreakUsePixelWidth;
        Se.Settings.Tools.AutoBreakPreferBottomHeavy = AutoBreakPreferBottomHeavy;
        Se.Settings.Tools.AutoBreakPreferBottomPercent = AutoBreakPreferBottomPercent;
        Se.Settings.Tools.UseNoLineBreakAfter = UseNoLineBreakAfter;
        Se.Settings.AutoTranslate.ShowPostProcessDictionary = ShowPostProcessDictionary;
        general.DialogStyle = DialogStyle.Code;
        general.ContinuationStyle = ContinuationStyle.Code;
        general.CpsLineLengthStrategy = CpsLineLengthStrategy.Code;
        general.CpsLineLengthIgnoreTagsRegex = CpsLineLengthIgnoreTagsRegex?.Trim() ?? string.Empty;

        general.UseFrameMode = UseFrameMode;
        general.UseFrameNumbersPersisted = SelectedTimeCodeMode.Mode == TimeCodeMode.FrameNumbers;
        general.FrameModeSnapToVideoFrames = FrameModeSnapToVideoFrames;
        general.SubtitleTextBoxLimitNewLines = TextBoxLimitNewLines;
        general.SubtitleTextBoxAutoWrapWhileTyping = TextBoxAutoWrapWhileTyping;
        general.AllowCtrlShiftToChangeTextDirection = AllowCtrlShiftToChangeTextDirection;
        general.NewEmptyDefaultMs = NewEmptyDefaultMs ?? general.NewEmptyDefaultMs;
        general.TimeCodeUpDownStepMs = TimeCodeUpDownStepMs ?? general.TimeCodeUpDownStepMs;
        general.MoveSelectedLinesStepMs = MoveSelectedLinesStepMs ?? general.MoveSelectedLinesStepMs;
        general.MoveStartEndStepMs = MoveStartEndStepMs ?? general.MoveStartEndStepMs;
        general.MoveLinesShortenNeighbor = MoveLinesShortenNeighbor;
        general.PromptBeforeDelete = PromptBeforeDelete;
        general.LockTimeCodes = LockTimeCodes;
        general.RememberPositionAndSize = RememberPositionAndSize;
        general.TitleBarFullFileName = TitleBarFullFileName;
        Se.Settings.File.ShowRecentFiles = ShowRecentFiles;
        if (!ShowRecentFiles)
        {
            // Turning recent files off means "do not remember what I opened" - drop what is
            // already stored too, not just stop adding to it.
            Se.Settings.File.RecentFiles = new List<RecentFile>();
            Se.Settings.Video.RecentFiles = new List<string>();
        }

        Se.Settings.File.OpenLastFileOnStart = OpenLastFileOnStart;
        Se.Settings.Tools.RememberFindHistory = RememberFindHistory;
        general.AutoSave = AutoSave;
        general.CheckSubtitleFileChangedOutside = CheckSubtitleFileChangedOutside;
        general.ConfirmOverwriteSubtitleFileChangedOutside = ConfirmOverwriteSubtitleFileChangedOutside;
        general.AutoBackupOn = AutoBackupOn;
        general.AutoBackupIntervalMinutes = AutoBackupIntervalMinutes ?? general.AutoBackupIntervalMinutes;
        general.AutoBackupDeleteAfterDays = AutoBackupDeleteAfterDays ?? general.AutoBackupDeleteAfterDays;
        general.SettingsBackupOn = SettingsBackupOn;
        general.SettingsBackupIntervalDays = SettingsBackupIntervalDays ?? general.SettingsBackupIntervalDays;
        general.SettingsBackupMaxCount = SettingsBackupMaxCount ?? general.SettingsBackupMaxCount;
        general.DefaultEncoding = DefaultEncoding?.DisplayName ?? Encodings.First().DisplayName;
        general.SubtitleEnterKeyAction = MapToSelectedSubtitleEnterKeyAction(SelectedSubtitleEnterKeyActionType);
        general.SubtitleSingleClickAction = MapToSelectedSubtitleSingleClickAction(SelectedSubtitleSingleClickActionType);
        general.SubtitleDoubleClickAction = MapToSelectedSubtitleDoubleClickAction(SelectedSubtitleDoubleClickActionType);
        general.SubtitleGridCenterSelectedRow = SubtitleGridCenterSelectedRow;
        general.SubtitleGridCenterSelectedRowPositionPercent = Math.Clamp(SubtitleGridCenterSelectedRowPositionPercent ?? 50, 0, 100);
        general.CopyTextBlankLineBetweenSubtitles = CopyTextBlankLineBetweenSubtitles;
        general.SaveAsBehavior = MapToSaveAsBehavior(SelectedSaveAsBehaviorType);
        general.FileChangedOutsideAction = SelectedFileChangedOutsideAction.Action.ToString();
        general.SaveAsAppendLanguageCode = MapToSaveAsAppendLanguageCode(SelectedSaveAsAppendLanguageCode);
        general.DefaultSaveLocation = MapToDefaultSaveLocation(SelectedDefaultSaveLocationType);
        general.DefaultSaveLocationCustomFolder = DefaultSaveLocationCustomFolder;
        general.AutoConvertToUtf8 = SelectedTargetEncoding != TargetEncodingOptions[0];
        general.AutoConvertToUtf8WithoutBom = SelectedTargetEncoding == TextEncoding.Utf8WithoutBom;
        general.ForceCrLfOnSave = ForceCrLfOnSave;
        general.LinuxClipboardUseExternalTool = LinuxClipboardUseExternalTool;
        general.ShowFormatLimitWarning = ShowFormatLimitWarning;
        general.ShowEncodingWarning = ShowEncodingWarning;
        general.AutoTrimWhiteSpace = AutoTrimWhiteSpace;
        general.RemoveBlankLinesWhenOpening = RemoveBlankLinesWhenOpening;

        general.DefaultSubtitleFormat = SelectedDefaultSubtitleFormat;
        general.DefaultSaveAsFormat = SelectedSaveSubtitleFormat;

        Se.Settings.Formats.NVivoExportTenths = NVivoExportTenths;
        Se.Settings.Formats.WebVttUseXTimestampMap = WebVttUseXTimestampMap;
        Se.Settings.Assa.AutoSetResolution = AssaAutoSetResolution;
        Se.Settings.Assa.AutoSetResolutionPrompt = AssaAutoSetResolutionPrompt;

        var sbFavorites = new StringBuilder();
        foreach (var format in FavoriteSubtitleFormats)
        {
            sbFavorites.Append(format + ";");
        }
        general.FavoriteSubtitleFormats = sbFavorites.ToString().TrimEnd(';');

        general.FavoriteLanguages = string.Join(";", FavoriteLanguages.Select(l => l.Code));

        Se.Settings.Tools.AllowSingleLetterShortcutsInTextbox = AllowSingleLetterShortcutsInTextbox;
        Se.Settings.Tools.AllowTextNavigationShortcutsInTextbox = AllowTextNavigationShortcutsInTextbox;
        Se.Settings.Tools.SpellCheckEnglishTreatInApostropheAsIng = SpellCheckEnglishTreatInApostropheAsIng;
        Se.Settings.Tools.GoToLineNumberAlsoSetVideoPosition = GoToLineNumberAlsoSetVideoPosition;
        Se.Settings.Synchronization.AdjustAllTimesRememberLineSelectionChoice = AdjustAllTimesRememberLineSelectionChoice;
        Se.Settings.Tools.MergeKeepEndTime = MergeKeepEndTime;
        Se.Settings.Tools.MergeKeepEndTimeOnlyAssa = MergeKeepEndTimeOnlyAssa;
        Se.Settings.Tools.MergeAutoBreak = MergeAutoBreak;
        Se.Settings.Tools.SplitOddLinesAction = MapFromSplitOddActionTranslationToCode(SelectedSplitOddNumberOfLinesAction);
        Se.Settings.Tools.SplitAtVideoAndTextBoxPositionAllowEmptySecond = SplitAtVideoAndTextBoxPositionAllowEmptySecond;
        var splitBehaviorIndex = SplitBehaviors.IndexOf(SelectedSplitBehavior);
        Se.Settings.Tools.SplitBehavior = ((SplitBehaviorType)Math.Max(0, splitBehaviorIndex)).ToString();
        Se.Settings.SpellCheck.SpellCheckProvider = MapFromUISpellCheckEngineToCode(SelectedSpellCheckEngine);
        Se.Settings.Ocr.UseWordSplitList = OcrUseWordSplitList;
        Se.Settings.Tools.SpellCheckRememberUseAlwaysList = SpellCheckRememberUseAlwaysList;
        Se.Settings.Tools.FixShortDisplayTimesAllowMoveStartTime = FixShortDisplayTimesAllowMoveStartTime;
        Se.Settings.Ocr.DoTryToGuessUnknownWords = OcrGuessUnknownWords;
        Se.Settings.Tools.SpeechToTextSelectedLinesPromptFirstTimeOnly = SpeechToTextSelectedLinesPromptFistTimeOnly;
        Se.Settings.Tools.MultipleReplaceShowDotDotDotButtons = MultipleReplaceShowDotDotDotButtons;
        Se.Settings.Tools.GridFocusTextboxAfterInsertNew = GridFocusTextboxAfterInsertNew;
        Se.Settings.Tools.UndoRedoGoToChangedLine = UndoRedoGoToChangedLine;
        Se.Settings.Tools.TextToSpeechPromptMergeContinuationLines = TextToSpeechPromptMergeContinuationLines;
        Se.Settings.Tools.TextToSpeechPromptSkipNoiseLines = TextToSpeechPromptSkipNoiseLines;
        Se.Settings.Tools.TextToSpeechPromptDetectSpeakers = TextToSpeechPromptDetectSpeakers;
        Se.Settings.Tools.FixCommonErrors.SkipStep1 = FixCommonErrorsSkipStep1;
        Se.Settings.Tools.WriteToolsLog = WriteToolsLog;
        Se.Settings.Tools.OpenAiCompatibleSttAutoTranscribeOnAudioSelection = OpenAiCompatibleSttAutoTranscribeOnAudioSelection;
        Se.Settings.Tools.MusicSymbol = MusicSymbol;
        Se.Settings.Tools.MusicSymbolReplace = MusicSymbolReplace;

        appearance.Theme = MapThemeFromTranslation(SelectedTheme);
        appearance.IconTheme = SelectedIconTheme;
        appearance.MatchIconColorToTheme = MatchIconColorToTheme;
        appearance.AnimateEmptyVideoBackdrop = AnimateEmptyVideoBackdrop;
        appearance.HighlightFrequentMenuCommands = HighlightFrequentMenuCommands;
        if (_clearMenuHistoryOnSave)
        {
            Se.Settings.General.MenuCommandHistory?.Clear();
            _clearMenuHistoryOnSave = false;
        }

        appearance.LayoutScale = LayoutScale / 100.0;
        appearance.FontScale = UiTheme.FontScaleFromSize(UiFontSize, appearance.FontScale);
        appearance.TextSelectionOpacity = Math.Clamp(TextSelectionOpacity, UiTheme.MinTextSelectionOpacity, 100);
        if (OperatingSystem.IsMacOS())
        {
            appearance.FontName = SelectedFontName == "System Font"
                ? ".AppleSystemUIFont"
                : SelectedFontName;
        }
        else
        {
            appearance.FontName = SelectedFontName == "Default"
                ? new Label().FontFamily.Name
                : SelectedFontName;
        }
        foreach (var item in ToolbarItems)
        {
            item.Save(appearance);
        }

        foreach (var item in PluginToolbarItems)
        {
            item.Save(Se.Settings.Plugins);
        }
        appearance.ShowPluginsMenu = ShowPluginsMenu;
        appearance.SubtitleGridFontSize = SubtitleGridFontSize;
        appearance.SubtitleGridTextSingleLine = SubtitleGridTextSingleLine;
        appearance.SubtitleGridTextSingleLineSeparator = SubtitleGridTextSingleLineSeparator;
        appearance.SubtitleGridFormattingType = MapGridFormattingToCode(SubtitleGridFormatting);
        appearance.SubtitleGridLiveSpellCheck = SubtitleGridLiveSpellCheck;
        appearance.SubtitleGridFormattingIgnoreFontSize = SubtitleGridFormattingIgnoreFontSize;
        appearance.SubtitleGridCenterText = SubtitleGridCenterText;
        appearance.SubtitleTextBoxAndGridFontName = string.IsNullOrEmpty(SubtitleTextBoxAndGridFontName) ? new Label().FontFamily.Name : SubtitleTextBoxAndGridFontName;
        appearance.SubtitleTextBoxFontSize = TextBoxFontSize;
        appearance.SubtitleTextBoxFontBold = TextBoxFontBold;
        appearance.SubtitleTextBoxColorTags = TextBoxColorTags;
        appearance.ShowUnicodeControlCharacters = ShowUnicodeControlCharacters;
        appearance.SubtitleTextBoxLiveSpellCheck = TextBoxLiveSpellCheck;
        appearance.SubtitleTextBoxCenterText = TextBoxCenterText;
        appearance.TextBoxShowButtonAutoBreak = TextBoxButtonShowAutoBreak;
        appearance.TextBoxShowButtonUnbreak = TextBoxButtonShowUnbreak;
        appearance.TextBoxShowButtonItalic = TextBoxButtonShowItalic;
        appearance.TextBoxShowButtonBold = TextBoxButtonShowBold;
        appearance.TextBoxShowButtonAlignment = TextBoxButtonShowAlignment;
        appearance.TextBoxShowButtonUnderline = TextBoxButtonShowUnderline;
        appearance.TextBoxShowButtonSplit = TextBoxButtonShowSplit;
        appearance.TextBoxShowButtonColor = TextBoxButtonShowColor;
        appearance.TextBoxShowButtonFont = TextBoxButtonShowFont;
        appearance.TextBoxShowButtonRemoveFormatting = TextBoxButtonShowRemoveFormatting;
        appearance.TextBoxShowButtonAiAssistant = TextBoxButtonShowAiAssistant;
        appearance.TextBoxShowButtonRecordSpeech = TextBoxButtonShowRecordSpeech;
        appearance.TextBoxUnicodeButtons = [.. TextBoxUnicodeButtons];
        appearance.ShowHints = ShowButtonHints;
        appearance.DarkModeBackgroundColor = DarkModeBackgroundColor.FromColorToHex();
        appearance.DarkModeForegroundColor = DarkModeForegroundColor.FromColorToHex();
        appearance.UseFocusedButtonBackgroundColor = UseFocusedButtonBackgroundColor;
        appearance.FocusedButtonBackgroundColor = FocusedButtonBackgroundColor.FromColorToHex();
        appearance.UseCustomAccentColor = UseCustomAccentColor;
        appearance.AccentColor = AccentColor.FromColorToHex(includeAlpha: false);
        appearance.BookmarkColor = BookmarkColor.FromColorToHex();
        appearance.BookmarkColor2 = BookmarkColor2.FromColorToHex();
        appearance.BookmarkColor3 = BookmarkColor3.FromColorToHex();
        appearance.BookmarkColor4 = BookmarkColor4.FromColorToHex();
        appearance.BookmarkColor5 = BookmarkColor5.FromColorToHex();
        appearance.BookmarkColor6 = BookmarkColor6.FromColorToHex();
        appearance.SpellCheckHighlightColor = SpellCheckHighlightColor.FromColorToHex();
        appearance.GridAlternatingRowColor = GridAlternatingRowColor.FromColorToHex();
        appearance.GridAlternatingRowColorDark = GridAlternatingRowColorDark.FromColorToHex();
        appearance.ShowUpDownStartTime = ShowUpDownStartTime;
        appearance.ShowTimeCodeModeInStatusBar = ShowTimeCodeModeInStatusBar;
        appearance.ShowVideoOffsetInStatusBar = ShowVideoOffsetInStatusBar;
        appearance.ShowUpDownEndTime = ShowUpDownEndTime;
        appearance.ShowUpDownDuration = ShowUpDownDuration;
        appearance.ShowUpDownLabels = ShowUpDownLabels;
        appearance.GridCompactMode = GridCompactMode;
        appearance.ShowErrorsAndBookmarksPanel = ShowErrorsAndBookmarksPanel;
        appearance.GridAlternatingRows = GridAlternatingRows;
        appearance.GridLinesAppearance = SelectedGridLinesVisibility.Type.ToString();
        appearance.WindowsRenderingMode = SelectedWindowsRenderingMode.Mode.ToString();
        appearance.SubtitleGridTextDisplay = SelectedSubtitleGridTextDisplayMode.Mode.ToString();
        appearance.SubtitleEditBoxPosition = SelectedSubtitleEditBoxPosition.Position.ToString();
        appearance.ShowLayer = ShowAssaLayer;
        appearance.ShowActor = ShowActorBox;
        appearance.ShowHorizontalLineAboveToolbar = ShowHorizontalLineAboveToolbar;

        Se.Settings.Waveform.DrawGridLines = WaveformDrawGridLines;
        Se.Settings.Waveform.UseSkiaRenderer = WaveformUseSkiaRenderer;
        Se.Settings.Waveform.WaveformShowNumberAndDuration = WaveformShowNumberAndDuration;
        Se.Settings.Waveform.WaveformShowCps = WaveformShowCps;
        Se.Settings.Waveform.WaveformShowBookmarks = WaveformShowBookmarks;
        Se.Settings.Waveform.FocusOnMouseOver = WaveformFocusOnMouseOver;
        Se.Settings.Waveform.CenterVideoPosition = WaveformCenterVideoPosition;
        Se.Settings.Waveform.CenterVideoPositionAlsoWhenPaused = WaveformCenterVideoPositionAlsoWhenPaused;
        Se.Settings.Waveform.SelectCurrentSubtitleWhilePaused = WaveformSelectCurrentSubtitleWhilePaused;
        Se.Settings.Waveform.RememberZoom = WaveformRememberZoom;
        Se.Settings.Waveform.FocusTextBoxAfterInsertNew = WaveformFocusTextboxAfterInsertNew;

        var waveformDrawStyleIndex = WaveformDrawStyles.IndexOf(SelectedWaveformDrawStyle);
        if (waveformDrawStyleIndex >= 0)
        {
            Se.Settings.Waveform.WaveformDrawStyle = Enum.GetValues<WaveformDrawStyle>()[waveformDrawStyleIndex].ToString();
        }

        Se.Settings.Waveform.GenerateSpectrogram = WaveformGenerateSpectrogram;
        Se.Settings.Waveform.WaveformAutoGenerate = WaveformAutoGenerate;
        var spectrogramStyleIndex = WaveformSpectrogramStyles.IndexOf(SelectedWaveformSpectrogramStyle);
        if (spectrogramStyleIndex >= 0)
        {
            Se.Settings.Waveform.SpectrogramStyle = Enum.GetValues<SeSpectrogramStyle>()[spectrogramStyleIndex].ToString();
        }

        Se.Settings.Waveform.SpectrogramCombinedWaveformHeight = WaveformSpectrogramCombinedWaveformHeight;

        Se.Settings.Waveform.ShowToolbar = WaveformShowToolbar;
        Se.Settings.Waveform.ShowOriginalSubtitle = WaveformShowOriginalSubtitle;
        Se.Settings.Waveform.ShowTimelineTracks = WaveformShowTimelineTracks;
        Se.Settings.Waveform.TimelineShowThumbnails = WaveformTimelineShowThumbnails;
        Se.Settings.Waveform.TimelineThumbnailHeight = WaveformTimelineThumbnailHeight;
        Se.Settings.Waveform.ToolbarItems = _waveformToolbarItems;

        Se.Settings.Waveform.WaveformTextFontSize = WaveformTextFontSize;
        Se.Settings.Waveform.WaveformTextFontBold = WaveformTextFontBold;
        Se.Settings.Waveform.WaveformTextColor = WaveformTextColor.FromColorToHex();
        // Same as the text color = keep following it (and the UI theme's waveform text color).
        Se.Settings.Waveform.WaveformOriginalTextColor = WaveformOriginalTextColor == WaveformTextColor
            ? string.Empty
            : WaveformOriginalTextColor.FromColorToHex();
        Se.Settings.Waveform.WaveformColor = WaveformColor.FromColorToHex();
        Se.Settings.Waveform.WaveformBackgroundColor = WaveformBackgroundColor.FromColorToHex();
        Se.Settings.Waveform.ParagraphBackground = WaveformParagraphBackgroundColor.FromColorToHex();
        // Same as the paragraph color = keep following it (and the UI theme's palette).
        Se.Settings.Waveform.TimelineTrackBarColor = TimelineTrackBarColor == WaveformParagraphBackgroundColor
            ? string.Empty
            : TimelineTrackBarColor.FromColorToHex();
        Se.Settings.Waveform.TimelineTrackFontSize = TimelineTrackFontSize;
        Se.Settings.Waveform.ParagraphSelectedBackground = WaveformParagraphSelectedBackgroundColor.FromColorToHex();
        Se.Settings.Waveform.WaveformSelectedColor = WaveformSelectedColor.FromColorToHex();
        Se.Settings.Waveform.WaveformCursorColor = WaveformCursorColor.FromColorToHex();
        Se.Settings.Waveform.WaveformShotChangeColor = WaveformShotChangeColor.FromColorToHex();
        Se.Settings.Waveform.WaveformGridColor = WaveformGridColor.FromColorToHex();
        Se.Settings.Waveform.WaveformParagraphLeftColor = WaveformParagraphLeftColor.FromColorToHex();
        Se.Settings.Waveform.WaveformParagraphRightColor = WaveformParagraphRightColor.FromColorToHex();
        Se.Settings.Waveform.WaveformFancyHighColor = WaveformFancyHighColor.FromColorToHex();
        Se.Settings.Waveform.InvertMouseWheel = WaveformInvertMouseWheel;
        Se.Settings.Waveform.MouseWheelSetsVideoPosition = WaveformMouseWheelSetsVideoPosition;
        Se.Settings.Waveform.MouseWheelVideoPositionStepMs = ParseMouseWheelStep(SelectedWaveformMouseWheelVideoPositionStep);
        Se.Settings.Waveform.SnapToShotChanges = WaveformSnapToShotChanges;
        Se.Settings.Waveform.SnapToFrames = WaveformSnapToFrames;
        Se.Settings.Waveform.SnapToShotChangesPixels = WaveformSnapToShotChangesPixels;
        Se.Settings.Waveform.SnapToShotChangeStartMaxSeconds = (double)WaveformSnapToShotChangeStartMaxSeconds;
        Se.Settings.Waveform.SnapToShotChangeEndMaxSeconds = (double)WaveformSnapToShotChangeEndMaxSeconds;
        Se.Settings.Waveform.SnapToShotChangeSameShotEndMaxSeconds = (double)WaveformSnapToShotChangeSameShotEndMaxSeconds;
        Se.Settings.Waveform.GuessStartOffsetMs = WaveformGuessStartOffsetMs;
        Se.Settings.Waveform.GuessEndOffsetMs = WaveformGuessEndOffsetMs;
        Se.Settings.Waveform.ShotChangesAutoGenerate = WaveformShotChangesAutoGenerate;
        Se.Settings.Waveform.AllowOverlap = WaveformAllowOverlap;
        Se.Settings.Waveform.SetVideoPositionOnMoveStartEnd = WaveformSetVideoPositionOnMoveStartEnd;

        Se.Settings.Waveform.SingleClickAction = MapWaveformSingleClickFromTranslation(SelectedWaveformSingleClickActionType);
        Se.Settings.Waveform.JumpPosition = (WaveformJumpPosition)WaveformJumpPositionIndex;
        Se.Settings.Waveform.JumpOffsetPercent = WaveformJumpOffsetPercent;
        Se.Settings.Waveform.DoubleClickAction = MapWaveformDoubleClickFromTranslation(SelectedWaveformDoubleClickActionType);

        Se.Settings.Waveform.ExtractAudioFormat = ExtractAudioLabelToFormat(SelectedWaveformExtractAudioFormat);
        Se.Settings.Waveform.ExtractAudioSampleRate =
            int.TryParse(SelectedWaveformExtractAudioSampleRate, NumberStyles.Integer, CultureInfo.InvariantCulture, out var extractRate)
                ? extractRate
                : 0; // "Original" (non-numeric) keeps the source sample rate
        Se.Settings.Waveform.ExtractAudioBitRate = SelectedWaveformExtractAudioBitRate;
        Se.Settings.General.FfmpegUseCenterChannelOnly = FfmpegUseCenterChannelOnly;

        Se.Settings.Waveform.RightClickSelectsSubtitle = WaveformRightClickSelectsSubtitle;

        general.ColorDurationTooLong = ColorDurationTooLong;
        general.ColorDurationTooShort = ColorDurationTooShort;
        general.ColorTextTooLong = ColorTextTooLong;
        general.ColorTextTooWide = ColorTextTooWide;
        general.ColorTextTooWidePixels = ColorTextTooWidePixels;
        general.ColorTextTooWideFontName = ColorTextTooWideFontName;
        general.ColorTextTooWideFontSize = ColorTextTooWideFontSize;
        general.ColorTextTooManyLines = ColorTextTooManyLines;
        general.ColorCharactersPerSecond = ColorCharactersPerSecond;
        general.ColorWordsPerMinute = ColorWordsPerMinute;
        general.ColorTimeCodeOverlap = ColorOverlap;
        general.ColorGapTooShort = ColorGapTooShort;
        general.ColorGapInRange = ColorGapInRange;
        general.ColorTextAsterisk = ColorTextAsterisk;
        general.ShowErrorDetailsOnHover = ShowErrorDetailsOnHover;
        general.GapRangeMin.Milliseconds = GapRangeMinMs ?? general.GapRangeMin.Milliseconds;
        general.GapRangeMax.Milliseconds = GapRangeMaxMs ?? general.GapRangeMax.Milliseconds;
        general.GapRangeMin.Frames = GapRangeMinFrames ?? general.GapRangeMin.Frames;
        general.GapRangeMax.Frames = GapRangeMaxFrames ?? general.GapRangeMax.Frames;
        general.ErrorColor = ErrorColor.FromColorToHex();
        general.ColorCustomErrorRules = ColorCustomErrorRules;
        general.CustomErrorRules = _customErrorRules.Select(CopyCustomErrorRule).ToList();

        general.CustomContinuationStyle = new CustomContinuationStyle(_editCustomContinuationStyle);

        // Applying unrelated settings should preserve the X11 player choice across sessions.
        if (!Program.IsWayland || SelectedVideoPlayer.Code != InitVideoPlayer.ResolvePlayerName(video.VideoPlayer, true))
        {
            video.VideoPlayer = SelectedVideoPlayer.Code;
        }

        video.ControlsItems = _videoControlsItems.Select(p => new SeVideoControlsItem(p)).ToList();
        video.ShowFrameRateAfterVideoFileName = ShowFrameRateAfterVideoFileName;
        video.ShowResolutionAfterVideoFileName = ShowResolutionAfterVideoFileName;
        video.FullscreenHideControls = FullscreenHideControls;
        video.AutoOpen = AutoOpenVideoFile;
        video.AutoDetectSmpteTiming = AutoDetectSmpteTiming;
        video.SecondarySubtitleShowDialog = ShowSecondarySubtitleDialog;
        video.SecondarySubtitleRememberFile = RememberSecondarySubtitleFile;

        video.MpvPreviewFontName = MpvPreviewFontName;
        video.PreviewActorName = (ActorNamePosition)PreviewActorNameIndex;
        video.PreviewActorNameSize = PreviewActorNameSize;
        video.PreviewActorColors = (ActorColorMode)PreviewActorColorsIndex;
        video.MpvPreviewFontSize = MpvPreviewFontSize;
        video.MpvPreviewFontBold = MpvPreviewFontBold;
        video.MpvPreviewMarginVertical = MpvPreviewMarginVertical;
        video.MpvPreviewMarginHorizontal = MpvPreviewMarginHorizontal;
        video.MpvPreviewUsePositionFromFile = MpvPreviewUsePositionFromFile;
        video.MpvPreviewMarginIsPartOfSubtitleArea = MpvPreviewMarginIsPartOfSubtitleArea;
        video.MpvPreviewOutlineWidth = MpvPreviewOutlineWidth;
        video.MpvPreviewAlignment = MpvPreviewSelectedFontAlignment.Code;
        video.MpvPreviewJustify = (MpvPreviewSelectedJustify ?? MpvPreviewJustifyItems[0]).Code;
        video.MpvDeinterlace = (MpvSelectedDeinterlace ?? MpvDeinterlaceItems.First(p => p.Code == "auto")).Code;
        video.MpvPreviewShadowWidth = MpvPreviewShadowWidth;
        video.MpvPreviewColorPrimary = MpvPreviewColorPrimary.FromColorToHex();
        video.MpvPreviewColorOutline = MpvPreviewColorOutline.FromColorToHex();
        video.MpvPreviewColorShadow = MpvPreviewColorShadow.FromColorToHex();
        video.MpvPreviewBorderType = (int)(MpvPreviewSelectedBorderType?.Style ?? BorderStyleType.Outline);

        general.FfmpegPath = FfmpegPath;
        general.LibMpvPath = LibMpvPath;
        general.ProxyAddress = ProxyAddress;
        general.ProxyUserName = ProxyUserName;
        general.ProxyPassword = ProxyPassword;
        general.ProxyDomain = ProxyDomain;
        general.ProxyUseDefaultCredentials = ProxyUseDefaultCredentials;
        general.ProxyBypassList = ProxyBypassList;
        general.CheckForUpdatesOnStartup = CheckForUpdatesOnStartup;
        if (SelectedUpdateChannel != _loadedUpdateChannel)
        {
            // Only an actual change is stored, so an untouched dropdown keeps the
            // "auto" default (beta users follow betas, stable users stable only).
            general.CheckForUpdatesChannel = UpdateCheckService.ChannelFromDisplayName(SelectedUpdateChannel);
        }

        general.CurrentProfile = SelectedProfile;
        general.Profiles.Clear();
        foreach (var profile in _profilesForEdit)
        {
            general.Profiles.Add(profile.ToRulesProfile(general));
        }

        Se.SaveSettings();
    }

    private string MapFromUISpellCheckEngineToCode(string spellCheckEngine)
    {
        if (spellCheckEngine == Se.Language.Options.Settings.SpellCheckEngineHunSpelll)
        {
            return SeSpellCheck.SpellCheckHunspell;
        }

        if (spellCheckEngine == Se.Language.Options.Settings.SpellCheckEngineMsWord)
        {
            return SeSpellCheck.SpellCheckMsWord;
        }

        return SeSpellCheck.SpellCheckHunspell;
    }

    private static string MapWaveformSingleClickFromTranslation(string selectedWaveformSingleClickActionType)
    {
        if (string.IsNullOrEmpty(selectedWaveformSingleClickActionType))
        {
            return WaveformSingleClickActionType.SetVideoPositionAndPauseAndSelectSubtitle.ToString();
        }

        return WaveformSingleClickTextToActionMap.TryGetValue(selectedWaveformSingleClickActionType, out var action)
            ? action
            : WaveformSingleClickActionType.SetVideoPositionAndPauseAndSelectSubtitle.ToString();
    }

    private static string MapWaveformDoubleClickFromTranslation(string selectedWaveformDoubleClickActionType)
    {
        if (string.IsNullOrEmpty(selectedWaveformDoubleClickActionType))
        {
            return WaveformDoubleClickActionType.None.ToString();
        }

        return WaveformDoubleClickTextToActionMap.TryGetValue(selectedWaveformDoubleClickActionType, out var action)
            ? action
            : WaveformDoubleClickActionType.None.ToString();
    }

    private string MapFromSplitOddActionTranslationToCode(string translation)
    {
        if (translation == Se.Language.Options.Settings.SplitOddLineActionWeightTop)
        {
            return nameof(SplitOddLinesActionType.WeightTop);
        }

        if (translation == Se.Language.Options.Settings.SplitOddLineActionWeightBottom)
        {
            return nameof(SplitOddLinesActionType.WeightBottom);
        }

        return nameof(SplitOddLinesActionType.Smart);
    }

    private static string MapToSaveAsBehavior(string selectedSaveAsBehaviorType)
    {
        if (selectedSaveAsBehaviorType == Se.Language.Options.Settings.SaveAsBehaviorUseSubtitleVideoFilename)
        {
            return nameof(SaveAsBehaviourType.UseSubtitleFileNameThenVideoFileName);
        }

        if (selectedSaveAsBehaviorType == Se.Language.Options.Settings.SaveAsBehaviorUseVideoSubtitleFilename)
        {
            return nameof(SaveAsBehaviourType.UseVideoFileNameThenSubtitleFileName);
        }

        if (selectedSaveAsBehaviorType == Se.Language.Options.Settings.SaveAsBehaviorUseVideoFileName)
        {
            return nameof(SaveAsBehaviourType.UseVideoFileName);
        }

        if (selectedSaveAsBehaviorType == Se.Language.Options.Settings.SaveAsBehaviorUseSubtitleFileName)
        {
            return nameof(SaveAsBehaviourType.UseSubtitleFileName);
        }

        return nameof(SaveAsBehaviourType.New);
    }

    private static string MapToSaveAsAppendLanguageCode(string selectedSaveAsAppendLanguageCode)
    {
        if (selectedSaveAsAppendLanguageCode == Se.Language.Options.Settings.SaveAsAppendLanguageCodeTwoLetter)
        {
            return nameof(SaveAsLanguageAppendType.TwoLetterLanguageCode);
        }

        if (selectedSaveAsAppendLanguageCode == Se.Language.General.ThreeLetterLanguageCode)
        {
            return nameof(SaveAsLanguageAppendType.ThreeLEtterLanguageCode);
        }

        if (selectedSaveAsAppendLanguageCode == Se.Language.General.ThreeLetterLanguageCodeBibliographic)
        {
            return nameof(SaveAsLanguageAppendType.ThreeLetterLanguageCodeBibliographic);
        }

        if (selectedSaveAsAppendLanguageCode == Se.Language.Options.Settings.SaveAsAppendLanguageCodeLanguageName)
        {
            return nameof(SaveAsLanguageAppendType.FullLanguageName);
        }

        return nameof(SaveAsLanguageAppendType.None);
    }

    private void SetFfmpegStatus()
    {
        if (!string.IsNullOrEmpty(FfmpegPath) && File.Exists(FfmpegPath))
        {
            FfmpegStatus = Se.Language.General.Installed;
        }
        else if (File.Exists(DownloadFfmpegViewModel.GetFfmpegFileName()))
        {
            FfmpegStatus = Se.Language.General.Installed;
        }
        else
        {
            if (FfmpegHelper.IsFfmpegInstalled())
            {
                FfmpegStatus = string.Empty;
            }
            else
            {
                FfmpegStatus = Se.Language.General.NotInstalled;
            }
        }
    }

    private void SetLibMpvStatus()
    {
        var request = ++_libMpvStatusRequest;
        LibMpvButtonText = Se.Language.General.Download;
        var path = ResolveLibMpvPath(DownloadLibMpvViewModel.GetLibMpvFileName(), LibMpvPath,
            Path.Combine(AppContext.BaseDirectory, "libmpv-2.dll"));

        if (path == null)
        {
            LibMpvStatus = Se.Language.General.NotInstalled;
            return;
        }

        LibMpvPath = path;
        LibMpvStatus = Se.Language.General.Installed;
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        if (File.Exists(DownloadLibMpvViewModel.GetFallbackLibMpvFileName(false)))
        {
            LibMpvStatus = Se.Language.General.RequiresRestart;
            return;
        }

        _ = CheckLibMpvUpdateAsync(path, request);
    }

    internal static string? ResolveLibMpvPath(string dataPath, string savedPath, string bundledPath)
    {
        // The player tries the data folder first. The saved path can still point at
        // the bundled DLL after downloading an update and cancelling Settings.
        return new[] { dataPath, savedPath, bundledPath }.FirstOrDefault(File.Exists);
    }

    private async Task CheckLibMpvUpdateAsync(string path, int request)
    {
        try
        {
            var hash = await Sha256Util.ComputeSha256Async(path);
            if (request == _libMpvStatusRequest)
            {
                SetInstalledLibMpvStatus(hash, RuntimeInformation.ProcessArchitecture);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable DLL isn't evidence of an available update.
        }
    }

    internal void SetInstalledLibMpvStatus(string? hash, Architecture architecture)
    {
        var key = architecture == Architecture.Arm64
            ? DownloadHashManager.LibMpv.DllWindowsArm64
            : DownloadHashManager.LibMpv.DllWindowsX64;
        var updateAvailable = DownloadHashManager.GetStatus(key, hash) == DownloadHashManager.UpdateStatus.UpdateAvailable;
        LibMpvStatus = updateAvailable ? Se.Language.General.UpdateAvailable : Se.Language.General.Installed;
        LibMpvButtonText = updateAvailable ? Se.Language.General.Update : Se.Language.General.Download;
    }

    private void SetLibVlcStatus()
    {
        _ = Task.Run(() =>
        {
            var canLoad = new LibVlcDynamicPlayer().CanLoad();
            Dispatcher.UIThread.Post(() =>
            {
                if (canLoad)
                {
                    LibVlcStatus = Se.Language.General.Installed;
                }
                else
                {
                    LibVlcStatus = Se.Language.General.NotInstalled;
                }
            });
        });
    }

    private void SetFfmpegLibsStatus()
    {
        _ = Task.Run(() =>
        {
            var canLoad = Logic.VideoPlayers.Ffmpeg.FfmpegLibraries.IsAvailable();
            Dispatcher.UIThread.Post(() =>
            {
                FfmpegLibsStatus = canLoad ? Se.Language.General.Installed : Se.Language.General.NotInstalled;
            });
        });
    }

    [RelayCommand]
    private async Task DownloadFfmpegLibs()
    {
        var result = await _windowService.ShowDialogAsync<DownloadFfmpegLibsWindow, DownloadFfmpegLibsViewModel>(Window!);
        if (!result.OkPressed)
        {
            return;
        }

        Logic.VideoPlayers.Ffmpeg.FfmpegLibraries.LibraryPath = Se.FfmpegLibFolder;
        Logic.VideoPlayers.Ffmpeg.FfmpegLibraries.Reset();
        SetFfmpegLibsStatus();
    }

    /// <summary>
    /// Fade the page out and in around the jump to a section. Headless tests turn this off: the
    /// animation clock only advances on render ticks there and can stall mid-fade, which left
    /// the focus move after it untested.
    /// </summary>
    internal static bool AnimateScrollToSection { get; set; } = true;
    internal bool DeferSectionRefresh { get; private set; }

    private bool _isSectionTransitionRunning;
    private (Func<Control?> RefreshContent, NavigationMethod? FocusMethod)? _pendingSectionTransition;

    public async void ScrollElementIntoView(ScrollViewer scrollViewer, Func<Control?> refreshContent, NavigationMethod? focusFirstControl = null)
    {
        // Keep only the latest request and run one fade/content transition at a time.
        _pendingSectionTransition = (refreshContent, focusFirstControl);
        if (_isSectionTransitionRunning)
        {
            return;
        }

        _isSectionTransitionRunning = true;
        try
        {
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                while (_pendingSectionTransition.HasValue)
                {
                    if (AnimateScrollToSection)
                    {
                        await RunFadeAnimation(ScrollView, from: 1, to: 0, TimeSpan.FromMilliseconds(100));
                    }

                    // Include any requests received during fade-out in this content swap.
                    var request = _pendingSectionTransition.Value;
                    _pendingSectionTransition = null;
                    var target = request.RefreshContent();
                    await Task.Yield(); // Ensures target has been laid out
                    scrollViewer.ScrollToHome();
                    await Task.Yield(); // Ensures target has been laid out

                    var targetPosition = target?.TranslatePoint(new Point(0, 0), scrollViewer);
                    if (targetPosition.HasValue)
                    {
                        scrollViewer.Offset = new Vector(scrollViewer.Offset.X, targetPosition.Value.Y);
                    }

                    if (target != null && request.FocusMethod.HasValue && !_pendingSectionTransition.HasValue)
                    {
                        FocusFirstTabStop(target, request.FocusMethod.Value);
                    }

                    await Task.Yield(); // Ensures target has been laid out
                    if (AnimateScrollToSection)
                    {
                        await RunFadeAnimation(ScrollView, from: 0, to: 1, TimeSpan.FromMilliseconds(200));
                    }
                    // Requests received during fade-in are coalesced into the next transition.
                }
            }, DispatcherPriority.Background);
        }
        finally
        {
            _isSectionTransitionRunning = false;
        }
    }

    private static void FocusFirstTabStop(Control container, NavigationMethod navigationMethod)
    {
        var first = container.GetVisualDescendants().OfType<InputElement>().FirstOrDefault(e =>
            e.Focusable && e.IsEffectivelyEnabled && e.IsEffectivelyVisible && KeyboardNavigation.GetIsTabStop(e));
        first?.Focus(navigationMethod);
    }

    private static Task RunFadeAnimation(Control control, double from, double to, TimeSpan duration)
    {
        var animation = new Animation
        {
            Duration = duration,
            Easing = new CubicEaseOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0),
                    Setters = { new Setter(Visual.OpacityProperty, from) }
                },
                new KeyFrame
                {
                    Cue = new Cue(1),
                    Setters = { new Setter(Visual.OpacityProperty, to) }
                }
            }
        };

        return animation.RunAsync(control);
    }

    [RelayCommand]
    private async Task EditCustomErrorRules()
    {
        if (Window == null)
        {
            return;
        }

        var viewModel = await _windowService.ShowDialogAsync<CustomErrorRulesWindow, CustomErrorRulesViewModel>(Window, vm =>
        {
            vm.Initialize(ColorCustomErrorRules, _customErrorRules);
        });

        if (viewModel.OkPressed)
        {
            ColorCustomErrorRules = viewModel.IsHighlightEnabled;
            _customErrorRules = viewModel.GetRules();
        }
    }

    private static SeCustomErrorRule CopyCustomErrorRule(SeCustomErrorRule rule) => new()
    {
        Enabled = rule.Enabled,
        Name = rule.Name,
        Pattern = rule.Pattern,
        MatchCase = rule.MatchCase,
        Color = rule.Color,
    };

    [RelayCommand]
    private async Task EditTextTooWideSettings()
    {
        if (Window == null)
        {
            return;
        }

        var viewModel = await _windowService.ShowDialogAsync<SyntaxColorTooWideSettingsWindow, SyntaxColorTooWideSettingsViewModel>(Window, vm =>
        {
            vm.Initialize(ColorTextTooWidePixels, ColorTextTooWideFontName, ColorTextTooWideFontSize);
        });

        if (viewModel.OkPressed)
        {
            ColorTextTooWidePixels = viewModel.MaxWidthPixels;
            ColorTextTooWideFontName = viewModel.SelectedFont;
            ColorTextTooWideFontSize = viewModel.FontSize;
        }
    }

    /// <summary>
    /// Delivery specs give the minimum gap in frames, the setting is in milliseconds - offer the
    /// same frame rate calculator Subtitle Edit 4 had behind the "..." button (issue #13906).
    /// </summary>
    [RelayCommand]
    private async Task CalculateMinGapMs()
    {
        if (Window == null)
        {
            return;
        }

        var viewModel = await _windowService.ShowDialogAsync<MinGapCalculateWindow, MinGapCalculateViewModel>(
            Window,
            vm => vm.Initialize(MinGapFrames ?? 2));

        if (viewModel.OkPressed)
        {
            MinGapMs = viewModel.MinGapMs;
            RuleValueChanged();
        }
    }

    [RelayCommand]
    private async Task EditPostProcessDictionary()
    {
        if (Window == null)
        {
            return;
        }

        var target = Se.Settings.AutoTranslate.AutoTranslateLastTarget;
        var source = Se.Settings.AutoTranslate.AutoTranslateLastSource;
        await _windowService.ShowDialogAsync<TranslationDictionaryWindow, TranslationDictionaryViewModel>(Window,
            vm => vm.Initialize(NormalizeLanguageCode(target), NormalizeLanguageCode(source)));
    }

    /// <summary>"pt-BR", "zh_CN", "en-US" to the dictionary's codes; null when unknown.</summary>
    private static string? NormalizeLanguageCode(string? code) => string.IsNullOrWhiteSpace(code)
        ? null
        : Nikse.SubtitleEdit.UiLogic.Translate.TranslationPostProcessDictionary.GetLanguage(
            new Nikse.SubtitleEdit.UiLogic.Translate.TranslationPair(code, code, code));

    [RelayCommand]
    private async Task EditDoNotBreakAfterList()
    {
        if (Window == null)
        {
            return;
        }

        await _windowService.ShowDialogAsync<DoNotBreakAfterListWindow, DoNotBreakAfterListViewModel>(Window);
    }

    [RelayCommand]
    private async Task AddFavoriteSubtitleFormat()
    {
        if (Window == null)
        {
            return;
        }

        var viewModel = await _windowService.ShowDialogAsync<PickSubtitleFormatWindow, PickSubtitleFormatViewModel>(Window, vm => { vm.Initialize(null, new Subtitle()); });

        if (viewModel.OkPressed)
        {
            var selectedFormat = viewModel.GetSelectedFormat();
            if (selectedFormat != null)
            {
                FavoriteSubtitleFormats.Add(selectedFormat.FriendlyName);
            }
        }
    }

    [RelayCommand]
    private async Task EditBeautifyTimeCodesProfile()
    {
        if (Window == null)
        {
            return;
        }

        await _windowService.ShowDialogAsync<BeautifyTimeCodesProfileWindow, BeautifyTimeCodesProfileViewModel>(Window, vm =>
        {
            vm.Initialize();
        });
    }

    [RelayCommand]
    private async Task EditWaveformToolbarProperties()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<WaveformToolbarItemsWindow, WaveformToolbarItemsViewModel>(Window, vm =>
        {
            vm.Initialize(_waveformToolbarItems);
        });

        if (result.OkPressed && result.HasChanges)
        {
            _waveformToolbarItems = result.ResultToolbarItems;
        }
    }

    [RelayCommand]
    private async Task EditVideoControls()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<VideoControlsItemsWindow, VideoControlsItemsViewModel>(Window, vm =>
        {
            vm.Initialize(_videoControlsItems);
        });

        if (result.OkPressed)
        {
            _videoControlsItems = result.ResultItems;
        }
    }

    partial void OnWaveformTextColorChanged(Color oldValue, Color newValue)
    {
        // An original text color that was following the text color keeps following it.
        if (WaveformOriginalTextColor == oldValue)
        {
            WaveformOriginalTextColor = newValue;
        }
    }

    partial void OnWaveformParagraphBackgroundColorChanged(Color oldValue, Color newValue)
    {
        // A bar color that was following the paragraph color keeps following it.
        if (TimelineTrackBarColor == oldValue)
        {
            TimelineTrackBarColor = newValue;
        }
    }

    [RelayCommand]
    private async Task OpenWaveformThemes()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<WaveformThemesWindow, WaveformThemesViewModel>(Window, vm =>
        {
            vm.Initialize(
                WaveformTextColor, WaveformColor, WaveformBackgroundColor,
                WaveformSelectedColor, WaveformCursorColor, WaveformShotChangeColor,
                WaveformParagraphBackgroundColor, WaveformParagraphSelectedBackgroundColor,
                WaveformParagraphLeftColor, WaveformParagraphRightColor, WaveformFancyHighColor,
                WaveformGridColor);
        });

        if (result.OkPressed)
        {
            WaveformTextColor = result.TextColor;
            WaveformColor = result.WaveformColor;
            WaveformBackgroundColor = result.BackgroundColor;
            WaveformSelectedColor = result.SelectedColor;
            WaveformCursorColor = result.CursorColor;
            WaveformShotChangeColor = result.ShotChangeColor;
            WaveformParagraphBackgroundColor = result.ParagraphBackgroundColor;
            WaveformParagraphSelectedBackgroundColor = result.ParagraphSelectedBackgroundColor;
            WaveformParagraphLeftColor = result.ParagraphLeftColor;
            WaveformParagraphRightColor = result.ParagraphRightColor;
            WaveformFancyHighColor = result.FancyHighColor;
            WaveformGridColor = result.GridColor;
        }
    }

    [RelayCommand]
    private async Task RemoveFavoriteSubtitleFormat()
    {
        if (SelectedFavoriteSubtitleFormat != null && FavoriteSubtitleFormats.Contains(SelectedFavoriteSubtitleFormat))
        {
            var index = FavoriteSubtitleFormats.IndexOf(SelectedFavoriteSubtitleFormat);
            FavoriteSubtitleFormats.Remove(SelectedFavoriteSubtitleFormat);

            if (FavoriteSubtitleFormats.Count > 0)
            {
                SelectedFavoriteSubtitleFormat = index < FavoriteSubtitleFormats.Count
                    ? FavoriteSubtitleFormats[index]
                    : FavoriteSubtitleFormats[FavoriteSubtitleFormats.Count - 1];
            }
        }

        await Task.CompletedTask;
    }


    [RelayCommand]
    private async Task MoveUpFavoriteSubtitleFormat()
    {
        if (SelectedFavoriteSubtitleFormat != null && FavoriteSubtitleFormats.Contains(SelectedFavoriteSubtitleFormat))
        {
            var index = FavoriteSubtitleFormats.IndexOf(SelectedFavoriteSubtitleFormat);
            if (index > 0)
            {
                var selectedItem = SelectedFavoriteSubtitleFormat;
                FavoriteSubtitleFormats.Move(index, index - 1);
                SelectedFavoriteSubtitleFormat = selectedItem;
            }
        }

        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task MoveDownFavoriteSubtitleFormat()
    {
        if (SelectedFavoriteSubtitleFormat != null && FavoriteSubtitleFormats.Contains(SelectedFavoriteSubtitleFormat))
        {
            var index = FavoriteSubtitleFormats.IndexOf(SelectedFavoriteSubtitleFormat);
            if (index < FavoriteSubtitleFormats.Count - 1)
            {
                var selectedItem = SelectedFavoriteSubtitleFormat;
                FavoriteSubtitleFormats.Move(index, index + 1);
                SelectedFavoriteSubtitleFormat = selectedItem;
            }
        }

        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task AddFavoriteLanguage()
    {
        if (Window == null)
        {
            return;
        }

        var existingCodes = FavoriteLanguages.Select(l => l.Code).ToList();
        var viewModel = await _windowService.ShowDialogAsync<PickLanguageWindow, PickLanguageViewModel>(
            Window, vm => vm.Initialize(existingCodes));

        if (viewModel.OkPressed && viewModel.SelectedLanguage != null)
        {
            var selected = viewModel.SelectedLanguage;
            if (FavoriteLanguages.All(l => !string.Equals(l.Code, selected.Code, StringComparison.OrdinalIgnoreCase)))
            {
                FavoriteLanguages.Add(selected);
                SelectedFavoriteLanguage = selected;
            }
        }
    }

    [RelayCommand]
    private async Task RemoveFavoriteLanguage()
    {
        if (SelectedFavoriteLanguage != null && FavoriteLanguages.Contains(SelectedFavoriteLanguage))
        {
            var index = FavoriteLanguages.IndexOf(SelectedFavoriteLanguage);
            FavoriteLanguages.Remove(SelectedFavoriteLanguage);

            if (FavoriteLanguages.Count > 0)
            {
                SelectedFavoriteLanguage = index < FavoriteLanguages.Count
                    ? FavoriteLanguages[index]
                    : FavoriteLanguages[FavoriteLanguages.Count - 1];
            }
        }

        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task MoveUpFavoriteLanguage()
    {
        if (SelectedFavoriteLanguage != null && FavoriteLanguages.Contains(SelectedFavoriteLanguage))
        {
            var index = FavoriteLanguages.IndexOf(SelectedFavoriteLanguage);
            if (index > 0)
            {
                var selectedItem = SelectedFavoriteLanguage;
                FavoriteLanguages.Move(index, index - 1);
                SelectedFavoriteLanguage = selectedItem;
            }
        }

        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task MoveDownFavoriteLanguage()
    {
        if (SelectedFavoriteLanguage != null && FavoriteLanguages.Contains(SelectedFavoriteLanguage))
        {
            var index = FavoriteLanguages.IndexOf(SelectedFavoriteLanguage);
            if (index < FavoriteLanguages.Count - 1)
            {
                var selectedItem = SelectedFavoriteLanguage;
                FavoriteLanguages.Move(index, index + 1);
                SelectedFavoriteLanguage = selectedItem;
            }
        }

        await Task.CompletedTask;
    }

    [RelayCommand]
    private async Task EmptyWaveformsAndSpectrograms()
    {
        var answer = MessageBoxResult.Yes;
        if (Se.Settings.General.PromptBeforeDelete)
        {
            answer = await MessageBox.Show(
                Window!,
                Se.Language.General.Delete,
                Se.Language.Options.Settings.DeleteWaveformAndSpectrogramFoldersQuestion,
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);
        }

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        await Task.Run(DeleteWaveformAndSpectrogramFiles);
        await UpdateWaveformSpaceInfoAsync();
    }

    public static void DeleteWaveformAndSpectrogramFiles() =>
        DeleteWaveformAndSpectrogramFiles(Se.WaveformsFolder, Se.SpectrogramsFolder);

    internal static void DeleteWaveformAndSpectrogramFiles(string waveformsFolder, string spectrogramsFolder)
    {
        foreach (var file in GetWaveformAndSpectrogramFiles(waveformsFolder, spectrogramsFolder))
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
                // A cache file may still be in use.
            }
            catch (UnauthorizedAccessException)
            {
                // Leave read-only files in the reported size.
            }
        }
    }

    private static IEnumerable<string> GetWaveformAndSpectrogramFiles(string waveformsFolder, string spectrogramsFolder)
    {
        return CacheFiles(waveformsFolder, "*.wav", false)
            .Concat(CacheFiles(spectrogramsFolder, "*.spectrogram", true));

        static IEnumerable<string> CacheFiles(string folder, string pattern, bool recursive)
        {
            if (!Directory.Exists(folder))
            {
                return [];
            }

            // Never follow directory links out of the cache during recursive cleanup.
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = recursive,
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = true,
            };

            // Interrupted cache writes can leave a temporary file next to the destination.
            return Directory.EnumerateFiles(folder, pattern + WaveCacheFile.TempSuffix, options)
                .Concat(Directory.EnumerateFiles(folder, pattern, options));
        }
    }

    private async Task UpdateWaveformSpaceInfoAsync()
    {
        // Listing the folders (the spectrograms recursively) is file I/O too - keep it off the UI thread.
        long totalBytes = await Task.Run(() =>
        {
            long total = 0;
            foreach (var file in GetWaveformAndSpectrogramFiles(Se.WaveformsFolder, Se.SpectrogramsFolder))
            {
                try
                {
                    total += new FileInfo(file).Length;
                }
                catch
                {
                    // ignore
                }
            }

            return total;
        });

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            WaveformSpaceInfo = string.Format(
                Se.Language.Options.Settings.WaveFormsAndSpectrogramFoldersContainsX,
                Utilities.FormatBytesToDisplayFileSize(totalBytes)
            );
        });
    }


    [RelayCommand]
    private void ScrollToSection(string title)
    {
        var section = Sections.FirstOrDefault(section => section.Title == title);
        if (section == null)
        {
            return;
        }

        // The focus rectangle follows only when the category was picked from the keyboard.
        var pickedFromKeyboard = Window?.FocusManager?.GetFocusedElement() is Control focused
                                 && focused.Classes.Contains(":focus-visible");
        ShowSection(section, pickedFromKeyboard ? NavigationMethod.Tab : NavigationMethod.Unspecified);
    }

    /// <summary>
    /// Ctrl+PageDown / Ctrl+PageUp switch to the next / previous category from anywhere in the
    /// window, so a keyboard user several controls into a section need not Shift+Tab all the
    /// way back to the category buttons (#12087).
    /// </summary>
    internal void SelectAdjacentSection(int direction)
    {
        var candidates = Sections.Where(s => s.IsVisible).ToList();
        if (candidates.Count == 0)
        {
            return;
        }

        var index = SelectedSection == null ? -1 : candidates.IndexOf(SelectedSection);
        index = index < 0
            ? (direction > 0 ? 0 : candidates.Count - 1)
            : (index + direction + candidates.Count) % candidates.Count;
        ShowSection(candidates[index], NavigationMethod.Tab);
    }

    // Categories visited in this Settings session, browser style (#14999). Forgotten on close.
    private readonly List<SettingsSection> _sectionBackHistory = new();
    private readonly List<SettingsSection> _sectionForwardHistory = new();
    private bool _isNavigatingSectionHistory;

    partial void OnSelectedSectionChanged(SettingsSection? oldValue, SettingsSection? newValue)
    {
        if (oldValue == null || newValue == null || oldValue == newValue)
        {
            return;
        }

        if (_mainViewModel != null)
        {
            _mainViewModel.LastSettingsSectionId = newValue.Id;
        }

        if (_isNavigatingSectionHistory)
        {
            return;
        }

        _sectionBackHistory.Add(oldValue);
        _sectionForwardHistory.Clear();
    }

    /// <summary>
    /// Alt+Left / Alt+Right (Cmd+[ / Cmd+] on macOS) step back and forward through the
    /// categories visited in this Settings session, like a web browser (#14999). Categories
    /// hidden by the search filter are skipped.
    /// </summary>
    internal void NavigateSectionHistory(bool back)
    {
        var from = back ? _sectionBackHistory : _sectionForwardHistory;
        var to = back ? _sectionForwardHistory : _sectionBackHistory;
        while (from.Count > 0)
        {
            var section = from[^1];
            from.RemoveAt(from.Count - 1);
            if (!section.IsVisible || section == SelectedSection)
            {
                continue;
            }

            if (SelectedSection != null)
            {
                to.Add(SelectedSection);
            }

            _isNavigatingSectionHistory = true;
            try
            {
                ShowSection(section, NavigationMethod.Tab);
            }
            finally
            {
                _isNavigatingSectionHistory = false;
            }

            return;
        }
    }

    private void ShowSection(SettingsSection section, NavigationMethod navigationMethod)
    {
        // Keep selection/history immediate; refresh the content after fade-out.
        DeferSectionRefresh = AnimateScrollToSection && section.IsVisible;
        try
        {
            SelectedSection = section;
        }
        finally
        {
            DeferSectionRefresh = false;
        }

        // Hidden by the search filter (no matching settings) - nothing to scroll or focus.
        if (!section.IsVisible)
        {
            return;
        }

        // Move focus into the section, not only the view - with focus left on the category
        // button, the categories did nothing for a screen reader or keyboard user (#12087).
        ScrollElementIntoView(ScrollView, () =>
        {
            if (AnimateScrollToSection && Window != null && UiTheme.GetUnscaledContent(Window) is SettingsPage page)
            {
                page.RefreshSections();
            }

            // Include the section border's padding when positioning the header.
            return SelectedSection?.Panel?.Parent as Control;
        }, navigationMethod);
    }

    [RelayCommand]
    private async Task DownloadFfmpeg()
    {
        var vm = await _windowService.ShowDialogAsync<DownloadFfmpegWindow, DownloadFfmpegViewModel>(Window!);
        if (string.IsNullOrEmpty(vm.FfmpegFileName))
        {
            return;
        }

        FfmpegPath = vm.FfmpegFileName;
        SetFfmpegStatus();
    }

    [RelayCommand]
    private async Task DownloadLibMpv()
    {
        var result = await _windowService.ShowDialogAsync<DownloadLibMpvWindow, DownloadLibMpvViewModel>(Window!);
        if (!string.IsNullOrEmpty(result.LibMpvFileName))
        {
            LibMpvPath = result.LibMpvFileName;
        }

        SetLibMpvStatus();
    }

    [RelayCommand]
    private async Task DownloadLibVlc()
    {
        var result = await _windowService.ShowDialogAsync<DownloadLibVlcWindow, DownloadLibVlcViewModel>(Window!);
        if (!result.OkPressed)
        {
            return;
        }

        LibVlcDynamicPlayer.LibVlcPath = Se.VlcFolder;
        SetLibVlcStatus();
    }

    [RelayCommand]
    private async Task ResetAllSettings()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<SettingsResetWindow, SettingsResetViewModel>(Window!);
        if (!result.OkPressed)
        {
            return;
        }

        if (result.ResetAll)
        {
            Se.Settings = new Se();
            Se.MigrateMacOsVideoPlayer(Se.Settings.Video, OperatingSystem.IsMacOS());
        }
        else
        {
            if (result.ResetRecentFiles)
            {
                Se.Settings.File.RecentFiles = new List<RecentFile>();
                Se.Settings.Video.RecentFiles = new List<string>();
            }

            if (result.ResetWindowPositionAndSize)
            {
                Se.Settings.General.WindowPositions = new List<SeWindowPosition>();
            }

            if (result.ResetShortcuts)
            {
                Se.Settings.Shortcuts = new List<SeShortCut>();
            }

            if (result.ResetMultipleReplaceRules)
            {
                Se.Settings.Edit.MultipleReplace = new SeEditMultipleReplace();
            }

            if (result.ResetRules)
            {
                var g = new SeGeneral();
                Se.Settings.General.Profiles = g.Profiles;
                Se.Settings.General.CurrentProfile = g.CurrentProfile;
                Se.Settings.General.SubtitleLineMaximumLength = g.SubtitleLineMaximumLength;
                Se.Settings.General.SubtitleOptimalCharactersPerSeconds = g.SubtitleOptimalCharactersPerSeconds;
                Se.Settings.General.SubtitleMaximumCharactersPerSeconds = g.SubtitleMaximumCharactersPerSeconds;
                Se.Settings.General.SubtitleMaximumWordsPerMinute = g.SubtitleMaximumWordsPerMinute;
                Se.Settings.General.SubtitleMinimumDisplayMilliseconds = g.SubtitleMinimumDisplayMilliseconds;
                Se.Settings.General.SubtitleMaximumDisplayMilliseconds = g.SubtitleMaximumDisplayMilliseconds;
                Se.Settings.General.MinimumBetweenLines = g.MinimumBetweenLines;
                Se.Settings.General.MaxNumberOfLines = g.MaxNumberOfLines;
                Se.Settings.General.UnbreakLinesShorterThan = g.UnbreakLinesShorterThan;
                Se.Settings.General.DialogStyle = g.DialogStyle;
                Se.Settings.General.ContinuationStyle = g.ContinuationStyle;
                Se.Settings.General.CpsLineLengthStrategy = g.CpsLineLengthStrategy;

                Se.Settings.General.CustomContinuationStyle = new CustomContinuationStyle(g.CustomContinuationStyle);
            }

            if (result.ResetAppearance)
            {
                Se.Settings.Appearance = new SeAppearance();
                Se.MigrateMacOsFontSettings(Se.Settings.Appearance, OperatingSystem.IsMacOS(), false);
            }

            if (result.ResetAutoTranslate)
            {
                Se.Settings.AutoTranslate = new SeAutoTranslate();
            }

            if (result.ResetWaveform)
            {
                Se.Settings.Waveform = new SeWaveform();
            }

            if (result.ResetSyntaxColoring)
            {
                var g = new SeGeneral();

                Se.Settings.General.ColorDurationTooLong = g.ColorDurationTooLong;
                Se.Settings.General.ColorDurationTooShort = g.ColorDurationTooShort;
                Se.Settings.General.ColorTextTooLong = g.ColorTextTooLong;
                Se.Settings.General.ColorTextTooWide = g.ColorTextTooWide;
                Se.Settings.General.ColorTextTooManyLines = g.ColorTextTooManyLines;
                Se.Settings.General.ColorCharactersPerSecond = g.ColorCharactersPerSecond;
                Se.Settings.General.ColorWordsPerMinute = g.ColorWordsPerMinute;
                Se.Settings.General.ColorTimeCodeOverlap = g.ColorTimeCodeOverlap;
                Se.Settings.General.ColorGapTooShort = g.ColorGapTooShort;
                Se.Settings.General.ColorGapInRange = g.ColorGapInRange;
                Se.Settings.General.ColorTextAsterisk = g.ColorTextAsterisk;
                Se.Settings.General.GapRangeMin = g.GapRangeMin;
                Se.Settings.General.GapRangeMax = g.GapRangeMax;
                Se.Settings.General.ErrorColor = g.ErrorColor;
                Se.Settings.General.ShowErrorDetailsOnHover = g.ShowErrorDetailsOnHover;
                Se.Settings.General.ColorCustomErrorRules = g.ColorCustomErrorRules; // the rules themselves are user data and stay
            }
        }

        Se.SaveSettings();
        OkPressed = true;
        SettingsReplaced = true;
        Window?.Close();
    }

    // Runs the settings save and, if it fails (e.g. no write access to the data folder), logs it
    // and tells the user instead of letting the exception unwind silently through the global
    // handler with the dialog left in an ambiguous state (#12180). Returns false on failure.
    private async Task<bool> TrySaveSettings()
    {
        try
        {
            SaveSettings();
            return true;
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Failed to save settings");
            if (Window != null)
            {
                await MessageBox.Show(
                    Window,
                    Se.Language.General.Error,
                    string.Format(Se.Language.General.CouldNotSaveFileXErrorY, Se.GetSettingsFilePath(), exception.Message),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }

            return false;
        }
    }

    [RelayCommand]
    private async Task CommandOk()
    {
        if (!await TrySaveSettings())
        {
            return;
        }

        await FileTypeAssociationsManager.SaveFileTypeAssociationsAsync(FileTypeAssociations, Window);

        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private async Task Apply()
    {
        if (!await TrySaveSettings())
        {
            return;
        }

        await FileTypeAssociationsManager.SaveFileTypeAssociationsAsync(FileTypeAssociations, Window);
        var baseline = AppliedSettingsSnapshot ?? _initialSettingsSnapshot;
        if (_mainViewModel != null && (SettingsReplaced || baseline == null ||
            !_mainViewModel.TryApplyVideoDisplaySettings(baseline, SettingsChangeSnapshot.Take())))
        {
            _mainViewModel.ApplySettings(SettingsReplaced);
        }

        SettingsReplaced = false;

        // ApplySettings looks for a system FFmpeg when none is configured (an imported or reset
        // settings file) and stores the path it finds. Take it into the field, or OK writes the
        // empty field back over it - and that difference rebuilt the whole layout a second time.
        FfmpegPath = Se.Settings.General.FfmpegPath;

        // Everything up to here is now applied, so this is the baseline the OK press must be
        // compared against - without it OK re-applies every change this Apply already made and
        // rebuilds the layout (and the video player) a second time (issue #14218).
        AppliedSettingsSnapshot = SettingsChangeSnapshot.Take();

        // Icon theme and recoloring can change without changing the actual theme variant, and
        // the editor styles bake in the font scale when applied (#16242) - follow both here.
        if (Window != null &&
            UiTheme.GetUnscaledContent(Window) is SettingsPage page)
        {
            SettingsChrome.Apply(Window);
            page.RefreshSections();
        }
    }

    [RelayCommand]
    private async Task EditProfiles()
    {
        if (Window == null)
        {
            return;
        }

        var currentProfile = _profilesForEdit.FirstOrDefault(p => p.Name == SelectedProfile);
        if (currentProfile != null)
        {
            currentProfile.SingleLineMaxLength = SingleLineMaxLength;
            currentProfile.OptimalCharsPerSec = OptimalCharsPerSec;
            currentProfile.MaxCharsPerSec = MaxCharsPerSec;
            currentProfile.MaxWordsPerMin = MaxWordsPerMin;
            currentProfile.MinDurationMs = MinDurationMs;
            currentProfile.MaxDurationMs = MaxDurationMs;
            currentProfile.MinGapMs = MinGapMs;
            currentProfile.MinGapFrames = MinGapFrames;
            currentProfile.MaxLines = MaxLines;
            currentProfile.UnbreakLinesShorterThan = UnbreakLinesShorterThan;
            currentProfile.DialogStyle = DialogStyle;
            currentProfile.ContinuationStyle = ContinuationStyle;
            currentProfile.CpsLineLengthStrategy = CpsLineLengthStrategy;
        }

        var result = await _windowService
            .ShowDialogAsync<ProfilesWindow, ProfilesViewModel>(Window, vm => { vm.Initialize(_profilesForEdit, SelectedProfile, UseFrameMode); });


        if (!result.OkPressed)
        {
            return;
        }

        var oldProfileName = SelectedProfile;
        _profilesForEdit = result.Profiles.ToList();

        if (_profilesForEdit.Count == 0)
        {
            var g = new SeGeneral();
            var pd = new ProfileDisplay
            {
                Name = "Default",
                SingleLineMaxLength = g.SubtitleLineMaximumLength,
                OptimalCharsPerSec = g.SubtitleOptimalCharactersPerSeconds,
                MaxCharsPerSec = g.SubtitleMaximumCharactersPerSeconds,
                MaxWordsPerMin = g.SubtitleMaximumWordsPerMinute,
                MinDurationMs = g.SubtitleMinimumDisplayMilliseconds,
                MaxDurationMs = g.SubtitleMaximumDisplayMilliseconds,
                MinGapMs = g.MinimumBetweenLines.Milliseconds,
                MinGapFrames = g.MinimumBetweenLines.Frames,
                MaxLines = g.MaxNumberOfLines,
                UnbreakLinesShorterThan = g.UnbreakLinesShorterThan,
                DialogStyle = DialogStyles.FirstOrDefault(p => p.Code == g.DialogStyle) ?? DialogStyles.First(),
                ContinuationStyle = ContinuationStyles.FirstOrDefault(p => p.Code == g.ContinuationStyle) ?? ContinuationStyles.First(),
                CpsLineLengthStrategy = CpsLineLengthStrategies.FirstOrDefault(p => p.Code == g.CpsLineLengthStrategy) ?? CpsLineLengthStrategies.First()
            };
            _profilesForEdit.Add(pd);
        }

        Profiles.Clear();
        var profilesForEdit = new List<ProfileDisplay>();
        foreach (var profile in _profilesForEdit)
        {
            var pd = new ProfileDisplay(profile);
            pd.DialogStyle = DialogStyles.FirstOrDefault(p => p.Code == profile.DialogStyle?.Code) ?? DialogStyles.First();
            pd.ContinuationStyle = ContinuationStyles.FirstOrDefault(p => p.Code == profile.ContinuationStyle?.Code) ?? ContinuationStyles.First();
            pd.CpsLineLengthStrategy = CpsLineLengthStrategies.FirstOrDefault(p => p.Code == profile.CpsLineLengthStrategy?.Code) ?? CpsLineLengthStrategies.First();
            profilesForEdit.Add(pd);
            Profiles.Add(profile.Name);
        }

        _profilesForEdit = profilesForEdit;

        SelectedProfile = Profiles.FirstOrDefault(p => p == oldProfileName) ?? Profiles.First();
    }

    [RelayCommand]
    private async Task ShowErrorLogFile()
    {
        if (Window == null || !File.Exists(Se.GetErrorLogFilePath()))
        {
            return;
        }

        await _folderHelper.OpenFolderWithFileSelected(Window!, Se.GetErrorLogFilePath());
    }

    [RelayCommand]
    private async Task ShowToolsLogFile()
    {
        if (Window == null || !File.Exists(Se.GetToolsLogFilePath()))
        {
            return;
        }

        await _folderHelper.OpenFolderWithFileSelected(Window!, Se.GetToolsLogFilePath());
    }

    [RelayCommand]
    private async Task ShowSettingsFile()
    {
        if (Window == null || !File.Exists(Se.GetSettingsFilePath()))
        {
            return;
        }

        await _folderHelper.OpenFolderWithFileSelected(Window!, Se.GetSettingsFilePath());
    }

    [RelayCommand]
    private async Task ShowEditCustomContinuationStyle()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService
            .ShowDialogAsync<CustomContinuationStyleWindow, CustomContinuationStyleViewModel>(Window, vm =>
            {
                vm.Initialize(_editCustomContinuationStyle);
            });

        if (!result.OkPressed)
        {
            return;
        }

        _editCustomContinuationStyle = result.GetResult();

        RuleValueChanged();
    }

    private void LoadFileTypeAssociations()
    {
        FileTypeAssociationsManager.LoadFileTypeAssociations(FileTypeAssociations);
    }

    [RelayCommand]
    private void CommandCancel()
    {
        Window?.Close();
    }

    [RelayCommand]
    private async Task ImportSettings()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<SettingsImportExport.SettingsImportExportWindow, SettingsImportExport.SettingsImportExportViewModel>(
            Window,
            vm => vm.SetIsExport(false));

        if (result.OkPressed)
        {
            // Reload the settings from disk since they were updated
            LoadSettings();
            SettingsImported = true;
            SettingsReplaced = true;
        }
    }

    [RelayCommand]
    private async Task ExportSettings()
    {
        if (Window == null)
        {
            return;
        }

        await _windowService.ShowDialogAsync<SettingsImportExport.SettingsImportExportWindow, SettingsImportExport.SettingsImportExportViewModel>(
            Window,
            vm => vm.SetIsExport(true));
    }

    public void OnKeyDown(KeyEventArgs e) => UiUtil.CloseOnEscapeOrShowHelp(e, Window, "features/settings");

    /// <summary>
    /// Runs on the tunnel pass: the content's ScrollViewer, text boxes and combo boxes handle
    /// PageUp/PageDown themselves, so a bubbling handler only saw Ctrl+PageUp/PageDown while focus
    /// was on the category buttons, not on a setting inside the section (#12087).
    /// </summary>
    public void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.Control && e.Key is Key.PageDown or Key.PageUp)
        {
            e.Handled = true;
            SelectAdjacentSection(e.Key == Key.PageDown ? 1 : -1);
        }
        else if (IsSectionHistoryKey(e, out var back))
        {
            e.Handled = true;
            NavigateSectionHistory(back);
        }
    }

    // Option+Left/Right moves by word in macOS text fields, so use the Safari/Firefox Cmd+[ / Cmd+] there.
    private static bool IsSectionHistoryKey(KeyEventArgs e, out bool back)
    {
        back = e.Key is Key.Left or Key.OemOpenBrackets;
        if (OperatingSystem.IsMacOS())
        {
            return e.KeyModifiers == KeyModifiers.Meta && e.Key is Key.OemOpenBrackets or Key.OemCloseBrackets;
        }

        return e.KeyModifiers == KeyModifiers.Alt && e.Key is Key.Left or Key.Right;
    }

    internal string InitialSearchText { get; set; } = string.Empty;

    internal string? InitialSectionId => string.IsNullOrWhiteSpace(InitialSearchText)
        ? _mainViewModel?.LastSettingsSectionId
        : null;

    internal void Initialize(MainViewModel mainViewModel, string? initialSettingsSnapshot = null)
    {
        _initialSettingsSnapshot = initialSettingsSnapshot;
        _mainViewModel = mainViewModel;
    }

    internal void ProfileChanged()
    {
        var profile = _profilesForEdit.FirstOrDefault(p => p.Name == SelectedProfile);
        if (profile == null)
        {
            return;
        }

        _skipRuleValueChanged = true;

        try
        {
            SingleLineMaxLength = profile.SingleLineMaxLength;
            OptimalCharsPerSec = profile.OptimalCharsPerSec;
            MaxCharsPerSec = profile.MaxCharsPerSec;
            MaxWordsPerMin = profile.MaxWordsPerMin;
            MinDurationMs = profile.MinDurationMs;
            MaxDurationMs = profile.MaxDurationMs;
            MinGapMs = profile.MinGapMs;
            // A profile keeps the gap in both units; one saved before frames were stored gets
            // them derived instead of keeping the previous profile's frame value.
            if (profile.MinGapFrames.HasValue)
            {
                MinGapFrames = profile.MinGapFrames;
            }
            else if (profile.MinGapMs.HasValue)
            {
                MinGapFrames = SubtitleFormat.MillisecondsToFrames(profile.MinGapMs.Value);
            }

            MaxLines = profile.MaxLines;
            UnbreakLinesShorterThan = profile.UnbreakLinesShorterThan;
            DialogStyle = profile.DialogStyle;
            ContinuationStyle = profile.ContinuationStyle;
            CpsLineLengthStrategy = profile.CpsLineLengthStrategy;

            _editCustomContinuationStyle = new CustomContinuationStyle(profile.CustomContinuationStyle);
            IsEditCustomContinuationStyleVisible = ContinuationStyle?.Code == nameof(Core.Enums.ContinuationStyle.Custom);
        }
        finally
        {
            _skipRuleValueChanged = false;
        }
    }

    internal void NumericRuleValueChanged()
    {
        if (_skipRuleValueChanged)
        {
            return;
        }

        // NumericUpDown raises ValueChanged before its two-way binding writes the new value
        // back to this view model, so copying right away would store the previous value.
        Dispatcher.UIThread.Post(RuleValueChanged);
    }

    internal void RuleValueChanged()
    {
        var profileItem = _profilesForEdit.FirstOrDefault(p => p.Name == SelectedProfile);
        if (profileItem == null)
        {
            return;
        }

        if (_skipRuleValueChanged)
        {
            return;
        }

        profileItem.SingleLineMaxLength = SingleLineMaxLength;
        profileItem.OptimalCharsPerSec = OptimalCharsPerSec;
        profileItem.MaxCharsPerSec = MaxCharsPerSec;
        profileItem.MaxWordsPerMin = MaxWordsPerMin;
        profileItem.MinDurationMs = MinDurationMs;
        profileItem.MaxDurationMs = MaxDurationMs;
        profileItem.MinGapMs = MinGapMs;
        profileItem.MinGapFrames = MinGapFrames;
        profileItem.MaxLines = MaxLines;
        profileItem.UnbreakLinesShorterThan = UnbreakLinesShorterThan;
        profileItem.DialogStyle = DialogStyle;
        profileItem.ContinuationStyle = ContinuationStyle;
        profileItem.CpsLineLengthStrategy = CpsLineLengthStrategy;

        profileItem.CustomContinuationStyle = new CustomContinuationStyle(_editCustomContinuationStyle);
    }

    internal void ContinuationStyleChanged()
    {
        if (ContinuationStyle == null)
        {
            IsEditCustomContinuationStyleVisible = false;
            return;
        }

        IsEditCustomContinuationStyleVisible = ContinuationStyle.Code == nameof(Core.Enums.ContinuationStyle.Custom);
        RuleValueChanged();
    }

    public void VideoPlayerChanged()
    {
        IsMpvChosen = SelectedVideoPlayer.Name == "mpv";
    }

    internal void Onloaded(object? sender, RoutedEventArgs e)
    {
        _ = UpdateWaveformSpaceInfoAsync();
    }

    internal void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        UiUtil.SaveWindowPosition(Window);
    }
}
