using Nikse.SubtitleEdit.UiLogic.Export;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;
using Nikse.SubtitleEdit.Core.ContainerFormats.Mp4;
using Nikse.SubtitleEdit.Core.ContainerFormats.ProgramStream;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Core.VobSub;
using Nikse.SubtitleEdit.UiLogic.Translate;
using Nikse.SubtitleEdit.Features.Assa;
using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;
using Nikse.SubtitleEdit.Features.Files.ExportCavena890;
using Nikse.SubtitleEdit.Features.Files.ExportCustomTextFormat;
using Nikse.SubtitleEdit.Features.Files.ExportDvbTeletext;
using Nikse.SubtitleEdit.Features.Files.ExportEbuStl;
using Nikse.SubtitleEdit.Features.Files.Export.ExportEbuStl;
using Nikse.SubtitleEdit.Features.Files.ExportImageBased;
using Nikse.SubtitleEdit.Features.Files.ExportPac;
using Nikse.SubtitleEdit.Features.Files.ExportPlainText;
using Nikse.SubtitleEdit.Features.Files.FormatProperties.DvdStudioProProperties;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Ocr;
using Nikse.SubtitleEdit.Features.Ocr.Download;
using Nikse.SubtitleEdit.Features.Ocr.Engines;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.ErrorList;
using Nikse.SubtitleEdit.Features.Shared.PickSubtitleFormat;
using Nikse.SubtitleEdit.Features.Shared.PromptTextBox;
using Nikse.SubtitleEdit.Features.Tools.AdjustDuration;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert.BatchErrorList;
using Nikse.SubtitleEdit.Features.Tools.ConvertActors;
using Nikse.SubtitleEdit.Features.Tools.FixCommonErrors;
using Nikse.SubtitleEdit.Features.Tools.MergeTwoSubtitles;
using Nikse.SubtitleEdit.Features.Tools.RemoveTextForHearingImpaired;
using Nikse.SubtitleEdit.Features.Translate;
using Nikse.SubtitleEdit.Features.Translate.LlamaCppAdvanced;
using Nikse.SubtitleEdit.Features.Translate.LlamaCppEngineSettings;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.UiLogic.SubtitleLoading;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.BatchConvert;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.Plugins;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.UiLogic.LlamaCpp;

namespace Nikse.SubtitleEdit.Features.Tools.BatchConvert;

public partial class BatchConvertViewModel : ObservableObject, IClosingCleanup
{
    private readonly BatchFileCollection _batchItems = new();
    public ObservableCollection<BatchConvertItem> BatchItems => _batchItems;
    [ObservableProperty] private BatchConvertItem? _selectedBatchItem;
    [ObservableProperty] private string _batchItemsInfo;
    [ObservableProperty] private ObservableCollection<string> _targetFormats;
    [ObservableProperty] private string? _selectedTargetFormat;
    [ObservableProperty] private ObservableCollection<BatchConvertFunction> _batchFunctions;
    [ObservableProperty] private BatchConvertFunction? _selectedBatchFunction;
    [ObservableProperty] private string _functionSearchText;
    [ObservableProperty] private bool _isProgressVisible;
    [ObservableProperty] private bool _isConverting;
    [ObservableProperty] private bool _isAddingFiles;
    [ObservableProperty] private string _addingFilesStatus;
    [ObservableProperty] private double _addingFilesProgressValue;
    [ObservableProperty] private double _addingFilesProgressMax;
    [ObservableProperty] private bool _areControlsEnabled;
    [ObservableProperty] private string _outputFolderLabel;
    [ObservableProperty] private string _outputFolderLinkLabel;
    [ObservableProperty] private string _outputEncodingLabel;
    [ObservableProperty] private string _statusText;
    [ObservableProperty] private string _progressText;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private double _progressMaxValue;
    [ObservableProperty] private string _actionsSelected;
    [ObservableProperty] private bool _isTargetFormatSettingsVisible;
    [ObservableProperty] private bool _isTransportStreamSettingsVisible;
    [ObservableProperty] private ObservableCollection<string> _filterItems;
    [ObservableProperty] private string? _selectedFilterItem;
    [ObservableProperty] private string _filterText;
    [ObservableProperty] private bool _isFilterTextVisible;
    [ObservableProperty] private bool _isRemoveVisible;
    [ObservableProperty] private bool _isOpenContainingFolderVisible;
    [ObservableProperty] private bool _isScanningFolder;

    // Add formatting
    [ObservableProperty] private bool _formattingAddItalic;
    [ObservableProperty] private bool _formattingAddBold;
    [ObservableProperty] private bool _formattingAddUnderline;
    [ObservableProperty] private bool _formattingAddAlignmentTag;
    [ObservableProperty] private bool _formattingAddColor;
    [ObservableProperty] private Color _formattingAddColorValue;
    [ObservableProperty] private ObservableCollection<DisplayAlignment> _alignmentTagOptions;
    [ObservableProperty] private DisplayAlignment? _selectedAlignmentTagOption;

    // Remove formatting
    [ObservableProperty] private bool _formattingRemoveAll;
    [ObservableProperty] private bool _formattingRemoveItalic;
    [ObservableProperty] private bool _formattingRemoveBold;
    [ObservableProperty] private bool _formattingRemoveUnderline;
    [ObservableProperty] private bool _formattingRemoveFontTags;
    [ObservableProperty] private bool _formattingRemoveFontSize;
    [ObservableProperty] private bool _formattingRemoveAlignmentTags;
    [ObservableProperty] private bool _formattingRemoveColors;

    // Remove line breaks
    [ObservableProperty] private bool _removeLineBreaksOnlyShortLines;

    // Offset time codes
    [ObservableProperty] private bool _offsetTimeCodesForward;
    [ObservableProperty] private bool _offsetTimeCodesBack;
    [ObservableProperty] private TimeSpan _offsetTimeCodesTime;

    // Adjust mininum gap between subtitles
    [ObservableProperty] private int _minGapMs;

    // Adjust display duration
    [ObservableProperty] private ObservableCollection<AdjustDurationDisplay> _adjustTypes;
    [ObservableProperty] private AdjustDurationDisplay _selectedAdjustType;
    [ObservableProperty] private double _adjustSeconds;
    [ObservableProperty] private int _adjustPercent;
    [ObservableProperty] private double _adjustFixed;
    [ObservableProperty] private double _adjustRecalculateMaxCharacterPerSecond;
    [ObservableProperty] private double _adjustRecalculateOptimalCharacterPerSecond;
    [ObservableProperty] private bool _adjustIsSecondsVisible;
    [ObservableProperty] private bool _adjustIsPercentVisible;
    [ObservableProperty] private bool _adjustIsFixedVisible;
    [ObservableProperty] private bool _adjustIsRecalculateVisible;

    // Delete lines
    [ObservableProperty] private ObservableCollection<int> _deleteLineNumbers;
    [ObservableProperty] private int _deleteXFirstLines;
    [ObservableProperty] private int _deleteXLastLines;
    [ObservableProperty] private string _deleteLinesContains;
    [ObservableProperty] private string _deleteActorsOrStyles;

    // Change frame rate
    [ObservableProperty] private ObservableCollection<double> _fromFrameRates;
    [ObservableProperty] private double _selectedFromFrameRate;
    [ObservableProperty] private ObservableCollection<double> _toFrameRates;
    [ObservableProperty] private double _selectedToFrameRate;

    // Change speed
    [ObservableProperty] private double _changeSpeedPercent;

    // Change casing
    [ObservableProperty] private bool _normalCasing;
    [ObservableProperty] private bool _normalCasingFixNames;
    [ObservableProperty] private bool _normalCasingOnlyUpper;
    [ObservableProperty] private string _changeCasingOnlyActorsOrStyles;
    [ObservableProperty] private bool _fixNamesOnly;
    [ObservableProperty] private bool _allUppercase;
    [ObservableProperty] private bool _allLowercase;

    // Auto translate
    [ObservableProperty] public ObservableCollection<IAutoTranslator> _autoTranslators;
    [ObservableProperty] private IAutoTranslator _selectedAutoTranslator;
    [ObservableProperty] private ObservableCollection<TranslationPair> _sourceLanguages = new();
    [ObservableProperty] private TranslationPair? _selectedSourceLanguage;
    [ObservableProperty] private ObservableCollection<TranslationPair> _targetLanguages = new();
    [ObservableProperty] private TranslationPair? _selectedTargetLanguage;
    // More "To" languages - each gives its own output file ("movie.da.srt", "movie.sv.srt")
    [ObservableProperty] private ObservableCollection<ExtraTargetLanguageItem> _extraTargetLanguages = new();
    [ObservableProperty] private string _autoTranslateModel;
    [ObservableProperty] private string _autoTranslateUrl;
    [ObservableProperty] private string _autoTranslateApiKey;
    [ObservableProperty] private bool _autoTranslateModelIsVisible;
    [ObservableProperty] private bool _autoTranslateModelBrowseIsVisible;
    [ObservableProperty] private bool _autoTranslateUrlIsVisible;
    [ObservableProperty] private bool _autoTranslateApiKeyIsVisible;
    [ObservableProperty] private ObservableCollection<SpeechToTextModelDisplay> _crispAsrModels = new();
    [ObservableProperty] private SpeechToTextModelDisplay? _selectedCrispAsrModel;
    [ObservableProperty] private bool _crispAsrModelComboIsVisible;
    [ObservableProperty] private bool _llamaCppAdvancedButtonIsVisible;
    [ObservableProperty] private bool _translateSettingsButtonIsVisible;
    [ObservableProperty] private bool _llamaCppEngineSettingsButtonIsVisible;
    [ObservableProperty] private ObservableCollection<LlamaCppModelDisplay> _llamaCppModels = new();
    [ObservableProperty] private LlamaCppModelDisplay? _selectedLlamaCppModel;
    [ObservableProperty] private bool _llamaCppModelComboIsVisible;
    [ObservableProperty] private bool _llamaCppRemoteToggleIsVisible;
    [ObservableProperty] private bool _llamaCppUseRemoteServer;

    /// <summary>
    /// Re-assigns the auto-translate engine combo's item template, set by the view. The dots are a
    /// snapshot taken when a row is first realised, so this is what refreshes them after a batch run
    /// has downloaded the llama.cpp engine.
    /// </summary>
    internal Action? RefreshAutoTranslateEngineDots { get; set; }

    // Fix common errors
    public MarkupRepair.MarkupOptions MarkupOptions { get; } = new();
    [ObservableProperty] private FixCommonErrors.ProfileDisplayItem? _fixCommonErrorsProfile;

    // Merge lines with same text
    [ObservableProperty] private int _mergeSameTextMaxMillisecondsBetweenLines;
    [ObservableProperty] private bool _mergeSameTextIncludeIncrementingLines;
    [ObservableProperty] private bool _mergeSameTextIncludeRollUpCaptions;

    // Merge lines with same time codes
    [ObservableProperty] private int _mergeSameTimeMaxMillisecondsDifference;
    [ObservableProperty] private bool _mergeSameTimeMergeDialog;
    [ObservableProperty] private bool _mergeSameTimeAutoBreak;

    // Adjust image brightness/alpha/color (image-based target formats only)
    [ObservableProperty] private bool _imageAdjustBrightnessOn;
    [ObservableProperty] private double _imageAdjustBrightness;
    [ObservableProperty] private double _imageAdjustContrast;
    [ObservableProperty] private double _imageAdjustGamma;
    [ObservableProperty] private bool _imageAdjustAlphaOn;
    [ObservableProperty] private double _imageAdjustAlpha;
    [ObservableProperty] private double _imageAdjustAlphaThreshold;
    [ObservableProperty] private bool _imageAdjustColorOn;
    [ObservableProperty] private Color _imageAdjustColorValue = Colors.White;

    // Fix right-to-left
    [ObservableProperty] private bool _rtlFixViaUniCode;
    [ObservableProperty] private bool _rtlRemoveUniCode;
    [ObservableProperty] private bool _rtlReverseStartEnd;

    // Beautify time codes
    [ObservableProperty] private bool _beautifyTimeCodesSnapToShotChanges;
    [ObservableProperty] private bool _beautifyTimeCodesUseVideoFrameRate;
    [ObservableProperty] private bool _beautifyTimeCodesUseFixedFrameRate;
    [ObservableProperty] private ObservableCollection<double> _beautifyTimeCodesFrameRates;
    [ObservableProperty] private double _selectedBeautifyTimeCodesFrameRate;

    [ObservableProperty] private bool _snapTimeCodesToFramesUseVideoFrameRate;
    [ObservableProperty] private bool _snapTimeCodesToFramesUseFixedFrameRate;
    [ObservableProperty] private ObservableCollection<double> _snapTimeCodesToFramesFrameRates;
    [ObservableProperty] private double _selectedSnapTimeCodesToFramesFrameRate;

    [ObservableProperty] private bool _convertColorsToDialogRemoveColorTags;
    [ObservableProperty] private bool _convertColorsToDialogAddNewLines;
    [ObservableProperty] private bool _convertColorsToDialogReBreakLines;

    // Bridge gaps - frames in frame mode, like the Bridge gaps dialog (#14959)
    [ObservableProperty] private int _bridgeGapsSmallerThanMsOrFrames;
    [ObservableProperty] private int _bridgeGapsMinGapMsOrFrames;
    [ObservableProperty] private int _bridgeGapsPercentForLeft;

    // Split/break long lines
    [ObservableProperty] private bool _splitBreakSplitLongLines;
    [ObservableProperty] private int _splitBreakSingleLineMaxLength;
    [ObservableProperty] private int _splitBreakMaxNumberOfLines;
    [ObservableProperty] private bool _splitBreakRebalanceLongLines;
    [ObservableProperty] private bool _splitBreakRebalanceOnlyLinesTooLong;
    [ObservableProperty] private int _splitBreakUnbreakLinesShorterThan;

    // ASSA change resolution
    [ObservableProperty] private int _assaChangeResolutionTargetWidth;
    [ObservableProperty] private int _assaChangeResolutionTargetHeight;
    [ObservableProperty] private bool _assaChangeResolutionChangeMargins;
    [ObservableProperty] private bool _assaChangeResolutionChangeFontSize;
    [ObservableProperty] private bool _assaChangeResolutionChangePosition;
    [ObservableProperty] private bool _assaChangeResolutionChangeDrawing;

    // ASSA change style
    [ObservableProperty] private string _assaChangeStyleFromStyle;
    [ObservableProperty] private string _assaChangeStyleToStyle;
    [ObservableProperty] private string _assaChangeStyleImportFileName;
    [ObservableProperty] private string _assaChangeStyleImportedStyleHeader;
    [ObservableProperty] private bool _assaChangeStyleTrimUnusedStyles;

    // ASSA change style properties
    [ObservableProperty] private bool _assaChangeStylePropertiesSetSpacing;
    [ObservableProperty] private decimal _assaChangeStylePropertiesSpacing;
    [ObservableProperty] private bool _assaChangeStylePropertiesSetAlignment;
    [ObservableProperty] private ObservableCollection<DisplayAlignment> _assaChangeStylePropertiesAlignmentOptions;
    [ObservableProperty] private DisplayAlignment? _selectedAssaChangeStylePropertiesAlignment;

    // Merge short lines
    // Embed fonts (ASSA)
    [ObservableProperty] private bool _assaEmbedFontsTrim;

    [ObservableProperty] private int _mergeShortLinesMaxCharacters;
    [ObservableProperty] private int _mergeShortLinesMaxMillisecondsBetweenLines;
    [ObservableProperty] private bool _mergeShortLinesOnlyContinuationLines;

    // Apply duration limits
    [ObservableProperty] private bool _applyDurationLimitsFixMin;
    [ObservableProperty] private int _applyDurationLimitsMinDurationMs;
    [ObservableProperty] private bool _applyDurationLimitsFixMax;
    [ObservableProperty] private int _applyDurationLimitsMaxDurationMs;

    // Sort by
    [ObservableProperty] private ObservableCollection<SortByOption> _sortByOptions;
    [ObservableProperty] private SortByOption? _selectedSortByOption;
    [ObservableProperty] private bool _sortByDescending;

    // Renumber
    [ObservableProperty] private int _renumberStartNumber = 1;

    // Run plugin - only enabled plugins whose manifest says they support batch convert
    [ObservableProperty] private ObservableCollection<string> _runPluginNames = new();
    [ObservableProperty] private string? _selectedRunPluginName;
    [ObservableProperty] private bool _hasRunPlugins;
    private List<InstalledPlugin> _batchPlugins = new();

    // Merge continuation lines
    [ObservableProperty] private int _mergeContinuationLinesMaxMillisecondsBetweenLines = 250;
    [ObservableProperty] private int _mergeContinuationLinesMaxCharacters = 86;

    // Convert actors
    [ObservableProperty] private ObservableCollection<ConvertActorTypeDisplay> _convertActorsFromTypes = new(ConvertActorTypeDisplay.GetTypes());
    [ObservableProperty] private ConvertActorTypeDisplay? _selectedConvertActorsFromType;
    [ObservableProperty] private ObservableCollection<ConvertActorTypeDisplay> _convertActorsToTypes = new(ConvertActorTypeDisplay.GetTypes());
    [ObservableProperty] private ConvertActorTypeDisplay? _selectedConvertActorsToType;
    [ObservableProperty] private bool _convertActorsSetColor;
    [ObservableProperty] private Color _convertActorsColor = Colors.Yellow;
    [ObservableProperty] private bool _convertActorsChangeCasing;
    [ObservableProperty] private int _convertActorsCasingIndex;
    [ObservableProperty] private bool _convertActorsOnlyNames;
    [ObservableProperty] private ObservableCollection<string> _convertActorsCasingOptions = new()
    {
        Se.Language.General.NormalCasing,
        Se.Language.Tools.ChangeCasing.AllUppercase,
        Se.Language.Tools.ChangeCasing.AllLowercase,
        "Proper case",
    };

    // Merge translation with original - 1 = style of the original text, 2 = style of the translation
    [ObservableProperty] private ObservableCollection<string> _mergeTranslationWithOriginalFontNames = new();
    [ObservableProperty] private string _mergeTranslationWithOriginalFontName1 = "Arial";
    [ObservableProperty] private int _mergeTranslationWithOriginalFontSize1 = 20;
    [ObservableProperty] private bool _mergeTranslationWithOriginalBold1;
    [ObservableProperty] private bool _mergeTranslationWithOriginalItalic1;
    [ObservableProperty] private Color _mergeTranslationWithOriginalPrimaryColor1 = Colors.White;
    [ObservableProperty] private Color _mergeTranslationWithOriginalOutlineColor1 = Colors.Black;
    [ObservableProperty] private decimal _mergeTranslationWithOriginalOutlineWidth1 = 2;
    [ObservableProperty] private decimal _mergeTranslationWithOriginalShadowWidth1 = 1;
    [ObservableProperty] private bool _mergeTranslationWithOriginalAlignTop1 = true;
    [ObservableProperty] private string _mergeTranslationWithOriginalFontName2 = "Arial";
    [ObservableProperty] private int _mergeTranslationWithOriginalFontSize2 = 20;
    [ObservableProperty] private bool _mergeTranslationWithOriginalBold2;
    [ObservableProperty] private bool _mergeTranslationWithOriginalItalic2;
    [ObservableProperty] private Color _mergeTranslationWithOriginalPrimaryColor2 = Colors.White;
    [ObservableProperty] private Color _mergeTranslationWithOriginalOutlineColor2 = Colors.Black;
    [ObservableProperty] private decimal _mergeTranslationWithOriginalOutlineWidth2 = 2;
    [ObservableProperty] private decimal _mergeTranslationWithOriginalShadowWidth2 = 1;
    [ObservableProperty] private bool _mergeTranslationWithOriginalAlignTop2;

    // Presets
    [ObservableProperty] private ObservableCollection<string> _presetNames = new();
    [ObservableProperty] private string? _selectedPresetName;
    private bool _isApplyingPreset;

    public Window? Window { get; set; }
    public TableView FileGrid { get; set; } = new();

    public bool OkPressed { get; private set; }
    public ScrollViewer FunctionContainer { get; internal set; }

    private List<BatchConvertItem> _allBatchItems;
    private readonly System.Timers.Timer _filesTimer;
    private bool _isFilesDirty;
    private volatile bool _isClosing;
    public OpenAiAdvancedProfilesViewModel AdvancedProfiles { get; }
    [ObservableProperty] private bool _advancedProfilesVisible;

    private readonly IWindowService _windowService;
    private readonly IFileHelper _fileHelper;
    private readonly IFolderHelper _folderHelper;
    private readonly IBatchConverter _batchConverter;
    private readonly IBatchConvertItemSplitter _batchConvertItemSplitter;
    private readonly IPluginCatalog _pluginCatalog;
    private readonly IPluginRunner _pluginRunner;
    private CancellationToken _cancellationToken;
    private CancellationTokenSource _cancellationTokenSource;

    // True once a batch run in this window has put the SE-managed llama-server to work - the
    // llama.cpp translate engines in local-server mode, or the llama.cpp OCR engine. Gates the
    // shutdown so a cancel never kills a server this window did not start. (#13865)
    private bool _usesLocalLlamaCppServer;
    private CancellationTokenSource _addFilesCancellationTokenSource = new();
    private CancellationTokenSource? _statusClearCts; // supersedes the pending status-clear timer
    private List<string> _encodings;
    private List<string> _targetFormatsWithSettings;

    public BatchConvertViewModel(
        IWindowService windowService,
        IFileHelper fileHelper,
        IBatchConverter batchConverter,
        IFolderHelper folderHelper,
        IBatchConvertItemSplitter batchConvertItemSplitter,
        IPluginCatalog pluginCatalog,
        IPluginRunner pluginRunner)
    {
        _windowService = windowService;
        AdvancedProfiles = new OpenAiAdvancedProfilesViewModel(windowService, () => Window,
            () => (AutoTranslateUrl, AutoTranslateApiKey, AutoTranslateModel),
            profile => (AutoTranslateUrl, AutoTranslateApiKey, AutoTranslateModel) = (profile.Url, profile.ApiKey, profile.Model));
        _fileHelper = fileHelper;
        _batchConverter = batchConverter;
        _folderHelper = folderHelper;
        _batchConvertItemSplitter = batchConvertItemSplitter;
        _pluginCatalog = pluginCatalog;
        _pluginRunner = pluginRunner;
        LoadBatchPlugins();

        _allBatchItems = new List<BatchConvertItem>();
        BatchFunctions = new ObservableCollection<BatchConvertFunction>();
        VisibleBatchFunctions = new ObservableCollection<BatchConvertFunction>();
        FunctionSearchText = string.Empty;

        TargetFormats = new ObservableCollection<string>(SubtitleFormatHelper.GetSubtitleFormatsWithFavoritesAtTop().Select(p => p.Name))
        {
            BatchConverter.FormatAyato,
            BatchConverter.FormatBdnXml,
            BatchConverter.FormatBdnXml8Bit,
            BatchConverter.FormatBluRaySup,
            BatchConverter.FormatCavena890,
            CapMakerPlus.NameOfFormat,
            CheetahCaption.NameOfFormat,
            CheetahCaptionOld.NameOfFormat,
            BatchConverter.FormatCustomTextFormat,
            BatchConverter.FormatDCinemaInterop,
            BatchConverter.FormatDCinemaSmpte2014,
            BatchConverter.FormatDostImage,
            BatchConverter.FormatFcpImage,
            BatchConverter.FormatImagesWithTimeCodesInFileName,
            BatchConverter.FormatPac,
            BatchConverter.FormatPacUnicode,
            BatchConverter.FormatPlainText,
            BatchConverter.FormatVobSub
        };

        FilterItems =
        [
            Se.Language.General.AllFiles,
            Se.Language.Tools.BatchConvert.FileNameContainsDotDotDot,
            Se.Language.Tools.BatchConvert.TrackLanguageContainsDotDotDot,
            Se.Language.Tools.BatchConvert.FormatContainsDotDotDot,
            Se.Language.Tools.BatchConvert.ExtensionIsDotDotDot,
            Se.Language.Tools.BatchConvert.StatusIsError,
            Se.Language.Tools.BatchConvert.ForcedTracksOnly,
        ];
        SelectedFilterItem = FilterItems.FirstOrDefault();
        FilterText = string.Empty;

        DeleteLineNumbers = new ObservableCollection<int>();
        BatchItemsInfo = string.Empty;
        AreControlsEnabled = true;
        AddingFilesStatus = string.Empty;
        ProgressText = string.Empty;
        ActionsSelected = string.Empty;
        DeleteLinesContains = string.Empty;
        OutputFolderLabel = string.Empty;
        OutputFolderLinkLabel = string.Empty;
        OutputEncodingLabel = string.Empty;
        StatusText = string.Empty;
        DeleteActorsOrStyles = string.Empty;
        ChangeCasingOnlyActorsOrStyles = string.Empty;
        OffsetTimeCodesForward = true;
        FunctionContainer = new ScrollViewer();
        FromFrameRates = new ObservableCollection<double>
        {
            23.976,
            24,
            25,
            29.97,
            30,
            48,
            59.94,
            60,
            120,
        };
        ToFrameRates = new ObservableCollection<double>
        {
            23.976,
            24,
            25,
            29.97,
            30,
            48,
            59.94,
            60,
            120,
        };
        BeautifyTimeCodesFrameRates = new ObservableCollection<double>
        {
            23.976,
            24,
            25,
            29.97,
            30,
            48,
            59.94,
            60,
            120,
        };
        SelectedBeautifyTimeCodesFrameRate = BeautifyTimeCodesFrameRates[0];
        BeautifyTimeCodesUseVideoFrameRate = true;

        SnapTimeCodesToFramesFrameRates = new ObservableCollection<double>(BeautifyTimeCodesFrameRates);
        SelectedSnapTimeCodesToFramesFrameRate = SnapTimeCodesToFramesFrameRates[0];
        SnapTimeCodesToFramesUseVideoFrameRate = true;

        AdjustTypes = new ObservableCollection<AdjustDurationDisplay>(AdjustDurationDisplay.ListAll());
        SelectedAdjustType = AdjustTypes.First();

        AlignmentTagOptions = new ObservableCollection<DisplayAlignment>(DisplayAlignment.GetAll());
        SelectedAlignmentTagOption = AlignmentTagOptions[1];

        SortByOptions = new ObservableCollection<SortByOption>
        {
            new("Number", Se.Language.General.Number),
            new("StartTime", Se.Language.General.StartTime),
            new("EndTime", Se.Language.Tools.SortBy.SortByEndTime),
        };
        SelectedSortByOption = SortByOptions[0];

        MergeTranslationWithOriginalFontNames = new ObservableCollection<string>(FontHelper.GetSystemFonts());

        BatchFunctions = new ObservableCollection<BatchConvertFunction>(BatchConvertFunction.List(this));
        BatchFunctions.Single(p => p.Type == BatchConvertFunctionType.MergeTranslationWithOriginal).PropertyChanged += (s, e) =>
        {
            // Asked, never switched silently: the target format may be a deliberate choice
            if (e.PropertyName == nameof(BatchConvertFunction.IsSelected) &&
                s is BatchConvertFunction { IsSelected: true } function &&
                !_isApplyingPreset &&
                Window != null &&
                NeedsTargetFormatQuestion(true, true, SelectedTargetFormat))
            {
                Dispatcher.UIThread.Post(async () =>
                {
                    // Without Advanced Sub Station Alpha the function does nothing useful - cancel unticks it
                    if (!await AskMergeTranslationWithOriginalTargetFormat())
                    {
                        function.IsSelected = false;
                    }
                });
            }
        };
        ApplyFunctionFilter();

        _cancellationTokenSource = new CancellationTokenSource();
        _cancellationToken = _cancellationTokenSource.Token;

        _encodings = EncodingHelper.GetEncodings().Select(p => p.DisplayName).ToList();
        _encodings.Insert(0, EncodingHelper.TryToUseSourceEncoding);

        AutoTranslateModel = string.Empty;
        AutoTranslateUrl = string.Empty;
        AutoTranslateApiKey = string.Empty;
        AutoTranslators =
        [
            new OllamaTranslate(),
            new OllamaAdvancedTranslate(),
            new LibreTranslate(),
            new OpenAiCompatibleTranslate(),
            new OpenAiCompatibleAdvancedTranslate(),
            new LmStudioTranslate(),
            new LmStudioAdvancedTranslate(),
            new LlamaCppTranslate(),
            new LlamaCppAdvancedTranslate(),
            new NoLanguageLeftBehindServe(),
            new NoLanguageLeftBehindApi(),
            new DeepLTranslate(),
            new CrispAsrMadladTranslate(),
        ];
        SelectedAutoTranslator = AutoTranslators[0];

        SelectedFromFrameRate = FromFrameRates[0];
        SelectedToFrameRate = ToFrameRates[1];

        ChangeSpeedPercent = 100;

        AssaChangeResolutionTargetWidth = 1920;
        AssaChangeResolutionTargetHeight = 1080;
        AssaChangeResolutionChangeMargins = true;
        AssaChangeResolutionChangeFontSize = true;
        AssaChangeResolutionChangePosition = true;
        AssaChangeResolutionChangeDrawing = true;

        AssaChangeStyleFromStyle = string.Empty;
        AssaChangeStyleToStyle = string.Empty;
        AssaChangeStyleImportFileName = string.Empty;
        AssaChangeStyleImportedStyleHeader = string.Empty;
        AssaChangeStyleTrimUnusedStyles = false;

        AssaChangeStylePropertiesAlignmentOptions = new ObservableCollection<DisplayAlignment>(DisplayAlignment.GetAll());
        SelectedAssaChangeStylePropertiesAlignment = AssaChangeStylePropertiesAlignmentOptions[1];
        AssaChangeStylePropertiesSetSpacing = true;
        AssaChangeStylePropertiesSpacing = 0;
        AssaChangeStylePropertiesSetAlignment = false;

        FixCommonErrorsProfile = LoadDefaultProfile();

        _targetFormatsWithSettings = new List<string>
        {
            BatchConverter.FormatBdnXml,
            BatchConverter.FormatBdnXml8Bit,
            BatchConverter.FormatBluRaySup,
            BatchConverter.FormatCavena890,
            BatchConverter.FormatCustomTextFormat,
            BatchConverter.FormatDCinemaInterop,
            BatchConverter.FormatDCinemaSmpte2014,
            BatchConverter.FormatDostImage,
            DvbTeletext.NameOfFormat,
            BatchConverter.FormatEbuStl,
            BatchConverter.FormatFcpImage,
            BatchConverter.FormatImagesWithTimeCodesInFileName,
            BatchConverter.FormatPac,
            BatchConverter.FormatPlainText,
            BatchConverter.FormatVobSub,
            new AdvancedSubStationAlpha().Name,
            new DvdStudioPro().Name,
            new DvdStudioProSpace().Name,
            new DvdStudioProSpaceOne().Name,
            new DvdStudioProSpaceOneSemicolon().Name,
        };

        LoadSettings();
        RefreshPresetNames(null);
        FilterComboBoxChanged();
        _filesTimer = new System.Timers.Timer(250);
        _filesTimer.Elapsed += FilesTimerElapsed;
        _filesTimer.Start();
    }

