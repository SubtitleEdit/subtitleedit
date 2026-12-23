using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.ContainerFormats;
using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;
using Nikse.SubtitleEdit.Core.ContainerFormats.Mp4.Boxes;
using Nikse.SubtitleEdit.Core.ContainerFormats.ProgramStream;
using Nikse.SubtitleEdit.Core.ContainerFormats.TransportStream;
using Nikse.SubtitleEdit.Core.Interfaces;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Core.VobSub;
using Nikse.SubtitleEdit.Features.Files.ImportImages;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Ocr.BinaryOcr;
using Nikse.SubtitleEdit.Features.Ocr.Download;
using Nikse.SubtitleEdit.Features.Ocr.Engines;
using Nikse.SubtitleEdit.Features.Ocr.FallbackDatabase;
using Nikse.SubtitleEdit.Features.Ocr.NOcr;
using Nikse.SubtitleEdit.Features.Ocr.OcrSubtitle;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.AddToNamesList;
using Nikse.SubtitleEdit.Features.Shared.AddToOcrReplaceList;
using Nikse.SubtitleEdit.Features.Shared.AddToUserDictionary;
using Nikse.SubtitleEdit.Features.Shared.BinaryEdit;
using Nikse.SubtitleEdit.Features.Shared.GoToLineNumber;
using Nikse.SubtitleEdit.Features.Shared.PickFontName;
using Nikse.SubtitleEdit.Features.Shared.PromptFileSaved;
using Nikse.SubtitleEdit.Features.Shared.ShowImage;
using Nikse.SubtitleEdit.Features.Shared.TextBoxUtils;
using Nikse.SubtitleEdit.Features.SpellCheck;
using Nikse.SubtitleEdit.Features.SpellCheck.GetDictionaries;
using Nikse.SubtitleEdit.Features.Translate;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Dictionaries;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.Logic.Initializers;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.Ocr;
using Nikse.SubtitleEdit.Logic.Ocr.GoogleLens;
using Nikse.SubtitleEdit.UiLogic.LlamaCpp;
using Nikse.SubtitleEdit.UiLogic.Ocr;
using Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine;
using Nikse.SubtitleEdit.UiLogic.Ocr.Service;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Ocr;

public partial class OcrViewModel : ObservableObject
{
    [ObservableProperty] private string _title;
    [ObservableProperty] private ObservableCollection<OcrEngineItem> _ocrEngines;
    [ObservableProperty] private OcrEngineItem? _selectedOcrEngine;
    [ObservableProperty] private ObservableCollection<OcrSubtitleItem> _ocrSubtitleItems;
    [ObservableProperty] private OcrSubtitleItem? _selectedOcrSubtitleItem;
    [ObservableProperty] private ObservableCollection<string> _nOcrDatabases;
    [ObservableProperty] private string? _selectedNOcrDatabase;
    [ObservableProperty] private ObservableCollection<string> _imageCompareDatabases;
    [ObservableProperty] private string? _selectedImageCompareDatabase;
    [ObservableProperty] private ObservableCollection<int> _binaryOcrPixelsAreSpaceList;
    [ObservableProperty] private int _selectedBinaryOcrPixelsAreSpace;
    [ObservableProperty] private double _binaryOcrMaxErrorPercent;
    [ObservableProperty] private ObservableCollection<int> _nOcrMaxWrongPixelsList;
    [ObservableProperty] private int _selectedNOcrMaxWrongPixels;
    [ObservableProperty] private ObservableCollection<int> _nOcrPixelsAreSpaceList;
    [ObservableProperty] private int _selectedNOcrPixelsAreSpace;
    [ObservableProperty] private ObservableCollection<string> _ollamaLanguages;
    [ObservableProperty] private string? _selectedOllamaLanguage;
    [ObservableProperty] private ObservableCollection<TesseractDictionary> _tesseractDictionaryItems;
    [ObservableProperty] private TesseractDictionary? _selectedTesseractDictionaryItem;
    [ObservableProperty] private ObservableCollection<TesseractEngineModeItem> _tesseractEngineModes;
    [ObservableProperty] private TesseractEngineModeItem? _selectedTesseractEngineMode;
    [ObservableProperty] private string _ollamaModel;
    [ObservableProperty] private string _ollamaUrl;
    [ObservableProperty] private string _llamaCppUrl;
    [ObservableProperty] private ObservableCollection<LlamaCppModelDisplay> _llamaCppOcrModels;
    [ObservableProperty] private LlamaCppModelDisplay? _selectedLlamaCppOcrModel;
    [ObservableProperty] private string _llamaCppOcrServerButtonText;
    [ObservableProperty] private ObservableCollection<CrispEmbedBackend> _crispEmbedBackends;
    [ObservableProperty] private CrispEmbedBackend? _selectedCrispEmbedBackend;
    [ObservableProperty] private ObservableCollection<CrispEmbedModelDisplay> _crispEmbedModels;
    [ObservableProperty] private CrispEmbedModelDisplay? _selectedCrispEmbedModel;
    [ObservableProperty] private string _progressText;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private string _selectionStatus;
    [ObservableProperty] private Bitmap? _currentImageSource;
    [ObservableProperty] private string _currentBitmapInfo;
    [ObservableProperty] private bool _showVideoPreview;
    [ObservableProperty] private Bitmap? _videoPreviewBitmap;
    [ObservableProperty] private double _videoPreviewScreenWidth = 1920;
    [ObservableProperty] private double _videoPreviewScreenHeight = 1080;
    [ObservableProperty] private double _videoPreviewLeft;
    [ObservableProperty] private double _videoPreviewTop;
    [ObservableProperty] private double _videoPreviewImageWidth;
    [ObservableProperty] private double _videoPreviewImageHeight;

    partial void OnSelectedOcrSubtitleItemChanged(OcrSubtitleItem? value)
    {
        UpdateVideoPreview();
    }

    partial void OnShowVideoPreviewChanged(bool value)
    {
        UpdateVideoPreview();
    }

    private void UpdateVideoPreview()
    {
        var item = SelectedOcrSubtitleItem;
        if (!ShowVideoPreview || item == null)
        {
            VideoPreviewBitmap = null;
            return;
        }

        try
        {
            using var skBitmap = item.GetSkBitmapClean();
            var position = item.GetPosition();
            var screen = item.GetScreenSize();
            VideoPreviewImageWidth = skBitmap.Width;
            VideoPreviewImageHeight = skBitmap.Height;
            VideoPreviewLeft = position.X;
            VideoPreviewTop = position.Y;
            VideoPreviewScreenWidth = screen.Width > 0 ? screen.Width : Math.Max(1920, position.X + skBitmap.Width);
            VideoPreviewScreenHeight = screen.Height > 0 ? screen.Height : Math.Max(1080, position.Y + skBitmap.Height);
            VideoPreviewBitmap = skBitmap.ToAvaloniaBitmap();
        }
        catch (Exception)
        {
            VideoPreviewBitmap = null;
        }
    }
    [ObservableProperty] private string _currentText;
    [ObservableProperty] private bool _isOcrRunning;
    [ObservableProperty] private bool _hasForcedSubtitles;
    [ObservableProperty] private string _forcedCountText = string.Empty;
    [ObservableProperty] private string _forcedCountHint = string.Empty;
    [ObservableProperty] private bool _showOnlyForced;
    [ObservableProperty] private bool _isNOcrVisible;
    [ObservableProperty] private bool _isOllamaVisible;
    [ObservableProperty] private bool _isOpenAiCompatibleVisible;
    [ObservableProperty] private bool _isLlamaCppVisible;
    [ObservableProperty] private bool _isLlamaCppLocalVisible;
    [ObservableProperty] private bool _isLlamaCppRemoteVisible;
    [ObservableProperty] private bool _isCrispEmbedVisible;
    [ObservableProperty] private bool _isTesseractVisible;
    [ObservableProperty] private bool _isBinaryImageCompareVisible;
    [ObservableProperty] private bool _isPaddleOcrVisible;
    [ObservableProperty] private bool _isAppleVisionVisible;
    [ObservableProperty] private bool _isGoogleVisionVisible;
    [ObservableProperty] private bool _isGoogleLensVisible;
    [ObservableProperty] private bool _isMistralOcrVisible;
    [ObservableProperty] private bool _isVobSubVisible;
    [ObservableProperty] private bool _hasCustomVobSubColors;
    [ObservableProperty] private bool _nOcrDrawUnknownText;
    [ObservableProperty] private bool _isInspectLineVisible;
    [ObservableProperty] private bool _isInspectAdditionsVisible;
    [ObservableProperty] private string _googleVisionApiKey;
    [ObservableProperty] private string _mistralApiKey;
    [ObservableProperty] private ObservableCollection<OcrLanguage> _googleVisionLanguages;
    [ObservableProperty] private OcrLanguage? _selectedGoogleVisionLanguage;
    [ObservableProperty] private ObservableCollection<OcrLanguage2> _appleVisionLanguages;
    [ObservableProperty] private OcrLanguage2? _selectedAppleVisionLanguage;
    [ObservableProperty] private ObservableCollection<OcrLanguage2> _googleLensLanguages;
    [ObservableProperty] private OcrLanguage2 _selectedGoogleLensLanguage;
    [ObservableProperty] private ObservableCollection<OcrLanguage2> _paddleOcrLanguages;
    [ObservableProperty] private OcrLanguage2? _selectedPaddleOcrLanguage;
    [ObservableProperty] private bool _showContextMenu;
    [ObservableProperty] private bool _hasMultipleLinesSelected;
    [ObservableProperty] private ObservableCollection<SpellCheckDictionaryDisplay> _dictionaries;
    [ObservableProperty] private SpellCheckDictionaryDisplay? _selectedDictionary;
    [ObservableProperty] private bool _doFixOcrErrors;
    [ObservableProperty] private bool _doPromptForUnknownWords;
    [ObservableProperty] private bool _doTryToGuessUnknownWords;
    [ObservableProperty] private bool _doAutoBreak;
    [ObservableProperty] private bool _isDictionaryLoaded;
    [ObservableProperty] private ObservableCollection<UnknownWordItem> _unknownWords;
    [ObservableProperty] private UnknownWordItem? _selectedUnknownWord;
    [ObservableProperty] private bool _isUnknownWordSelected;
    [ObservableProperty] private ObservableCollection<ReplacementUsedItem> _allFixes;
    [ObservableProperty] private ReplacementUsedItem? _selectedAllFix;
    [ObservableProperty] private ObservableCollection<GuessUsedItem> _allGuesses;
    [ObservableProperty] private GuessUsedItem? _selectedAllGuess;
    [ObservableProperty] private bool _hasPreProcessingSettings;
    [ObservableProperty] private bool _hasCaptureAlignment;
    [ObservableProperty] private bool _hasFallbackDatabase;
    [ObservableProperty] private bool _isFallbackDatabaseVisible;
    [ObservableProperty] private string _nOcrBinaryOcrFallbackDatabase;
    [ObservableProperty] private string _binaryOcrNOcrFallbackDatabase;
    private const double DefaultImageMaxHeight = 100;
    internal const double DefaultImageMaxWidth = 200;
    [ObservableProperty] private double _imageMaxHeight = DefaultImageMaxHeight;
    [ObservableProperty] private double _imageMaxWidth = DefaultImageMaxWidth;
    [ObservableProperty] private FontFamily _textBoxFontFamily;
    [ObservableProperty] private decimal _textBoxFontSize;
    [ObservableProperty] private FontWeight _textBoxFontWeight;
    [ObservableProperty] string _unknownWordsRemoveCurrentText;

    public Window? Window { get; set; }
    public TableView SubtitleGrid { get; set; }

    // Rebuild the combo row visuals after a download finishes so the install-status dots
    // reflect the current on-disk state instead of the snapshot taken when first realised.
    public Action? RefreshEngineCombo { get; set; }
    public Action? RefreshCrispEmbedModelCombo { get; set; }
    public Action? RefreshLlamaCppOcrModelCombo { get; set; }

    public MatroskaTrackInfo? SelectedMatroskaTrack { get; set; }
    public bool OkPressed { get; private set; }

    public readonly List<SubtitleLineViewModel> OcredSubtitle;

    private IOcrSubtitle? _ocrSubtitle;
    private OcrLineHeightTracker _lineHeightTracker = new();
    private NOcrSpaceDetector _nOcrSpaceDetector = new();
    private List<OcrSubtitleItem> _allOcrSubtitleItems = new();
    private string _sourceFileName = string.Empty;
    private Iso639Dash2LanguageCode? _sourceLanguageIso;
    private readonly INOcrCaseFixer _nOcrCaseFixer;
    private readonly IWindowService _windowService;

    /// <summary>For the shared image-preview background menu item (#14328).</summary>
    internal IWindowService WindowService => _windowService;
    private readonly IFileHelper _fileHelper;
    private readonly IFolderHelper _folderHelper;
    private readonly ISpellCheckManager _spellCheckManager;
    private readonly IOcrFixEngine _ocrFixEngine;
    private IReadOnlySet<string>? _ocrAbbreviations;
    private readonly IBinaryOcrMatcher _binaryOcrMatcher;
    private readonly IOcrImageSourceHolder _ocrImageSourceHolder;
    private PreProcessingSettings? _preProcessingSettings;
    private bool _textBoxFontIsCustom;
    // Keep the saved family name when an unavailable custom font falls back at load time.
    private string _textBoxFontNamePersisted = string.Empty;
    private CancellationTokenSource _cancellationTokenSource;
    private NOcrDb? _nOcrDb;
    private BinaryOcrDb? _nOcrFallbackBinaryOcrDb;
    private BinaryOcrMatcher? _nOcrFallbackBinaryOcrMatcher;
    private NOcrDb? _binaryOcrFallbackNOcrDb;
    private readonly List<SkipOnceChar> _runOnceChars;
    private readonly List<SkipOnceChar> _skipOnceChars;
    private readonly NOcrAddHistoryManager _nOcrAddHistoryManager;
    private readonly BinaryOcrAddHistoryManager _binaryOcrAddHistoryManager;
    private int _pendingScrollIndex = -1;
    private readonly Lock _scrollLock = new();

    public OcrViewModel(
        INOcrCaseFixer nOcrCaseFixer,
        IWindowService windowService,
        IFileHelper fileHelper,
        IFolderHelper folderHelper,
        ISpellCheckManager spellCheckManager,
        IOcrFixEngine ocrFixEngine,
        IBinaryOcrMatcher binaryOcrMatcher,
        IOcrImageSourceHolder ocrImageSourceHolder)
    {
        _nOcrCaseFixer = nOcrCaseFixer;
        _windowService = windowService;
        _fileHelper = fileHelper;
        _folderHelper = folderHelper;
        _spellCheckManager = spellCheckManager;
        _ocrFixEngine = ocrFixEngine;
        _binaryOcrMatcher = binaryOcrMatcher;
        _ocrImageSourceHolder = ocrImageSourceHolder;

        OcrUiUpdates = new CoalescedUiUpdateQueue(ApplyOcrUiSelect, ApplyOcrUiProgress);

        Title = Se.Language.Ocr.Ocr;
        OcrEngines = new ObservableCollection<OcrEngineItem>(OcrEngineItem.GetOcrEngines());
        OcrSubtitleItems = new ObservableCollection<OcrSubtitleItem>();
        NOcrDatabases = new ObservableCollection<string>();
        ImageCompareDatabases = new ObservableCollection<string>(BinaryOcrDb.GetDatabases(Se.OcrFolder));
        SelectedImageCompareDatabase = ImageCompareDatabases.FirstOrDefault();
        NOcrMaxWrongPixelsList = new ObservableCollection<int>(Enumerable.Range(0, 500));
        NOcrPixelsAreSpaceList = new ObservableCollection<int>(Enumerable.Range(0, 51)); // 0 = auto
        BinaryOcrPixelsAreSpaceList = new ObservableCollection<int>(Enumerable.Range(1, 50));
        OllamaLanguages = new ObservableCollection<string>(Iso639Dash2LanguageCode.List
            .Select(p => p.EnglishName)
            .OrderBy(p => p));
        SelectedOllamaLanguage = "English";
        SubtitleGrid = new TableView();
        CurrentBitmapInfo = string.Empty;
        CurrentText = string.Empty;
        ProgressText = string.Empty;
        SelectionStatus = string.Empty;
        OllamaModel = string.Empty;
        OllamaUrl = string.Empty;
        LlamaCppUrl = string.Empty;
        LlamaCppOcrModels = new ObservableCollection<LlamaCppModelDisplay>();
        LlamaCppOcrServerButtonText = Se.Language.General.StartServer;
        CrispEmbedBackends = new ObservableCollection<CrispEmbedBackend>(CrispEmbedEngine.GetBackends());
        CrispEmbedModels = new ObservableCollection<CrispEmbedModelDisplay>();
        TesseractDictionaryItems = new ObservableCollection<TesseractDictionary>();
        TesseractEngineModes = new ObservableCollection<TesseractEngineModeItem>(TesseractEngineModeItem.List());
        SelectedTesseractEngineMode = TesseractEngineModes.FirstOrDefault(p => p.Oem == Se.Settings.Ocr.TesseractEngineMode)
                                      ?? TesseractEngineModes.Last();
        GoogleVisionApiKey = string.Empty;
        MistralApiKey = string.Empty;
        GoogleVisionLanguages = new ObservableCollection<OcrLanguage>(GoogleVisionOcr.GetLanguages().OrderBy(p => p.ToString()));
        AppleVisionLanguages = new ObservableCollection<OcrLanguage2>(AppleVisionOcr.GetLanguages().OrderBy(p => p.ToString()));
        GoogleLensLanguages = new ObservableCollection<OcrLanguage2>(GoogleLensOcr.GetLanguages().OrderBy(p => p.ToString()));
        SelectedGoogleLensLanguage = GoogleLensLanguages.FirstOrDefault(p => p.Code == "en") ?? GoogleLensLanguages.First();
        PaddleOcrLanguages = new ObservableCollection<OcrLanguage2>(PaddleOcr.GetLanguages().OrderBy(p => p.ToString()));
        OcredSubtitle = new List<SubtitleLineViewModel>();
        Dictionaries = new ObservableCollection<SpellCheckDictionaryDisplay>();
        UnknownWords = new ObservableCollection<UnknownWordItem>();
        AllFixes = new ObservableCollection<ReplacementUsedItem>();
        AllGuesses = new ObservableCollection<GuessUsedItem>();
        _runOnceChars = new List<SkipOnceChar>();
        _skipOnceChars = new List<SkipOnceChar>();
        _nOcrAddHistoryManager = new NOcrAddHistoryManager();
        _binaryOcrAddHistoryManager = new BinaryOcrAddHistoryManager();
        _cancellationTokenSource = new CancellationTokenSource();
        TextBoxFontFamily = !string.IsNullOrEmpty(Se.Settings.Appearance.SubtitleTextBoxAndGridFontName)
            ? FontFamilyHelper.Make(Se.Settings.Appearance.SubtitleTextBoxAndGridFontName)
            : FontFamily.Default;
        TextBoxFontSize = (decimal)Se.Settings.Appearance.SubtitleTextBoxFontSize;
        TextBoxFontWeight = Se.Settings.Appearance.SubtitleTextBoxFontBold ? FontWeight.Bold : FontWeight.Regular;
        UnknownWordsRemoveCurrentText = string.Empty;
        NOcrBinaryOcrFallbackDatabase = string.Empty;
        BinaryOcrNOcrFallbackDatabase = string.Empty;
        LoadSettings();
        EngineSelectionChanged();
        LoadDictionaries();
    }

    private void LoadSettings()
    {
        Dispatcher.UIThread.Invoke(() =>
        {
            var ocr = Se.Settings.Ocr;
            if (!string.IsNullOrEmpty(ocr.Engine) && OcrEngines.Any(p => p.Name == ocr.Engine))
            {
                SelectedOcrEngine = OcrEngines.First(p => p.Name == ocr.Engine);
            }

            if (!string.IsNullOrEmpty(ocr.BinaryOcrDatabase) && ImageCompareDatabases.Contains(ocr.BinaryOcrDatabase))
            {
                SelectedImageCompareDatabase = ocr.BinaryOcrDatabase;
            }

            if (!string.IsNullOrEmpty(ocr.NOcrDatabase) && NOcrDatabases.Contains(ocr.NOcrDatabase))
            {
                SelectedNOcrDatabase = ocr.NOcrDatabase;
            }

            SelectedNOcrMaxWrongPixels = ocr.NOcrMaxWrongPixels;
            NOcrDrawUnknownText = ocr.NOcrDrawUnknownText;
            SelectedNOcrPixelsAreSpace = ocr.NOcrPixelsAreSpace;
            SelectedBinaryOcrPixelsAreSpace = ocr.BinaryOcrPixelsAreSpace;
            BinaryOcrMaxErrorPercent = ocr.BinaryOcrMaxErrorPercent;
            OllamaModel = ocr.OllamaModel;
            OllamaUrl = ocr.OllamaUrl;
            LlamaCppUrl = ocr.LlamaCppUrl;
            SelectedCrispEmbedBackend = CrispEmbedBackends.FirstOrDefault(p => p.Name == ocr.CrispEmbedBackend) ?? CrispEmbedBackends.FirstOrDefault();
            SelectedOllamaLanguage = ocr.OllamaLanguage;
            GoogleVisionApiKey = ocr.GoogleVisionApiKey;
            MistralApiKey = Se.Settings.Providers.MistralApiKey;
            SelectedGoogleVisionLanguage = GoogleVisionLanguages.FirstOrDefault(p => p.Code == ocr.GoogleVisionLanguage);
            SelectedAppleVisionLanguage = AppleVisionLanguages.FirstOrDefault(p => p.Code == ocr.AppleVisionLanguage);
            var paddleOcrLastLanguage = PaddleOcr.NormalizeLanguageCode(Se.Settings.Ocr.PaddleOcrLastLanguage);
            SelectedPaddleOcrLanguage = PaddleOcrLanguages.FirstOrDefault(p => p.Code == paddleOcrLastLanguage) ??
                                        PaddleOcrLanguages.FirstOrDefault(p => p.Code == "en") ??
                                        PaddleOcrLanguages.First();
            SelectedGoogleLensLanguage = GoogleLensLanguages.FirstOrDefault(p => p.Code == Se.Settings.Ocr.GoogleLensOcrLastLanguage) ?? GoogleLensLanguages.First();
            SeOcr.MigrateTextBoxFont(ocr, FontHelper.GetSystemFonts().FirstOrDefault());
            if (!string.IsNullOrEmpty(ocr.TextBoxFontName))
            {
                _textBoxFontIsCustom = true;
                _textBoxFontNamePersisted = ocr.TextBoxFontName;
                TextBoxFontSize = ocr.TextBoxFontSize;
                TextBoxFontWeight = ocr.TextBoxFontBold ? FontWeight.Bold : FontWeight.Regular;
                if (TryResolveTextBoxFont(ocr.TextBoxFontName, TextBoxFontWeight) is { } fontFamily)
                {
                    TextBoxFontFamily = fontFamily;
                }
            }

            DoFixOcrErrors = ocr.DoFixOcrErrors;
            DoPromptForUnknownWords = ocr.DoPromptForUnknownWords;
            DoTryToGuessUnknownWords = ocr.DoTryToGuessUnknownWords;
            DoAutoBreak = ocr.DoAutoBreak;
            HasCaptureAlignment = ocr.CaptureAssaPosition;
            NOcrBinaryOcrFallbackDatabase = ocr.NOcrBinaryOcrFallbackDatabase ?? string.Empty;
            BinaryOcrNOcrFallbackDatabase = ocr.BinaryOcrNOcrFallbackDatabase ?? string.Empty;
        });
    }

    private void SaveSettings()
    {
        var ocr = Se.Settings.Ocr;
        ocr.Engine = SelectedOcrEngine?.Name ?? "nOCR";
        ocr.NOcrDatabase = SelectedNOcrDatabase ?? "Latin";
        ocr.BinaryOcrDatabase = SelectedImageCompareDatabase ?? "Latin";
        ocr.NOcrMaxWrongPixels = SelectedNOcrMaxWrongPixels;
        ocr.NOcrDrawUnknownText = NOcrDrawUnknownText;
        ocr.NOcrPixelsAreSpace = SelectedNOcrPixelsAreSpace;
        ocr.BinaryOcrPixelsAreSpace = SelectedBinaryOcrPixelsAreSpace;
        ocr.BinaryOcrMaxErrorPercent = BinaryOcrMaxErrorPercent;
        ocr.OllamaModel = OllamaModel;
        ocr.OllamaUrl = OllamaUrl;
        ocr.OllamaLanguage = SelectedOllamaLanguage ?? "English";
        ocr.LlamaCppUrl = LlamaCppUrl;
        if (SelectedLlamaCppOcrModel != null)
        {
            ocr.LlamaCppOcrModel = LlamaCppServerManager.GetModelPath(SelectedLlamaCppOcrModel.Model.FileName);
        }
        ocr.CrispEmbedBackend = SelectedCrispEmbedBackend?.Name ?? ocr.CrispEmbedBackend;
        ocr.CrispEmbedModel = SelectedCrispEmbedModel?.Model.Name ?? ocr.CrispEmbedModel;
        ocr.GoogleVisionApiKey = GoogleVisionApiKey;
        Se.Settings.Providers.MistralApiKey = MistralApiKey;
        ocr.GoogleVisionLanguage = SelectedGoogleVisionLanguage?.Code ?? "en";
        ocr.AppleVisionLanguage = SelectedAppleVisionLanguage?.Code ?? ocr.AppleVisionLanguage;
        ocr.TesseractLastLanguage = SelectedTesseractDictionaryItem?.Code ?? "eng";
        ocr.TesseractEngineMode = SelectedTesseractEngineMode?.Oem ?? 3;
        ocr.DoFixOcrErrors = DoFixOcrErrors;
        ocr.DoPromptForUnknownWords = DoPromptForUnknownWords;
        ocr.DoTryToGuessUnknownWords = DoTryToGuessUnknownWords;
        ocr.DoAutoBreak = DoAutoBreak;
        ocr.CaptureAssaPosition = HasCaptureAlignment;
        ocr.NOcrBinaryOcrFallbackDatabase = NOcrBinaryOcrFallbackDatabase ?? string.Empty;
        ocr.BinaryOcrNOcrFallbackDatabase = BinaryOcrNOcrFallbackDatabase ?? string.Empty;
        if (_textBoxFontIsCustom)
        {
            ocr.TextBoxFontSize = TextBoxFontSize;
            ocr.TextBoxFontBold = TextBoxFontWeight == FontWeight.Bold;
            ocr.TextBoxFontName = string.IsNullOrEmpty(_textBoxFontNamePersisted)
                ? TextBoxFontFamily.Name
                : _textBoxFontNamePersisted;
        }
        else
        {
            ocr.TextBoxFontName = string.Empty;
        }

        if (SelectedDictionary != null)
        {
            Se.Settings.Ocr.LastLanguageDictionaryFile = SelectedDictionary.DictionaryFileName;
        }

        Se.SaveSettings();
    }