    private void FilesTimerElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        if (_isClosing)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosing)
            {
                return;
            }

            _filesTimer.Stop();

            if (_isFilesDirty)
            {
                _isFilesDirty = false;
                UpdateFilteredFiles();
            }

            // Guard the restart: OnClosingCleanup may have disposed the timer while this posted
            // action was queued, and Start() on a disposed timer throws ObjectDisposedException
            // (no longer swallowed on modern .NET), crashing the UI thread. (#12739)
            if (!_isClosing)
            {
                _filesTimer.Start();
            }
        });
    }

    public void OnClosingCleanup()
    {
        _isClosing = true;
        _filesTimer.StopAndDispose(FilesTimerElapsed);

        // A batch left running after its window is gone keeps writing files with no UI to show it
        // (and would restart the llama-server we are about to kill), so stop it first. (#13865)
        _cancellationTokenSource.Cancel();
        _addFilesCancellationTokenSource.Cancel();
        StopLocalLlamaCppServer();
    }

    /// <summary>
    /// Kills the SE-managed llama-server when a batch run is cancelled or this window closes, so
    /// the model's RAM/VRAM is released right away instead of only at app exit. The Auto-translate
    /// window keeps a finished run's server warm because it has a stop button and shows the server
    /// state; the batch window has neither, so a server left behind here is invisible and
    /// unstoppable (#13865). The next run auto-restarts it.
    /// </summary>
    private void StopLocalLlamaCppServer()
    {
        // The translate leg is known up front (the config names the engine); OCR only decides
        // per file, deep in the converter, so its claim is read back from there - keying it on
        // the OCR engine *setting* killed servers other windows started, for batches that never
        // OCR'd anything (the setting lingers whether or not any input is image-based).
        var usedForOcr = _batchConverter.UsedLocalLlamaCppOcr;
        if ((!_usesLocalLlamaCppServer && !usedForOcr) || !LlamaCppServerManager.IsServerRunning)
        {
            return;
        }

        // Off the UI thread - StopServer kills the process and waits up to 2 s for it to exit.
        _ = Task.Run(LlamaCppServerManager.StopServer);
    }

    /// <summary>
    /// True when <paramref name="config"/> drives the local (SE-managed) llama-server for
    /// translation: the llama.cpp engines unless the user pointed them at their own server.
    /// OCR is not decided here - whether a run OCRs at all depends on the input files, so the
    /// converter reports that itself (<see cref="IBatchConverter.UsedLocalLlamaCppOcr"/>).
    /// </summary>
    private static bool UsesLocalLlamaCppServer(BatchConvertConfig config)
    {
        return config.AutoTranslate.IsActive &&
               config.AutoTranslate.Translator is LlamaCppTranslate or LlamaCppAdvancedTranslate &&
               !Se.Settings.Tools.BatchConvert.LlamaCppUseRemoteServer;
    }

    private void UpdateFilteredFiles()
    {
        BatchItems.Clear();
        foreach (var item in _allBatchItems)
        {
            if (PassesFilter(item))
            {
                BatchItems.Add(item);
            }
        }

        MakeBatchItemsInfo();
    }

    private bool PassesFilter(BatchConvertItem item)
    {
        if (!IsFilterActive)
        {
            return true;
        }

        if (SelectedFilterItem == Se.Language.Tools.BatchConvert.FileNameContainsDotDotDot)
        {
            return item.FileName.Contains(FilterText, StringComparison.InvariantCultureIgnoreCase);
        }

        if (SelectedFilterItem == Se.Language.Tools.BatchConvert.TrackLanguageContainsDotDotDot)
        {
            return item.Format.Contains(FilterText, StringComparison.InvariantCultureIgnoreCase);
        }

        if (SelectedFilterItem == Se.Language.Tools.BatchConvert.FormatContainsDotDotDot)
        {
            return item.Format.Contains(FilterText, StringComparison.InvariantCultureIgnoreCase);
        }

        if (SelectedFilterItem == Se.Language.Tools.BatchConvert.ExtensionIsDotDotDot)
        {
            // ".srt", "srt" or several: "srt, ass"
            var extension = Path.GetExtension(item.FileName).TrimStart('.');
            return FilterText
                .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(p => p.TrimStart('*').TrimStart('.').Equals(extension, StringComparison.OrdinalIgnoreCase));
        }

        if (SelectedFilterItem == Se.Language.Tools.BatchConvert.StatusIsError)
        {
            return IsFailedStatus(item.Status);
        }

        if (SelectedFilterItem == Se.Language.Tools.BatchConvert.ForcedTracksOnly)
        {
            // Only Matroska tracks know about "forced" - see MakeMkvTrackInfoString.
            return item.Format.Contains(" (forced)", StringComparison.Ordinal);
        }

        return true;
    }

    private bool IsFilterActive =>
        IsFilterWithoutText(SelectedFilterItem) ||
        (!string.IsNullOrEmpty(FilterText) &&
         (SelectedFilterItem == Se.Language.Tools.BatchConvert.FileNameContainsDotDotDot ||
          SelectedFilterItem == Se.Language.Tools.BatchConvert.TrackLanguageContainsDotDotDot ||
          SelectedFilterItem == Se.Language.Tools.BatchConvert.FormatContainsDotDotDot ||
          SelectedFilterItem == Se.Language.Tools.BatchConvert.ExtensionIsDotDotDot));

    private static bool IsFilterWithoutText(string? filterItem) =>
        filterItem == Se.Language.Tools.BatchConvert.StatusIsError ||
        filterItem == Se.Language.Tools.BatchConvert.ForcedTracksOnly;

    /// <summary>
    /// True for a status a run left behind on a file it could not convert: an error, or a message
    /// like "No subtitles found" - anything but not-run-yet, converted or cancelled.
    /// </summary>
    private static bool IsFailedStatus(string? status)
    {
        return !string.IsNullOrEmpty(status) &&
               status != "-" &&
               status != Se.Language.General.Converted &&
               status != Se.Language.General.Cancelled;
    }

    // Appends just-parsed items to the visible grid (respecting the active filter) so files show
    // up incrementally as they load. Must run on the UI thread.
    private void AddFilteredItems(IEnumerable<BatchConvertItem> items)
    {
        foreach (var item in items)
        {
            if (PassesFilter(item))
            {
                BatchItems.Add(item);
            }
        }
    }

    private static FixCommonErrors.ProfileDisplayItem LoadDefaultProfile()
    {
        var profiles = Se.Settings.Tools.FixCommonErrors.Profiles;
        var displayProfiles = new List<FixCommonErrors.ProfileDisplayItem>();
        var defaultName = Se.Settings.Tools.FixCommonErrors.LastProfileName;
        var allFixRules = FixCommonErrorsViewModel.MakeRules();

        foreach (var setting in profiles)
        {
            var profile = new FixCommonErrors.ProfileDisplayItem
            {
                Name = setting.ProfileName,
                FixRules = new ObservableCollection<FixRuleDisplayItem>(allFixRules.Select(rule => new FixRuleDisplayItem(rule)
                {
                    IsSelected = setting.SelectedRules.Contains(rule.FixCommonErrorFunctionName)
                }))
            };

            if (defaultName == profile.Name)
            {
                return profile;
            }

            displayProfiles.Add(profile);
        }

        return displayProfiles.First();
    }

    internal void StoreTranslationLanguages(SeBatchConvert settings)
    {
        settings.AutoTranslateEngine = SelectedAutoTranslator.Name;
        settings.AutoTranslateSourceLanguage = SelectedSourceLanguage?.Code ?? "auto";
        settings.AutoTranslateTargetLanguage = SelectedTargetLanguage?.Code ?? "en";
        settings.AutoTranslateExtraTargetLanguages = string.Join(",", GetExtraTargetLanguages().Select(p => p.Code));
    }

    private void SaveSettings()
    {
        Se.Settings.Tools.BatchConvert.TargetFormat = SelectedTargetFormat ?? TargetFormats.First();

        Se.Settings.Tools.BatchConvert.ActiveFunctions = BatchFunctions
            .Where(p => p.IsSelected)
            .Select(p => p.Type.ToString())
            .ToArray();

        Se.Settings.Tools.BatchConvert.LastFilterItem = SelectedFilterItem ?? string.Empty;

        Se.Settings.Tools.BatchConvert.AdjustVia = SelectedAdjustType.Name;
        Se.Settings.Tools.BatchConvert.AdjustMaxCps = AdjustRecalculateMaxCharacterPerSecond;
        Se.Settings.Tools.BatchConvert.AdjustOptimalCps = AdjustRecalculateOptimalCharacterPerSecond;
        Se.Settings.Tools.BatchConvert.AdjustDurationFixedMilliseconds = (int)AdjustFixed;
        Se.Settings.Tools.BatchConvert.AdjustDurationSeconds = AdjustSeconds;
        Se.Settings.Tools.BatchConvert.AdjustDurationPercentage = AdjustPercent;

        StoreTranslationLanguages(Se.Settings.Tools.BatchConvert);
        Se.Settings.Tools.BatchConvert.LlamaCppUseRemoteServer = LlamaCppUseRemoteServer;

        // Change casing
        if (NormalCasing)
        {
            Se.Settings.Tools.BatchConvert.ChangeCasingType = "Normal";
        }
        else if (FixNamesOnly)
        {
            Se.Settings.Tools.BatchConvert.ChangeCasingType = "FixNamesOnly";
        }
        else if (AllUppercase)
        {
            Se.Settings.Tools.BatchConvert.ChangeCasingType = "AllUppercase";
        }
        else if (AllLowercase)
        {
            Se.Settings.Tools.BatchConvert.ChangeCasingType = "AllLowercase";
        }

        Se.Settings.Tools.BatchConvert.NormalCasingFixNames = NormalCasingFixNames;
        Se.Settings.Tools.BatchConvert.NormalCasingOnlyUpper = NormalCasingOnlyUpper;
        Se.Settings.Tools.BatchConvert.ChangeCasingOnlyActorsOrStyles = ChangeCasingOnlyActorsOrStyles ?? string.Empty;

        // Offset time codes
        Se.Settings.Tools.BatchConvert.OffsetTimeCodesMilliseconds = OffsetTimeCodesTime.TotalMilliseconds;
        Se.Settings.Tools.BatchConvert.OffsetTimeCodesForward = OffsetTimeCodesForward;

        // Change frame rate
        Se.Settings.Tools.BatchConvert.ChangeFrameRateFrom = SelectedFromFrameRate;
        Se.Settings.Tools.BatchConvert.ChangeFrameRateTo = SelectedToFrameRate;

        // Change speed
        Se.Settings.Tools.BatchConvert.ChangeSpeedPercent = ChangeSpeedPercent;

        // Merge lines with same text / same time codes (shared with the standalone dialogs)
        Se.Settings.Tools.MergeSameText.MaxMillisecondsBetweenLines = MergeSameTextMaxMillisecondsBetweenLines;
        Se.Settings.Tools.MergeSameText.IncludeIncrementingLines = MergeSameTextIncludeIncrementingLines;
        Se.Settings.Tools.MergeSameText.IncludeRollUpCaptions = MergeSameTextIncludeRollUpCaptions;
        Se.Settings.Tools.MergeSameTimeCode.MaxMillisecondsDifference = MergeSameTimeMaxMillisecondsDifference;
        Se.Settings.Tools.MergeSameTimeCode.MergeDialog = MergeSameTimeMergeDialog;
        Se.Settings.Tools.MergeSameTimeCode.AutoBreak = MergeSameTimeAutoBreak;

        // Delete lines
        Se.Settings.Tools.BatchConvert.DeleteXFirstLines = DeleteXFirstLines;
        Se.Settings.Tools.BatchConvert.DeleteXLastLines = DeleteXLastLines;
        Se.Settings.Tools.BatchConvert.DeleteLinesContains = DeleteLinesContains ?? string.Empty;
        Se.Settings.Tools.BatchConvert.DeleteActorsOrStyles = DeleteActorsOrStyles ?? string.Empty;

        // Add formatting
        Se.Settings.Tools.BatchConvert.FormattingAddItalic = FormattingAddItalic;
        Se.Settings.Tools.BatchConvert.FormattingAddBold = FormattingAddBold;
        Se.Settings.Tools.BatchConvert.FormattingAddUnderline = FormattingAddUnderline;
        Se.Settings.Tools.BatchConvert.FormattingAddAlignmentTag = FormattingAddAlignmentTag;
        Se.Settings.Tools.BatchConvert.FormattingAddAlignmentTagOption = SelectedAlignmentTagOption?.Code ?? "an2";
        Se.Settings.Tools.BatchConvert.FormattingAddColor = FormattingAddColor;
        Se.Settings.Tools.BatchConvert.FormattingAddColorValue = FormattingAddColorValue.ToString();

        // Remove line breaks
        Se.Settings.Tools.BatchConvert.RemoveLineBreaksOnlyShortLines = RemoveLineBreaksOnlyShortLines;

        // ASSA change resolution
        Se.Settings.Tools.BatchConvert.AssaChangeResolutionTargetWidth = AssaChangeResolutionTargetWidth;
        Se.Settings.Tools.BatchConvert.AssaChangeResolutionTargetHeight = AssaChangeResolutionTargetHeight;
        Se.Settings.Tools.BatchConvert.AssaChangeResolutionChangeMargins = AssaChangeResolutionChangeMargins;
        Se.Settings.Tools.BatchConvert.AssaChangeResolutionChangeFontSize = AssaChangeResolutionChangeFontSize;
        Se.Settings.Tools.BatchConvert.AssaChangeResolutionChangePosition = AssaChangeResolutionChangePosition;
        Se.Settings.Tools.BatchConvert.AssaChangeResolutionChangeDrawing = AssaChangeResolutionChangeDrawing;

        // ASSA change style
        Se.Settings.Tools.BatchConvert.AssaChangeStyleFromStyle = AssaChangeStyleFromStyle ?? string.Empty;
        Se.Settings.Tools.BatchConvert.AssaChangeStyleToStyle = AssaChangeStyleToStyle ?? string.Empty;
        Se.Settings.Tools.BatchConvert.AssaChangeStyleTrimUnusedStyles = AssaChangeStyleTrimUnusedStyles;

        // ASSA change style properties
        Se.Settings.Tools.BatchConvert.AssaChangeStylePropertiesSetSpacing = AssaChangeStylePropertiesSetSpacing;
        Se.Settings.Tools.BatchConvert.AssaChangeStylePropertiesSpacing = AssaChangeStylePropertiesSpacing;
        Se.Settings.Tools.BatchConvert.AssaChangeStylePropertiesSetAlignment = AssaChangeStylePropertiesSetAlignment;
        Se.Settings.Tools.BatchConvert.AssaChangeStylePropertiesAlignment = SelectedAssaChangeStylePropertiesAlignment?.Code ?? "an2";

        // Embed fonts
        Se.Settings.Tools.BatchConvert.AssaEmbedFontsTrim = AssaEmbedFontsTrim;

        // Merge short lines
        Se.Settings.Tools.BatchConvert.MergeShortLinesMaxCharacters = MergeShortLinesMaxCharacters;
        Se.Settings.Tools.BatchConvert.MergeShortLinesMaxMillisecondsBetweenLines = MergeShortLinesMaxMillisecondsBetweenLines;
        Se.Settings.Tools.BatchConvert.MergeShortLinesOnlyContinuationLines = MergeShortLinesOnlyContinuationLines;

        // Apply duration limits
        Se.Settings.Tools.BatchConvert.ApplyDurationLimitsFixMinDuration = ApplyDurationLimitsFixMin;
        Se.Settings.Tools.BatchConvert.ApplyDurationLimitsMinDurationMs = ApplyDurationLimitsMinDurationMs;
        Se.Settings.Tools.BatchConvert.ApplyDurationLimitsFixMaxDuration = ApplyDurationLimitsFixMax;
        Se.Settings.Tools.BatchConvert.ApplyDurationLimitsMaxDurationMs = ApplyDurationLimitsMaxDurationMs;

        // Sort by
        Se.Settings.Tools.BatchConvert.SortBy = SelectedSortByOption?.Key ?? "Number";
        Se.Settings.Tools.BatchConvert.SortByDescending = SortByDescending;

        // Beautify time codes
        Se.Settings.Tools.BatchConvert.BeautifyTimeCodesSnapToShotChanges = BeautifyTimeCodesSnapToShotChanges;
        Se.Settings.Tools.BatchConvert.BeautifyTimeCodesUseFixedFrameRate = BeautifyTimeCodesUseFixedFrameRate;
        Se.Settings.Tools.BatchConvert.BeautifyTimeCodesFixedFrameRate = SelectedBeautifyTimeCodesFrameRate;

        // Formatting
        Se.Settings.Tools.BatchConvert.FixMarkup = MarkupOptions.Selected;

        Se.Settings.Tools.BatchConvert.FormattingRemoveAll = FormattingRemoveAll;
        Se.Settings.Tools.BatchConvert.FormattingRemoveItalic = FormattingRemoveItalic;
        Se.Settings.Tools.BatchConvert.FormattingRemoveBold = FormattingRemoveBold;
        Se.Settings.Tools.BatchConvert.FormattingRemoveUnderline = FormattingRemoveUnderline;
        Se.Settings.Tools.BatchConvert.FormattingRemoveFontTags = FormattingRemoveFontTags;
        Se.Settings.Tools.BatchConvert.FormattingRemoveFontSize = FormattingRemoveFontSize;
        Se.Settings.Tools.BatchConvert.FormattingRemoveAlignmentTags = FormattingRemoveAlignmentTags;
        Se.Settings.Tools.BatchConvert.FormattingRemoveColorTags = FormattingRemoveColors;

        // Snap time codes to frames
        Se.Settings.Tools.BatchConvert.SnapTimeCodesToFramesUseFixedFrameRate = SnapTimeCodesToFramesUseFixedFrameRate;
        Se.Settings.Tools.BatchConvert.SnapTimeCodesToFramesFixedFrameRate = SelectedSnapTimeCodesToFramesFrameRate;

        // Convert colors to dialog
        Se.Settings.Tools.BatchConvert.ConvertColorsToDialogRemoveColorTags = ConvertColorsToDialogRemoveColorTags;
        Se.Settings.Tools.BatchConvert.ConvertColorsToDialogAddNewLines = ConvertColorsToDialogAddNewLines;
        Se.Settings.Tools.BatchConvert.ConvertColorsToDialogReBreakLines = ConvertColorsToDialogReBreakLines;

        // Renumber
        Se.Settings.Tools.BatchConvert.RenumberStartNumber = RenumberStartNumber;

        // Run plugin - keep the saved name when the plugin is (temporarily) not installed
        if (SelectedRunPluginName != null)
        {
            Se.Settings.Tools.BatchConvert.RunPluginName = SelectedRunPluginName;
        }

        // Merge continuation lines
        Se.Settings.Tools.BatchConvert.MergeContinuationLinesMaxGapMs = MergeContinuationLinesMaxMillisecondsBetweenLines;
        Se.Settings.Tools.BatchConvert.MergeContinuationLinesMaxCharacters = MergeContinuationLinesMaxCharacters;

        // Convert actors
        Se.Settings.Tools.BatchConvert.ConvertActorsFromType = SelectedConvertActorsFromType?.Type.ToString() ?? string.Empty;
        Se.Settings.Tools.BatchConvert.ConvertActorsToType = SelectedConvertActorsToType?.Type.ToString() ?? string.Empty;
        Se.Settings.Tools.BatchConvert.ConvertActorsSetColor = ConvertActorsSetColor;
        Se.Settings.Tools.BatchConvert.ConvertActorsColor = ConvertActorsColor.FromColorToHex();
        Se.Settings.Tools.BatchConvert.ConvertActorsChangeCasing = ConvertActorsChangeCasing;
        Se.Settings.Tools.BatchConvert.ConvertActorsCasingType = ConvertActorsCasingIndex;
        Se.Settings.Tools.BatchConvert.ConvertActorsOnlyNames = ConvertActorsOnlyNames;

        // Merge translation with original
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalFontName1 = MergeTranslationWithOriginalFontName1;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalFontSize1 = MergeTranslationWithOriginalFontSize1;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalBold1 = MergeTranslationWithOriginalBold1;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalItalic1 = MergeTranslationWithOriginalItalic1;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalPrimaryColor1 = MergeTranslationWithOriginalPrimaryColor1.FromColorToHex();
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalOutlineColor1 = MergeTranslationWithOriginalOutlineColor1.FromColorToHex();
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalOutlineWidth1 = MergeTranslationWithOriginalOutlineWidth1;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalShadowWidth1 = MergeTranslationWithOriginalShadowWidth1;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalAlignTop1 = MergeTranslationWithOriginalAlignTop1;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalFontName2 = MergeTranslationWithOriginalFontName2;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalFontSize2 = MergeTranslationWithOriginalFontSize2;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalBold2 = MergeTranslationWithOriginalBold2;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalItalic2 = MergeTranslationWithOriginalItalic2;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalPrimaryColor2 = MergeTranslationWithOriginalPrimaryColor2.FromColorToHex();
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalOutlineColor2 = MergeTranslationWithOriginalOutlineColor2.FromColorToHex();
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalOutlineWidth2 = MergeTranslationWithOriginalOutlineWidth2;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalShadowWidth2 = MergeTranslationWithOriginalShadowWidth2;
        Se.Settings.Tools.BatchConvert.MergeTranslationWithOriginalAlignTop2 = MergeTranslationWithOriginalAlignTop2;

        // Adjust image brightness/alpha/color
        Se.Settings.Tools.BatchConvert.ImageAdjustBrightnessOn = ImageAdjustBrightnessOn;
        Se.Settings.Tools.BatchConvert.ImageAdjustBrightness = ImageAdjustBrightness;
        Se.Settings.Tools.BatchConvert.ImageAdjustContrast = ImageAdjustContrast;
        Se.Settings.Tools.BatchConvert.ImageAdjustGamma = ImageAdjustGamma;
        Se.Settings.Tools.BatchConvert.ImageAdjustAlphaOn = ImageAdjustAlphaOn;
        Se.Settings.Tools.BatchConvert.ImageAdjustAlpha = ImageAdjustAlpha;
        Se.Settings.Tools.BatchConvert.ImageAdjustAlphaThreshold = ImageAdjustAlphaThreshold;
        Se.Settings.Tools.BatchConvert.ImageAdjustColorOn = ImageAdjustColorOn;
        Se.Settings.Tools.BatchConvert.ImageAdjustColorValue = ImageAdjustColorValue.ToString();

        // Fix right-to-left
        if (RtlFixViaUniCode)
        {
            Se.Settings.Tools.BatchConvert.FixRtlMode = "FixViaUnicode";
        }
        else if (RtlRemoveUniCode)
        {
            Se.Settings.Tools.BatchConvert.FixRtlMode = "RemoveUnicode";
        }
        else
        {
            Se.Settings.Tools.BatchConvert.FixRtlMode = "ReverseStartEnd";
        }

        // These were read in LoadSettings but never written back, so every number the user typed
        // into the bridge-gaps, min-gap and split/break function panels was discarded on close.
        // They go to the same keys the dedicated dialogs use.
        Se.Settings.Tools.BridgeGaps.SetBridgeGapsSmallerThan(BridgeGapsSmallerThanMsOrFrames, Se.Settings.General.UseFrameMode);
        Se.Settings.Tools.BridgeGaps.SetMinGap(BridgeGapsMinGapMsOrFrames, Se.Settings.General.UseFrameMode);
        Se.Settings.Tools.BridgeGaps.PercentForLeft = BridgeGapsPercentForLeft;
        Se.Settings.Tools.ApplyMinGapMilliseconds = MinGapMs;
        Se.Settings.Tools.SplitRebalanceLongLinesSplit = SplitBreakSplitLongLines;
        Se.Settings.Tools.SplitRebalanceLongLinesRebalance = SplitBreakRebalanceLongLines;
        Se.Settings.Tools.SplitRebalanceLongLinesSingleLineMaxLength = SplitBreakSingleLineMaxLength;
        Se.Settings.Tools.SplitRebalanceLongLinesMaxNumberOfLines = SplitBreakMaxNumberOfLines;
        Se.Settings.Tools.SplitRebalanceLongLinesRebalanceOnlyTooLong = SplitBreakRebalanceOnlyLinesTooLong;
        Se.Settings.Tools.SplitRebalanceLongLinesUnbreakShorterThan = SplitBreakUnbreakLinesShorterThan;

        Se.SaveSettings();
    }

    // Like Merge two subtitles: a font that is not installed falls back to the first system font.
    private string ResolveMergeTranslationWithOriginalFontName(string? name)
    {
        if (!string.IsNullOrEmpty(name) && MergeTranslationWithOriginalFontNames.Contains(name))
        {
            return name;
        }

        return MergeTranslationWithOriginalFontNames.FirstOrDefault() ?? "Arial";
    }

    private void LoadSettings()
    {
        var targetFormat = TargetFormats.FirstOrDefault(p => p == Se.Settings.Tools.BatchConvert.TargetFormat);
        if (targetFormat == null)
        {
            targetFormat = TargetFormats.First();
        }

        SelectedTargetFormat = targetFormat;

        SelectedAdjustType = AdjustTypes.First();
        foreach (var adjustType in AdjustTypes)
        {
            if (adjustType.Name == Se.Settings.Tools.BatchConvert.AdjustVia)
            {
                SelectedAdjustType = adjustType;
                break;
            }
        }

        var filterItem = FilterItems.FirstOrDefault(p => p == Se.Settings.Tools.BatchConvert.LastFilterItem);
        if (filterItem != null)
        {
            SelectedFilterItem = filterItem;
        }

        AdjustRecalculateMaxCharacterPerSecond = Se.Settings.Tools.BatchConvert.AdjustMaxCps;
        AdjustRecalculateOptimalCharacterPerSecond = Se.Settings.Tools.BatchConvert.AdjustOptimalCps;
        AdjustFixed = Se.Settings.Tools.BatchConvert.AdjustDurationFixedMilliseconds;
        AdjustSeconds = Se.Settings.Tools.BatchConvert.AdjustDurationSeconds;
        AdjustPercent = Se.Settings.Tools.BatchConvert.AdjustDurationPercentage;

        var translator = AutoTranslators.FirstOrDefault(p => p.Name == Se.Settings.Tools.BatchConvert.AutoTranslateEngine);
        if (translator != null)
        {
            SelectedAutoTranslator = translator;
        }

        var batchEngine = Se.Settings.Tools.BatchConvert.AutoTranslateEngine;
        var sourceLanguage = AutoTranslateViewModel.FindBatchConvertLanguage(SourceLanguages, Se.Settings.Tools.BatchConvert.AutoTranslateSourceLanguage, batchEngine);
        if (sourceLanguage != null)
        {
            SelectedSourceLanguage = sourceLanguage;
        }

        SelectedTargetLanguage = AutoTranslateViewModel.FindDefaultTargetLanguage(
            TargetLanguages,
            SelectedSourceLanguage,
            Se.Settings.AutoTranslate.AutoTranslateLastTarget,
            Se.Language.CultureName,
            savedProviderName: Se.Settings.AutoTranslate.AutoTranslateLastName);
        var targetLanguage = AutoTranslateViewModel.FindBatchConvertLanguage(TargetLanguages, Se.Settings.Tools.BatchConvert.AutoTranslateTargetLanguage, batchEngine);
        if (targetLanguage != null)
        {
            SelectedTargetLanguage = targetLanguage;
        }

        SetExtraTargetLanguages((Se.Settings.Tools.BatchConvert.AutoTranslateExtraTargetLanguages ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        // Change casing
        if (Se.Settings.Tools.BatchConvert.ChangeCasingType == "Normal")
        {
            NormalCasing = true;
        }
        else if (Se.Settings.Tools.BatchConvert.ChangeCasingType == "FixNamesOnly")
        {
            FixNamesOnly = true;
        }
        else if (Se.Settings.Tools.BatchConvert.ChangeCasingType == "AllUppercase")
        {
            AllUppercase = true;
        }
        else if (Se.Settings.Tools.BatchConvert.ChangeCasingType == "AllLowercase")
        {
            AllLowercase = true;
        }

        NormalCasingFixNames = Se.Settings.Tools.BatchConvert.NormalCasingFixNames;
        NormalCasingOnlyUpper = Se.Settings.Tools.BatchConvert.NormalCasingOnlyUpper;
        ChangeCasingOnlyActorsOrStyles = Se.Settings.Tools.BatchConvert.ChangeCasingOnlyActorsOrStyles ?? string.Empty;

        UpdateOutputProperties();

        MergeSameTextMaxMillisecondsBetweenLines = Se.Settings.Tools.MergeSameText.MaxMillisecondsBetweenLines;
        MergeSameTextIncludeIncrementingLines = Se.Settings.Tools.MergeSameText.IncludeIncrementingLines;
        MergeSameTextIncludeRollUpCaptions = Se.Settings.Tools.MergeSameText.IncludeRollUpCaptions;

        MergeSameTimeMaxMillisecondsDifference = Se.Settings.Tools.MergeSameTimeCode.MaxMillisecondsDifference;
        MergeSameTimeMergeDialog = Se.Settings.Tools.MergeSameTimeCode.MergeDialog;
        MergeSameTimeAutoBreak = Se.Settings.Tools.MergeSameTimeCode.AutoBreak;

        if (Se.Settings.Tools.BatchConvert.FixRtlMode == "FixViaUnicode")
        {
            RtlFixViaUniCode = true;
        }
        else if (Se.Settings.Tools.BatchConvert.FixRtlMode == "RemoveUnicode")
        {
            RtlRemoveUniCode = true;
        }
        else
        {
            RtlReverseStartEnd = true;
        }

        BridgeGapsSmallerThanMsOrFrames = Se.Settings.Tools.BridgeGaps.GetBridgeGapsSmallerThan(Se.Settings.General.UseFrameMode);
        BridgeGapsMinGapMsOrFrames = Se.Settings.Tools.BridgeGaps.GetMinGap(Se.Settings.General.UseFrameMode);
        BridgeGapsPercentForLeft = Se.Settings.Tools.BridgeGaps.PercentForLeft;

        // "Apply minimum gap" was never loaded. Its editor passes the saved value only as the
        // converter's DefaultValue, which a non-nullable int can never reach, so the box opened at
        // 0 and the function inserted no gap at all.
        MinGapMs = Se.Settings.Tools.ApplyMinGapMilliseconds;

        MarkupOptions.Load(Se.Settings.Tools.BatchConvert.FixMarkup);
        FormattingRemoveAll = Se.Settings.Tools.BatchConvert.FormattingRemoveAll;
        FormattingRemoveItalic = Se.Settings.Tools.BatchConvert.FormattingRemoveItalic;
        FormattingRemoveBold = Se.Settings.Tools.BatchConvert.FormattingRemoveBold;
        FormattingRemoveUnderline = Se.Settings.Tools.BatchConvert.FormattingRemoveUnderline;
        FormattingRemoveFontTags = Se.Settings.Tools.BatchConvert.FormattingRemoveFontTags;
        FormattingRemoveFontSize = Se.Settings.Tools.BatchConvert.FormattingRemoveFontSize;
        FormattingRemoveAlignmentTags = Se.Settings.Tools.BatchConvert.FormattingRemoveAlignmentTags;
        FormattingRemoveColors = Se.Settings.Tools.BatchConvert.FormattingRemoveColorTags;

        BeautifyTimeCodesSnapToShotChanges = Se.Settings.Tools.BatchConvert.BeautifyTimeCodesSnapToShotChanges;
        BeautifyTimeCodesUseFixedFrameRate = Se.Settings.Tools.BatchConvert.BeautifyTimeCodesUseFixedFrameRate;
        BeautifyTimeCodesUseVideoFrameRate = !BeautifyTimeCodesUseFixedFrameRate;
        var beautifyRate = BeautifyTimeCodesFrameRates.FirstOrDefault(p => Math.Abs(p - Se.Settings.Tools.BatchConvert.BeautifyTimeCodesFixedFrameRate) < 0.001);
        if (beautifyRate > 0)
        {
            SelectedBeautifyTimeCodesFrameRate = beautifyRate;
        }

        // Snap time codes to frames
        SnapTimeCodesToFramesUseFixedFrameRate = Se.Settings.Tools.BatchConvert.SnapTimeCodesToFramesUseFixedFrameRate;
        SnapTimeCodesToFramesUseVideoFrameRate = !SnapTimeCodesToFramesUseFixedFrameRate;
        var snapRate = SnapTimeCodesToFramesFrameRates.FirstOrDefault(p => Math.Abs(p - Se.Settings.Tools.BatchConvert.SnapTimeCodesToFramesFixedFrameRate) < 0.001);
        if (snapRate > 0)
        {
            SelectedSnapTimeCodesToFramesFrameRate = snapRate;
        }

        // Convert colors to dialog
        ConvertColorsToDialogRemoveColorTags = Se.Settings.Tools.BatchConvert.ConvertColorsToDialogRemoveColorTags;
        ConvertColorsToDialogAddNewLines = Se.Settings.Tools.BatchConvert.ConvertColorsToDialogAddNewLines;
        ConvertColorsToDialogReBreakLines = Se.Settings.Tools.BatchConvert.ConvertColorsToDialogReBreakLines;

        // Renumber
        RenumberStartNumber = Se.Settings.Tools.BatchConvert.RenumberStartNumber;

        // Run plugin
        SelectedRunPluginName = RunPluginNames.FirstOrDefault(p => p == Se.Settings.Tools.BatchConvert.RunPluginName)
                                ?? RunPluginNames.FirstOrDefault();

        // Merge continuation lines - max characters 0 = max line length x max number of lines, like the dialog
        MergeContinuationLinesMaxMillisecondsBetweenLines = Se.Settings.Tools.BatchConvert.MergeContinuationLinesMaxGapMs;
        MergeContinuationLinesMaxCharacters = Se.Settings.Tools.BatchConvert.MergeContinuationLinesMaxCharacters > 0
            ? Se.Settings.Tools.BatchConvert.MergeContinuationLinesMaxCharacters
            : Se.Settings.General.SubtitleLineMaximumLength * Se.Settings.General.MaxNumberOfLines;

        // Convert actors
        SelectedConvertActorsFromType = ConvertActorsFromTypes.FirstOrDefault(p => p.Type.ToString() == Se.Settings.Tools.BatchConvert.ConvertActorsFromType) ?? ConvertActorsFromTypes.First();
        SelectedConvertActorsToType = ConvertActorsToTypes.FirstOrDefault(p => p.Type.ToString() == Se.Settings.Tools.BatchConvert.ConvertActorsToType) ?? ConvertActorsToTypes.Last();
        ConvertActorsSetColor = Se.Settings.Tools.BatchConvert.ConvertActorsSetColor;
        if (!string.IsNullOrEmpty(Se.Settings.Tools.BatchConvert.ConvertActorsColor))
        {
            ConvertActorsColor = Se.Settings.Tools.BatchConvert.ConvertActorsColor.FromHexToColor();
        }
        ConvertActorsChangeCasing = Se.Settings.Tools.BatchConvert.ConvertActorsChangeCasing;
        ConvertActorsCasingIndex = Math.Clamp(Se.Settings.Tools.BatchConvert.ConvertActorsCasingType, 0, ConvertActorsCasingOptions.Count - 1);
        ConvertActorsOnlyNames = Se.Settings.Tools.BatchConvert.ConvertActorsOnlyNames;

        // Merge translation with original
        var mergeSettings = Se.Settings.Tools.BatchConvert;
        MergeTranslationWithOriginalFontName1 = ResolveMergeTranslationWithOriginalFontName(mergeSettings.MergeTranslationWithOriginalFontName1);
        MergeTranslationWithOriginalFontSize1 = mergeSettings.MergeTranslationWithOriginalFontSize1;
        MergeTranslationWithOriginalBold1 = mergeSettings.MergeTranslationWithOriginalBold1;
        MergeTranslationWithOriginalItalic1 = mergeSettings.MergeTranslationWithOriginalItalic1;
        if (!string.IsNullOrEmpty(mergeSettings.MergeTranslationWithOriginalPrimaryColor1))
        {
            MergeTranslationWithOriginalPrimaryColor1 = mergeSettings.MergeTranslationWithOriginalPrimaryColor1.FromHexToColor();
        }
        if (!string.IsNullOrEmpty(mergeSettings.MergeTranslationWithOriginalOutlineColor1))
        {
            MergeTranslationWithOriginalOutlineColor1 = mergeSettings.MergeTranslationWithOriginalOutlineColor1.FromHexToColor();
        }
        MergeTranslationWithOriginalOutlineWidth1 = mergeSettings.MergeTranslationWithOriginalOutlineWidth1;
        MergeTranslationWithOriginalShadowWidth1 = mergeSettings.MergeTranslationWithOriginalShadowWidth1;
        MergeTranslationWithOriginalAlignTop1 = mergeSettings.MergeTranslationWithOriginalAlignTop1;
        MergeTranslationWithOriginalFontName2 = ResolveMergeTranslationWithOriginalFontName(mergeSettings.MergeTranslationWithOriginalFontName2);
        MergeTranslationWithOriginalFontSize2 = mergeSettings.MergeTranslationWithOriginalFontSize2;
        MergeTranslationWithOriginalBold2 = mergeSettings.MergeTranslationWithOriginalBold2;
        MergeTranslationWithOriginalItalic2 = mergeSettings.MergeTranslationWithOriginalItalic2;
        if (!string.IsNullOrEmpty(mergeSettings.MergeTranslationWithOriginalPrimaryColor2))
        {
            MergeTranslationWithOriginalPrimaryColor2 = mergeSettings.MergeTranslationWithOriginalPrimaryColor2.FromHexToColor();
        }
        if (!string.IsNullOrEmpty(mergeSettings.MergeTranslationWithOriginalOutlineColor2))
        {
            MergeTranslationWithOriginalOutlineColor2 = mergeSettings.MergeTranslationWithOriginalOutlineColor2.FromHexToColor();
        }
        MergeTranslationWithOriginalOutlineWidth2 = mergeSettings.MergeTranslationWithOriginalOutlineWidth2;
        MergeTranslationWithOriginalShadowWidth2 = mergeSettings.MergeTranslationWithOriginalShadowWidth2;
        MergeTranslationWithOriginalAlignTop2 = mergeSettings.MergeTranslationWithOriginalAlignTop2;

        // Prefer this tool's own saved values over the app-wide rules, exactly as the dedicated
        // split/break dialog does - otherwise the numbers typed here reset on every open (and
        // writing them back to General.* would silently change a global setting).
        SplitBreakSingleLineMaxLength = Se.Settings.Tools.SplitRebalanceLongLinesSingleLineMaxLength > 0
            ? Se.Settings.Tools.SplitRebalanceLongLinesSingleLineMaxLength
            : Se.Settings.General.SubtitleLineMaximumLength;
        SplitBreakMaxNumberOfLines = Se.Settings.Tools.SplitRebalanceLongLinesMaxNumberOfLines > 0
            ? Se.Settings.Tools.SplitRebalanceLongLinesMaxNumberOfLines
            : Se.Settings.General.MaxNumberOfLines;
        SplitBreakSplitLongLines = Se.Settings.Tools.SplitRebalanceLongLinesSplit;
        SplitBreakRebalanceLongLines = Se.Settings.Tools.SplitRebalanceLongLinesRebalance;
        SplitBreakRebalanceOnlyLinesTooLong = Se.Settings.Tools.SplitRebalanceLongLinesRebalanceOnlyTooLong;
        SplitBreakUnbreakLinesShorterThan = Se.Settings.Tools.SplitRebalanceLongLinesUnbreakShorterThan > 0
            ? Se.Settings.Tools.SplitRebalanceLongLinesUnbreakShorterThan
            : Se.Settings.General.UnbreakLinesShorterThan;

        // Offset time codes
        OffsetTimeCodesTime = TimeSpan.FromMilliseconds(Se.Settings.Tools.BatchConvert.OffsetTimeCodesMilliseconds);
        OffsetTimeCodesForward = Se.Settings.Tools.BatchConvert.OffsetTimeCodesForward;
        OffsetTimeCodesBack = !OffsetTimeCodesForward;

        // Change frame rate — match against the available list so binding picks up the value.
        var fromRate = FromFrameRates.FirstOrDefault(p => Math.Abs(p - Se.Settings.Tools.BatchConvert.ChangeFrameRateFrom) < 0.001);
        if (fromRate > 0)
        {
            SelectedFromFrameRate = fromRate;
        }
        var toRate = ToFrameRates.FirstOrDefault(p => Math.Abs(p - Se.Settings.Tools.BatchConvert.ChangeFrameRateTo) < 0.001);
        if (toRate > 0)
        {
            SelectedToFrameRate = toRate;
        }

        // Change speed
        ChangeSpeedPercent = Se.Settings.Tools.BatchConvert.ChangeSpeedPercent;

        // Delete lines
        DeleteXFirstLines = Se.Settings.Tools.BatchConvert.DeleteXFirstLines;
        DeleteXLastLines = Se.Settings.Tools.BatchConvert.DeleteXLastLines;
        DeleteLinesContains = Se.Settings.Tools.BatchConvert.DeleteLinesContains ?? string.Empty;
        DeleteActorsOrStyles = Se.Settings.Tools.BatchConvert.DeleteActorsOrStyles ?? string.Empty;

        // Add formatting
        FormattingAddItalic = Se.Settings.Tools.BatchConvert.FormattingAddItalic;
        FormattingAddBold = Se.Settings.Tools.BatchConvert.FormattingAddBold;
        FormattingAddUnderline = Se.Settings.Tools.BatchConvert.FormattingAddUnderline;
        FormattingAddAlignmentTag = Se.Settings.Tools.BatchConvert.FormattingAddAlignmentTag;
        var alignment = AlignmentTagOptions.FirstOrDefault(p => p.Code == Se.Settings.Tools.BatchConvert.FormattingAddAlignmentTagOption);
        if (alignment != null)
        {
            SelectedAlignmentTagOption = alignment;
        }
        FormattingAddColor = Se.Settings.Tools.BatchConvert.FormattingAddColor;
        if (Color.TryParse(Se.Settings.Tools.BatchConvert.FormattingAddColorValue, out var color))
        {
            FormattingAddColorValue = color;
        }

        // Remove line breaks
        RemoveLineBreaksOnlyShortLines = Se.Settings.Tools.BatchConvert.RemoveLineBreaksOnlyShortLines;

        // Adjust image brightness/alpha/color
        ImageAdjustBrightnessOn = Se.Settings.Tools.BatchConvert.ImageAdjustBrightnessOn;
        ImageAdjustBrightness = Se.Settings.Tools.BatchConvert.ImageAdjustBrightness;
        ImageAdjustContrast = Se.Settings.Tools.BatchConvert.ImageAdjustContrast;
        ImageAdjustGamma = Se.Settings.Tools.BatchConvert.ImageAdjustGamma;
        ImageAdjustAlphaOn = Se.Settings.Tools.BatchConvert.ImageAdjustAlphaOn;
        ImageAdjustAlpha = Se.Settings.Tools.BatchConvert.ImageAdjustAlpha;
        ImageAdjustAlphaThreshold = Se.Settings.Tools.BatchConvert.ImageAdjustAlphaThreshold;
        ImageAdjustColorOn = Se.Settings.Tools.BatchConvert.ImageAdjustColorOn;
        if (Color.TryParse(Se.Settings.Tools.BatchConvert.ImageAdjustColorValue, out var imageAdjustColor))
        {
            ImageAdjustColorValue = imageAdjustColor;
        }

        // ASSA change resolution
        AssaChangeResolutionTargetWidth = Se.Settings.Tools.BatchConvert.AssaChangeResolutionTargetWidth;
        AssaChangeResolutionTargetHeight = Se.Settings.Tools.BatchConvert.AssaChangeResolutionTargetHeight;
        AssaChangeResolutionChangeMargins = Se.Settings.Tools.BatchConvert.AssaChangeResolutionChangeMargins;
        AssaChangeResolutionChangeFontSize = Se.Settings.Tools.BatchConvert.AssaChangeResolutionChangeFontSize;
        AssaChangeResolutionChangePosition = Se.Settings.Tools.BatchConvert.AssaChangeResolutionChangePosition;
        AssaChangeResolutionChangeDrawing = Se.Settings.Tools.BatchConvert.AssaChangeResolutionChangeDrawing;

        // ASSA change style
        AssaChangeStyleFromStyle = Se.Settings.Tools.BatchConvert.AssaChangeStyleFromStyle ?? string.Empty;
        AssaChangeStyleToStyle = Se.Settings.Tools.BatchConvert.AssaChangeStyleToStyle ?? string.Empty;
        AssaChangeStyleTrimUnusedStyles = Se.Settings.Tools.BatchConvert.AssaChangeStyleTrimUnusedStyles;

        // ASSA change style properties
        AssaChangeStylePropertiesSetSpacing = Se.Settings.Tools.BatchConvert.AssaChangeStylePropertiesSetSpacing;
        AssaChangeStylePropertiesSpacing = Se.Settings.Tools.BatchConvert.AssaChangeStylePropertiesSpacing;
        AssaChangeStylePropertiesSetAlignment = Se.Settings.Tools.BatchConvert.AssaChangeStylePropertiesSetAlignment;
        var styleAlignment = AssaChangeStylePropertiesAlignmentOptions.FirstOrDefault(p => p.Code == Se.Settings.Tools.BatchConvert.AssaChangeStylePropertiesAlignment);
        if (styleAlignment != null)
        {
            SelectedAssaChangeStylePropertiesAlignment = styleAlignment;
        }

        // Embed fonts
        AssaEmbedFontsTrim = Se.Settings.Tools.BatchConvert.AssaEmbedFontsTrim;

        // Merge short lines
        MergeShortLinesMaxCharacters = Se.Settings.Tools.BatchConvert.MergeShortLinesMaxCharacters;
        MergeShortLinesMaxMillisecondsBetweenLines = Se.Settings.Tools.BatchConvert.MergeShortLinesMaxMillisecondsBetweenLines;
        MergeShortLinesOnlyContinuationLines = Se.Settings.Tools.BatchConvert.MergeShortLinesOnlyContinuationLines;

        // Apply duration limits
        ApplyDurationLimitsFixMin = Se.Settings.Tools.BatchConvert.ApplyDurationLimitsFixMinDuration;
        ApplyDurationLimitsMinDurationMs = Se.Settings.Tools.BatchConvert.ApplyDurationLimitsMinDurationMs;
        ApplyDurationLimitsFixMax = Se.Settings.Tools.BatchConvert.ApplyDurationLimitsFixMaxDuration;
        ApplyDurationLimitsMaxDurationMs = Se.Settings.Tools.BatchConvert.ApplyDurationLimitsMaxDurationMs;

        // Sort by
        var savedSortBy = SortByOptions.FirstOrDefault(p => p.Key == Se.Settings.Tools.BatchConvert.SortBy);
        if (savedSortBy != null)
        {
            SelectedSortByOption = savedSortBy;
        }
        SortByDescending = Se.Settings.Tools.BatchConvert.SortByDescending;
    }

    private void UpdateOutputProperties()
    {
        var targetEncoding =
            _encodings.FirstOrDefault(p => p == Se.Settings.Tools.BatchConvert.TargetEncoding);
        if (targetEncoding == null)
        {
            targetEncoding = _encodings.FirstOrDefault(p => p == TextEncoding.Utf8WithBom)
                ?? _encodings.First();
            Se.Settings.Tools.BatchConvert.TargetEncoding = targetEncoding;
        }

        if (!Se.Settings.Tools.BatchConvert.SaveInSourceFolder &&
            string.IsNullOrWhiteSpace(Se.Settings.Tools.BatchConvert.OutputFolder))
        {
            Se.Settings.Tools.BatchConvert.SaveInSourceFolder = true;
        }

        if (Se.Settings.Tools.BatchConvert.SaveInSourceFolder)
        {
            OutputFolderLinkLabel = string.Empty;
            OutputFolderLabel = Se.Language.Tools.BatchConvert.OutputFolderSource;
        }
        else
        {
            OutputFolderLinkLabel = string.Format(Se.Language.Tools.BatchConvert.OutputFolderX, Se.Settings.Tools.BatchConvert.OutputFolder);
            OutputFolderLabel = string.Empty;
        }

        OutputEncodingLabel = string.Format(Se.Language.Tools.BatchConvert.EncodingXOverwriteY,
            EncodingHelper.GetEncodingLabel(Se.Settings.Tools.BatchConvert.TargetEncoding),
            Se.Settings.Tools.BatchConvert.Overwrite);
    }

    [RelayCommand]
    private async Task ShowRemoveTextForHearingImpairedSettings()
    {
        // A settings editor for the whole batch, not for the subtitle open in the main window -
        // so keep that file name out of its title bar.
        using var titleScope = UiUtil.SuppressSubtitleFileNameInTitle();
        _ = await _windowService
            .ShowDialogAsync<RemoveTextForHearingImpairedWindow, RemoveTextForHearingImpairedViewModel>(
                Window!, vm => { vm.Initialize(new Subtitle()); });
    }

    /// <summary>
    /// Rebuilds the extra "To" combo boxes from language codes - codes the current engine does
    /// not have are dropped (each engine has its own language list).
    /// </summary>
    private void SetExtraTargetLanguages(IEnumerable<string?> codes)
    {
        ExtraTargetLanguages.Clear();
        foreach (var code in codes)
        {
            var language = TargetLanguages.FirstOrDefault(p => p.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
            if (language != null)
            {
                ExtraTargetLanguages.Add(new ExtraTargetLanguageItem { SelectedLanguage = language });
            }
        }
    }

    internal List<TranslationPair> GetExtraTargetLanguages()
    {
        return ExtraTargetLanguages
            .Select(p => p.SelectedLanguage)
            .OfType<TranslationPair>()
            .Distinct()
            .ToList();
    }

    [RelayCommand]
    private void AddExtraTargetLanguage()
    {
        // Start on a language not picked yet, so a new combo box is not just a duplicate
        var used = GetExtraTargetLanguages();
        if (SelectedTargetLanguage != null)
        {
            used.Add(SelectedTargetLanguage);
        }

        var language = TargetLanguages.FirstOrDefault(p => !used.Contains(p)) ?? TargetLanguages.FirstOrDefault();
        if (language != null)
        {
            ExtraTargetLanguages.Add(new ExtraTargetLanguageItem { SelectedLanguage = language });
        }
    }

    [RelayCommand]
    private void RemoveFirstTargetLanguage()
    {
        if (ExtraTargetLanguages.FirstOrDefault()?.SelectedLanguage is { } next)
        {
            SelectedTargetLanguage = next;
            ExtraTargetLanguages.RemoveAt(0);
        }
    }

    [RelayCommand]
    private void RemoveExtraTargetLanguage(ExtraTargetLanguageItem? item)
    {
        if (item != null)
        {
            ExtraTargetLanguages.Remove(item);
        }
    }

    [RelayCommand]
    private void Done()
    {
        SaveSettings();
        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        _cancellationTokenSource.Cancel();
        StopLocalLlamaCppServer();
        IsConverting = false;
        foreach (var batchItem in BatchItems)
        {
            if (batchItem.Status != "-" &&
                batchItem.Status != Se.Language.General.Converted &&
                batchItem.Status != Se.Language.General.Error)
            {
                batchItem.Status = Se.Language.General.Cancelled;
            }
        }

        ProgressText = string.Empty;
    }

    [RelayCommand]
    private async Task Convert()
    {
        if (BatchItems.Count == 0)
        {
            await ShowStatus(Se.Language.General.NoFilesToConvert);
            return;
        }

        _cancellationTokenSource = new CancellationTokenSource();
        _cancellationToken = _cancellationTokenSource.Token;

        SaveSettings();

        if (!await EnsureMergeTranslationWithOriginalTargetFormat())
        {
            return;
        }

        var config = MakeBatchConvertConfig();
        if (config.AutoTranslate.IsActive && config.AutoTranslate.GetTargetLanguages().Count == 0)
        {
            await ShowStatus($"{Se.Language.General.AutoTranslate} · {Se.Language.General.From} = {Se.Language.General.To}");
            return;
        }

        // Set before the ensure-chain below: starting the server is itself the slow part a user
        // cancels out of, and the shutdown has to know the run owns it by then. (#13865)
        _usesLocalLlamaCppServer |= UsesLocalLlamaCppServer(config);

        if (!await EnsureMergeTranslationWithOriginalHasAutoTranslate(config))
        {
            return;
        }

        if (!await EnsureTranslateApiKeyPresent(config))
        {
            return;
        }

        if (!await EnsurePaddleOcrAvailable(config))
        {
            return;
        }

        if (!await EnsureCrispEmbedAvailable(config))
        {
            return;
        }

        if (!await EnsureCrispAsrAvailable(config))
        {
            return;
        }

        if (!await EnsureLlamaCppAvailable(config))
        {
            return;
        }

        if (!await EnsureRunPluginAvailable(config))
        {
            return;
        }

        // Reset only once the run really starts - a declined API key/download prompt above must
        // not wipe the error statuses of the previous run ("Status is error" re-runs).
        foreach (var batchItem in BatchItems)
        {
            batchItem.Status = "-";
        }

        // Snapshot the job list: the loop below runs on a background thread while
        // BatchItems stays live in the UI, where header-click sorting (and re-filtering)
        // rebuilds the collection in place - enumerating the live collection there
        // could throw mid-run. Status updates still reach the grid per item.
        var itemsToConvert = BatchItems.ToList();
        _batchConverter.Initialize(config, itemsToConvert.Select(item => item.FileName));
        var start = DateTime.UtcNow.Ticks;

        IsProgressVisible = true;
        IsConverting = true;
        AreControlsEnabled = false;
        ProgressMaxValue = itemsToConvert.Count;
        var preventSleep = Se.Settings.Tools.BatchConvert.PreventSleep;
        _ = Task.Run(async () =>
        {
            // Long unattended runs (OCR, translate, speech-to-text) otherwise stop when the machine
            // idles into sleep. Released in the finally below, whatever ends the run. (#15222)
            IDisposable? sleepInhibitor = null;
            // Nothing in this fire-and-forget task may throw its way out: an unobserved fault
            // leaves IsConverting/IsProgressVisible/AreControlsEnabled set and the dialog frozen
            // at "Converting 1/4..." forever with no error shown (#12288). The per-item catch
            // below keeps one bad file from ending the batch; this try/finally guarantees the
            // dialog is released even if anything outside the loop fails.
            try
            {
                if (preventSleep)
                {
                    sleepInhibitor = await SleepInhibitor.AcquireAsync(Se.Language.Tools.BatchConvert.Title);
                }

                var count = 1;
                var convertedCount = 0;
                var failedCount = 0;
                foreach (var batchItem in itemsToConvert)
                {
                    var countDisplay = count;
                    ProgressText = string.Format(Se.Language.General.ConvertingXofYDotDoDot, countDisplay, itemsToConvert.Count);
                    ProgressValue = countDisplay / (double)itemsToConvert.Count;

                    // The items whose status tells how this file went - a Transport Stream file
                    // is converted as one item per track.
                    var resultItems = new List<BatchConvertItem> { batchItem };
                    var hasException = false;
                    try
                    {
                        if (batchItem.Format!.StartsWith("Transport Stream", StringComparison.Ordinal))
                        {
                            var tsResult = _batchConvertItemSplitter.LoadTransportStream(batchItem, _cancellationToken);
                            resultItems = tsResult;
                            foreach (var bi in tsResult)
                            {
                                if (_cancellationToken.IsCancellationRequested)
                                {
                                    break;
                                }
                                await _batchConverter.Convert(bi, _cancellationToken);
                            }
                        }
                        else
                        {
                            await _batchConverter.Convert(batchItem, _cancellationToken);
                        }
                    }
                    catch (Exception exception)
                    {
                        // A failed item (e.g. auto-translate engine not reachable/not configured) must
                        // not stall the whole batch: mark it as failed and continue with the next file.
                        if (!_cancellationToken.IsCancellationRequested)
                        {
                            SeLogger.Error(exception, "Batch convert failed for: " + batchItem.FileName);
                            batchItem.Status = string.Format(Se.Language.General.ErrorX, exception.Message);
                            hasException = true;
                        }
                    }

                    // Not converted and not stopped by cancel = failed; stopped by cancel = not processed.
                    var isConverted = !hasException &&
                                      resultItems.Count > 0 &&
                                      resultItems.All(p => p.Status == Se.Language.General.Converted);
                    if (isConverted)
                    {
                        convertedCount++;
                    }
                    else if (hasException || !_cancellationToken.IsCancellationRequested)
                    {
                        failedCount++;
                    }

                    count++;

                    if (_cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }
                }

                var end = DateTime.UtcNow.Ticks;
                var elapsed = FormatElapsed(new TimeSpan(end - start));
                var message = failedCount > 0
                    ? string.Format(Se.Language.Tools.BatchConvert.XConvertedYFailedInZ, convertedCount, failedCount, elapsed)
                    : string.Format(Se.Language.General.XFilesConvertedInY, convertedCount, elapsed);
                if (_cancellationToken.IsCancellationRequested)
                {
                    var notProcessedCount = itemsToConvert.Count - convertedCount - failedCount;
                    if (notProcessedCount > 0)
                    {
                        message += Environment.NewLine + string.Format(Se.Language.Tools.BatchConvert.XNotProcessed, notProcessedCount);
                    }

                    message += Environment.NewLine + Se.Language.General.ConversionCancelledByUser;
                }

                if (SelectedFilterItem == Se.Language.Tools.BatchConvert.StatusIsError)
                {
                    // Re-run of the failed files: show what still fails.
                    _isFilesDirty = true;
                }

                await ShowStatus(message);
            }
            catch (Exception exception)
            {
                SeLogger.Error(exception, "Batch convert failed");
            }
            finally
            {
                sleepInhibitor?.Dispose();
                IsProgressVisible = false;
                IsConverting = false;
                AreControlsEnabled = true;
                ProgressText = string.Empty;
            }
        }, _cancellationToken);
    }

    private async Task<bool> EnsurePaddleOcrAvailable(BatchConvertConfig config)
    {
        if (Window == null || Configuration.IsRunningOnMac)
        {
            return true;
        }

        if (config.IsTargetFormatImageBased)
        {
            return true;
        }

        if (!Se.Settings.Tools.BatchConvert.OcrEngine.Equals("PaddleOCR", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!BatchItems.Any(IsImageBasedInput))
        {
            return true;
        }

        if (Configuration.IsRunningOnWindows && !File.Exists(Path.Combine(Se.PaddleOcrFolder, "paddleocr.exe")))
        {
            var gpuHint = await GpuBuildHint.GetAsync(GpuBuild.Cpu, GpuBuild.Cuda11, GpuBuild.Cuda12);
            var answer = await MessageBox.Show(
                Window,
                "Download Paddle OCR?",
                $"{Environment.NewLine}\"Paddle OCR\" requires downloading Paddle OCR.{Environment.NewLine}{Environment.NewLine}Download and use Paddle OCR?",
                gpuHint,
                MessageBoxButtons.Cancel,
                MessageBoxIcon.Question,
                "CPU",
                "GPU CUDA 11",
                "GPU CUDA 12");

            if (answer == MessageBoxResult.Cancel)
            {
                return false;
            }

            var result = await _windowService.ShowDialogAsync<DownloadPaddleOcrWindow, DownloadPaddleOcrViewModel>(Window,
                vm =>
                {
                    var engine = PaddleOcrDownloadType.EngineCpu;
                    if (answer == MessageBoxResult.Custom1)
                    {
                        engine = PaddleOcrDownloadType.EngineCpu;
                    }
                    else if (answer == MessageBoxResult.Custom2)
                    {
                        engine = PaddleOcrDownloadType.EngineGpu11;
                    }
                    else if (answer == MessageBoxResult.Custom3)
                    {
                        engine = PaddleOcrDownloadType.EngineGpu12;
                    }

                    vm.Initialize(engine);
                });

            if (!result.OkPressed)
            {
                return false;
            }
        }
        else if (Configuration.IsRunningOnLinux && !File.Exists(Path.Combine(Se.PaddleOcrFolder, "paddleocr.bin")))
        {
            var gpuHint = await GpuBuildHint.GetAsync(GpuBuild.Cpu, GpuBuild.Cuda11, GpuBuild.Cuda12);
            var answer = await MessageBox.Show(
                Window,
                "Download Paddle OCR?",
                $"{Environment.NewLine}\"Paddle OCR\" requires downloading Paddle OCR.{Environment.NewLine}{Environment.NewLine}Download and use Paddle OCR?",
                gpuHint,
                MessageBoxButtons.Cancel,
                MessageBoxIcon.Question,
                "CPU",
                "GPU CUDA 11",
                "GPU CUDA 12");

            if (answer == MessageBoxResult.Cancel)
            {
                return false;
            }

            var result = await _windowService.ShowDialogAsync<DownloadPaddleOcrWindow, DownloadPaddleOcrViewModel>(Window,
                vm =>
                {
                    var engine = PaddleOcrDownloadType.EngineCpuLinux;
                    if (answer == MessageBoxResult.Custom2)
                    {
                        engine = PaddleOcrDownloadType.EngineGpu11Linux;
                    }
                    else if (answer == MessageBoxResult.Custom3)
                    {
                        engine = PaddleOcrDownloadType.EngineGpu12Linux;
                    }

                    vm.Initialize(engine);
                });

            if (!result.OkPressed)
            {
                return false;
            }
        }

        var modelsDirectory = Se.PaddleOcrModelsFolder;
        if (!Directory.Exists(modelsDirectory))
        {
            var result = await _windowService.ShowDialogAsync<DownloadPaddleOcrWindow, DownloadPaddleOcrViewModel>(Window,
                vm => { vm.Initialize(PaddleOcrDownloadType.Models); });

            if (!result.OkPressed)
            {
                return false;
            }
        }

        return true;
    }

    // Pre-run gate for the CrispEmbed OCR engine: when the run will actually OCR image-based
    // inputs, make sure the engine binaries and the configured backend's model are on disk
    // (prompting for downloads if not) - the batch converter itself never prompts.
    private async Task<bool> EnsureCrispEmbedAvailable(BatchConvertConfig config)
    {
        if (Window == null)
        {
            return true;
        }

        if (config.IsTargetFormatImageBased)
        {
            return true;
        }

        if (!Se.Settings.Tools.BatchConvert.OcrEngine.Equals(CrispEmbedEngine.StaticName, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!BatchItems.Any(IsImageBasedInput))
        {
            return true;
        }

        var backend = CrispEmbedEngine.GetBackends().FirstOrDefault(b => b.Name == Se.Settings.Ocr.CrispEmbedBackend);
        var model = backend?.Models.FirstOrDefault(m => m.Name == Se.Settings.Ocr.CrispEmbedModel)
                    ?? backend?.Models.FirstOrDefault(m => backend.IsModelInstalled(m));
        if (backend == null || model == null)
        {
            return true; // no matching backend in settings - the converter reports the status per item
        }

        return await CrispEmbedDownloadHelper.EnsureReadyAsync(Window, _windowService, backend, model);
    }

    private async Task<bool> EnsureCrispAsrAvailable(BatchConvertConfig config)
    {
        if (Window == null)
        {
            return true;
        }

        if (!config.AutoTranslate.IsActive || config.AutoTranslate.Translator is not CrispAsrMadladTranslate)
        {
            return true;
        }

        var ready = await CrispAsrTranslateDownloadHelper.EnsureReadyAsync(Window, _windowService, SelectedCrispAsrModel?.Model.Name);
        if (ready)
        {
            SelectedCrispAsrModel = CrispAsrTranslateDownloadHelper.PopulateModels(
                CrispAsrModels,
                Path.GetFileName(Se.Settings.AutoTranslate.CrispAsrModel ?? string.Empty));
        }

        return ready;
    }

    // For llama.cpp in local (server-managed) mode: auto-detect an already-running llama-server and
    // reuse it, otherwise auto-download the engine + model (prompting) and auto-start the server, so
    // batch translation works without opening the interactive Auto-translate window first. Remote mode
    // (a user-supplied URL) is left untouched.
    private async Task<bool> EnsureTranslateApiKeyPresent(BatchConvertConfig config)
    {
        if (Window == null || !config.AutoTranslate.IsActive || config.AutoTranslate.Translator == null)
        {
            return true;
        }

        // Same guard as the interactive Auto-translate window: an engine whose API key box is
        // shown (except those where the key is optional) cannot run with an empty key -
        // the engine's Initialize() skips creating its HTTP client, and every file would fail
        // with a NullReferenceException instead of a readable message (#12288).
        if (AutoTranslateApiKeyIsVisible &&
            string.IsNullOrWhiteSpace(AutoTranslateApiKey) &&
            !AutoTranslateViewModel.ApiKeyIsOptional(config.AutoTranslate.Translator))
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Error,
                string.Format(Se.Language.General.XRequiresAnApiKey, config.AutoTranslate.Translator.Name),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return false;
        }

        return true;
    }

    private async Task<bool> EnsureRunPluginAvailable(BatchConvertConfig config)
    {
        if (!config.RunPlugin.IsActive || config.RunPlugin.Plugin is { CanRun: true })
        {
            return true;
        }

        if (Window == null)
        {
            return false;
        }

        var pluginName = config.RunPlugin.Plugin?.DisplayName ?? config.RunPlugin.PluginName;
        await MessageBox.Show(
            Window,
            Se.Language.General.Error,
            config.RunPlugin.Plugin == null
                ? string.Format(Se.Language.Plugins.PluginXNotAvailable, pluginName)
                : string.Format(Se.Language.Plugins.PluginXHasNoExecutable, pluginName),
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
        return false;
    }

    /// <summary>
    /// The two styles of "Merge translation with original" only exist in Advanced Sub Station
    /// Alpha - with another target format the result looks like the function does nothing. So
    /// when the function is selected with another format, ask which format to use.
    /// </summary>
    internal static bool NeedsTargetFormatQuestion(bool mergeSelected, bool autoTranslateSelected, string? targetFormat)
    {
        return mergeSelected && autoTranslateSelected && targetFormat != AdvancedSubStationAlpha.NameOfFormat;
    }

    private async Task<bool> EnsureMergeTranslationWithOriginalTargetFormat()
    {
        var mergeSelected = BatchFunctions.Any(p => p.Type == BatchConvertFunctionType.MergeTranslationWithOriginal && p.IsSelected);
        var autoTranslateSelected = BatchFunctions.Any(p => p.Type == BatchConvertFunctionType.AutoTranslate && p.IsSelected);
        if (Window == null || !NeedsTargetFormatQuestion(mergeSelected, autoTranslateSelected, SelectedTargetFormat))
        {
            return true;
        }

        return await AskMergeTranslationWithOriginalTargetFormat();
    }

    /// <summary>
    /// The function needs Advanced Sub Station Alpha: asks to switch to it. Returns false when the
    /// user cancels - the target format is left unchanged then.
    /// </summary>
    private async Task<bool> AskMergeTranslationWithOriginalTargetFormat()
    {
        var answer = await MessageBox.Show(
            Window!,
            Se.Language.Tools.BatchConvert.MergeTranslationWithOriginalTargetFormatTitle,
            string.Format(Se.Language.Tools.BatchConvert.MergeTranslationWithOriginalTargetFormatMessage, SelectedTargetFormat),
            MessageBoxButtons.Cancel,
            MessageBoxIcon.Question,
            AdvancedSubStationAlpha.NameOfFormat);

        if (answer != MessageBoxResult.Custom1)
        {
            return false;
        }

        SelectedTargetFormat = AdvancedSubStationAlpha.NameOfFormat;
        SaveSettings();
        return true;
    }

    private async Task<bool> EnsureMergeTranslationWithOriginalHasAutoTranslate(BatchConvertConfig config)
    {
        if (!config.MergeTranslationWithOriginal.IsActive || config.AutoTranslate.IsActive)
        {
            return true;
        }

        if (Window == null)
        {
            return false;
        }

        await MessageBox.Show(
            Window,
            Se.Language.General.Error,
            Se.Language.Tools.BatchConvert.MergeTranslationWithOriginalNeedsAutoTranslate,
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
        return false;
    }

    private void LoadBatchPlugins()
    {
        try
        {
            _batchPlugins = _pluginCatalog.GetPlugins()
                .Where(p => p.Manifest.Batch && !Se.Settings.Plugins.DisabledPluginNames.Contains(p.Manifest.Name))
                .OrderBy(p => p.Manifest.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Failed to load plugins for batch convert");
            _batchPlugins = new List<InstalledPlugin>();
        }

        RunPluginNames = new ObservableCollection<string>(_batchPlugins.Select(p => p.Manifest.Name));
        HasRunPlugins = RunPluginNames.Count > 0;
    }

    internal string GetRunPluginDisplayName(string name)
    {
        return _batchPlugins.FirstOrDefault(p => p.Manifest.Name == name)?.DisplayName ?? name;
    }

    private InstalledPlugin? GetSelectedRunPlugin()
    {
        return _batchPlugins.FirstOrDefault(p => p.Manifest.Name == SelectedRunPluginName);
    }

    /// <summary>
    /// Sends a "configure" request: the plugin shows only its settings and returns them, so the
    /// next batch run (which never shows plugin UI) uses them.
    /// </summary>
    [RelayCommand]
    private async Task ConfigureRunPlugin()
    {
        var plugin = GetSelectedRunPlugin();
        if (Window == null || plugin == null)
        {
            return;
        }

        if (!plugin.CanRun)
        {
            await MessageBox.Show(Window, Se.Language.General.Error,
                string.Format(Se.Language.Plugins.PluginXHasNoExecutable, plugin.DisplayName),
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var request = PluginRequestHelper.CreateRequest(plugin, PluginConstants.RequestTypeConfigure);
        request.Subtitle = new PluginSubtitle { Format = SelectedTargetFormat ?? string.Empty };
        var runResult = await _pluginRunner.RunAsync(plugin, request, CancellationToken.None);
        if (runResult.WasCancelled)
        {
            return;
        }

        if (!runResult.Succeeded || runResult.Response == null)
        {
            await MessageBox.Show(Window, Se.Language.General.Error,
                runResult.ErrorMessage ?? string.Format(Se.Language.Plugins.PluginXFailed, plugin.DisplayName),
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var response = runResult.Response;
        if (response.Status == PluginConstants.StatusError)
        {
            await MessageBox.Show(Window, Se.Language.General.Error,
                string.IsNullOrWhiteSpace(response.Message)
                    ? string.Format(Se.Language.Plugins.PluginXReportedError, plugin.DisplayName)
                    : response.Message!,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (response.Status == PluginConstants.StatusOk)
        {
            PluginRequestHelper.SaveSettings(plugin, response);
        }
    }

    internal async Task<bool> EnsureLlamaCppAvailable(BatchConvertConfig config)
    {
        // A local llama.cpp run sets its model's prompt and sampling below. Clear what an earlier
        // run left first, so another engine or an external server never gets the values of a model
        // it does not run. The Auto-translate window clears them the same way.
        LlamaCppServerManager.ApplyTranslatePromptSettings(null);

        if (Window == null)
        {
            return true;
        }

        if (!config.AutoTranslate.IsActive ||
            config.AutoTranslate.Translator is not (LlamaCppTranslate or LlamaCppAdvancedTranslate))
        {
            return true;
        }

        // Remote mode: the user pointed llama.cpp at their own running llama-server. Detect it via
        // batch convert's own LlamaCppUseRemoteServer flag (#14005) - not by whether AutoTranslateUrl
        // is set, since that is pre-filled with the default localhost URL and so is never empty
        // (which previously short-circuited the whole auto-start path).
        if (LlamaCppUseRemoteServer)
        {
            return true;
        }

        // A server that is already running is reused by EnsureServerRunningAsync below, but only
        // when its model, context size and launch arguments match what this run asks for. Deciding
        // that here (as "any running server with a big enough context") reused a server started for
        // OCR, or one still running with the arguments from before the user edited them (#13865).
        var contextSize = GetLlamaCppContextSize(config.AutoTranslate.Translator);

        // Pick the last-used model, else the first available translate model.
        var models = LlamaCppServerManager.GetAllTranslateModels();
        var configuredName = Path.GetFileName(Se.Settings.AutoTranslate.LlamaCppModel ?? string.Empty);
        var model = models.FirstOrDefault(m => string.Equals(m.FileName, configuredName, StringComparison.OrdinalIgnoreCase))
                    ?? models.FirstOrDefault();
        if (model == null)
        {
            return true;
        }

        // The engine reads the per-model prompt/sampling from settings; re-point them at the model
        // picked here, since the last value persisted by the Auto-translate window may belong to a
        // different model (completion-only models echo untranslated text under the wrong prompt).
        LlamaCppServerManager.ApplyTranslatePromptSettings(model);

        // Auto-download the llama-server binary + model if missing (prompts).
        if (!await LlamaCppDownloadHelper.EnsureReadyAsync(Window, _windowService, model.FileName))
        {
            return false;
        }

        // Auto-start the local server - this points Configuration.Settings.Tools.LlamaCppApiUrl at it.
        try
        {
            var isAdvanced = config.AutoTranslate.Translator is LlamaCppAdvancedTranslate;
            var extraArguments = isAdvanced ? Se.Settings.AutoTranslate.LlamaCppAdvanced.ServerArguments : null;
            var extraArgumentsOnly = isAdvanced && Se.Settings.AutoTranslate.LlamaCppAdvanced.ServerArgumentsOnly;
            await LlamaCppServerManager.EnsureServerRunningAsync(model, _cancellationToken, contextSize, extraArguments, extraArgumentsOnly);
        }
        catch (Exception ex)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, ex.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        // The engine binary and/or the model may just have been downloaded - re-evaluate the
        // install dots so they do not keep showing "not installed" until the window is reopened.
        PopulateLlamaCppModels();
        RefreshAutoTranslateEngineDots?.Invoke();

        return true;
    }

    /// <summary>
    /// The advanced engine stuffs history/synopsis/glossary into every request, so it gets the
    /// user-configurable (default larger) server context; everything else keeps the default. Same
    /// rule as <c>AutoTranslateViewModel.EnsureLlamaCppReady</c> - without it a batch run served the
    /// advanced engine from an 8k window while the interactive window used the configured size.
    /// </summary>
    private static int GetLlamaCppContextSize(IAutoTranslator? translator)
    {
        return translator is LlamaCppAdvancedTranslate
            ? Math.Clamp(Se.Settings.AutoTranslate.LlamaCppAdvanced.ContextSize, 2048, 262144)
            : LlamaCppServerManager.DefaultContextSize;
    }

    private static bool IsImageBasedInput(BatchConvertItem item)
    {
        if (item.Format == null)
        {
            return false;
        }

        if (item.Format == BatchConverter.FormatBluRaySup ||
            item.Format == BatchConverter.FormatHdDvdSup ||
            item.Format == BatchConverter.FormatUmdVideo ||
            item.Format == BatchConverter.FormatDvdSup ||
            item.Format == BatchConverter.FormatBdnXml ||
            BatchConverter.IsVobSub(item))
        {
            return true;
        }

        if (item.Format.StartsWith("Matroska", StringComparison.Ordinal) &&
            (item.Format.Contains("S_VOBSUB", StringComparison.OrdinalIgnoreCase) ||
             item.Format.Contains("S_HDMV/PGS", StringComparison.OrdinalIgnoreCase) ||
             item.Format.Contains("S_DVBSUB", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (item.Format.StartsWith("Transport Stream", StringComparison.Ordinal))
        {
            return true;
        }

        return false;
    }

    [RelayCommand]
    private void ChangeSpeedSetFromDropFrameValue()
    {
        ChangeSpeedPercent = 100.1001;
    }

    [RelayCommand]
    private void ChangeSpeedSetToDropFrameValue()
    {
        // Inverse of the from-drop-frame preset under the factor = 100 / percent
        // convention: 100 / 99.9001 = 1.001001, so From -> To round-trips.
        ChangeSpeedPercent = 99.9001;
    }

    [RelayCommand]
    private async Task ShowFixCommonRules()
    {
        if (Window == null || FixCommonErrorsProfile == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<BatchConvertFixCommonErrorsSettingsWindow, BatchConvertFixCommonErrorsSettingsViewModel>(Window!,
            vm => { vm.Initialize(FixCommonErrorsProfile); });

        if (result.OkPressed && result.SelectedProfile != null)
        {
            FixCommonErrorsProfile = result.SelectedProfile;
        }
    }

    [RelayCommand]
    private async Task ShowBeautifyTimeCodesProfile()
    {
        if (Window == null)
        {
            return;
        }

        await _windowService.ShowDialogAsync<BeautifyTimeCodes.Profile.BeautifyTimeCodesProfileWindow, BeautifyTimeCodes.Profile.BeautifyTimeCodesProfileViewModel>(Window!,
            vm => { vm.Initialize(); });
    }

    [RelayCommand]
    private async Task ShowMultipleReplace()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<MultipleReplaceWindow, MultipleReplaceViewModel>(Window!,
            vm => { vm.Initialize(new Subtitle()); });
    }

    [RelayCommand]
    private async Task Statistics()
    {
        if (Window == null)
        {
            return;
        }

        var stats = BatchStatics.CalculateGeneralStatistics(BatchItems.ToList());
        var result = await _windowService.ShowDialogAsync<PromptTextBoxWindow, PromptTextBoxViewModel>(Window!, vm =>
        {
            vm.Initialize(Se.Language.File.Statistics.Title, stats, 1000, 600, false, true);
        });
    }

    [RelayCommand]
    private async Task ShowErrorList()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<BatchErrorListWindow, BatchErrorListViewModel>(Window!, vm =>
        {
            vm.Initialize(BatchItems.ToList());
        });
    }

    [RelayCommand]
    private async Task AssaChangeStyleBrowseFromStyle()
    {
        var name = await PickStyleNameAsync();
        if (!string.IsNullOrEmpty(name))
        {
            AssaChangeStyleFromStyle = name;
        }
    }

    [RelayCommand]
    private async Task AssaChangeStyleBrowseToStyle()
    {
        var name = await PickStyleNameAsync();
        if (!string.IsNullOrEmpty(name))
        {
            AssaChangeStyleToStyle = name;
        }
    }

    [RelayCommand]
    private async Task AssaChangeStyleImportStyle()
    {
        if (Window == null)
        {
            return;
        }

        var format = new AdvancedSubStationAlpha();
        var fileName = await _fileHelper.PickOpenFile(Window, Se.Language.Assa.OpenStyleImportFile, format.Name, "*" + format.Extension);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        var s = Subtitle.Parse(fileName, format);
        if (s == null || string.IsNullOrEmpty(s.Header))
        {
            return;
        }

        AssaChangeStyleImportedStyleHeader = s.Header;
        AssaChangeStyleImportFileName = Path.GetFileName(fileName);

        if (string.IsNullOrEmpty(AssaChangeStyleToStyle))
        {
            var styles = AdvancedSubStationAlpha.GetSsaStylesFromHeader(s.Header);
            if (styles.Count > 0)
            {
                AssaChangeStyleToStyle = styles[0].Name;
            }
        }
    }

    private async Task<string> PickStyleNameAsync()
    {
        if (Window == null)
        {
            return string.Empty;
        }

        var header = !string.IsNullOrEmpty(AssaChangeStyleImportedStyleHeader)
            ? AssaChangeStyleImportedStyleHeader
            : AdvancedSubStationAlpha.DefaultHeader;

        var ssaStyles = AdvancedSubStationAlpha.GetSsaStylesFromHeader(header);
        if (ssaStyles.Count == 0)
        {
            return string.Empty;
        }

        var result = await _windowService.ShowDialogAsync<AssaStylePickerWindow, AssaStylePickerViewModel>(Window, vm =>
        {
            vm.Initialize(Se.Language.General.Styles, ssaStyles.Select(p => new StyleDisplay(p)).ToList(), Se.Language.General.Ok, false);
        });

        if (!result.OkPressed || result.SelectedStyle == null)
        {
            return string.Empty;
        }

        return result.SelectedStyle.Name;
    }


    [RelayCommand]
    private async Task OpenOutputFolder()
    {
        await _folderHelper.OpenFolder(Window!, Se.Settings.Tools.BatchConvert.OutputFolder);
    }

    [RelayCommand]
    private async Task ShowTargetFormatSettings()
    {
        var targetFormat = SelectedTargetFormat;
        if (targetFormat == null)
        {
            return;
        }

        if (Window == null)
        {
            return;
        }

        if (targetFormat == BatchConverter.FormatCustomTextFormat)
        {
            var paragraphs = new List<Paragraph> { new Paragraph("This is a sample text", 0, 1000) };

            var result = await _windowService.ShowDialogAsync<ExportCustomTextFormatWindow, ExportCustomTextFormatViewModel>(Window,
                vm => { vm.Initialize(paragraphs, string.Empty, string.Empty, true); });

            // Remember which custom format was chosen so batch convert uses it (not just the first one).
            if (result.OkPressed && result.SelectedCustomFormat != null)
            {
                Se.Settings.Tools.BatchConvert.CustomTextFormatName = result.SelectedCustomFormat.Name;
            }

            return;
        }

        if (targetFormat == BatchConverter.FormatPlainText)
        {
            var paragraphs = new List<Paragraph>
            {
                new("This is a sample text.", 1000, 3000),
                new("This is a sample text" + Environment.NewLine + "with two lines.", 3500, 6000),
                new("<i>This is the last sample text.</i>", 6500, 8000),
            };

            // OK stores the options in Se.Settings.File.ExportPlainText, which BatchConverter writes with.
            await _windowService.ShowDialogAsync<ExportPlainTextWindow, ExportPlainTextViewModel>(Window,
                vm => { vm.InitializeBatchMode(paragraphs); });
            return;
        }

        // check for Advadvanced SubStation Alpha
        if (targetFormat == AdvancedSubStationAlpha.NameOfFormat)
        {
            var result = await _windowService.ShowDialogAsync<BatchConvertAssaWindow, BatchConvertAssaViewModel>(Window);
            return;
        }

        if (targetFormat == BatchConverter.FormatEbuStl)
        {
            // Start from the saved header, so reopening shows the previous choice.
            var result = await _windowService.ShowDialogAsync<ExportEbuStlWindow, ExportEbuStlViewModel>(Window,
                vm => { vm.Initialize(new Subtitle { Header = Se.Settings.Tools.BatchConvert.EbuHeader ?? string.Empty }); });

            if (result.OkPressed)
            {
                Se.Settings.Tools.BatchConvert.EbuHeader = result.Subtitle.Header ?? string.Empty;
                Se.Settings.Tools.BatchConvert.EbuJustificationCode = result.JustificationCode;
            }
            return;
        }

        if (DvdStudioProPropertiesViewModel.IsDvdStudioProFormat(targetFormat))
        {
            // Saves to Se.Settings.Formats and the libse header every DVD Studio Pro writer uses (#17396).
            await _windowService.ShowDialogAsync<DvdStudioProPropertiesWindow, DvdStudioProPropertiesViewModel>(Window,
                vm => { vm.Initialize(targetFormat); });
            return;
        }

        if (targetFormat == BatchConverter.FormatPac)
        {
            // The main window's Export PAC dialog - it starts from, and saves, the shared code page.
            await _windowService.ShowDialogAsync<ExportPacWindow, ExportPacViewModel>(Window);
            return;
        }

        if (targetFormat == BatchConverter.FormatCavena890)
        {
            var settings = Se.Settings.Tools.BatchConvert;
            var result = await _windowService.ShowDialogAsync<ExportCavena890Window, ExportCavena890ViewModel>(Window, vm =>
            {
                vm.TranslatedTitle = settings.Cavena890TranslatedTitle ?? string.Empty;
                vm.OriginalTitle = settings.Cavena890OriginalTitle ?? string.Empty;
                vm.Translator = settings.Cavena890Translator ?? string.Empty;
                vm.Comment = settings.Cavena890Comment ?? string.Empty;
                vm.StartOfProgramme = settings.Cavena890StartOfProgrammeMs > 0
                    ? TimeSpan.FromMilliseconds(settings.Cavena890StartOfProgrammeMs)
                    : TimeSpan.FromHours(10);
            });

            if (result.OkPressed)
            {
                settings.Cavena890TranslatedTitle = result.TranslatedTitle ?? string.Empty;
                settings.Cavena890OriginalTitle = result.OriginalTitle ?? string.Empty;
                settings.Cavena890Translator = result.Translator ?? string.Empty;
                settings.Cavena890Comment = result.Comment ?? string.Empty;
                settings.Cavena890StartOfProgrammeMs = result.StartOfProgramme.TotalMilliseconds;
            }
            return;
        }

        if (targetFormat == DvbTeletext.NameOfFormat)
        {
            // Same settings as the main window's Export DVB Teletext.
            var fileSettings = Se.Settings.File;
            var result = await _windowService.ShowDialogAsync<ExportDvbTeletextWindow, ExportDvbTeletextViewModel>(Window, vm =>
                vm.Initialize(fileSettings.ExportDvbTeletextPageNumber, fileSettings.ExportDvbTeletextLanguageCode, fileSettings.ExportDvbTeletextHearingImpaired));

            if (result.OkPressed)
            {
                fileSettings.ExportDvbTeletextPageNumber = result.PageNumber;
                fileSettings.ExportDvbTeletextLanguageCode = result.LanguageCode;
                fileSettings.ExportDvbTeletextHearingImpaired = result.HearingImpaired;
            }
            return;
        }

        IExportHandler? exportHandler = null;

        if (targetFormat == BatchConverter.FormatBdnXml)
        {
            exportHandler = new ExportHandlerBdnXml();
        }
        else if (targetFormat == BatchConverter.FormatBdnXml8Bit)
        {
            exportHandler = new ExportHandlerBdnXml(true);
        }
        else if (targetFormat == BatchConverter.FormatBluRaySup)
        {
            exportHandler = new ExportHandlerBluRaySup();
        }
        else if (targetFormat == BatchConverter.FormatDCinemaInterop)
        {
            exportHandler = new ExportHandlerDCinemaInteropPng();
        }
        else if (targetFormat == BatchConverter.FormatDCinemaSmpte2014)
        {
            exportHandler = new ExportHandlerDCinemaSmpte2014Png();
        }
        else if (targetFormat == BatchConverter.FormatDostImage)
        {
            exportHandler = new ExportHandlerDost();
        }
        else if (targetFormat == BatchConverter.FormatFcpImage)
        {
            exportHandler = new ExportHandlerFcp();
        }
        else if (targetFormat == BatchConverter.FormatImagesWithTimeCodesInFileName)
        {
            exportHandler = new ExportHandlerImagesWithTimeCode();
        }
        else if (targetFormat == BatchConverter.FormatVobSub)
        {
            exportHandler = new ExportHandlerVobSub();
        }

        if (exportHandler != null)
        {
            var result = await _windowService.ShowDialogAsync<ExportImageBasedWindow, ExportImageBasedViewModel>(Window, vm =>
            {
                var subtitles = new ObservableCollection<SubtitleLineViewModel>();
                var p = new Paragraph("This is a sample text", 0, 1000);
                subtitles.Add(new SubtitleLineViewModel(p, new SubRip()));
                // No file is loaded here - the dialog only edits the shared profile - so there
                // is no header and script tags stay at scale 1.0.
                vm.Initialize(exportHandler, subtitles, string.Empty, string.Empty, subtitleHeader: null, hideExportButton: true);
            });
            return;
        }
    }

    [RelayCommand]
    private async Task AddFiles()
    {
        var fileNames = await _fileHelper.PickOpenSubtitleFiles(Window!, Se.Language.General.SelectFilesToConvert);
        if (fileNames.Length == 0)
        {
            return;
        }

        await AddFilesAsync(fileNames);
    }

    [RelayCommand]
    private async Task AddFolder()
    {
        await AddFolderAsync(Se.Settings.Tools.BatchConvert.ScanFolderRecursive);
    }

    [RelayCommand]
    private async Task AddFolderRecursive()
    {
        await AddFolderAsync(recursive: true);
    }

    private async Task AddFolderAsync(bool recursive)
    {
        if (Window == null)
        {
            return;
        }

        var folder = await _folderHelper.PickFolderAsync(Window, Se.Language.Tools.BatchConvert.SelectFolderToConvert);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            return;
        }

        await AddFilesAndFoldersAsync(Array.Empty<string>(), new[] { folder }, recursive);
    }

    [RelayCommand]
    private void CancelAddFiles()
    {
        _addFilesCancellationTokenSource.Cancel();
    }

    private async Task AddFilesAndFoldersAsync(IReadOnlyList<string> fileNames, IReadOnlyList<string> folders, bool? recursive = null)
    {
        var allFileNames = new List<string>(fileNames);

        if (folders.Count > 0)
        {
            var scanned = await ScanFoldersAsync(folders, recursive ?? Se.Settings.Tools.BatchConvert.ScanFolderRecursive);
            if (scanned == null)
            {
                return; // cancelled during the scan - add nothing
            }

            var videoFiles = scanned.Where(IsScanFolderVideoFile).ToList();
            if (videoFiles.Count > 0)
            {
                var includeVideoFiles = await AskIncludeScannedVideoFilesAsync(videoFiles.Count);
                if (includeVideoFiles == null)
                {
                    return; // cancelled - add nothing
                }

                if (includeVideoFiles == false)
                {
                    scanned.RemoveAll(IsScanFolderVideoFile);
                }
            }

            allFileNames.AddRange(scanned);
        }

        if (allFileNames.Count == 0)
        {
            return;
        }

        await AddFilesAsync(allFileNames);
    }

    /// <summary>
    /// Whether video files found by a folder scan should be added (their embedded subtitle tracks),
    /// following the "Video files when adding a folder" setting - asks when it is "Ask" (#15742).
    /// Returns null when the prompt was cancelled.
    /// </summary>
    private async Task<bool?> AskIncludeScannedVideoFilesAsync(int videoFileCount)
    {
        var mode = Se.Settings.Tools.BatchConvert.ScanFolderVideoFiles;
        if (mode == SeBatchConvert.ScanFolderVideoFilesInclude)
        {
            return true;
        }

        if (mode == SeBatchConvert.ScanFolderVideoFilesSkip || Window == null)
        {
            return false;
        }

        var (choice, doNotAskAgain) = await MessageBox.ShowWithDoNotAskAgain(
            Window,
            Se.Language.Tools.BatchConvert.Title,
            string.Format(Se.Language.Tools.BatchConvert.FolderContainsXVideoFiles, videoFileCount),
            Se.Language.Tools.BatchConvert.DoNotAskAgainVideoFiles,
            MessageBoxButtons.Cancel,
            MessageBoxIcon.Question,
            custom1: Se.Language.Tools.BatchConvert.SkipVideoFiles,
            custom2: Se.Language.Tools.BatchConvert.AddVideoFiles);

        if (choice != MessageBoxResult.Custom1 && choice != MessageBoxResult.Custom2)
        {
            return null;
        }

        var include = choice == MessageBoxResult.Custom2;
        if (doNotAskAgain)
        {
            Se.Settings.Tools.BatchConvert.ScanFolderVideoFiles = include
                ? SeBatchConvert.ScanFolderVideoFilesInclude
                : SeBatchConvert.ScanFolderVideoFilesSkip;
            Se.SaveSettings();
        }

        return include;
    }

    private static readonly HashSet<string> ScanFolderVideoExtensions = MakeScanFolderVideoExtensions();

    // The extensions the folder scan only takes because of includeVideoFiles - minus .sup, which
    // is a subtitle file (Blu-ray/HD DVD/DVD images) and not a video.
    private static HashSet<string> MakeScanFolderVideoExtensions()
    {
        var extensions = new HashSet<string>(FileHelper.GetOpenSubtitleExtensions(true), StringComparer.OrdinalIgnoreCase);
        extensions.ExceptWith(FileHelper.GetOpenSubtitleExtensions(false));
        extensions.Remove(".sup");
        return extensions;
    }

    internal static bool IsScanFolderVideoFile(string fileName)
    {
        return ScanFolderVideoExtensions.Contains(Path.GetExtension(fileName));
    }

    /// <summary>
    /// Collects the files the batch converter can open from <paramref name="folders"/> (and their
    /// subfolders when <paramref name="recursive"/> is set). Walking a deep tree or a network share
    /// can take a long time, so this runs off the UI thread behind the "please wait" overlay and can
    /// be cancelled - returns null when it was.
    /// </summary>
    private async Task<List<string>?> ScanFoldersAsync(IReadOnlyList<string> folders, bool recursive)
    {
        _addFilesCancellationTokenSource = new CancellationTokenSource();
        var token = _addFilesCancellationTokenSource.Token;

        AddingFilesProgressValue = 0;
        AddingFilesProgressMax = 1;
        AddingFilesStatus = string.Empty;
        IsScanningFolder = true; // the number of folders is unknown up front - show a marquee
        IsAddingFiles = true;

        List<string> found;
        try
        {
            found = await Task.Run(() =>
            {
                var extensions = new HashSet<string>(FileHelper.GetOpenSubtitleExtensions(true), StringComparer.OrdinalIgnoreCase);
                var fileNames = new List<string>();
                foreach (var folder in folders)
                {
                    ScanFolder(folder, recursive, extensions, fileNames, token,
                        currentFolder => Dispatcher.UIThread.Post(() =>
                            AddingFilesStatus = string.Format(Se.Language.Tools.BatchConvert.ScanningFolderX, currentFolder)));
                }

                return fileNames;
            });
        }
        finally
        {
            // Never leave the overlay up - it blocks the file list and its cancel button is the
            // only way out of it.
            IsScanningFolder = false;
            IsAddingFiles = false;
            AddingFilesStatus = string.Empty;
        }

        return token.IsCancellationRequested ? null : found;
    }

    /// <summary>
    /// Adds every file in <paramref name="folder"/> with one of <paramref name="extensions"/> to
    /// <paramref name="fileNames"/>, walking subfolders when <paramref name="recursive"/> is set.
    /// Unreadable folders are skipped, and cancellation stops the walk part-way.
    /// </summary>
    internal static void ScanFolder(
        string folder,
        bool recursive,
        HashSet<string> extensions,
        List<string> fileNames,
        CancellationToken token,
        Action<string> reportCurrentFolder)
    {
        var pending = new Stack<string>();
        pending.Push(folder);

        // Directory symlinks/junctions can form cycles (a link pointing at an ancestor is
        // common on network shares) - track each folder's resolved target so a cycle is
        // walked once instead of looping until the user cancels.
        var visited = new HashSet<string>(
            OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase)
        {
            ResolveFolderKey(folder),
        };

        // Reporting every folder would flood the UI thread on a big tree - one update per ~100 ms
        // is enough for the user to see the scan is alive and where it is.
        var lastStatusUpdate = System.Diagnostics.Stopwatch.StartNew();
        var isFirstFolder = true;

        while (pending.Count > 0 && !token.IsCancellationRequested)
        {
            var currentFolder = pending.Pop();

            if (isFirstFolder || lastStatusUpdate.ElapsedMilliseconds > 100)
            {
                isFirstFolder = false;
                lastStatusUpdate.Restart();
                reportCurrentFolder(currentFolder);
            }

            try
            {
                foreach (var fileName in Directory.EnumerateFiles(currentFolder))
                {
                    if (token.IsCancellationRequested)
                    {
                        return;
                    }

                    if (extensions.Contains(Path.GetExtension(fileName)))
                    {
                        fileNames.Add(fileName);
                    }
                }

                if (recursive)
                {
                    foreach (var subFolder in Directory.EnumerateDirectories(currentFolder))
                    {
                        if (visited.Add(ResolveFolderKey(subFolder)))
                        {
                            pending.Push(subFolder);
                        }
                    }
                }
            }
            catch
            {
                // unreadable folder (no permission, removed mid-scan, dead network share) - skip it
                // and keep scanning the rest rather than failing the whole add
            }
        }
    }

    /// <summary>
    /// The path a folder actually points at: the final symlink/junction target for links, the
    /// full path otherwise. Used to detect when two folders in a walk are the same directory.
    /// </summary>
    /// <summary>"48.2 s", "3:07" or "1:02:05" - the summary used to show raw milliseconds.</summary>
    internal static string FormatElapsed(TimeSpan elapsed)
    {
        if (elapsed.TotalSeconds < 59.95)
        {
            return elapsed.TotalSeconds.ToString("0.0", CultureInfo.CurrentCulture) + " s";
        }

        var rounded = TimeSpan.FromSeconds(Math.Round(elapsed.TotalSeconds));
        return rounded.TotalHours >= 1
            ? $"{(int)rounded.TotalHours}:{rounded.Minutes:00}:{rounded.Seconds:00}"
            : $"{rounded.Minutes}:{rounded.Seconds:00}";
    }

    private static string ResolveFolderKey(string path)
    {
        try
        {
            return Directory.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName
                   ?? Path.GetFullPath(path);
        }
        catch
        {
            return path;
        }
    }

    private async Task AddFilesAsync(IReadOnlyList<string> fileNames)
    {
        // Parsing can be slow (probing/loading each file), so do it off the UI thread and post
        // each file's result back so rows appear incrementally. Only show the "please wait"
        // overlay (with current file name + cancel) when adding more than one file.
        _addFilesCancellationTokenSource = new CancellationTokenSource();
        var token = _addFilesCancellationTokenSource.Token;
        AddingFilesProgressMax = fileNames.Count;
        AddingFilesProgressValue = 0;
        IsAddingFiles = fileNames.Count > 1;

        await Task.Run(() =>
        {
            lock (_addFileLock)
            {
                // A few workers hide per-file latency (network share, USB/HDD), and results come
                // back in file order, batched - one UI update per ~100 ms instead of two per file.
                var inputs = NormalizeVobSubPairs(fileNames);
                Dispatcher.UIThread.Post(() => AddingFilesProgressMax = inputs.Count);
                BatchConvertFileLoader.Load(
                    inputs,
                    AddFile,
                    BatchConvertFileLoader.DefaultMaxDegreeOfParallelism,
                    BatchConvertFileLoader.DefaultFlushInterval,
                    progress => Dispatcher.UIThread.Post(() =>
                    {
                        if (progress.NewItems.Count > 0)
                        {
                            _allBatchItems.AddRange(progress.NewItems);
                            AddFilteredItems(progress.NewItems);
                            MakeBatchItemsInfo();
                        }

                        AddingFilesProgressValue = progress.CompletedCount;
                        AddingFilesStatus = string.Format("{0}/{1}: {2}", progress.CompletedCount, inputs.Count, Path.GetFileName(progress.CurrentFileName));
                    }),
                    token);
            }
        });

        IsAddingFiles = false;
        AddingFilesStatus = string.Empty;
    }

    [RelayCommand]
    private async Task ShowSubtitleFormatPicker()
    {
        if (Window == null)
        {
            return;
        }

        var currentRealFormat = SubtitleFormat.AllSubtitleFormats.FirstOrDefault(p => p.Name == SelectedTargetFormat);
        var extraFormats = BuildExtraFormatPickerEntries();

        var viewModel = await _windowService.ShowDialogAsync<PickSubtitleFormatWindow, PickSubtitleFormatViewModel>(Window, vm =>
        {
            vm.Initialize(currentRealFormat ?? new SubRip(), new Subtitle(), extraFormats,
                currentRealFormat == null ? SelectedTargetFormat : null);
        });

        if (viewModel.OkPressed)
        {
            // Real formats round-trip through GetSelectedFormat().Name; the batch-only ones are only
            // identified by their (display) name.
            var selectedName = viewModel.GetSelectedFormat()?.Name ?? viewModel.SelectedSubtitleFormatName;
            if (!string.IsNullOrEmpty(selectedName) && selectedName != SelectedTargetFormat)
            {
                SelectedTargetFormat = selectedName;
            }
        }
    }

    // The batch-only output formats (image-based + plain/custom text) are not real SubtitleFormats, so
    // they must be added to the format picker explicitly. Text formats get a real preview; image-based
    // ones pass null (the picker shows a "no text preview" placeholder).
    private static IReadOnlyList<PickSubtitleFormatExtraFormat> BuildExtraFormatPickerEntries()
    {
        var sample = new List<Paragraph>
        {
            new("Hello, World!", 1000, 3000),
            new("This is a sample subtitle.", 3500, 6000),
        };

        var plainTextPreview = PlainTextFormatter.Generate(sample, Se.Settings.File.ExportPlainText.ToOptions());

        string? customTextPreview = null;
        var customFormats = Se.Settings.File.ExportCustomFormats.Select(c => new CustomFormatItem(c)).ToList();
        var selectedCustom = customFormats.FirstOrDefault(c => c.Name == Se.Settings.Tools.BatchConvert.CustomTextFormatName)
                             ?? customFormats.FirstOrDefault();
        if (selectedCustom != null)
        {
            customTextPreview = Nikse.SubtitleEdit.UiLogic.Export.CustomTextFormatter.GenerateCustomText(
                selectedCustom.ToTemplate(), sample, "Sample", string.Empty);
        }

        return new List<PickSubtitleFormatExtraFormat>
        {
            new(BatchConverter.FormatBluRaySup, null),
            new(BatchConverter.FormatVobSub, null),
            new(BatchConverter.FormatBdnXml, null),
            new(BatchConverter.FormatBdnXml8Bit, null),
            new(BatchConverter.FormatDostImage, null),
            new(BatchConverter.FormatFcpImage, null),
            new(BatchConverter.FormatDCinemaInterop, null),
            new(BatchConverter.FormatDCinemaSmpte2014, null),
            new(BatchConverter.FormatImagesWithTimeCodesInFileName, null),
            new(BatchConverter.FormatPlainText, plainTextPreview),
            new(BatchConverter.FormatCustomTextFormat, customTextPreview),
        };
    }

    private static Subtitle? TryLoadBdnXml(string fileName)
    {
        try
        {
            var lines = FileUtil.ReadAllLinesShared(fileName, LanguageAutoDetect.GetEncodingFromFile(fileName));
            var bdnXml = new BdnXml();
            if (!bdnXml.IsMine(lines, fileName))
            {
                return null;
            }

            var subtitle = new Subtitle();
            bdnXml.LoadSubtitle(subtitle, lines, fileName);
            if (subtitle.Paragraphs.Count == 0)
            {
                return null;
            }

            subtitle.OriginalFormat = bdnXml;
            return subtitle;
        }
        catch
        {
            return null;
        }
    }

    internal static IReadOnlyList<string> NormalizeVobSubPairs(IReadOnlyList<string> files)
    {
        if (!files.Any(f => f.EndsWith(".idx", StringComparison.OrdinalIgnoreCase)))
        {
            return files;
        }

        var paths = new HashSet<string>(files, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var file in files)
        {
            if (file.EndsWith(".idx", StringComparison.OrdinalIgnoreCase))
            {
                var sub = Path.ChangeExtension(file, ".sub");
                if (!File.Exists(sub))
                {
                    sub = Path.ChangeExtension(file, ".SUB");
                }

                try
                {
                    if (File.Exists(sub) && FileUtil.IsVobSub(sub))
                    {
                        if (!paths.Contains(sub))
                        {
                            result.Add(sub);
                        }

                        continue;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Let the normal file loader handle an unreadable pair.
                }
            }

            result.Add(file);
        }

        return result;
    }

    // Parses a file and returns the resulting item(s) without touching any shared collection,
    // so it is safe to call from several background threads at once (see BatchConvertFileLoader).
    // Callers append the returned items to _allBatchItems and the visible BatchItems on the UI
    // thread - _allBatchItems is read there (filtering, the info label), so mutating it from the
    // parse threads would race those reads.
    internal static List<BatchConvertItem> AddFile(string fileName)
    {
        var added = new List<BatchConvertItem>();
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var fileInfo = new FileInfo(fileName);

        Subtitle? subtitle = null;
        var format = Se.Language.General.Unknown;
        if ((ext == ".sup" && FileUtil.IsBluRaySup(fileName)) ||
            (ext != ".sup" && fileInfo.Length > 13 && FileUtil.IsBluRaySupByContent(fileName))) // e.g. a .sup saved as .sub
        {
            format = BatchConverter.FormatBluRaySup;
        }
        else if (ext == ".sup" && HdDvdSupParser.IsHdDvdSup(fileName))
        {
            format = BatchConverter.FormatHdDvdSup;
        }
        else if (ext == ".sup" && FileUtil.IsSpDvdSup(fileName))
        {
            format = BatchConverter.FormatDvdSup;
        }

        if (ext == ".sub" && FileUtil.IsVobSub(fileName))
        {
            var idxPath = BatchConverter.GetVobSubIndexPath(fileName);
            if (File.Exists(idxPath))
            {
                // Ignore empty language declarations. A single track keeps the old output name.
                var tracks = new Core.VobSub.Idx(idxPath).IdxParagraphs.DistinctBy(p => p.TrackIndex).ToList();
                if (tracks.Count > 1)
                {
                    foreach (var track in tracks)
                    {
                        var number = track.TrackIndex.ToString(CultureInfo.InvariantCulture);
                        added.Add(new BatchConvertItem(fileName, fileInfo.Length,
                            $"{BatchConverter.FormatVobSub} - {track.LanguageCode} #{number}", null)
                        {
                            TrackNumber = number,
                            LanguageCode = track.LanguageCode,
                        });
                    }

                    return added;
                }
            }

            format = BatchConverter.FormatVobSub;
        }

        if (ext == ".xml" && fileInfo.Length < 20_000_000)
        {
            // BDN xml only lives in SubtitleFormat.GetTextOtherFormats(), so neither Subtitle.Parse
            // nor the GetBinaryFormats() fallback below would ever find it. The "<BDN" requirement in
            // BdnXml.LoadSubtitle keeps this from stealing other xml formats like TTML.
            var bdnSubtitle = TryLoadBdnXml(fileName);
            if (bdnSubtitle != null)
            {
                format = BatchConverter.FormatBdnXml;
                subtitle = bdnSubtitle;
            }
        }

        // A transport stream saved under another video extension (e.g. an HLS web rip named .mp4)
        // - checked first, as the MP4/Matroska parsers below find nothing in it
        if (FileUtil.IsTransportStreamWithOtherVideoExtension(fileName))
        {
            format = "Transport Stream";
            added.Add(new BatchConvertItem(fileName, fileInfo.Length, format, subtitle));
            return added;
        }

        if (ext == ".mkv" || ext == ".mks")
        {
            using (var matroska = new MatroskaFile(fileName))
            {
                if (matroska.IsValid)
                {
                    var codecToFormat = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        {
                            { "S_VOBSUB", "VobSub" },
                            { "S_HDMV/PGS", "PGS" },
                            { "S_TEXT/UTF8", "SRT" },
                            { "S_TEXT/SSA", "SSA" },
                            { "S_TEXT/ASS", "ASS" },
                            { "S_DVBSUB", "DvdSub" },
                            { "S_HDMV/TEXTST", "TextST" }
                        };

                    var tracksByFormat = new Dictionary<string, List<string>>();

                    foreach (var track in matroska.GetTracks(true))
                    {
                        if (codecToFormat.TryGetValue(track.CodecId, out var formatName))
                        {
                            if (!tracksByFormat.ContainsKey(formatName))
                            {
                                tracksByFormat[formatName] = new List<string>();
                            }

                            tracksByFormat[formatName].Add(MakeMkvTrackInfoString(track));

                            format = $"Matroska/{formatName} - {MakeMkvTrackInfoString(track)}";
                            var matroskaBatchItem = new BatchConvertItem(fileName, fileInfo.Length, format, subtitle);
                            matroskaBatchItem.LanguageCode = track.Language;
                            matroskaBatchItem.TrackNumber = track.TrackNumber.ToString(CultureInfo.InvariantCulture);
                            added.Add(matroskaBatchItem);
                        }
                    }

                    if (tracksByFormat.Count == 0)
                    {
                        format = "No subtitle tracks";
                    }

                    return added;
                }
            }
        }
        else if (BatchConverter.IsMp4Extension(ext))
        {
            var mp4Files = new List<string>();
            var mp4Parser = new MP4Parser(fileName);
            var mp4SubtitleTracks = mp4Parser.GetSubtitleTracks();
            if (mp4Parser.VttcSubtitle?.Paragraphs.Count > 0)
            {
                var name = "MP4/WebVTT - " + mp4Parser.VttcLanguage;
                mp4Files.Add(name);
                var mp4BatchItem = new BatchConvertItem(fileName, fileInfo.Length, name, subtitle);
                mp4BatchItem.LanguageCode = mp4Parser.VttcLanguage;
                added.Add(mp4BatchItem);
            }

            foreach (var track in mp4SubtitleTracks)
            {
                if (track.Mdia.IsTextSubtitle || track.Mdia.IsClosedCaption)
                {
                    var name = $"MP4/#{mp4SubtitleTracks.IndexOf(track)} {track.Mdia.HandlerType} - {track.Mdia.Mdhd.Iso639ThreeLetterCode ?? track.Mdia.Mdhd.LanguageString}";
                    mp4Files.Add(name);
                    var mp4BatchItem = new BatchConvertItem(fileName, fileInfo.Length, name, subtitle);
                    mp4BatchItem.LanguageCode = track.Mdia.Mdhd.Iso639ThreeLetterCode ?? track.Mdia.Mdhd.LanguageString;
                        added.Add(mp4BatchItem);
                }
            }

            if (mp4Files.Count <= 0)
            {
                format = "No subtitle tracks";
            }

            return added;
        }
        else if (ext == ".mps" || ext == ".pmf" || ext == ".subs")
        {
            // PSP UMD Video: one item per subtitle stream (sub-stream 0x80 = #1)
            foreach (var track in UmdVideoSubtitleReader.Read(fileName))
            {
                var umdBatchItem = new BatchConvertItem(fileName, fileInfo.Length, BatchConverter.FormatUmdVideo, subtitle);
                umdBatchItem.TrackNumber = track.Key.ToString(CultureInfo.InvariantCulture);
                added.Add(umdBatchItem);
            }

            if (added.Count > 0)
            {
                return added;
            }
        }
        else if ((ext == ".ts" || ext == ".m2ts" || ext == ".mts" || ext == ".mpg" || ext == ".mpeg") &&
                 (FileUtil.IsTransportStream(fileName) || FileUtil.IsM2TransportStream(fileName)))
        {
            format = "Transport Stream";
            var tsBatchItem = new BatchConvertItem(fileName, fileInfo.Length, format, subtitle);
            added.Add(tsBatchItem);
            return added;
        }

        if (format == Se.Language.General.Unknown)
        {
            (subtitle, format) = DetectTextOrBinaryFormat(fileName, fileInfo.Length);
        }

        var batchItem = new BatchConvertItem(fileName, fileInfo.Length, format, subtitle);
        added.Add(batchItem);
        return added;
    }

    private static readonly Lock BinaryFormatDetectionLock = new();

    private static (Subtitle? Subtitle, string Format) DetectTextOrBinaryFormat(string fileName, long fileLength)
    {
        Subtitle? subtitle = null;
        List<string>? lines = null;
        var format = Se.Language.General.Unknown;
        if (fileLength < 20_000_000)
        {
            // Subtitle.Parse that is safe to run on several files at once (own format instances
            // and frame rate per thread)
            subtitle = ConcurrentSubtitleParser.Parse(fileName, out lines);
            if (subtitle != null)
            {
                format = subtitle.OriginalFormat.Name;
            }
        }

        if (format == Se.Language.General.Unknown)
        {
            // Only unrecognized files get here. The binary and load-only formats are fresh
            // instances (frame rate kept local like above), but EBU STL still writes its teletext
            // flags to the global settings - so one file at a time.
            lock (BinaryFormatDetectionLock)
            {
                return DetectBinaryOrLoadOnlyFormat(fileName, fileLength, lines);
            }
        }

        return (subtitle, format);
    }

    /// <param name="lines">The text lines the text parse already read (null if none) - reused for the load-only formats.</param>
    private static (Subtitle? Subtitle, string Format) DetectBinaryOrLoadOnlyFormat(string fileName, long fileLength, List<string>? lines)
    {
        Subtitle? subtitle = null;
        var format = Se.Language.General.Unknown;
        foreach (var f in SubtitleFormat.GetBinaryFormats(false))
        {
            f.KeepDeclaredFrameRateLocal = true;
            if (f.IsMine(null, fileName))
            {
                subtitle = new Subtitle();
                f.LoadSubtitle(subtitle, null, fileName);
                subtitle.OriginalFormat = f;
                format = f.Name;
                break; // format found, exit the loop
            }
        }

        // The load-only text formats (WSB, FTE, the JSON "load only" types, ...) - like File > Open.
        // This replaces a second, identical Subtitle.Parse that could only fail again.
        if (format == Se.Language.General.Unknown && fileLength < 20_000_000)
        {
            // Reuse the lines the text parse read (same encoding detection) instead of detecting
            // the encoding and reading the file a second time.
            subtitle = lines != null
                ? LoadOnlyTextFormatLoader.TryLoad(lines, fileName)
                : LoadOnlyTextFormatLoader.TryLoad(fileName, LanguageAutoDetect.GetEncodingFromFile(fileName));
            if (subtitle != null)
            {
                format = subtitle.OriginalFormat.Name;
            }
        }

        return (subtitle, format);
    }

    private static string MakeMkvTrackInfoString(MatroskaTrackInfo track)
    {
        return (track.Language ?? "undefined") + (track.IsForced ? " (forced)" : string.Empty) + " #" + track.TrackNumber;
    }

    private void MakeBatchItemsInfo()
    {
        var total = _allBatchItems.Count;
        var shown = BatchItems.Count;

        IsTransportStreamSettingsVisible = _allBatchItems.Any(p => p.Format != null && p.Format.StartsWith("Transport Stream", StringComparison.Ordinal));

        if (total == 0)
        {
            BatchItemsInfo = string.Empty;
        }
        else if (IsFilterActive)
        {
            // With a filter on, only the visible files get converted - show that count next to the total.
            BatchItemsInfo = string.Format(Se.Language.General.XOfYFiles, shown, total);
        }
        else if (total == 1)
        {
            BatchItemsInfo = Se.Language.General.OneFile;
        }
        else
        {
            BatchItemsInfo = string.Format(Se.Language.General.XFiles, total);
        }
    }

    [RelayCommand]
    private async Task AutoTranslateBrowseModel()
    {
        // OpenAI-compatible servers list their models at GET {base}/v1/models instead of /api/tags.
        if (SelectedAutoTranslator is OpenAiCompatibleTranslate or OpenAiCompatibleAdvancedTranslate or LmStudioTranslate or LmStudioAdvancedTranslate)
        {
            var isOpenAiCompatible = SelectedAutoTranslator is OpenAiCompatibleTranslate;
            var isOpenAiCompatibleAdvanced = SelectedAutoTranslator is OpenAiCompatibleAdvancedTranslate;
            var isLmStudio = SelectedAutoTranslator is LmStudioTranslate;
            var openAiUrl = !string.IsNullOrWhiteSpace(AutoTranslateUrl)
                ? AutoTranslateUrl.Trim()
                : isOpenAiCompatible || isOpenAiCompatibleAdvanced ? OpenAiCompatibleTranslate.DefaultUrl
                : isLmStudio ? LmStudioTranslate.DefaultUrl : LmStudioAdvancedTranslate.DefaultUrl;
            var apiKey = AutoTranslateApiKey; // a server that asks for a key asks for it on the model list too
            var openAiResult = await _windowService.ShowDialogAsync<PickOllamaModelWindow, PickOllamaModelViewModel>(Window!,
                vm => { vm.InitializeOpenAiCompatible(Se.Language.General.PickModel, AutoTranslateModel, openAiUrl, apiKey); });

            if (openAiResult is { OkPressed: true, SelectedModel: not null })
            {
                AutoTranslateModel = openAiResult.SelectedModel;
                if (isOpenAiCompatible)
                {
                    Se.Settings.AutoTranslate.OpenAiCompatibleModel = openAiResult.SelectedModel;
                }
                else if (isOpenAiCompatibleAdvanced)
                {
                    Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedModel = openAiResult.SelectedModel;
                }
                else if (isLmStudio)
                {
                    Se.Settings.AutoTranslate.LmStudioModel = openAiResult.SelectedModel;
                }
                else
                {
                    Se.Settings.AutoTranslate.LmStudioAdvancedModel = openAiResult.SelectedModel;
                }

                SaveSettings();
            }

            return;
        }

        // Both Ollama engines list the same installed models; the picker only needs the host,
        // so the advanced engine's /v1/chat/completions URL works as-is (it strips the path).
        var isAdvanced = SelectedAutoTranslator is OllamaAdvancedTranslate;
        var model = isAdvanced ? Se.Settings.AutoTranslate.OllamaAdvancedModel : Se.Settings.AutoTranslate.OllamaModel;

        // The models of the server in the URL box, asked with the key next to it - both may be
        // typed and not saved yet.
        var url = TypedUrlOr(isAdvanced ? Se.Settings.AutoTranslate.OllamaAdvancedUrl : Se.Settings.AutoTranslate.OllamaUrl);
        var ollamaApiKey = AutoTranslateApiKey;

        var result = await _windowService.ShowDialogAsync<PickOllamaModelWindow, PickOllamaModelViewModel>(Window!,
            vm => { vm.Initialize(Se.Language.General.PickOllamaModel, model, url, apiKey: ollamaApiKey); });

        if (result is { OkPressed: true, SelectedModel: not null })
        {
            AutoTranslateModel = result.SelectedModel;
            if (isAdvanced)
            {
                Se.Settings.AutoTranslate.OllamaAdvancedModel = result.SelectedModel;
            }
            else
            {
                Se.Settings.AutoTranslate.OllamaModel = result.SelectedModel;
            }

            SaveSettings();
        }
    }

    // Batch size, context history, synopsis/glossary/style and sampling for the advanced engine -
    // the same window the Auto-translate window opens, editing the same shared settings.
    [RelayCommand]
    private async Task ShowLlamaCppAdvancedSettings()
    {
        if (Window == null)
        {
            return;
        }

        await _windowService.ShowDialogAsync<LlamaCppAdvancedSettingsWindow, LlamaCppAdvancedSettingsViewModel>(
            Window,
            vm => vm.Initialize(null, SelectedSourceLanguage?.Code, SelectedTargetLanguage?.Code,
                (SelectedAutoTranslator as OpenAiCompatibleAdvancedTranslate)?.Settings));
    }

    /// <summary>
    /// Installed build, pinned release and install status for CrispASR - the same dialog the
    /// Auto-translate window's gear opens, and where the MADLAD build is switched.
    /// </summary>
    [RelayCommand]
    private async Task ShowCrispAsrEngineSettings()
    {
        if (Window == null)
        {
            return;
        }

        var originalFolder = Se.CrispAsrFolder;
        await CrispAsrTranslateDownloadHelper.ShowEngineSettingsAsync(Window, _windowService);
        if (originalFolder != Se.CrispAsrFolder)
        {
            SelectedCrispAsrModel = CrispAsrTranslateDownloadHelper.PopulateModels(CrispAsrModels, SelectedCrispAsrModel?.Model.Name);
        }

        RefreshAutoTranslateEngineDots?.Invoke();
    }

    /// <summary>
    /// Installed backend, pinned release and install status for llama.cpp - the same dialog the
    /// Auto-translate window's gear opens. Its download button routes back through
    /// <see cref="RedownloadLlamaCppEngineAsync"/> so a running server is stopped first and the
    /// model list and status dots refresh afterwards.
    /// </summary>
    [RelayCommand]
    private async Task ShowLlamaCppEngineSettings()
    {
        if (Window == null)
        {
            return;
        }

        await _windowService.ShowDialogAsync<LlamaCppEngineSettingsWindow, LlamaCppEngineSettingsViewModel>(
            Window,
            vm => vm.Initialize(RedownloadLlamaCppEngineAsync));

        PopulateLlamaCppModels();
        RefreshAutoTranslateEngineDots?.Invoke();
    }

    private async Task RedownloadLlamaCppEngineAsync()
    {
        if (Window == null)
        {
            return;
        }

        LlamaCppServerManager.StopServer();

        // No forced variant: the user picks CPU/Vulkan/CUDA, which is how to change the installed build.
        await LlamaCppDownloadHelper.DownloadAsync(
            Window,
            _windowService,
            SelectedLlamaCppModel?.Model,
            forceEngineDownload: true);

        PopulateLlamaCppModels();
        RefreshAutoTranslateEngineDots?.Invoke(); // the engine binary just changed - amber -> green
    }

    // Prompt (plus request delay, max bytes, keep music lines and the merge strategy) for the
    // selected engine - the same window the Auto-translate window's settings button opens, editing
    // the same shared settings. Its OK writes both Se.Settings.AutoTranslate and Configuration.Settings.Tools,
    // so a prompt edited here reaches the batch run too.
    [RelayCommand]
    private async Task ShowTranslateSettings()
    {
        if (Window == null || SelectedAutoTranslator == null)
        {
            return;
        }

        var translator = SelectedAutoTranslator;
        await _windowService.ShowDialogAsync<TranslateSettingsWindow, TranslateSettingsViewModel>(
            Window,
            vm => vm.LoadValues(translator));
    }

    [RelayCommand]
    private async Task RemoveSelectedFiles()
    {
        if (Window == null)
        {
            return;
        }

        var selectedItems = FileGrid.SelectedItems?.Cast<BatchConvertItem>().ToList() ?? new List<BatchConvertItem>();
        if (selectedItems.Count == 0)
        {
            return;
        }

        if (Se.Settings.General.PromptBeforeDelete)
        {
            var message = selectedItems.Count > 1
                ? string.Format(Se.Language.General.RemoveSelectedFilesX, selectedItems.Count)
                : Se.Language.General.RemoveSelectedFile;

            var result = await MessageBox.Show(
                Window,
                Se.Language.General.Remove,
                message,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (result != MessageBoxResult.Yes)
            {
                return;
            }
        }

        SelectedBatchItem = _batchItems.RemoveSelection(_allBatchItems, selectedItems);
        MakeBatchItemsInfo();
    }

    [RelayCommand]
    private void OpenContainingFolder()
    {
        var selectedItem = SelectedBatchItem;
        if (selectedItem == null || Window == null)
        {
            return;
        }

        _folderHelper.OpenFolderWithFileSelected(Window!, selectedItem.FileName);
    }

    [RelayCommand]
    private void ClearAllFiles()
    {
        BatchItems.Clear();
        _allBatchItems.Clear();
        MakeBatchItemsInfo();
    }

    [RelayCommand]
    private async Task ShowOutputProperties()
    {
        await _windowService.ShowDialogAsync<BatchConvertSettingsWindow, BatchConvertSettingsViewModel>(Window!);
        UpdateOutputProperties();
    }

    [RelayCommand]
    private async Task ShowTransportStreamSettings()
    {
        await _windowService.ShowDialogAsync<BatchConvertTsSettingsWindow, BatchConvertTsSettingsViewModel>(Window!,
            vm => vm.Initialize((SelectedBatchItem ?? BatchItems.FirstOrDefault())?.FileName));
    }

    [RelayCommand]
    private void SelectAll()
    {
        foreach (BatchConvertFunction batchConvertFunction in BatchFunctions)
        {
            batchConvertFunction.IsSelected = true;
        }
    }

    [RelayCommand]
    private void InvertSelection()
    {
        foreach (BatchConvertFunction batchConvertFunction in BatchFunctions)
        {
            batchConvertFunction.IsSelected = !batchConvertFunction.IsSelected;
        }
    }

    [RelayCommand]
    private void SelectNone()
    {
        foreach (BatchConvertFunction batchConvertFunction in BatchFunctions)
        {
            batchConvertFunction.IsSelected = false;
        }
    }

    private void RefreshPresetNames(string? selectName)
    {
        _isApplyingPreset = true;
        try
        {
            PresetNames.Clear();
            foreach (var name in Se.Settings.Tools.BatchConvert.Presets
                         .Select(p => p.Name)
                         .OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase))
            {
                PresetNames.Add(name);
            }

            SelectedPresetName = selectName != null && PresetNames.Contains(selectName) ? selectName : null;
        }
        finally
        {
            _isApplyingPreset = false;
        }
    }

    [RelayCommand]
    private async Task SavePreset()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<PromptTextBoxWindow, PromptTextBoxViewModel>(Window, vm =>
        {
            vm.Initialize(Se.Language.Tools.BatchConvert.PresetName, SelectedPresetName ?? string.Empty, 300, 20, returnSubmits: true);
        });

        var name = (result.Text ?? string.Empty).Trim();
        if (!result.OkPressed || name.Length == 0)
        {
            return;
        }

        // Push the current function selection + settings into Se.Settings.Tools.BatchConvert, then
        // store a JSON copy of it - without the preset list itself.
        SaveSettings();
        var settings = Se.Settings.Tools.BatchConvert;
        var presets = settings.Presets;
        string json;
        settings.Presets = new List<SeBatchConvertPreset>();
        try
        {
            json = JsonSerializer.Serialize(settings, SeJsonContext.Default.SeBatchConvert);
        }
        finally
        {
            settings.Presets = presets;
        }

        presets.RemoveAll(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
        var tools = Se.Settings.Tools;
        presets.Add(new SeBatchConvertPreset
        {
            Name = name,
            Settings = json,
            MergeSameText = CloneJson(tools.MergeSameText, SeJsonContext.Default.SeMergeSameText),
            MergeSameTimeCode = CloneJson(tools.MergeSameTimeCode, SeJsonContext.Default.SeMergeSameTimeCode),
            BridgeGaps = CloneJson(tools.BridgeGaps, SeJsonContext.Default.SeBridgeGaps),
            ApplyMinGapMilliseconds = tools.ApplyMinGapMilliseconds,
            SplitRebalanceLongLinesSplit = tools.SplitRebalanceLongLinesSplit,
            SplitRebalanceLongLinesRebalance = tools.SplitRebalanceLongLinesRebalance,
            SplitRebalanceLongLinesRebalanceOnlyTooLong = tools.SplitRebalanceLongLinesRebalanceOnlyTooLong,
            SplitRebalanceLongLinesSingleLineMaxLength = tools.SplitRebalanceLongLinesSingleLineMaxLength,
            SplitRebalanceLongLinesMaxNumberOfLines = tools.SplitRebalanceLongLinesMaxNumberOfLines,
            SplitRebalanceLongLinesUnbreakShorterThan = tools.SplitRebalanceLongLinesUnbreakShorterThan,
        });
        Se.SaveSettings();
        RefreshPresetNames(name);
    }

    [RelayCommand]
    private async Task DeletePreset()
    {
        var name = SelectedPresetName;
        if (Window == null || string.IsNullOrEmpty(name))
        {
            return;
        }

        var answer = await MessageBox.Show(
            Window,
            Se.Language.Tools.BatchConvert.DeletePreset,
            string.Format(Se.Language.Tools.BatchConvert.DeletePresetX, name),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        Se.Settings.Tools.BatchConvert.Presets.RemoveAll(p => p.Name == name);
        Se.SaveSettings();
        RefreshPresetNames(null);
    }

    partial void OnSelectedPresetNameChanged(string? value)
    {
        if (_isApplyingPreset || string.IsNullOrEmpty(value))
        {
            return;
        }

        ApplyPreset(value);
    }

    private void ApplyPreset(string name)
    {
        var current = Se.Settings.Tools.BatchConvert;
        var preset = current.Presets.FirstOrDefault(p => p.Name == name);
        if (preset == null)
        {
            return;
        }

        SeBatchConvert? loaded;
        try
        {
            loaded = JsonSerializer.Deserialize(preset.Settings, SeJsonContext.Default.SeBatchConvert);
        }
        catch (Exception exception)
        {
            SeLogger.Error(exception, "Batch convert: could not load preset " + name);
            return;
        }

        if (loaded == null)
        {
            return;
        }

        // The preset list and the file filter are not part of a preset.
        loaded.Presets = current.Presets;
        loaded.LastFilterItem = current.LastFilterItem;
        Se.Settings.Tools.BatchConvert = loaded;

        var tools = Se.Settings.Tools;
        if (preset.MergeSameText != null)
        {
            tools.MergeSameText = CloneJson(preset.MergeSameText, SeJsonContext.Default.SeMergeSameText);
        }

        if (preset.MergeSameTimeCode != null)
        {
            tools.MergeSameTimeCode = CloneJson(preset.MergeSameTimeCode, SeJsonContext.Default.SeMergeSameTimeCode);
        }

        if (preset.BridgeGaps != null)
        {
            tools.BridgeGaps = CloneJson(preset.BridgeGaps, SeJsonContext.Default.SeBridgeGaps);
        }

        if (preset.ApplyMinGapMilliseconds.HasValue)
        {
            tools.ApplyMinGapMilliseconds = preset.ApplyMinGapMilliseconds.Value;
        }

        tools.SplitRebalanceLongLinesSplit = preset.SplitRebalanceLongLinesSplit ?? tools.SplitRebalanceLongLinesSplit;
        tools.SplitRebalanceLongLinesRebalance = preset.SplitRebalanceLongLinesRebalance ?? tools.SplitRebalanceLongLinesRebalance;
        tools.SplitRebalanceLongLinesRebalanceOnlyTooLong = preset.SplitRebalanceLongLinesRebalanceOnlyTooLong ?? tools.SplitRebalanceLongLinesRebalanceOnlyTooLong;
        tools.SplitRebalanceLongLinesSingleLineMaxLength = preset.SplitRebalanceLongLinesSingleLineMaxLength ?? tools.SplitRebalanceLongLinesSingleLineMaxLength;
        tools.SplitRebalanceLongLinesMaxNumberOfLines = preset.SplitRebalanceLongLinesMaxNumberOfLines ?? tools.SplitRebalanceLongLinesMaxNumberOfLines;
        tools.SplitRebalanceLongLinesUnbreakShorterThan = preset.SplitRebalanceLongLinesUnbreakShorterThan ?? tools.SplitRebalanceLongLinesUnbreakShorterThan;

        _isApplyingPreset = true;
        try
        {
            // LoadSettings only sets the chosen option of these radio groups to true.
            NormalCasing = false;
            FixNamesOnly = false;
            AllUppercase = false;
            AllLowercase = false;
            RtlFixViaUniCode = false;
            RtlRemoveUniCode = false;
            RtlReverseStartEnd = false;

            LoadSettings();

            var activeFunctions = loaded.ActiveFunctions ?? Array.Empty<string>();
            foreach (var function in BatchFunctions)
            {
                function.IsSelected = activeFunctions.Contains(function.Type.ToString());
            }
        }
        finally
        {
            _isApplyingPreset = false;
        }

        ComboBoxSubtitleFormatChanged();
        SelectedFunctionChanged();
    }

    private static T CloneJson<T>(T value, JsonTypeInfo<T> typeInfo) where T : new()
    {
        return JsonSerializer.Deserialize(JsonSerializer.Serialize(value, typeInfo), typeInfo) ?? new T();
    }

    internal void OnKeyDown(KeyEventArgs e) => UiUtil.CloseOnEscapeOrShowHelp(e, Window, "features/batch-convert");

    private BatchConvertConfig MakeBatchConvertConfig()
    {
        var activeFunctions = BatchFunctions.Where(p => p.IsSelected).Select(p => p.Type).ToList();

        if (activeFunctions.Contains(BatchConvertFunctionType.AutoTranslate))
        {
            UpdateAutoTranslateSettings();
        }

        return new BatchConvertConfig
        {
            SaveInSourceFolder = Se.Settings.Tools.BatchConvert.SaveInSourceFolder,
            OutputFolder = Se.Settings.Tools.BatchConvert.OutputFolder,
            Overwrite = Se.Settings.Tools.BatchConvert.Overwrite,
            ForcedCues = Se.Settings.Tools.BatchConvert.ForcedCues,
            KeepSourceTimestamp = Se.Settings.Tools.BatchConvert.KeepSourceTimestamp,
            TargetFormatName = SelectedTargetFormat ?? string.Empty,
            TargetEncoding = Se.Settings.Tools.BatchConvert.TargetEncoding,
            AssaUseSourceStylesIfPossible = Se.Settings.Tools.BatchConvert.AssaUseSourceStylesIfPossible,
            AssaHeader = Se.Settings.Tools.BatchConvert.AssaHeader,
            AssaFooter = Se.Settings.Tools.BatchConvert.AssaFooter,
            AssaKeepSourceEmbeddedFonts = Se.Settings.Tools.BatchConvert.AssaKeepSourceEmbeddedFonts,
            EbuHeader = Se.Settings.Tools.BatchConvert.EbuHeader ?? string.Empty,
            EbuJustificationCode = (byte)Math.Clamp(Se.Settings.Tools.BatchConvert.EbuJustificationCode, 0, 3),
            PacCodePage = Se.Settings.File.ExportPacCodePage,
            PacSecondaryCodePage = Se.Settings.File.ExportPacSecondaryCodePage,
            Cavena890TranslatedTitle = Se.Settings.Tools.BatchConvert.Cavena890TranslatedTitle ?? string.Empty,
            Cavena890OriginalTitle = Se.Settings.Tools.BatchConvert.Cavena890OriginalTitle ?? string.Empty,
            Cavena890Translator = Se.Settings.Tools.BatchConvert.Cavena890Translator ?? string.Empty,
            Cavena890Comment = Se.Settings.Tools.BatchConvert.Cavena890Comment ?? string.Empty,
            Cavena890StartOfMessage = Se.Settings.Tools.BatchConvert.Cavena890StartOfProgrammeMs > 0
                ? new TimeCode(Se.Settings.Tools.BatchConvert.Cavena890StartOfProgrammeMs).ToHHMMSSFF()
                : string.Empty,
            DvbTeletextPageNumber = Se.Settings.File.ExportDvbTeletextPageNumber,
            DvbTeletextLanguageCode = Se.Settings.File.ExportDvbTeletextLanguageCode ?? "eng",
            DvbTeletextHearingImpaired = Se.Settings.File.ExportDvbTeletextHearingImpaired,
            ForceCrLf = Se.Settings.General.ForceCrLfOnSave,

            AdjustDuration = new BatchConvertConfig.AdjustDurationSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.AdjustDisplayDuration),
                AdjustmentType = SelectedAdjustType.Type,
                Percentage = AdjustPercent,
                FixedMilliseconds = (int)AdjustFixed,
                MaxCharsPerSecond = AdjustRecalculateMaxCharacterPerSecond,
                OptimalCharsPerSecond = AdjustRecalculateOptimalCharacterPerSecond,
                Seconds = AdjustSeconds,
            },

            AutoTranslate = new BatchConvertConfig.AutoTranslateSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.AutoTranslate),
                Translator = SelectedAutoTranslator,
                SourceLanguage = SelectedSourceLanguage ?? SourceLanguages.First(),
                TargetLanguage = SelectedTargetLanguage ?? TargetLanguages.First(),
                ExtraTargetLanguages = GetExtraTargetLanguages(),
            },

            ChangeCasing = new BatchConvertConfig.ChangeCasingSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.ChangeCasing),

                NormalCasing = NormalCasing,
                NormalCasingOnlyUpper = NormalCasingOnlyUpper,
                NormalCasingFixNames = NormalCasingFixNames,
                FixNamesOnly = FixNamesOnly,
                AllLowercase = AllLowercase,
                AllUppercase = AllUppercase,
                OnlyActorsOrStyles = ChangeCasingOnlyActorsOrStyles ?? string.Empty,
            },

            ChangeSpeed = new BatchConvertConfig.ChangeSpeedSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.ChangeSpeed),
                SpeedPercent = ChangeSpeedPercent,
            },

            ChangeFrameRate = new BatchConvertConfig.ChangeFrameRateSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.ChangeFrameRate),
                FromFrameRate = SelectedFromFrameRate,
                ToFrameRate = SelectedToFrameRate,
            },

            DeleteLines = new BatchConvertConfig.DeleteLinesSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.DeleteLines),
                DeleteXFirst = DeleteXFirstLines,
                DeleteXLast = DeleteXLastLines,
                DeleteContains = DeleteLinesContains,
                DeleteActorsOrStyles = DeleteActorsOrStyles,
            },

            FixCommonErrors = new BatchConvertConfig.FixCommonErrorsSettings2
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.FixCommonErrors),
                Profile = FixCommonErrorsProfile,
            },

            MergeLinesWithSameTexts = new BatchConvertConfig.MergeLinesWithSameTextsSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.MergeLinesWithSameText),
                IncludeIncrementingLines = MergeSameTextIncludeIncrementingLines,
                IncludeRollUpCaptions = MergeSameTextIncludeRollUpCaptions,
                MaxMillisecondsBetweenLines = MergeSameTextMaxMillisecondsBetweenLines,
            },

            MergeLinesWithSameTimeCodes = new BatchConvertConfig.MergeLinesWithSameTimeCodesSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.MergeLinesWithSameTimeCodes),
                MaxMillisecondsDifference = MergeSameTimeMaxMillisecondsDifference,
                MergeDialog = MergeSameTimeMergeDialog,
                AutoBreak = MergeSameTimeAutoBreak,
            },

            OffsetTimeCodes = new BatchConvertConfig.OffsetTimeCodesSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.OffsetTimeCodes),
                Forward = OffsetTimeCodesForward,
                Milliseconds = (long)OffsetTimeCodesTime.TotalMilliseconds,
            },

            AddFormatting = new BatchConvertConfig.AddFormattingSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.AddFormatting),
                AddItalic = FormattingAddItalic,
                AddBold = FormattingAddBold,
                AddUnderline = FormattingAddUnderline,
                AddColor = FormattingAddColor,
                AddColorValue = FormattingAddColorValue,
                AddAlignment = FormattingAddAlignmentTag,
                AddAlignmentValue = SelectedAlignmentTagOption?.Code ?? "an2",
            },

            FixMarkup = activeFunctions.Contains(BatchConvertFunctionType.FixMarkup) ? MarkupOptions.Selected : MarkupFixes.None,
            RemoveFormatting = new BatchConvertConfig.RemoveFormattingSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.RemoveFormatting),
                RemoveAll = FormattingRemoveAll,
                RemoveItalic = FormattingRemoveItalic,
                RemoveBold = FormattingRemoveBold,
                RemoveUnderline = FormattingRemoveUnderline,
                RemoveColor = FormattingRemoveColors,
                RemoveFontName = FormattingRemoveFontTags,
                RemoveFontSize = FormattingRemoveFontSize,
                RemoveAlignment = FormattingRemoveAlignmentTags,
            },

            RightToLeft = new BatchConvertConfig.RightToLeftSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.FixRightToLeft),
                FixViaUnicode = RtlFixViaUniCode,
                RemoveUnicode = RtlRemoveUniCode,
                ReverseStartEnd = RtlReverseStartEnd,
            },

            BridgeGaps = new BatchConvertConfig.BridgeGapsSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.BridgeGaps),
                BridgeGapsSmallerThanMsOrFrames = BridgeGapsSmallerThanMsOrFrames,
                MinGapMsOrFrames = BridgeGapsMinGapMsOrFrames,
                UseFrames = Se.Settings.General.UseFrameMode,
                PercentForLeft = BridgeGapsPercentForLeft,
            },

            ApplyMinGap = new BatchConvertConfig.ApplyMinGapSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.ApplyMinGap),
                MinGapMs = MinGapMs,
            },

            SplitBreakLongLines = new BatchConvertConfig.SplitBreakLongLinesSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.SplitBreakLongLines),
                SplitLongLines = SplitBreakSplitLongLines,
                RebalanceLongLines = SplitBreakRebalanceLongLines,
                RebalanceOnlyLinesTooLong = SplitBreakRebalanceOnlyLinesTooLong,
                UnbreakLinesShorterThan = SplitBreakUnbreakLinesShorterThan,
                MaxNumberOfLines = SplitBreakMaxNumberOfLines,
                SingleLineMaxLength = SplitBreakSingleLineMaxLength,
            },

            MultipleReplace = new BatchConvertConfig.MultipleReplaceSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.MultipleReplace),
            },

            RemoveTextForHearingImpaired = new BatchConvertConfig.RemoveTextForHearingImpairedSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.RemoveTextForHearingImpaired),
            },

            RemoveLineBreaks = new BatchConvertConfig.RemoveLineBreaksSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.RemoveLineBreaks),
                OnlyShortLines = RemoveLineBreaksOnlyShortLines,
            },

            AssaChangeResolution = new BatchConvertConfig.AssaChangeResolutionSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.AssaChangeResolution),
                TargetWidth = AssaChangeResolutionTargetWidth,
                TargetHeight = AssaChangeResolutionTargetHeight,
                ChangeMargins = AssaChangeResolutionChangeMargins,
                ChangeFontSize = AssaChangeResolutionChangeFontSize,
                ChangePosition = AssaChangeResolutionChangePosition,
                ChangeDrawing = AssaChangeResolutionChangeDrawing,
            },

            AssaChangeStyle = new BatchConvertConfig.AssaChangeStyleSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.AssaChangeStyle),
                FromStyle = AssaChangeStyleFromStyle ?? string.Empty,
                ToStyle = AssaChangeStyleToStyle ?? string.Empty,
                ImportedStyleHeader = AssaChangeStyleImportedStyleHeader ?? string.Empty,
                TrimUnusedStyles = AssaChangeStyleTrimUnusedStyles,
            },

            AssaChangeStyleProperties = new BatchConvertConfig.AssaChangeStylePropertiesSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.AssaChangeStyleProperties),
                SetSpacing = AssaChangeStylePropertiesSetSpacing,
                Spacing = AssaChangeStylePropertiesSpacing,
                SetAlignment = AssaChangeStylePropertiesSetAlignment,
                Alignment = SelectedAssaChangeStylePropertiesAlignment?.Code ?? "an2",
            },

            AssaEmbedFonts = new BatchConvertConfig.AssaEmbedFontsSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.AssaEmbedFonts),
                TrimFonts = AssaEmbedFontsTrim,
            },

            MergeShortLines = new BatchConvertConfig.MergeShortLinesSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.MergeShortLines),
                MaxCharacters = MergeShortLinesMaxCharacters,
                MaxMillisecondsBetweenLines = MergeShortLinesMaxMillisecondsBetweenLines,
                OnlyContinuationLines = MergeShortLinesOnlyContinuationLines,
            },

            ApplyDurationLimits = new BatchConvertConfig.ApplyDurationLimitsSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.ApplyDurationLimits),
                FixMinDurationMs = ApplyDurationLimitsFixMin,
                MinDurationMs = ApplyDurationLimitsMinDurationMs,
                FixMaxDurationMs = ApplyDurationLimitsFixMax,
                MaxDurationMs = ApplyDurationLimitsMaxDurationMs,
            },

            AutoBalanceLines = new BatchConvertConfig.AutoBalanceLinesSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.AutoBalanceLines),
            },

            SortBy = new BatchConvertConfig.SortBySettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.SortBy),
                SortBy = SelectedSortByOption?.Key ?? "Number",
                Descending = SortByDescending,
            },

            BeautifyTimeCodes = new BatchConvertConfig.BeautifyTimeCodesSettings2
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.BeautifyTimeCodes),
                SnapToShotChanges = BeautifyTimeCodesSnapToShotChanges,
                UseFixedFrameRate = BeautifyTimeCodesUseFixedFrameRate,
                FixedFrameRate = SelectedBeautifyTimeCodesFrameRate,
            },

            SnapTimeCodesToFrames = new BatchConvertConfig.SnapTimeCodesToFramesSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.SnapTimeCodesToFrames),
                UseFixedFrameRate = SnapTimeCodesToFramesUseFixedFrameRate,
                FixedFrameRate = SelectedSnapTimeCodesToFramesFrameRate,
            },

            ConvertColorsToDialog = new BatchConvertConfig.ConvertColorsToDialogSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.ConvertColorsToDialog),
                RemoveColorTags = ConvertColorsToDialogRemoveColorTags,
                AddNewLines = ConvertColorsToDialogAddNewLines,
                ReBreakLines = ConvertColorsToDialogReBreakLines,
            },

            RemoveUnicodeControlCharacters = new BatchConvertConfig.RemoveUnicodeControlCharactersSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.RemoveUnicodeControlCharacters),
            },

            Renumber = new BatchConvertConfig.RenumberSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.Renumber),
                StartNumber = RenumberStartNumber,
            },

            MergeContinuationLines = new BatchConvertConfig.MergeContinuationLinesSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.MergeContinuationLines),
                MaxMillisecondsBetweenLines = MergeContinuationLinesMaxMillisecondsBetweenLines,
                MaxCharacters = MergeContinuationLinesMaxCharacters,
            },

            RunPlugin = new BatchConvertConfig.RunPluginSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.RunPlugin),
                PluginName = SelectedRunPluginName ?? Se.Settings.Tools.BatchConvert.RunPluginName,
                Plugin = GetSelectedRunPlugin(),
            },

            ConvertActors = new BatchConvertConfig.ConvertActorsSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.ConvertActors),
                FromType = SelectedConvertActorsFromType?.Type ?? ConvertActorType.InlineSquareBrackets,
                ToType = SelectedConvertActorsToType?.Type ?? ConvertActorType.Actor,
                SetColor = ConvertActorsSetColor,
                Color = ConvertActorsColor,
                ChangeCasing = ConvertActorsChangeCasing,
                CasingIndex = ConvertActorsCasingIndex,
                OnlyNames = ConvertActorsOnlyNames,
            },

            MergeTranslationWithOriginal = new BatchConvertConfig.MergeTranslationWithOriginalSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.MergeTranslationWithOriginal),
                StyleOriginal = MergeTwoSubtitlesHelper.BuildSsaStyle(MergeTwoSubtitlesHelper.StyleName1,
                    MergeTranslationWithOriginalFontName1, MergeTranslationWithOriginalFontSize1,
                    MergeTranslationWithOriginalBold1, MergeTranslationWithOriginalItalic1,
                    MergeTranslationWithOriginalPrimaryColor1, MergeTranslationWithOriginalOutlineColor1,
                    MergeTranslationWithOriginalOutlineWidth1, MergeTranslationWithOriginalShadowWidth1,
                    MergeTranslationWithOriginalAlignTop1),
                StyleTranslation = MergeTwoSubtitlesHelper.BuildSsaStyle(MergeTwoSubtitlesHelper.StyleName2,
                    MergeTranslationWithOriginalFontName2, MergeTranslationWithOriginalFontSize2,
                    MergeTranslationWithOriginalBold2, MergeTranslationWithOriginalItalic2,
                    MergeTranslationWithOriginalPrimaryColor2, MergeTranslationWithOriginalOutlineColor2,
                    MergeTranslationWithOriginalOutlineWidth2, MergeTranslationWithOriginalShadowWidth2,
                    MergeTranslationWithOriginalAlignTop2),
            },

            AdjustImageColors = new BatchConvertConfig.AdjustImageColorsSettings
            {
                IsActive = activeFunctions.Contains(BatchConvertFunctionType.AdjustImageColors),
                AdjustBrightness = ImageAdjustBrightnessOn,
                Brightness = ImageAdjustBrightness,
                Contrast = ImageAdjustContrast,
                Gamma = ImageAdjustGamma,
                AdjustAlpha = ImageAdjustAlphaOn,
                AlphaAdjustment = ImageAdjustAlpha,
                TransparencyThreshold = ImageAdjustAlphaThreshold,
                AdjustColor = ImageAdjustColorOn,
                ColorValue = ImageAdjustColorValue,
            },
        };
    }

    /// <summary>
    /// The URL typed in the URL box, or the saved one while the box is empty.
    /// </summary>
    private string TypedUrlOr(string savedUrl)
    {
        return string.IsNullOrWhiteSpace(AutoTranslateUrl) ? savedUrl : AutoTranslateUrl.Trim();
    }

    /// <summary>
    /// Applies the URL, key and model boxes of the selected engine when a run starts. A typed URL
    /// is used for the run and saved: the engines read Configuration.Settings.Tools, which SE5
    /// never persists, and BatchConverter.AutoTranslate copies several of the saved URLs over it
    /// before each file - so a URL that only went to Configuration is gone after a restart, or
    /// never reaches the engine at all.
    /// </summary>
    internal void UpdateAutoTranslateSettings()
    {
        var translator = SelectedAutoTranslator;
        if (translator == null)
        {
            return;
        }

        // The boxes are filled straight from the saved settings, and a saved value can be null
        // (closing Auto-translate copies libse's LmStudioApiKey, which defaults to null), so
        // every engine below would crash trimming it.
        AutoTranslateUrl ??= string.Empty;
        AutoTranslateApiKey ??= string.Empty;
        AutoTranslateModel ??= string.Empty;

        var engineType = translator.GetType();

        if (engineType == typeof(LibreTranslate))
        {
            if (!string.IsNullOrEmpty(AutoTranslateUrl.Trim()))
            {
                Configuration.Settings.Tools.AutoTranslateLibreUrl = AutoTranslateUrl.Trim();
                Se.Settings.AutoTranslate.LibreTranslateUrl = AutoTranslateUrl.Trim();
            }
            else if (!string.IsNullOrEmpty(Se.Settings.AutoTranslate.LibreTranslateUrl))
            {
                Configuration.Settings.Tools.AutoTranslateLibreUrl = Se.Settings.AutoTranslate.LibreTranslateUrl;
            }

            // Optional, so an emptied box clears the stored key.
            Configuration.Settings.Tools.AutoTranslateLibreApiKey = AutoTranslateApiKey.Trim();
            Se.Settings.AutoTranslate.LibreTranslateApiKey = AutoTranslateApiKey.Trim();
        }

        if (engineType == typeof(OpenAiCompatibleTranslate))
        {
            // The engine reads all three from Configuration.Settings.Tools, which SE5 never persists,
            // so the durable copy is Se.Settings and both must be written (the prompt is seeded by
            // BatchConverter.AutoTranslate together with the other engines' prompts).
            var apiUrl = AutoTranslateUrl.Trim();
            if (string.IsNullOrEmpty(apiUrl))
            {
                apiUrl = OpenAiCompatibleTranslate.DefaultUrl;
            }

            Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl = apiUrl;
            Se.Settings.AutoTranslate.OpenAiCompatibleUrl = apiUrl;

            // Key and model may legitimately be empty (local server, single-model server), so an
            // emptied field clears the stored value instead of keeping a stale one.
            Configuration.Settings.Tools.OpenAiCompatibleTranslateApiKey = AutoTranslateApiKey.Trim();
            Se.Settings.AutoTranslate.OpenAiCompatibleApiKey = AutoTranslateApiKey.Trim();
            Configuration.Settings.Tools.OpenAiCompatibleTranslateModel = AutoTranslateModel.Trim();
            Se.Settings.AutoTranslate.OpenAiCompatibleModel = AutoTranslateModel.Trim();
        }

        if (engineType == typeof(OpenAiCompatibleAdvancedTranslate))
        {
            // As for OpenAI Compatible above, in SE's own settings only, like the other advanced engines.
            var apiUrl = AutoTranslateUrl.Trim();
            Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedUrl = string.IsNullOrEmpty(apiUrl) ? OpenAiCompatibleTranslate.DefaultUrl : apiUrl;
            Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedApiKey = AutoTranslateApiKey.Trim();
            Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedModel = AutoTranslateModel.Trim();
        }

        if (engineType == typeof(LmStudioTranslate))
        {
            if (!string.IsNullOrEmpty(AutoTranslateUrl.Trim()))
            {
                Configuration.Settings.Tools.LmStudioApiUrl = AutoTranslateUrl.Trim();
                Se.Settings.AutoTranslate.LmStudioApiUrl = AutoTranslateUrl.Trim();
            }
            else if (!string.IsNullOrEmpty(Se.Settings.AutoTranslate.LmStudioApiUrl))
            {
                Configuration.Settings.Tools.LmStudioApiUrl = Se.Settings.AutoTranslate.LmStudioApiUrl;
            }

            // Optional, so an emptied box clears the stored key.
            Configuration.Settings.Tools.LmStudioApiKey = AutoTranslateApiKey.Trim();
            Se.Settings.AutoTranslate.LmStudioApiKey = AutoTranslateApiKey.Trim();

            // Optional, so an emptied box clears the stored model: LM Studio then uses the model it has loaded.
            Configuration.Settings.Tools.LmStudioModel = AutoTranslateModel.Trim();
            Se.Settings.AutoTranslate.LmStudioModel = AutoTranslateModel.Trim();
        }

        if (engineType == typeof(LlamaCppTranslate) || engineType == typeof(LlamaCppAdvancedTranslate))
        {
            // Only the external server takes its URL from the text box; in local mode the URL is
            // owned by LlamaCppServerManager, which points LlamaCppApiUrl at the server it starts.
            if (LlamaCppUseRemoteServer)
            {
                var apiUrl = AutoTranslateUrl.Trim();
                if (string.IsNullOrEmpty(apiUrl))
                {
                    apiUrl = LlamaCppTranslate.DefaultUrl;
                }

                Configuration.Settings.Tools.LlamaCppApiUrl = apiUrl;
                Se.Settings.AutoTranslate.LlamaCppApiUrl = apiUrl;
                Se.Settings.AutoTranslate.LlamaCppApiKey = AutoTranslateApiKey.Trim();
            }

            // Both llama.cpp engines read the key from here. It belongs to the external server:
            // the one Subtitle Edit starts itself asks for none and must not be sent the saved key.
            Configuration.Settings.Tools.LlamaCppApiKey = LlamaCppUseRemoteServer ? AutoTranslateApiKey.Trim() : string.Empty;
        }

        if (engineType == typeof(OllamaTranslate))
        {
            Se.Settings.AutoTranslate.OllamaUrl = TypedUrlOr(Se.Settings.AutoTranslate.OllamaUrl);
            if (!string.IsNullOrEmpty(Se.Settings.AutoTranslate.OllamaUrl))
            {
                Configuration.Settings.Tools.OllamaApiUrl = Se.Settings.AutoTranslate.OllamaUrl;
            }

            // Optional, so an emptied box clears the stored key.
            Configuration.Settings.Tools.OllamaApiKey = AutoTranslateApiKey.Trim();
            Se.Settings.AutoTranslate.OllamaApiKey = AutoTranslateApiKey.Trim();

            if (!string.IsNullOrEmpty(AutoTranslateModel))
            {
                Configuration.Settings.Tools.OllamaModel = AutoTranslateModel.Trim();
                Se.Settings.AutoTranslate.OllamaModel = AutoTranslateModel.Trim();
            }
        }

        if (engineType == typeof(OllamaAdvancedTranslate))
        {
            // Both live in SE's own settings only - the advanced engine does not go through
            // Configuration.Settings.Tools (that URL belongs to the classic Ollama engine).
            if (!string.IsNullOrWhiteSpace(AutoTranslateUrl))
            {
                Se.Settings.AutoTranslate.OllamaAdvancedUrl = AutoTranslateUrl.Trim();
            }

            if (!string.IsNullOrWhiteSpace(AutoTranslateModel))
            {
                Se.Settings.AutoTranslate.OllamaAdvancedModel = AutoTranslateModel.Trim();
            }

            // Optional, so an emptied box clears the stored key.
            Se.Settings.AutoTranslate.OllamaAdvancedApiKey = AutoTranslateApiKey.Trim();
        }

        if (engineType == typeof(LmStudioAdvancedTranslate))
        {
            // Like Ollama advanced: SE's own settings only. An empty model means "the loaded model".
            if (!string.IsNullOrWhiteSpace(AutoTranslateUrl))
            {
                Se.Settings.AutoTranslate.LmStudioAdvancedUrl = AutoTranslateUrl.Trim();
            }

            Se.Settings.AutoTranslate.LmStudioAdvancedModel = AutoTranslateModel.Trim();
            Se.Settings.AutoTranslate.LmStudioAdvancedApiKey = AutoTranslateApiKey.Trim();
        }

        if (engineType == typeof(NoLanguageLeftBehindServe))
        {
            Se.Settings.AutoTranslate.NllbServeUrl = TypedUrlOr(Se.Settings.AutoTranslate.NllbServeUrl);
            if (!string.IsNullOrEmpty(Se.Settings.AutoTranslate.NllbServeUrl))
            {
                Configuration.Settings.Tools.AutoTranslateNllbServeUrl = Se.Settings.AutoTranslate.NllbServeUrl;
            }
        }

        if (engineType == typeof(NoLanguageLeftBehindApi))
        {
            Se.Settings.AutoTranslate.NllbApiUrl = TypedUrlOr(Se.Settings.AutoTranslate.NllbApiUrl);
            if (!string.IsNullOrEmpty(Se.Settings.AutoTranslate.NllbApiUrl))
            {
                Configuration.Settings.Tools.AutoTranslateNllbApiUrl = Se.Settings.AutoTranslate.NllbApiUrl;
            }
        }

        if (engineType == typeof(DeepLTranslate))
        {
            Se.Settings.AutoTranslate.DeepLUrl = TypedUrlOr(Se.Settings.AutoTranslate.DeepLUrl);
            if (!string.IsNullOrEmpty(Se.Settings.AutoTranslate.DeepLUrl))
            {
                Configuration.Settings.Tools.AutoTranslateDeepLUrl = Se.Settings.AutoTranslate.DeepLUrl;
            }

            if (!string.IsNullOrEmpty(AutoTranslateApiKey))
            {
                Configuration.Settings.Tools.AutoTranslateDeepLApiKey = AutoTranslateApiKey.Trim();
                Se.Settings.AutoTranslate.DeepLApiKey = AutoTranslateApiKey.Trim();
            }

            // DeepLTranslate reads the formality from Configuration.Settings.Tools, which SE5 never
            // persists - without seeding it here the formality chosen in the Auto-translate window
            // silently reverts to "default" for a batch run.
            if (!string.IsNullOrEmpty(Se.Settings.AutoTranslate.DeepLFormality))
            {
                Configuration.Settings.Tools.AutoTranslateDeepLFormality = Se.Settings.AutoTranslate.DeepLFormality;
            }
        }
    }

    /// <summary>
    /// The functions shown in the list: <see cref="BatchFunctions"/> narrowed by <see cref="FunctionSearchText"/>.
    /// Updated in place, so the list keeps its ItemsSource.
    /// </summary>
    public ObservableCollection<BatchConvertFunction> VisibleBatchFunctions { get; }

    partial void OnFunctionSearchTextChanged(string value) => ApplyFunctionFilter();

    private void ApplyFunctionFilter()
    {
        var terms = (FunctionSearchText ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = BatchFunctions
            .Where(f => terms.All(t => f.Name.Contains(t, StringComparison.CurrentCultureIgnoreCase)))
            .ToList();

        var selected = SelectedBatchFunction;
        VisibleBatchFunctions.Clear();
        foreach (var function in matches)
        {
            VisibleBatchFunctions.Add(function);
        }

        // Keep the settings beside the list in step with it: the selection stays when it still
        // matches, otherwise the first match is shown.
        SelectedBatchFunction = selected != null && matches.Contains(selected)
            ? selected
            : matches.FirstOrDefault();
    }

    internal void SelectedFunctionChanged()
    {
        var selectedFunction = SelectedBatchFunction;
        if (selectedFunction != null)
        {
            FunctionContainer.Content = selectedFunction.View;
        }

        Dispatcher.UIThread.Post(() =>
        {
            var totalFunctionsSelected = 0;
            foreach (var function in BatchFunctions)
            {
                if (function.IsSelected)
                {
                    totalFunctionsSelected++;
                }
            }

            if (totalFunctionsSelected == 0)
            {
                ActionsSelected = string.Empty;
            }
            else if (totalFunctionsSelected == 1)
            {
                ActionsSelected = Se.Language.Tools.BatchConvert.OneActionsSelected;
            }
            else
            {
                ActionsSelected = string.Format(Se.Language.Tools.BatchConvert.XActionsSelected, totalFunctionsSelected);
            }
        });
    }

    private Task ShowStatus(string statusText)
    {
        // Post so callers on background threads (the convert Task.Run) set the
        // bound property on the UI thread, and so the supersede logic below is
        // serialized — a new status must cancel the previous clear timer, or an
        // older 6-second timer would wipe a newer message early.
        Dispatcher.UIThread.Post(() =>
        {
            StatusText = statusText;
            _statusClearCts?.Cancel();
            var cts = new CancellationTokenSource();
            _statusClearCts = cts;
            _ = ClearStatusAfterDelay(cts.Token);
        });

        return Task.CompletedTask;
    }

    private async Task ClearStatusAfterDelay(CancellationToken token)
    {
        try
        {
            await Task.Delay(6000, token);
        }
        catch (OperationCanceledException)
        {
            return; // superseded by a newer status message
        }

        StatusText = string.Empty;
    }

    internal void FileGridOnDragOver(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.Contains(DataFormat.File))
        {
            e.DragEffects = DragDropEffects.Copy; // show copy cursor
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }

        e.Handled = true;
    }

    private Lock _addFileLock = new Lock();
    internal void FileGridOnDrop(object? sender, DragEventArgs e)
    {
        if (!e.DataTransfer.Contains(DataFormat.File))
        {
            return;
        }

        var files = e.DataTransfer.TryGetFiles();
        if (files == null)
        {
            return;
        }

        var paths = files
            .Select(f => f.Path?.LocalPath)
            .Where(p => !string.IsNullOrEmpty(p))
            .Select(p => p!)
            .ToList();

        var droppedFiles = paths.Where(File.Exists).ToList();
        var droppedFolders = paths.Where(Directory.Exists).ToList();
        if (droppedFiles.Count == 0 && droppedFolders.Count == 0)
        {
            return;
        }

        _ = AddFilesAndFoldersAsync(droppedFiles, droppedFolders);
    }

    partial void OnSelectedCrispAsrModelChanged(SpeechToTextModelDisplay? value)
    {
        if (value == null)
        {
            return;
        }

        Se.Settings.AutoTranslate.CrispAsrModel = new CrispAsrMadlad().GetModelForCmdLine(value.Model.Name);
        Configuration.Settings.Tools.AutoTranslateCrispAsrModel = Se.Settings.AutoTranslate.CrispAsrModel;
    }

    // Same setting the Auto-translate window writes, and the one EnsureLlamaCppAvailable reads when
    // the run starts - so picking a model here decides which one the batch run downloads and serves.
    partial void OnSelectedLlamaCppModelChanged(LlamaCppModelDisplay? value)
    {
        if (value == null)
        {
            return;
        }

        Se.Settings.AutoTranslate.LlamaCppModel = LlamaCppServerManager.GetModelPath(value.Model.FileName);
    }

    private bool _suppressLlamaCppRemoteToggle;

    partial void OnLlamaCppUseRemoteServerChanged(bool value)
    {
        if (_suppressLlamaCppRemoteToggle)
        {
            return;
        }

        Se.Settings.Tools.BatchConvert.LlamaCppUseRemoteServer = value;
        if (SelectedAutoTranslator is LlamaCppTranslate or LlamaCppAdvancedTranslate)
        {
            PopulateLlamaCppModels();
        }
    }

    /// <summary>
    /// Fills the llama.cpp model combo and pre-selects the last-used model, or hides the combo when
    /// a remote server is configured (it serves whatever model it was started with). Re-filling the
    /// collection is also what re-evaluates the install dots, so call this again after a download.
    /// </summary>
    private void PopulateLlamaCppModels()
    {
        if (LlamaCppUseRemoteServer)
        {
            // Nothing local to pick or install - the remote server owns both; the user just edits the URL.
            LlamaCppModelComboIsVisible = false;
            LlamaCppEngineSettingsButtonIsVisible = false;
            AutoTranslateUrlIsVisible = true;
            AutoTranslateApiKeyIsVisible = true;
            LlamaCppModels.Clear();
            SelectedLlamaCppModel = null;
            return;
        }

        LlamaCppModelComboIsVisible = true;
        LlamaCppEngineSettingsButtonIsVisible = true;
        AutoTranslateUrlIsVisible = false;
        AutoTranslateApiKeyIsVisible = false;
        var savedModelName = Path.GetFileName(Se.Settings.AutoTranslate.LlamaCppModel ?? string.Empty);
        SelectedLlamaCppModel = LlamaCppDownloadHelper.PopulateModels(LlamaCppModels, GetLlamaCppModelsForEngine(), savedModelName);
    }

    /// <summary>
    /// The llama.cpp model list for the currently selected engine: everything for the regular
    /// engine, but no completion-only models (MiLMMT-46) for the advanced engine - they cannot
    /// follow its JSON batch protocol.
    /// </summary>
    private IReadOnlyList<LlamaCppModel> GetLlamaCppModelsForEngine()
    {
        var models = LlamaCppServerManager.GetAllTranslateModels();
        return SelectedAutoTranslator is LlamaCppAdvancedTranslate
            ? models.Where(m => !m.CompletionOnly).ToList()
            : models;
    }

    // Settings and presets can select an engine before its ComboBox exists.
    partial void OnSelectedAutoTranslatorChanged(IAutoTranslator value) => OnAutoTranslatorChanged();

    internal void OnAutoTranslatorChanged()
    {
        AdvancedProfilesVisible = SelectedAutoTranslator is OpenAiCompatibleAdvancedTranslate;
        var engine = SelectedAutoTranslator;

        AutoTranslateModelIsVisible = engine is OllamaTranslate or OllamaAdvancedTranslate or LmStudioAdvancedTranslate;
        CrispAsrModelComboIsVisible = engine is CrispAsrMadladTranslate;
        // Both turned back on by PopulateLlamaCppModels for a local llama.cpp.
        LlamaCppModelComboIsVisible = false;
        LlamaCppEngineSettingsButtonIsVisible = false;

        // Batch convert has its own local/external switch for llama.cpp (#14005), so checking
        // "use external server" in the Auto-translate window no longer leaks into batch runs.
        LlamaCppRemoteToggleIsVisible = engine is LlamaCppTranslate or LlamaCppAdvancedTranslate;

        // Batch size, context history and the synopsis/glossary/style prompt only exist on the
        // advanced engines; they are shared settings, so the same window serves both llama.cpp
        // (local or remote llama-server) and Ollama.
        LlamaCppAdvancedButtonIsVisible = engine is LlamaCppAdvancedTranslate or OllamaAdvancedTranslate or LmStudioAdvancedTranslate or OpenAiCompatibleAdvancedTranslate;

        // The translate settings dialog holds the prompt and the shared delay/max-bytes/merge/
        // keep-music-lines settings, like in the Auto-translate window. The advanced engines run
        // their own batch loop that bypasses all of these (their settings live in the Advanced
        // window), so the dialog would only show options without effect there.
        TranslateSettingsButtonIsVisible = engine != null && !LlamaCppAdvancedButtonIsVisible;

        if (engine is CrispAsrMadladTranslate)
        {
            AutoTranslateModel = string.Empty;
            AutoTranslateModelBrowseIsVisible = false;
            AutoTranslateModelIsVisible = false;
            AutoTranslateUrl = string.Empty;
            AutoTranslateUrlIsVisible = false;
            AutoTranslateApiKey = string.Empty;
            AutoTranslateApiKeyIsVisible = false;
            SelectedCrispAsrModel = CrispAsrTranslateDownloadHelper.PopulateModels(
                CrispAsrModels,
                Path.GetFileName(Se.Settings.AutoTranslate.CrispAsrModel ?? string.Empty));
        }
        else if (engine is OllamaTranslate)
        {
            AutoTranslateModel = Se.Settings.AutoTranslate.OllamaModel;
            AutoTranslateModelBrowseIsVisible = true;
            AutoTranslateModelIsVisible = true;
            AutoTranslateUrl = Se.Settings.AutoTranslate.OllamaUrl;
            AutoTranslateUrlIsVisible = true;
            AutoTranslateApiKey = Se.Settings.AutoTranslate.OllamaApiKey;
            AutoTranslateApiKeyIsVisible = true;
        }
        else if (engine is OllamaAdvancedTranslate)
        {
            // Same installed-model list as the classic Ollama engine - only the endpoint differs
            // (the OpenAI-compatible /v1/chat/completions, not the native /api/generate).
            AutoTranslateModel = Se.Settings.AutoTranslate.OllamaAdvancedModel;
            AutoTranslateModelBrowseIsVisible = true;
            AutoTranslateModelIsVisible = true;
            AutoTranslateUrl = Se.Settings.AutoTranslate.OllamaAdvancedUrl;
            AutoTranslateUrlIsVisible = true;
            AutoTranslateApiKey = Se.Settings.AutoTranslate.OllamaAdvancedApiKey;
            AutoTranslateApiKeyIsVisible = true;
        }
        else if (engine is LmStudioAdvancedTranslate)
        {
            // Empty model = whatever model LM Studio has loaded; "Browse" asks /v1/models.
            AutoTranslateModel = Se.Settings.AutoTranslate.LmStudioAdvancedModel;
            AutoTranslateModelBrowseIsVisible = true;
            AutoTranslateModelIsVisible = true;
            AutoTranslateUrl = Se.Settings.AutoTranslate.LmStudioAdvancedUrl;
            AutoTranslateUrlIsVisible = true;
            AutoTranslateApiKey = Se.Settings.AutoTranslate.LmStudioAdvancedApiKey;
            AutoTranslateApiKeyIsVisible = true;
        }
        else if (engine is LibreTranslate)
        {
            AutoTranslateModel = string.Empty;
            AutoTranslateModelBrowseIsVisible = false;
            AutoTranslateModelIsVisible = false;
            AutoTranslateUrl = Se.Settings.AutoTranslate.LibreTranslateUrl;
            AutoTranslateUrlIsVisible = true;
            AutoTranslateApiKey = Se.Settings.AutoTranslate.LibreTranslateApiKey;
            AutoTranslateApiKeyIsVisible = true;
        }
        else if (engine is OpenAiCompatibleTranslate)
        {
            // Any vLLM/llama-server/hosted "chat/completions" endpoint: URL, key and model are all
            // user-typed; "Browse" asks the server's /v1/models. A one-model server (llama.cpp,
            // vLLM) may leave the model empty.
            AutoTranslateModel = Se.Settings.AutoTranslate.OpenAiCompatibleModel;
            AutoTranslateModelBrowseIsVisible = true;
            AutoTranslateModelIsVisible = true;
            AutoTranslateUrl = Se.Settings.AutoTranslate.OpenAiCompatibleUrl;
            AutoTranslateUrlIsVisible = true;
            AutoTranslateApiKey = Se.Settings.AutoTranslate.OpenAiCompatibleApiKey;
            AutoTranslateApiKeyIsVisible = true;
        }
        else if (engine is OpenAiCompatibleAdvancedTranslate)
        {
            AdvancedProfiles.Load();
            // Url, key and model as for OpenAI Compatible above, from its own settings.
            AutoTranslateModel = Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedModel;
            AutoTranslateModelBrowseIsVisible = true;
            AutoTranslateModelIsVisible = true;
            AutoTranslateUrl = Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedUrl;
            AutoTranslateUrlIsVisible = true;
            AutoTranslateApiKey = Se.Settings.AutoTranslate.OpenAiCompatibleAdvancedApiKey;
            AutoTranslateApiKeyIsVisible = true;
        }
        else if (engine is LmStudioTranslate)
        {
            // Empty model = whatever model LM Studio has loaded; "Browse" asks /v1/models.
            AutoTranslateModel = Se.Settings.AutoTranslate.LmStudioModel;
            AutoTranslateModelBrowseIsVisible = true;
            AutoTranslateModelIsVisible = true;
            AutoTranslateUrl = Se.Settings.AutoTranslate.LmStudioApiUrl;
            AutoTranslateUrlIsVisible = true;
            AutoTranslateApiKey = Se.Settings.AutoTranslate.LmStudioApiKey;
            AutoTranslateApiKeyIsVisible = true;
        }
        else if (engine is LlamaCppTranslate or LlamaCppAdvancedTranslate)
        {
            AutoTranslateModel = string.Empty;
            AutoTranslateModelBrowseIsVisible = false;
            AutoTranslateModelIsVisible = false;
            AutoTranslateUrl = Se.Settings.AutoTranslate.LlamaCppApiUrl;
            AutoTranslateApiKey = Se.Settings.AutoTranslate.LlamaCppApiKey;

            // Local vs. external server: the URL and API key fields are only shown for an external
            // server, and a remote server serves whatever model it was started with, so the model
            // combo hides.
            _suppressLlamaCppRemoteToggle = true;
            LlamaCppUseRemoteServer = Se.Settings.Tools.BatchConvert.LlamaCppUseRemoteServer;
            _suppressLlamaCppRemoteToggle = false;
            PopulateLlamaCppModels();
        }
        else if (engine is NoLanguageLeftBehindServe)
        {
            AutoTranslateModel = string.Empty;
            AutoTranslateModelBrowseIsVisible = false;
            AutoTranslateModelIsVisible = false;
            AutoTranslateUrl = Se.Settings.AutoTranslate.NllbServeUrl;
            AutoTranslateUrlIsVisible = true;
            AutoTranslateApiKey = string.Empty;
            AutoTranslateApiKeyIsVisible = false;
        }
        else if (engine is NoLanguageLeftBehindApi)
        {
            AutoTranslateModel = string.Empty;
            AutoTranslateModelBrowseIsVisible = false;
            AutoTranslateModelIsVisible = false;
            AutoTranslateUrl = Se.Settings.AutoTranslate.NllbApiUrl;
            AutoTranslateUrlIsVisible = true;
            AutoTranslateApiKey = string.Empty;
            AutoTranslateApiKeyIsVisible = false;
        }
        else if (engine is DeepLTranslate)
        {
            AutoTranslateModel = string.Empty;
            AutoTranslateModelBrowseIsVisible = false;
            AutoTranslateModelIsVisible = false;
            AutoTranslateUrl = Se.Settings.AutoTranslate.DeepLUrl;
            AutoTranslateUrlIsVisible = true;
            AutoTranslateApiKey = Se.Settings.AutoTranslate.DeepLApiKey;
            AutoTranslateApiKeyIsVisible = true;
        }
        else
        {
            AutoTranslateModel = string.Empty;
            AutoTranslateModelBrowseIsVisible = false;
            AutoTranslateModelIsVisible = false;
            AutoTranslateUrl = string.Empty;
            AutoTranslateUrlIsVisible = false;
            AutoTranslateApiKey = string.Empty;
            AutoTranslateApiKeyIsVisible = false;
        }

        UpdateSourceLanguages(engine);
        UpdateTargetLanguages(engine);
    }

    private void UpdateSourceLanguages(IAutoTranslator? autoTranslator)
    {
        UpdateSourceLanguages(autoTranslator, SourceLanguages);
    }

    private void UpdateSourceLanguages(IAutoTranslator? autoTranslator, ObservableCollection<TranslationPair> sourceLanguages)
    {
        SourceLanguages.Clear();
        if (autoTranslator == null)
        {
            return;
        }

        SourceLanguages.Add(new TranslationPair(" - " + Se.Language.General.Autodetect + " - ", "auto"));

        foreach (var language in autoTranslator.GetSupportedSourceLanguages())
        {
            SourceLanguages.Add(language);
        }

        SelectedSourceLanguage = null;
        var sourceLanguageIsoCode = AutoTranslateViewModel.EvaluateDefaultSourceLanguageCode(null, new Subtitle(), sourceLanguages);
        if (!string.IsNullOrEmpty(sourceLanguageIsoCode))
        {
            var lang = SourceLanguages.FirstOrDefault(p => p.Code == sourceLanguageIsoCode);
            if (lang != null)
            {
                SelectedSourceLanguage = lang;
            }
        }

        if (SelectedSourceLanguage == null && !string.IsNullOrEmpty(Se.Settings.AutoTranslate.AutoTranslateLastSource))
        {
            var lang = SourceLanguages.FirstOrDefault(p => p.Code == Se.Settings.AutoTranslate.AutoTranslateLastSource);
            if (lang != null)
            {
                SelectedSourceLanguage = lang;
            }
        }

        if (SelectedSourceLanguage == null && SourceLanguages.Count > 0)
        {
            SelectedSourceLanguage = SourceLanguages[0];
        }
    }

    private void UpdateTargetLanguages(IAutoTranslator? autoTranslator)
    {
        // Read before clearing: emptying the list the combo boxes show resets their selection
        var extraCodes = ExtraTargetLanguages.Select(p => p.SelectedLanguage?.Code).ToList();
        TargetLanguages.Clear();
        if (autoTranslator == null)
        {
            return;
        }

        foreach (var language in autoTranslator.GetSupportedTargetLanguages())
        {
            TargetLanguages.Add(language);
        }

        // Each engine has its own language list - keep only the extra languages this one has
        SetExtraTargetLanguages(extraCodes);

        SelectedTargetLanguage = AutoTranslateViewModel.FindDefaultTargetLanguage(
            TargetLanguages,
            SelectedSourceLanguage,
            Se.Settings.AutoTranslate.AutoTranslateLastTarget,
            Se.Language.CultureName,
            savedProviderName: Se.Settings.AutoTranslate.AutoTranslateLastName);
    }

    internal void Onloaded(object? sender, RoutedEventArgs e)
    {
        UiUtil.RestoreWindowPosition(Window);
        ComboBoxSubtitleFormatChanged();

        // Show the settings of the function the grid starts on. The functions list is built in
        // the constructor, so the grid selects row 0 before its selection binding exists and no
        // SelectionChanged is ever raised - the settings panel stayed blank until a function was
        // clicked. Done here rather than at bind time because FunctionContainer is only replaced
        // with the real ScrollViewer later in the window's layout.
        SelectedFunctionChanged();
    }

    internal void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        UiUtil.SaveWindowPosition(Window);

        // Persist target format and function options also when the window is closed via
        // X/Escape - especially important in /batchconvertui mode, where this window is the
        // main window and nothing else flushes settings to disk on exit (#11699).
        SaveSettings();
    }

    internal void ComboBoxSubtitleFormatChanged()
    {
        var selectedFormat = SelectedTargetFormat ?? string.Empty;
        IsTargetFormatSettingsVisible = _targetFormatsWithSettings.Contains(selectedFormat);
    }

    internal void FilterComboBoxChanged()
    {
        var selection = SelectedFilterItem;
        if (selection == Se.Language.General.AllFiles || IsFilterWithoutText(selection))
        {
            IsFilterTextVisible = false;
        }
        else
        {
            IsFilterTextVisible = true;
        }

        _isFilesDirty = true;
    }

    internal void FilterTextChanged()
    {
        _isFilesDirty = true;
    }

    internal void FileGridContextMenuOpening()
    {
        var selectedCount = FileGrid.SelectedItems?.Count ?? 0;
        IsRemoveVisible = selectedCount > 0;
        IsOpenContainingFolderVisible = selectedCount == 1;
    }

    internal void FileGridKeyDown(object? sender, KeyEventArgs e)
    {
        // Delete removes the selected files, like the "Remove" button/context menu item.
        if (e.Key == Key.Delete && e.Source is not TextBox && !IsConverting)
        {
            e.Handled = true;
            RemoveSelectedFilesCommand.Execute(null);
        }
    }

    internal void ComboBoxSubtitleFormatPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Open the format picker on right-click (or Mac Ctrl+left-click), like the main window's
        // format combo; a plain left-click still opens the normal dropdown.
        var props = e.GetCurrentPoint(null).Properties;
        var isMacCtrlLeftClick = OperatingSystem.IsMacOS()
                                 && props.IsLeftButtonPressed
                                 && e.KeyModifiers.HasFlag(KeyModifiers.Control)
                                 && !e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (props.IsRightButtonPressed || isMacCtrlLeftClick)
        {
            Dispatcher.UIThread.Post(async () => { await ShowSubtitleFormatPicker(); });
            e.Handled = true;
        }
    }
}