    private void LoadDictionaries()
    {
        var spellCheckLanguages = _spellCheckManager.GetDictionaryLanguages(Se.DictionariesFolder);
        Dictionaries.Clear();
        Dictionaries.Add(new SpellCheckDictionaryDisplay
        {
            Name = GetDictionaryNameNone(),
            DictionaryFileName = string.Empty,
        });
        Dictionaries.AddRange(LanguageFavoritesHelper.Order(spellCheckLanguages, d => SpellCheckDictionaryDisplay.GetTwoLetterLanguageCode(d)));
        if (Dictionaries.Count > 0)
        {
            if (!string.IsNullOrEmpty(Se.Settings.Ocr.LastLanguageDictionaryFile))
            {
                SelectedDictionary = Dictionaries.FirstOrDefault(l => l.DictionaryFileName == Se.Settings.Ocr.LastLanguageDictionaryFile);
            }

            if (SelectedDictionary == null)
            {
                SelectedDictionary = Dictionaries[0];
            }

            _spellCheckManager.Initialize(SelectedDictionary.DictionaryFileName, SpellCheckDictionaryDisplay.GetTwoLetterLanguageCode(SelectedDictionary));
        }
    }

    private static string GetDictionaryNameNone()
    {
        return "[" + Se.Language.General.None + "]";
    }

    // When the OCR language changes, point the spell-check dictionary at the matching installed
    // dictionary (SE4 parity, #11907). No-op if none is installed, so the user's choice is kept
    // when there's nothing to switch to.
    partial void OnSelectedTesseractDictionaryItemChanged(TesseractDictionary? value) => AutoSelectDictionaryForOcrLanguage(value?.Code);
    partial void OnSelectedPaddleOcrLanguageChanged(OcrLanguage2? value) => AutoSelectDictionaryForOcrLanguage(value?.Code);
    partial void OnSelectedGoogleLensLanguageChanged(OcrLanguage2 value) => AutoSelectDictionaryForOcrLanguage(value?.Code);
    partial void OnSelectedGoogleVisionLanguageChanged(OcrLanguage? value) => AutoSelectDictionaryForOcrLanguage(value?.Code);
    partial void OnSelectedAppleVisionLanguageChanged(OcrLanguage2? value) => AutoSelectDictionaryForOcrLanguage(LanguagePartOf(value?.Code));

    /// <summary>
    /// The language part of a BCP-47 tag - "pt-BR" becomes "pt". Apple Vision names its
    /// languages that way, while the dictionary and ISO lookups here are keyed on the bare
    /// language code.
    /// </summary>
    private static string? LanguagePartOf(string? bcp47)
    {
        if (string.IsNullOrEmpty(bcp47))
        {
            return bcp47;
        }

        var dash = bcp47!.IndexOf('-');
        return dash < 0 ? bcp47 : bcp47.Substring(0, dash);
    }
    partial void OnSelectedOllamaLanguageChanged(string? value) => AutoSelectDictionaryForOcrLanguage(Iso639Dash2LanguageCode.GetTwoLetterCodeFromEnglishName(value ?? string.Empty));

    private void AutoSelectDictionaryForOcrLanguage(string? languageCode)
    {
        // Dictionaries is null while the constructor is still running (the language combo boxes are
        // populated before it is created), and the OCR-language setters fire this via OnChanged - so
        // guard against null or it NREs in the ctor and the OCR window fails to open (#11907 follow-up).
        if (string.IsNullOrEmpty(languageCode) || Dictionaries is null || Dictionaries.Count == 0)
        {
            return;
        }

        // Normalize Tesseract-style script suffixes ("chi_sim", "srp_latn") to the base code.
        var code = languageCode;
        var underscore = code.IndexOf('_');
        if (underscore > 0)
        {
            code = code.Substring(0, underscore);
        }

        var threeLetter = code.Length == 3 ? code : Iso639Dash2LanguageCode.GetThreeLetterCodeFromTwoLetterCode(code);
        var twoLetter = code.Length == 2 ? code : Iso639Dash2LanguageCode.GetTwoLetterCodeFromThreeLetterCode(code);

        var candidates = Dictionaries.Where(d =>
            d.Name != GetDictionaryNameNone() &&
            ((!string.IsNullOrEmpty(threeLetter) && d.GetThreeLetterCode() == threeLetter) ||
             (!string.IsNullOrEmpty(twoLetter) && SpellCheckDictionaryDisplay.GetTwoLetterLanguageCode(d) == twoLetter))).ToList();

        var match = PickDictionaryForLanguage(candidates, SelectedDictionary, Se.Settings.Ocr.LastDictionaryFilePerLanguage);
        if (match != null && !ReferenceEquals(match, SelectedDictionary))
        {
            SelectedDictionary = match;
        }
    }

    /// <summary>
    /// Picks among the installed dictionaries of one language. A language can have several
    /// ("en_AU", "en_GB", "en_US"), and taking the first one threw away the user's regional choice
    /// on every OCR language change: the dictionary remembered for the language wins, then the
    /// current selection when it already is of that language, then the first installed one.
    /// </summary>
    internal static SpellCheckDictionaryDisplay? PickDictionaryForLanguage(
        List<SpellCheckDictionaryDisplay> candidates,
        SpellCheckDictionaryDisplay? current,
        Dictionary<string, string>? lastDictionaryFilePerLanguage)
    {
        if (candidates.Count == 0)
        {
            return null;
        }

        var twoLetter = SpellCheckDictionaryDisplay.GetTwoLetterLanguageCode(candidates[0]);
        if (lastDictionaryFilePerLanguage != null &&
            lastDictionaryFilePerLanguage.TryGetValue(twoLetter, out var rememberedFile))
        {
            var remembered = candidates.FirstOrDefault(d =>
                Path.GetFileName(d.DictionaryFileName).Equals(rememberedFile, StringComparison.OrdinalIgnoreCase));
            if (remembered != null)
            {
                return remembered;
            }
        }

        return current != null && candidates.Contains(current) ? current : candidates[0];
    }

    partial void OnSelectedDictionaryChanged(SpellCheckDictionaryDisplay? value)
    {
        if (value == null || string.IsNullOrEmpty(value.DictionaryFileName))
        {
            return;
        }

        Se.Settings.Ocr.LastDictionaryFilePerLanguage ??= new Dictionary<string, string>();
        Se.Settings.Ocr.LastDictionaryFilePerLanguage[SpellCheckDictionaryDisplay.GetTwoLetterLanguageCode(value)] = Path.GetFileName(value.DictionaryFileName);
    }

    /// <summary>
    /// Pre-select the OCR language combo boxes (and via their change handlers, the spell-check
    /// dictionary) from the source file's declared language: idx stream language, Matroska/mp4
    /// track language, or a language tag in the file name (#13116). A detected language wins
    /// over the last-used one; no-op when the source carries no language info.
    /// </summary>
    private void AutoDetectSourceLanguage(string? languageCode = null)
    {
        var iso = ResolveIsoLanguage(languageCode) ?? ResolveIsoLanguage(DetectLanguageCodeFromFileName(_sourceFileName));
        if (iso == null)
        {
            return;
        }

        _sourceLanguageIso = iso;

        var ollamaLanguage = OllamaLanguages.FirstOrDefault(p => p == iso.EnglishName);
        if (ollamaLanguage != null)
        {
            SelectedOllamaLanguage = ollamaLanguage;
        }

        var paddleLanguage = PaddleOcrLanguages.FirstOrDefault(p => p.Code == iso.TwoLetterCode);
        if (paddleLanguage != null)
        {
            SelectedPaddleOcrLanguage = paddleLanguage;
        }

        var lensLanguage = GoogleLensLanguages.FirstOrDefault(p => p.Code == iso.TwoLetterCode);
        if (lensLanguage != null)
        {
            SelectedGoogleLensLanguage = lensLanguage;
        }

        var appleVisionLanguage = AppleVisionLanguages.FirstOrDefault(p => LanguagePartOf(p.Code) == iso.TwoLetterCode);
        if (appleVisionLanguage != null)
        {
            SelectedAppleVisionLanguage = appleVisionLanguage;
        }

        var visionLanguage = GoogleVisionLanguages.FirstOrDefault(p => p.Code == iso.ThreeLetterCode || p.Code == iso.TwoLetterCode);
        if (visionLanguage != null)
        {
            SelectedGoogleVisionLanguage = visionLanguage;
        }

        // The Tesseract list is only populated while the Tesseract engine is active;
        // EngineSelectionChanged applies _sourceLanguageIso when it loads the list later.
        var tesseractItem = TesseractDictionaryItems.FirstOrDefault(p => p.Code == iso.ThreeLetterCode);
        if (tesseractItem != null)
        {
            SelectedTesseractDictionaryItem = tesseractItem;
        }

        // Also point the dictionary directly - the setters above only raise a change (and thereby
        // auto-select the dictionary) when the combo value actually changes, e.g. not when the
        // detected language equals the last-used one while the dictionary is something else.
        AutoSelectDictionaryForOcrLanguage(iso.TwoLetterCode);
    }

    internal static string? GetAbbreviationLanguage(SpellCheckDictionaryDisplay? dictionary, string? sourceLanguage)
    {
        if (dictionary == null || string.IsNullOrEmpty(dictionary.DictionaryFileName))
        {
            return sourceLanguage;
        }

        return dictionary.GetFiveLetterLanguageName() ?? SpellCheckDictionaryDisplay.GetTwoLetterLanguageCode(dictionary);
    }

    internal static Iso639Dash2LanguageCode? ResolveIsoLanguage(string? languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            return null;
        }

        // Strip region subtags like "nl-NL" or "pt_BR".
        var code = languageCode.Trim().ToLowerInvariant();
        var separator = code.IndexOfAny(new[] { '-', '_' });
        if (separator > 0)
        {
            code = code.Substring(0, separator);
        }

        if (code.Length == 2)
        {
            return Iso639Dash2LanguageCode.List.FirstOrDefault(p => p.TwoLetterCode == code);
        }

        if (code.Length == 3)
        {
            return Iso639Dash2LanguageCode.List.FirstOrDefault(p => p.ThreeLetterCode == code || p.BibliographicCode == code);
        }

        return null;
    }

    internal static string? DetectLanguageCodeFromFileName(string fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(fileName);

        // SE's own Matroska track export names files "..._track3_[dut]" - use the last
        // bracketed token that is a valid ISO 639 code.
        var bracketMatches = Regex.Matches(name, @"\[([a-zA-Z]{2,3})\]");
        for (var i = bracketMatches.Count - 1; i >= 0; i--)
        {
            var code = bracketMatches[i].Groups[1].Value;
            if (ResolveIsoLanguage(code) != null)
            {
                return code;
            }
        }

        // Trailing dot-separated language tag like "movie.nl.sub" or "movie.dut.forced.sub"
        // (the extension is already removed). Walk backwards past common non-language subtitle
        // markers; "hi" is treated as hearing-impaired, not Hindi, as that reading is far more
        // common in subtitle file names. Three-letter tokens must be lowercase, and two-letter
        // ones must not be capitalized, so title words ("Big.Ben", "Dr.No") are not mistaken
        // for language codes; only the last two candidate tokens are considered so tokens deep
        // inside the title cannot match.
        var tokens = name.Split('.');
        var checkedTokens = 0;
        for (var i = tokens.Length - 1; i > 0 && checkedTokens < 2; i--)
        {
            var token = tokens[i].Trim();
            if (token.Length == 0 || token.ToLowerInvariant() is "hi" or "sdh" or "cc" or "forced")
            {
                continue;
            }

            checkedTokens++;
            if (token.Length is not (2 or 3) || !token.All(char.IsLetter))
            {
                continue;
            }

            if (token.Length == 3 && token != token.ToLowerInvariant())
            {
                continue;
            }

            // A two-letter tag is "nl" or "NL". "No", "It", "Be", "Am", "Is", "My" are title words
            // ("Dr.No", "Let.It.Be") - and batch convert OCRs with whatever comes back from here.
            if (token.Length == 2 && char.IsUpper(token[0]) && char.IsLower(token[1]))
            {
                continue;
            }

            if (ResolveIsoLanguage(token) != null)
            {
                return token;
            }
        }

        return null;
    }

    private string? GetNOcrLanguageFileName()
    {
        if (SelectedNOcrDatabase == null)
        {
            return null;
        }

        return Path.Combine(Se.OcrFolder, $"{SelectedNOcrDatabase}.nocr");
    }

    private void Close()
    {
        Dispatcher.UIThread.Post(() => { Window?.Close(); });
    }

    [RelayCommand]
    private async Task PickFont()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<PickFontNameWindow, PickFontNameViewModel>(Window, vm =>
        {
            vm.Initialize(true, true);
            vm.SelectedFontName = TextBoxFontFamily.Name;
            vm.FontSize = TextBoxFontSize;
            vm.IsFontBold = TextBoxFontWeight == FontWeight.Bold;
        });

        if (!result.OkPressed || result.SelectedFontName == null)
        {
            return;
        }

        var fontWeight = result.IsFontBold ? FontWeight.Bold : FontWeight.Regular;
        var fontFamily = TryResolveTextBoxFont(result.SelectedFontName, fontWeight);
        if (fontFamily == null)
        {
            return;
        }

        _textBoxFontIsCustom = true;
        _textBoxFontNamePersisted = result.SelectedFontName;
        TextBoxFontFamily = fontFamily;
        TextBoxFontSize = result.FontSize;
        TextBoxFontWeight = fontWeight;
    }

    private static FontFamily? TryResolveTextBoxFont(string fontName, FontWeight fontWeight)
    {
        try
        {
            var fontFamily = FontFamilyHelper.Make(fontName);
            // Avalonia loads font tables lazily. The OCR lists use regular weight even when
            // the text box uses bold, so resolve both faces before binding the family.
            var fontManager = FontManager.Current;
            if (!fontManager.TryGetGlyphTypeface(new Typeface(fontFamily), out _))
            {
                return null;
            }

            if (fontWeight != FontWeight.Regular &&
                !fontManager.TryGetGlyphTypeface(new Typeface(fontFamily, FontStyle.Normal, fontWeight), out _))
            {
                return null;
            }

            return fontFamily;
        }
        catch (Exception exception)
        {
            Se.LogError(exception, $"Failed to load OCR text box font '{fontName}'");
            return null;
        }
    }

    [RelayCommand]
    private async Task PickDictionary()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<GetDictionariesWindow, GetDictionariesViewModel>(Window!);
        if (result.OkPressed && result.SelectedDictionary != null)
        {
            LoadDictionaries();

            // Select the just-downloaded dictionary by its file name. Matching on the display name
            // fails on non-English UIs, because the list shows the localized culture name (e.g.
            // "slovensk") while the catalog entry carries the English/native name ("Slovenian").
            var downloadedFileName = Path.GetFileName(result.SpellCheckDictionary?.DictionaryFileName ?? string.Empty);
            SelectedDictionary =
                (!string.IsNullOrEmpty(downloadedFileName)
                    ? Dictionaries.FirstOrDefault(d => string.Equals(
                        Path.GetFileName(d.DictionaryFileName),
                        downloadedFileName,
                        StringComparison.OrdinalIgnoreCase))
                    : null)
                ?? Dictionaries.FirstOrDefault(d =>
                    d.Name.Contains(result.SelectedDictionary.EnglishName, StringComparison.OrdinalIgnoreCase) ||
                    d.Name.Contains(result.SelectedDictionary.NativeName, StringComparison.OrdinalIgnoreCase))
                ?? Dictionaries.FirstOrDefault();
        }
        else if (result.DictionariesChanged)
        {
            // Keep the current dictionary unless it was the one uninstalled.
            var currentFileName = SelectedDictionary?.DictionaryFileName;
            LoadDictionaries();
            SelectedDictionary = Dictionaries.FirstOrDefault(d => d.DictionaryFileName == currentFileName) ?? Dictionaries.FirstOrDefault();
        }
    }

    [RelayCommand]
    private void UnknownWordsClear()
    {
        UnknownWords.Clear();
        IsUnknownWordSelected = false;
    }

    [RelayCommand]
    private void UnknownWordsRemoveCurrent()
    {
        var word = SelectedUnknownWord?.Word.Word ?? string.Empty;
        if (string.IsNullOrEmpty(word))
        {
            return;
        }

        var itemsToRemove = UnknownWords.Where(uw => uw.Word.Word.Equals(word, StringComparison.Ordinal)).ToList();
        foreach (var item in itemsToRemove)
        {
            UnknownWords.Remove(item);
        }

        IsUnknownWordSelected = false;
    }

    [RelayCommand]
    private void PauseOcr()
    {
        IsOcrRunning = false;
        _cancellationTokenSource.Cancel();
    }

    private void UpdateOcrProgress(int currentItemNumber, int totalItems)
    {
        if (totalItems <= 0)
        {
            OcrUiUpdates.EnqueueProgress(0, Se.Language.Ocr.RunningOcrDotDotDot);
            return;
        }

        var clampedItemNumber = Math.Clamp(currentItemNumber, 0, totalItems);
        OcrUiUpdates.EnqueueProgress(
            clampedItemNumber * 100.0 / totalItems,
            string.Format(Se.Language.General.RunningOcrXY, clampedItemNumber, totalItems));
    }

    [RelayCommand]
    private async Task AddUnknownWordToNames()
    {
        if (Window == null)
        {
            return;
        }

        var selectedWord = SelectedUnknownWord;
        if (selectedWord == null)
        {
            return;
        }

        var word = selectedWord.Word.Word;
        var result = await _windowService.ShowDialogAsync<AddToNamesListWindow, AddToNamesListViewModel>(Window,
            vm => { vm.Initialize(word, Dictionaries.ToList(), SelectedDictionary); });

        if (result.OkPressed)
        {
            _ocrFixEngine.ReloadNames();
        }
    }

    [RelayCommand]
    private async Task AddUnknownWordToUserDictionary()
    {
        var selectedWord = SelectedUnknownWord;
        if (selectedWord == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<AddToUserDictionaryWindow, AddToUserDictionaryViewModel>(Window!,
            vm => { vm.Initialize(selectedWord.Word.Word, Dictionaries.ToList(), SelectedDictionary); });

        if (result.OkPressed)
        {
            _ocrFixEngine.ReloadNames();
        }
    }

    [RelayCommand]
    private async Task AddUnknownWordToOcrPair()
    {
        var selectedWord = SelectedUnknownWord;
        if (selectedWord == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<AddToOcrReplaceListWindow, AddToOcrReplaceListViewModel>(Window!,
            vm => { vm.Initialize(selectedWord.Word.Word, Dictionaries.ToList(), SelectedDictionary); });

        if (result.OkPressed)
        {
            _ocrFixEngine.ReloadNames();
        }
    }

    [RelayCommand]
    private async Task GoogleUnknowWord()
    {
        var selectedWord = SelectedUnknownWord;
        if (selectedWord == null)
        {
            return;
        }

        await Window!.Launcher.LaunchUriAsync(new Uri("https://www.google.com/search?q=" + Utilities.UrlEncode(selectedWord.Word.Word)));
    }


    [RelayCommand]
    private async Task EditExport()
    {
        if (Window == null || _ocrSubtitle == null || _ocrSubtitle.Count == 0)
        {
            return;
        }

        if (OcrSubtitleItems.Count > 0)
        {
            await _windowService.ShowDialogAsync<BinaryEditWindow, BinaryEditViewModel>(Window, vm => { vm.Initialize(OcrSubtitleItems.ToList(), _sourceFileName); });
        }
        else
        {
            await _windowService.ShowDialogAsync<BinaryEditWindow, BinaryEditViewModel>(Window, vm => { vm.Initialize(_sourceFileName, _ocrSubtitle); });
        }
    }

    [RelayCommand]
    private async Task ExportCurrentOcrItems()
    {
        if (Window == null || OcrSubtitleItems.Count == 0)
        {
            return;
        }

        var items = OcrSubtitleItems.ToList();
        await _windowService.ShowDialogAsync<BinaryEditWindow, BinaryEditViewModel>(Window, vm => { vm.Initialize(items); });
    }

    /// <summary>
    /// SE4's "Save all images with HTML index": every subtitle image as a png plus a
    /// standalone index.html showing each image next to its OCR text - handy for proof-reading
    /// an OCR run against the original bitmaps.
    /// </summary>
    [RelayCommand]
    private async Task SaveAllImagesWithHtmlIndex()
    {
        if (Window == null || IsOcrRunning || OcrSubtitleItems.Count == 0)
        {
            return;
        }

        var folder = await _folderHelper.PickFolderAsync(Window, Se.Language.Ocr.SaveAllImagesWithHtmlIndexPickFolder);
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        var items = OcrSubtitleItems.ToList();
        var sourceFileName = _sourceFileName;
        var pleaseWaitVm = _windowService.ShowWindow<PleaseWaitWindow, PleaseWaitViewModel>(Window);
        pleaseWaitVm.StatusText = Se.Language.Ocr.SavingImagesDotDotDot;

        OcrHtmlExporter.Result? result = null;
        var errorMessage = string.Empty;
        try
        {
            result = await Task.Run(() => OcrHtmlExporter.Export(
                items,
                folder,
                sourceFileName,
                (current, total) => pleaseWaitVm.ReportProgress(current, total),
                CancellationToken.None));
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Failed to save all images with HTML index");
            errorMessage = exception.Message;
        }
        finally
        {
            pleaseWaitVm.Close();
        }

        if (result == null)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, string.IsNullOrEmpty(errorMessage) ? Se.Language.General.UnknownError : errorMessage, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        await _windowService.ShowDialogAsync<PromptFileSavedWindow, PromptFileSavedViewModel>(Window, vm =>
        {
            vm.Initialize(
                Se.Language.General.FileSaved,
                string.Format(Se.Language.Ocr.SaveAllImagesWithHtmlIndexSaved, result.ImageCount),
                result.HtmlFileName,
                true,
                true);
        });
    }

    [RelayCommand]
    private async Task ImportTextFromSubtitle()
    {
        if (Window == null || OcrSubtitleItems.Count == 0)
        {
            return;
        }

        var fileName = await _fileHelper.PickOpenSubtitleFile(Window, Se.Language.General.OpenSubtitleFileTitle);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        var subtitle = Subtitle.Parse(fileName);
        if (subtitle == null)
        {
            foreach (var f in SubtitleFormat.GetBinaryFormats(false))
            {
                if (f.IsMine(null, fileName))
                {
                    subtitle = new Subtitle();
                    f.LoadSubtitle(subtitle, null, fileName);
                    subtitle.OriginalFormat = f;
                    break;
                }
            }
        }

        if (subtitle == null || subtitle.Paragraphs.Count == 0)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, Se.Language.General.UnknownSubtitleFormat, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var hasExistingText = OcrSubtitleItems.Any(p => !string.IsNullOrEmpty(p.Text));
        var overwrite = true;
        if (hasExistingText)
        {
            var promptResult = await MessageBox.Show(
                Window,
                Se.Language.General.OverwriteQuestion,
                Se.Language.Ocr.ImportTextFromSubtitleOverwritePrompt,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (promptResult != MessageBoxResult.Yes)
            {
                overwrite = false;
            }
        }

        const double toleranceMs = 500.0;
        var imported = 0;
        foreach (var item in OcrSubtitleItems)
        {
            if (!overwrite && !string.IsNullOrEmpty(item.Text))
            {
                continue;
            }

            var itemStartMs = item.StartTime.TotalMilliseconds;
            var itemEndMs = item.EndTime.TotalMilliseconds;
            Paragraph? bestMatch = null;
            var bestDelta = double.MaxValue;
            foreach (var p in subtitle.Paragraphs)
            {
                var overlaps = p.StartTime.TotalMilliseconds <= itemEndMs && p.EndTime.TotalMilliseconds >= itemStartMs;
                var delta = Math.Abs(p.StartTime.TotalMilliseconds - itemStartMs);
                if ((overlaps || delta <= toleranceMs) && delta < bestDelta)
                {
                    bestDelta = delta;
                    bestMatch = p;
                }
            }

            if (bestMatch != null)
            {
                item.Text = bestMatch.Text;
                imported++;
            }
        }

        if (imported == 0)
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Information,
                Se.Language.Ocr.ImportTextFromSubtitleNoMatchesFound,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ProgressText = string.Format(Se.Language.Ocr.ImportTextFromSubtitleXLinesImported, imported);
    }

    [RelayCommand]
    private async Task ExportTextAsSubtitle()
    {
        if (Window == null || OcrSubtitleItems.Count == 0)
        {
            return;
        }

        if (OcrSubtitleItems.All(p => string.IsNullOrWhiteSpace(p.Text)))
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Information,
                Se.Language.Ocr.ExportTextAsSubtitleNoText,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        var format = new SubRip();
        var saveAsResult = await _fileHelper.PickSaveSubtitleFileAs(
            Window,
            format,
            "OcrText" + format.Extension,
            Se.Language.Ocr.ExportTextAsSubtitleDotDotDot);

        if (saveAsResult == null || string.IsNullOrEmpty(saveAsResult.FileName))
        {
            return;
        }

        var subtitle = new Subtitle();
        foreach (var item in OcrSubtitleItems)
        {
            subtitle.Paragraphs.Add(new Paragraph(
                item.Text ?? string.Empty,
                item.StartTime.TotalMilliseconds,
                item.EndTime.TotalMilliseconds));
        }

        // SubRip.ToText writes p.Number verbatim, and the Paragraph constructor leaves it at 0
        // (so without this every line was numbered "0").
        subtitle.Renumber();

        try
        {
            var targetFormat = saveAsResult.SubtitleFormat ?? format;
            var text = targetFormat.ToText(subtitle, Path.GetFileNameWithoutExtension(saveAsResult.FileName));
            await File.WriteAllTextAsync(saveAsResult.FileName, text);
        }
        catch (Exception ex)
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Error,
                ex.Message,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    [RelayCommand]
    private async Task InspectLine()
    {
        var item = SelectedOcrSubtitleItem;
        var engine = SelectedOcrEngine;
        if (item == null || engine == null)
        {
            return;
        }

        if (engine.EngineType == OcrEngineType.nOcr)
        {
            await InspectLineNOcr(item);
        }

        if (engine.EngineType == OcrEngineType.BinaryImageCompare)
        {
            await InspectLineBinaryImageCompareOcr(item);
        }
    }

    private async Task InspectLineNOcr(OcrSubtitleItem item)
    {
        if (!InitNOcrDb())
        {
            return;
        }

        var bitmap = item.GetSkBitmap();
        var nBmp = new NikseBitmap2(bitmap);
        nBmp.MakeTwoColor(OcrTwoColorThreshold.Get(nBmp));
        nBmp.CropTop(0, new SKColor(0, 0, 0, 0));
        var letters = SplitNOcrLetters(nBmp, out _);
        var matches = new List<NOcrChar?>(new NOcrChar?[letters.Count]);
        var idx = 0;
        while (idx < letters.Count)
        {
            var splitterItem = letters[idx];
            if (splitterItem.NikseBitmap == null)
            {
                matches[idx] = new NOcrChar { Text = splitterItem.SpecialCharacter ?? string.Empty };
                idx++;
                continue;
            }

            var match = _nOcrDb!.GetMatch(nBmp, letters, splitterItem, splitterItem.Top, true,
                SelectedNOcrMaxWrongPixels);
            matches[idx] = match;

            if (match is { ExpandCount: > 1 })
            {
                for (var j = 1; j < match.ExpandCount && idx + j < matches.Count; j++)
                {
                    matches[idx + j] = match;
                }
                idx += match.ExpandCount;
            }
            else
            {
                idx++;
            }
        }

        await _windowService.ShowDialogAsync<NOcrInspectWindow, NOcrInspectViewModel>(Window!,
            vm =>
            {
                vm.Initialize(nBmp.GetBitmap(), nBmp, item, _nOcrDb, SelectedNOcrMaxWrongPixels, letters,
                    matches, _nOcrAddHistoryManager);
            });
    }

    private async Task InspectLineBinaryImageCompareOcr(OcrSubtitleItem item)
    {
        var db = InitImageComparOcrDb();
        if (db == null)
        {
            return;
        }

        var bitmap = item.GetSkBitmap();
        var nBmp = new NikseBitmap2(bitmap);
        nBmp.MakeTwoColor(200);
        nBmp.CropTop(0, new SKColor(0, 0, 0, 0));
        var letters =
            // The binary run splits with SelectedBinaryOcrPixelsAreSpace - inspecting with the
            // nOCR value gave a different letter/space breakdown than the text being inspected.
            NikseBitmapImageSplitter2.SplitBitmapToLettersNew(nBmp, SelectedBinaryOcrPixelsAreSpace, false, true, _lineHeightTracker.GetMinLineHeight(), true, _lineHeightTracker.GetAverageLineHeight());
        var matches = new List<BinaryOcrMatcher.CompareMatch?>();
        foreach (var splitterItem in letters)
        {
            if (splitterItem.NikseBitmap == null)
            {
                var match = new BinaryOcrMatcher.CompareMatch(splitterItem.SpecialCharacter ?? string.Empty, false, 0, nameof(splitterItem.SpecialCharacter));
                matches.Add(match);
            }
            else
            {
                var match = _binaryOcrMatcher.GetCompareMatch(splitterItem, out _, letters, letters.IndexOf(splitterItem), db, BinaryOcrMaxErrorPercent);
                matches.Add(match);
            }
        }

        var result = await _windowService.ShowDialogAsync<BinaryOcrInspectWindow, BinaryOcrInspectViewModel>(Window!,
            vm =>
            {
                vm.Initialize(nBmp.GetBitmap(), nBmp, SelectedOcrSubtitleItem, db, BinaryOcrMaxErrorPercent,
                    SelectedNOcrMaxWrongPixels, _binaryOcrAddHistoryManager, letters, matches);
            });
    }

    [RelayCommand]
    private async Task InspectAdditions()
    {
        var item = SelectedOcrSubtitleItem;
        var engine = SelectedOcrEngine;
        if (item == null || engine == null)
        {
            return;
        }

        if (engine.EngineType == OcrEngineType.nOcr)
        {
            await _windowService.ShowDialogAsync<NOcrCharacterHistoryWindow, NOcrCharacterHistoryViewModel>(Window!,
                vm => { vm.Initialize(_nOcrDb!, _nOcrAddHistoryManager); });
        }

        if (engine.EngineType == OcrEngineType.BinaryImageCompare)
        {
            var db = InitImageComparOcrDb();
            if (db == null)
            {
                return;
            }

            await _windowService.ShowDialogAsync<BinaryOcrCharacterHistoryWindow, BinaryOcrCharacterHistoryViewModel>(Window!,
                vm => { vm.Initialize(db, _binaryOcrAddHistoryManager); });
        }
    }

    [RelayCommand]
    private async Task ViewSelectedImage()
    {
        var item = SelectedOcrSubtitleItem;
        if (item == null)
        {
            return;
        }

        await _windowService.ShowDialogAsync<ShowImageWindow, ShowImageViewModel>(Window!, vm =>
        {
            vm.Initialize(Se.Language.Ocr.OcrImage, item.GetBitmapCropped(), item.Text);
            vm.Navigate = direction =>
            {
                var idx = OcrSubtitleItems.IndexOf(item) + direction;
                if (idx < 0 || idx >= OcrSubtitleItems.Count)
                {
                    return null;
                }

                item = OcrSubtitleItems[idx];
                SelectedOcrSubtitleItem = item;
                return new ShowImageItem(Se.Language.Ocr.OcrImage, item.GetBitmapCropped(), item.Text);
            };
        });
    }

    [RelayCommand]
    private async Task SaveImageAs()
    {
        var item = SelectedOcrSubtitleItem;
        if (item == null)
        {
            return;
        }

        var imageIndex = OcrSubtitleItems.IndexOf(item) + 1;
        var fileName = await _fileHelper.PickSaveSubtitleFile(Window!, ".png", $"image{imageIndex}", Se.Language.General.SaveImageAs);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        var bitmap = item.GetBitmap();
        bitmap.Save(fileName, PngBitmapEncoderOptions.Default);
    }

    [RelayCommand]
    private async Task CopyImageToClipboard()
    {
        var item = SelectedOcrSubtitleItem;
        if (item == null || Window == null || Window.Clipboard == null)
        {
            return;
        }

        await ClipboardHelper.CopyImageToClipboard(Window.Clipboard, item.GetBitmap());
    }

    [RelayCommand]
    private async Task PickOllamaModel()
    {
        var result = await _windowService.ShowDialogAsync<PickOllamaModelWindow, PickOllamaModelViewModel>(Window!,
            vm => { vm.Initialize(Se.Language.General.PickOllamaModel, OllamaModel, OllamaUrl, visionOnly: true); });

        if (result.OkPressed && result.SelectedModel != null)
        {
            OllamaModel = result.SelectedModel;
        }
    }

    partial void OnSelectedLlamaCppOcrModelChanged(LlamaCppModelDisplay? value)
    {
        if (value == null)
        {
            return;
        }

        Se.Settings.Ocr.LlamaCppOcrModel = LlamaCppServerManager.GetModelPath(value.Model.FileName);
    }

    partial void OnSelectedCrispEmbedBackendChanged(CrispEmbedBackend? value)
    {
        CrispEmbedModels.Clear();
        if (value == null)
        {
            SelectedCrispEmbedModel = null;
            return;
        }

        Se.Settings.Ocr.CrispEmbedBackend = value.Name;

        foreach (var model in value.Models)
        {
            CrispEmbedModels.Add(new CrispEmbedModelDisplay { Backend = value, Model = model });
        }

        SelectedCrispEmbedModel = CrispEmbedModels.FirstOrDefault(p => p.Model.Name == Se.Settings.Ocr.CrispEmbedModel)
                                  ?? CrispEmbedModels.FirstOrDefault(p => value.IsModelInstalled(p.Model))
                                  ?? CrispEmbedModels.FirstOrDefault();
    }

    partial void OnSelectedCrispEmbedModelChanged(CrispEmbedModelDisplay? value)
    {
        if (value == null)
        {
            return;
        }

        Se.Settings.Ocr.CrispEmbedModel = value.Model.Name;
    }

    [RelayCommand]
    private async Task DownloadCrispEmbed()
    {
        if (Window == null || SelectedCrispEmbedBackend is not { } backend || SelectedCrispEmbedModel is not { } model)
        {
            return;
        }

        if (backend.IsModelInstalled(model.Model))
        {
            var answer = await MessageBox.Show(
                Window,
                Se.Language.General.Download,
                string.Format(Se.Language.Translate.XIsAlreadyDownloadedReDownload, model.Model.Name),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        await EnsureCrispEmbedReady(forceModelDownload: true);
    }

    /// <summary>
    /// Re-downloads the CrispEmbed engine binaries, re-asking which hardware build to use. The
    /// CPU/Vulkan/CUDA choice is otherwise only offered on first install, which left anyone who
    /// picked CPU with no way back to a GPU build (issue #13400). Downloaded models are kept.
    /// </summary>
    [RelayCommand]
    private async Task ReDownloadCrispEmbedEngine()
    {
        if (Window == null)
        {
            return;
        }

        await CrispEmbedDownloadHelper.DownloadEngineAsync(
            Window, _windowService,
            onEngineDownloadClosed: () =>
            {
                RefreshEngineCombo?.Invoke();
            });
    }

    /// <summary>
    /// Makes sure the CrispEmbed engine binaries and the selected model are on disk, offering
    /// downloads for anything missing - the OCR-side analog of the CrispASR engine/model
    /// download flow in the speech-to-text window.
    /// </summary>
    private async Task<bool> EnsureCrispEmbedReady(bool forceModelDownload = false)
    {
        if (Window == null || SelectedCrispEmbedBackend is not { } backend || SelectedCrispEmbedModel is not { } model)
        {
            return false;
        }

        return await CrispEmbedDownloadHelper.EnsureReadyAsync(
            Window, _windowService, backend, model.Model, forceModelDownload,
            onEngineDownloadClosed: () =>
            {
                RefreshEngineCombo?.Invoke();
            },
            onModelDownloadClosed: () =>
            {
                RefreshCrispEmbedModelCombo?.Invoke();
            });
    }

    [RelayCommand]
    private async Task ShowOpenAiCompatibleSettings()
    {
        if (Window != null)
        {
            await _windowService.ShowDialogAsync<OpenAiCompatibleOcrSettingsWindow, OpenAiCompatibleOcrSettingsViewModel>(Window);
        }
    }

    [RelayCommand]
    private async Task ShowLlamaCppOcrSettings()
    {
        if (Window == null)
        {
            return;
        }

        // The dialog edits the persisted URL, so hand it the one typed into the toolbar box.
        Se.Settings.Ocr.LlamaCppUrl = LlamaCppUrl;
        var result = await _windowService.ShowDialogAsync<LlamaCppOcrSettingsWindow, LlamaCppOcrSettingsViewModel>(Window, vm => vm.Initialize(UpdateLlamaCppOcrEngineAsync));
        if (result.OkPressed)
        {
            LlamaCppUrl = Se.Settings.Ocr.LlamaCppUrl;
            UpdateLlamaCppModeVisibility();
        }

        RefreshLlamaCppOcrDots();
    }

    /// <summary>
    /// Stops the running llama-server (it holds the binary open and would keep serving a stale build),
    /// re-downloads the matching llama.cpp build, and refreshes the model list and status indicators.
    /// Wired to the download button in the llama.cpp OCR settings dialog - the only way to update an
    /// installed engine from the OCR window, since the model download button never re-fetches the engine.
    /// </summary>
    private async Task UpdateLlamaCppOcrEngineAsync()
    {
        if (Window == null)
        {
            return;
        }

        LlamaCppServerManager.StopServer();
        UpdateLlamaCppOcrServerButtonText();

        // No forced variant: the user picks CPU/Vulkan/CUDA, which is how to change the installed build.
        var model = SelectedLlamaCppOcrModel?.Model;
        var downloaded = await LlamaCppDownloadHelper.DownloadAsync(Window, _windowService, model, forceEngineDownload: true);
        if (downloaded != null)
        {
            var selectName = string.IsNullOrEmpty(downloaded) ? model?.FileName : downloaded;
            SelectedLlamaCppOcrModel = LlamaCppDownloadHelper.PopulateModels(LlamaCppOcrModels, LlamaCppServerManager.GetAllOcrModels(), selectName);
        }

        RefreshLlamaCppOcrDots();
        UpdateLlamaCppOcrServerButtonText();
    }

    // Local mode shows the model/download/server controls; remote mode only the server URL (#15854).
    private void UpdateLlamaCppModeVisibility()
    {
        IsLlamaCppLocalVisible = IsLlamaCppVisible && !Se.Settings.Ocr.LlamaCppUseRemoteServer;
        IsLlamaCppRemoteVisible = IsLlamaCppVisible && Se.Settings.Ocr.LlamaCppUseRemoteServer;
    }

    private void UpdateLlamaCppOcrServerButtonText()
    {
        LlamaCppOcrServerButtonText = LlamaCppServerManager.IsServerRunning ? Se.Language.General.StopServer : Se.Language.General.StartServer;
    }

    [RelayCommand]
    private async Task DownloadLlamaCppOcr()
    {
        if (Window == null)
        {
            return;
        }

        var model = SelectedLlamaCppOcrModel?.Model;
        var forceModelDownload = false;
        if (model != null && LlamaCppServerManager.IsModelInstalled(model))
        {
            var answer = await MessageBox.Show(
                Window,
                Se.Language.General.Download,
                string.Format(Se.Language.Translate.XIsAlreadyDownloadedReDownload, model.DisplayName),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            forceModelDownload = true;
        }

        var downloaded = await LlamaCppDownloadHelper.DownloadAsync(Window, _windowService, model, forceModelDownload: forceModelDownload);
        if (downloaded != null)
        {
            var selectName = string.IsNullOrEmpty(downloaded) ? model?.FileName : downloaded;
            RefreshLlamaCppOcrDots();
            SelectedLlamaCppOcrModel = LlamaCppDownloadHelper.PopulateModels(LlamaCppOcrModels, LlamaCppServerManager.GetAllOcrModels(), selectName);
        }
    }

    /// <summary>
    /// The install-status dots are one-off snapshots taken when a combo row is realised, so a
    /// download only shows up once the templates are rebuilt: the llama-server binary may have
    /// arrived with the model, which moves the engine dot too.
    /// </summary>
    private void RefreshLlamaCppOcrDots()
    {
        RefreshEngineCombo?.Invoke();
        RefreshLlamaCppOcrModelCombo?.Invoke();
    }

    [RelayCommand]
    private async Task ToggleLlamaCppOcrServer()
    {
        if (Window == null)
        {
            return;
        }

        if (LlamaCppServerManager.IsServerRunning)
        {
            LlamaCppServerManager.StopServer();
            UpdateLlamaCppOcrServerButtonText();
            return;
        }

        await EnsureLlamaCppOcrReady();
        UpdateLlamaCppOcrServerButtonText();
    }

    private async Task<bool> EnsureLlamaCppOcrReady()
    {
        if (Window == null)
        {
            return false;
        }

        var model = SelectedLlamaCppOcrModel?.Model;
        if (model == null)
        {
            return false;
        }

        var engineInstalled = LlamaCppServerManager.IsEngineInstalled();
        var modelInstalled = LlamaCppServerManager.IsModelInstalled(model);
        if (!engineInstalled || !modelInstalled)
        {
            string message;
            if (!engineInstalled && !modelInstalled)
            {
                message = Se.Language.Ocr.LlamaCppDownloadEngineAndModelPrompt;
            }
            else if (!engineInstalled)
            {
                message = Se.Language.General.LlamaCppDownloadEnginePrompt;
            }
            else
            {
                message = Se.Language.Ocr.LlamaCppDownloadModelPrompt;
            }

            var answer = await MessageBox.Show(
                Window,
                Se.Language.General.Download,
                message,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (answer != MessageBoxResult.Yes)
            {
                return false;
            }

            await LlamaCppDownloadHelper.DownloadAsync(Window, _windowService, model);
            RefreshLlamaCppOcrDots();
            if (!LlamaCppServerManager.IsEngineInstalled() || !LlamaCppServerManager.IsModelInstalled(model))
            {
                return false;
            }
        }

        SelectedLlamaCppOcrModel = LlamaCppDownloadHelper.PopulateModels(LlamaCppOcrModels, LlamaCppServerManager.GetAllOcrModels(), model.FileName);

        try
        {
            await LlamaCppServerManager.EnsureServerRunningAsync(model, _cancellationTokenSource.Token);
        }
        catch (Exception ex)
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Error,
                ex.Message,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return false;
        }

        UpdateLlamaCppOcrServerButtonText();
        return true;
    }

    [RelayCommand]
    private async Task ShowNOcrSettings()
    {
        InitNOcrDb();
        var result =
            await _windowService.ShowDialogAsync<NOcrSettingsWindow, NOcrSettingsViewModel>(Window!,
                vm => { vm.Initialize(_nOcrDb!); });

        if (result.ResetBackupPath is { } backupPath)
        {
            var fileName = _nOcrDb!.FileName;
            var ocr = Se.Language.Ocr;
            try
            {
                _nOcrDb = OcrInitializer.ResetNOcrDatabase(fileName, backupPath);
                _binaryOcrFallbackNOcrDb = null;
                _nOcrAddHistoryManager.Clear();
                IsInspectAdditionsVisible = false;
                var backup = Path.GetFileNameWithoutExtension(backupPath);
                NOcrDatabases.Add(backup);
                await MessageBox.Show(Window!, ocr.NOcrResetTitle,
                    string.Format(ocr.NOcrResetDoneXY, Path.GetFileNameWithoutExtension(fileName), backup),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Se.LogError(ex, $"Failed to reset nOCR database '{fileName}'");
                await MessageBox.Show(Window!, ocr.NOcrResetTitle, ex.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }

            return;
        }

        if (result.EditPressed)
        {
            await _windowService.ShowDialogAsync<NOcrDbEditWindow, NOcrDbEditViewModel>(Window!,
                vm => { vm.Initialize(_nOcrDb!); });

            return;
        }

        if (result.DeletePressed)
        {
            try
            {
                File.Delete(_nOcrDb!.FileName);
                NOcrDatabases.Remove(SelectedNOcrDatabase!);
                SelectedNOcrDatabase = NOcrDatabases.FirstOrDefault();

                if (SelectedNOcrDatabase == null)
                {
                    _nOcrDb = new NOcrDb(Path.Combine(Se.OcrFolder, "Default.nocr"));
                    _nOcrDb.Save();
                    NOcrDatabases.Add("Default");
                    SelectedNOcrDatabase = NOcrDatabases.FirstOrDefault();
                }
            }
            catch
            {
                await MessageBox.Show(
                    Window!,
                    Se.Language.General.ErrorDeletingFile,
                    string.Format(Se.Language.General.CouldNotDeleteFileX, _nOcrDb!.FileName),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }

            return;
        }

        if (result.NewPressed)
        {
            var newResult = await _windowService.ShowDialogAsync<NOcrDbNewWindow, NOcrDbNewViewModel>(Window!,
                vm => { vm.Initialize(Se.Language.Ocr.NewNOcrDatabase, string.Empty); });
            if (newResult.OkPressed)
            {
                if (!Directory.Exists(Se.OcrFolder))
                {
                    Directory.CreateDirectory(Se.OcrFolder);
                }

                var newFileName = Path.Combine(Se.OcrFolder, newResult.DatabaseName + ".nocr");
                if (File.Exists(newFileName))
                {
                    await MessageBox.Show(
                        Window!,
                        Se.Language.General.FileAlreadyExists,
                        string.Format(Se.Language.General.FileXAlreadyExists, newFileName),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return;
                }

                _nOcrDb = new NOcrDb(newFileName);
                _nOcrDb.Save();
                NOcrDatabases.Add(newResult.DatabaseName);
                var sortedList = NOcrDatabases.OrderBy(p => p).ToList();
                NOcrDatabases.Clear();
                NOcrDatabases.AddRange(sortedList);
                SelectedNOcrDatabase = newResult.DatabaseName;
            }

            return;
        }

        if (result.TrainPressed)
        {
            var trainResult = await _windowService.ShowDialogAsync<NOcrTrainWindow, NOcrTrainViewModel>(Window!, _ => { });
            if (trainResult.TrainedDatabaseName != null)
            {
                NOcrDatabases.Clear();
                foreach (var s in NOcrDb.GetDatabases(Se.OcrFolder).OrderBy(p => p))
                {
                    NOcrDatabases.Add(s);
                }

                SelectedNOcrDatabase = trainResult.TrainedDatabaseName;
            }

            return;
        }

        if (result.OptimizePressed)
        {
            await OptimizeNOcrDb();
            return;
        }

        if (result.RenamePressed)
        {
            var newResult = await _windowService.ShowDialogAsync<NOcrDbNewWindow, NOcrDbNewViewModel>(Window!,
                vm =>
                {
                    vm.Initialize(Se.Language.Ocr.RenameNOcrDatabase,
                        Path.GetFileNameWithoutExtension(_nOcrDb!.FileName));
                });
            if (newResult.OkPressed)
            {
                if (!Directory.Exists(Se.OcrFolder))
                {
                    Directory.CreateDirectory(Se.OcrFolder);
                }

                var newFileName = Path.Combine(Se.OcrFolder, newResult.DatabaseName + ".nocr");
                if (File.Exists(newFileName))
                {
                    await MessageBox.Show(
                        Window!,
                        Se.Language.General.FileAlreadyExists,
                        string.Format(Se.Language.General.FileXAlreadyExists, newFileName),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return;
                }

                File.Move(_nOcrDb!.FileName, newFileName);
                NOcrDatabases.Clear();
                foreach (var s in NOcrDb.GetDatabases(Se.OcrFolder).OrderBy(p => p))
                {
                    NOcrDatabases.Add(s);
                }

                SelectedNOcrDatabase = newResult.DatabaseName;
            }
        }
    }

    [RelayCommand]
    private async Task ShowBinaryOcrSettings()
    {
        var dbName = SelectedImageCompareDatabase;
        if (string.IsNullOrEmpty(dbName))
        {
            return;
        }

        var result =
            await _windowService.ShowDialogAsync<BinaryOcrSettingsWindow, BinaryOcrSettingsViewModel>(Window!,
                vm => { vm.Initialize(dbName); });

        if (result.EditPressed)
        {
            await _windowService.ShowDialogAsync<BinaryOcrDbEditWindow, BinaryOcrDbEditViewModel>(Window!,
                vm => { vm.Initialize(SelectedImageCompareDatabase!); });

            return;
        }

        if (result.DeletePressed)
        {
            try
            {
                var fileName = Path.Combine(Se.OcrFolder, dbName + BinaryOcrDb.Extension);
                File.Delete(fileName);

                ImageCompareDatabases.Clear();
                foreach (var db in BinaryOcrDb.GetDatabases(Se.OcrFolder))
                {
                    ImageCompareDatabases.Add(db);
                }
                SelectedImageCompareDatabase = ImageCompareDatabases.FirstOrDefault();
                if (SelectedImageCompareDatabase == null)
                {
                    var binaryOcrDb = new BinaryOcrDb(Path.Combine(Se.OcrFolder, "Latin" + BinaryOcrDb.Extension));
                    binaryOcrDb.Save();
                    ImageCompareDatabases.Add("Latin");
                    SelectedImageCompareDatabase = ImageCompareDatabases.FirstOrDefault();
                }
            }
            catch
            {
                await MessageBox.Show(
                    Window!,
                    Se.Language.General.ErrorDeletingFile,
                    string.Format(Se.Language.General.CouldNotDeleteFileX, Path.Combine(Se.OcrFolder, dbName + BinaryOcrDb.Extension)),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }

            return;
        }

        if (result.NewPressed)
        {
            var newResult = await _windowService.ShowDialogAsync<BinaryOcrDbNewWindow, BinaryOcrDbNewViewModel>(Window!,
                vm => { vm.Initialize(Se.Language.Ocr.NewBinaryImageCompareDatabase, string.Empty); });
            if (newResult.OkPressed)
            {
                if (!Directory.Exists(Se.OcrFolder))
                {
                    Directory.CreateDirectory(Se.OcrFolder);
                }

                var newFileName = Path.Combine(Se.OcrFolder, newResult.DatabaseName + BinaryOcrDb.Extension);
                if (File.Exists(newFileName))
                {
                    await MessageBox.Show(
                        Window!,
                        Se.Language.General.FileAlreadyExists,
                        string.Format(Se.Language.General.FileXAlreadyExists, newFileName),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return;
                }

                var binaryOcrDb = new BinaryOcrDb(newFileName);
                binaryOcrDb.Save();
                ImageCompareDatabases.Add(newResult.DatabaseName);
                var sortedList = ImageCompareDatabases.OrderBy(p => p).ToList();
                ImageCompareDatabases.Clear();
                ImageCompareDatabases.AddRange(sortedList);
                SelectedImageCompareDatabase = newResult.DatabaseName;
            }

            return;
        }

        if (result.RenamePressed)
        {
            var newResult = await _windowService.ShowDialogAsync<BinaryOcrDbNewWindow, BinaryOcrDbNewViewModel>(Window!,
            vm =>
            {
                vm.Initialize(Se.Language.Ocr.RenameBinaryImageCompareDatabase, result.BinaryOcrDatabaseName);
            });

            if (newResult.OkPressed)
            {
                var newFileName = Path.Combine(Se.OcrFolder, newResult.DatabaseName + BinaryOcrDb.Extension);
                if (File.Exists(newFileName))
                {
                    await MessageBox.Show(
                        Window!,
                        Se.Language.General.FileAlreadyExists,
                        string.Format(Se.Language.General.FileXAlreadyExists, newFileName),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return;
                }

                var oldFileName = Path.Combine(Se.OcrFolder, dbName + BinaryOcrDb.Extension);
                File.Move(oldFileName, newFileName);
                ImageCompareDatabases.Clear();
                foreach (var s in BinaryOcrDb.GetDatabases(Se.OcrFolder).OrderBy(p => p))
                {
                    ImageCompareDatabases.Add(s);
                }

                SelectedImageCompareDatabase = newResult.DatabaseName;
            }
        }
    }

    [RelayCommand]
    private async Task PickTesseractModel()
    {
        await TesseractModelDownload();
    }

    [RelayCommand]
    private void ToggleItalic() => ToggleFormatting("i");

    [RelayCommand]
    private void ToggleBold() => ToggleFormatting("b");

    private void ToggleFormatting(string tag)
    {
        var selected = SubtitleGrid.SelectedItems?.OfType<OcrSubtitleItem>().ToList();
        if (selected == null || selected.Count == 0)
        {
            return;
        }

        var apply = !selected[0].Text.Contains($"<{tag}>", StringComparison.OrdinalIgnoreCase);
        foreach (var item in selected)
        {
            var index = OcrSubtitleItems.IndexOf(item);
            var result = item.FixResult;
            if (result == null || result.GetText() != item.Text)
            {
                result = new OcrFixLineResult(index, item.Text);
            }

            // Changing Text may fire TextBoxTextChanged, so compute the formatted result first.
            var formatted = result.WithFormatting(index, tag, apply);
            item.Text = formatted.GetText();
            item.FixResult = formatted;
        }
    }

    [RelayCommand]
    private async Task PickFallbackDatabase()
    {
        if (Window == null)
        {
            return;
        }

        var et = SelectedOcrEngine?.EngineType;
        if (et != OcrEngineType.nOcr && et != OcrEngineType.BinaryImageCompare)
        {
            return;
        }

        string label;
        List<string> databases;
        string? selected;

        if (et == OcrEngineType.nOcr)
        {
            label = Se.Language.Ocr.NOcrBinaryOcrFallbackDatabase;
            databases = new List<string> { Se.Language.Ocr.NOcrBinaryOcrFallbackNone };
            databases.AddRange(BinaryOcrDb.GetDatabases(Se.OcrFolder).OrderBy(p => p));
            selected = string.IsNullOrEmpty(NOcrBinaryOcrFallbackDatabase)
                ? Se.Language.Ocr.NOcrBinaryOcrFallbackNone
                : NOcrBinaryOcrFallbackDatabase;
        }
        else
        {
            label = Se.Language.Ocr.BinaryOcrNOcrFallbackDatabase;
            databases = new List<string> { Se.Language.Ocr.NOcrBinaryOcrFallbackNone };
            databases.AddRange(NOcrDb.GetDatabases(Se.OcrFolder).OrderBy(p => p));
            selected = string.IsNullOrEmpty(BinaryOcrNOcrFallbackDatabase)
                ? Se.Language.Ocr.NOcrBinaryOcrFallbackNone
                : BinaryOcrNOcrFallbackDatabase;
        }

        var result = await _windowService.ShowDialogAsync<OcrFallbackDatabaseWindow, OcrFallbackDatabaseViewModel>(
            Window,
            vm => vm.Initialize(label, databases, selected));

        if (result.OkPressed)
        {
            var picked = result.SelectedDatabase;
            var value = string.IsNullOrEmpty(picked) || picked == Se.Language.Ocr.NOcrBinaryOcrFallbackNone
                ? string.Empty
                : picked;

            if (et == OcrEngineType.nOcr)
            {
                NOcrBinaryOcrFallbackDatabase = value;
            }
            else
            {
                BinaryOcrNOcrFallbackDatabase = value;
            }
        }

        // ToggleButton's TwoWay IsChecked binding flips HasFallbackDatabase on click; recompute
        // unconditionally so the checked state always reflects the underlying setting.
        UpdateHasFallbackDatabase();
    }

    private void UpdateHasFallbackDatabase()
    {
        var et = SelectedOcrEngine?.EngineType;
        if (et == OcrEngineType.nOcr)
        {
            HasFallbackDatabase = !string.IsNullOrEmpty(NOcrBinaryOcrFallbackDatabase);
        }
        else if (et == OcrEngineType.BinaryImageCompare)
        {
            HasFallbackDatabase = !string.IsNullOrEmpty(BinaryOcrNOcrFallbackDatabase);
        }
        else
        {
            HasFallbackDatabase = false;
        }
    }

    partial void OnNOcrBinaryOcrFallbackDatabaseChanged(string value)
    {
        UpdateHasFallbackDatabase();
    }

    partial void OnBinaryOcrNOcrFallbackDatabaseChanged(string value)
    {
        UpdateHasFallbackDatabase();
    }

    [RelayCommand]
    private async Task ShowPreProcessing()
    {
        if (Window == null)
        {
            UpdateImagePreProcessingStatus();
            return;
        }

        var selectedItem = SelectedOcrSubtitleItem;
        if (selectedItem == null)
        {
            UpdateImagePreProcessingStatus();
            return;
        }

        var result = await _windowService
            .ShowDialogAsync<PreProcessingWindow, PreProcessingViewModel>(Window, vm => { vm.Initialize(_preProcessingSettings ?? LoadPreProcessingSettings(), selectedItem.GetSkBitmapClean()); });

        if (result.OkPressed)
        {
            _preProcessingSettings = result.PreProcessingSettings;
            SavePreProcessingSettings(_preProcessingSettings);
            foreach (var item in _allOcrSubtitleItems) // not OcrSubtitleItems - it may be filtered to forced-only
            {
                item.PreProcessingSettings = _preProcessingSettings;
            }

            var tempIdx = OcrSubtitleItems.IndexOf(selectedItem);
            var temp = OcrSubtitleItems.ToList();
            OcrSubtitleItems.Clear();
            OcrSubtitleItems.AddRange(temp);
            SelectAndScrollToRow(tempIdx);
        }

        UpdateImagePreProcessingStatus();
    }

    private static PreProcessingSettings LoadPreProcessingSettings()
    {
        var ocr = Se.Settings.Ocr;
        return new PreProcessingSettings
        {
            CropTransparentColors = ocr.PreProcessingCropTransparentColors,
            InverseColors = ocr.PreProcessingInverseColors,
            Binarize = ocr.PreProcessingBinarize,
            RemoveBorders = ocr.PreProcessingRemoveBorders,
            BorderSize = ocr.PreProcessingBorderSize,
            ToOneColor = ocr.PreProcessingToOneColor,
            OneColorDarknessThreshold = ocr.PreProcessingOneColorDarknessThreshold,
        };
    }

    private static void SavePreProcessingSettings(PreProcessingSettings settings)
    {
        var ocr = Se.Settings.Ocr;
        ocr.PreProcessingCropTransparentColors = settings.CropTransparentColors;
        ocr.PreProcessingInverseColors = settings.InverseColors;
        ocr.PreProcessingBinarize = settings.Binarize;
        ocr.PreProcessingRemoveBorders = settings.RemoveBorders;
        ocr.PreProcessingBorderSize = settings.BorderSize;
        ocr.PreProcessingToOneColor = settings.ToOneColor;
        ocr.PreProcessingOneColorDarknessThreshold = settings.OneColorDarknessThreshold;
        Se.SaveSettings();
    }

    private void UpdateImagePreProcessingStatus()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_preProcessingSettings == null)
            {
                HasPreProcessingSettings = false;
                return;
            }

            HasPreProcessingSettings = _preProcessingSettings.IsActive;
        });
    }

    [RelayCommand]
    private async Task PickVobSubColors()
    {
        if (Window == null || _ocrSubtitle is not OcrSubtitleVobSub vobSub)
        {
            return;
        }

        var previewSubPicture = vobSub.GetSubPicture(SelectedOcrSubtitleItem?.SourceIndex ?? 0);

        var result = await _windowService.ShowDialogAsync<VobSubColorChooser.VobSubColorChooserWindow, VobSubColorChooser.VobSubColorChooserViewModel>(
            Window,
            vm => vm.Initialize(previewSubPicture, vobSub.GetPalette(), vobSub.Background, vobSub.Pattern, vobSub.Emphasis1, vobSub.Emphasis2));

        if (!result.OkPressed)
        {
            return;
        }

        vobSub.Background = result.Background;
        vobSub.Pattern = result.Pattern;
        vobSub.Emphasis1 = result.Emphasis1;
        vobSub.Emphasis2 = result.Emphasis2;
        vobSub.UseCustomColors = !AreDefaultVobSubColors(vobSub);

        HasCustomVobSubColors = vobSub.UseCustomColors;
        SaveVobSubColors();
        RefreshOcrSubtitleItemBitmaps();
    }

    private static bool AreDefaultVobSubColors(OcrSubtitleVobSub vobSub)
    {
        return vobSub.Background == SkiaSharp.SKColors.Transparent
               && vobSub.Pattern == SkiaSharp.SKColors.Black
               && vobSub.Emphasis1 == SkiaSharp.SKColors.White
               && vobSub.Emphasis2 == SkiaSharp.SKColors.Black;
    }

    private void RefreshOcrSubtitleItemBitmaps()
    {
        var selectedIndex = SelectedOcrSubtitleItem != null
            ? OcrSubtitleItems.IndexOf(SelectedOcrSubtitleItem)
            : -1;

        foreach (var item in _allOcrSubtitleItems) // not OcrSubtitleItems - it may be filtered to forced-only
        {
            item.InvalidateBitmap();
        }

        var temp = OcrSubtitleItems.ToList();
        OcrSubtitleItems.Clear();
        OcrSubtitleItems.AddRange(temp);

        if (selectedIndex >= 0)
        {
            SelectAndScrollToRow(selectedIndex);
        }
    }

    private void ApplyStoredVobSubColors()
    {
        if (_ocrSubtitle is not OcrSubtitleVobSub vobSub)
        {
            return;
        }

        var ocr = Se.Settings.Ocr;
        if (!ocr.VobSubUseCustomColors)
        {
            HasCustomVobSubColors = false;
            return;
        }

        try
        {
            vobSub.Background = ocr.VobSubColorBackground.FromHex();
            vobSub.Pattern = ocr.VobSubColorPattern.FromHex();
            vobSub.Emphasis1 = ocr.VobSubColorEmphasis1.FromHex();
            vobSub.Emphasis2 = ocr.VobSubColorEmphasis2.FromHex();
            vobSub.UseCustomColors = !AreDefaultVobSubColors(vobSub);
            HasCustomVobSubColors = vobSub.UseCustomColors;
        }
        catch
        {
            HasCustomVobSubColors = false;
        }
    }

    private void SaveVobSubColors()
    {
        if (_ocrSubtitle is not OcrSubtitleVobSub vobSub)
        {
            return;
        }

        var ocr = Se.Settings.Ocr;
        ocr.VobSubUseCustomColors = vobSub.UseCustomColors;
        ocr.VobSubColorBackground = vobSub.Background.ToHex();
        ocr.VobSubColorPattern = vobSub.Pattern.ToHex();
        ocr.VobSubColorEmphasis1 = vobSub.Emphasis1.ToHex();
        ocr.VobSubColorEmphasis2 = vobSub.Emphasis2.ToHex();
        Se.SaveSettings();
    }

    [RelayCommand]
    private void Ok()
    {
        if (IsOcrRunning)
        {
            return; // Enter/Alt+O mid-run closed the window with a partial result while OCR kept running (#15500)
        }

        // A just-finished OCR run may still have line texts in the coalesced UI queue.
        OcrUiUpdates.Flush();

        OkPressed = true;

        OcredSubtitle.Clear();
        var lineSourceIndices = new Dictionary<Guid, int>();
        var number = 1;
        for (var i = 0; i < OcrSubtitleItems.Count; i++)
        {
            var item = OcrSubtitleItems[i];
            foreach (var groupText in OcrAssaAlignment.SplitTextByAlignmentGroups(item.Text))
            {
                var line = new SubtitleLineViewModel
                {
                    Number = number++,
                    Text = groupText,
                    StartTime = item.StartTime,
                    EndTime = item.EndTime,
                    // The image's own forced flag (PGS/VobSub/BDN), so the main window's Forced
                    // column and "Forced lines only..." export work right after OCR (#17294).
                    Forced = item.IsForced,
                };
                OcredSubtitle.Add(line);
                lineSourceIndices[line.Id] = item.SourceIndex;
            }
        }

        // Remember the image source and which image each line came from, so spell check and the
        // main window's OCR image column can show the original images (#11719, #17066).
        if (_ocrSubtitle != null)
        {
            _ocrImageSourceHolder.Set(_ocrSubtitle, _sourceFileName, lineSourceIndices);
        }
        else
        {
            _ocrImageSourceHolder.Clear();
        }

        Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        _cancellationTokenSource.Cancel();
        Close();
    }

    [RelayCommand]
    private async Task DeleteSelectedLines()
    {
        if (IsOcrRunning)
        {
            return; // the OCR loops hold indices into OcrSubtitleItems - deleting mid-run shifts them
        }

        var selectedItems = SubtitleGrid.SelectedItems;
        if (selectedItems == null || selectedItems.Count == 0)
        {
            return;
        }

        if (Se.Settings.General.PromptBeforeDelete && Window != null)
        {
            var selectedLines = selectedItems.OfType<OcrSubtitleItem>().ToList();
            var message = selectedLines.Count == 1
                ? string.Format(Se.Language.General.DeleteLineXPrompt, selectedLines[0].Number)
                : string.Format(Se.Language.General.DeleteXLinesPrompt, selectedLines.Count);
            var answer = await MessageBox.Show(
                Window,
                Se.Language.General.Delete,
                message,
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);

            // OCR may have been started, or the selection changed, while the prompt was up
            selectedItems = SubtitleGrid.SelectedItems;
            if (answer != MessageBoxResult.Yes || IsOcrRunning || selectedItems == null || selectedItems.Count == 0)
            {
                return;
            }
        }

        // Row -> index once: a Contains here plus a Remove per row below searched the whole
        // collection for every selected row, which froze a select-all delete on a long OCR job.
        var rowIndexes = new Dictionary<OcrSubtitleItem, int>(OcrSubtitleItems.Count);
        for (var i = 0; i < OcrSubtitleItems.Count; i++)
        {
            rowIndexes.TryAdd(OcrSubtitleItems[i], i);
        }

        var itemsToRemove = selectedItems
            .OfType<OcrSubtitleItem>()
            .Where(item => rowIndexes.ContainsKey(item))
            .Distinct()
            .ToList();
        if (itemsToRemove.Count == 0)
        {
            return;
        }

        // Removing the focused row's container drops keyboard focus to null synchronously,
        // so decide whether the grid should get it back before anything is removed.
        var gridHadFocus = IsSubtitleGridFocusedOrFocusDropped();
        var survivor = PickRowToSelectAfterRemoval(itemsToRemove);

        // Hand the selection to the survivor before the rows go (#14708). Removing the selected
        // rows first emptied the selection, which the TwoWay SelectedItem binding wrote back as
        // null - the row highlight vanished and the grid scrolled to wherever its own fallback
        // landed. With the survivor already the single selected row, the selection never empties.
        if (survivor != null)
        {
            SubtitleGrid.SelectedItem = survivor;
        }

        var removedIndexes = itemsToRemove.Select(item => rowIndexes[item]).OrderBy(index => index).ToList();

        // Bottom up, so the indexes of the rows still to go stay valid.
        for (var i = removedIndexes.Count - 1; i >= 0; i--)
        {
            OcrSubtitleItems.RemoveAt(removedIndexes[i]);
        }

        var removed = new HashSet<OcrSubtitleItem>(itemsToRemove);
        _allOcrSubtitleItems.RemoveAll(removed.Contains);

        Renumber();

        var remaining = new HashSet<OcrSubtitleItem>(_allOcrSubtitleItems);
        var toRemove = new List<UnknownWordItem>();
        foreach (var unknownWord in UnknownWords)
        {
            if (!remaining.Contains(unknownWord.Item)) // OcrSubtitleItems may be filtered to forced-only
            {
                toRemove.Add(unknownWord);
            }
        }

        foreach (var item in toRemove)
        {
            UnknownWords.Remove(item);
        }

        RemapFixAndGuessLineIndexes(removedIndexes);

        if (survivor != null)
        {
            SelectedOcrSubtitleItem = survivor;
            SubtitleGrid.SelectedItem = survivor;
            SelectAndScrollToRow(OcrSubtitleItems.IndexOf(survivor));
        }
        else
        {
            SelectedOcrSubtitleItem = null;
            SubtitleGrid.SelectedItem = null;
        }

        if (gridHadFocus)
        {
            Dispatcher.UIThread.Post(() => TableViewExtras.FocusRow(SubtitleGrid), DispatcherPriority.Background);
        }
    }

    /// <summary>
    /// "All fixes" and "All guesses" store the row index the fix was made on, which goes stale
    /// when rows above it are deleted - the list said #68 for what had become line 50, and
    /// clicking it jumped to the wrong row. Drops entries of deleted rows and shifts the rest up.
    /// New items replace the old ones, as the list shows a ToString() snapshot of each.
    /// </summary>
    private void RemapFixAndGuessLineIndexes(List<int> removedIndexesSorted)
    {
        int? NewIndex(int lineIndex)
        {
            var pos = removedIndexesSorted.BinarySearch(lineIndex);
            if (pos >= 0)
            {
                return null; // the row itself was deleted
            }

            return lineIndex - ~pos; // ~pos = number of deleted rows above
        }

        var fixes = new ObservableCollection<ReplacementUsedItem>();
        foreach (var fix in AllFixes)
        {
            if (NewIndex(fix.LineIndex) is { } newIndex)
            {
                fixes.Add(newIndex == fix.LineIndex ? fix : new ReplacementUsedItem(fix.From, fix.To, newIndex));
            }
        }

        var guesses = new ObservableCollection<GuessUsedItem>();
        foreach (var guess in AllGuesses)
        {
            if (NewIndex(guess.LineIndex) is { } newIndex)
            {
                guesses.Add(newIndex == guess.LineIndex ? guess : new GuessUsedItem(guess.From, guess.To, newIndex));
            }
        }

        AllFixes = fixes;
        AllGuesses = guesses;
    }

    /// <summary>
    /// The row that becomes current once <paramref name="rowsToRemove"/> are gone: the first
    /// surviving row below the first removed one (the line that visually takes its place),
    /// else the last surviving row above it. Null when nothing is left to select.
    /// </summary>
    private OcrSubtitleItem? PickRowToSelectAfterRemoval(IReadOnlyCollection<OcrSubtitleItem> rowsToRemove)
    {
        var removeSet = new HashSet<OcrSubtitleItem>(rowsToRemove);

        var firstIndex = -1;
        for (var i = 0; i < OcrSubtitleItems.Count; i++)
        {
            if (removeSet.Contains(OcrSubtitleItems[i]))
            {
                firstIndex = i;
                break;
            }
        }

        if (firstIndex < 0)
        {
            return null;
        }

        for (var i = firstIndex + 1; i < OcrSubtitleItems.Count; i++)
        {
            if (!removeSet.Contains(OcrSubtitleItems[i]))
            {
                return OcrSubtitleItems[i];
            }
        }

        for (var i = firstIndex - 1; i >= 0; i--)
        {
            if (!removeSet.Contains(OcrSubtitleItems[i]))
            {
                return OcrSubtitleItems[i];
            }
        }

        return null;
    }

    /// <summary>
    /// True when keyboard focus is on the subtitle grid (or one of its rows), or on nothing
    /// in particular (the window root), which is where focus lands after a row removal.
    /// </summary>
    private bool IsSubtitleGridFocusedOrFocusDropped()
    {
        var focused = Window?.FocusManager?.GetFocusedElement();
        if (focused == null || ReferenceEquals(focused, Window))
        {
            return true;
        }

        return SubtitleGrid.IsFocused || SubtitleGrid.IsKeyboardFocusWithin;
    }

    private void Renumber()
    {
        // Renumber against the full list so numbers stay stable when the
        // forced-only filter is active (filtered rows keep their track position).
        for (var i = 0; i < _allOcrSubtitleItems.Count; i++)
        {
            _allOcrSubtitleItems[i].Number = i + 1;
        }
    }

    [RelayCommand]
    private async Task StartOcrSelectedLines()
    {
        var selectedItems = SubtitleGrid.SelectedItems;
        if (selectedItems == null || selectedItems.Count == 0)
        {
            return;
        }

        var selectedIndices = new List<int>();
        foreach (var selectedItem in selectedItems)
        {
            if (selectedItem is OcrSubtitleItem item)
            {
                var index = OcrSubtitleItems.IndexOf(item);
                if (index >= 0 && !selectedIndices.Contains(index))
                {
                    selectedIndices.Add(index);
                }
            }
        }

        await StartOcr(selectedIndices);
    }

    [RelayCommand]
    private async Task StartOcr(List<int>? selectedIndices)
    {
        if (IsOcrRunning || Window == null)
        {
            return;
        }

        if (!(SelectedOcrEngine is { } ocrEngine))
        {
            return;
        }

        if (ocrEngine.EngineType == OcrEngineType.Tesseract)
        {
            var tesseractOk = await CheckAndDownloadTesseract();
            if (!tesseractOk)
            {
                return;
            }

            if (SelectedTesseractDictionaryItem == null)
            {
                var tesseractModelOk = await TesseractModelDownload();
                if (!tesseractModelOk)
                {
                    return;
                }
            }
        }

        if (ocrEngine.EngineType == OcrEngineType.OpenAiCompatible)
        {
            var settings = Se.Settings.Ocr.OpenAiCompatible;
            if (!LlamaCppOcr.IsValidEndpoint(settings.Url, settings.Model))
            {
                var result = await _windowService.ShowDialogAsync<OpenAiCompatibleOcrSettingsWindow, OpenAiCompatibleOcrSettingsViewModel>(Window);
                if (!result.OkPressed)
                {
                    return;
                }
            }
        }

        if (ocrEngine.EngineType == OcrEngineType.LlamaCpp && Se.Settings.Ocr.LlamaCppUseRemoteServer && string.IsNullOrWhiteSpace(LlamaCppUrl))
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Error,
                string.Format(Se.Language.General.XRequiresAValidUrl, Se.Language.Ocr.LlamaCppOcr),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        if (ocrEngine.EngineType is OcrEngineType.nOcr or OcrEngineType.BinaryImageCompare)
        {
            var language = GetAbbreviationLanguage(SelectedDictionary, _sourceLanguageIso?.TwoLetterCode);
            _ocrAbbreviations = ItalicTextMerger.LoadAbbreviations(Se.DictionariesFolder, language);
        }

        if (SelectedDictionary != null && DoFixOcrErrors && SelectedDictionary.Name != GetDictionaryNameNone())
        {
            var threeLetterCode = SelectedDictionary.GetThreeLetterCode();
            // Paragraphs share the OCR items' text as it is produced: this snapshot is taken
            // before the run, when every text is still empty, and the fix engine keeps it for
            // the whole run - so SkipAddLineEnding ("don't add a full stop when the next line
            // continues in lowercase") always saw an empty next line and never fired.
            _fixEngineSubtitle = new Subtitle();
            foreach (var ocrItem in OcrSubtitleItems)
            {
                _fixEngineSubtitle.Paragraphs.Add(new Paragraph(new TimeCode(ocrItem.StartTime), new TimeCode(ocrItem.EndTime), ocrItem.Text));
            }

            _ocrFixEngine.Initialize(_fixEngineSubtitle, threeLetterCode, SelectedDictionary);

            // nOCR and binary image compare write "*" for a glyph they could not match, and can
            // fit a slanted "l"/"i"/"I" to "/" or an apostrophe to "#"; text engines never do,
            // so their "/" and "#" are real (#16031: "PILOTEN / OMGEKOMEN" became "PILOTEN I OMGEKOMEN").
            var isImageMatcher = ocrEngine.EngineType is OcrEngineType.nOcr or OcrEngineType.BinaryImageCompare;
            _ocrFixEngine.FillUnknownCharacters = isImageMatcher;
            _ocrFixEngine.FixImageMatcherMisreads = isImageMatcher;
        }
        else
        {
            _ocrFixEngine.Unload();
        }

        SaveSettings();
        _cancellationTokenSource = new CancellationTokenSource();
        IsOcrRunning = true;
        UnknownWords.Clear();

        var startFromIndex = SelectedOcrSubtitleItem == null ? 0 : OcrSubtitleItems.IndexOf(SelectedOcrSubtitleItem);
        if (selectedIndices == null)
        {
            selectedIndices = new List<int>();
            for (var i = startFromIndex; i < OcrSubtitleItems.Count; i++)
            {
                selectedIndices.Add(i);
            }
        }

        ProgressText = Se.Language.Ocr.RunningOcrDotDotDot;
        ProgressValue = 0d;

        if (ocrEngine.EngineType == OcrEngineType.nOcr)
        {
            RunNOcr(selectedIndices, _cancellationTokenSource.Token);
        }
        else if (ocrEngine.EngineType == OcrEngineType.BinaryImageCompare)
        {
            RunBinaryImageCompareOcr(selectedIndices, _cancellationTokenSource.Token);
        }
        else if (ocrEngine.EngineType == OcrEngineType.Tesseract)
        {
            RunTesseractOcr(selectedIndices, _cancellationTokenSource.Token);
        }
        else if (ocrEngine.EngineType == OcrEngineType.PaddleOcrStandalone)
        {
            if (Configuration.IsRunningOnWindows && !File.Exists(Path.Combine(Se.PaddleOcrFolder, "paddleocr.exe")))
            {
                var gpuHint = await GpuBuildHint.GetAsync(GpuBuild.Cpu, GpuBuild.Cuda11, GpuBuild.Cuda12);
                var answer = await MessageBox.Show(
                    Window!,
                    string.Format(Se.Language.General.DownloadXQuestion, "Paddle OCR"),
                    Environment.NewLine + string.Format(Se.Language.General.XRequiresDownloadingYUseZ, "Paddle OCR", "Paddle OCR", "Paddle OCR"),
                    gpuHint,
                    MessageBoxButtons.Cancel,
                    MessageBoxIcon.Question,
                    "CPU",
                    "GPU CUDA 11",
                    "GPU CUDA 12");

                if (answer == MessageBoxResult.Cancel)
                {
                    PauseOcr();
                    return;
                }

                var result = await _windowService.ShowDialogAsync<DownloadPaddleOcrWindow, DownloadPaddleOcrViewModel>(Window!,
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
                    PauseOcr();
                    return;
                }
            }
            else if (Configuration.IsRunningOnLinux && !File.Exists(Path.Combine(Se.PaddleOcrFolder, "paddleocr.bin")))
            {
                var gpuHint = await GpuBuildHint.GetAsync(GpuBuild.Cpu, GpuBuild.Cuda11, GpuBuild.Cuda12);
                var answer = await MessageBox.Show(
                    Window!,
                    string.Format(Se.Language.General.DownloadXQuestion, "Paddle OCR"),
                    Environment.NewLine + string.Format(Se.Language.General.XRequiresDownloadingYUseZ, "Paddle OCR", "Paddle OCR", "Paddle OCR"),
                    gpuHint,
                    MessageBoxButtons.Cancel,
                    MessageBoxIcon.Question,
                    "CPU",
                    "GPU CUDA 11",
                    "GPU CUDA 12");

                if (answer == MessageBoxResult.Cancel)
                {
                    PauseOcr();
                    return;
                }

                var result = await _windowService.ShowDialogAsync<DownloadPaddleOcrWindow, DownloadPaddleOcrViewModel>(Window!,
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
                    PauseOcr();
                    return;
                }
            }

            var modelsDirectory = Se.PaddleOcrModelsFolder;
            if (!Directory.Exists(modelsDirectory))
            {
                var result = await _windowService.ShowDialogAsync<DownloadPaddleOcrWindow, DownloadPaddleOcrViewModel>(Window!,
                    vm => { vm.Initialize(PaddleOcrDownloadType.Models); });

                if (!result.OkPressed)
                {
                    PauseOcr();
                    return;
                }
            }

            RunPaddleOcr(selectedIndices, ocrEngine.EngineType, _cancellationTokenSource.Token);
        }
        else if (ocrEngine.EngineType == OcrEngineType.PaddleOcrPython)
        {
            var modelsDirectory = Se.PaddleOcrModelsFolder;
            if (!Directory.Exists(modelsDirectory))
            {
                var result = await _windowService.ShowDialogAsync<DownloadPaddleOcrWindow, DownloadPaddleOcrViewModel>(Window!,
                    vm => { vm.Initialize(PaddleOcrDownloadType.Models); });

                if (!result.OkPressed)
                {
                    PauseOcr();
                    return;
                }
            }

            RunPaddleOcr(selectedIndices, ocrEngine.EngineType, _cancellationTokenSource.Token);
        }
        else if (ocrEngine.EngineType == OcrEngineType.Ollama)
        {
            RunOllamaOcr(selectedIndices, _cancellationTokenSource.Token);
        }
        else if (ocrEngine.EngineType is OcrEngineType.LlamaCpp or OcrEngineType.OpenAiCompatible)
        {
            RunChatOcr(selectedIndices, _cancellationTokenSource.Token,
                ocrEngine.EngineType == OcrEngineType.OpenAiCompatible ? Se.Settings.Ocr.OpenAiCompatible : null);
        }
        else if (ocrEngine.EngineType == OcrEngineType.CrispEmbed)
        {
            var ready = await EnsureCrispEmbedReady();
            if (!ready)
            {
                PauseOcr();
                return;
            }

            RunCrispEmbedOcr(selectedIndices, _cancellationTokenSource.Token);
        }
        else if (ocrEngine.EngineType == OcrEngineType.Mistral)
        {
            if (string.IsNullOrEmpty(MistralApiKey))
            {
                await MessageBox.Show(
                    Window!,
                    Se.Language.Ocr.MistralApiKeyMissing,
                    Se.Language.Ocr.MistralApiKeyMessage,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                IsOcrRunning = false;
                return;
            }

            RunMistralOcr(selectedIndices, _cancellationTokenSource.Token);
        }
        else if (ocrEngine.EngineType == OcrEngineType.GoogleVision)
        {
            RunGoogleVisionOcr(selectedIndices, _cancellationTokenSource.Token);
        }
        else if (ocrEngine.EngineType == OcrEngineType.AppleVision)
        {
            RunAppleVisionOcr(selectedIndices, _cancellationTokenSource.Token);
        }
        else if (ocrEngine.EngineType == OcrEngineType.GoogleLens)
        {
            if (Configuration.IsRunningOnWindows && !File.Exists(Path.Combine(Se.GoogleLensOcrFolder, GoogleLensOcr.ExeFileName)))
            {
                var answer = await MessageBox.Show(
                    Window!,
                    string.Format(Se.Language.General.DownloadXQuestion, "Google Lens OCR"),
                    Environment.NewLine + string.Format(Se.Language.General.XRequiresDownloadingYUseZ, "Google Lens OCR", "Google Lens OCR standalone", "Google Lens OCR"),
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);

                if (answer != MessageBoxResult.Yes)
                {
                    PauseOcr();
                    return;
                }

                var result = await _windowService.ShowDialogAsync<DownloadGoogleLensOcrWindow, DownloadGoogleLensOcrViewModel>(Window);
                if (!result.OkPressed)
                {
                    PauseOcr();
                    return;
                }
            }

            RunGoogleLensOcr(selectedIndices, _cancellationTokenSource.Token);
        }
        else if (ocrEngine.EngineType == OcrEngineType.GoogleLensSharp)
        {
            RunGoogleLensOcrSharp(selectedIndices, _cancellationTokenSource.Token);
        }
    }

    private readonly Lock BatchLock = new Lock();

    private void RunPaddleOcr(List<int> selectedIndices, OcrEngineType engineType, CancellationToken cancellationToken)
    {
        var numberOfImages = selectedIndices.Count;
        var selectedLineOrdinals = selectedIndices
            .Select((lineIndex, ordinal) => new { lineIndex, ordinal })
            .ToDictionary(p => p.lineIndex, p => p.ordinal + 1);
        var maxShownProgress = 0;
        var ocrEngine = new PaddleOcr();
        var language = SelectedPaddleOcrLanguage?.Code ?? "en";
        var mode = Se.Settings.Ocr.PaddleOcrMode;
        Se.Settings.Ocr.PaddleOcrLastLanguage = language;

        var batchImages = new List<PaddleOcrBatchInput>(numberOfImages);
        var count = 0;
        ProgressText = string.Format(Se.Language.Ocr.InitializingX, "Paddle OCR");
        foreach (var i in selectedIndices)
        {
            count++;
            var ocrItem = OcrSubtitleItems[i];
            batchImages.Add(new PaddleOcrBatchInput
            {
                Bitmap = ocrItem.GetSkBitmap(),
                Index = i,
                Text = $"{count} / {numberOfImages}: {ocrItem.StartTime} - {ocrItem.EndTime}"
            });

            if (cancellationToken.IsCancellationRequested)
            {
                IsOcrRunning = false;
                return;
            }
        }

        var uiStopwatch = System.Diagnostics.Stopwatch.StartNew();
        var ocrProgress = new Progress<PaddleOcrBatchProgress>(p =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            lock (BatchLock)
            {
                var number = p.Index;
                if (!selectedLineOrdinals.TryGetValue(number, out var currentItemNumber))
                {
                    return;
                }

                maxShownProgress = Math.Max(maxShownProgress, currentItemNumber);
                UpdateOcrProgress(maxShownProgress, numberOfImages);

                var item = p.Item;
                if (item == null)
                {
                    item = OcrSubtitleItems[p.Index];
                }

                item.Text = p.Text;
                var fixStart = uiStopwatch.Elapsed;
                OcrFixLineAndSetText(number, item);
                Se.WriteToolsLog(
                    $"Paddle OCR UI line {currentItemNumber} (index {number}) shown at {uiStopwatch.Elapsed.TotalSeconds:F1}s, fix took {(uiStopwatch.Elapsed - fixStart).TotalMilliseconds:F0} ms");
            }
        });

        _ = Task.Run(async () =>
        {
            try
            {
                await ocrEngine.OcrBatch(engineType, batchImages, language, mode, ocrProgress, cancellationToken);

                if (!string.IsNullOrEmpty(ocrEngine.Error) && !cancellationToken.IsCancellationRequested)
                {
                    ShowPaddleOcrError(engineType, ocrEngine.Error);
                }
            }
            catch (Exception exception)
            {
                Se.LogError(exception, "Error running Paddle OCR");
            }
            finally
            {
                IsOcrRunning = false;
            }
        });
    }

    private void ShowPaddleOcrError(OcrEngineType engineType, string error)
    {
        var message = error;

        // The "paddleocr" pip package needs the "paddlepaddle" backend installed separately.
        if (engineType == OcrEngineType.PaddleOcrPython &&
            error.Contains("No module named 'paddle'", StringComparison.OrdinalIgnoreCase))
        {
            message = "Paddle OCR Python is missing the \"paddlepaddle\" backend." + Environment.NewLine +
                      Environment.NewLine +
                      "Install it into the SAME Python that has \"paddleocr\":" + Environment.NewLine +
                      "    python -m pip install --upgrade paddlepaddle" + Environment.NewLine +
                      Environment.NewLine +
                      "Note: paddlepaddle may not have a wheel for the very latest Python yet" + Environment.NewLine +
                      "(e.g. 3.14) - if the install fails, use a Python 3.11/3.12/3.13 environment." + Environment.NewLine +
                      "For a CUDA GPU build, see https://www.paddlepaddle.org.cn/en/install" + Environment.NewLine +
                      Environment.NewLine +
                      "Details:" + Environment.NewLine +
                      error;
        }
        else if (engineType == OcrEngineType.PaddleOcrPython &&
                 error.Contains("PP-OCRv6", StringComparison.Ordinal) &&
                 error.Contains("is not registered on", StringComparison.OrdinalIgnoreCase))
        {
            // The downloaded models are PP-OCRv6 (PaddleOCR 3.7). PaddleX looks the model name
            // up in a registry, so an older pip "paddleocr" fails with "`PP-OCRv6_small_rec`
            // is not registered on BasePredictor" for every language v6 covers.
            message = "Paddle OCR Python is too old for the downloaded models." + Environment.NewLine +
                      Environment.NewLine +
                      "The models are PP-OCRv6, which needs \"paddleocr\" 3.7 or newer:" + Environment.NewLine +
                      "    python -m pip install --upgrade paddleocr" + Environment.NewLine +
                      Environment.NewLine +
                      "Details:" + Environment.NewLine +
                      error;
        }

        Dispatcher.UIThread.Post(async void () =>
        {
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                message,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        });
    }

    private void RunGoogleLensOcr(List<int> selectedIndices, CancellationToken cancellationToken)
    {
        var numberOfImages = selectedIndices.Count;
        var selectedLineOrdinals = selectedIndices
            .Select((lineIndex, ordinal) => new { lineIndex, ordinal })
            .ToDictionary(p => p.lineIndex, p => p.ordinal + 1);
        var maxShownProgress = 0;
        var ocrEngine = new GoogleLensOcr();
        var language = SelectedGoogleLensLanguage?.Code ?? "en";
        Se.Settings.Ocr.GoogleLensOcrLastLanguage = language;

        var batchImages = new List<PaddleOcrBatchInput>(numberOfImages);
        var count = 0;
        ProgressText = string.Format(Se.Language.Ocr.InitializingX, "Google Lens OCR");
        foreach (var i in selectedIndices)
        {
            count++;
            var ocrItem = OcrSubtitleItems[i];
            batchImages.Add(new PaddleOcrBatchInput
            {
                Bitmap = ocrItem.GetSkBitmap(),
                Index = i,
                Text = $"{count} / {numberOfImages}: {ocrItem.StartTime} - {ocrItem.EndTime}"
            });

            if (cancellationToken.IsCancellationRequested)
            {
                IsOcrRunning = false;
                return;
            }
        }

        var ocrProgress = new Progress<PaddleOcrBatchProgress>(p =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            lock (BatchLock)
            {
                var number = p.Index;
                if (!selectedLineOrdinals.TryGetValue(number, out var currentItemNumber))
                {
                    return;
                }

                maxShownProgress = Math.Max(maxShownProgress, currentItemNumber);
                UpdateOcrProgress(maxShownProgress, numberOfImages);

                var item = p.Item;
                if (item == null)
                {
                    item = OcrSubtitleItems[p.Index];
                }

                var lines = p.Text.Trim().SplitToLines();
                if (lines.Count > 1 && p.Text.Length < 40)
                {
                    using var bmp = item.GetSkBitmapClean(); // fresh bitmap each call; dispose to avoid a native leak
                    var nbmp = new NikseBitmap2(bmp);
                    nbmp.MakeOneColor(SKColors.White);
                    var lineImages = NikseBitmapImageSplitter2.SplitToLinesTransparentOrBlack(nbmp);
                    var lineImages2 = NikseBitmapImageSplitter2.SplitToLines(nbmp, 20);
                    if (lineImages.Count == 1 && lineImages2.Count == 1 && bmp.Height > 2)
                    {
                        p.Text = Utilities.UnbreakLine(p.Text);
                    }
                }

                item.Text = p.Text;
                OcrFixLineAndSetText(number, item);
            }
        });

        _ = Task.Run(() =>
        {
            try
            {
                ocrEngine.OcrBatch(batchImages, language, ocrProgress, cancellationToken);
            }
            catch (Exception exception)
            {
                Se.LogError(exception, "Error running Google Lens OCR");
            }
            finally
            {
                IsOcrRunning = false;
            }
        });
    }

    private void RunGoogleLensOcrSharp(List<int> selectedIndices, CancellationToken cancellationToken)
    {
        var numberOfImages = selectedIndices.Count;
        var selectedLineOrdinals = selectedIndices
            .Select((lineIndex, ordinal) => new { lineIndex, ordinal })
            .ToDictionary(p => p.lineIndex, p => p.ordinal + 1);
        var maxShownProgress = 0;
        var ocrEngine = new GoogleLensOcrSharp(new Lens());
        var language = SelectedGoogleLensLanguage?.Code ?? "en";
        Se.Settings.Ocr.GoogleLensOcrLastLanguage = language;

        var batchImages = new List<PaddleOcrBatchInput>(numberOfImages);
        var count = 0;
        ProgressText = string.Format(Se.Language.Ocr.InitializingX, "Google Lens OCR");
        foreach (var i in selectedIndices)
        {
            count++;
            var ocrItem = OcrSubtitleItems[i];
            batchImages.Add(new PaddleOcrBatchInput
            {
                Bitmap = ocrItem.GetSkBitmap(),
                Index = i,
                Text = $"{count} / {numberOfImages}: {ocrItem.StartTime} - {ocrItem.EndTime}"
            });

            if (cancellationToken.IsCancellationRequested)
            {
                IsOcrRunning = false;
                return;
            }
        }

        var ocrProgress = new Progress<PaddleOcrBatchProgress>(p =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            lock (BatchLock)
            {
                var number = p.Index;
                if (!selectedLineOrdinals.TryGetValue(number, out var currentItemNumber))
                {
                    return;
                }

                maxShownProgress = Math.Max(maxShownProgress, currentItemNumber);
                UpdateOcrProgress(maxShownProgress, numberOfImages);

                var item = p.Item;
                if (item == null)
                {
                    item = OcrSubtitleItems[p.Index];
                }

                var lines = p.Text.Trim().SplitToLines();
                if (lines.Count > 1 && p.Text.Length < 40)
                {
                    using var bmp = item.GetSkBitmapClean(); // fresh bitmap each call; dispose to avoid a native leak
                    var nbmp = new NikseBitmap2(bmp);
                    nbmp.MakeOneColor(SKColors.White);
                    var lineImages = NikseBitmapImageSplitter2.SplitToLinesTransparentOrBlack(nbmp);
                    var lineImages2 = NikseBitmapImageSplitter2.SplitToLines(nbmp, 20);
                    if (lineImages.Count == 1 && lineImages2.Count == 1 && bmp.Height > 2)
                    {
                        p.Text = Utilities.UnbreakLine(p.Text);
                    }
                }

                item.Text = p.Text;

                OcrFixLineAndSetText(number, item);
            }
        });

        _ = Task.Run(async () =>
        {
            try
            {
                await ocrEngine.OcrBatch(batchImages, language, ocrProgress, cancellationToken);
            }
            catch (Exception exception)
            {
                Se.LogError(exception, "Error running Google Lens OCR");
            }
            finally
            {
                IsOcrRunning = false;
            }
        });
    }

    private void RunNOcr(List<int> selectedIndices, CancellationToken cancellationToken)
    {
        if (!InitNOcrDb())
        {
            return;
        }

        _nOcrDb?.SetLanguageHint(SelectedDictionary == null ? null : SpellCheckDictionaryDisplay.GetTwoLetterLanguageCode(SelectedDictionary));
        InitNOcrFallbackBinaryOcrDb();

        if (!_nOcrCaseFixer.HasWarmedUp)
        {
            NOcrWarmUp();
            _nOcrCaseFixer.HasWarmedUp = true;
        }

        _skipOnceChars.Clear();
        _ = Task.Run(() => RunNOcrLoop(selectedIndices, cancellationToken));
    }

    private void InitNOcrFallbackBinaryOcrDb()
    {
        var name = NOcrBinaryOcrFallbackDatabase;
        if (string.IsNullOrEmpty(name))
        {
            _nOcrFallbackBinaryOcrDb = null;
            _nOcrFallbackBinaryOcrMatcher = null;
            return;
        }

        var path = Path.Combine(Se.OcrFolder, name + BinaryOcrDb.Extension);
        if (!File.Exists(path))
        {
            _nOcrFallbackBinaryOcrDb = null;
            _nOcrFallbackBinaryOcrMatcher = null;
            return;
        }

        if (_nOcrFallbackBinaryOcrDb == null || _nOcrFallbackBinaryOcrDb.FileName != path)
        {
            _nOcrFallbackBinaryOcrDb = new BinaryOcrDb(path, true);
            _nOcrFallbackBinaryOcrMatcher = new BinaryOcrMatcher
            {
                IsLatinDb = name.Contains("Latin", StringComparison.OrdinalIgnoreCase),
            };
        }
    }

    private void InitBinaryOcrFallbackNOcrDb()
    {
        var name = BinaryOcrNOcrFallbackDatabase;
        if (string.IsNullOrEmpty(name))
        {
            _binaryOcrFallbackNOcrDb = null;
            return;
        }

        var path = Path.Combine(Se.OcrFolder, name + ".nocr");
        if (!File.Exists(path))
        {
            _binaryOcrFallbackNOcrDb = null;
            return;
        }

        if (_binaryOcrFallbackNOcrDb == null || _binaryOcrFallbackNOcrDb.FileName != path)
        {
            _binaryOcrFallbackNOcrDb = new NOcrDb(path);
        }
    }

    private void NOcrWarmUp()
    {
        for (var i = 0; i < Math.Min(10, OcrSubtitleItems.Count); i++)
        {
            var item = OcrSubtitleItems[i];
            var bitmap = item.GetSkBitmap();
            var parentBitmap = new NikseBitmap2(bitmap);
            parentBitmap.MakeTwoColor(OcrTwoColorThreshold.Get(parentBitmap));
            parentBitmap.CropTop(0, new SKColor(0, 0, 0, 0));
            var letters = SplitNOcrLetters(parentBitmap, out _);
            _lineHeightTracker.Update(letters);
            var index = 0;
            while (index < letters.Count)
            {
                var splitterItem = letters[index];
                if (splitterItem.NikseBitmap != null)
                {
                    var match = _nOcrDb!.GetMatch(parentBitmap, letters, splitterItem, splitterItem.Top, true, SelectedNOcrMaxWrongPixels,
                        italicFactor: Se.Settings.Ocr.ItalicFactor);
                    if (match != null)
                    {
                        _nOcrCaseFixer.FixUppercaseLowercaseIssues(splitterItem, match);
                    }
                }

                index++;
            }
        }
    }

    private async Task RunNOcrLoop(List<int> selectedIndices, CancellationToken cancellationToken)
    {
        for (var processedIndex = 0; processedIndex < selectedIndices.Count; processedIndex++)
        {
            var i = selectedIndices[processedIndex];
            if (cancellationToken.IsCancellationRequested)
            {
                IsOcrRunning = false;
                return;
            }

            UpdateOcrProgress(processedIndex + 1, selectedIndices.Count);

            var item = OcrSubtitleItems[i];
            var bitmap = item.GetSkBitmap();
            var parentBitmap = new NikseBitmap2(bitmap);
            parentBitmap.MakeTwoColor(OcrTwoColorThreshold.Get(parentBitmap));
            parentBitmap.CropTop(0, new SKColor(0, 0, 0, 0));
            var letters = SplitNOcrLetters(parentBitmap, out var pixelsAreSpace);
            _lineHeightTracker.Update(letters);
            OcrUiUpdates.EnqueueSelect(i);
            var index = 0;
            var matches = new List<NOcrChar>();
            HashSet<ImageSplitterItem2>? manualEntries = null;
            while (index < letters.Count)
            {
                var splitterItem = letters[index];
                if (splitterItem.NikseBitmap == null)
                {
                    if (splitterItem.SpecialCharacter != null)
                    {
                        matches.Add(new NOcrChar { Text = splitterItem.SpecialCharacter, ImageSplitterItem = splitterItem });
                    }
                }
                else
                {
                    var match = _nOcrDb!.GetMatch(parentBitmap, letters, splitterItem, splitterItem.Top, true,
                        SelectedNOcrMaxWrongPixels, italicFactor: Se.Settings.Ocr.ItalicFactor);

                    if (match == null && _nOcrFallbackBinaryOcrDb != null && _nOcrFallbackBinaryOcrMatcher != null)
                    {
                        var compare = _nOcrFallbackBinaryOcrMatcher.GetCompareMatch(splitterItem, out _, letters, index, _nOcrFallbackBinaryOcrDb, BinaryOcrMaxErrorPercent);
                        if (compare != null && !string.IsNullOrEmpty(compare.Text))
                        {
                            if (compare.ExpandCount > 0)
                            {
                                index += compare.ExpandCount - 1;
                            }

                            matches.Add(new NOcrChar
                            {
                                Text = compare.Text,
                                Italic = compare.Italic,
                                ExpandCount = compare.ExpandCount,
                                ImageSplitterItem = splitterItem,
                            });
                            index++;
                            continue;
                        }
                    }

                    if (NOcrDrawUnknownText && match == null)
                    {
                        var letterIndex = letters.IndexOf(splitterItem);

                        if (_skipOnceChars.Any(p => p.LetterIndex == letterIndex && p.LineIndex == i))
                        {
                            matches.Add(new NOcrChar { Text = "*", ImageSplitterItem = splitterItem });
                            index++;
                            continue;
                        }

                        var runOnceChar =
                            _runOnceChars.FirstOrDefault(p => p.LetterIndex == letterIndex && p.LineIndex == i);
                        if (runOnceChar != null)
                        {
                            (manualEntries ??= []).Add(splitterItem);
                            matches.Add(new NOcrChar { Text = runOnceChar.Text, ImageSplitterItem = splitterItem });
                            index++;
                            continue;
                        }

                        Dispatcher.UIThread.Post(async void () =>
                        {
                            OcrUiUpdates.Flush();

                            var result =
                                await _windowService.ShowDialogAsync<NOcrCharacterAddWindow, NOcr.NOcrCharacterAddViewModel>(
                                    Window!,
                                    vm =>
                                    {
                                        vm.Initialize(parentBitmap, item, letters, letterIndex, _nOcrDb,
                                            SelectedNOcrMaxWrongPixels, _nOcrAddHistoryManager, true, true);
                                    });

                            if (result.OkPressed)
                            {
                                var previewBitmap = result.PreviewBitmap ?? letters[letterIndex].NikseBitmap;
                                _nOcrAddHistoryManager.Add(result.NOcrChar, previewBitmap,
                                    OcrSubtitleItems.IndexOf(item));
                                IsInspectAdditionsVisible = true;
                                _nOcrDb.Add(result.NOcrChar);
                                var nOcrDbToSave = _nOcrDb;
                                _ = Task.Run(() => nOcrDbToSave!.Save())
                                    .ContinueWith(
                                        t => Se.LogError(t.Exception!, $"Failed to save nOCR database '{nOcrDbToSave!.FileName}'"),
                                        TaskContinuationOptions.OnlyOnFaulted);
                                _ = Task.Run(() => RunNOcrLoop(selectedIndices.Where(p => p >= i).ToList(), cancellationToken));
                            }
                            else if (result.AbortPressed)
                            {
                                IsOcrRunning = false;
                            }
                            else if (result.UseOncePressed)
                            {
                                _runOnceChars.Add(new SkipOnceChar(i, letterIndex, result.NewText));
                                _ = Task.Run(() => RunNOcrLoop(selectedIndices.Where(p => p >= i).ToList(), cancellationToken));
                            }
                            else if (result.SkipPressed)
                            {
                                _skipOnceChars.Add(new SkipOnceChar(i, letterIndex));
                                _ = Task.Run(() => RunNOcrLoop(selectedIndices.Where(p => p >= i).ToList(), cancellationToken));
                            }
                            else if (result.InspectHistoryPressed)
                            {
                                IsOcrRunning = false;
                                await _windowService
                                    .ShowDialogAsync<NOcrCharacterHistoryWindow, NOcrCharacterHistoryViewModel>(Window!,
                                        vm => { vm.Initialize(_nOcrDb!, _nOcrAddHistoryManager); });
                            }
                        });

                        return;
                    }

                    if (match is { ExpandCount: > 0 })
                    {
                        index += match.ExpandCount - 1;
                    }

                    if (match == null)
                    {
                        matches.Add(new NOcrChar { Text = "*", ImageSplitterItem = splitterItem });
                    }
                    else
                    {
                        var inspectMatch = new NOcrChar(match)
                        {
                            Text = _nOcrCaseFixer.FixUppercaseLowercaseIssues(splitterItem, match),
                            ExpandCount = match.ExpandCount,
                            ImageSplitterItem = splitterItem,
                        };
                        matches.Add(inspectMatch);
                    }
                }

                index++;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                IsOcrRunning = false;
                return;
            }

            matches = NOcrSpaceDetector.FixSpacingAfterRecognition(matches, pixelsAreSpace, letters);
            NOcrCaseFixer.FixUppercaseWords(matches, manualEntries);

            item.Text = ItalicTextMerger.MergeWithItalicTags(matches, _ocrAbbreviations).Trim();
            var ocrFixResultTemp = OcrFixLine(i, item);
            if (ocrFixResultTemp.UnknownWords.Count > 0 && item.Text.Contains("<i>", StringComparison.Ordinal))
            {
                var unItalicFactor = 0.33;
                var text = ItalicSpaceFixer.GetTextWithMoreSpacesInItalic(matches, letters, parentBitmap, unItalicFactor, pixelsAreSpace, _ocrAbbreviations);
                var unItalicItem = new OcrSubtitleItem(item, text);
                var unItalicResultTemp = OcrFixLine(i, unItalicItem);
                if (ocrFixResultTemp.UnknownWords.Count > unItalicResultTemp.UnknownWords.Count)
                {
                    item.Text = unItalicItem.Text;
                    item.FixResult = unItalicItem.FixResult;
                    // Re-point the unknown words at the real grid item: they were built against
                    // the throwaway clone, which is in no collection, so clicking one found
                    // nothing (IndexOf -> -1) and deleting the line left it orphaned.
                    foreach (var unknownWord in unItalicResultTemp.UnknownWords)
                    {
                        unknownWord.Item = item;
                    }

                    ocrFixResultTemp = unItalicResultTemp;
                }
            }

            SetText(i, item, ocrFixResultTemp);

            _runOnceChars.Clear();
            _skipOnceChars.Clear();

            if (DoPromptForUnknownWords && ocrFixResultTemp.UnknownWords.Count > 0)
            {
                var keepRunning = await PromptForUnknownWordsAsync(i, item);
                if (!keepRunning)
                {
                    return;
                }
            }
        }

        IsOcrRunning = false;
    }

    /// <summary>
    /// Splits a two-color bitmap into letters for nOCR. "Pixels are space" 0 means auto: split at
    /// every gap and let <see cref="NOcrSpaceDetector"/> decide the word spaces relative to the
    /// text size. <paramref name="pixelsAreSpace"/> is the pixel threshold actually used.
    /// </summary>
    private List<ImageSplitterItem2> SplitNOcrLetters(NikseBitmap2 parentBitmap, out int pixelsAreSpace)
    {
        var isAuto = SelectedNOcrPixelsAreSpace <= 0;
        var letters = NikseBitmapImageSplitter2.SplitBitmapToLettersNew(parentBitmap,
            isAuto ? NOcrSpaceDetector.SplitPixelsAreSpace : SelectedNOcrPixelsAreSpace,
            false, true, _lineHeightTracker.GetMinLineHeight(), true, _lineHeightTracker.GetAverageLineHeight());
        pixelsAreSpace = SelectedNOcrPixelsAreSpace;
        if (isAuto)
        {
            letters = _nOcrSpaceDetector.RemoveFalseSpaces(letters, out pixelsAreSpace);
        }

        return letters;
    }



    private void RunBinaryImageCompareOcr(List<int> selectedIndices, CancellationToken cancellationToken)
    {
        var db = InitImageComparOcrDb();
        if (db == null)
        {
            return;
        }

        InitBinaryOcrFallbackNOcrDb();

        _skipOnceChars.Clear();
        _ = Task.Run(() => RunBinaryImageCompareOcrLoop(db, selectedIndices, cancellationToken));
    }

    private BinaryOcrDb? InitImageComparOcrDb()
    {
        if (SelectedImageCompareDatabase == null)
        {
            return null;
        }

        var fileName = Path.Combine(Se.OcrFolder, SelectedImageCompareDatabase + BinaryOcrDb.Extension);
        if (!File.Exists(fileName))
        {
            return null;
        }

        _binaryOcrMatcher.IsLatinDb = SelectedImageCompareDatabase.Contains("Latin", StringComparison.OrdinalIgnoreCase);
        return new BinaryOcrDb(fileName, true);
    }

    private async Task RunBinaryImageCompareOcrLoop(BinaryOcrDb db, List<int> selectedIndices, CancellationToken cancellationToken)
    {
        for (var processedIndex = 0; processedIndex < selectedIndices.Count; processedIndex++)
        {
            var i = selectedIndices[processedIndex];
            if (cancellationToken.IsCancellationRequested)
            {
                IsOcrRunning = false;
                return;
            }

            UpdateOcrProgress(processedIndex + 1, selectedIndices.Count);

            var item = OcrSubtitleItems[i];
            var bitmap = item.GetSkBitmap();
            var parentBitmap = new NikseBitmap2(bitmap);
            parentBitmap.MakeTwoColor(200);
            parentBitmap.CropTop(0, new SKColor(0, 0, 0, 0));
            var letters = NikseBitmapImageSplitter2.SplitBitmapToLettersNew(parentBitmap, SelectedBinaryOcrPixelsAreSpace, false, true, _lineHeightTracker.GetMinLineHeight(), true, _lineHeightTracker.GetAverageLineHeight());
            _lineHeightTracker.Update(letters);
            OcrUiUpdates.EnqueueSelect(i);
            var index = 0;
            var matches = new List<BinaryOcrMatcher.CompareMatch>();
            while (index < letters.Count)
            {
                var splitterItem = letters[index];
                if (splitterItem.NikseBitmap == null)
                {
                    if (splitterItem.SpecialCharacter != null)
                    {
                        // space or special character
                        matches.Add(new BinaryOcrMatcher.CompareMatch(splitterItem.SpecialCharacter, false, 0, nameof(splitterItem.SpecialCharacter)));
                    }
                }
                else
                {
                    var match = _binaryOcrMatcher.GetCompareMatch(splitterItem, out var secondBestMatch, letters, index, db, BinaryOcrMaxErrorPercent);

                    if (match == null && _binaryOcrFallbackNOcrDb != null)
                    {
                        var nMatch = _binaryOcrFallbackNOcrDb.GetMatch(parentBitmap, letters, splitterItem, splitterItem.Top, true, SelectedNOcrMaxWrongPixels, lastDitch: true,
                            italicFactor: Se.Settings.Ocr.ItalicFactor);
                        if (nMatch != null && !string.IsNullOrEmpty(nMatch.Text))
                        {
                            if (nMatch.ExpandCount > 0)
                            {
                                index += nMatch.ExpandCount - 1;
                            }

                            var text = _nOcrCaseFixer.FixUppercaseLowercaseIssues(splitterItem, nMatch);
                            matches.Add(new BinaryOcrMatcher.CompareMatch(text, nMatch.Italic, nMatch.ExpandCount, "nOcrFallback") { ImageSplitterItem = splitterItem });
                            index++;
                            continue;
                        }
                    }

                    if (match == null)
                    {
                        var letterIndex = letters.IndexOf(splitterItem);

                        if (_skipOnceChars.Any(p => p.LetterIndex == letterIndex && p.LineIndex == i))
                        {
                            matches.Add(new BinaryOcrMatcher.CompareMatch("*", false, 0, null));
                            index++;
                            continue;
                        }

                        var runOnceChar =
                            _runOnceChars.FirstOrDefault(p => p.LetterIndex == letterIndex && p.LineIndex == i);
                        if (runOnceChar != null)
                        {
                            matches.Add(new BinaryOcrMatcher.CompareMatch(runOnceChar.Text, false, 0, null));
                            index++;
                            continue;
                        }

                        Dispatcher.UIThread.Post(async void () =>
                        {
                            OcrUiUpdates.Flush();

                            var result =
                                await _windowService.ShowDialogAsync<BinaryOcrCharacterAddWindow, BinaryOcrCharacterAddViewModel>(
                                    Window!,
                                    vm =>
                                    {
                                        vm.Initialize(parentBitmap, item, letters, letterIndex, db,
                                            SelectedNOcrMaxWrongPixels, _binaryOcrAddHistoryManager, true, true);
                                    });

                            if (result.OkPressed)
                            {
                                if (result.BinaryOcrBitmap != null)
                                {
                                    var previewBitmap = result.PreviewBitmap ?? letters[letterIndex].NikseBitmap;
                                    _binaryOcrAddHistoryManager.Add(result.BinaryOcrBitmap, previewBitmap, result.PreviewTopMargin,
                                        OcrSubtitleItems.IndexOf(item));
                                    IsInspectAdditionsVisible = true;

                                    db.Add(result.BinaryOcrBitmap);
                                    _ = Task.Run(() => db.Save());
                                }

                                _ = Task.Run(() => RunBinaryImageCompareOcrLoop(db, selectedIndices.Where(p => p >= i).ToList(), cancellationToken));
                            }
                            else if (result.AbortPressed)
                            {
                                IsOcrRunning = false;
                            }
                            else if (result.UseOncePressed)
                            {
                                _runOnceChars.Add(new SkipOnceChar(i, letterIndex, result.NewText));
                                _ = Task.Run(() => RunBinaryImageCompareOcrLoop(db, selectedIndices.Where(p => p >= i).ToList(), cancellationToken));
                            }
                            else if (result.SkipPressed)
                            {
                                _skipOnceChars.Add(new SkipOnceChar(i, letterIndex));
                                _ = Task.Run(() => RunBinaryImageCompareOcrLoop(db, selectedIndices.Where(p => p >= i).ToList(), cancellationToken));
                            }
                            else if (result.InspectHistoryPressed)
                            {
                                IsOcrRunning = false;
                                await _windowService
                                    .ShowDialogAsync<BinaryOcrCharacterHistoryWindow, BinaryOcrCharacterHistoryViewModel>(Window!,
                                        vm => { vm.Initialize(db, _binaryOcrAddHistoryManager); });
                            }
                        });
                        return;
                    }

                    if (match is { ExpandCount: > 0 })
                    {
                        index += match.ExpandCount - 1;
                    }

                    if (match == null)
                    {
                        matches.Add(new BinaryOcrMatcher.CompareMatch("*", false, 0, null));
                    }
                    else
                    {
                        matches.Add(new BinaryOcrMatcher.CompareMatch(match.Text, match.Italic, match.ExpandCount, match.Name) { ImageSplitterItem = splitterItem });
                    }
                }

                index++;
            }

            item.Text = ItalicTextMerger.MergeWithItalicTags(matches, _ocrAbbreviations).Trim();
            var ocrFixResultTemp = OcrFixLine(i, item);
            if (ocrFixResultTemp.UnknownWords.Count > 0 && item.Text.Contains("<i>", StringComparison.Ordinal))
            {
                // Italic glyphs lean over the word gaps, so the straight-column space
                // detection undercounts them - re-measure along the italic slant and
                // keep the extra spaces only if the dictionary likes the result better.
                var unItalicFactor = 0.33;
                var text = ItalicSpaceFixer.GetTextWithMoreSpacesInItalic(matches, letters, parentBitmap, unItalicFactor, SelectedBinaryOcrPixelsAreSpace, _ocrAbbreviations);
                var unItalicItem = new OcrSubtitleItem(item, text);
                var unItalicResultTemp = OcrFixLine(i, unItalicItem);
                if (ocrFixResultTemp.UnknownWords.Count > unItalicResultTemp.UnknownWords.Count)
                {
                    item.Text = unItalicItem.Text;
                    item.FixResult = unItalicItem.FixResult;
                    // Re-point the unknown words at the real grid item: they were built against
                    // the throwaway clone, which is in no collection, so clicking one found
                    // nothing (IndexOf -> -1) and deleting the line left it orphaned.
                    foreach (var unknownWord in unItalicResultTemp.UnknownWords)
                    {
                        unknownWord.Item = item;
                    }

                    ocrFixResultTemp = unItalicResultTemp;
                }
            }

            SetText(i, item, ocrFixResultTemp);
            var unknownWords = ocrFixResultTemp.UnknownWords;

            _runOnceChars.Clear();
            _skipOnceChars.Clear();

            if (DoPromptForUnknownWords && unknownWords.Count > 0)
            {
                var keepRunning = await PromptForUnknownWordsAsync(i, item);
                if (!keepRunning)
                {
                    return;
                }
            }
        }

        IsOcrRunning = false;
    }

    private void RefreshSpellCheckColoring(int lineIndex, OcrSubtitleItem item)
    {
        if (!_ocrFixEngine.IsLoaded() || SelectedDictionary == null || SelectedDictionary.Name == GetDictionaryNameNone())
        {
            return;
        }

        var updatedResult = _ocrFixEngine.FixOcrErrors(lineIndex, item.Text, DoTryToGuessUnknownWords);
        item.FixResult = updatedResult;
    }

    private List<UnknownWordItem> GetUnknownWordItems(OcrSubtitleItem item, OcrFixLineResult result)
    {
        var unknownWords = new List<UnknownWordItem>();
        foreach (var word in result.Words)
        {
            if (word.IsSpellCheckedOk == false)
            {
                unknownWords.Add(new UnknownWordItem(item, result, word));
            }
        }

        return unknownWords;
    }

    private UnknownWordItem? GetNextUnknownWord(int lineIndex, OcrSubtitleItem item, HashSet<string> skipOnceWords, HashSet<string> skipAllWords)
    {
        if (!_ocrFixEngine.IsLoaded() ||
            SelectedDictionary == null ||
            SelectedDictionary.Name == GetDictionaryNameNone() ||
            !DoFixOcrErrors)
        {
            return null;
        }

        var updatedResult = _ocrFixEngine.FixOcrErrors(lineIndex, item.Text, DoTryToGuessUnknownWords);
        item.FixResult = updatedResult;

        foreach (var unknownWord in GetUnknownWordItems(item, updatedResult))
        {
            if (!skipOnceWords.Contains(GetUnknownWordKey(unknownWord)) &&
                !GetUnknownWordSkipForms(unknownWord).Any(skipAllWords.Contains))
            {
                return unknownWord;
            }
        }

        return null;
    }

    private static string GetUnknownWordKey(UnknownWordItem unknownWord)
    {
        return $"{unknownWord.Word.WordIndex}|{unknownWord.Word.Word}|{unknownWord.Word.FixedWord}";
    }

    private static List<string> GetUnknownWordSkipForms(UnknownWordItem unknownWord)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);

        AddSkipForm(words, unknownWord.Word.Word);
        AddSkipForm(words, unknownWord.Word.FixedWord);

        return words.ToList();
    }

    private static void AddSkipForm(HashSet<string> words, string? word)
    {
        if (string.IsNullOrWhiteSpace(word))
        {
            return;
        }

        words.Add(word);

        var trimmedQuotes = word.Trim('\'');
        if (!string.IsNullOrWhiteSpace(trimmedQuotes))
        {
            words.Add(trimmedQuotes);
        }

        var trimmedHyphen = word.Trim('-');
        if (!string.IsNullOrWhiteSpace(trimmedHyphen))
        {
            words.Add(trimmedHyphen);
        }

        var trimmed = word.Trim('\'', '"', '-');
        if (!string.IsNullOrWhiteSpace(trimmed))
        {
            words.Add(trimmed);
        }
    }

    private async Task<bool> PromptForUnknownWordsAsync(int lineIndex, OcrSubtitleItem item)
    {
        var tcs = new TaskCompletionSource<bool>();
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                // GetNextUnknownWord below reads item.Text, which may still sit in the
                // coalesced OCR UI queue - apply it before prompting.
                OcrUiUpdates.Flush();

                var skipOnceWords = new HashSet<string>();
                var skipAllWords = new HashSet<string>(StringComparer.Ordinal);

                while (true)
                {
                    var unknownWord = GetNextUnknownWord(lineIndex, item, skipOnceWords, skipAllWords);
                    if (unknownWord == null)
                    {
                        break;
                    }

                    var suggestions = _ocrFixEngine.GetSpellCheckSuggestions(unknownWord.Word.FixedWord);
                    var result = await _windowService.ShowDialogAsync<PromptUnknownWordWindow, PromptUnknownWordViewModel>(Window!,
                        vm => { vm.Initialize(item.GetBitmapCropped(), item.Text, unknownWord, suggestions); });

                    if (result.ChangeWholeTextPressed)
                    {
                        item.Text = result.WholeText;
                        break;
                    }

                    if (result.ChangeOncePressed)
                    {
                        ChangeWord(item, unknownWord, result.Word);
                        continue;
                    }

                    if (result.ChangeAllPressed)
                    {
                        ChangeWord(item, unknownWord, result.Word);
                        _ocrFixEngine.ChangeAll(unknownWord.Word.Word, result.Word);
                        continue;
                    }

                    if (result.SkipOncePressed)
                    {
                        skipOnceWords.Add(GetUnknownWordKey(unknownWord));
                        continue;
                    }

                    if (result.SkipAllPressed)
                    {
                        foreach (var word in GetUnknownWordSkipForms(unknownWord))
                        {
                            skipAllWords.Add(word);
                            _ocrFixEngine.SkipAll(word);
                        }

                        continue;
                    }

                    if (result.AddToNamesListPressed)
                    {
                        _ocrFixEngine.AddName(result.Word);
                        continue;
                    }

                    if (result.AddToUserDictionaryPressed)
                    {
                        if (SelectedDictionary != null)
                        {
                            UserWordsHelper.AddToUserDictionary(result.Word, SelectedDictionary.GetFiveLetterLanguageName() ?? "en_US");
                        }

                        _ocrFixEngine.ReloadNames();
                        continue;
                    }

                    await _cancellationTokenSource.CancelAsync();
                    IsOcrRunning = false;
                    break;
                }

                RefreshSpellCheckColoring(lineIndex, item);
                tcs.SetResult(true);
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        });

        await tcs.Task;
        return IsOcrRunning;
    }

    private static void ChangeWord(OcrSubtitleItem item, UnknownWordItem unknownWord, string word)
    {
        if (unknownWord.Word.FixedWord == word)
        {
            return;
        }

        var replacement = ReplaceOcrWord(item.Text, unknownWord.Word.WordIndex, unknownWord.Word.FixedWord, word);
        if (replacement != null)
        {
            item.Text = replacement;
        }
        else
        {
            Se.LogError($"OCR-replace: Could not find word '{unknownWord.Word.FixedWord}' in text '{item.Text}' to replace with '{word}' at index {unknownWord.Word.WordIndex}");
        }
    }

    internal static string? ReplaceOcrWord(string text, int index, string original, string replacement)
    {
        // OCR spacing fixes can shift the word relative to the displayed text.
        var matchedLength = 0;
        bool Matches(int offset)
        {
            if ((uint)offset > (uint)text.Length)
            {
                return false;
            }

            var suffix = text.AsSpan(offset);
            // A combining mark after an ordinal prefix can belong to its last letter.
            if (suffix.StartsWith(original, StringComparison.Ordinal) &&
                (suffix.Length == original.Length || char.IsAscii(suffix[original.Length])))
            {
                matchedLength = original.Length;
                return true;
            }

            // Equivalent spellings such as é and e + combining acute differ in length.
            return CultureInfo.CurrentCulture.CompareInfo.IsPrefix(suffix, original, CompareOptions.None, out matchedLength);
        }

        if (!Matches(index))
        {
            if (Matches(index + 1))
            {
                index++;
            }
            else if (Matches(index - 1))
            {
                index--;
            }
            else
            {
                var match = Regex.Match(text, RegexUtils.BuildWholeWordPattern(original));
                if (!match.Success)
                {
                    return null;
                }

                index = match.Index;
                matchedLength = match.Length;
            }
        }

        return string.Concat(text.AsSpan(0, index), replacement.AsSpan(), text.AsSpan(index + matchedLength));
    }

    public class OcrFixLineResultTemp
    {
        public List<UnknownWordItem> UnknownWords { get; set; } = new List<UnknownWordItem>();
        public List<ReplacementUsedItem> Fixes { get; set; } = new List<ReplacementUsedItem>();
        public List<GuessUsedItem> Guesses { get; set; } = new List<GuessUsedItem>();
        public string ResultText { get; set; } = string.Empty;
        public OcrFixLineResult OcrFixLineResult { get; set; } = new OcrFixLineResult();
    }

    // The auto-break language comes from the selected spell check dictionary (used for the
    // do-not-break-after list). Mapping dictionary name to a two-letter code involves culture
    // lookups, so memoize it - OcrFixLine runs once per OCR'ed line.
    private SpellCheckDictionaryDisplay? _autoBreakLanguageSource;
    private string _autoBreakLanguage = string.Empty;

    private string GetAutoBreakLanguage()
    {
        var dictionary = SelectedDictionary;
        if (dictionary == null || dictionary.Name == GetDictionaryNameNone())
        {
            return string.Empty;
        }

        if (!ReferenceEquals(dictionary, _autoBreakLanguageSource))
        {
            _autoBreakLanguageSource = dictionary;
            _autoBreakLanguage = SpellCheckDictionaryDisplay.GetTwoLetterLanguageCode(dictionary);
        }

        return _autoBreakLanguage;
    }

    private void AutoBreakIfNeeded(OcrSubtitleItem item)
    {
        // The checkbox promises "auto-break if more than X lines", so leave shorter results alone.
        if (DoAutoBreak && Utilities.GetNumberOfLines(item.Text) > Se.Settings.General.MaxNumberOfLines && !HasSeparatedBlocks(item))
        {
            item.Text = Utilities.AutoBreakLine(item.Text, GetAutoBreakLanguage());
        }
    }

    private bool HasSeparatedBlocks(OcrSubtitleItem item)
    {
        if (!HasCaptureAlignment)
        {
            return false;
        }

        try
        {
            var screenSize = item.GetScreenSize();
            using var bitmap = item.GetSkBitmapClean(); // fresh bitmap each call; dispose to avoid a native leak
            return OcrAssaAlignment.HasSeparatedBlocks(bitmap, screenSize.Width, screenSize.Height);
        }
        catch
        {
            return false;
        }
    }

    private OcrFixLineResultTemp OcrFixLine(int i, OcrSubtitleItem item)
    {
        var result = new OcrFixLineResultTemp();

        AutoBreakIfNeeded(item);

        if (SelectedDictionary != null &&
            SelectedDictionary.Name != GetDictionaryNameNone() &&
            _ocrFixEngine.IsLoaded() && DoFixOcrErrors)
        {
            result.OcrFixLineResult = _ocrFixEngine.FixOcrErrors(i, item.Text, DoTryToGuessUnknownWords);
            var correctedText = result.OcrFixLineResult.GetText();
            var alignment = GetAlignment(item, correctedText);
            result.ResultText = alignment.AlignmentAdded ? alignment.Text : correctedText;

            if (!string.IsNullOrEmpty(result.OcrFixLineResult.ReplacementUsed.From))
            {
                result.Fixes.Add(result.OcrFixLineResult.ReplacementUsed);
            }

            foreach (var word in result.OcrFixLineResult.Words)
            {
                if (!string.IsNullOrEmpty(word.ReplacementUsed.From))
                {
                    result.Fixes.Add(word.ReplacementUsed);
                }

                if (word.GuessUsed)
                {
                    result.Guesses.Add(new GuessUsedItem(word.Word, word.FixedWord, i));
                }
            }

            foreach (var unknownWordItem in GetUnknownWordItems(item, result.OcrFixLineResult))
            {
                result.UnknownWords.Add(unknownWordItem);
            }
        }

        return result;
    }

    // The subtitle handed to the fix engine, kept in step with the text as it is produced.
    private Subtitle? _fixEngineSubtitle;

    private void SetText(int i, OcrSubtitleItem item, OcrFixLineResultTemp resultTemp)
    {
        string text;
        OcrFixLineResult fixResult;
        if (SelectedDictionary != null &&
            SelectedDictionary.Name != GetDictionaryNameNone() &&
            _ocrFixEngine.IsLoaded() && DoFixOcrErrors)
        {
            text = resultTemp.ResultText;
            fixResult = resultTemp.OcrFixLineResult;
        }
        else
        {
            var alignment = GetAlignment(item);
            text = alignment.Text;
            fixResult = new OcrFixLineResult
            {
                LineIndex = i,
                Words = new List<OcrFixLinePartResult> { new() { Word = alignment.Text, IsSpellCheckedOk = null } },
            };
        }

        // The bound collections (UnknownWords/AllGuesses/AllFixes) must only be touched on the
        // UI thread, so the adds ride in the same coalesced update as the text.
        // Keep the fix engine's view of the subtitle current so the next line's end-line rules
        // can look ahead/behind at real text rather than the empty pre-run snapshot.
        if (_fixEngineSubtitle != null && i >= 0 && i < _fixEngineSubtitle.Paragraphs.Count)
        {
            _fixEngineSubtitle.Paragraphs[i].Text = text;
        }

        OcrUiUpdates.EnqueueUpdate(() =>
        {
            CurrentText = text;
            item.Text = text;
            item.FixResult = fixResult;

            foreach (var unknownWord in resultTemp.UnknownWords)
            {
                UnknownWords.Add(unknownWord);
            }
            foreach (var guess in resultTemp.Guesses)
            {
                AllGuesses.Add(guess);
            }
            foreach (var fix in resultTemp.Fixes)
            {
                AllFixes.Add(fix);
            }
        });

        OcrUiUpdates.EnqueueSelect(i);
    }

    private List<UnknownWordItem> OcrFixLineAndSetText(int i, OcrSubtitleItem item)
    {
        AutoBreakIfNeeded(item);

        var unknownWords = new List<UnknownWordItem>();
        if (SelectedDictionary != null &&
            SelectedDictionary.Name != GetDictionaryNameNone() &&
            _ocrFixEngine.IsLoaded() && DoFixOcrErrors)
        {
            var result = _ocrFixEngine.FixOcrErrors(i, item.Text, DoTryToGuessUnknownWords);
            var correctedText = result.GetText();
            var alignment = GetAlignment(item, correctedText);
            var resultText = alignment.AlignmentAdded ? alignment.Text : correctedText;

            var fixes = new List<ReplacementUsedItem>();
            if (!string.IsNullOrEmpty(result.ReplacementUsed.From))
            {
                fixes.Add(result.ReplacementUsed);
            }

            var guesses = new List<GuessUsedItem>();
            foreach (var word in result.Words)
            {
                if (!string.IsNullOrEmpty(word.ReplacementUsed.From))
                {
                    fixes.Add(word.ReplacementUsed);
                }

                if (word.GuessUsed)
                {
                    guesses.Add(new GuessUsedItem(word.Word, word.FixedWord, i));
                }
            }

            unknownWords.AddRange(GetUnknownWordItems(item, result));

            // The bound collections (UnknownWords/AllGuesses/AllFixes) must only be touched on
            // the UI thread, so the adds ride in the same coalesced update as the text.
            OcrUiUpdates.EnqueueUpdate(() =>
            {
                CurrentText = resultText;
                item.Text = resultText;
                item.FixResult = result;

                foreach (var fix in fixes)
                {
                    AllFixes.Add(fix);
                }
                foreach (var guess in guesses)
                {
                    AllGuesses.Add(guess);
                }
                foreach (var unknownWordItem in unknownWords)
                {
                    UnknownWords.Add(unknownWordItem);
                }
            });
        }
        else
        {
            var alignment = GetAlignment(item);
            var text = alignment.Text;
            OcrUiUpdates.EnqueueUpdate(() =>
            {
                item.Text = text;
                CurrentText = text;
                item.FixResult = new OcrFixLineResult
                {
                    LineIndex = i,
                    Words = new List<OcrFixLinePartResult> { new() { Word = text, IsSpellCheckedOk = null } },
                };
            });
        }

        OcrUiUpdates.EnqueueSelect(i);
        return unknownWords;
    }


    /// <summary>
    /// Removes the lines of the current nOCR database that don't tell characters apart from
    /// lookalikes (see <see cref="NOcrDbOptimizer"/>). Works on a fresh copy loaded from disk and
    /// swaps it in when done, so OCR never sees half-optimized entries.
    /// </summary>
    private async Task OptimizeNOcrDb()
    {
        if (Window == null || IsOcrRunning || _nOcrDb == null || !File.Exists(_nOcrDb.FileName))
        {
            return;
        }

        var fileName = _nOcrDb.FileName;
        var name = Path.GetFileNameWithoutExtension(fileName);
        var backupFileName = NOcrDbOptimizer.GetFreeBackupFileName(fileName);
        var title = Se.Language.Ocr.OptimizeNOcrDatabase.TrimEnd('.');
        var answer = await MessageBox.Show(
            Window,
            title,
            string.Format(Se.Language.Ocr.OptimizeNOcrDatabaseQuestionXY, name, Path.GetFileName(backupFileName)),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        var maxWrongPixels = SelectedNOcrMaxWrongPixels;
        try
        {
            var (db, result) = await Task.Run(() =>
            {
                File.Copy(fileName, backupFileName, false);
                var optimizedDb = new NOcrDb(fileName);

                // Keep what tells lookalikes apart under the loosest budget OCR will use here
                // (the binary OCR fallback runs the last-ditch pass, which doubles it).
                var settings = new NOcrDbOptimizerSettings();
                settings.MaxWrongPixels = Math.Max(settings.MaxWrongPixels, maxWrongPixels * 2);
                var optimizeResult = NOcrDbOptimizer.Optimize(optimizedDb, settings, null, (done, total) =>
                {
                    if (done % 50 == 0 || done == total)
                    {
                        Dispatcher.UIThread.Post(() => ProgressText = string.Format(Se.Language.Ocr.OptimizingNOcrDatabaseXY, done, total));
                    }
                });
                optimizedDb.Save();
                return (optimizedDb, optimizeResult!);
            });

            _nOcrDb = db;
            ProgressText = string.Empty;
            await MessageBox.Show(
                Window,
                title,
                string.Format(Se.Language.Ocr.NOcrDatabaseOptimizedXYZ, name, result.LinesBefore, result.LinesAfter),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
        catch (Exception exception)
        {
            Se.LogError(exception, $"Failed to optimize nOCR database '{fileName}'");
            ProgressText = string.Empty;
            await MessageBox.Show(
                Window,
                title,
                exception.Message,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private bool InitNOcrDb()
    {
        var fileName = GetNOcrLanguageFileName();
        if (_nOcrDb != null && _nOcrDb.FileName == fileName)
        {
            return true;
        }

        if (fileName == null)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(fileName) && (_nOcrDb == null || _nOcrDb.FileName != fileName))
        {
            _nOcrDb = new NOcrDb(fileName);
        }

        return true;
    }

    private void RunTesseractOcr(List<int> selectedIndices, CancellationToken cancellationToken)
    {
        var tesseractOcr = new TesseractOcr(_ocrSubtitle, _preProcessingSettings);
        var language = SelectedTesseractDictionaryItem?.Code ?? "eng";
        var tessDataFolder = Se.TesseractModelFolder;
        var engineMode = SelectedTesseractEngineMode?.Oem ?? 3;

        _ = Task.Run(async () =>
        {
            var processedCount = 0;
            var producedAnyText = false;
            try
            {
                for (var processedIndex = 0; processedIndex < selectedIndices.Count; processedIndex++)
                {
                    var i = selectedIndices[processedIndex];
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    UpdateOcrProgress(processedIndex + 1, selectedIndices.Count);

                    var item = OcrSubtitleItems[i];
                    var bitmap = item.GetSkBitmap();

                    var text = await tesseractOcr.Ocr(bitmap, language, tessDataFolder, cancellationToken, engineMode);

                    // Surface a real Tesseract failure instead of silently filling the grid with blank lines.
                    if (string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(tesseractOcr.Error))
                    {
                        await ShowTesseractErrorAsync(tesseractOcr.Error);
                        return;
                    }

                    text = await RetryTesseractIfNeededAsync(tesseractOcr, bitmap, i, text, language, tessDataFolder, engineMode, cancellationToken);

                    processedCount++;
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        producedAnyText = true;
                    }

                    item.Text = text;

                    var unknownWords = OcrFixLineAndSetText(i, item);

                    if (DoPromptForUnknownWords && unknownWords.Count > 0)
                    {
                        var keepRunning = await PromptForUnknownWordsAsync(i, item);
                        if (!keepRunning)
                        {
                            return;
                        }
                    }
                }

                // Tesseract exited cleanly but every line came back empty — that is almost never the
                // intent, so tell the user instead of leaving a grid full of blank lines.
                if (processedCount >= 1 && !producedAnyText && !cancellationToken.IsCancellationRequested)
                {
                    await ShowTesseractErrorAsync(
                        "Tesseract returned no text for " +
                        (processedCount == 1 ? "the line." : "any of the " + processedCount + " lines.") + Environment.NewLine +
                        "The subtitle images may not suit Tesseract (e.g. coloured text), or the selected language (" +
                        language + ") may be wrong. Try another OCR engine or language." + Environment.NewLine +
                        "Enable Options > Tools > write tools log for details.");
                }
            }
            catch (OperationCanceledException)
            {
                // Cancelled by the user.
            }
            catch (Exception ex)
            {
                SeLogger.Error(ex, "Error running Tesseract OCR");
                await ShowTesseractErrorAsync(tesseractOcr.Error is { Length: > 0 } e ? e : ex.Message);
            }
            finally
            {
                PauseOcr();
            }
        });
    }

    /// <summary>
    /// SE4's Tesseract retry (VobSubOcr.TesseractResizeAndRetry): when the first pass is blank or
    /// leaves unknown words, run again on the image stretched 3x/2x with automatic layout, and if
    /// that is still blank on 4x/2x as a single line. The retry is kept only when the dictionary
    /// rates it better and it does not invent a digit (discussion #12929: "Yeanh" → "Yeah",
    /// "houir" → "hour", a blank "I..." line recovered; "18 months" must not become "718 months").
    /// </summary>
    private async Task<string> RetryTesseractIfNeededAsync(TesseractOcr tesseractOcr, SKBitmap bitmap, int index, string text, string language, string tessDataFolder, int engineMode, CancellationToken cancellationToken)
    {
        var blank = string.IsNullOrWhiteSpace(text);
        var score = blank ? null : CountTesseractWords(index, text);
        if (!blank && (score == null || (score.Value.unknown == 0 && score.Value.correct > 0)))
        {
            return text;
        }

        var retry = await tesseractOcr.Ocr(bitmap, language, tessDataFolder, cancellationToken, engineMode, TesseractOcr.PsmAuto, 3, 2);
        if (string.IsNullOrWhiteSpace(retry))
        {
            retry = await tesseractOcr.Ocr(bitmap, language, tessDataFolder, cancellationToken, engineMode, TesseractOcr.PsmSingleLine, 4, 2);
        }

        if (string.IsNullOrWhiteSpace(retry))
        {
            return text;
        }

        if (blank)
        {
            return retry;
        }

        var retryScore = CountTesseractWords(index, retry);
        if (retryScore == null)
        {
            return text;
        }

        if (retryScore.Value.unknown < score!.Value.unknown &&
            retryScore.Value.correct >= score.Value.correct &&
            !TesseractOcr.RetryIntroducesDigit(text, retry))
        {
            return retry;
        }

        // The retry as a whole was worse or suspicious - still take its reading of the words the
        // first pass got wrong, if it lines up word for word ("diedq," → "died," while the "18"
        // the retry read as "718" stays).
        var merged = TesseractOcr.MergeRetryUnknownWords(text, retry, score.Value.unknownWords);
        if (merged != null)
        {
            var mergedScore = CountTesseractWords(index, merged);
            if (mergedScore != null &&
                mergedScore.Value.unknown < score.Value.unknown &&
                mergedScore.Value.correct >= score.Value.correct)
            {
                return merged;
            }
        }

        return text;
    }

    /// <summary>
    /// Dictionary verdict on one OCR pass: how many words the fix engine still flags as unknown
    /// and how many it accepts. Null when no dictionary is in use, in which case nothing can be
    /// compared and the first pass stands.
    /// </summary>
    private (int unknown, int correct, List<string> unknownWords)? CountTesseractWords(int index, string text)
    {
        if (SelectedDictionary == null || SelectedDictionary.Name == GetDictionaryNameNone() || !_ocrFixEngine.IsLoaded() || !DoFixOcrErrors)
        {
            return null;
        }

        var result = _ocrFixEngine.FixOcrErrors(index, text, DoTryToGuessUnknownWords);
        var unknownWords = new List<string>();
        var correct = 0;
        foreach (var word in result.Words)
        {
            if (word.LinePartType != OcrFixLinePartType.Word)
            {
                continue;
            }

            if (word.IsSpellCheckedOk == false)
            {
                unknownWords.Add(word.Word);
            }
            else if (word.IsSpellCheckedOk == true)
            {
                correct++;
            }
        }

        return (unknownWords.Count, correct, unknownWords);
    }

    private async Task ShowTesseractErrorAsync(string error)
    {
        if (Window == null)
        {
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(async () =>
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                string.Format(Se.Language.Ocr.TesseractOcrFailedX, error),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error));
    }

    private void RunOllamaOcr(List<int> selectedIndices, CancellationToken cancellationToken)
    {
        // The engine belongs to the background task below, not to this method: a "using" here
        // disposes the HttpClient the moment the task is started, so every request fails and the
        // grid fills with blank lines.
        var ollamaOcr = new OllamaOcr(Se.Settings.Ocr.OllamaOcrTimeoutMinutes);
        var url = OllamaUrl;
        var model = OllamaModel;

        _ = Task.Run(async () =>
        {
            var processedCount = 0;
            var producedAnyText = false;
            try
            {
                for (var processedIndex = 0; processedIndex < selectedIndices.Count; processedIndex++)
                {
                    var i = selectedIndices[processedIndex];
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    UpdateOcrProgress(processedIndex + 1, selectedIndices.Count);

                    var item = OcrSubtitleItems[i];
                    var bitmap = item.GetSkBitmap();

                    OcrUiUpdates.EnqueueSelect(i);

                    var text = await ollamaOcr.Ocr(bitmap, url, model, SelectedOllamaLanguage ?? "English", cancellationToken);

                    // Surface a real failure (Ollama not running, model not pulled, out of memory)
                    // instead of silently filling the grid with blank lines.
                    if (string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(ollamaOcr.Error))
                    {
                        await ShowOllamaErrorAsync(ollamaOcr.Error, url, model);
                        return;
                    }

                    processedCount++;
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        producedAnyText = true;
                    }

                    item.Text = text;

                    var unknownWordsFound = OcrFixLineAndSetText(i, item);

                    // Same prompt Tesseract's loop runs - these engines discarded the unknown
                    // words, so ticking "prompt for unknown words" did nothing for them.
                    if (DoPromptForUnknownWords && unknownWordsFound.Count > 0)
                    {
                        var keepRunningAfterPrompt = await PromptForUnknownWordsAsync(i, item);
                        if (!keepRunningAfterPrompt)
                        {
                            return;
                        }
                    }
                }

                if (processedCount >= 1 && !producedAnyText && !cancellationToken.IsCancellationRequested)
                {
                    await ShowOllamaErrorAsync(
                        "Ollama returned no text for " +
                        (processedCount == 1 ? "the line." : "any of the " + processedCount + " lines.") + Environment.NewLine +
                        "The model may not suit subtitle images, or the selected language may be wrong.",
                        url, model);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                SeLogger.Error(ex, "Error running Ollama OCR");
                await ShowOllamaErrorAsync(ollamaOcr.Error is { Length: > 0 } e ? e : ex.Message, url, model);
            }
            finally
            {
                ollamaOcr.Dispose();
                PauseOcr();
            }
        });
    }

    private async Task ShowOllamaErrorAsync(string error, string url, string model)
    {
        if (Window == null)
        {
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(async () =>
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                string.Format(Se.Language.Ocr.OllamaOcrFailedXYZ, model, url, error),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error));
    }

    private void RunChatOcr(List<int> selectedIndices, CancellationToken cancellationToken, SeOpenAiCompatibleOcr? compatible)
    {
        // The engine belongs to the background task below, not to this method: a "using" here
        // disposes the HttpClient the moment the task is started, so every request fails and the
        // grid fills with blank lines (#13633).
        var engine = compatible == null
            ? new LlamaCppOcr(Se.Settings.Ocr.LlamaCppOcrTimeoutMinutes)
            : LlamaCppOcr.CreateCompatible(compatible);
        var language = SelectedOllamaLanguage ?? "English";

        // Remote mode: the user's own llama-server at LlamaCppUrl, so no download or local server.
        // Its model is unknown, so the generic prompt applies instead of a curated model's (#15854).
        var selectedModel = compatible != null || Se.Settings.Ocr.LlamaCppUseRemoteServer ? null : SelectedLlamaCppOcrModel?.Model;
        var prompt = LlamaCppServerManager.ResolveOcrPrompt(selectedModel, Se.Settings.Ocr.LlamaCppOcrPrompt);

        _ = Task.Run(async () =>
        {
            var url = LlamaCppOcr.CompleteRemoteUrl(LlamaCppUrl);
            var modelName = "glmocr";
            try
            {
                if (selectedModel != null)
                {
                    var ready = await Dispatcher.UIThread.InvokeAsync(EnsureLlamaCppOcrReady);
                    if (!ready)
                    {
                        PauseOcr();
                        return;
                    }

                    url = LlamaCppServerManager.ApiUrl;
                    modelName = Path.GetFileNameWithoutExtension(selectedModel.FileName);
                }

                for (var processedIndex = 0; processedIndex < selectedIndices.Count; processedIndex++)
                {
                    var i = selectedIndices[processedIndex];
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    UpdateOcrProgress(processedIndex + 1, selectedIndices.Count);

                    var item = OcrSubtitleItems[i];
                    var bitmap = item.GetSkBitmap();

                    OcrUiUpdates.EnqueueSelect(i);

                    var text = compatible == null
                        ? await engine.Ocr(bitmap, url, modelName, language, prompt, cancellationToken)
                        : await engine.Ocr(bitmap, compatible, language, cancellationToken);

                    // Surface a real failure (server gone, model not loaded, out of memory) instead
                    // of silently filling the grid with blank lines.
                    if (string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(engine.Error))
                    {
                        await ShowChatOcrErrorAsync(compatible, engine.Error, url, modelName);
                        return;
                    }

                    item.Text = text;

                    var unknownWordsFound = OcrFixLineAndSetText(i, item);

                    // Same prompt Tesseract's loop runs - these engines discarded the unknown
                    // words, so ticking "prompt for unknown words" did nothing for them.
                    if (DoPromptForUnknownWords && unknownWordsFound.Count > 0)
                    {
                        var keepRunningAfterPrompt = await PromptForUnknownWordsAsync(i, item);
                        if (!keepRunningAfterPrompt)
                        {
                            return;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                SeLogger.Error(ex, "Error running chat completions OCR");
                await ShowChatOcrErrorAsync(compatible, engine.Error is { Length: > 0 } e ? e : ex.Message, url, modelName);
            }
            finally
            {
                engine.Dispose();
                PauseOcr();
            }
        });
    }

    private async Task ShowChatOcrErrorAsync(SeOpenAiCompatibleOcr? compatible, string error, string url, string model)
    {
        if (Window == null || _isWindowClosed)
        {
            // No window to parent the dialog - MessageBox.Show would throw inside the
            // fire-and-forget OCR task. Keep the failure visible in the log instead.
            SeLogger.Error("Chat completions OCR failed: " + error);
            return;
        }

        await Dispatcher.UIThread.InvokeAsync(async () =>
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                compatible == null
                    ? string.Format(Se.Language.Ocr.LlamaCppOcrFailedXYZ, model, url, error)
                    : $"{compatible.Model}\n\n{error}",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error));
    }

    private void RunCrispEmbedOcr(List<int> selectedIndices, CancellationToken cancellationToken)
    {
        if (SelectedCrispEmbedBackend is not { } backend || SelectedCrispEmbedModel is not { } model)
        {
            PauseOcr();
            return;
        }

        var engine = new CrispEmbedOcr(Se.Settings.Ocr.CrispEmbedOcrTimeoutMinutes);

        _ = Task.Run(async () =>
        {
            try
            {
                ProgressText = string.Format(Se.Language.Ocr.LoadingXModel, "CrispEmbed");

                // PP-OCRv6 is a detector+recognizer pair driven through the CLI; the VLM backends
                // load once into crispembed-server.
                var started = backend.UsesTextDetector
                    ? engine.StartCliPipeline(
                        CrispEmbedEngine.GetCliExecutable(),
                        backend.GetModelPath(model.Model),
                        backend.GetDetectorPath(model.Model))
                    : await engine.StartServerAsync(
                        CrispEmbedEngine.GetServerExecutable(),
                        backend.GetModelPath(model.Model),
                        cancellationToken);

                if (!started)
                {
                    var error = engine.Error;
                    SeLogger.Error("CrispEmbed failed to start: " + error);
                    await Dispatcher.UIThread.InvokeAsync(async () =>
                    {
                        await MessageBox.Show(
                            Window!,
                            Se.Language.Ocr.CrispEmbedError,
                            string.Format(Se.Language.Ocr.CrispEmbedCouldNotStartX, error),
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                    });
                    return;
                }

                for (var processedIndex = 0; processedIndex < selectedIndices.Count; processedIndex++)
                {
                    var i = selectedIndices[processedIndex];
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    UpdateOcrProgress(processedIndex + 1, selectedIndices.Count);

                    var item = OcrSubtitleItems[i];
                    var bitmap = item.GetSkBitmap();

                    OcrUiUpdates.EnqueueSelect(i);

                    var text = await engine.Ocr(bitmap, cancellationToken);
                    item.Text = text;

                    var unknownWordsFound = OcrFixLineAndSetText(i, item);

                    // Same prompt Tesseract's loop runs - these engines discarded the unknown
                    // words, so ticking "prompt for unknown words" did nothing for them.
                    if (DoPromptForUnknownWords && unknownWordsFound.Count > 0)
                    {
                        var keepRunningAfterPrompt = await PromptForUnknownWordsAsync(i, item);
                        if (!keepRunningAfterPrompt)
                        {
                            return;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                engine.Dispose();
                PauseOcr();
            }
        });
    }

    private void RunMistralOcr(List<int> selectedIndices, CancellationToken cancellationToken)
    {
        var mistralOcr = new MistralOcr(MistralApiKey);

        _ = Task.Run(async () =>
        {
            try
            {
                for (var processedIndex = 0; processedIndex < selectedIndices.Count; processedIndex++)
                {
                    var i = selectedIndices[processedIndex];
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    UpdateOcrProgress(processedIndex + 1, selectedIndices.Count);

                    var item = OcrSubtitleItems[i];
                    var bitmap = item.GetSkBitmap();

                    OcrUiUpdates.EnqueueSelect(i);

                    var text = await mistralOcr.Ocr(bitmap, SelectedOllamaLanguage ?? "English", cancellationToken);
                    item.Text = text;

                    var unknownWordsFound = OcrFixLineAndSetText(i, item);

                    // Same prompt Tesseract's loop runs - these engines discarded the unknown
                    // words, so ticking "prompt for unknown words" did nothing for them.
                    if (DoPromptForUnknownWords && unknownWordsFound.Count > 0)
                    {
                        var keepRunningAfterPrompt = await PromptForUnknownWordsAsync(i, item);
                        if (!keepRunningAfterPrompt)
                        {
                            return;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                PauseOcr();
            }
        });
    }

    private void RunGoogleVisionOcr(List<int> selectedIndices, CancellationToken cancellationToken)
    {
        var engine = new GoogleVisionOcr();

        _ = Task.Run(async () =>
        {
            try
            {
                for (var processedIndex = 0; processedIndex < selectedIndices.Count; processedIndex++)
                {
                    var i = selectedIndices[processedIndex];
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    UpdateOcrProgress(processedIndex + 1, selectedIndices.Count);

                    var item = OcrSubtitleItems[i];
                    var bitmap = item.GetSkBitmap();

                    OcrUiUpdates.EnqueueSelect(i);

                    var text = await engine.Ocr(bitmap, GoogleVisionApiKey, SelectedGoogleVisionLanguage?.Code ?? "en", cancellationToken);
                    item.Text = text;

                    var unknownWordsFound = OcrFixLineAndSetText(i, item);

                    // Same prompt Tesseract's loop runs - these engines discarded the unknown
                    // words, so ticking "prompt for unknown words" did nothing for them.
                    if (DoPromptForUnknownWords && unknownWordsFound.Count > 0)
                    {
                        var keepRunningAfterPrompt = await PromptForUnknownWordsAsync(i, item);
                        if (!keepRunningAfterPrompt)
                        {
                            return;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                PauseOcr();
            }
        });
    }

    private void RunAppleVisionOcr(List<int> selectedIndices, CancellationToken cancellationToken)
    {
        var languageCode = SelectedAppleVisionLanguage?.Code ?? string.Empty;

        // async so the unknown-word prompt can be awaited, like every other engine loop
        _ = Task.Run(async () =>
        {
            try
            {
                for (var processedIndex = 0; processedIndex < selectedIndices.Count; processedIndex++)
                {
                    var i = selectedIndices[processedIndex];
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    UpdateOcrProgress(processedIndex + 1, selectedIndices.Count);

                    var item = OcrSubtitleItems[i];
                    var bitmap = item.GetSkBitmap();

                    OcrUiUpdates.EnqueueSelect(i);

                    item.Text = AppleVisionOcr.Ocr(bitmap, languageCode, fast: false, cancellationToken);

                    var unknownWordsFound = OcrFixLineAndSetText(i, item);

                    // Same prompt Tesseract's loop runs - these engines discarded the unknown
                    // words, so ticking "prompt for unknown words" did nothing for them.
                    if (DoPromptForUnknownWords && unknownWordsFound.Count > 0)
                    {
                        var keepRunningAfterPrompt = await PromptForUnknownWordsAsync(i, item);
                        if (!keepRunningAfterPrompt)
                        {
                            return;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                PauseOcr();
            }
        }, cancellationToken);
    }

    private async Task<bool> CheckAndDownloadTesseract()
    {
        if (OperatingSystem.IsWindows())
        {
            var tesseractExe = Path.Combine(Se.TesseractFolder, "tesseract.exe");
            var isOutdated = TesseractDownloadService.IsWindowsBuildOutdated();
            var isInstalled = File.Exists(tesseractExe);
            if (isInstalled && !isOutdated)
            {
                return true;
            }

            var answer = await MessageBox.Show(
                Window!,
                isOutdated ? string.Format(Se.Language.General.UpdateXQuestion, "Tesseract OCR") : string.Format(Se.Language.General.DownloadXQuestion, "Tesseract OCR"),
                isOutdated
                    ? Environment.NewLine + string.Format(Se.Language.Ocr.NewerTesseractXAvailable, TesseractDownloadService.WindowsVersion)
                    : Environment.NewLine + string.Format(Se.Language.General.XRequiresDownloadingYUseZ, "Tesseract", "Tesseract OCR", "Tesseract OCR"),
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);

            if (answer != MessageBoxResult.Yes)
            {
                // Declining an update must not break OCR - keep running the installed build.
                if (isInstalled)
                {
                    TesseractDownloadService.DeclineWindowsUpdate();
                    return true;
                }

                return false;
            }

            await _windowService.ShowDialogAsync<DownloadTesseractWindow, DownloadTesseractViewModel>(Window!);

            return File.Exists(tesseractExe);
        }

        try
        {
            var fileName = TesseractOcr.GetExecutablePath();
            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = "--version",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                }
            };

            process.Start();
            process.WaitForExit(2000); // Wait max 2 seconds

            if (process.ExitCode == 0)
            {
                return true;
            }
        }
        catch
        {
            // ignore
        }

        if (OperatingSystem.IsMacOS())
        {
            await MessageBox.Show(
                Window!,
                Se.Language.Ocr.PleaseInstallTesseract,
                Environment.NewLine + string.Format(Se.Language.Ocr.TesseractNotDetectedExampleX, "´brew install tesseract´"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        if (OperatingSystem.IsLinux())
        {
            await MessageBox.Show(
                Window!,
                Se.Language.Ocr.PleaseInstallTesseract,
                Environment.NewLine + string.Format(Se.Language.Ocr.TesseractNotDetectedExampleX, "´sudo apt install tesseract-ocr´ / ´sudo pacman -S tesseract´"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        return false;
    }

    private async Task<bool> TesseractModelDownload()
    {
        var result =
            await _windowService.ShowDialogAsync<DownloadTesseractModelWindow, DownloadTesseractModelViewModel>(Window!);

        LoadActiveTesseractDictionaries();
        if (result.OkPressed)
        {
            var item = TesseractDictionaryItems.FirstOrDefault(p =>
                p.Code == result.SelectedTesseractDictionaryItem?.Code);
            SelectedTesseractDictionaryItem = item ?? TesseractDictionaryItems.FirstOrDefault();
            return true;
        }

        return false;
    }

    private void LoadActiveTesseractDictionaries()
    {
        TesseractDictionaryItems.Clear();

        var folder = Se.TesseractModelFolder;
        if (!Directory.Exists(folder))
        {
            return;
        }

        var allDictionaries = TesseractDictionary.List();
        var items = new List<TesseractDictionary>();
        foreach (var file in Directory.GetFiles(folder, "*.traineddata"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (name == "osd")
            {
                continue;
            }

            var dictionary = allDictionaries.FirstOrDefault(p => p.Code == name);
            items.Add(dictionary ?? new TesseractDictionary { Code = name, Name = name, Url = string.Empty });
        }

        TesseractDictionaryItems.AddRange(items.OrderBy(p => p.ToString()));
    }

    internal void SubtitleGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.I && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            ToggleItalic();
            e.Handled = true; // prevent further handling if needed
        }
        else if (e.Key == Key.P && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = true; // prevent further handling if needed
            Dispatcher.UIThread.Post(async void () => { await ViewSelectedImage(); });
        }
        else if ((e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None) ||
                 (OperatingSystem.IsMacOS() && e.Key == Key.Back && e.KeyModifiers == KeyModifiers.Meta)) // Mac keyboards have no forward Delete - same keys as the main grid
        {
            e.Handled = true; // prevent further handling if needed
            _ = DeleteSelectedLines();
        }
        else if (e.Key == Key.I && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            e.Handled = true;
            CommandInspectLine();
        }
    }

    internal void TextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.I && e.KeyModifiers == KeyModifiers.Control && sender is TextBox textBox)
        {
            e.Handled = true;
            TextBoxTagToggler.ToggleTag(new TextBoxWrapper(textBox), "i", isAssa: false);
        }
    }

    /// <summary>
    /// Ctrl+mouse wheel over the grid zooms the image thumbnails, like Ctrl+plus/minus.
    /// Attached as a tunnel handler so the grid's ScrollViewer doesn't scroll as well.
    /// </summary>
    internal void SubtitleGridPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (e.Delta.Y == 0 || !(e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta)))
        {
            return;
        }

        e.Handled = true;
        ZoomImages(e.Delta.Y > 0);
    }

    private void ZoomImages(bool zoomIn)
    {
        // TableView rows auto-size to their content, so changing the bound
        // Image Max sizes re-measures the rows - no explicit RowHeight needed.
        if (zoomIn && ImageMaxHeight < 300)
        {
            ImageMaxHeight *= 1.1;
            ImageMaxWidth *= 1.1;
        }
        else if (!zoomIn && ImageMaxHeight > 50)
        {
            ImageMaxHeight *= 0.9;
            ImageMaxWidth *= 0.9;
        }
    }

    internal void SubtitleGridDoubleTapped()
    {
        CommandInspectLine();
    }

    private bool CommandInspectLine()
    {
        var engine = SelectedOcrEngine;
        if (engine == null)
        {
            return false;
        }

        if (engine.EngineType == OcrEngineType.nOcr || engine.EngineType == OcrEngineType.BinaryImageCompare)
        {
            Dispatcher.UIThread.Post(async void () => { await InspectLine(); });
        }

        return true;
    }

    internal void OnKeyDown(KeyEventArgs e)
    {
        if (HandleFindReplaceKeys(e))
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
        }
        else if (e.Key == Key.G && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = true; // prevent further handling if needed
            Dispatcher.UIThread.Post(async void () => { await ShowGoToLine(); });
        }
        else if ((e.Key == Key.Add || e.Key == Key.OemPlus) && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = true;
            ZoomImages(true);
        }
        else if ((e.Key == Key.Subtract || e.Key == Key.OemMinus) && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = true;
            ZoomImages(false);
        }
        else if ((e.Key == Key.D0 || e.Key == Key.NumPad0) && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = true;
            ImageMaxHeight = DefaultImageMaxHeight;
            ImageMaxWidth = DefaultImageMaxWidth;
        }
        else if (e.Key == Key.V && e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            if (SubtitleGrid?.SelectedItems?.Count > 1)
            {
                e.Handled = true;
                Dispatcher.UIThread.Post(async void () => { await FillSelectedLinesWithClipboard(); });
            }
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/ocr");
        }
    }

    private bool TrackChanged()
    {
        return true;
    }

    // Coalesced per-line UI feedback during OCR (#13885) - see CoalescedUiUpdateQueue. Data
    // updates (line text, fix results, unknown-word rows) are all applied in order; selection
    // and progress are latest-wins. Flushed directly before any modal that reads line text
    // (unknown-word prompt, add-character windows) and from OK, so dialogs and the final
    // subtitle never see a half-flushed queue.
    private CoalescedUiUpdateQueue OcrUiUpdates { get; }

    private void ApplyOcrUiProgress(double value, string text)
    {
        ProgressValue = value;
        ProgressText = text;
    }

    private void ApplyOcrUiSelect(int selectIndex)
    {
        if (selectIndex >= OcrSubtitleItems.Count)
        {
            return;
        }

        SelectedOcrSubtitleItem = OcrSubtitleItems[selectIndex];
        SubtitleGrid.SelectedIndex = selectIndex;
        Dispatcher.UIThread.Post(() => SubtitleGrid.ScrollIntoView(selectIndex), DispatcherPriority.Background);
    }

    internal async void SelectAndScrollToRow(int index)
    {
        if (index < 0 || index >= OcrSubtitleItems.Count)
        {
            return;
        }

        lock (_scrollLock)
        {
            _pendingScrollIndex = index;
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            int indexToScroll;
            lock (_scrollLock)
            {
                indexToScroll = _pendingScrollIndex;
                _pendingScrollIndex = -1;
            }

            // Only execute if this is the latest scroll request
            if (indexToScroll >= 0 && indexToScroll < OcrSubtitleItems.Count)
            {
                SelectedOcrSubtitleItem = OcrSubtitleItems[indexToScroll];
                SubtitleGrid.SelectedIndex = indexToScroll;

                // Post ScrollIntoView as a second background task so it runs after
                // the grid has processed the selection change and updated its layout.
                Dispatcher.UIThread.Post(
                    () => SubtitleGrid.ScrollIntoView(indexToScroll),
                    DispatcherPriority.Background);
            }
        }, DispatcherPriority.Background);
    }

    partial void OnIsOcrRunningChanged(bool value)
    {
        if (value)
        {
            return;
        }

        // When OCR stops, the last per-line scroll may have run before that row's
        // text/image finished layout, leaving the selected row just outside the
        // viewport. ContextIdle runs below Background, i.e. after any pending
        // SelectAndScrollToRow work and the layout passes it triggers; the second
        // pass corrects drift from rows realized at estimated heights.
        Dispatcher.UIThread.Post(() =>
        {
            ScrollSelectedRowIntoView();
            Dispatcher.UIThread.Post(ScrollSelectedRowIntoView, DispatcherPriority.ContextIdle);
        }, DispatcherPriority.ContextIdle);
    }

    private void ScrollSelectedRowIntoView()
    {
        var selected = SelectedOcrSubtitleItem;
        var index = selected != null ? OcrSubtitleItems.IndexOf(selected) : -1;
        if (index >= 0)
        {
            SubtitleGrid.ScrollIntoView(index);
        }
    }

    private void SetOcrSubtitleItems()
    {
        _allOcrSubtitleItems = _ocrSubtitle!.MakeOcrSubtitleItems();
        if (_preProcessingSettings == null)
        {
            var saved = LoadPreProcessingSettings();
            if (saved.IsActive)
            {
                _preProcessingSettings = saved;
            }
        }

        if (_preProcessingSettings != null)
        {
            foreach (var item in _allOcrSubtitleItems)
            {
                item.PreProcessingSettings = _preProcessingSettings;
            }
        }

        UpdateImagePreProcessingStatus();
        var forcedCount = _allOcrSubtitleItems.Count(p => p.IsForced);
        HasForcedSubtitles = forcedCount > 0;
        ForcedCountText = string.Format(Se.Language.Ocr.XForced, forcedCount);
        ForcedCountHint = string.Format(Se.Language.Ocr.XOfYLinesFlaggedForced, forcedCount, _allOcrSubtitleItems.Count);
        OcrSubtitleItems = new ObservableCollection<OcrSubtitleItem>(_allOcrSubtitleItems);

        // New source, new glyph-height statistics (Blu-ray fonts are much larger than DVD's,
        // so the pre-adaptation fallback differs - SE 4's 25 vs 12).
        _lineHeightTracker = new OcrLineHeightTracker
        {
            FallbackMinLineHeight = _ocrSubtitle is OcrSubtitleBluRay or OcrSubtitleMkvBluRay ? 25 : 12,
        };
        _nOcrSpaceDetector = new NOcrSpaceDetector();
    }

    partial void OnShowOnlyForcedChanged(bool value)
    {
        if (_allOcrSubtitleItems.Count == 0)
        {
            return;
        }

        var selected = SelectedOcrSubtitleItem;
        OcrSubtitleItems.Clear();
        OcrSubtitleItems.AddRange(value ? _allOcrSubtitleItems.Where(p => p.IsForced) : _allOcrSubtitleItems);

        var index = selected != null ? OcrSubtitleItems.IndexOf(selected) : -1;
        SelectAndScrollToRow(index >= 0 ? index : 0);
    }

    public void Initialize(List<BluRaySupParser.PcsData> subtitles, string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, fileName);
        _ocrSubtitle = new OcrSubtitleBluRay(subtitles);
        SetOcrSubtitleItems();
        AutoDetectSourceLanguage();
    }

    public void Initialize(List<VobSubMergedPack> vobSubMergedPackList, List<SKColor> palette, string vobSubFileName, string? languageCode = null)
    {
        _sourceFileName = vobSubFileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, vobSubFileName);
        _ocrSubtitle = new OcrSubtitleVobSub(vobSubMergedPackList, palette);
        SetOcrSubtitleItems();
        IsVobSubVisible = true;
        ApplyStoredVobSubColors();
        AutoDetectSourceLanguage(languageCode);
    }

    public void Initialize(Trak mp4SubtitleTrack, List<Paragraph> paragraphs, string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, fileName);
        _ocrSubtitle = new OcrSubtitleMp4VobSub(mp4SubtitleTrack, paragraphs);
        SetOcrSubtitleItems();
        AutoDetectSourceLanguage(mp4SubtitleTrack.Mdia?.Mdhd?.Iso639ThreeLetterCode);
    }

    public void Initialize(List<VobSubMergedPack> mergedVobSubPacks, List<SKColor> palette, MatroskaTrackInfo matroskaSubtitleInfo, string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, fileName);
        _ocrSubtitle = new OcrSubtitleVobSub(mergedVobSubPacks, palette);
        SetOcrSubtitleItems();
        IsVobSubVisible = true;
        ApplyStoredVobSubColors();
        AutoDetectSourceLanguage(matroskaSubtitleInfo.Language);
    }

    public void Initialize(MatroskaTrackInfo matroskaSubtitleInfo, Subtitle subtitle, List<DvbSubPes> subtitleImages, string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, fileName);
        _ocrSubtitle = new OcrSubtitleMkvDvb(matroskaSubtitleInfo, subtitle, subtitleImages);
        SetOcrSubtitleItems();
        AutoDetectSourceLanguage(matroskaSubtitleInfo.Language);
    }

    public void Initialize(MatroskaTrackInfo matroskaSubtitleInfo, List<BluRaySupParser.PcsData> pcsDataList, string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, fileName);
        _ocrSubtitle = new OcrSubtitleMkvBluRay(matroskaSubtitleInfo, pcsDataList);
        SetOcrSubtitleItems();
        AutoDetectSourceLanguage(matroskaSubtitleInfo.Language);
    }

    public void Initialize(IList<IBinaryParagraphWithPosition> list, string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, fileName);
        _ocrSubtitle = new OcrSubtitleIBinaryParagraph(list);
        SetOcrSubtitleItems();
        AutoDetectSourceLanguage();
    }

    public void InitializeBdn(Subtitle subtitle, string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, fileName);
        _ocrSubtitle = new OcrSubtitleBdn(subtitle, fileName);
        SetOcrSubtitleItems();
        AutoDetectSourceLanguage();
    }

    public void InitializeWebVtt(Subtitle subtitle, string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, fileName);
        _ocrSubtitle = new OcrSubtitleWebVttImages(subtitle, fileName);
        SetOcrSubtitleItems();
        AutoDetectSourceLanguage();
    }

    public void InitializeSpDvdSup(string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, fileName);
        _ocrSubtitle = new OcrSubtitleSpDvdSupImages(fileName);
        SetOcrSubtitleItems();
        AutoDetectSourceLanguage();
    }

    public void InitializeUmdVideo(List<UmdVideoSubtitle> pictures, string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, fileName);
        _ocrSubtitle = new OcrSubtitleUmdVideo(pictures);
        SetOcrSubtitleItems();
        AutoDetectSourceLanguage();
    }

    public void InitializeHdDvdSup(string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, fileName);
        _ocrSubtitle = new OcrSubtitleHdDvdSup(fileName);
        SetOcrSubtitleItems();
        AutoDetectSourceLanguage();
    }

    internal void Initialize(List<TransportStreamSubtitle> subtitles, string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, fileName);
        _ocrSubtitle = new OcrSubtitleTransportStream(subtitles);
        SetOcrSubtitleItems();
        AutoDetectSourceLanguage();
    }

    internal void Initialize(List<ImportImageItem> images)
    {
        _sourceFileName = string.Empty;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, Se.Language.General.Images);
        _ocrSubtitle = new OcrImportImage(images);
        SetOcrSubtitleItems();
    }

    internal void InitializeDivX(List<XSub> list, string fileName)
    {
        _sourceFileName = fileName;
        Title = UiUtil.FormatTitleWithFileName(Se.Language.Ocr.OcrX, "DivX");
        _ocrSubtitle = new OcrSubtitleDivX(list, fileName);
        SetOcrSubtitleItems();
        AutoDetectSourceLanguage();
    }

    internal void EngineSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        EngineSelectionChanged();
    }

    private void EngineSelectionChanged()
    {
        if (SelectedOcrEngine == null)
        {
            SelectedOcrEngine = OcrEngines.FirstOrDefault();
        }

        var et = SelectedOcrEngine?.EngineType;
        IsNOcrVisible = et == OcrEngineType.nOcr;
        IsInspectLineVisible = et == OcrEngineType.nOcr || et == OcrEngineType.BinaryImageCompare;
        IsOllamaVisible = et == OcrEngineType.Ollama;
        IsOpenAiCompatibleVisible = et == OcrEngineType.OpenAiCompatible;
        IsLlamaCppVisible = et == OcrEngineType.LlamaCpp;
        UpdateLlamaCppModeVisibility();
        IsCrispEmbedVisible = et == OcrEngineType.CrispEmbed;
        IsTesseractVisible = et == OcrEngineType.Tesseract;
        IsPaddleOcrVisible = et == OcrEngineType.PaddleOcrStandalone || et == OcrEngineType.PaddleOcrPython;
        IsAppleVisionVisible = et == OcrEngineType.AppleVision;
        IsGoogleVisionVisible = et == OcrEngineType.GoogleVision;
        IsGoogleLensVisible = et == OcrEngineType.GoogleLens || et == OcrEngineType.GoogleLensSharp;
        IsMistralOcrVisible = et == OcrEngineType.Mistral;
        IsBinaryImageCompareVisible = et == OcrEngineType.BinaryImageCompare;
        IsFallbackDatabaseVisible = IsNOcrVisible || IsBinaryImageCompareVisible;
        UpdateHasFallbackDatabase();

        if (IsNOcrVisible && NOcrDatabases.Count == 0)
        {
            foreach (var s in NOcrDb.GetDatabases(Se.OcrFolder).OrderBy(p => p))
            {
                NOcrDatabases.Add(s);
            }

            if (!string.IsNullOrEmpty(Se.Settings.Ocr.NOcrDatabase) &&
                NOcrDatabases.Contains(Se.Settings.Ocr.NOcrDatabase))
            {
                SelectedNOcrDatabase = Se.Settings.Ocr.NOcrDatabase;
            }

            if (SelectedNOcrDatabase == null)
            {
                SelectedNOcrDatabase = NOcrDb.GetDatabases(Se.OcrFolder).FirstOrDefault();
            }
        }

        if (IsTesseractVisible)
        {
            LoadActiveTesseractDictionaries();
            if (SelectedTesseractDictionaryItem == null)
            {
                SelectedTesseractDictionaryItem = TesseractDictionaryItems.FirstOrDefault(p => _sourceLanguageIso != null && p.Code == _sourceLanguageIso.ThreeLetterCode) ??
                                                  TesseractDictionaryItems.FirstOrDefault(p => p.Code == Se.Settings.Ocr.TesseractLastLanguage) ??
                                                  TesseractDictionaryItems.FirstOrDefault(p => p.Code == "eng") ??
                                                  TesseractDictionaryItems.FirstOrDefault();
            }
        }

        if (IsPaddleOcrVisible)
        {
            if (SelectedPaddleOcrLanguage == null)
            {
                SelectedPaddleOcrLanguage = PaddleOcrLanguages.FirstOrDefault(p => _sourceLanguageIso != null && p.Code == _sourceLanguageIso.TwoLetterCode) ??
                                            PaddleOcrLanguages.FirstOrDefault(p => p.Code == "en") ??
                                            PaddleOcrLanguages.FirstOrDefault();
            }
        }

        if (IsAppleVisionVisible)
        {
            if (SelectedAppleVisionLanguage == null)
            {
                // Vision's tags are BCP-47 ("en-US", "pt-BR"), so match the source language on
                // the part before the region rather than on the whole tag.
                SelectedAppleVisionLanguage =
                    AppleVisionLanguages.FirstOrDefault(p => _sourceLanguageIso != null && LanguagePartOf(p.Code) == _sourceLanguageIso.TwoLetterCode) ??
                    AppleVisionLanguages.FirstOrDefault(p => p.Code == "en-US") ??
                    AppleVisionLanguages.FirstOrDefault();
            }
        }

        if (IsGoogleVisionVisible)
        {
            if (SelectedGoogleVisionLanguage == null)
            {
                SelectedGoogleVisionLanguage = GoogleVisionLanguages.FirstOrDefault(p => p.Code == "eng") ??
                                               GoogleVisionLanguages.FirstOrDefault();
            }
        }

        if (IsLlamaCppVisible && LlamaCppOcrModels.Count == 0)
        {
            var savedModelName = Path.GetFileName(Se.Settings.Ocr.LlamaCppOcrModel ?? string.Empty);
            SelectedLlamaCppOcrModel = LlamaCppDownloadHelper.PopulateModels(LlamaCppOcrModels, LlamaCppServerManager.GetAllOcrModels(), savedModelName);
            UpdateLlamaCppOcrServerButtonText();
        }

        if (IsCrispEmbedVisible)
        {
            if (SelectedCrispEmbedBackend == null)
            {
                SelectedCrispEmbedBackend = CrispEmbedBackends.FirstOrDefault(p => p.Name == Se.Settings.Ocr.CrispEmbedBackend)
                                            ?? CrispEmbedBackends.FirstOrDefault();
            }

            if (!_crispEmbedUpdatePromptShown)
            {
                Dispatcher.UIThread.Post(async () => await CheckCrispEmbedForUpdateAsync());
            }
        }
    }

    private bool _crispEmbedUpdatePromptShown;

    /// <summary>
    /// When the CrispEmbed engine is selected and the installed build is a known-but-older
    /// release (per the .installed.sha256 sidecar), offer to download the current one - same
    /// flow as the CrispASR update prompt in the speech-to-text window.
    /// </summary>
    private async Task CheckCrispEmbedForUpdateAsync()
    {
        if (_crispEmbedUpdatePromptShown || Window == null || !CrispEmbedEngine.IsEngineInstalled())
        {
            return;
        }

        var sidecar = DownloadHashManager.TryReadSidecar(CrispEmbedEngine.GetAndCreateFolder());
        if (sidecar == null)
        {
            return;
        }

        var (key, hash) = sidecar.Value;
        if (DownloadHashManager.GetStatus(key, hash) != DownloadHashManager.UpdateStatus.UpdateAvailable)
        {
            return;
        }

        _crispEmbedUpdatePromptShown = true;

        var answer = await MessageBox.Show(
            Window,
            Se.Language.Ocr.UpdateCrispEmbedQuestion,
            Se.Language.Ocr.UpdateCrispEmbedDetailsQuestion,
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        var variant = DownloadHashManager.GetCrispEmbedVariant(key)
                      ?? (Configuration.IsRunningOnWindows ? "vulkan" : string.Empty);

        await _windowService.ShowDialogAsync<DownloadCrispEmbedWindow, DownloadCrispEmbedViewModel>(Window,
            vm => vm.InitializeEngine(variant));

        RefreshEngineCombo?.Invoke();
    }

    private bool _forceClose = false;
    private bool _isWindowClosed = false;

    internal async void OnClosing(WindowClosingEventArgs e)
    {
        if (_forceClose || e.IsProgrammatic)
        {
            // The engine loops only stop through this token: without cancelling here a
            // close mid-run kept OCRing every remaining line against a closed window.
            _isWindowClosed = true;
            _cancellationTokenSource.Cancel();
            SaveSettings();
            UiUtil.SaveWindowPosition(Window);
            return;
        }

        if (OcrSubtitleItems.Any(p => !string.IsNullOrEmpty(p.Text)))
        {
            e.Cancel = true;

            try
            {
                var result = await MessageBox.Show(
                    Window!,
                    Se.Language.Ocr.DiscardOcrResultQuestion,
                    Se.Language.Ocr.DiscardOcrResultDetaulsQuestion,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (result != MessageBoxResult.Yes)
                {
                    return;
                }
            }
            catch (Exception exception)
            {
                // async void closing handler: a throw after e.Cancel = true would
                // otherwise leave a window that can never be closed. Log and fall
                // through to force close.
                Se.LogError(exception, "OCR close prompt failed");
            }

            _forceClose = true;
            SaveSettings();
            UiUtil.SaveWindowPosition(Window);
            Window?.Close();
            return;
        }

        _isWindowClosed = true;
        _cancellationTokenSource.Cancel();
        SaveSettings();
        UiUtil.SaveWindowPosition(Window);
    }

    internal void SubtitleGridContextOpening(object? sender, EventArgs e)
    {
        ShowContextMenu = OcrSubtitleItems.Count > 0;
        HasMultipleLinesSelected = SubtitleGrid?.SelectedItems?.Count > 1;
    }

    internal void SubtitleGridSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var selectedCount = SubtitleGrid?.SelectedItems?.Count ?? 0;
        if (selectedCount == 0)
        {
            SelectionStatus = string.Empty;
        }
        else if (selectedCount == 1)
        {
            var index = SubtitleGrid?.SelectedIndex ?? -1;
            SelectionStatus = index >= 0 ? $"{index + 1}/{OcrSubtitleItems.Count}" : $"1/{OcrSubtitleItems.Count}";
        }
        else
        {
            SelectionStatus = string.Format(Se.Language.Main.XLinesSelectedOfY, selectedCount, OcrSubtitleItems.Count);
        }
    }

    [RelayCommand]
    private async Task FillSelectedLinesWithClipboard()
    {
        if (Window == null || SubtitleGrid == null)
        {
            return;
        }

        var selectedItems = SubtitleGrid.SelectedItems?.Cast<OcrSubtitleItem>().ToList() ?? new List<OcrSubtitleItem>();
        if (selectedItems.Count < 2)
        {
            return;
        }

        var text = await ClipboardHelper.GetTextAsync(Window);
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        foreach (var item in selectedItems)
        {
            item.Text = text;
            var idx = OcrSubtitleItems.IndexOf(item);
            if (idx >= 0)
            {
                item.FixResult = new OcrFixLineResult(idx, text);
            }
        }
    }

    public void DictionaryChanged()
    {
        // Must stay safe when Dictionaries is empty: this runs from the combo's SelectionChanged, which
        // fires mid-repopulate when LoadDictionaries clears the list (SelectedDictionary is null then).
        // Calling Dictionaries.First() there threw and aborted LoadDictionaries before it re-added any
        // items, leaving the Dictionary combo permanently empty after a download.
        IsDictionaryLoaded = SelectedDictionary != null && Dictionaries.IndexOf(SelectedDictionary) > 0;
    }

    internal void OnLoaded()
    {
        UiUtil.RestoreWindowPosition(Window);
        DictionaryChanged();
        Dispatcher.UIThread.Post(() =>
        {
            SubtitleGrid.Focus();
            if (OcrSubtitleItems.Count > 0)
            {
                SelectedOcrSubtitleItem = OcrSubtitleItems[0];
                SubtitleGrid.SelectedIndex = 0;
                SubtitleGrid.ScrollIntoView(0);
                TrackChanged();
            }
        });
    }

    internal void TextBoxTextChanged(object? sender, TextChangedEventArgs e)
    {
        var selected = SelectedOcrSubtitleItem;
        if (selected == null)
        {
            return;
        }

        if (selected.FixResult == null)
        {
            return;
        }

        if (selected.FixResult.GetText() == selected.Text)
        {
            return;
        }

        var idx = OcrSubtitleItems.IndexOf(selected);
        selected.FixResult = new OcrFixLineResult(idx, selected.Text);
        //TODO: spell check?
    }

    private async Task ShowGoToLine()
    {
        if (OcrSubtitleItems.Count == 0)
        {
            return;
        }

        var viewModel = await _windowService.ShowDialogAsync<GoToLineNumberWindow, GoToLineNumberViewModel>(Window!, vm =>
        {
            var idx = 1;
            if (SelectedOcrSubtitleItem != null)
            {
                idx = OcrSubtitleItems.IndexOf(SelectedOcrSubtitleItem) + 1;
            }

            vm.Initialize(idx, OcrSubtitleItems.Count);
        });

        if (viewModel is { OkPressed: true, LineNumber: >= 0 } && viewModel.LineNumber <= OcrSubtitleItems.Count)
        {
            var no = (int)viewModel.LineNumber;
            SelectAndScrollToRow(Math.Min(OcrSubtitleItems.Count - 1, no + 1));
            SelectAndScrollToRow(no - 1);
        }
    }

    internal void UnknownWordSelectionChanged()
    {
        IsUnknownWordSelected = SelectedUnknownWord != null;
        if (IsUnknownWordSelected)
        {
            UnknownWordsRemoveCurrentText = string.Format(
                Se.Language.Ocr.RemoveXFromUnknownWordsList,
                SelectedUnknownWord?.Word.FixedWord);
            UnknownWordSelectionTapped();
        }
        else
        {
            UnknownWordsRemoveCurrentText = string.Empty;
        }
    }

    internal void UnknownWordSelectionTapped()
    {
        if (SelectedUnknownWord == null)
        {
            return;
        }

        SelectAndScrollToRow(OcrSubtitleItems.IndexOf(SelectedUnknownWord.Item));
    }

    internal void AllFixesTapped()
    {
        var selection = SelectedAllFix;
        if (selection == null)
        {
            return;
        }

        SelectAndScrollToRow(selection.LineIndex);
    }

    internal void GuessUsedTapped()
    {
        var selection = SelectedAllGuess;
        if (selection == null)
        {
            return;
        }

        SelectAndScrollToRow(selection.LineIndex);
    }

    public void TextBoxPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (OperatingSystem.IsMacOS() &&
            e.KeyModifiers.HasFlag(KeyModifiers.Control) &&
            sender is Control control)
        {
            var args = new ContextRequestedEventArgs(e);
            control.RaiseEvent(args);
            e.Handled = args.Handled;
        }
    }

    internal void UnknownWordListKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true; // prevent further handling if needed
            UnknownWordSelectionTapped();
        }
    }

    private bool _subtitleGridIsLeftClick = false;
    private bool _subtitleGridIsControlPressed = false;

    internal void DataGridSubtitleMacPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _subtitleGridIsLeftClick = false;
        _subtitleGridIsControlPressed = false;

        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        if (sender is Control control)
        {
            var props = e.GetCurrentPoint(control).Properties;
            _subtitleGridIsLeftClick = props.IsLeftButtonPressed;
            _subtitleGridIsControlPressed = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        }
    }

    internal void DataGridSubtitleMacPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        if (_subtitleGridIsLeftClick && _subtitleGridIsControlPressed &&
            sender is Control { ContextFlyout: MenuFlyout menuFlyout } ctrl)
        {
            menuFlyout.ShowAt(ctrl, true);
            e.Handled = true;
        }
    }

    private (string Text, bool AlignmentAdded) GetAlignment(OcrSubtitleItem item, string? correctedText = null)
    {
        if (!HasCaptureAlignment) // Repurposed for ASSA position capture
        {
            return (item.Text, false);
        }

        var textToUse = correctedText ?? item.Text;

        try
        {
            var position = item.GetPosition();
            var screenSize = item.GetScreenSize();
            using var bitmap = item.GetSkBitmapClean(); // fresh bitmap each call; dispose to avoid a native leak

            return OcrAssaAlignment.Detect(
                bitmap, position.X, position.Y, screenSize.Width, screenSize.Height, textToUse, Se.Settings.General.WriteAn2Tag);
        }
        catch
        {
            return (item.Text, false);
        }
    }

    // The alignment logic is shared with seconv - see OcrAssaAlignment.
    internal static (string Text, bool AlignmentAdded) ApplyAlignmentTag(string text, string assaPosition, bool writeAn2Tag)
    {
        return OcrAssaAlignment.ApplyAlignmentTag(text, assaPosition, writeAn2Tag);
    }

    internal static (string Text, bool AlignmentAdded) ApplyLineAlignmentTags(List<string> lines, List<string> lineAlignments, string originalText, bool writeAn2Tag)
    {
        return OcrAssaAlignment.ApplyLineAlignmentTags(lines, lineAlignments, originalText, writeAn2Tag);
    }

    internal static string GetAssaPositionFromScreen(double relativeX, double relativeY)
    {
        return OcrAssaAlignment.GetAssaPositionFromScreen(relativeX, relativeY);
    }
}
