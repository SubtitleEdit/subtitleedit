using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.GetAudioClips;
using Nikse.SubtitleEdit.Features.Shared.PromptFilesSaved;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.EngineSettings;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.OpenRouter;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.OpenAiCompatible;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic;
using Optris.Icons.Avalonia;
using System.Net.Http;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using Nikse.SubtitleEdit.UiLogic.Media;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText;

public partial class SpeechToTextViewModel : ObservableObject
{
    [ObservableProperty] private ObservableCollection<ISpeechToTextEngine> _engines;
    [ObservableProperty] private ISpeechToTextEngine _selectedEngine;

    [ObservableProperty] private ObservableCollection<WhisperLanguage> _languages;
    [ObservableProperty] private WhisperLanguage? _selectedLanguage;

    [ObservableProperty] private ObservableCollection<SpeechToTextModelDisplay> _models;
    [ObservableProperty] private SpeechToTextModelDisplay? _selectedModel;

    [ObservableProperty] private ObservableCollection<SpeechToTextJobItem> _batchItems;
    [ObservableProperty] private SpeechToTextJobItem? _selectedBatchItem;

    [ObservableProperty] private bool _doTranslateToEnglish;
    [ObservableProperty] private bool _doAdjustTimings;
    [ObservableProperty] private bool _doPostProcessing;
    [ObservableProperty] private bool _addLanguageCodeToFileName;

    [ObservableProperty] private string _parameters;

    [ObservableProperty] private string _consoleLog;

    [ObservableProperty] private bool _isBatchMode;
    [ObservableProperty] private bool _isBatchModeVisible;
    [ObservableProperty] private bool _isSingleModeVisible;
    [ObservableProperty] private bool _isWhisperCppActive;
    [ObservableProperty] private bool _isWhisperPurfviewXxlActive;
    [ObservableProperty] private bool _isTranscribeEnabled;
    [ObservableProperty] private bool _isTranslateVisible;
    [ObservableProperty] private bool _isBackendSelectionVisible;
    [ObservableProperty] private bool _isModelSelectionVisible;
    [ObservableProperty] private bool _isModelDownloadVisible;
    [ObservableProperty] private bool _isLanguageSelectionVisible;
    [ObservableProperty] private bool _isWhisperCppSelected;
    [ObservableProperty] private ObservableCollection<ISpeechToTextEngine> _whisperCppBackends;
    [ObservableProperty] private ISpeechToTextEngine? _selectedWhisperCppBackend;
    [ObservableProperty] private bool _isCrispAsrSelected;
    [ObservableProperty] private ObservableCollection<CrispAsrEngineBase> _crispAsrBackends;
    [ObservableProperty] private CrispAsrEngineBase? _selectedCrispAsrBackend;
    [ObservableProperty] private bool _isForcedAlignerVisible;
    [ObservableProperty] private bool _doIsolateSpeech;
    [ObservableProperty] private bool _doDetectSpeakers;
    [ObservableProperty] private bool _isDetectSpeakersVisible;
    [ObservableProperty] private bool _isVadVisible;
    [ObservableProperty] private ObservableCollection<CrispAsrVadOption> _vadOptions;
    [ObservableProperty] private CrispAsrVadOption _selectedVadOption;
    [ObservableProperty] private ObservableCollection<ForcedAlignerOption> _forcedAligners;
    [ObservableProperty] private ForcedAlignerOption? _selectedForcedAligner;
    [ObservableProperty] private double _progressOpacity;

    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private string _progressText;
    [ObservableProperty] private string _elapsedText;
    [ObservableProperty] private string _estimatedText;
    [ObservableProperty] private bool _isReDownloadVisible;
    [ObservableProperty] private string _reDownloadText;

    [ObservableProperty] private bool _isEngineDownloadButtonVisible;
    [ObservableProperty] private bool _isEngineSettingsButtonVisible;
    [ObservableProperty] private string _engineDownloadHint;

    [ObservableProperty] private bool _isOpenAiCompatibleSttVisible;
    [ObservableProperty] private bool _isAdvancedSettingsVisible = true;
    [ObservableProperty] private string? _openAiCompatibleSttUrl;
    [ObservableProperty] private string? _openAiCompatibleSttApiKey;
    [ObservableProperty] private string? _openAiCompatibleSttModel;
    [ObservableProperty] private string? _openAiCompatibleSttLanguage;
    [ObservableProperty] private int _openAiCompatibleSttTimeoutSeconds;
    [ObservableProperty] private decimal _openAiCompatibleSttTemperature;
    [ObservableProperty] private string? _openAiCompatibleSttPrompt;
    [ObservableProperty] private string? _openAiCompatibleSttExtraHeaders;
    [ObservableProperty] private bool _openAiCompatibleSttStream;
    [ObservableProperty] private string _openAiCompatibleSttAudioFormat = "mp3";
    public ObservableCollection<string> OpenAiCompatibleSttAudioFormats { get; } = new(new[] { "mp3", "m4a", "webm", "wav" });

    [ObservableProperty] private bool _isOpenRouterSttVisible;
    [ObservableProperty] private string? _openRouterSttApiKey;
    [ObservableProperty] private string? _openRouterSttModel;
    [ObservableProperty] private string? _openRouterSttLanguage;
    [ObservableProperty] private decimal _openRouterSttTemperature;
    [ObservableProperty] private string? _openRouterSttPrompt;
    [ObservableProperty] private int _openRouterSttTimeoutSeconds;

    [ObservableProperty] private bool _isDashScopeSttVisible;
    [ObservableProperty] private string? _dashScopeSttApiKey;
    [ObservableProperty] private string? _dashScopeSttModel;
    [ObservableProperty] private string? _dashScopeSttLanguage;
    [ObservableProperty] private string _dashScopeSttRegion = "international";
    [ObservableProperty] private bool _dashScopeSttEnableWords;
    [ObservableProperty] private int _dashScopeSttTimeoutSeconds;
    public ObservableCollection<string> DashScopeSttRegions { get; } = new(new[] { "international", "china" });

    [ObservableProperty] private bool _isAzureSttVisible;
    [ObservableProperty] private string? _azureSttApiKey;
    [ObservableProperty] private string? _azureSttRegion;
    [ObservableProperty] private string? _azureSttModel;
    [ObservableProperty] private string? _azureSttLanguage;
    [ObservableProperty] private bool _azureSttDiarization;
    [ObservableProperty] private string? _azureSttPhraseList;
    [ObservableProperty] private int _azureSttTimeoutSeconds;
    public ObservableCollection<string> AzureSttModels { get; } = new(new[] { "MAI-Transcribe-2.5", "MAI-Transcribe-2", "standard" });

    [ObservableProperty] private bool _isGoogleCloudSttVisible;
    [ObservableProperty] private string? _googleCloudSttKeyFile;
    [ObservableProperty] private string? _googleCloudSttRegion;
    [ObservableProperty] private string? _googleCloudSttModel;
    [ObservableProperty] private string? _googleCloudSttLanguage;
    [ObservableProperty] private int _googleCloudSttTimeoutSeconds;
    [ObservableProperty] private string? _googleCloudSttProjectId;
    [ObservableProperty] private string? _googleCloudSttBucketName;
    [ObservableProperty] private bool _googleCloudSttDynamicBatching;

    public Window? Window { get; set; }

    public bool OkPressed { get; private set; }
    public Subtitle TranscribedSubtitle { get; private set; }
    public List<AudioClip> ResultAudioClips { get; private set; }
    public string? LastBatchSubtitleFileName { get; private set; }
    // Two views host the console log — the batch-mode grid layout and the single-mode
    // standalone TextBox. Only one is visible at a time, so we track both and tail
    // both in LogToConsole; otherwise the hidden one's reference can shadow the
    // visible one and the user sees the log freeze at the top.
    public TextBox TextBoxConsoleLogBatch { get; internal set; }
    public TextBox TextBoxConsoleLogSingle { get; internal set; }
    public Button? CopyConsoleLogButton { get; internal set; }
    public TableView BatchGrid { get; internal set; }

    private bool _unknownArgument;
    private bool _cudaOutOfMemory;
    private bool _cudaComputeTypeNotSupported;
    private bool _torchWithoutCuda;
    private bool _incompleteModel;
    private string? _missingSharedLibrary;

    // Crisp ASR VAD state for the empty-result retry (#13911): whether the run that just
    // finished passed --vad, and whether it is itself the retry that leaves --vad off.
    private bool _crispAsrVadWasUsed;
    private bool _crispAsrVadSuppressed;
    private bool _loadedFromStdOut;
    private SpeechToTextQualityReport? _qualityReport;
    private string? _videoFileName;
    private string _audioFileName = string.Empty;
    private int _audioTrackNumber;

    // The file _audioTrackNumber was picked from. A stream index only means anything in its own
    // file, and batch mode reuses this view model for other videos - see GetFfmpegProcess.
    private string? _audioTrackVideoFileName;
    private readonly List<string> _filesToDelete = new();
    private string? _sttTempFolder;
    private readonly ConcurrentQueue<string> _outputText = new();

    /// <summary>The CUDA-fell-back-to-CPU warning (#17216) is shown once per app session.</summary>
    private static bool _crispAsrGpuFallbackShown;
    private long _startTicks = 0;
    private long _runStartTicks;
    private double _endSeconds;
    private double _showProgressPct = -1;
    private readonly VideoInfo _videoInfo = new();
    private bool _abort;
    private CancellationTokenSource? _openAiCts;

    /// <summary>
    /// Language code reported by an online STT provider for the current run.
    /// Post-processing needs a language, and online engines have no entry in the
    /// shared language dropdown — so when the user leaves the per-engine hint
    /// empty (auto-detect), this is what keeps merge/split/line-breaking from
    /// being skipped entirely (issue #12860).
    /// </summary>
    private string? _onlineDetectedLanguage;

    private readonly List<ResultText> _resultList = new();
    private bool _useCenterChannelOnly;

    private readonly Regex _timeRegexShort =
        new(@"^\[\d\d:\d\d[\.,]\d\d\d --> \d\d:\d\d[\.,]\d\d\d\]", RegexOptions.Compiled);

    private readonly Regex _timeRegexLong =
        new(@"^\[\d\d:\d\d:\d\d[\.,]\d\d\d --> \d\d:\d\d:\d\d[\.,]\d\d\d]", RegexOptions.Compiled);

    private static readonly Regex WhisperProgress = new(@"^\s*(\d{1,3})%\s*\|", RegexOptions.Compiled);

    private static readonly Regex FfmpegProgressTime = new(@"\btime=(\d+:\d\d:\d\d(?:\.\d+)?)", RegexOptions.Compiled);

    // OSC strings end in BEL or ST. CSI sequences (e.g. console colors) end in a final byte.
    // Faster-Whisper-XXL also emits a standalone BEL when transcription finishes.
    private static readonly Regex TerminalSequence = new(
        @"\x1b\](?<command>\d*);(?<value>[^\x07\x1b]*)(?:\x07|\x1b\\)|\x1b\[[0-?]*[ -/]*[@-~]|\x07",
        RegexOptions.Compiled);

    // whisper.cpp --print-progress; the function-name prefix differs between versions (#15836).
    private static readonly Regex WhisperCppProgressRegex =
        new(@"^\s*whisper_\w+:\s*progress\s*=\s*(\d+(?:\.\d+)?)\s*%", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // WhisperX (verbose, its default) prints one "Transcript: [1101.31 --> 1130.774]  text" line
    // per VAD chunk as it is decoded, with plain seconds rather than a time code.
    private static readonly Regex WhisperXTranscriptRegex =
        new(@"^Transcript: \[(\d+(?:\.\d+)?) --> (\d+(?:\.\d+)?)\]", RegexOptions.Compiled);

    // Sentence chunks with trailing terminator (+ closing quotes/brackets), or a
    // final unterminated tail. Latin (. ! ?) and CJK (。！？…) terminators.
    private static readonly Regex SentenceRegex =
        new(@"[^.!?。！？…]*[.!?。！？…]+[""'”’)\]]*\s*|[^.!?。！？…]+$", RegexOptions.Compiled);
    private readonly System.Timers.Timer _timerWhisper = new();
    private Process _whisperProcess = new();
    private Process? _audioExtractProcess;
    private readonly System.Timers.Timer _timerAudioExtract = new();
    private volatile bool _windowClosing;
    // Held while a transcription runs, so a long (batch) run is not cut short by the machine
    // idling into sleep (#15552). Driven by IsTranscribeEnabled, which every end-of-run path resets.
    private readonly SleepInhibitorScope _sleepInhibitor = new(Se.Language.Video.AudioToText.Title);
    private Stopwatch _sw = new();
    private StringBuilder _ffmpegLog = new();
    private bool _skipChangedAudio;
    private readonly Lock _lockObj = new();
    private int _batchIndex = -1;
    private IList<SpeechToTextJobItem> _jobItems = new List<SpeechToTextJobItem>(); // items for the current run: aliases BatchItems in batch mode, a standalone single item otherwise
    private string _error;
    private List<AudioClip>? _audioClips;
    private bool _audioClipsAutoStart;
    // "Retry failed" for audio clips (#15497): the next batch run only takes the clips that
    // did not get a transcription, so the ones that did are neither redone nor lost.
    private bool _retryFailedClipsOnly;
    private string _qwen3AsrOutputJsonPath = string.Empty;
    private int? _engineExitCode;

    private readonly IWindowService _windowService;
    private readonly IFileHelper _fileHelper;
    private readonly IFolderHelper _folderHelper;
    private string? _batchOutputFolder;
    private bool _isUpdatingWhisperCppBackend;
    private bool _isUpdatingCrispAsrBackend;
    private bool _keepDetectSpeakersSetting;
    private static bool _crispAsrUpdatePromptShown;
    private static bool _whisperCppUpdatePromptShown;
    private static bool _qwen3AsrCppUpdatePromptShown;
    private static bool _whisperXUpdatePromptShown;

    /// <summary>
    /// Hook the view wires up so the engine combobox can re-evaluate its install-status dots
    /// after a re-download. The combo's <c>FuncDataTemplate</c> snapshots the install state when
    /// each row is realised, so without an explicit refresh the dot stays on its old colour
    /// (typically amber) even though the sidecar now reports up-to-date.
    /// </summary>
    public Action? RefreshEngineCombo { get; set; }

    public SpeechToTextViewModel(IWindowService windowService, IFileHelper fileHelper, IFolderHelper folderHelper)
    {
        _windowService = windowService;
        _fileHelper = fileHelper;
        _folderHelper = folderHelper;

        // CrispASR first: it is the default engine (SeAudioToText.WhisperChoice) and hosts most models.
        Engines = [new CrispAsrEngine(), new WhisperCppEngine()];
        if (OperatingSystem.IsWindows())
        {
            Engines.Add(new WhisperEnginePurfviewFasterWhisperXxl());
            Engines.Add(new WhisperEngineConstMe());
        }
        else if (OperatingSystem.IsLinux() &&
                 RuntimeInformation.ProcessArchitecture == Architecture.X64)
        {
            // Purfview only ships Windows and Linux x86_64 builds - there is no Linux ARM64
            // binary, so don't offer the engine on Linux ARM (it could only fail to run).
            Engines.Add(new WhisperEnginePurfviewFasterWhisperXxl());
        }

        if (OperatingSystem.IsWindows() ||
            (OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64) ||
            (OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64))
        {
            Engines.Add(new WhisperEngineCTranslate2());
        }

        // Same platform/architecture support as the standalone build published at
        // https://github.com/muaz978/subtitleedit-whisperx-standalone - only builds for
        // Windows x64 (not ARM64, which would silently get a mismatched x64 binary).
        if ((OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64) ||
            (OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64) ||
            (OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture == Architecture.X64))
        {
            Engines.Add(new WhisperEngineWhisperX());
        }

        Engines.Add(new WhisperEngineOpenAi());

        // Add OpenAI Compatible STT engine (available on all platforms)
        Engines.Add(new OpenAiCompatibleSttEngine());

        // Online STT services reachable on all platforms
        Engines.Add(new OpenRouterSttEngine());
        Engines.Add(new DashScopeQwen3SttEngine());
        Engines.Add(new GoogleCloudSttEngine());
        Engines.Add(new AzureSttEngine());

        if (OperatingSystem.IsWindows() ||
            OperatingSystem.IsLinux() ||
            OperatingSystem.IsMacOS())
        {
            Engines.Add(new Qwen3AsrCppEngine());
        }

        SelectedEngine = Engines[0];

        Languages = new ObservableCollection<WhisperLanguage>(GetEngineLanguages(GetEffectiveSelectedEngine()));

        // Restore the last-used language (SE4 behavior, #11744) - EngineChanged keeps the
        // current selection on engine switches, so the initial selection must already be the
        // remembered one, not the English default.
        var savedLanguageCode = Se.Settings.Tools.AudioToText.WhisperLanguageCode;
        SelectedLanguage = (string.IsNullOrEmpty(savedLanguageCode)
                               ? null
                               : Languages.FirstOrDefault(p => p.Code == savedLanguageCode))
                           ?? PickDefaultLanguage(Languages);

        Models = new ObservableCollection<SpeechToTextModelDisplay>();

        BatchItems = new ObservableCollection<SpeechToTextJobItem>();
        WhisperCppBackends = new ObservableCollection<ISpeechToTextEngine>();
        CrispAsrBackends = new ObservableCollection<CrispAsrEngineBase>();
        ForcedAligners = new ObservableCollection<ForcedAlignerOption>();
        VadOptions = new ObservableCollection<CrispAsrVadOption>(CrispAsrVadModel.Options);
        SelectedVadOption = CrispAsrVadModel.Get(Se.Settings.Tools.AudioToText.CrispAsrVad);

        ResultAudioClips = new List<AudioClip>();

        IsTranscribeEnabled = true;
        IsTranslateVisible = IsTranslateAvailable(GetEffectiveSelectedEngine());
        IsBackendSelectionVisible = false;
        IsModelSelectionVisible = true;
        IsModelDownloadVisible = true;
        IsWhisperCppSelected = false;
        IsCrispAsrSelected = false;
        Parameters = string.Empty;
        ConsoleLog = string.Empty;
        ProgressText = string.Empty;
        ElapsedText = string.Empty;
        EstimatedText = string.Empty;
        TranscribedSubtitle = new Subtitle();
        TextBoxConsoleLogBatch = new TextBox();
        TextBoxConsoleLogSingle = new TextBox();
        BatchGrid = new TableView();
        ReDownloadText = string.Empty;
        EngineDownloadHint = string.Empty;
        _audioTrackNumber = -1;
        _error = string.Empty;

        LoadSettings();

        _timerWhisper.Interval = 100;
        _timerWhisper.Elapsed += OnTimerWhisperOnElapsed;

        _timerAudioExtract.Interval = 100;
        _timerAudioExtract.Elapsed += OnTimerAudioExtractOnElapsed;
    }

    private void LoadSettings()
    {
        DoTranslateToEnglish = false;
        DoAdjustTimings = Se.Settings.Tools.AudioToText.WhisperAutoAdjustTimings;
        DoPostProcessing = Se.Settings.Tools.AudioToText.PostProcessing;
        DoIsolateSpeech = Se.Settings.Tools.AudioToText.CrispAsrIsolateSpeech;
        DoDetectSpeakers = Se.Settings.Tools.AudioToText.CrispAsrDetectSpeakers;
        AddLanguageCodeToFileName = Se.Settings.Tools.AudioToText.WhisperAddLanguageCodeToFileName;

        // Settings load already does this; repeated here for a session that stays open past
        // OpenAI's shutdown date, so the window never offers a model that no longer exists.
        OpenAiSttModelRetirement.Migrate(Se.Settings.Tools, DateTime.Today);
        OpenAiCompatibleSttUrl = Se.Settings.Tools.OpenAiCompatibleSttUrl;
        OpenAiCompatibleSttApiKey = Se.Settings.Tools.OpenAiCompatibleSttApiKey;
        OpenAiCompatibleSttModel = Se.Settings.Tools.OpenAiCompatibleSttModel;
        OpenAiCompatibleSttLanguage = Se.Settings.Tools.OpenAiCompatibleSttLanguage;
        OpenAiCompatibleSttTimeoutSeconds = Se.Settings.Tools.OpenAiCompatibleSttTimeoutSeconds;
        OpenAiCompatibleSttTemperature = Se.Settings.Tools.OpenAiCompatibleSttTemperature;
        OpenAiCompatibleSttPrompt = Se.Settings.Tools.OpenAiCompatibleSttPrompt;
        OpenAiCompatibleSttExtraHeaders = Se.Settings.Tools.OpenAiCompatibleSttExtraHeaders;
        OpenAiCompatibleSttStream = Se.Settings.Tools.OpenAiCompatibleSttStream;
        var savedFormat = Se.Settings.Tools.OpenAiCompatibleSttAudioFormat;
        OpenAiCompatibleSttAudioFormat = OpenAiCompatibleSttAudioFormats.Contains(savedFormat) ? savedFormat : "mp3";

        OpenRouterSttApiKey = Se.Settings.Providers.OpenRouterApiKey;
        OpenRouterSttModel = Se.Settings.Tools.OpenRouterSttModel;
        OpenRouterSttLanguage = Se.Settings.Tools.OpenRouterSttLanguage;
        OpenRouterSttTemperature = Se.Settings.Tools.OpenRouterSttTemperature;
        OpenRouterSttPrompt = Se.Settings.Tools.OpenRouterSttPrompt;
        OpenRouterSttTimeoutSeconds = Se.Settings.Tools.OpenRouterSttTimeoutSeconds;

        DashScopeSttApiKey = Se.Settings.Tools.DashScopeSttApiKey;
        DashScopeSttModel = Se.Settings.Tools.DashScopeSttModel;
        DashScopeSttLanguage = Se.Settings.Tools.DashScopeSttLanguage;
        var savedRegion = Se.Settings.Tools.DashScopeSttRegion;
        DashScopeSttRegion = DashScopeSttRegions.Contains(savedRegion) ? savedRegion : "international";
        DashScopeSttEnableWords = Se.Settings.Tools.DashScopeSttEnableWords;
        DashScopeSttTimeoutSeconds = Se.Settings.Tools.DashScopeSttTimeoutSeconds;

        AzureSttApiKey = Se.Settings.Tools.AzureSttApiKey;
        AzureSttRegion = Se.Settings.Tools.AzureSttRegion;
        AzureSttModel = AzureSttModels.Contains(Se.Settings.Tools.AzureSttModel) ? Se.Settings.Tools.AzureSttModel : AzureSttModels[0];
        AzureSttLanguage = Se.Settings.Tools.AzureSttLanguage;
        AzureSttDiarization = Se.Settings.Tools.AzureSttDiarization;
        AzureSttPhraseList = Se.Settings.Tools.AzureSttPhraseList;
        AzureSttTimeoutSeconds = Se.Settings.Tools.AzureSttTimeoutSeconds;

        GoogleCloudSttKeyFile = Se.Settings.Tools.GoogleCloudSttKeyFile;
        GoogleCloudSttRegion = Se.Settings.Tools.GoogleCloudSttRegion;
        GoogleCloudSttModel = Se.Settings.Tools.GoogleCloudSttModel;
        GoogleCloudSttLanguage = Se.Settings.Tools.GoogleCloudSttLanguage;
        GoogleCloudSttTimeoutSeconds = Se.Settings.Tools.GoogleCloudSttTimeoutSeconds;
        GoogleCloudSttProjectId = Se.Settings.Tools.GoogleCloudSttProjectId;
        GoogleCloudSttBucketName = Se.Settings.Tools.GoogleCloudSttBucketName;
        GoogleCloudSttDynamicBatching = Se.Settings.Tools.GoogleCloudSttDynamicBatching;

        var savedChoice = Se.Settings.Tools.AudioToText.WhisperChoice;
        var whisperCppEngine = Engines.OfType<WhisperCppEngine>().FirstOrDefault();
        var crispAsrEngine = Engines.OfType<CrispAsrEngine>().FirstOrDefault();
        if (whisperCppEngine != null && whisperCppEngine.TrySelectBackendChoice(savedChoice))
        {
            SelectedEngine = whisperCppEngine;
        }
        else if (crispAsrEngine != null && crispAsrEngine.TrySelectBackendChoice(savedChoice))
        {
            SelectedEngine = crispAsrEngine;
        }
        else
        {
            var selectedEngine = Engines.FirstOrDefault(p => p.Choice == savedChoice);
            if (selectedEngine != null)
            {
                SelectedEngine = selectedEngine;
            }
        }

        // Recommend a Whisper CPP backend for this computer before the first Whisper CPP download.
        // Keep a saved cuBLAS/Vulkan choice (#16944).
        if (whisperCppEngine != null &&
            savedChoice is not (WhisperChoice.CppCuBlas or WhisperChoice.CppVulkan or WhisperChoice.CppCuBlasLib))
        {
            whisperCppEngine.SelectRecommendedBackendIfNoneInstalled(GpuCapabilityHelper.Detect());
        }

        Parameters = GetEffectiveSelectedEngine().CommandLineParameter;

        // The language picked above came from Engines[0]'s list, not the restored engine's: when
        // that first engine lacks the remembered language (CrispASR/Cohere has no Latvian), it fell
        // to English, EngineChanged kept it as the "in-session choice" and saved it over the
        // remembered one (#17613). Let EngineChanged restore the saved code against the real list.
        SelectedLanguage = null;
        EngineChanged();
    }

    private void SaveSettings()
    {
        Se.Settings.Tools.AudioToText.WhisperAutoAdjustTimings = DoAdjustTimings;
        Se.Settings.Tools.AudioToText.PostProcessing = DoPostProcessing;
        Se.Settings.Tools.AudioToText.CrispAsrIsolateSpeech = DoIsolateSpeech;
        Se.Settings.Tools.AudioToText.CrispAsrVad = SelectedVadOption.Choice;
        if (!_keepDetectSpeakersSetting)
        {
            Se.Settings.Tools.AudioToText.CrispAsrDetectSpeakers = DoDetectSpeakers;
        }

        Se.Settings.Tools.AudioToText.WhisperAddLanguageCodeToFileName = AddLanguageCodeToFileName;
        var engine = GetEffectiveSelectedEngine();
        engine.CommandLineParameter = Parameters;
        Se.Settings.Tools.AudioToText.WhisperChoice = engine.Choice;
        // Keep the remembered model/language when the current engine simply doesn't show
        // those pickers (online STT engines null them out): overwriting with empty strings
        // lost the user's choice for good, so switching back fell to tiny/English.
        if (SelectedModel != null || IsModelSelectionVisible)
        {
            Se.Settings.Tools.AudioToText.WhisperModel = SelectedModel?.Model.Name ?? string.Empty;
        }

        if (SelectedLanguage != null || IsLanguageSelectionVisible)
        {
            Se.Settings.Tools.AudioToText.WhisperLanguageCode = SelectedLanguage?.Code ?? string.Empty;
        }
        // Only write when this window actually has an aligner selected. SaveSettings runs on
        // every EngineChanged, so with a non-CrispASR engine (SelectedForcedAligner == null) the
        // "?? built-in" fallback overwrote the aligner the user had chosen in Import plain text >
        // Forced aligner setup - the only place that reads this key back.
        if (SelectedForcedAligner != null)
        {
            Se.Settings.Tools.AudioToText.CrispAsrForcedAligner = SelectedForcedAligner.Choice;
        }

        Se.Settings.Tools.OpenAiCompatibleSttUrl = OpenAiCompatibleSttUrl ?? string.Empty;
        Se.Settings.Tools.OpenAiCompatibleSttApiKey = OpenAiCompatibleSttApiKey ?? string.Empty;
        Se.Settings.Tools.OpenAiCompatibleSttModel = OpenAiCompatibleSttModel ?? string.Empty;
        Se.Settings.Tools.OpenAiCompatibleSttLanguage = OpenAiCompatibleSttLanguage ?? string.Empty;
        Se.Settings.Tools.OpenAiCompatibleSttTimeoutSeconds = OpenAiCompatibleSttTimeoutSeconds;
        Se.Settings.Tools.OpenAiCompatibleSttTemperature = OpenAiCompatibleSttTemperature;
        Se.Settings.Tools.OpenAiCompatibleSttPrompt = OpenAiCompatibleSttPrompt ?? string.Empty;
        Se.Settings.Tools.OpenAiCompatibleSttExtraHeaders = OpenAiCompatibleSttExtraHeaders ?? string.Empty;
        Se.Settings.Tools.OpenAiCompatibleSttStream = OpenAiCompatibleSttStream;
        Se.Settings.Tools.OpenAiCompatibleSttAudioFormat = OpenAiCompatibleSttAudioFormat ?? "mp3";

        Se.Settings.Providers.OpenRouterApiKey = OpenRouterSttApiKey ?? string.Empty;
        Se.Settings.Tools.OpenRouterSttModel = OpenRouterSttModel ?? string.Empty;
        Se.Settings.Tools.OpenRouterSttLanguage = OpenRouterSttLanguage ?? string.Empty;
        Se.Settings.Tools.OpenRouterSttTemperature = OpenRouterSttTemperature;
        Se.Settings.Tools.OpenRouterSttPrompt = OpenRouterSttPrompt ?? string.Empty;
        Se.Settings.Tools.OpenRouterSttTimeoutSeconds = OpenRouterSttTimeoutSeconds;

        Se.Settings.Tools.DashScopeSttApiKey = DashScopeSttApiKey ?? string.Empty;
        Se.Settings.Tools.DashScopeSttModel = DashScopeSttModel ?? string.Empty;
        Se.Settings.Tools.DashScopeSttLanguage = DashScopeSttLanguage ?? string.Empty;
        Se.Settings.Tools.DashScopeSttRegion = DashScopeSttRegion ?? "international";
        Se.Settings.Tools.DashScopeSttEnableWords = DashScopeSttEnableWords;
        Se.Settings.Tools.DashScopeSttTimeoutSeconds = DashScopeSttTimeoutSeconds;

        Se.Settings.Tools.AzureSttApiKey = AzureSttApiKey?.Trim() ?? string.Empty;
        Se.Settings.Tools.AzureSttRegion = AzureSttRegion?.Trim() ?? string.Empty;
        Se.Settings.Tools.AzureSttModel = AzureSttModel ?? "MAI-Transcribe-2.5";
        Se.Settings.Tools.AzureSttLanguage = AzureSttLanguage?.Trim() ?? string.Empty;
        Se.Settings.Tools.AzureSttDiarization = AzureSttDiarization;
        Se.Settings.Tools.AzureSttPhraseList = AzureSttPhraseList ?? string.Empty;
        Se.Settings.Tools.AzureSttTimeoutSeconds = AzureSttTimeoutSeconds;

        Se.Settings.Tools.GoogleCloudSttKeyFile = GoogleCloudSttKeyFile ?? string.Empty;
        Se.Settings.Tools.GoogleCloudSttRegion = GoogleCloudSttRegion ?? "us";
        Se.Settings.Tools.GoogleCloudSttModel = GoogleCloudSttModel ?? "chirp_3";
        Se.Settings.Tools.GoogleCloudSttLanguage = GoogleCloudSttLanguage ?? string.Empty;
        Se.Settings.Tools.GoogleCloudSttTimeoutSeconds = GoogleCloudSttTimeoutSeconds;
        Se.Settings.Tools.GoogleCloudSttProjectId = GoogleCloudSttProjectId?.Trim() ?? string.Empty;
        Se.Settings.Tools.GoogleCloudSttBucketName = GoogleCloudSttBucketName?.Trim() ?? string.Empty;
        Se.Settings.Tools.GoogleCloudSttDynamicBatching = GoogleCloudSttDynamicBatching;

        Se.SaveSettings();
    }

    private ISpeechToTextEngine GetEffectiveSelectedEngine()
    {
        return SelectedEngine switch
        {
            WhisperCppEngine whisperCppEngine => whisperCppEngine.SelectedBackend,
            CrispAsrEngine crispAsrEngine => crispAsrEngine.SelectedBackend,
            _ => SelectedEngine,
        };
    }

    // The mainstream Whisper engines that can auto-detect the spoken language
    // (useful for files with mixed languages). See issue #11848.
    private static bool EngineSupportsAutoLanguageDetection(ISpeechToTextEngine engine)
    {
        return engine.Choice is WhisperChoice.Cpp
            or WhisperChoice.CppCuBlas
            or WhisperChoice.CppVulkan
            or WhisperChoice.CppCuBlasLib
            or WhisperChoice.ConstMe
            or WhisperChoice.PurfviewFasterWhisperXxl
            or WhisperChoice.CTranslate2
            or WhisperChoice.WhisperX
            or WhisperChoice.OpenAi;
    }

    // Pseudo language code for Purfview Faster Whisper XXL's "--multilingual" mode, which
    // detects the language on every segment instead of once for the whole file - handy for
    // mapping out where a film switches between spoken languages (#15381).
    private const string MultilingualLanguageCode = "multilingual";

    private static bool IsAutoOrMultilingual(string? languageCode)
    {
        return languageCode != null &&
               (languageCode.Equals("auto", StringComparison.OrdinalIgnoreCase) ||
                languageCode.Equals(MultilingualLanguageCode, StringComparison.OrdinalIgnoreCase));
    }

    // Builds the language dropdown for an engine, prepending an "Auto detect" entry
    // (code "auto") for engines that support automatic language detection.
    private static IEnumerable<WhisperLanguage> GetEngineLanguages(ISpeechToTextEngine engine)
    {
        var result = new List<WhisperLanguage>();
        if (EngineSupportsAutoLanguageDetection(engine))
        {
            result.Add(new WhisperLanguage("auto", "Auto detect"));
        }

        if (engine.Choice == WhisperChoice.PurfviewFasterWhisperXxl)
        {
            result.Add(new WhisperLanguage(MultilingualLanguageCode, "Multilingual (detect per segment)"));
        }

        // Bubble the user's favorite languages to the top (the "Auto detect" entry stays first).
        result.AddRange(LanguageFavoritesHelper.Order(engine.Languages, l => l.Code));
        return result;
    }

    private static bool IsTranslateAvailable(ISpeechToTextEngine engine)
    {
        return engine is not Qwen3AsrCppEngine and not ICrispAsrEngine and not IOnlineSttEngine;
    }

    private void UpdateTranslateVisibility()
    {
        IsTranslateVisible = IsTranslateAvailable(GetEffectiveSelectedEngine()) &&
                             SelectedModel?.Model is not { TranscribeOnly: true };
        if (!IsTranslateVisible)
        {
            DoTranslateToEnglish = false;
        }
    }

    partial void OnSelectedModelChanged(SpeechToTextModelDisplay? value)
    {
        UpdateTranslateVisibility();
    }

    private static void RepairAlignmentHeads(string modelFolder, WhisperModel model)
    {
        try
        {
            if (FasterWhisperAlignmentHeads.Repair(modelFolder, model.DecoderLayers, model.DecoderAttentionHeads))
            {
                Se.WriteToolsLog($"Repaired alignment_heads in \"{Path.Combine(modelFolder, "config.json")}\" for {model.DecoderLayers} decoder layers");
            }
        }
        catch (Exception e)
        {
            SeLogger.Error(e, $"Unable to repair alignment_heads for speech-to-text model \"{model.Name}\"");
        }
    }

    private void UpdateBackendSelectionUi()
    {
        UpdateWhisperCppBackendUi();
        UpdateCrispAsrBackendUi();
        UpdateForcedAlignerUi();
        IsBackendSelectionVisible = IsWhisperCppSelected || IsCrispAsrSelected;
        IsForcedAlignerVisible = IsCrispAsrSelected;
        IsDetectSpeakersVisible = IsCrispAsrSelected && ShouldDetectSpeakers(true, GetEffectiveSelectedEngine());

        // Index-Echo reads the VAD model itself and only understands Silero.
        IsVadVisible = IsCrispAsrSelected && GetEffectiveSelectedEngine() is not CrispAsrIndexEcho;
    }

    private void UpdateForcedAlignerUi()
    {
        var engine = GetEffectiveSelectedEngine();
        var crispEngine = engine as ICrispAsrEngine;
        var hasNative = crispEngine?.HasNativeTimestamps == true;

        var newOptions = new List<ForcedAlignerOption>();
        if (hasNative)
        {
            newOptions.Add(ForcedAlignerOption.BuiltIn());
        }
        newOptions.Add(ForcedAlignerOption.CanaryCtc());
        newOptions.Add(ForcedAlignerOption.Qwen3());
        newOptions.Add(ForcedAlignerOption.Qwen3Ultra());
        // wav2vec2 "WhisperX aligner zoo" — 12 language-specific CTC aligners
        // that work on top of any Crisp ASR backend via `-am <path>`.
        newOptions.AddRange(ForcedAlignerOption.Wav2Vec2All());

        foreach (var opt in newOptions)
        {
            opt.IsInstalled = IsAlignerInstalled(opt, crispEngine);
            opt.Display = opt.BaseDisplay;
        }

        ForcedAligners.Clear();
        foreach (var opt in newOptions)
        {
            ForcedAligners.Add(opt);
        }

        if (crispEngine == null)
        {
            return;
        }

        // Fun-ASR is a CJK/Korean-focused speech-LLM; Canary CTC only aligns English/European,
        // so prefer the multilingual Qwen3 aligner (like Qwen3/Mega) which covers its languages.
        var preferredChoice = hasNative
            ? ForcedAlignerOption.BuiltInChoice
            : (crispEngine is CrispAsrQwen3 or CrispAsrMega or CrispAsrFunAsrNano ? ForcedAlignerOption.Qwen3Choice : ForcedAlignerOption.CanaryCtcChoice);

        // Prefer what was saved - otherwise this window could never restore the user's own pick
        // either, since nothing here ever read the setting back.
        var match = ForcedAligners.FirstOrDefault(p => p.Choice == Se.Settings.Tools.AudioToText.CrispAsrForcedAligner)
                    ?? ForcedAligners.FirstOrDefault(p => p.Choice == preferredChoice)
                    ?? ForcedAligners.FirstOrDefault();
        if (!ReferenceEquals(SelectedForcedAligner, match))
        {
            SelectedForcedAligner = match;
        }
    }

    // Whether the aligner GGUF is already on disk for the given engine. A partial/aborted
    // download leaves a tiny stub behind, so require a plausible model size (> 10 MB) before
    // treating it as installed.
    private static bool IsAlignerInstalled(ForcedAlignerOption option, ICrispAsrEngine? crispEngine)
    {
        if (option.IsBuiltIn || string.IsNullOrEmpty(option.FileName) || crispEngine is not CrispAsrEngineBase baseEngine)
        {
            return false;
        }

        var path = baseEngine.GetModelForCmdLine(option.FileName);
        return File.Exists(path) && new FileInfo(path).Length > 10_000_000;
    }

    private void UpdateWhisperCppBackendUi()
    {
        if (SelectedEngine is WhisperCppEngine whisperCppEngine)
        {
            IsWhisperCppSelected = true;
            _isUpdatingWhisperCppBackend = true;
            try
            {
                if (WhisperCppBackends.Count != whisperCppEngine.Backends.Count)
                {
                    WhisperCppBackends.Clear();
                    foreach (var backend in whisperCppEngine.Backends)
                    {
                        WhisperCppBackends.Add(backend);
                    }
                }

                var match = WhisperCppBackends.FirstOrDefault(p => p.Choice == whisperCppEngine.SelectedBackend.Choice);
                if (!ReferenceEquals(SelectedWhisperCppBackend, match))
                {
                    SelectedWhisperCppBackend = match;
                }
            }
            finally
            {
                _isUpdatingWhisperCppBackend = false;
            }

            return;
        }

        IsWhisperCppSelected = false;
        _isUpdatingWhisperCppBackend = true;
        try
        {
            SelectedWhisperCppBackend = null;
        }
        finally
        {
            _isUpdatingWhisperCppBackend = false;
        }
    }

    private void UpdateCrispAsrBackendUi()
    {
        if (SelectedEngine is CrispAsrEngine crispAsrEngine)
        {
            IsCrispAsrSelected = true;
            _isUpdatingCrispAsrBackend = true;
            try
            {
                if (CrispAsrBackends.Count != crispAsrEngine.Backends.Count)
                {
                    CrispAsrBackends.Clear();
                    foreach (var backend in crispAsrEngine.Backends)
                    {
                        CrispAsrBackends.Add(backend);
                    }
                }

                var match = CrispAsrBackends.FirstOrDefault(p => p.Choice == crispAsrEngine.SelectedBackend.Choice);
                if (!ReferenceEquals(SelectedCrispAsrBackend, match))
                {
                    SelectedCrispAsrBackend = match;
                }
            }
            finally
            {
                _isUpdatingCrispAsrBackend = false;
            }

            return;
        }

        IsCrispAsrSelected = false;
        _isUpdatingCrispAsrBackend = true;
        try
        {
            SelectedCrispAsrBackend = null;
        }
        finally
        {
            _isUpdatingCrispAsrBackend = false;
        }
    }

    partial void OnSelectedWhisperCppBackendChanged(ISpeechToTextEngine? value)
    {
        if (_isUpdatingWhisperCppBackend || value == null || SelectedEngine is not WhisperCppEngine whisperCppEngine)
        {
            return;
        }

        if (string.Equals(whisperCppEngine.SelectedBackend.Choice, value.Choice, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        whisperCppEngine.SelectBackend(value);
        EngineChanged();
    }

    partial void OnSelectedCrispAsrBackendChanged(CrispAsrEngineBase? value)
    {
        if (_isUpdatingCrispAsrBackend || value == null || SelectedEngine is not CrispAsrEngine crispAsrEngine)
        {
            return;
        }

        if (string.Equals(crispAsrEngine.SelectedBackend.Choice, value.Choice, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        crispAsrEngine.SelectBackend(value);
        EngineChanged();
    }

    private void OnTimerWhisperOnElapsed(object? sender, ElapsedEventArgs args)
    {
        lock (_lockObj)
        {
            if (_abort)
            {
                _timerWhisper.Stop();
#pragma warning disable CA1416
                _whisperProcess.Kill(true);
#pragma warning restore CA1416

                Dispatcher.UIThread.Invoke<Task>(async () =>
                {
                    ProgressOpacity = 0;
                    var partialSub = new Subtitle();
                    partialSub.Paragraphs.AddRange(_resultList
                        .Select(p => new Paragraph(p.Text, (double)p.Start * 1000.0, (double)p.End * 1000.0)).ToList());

                    // Engine output is not guaranteed to be sorted or free of overlaps
                    // (issue #13548) - a kept partial must go through the same repair as
                    // a completed run, or the overlapping cues land in the document.
                    partialSub = SpeechToTextTimingFixer.SortAndRemoveOverlaps(partialSub);

                    if (!IsBatchMode && partialSub.Paragraphs.Count > 0)
                    {
                        var answer = await MessageBox.Show(
                            Window!,
                            Se.Language.Video.AudioToText.KeepPartialTranscriptionQuestion,
                            string.Format(Se.Language.Video.AudioToText.KeepXLinesQuestion, partialSub.Paragraphs.Count),
                            MessageBoxButtons.YesNoCancel,
                            MessageBoxIcon.Question);

                        if (answer != MessageBoxResult.Yes)
                        {
                            _resultList.Clear();
                            partialSub.Paragraphs.Clear();
                            IsTranscribeEnabled = true;
                            HideProgressBar();
                            return;
                        }

                        // The user chose to keep the lines - clear the abort flag so
                        // MakeResult delivers them like a completed run instead of
                        // hitting its cancelled-branch, which discards the result.
                        _abort = false;
                    }

                    await MakeResult(partialSub);
                });

                return;
            }

            if (!_whisperProcess.HasExited)
            {
                var durationMs = (DateTime.UtcNow.Ticks - _startTicks) / 10_000;
                ProgressText = GetProgressText();

                ElapsedText = $"Time elapsed: {new TimeCode(durationMs).ToShortDisplayString()}";
                if (_endSeconds <= 0)
                {
                    if (_showProgressPct > 0)
                    {
                        SetProgressBarPct(_showProgressPct);
                    }

                    return;
                }

                ShowProgressBar();

                _videoInfo.TotalSeconds = Math.Max(_endSeconds, _videoInfo.TotalSeconds);
                var msPerFrame = durationMs / (_endSeconds * 1000.0);
                var estimatedTotalMs = msPerFrame * _videoInfo.TotalMilliseconds;
                var msEstimatedLeft = estimatedTotalMs - durationMs;

                if (_showProgressPct > 0)
                {
                    SetProgressBarPct(_showProgressPct);
                }
                else
                {
                    SetProgressBarPct(_endSeconds * 100.0 / _videoInfo.TotalSeconds);
                }

                EstimatedText = ProgressHelper.ToProgressTime(msEstimatedLeft);

                return;
            }

            _timerWhisper.Stop();

            var settings = Se.Settings.Tools.AudioToText;

            // Grab the exit code before disposing - it is the key diagnostic when the engine
            // dies without producing output (a Qwen3 ASR GPU/Vulkan crash, issue #12815; a Crisp
            // ASR build that needs CPU instructions this machine lacks, issue #14038).
            try
            {
                _engineExitCode = _whisperProcess.ExitCode;
            }
            catch
            {
                _engineExitCode = null;
            }

            _whisperProcess.Dispose();

            var engine = GetEffectiveSelectedEngine();

            if (engine is Qwen3AsrCppEngine)
            {
                ProcessQwen3AsrCppTranscription(settings);
                return;
            }

            Dispatcher.UIThread.Invoke<Task>(async () =>
            {
                LogToConsole($"Speech to text ({settings.WhisperChoice}) done in {_sw.Elapsed}{Environment.NewLine}");
                ProgressValue = 100;

                var hasError = false;
                if (_missingSharedLibrary != null)
                {
                    await MessageBox.Show(Window!, Se.Language.Video.AudioToText.EngineCouldNotStart,
                        GetMissingSharedLibraryMessage(_missingSharedLibrary));
                    hasError = true;
                }
                else if (_incompleteModel)
                {
                    await MessageBox.Show(Window!, Se.Language.Video.AudioToText.IncompleteModel,
                        Se.Language.Video.AudioToText.IncompleteModelMessage);
                    hasError = true;
                }
                else if (_unknownArgument)
                {
                    // Report the parameters the engine actually ran with. This used to be
                    // gated on a global setting nothing ever writes, so a mistyped flag made
                    // the run fail with no message at all.
                    var badArgs = GetEffectiveSelectedEngine()?.CommandLineParameter ?? string.Empty;
                    await MessageBox.Show(Window!, string.Format(Se.Language.Video.AudioToText.UnknownArgumentX, badArgs),
                        Se.Language.Video.AudioToText.UnknownArgumentMessage);
                    hasError = true;
                }
                else if (_cudaOutOfMemory)
                {
                    await MessageBox.Show(Window!, Se.Language.Video.AudioToText.CudaFailed,
                        Se.Language.Video.AudioToText.CudaOutOfMemory);
                    hasError = true;
                }
                else if (_cudaComputeTypeNotSupported)
                {
                    await ShowCudaComputeTypeNotSupported(engine);
                    hasError = true;
                }
                else if (_torchWithoutCuda)
                {
                    await ShowTorchWithoutCuda(engine);
                    hasError = true;
                }

                if (!hasError && GetResultFromSrt(_audioFileName, _videoFileName!, out var resultTexts, _outputText, _filesToDelete))
                {
                    _loadedFromStdOut = false;
                    var subtitle = new Subtitle();
                    subtitle.Paragraphs.AddRange(resultTexts
                        .Select(p => new Paragraph(p.Text, (double)p.Start * 1000.0, (double)p.End * 1000.0)).ToList());

                    // The result file is engine output and is not guaranteed to be
                    // sorted or free of overlaps (issue #13548), so straighten the
                    // timings out before post-processing merges anything.
                    subtitle = SpeechToTextTimingFixer.SortAndRemoveOverlaps(subtitle);

                    var postProcessedSubtitle = PostProcess(subtitle);

                    if (_audioClips != null && ResultAudioClips.Count > 0)
                    {
                        var outputAudioClip = ResultAudioClips.FirstOrDefault(p => p.AudioFileName == _videoFileName);
                        if (outputAudioClip != null)
                        {
                            outputAudioClip.Transcription = new Subtitle(postProcessedSubtitle);
                        }
                    }

                    await MakeResult(postProcessedSubtitle);

                    return;
                }

                if (!hasError && _resultList.Count == 0 && RetryCrispAsrWithoutVad())
                {
                    return;
                }

                _outputText.Enqueue("Loading result from STDOUT");
                var transcribedSubtitleFromStdOut = new Subtitle();
                transcribedSubtitleFromStdOut.Paragraphs.AddRange(_resultList
                    .Select(p => new Paragraph(p.Text, (double)p.Start * 1000.0, (double)p.End * 1000.0)).ToList());
                transcribedSubtitleFromStdOut = SpeechToTextTimingFixer.SortAndRemoveOverlaps(transcribedSubtitleFromStdOut);
                _loadedFromStdOut = transcribedSubtitleFromStdOut.Paragraphs.Count > 0;
                await MakeResult(transcribedSubtitleFromStdOut);
            });
        }
    }

    /// <summary>
    /// Whether SE adds its own "--vad --vad-model ..." to a Crisp ASR command line.
    ///
    /// Mega-ASR (crispasr 0.6.10) silently writes a zero-byte SRT unless VAD chunking is enabled -
    /// the transcription log says it succeeded but no segments are emitted. Cohere gets the same
    /// treatment because crispasr auto-enables VAD for that backend on long audio anyway; passing
    /// the bundled Silero model keeps it from downloading its own copy into ~/.cache/crispasr
    /// mid-transcription. Index-Echo windows its audio on Silero speech boundaries when it has the
    /// model and falls back to fixed 60 s windows otherwise, which cut sentences in half and repeated
    /// a cue at the seam. Granite otherwise runs in crispasr's fixed 30 s auto-chunks, which drop
    /// words at the cuts: on FLEURS (30 en / 25 de clips, crispasr 0.8.48) Silero took Granite 4.1
    /// from 11.8% to 9.2% WER in English and from 12.7% to 10.7% in German.
    /// GigaAM has the same problem, only worse: its own long-form VAD is not part of the CrispASR
    /// port, and on FLEURS (30 ru clips, crispasr 0.8.56) Silero took GigaAM v3 from 10.5% to 5.9%
    /// WER in Russian; the 21-language GigaAM-Multilingual-v2 went from 17-32% to 4-6%.
    /// Jais is worse still: on FLEURS ar_eg (crispasr 0.8.56) it went from 26.4% WER without VAD
    /// to 9.0% with Silero, and its cue times come only from the VAD slices.
    /// Qwen3 makes no timestamps of its own, so every time comes from the forced aligner, and
    /// without VAD crispasr hands it pieces so long that it drifts: on a 13 min Japanese anime
    /// episode (#16800) cues started up to 6.5 s early and several sentences were merged into
    /// 10-18 s cues. With FireRedVAD the median start/end error was about 0.15 s.
    ///
    /// --chunk-seconds/-ck in the user's parameters means "no VAD, use fixed chunks" - that is
    /// crispasr's own documented way to switch its auto-VAD back off, and it is the only way to
    /// switch VAD off at all (--vad is a plain flag with no --no-vad). So it has to suppress our
    /// own --vad too, or the user has no opt-out (#13849).
    /// </summary>
    /// <param name="vadSuppressed">
    /// Set on the re-run of a job that came back empty with VAD on (#13911).
    /// </param>
    /// <param name="vadChoice">
    /// The "VAD" combo box. Anything but "Auto" turns VAD on for every Crisp ASR backend (#15563).
    /// </param>
    internal static bool ShouldForceCrispAsrVad(ISpeechToTextEngine engine, string? crispArgs, bool vadSuppressed, string? vadChoice = CrispAsrVadModel.Automatic)
    {
        if (vadSuppressed || engine is not ICrispAsrEngine)
        {
            return false;
        }

        var needsVad = engine is CrispAsrCohere or CrispAsrMega or CrispAsrIndexEcho or CrispAsrGranite or CrispAsrQwen3 or CrispAsrGigaAm or CrispAsrJais;
        if (!needsVad && CrispAsrVadModel.Get(vadChoice).Choice == CrispAsrVadModel.Automatic)
        {
            return false;
        }

        return !Regex.IsMatch(crispArgs ?? string.Empty, @"(^|\s)(--vad|-vm|--vad-model|--chunk-seconds|-ck)\b");
    }

    /// <summary>
    /// Windows terminates a process that executes an instruction its CPU does not implement with
    /// STATUS_ILLEGAL_INSTRUCTION; Unix reports the SIGILL as 128+4.
    /// </summary>
    internal const int StatusIllegalInstruction = unchecked((int)0xC000001D);

    /// <summary>The shell convention for a child killed by SIGILL (128 + SIGILL).</summary>
    internal const int UnixSigill = 132;

    /// <summary>
    /// Explains a Crisp ASR run that produced nothing because the engine died, or null when the
    /// exit code says it did not - an empty result with a clean exit has some other cause and the
    /// generic message is the honest one.
    ///
    /// Worth spelling out because the failure is invisible: a process killed for an illegal
    /// instruction never reaches stdout, so SE sees a well-behaved engine that simply produced no
    /// subtitles and said so, which is all the user was told in #14038. The concrete case there
    /// was the crispasr v0.8.29 GPU packages, built with AVX-512 against a CI runner that had it
    /// (CrispASR #374) - every CPU without AVX-512 got this on the CUDA/Vulkan build while the CPU
    /// build ran fine, so naming the installed package is most of the answer. That build flaw is
    /// fixed from v0.8.30, but the message still earns its keep: a pre-AVX2 CPU
    /// hits the same silent death on the AVX2 CPU package, and an install predating the pin bump
    /// keeps the broken GPU binary until the user downloads the engine again.
    /// </summary>
    /// <param name="exitCode">The engine process exit code, or null when it could not be read.</param>
    /// <param name="variant">
    /// The installed Crisp ASR package ("cuda", "vulkan", "cpu", ...) as reported by
    /// <see cref="DownloadHashManager.GetCrispAsrVariant"/>, or null when it is not known.
    /// </param>
    internal static string? DescribeCrispAsrCrash(int? exitCode, string? variant)
    {
        if (exitCode is null or 0)
        {
            return null;
        }

        var code = $"exit code {exitCode.Value} (0x{(uint)exitCode.Value:X8})";
        if (exitCode.Value is not (StatusIllegalInstruction or UnixSigill))
        {
            return $"Crisp ASR crashed before producing any output ({code}).{Environment.NewLine}{Environment.NewLine}" +
                   "Please check the tools log for engine output.";
        }

        var isGpuBuild = variant is "cuda" or "cuda13" or "vulkan" or "hip";
        var advice = isGpuBuild
            ? $"The installed \"{variant}\" package needs a newer CPU than this one. Download the speech to text " +
              "engine again and choose the CPU build."
            : "Download the speech to text engine again and choose the CPU (legacy) build, which targets the " +
              "oldest CPUs.";

        return $"Crisp ASR was stopped for using CPU instructions this computer does not have ({code}, " +
               $"illegal instruction), so it never produced any output.{Environment.NewLine}{Environment.NewLine}" +
               advice;
    }

    /// <summary>
    /// Explains a Qwen3 ASR CPP run that produced no output JSON, or null for a clean exit.
    /// An illegal instruction gets its own message: qwen3-asr.cpp v0.1.10's Linux packages were
    /// built for the CI runner's CPU (AVX-512 on x64, SVE on arm64) and died instantly with exit
    /// code 132 on most other CPUs (#16593), where the generic "try a different model" advice
    /// sent users the wrong way. Builds from v0.1.11 pick their CPU code at run time.
    /// </summary>
    internal static string? DescribeQwen3AsrCrash(int? exitCode, bool isVulkan, string url)
    {
        if (exitCode is null or 0)
        {
            return null;
        }

        if (exitCode.Value is StatusIllegalInstruction or UnixSigill)
        {
            return "The Qwen3 ASR engine was stopped for using CPU instructions this computer does not have " +
                   "(illegal instruction), so it never produced any output. Download the Qwen3 ASR engine again " +
                   $"to get a build that runs on this CPU, or report it at {url}";
        }

        return isVulkan
            ? $"The Qwen3 ASR GPU (Vulkan) engine crashed before producing output. Try the CPU build instead (re-download the engine and choose CPU), or report it at {url}"
            : $"The Qwen3 ASR engine crashed before producing output. Try re-running, a different model, or report it at {url}";
    }

    /// <summary>
    /// The Crisp ASR package the user actually has installed, from the download sidecar. Best-effort:
    /// this only sharpens a diagnostic message, so an unreadable sidecar is not worth failing over.
    /// </summary>
    private static string? TryGetCrispAsrVariant(ICrispAsrEngine engine)
    {
        try
        {
            var sidecar = DownloadHashManager.TryReadSidecar(engine.GetAndCreateWhisperFolder());
            return sidecar == null ? null : DownloadHashManager.GetCrispAsrVariant(sidecar.Value.Key);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Re-runs a Crisp ASR job that produced nothing, this time without the VAD pass.
    ///
    /// SE forces --vad on for the Cohere and Mega backends because they otherwise write a
    /// zero-byte SRT on long audio. On a short clip that trade goes the other way: Silero can
    /// reject the whole clip as non-speech and the run ends with no segments at all, which is
    /// how "transcribe selected lines" ended up quietly leaving clips unconverted (#13911).
    /// Nothing is lost by trying again without it - the alternative is the empty result we
    /// already have - and the retry is a one-shot: the second run has VAD suppressed, so it
    /// cannot ask for a third.
    /// </summary>
    /// <returns>True when a retry was started and this result should be dropped.</returns>
    private bool RetryCrispAsrWithoutVad()
    {
        // _crispAsrVadWasUsed is only ever set by the Crisp ASR branch of GetWhisperProcess and is
        // cleared at the start of every attempt, so it doubles as "this was a Crisp ASR VAD run".
        if (!_crispAsrVadWasUsed || _crispAsrVadSuppressed || _abort)
        {
            return false;
        }

        if (_videoFileName == null)
        {
            return false;
        }

        // Nothing is extracted when the source already is a 16 kHz wav - which is exactly what
        // "transcribe selected lines" hands over - and _audioFileName is blank in that case, so
        // the engine input is the source file itself. Same fallback GetResultFromSrt makes.
        var inputFileName = string.IsNullOrEmpty(_audioFileName) ? _videoFileName : _audioFileName;
        if (!File.Exists(inputFileName))
        {
            return false;
        }

        LogToConsole($"No speech found with VAD - trying again without it{Environment.NewLine}");
        Se.WriteToolsLog($"Crisp ASR produced no segments for \"{inputFileName}\" with VAD; retrying without VAD");

        return TranscribeViaWhisper(inputFileName, _videoFileName, retryWithoutCrispAsrVad: true);
    }

    /// <summary>
    /// Shown when cuBLAS refuses the compute type the engine picked and the run dies inside
    /// encode() without producing a single segment (issue #13902). The cure is always the same -
    /// force fp16 - so offer to add the parameter instead of only naming it in a message.
    /// </summary>
    private async Task ShowCudaComputeTypeNotSupported(ISpeechToTextEngine engine)
    {
        var title = Se.Language.Video.AudioToText.CuBlasFailed;
        const string computeTypeArgument = "--compute_type float16";
        var nl = Environment.NewLine;
        var cause =
            Se.Language.Video.AudioToText.CuBlasNotSupportedCause + nl + nl;

        // Only the faster-whisper based engines take --compute_type; suggesting it anywhere else
        // would just trade this error for "unrecognized argument".
        if (!SupportsComputeTypeParameter(engine))
        {
            await MessageBox.Show(Window!, title,
                cause + Se.Language.Video.AudioToText.TryAnotherModelEngineOrCpu);
            return;
        }

        var parameters = Parameters ?? string.Empty;
        if (parameters.Contains("--compute_type", StringComparison.OrdinalIgnoreCase))
        {
            // Only the floating point types are worth naming: on the RTX 50 series - the cards
            // this error shows up on most - every int8 variant fails with this exact cuBLAS
            // error, so listing "int8" sent the user straight back to the same dialog
            // (Purfview/whisper-standalone-win#403, OpenNMT/CTranslate2#1865).
            await MessageBox.Show(Window!, title,
                cause + Se.Language.Video.AudioToText.ComputeTypeAlreadySet);
            return;
        }

        var answer = await MessageBox.Show(Window!, title,
            cause + string.Format(Se.Language.Video.AudioToText.AddingXFixesThisAddNow, computeTypeArgument),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        Parameters = string.IsNullOrWhiteSpace(parameters)
            ? computeTypeArgument
            : parameters.Trim() + " " + computeTypeArgument;
        engine.CommandLineParameter = Parameters;
        SaveSettings();
    }

    /// <summary>
    /// True for the line a CPU-only build prints when asked for "--device cuda". The WhisperX
    /// standalone build SE downloads has a CPU-only torch: on Windows it dies loading the voice
    /// activity model with the torch message (#15206); on macOS the CTranslate2 package has no
    /// CUDA either and fails first, with its own message.
    /// </summary>
    internal static bool IsNoCudaBuildError(string line)
    {
        return line.Contains("Torch not compiled with CUDA enabled", StringComparison.OrdinalIgnoreCase) ||
               line.Contains("CTranslate2 package was not compiled with CUDA support", StringComparison.OrdinalIgnoreCase);
    }

    private async Task ShowTorchWithoutCuda(ISpeechToTextEngine engine)
    {
        var title = Se.Language.Video.AudioToText.CudaNotAvailable;
        var nl = Environment.NewLine;
        var cause = engine is WhisperEngineWhisperX
            ? Se.Language.Video.AudioToText.WhisperXCpuOnly + nl + nl
            : Se.Language.Video.AudioToText.EngineBuiltWithoutCuda + nl + nl;

        var parameters = Parameters ?? string.Empty;
        var cpuParameters = RemoveGpuParameters(parameters);
        if (cpuParameters == parameters.Trim())
        {
            await MessageBox.Show(Window!, title, cause + Se.Language.Video.AudioToText.RemoveGpuSettingsOrRunOnCpu);
            return;
        }

        var shownParameters = string.IsNullOrEmpty(cpuParameters) ? "(none)" : cpuParameters;
        var answer = await MessageBox.Show(Window!, title,
            cause + string.Format(Se.Language.Video.AudioToText.RemoveGpuSettingsQuestionX, shownParameters),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        Parameters = cpuParameters;
        engine.CommandLineParameter = Parameters;
        SaveSettings();
    }

    /// <summary>
    /// Removes the arguments that only work on a GPU: "--device" / "--device_index" with their
    /// values, and the half-precision compute types, which CTranslate2 refuses on a CPU
    /// ("--compute_type float16" was the other half of the #15206 command line).
    /// </summary>
    internal static string RemoveGpuParameters(string parameters)
    {
        var result = Regex.Replace(parameters, @"(^|\s)--device(_index)?(\s+|=)\S+", " ", RegexOptions.IgnoreCase);
        result = Regex.Replace(result, @"(^|\s)--compute_type(\s+|=)(float16|bfloat16|int8_float16|int8_bfloat16)(?=\s|$)", " ", RegexOptions.IgnoreCase);
        return Regex.Replace(result, @"\s{2,}", " ").Trim();
    }

    /// <summary>
    /// True for the engines built on faster-whisper/CTranslate2, which are the ones that both
    /// accept "--compute_type" and can hit the cuBLAS compute type error in the first place.
    /// </summary>
    private static bool SupportsComputeTypeParameter(ISpeechToTextEngine engine)
    {
        return engine.Choice is WhisperChoice.PurfviewFasterWhisperXxl
            or WhisperChoice.CTranslate2
            or WhisperChoice.WhisperX;
    }

    /// <summary>
    /// Builds the message shown when the engine binary could not be started because a shared
    /// library it links against is missing (issue #12970).
    /// </summary>
    private static string GetMissingSharedLibraryMessage(string libraryName)
    {
        // Libraries that ship inside the engine download itself. Telling the user to install
        // these with their package manager is a dead end - no distro packages them, and the
        // real cause is a bad or incomplete engine folder (issue #13680).
        if (MissingSharedLibrary.IsBundledWithEngine(libraryName))
        {
            return
                string.Format(Se.Language.Video.AudioToText.SharedLibraryXMissing, libraryName) + $"{Environment.NewLine}{Environment.NewLine}" + Se.Language.Video.AudioToText.SharedLibraryBundledRedownload;
        }

        var message =
            string.Format(Se.Language.Video.AudioToText.SharedLibraryXMissing, libraryName) + $"{Environment.NewLine}{Environment.NewLine}" + Se.Language.Video.AudioToText.SharedLibraryInstallIt;

        if (libraryName.StartsWith("libopenblas", StringComparison.OrdinalIgnoreCase))
        {
            message +=
                $"{Environment.NewLine}{Environment.NewLine}" +
                $"Debian/Ubuntu: sudo apt install libopenblas0{Environment.NewLine}" +
                $"Fedora: sudo dnf install openblas{Environment.NewLine}" +
                "Arch: sudo pacman -S openblas";
        }

        return message;
    }

    private void ProcessQwen3AsrCppTranscription(SeAudioToText settings)
    {
        var jsonPath = _qwen3AsrOutputJsonPath;
        if (string.IsNullOrEmpty(jsonPath) || !File.Exists(jsonPath))
        {
            var exitCode = _engineExitCode;
            var isVulkan = false;
            try
            {
                var folder = new Qwen3AsrCppEngine().GetAndCreateWhisperFolder();
                isVulkan = DownloadHashManager.IsQwen3AsrCppVulkanInstall(folder);
            }
            catch
            {
                // best-effort diagnostics only
            }

            // The engine ran but produced no output JSON - almost always a native crash of the
            // GPU (Vulkan) build. Record the exit code (0xC0000005-style values indicate a hard
            // crash) and force it to the tools log, since that setting is off by default and
            // otherwise there is no record of why it failed (issue #12815).
            var exitCodeText = exitCode.HasValue
                ? $"exit code {exitCode.Value} (0x{(uint)exitCode.Value:X8})"
                : "exit code unavailable";
            Se.WriteToolsLog($"Qwen3 ASR CPP produced no output JSON; {exitCodeText}; Vulkan build: {isVulkan}", true);

            Dispatcher.UIThread.Invoke<Task>(async () =>
            {
                LogToConsole($"Speech to text ({settings.WhisperChoice}) done in {_sw.Elapsed}{Environment.NewLine}");
                if (_missingSharedLibrary != null)
                {
                    await MessageBox.Show(Window!, Se.Language.Video.AudioToText.EngineCouldNotStart,
                        GetMissingSharedLibraryMessage(_missingSharedLibrary));
                    ProgressValue = 100;
                    IsTranscribeEnabled = true;
                    return;
                }

                if (_unknownArgument)
                {
                    var badArgs = GetEffectiveSelectedEngine()?.CommandLineParameter ?? string.Empty;
                    await MessageBox.Show(Window!, string.Format(Se.Language.Video.AudioToText.UnknownArgumentX, badArgs),
                        Se.Language.Video.AudioToText.UnknownArgumentMessage);
                }
                LogToConsole($"Speech to text: Could not find output JSON file ({exitCodeText}){Environment.NewLine}");
                var crash = DescribeQwen3AsrCrash(exitCode, isVulkan, new Qwen3AsrCppEngine().Url);
                if (crash != null)
                {
                    LogToConsole(crash + Environment.NewLine);
                }
                ProgressValue = 100;
                IsTranscribeEnabled = true;
                await Task.CompletedTask;
            });
            return;
        }

        var rawJson = string.Empty;
        try
        {
            rawJson = File.ReadAllText(jsonPath);
            // Log the raw engine output on every run, not only on failure - the temp .json is
            // deleted below, and bug reports for "the timings are off"-class issues (#11375)
            // need the actual data, not just the crash cases. Respects the tools-log setting.
            Se.WriteToolsLog($"Qwen3 ASR CPP output JSON ('{jsonPath}'):{Environment.NewLine}{rawJson}");
            // qwen3-asr-cli can write raw control chars (e.g. a literal newline) inside JSON
            // string values, which strict System.Text.Json rejects ("'0x0A' is invalid within a
            // JSON string"). Escape those so a result is still produced (issue #11717).
            // Engines up to v0.1.7 also wrote locale-formatted timestamps on Windows with a
            // comma-decimal regional format ("start": 1,840 — French/German/...); fixed at the
            // source in v0.1.8, but repair it here too so installs that skip the engine update
            // still get a result.
            var jsonText = JsonRepair.FixCommaDecimalSeparators(JsonRepair.EscapeControlCharsInStrings(rawJson));
            var jsonDoc = JsonDocument.Parse(jsonText);
            var words = new List<Qwen3AsrWord>();
            foreach (var word in jsonDoc.RootElement.GetProperty("words").EnumerateArray())
            {
                // The model prefixes its output with "language <Name><asr_text>"; qwen3-asr.cpp
                // v0.1.9+ strips it, but older builds leak the "<asr_text>" marker into the word
                // list for GGUFs that store that token as an ordinary (non-control) token, so it
                // showed up at the start of subtitle lines. Strip it here regardless of engine.
                var wordText = (word.GetProperty("word").GetString() ?? string.Empty)
                    .Replace("<asr_text>", string.Empty, StringComparison.Ordinal);
                if (string.IsNullOrWhiteSpace(wordText))
                {
                    continue;
                }

                words.Add(new Qwen3AsrWord(
                    wordText,
                    word.GetProperty("start").GetDouble(),
                    word.GetProperty("end").GetDouble()));
            }

            // Sentence-aware cue building (issue #14631): the old loop split only on a 0.5 s
            // gap or 80 chars and joined every token with a space, which turned Chinese
            // output into one space-riddled blob cut mid-sentence.
            var subtitle = Qwen3AsrWordSegmenter.BuildSubtitle(
                words,
                SpeechToTextPostProcessor.GetParagraphMaxChars(),
                Qwen3AsrWordSegmenter.DefaultMaxCharsCjk);

            FixNegativeDuration(subtitle);
            var postProcessedSubtitle = PostProcess(subtitle);

            if (_audioClips != null && ResultAudioClips.Count > 0)
            {
                var outputAudioClip = ResultAudioClips.FirstOrDefault(p => p.AudioFileName == _videoFileName);
                if (outputAudioClip != null)
                {
                    outputAudioClip.Transcription = new Subtitle(postProcessedSubtitle);
                }
            }

            Dispatcher.UIThread.Invoke<Task>(async () =>
            {
                LogToConsole($"Speech to text ({settings.WhisperChoice}) done in {_sw.Elapsed}{Environment.NewLine}");
                ProgressValue = 100;
                await MakeResult(postProcessedSubtitle);
            });
        }
        catch (Exception ex)
        {
            Se.LogError(ex, $"Failed to read Qwen3 ASR CPP output JSON '{jsonPath}'");
            // Persist the offending output so the failure is diagnosable — the temp .json is
            // deleted below, so logging its raw content here is the only record (issue #11717,
            // #11375). Force the write: the "write tools log" setting is off by default, so without
            // this the JSON that caused the parse error never reaches the user's bug report.
            var loggedJson = string.IsNullOrEmpty(rawJson)
                ? "<output JSON could not be read>"
                : rawJson;
            Se.WriteToolsLog($"Qwen3 ASR CPP output JSON failed to parse ({ex.Message}):{Environment.NewLine}{loggedJson}", true);
            Dispatcher.UIThread.Invoke<Task>(async () =>
            {
                LogToConsole($"Speech to text ({settings.WhisperChoice}) failed: {ex.Message}{Environment.NewLine}");
                if (ex is JsonException)
                {
                    LogToConsole($"The Qwen3 ASR engine produced output that could not be read. This is usually a problem with the engine or the chosen forced aligner (e.g. with some non-Latin scripts). Try re-running, a different model/aligner, or report it at {new Qwen3AsrCppEngine().Url}{Environment.NewLine}");
                }
                ProgressValue = 100;
                IsTranscribeEnabled = true;
                await Task.CompletedTask;
            });
        }
        finally
        {
            try
            {
                File.Delete(jsonPath);
            }
            catch
            {
                // ignore
            }
        }
    }

    /// <summary>
    /// Reachability check before running a transcription. Sends HEAD to the
    /// URL's authority (scheme://host:port/) — NOT the transcription endpoint
    /// path itself. We only confirm the server is up; many STT servers will
    /// 404 the root path, and any 2xx/3xx/4xx still proves the server
    /// answered. Network/DNS/timeout failures bubble up as the returned
    /// error string, which the caller displays to the user.
    /// </summary>
    private static async Task<string?> ProbeOpenAiUrlAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return $"Invalid URL: '{url}'";
        }

        // Apply the 8-second probe deadline via a linked CTS so we can reuse
        // the shared HttpClient (whose Timeout is InfiniteTimeSpan) without
        // mutating it.
        using var probeCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        probeCts.CancelAfter(TimeSpan.FromSeconds(8));

        try
        {
            var baseUri = new Uri(uri.GetLeftPart(UriPartial.Authority));
            using var request = new HttpRequestMessage(HttpMethod.Head, baseUri);
            using var response = await OpenAiSttService.SharedHttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, probeCts.Token);
            return null;
        }
        catch (OperationCanceledException)
        {
            // If the caller cancelled, propagate; if our probe timed out, surface a clear message.
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return "Probe timed out after 8 seconds";
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private async Task ProcessOnlineSttTranscription(IOnlineSttEngine engine, string audioFileName, string? language = null, CancellationToken cancellationToken = default)
    {
        // Online STT engines read their config from Configuration.Settings.Tools,
        // so the user's in-window edits (URL, key, model, prompt, ...) must be
        // persisted before we read them. The transcribe action is the commit
        // moment for these engines — there is no separate OK button.
        SaveSettings();

        // The load-time migration misses a window left open past OpenAI's shutdown date, or
        // an endpoint switched to api.openai.com while the window is open - so check what is
        // about to be sent, and show the swapped model in the window too.
        if (engine is OpenAiCompatibleSttEngine &&
            OpenAiSttModelRetirement.Migrate(Se.Settings.Tools, DateTime.Today))
        {
            var migratedModel = Se.Settings.Tools.OpenAiCompatibleSttModel;
            Dispatcher.UIThread.Post(() => OpenAiCompatibleSttModel = migratedModel);
        }

        _onlineDetectedLanguage = null;

        var transcriber = engine.CreateTranscriber(out var configError);
        if (transcriber == null)
        {
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                await MessageBox.Show(Window!,
                    Se.Language.General.ConfigurationRequired,
                    configError ?? Se.Language.General.OpenAiCompatibleSttUrlMissing);
                FailCurrentOnlineSttJob();
            });
            return;
        }

        ProgressText = Se.Language.Video.AudioToText.Transcribing;
        ProgressValue = 5;

        string? probeError;
        try
        {
            probeError = await ProbeOpenAiUrlAsync(engine.ProbeUrl, cancellationToken);
            if (probeError != null)
            {
                LogToConsole($"Online STT endpoint probe failed: {probeError}. Retrying...");
                // Brief delay so transient DNS/socket hiccups have a chance to recover before retrying.
                await Task.Delay(300, cancellationToken);
                probeError = await ProbeOpenAiUrlAsync(engine.ProbeUrl, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // This runs as a fire-and-forget task, so a cancel during the probe phase
            // (up to two 8-second probes) must reset the UI here — nothing downstream
            // will, and the window would otherwise be stuck on a live progress bar.
            LogToConsole("Transcription cancelled by user");
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                IsTranscribeEnabled = true;
                HideProgressBar();
            });
            return;
        }

        if (probeError != null)
        {
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                await MessageBox.Show(Window!,
                    Se.Language.General.TranscriptionError,
                    string.Format(Se.Language.General.OpenAiCompatibleSttUrlNotResponding, probeError));
                FailCurrentOnlineSttJob();
            });
            return;
        }

        ProgressValue = 10;

        var subtitle = new Subtitle();
        var segmentCount = 0;

        try
        {
            var service = transcriber;

            var segmentProgress = new Progress<OpenAiCompatibleSegment>(seg =>
            {
                Interlocked.Increment(ref segmentCount);
                LogToConsole($"  Segment #{segmentCount}: {TimeSpan.FromSeconds(seg.Start):mm\\:ss\\.fff} -> {TimeSpan.FromSeconds(seg.End):mm\\:ss\\.fff}: {seg.Text.Trim()}");
                if (_startTicks > 0)
                {
                    var durationMs = (DateTime.UtcNow.Ticks - _startTicks) / 10_000;
                    ElapsedText = $"Time elapsed: {new TimeCode(durationMs).ToShortDisplayString()}";
                }
                if (_videoInfo.TotalSeconds > 0)
                {
                    SetProgressBarPct(seg.End / _videoInfo.TotalSeconds * 100.0);
                }
                lock (subtitle.Paragraphs)
                {
                    var text = seg.Text.Trim();
                    if (!string.IsNullOrEmpty(text))
                    {
                        subtitle.Paragraphs.Add(new Paragraph(text, seg.Start * 1000.0, seg.End * 1000.0));
                    }
                }
            });

            // Engines report status lines (model, language, segment count) here. Without it
            // the console log stayed empty for every online engine but streaming OpenAI (#17467).
            // OpenAiSttService reports streamed text deltas on this channel instead, and its
            // segments are already logged via segmentProgress, so it gets none.
            IProgress<string>? statusProgress = service is OpenAiSttService
                ? null
                : new Progress<string>(s => LogToConsole(s));

            var audioSizeBytes = new FileInfo(audioFileName).Length;
            var exceedsDurationCap = engine.MaxChunkSeconds > 0 && _videoInfo.TotalSeconds > engine.MaxChunkSeconds;
            if ((audioSizeBytes > engine.UploadThresholdBytes || exceedsDurationCap) && _videoInfo.TotalSeconds > 0)
            {
                LogToConsole($"Audio file is {audioSizeBytes / (1024 * 1024)} MB — splitting into chunks to stay under the upload cap");
                await TranscribeInChunksAsync(service, engine, audioFileName, language, subtitle, segmentProgress, cancellationToken, statusProgress);
            }
            else
            {
                var response = await service.TranscribeAsync(audioFileName, language, statusProgress, segmentProgress, cancellationToken);
                RememberDetectedLanguage(response);
                IngestTranscriptionResponse(
                    response,
                    subtitle,
                    offsetSeconds: 0.0,
                    chunkEndSeconds: _videoInfo.TotalSeconds,
                    paragraphsBeforeResponse: 0);
            }

            ProgressValue = 90;
            ProgressText = Se.Language.General.ProcessingResponse;

            ProgressValue = 100;
            ProgressText = Se.Language.General.TranscriptionComplete;
            LogToConsole($"Transcription completed: {subtitle.Paragraphs.Count} segment(s)");

            var postProcessedSubtitle = PostProcess(subtitle);

            if (_audioClips != null && ResultAudioClips.Count > 0)
            {
                // Match on _videoFileName (the original clip), NOT audioFileName:
                // for the OpenAI engine audioFileName is a transcoded temp file
                // (e.g. <GUID>.mp3) that never equals a clip's AudioFileName, so
                // matching on it would leave Transcription unset and the selected
                // line empty. Mirrors the whisper paths above.
                var outputAudioClip = ResultAudioClips.FirstOrDefault(p => p.AudioFileName == _videoFileName);
                if (outputAudioClip != null)
                {
                    outputAudioClip.Transcription = new Subtitle(postProcessedSubtitle);
                }
            }

            await Dispatcher.UIThread.InvokeAsync(async () => await MakeResult(postProcessedSubtitle));
        }
        catch (OperationCanceledException)
        {
            LogToConsole("Transcription cancelled by user");
            if (subtitle.Paragraphs.Count > 0)
            {
                LogToConsole($"Returning {subtitle.Paragraphs.Count} partial segment(s)");
                var postProcessedSubtitle = PostProcess(subtitle);

                if (_audioClips != null && ResultAudioClips.Count > 0)
                {
                    // See note above: match the original clip via _videoFileName,
                    // not the transcoded temp file passed as audioFileName.
                    var outputAudioClip = ResultAudioClips.FirstOrDefault(p => p.AudioFileName == _videoFileName);
                    if (outputAudioClip != null)
                    {
                        outputAudioClip.Transcription = new Subtitle(postProcessedSubtitle);
                    }
                }

                await Dispatcher.UIThread.InvokeAsync(async () => await MakeResult(postProcessedSubtitle));
            }
            else
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    FailCurrentOnlineSttJob();
                    HideProgressBar();
                });
            }
        }
        catch (HttpRequestException ex)
        {
            // Log the full exception before simplifying the dialog text — the
            // response body (e.g. DashScope's error code, or xAI's "check the
            // URL" for a wrong endpoint path) is the only clue to what actually
            // failed. Force the write: "write tools log" is off by default, so
            // without it the server's answer is gone the moment the user closes
            // the dialog (issue #12860).
            Se.WriteToolsLog($"Online STT transcription failed ({engine.Name}): {ex}", true);

            var message = ex.Message;
            if (message.Contains("401") || message.Contains("Unauthorized"))
            {
                message = Se.Language.General.UnauthorizedApiKey;
                if (engine is DashScopeQwen3SttEngine)
                {
                    // DashScope keys are region-scoped: a China (Beijing) key is
                    // rejected by the international endpoint and vice versa.
                    message += Environment.NewLine + Environment.NewLine + Se.Language.General.DashScopeSttRegionKeyHint;
                }
            }
            else if (message.Contains("timeout") || message.Contains("timed out"))
            {
                message = Se.Language.General.RequestTimeout;
            }
            else if (IsModelRejectedByServer(ex, engine))
            {
                message += Environment.NewLine + Environment.NewLine + Se.Language.General.OpenAiCompatibleSttModelRejectedHint;
            }

            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                await MessageBox.Show(Window!, Se.Language.General.TranscriptionError, message);
                FailCurrentOnlineSttJob();
            });
        }
        catch (TimeoutException ex)
        {
            // Raised by the online STT services when their own timeout fires
            // (distinct from a user cancel, which arrives as
            // OperationCanceledException above).
            Se.WriteToolsLog($"Online STT transcription timed out ({engine.Name}): {ex.Message}", true);

            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                await MessageBox.Show(Window!, Se.Language.General.TranscriptionError, Se.Language.General.RequestTimeout);
                IsTranscribeEnabled = true;
            });

            if (subtitle.Paragraphs.Count > 0)
            {
                LogToConsole($"Timed out - returning {subtitle.Paragraphs.Count} partial segment(s)");
                var postProcessedSubtitle = PostProcess(subtitle);

                if (_audioClips != null && ResultAudioClips.Count > 0)
                {
                    // See note above: match the original clip via _videoFileName,
                    // not the transcoded temp file passed as audioFileName.
                    var outputAudioClip = ResultAudioClips.FirstOrDefault(p => p.AudioFileName == _videoFileName);
                    if (outputAudioClip != null)
                    {
                        outputAudioClip.Transcription = new Subtitle(postProcessedSubtitle);
                    }
                }

                await Dispatcher.UIThread.InvokeAsync(async () => await MakeResult(postProcessedSubtitle));
            }
        }
        catch (Exception ex)
        {
            Se.WriteToolsLog($"Online STT transcription failed ({engine.Name}): {ex}", true);

            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                await MessageBox.Show(Window!, Se.Language.General.TranscriptionError, $"{Se.Language.General.TranscriptionFailed}: {ex.Message}");
                FailCurrentOnlineSttJob();
            });
        }
        finally
        {
            _openAiCts?.Dispose();
            _openAiCts = null;
        }
    }

    /// <summary>
    /// Merge one TranscribeAsync response into the running subtitle. If the
    /// streaming progress callback already added the segments for this slice
    /// (paragraph count grew while we were waiting), do nothing — that's the
    /// common case. Otherwise fall back to whatever the non-streaming
    /// response gave us, with absolute timestamps obtained by adding the
    /// slice's offset into the source audio. <paramref name="chunkEndSeconds"/>
    /// is the absolute end time of this slice and is used to span the
    /// text-only fallback paragraph across the chunk's duration; otherwise
    /// chunks after the first would get zero-duration paragraphs.
    /// </summary>
    private static void IngestTranscriptionResponse(
        OpenAiCompatibleSttResponse response,
        Subtitle subtitle,
        double offsetSeconds,
        double chunkEndSeconds,
        int paragraphsBeforeResponse)
    {
        lock (subtitle.Paragraphs)
        {
            if (subtitle.Paragraphs.Count > paragraphsBeforeResponse)
            {
                return;
            }

            if (response.Segments != null && response.Segments.Count > 0)
            {
                foreach (var segment in response.Segments.OrderBy(s => s.Start))
                {
                    var text = segment.Text.Trim();
                    if (!string.IsNullOrEmpty(text))
                    {
                        subtitle.Paragraphs.Add(new Paragraph(
                            text,
                            (segment.Start + offsetSeconds) * 1000.0,
                            (segment.End + offsetSeconds) * 1000.0));
                    }
                }
                return;
            }

            if (!string.IsNullOrEmpty(response.Text))
            {
                // No segment timings (e.g. OpenRouter's Whisper returns only
                // `text`): split into sentences and spread the slice's duration
                // across them by length, so the result isn't one giant cue
                // (issue #12154). Falling back to a historical 5 s window only
                // when we genuinely don't know the end.
                var startMs = offsetSeconds * 1000.0;
                var endMs = chunkEndSeconds > offsetSeconds
                    ? chunkEndSeconds * 1000.0
                    : startMs + 5000.0;
                AddTextAsTimedSentences(subtitle, response.Text.Trim(), startMs, endMs);
            }
        }
    }

    /// <summary>
    /// Split a block of transcript text into sentence-sized paragraphs and
    /// distribute the [<paramref name="startMs"/>, <paramref name="endMs"/>]
    /// window across them proportionally to each sentence's length. Used for
    /// providers that return only recognized text with no per-segment timings.
    /// Language-agnostic: breaks on Latin and CJK sentence punctuation.
    /// </summary>
    internal static void AddTextAsTimedSentences(Subtitle subtitle, string text, double startMs, double endMs)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var sentences = SplitIntoSentences(text);
        var totalChars = sentences.Sum(s => s.Length);
        if (sentences.Count <= 1 || totalChars == 0 || endMs <= startMs)
        {
            var end = endMs > startMs ? endMs : startMs + 2000.0;
            subtitle.Paragraphs.Add(new Paragraph(text.Trim(), startMs, end));
            return;
        }

        var span = endMs - startMs;
        var cursor = startMs;
        for (var i = 0; i < sentences.Count; i++)
        {
            var duration = span * ((double)sentences[i].Length / totalChars);
            var pEnd = i == sentences.Count - 1 ? endMs : cursor + duration;
            subtitle.Paragraphs.Add(new Paragraph(sentences[i].Trim(), cursor, pEnd));
            cursor = pEnd;
        }
    }

    /// <summary>
    /// Break text into sentences, keeping trailing sentence punctuation. Handles
    /// Latin (. ! ?) and CJK (。！？…) terminators; returns the whole string as a
    /// single element when it has no sentence punctuation.
    /// </summary>
    internal static List<string> SplitIntoSentences(string text)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return result;
        }

        var matches = SentenceRegex.Matches(text.Trim());
        foreach (Match m in matches)
        {
            var sentence = m.Value.Trim();
            if (sentence.Length > 0)
            {
                result.Add(sentence);
            }
        }

        if (result.Count == 0)
        {
            result.Add(text.Trim());
        }

        return result;
    }

    /// <summary>
    /// Split audioFileName into ~23 MB pieces, snap each cut to nearby silence
    /// via ffmpeg silencedetect, then upload each chunk sequentially with
    /// segment timestamps offset back to absolute time. Any chunk failure
    /// aborts the run; partial subtitle so far is preserved by the outer
    /// catch-blocks like the single-file path.
    /// </summary>
    private async Task TranscribeInChunksAsync(
        ISttTranscriber service,
        IOnlineSttEngine engine,
        string audioFileName,
        string? language,
        Subtitle subtitle,
        IProgress<OpenAiCompatibleSegment> segmentProgress,
        CancellationToken cancellationToken,
        IProgress<string>? statusProgress = null)
    {
        var totalSeconds = _videoInfo.TotalSeconds;
        var fileSize = new FileInfo(audioFileName).Length;
        var chunkCount = OpenAiSttChunker.ComputeChunkCount(fileSize, engine.ChunkSizeBytes);
        if (engine.MaxChunkSeconds > 0)
        {
            chunkCount = Math.Max(chunkCount, (int)Math.Ceiling(totalSeconds / engine.MaxChunkSeconds));
        }

        var ffmpegPath = Se.Settings.General.FfmpegPath;
        if (!File.Exists(ffmpegPath))
        {
            ffmpegPath = "ffmpeg";
        }

        LogToConsole($"Running silencedetect on audio file...");
        var silences = await OpenAiSttChunker.DetectSilenceIntervalsAsync(
            ffmpegPath, audioFileName, cancellationToken: cancellationToken);
        LogToConsole($"  Found {silences.Count} silence interval(s); computing {chunkCount} chunk boundaries");

        var boundaries = OpenAiSttChunker.ComputeAdjustedBoundaries(totalSeconds, chunkCount, silences);
        var extension = Path.GetExtension(audioFileName);

        for (var i = 0; i < boundaries.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var boundary = boundaries[i];
            var chunkPath = Path.Combine(GetSttTempFolder(), $"se-stt-chunk-{Guid.NewGuid()}{extension}");
            // Register before extraction so a throw mid-extract still drains
            // the (possibly partial) file via the outer _filesToDelete sweep.
            _filesToDelete.Add(chunkPath);

            LogToConsole(
                $"Chunk {i + 1}/{boundaries.Count}: " +
                $"{TimeSpan.FromSeconds(boundary.StartSeconds):mm\\:ss} → {TimeSpan.FromSeconds(boundary.EndSeconds):mm\\:ss}");

            try
            {
                var extractOk = await OpenAiSttChunker.ExtractChunkAsync(
                    ffmpegPath, audioFileName, chunkPath,
                    boundary.StartSeconds, boundary.DurationSeconds, cancellationToken);
                if (!extractOk)
                {
                    throw new InvalidOperationException(
                        $"ffmpeg failed to extract chunk {i + 1}/{boundaries.Count} " +
                        $"({boundary.StartSeconds:0.##}s → {boundary.EndSeconds:0.##}s) from {audioFileName}");
                }

                // Wrap the caller's segment progress so streaming segments coming
                // from this chunk get offset back to absolute time before the UI
                // sees them.
                var offsetSeconds = boundary.StartSeconds;
                var offsettingProgress = new Progress<OpenAiCompatibleSegment>(seg =>
                {
                    segmentProgress.Report(new OpenAiCompatibleSegment
                    {
                        Id = seg.Id,
                        Start = seg.Start + offsetSeconds,
                        End = seg.End + offsetSeconds,
                        Text = seg.Text,
                    });
                });

                int paragraphsBeforeChunk;
                lock (subtitle.Paragraphs)
                {
                    paragraphsBeforeChunk = subtitle.Paragraphs.Count;
                }

                var chunkResponse = await service.TranscribeAsync(
                    chunkPath, language, statusProgress, offsettingProgress, cancellationToken);

                RememberDetectedLanguage(chunkResponse);
                IngestTranscriptionResponse(
                    chunkResponse,
                    subtitle,
                    offsetSeconds,
                    chunkEndSeconds: boundary.EndSeconds,
                    paragraphsBeforeChunk);
            }
            finally
            {
                // Delete this chunk as soon as we're done with it instead of
                // accumulating up to N×23 MB of WAV in temp for long runs. The
                // entry stays in _filesToDelete for the outer sweep as a
                // safety net in case Delete throws here.
                try { if (File.Exists(chunkPath))
                {
                    File.Delete(chunkPath);
                } } catch { /* swept later */ }
            }
        }
    }

    /// <summary>
    /// Fixes small/small-negative durations in the subtitle by taking time from prevoius subtitle line.
    /// </summary>
    private static void FixNegativeDuration(Subtitle subtitle)
    {
        for (int i = 0; i < subtitle.Paragraphs.Count; i++)
        {
            var paragraph = subtitle.Paragraphs[i];
            if (i > 0 &&
                paragraph.DurationTotalMilliseconds < 5 && paragraph.DurationTotalMilliseconds > -20 && paragraph.StartTime.TotalMilliseconds > 20)
            {
                var prev = subtitle.Paragraphs[i - 1];
                if (prev.DurationTotalMilliseconds < 50)
                {
                    continue;
                }

                paragraph.StartTime.TotalMilliseconds = paragraph.EndTime.TotalMilliseconds - 10;
                if (prev.EndTime.TotalMilliseconds > paragraph.StartTime.TotalMilliseconds)
                {
                    prev.EndTime.TotalMilliseconds = paragraph.StartTime.TotalMilliseconds;
                }
            }
        }
    }

    private string GetProgressText()
    {
        if (IsBatchMode)
        {
            return string.Format(Se.Language.Video.AudioToText.TranscribingXOfY, _batchIndex + 1, _jobItems.Count);
        }
        else if (ProgressValue >= 1)
        {
            // The number keeps the progress readable even where the bar fill is hard to see (#15836).
            return $"{Se.Language.Video.AudioToText.Transcribing} {(int)ProgressValue}%";
        }
        else
        {
            return Se.Language.Video.AudioToText.Transcribing;
        }
    }

    /// <summary>
    /// Batch "done" dialog: one card per generated subtitle with show in folder / copy path
    /// (failed media keep their status), instead of a plain "Videos converted: N" message box -
    /// which was also wrong for audio files (#16673).
    /// </summary>
    private async Task ShowBatchResultAsync()
    {
        var runTime = TimeSpan.FromTicks(DateTime.UtcNow.Ticks - _runStartTicks);
        var elapsed = runTime.TotalHours >= 1
            ? $"{(int)runTime.TotalHours}:{runTime.Minutes:00}:{runTime.Seconds:00}"
            : $"{runTime.Minutes}:{runTime.Seconds:00}";

        var files = _jobItems
            .Select(p =>
            {
                var isSuccess = p.Status == Se.Language.General.Converted && File.Exists(p.OutputSubtitleFileName);
                return new SavedFileItem(isSuccess ? p.OutputSubtitleFileName : p.InputVideoFileName, isSuccess, p.Status);
            })
            .ToList();
        var doneCount = files.Count(p => p.IsSuccess);
        var headline = doneCount == files.Count
            ? string.Format(Se.Language.Video.AudioToText.SubtitleFilesGeneratedX, doneCount)
            : string.Format(Se.Language.Video.AudioToText.SubtitleFilesGeneratedXOfY, doneCount, files.Count);

        await _windowService.ShowDialogAsync<PromptFilesSavedWindow, PromptFilesSavedViewModel>(Window!, vm =>
        {
            vm.Initialize(Se.Language.Video.AudioToText.SubtitleFilesGenerated, headline, files, elapsed);
        });
    }

    /// <summary>
    /// Sets a batch row's status from its transcription result. A row with no text must be
    /// marked Error here, not left alone: the batch list is reused between runs, so a row
    /// left untouched keeps the Converted of an earlier run and is counted as converted
    /// in the closing summary (#15206).
    /// </summary>
    internal static void ApplyBatchItemResult(SpeechToTextJobItem item, Subtitle? transcribedSubtitle)
    {
        item.Status = transcribedSubtitle != null && transcribedSubtitle.Paragraphs.Count > 0
            ? Se.Language.General.Converted
            : Se.Language.General.Error;
    }

    /// <summary>
    /// Clears every row's status before a new batch run, so statuses from an earlier run
    /// (e.g. a CPU run before a failing CUDA run, #15206) do not look like results of this one.
    /// </summary>
    internal static void ResetBatchStatuses(IEnumerable<SpeechToTextJobItem> items)
    {
        foreach (var item in items)
        {
            item.Status = string.Empty;
            item.OutputSubtitleFileName = string.Empty;
        }
    }

    private void StartNext(Subtitle? transcribedSubtitle)
    {
        var currentItem = _jobItems[_batchIndex];
        ApplyBatchItemResult(currentItem, transcribedSubtitle);
        if (currentItem.Status == Se.Language.General.Converted)
        {
            var languageCode = AddLanguageCodeToFileName ? GetFileNameLanguageCode(transcribedSubtitle) : null;
            var text = new SubRip().ToText(transcribedSubtitle, string.Empty);
            try
            {
                var path = WriteBatchSubtitle(currentItem.InputVideoFileName, languageCode, _batchOutputFolder, text);
                LastBatchSubtitleFileName = path;
                currentItem.OutputSubtitleFileName = path;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                currentItem.Status = Se.Language.General.Error;
                SeLogger.Error(ex, $"Unable to save batch subtitles for {currentItem.InputVideoFileName}");
            }
        }

        // Delete temp files from the just-finished item so disk usage doesn't grow across long batches
        DeleteTempFiles();
        _filesToDelete.Clear();

        _batchIndex++;
        if (_batchIndex < _jobItems.Count)
        {
            ProgressValue = 0;
            _startTicks = 0;
            _endSeconds = 0;
            _showProgressPct = -1;
            _outputText.Clear();
            ConsoleLog = string.Empty;
            ProgressText = string.Empty;
            ElapsedText = string.Empty;
            EstimatedText = string.Empty;

            var jobItem = _jobItems[_batchIndex];
            _videoFileName = jobItem.InputVideoFileName;
            _videoInfo.TotalMilliseconds = jobItem.MediaInfo.Duration.TotalMilliseconds;
            _videoInfo.TotalSeconds = jobItem.MediaInfo.Duration.TotalSeconds;
            _videoInfo.Width = jobItem.MediaInfo.Dimension.Width;
            _videoInfo.Height = jobItem.MediaInfo.Dimension.Height;

            ProgressOpacity = 1;
            ProgressText = Se.Language.General.GeneratingAudioFile;
            _startTicks = DateTime.UtcNow.Ticks;

            Dispatcher.UIThread.Post(() =>
            {
                if (BatchGrid == null)
                {
                    return;
                }

                BatchGrid.SelectedItem = jobItem;
                BatchGrid.ScrollIntoView(jobItem);
            });

            var startGenerateAudioFileOk = GenerateAudioFile(_videoFileName, _audioTrackNumber);
            if (!startGenerateAudioFileOk)
            {
                // Nothing was started, so no timer will ever fire for this item -
                // without this the batch just stalls with a frozen progress bar.
                // Mark the item failed and move on; the closing summary reports it.
                jobItem.Status = Se.Language.General.Error;
                StartNext(null);
            }

            return;
        }

        var failed = _jobItems.Count(p => p.Status != Se.Language.General.Converted);

        Dispatcher.UIThread.Invoke<Task>(async () =>
        {
            _timerWhisper.Stop();
            await Task.Delay(250);
            HideProgressBar();
            ProgressText = string.Empty;
            EstimatedText = string.Empty;
            ElapsedText = string.Empty;

            if (_audioClips != null)
            {
                await FinishAudioClips();
                return;
            }

            await ShowBatchResultAsync();

            IsTranscribeEnabled = true;

            if (failed == 0)
            {
                OkPressed = true;
                Window?.Close();
            }
        });
    }

    private int CountTranscribedAudioClips() => ResultAudioClips.Count(p => p.Transcription.Paragraphs.Count > 0);

    /// <summary>
    /// End of an audio clip run ("speech to text selected lines"). The clips that were
    /// transcribed are delivered even when others failed - a clip of only music or silence
    /// comes back empty and counts as failed, and that used to throw away every other line of
    /// the run (#15497). With failures the user picks: apply what was transcribed, retry only
    /// the failed clips, or go back to the dialog.
    /// </summary>
    private async Task FinishAudioClips()
    {
        var total = ResultAudioClips.Count;
        var transcribed = CountTranscribedAudioClips();
        if (transcribed == total)
        {
            OkPressed = true;
            Window?.Close();
            return;
        }

        if (transcribed == 0)
        {
            await MessageBox.Show(
                Window!,
                Se.Language.Video.AudioToText.Title,
                string.Format(Se.Language.Video.AudioToText.NoLinesTranscribed, total),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            IsTranscribeEnabled = true;
            return;
        }

        var answer = await MessageBox.Show(
            Window!,
            Se.Language.Video.AudioToText.Title,
            string.Format(Se.Language.Video.AudioToText.LinesTranscribedXOfYFailedZ, transcribed, total, total - transcribed),
            MessageBoxButtons.Cancel,
            MessageBoxIcon.Question,
            Se.Language.Video.AudioToText.ApplyTranscribedLines,
            Se.Language.Video.AudioToText.RetryFailedLines);

        IsTranscribeEnabled = true;
        if (answer == MessageBoxResult.Custom1)
        {
            OkPressed = true;
            Window?.Close();
        }
        else if (answer == MessageBoxResult.Custom2)
        {
            _retryFailedClipsOnly = true;
            Dispatcher.UIThread.Post(() => TranscribeCommand.Execute(null));
        }
    }

    /// <summary>
    /// A cancelled audio clip run: the clips finished before the cancel are offered instead of
    /// being dropped with the rest (#15497). Returns true when the dialog was closed with them.
    /// </summary>
    private async Task<bool> OfferTranscribedAudioClipsAfterCancel()
    {
        if (_audioClips == null)
        {
            return false;
        }

        var transcribed = CountTranscribedAudioClips();
        if (transcribed == 0)
        {
            return false;
        }

        var answer = await MessageBox.Show(
            Window!,
            Se.Language.Video.AudioToText.Title,
            string.Format(Se.Language.Video.AudioToText.LinesTranscribedXOfYCancelled, transcribed, ResultAudioClips.Count),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return false;
        }

        OkPressed = true;
        Window?.Close();
        return true;
    }

    public static string GetSubtitleFileName(string videoFileName, string? languageCode, string? outputFolder = null)
    {
        return FindSubtitleFileName(videoFileName, languageCode, outputFolder, path => !File.Exists(path));
    }

    internal static string WriteBatchSubtitle(string videoFileName, string? languageCode, string? outputFolder, string text)
    {
        FileStream? stream = null;
        var path = FindSubtitleFileName(videoFileName, languageCode, outputFolder, candidate =>
        {
            try
            {
                stream = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write);
                return true;
            }
            catch (IOException ex) when (ex is not PathTooLongException && File.Exists(candidate))
            {
                return false;
            }
        });

        using (stream)
        using (var writer = new StreamWriter(stream!))
        {
            writer.Write(text);
        }

        return path;
    }

    internal static string FindSubtitleFileName(string videoFileName, string? languageCode, string? outputFolder,
        Func<string, bool> tryClaim)
    {
        // Only the granted video name can exist in a document portal video folder.
        var folder = !string.IsNullOrEmpty(outputFolder) && DocumentPortal.IsPortalPath(videoFileName)
            ? outputFolder
            : Path.GetDirectoryName(videoFileName);
        var stem = Path.GetFileNameWithoutExtension(videoFileName);
        var ending = string.IsNullOrWhiteSpace(languageCode) ? ".srt" : "." + languageCode + ".srt";
        var unit = FileNameLengthHelper.PlatformUnit;
        var limit = 255;
        var lengthRetries = 0;
        var count = 1;
        while (true)
        {
            // Reserve the entire suffix again when the counter gains a digit.
            var suffix = count == 1 ? ending : "_" + count + ending;
            var name = FileNameLengthHelper.FitStem(stem, suffix, unit, limit) + suffix;
            var candidate = Path.Combine(folder!, name);
            try
            {
                if (tryClaim(candidate))
                {
                    return candidate;
                }

                count++;
            }
            catch (PathTooLongException) when (limit > 32)
            {
                // Try a byte budget on mounted volumes. Keep close misses precise, then
                // back off quickly if the directory itself might be too long.
                unit = FileNameLengthHelper.Unit.Utf8Bytes;
                var bytes = Encoding.UTF8.GetByteCount(name);
                var step = ++lengthRetries <= 4 ? 1 : 32;
                limit = Math.Min(limit, bytes - step);
                if (limit <= Encoding.UTF8.GetByteCount(suffix))
                {
                    throw;
                }
            }
        }
    }

    /// <summary>
    /// The language code to embed in a generated subtitle file name ("video.en.srt"),
    /// or null when no usable code can be determined. "Translate to English" gives "en";
    /// otherwise the configured language (selected language, else the online engine's hint)
    /// is weighed against the language detected from the transcript text, which wins when
    /// it clearly contradicts the configuration (#17098) - see SpeechToTextFileNameLanguage.
    /// "auto" is never usable as a file name token.
    /// </summary>
    private string? GetFileNameLanguageCode(Subtitle? transcript)
    {
        var configuredCode = SelectedLanguage?.Code;
        if (!DoTranslateToEnglish && (string.IsNullOrWhiteSpace(configuredCode) || IsAutoOrMultilingual(configuredCode)))
        {
            configuredCode = GetOnlineEngineLanguageHint();
        }

        return GetFileNameLanguageCode(DoTranslateToEnglish, configuredCode, transcript);
    }

    /// <param name="translateToEnglish">Whisper "translate to English" is on.</param>
    /// <param name="configuredLanguage">Selected language or online hint, as configured (may be "auto" or a full name).</param>
    /// <param name="transcript">The finished transcript, or null.</param>
    internal static string? GetFileNameLanguageCode(bool translateToEnglish, string? configuredLanguage, Subtitle? transcript)
    {
        if (translateToEnglish)
        {
            return SpeechToTextFileNameLanguage.Resolve(true, null, null, 0);
        }

        var configuredCode = IsAutoOrMultilingual(configuredLanguage) ? null : NormalizeFileNameLanguageCode(configuredLanguage);

        string? detectedCode = null;
        var detectedWordScore = 0;
        if (transcript != null)
        {
            var detected = LanguageAutoDetect.AutoDetectGoogleLanguageOrNull(transcript);
            detectedCode = NormalizeFileNameLanguageCode(detected);
            if (detectedCode != null)
            {
                var fromWords = LanguageAutoDetect.AutoDetectGoogleLanguageFromWordsOrNull(transcript, out var score);
                if (string.Equals(fromWords, detected, StringComparison.OrdinalIgnoreCase))
                {
                    detectedWordScore = score;
                }
            }
        }

        return SpeechToTextFileNameLanguage.Resolve(false, configuredCode, detectedCode, detectedWordScore);
    }

    /// <summary>
    /// Maps a language token to a code usable as a file name part, or null when it can't be.
    /// The token may come from the online engines' free-text "language hint" setting, so it
    /// can be a full name ("English" - the APIs accept those) or any arbitrary text; a full
    /// name is mapped to its whisper code and anything not code-shaped is dropped rather than
    /// embedded in the file name (path separators and the like would make the save throw).
    /// </summary>
    internal static string? NormalizeFileNameLanguageCode(string? languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            return null;
        }

        var token = languageCode.Trim();
        var match = WhisperLanguage.Languages.FirstOrDefault(p =>
            p.Code.Equals(token, StringComparison.OrdinalIgnoreCase) ||
            p.Name.Equals(token, StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            return match.Code;
        }

        // Unknown but code-shaped ("pt-BR", "yue") - keep as typed, lowercased. A script
        // subtag ("sr-Latn", "zh-Hant") is longer but still a code; a 7+ letter word isn't.
        var dash = token.IndexOf('-');
        var isScriptTag = token.Length <= 8 && dash is 2 or 3 && token.Length - dash - 1 == 4;
        if ((token.Length <= 6 || isScriptTag) && token.All(c => char.IsAsciiLetter(c) || c == '-'))
        {
            return token.ToLowerInvariant();
        }

        return null;
    }

    private Subtitle PostProcess(Subtitle transcript)
    {
        var languageCode = SelectedLanguage?.Code;
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            // Online engines null out SelectedLanguage; fall back to their configured
            // language hint so post-processing (merge/split/casing) still runs (issue
            // #12154). With no hint we can't pick language-specific rules safely, so
            // leave the transcript as-is.
            languageCode = GetOnlineEngineLanguageHint();
        }

        if (string.IsNullOrWhiteSpace(languageCode))
        {
            // Last resort: read the language off the transcript itself. Providers
            // that never report one leave the hint fallback empty - xAI's /v1/stt
            // documents its "language" response field as "currently empty" - and
            // without a code the whole post-processing step is skipped (#12877).
            languageCode = LanguageAutoDetect.AutoDetectGoogleLanguageOrNull(transcript);
        }

        if (string.IsNullOrWhiteSpace(languageCode))
        {
            // Multiple replace needs no language - the user's corrections still apply.
            ApplyMultipleReplace(transcript);
            return transcript;
        }

        if (DoAdjustTimings || DoPostProcessing)
        {
            ProgressText = Se.Language.Video.PostProcessing;
        }

        var postProcessor = new SpeechToTextPostProcessor(DoTranslateToEnglish ? "en" : languageCode)
        {
            ParagraphMaxChars = SpeechToTextPostProcessor.GetParagraphMaxChars(),
            RemoveNonSpeechLines = Se.Settings.Tools.AudioToText.WhisperPostProcessingRemoveNonSpeechLines,
            RemoveRepeatedLines = Se.Settings.Tools.AudioToText.WhisperPostProcessingRemoveRepeatedLines,
            // The engine's own parameters, so word-highlighted output is left alone by the
            // merge/split steps (they are stored per engine, not in one global setting).
            EngineCommandLineArguments = GetEffectiveSelectedEngine()?.CommandLineParameter ?? string.Empty,
        };

        WavePeakData2? wavePeaks = null;
        if (DoAdjustTimings)
        {
            wavePeaks = MakeWavePeaks();
        }

        if (DoAdjustTimings && wavePeaks != null)
        {
            transcript = SpeechToTextTimingFixer.ShortenLongDuration(transcript);
            transcript = SpeechToTextTimingFixer.ShortenViaWavePeaks(transcript, wavePeaks);
        }

        var settings = Se.Settings.Tools.AudioToText;
        transcript = postProcessor.Fix(
            SpeechToTextPostProcessor.Engine.Whisper,
            transcript,
            DoPostProcessing,
            settings.WhisperPostProcessingAddPeriods,
            settings.WhisperPostProcessingMergeLines,
            settings.WhisperPostProcessingFixCasing,
            settings.WhisperPostProcessingFixShortDuration,
            settings.WhisperPostProcessingSplitLines,
            settings.WhisperPostProcessingChangeUnderlineToColor,
            settings.WhisperPostProcessingChangeUnderlineToColorColor.FromHexToColor()
            );

        // Keep the report for MakeResult (shown once the run is done) and log a
        // one-line summary so batch runs leave a trace too (issue #13973).
        _qualityReport = postProcessor.QualityReport;
        LogToConsole(_qualityReport.ToLogString());

        // Before Fix common errors, so the user's corrections (product names, terms) are in place
        // when the casing/punctuation rules run.
        ApplyMultipleReplace(transcript);

        if (DoPostProcessing && settings.WhisperPostProcessingFixCommonErrors)
        {
            var fceLanguage = DoTranslateToEnglish ? "en" : languageCode;
            var fixCount = SpeechToTextFixCommonErrors.Fix(transcript, fceLanguage, settings.WhisperPostProcessingFixCommonErrorsProfile);
            LogToConsole($"{Se.Language.General.FixCommonErrors}: {fixCount}");
        }

        return transcript;
    }

    /// <summary>
    /// Runs the saved Multiple replace rules on the transcript when that post-processing option is
    /// on (#17588) - text only, timings untouched.
    /// </summary>
    private void ApplyMultipleReplace(Subtitle transcript)
    {
        if (!DoPostProcessing || !Se.Settings.Tools.AudioToText.WhisperPostProcessingMultipleReplace)
        {
            return;
        }

        var changedLines = new MultipleReplaceApplier("Speech-to-text, multiple replace").Apply(transcript);
        LogToConsole($"{Se.Language.General.MultipleReplace}: {changedLines}");
    }

    /// <summary>
    /// The language hint configured for the selected online STT engine, or null
    /// for local engines. Online engines don't use the shared language dropdown
    /// (it's nulled out), so post-processing reads the per-engine setting instead
    /// — falling back to the language the provider detected when that setting is
    /// left empty.
    /// </summary>
    private string? GetOnlineEngineLanguageHint()
    {
        var configured = GetEffectiveSelectedEngine() switch
        {
            OpenRouterSttEngine => Se.Settings.Tools.OpenRouterSttLanguage,
            DashScopeQwen3SttEngine => Se.Settings.Tools.DashScopeSttLanguage,
            GoogleCloudSttEngine => Se.Settings.Tools.GoogleCloudSttLanguage,
            AzureSttEngine => Se.Settings.Tools.AzureSttLanguage,
            OpenAiCompatibleSttEngine => Se.Settings.Tools.OpenAiCompatibleSttLanguage,
            _ => null,
        };

        if (configured == null || !string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        // Hint left empty (auto-detect): use whatever language the provider said
        // it recognized, so post-processing still runs (issue #12860).
        return _onlineDetectedLanguage;
    }

    /// <summary>
    /// Note the language an online provider reported for this run. Providers are
    /// inconsistent here — OpenAI's verbose_json says "english" while others send
    /// "en" — so a full name is mapped back to its whisper language code. The
    /// first non-empty value wins; later chunks don't overwrite it.
    /// </summary>
    [RelayCommand]
    private async Task BrowseGoogleCloudSttKeyFile()
    {
        var fileName = await _fileHelper.PickOpenFile(Window!, Se.Language.General.KeyFile, "json files", "*.json");
        if (!string.IsNullOrEmpty(fileName))
        {
            GoogleCloudSttKeyFile = fileName;
        }
    }

    private void RememberDetectedLanguage(OpenAiCompatibleSttResponse response)
    {
        if (!string.IsNullOrEmpty(_onlineDetectedLanguage) || string.IsNullOrWhiteSpace(response.Language))
        {
            return;
        }

        var reported = response.Language.Trim();
        if (reported.Length == 2)
        {
            _onlineDetectedLanguage = reported.ToLowerInvariant();
            return;
        }

        var match = WhisperLanguage.Languages.FirstOrDefault(p =>
            p.Name.Equals(reported, StringComparison.OrdinalIgnoreCase) ||
            p.Code.Equals(reported, StringComparison.OrdinalIgnoreCase));
        if (match != null)
        {
            _onlineDetectedLanguage = match.Code;
        }
    }

    /// <summary>
    /// True when a failed OpenAI-compatible STT request looks like the server
    /// turning down the configured model name. Endpoints differ on this: xAI's
    /// /v1/stt has no "model" parameter and answers 404 for any value sent,
    /// while others accept only their own ids - so the fix is to clear the
    /// field, which isn't something the raw server message says (issue #12877).
    /// </summary>
    private static bool IsModelRejectedByServer(HttpRequestException ex, ISpeechToTextEngine engine)
    {
        if (engine is not OpenAiCompatibleSttEngine)
        {
            return false;
        }

        var model = Se.Settings.Tools.OpenAiCompatibleSttModel;
        if (string.IsNullOrWhiteSpace(model))
        {
            return false;
        }

        if (ex.StatusCode is not { } status || (int)status < 400 || (int)status >= 500)
        {
            return false;
        }

        // The message holds the server's response body, so an error naming the
        // model we sent - or just talking about models at all - points at the field.
        return ex.Message.Contains(model.Trim(), StringComparison.OrdinalIgnoreCase) ||
               ex.Message.Contains("model", StringComparison.OrdinalIgnoreCase);
    }

    private WavePeakData2? MakeWavePeaks()
    {
        if (string.IsNullOrEmpty(_videoFileName) || !File.Exists(_videoFileName))
        {
            return null;
        }

        var targetFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".wav");
        _filesToDelete.Add(targetFile);
        try
        {
            // One ffmpeg per batch item; the sibling _whisperProcess is disposed, and the
            // text-to-speech twin uses "using var" for the same call.
            using var process = GetFfmpegProcess(_videoFileName, _audioTrackNumber, targetFile);
            if (process == null)
            {
                return null;
            }

#pragma warning disable CA1416
            process.Start();
#pragma warning restore CA1416

            process.WaitForExit();

            // These peaks are cached as the main window's waveform, so they get its timeline
            // (#16966). A Matroska audio delay needs nothing extra: "first_pts=0" already pads it
            // into the wave file, and adding it again here drew that audio twice as late.
            var delayInMilliseconds = _audioClips != null ? 0 : WaveFileExtractor.GetTimelineOffsetMilliseconds(_videoFileName);

            if (File.Exists(targetFile))
            {
                using var waveFile = new WavePeakGenerator2(targetFile);
                if (!string.IsNullOrEmpty(_videoFileName) && File.Exists(_videoFileName))
                {
                    // A clip of selected lines is a temp file, deleted after the run - caching its
                    // peaks left one never-read file in the Waveforms folder per line (#16760).
                    var peakFileName = _audioClips != null
                        ? string.Empty
                        : WavePeakGenerator2.GetPeakWaveFileName(_videoFileName);
                    return waveFile.GeneratePeaks(delayInMilliseconds, peakFileName);
                }
            }
        }
        catch
        {
            // ignore
        }

        return null;
    }

    public bool GetResultFromSrt(
        string waveFileName,
        string videoFileName,
        out List<ResultText> resultTexts,
        ConcurrentQueue<string> outputText,
        List<string> filesToDelete)
    {
        var engine = GetEffectiveSelectedEngine();

        if (string.IsNullOrEmpty(waveFileName) && videoFileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
        {
            waveFileName = videoFileName;
        }

        var jsonFileName = waveFileName + ".json";
        if (File.Exists(jsonFileName))
        {
            var json = File.ReadAllText(jsonFileName);
            var jsonTranscription = WhisperCppJson.GetTranscription(json);
            if (jsonTranscription.Count > 0)
            {
                resultTexts = jsonTranscription.SelectMany(s => s.ToUnderlineActiveWords().Select(p => new ResultText
                {
                    Start = (decimal)p.StartTime.TotalSeconds,
                    End = (decimal)p.EndTime.TotalSeconds,
                    Text = p.Text
                        .Replace("<u> ", " <u>")
                        .Replace(" </u>", "</u> "),
                })).ToList();

                filesToDelete?.Add(jsonFileName);
                return true;
            }
        }

        var whisperFolder = engine.GetAndCreateWhisperFolder();
        var srtCandidates = GetResultFileCandidates(".srt", waveFileName, videoFileName, whisperFolder, outputText, _sttTempFolder);
        var vttCandidates = GetResultFileCandidates(".vtt", waveFileName, videoFileName, whisperFolder, outputText, _sttTempFolder);
        var assaCandidates = GetResultFileCandidates(".ass", waveFileName, videoFileName, whisperFolder, outputText, _sttTempFolder);

        var srtFileName = srtCandidates.FirstOrDefault(File.Exists);
        var vttFileName = vttCandidates.FirstOrDefault(File.Exists);
        var assaFileName = assaCandidates.FirstOrDefault(File.Exists);

        if (string.IsNullOrEmpty(srtFileName) && string.IsNullOrEmpty(vttFileName))
        {
            resultTexts = new List<ResultText>();
            return false;
        }

        var sub = new Subtitle();

        if (File.Exists(srtFileName))
        {
            var rawText = FileUtil.ReadAllLinesShared(srtFileName, Encoding.UTF8);
            new SubRip().LoadSubtitle(sub, rawText, srtFileName);
            outputText?.Enqueue($"Loading result from {srtFileName}");
        }
        else if (File.Exists(vttFileName))
        {
            var rawText = FileUtil.ReadAllLinesShared(vttFileName, Encoding.UTF8);
            new WebVTT().LoadSubtitle(sub, rawText, vttFileName);
            outputText?.Enqueue($"Loading result from {vttFileName}");
        }

        sub.RemoveEmptyLines();

        resultTexts = sub.Paragraphs.Select(p => new ResultText
        {
            Start = (decimal)p.StartTime.TotalSeconds,
            End = (decimal)p.EndTime.TotalSeconds,
            Text = engine is CrispAsrIndexEcho ? CrispAsrIndexEcho.GetTranslation(p.Text) : p.Text
        }).ToList();

        if (engine is ICrispAsrEngine && CrispAsrHighlightWords.IsActive(engine.CommandLineParameter))
        {
            // "Highlight word" only gets one word per cue out of crispasr; build the lines with
            // the active word underlined here (merging would otherwise glue the words back).
            resultTexts = CrispAsrHighlightWords.Build(resultTexts, SpeechToTextPostProcessor.GetParagraphMaxChars());
        }

        if (!string.IsNullOrEmpty(srtFileName))
        {
            filesToDelete?.Add(srtFileName);
        }
        if (!string.IsNullOrEmpty(vttFileName))
        {
            filesToDelete?.Add(vttFileName);
        }
        if (!string.IsNullOrEmpty(assaFileName))
        {
            filesToDelete?.Add(assaFileName);
        }

        return true;
    }

    internal static List<string> GetResultFileCandidates(string ext, string waveFileName, string videoFileName, string whisperFolder, ConcurrentQueue<string> outputText, string? sttTempFolder = null)
    {
        var candidates = new List<string>
        {
            waveFileName + ext,
            // The engines that read the source file directly are told to write into the extracted
            // WAV's own per-run folder, and they name the output after their input - so the result
            // is "<run folder>/<video name><ext>", which none of the other candidates covers.
            Path.Combine(Path.GetDirectoryName(waveFileName) ?? string.Empty, Path.GetFileNameWithoutExtension(videoFileName) + ext),
            Path.Combine(Directory.GetCurrentDirectory(), Path.GetFileNameWithoutExtension(videoFileName) + ext),
            Path.Combine(Directory.GetCurrentDirectory(), Path.GetFileNameWithoutExtension(waveFileName) + ext),
            Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(videoFileName) + ext),
            Path.Combine(AppContext.BaseDirectory, Path.GetFileNameWithoutExtension(waveFileName) + ext),
            Path.Combine(Se.DataFolder, Path.GetFileNameWithoutExtension(videoFileName) + ext),
            Path.Combine(Se.DataFolder, Path.GetFileNameWithoutExtension(waveFileName) + ext),
        };

        if (waveFileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
        {
            candidates.Add(waveFileName.Remove(waveFileName.Length - 4) + ext);
        }

        if (!string.IsNullOrEmpty(sttTempFolder))
        {
            // A pre-extracted 16 kHz WAV skips extraction, so the engines' contained output lands
            // in the per-run folder under the USER'S file name - no other candidate covers that.
            // The per-run folder is where SE told the engine to write, so it must be probed BEFORE
            // the folder of the user's own file: with the wave-dir candidate first, a stale
            // "<name>.srt" already sitting next to the user's WAV was picked up as the result and
            // then deleted as one of SE's temp files.
            candidates.Insert(0, Path.Combine(sttTempFolder, Path.GetFileNameWithoutExtension(waveFileName) + ext));
            candidates.Insert(0, Path.Combine(sttTempFolder, Path.GetFileNameWithoutExtension(videoFileName) + ext));
        }

        if (!string.IsNullOrEmpty(whisperFolder))
        {
            if (!string.IsNullOrEmpty(videoFileName))
            {
                candidates.Add(Path.Combine(whisperFolder, Path.GetFileNameWithoutExtension(videoFileName) + ext));
            }

            candidates.Add(Path.Combine(whisperFolder, Path.GetFileNameWithoutExtension(waveFileName) + ext));
        }

        var pathFromOutput = TryFindFilePathInOutput(ext.Trim('.'), outputText);
        if (!string.IsNullOrEmpty(pathFromOutput))
        {
            candidates.Insert(0, pathFromOutput);
        }

        // Purfview XXL announces where it wrote its result ("Subtitles are written to '<dir>'
        // directory."). When the user's own parameters carry an "--output_dir" (e.g. "-o source"),
        // SE does not pass its per-run folder, so the result can land somewhere none of the fixed
        // candidates cover - e.g. next to the user's video (issue #13505). The announced folder is
        // authoritative, so probe it first; the file is named after the engine's input.
        var dirFromOutput = TryFindOutputDirInOutput(outputText);
        if (!string.IsNullOrEmpty(dirFromOutput))
        {
            candidates.Insert(0, Path.Combine(dirFromOutput, Path.GetFileNameWithoutExtension(waveFileName) + ext));
            if (!string.IsNullOrEmpty(videoFileName))
            {
                candidates.Insert(0, Path.Combine(dirFromOutput, Path.GetFileNameWithoutExtension(videoFileName) + ext));
            }
        }

        return candidates;
    }

    private static string? TryFindOutputDirInOutput(ConcurrentQueue<string> outputText)
    {
        const string findText = "Subtitles are written to '";
        foreach (var line in outputText)
        {
            var idx = line.IndexOf(findText, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                continue;
            }

            var start = idx + findText.Length;
            var end = line.LastIndexOf('\'');
            if (end > start)
            {
                var dir = line.Substring(start, end - start).Trim();
                if (Directory.Exists(dir))
                {
                    return dir;
                }
            }
        }

        return null;
    }

    private static string? TryFindFilePathInOutput(string format, ConcurrentQueue<string> outputText)
    {
        string findText = "output_" + format + ": saving output to";
        foreach (var line in outputText)
        {
            if (line.Contains(findText, StringComparison.OrdinalIgnoreCase))
            {
                var filePath = line.Substring(line.IndexOf(findText, StringComparison.OrdinalIgnoreCase) + findText.Length + 1)
                    .Trim('"', ' ', '\'', '\r', '\n');

                if (File.Exists(filePath))
                {
                    return filePath;
                }
            }
        }

        return null;
    }

    private void ShowProgressBar()
    {
        if (ProgressOpacity == 0)
        {
            ProgressValue = 0;
            ProgressOpacity = 1;
        }
    }

    private void HideProgressBar()
    {
        if (ProgressOpacity > 0)
        {
            ProgressValue = 0;
            ProgressOpacity = 0;
        }
    }

    private void SetProgressBarPct(double pct)
    {
        if (pct > 100)
        {
            pct = 100;
        }

        if (pct < 0)
        {
            pct = 0;
        }

        if (pct > ProgressValue)
        {
            ProgressValue = pct;
        }
        // _taskbarList.SetProgressValue(_windowHandle, Math.Max(0, Math.Min((int)pct, 100)), 100);
    }

    private async Task MakeResult(Subtitle? transcribedSubtitle)
    {
        // Small delay to ensure all output is captured and flushed
        await Task.Delay(100);

        // The engine's times count from the extracted audio, which starts at the file's start
        // time; the player may count from the raw time stamps (#16966). Audio clips are mapped
        // back by their own start, which GetAudioClips already corrected.
        if (_audioClips == null && transcribedSubtitle != null && !string.IsNullOrEmpty(_videoFileName))
        {
            var videoFileName = _videoFileName;
            var offsetMilliseconds = await Task.Run(() => WaveFileExtractor.GetTimelineOffsetMilliseconds(videoFileName));
            if (offsetMilliseconds > 0)
            {
                transcribedSubtitle.AddTimeToAllParagraphs(TimeSpan.FromMilliseconds(offsetMilliseconds));
            }
        }

        var sbLog = new StringBuilder();
        foreach (var s in _outputText)
        {
            sbLog.AppendLine(s.TrimEnd());
        }

        Se.WriteToolsLog(sbLog.ToString().Trim());

        var anyLinesTranscribed = transcribedSubtitle != null && transcribedSubtitle.Paragraphs.Count > 0;

        // A crashed engine leaves the same empty result as a clean run that found no speech, and
        // the exit code is the only thing that tells them apart (#14038). Resolved here rather than
        // in the dialog branch below so a batch run - which returns before any of that - still
        // records why the file came back empty.
        string? crispAsrCrash = null;
        if (!anyLinesTranscribed && GetEffectiveSelectedEngine() is ICrispAsrEngine crispAsrEngine)
        {
            crispAsrCrash = DescribeCrispAsrCrash(_engineExitCode, TryGetCrispAsrVariant(crispAsrEngine));
            if (crispAsrCrash != null)
            {
                Se.WriteToolsLog(crispAsrCrash, true);
            }
        }

        // A Linux CUDA build without the system CUDA runtime falls back to the CPU without a word
        // (#17216). Logged for every run, shown once per session for single-file runs.
        string? crispAsrGpuFallback = null;
        if (OperatingSystem.IsLinux() &&
            GetEffectiveSelectedEngine() is ICrispAsrEngine gpuCheckEngine &&
            CrispAsrGpuFallback.IsCudaCpuFallback(_outputText))
        {
            var missing = await Task.Run(() =>
                CrispAsrGpuFallback.FindMissingLibraries(gpuCheckEngine.GetAndCreateWhisperFolder()));
            crispAsrGpuFallback = CrispAsrGpuFallback.Describe(missing);
            Se.WriteToolsLog(crispAsrGpuFallback, true);
        }

        if (_abort)
        {
            // User cancelled mid-run. Leave the dialog open so they can adjust
            // settings and retry (or close it themselves) instead of yanking it
            // out from under them. Checked before the batch branch: cancelling a
            // batch must stop the whole batch, not skip to the next item.
            IsTranscribeEnabled = true;
            HideProgressBar();
            await OfferTranscribedAudioClipsAfterCancel();
        }
        else if (IsBatchMode)
        {
            StartNext(transcribedSubtitle);
            return;
        }
        else
        {
            var settings = Se.Settings.Tools.AudioToText;
            IsTranscribeEnabled = true;
            HideProgressBar();

            if (crispAsrGpuFallback != null && !_crispAsrGpuFallbackShown && Window != null)
            {
                _crispAsrGpuFallbackShown = true;
                await MessageBox.Show(Window, Se.Language.Video.AudioToText.CrispAsrGpuNotUsed,
                    crispAsrGpuFallback, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            if (_loadedFromStdOut)
            {
                if (!Se.Settings.Tools.WriteToolsLog)
                {
                    Se.WriteToolsLog("Whisper produced no result file. Recovered text from standard output.", force: true);
                }

                await ShowToolsLogDialog(Se.Language.Video.AudioToText.NoResultFile,
                    Se.Language.Video.AudioToText.NoResultFileMessage);

                OkPressed = anyLinesTranscribed;
                TranscribedSubtitle = transcribedSubtitle ?? new Subtitle();
                Window?.Close();
            }
            else if (anyLinesTranscribed)
            {
                await ShowQualityReport();
                OkPressed = anyLinesTranscribed;
                TranscribedSubtitle = transcribedSubtitle ?? new Subtitle();
                Window?.Close();
            }
            else if (GetEffectiveSelectedEngine() is ICrispAsrEngine)
            {
                if (crispAsrCrash == null && !Se.Settings.Tools.WriteToolsLog)
                {
                    Se.WriteToolsLog($"Crisp ASR produced no subtitles. Exit code: {_engineExitCode}", force: true);
                }

                await ShowToolsLogDialog(Se.Language.Video.AudioToText.NoTranscriptionResult,
                    crispAsrCrash ?? Se.Language.Video.AudioToText.CrispAsrNoSubtitles);
            }
        }
    }

    /// <summary>
    /// Tell the user what post-processing found (issue #13973) before the dialog
    /// closes. Only for the single-file flow - batch runs log the summary instead.
    /// </summary>
    private async Task ShowQualityReport()
    {
        var report = _qualityReport;
        _qualityReport = null;
        if (report == null || !report.HasIssues || !Se.Settings.Tools.AudioToText.WhisperPostProcessingShowQualityReport || Window == null)
        {
            return;
        }

        var vm = await _windowService.ShowDialogAsync<SpeechToTextQualityReportWindow, SpeechToTextQualityReportViewModel>(
            Window, viewModel => viewModel.Initialize(report, _videoFileName));

        if (vm.DoNotShowAgain)
        {
            Se.Settings.Tools.AudioToText.WhisperPostProcessingShowQualityReport = false;
        }
    }

    /// <summary>
    /// A damaged frame can claim another audio format, e.g. 50 channels. ffmpeg then sets up its
    /// filters again for that format, and stops for good when they do not support it (#17882).
    /// </summary>
    internal static bool StoppedAtChangedAudioFormat(string ffmpegLog)
    {
        return ffmpegLog.Contains("Error reinitializing filters", StringComparison.Ordinal);
    }

    /// <summary>
    /// The length of the audio ffmpeg has written, from the last "time=" of its progress lines.
    /// </summary>
    internal static TimeSpan? GetExtractedDuration(string ffmpegLog)
    {
        var match = FfmpegProgressTime.Matches(ffmpegLog).LastOrDefault();
        return match != null && TimeSpan.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var time) ? time : null;
    }

    /// <summary>
    /// ffmpeg also reports success when it skipped everything after the damage, because the decoder
    /// does not always return to the right format.
    /// </summary>
    internal static bool IsMuchShorter(TimeSpan extracted, TimeSpan source)
    {
        return source - extracted > TimeSpan.FromSeconds(Math.Max(5, source.TotalSeconds * 0.01));
    }

    internal static bool AudioExtractionSucceeded(int exitCode, string audioFileName)
    {
        // FFmpeg can leave a playable but incomplete file after a decoding error.
        return exitCode == 0 && File.Exists(audioFileName);
    }

    private void OnTimerAudioExtractOnElapsed(object? sender, ElapsedEventArgs e)
    {
        lock (_lockObj)
        {
            if (_audioExtractProcess == null)
            {
                return;
            }

            if (_abort)
            {
                _timerAudioExtract.Stop();

#pragma warning disable CA1416
                _audioExtractProcess.Kill(true);
#pragma warning restore CA1416

                ProgressOpacity = 0;
                IsTranscribeEnabled = true;
                return;
            }

            if (!_audioExtractProcess.HasExited)
            {
                var durationMs = (DateTime.UtcNow.Ticks - _startTicks) / 10_000;
                ElapsedText = $"Time elapsed: {new TimeCode(durationMs).ToShortDisplayString()}";

                return;
            }

            _timerAudioExtract.Stop();

            // HasExited can be true before the last lines of the log have arrived.
            _audioExtractProcess.WaitForExit();
            var ffmpegLog = _ffmpegLog.ToString();
            var ffmpegPath = _audioExtractProcess.StartInfo.FileName;
            var exitCode = _audioExtractProcess.ExitCode;
            if (!AudioExtractionSucceeded(exitCode, _audioFileName))
            {
                var reason = exitCode == 0 ? "Generated audio file not found: " : "Audio extraction failed: ";
                Se.WriteToolsLog(reason + _audioFileName + Environment.NewLine +
                                     "ffmpeg: " + _audioExtractProcess.StartInfo.FileName + Environment.NewLine +
                                     "Parameters: " + _audioExtractProcess.StartInfo.Arguments + Environment.NewLine +
                                     "OS: " + Environment.OSVersion + Environment.NewLine +
                                     "64-bit: " + Environment.Is64BitOperatingSystem + Environment.NewLine +
                                     "ffmpeg exit code: " + exitCode + Environment.NewLine +
                                     "ffmpeg log: " + ffmpegLog, force: true);

                // Tell the user - writing to the tools log only left the run looking
                // frozen: the progress indicator stayed up and no dialog appeared (#13621).
                _audioExtractProcess = null;

                if (IsBatchMode)
                {
                    // One unreadable file must not sink the whole batch: mark this job
                    // failed and move on, exactly like a job whose engine produced no
                    // text (MakeResult -> StartNext(null)). The closing summary reports
                    // the failure count, so nothing is swallowed.
                    if (_batchIndex >= 0 && _batchIndex < _jobItems.Count)
                    {
                        _jobItems[_batchIndex].Status = Se.Language.General.Error;
                    }

                    StartNext(null);
                    return;
                }

                var canSkipChangedAudio = !_skipChangedAudio && StoppedAtChangedAudioFormat(ffmpegLog) &&
                                          FfmpegHelper.GetSkipChangedAudioArguments(ffmpegPath).Length > 0;

                Dispatcher.UIThread.Post(async () =>
                {
                    if (_windowClosing)
                    {
                        return;
                    }

                    IsTranscribeEnabled = true;
                    HideProgressBar();
                    ProgressText = string.Empty;
                    if (canSkipChangedAudio)
                    {
                        var answer = await MessageBox.Show(Window!, Se.Language.General.Error,
                            Se.Language.Video.AudioToText.DamagedAudioSkipQuestion, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                        if (answer == MessageBoxResult.Yes && !_windowClosing)
                        {
                            RetryAudioExtractionWithoutChangedAudio();
                        }

                        return;
                    }

                    await ShowToolsLogDialog(Se.Language.General.Error,
                        string.Format(Se.Language.Video.AudioToText.CouldNotGenerateAudioFileX, exitCode));
                });

                return;
            }

            _audioExtractProcess = null;
            if (string.IsNullOrEmpty(_videoFileName))
            {
                IsTranscribeEnabled = true;
                Dispatcher.UIThread.Invoke(async () =>
                {
                    await MessageBox.Show(Window!, Se.Language.Video.AudioToText.NoVideoFile, Se.Language.Video.AudioToText.NoVideoFileFound);
                });

                return;
            }

            var source = TimeSpan.FromMilliseconds(_videoInfo.TotalMilliseconds);
            if (_skipChangedAudio && GetExtractedDuration(ffmpegLog) is { } extracted && IsMuchShorter(extracted, source))
            {
                Dispatcher.UIThread.Post(async () =>
                {
                    if (_windowClosing)
                    {
                        return;
                    }

                    var answer = await MessageBox.Show(Window!, Se.Language.General.Warning,
                        string.Format(Se.Language.Video.AudioToText.DamagedAudioOnlyXOfYQuestion,
                            extracted.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture),
                            source.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)),
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (_windowClosing)
                    {
                        return;
                    }

                    if (answer == MessageBoxResult.Yes && !_abort)
                    {
                        TranscribeExtractedAudio(_videoFileName);
                        return;
                    }

                    IsTranscribeEnabled = true;
                    HideProgressBar();
                    ProgressText = string.Empty;
                });

                return;
            }

            TranscribeExtractedAudio(_videoFileName);
        }
    }

    private void RetryAudioExtractionWithoutChangedAudio()
    {
        if (string.IsNullOrEmpty(_videoFileName))
        {
            return;
        }

        IsTranscribeEnabled = false;
        ShowProgressBar();
        ProgressText = Se.Language.General.GeneratingAudioFile;
        _startTicks = DateTime.UtcNow.Ticks;
        if (!GenerateAudioFile(_videoFileName, _audioTrackNumber, skipChangedAudio: true))
        {
            IsTranscribeEnabled = true;
            HideProgressBar();
            ProgressText = string.Empty;
        }
    }

    private void TranscribeExtractedAudio(string videoFileName)
    {
        if (ShouldIsolateSpeech())
        {
            StartSpeechIsolation(_audioFileName, videoFileName);
            return;
        }

        var startOk = TranscribeViaWhisper(_audioFileName, videoFileName);
        if (!startOk)
        {
            IsTranscribeEnabled = true;
            ProgressOpacity = 0;
            Dispatcher.UIThread.Invoke(async () => { await ShowUnableToStartEngineErrorAsync(); });
        }
    }

    /// <summary>
    /// "Isolate speech" is a CrispASR task, so it is only offered - and only runs - with a Crisp
    /// ASR engine selected; the remembered checkbox value must not leak into other engines.
    /// </summary>
    private bool ShouldIsolateSpeech()
    {
        return DoIsolateSpeech && GetEffectiveSelectedEngine() is ICrispAsrEngine;
    }

    /// <summary>
    /// "Detect speakers" is CrispASR's Sortformer pass, so like "Isolate speech" it must not leak
    /// into other engines. MOSS Diarize and VibeVoice ASR write their own speaker labels - a second pass would put
    /// two labels on every line.
    /// </summary>
    private bool ShouldDetectSpeakers()
    {
        return ShouldDetectSpeakers(DoDetectSpeakers, GetEffectiveSelectedEngine());
    }

    internal static bool ShouldDetectSpeakers(bool doDetectSpeakers, ISpeechToTextEngine engine)
    {
        return doDetectSpeakers && engine is ICrispAsrEngine and not CrispAsrDiarizingEngine;
    }

    /// <summary>
    /// Makes sure the diarization model is on disk and the installed CrispASR knows about it - an
    /// older one aborts on "--diarize-model" before transcribing anything.
    /// </summary>
    private async Task<bool> EnsureSpeakerDetectionReadyAsync(ISpeechToTextEngine engine)
    {
        var installedVersion = CrispAsrVersion.TryGet(engine.GetExecutable());
        if (!SpeakerDiarizationModel.IsSupportedBy(installedVersion))
        {
            await MessageBox.Show(
                Window!,
                Se.Language.Video.AudioToText.DetectSpeakers,
                string.Format(Se.Language.Video.AudioToText.DetectSpeakersNeedsNewerCrispAsr, SpeakerDiarizationModel.MinimumCrispAsrVersion, installedVersion),
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return false;
        }

        return await SpeechIsolationModelDownload.EnsureModelDownloadedAsync(
            Window!,
            _windowService,
            engine,
            SpeakerDiarizationModel.ToWhisperModel(),
            SpeakerDiarizationModel.DisplayName,
            Se.Language.Video.AudioToText.DetectSpeakers);
    }

    /// <summary>
    /// Makes sure the model for the selected VAD is on disk when this run is going to use it.
    /// Without it crispasr downloads its own copy into ~/.cache mid-transcription.
    /// </summary>
    private async Task<bool> EnsureVadModelDownloadedAsync(ISpeechToTextEngine engine)
    {
        if (engine is not ICrispAsrEngine)
        {
            return true;
        }

        // The advanced "VAD" button names the model at its download path before it is there.
        var vadOption = CrispAsrVadModel.FindMissingModelInArguments(engine.CommandLineParameter, engine);
        if (vadOption == null)
        {
            if (!ShouldForceCrispAsrVad(engine, engine.CommandLineParameter, vadSuppressed: false, SelectedVadOption.Choice))
            {
                return true;
            }

            vadOption = CrispAsrVadModel.GetEffective(SelectedVadOption.Choice, engine);
        }

        if (!vadOption.NeedsDownload)
        {
            return true;
        }

        return await SpeechIsolationModelDownload.EnsureModelDownloadedAsync(
            Window!,
            _windowService,
            engine,
            vadOption.ToWhisperModel(),
            vadOption.DisplayName,
            Se.Language.Video.AudioToText.Vad);
    }

    private Task<bool> EnsureSpeechIsolationModelDownloadedAsync(ISpeechToTextEngine engine)
    {
        return SpeechIsolationModelDownload.EnsureDownloadedAsync(Window!, _windowService, engine, Se.Language.Video.AudioToText.IsolateSpeech);
    }

    /// <summary>
    /// Runs between the audio extraction and the engine: splits the speech from music and sound
    /// effects and hands the engine the speech stem. A failed separation is not a failed job -
    /// the run carries on with the audio it already has.
    /// </summary>
    private void StartSpeechIsolation(string audioFileName, string videoFileName)
    {
        ProgressText = Se.Language.Video.AudioToText.IsolatingSpeech;

        _ = Task.Run(async () =>
        {
            string? speechFileName = null;
            try
            {
                speechFileName = await IsolateSpeechAsync(audioFileName);
            }
            catch (Exception e)
            {
                SeLogger.Error(e, "Speech isolation failed");
            }

            if (_windowClosing)
            {
                return;
            }

            if (_abort)
            {
                ProgressOpacity = 0;
                IsTranscribeEnabled = true;
                return;
            }

            if (speechFileName == null)
            {
                LogToConsole(Se.Language.Video.AudioToText.IsolateSpeechFailed + Environment.NewLine);
            }

            lock (_lockObj)
            {
                if (speechFileName != null)
                {
                    // The result lookup and the retry without VAD both go by _audioFileName, so
                    // the speech stem has to take over as "the extracted audio" from here on.
                    _audioFileName = speechFileName;
                    _filesToDelete.Add(speechFileName);
                }

                var startOk = TranscribeViaWhisper(_audioFileName, videoFileName);
                if (!startOk)
                {
                    IsTranscribeEnabled = true;
                    ProgressOpacity = 0;
                    Dispatcher.UIThread.Post(async () => { await ShowUnableToStartEngineErrorAsync(); });
                }
            }
        });
    }

    /// <returns>A 16 kHz mono WAV with the speech only, or null when it could not be made.</returns>
    private async Task<string?> IsolateSpeechAsync(string audioFileName)
    {
        if (GetEffectiveSelectedEngine() is not ICrispAsrEngine engine)
        {
            return null;
        }

        var outputFolder = GetSttTempFolder();
        var separateArguments = SpeechIsolationModel.BuildSeparateArguments(
            engine.GetModelForCmdLine(SpeechIsolationModel.FileName), audioFileName, outputFolder);
        var executable = engine.GetExecutable();
        Se.WriteToolsLog($"{executable} {separateArguments}");
        LogToConsole($"Isolating speech with : {executable} {separateArguments}{Environment.NewLine}");

        // The output is kept for the tools log - when the separator fails it is the only clue to
        // why - and its per-chunk lines are the progress (#15176): on a machine without a GPU
        // the separation takes minutes per minute of audio, so the bar has to move.
        var separateLog = new StringBuilder();
        var progress = new SpeechIsolationProgress(SpeechIsolationProgress.GetChunkCountFromWaveFile(audioFileName));

        // HasExited does not wait for the async stderr reader, so a last progress line can be
        // posted after the separator is done - it must not put the bar back up once
        // transcription has taken it over.
        var separating = true;
        DataReceivedEventHandler logHandler = (_, args) =>
        {
            if (string.IsNullOrWhiteSpace(args.Data))
            {
                return;
            }

            lock (separateLog)
            {
                separateLog.AppendLine(args.Data);
            }

            if (progress.TryUpdate(args.Data) && progress.Percent is { } percent)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (_abort || _windowClosing || !Volatile.Read(ref separating))
                    {
                        return;
                    }

                    ProgressValue = percent;
                    ProgressText = $"{Se.Language.Video.AudioToText.IsolatingSpeech} {percent}%";
                });
            }
        };

        try
        {
            using var separateProcess = StartEngineProcess(executable, separateArguments, logHandler);
            if (!await WaitForExitOrAbortAsync(separateProcess))
            {
                if (!_abort)
                {
                    lock (separateLog)
                    {
                        Se.WriteToolsLog($"Speech isolation failed with exit code {separateProcess.ExitCode}:{Environment.NewLine}{separateLog}");
                    }
                }

                return null;
            }
        }
        finally
        {
            Volatile.Write(ref separating, false);
        }

        var stemFileName = SpeechIsolationModel.GetSpeechStemFileName(audioFileName, outputFolder);
        if (!File.Exists(stemFileName))
        {
            Se.WriteToolsLog("Speech isolation wrote no stem: " + stemFileName);
            return null;
        }

        var ffmpeg = File.Exists(Se.Settings.General.FfmpegPath) ? Se.Settings.General.FfmpegPath : "ffmpeg";
        var speechFileName = Path.Combine(outputFolder, Guid.NewGuid() + ".wav");
        using (var downmixProcess = StartEngineProcess(ffmpeg, SpeechIsolationModel.BuildDownmixArguments(stemFileName, speechFileName), null))
        {
            if (!await WaitForExitOrAbortAsync(downmixProcess))
            {
                if (!_abort)
                {
                    Se.WriteToolsLog($"Speech isolation: ffmpeg could not convert the speech stem (exit code {downmixProcess.ExitCode})");
                }

                return null;
            }
        }

        // The stem is 44.1 kHz stereo - over a gigabyte for a feature film - so do not leave it
        // for the end-of-run cleanup of the temp folder.
        try
        {
            File.Delete(stemFileName);
        }
        catch
        {
            // ignore
        }

        return File.Exists(speechFileName) ? speechFileName : null;
    }

    private async Task<bool> WaitForExitOrAbortAsync(Process process)
    {
        while (!process.HasExited)
        {
            if (_abort)
            {
#pragma warning disable CA1416
                process.Kill(true);
#pragma warning restore CA1416
                return false;
            }

            var durationMs = (DateTime.UtcNow.Ticks - _startTicks) / 10_000;
            ElapsedText = $"Time elapsed: {new TimeCode(durationMs).ToShortDisplayString()}";
            await Task.Delay(100);
        }

        return process.ExitCode == 0;
    }

    /// <summary>
    /// Shown when the speech-to-text engine process could not be started. If the engine's
    /// executable has disappeared after the install check that ran when transcribe was
    /// clicked - typically quarantined by antivirus software (#12220) - offer to
    /// re-download the engine instead of only echoing the raw exception message.
    /// </summary>
    private async Task ShowUnableToStartEngineErrorAsync()
    {
        var error = _error;
        _error = string.Empty;

        var engine = GetEffectiveSelectedEngine();
        if (engine.CanBeDownloaded() && !engine.IsEngineInstalled())
        {
            var answer = await MessageBox.Show(
                Window!,
                string.Format(Se.Language.Video.AudioToText.UnableToStartX, engine.Name),
                string.Format(Se.Language.Video.AudioToText.ProgramFileXNotFoundYRedownload, engine.Name, engine.GetExecutable()),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (answer == MessageBoxResult.Yes)
            {
                await ReDownloadWhisperEngine();
            }

            return;
        }

        if (string.IsNullOrEmpty(error))
        {
            await MessageBox.Show(Window!, Se.Language.General.UnknownError, string.Format(Se.Language.Video.AudioToText.UnableToStartX, engine.Name));
        }
        else
        {
            await MessageBox.Show(Window!, Se.Language.General.Error, string.Format(Se.Language.Video.AudioToText.UnableToStartXY, engine.Name, error), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>
    /// Returns the dedicated temp subfolder for the current speech-to-text run,
    /// creating it on first use. The extracted audio (and any chunk files) live
    /// here so the whole folder - including engine output and stray .tmp files
    /// written next to the input - can be removed in one go (#11837).
    /// </summary>
    private string GetSttTempFolder()
    {
        if (string.IsNullOrEmpty(_sttTempFolder))
        {
            _sttTempFolder = Path.Combine(Path.GetTempPath(), "se-stt-" + Guid.NewGuid());
            Directory.CreateDirectory(_sttTempFolder);
        }

        return _sttTempFolder;
    }

    public void DeleteTempFiles()
    {
        foreach (var file in _filesToDelete)
        {
            try
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            catch
            {
                // ignore
            }
        }

        if (!string.IsNullOrEmpty(_sttTempFolder))
        {
            try
            {
                if (Directory.Exists(_sttTempFolder))
                {
                    Directory.Delete(_sttTempFolder, true);
                }
            }
            catch
            {
                // ignore
            }

            _sttTempFolder = null;
        }
    }

    /// <summary>
    /// Crisp ASR Parakeet models trained on English only. They ignore any other language and
    /// still output English - Phonon-2 with a warning in the log, the NVIDIA ones silently.
    /// </summary>
    private static readonly string[] EnglishOnlyParakeetPrefixes =
    {
        "phonon2-",
        "parakeet-tdt-0.6b-v2",
        "parakeet-tdt-1.1b",
        "parakeet-rnnt-",
        "parakeet-tdt_ctc-",
    };

    /// <summary>
    /// Whether to ask before running an English-only model with <paramref name="languageCode"/>.
    /// Auto detect is left alone: the engines simply transcribe English then (crispasr skips
    /// language detection for an English-only model), so nothing is lost.
    /// </summary>
    internal static bool ShouldWarnEnglishOnlyModel(WhisperModel model, string languageCode)
    {
        return languageCode != "en" && languageCode != "auto" && IsModelEnglishOnly(model);
    }

    /// <summary>
    /// Models that only transcribe English.
    /// </summary>
    internal static bool IsModelEnglishOnly(WhisperModel model)
    {
        return model.Name.EndsWith(".en", StringComparison.InvariantCulture) ||
               model.Name == "distil-large-v2" ||
               model.Name == "distil-large-v3" ||
               EnglishOnlyParakeetPrefixes.Any(p => model.Name.StartsWith(p, StringComparison.Ordinal));
    }

    [RelayCommand]
    private void ShowWebLink()
    {
        if (Window == null)
        {
            return;
        }

        var engine = GetEffectiveSelectedEngine();
        UiUtil.OpenUrl(engine.Url);
    }

    internal async Task ShowToolsLogDialog(string title, string message)
    {
        if (Window == null || _windowClosing)
        {
            return;
        }

        var result = await MessageBox.Show(Window, title, message, MessageBoxButtons.OK, MessageBoxIcon.Error,
            custom1: Se.Language.Video.AudioToText.OpenLog, defaultResult: MessageBoxResult.OK);
        if (result == MessageBoxResult.Custom1)
        {
            await ViewToolsLogFile();
        }
    }

    [RelayCommand]
    private async Task ViewToolsLogFile()
    {
        if (Window == null || _windowClosing)
        {
            return;
        }

        var logFilePath = Se.GetToolsLogFilePath();
        try
        {
            FileHelper.OpenFileWithDefaultProgram(logFilePath);
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidOperationException)
        {
            var message = ex is FileNotFoundException
                ? string.Format(Se.Language.General.XNotFound, logFilePath)
                : string.Format(Se.Language.General.CouldNotOpenFileXErrorY, logFilePath, ex.Message);
            await MessageBox.Show(Window, Se.Language.General.Error, message, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    [RelayCommand]
    private async Task ReDownloadWhisperEngine()
    {
        if (Window == null)
        {
            return;
        }

        var engine = GetEffectiveSelectedEngine();
        var crispVariant = "vulkan";
        if (engine is ICrispAsrEngine && Configuration.IsRunningOnWindows)
        {
            var windowsVariant = await CrispAsrDownloadHelper.PromptWindowsVariantAsync(Window, CrispAsrEngine.StaticName);
            if (windowsVariant == null)
            {
                return;
            }
            crispVariant = windowsVariant;
        }
        else if (engine is ICrispAsrEngine
                 && OperatingSystem.IsLinux()
                 && RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
        {
            var linuxAnswer = await CrispAsrDownloadHelper.PromptLinuxVariantAsync(Window, CrispAsrEngine.StaticName);
            if (linuxAnswer == null)
            {
                return;
            }
            crispVariant = linuxAnswer;
        }

        var qwen3UseVulkan = false;
        if (engine is Qwen3AsrCppEngine && Qwen3AsrCppDownloadService.IsVulkanBuildAvailable())
        {
            var pick = await PromptQwen3AsrGpuAsync(engine.Name);
            if (pick == null)
            {
                return;
            }

            qwen3UseVulkan = pick.Value;
        }

        await _windowService.ShowDialogAsync<DownloadSpeechToTextEngineWindow, DownloadSpeechToTextEngineViewModel>(
            Window, viewModel =>
            {
                viewModel.Engine = engine;
                viewModel.CrispAsrWindowsVariant = crispVariant;
                viewModel.Qwen3AsrUseVulkan = qwen3UseVulkan;
                viewModel.StartDownload();
            });

        RefreshEngineCombo?.Invoke();
    }

    /// <summary>
    /// Qwen3 ASR build prompt (win64 / linux-x64, where a Vulkan build exists): CPU vs GPU (Vulkan).
    /// Returns true for the Vulkan build, false for CPU, or null when the user cancels.
    /// </summary>
    private async Task<bool?> PromptQwen3AsrGpuAsync(string engineName)
    {
        var gpuHint = await GpuBuildHint.GetAsync(GpuBuild.Cpu, GpuBuild.Vulkan);
        var answer = await MessageBox.Show(
            Window!,
            string.Format(Se.Language.General.DownloadXQuestion, engineName),
            Environment.NewLine + string.Format(Se.Language.Video.AudioToText.XRequiresEngineSelectVersion, engineName),
            gpuHint,
            MessageBoxButtons.Cancel,
            MessageBoxIcon.Question,
            "CPU",
            "GPU (Vulkan)");

        if (answer == MessageBoxResult.None || answer == MessageBoxResult.Cancel)
        {
            return null;
        }

        var useVulkan = answer == MessageBoxResult.Custom2;
        if (useVulkan && !VulkanHelper.IsInstalled())
        {
            var vulkanAnswer = await MessageBox.Show(
                Window!,
                Se.Language.General.VulkanMayBeRequired,
                Se.Language.General.VulkanGpuBuildContinue,
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);

            if (vulkanAnswer == MessageBoxResult.No)
            {
                UiUtil.OpenUrl("https://vulkan.lunarg.com/sdk/home");
                return null;
            }

            if (vulkanAnswer != MessageBoxResult.Yes)
            {
                return null;
            }
        }

        return useVulkan;
    }

    [RelayCommand]
    private void SingleMode()
    {
        IsBatchMode = false;
        IsSingleModeVisible = false;
        IsBatchModeVisible = true;
    }

    [RelayCommand]
    private void BatchMode()
    {
        IsBatchMode = true;
        IsSingleModeVisible = true;
        IsBatchModeVisible = false;
    }

    [RelayCommand]
    private async Task CopyConsoleLog()
    {
        if (Window == null || string.IsNullOrEmpty(ConsoleLog))
        {
            return;
        }

        await ClipboardHelper.SetTextAsync(Window, ConsoleLog);

        if (CopyConsoleLogButton != null)
        {
            Attached.SetIcon(CopyConsoleLogButton, IconNames.Check);
            await Task.Delay(1500);
            Attached.SetIcon(CopyConsoleLogButton, IconNames.Copy);
        }
    }

    [RelayCommand]
    private async Task Add()
    {
        var fileNames = await _fileHelper.PickOpenVideoFiles(Window!, Se.Language.General.AddVideoFiles);
        if (fileNames.Length == 0 || Window == null)
        {
            return;
        }

        var error = await AddFiles(fileNames);

        if (error)
        {
            await MessageBox.Show(Window!,
                 Se.Language.General.UnableToGetVideoInfo,
                 Se.Language.General.FileSkippedNoVideoInfo,
             MessageBoxButtons.OK,
             MessageBoxIcon.Error);
        }
    }

    private async Task<bool> AddFiles(string[] fileNames)
    {
        var error = false;
        if (Window == null)
        {
            return false;
        }

        Window.Cursor = new Cursor(StandardCursorType.Wait);

        try
        {
            // Process files on background thread
            await Task.Run(async () =>
            {
                foreach (var fileName in fileNames)
                {
                    var mediaInfo = FfmpegMediaInfo.Parse(fileName);
                    if (mediaInfo.Duration == null || mediaInfo.Duration.TotalMilliseconds < 1)
                    {
                        error = true;
                    }
                    else
                    {
                        var batchItem = new SpeechToTextJobItem(fileName, string.Empty, mediaInfo);
                        await Dispatcher.UIThread.InvokeAsync(() => BatchItems.Add(batchItem));
                    }
                }
            });
        }
        finally
        {
            Window.Cursor = new Cursor(StandardCursorType.Arrow);
        }

        return error;
    }

    [RelayCommand]
    private void Remove()
    {
        if (SelectedBatchItem == null)
        {
            return;
        }

        var idx = BatchItems.IndexOf(SelectedBatchItem);
        BatchItems.Remove(SelectedBatchItem);

        // Keep a selection so repeated Remove clicks keep working down the list.
        if (BatchItems.Count > 0)
        {
            SelectedBatchItem = BatchItems[Math.Min(idx, BatchItems.Count - 1)];
        }
    }

    [RelayCommand]
    private void Clear()
    {
        BatchItems.Clear();
    }

    [RelayCommand]
    private async Task ShowAdvancedSettings()
    {
        var vm = await _windowService.ShowDialogAsync<SpeechToTextAdvancedWindow, SpeechToTextAdvancedViewModel>(Window!,
            viewModal =>
            {
                viewModal.Engines = Engines.ToList();
                viewModal.VadChoice = CrispAsrVadModel.GetEffective(SelectedVadOption.Choice, GetEffectiveSelectedEngine()).Choice;
                viewModal.EngineClickedCommand.Execute(SelectedEngine);
            });

        if (vm.OkPressed)
        {
            Parameters = GetEffectiveSelectedEngine().CommandLineParameter;
        }
    }

    [RelayCommand]
    private async Task ShowPostProcessingSettings()
    {
        var vm = await _windowService.ShowDialogAsync<SpeechToTextPostProcessingWindow, SpeechToTextPostProcessingViewModel>(
            Window!, viewModal =>
            {
                viewModal.AdjustTimings = Se.Settings.Tools.AudioToText.WhisperAutoAdjustTimings;
                viewModal.FixShortDuration = Se.Settings.Tools.AudioToText.WhisperPostProcessingFixShortDuration;
                viewModal.FixCasing = Se.Settings.Tools.AudioToText.WhisperPostProcessingFixCasing;
                viewModal.AddPeriods = Se.Settings.Tools.AudioToText.WhisperPostProcessingAddPeriods;
                viewModal.MergeShortLines = Se.Settings.Tools.AudioToText.WhisperPostProcessingMergeLines;
                viewModal.BreakSplitLongLines = Se.Settings.Tools.AudioToText.WhisperPostProcessingSplitLines;
                viewModal.RemoveNonSpeechLines = Se.Settings.Tools.AudioToText.WhisperPostProcessingRemoveNonSpeechLines;
                viewModal.RemoveRepeatedLines = Se.Settings.Tools.AudioToText.WhisperPostProcessingRemoveRepeatedLines;
                viewModal.ShowQualityReport = Se.Settings.Tools.AudioToText.WhisperPostProcessingShowQualityReport;
                viewModal.ChangeUnderlineToColor = Se.Settings.Tools.AudioToText.WhisperPostProcessingChangeUnderlineToColor;
                viewModal.ChangeUnderlineToColorColor = Se.Settings.Tools.AudioToText.WhisperPostProcessingChangeUnderlineToColorColor.FromHexToColor();
                viewModal.FixCommonErrors = Se.Settings.Tools.AudioToText.WhisperPostProcessingFixCommonErrors;
                viewModal.SetFixCommonErrorsProfile(Se.Settings.Tools.AudioToText.WhisperPostProcessingFixCommonErrorsProfile);
                viewModal.MultipleReplace = Se.Settings.Tools.AudioToText.WhisperPostProcessingMultipleReplace;
            });

        if (vm.OkPressed)
        {
            DoAdjustTimings = vm.AdjustTimings;
            Se.Settings.Tools.AudioToText.WhisperAutoAdjustTimings = vm.AdjustTimings;
            Se.Settings.Tools.AudioToText.WhisperPostProcessingFixShortDuration = vm.FixShortDuration;
            Se.Settings.Tools.AudioToText.WhisperPostProcessingFixCasing = vm.FixCasing;
            Se.Settings.Tools.AudioToText.WhisperPostProcessingAddPeriods = vm.AddPeriods;
            Se.Settings.Tools.AudioToText.WhisperPostProcessingMergeLines = vm.MergeShortLines;
            Se.Settings.Tools.AudioToText.WhisperPostProcessingSplitLines = vm.BreakSplitLongLines;
            Se.Settings.Tools.AudioToText.WhisperPostProcessingRemoveNonSpeechLines = vm.RemoveNonSpeechLines;
            Se.Settings.Tools.AudioToText.WhisperPostProcessingRemoveRepeatedLines = vm.RemoveRepeatedLines;
            Se.Settings.Tools.AudioToText.WhisperPostProcessingShowQualityReport = vm.ShowQualityReport;
            Se.Settings.Tools.AudioToText.WhisperPostProcessingChangeUnderlineToColor = vm.ChangeUnderlineToColor;
            Se.Settings.Tools.AudioToText.WhisperPostProcessingChangeUnderlineToColorColor = vm.ChangeUnderlineToColorColor.FromColorToHex();
            Se.Settings.Tools.AudioToText.WhisperPostProcessingFixCommonErrors = vm.FixCommonErrors;
            Se.Settings.Tools.AudioToText.WhisperPostProcessingFixCommonErrorsProfile = vm.SelectedFixCommonErrorsProfile ?? string.Empty;
            Se.Settings.Tools.AudioToText.WhisperPostProcessingMultipleReplace = vm.MultipleReplace;
        }
    }

    [RelayCommand]
    private async Task DownloadModel()
    {
        var vm = await _windowService.ShowDialogAsync<DownloadSpeechToTextModelsWindow, DownloadSpeechToTextModelsViewModel>(
            Window!, viewModel => { viewModel.SetModels(Models, GetEffectiveSelectedEngine(), SelectedModel); });

        if (vm.OkPressed)
        {
            RefreshDownloadStatus(vm.SelectedModel?.Model);
        }
        else if (vm.ModelDeleted)
        {
            RefreshDownloadStatus(null);
        }
    }

    [RelayCommand]
    private async Task DownloadForcedAligner()
    {
        if (Window == null)
        {
            return;
        }

        var engine = GetEffectiveSelectedEngine();
        if (engine is not ICrispAsrEngine)
        {
            return;
        }

        var displays = new ObservableCollection<SpeechToTextModelDisplay>();
        foreach (var aligner in ForcedAlignerOption.All())
        {
            if (aligner.IsBuiltIn)
            {
                continue;
            }

            displays.Add(new SpeechToTextModelDisplay
            {
                Model = aligner.ToWhisperModel(),
                Engine = engine,
            });
        }

        if (displays.Count == 0)
        {
            return;
        }

        SpeechToTextModelDisplay? preSelected = null;
        if (SelectedForcedAligner != null && !SelectedForcedAligner.IsBuiltIn)
        {
            preSelected = displays.FirstOrDefault(d => d.Model.Name == SelectedForcedAligner.FileName);
        }

        preSelected ??= displays[0];

        DownloadSpeechToTextModelsViewModel? downloadViewModel = null;
        await _windowService.ShowDialogAsync<DownloadSpeechToTextModelsWindow, DownloadSpeechToTextModelsViewModel>(
            Window, viewModel =>
            {
                downloadViewModel = viewModel;
                viewModel.SetModels(displays, engine, preSelected);
            });

        UpdateForcedAlignerUi();

        // After a successful download, switch the combo to the model that was just downloaded
        // instead of leaving it on the engine's default aligner.
        if (downloadViewModel is { OkPressed: true, SelectedModel.Model.Name: { } downloadedFileName })
        {
            var downloaded = ForcedAligners.FirstOrDefault(a => a.FileName == downloadedFileName);
            if (downloaded != null)
            {
                SelectedForcedAligner = downloaded;
            }
        }
    }

    private static string GetForcedAlignerPath(ICrispAsrEngine crispEngine, ForcedAlignerOption aligner)
    {
        if (aligner.IsBuiltIn || string.IsNullOrEmpty(aligner.FileName) || crispEngine is not CrispAsrEngineBase baseEngine)
        {
            return string.Empty;
        }

        return baseEngine.GetModelForCmdLine(aligner.FileName);
    }

    /// <summary>
    /// Makes sure the forced-aligner model an engine needs for timestamps is on disk,
    /// prompting for a download when it is missing. Returns false when the user
    /// declines or cancels - the transcribe run must not start in that case.
    /// </summary>
    private async Task<bool> EnsureAlignerModelDownloadedAsync(ISpeechToTextEngine engine, WhisperModel modelAligner, string engineDisplayName)
    {
        if (engine.IsModelInstalled(modelAligner))
        {
            return true;
        }

        var answer = await MessageBox.Show(
            Window!,
            string.Format(Se.Language.General.DownloadXQuestion, modelAligner),
            string.Format(Se.Language.Video.AudioToText.XRequiresForcedAlignerUseY, engineDisplayName, modelAligner.Name),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return false;
        }

        var displayModelAligner = new SpeechToTextModelDisplay
        {
            Model = modelAligner,
            Display = modelAligner.Name + " (forced aligner for timestamps)",
            Engine = engine,
        };
        var models = new ObservableCollection<SpeechToTextModelDisplay> { displayModelAligner };
        var vm = await _windowService.ShowDialogAsync<DownloadSpeechToTextModelsWindow, DownloadSpeechToTextModelsViewModel>(
            Window!, viewModel =>
            {
                viewModel.SetModels(models, engine, displayModelAligner);
                viewModel.StartDownload();
            });

        return vm.OkPressed;
    }

    partial void OnIsTranscribeEnabledChanged(bool value) => _sleepInhibitor.SetActive(!value);

    [RelayCommand]
    private async Task Transcribe()
    {
        if (IsBatchMode && BatchItems.Count == 0)
        {
            await Add();

            if (IsBatchMode && BatchItems.Count == 0)
            {
                return;
            }
        }

        if (IsBatchMode && BatchItems.Count > 0)
        {
            _videoFileName = BatchItems[0].InputVideoFileName;

            // Every run picks its output folder anew - a folder chosen for an earlier batch
            // in this dialog session must not silently receive a later batch's output.
            _batchOutputFolder = null;

            if (BatchItems.Any(b => DocumentPortal.IsPortalPath(b.InputVideoFileName)))
            {
                // Videos opened through the Flatpak document portal live in a single-file
                // grant where a sibling .srt can never materialize as a real file (issue
                // #13308), so ask for a real output folder before transcribing.
                var folder = await _folderHelper.PickFolderAsync(Window!, Se.Language.General.PickOutputFolder);
                if (string.IsNullOrEmpty(folder))
                {
                    return;
                }

                _batchOutputFolder = folder;
            }
        }

        if (string.IsNullOrEmpty(_videoFileName))
        {
            return;
        }

        var engine = GetEffectiveSelectedEngine();

        if (engine is not IOnlineSttEngine)
        {
            if (SelectedModel is not SpeechToTextModelDisplay model)
            {
                return;
            }

            if (SelectedLanguage is not WhisperLanguage language)
            {
                return;
            }

            _unknownArgument = false;
            _cudaOutOfMemory = false;
            _cudaComputeTypeNotSupported = false;
            _torchWithoutCuda = false;
            _incompleteModel = false;
            _missingSharedLibrary = null;
            _loadedFromStdOut = false;

            Se.Settings.Tools.AudioToText.WhisperChoice = engine.Choice;

            if (!engine.IsEngineInstalled())
            {
                if (engine is ICrispAsrEngine && Configuration.IsRunningOnWindows)
                {
                    var crispVariant = await CrispAsrDownloadHelper.PromptWindowsVariantAsync(Window!, engine.Name);
                    if (crispVariant == null)
                    {
                        return;
                    }

                    var crispVm = await _windowService.ShowDialogAsync<DownloadSpeechToTextEngineWindow, DownloadSpeechToTextEngineViewModel>(
                        Window!, viewModel =>
                        {
                            viewModel.Engine = engine;
                            viewModel.CrispAsrWindowsVariant = crispVariant;
                            viewModel.StartDownload();
                        });

                    if (!crispVm.OkPressed)
                    {
                        return;
                    }
                }
                else if (engine is ICrispAsrEngine
                         && OperatingSystem.IsLinux()
                         && RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
                {
                    var crispVariant = await CrispAsrDownloadHelper.PromptLinuxVariantAsync(Window!, engine.Name);
                    if (crispVariant == null)
                    {
                        return;
                    }

                    var crispVm = await _windowService.ShowDialogAsync<DownloadSpeechToTextEngineWindow, DownloadSpeechToTextEngineViewModel>(
                        Window!, viewModel =>
                        {
                            viewModel.Engine = engine;
                            viewModel.CrispAsrWindowsVariant = crispVariant;
                            viewModel.StartDownload();
                        });

                    if (!crispVm.OkPressed)
                    {
                        return;
                    }
                }
                else
                {
                    var qwen3UseVulkan = false;
                    if (engine is Qwen3AsrCppEngine && Qwen3AsrCppDownloadService.IsVulkanBuildAvailable())
                    {
                        // Qwen3 ASR has a Vulkan (GPU) build on win64/linux-x64 — let the user choose.
                        var pick = await PromptQwen3AsrGpuAsync(engine.Name);
                        if (pick == null)
                        {
                            return;
                        }

                        qwen3UseVulkan = pick.Value;
                    }
                    else
                    {
                        var answer = await MessageBox.Show(
                            Window!,
                            string.Format(Se.Language.General.DownloadXQuestion, engine.Name),
                            string.Format(Se.Language.General.DownloadAndUseXQuestion, engine.Name),
                            MessageBoxButtons.YesNoCancel,
                            MessageBoxIcon.Question);

                        if (answer != MessageBoxResult.Yes)
                        {
                            return;
                        }
                    }

                    var vm = await _windowService.ShowDialogAsync<DownloadSpeechToTextEngineWindow, DownloadSpeechToTextEngineViewModel>(
                        Window!, viewModel =>
                        {
                            viewModel.Engine = engine;
                            viewModel.Qwen3AsrUseVulkan = qwen3UseVulkan;
                            viewModel.StartDownload();
                        });

                    if (!vm.OkPressed)
                    {
                        return;
                    }
                }

                RefreshEngineCombo?.Invoke();
            }

            if (!await EnsureCrispAsrVersionForModelAsync(engine, model.Model))
            {
                return;
            }

            if (!engine.IsModelInstalled(model.Model))
            {
                var answer = await MessageBox.Show(
                    Window!,
                    string.Format(Se.Language.General.DownloadXQuestion, model),
                    (engine as CrispAsrEngine)?.SelectedBackend is CrispAsrSenseVoice senseVoice && senseVoice.IsModelOutdated(model.Model)
                        ? string.Format(Se.Language.Video.AudioToText.UpdatedModelXAvailable, model.Model.Name)
                        : string.Format(Se.Language.General.DownloadAndUseXQuestion, model.Model.Name),
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);

                if (answer != MessageBoxResult.Yes)
                {
                    return;
                }

                var vm = await _windowService.ShowDialogAsync<DownloadSpeechToTextModelsWindow, DownloadSpeechToTextModelsViewModel>(
                    Window!, viewModel =>
                    {
                        viewModel.SetModels(Models, engine, SelectedModel);
                        viewModel.StartDownload();
                    });

                RefreshDownloadStatus(vm.SelectedModel?.Model);
            }

            // Engines without native timestamps need a forced-aligner model on disk.
            var alignerOk = engine switch
            {
                Qwen3AsrCppEngine qwen3Asr =>
                    await EnsureAlignerModelDownloadedAsync(engine, qwen3Asr.ForcedAlignerModel, "Qwen3 ASR CPP"),
                CrispAsrQwen3 crispQwen3Engine when SelectedForcedAligner is null or { IsBuiltIn: true } =>
                    await EnsureAlignerModelDownloadedAsync(engine, crispQwen3Engine.ForcedAlignerModel, "Crisp ASR Qwen3"),
                CrispAsrMega crispMegaEngine when SelectedForcedAligner is null or { IsBuiltIn: true } =>
                    await EnsureAlignerModelDownloadedAsync(engine, crispMegaEngine.ForcedAlignerModel, "Crisp ASR Mega"),
                _ => true,
            };
            if (!alignerOk)
            {
                return;
            }

            if (engine is ICrispAsrEngine crispAsrEngineForAligner
                && SelectedForcedAligner != null && !SelectedForcedAligner.IsBuiltIn)
            {
                var alignerPath = GetForcedAlignerPath(crispAsrEngineForAligner, SelectedForcedAligner);
                if (string.IsNullOrEmpty(alignerPath) || !File.Exists(alignerPath))
                {
                    var alignerWhisperModel = SelectedForcedAligner.ToWhisperModel();
                    var displayAligner = new SpeechToTextModelDisplay
                    {
                        Model = alignerWhisperModel,
                        Engine = engine,
                    };
                    var answer = await MessageBox.Show(
                                    Window!,
                                    string.Format(Se.Language.General.DownloadXQuestion, SelectedForcedAligner.BaseDisplay),
                                    string.Format(Se.Language.Video.AudioToText.XSelectedNotInstalledUseY, SelectedForcedAligner.BaseDisplay, SelectedForcedAligner.FileName),
                                    MessageBoxButtons.YesNoCancel,
                                    MessageBoxIcon.Question);

                    if (answer != MessageBoxResult.Yes)
                    {
                        return;
                    }

                    var alignerModels = new ObservableCollection<SpeechToTextModelDisplay> { displayAligner };
                    var vm = await _windowService.ShowDialogAsync<DownloadSpeechToTextModelsWindow, DownloadSpeechToTextModelsViewModel>(
                        Window!, viewModel =>
                        {
                            viewModel.SetModels(alignerModels, engine, displayAligner);
                            viewModel.StartDownload();
                        });

                    if (!vm.OkPressed)
                    {
                        return;
                    }

                    UpdateForcedAlignerUi();
                }
            }

            if (ShouldIsolateSpeech() && !await EnsureSpeechIsolationModelDownloadedAsync(engine))
            {
                return;
            }

            if (ShouldDetectSpeakers() && !await EnsureSpeakerDetectionReadyAsync(engine))
            {
                return;
            }

            if (!await EnsureVadModelDownloadedAsync(engine))
            {
                return;
            }

            if (ShouldWarnEnglishOnlyModel(model.Model, language.Code))
            {
                var answer = await MessageBox.Show(
                    Window!,
                    Se.Language.General.Warning,
                    Se.Language.Video.AudioToText.EnglishModelContinue,
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);

                if (answer != MessageBoxResult.Yes)
                {
                    return;
                }
            }
        }

        IsTranscribeEnabled = false;
        ConsoleLog = string.Empty;

        if (!IsBatchMode)
        {
            var mediaInfo = FfmpegMediaInfo.Parse(_videoFileName);
            if (mediaInfo.Tracks.Count(p => p.TrackType == FfmpegTrackType.Audio) == 0)
            {
                var answer = await MessageBox.Show(
                    Window!,
                    Se.Language.Video.AudioToText.NoAudioTrackFound,
                    string.Format(Se.Language.Video.AudioToText.NoAudioTrackFoundInX, _videoFileName),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);

                IsTranscribeEnabled = true;
                return;
            }

            // do not touch BatchItems here - it holds the user's queued batch list
            _jobItems = new List<SpeechToTextJobItem> { new SpeechToTextJobItem(_videoFileName, string.Empty, mediaInfo) };
        }
        else if (_retryFailedClipsOnly && _audioClips != null)
        {
            _retryFailedClipsOnly = false;
            _jobItems = BatchItems.Where(p => p.Status != Se.Language.General.Converted).ToList();
            ResetBatchStatuses(_jobItems);
        }
        else
        {
            _jobItems = BatchItems;
            ResetBatchStatuses(_jobItems);
        }

        // A clip that is run again must not keep the text of an earlier run - it would be
        // applied to its line even when this run fails on it.
        if (_audioClips != null)
        {
            foreach (var jobItem in _jobItems)
            {
                var clip = ResultAudioClips.FirstOrDefault(p => p.AudioFileName == jobItem.InputVideoFileName);
                if (clip != null)
                {
                    clip.Transcription = new Subtitle();
                }
            }
        }

        _batchIndex = 0;
        _runStartTicks = DateTime.UtcNow.Ticks;

        if (_jobItems.Count == 0)
        {
            IsTranscribeEnabled = true;
            return;
        }

        if (IsBatchMode)
        {
            var jobItem = _jobItems[0];
            Dispatcher.UIThread.Post(() =>
            {
                if (BatchGrid == null)
                {
                    return;
                }

                BatchGrid.SelectedItem = jobItem;
                BatchGrid.ScrollIntoView(jobItem);
            });
        }

        _videoFileName = _jobItems[0].InputVideoFileName;
        _videoInfo.TotalMilliseconds = _jobItems[0].MediaInfo.Duration.TotalMilliseconds;
        _videoInfo.TotalSeconds = _jobItems[0].MediaInfo.Duration.TotalSeconds;
        _videoInfo.Width = _jobItems[0].MediaInfo.Dimension.Width;
        _videoInfo.Height = _jobItems[0].MediaInfo.Dimension.Height;

        ProgressOpacity = 1;
        ProgressText = Se.Language.General.GeneratingAudioFile;
        _startTicks = DateTime.UtcNow.Ticks;

        var startGenerateAudioFileOk = GenerateAudioFile(_videoFileName, _audioTrackNumber);
        if (!startGenerateAudioFileOk)
        {
            IsTranscribeEnabled = true;
            ProgressOpacity = 0;
            await ShowUnableToStartEngineErrorAsync();
        }
    }

    /// <summary>
    /// Fails the online-STT job that is currently running. In batch mode the item is marked
    /// failed and the batch moves on, the same contract the ffmpeg-failure path uses - every
    /// online error path used to just re-enable the window, which stopped the batch dead at
    /// that file with no item marked and no summary.
    /// </summary>
    private void FailCurrentOnlineSttJob()
    {
        if (IsBatchMode && !_abort)
        {
            if (_batchIndex >= 0 && _batchIndex < _jobItems.Count)
            {
                _jobItems[_batchIndex].Status = Se.Language.General.Error;
            }

            StartNext(null);
            return;
        }

        IsTranscribeEnabled = true;
        if (_abort)
        {
            Dispatcher.UIThread.Post(async () => await OfferTranscribedAudioClipsAfterCancel());
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        if (!IsTranscribeEnabled)
        {
            // Always set _abort, online engines included: during the audio-extraction phase
            // _openAiCts does not exist yet (it is created once ffmpeg has exited), so
            // cancelling did nothing at all and the upload started anyway. _abort is also
            // what MakeResult checks to stop a whole batch rather than skip one item.
            _abort = true;
            if (GetEffectiveSelectedEngine() is IOnlineSttEngine)
            {
                _openAiCts?.Cancel();
            }

            return;
        }

        Window?.Close();
    }

    /// <param name="retryWithoutCrispAsrVad">
    /// Re-run of a Crisp ASR job that came back empty, this time without the VAD pass SE adds for
    /// the Cohere/Mega backends - see RetryCrispAsrWithoutVad (#13911).
    /// </param>
    public bool TranscribeViaWhisper(string waveFileName, string videoFileName, bool retryWithoutCrispAsrVad = false)
    {
        _crispAsrVadSuppressed = retryWithoutCrispAsrVad;
        _crispAsrVadWasUsed = false;

        var engine = GetEffectiveSelectedEngine();

        if (_videoFileName == null)
        {
            return false;
        }

        if (engine is IOnlineSttEngine onlineEngine)
        {
            var languageCode = SelectedLanguage?.Code;
            _timerWhisper.Stop();
            ShowProgressBar();
            _openAiCts = new CancellationTokenSource();
            _ = ProcessOnlineSttTranscription(onlineEngine, waveFileName, languageCode, _openAiCts.Token);
            return true;
        }

        if (SelectedModel is not SpeechToTextModelDisplay model)
        {
            return false;
        }

        if (SelectedLanguage is not WhisperLanguage language)
        {
            return false;
        }

        var settings = Se.Settings.Tools.AudioToText;
        settings.WhisperChoice = engine.Choice;
        SaveSettings();

        // SetProgressBarPct only moves the bar forward, so a value left by an earlier stage
        // (speech isolation ends at 100%) would pin it there for the whole transcription.
        _showProgressPct = -1;
        ProgressValue = 0;
        IsTranscribeEnabled = false;
        ProgressOpacity = 1;
        ProgressText = GetProgressText();

        // Same gate as WaveFileExtractor: the setting alone is not enough, the picked track must
        // actually have a front center channel or "pan=mono|c0=FC" would fail on a stereo source.
        _useCenterChannelOnly = Se.Settings.General.FfmpegUseCenterChannelOnly &&
                                !string.IsNullOrEmpty(_videoFileName) &&
                                FfmpegMediaInfo.Parse(_videoFileName).HasFrontCenterAudio(_audioTrackNumber);

        //Delete invalid preprocessor_config.json file
        if (settings.WhisperChoice is WhisperChoice.PurfviewFasterWhisperXxl)
        {
            var dir = Path.Combine(engine.GetAndCreateWhisperModelFolder(model.Model), model.Model.Folder);
            if (Directory.Exists(dir))
            {
                try
                {
                    var jsonFileName = Path.Combine(dir, "preprocessor_config.json");
                    if (File.Exists(jsonFileName))
                    {
                        var text = FileUtil.ReadAllTextShared(jsonFileName, Encoding.UTF8);
                        if (text.StartsWith("Entry not found", StringComparison.OrdinalIgnoreCase))
                        {
                            File.Delete(jsonFileName);
                        }
                    }

                    jsonFileName = Path.Combine(dir, "vocabulary.json");
                    if (File.Exists(jsonFileName))
                    {
                        var text = FileUtil.ReadAllTextShared(jsonFileName, Encoding.UTF8);
                        if (text.StartsWith("Entry not found", StringComparison.OrdinalIgnoreCase))
                        {
                            File.Delete(jsonFileName);
                        }
                    }
                }
                catch
                {
                    // ignore
                }
            }
        }

        _resultList.Clear();

        var inputFile = waveFileName;
        var engineOutputFolder = string.Empty;
        if (CanEngineReadSourceFileDirectly(engine) && CanSendSourceFileToEngine(videoFileName))
        {
            inputFile = videoFileName;
        }

        if (CanEngineReadSourceFileDirectly(engine) &&
            !inputFile.StartsWith(GetSttTempFolder(), StringComparison.OrdinalIgnoreCase))
        {
            // Both engines save their output next to the input file, so pointing them at the user's
            // own media would write "<video>.srt" into that folder - overwriting any subtitle already
            // sitting there, which SE then deletes again as one of its temp files. Send the output to
            // the per-run folder instead, the same isolation the extracted WAV gets (#11837). The
            // input is the user's own file both when the source file is sent directly and when a
            // pre-extracted 16 kHz WAV skipped the extraction step, so key on the location, not on
            // which of the two paths was taken.
            engineOutputFolder = GetSttTempFolder();
        }

        try
        {
            _whisperProcess = GetWhisperProcess(engine, inputFile, model.Model.Name, language.Code, DoTranslateToEnglish,
                OutputHandler, engineOutputFolder);
        }
        catch (Exception e)
        {
            _error = e.Message;
            SeLogger.Error(e, $"Unable to start speech-to-text engine \"{engine.Name}\"");
            return false;
        }
        _sw = Stopwatch.StartNew();
        LogToConsole(
            $"Calling speech-to-text ({settings.WhisperChoice}) with : {_whisperProcess.StartInfo.FileName} {_whisperProcess.StartInfo.Arguments}{Environment.NewLine}");

        _abort = false;

        ProgressText = GetProgressText();
        _timerWhisper.Start();

        return true;
    }

    /// <summary>
    /// Starts an engine executable with the standard hidden-window setup, wiring
    /// stdout/stderr to <paramref name="dataReceivedHandler"/> when one is given.
    /// The working directory is the executable's folder.
    /// </summary>
    private static Process StartEngineProcess(
        string executable,
        string arguments,
        DataReceivedEventHandler? dataReceivedHandler,
        Action<ProcessStartInfo>? configureStartInfo = null)
    {
        var p = new Process
        {
            StartInfo = new ProcessStartInfo(executable, arguments)
            {
                WindowStyle = ProcessWindowStyle.Hidden,
                CreateNoWindow = true,
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(executable),
            }
        };

        configureStartInfo?.Invoke(p.StartInfo);

        if (dataReceivedHandler != null)
        {
            p.StartInfo.StandardOutputEncoding = Encoding.UTF8;
            p.StartInfo.StandardErrorEncoding = Encoding.UTF8;
            p.StartInfo.RedirectStandardOutput = true;
            p.StartInfo.RedirectStandardError = true;
            p.OutputDataReceived += dataReceivedHandler;
            p.ErrorDataReceived += dataReceivedHandler;
        }

#pragma warning disable CA1416
        p.Start();
#pragma warning restore CA1416

        if (dataReceivedHandler != null)
        {
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
        }

        return p;
    }

    /// <summary>
    /// Puts the engine folder on the dynamic loader's search path, so an engine that ships its
    /// own shared libraries next to the executable can find them.
    ///
    /// Windows resolves DLLs from the executable's own directory, so this is a Linux/macOS-only
    /// concern - and there setting WorkingDirectory is not enough, because the loader does not
    /// search the working directory. The libraries are supposed to carry an $ORIGIN/@loader_path
    /// RPATH that makes this unnecessary, but whisper.cpp archives shipped for four releases
    /// without one (issue #13680), so set it as a belt-and-braces measure.
    /// </summary>
    private static void AddEngineFolderToLibrarySearchPath(ProcessStartInfo startInfo, string engineFolder)
    {
        var variable = OperatingSystem.IsMacOS() ? "DYLD_LIBRARY_PATH" : "LD_LIBRARY_PATH";
        var existing = ProcessEnvironmentHelper.GetOrNull(startInfo, variable);

        startInfo.EnvironmentVariables[variable] = string.IsNullOrEmpty(existing)
            ? engineFolder
            : engineFolder + Path.PathSeparator + existing;
    }

    /// <summary>
    /// WhisperX shells out to a real "ffmpeg" binary via subprocess for audio loading (it is not
    /// bundled in the standalone build - see subtitleedit-whisperx-standalone's README). Puts
    /// Subtitle Edit's own configured/bundled ffmpeg on PATH so WhisperX finds it without
    /// requiring a separate ffmpeg install. When ffmpeg is not configured to an actual file
    /// (e.g. still the bare "ffmpeg" fallback resolved through the system PATH), this leaves
    /// PATH untouched - the child process falls back to the exact same system PATH resolution
    /// Subtitle Edit's own ffmpeg calls would use in that situation.
    /// </summary>
    private static void AddFfmpegToPath(ProcessStartInfo startInfo)
    {
        var ffmpegLocation = FfmpegHelper.GetFfmpegLocation();
        if (string.IsNullOrEmpty(ffmpegLocation) || !File.Exists(ffmpegLocation))
        {
            return;
        }

        var ffmpegDir = Path.GetDirectoryName(ffmpegLocation);
        if (string.IsNullOrEmpty(ffmpegDir))
        {
            return;
        }

        var existingPath = ProcessEnvironmentHelper.GetOrNull(startInfo, "PATH");
        startInfo.EnvironmentVariables["PATH"] = string.IsNullOrEmpty(existingPath)
            ? ffmpegDir
            : ffmpegDir + Path.PathSeparator + existingPath;
    }

    /// <summary>
    /// Engines that demux and decode the source media themselves, so they can be pointed at the
    /// user's original file instead of SE's extracted WAV: Purfview Faster-Whisper-XXL bundles
    /// ffmpeg, whisper-ctranslate2 bundles PyAV. Verified that the others cannot - whisper.cpp
    /// answers "failed to read audio data as wav" for an mp4, and CrispASR's own help lists
    /// flac/mp3/ogg/wav only - so those keep getting the WAV.
    /// </summary>
    private static bool CanEngineReadSourceFileDirectly(ISpeechToTextEngine engine)
    {
        return engine.Name == WhisperEnginePurfviewFasterWhisperXxl.StaticName ||
               engine is WhisperEngineCTranslate2 or WhisperEngineWhisperX;
    }

    /// <summary>
    /// True if the source file itself can go to the engine, which is only safe when there is
    /// exactly one audio track: with several, the engines read the FIRST audio stream (Purfview
    /// XXL's --ff_track defaults to 1, CTranslate2's PyAV decode is hardcoded to the first and has
    /// no selector) - not the container's default track that mpv plays and the waveform shows, and
    /// not a track the user picked. The extracted WAV expresses both: the picked track via -map on
    /// the video it was picked from, and otherwise ffmpeg's automatic selection, which honors the
    /// default-track flag like mpv does (verified both ways on a two-track file). SE 4 drew the
    /// same line at "anything but the default first track goes through the WAV".
    /// </summary>
    private bool CanSendSourceFileToEngine(string videoFileName)
    {
        if (_useCenterChannelOnly || string.IsNullOrEmpty(videoFileName) || !File.Exists(videoFileName) ||
            !IsDirectDecodeContainer(videoFileName))
        {
            return false;
        }

        try
        {
            var audioTrackCount = FfmpegMediaInfo.Parse(videoFileName).Tracks
                .Count(t => t.TrackType == FfmpegTrackType.Audio);

            return audioTrackCount == 1;
        }
        catch (Exception exception)
        {
            SeLogger.Error(exception, $"Unable to read audio tracks from: {videoFileName}");
            return false;
        }
    }

    private static readonly HashSet<string> DirectDecodeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mkv", ".webm", ".mov",
        ".m4a", ".mp3", ".flac", ".ogg", ".opus", ".wav",
    };

    /// <summary>
    /// Containers the engines' own decoder reads reliably. Anything else goes through SE's WAV,
    /// which ffmpeg always extracts first anyway. AVI is the case that made this an allowlist: AVI
    /// often carries VBR MP3 that the engines' decoder rejects ("Header missing"), so XXL decoded
    /// 0 seconds of audio and the file failed, while the ffmpeg command line extracts the same
    /// audio fine (#16772). SE 4 only ever sent .mkv/.mp4 directly.
    /// </summary>
    internal static bool IsDirectDecodeContainer(string fileName)
    {
        return DirectDecodeExtensions.Contains(Path.GetExtension(fileName));
    }

    private Process GetWhisperProcess(
        ISpeechToTextEngine engine,
        string waveFileName,
        string model,
        string language,
        bool translate,
        DataReceivedEventHandler? dataReceivedHandler = null,
        string engineOutputFolder = "")
    {
        if (engine is WhisperEngineWhisperX whisperX)
        {
            var exe = whisperX.GetExecutable();
            var whisperXArgs = whisperX.CommandLineParameter;
            var languageArgX = language.Equals("auto", StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : $"--language {language} ";
            var taskArg = translate ? "--task translate " : string.Empty;
            var outputDir = string.IsNullOrEmpty(engineOutputFolder)
                ? GetSttTempFolder()
                : engineOutputFolder;
            var parametersX =
                $"{languageArgX}--model \"{whisperX.GetModelForCmdLine(model)}\" --output_format srt --output_dir \"{outputDir}\" " +
                $"{taskArg}{whisperXArgs} \"{waveFileName}\"";

            // The generic launch path is bypassed here, so repeat the piece of its setup a
            // PyInstaller-frozen Python engine needs: the glibc 2.41+ executable-stack repair.
            //
            // No PYTHONUNBUFFERED/PYTHONUTF8/PYTHONIOENCODING/PYTHONWARNINGS here: a frozen
            // build runs with an isolated interpreter config and ignores every PYTHON* variable
            // (#15096 - the "Transcript:" lines only arrived once transcription was over, so
            // the progress never moved and a long CPU run looked hung, and the torchcodec
            // warning stayed in the log). The whisperx-standalone-102 build does all of that
            // in-process instead: UTF-8 line-buffered stdout/stderr, torchcodec warning filtered.
            var whisperXFolder = whisperX.GetAndCreateWhisperFolder();
            EnsureExecutableStackCleared(whisperX, whisperXFolder);

            // Matplotlib (pulled in by pyannote) builds a font cache on first run and, when
            // it cannot find one, prints "building the font cache" and writes it next to the
            // user's home config. Point it at a folder inside the engine install so the cache
            // is built once in a known place and removed together with the engine.
            var matplotlibCacheFolder = Path.Combine(whisperXFolder, "matplotlib-cache");
            try
            {
                Directory.CreateDirectory(matplotlibCacheFolder);
            }
            catch
            {
                matplotlibCacheFolder = string.Empty;
            }

            Se.WriteToolsLog($"{exe} {parametersX}");
            return StartEngineProcess(exe, parametersX, dataReceivedHandler, startInfo =>
            {
                AddFfmpegToPath(startInfo);

                if (!string.IsNullOrEmpty(matplotlibCacheFolder))
                {
                    startInfo.EnvironmentVariables["MPLCONFIGDIR"] = matplotlibCacheFolder;
                }
            });
        }

        if (engine is Qwen3AsrCppEngine qwen3Asr)
        {
            var exe = qwen3Asr.GetExecutable();
            var alignerModel = qwen3Asr.ForcedAlignerModel;
            _qwen3AsrOutputJsonPath = Path.Combine(Path.GetTempPath(), $"qwen3_asr_{Guid.NewGuid():N}.json");
            _engineExitCode = null;
            var qwen3ExtraArgs = engine.CommandLineParameter;

            // qwen3-asr.cpp v0.1.9+ forces the spoken language from the prompt when -l is given
            // (like the qwen-asr Python package); auto-detection is unreliable on short clips
            // (Danish came out as Swedish or Chinese). Older builds only used -l for Korean word
            // splitting, so passing it is harmless there. "auto" keeps detection.
            var qwen3LanguageArg = string.IsNullOrWhiteSpace(language) || language.Equals("auto", StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : $"-l {language} ";

            // qwen3-asr.cpp v0.1.10+ beam search: beam 3 trims about 2 WER points for roughly
            // twice the decode time (greedy = 1). Older engine builds reject unknown arguments,
            // so the flag is only passed when the installed build advertises it.
            var qwen3BeamArg = qwen3Asr.SupportsBeamSearch ? "--beam-size 3 " : string.Empty;

            var qwen3Params = string.IsNullOrWhiteSpace(qwen3ExtraArgs)
                ? $"{qwen3LanguageArg}{qwen3BeamArg}-m \"{qwen3Asr.GetModelForCmdLine(model)}\" --aligner-model \"{qwen3Asr.GetModelForCmdLine(alignerModel.Name)}\" -f \"{waveFileName}\" --transcribe-align -o \"{_qwen3AsrOutputJsonPath}\""
                : $"{qwen3ExtraArgs} {qwen3LanguageArg}{qwen3BeamArg}-m \"{qwen3Asr.GetModelForCmdLine(model)}\" --aligner-model \"{qwen3Asr.GetModelForCmdLine(alignerModel.Name)}\" -f \"{waveFileName}\" --transcribe-align -o \"{_qwen3AsrOutputJsonPath}\"";

            return StartEngineProcess(exe, qwen3Params, dataReceivedHandler);
        }

        if (engine is ICrispAsrEngine crispAsrEngine)
        {
            var exe = crispAsrEngine.GetExecutable();
            // "Single words" is Subtitle Edit's own switch - crispasr would reject it.
            var crispArgs = CrispAsrHighlightWords.RemoveSeSwitches(crispAsrEngine.CommandLineParameter);
            var crispModel = crispAsrEngine.GetModelForCmdLine(model);
            var langCode = SelectedLanguage?.Code ?? crispAsrEngine.DefaultLanguage;
            if (crispAsrEngine is CrispAsrGigaAm)
            {
                langCode = CrispAsrGigaAm.GetLanguageCode(model, langCode);
            }

            var langPart = crispAsrEngine.IncludeLanguage || langCode == "auto"
                ? $"-l {langCode} "
                : string.Empty;
            if (langCode == "auto")
            {
                // Backends without their own language detection run an external LID model
                // (whisper-tiny, ~75 MB). Since CrispASR v0.8.50 (#570) a missing one is only
                // fetched with --auto-download or after a [Y/n] prompt on a TTY; otherwise LID is
                // skipped and the run silently falls back to English. SE's stdin is not
                // redirected, so the prompt could also hang the run. -m is always an existing
                // file here, so this only fetches the LID model - as every earlier release did.
                langPart += "--auto-download ";
            }

            if (crispAsrEngine is CrispAsrIndexEcho)
            {
                // A speech translation model: the language list is the target, the source is Chinese.
                langPart = $"--target-lang {langCode} ";
            }

            var alignerPart = string.Empty;
            var selectedAligner = SelectedForcedAligner ?? ForcedAlignerOption.BuiltIn();
            if (!selectedAligner.IsBuiltIn)
            {
                var explicitAlignerPath = GetForcedAlignerPath(crispAsrEngine, selectedAligner);
                if (!string.IsNullOrEmpty(explicitAlignerPath) && File.Exists(explicitAlignerPath))
                {
                    alignerPart = $" -am \"{explicitAlignerPath}\"";
                }
            }
            else if (crispAsrEngine is CrispAsrQwen3 crispQwen3)
            {
                var alignerPath = crispQwen3.GetModelForCmdLine(crispQwen3.ForcedAlignerModel.Name);
                if (File.Exists(alignerPath))
                {
                    alignerPart = $" -am \"{alignerPath}\"";
                }
            }
            else if (crispAsrEngine is CrispAsrMega crispMega)
            {
                var alignerPath = crispMega.GetModelForCmdLine(crispMega.ForcedAlignerModel.Name);
                if (File.Exists(alignerPath))
                {
                    alignerPart = $" -am \"{alignerPath}\"";
                }
            }

            var vadPart = string.Empty;
            if (ShouldForceCrispAsrVad(crispAsrEngine, crispArgs, _crispAsrVadSuppressed, SelectedVadOption.Choice))
            {
                var vadOption = CrispAsrVadModel.GetEffective(SelectedVadOption.Choice, crispAsrEngine);
                // A model that is not on disk falls back to Silero - Cohere and Mega must not lose VAD.
                var vadPath = CrispAsrVadModel.GetModelPath(vadOption, crispAsrEngine)
                              ?? CrispAsrVadModel.GetModelPath(CrispAsrVadModel.Get(CrispAsrVadModel.Silero), crispAsrEngine);
                if (vadPath != null)
                {
                    vadPart = " " + CrispAsrVadModel.BuildArguments(vadPath);
                }
            }

            var diarizePart = string.Empty;
            if (ShouldDetectSpeakers(DoDetectSpeakers, crispAsrEngine))
            {
                var diarizeModel = crispAsrEngine.GetModelForCmdLine(SpeakerDiarizationModel.FileName);
                if (File.Exists(diarizeModel))
                {
                    diarizePart = " " + SpeakerDiarizationModel.BuildArguments(diarizeModel);
                }
            }

            // Remembered so an empty result can be told apart from an empty result *because of*
            // VAD - only the latter is worth re-running without it (#13911).
            _crispAsrVadWasUsed = vadPart.Length > 0;

            // --print-progress: crispasr streams "crispasr: progress = NN% (i/n slices)" lines
            // in real time (parsed in OutputHandler), while the transcript segments only print
            // once the whole file is done - without this the progress bar sat idle for the
            // entire run and jumped straight to 100%.
            var crispParams = string.IsNullOrWhiteSpace(crispArgs)
                ? $"--backend {crispAsrEngine.BackendName} {langPart}-m \"{crispModel}\"{alignerPart}{vadPart}{diarizePart} -f \"{waveFileName}\" --output-srt --print-progress"
                : $"--backend {crispAsrEngine.BackendName} {langPart}-m \"{crispModel}\"{alignerPart}{vadPart}{diarizePart} -f \"{waveFileName}\" --output-srt --print-progress {crispArgs}";

            Se.WriteToolsLog($"{exe} {crispParams}");

            return StartEngineProcess(exe, crispParams, dataReceivedHandler);
        }

        var settings = Se.Settings.Tools.AudioToText;
        var args = engine.CommandLineParameter;
        if (engine is WhisperEnginePurfviewFasterWhisperXxl &&
            waveFileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
        {
            // A WAV has one audio stream, so "--ff_track 2" makes XXL fail with "Failed to load
            // audio". The track it asked for was already picked when the WAV was extracted.
            args = RemoveFfTrackParameter(args);
        }
        var cppVulkanDevice = string.Empty;
        if (args.Contains("--device", StringComparison.Ordinal) &&
            engine.Name == WhisperEngineCppVulkan.StaticName)
        {
            var deviceMatch = Regex.Match(args, @"--device\s+(\d+)");
            if (deviceMatch.Success)
            {
                cppVulkanDevice = deviceMatch.Groups[1].Value;
                args = Regex.Replace(args, @"--device\s+\d+", "").Trim(); // Remove --device and its value from args
            }
        }

        var whisperModel = engine.Models.FirstOrDefault(p => p.Name == model);
        if (whisperModel is { TranscribeOnly: true })
        {
            // It would ignore the task and write the source language anyway (#15223).
            translate = false;
        }

        if (engine is WhisperEnginePurfviewFasterWhisperXxl purfviewEngine && whisperModel is { DecoderLayers: > 0 })
        {
            RepairAlignmentHeads(purfviewEngine.GetAndCreateWhisperModelFolder(whisperModel), whisperModel);
        }

        var translateToEnglish = translate ? GetWhisperTranslateParameter(engine) : string.Empty;
        if (language.ToLowerInvariant() == "english" || language.ToLowerInvariant() == "en")
        {
            language = "en";
            translateToEnglish = string.Empty;
        }

        if (settings.WhisperChoice is WhisperChoice.Cpp or WhisperChoice.CppCuBlas or WhisperChoice.CppVulkan)
        {
            if (!args.Contains("--print-progress"))
            {
                translateToEnglish += "--print-progress ";
            }
        }

        var outputSrt = string.Empty;
        var postParams = string.Empty;
        if (settings.WhisperChoice is WhisperChoice.Cpp or WhisperChoice.CppCuBlas or WhisperChoice.ConstMe or WhisperChoice.CppVulkan)
        {
            outputSrt = "--output-srt ";
        }
        else if (settings.WhisperChoice == WhisperChoice.StableTs)
        {
            var srtFileName = Path.GetFileNameWithoutExtension(waveFileName);
            postParams = $" -o {srtFileName}.srt";
        }

        var w = engine.GetExecutable();
        var m = engine.GetModelForCmdLine(model);

        // Automatic language detection (#11848). whisper.cpp/Const-me accept the literal
        // "auto" (their default is "en", so the flag is required). The faster-whisper based
        // engines (Purfview, CTranslate2) and OpenAI reject "auto" but auto-detect when no
        // --language is given, so the flag is omitted there.
        var languageArg = $"--language {language} ";
        if (language.Equals(MultilingualLanguageCode, StringComparison.OrdinalIgnoreCase))
        {
            // Per-segment language detection (#15381) - no fixed --language. A user who already
            // set --multilingual in the extra parameters keeps their own value.
            languageArg = args.Contains("--multilingual", StringComparison.Ordinal)
                ? string.Empty
                : "--multilingual True ";
        }
        else if (language.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            languageArg = settings.WhisperChoice is WhisperChoice.Cpp or WhisperChoice.CppCuBlas
                or WhisperChoice.CppVulkan or WhisperChoice.CppCuBlasLib or WhisperChoice.ConstMe
                ? "--language auto "
                : string.Empty;
        }

        // Only set when the engine reads the user's own media instead of the extracted WAV; both
        // engines accept "--output_dir" (Purfview XXL defaults to the input's folder, ctranslate2
        // to the working directory). A user who set their own output folder in the extra
        // parameters keeps it.
        var outputDirArg = string.Empty;
        if (!string.IsNullOrEmpty(engineOutputFolder) &&
            !args.Contains("--output_dir", StringComparison.Ordinal) &&
            !Regex.IsMatch(args, @"(^|\s)-o(\s|$)"))
        {
            outputDirArg = $"--output_dir \"{engineOutputFolder}\" ";
        }

        var parameters =
            $"{languageArg}--model \"{m}\" {outputSrt}{outputDirArg}{translateToEnglish}{args} \"{waveFileName}\"{postParams}";

        if (engine is WhisperEngineCTranslate2)
        {
            parameters = parameters.Replace("--model", "--model_directory");

            // whisper-ctranslate2 prints no segment lines unless --verbose is on; its only
            // other progress output is a carriage-return tqdm bar, which never completes a
            // line, so the newline-based console stays empty and a long CPU decode looks
            // completely frozen (reported on macOS with large-v3). Default verbose on so
            // segments stream live, unless the user set their own preference.
            if (!parameters.Contains("--verbose", StringComparison.Ordinal))
            {
                parameters = "--verbose True " + parameters;
            }
        }

        Se.WriteToolsLog($"{w} {parameters}");

        var process = new Process
        {
            StartInfo = new ProcessStartInfo(w, parameters)
            {
                WindowStyle = ProcessWindowStyle.Hidden,
                CreateNoWindow = true,
                UseShellExecute = false,
            }
        };

        if (!string.IsNullOrEmpty(cppVulkanDevice))
        {
            process.StartInfo.EnvironmentVariables["GGML_VULKAN_DEVICE"] = cppVulkanDevice;
        }

        var whisperFolder = engine.GetAndCreateWhisperFolder();
        if (!string.IsNullOrEmpty(whisperFolder))
        {
            if (File.Exists(whisperFolder))
            {
                whisperFolder = Path.GetDirectoryName(whisperFolder);
            }

            if (whisperFolder != null)
            {
                process.StartInfo.WorkingDirectory = whisperFolder;
            }

            EnsureExecutableStackCleared(engine, whisperFolder);
        }

        if (OperatingSystem.IsWindows() && ProcessEnvironmentHelper.GetOrNull(process.StartInfo, "Path") != null)
        {
            if (!string.IsNullOrEmpty(Se.Settings.General.FfmpegPath))
            {
                process.StartInfo.EnvironmentVariables["Path"] =
                    process.StartInfo.EnvironmentVariables["Path"]?.TrimEnd(';') + ";" +
                    Path.GetDirectoryName(Se.Settings.General.FfmpegPath);
            }

            if (!string.IsNullOrEmpty(whisperFolder))
            {
                process.StartInfo.EnvironmentVariables["Path"] =
                    process.StartInfo.EnvironmentVariables["Path"]?.TrimEnd(';') + ";" + whisperFolder;
            }
        }
        else if (!string.IsNullOrEmpty(whisperFolder))
        {
            AddEngineFolderToLibrarySearchPath(process.StartInfo, whisperFolder);
        }

        if (settings.WhisperChoice != WhisperChoice.Cpp &&
            settings.WhisperChoice != WhisperChoice.CppCuBlas &&
            settings.WhisperChoice != WhisperChoice.ConstMe)
        {
            process.StartInfo.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            process.StartInfo.EnvironmentVariables["PYTHONUTF8"] = "1";

            // Without a terminal attached, Python block-buffers stdout (~8 KB), so a
            // Python-based engine's progress output (e.g. whisper-ctranslate2's --verbose
            // segment lines) sits in the buffer until the process exits and the console
            // log stays empty for the whole run, which reads as frozen. Unbuffered mode
            // makes every line arrive as soon as it is printed.
            process.StartInfo.EnvironmentVariables["PYTHONUNBUFFERED"] = "1";
        }

        if (dataReceivedHandler != null)
        {
            process.StartInfo.StandardOutputEncoding = Encoding.UTF8;
            process.StartInfo.StandardErrorEncoding = Encoding.UTF8;
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.RedirectStandardError = true;
            process.OutputDataReceived += dataReceivedHandler;
            process.ErrorDataReceived += dataReceivedHandler;
        }

#pragma warning disable CA1416
        process.Start();
#pragma warning restore CA1416

        if (dataReceivedHandler != null)
        {
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        return process;
    }

    private static bool _executableStackChecked;

    /// <summary>
    /// Repairs an already-installed Purfview Faster-Whisper-XXL or WhisperX before launching it.
    /// <para>
    /// Both bundle a libctranslate2 built with PT_GNU_STACK = RWE, and glibc 2.41 stopped making
    /// the stack executable at dlopen time, so on a distro with glibc 2.41+ (Fedora 42, Arch,
    /// Ubuntu 25.10) the run dies immediately with "cannot enable executable stack as shared
    /// object requires: Invalid argument". The download path clears the flag on unpack, but
    /// installs made by an earlier SE are already on disk and re-downloading is over a gigabyte,
    /// so fix them here too. Once per session: the scan only reads ELF headers, but there is no
    /// reason to repeat it for every transcription.
    /// </para>
    /// </summary>
    private static void EnsureExecutableStackCleared(ISpeechToTextEngine engine, string? whisperFolder)
    {
        if (_executableStackChecked ||
            !OperatingSystem.IsLinux() ||
            string.IsNullOrEmpty(whisperFolder) ||
            engine is not (WhisperEnginePurfviewFasterWhisperXxl or WhisperEngineWhisperX))
        {
            return;
        }

        _executableStackChecked = true;
        var patched = ElfHelper.ClearExecutableStackInFolder(whisperFolder);
        if (patched > 0)
        {
            Se.WriteToolsLog($"Cleared the executable-stack flag on {patched} shared librar" +
                             (patched == 1 ? "y" : "ies") + $" in \"{whisperFolder}\"");
        }
    }

    private static string GetWhisperTranslateParameter(ISpeechToTextEngine engine)
    {
        if (engine.Choice == new WhisperEnginePurfviewFasterWhisperXxl().Choice ||
            engine.Choice == new WhisperEngineOpenAi().Choice ||
            engine.Choice == new WhisperEngineCTranslate2().Choice)
        {
            return "--task translate ";
        }

        return "--translate ";
    }

    private bool GenerateAudioFile(string videoFileName, int audioTrackNumber, bool skipChangedAudio = false)
    {
        _skipChangedAudio = skipChangedAudio;
        if (string.IsNullOrEmpty(videoFileName))
        {
            return false;
        }

        // Local whisper engines read the file directly and want 16 kHz PCM, so
        // a pre-extracted 16 kHz WAV can be handed to them as-is. Online engines
        // upload the file instead, and a 16 kHz WAV easily exceeds the upload
        // cap on long audio — skip the short-circuit and transcode through
        // ffmpeg into the chosen compressed format.
        var isOpenAiEngine = GetEffectiveSelectedEngine() is IOnlineSttEngine;
        // "Isolate speech" always goes through the extraction, so it never works on (or writes its
        // stems next to) the user's own file.
        if (!isOpenAiEngine && !ShouldIsolateSpeech() && videoFileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var waveFile = new WavePeakGenerator2(videoFileName);
                if (waveFile.Header != null && waveFile.Header.SampleRate == 16000)
                {
                    _videoFileName = videoFileName;
                    // No extraction happened - clear a stale name from an earlier run so result
                    // discovery falls back to the video file name deterministically.
                    _audioFileName = string.Empty;
                    var startOk = TranscribeViaWhisper(videoFileName, _videoFileName);
                    return startOk;
                }
            }
            catch
            {
                // ignore
            }
        }

        _ffmpegLog = new StringBuilder();

        // Online STT endpoints cap uploads (OpenAI 25 MB, DashScope 10 MB) and a
        // 2-hour WAV blows past that. When an online engine is selected,
        // transcode to a compressed format so the upload stays under the limit;
        // the OpenAI-compatible engine honors the user's chosen format, the
        // others default to mp3 - except OpenRouter's Chirp models, which reject
        // mp3 outright (see OpenRouterSttService.RequiresWavAudio) and need wav
        // instead. Local engines (whisper.cpp, faster-whisper, ...) keep getting
        // WAV because they read the file locally and expect PCM.
        //
        // Reads the ViewModel's own OpenRouterSttModel property, not
        // Se.Settings.Tools.OpenRouterSttModel - Transcribe() runs SaveSettings()
        // only later, inside ProcessOnlineSttTranscription, after this extraction
        // has already started, so the settings object is still stale here.
        var effectiveEngine = GetEffectiveSelectedEngine();
        var sttAudioFormat = isOpenAiEngine
            ? (effectiveEngine is OpenAiCompatibleSttEngine
                ? OpenAiCompatibleSttAudioFormat
                : effectiveEngine is OpenRouterSttEngine && OpenRouterSttService.RequiresWavAudio(OpenRouterSttModel)
                    ? "wav"
                    // Google Cloud uploads to a Cloud Storage bucket rather than through a
                    // request body, so OpenAI's 25 MB limit (the reason the other online
                    // engines compress to ~32 kbit/s) does not apply. Send it lossless: an
                    // 18 minute chunk is about 20 MB as flac, which is nothing for a bucket.
                    // Azure takes up to 250 MB per request, so flac fits easily too.
                    : effectiveEngine is GoogleCloudSttEngine or AzureSttEngine
                        ? "flac"
                        : "mp3")
            : "wav";
        var extension = OpenAiSttService.GetFileExtensionForFormat(sttAudioFormat);
        // Place the extracted audio in a dedicated per-run subfolder. Engines like
        // Purfview Faster-Whisper-XXL write their output (.srt/.ass) and intermediate
        // (.tmp) files next to the input, so keeping the input isolated lets us delete
        // the whole folder afterwards and leave no leftovers in the temp directory (#11837).
        _audioFileName = Path.Combine(GetSttTempFolder(), Guid.NewGuid() + "." + extension);
        _filesToDelete.Add(_audioFileName);
        _audioExtractProcess = GetFfmpegProcess(videoFileName, audioTrackNumber, _audioFileName, sttAudioFormat);
        if (_audioExtractProcess == null)
        {
            return false;
        }

        if (skipChangedAudio)
        {
            var startInfo = _audioExtractProcess.StartInfo;
            startInfo.Arguments = FfmpegHelper.GetSkipChangedAudioArguments(startInfo.FileName) + startInfo.Arguments;
        }

        _audioExtractProcess.ErrorDataReceived += (sender, args) => { _ffmpegLog.AppendLine(args.Data); };

        _audioExtractProcess.StartInfo.RedirectStandardError = true;
#pragma warning disable CA1416
        _audioExtractProcess.Start();
#pragma warning restore CA1416

        _audioExtractProcess.BeginErrorReadLine();
        _abort = false;
        _timerAudioExtract.Start();
        return true;
    }

    // Faster-Whisper-XXL can write a terminal title and a transcript in one event (#17883).
    internal static (string Text, int? Progress) ParseConsoleOutput(string data)
    {
        if (data.AsSpan().IndexOfAny('\x1b', '\a') < 0)
        {
            return (data, null);
        }

        int? progress = null;
        var text = TerminalSequence.Replace(data, match =>
        {
            if (match.Groups["command"].Value is "0" or "2" &&
                TryParseWhisperProgress(match.Groups["value"].Value, out var pct))
            {
                progress = pct;
                // Keep segments on either side of a progress title on separate lines.
                return "\n";
            }

            return string.Empty;
        });

        return (text.Trim('\n'), progress);
    }

    private static bool TryParseWhisperProgress(string text, out int pct)
    {
        return int.TryParse(WhisperProgress.Match(text).Groups[1].Value, out pct) && pct <= 100;
    }

    private void OutputHandler(object sendingProcess, DataReceivedEventArgs outLine)
    {
        if (string.IsNullOrWhiteSpace(outLine.Data))
        {
            return;
        }

        var (data, progress) = ParseConsoleOutput(outLine.Data);
        if (progress is { } titlePercent)
        {
            _endSeconds = _videoInfo.TotalSeconds * titlePercent / 100.0;
            _showProgressPct = titlePercent;
        }

        if (string.IsNullOrWhiteSpace(data))
        {
            return;
        }

        // Check before the language guard below - the dynamic loader fails before the engine
        // prints anything else, and this must be reported even if no language is selected.
        if (_missingSharedLibrary == null)
        {
            _missingSharedLibrary = MissingSharedLibrary.GetName(data);
        }

        if (SelectedLanguage is not WhisperLanguage language)
        {
            return;
        }

        if (data.Contains("not all tensors loaded from model file"))
        {
            _incompleteModel = true;
        }

        if (data.Contains("error: unknown argument: ", StringComparison.OrdinalIgnoreCase))
        {
            _unknownArgument = true;
        }
        else if (data.Contains("error: unrecognized argument: ", StringComparison.OrdinalIgnoreCase))
        {
            _unknownArgument = true;
        }
        else if (data.Contains("error: unrecognized arguments: ", StringComparison.OrdinalIgnoreCase))
        {
            _unknownArgument = true;
        }
        else if (data.Contains("CUDA failed with error out of memory", StringComparison.OrdinalIgnoreCase))
        {
            _cudaOutOfMemory = true;
        }
        else if (data.Contains("CUBLAS_STATUS_NOT_SUPPORTED", StringComparison.OrdinalIgnoreCase))
        {
            // faster-whisper picks float32 when it cannot tell what the GPU supports, and cuBLAS
            // then refuses the matmul with CUBLAS_STATUS_NOT_SUPPORTED - the run dies inside
            // encode() and leaves no output at all, so without this the user just gets an empty
            // result (issue #13902).
            _cudaComputeTypeNotSupported = true;
        }
        else if (IsNoCudaBuildError(data))
        {
            _torchWithoutCuda = true;
        }
        //if (data.Contains("running on: CUDA", StringComparison.OrdinalIgnoreCase))
        //{
        //    _runningOnCuda = true;
        //}

        LogToConsole(data.Trim() + Environment.NewLine);

        foreach (var line in data.SplitToLines())
        {
            if (_timeRegexShort.IsMatch(line))
            {
                // "[mm:ss.mmm --> mm:ss.mmm]  text"
                AddResultTextFromLine(line, startIndex: 1, timeLength: 10, endIndex: 14, textIndex: 25, language.Code);
            }
            else if (_timeRegexLong.IsMatch(line))
            {
                // "[hh:mm:ss.mmm --> hh:mm:ss.mmm]  text"
                AddResultTextFromLine(line, startIndex: 1, timeLength: 12, endIndex: 18, textIndex: 31, language.Code);
            }
            else if (TryParseWhisperXTranscriptEndSeconds(line, out var whisperXEndSeconds))
            {
                // WhisperX streams no percentage unless --print_progress is set, and even then it
                // restarts at 0% for the alignment pass, so the chunk end time is the usable live
                // signal: it drives the progress bar and the time estimate the same way the
                // "[mm:ss.mmm --> mm:ss.mmm]" segment lines of the other engines do. The chunks
                // are not added to the result list - the SRT WhisperX writes has the aligned,
                // sentence-split segments, and these ~30 s VAD chunks would only get in the way
                // of that.
                if (_showProgressPct < 0 && whisperXEndSeconds > _endSeconds)
                {
                    _endSeconds = whisperXEndSeconds;
                }
            }
            else if (TryParseWhisperCppProgress(line, out var whisperCppPct))
            {
                _endSeconds = _videoInfo.TotalSeconds * whisperCppPct / 100.0;
                _showProgressPct = whisperCppPct;
            }
            else if (line.StartsWith("crispasr: progress =", StringComparison.OrdinalIgnoreCase))
            {
                // crispasr --print-progress: "crispasr: progress =  14% (1/7 slices)" - streamed
                // per 30 s slice for every ASR backend, while the transcript segments only print
                // after the whole file is processed, so this is the only live progress source.
                var arr = line.Split('=');
                if (arr.Length == 2)
                {
                    var pctString = arr[1].TrimStart();
                    var pctEnd = pctString.IndexOf('%');
                    if (pctEnd > 0 && double.TryParse(pctString[..pctEnd], NumberStyles.AllowDecimalPoint,
                            CultureInfo.InvariantCulture, out var pct))
                    {
                        _endSeconds = _videoInfo.TotalSeconds * pct / 100.0;
                        _showProgressPct = pct;
                    }
                }
            }
            else if (TryParseWhisperProgress(line, out var percent))
            {
                _endSeconds = _videoInfo.TotalSeconds * percent / 100.0;
                _showProgressPct = percent;
            }
        }
    }

    /// <summary>
    /// Parses one "[start --> end]  text" transcript line from engine output into
    /// the running result list, and drives the progress estimate off the segment
    /// end time when no explicit percentage is being streamed.
    /// </summary>
    private void AddResultTextFromLine(string line, int startIndex, int timeLength, int endIndex, int textIndex, string languageCode)
    {
        var rt = new ResultText
        {
            Start = GetSeconds(line.Substring(startIndex, timeLength)),
            End = GetSeconds(line.Substring(endIndex, timeLength)),
            Text = Utilities.AutoBreakLine(line.Remove(0, textIndex).Trim(), languageCode),
        };

        if (_showProgressPct < 0)
        {
            _endSeconds = (double)rt.End;
        }

        _resultList.Add(rt);
    }

    /// <summary>
    /// Reads the percentage from a whisper.cpp "--print-progress" line. Older builds print
    /// "whisper_full: progress = 25%", current whisper-cli prints
    /// "whisper_print_progress_callback: progress =  25%" (#15836).
    /// </summary>
    internal static bool TryParseWhisperCppProgress(string line, out double pct)
    {
        pct = 0;
        var match = WhisperCppProgressRegex.Match(line);
        return match.Success &&
               double.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out pct);
    }

    /// <summary>
    /// Reads the chunk end time from a WhisperX "Transcript: [start --> end]  text" line.
    /// </summary>
    internal static bool TryParseWhisperXTranscriptEndSeconds(string line, out double endSeconds)
    {
        endSeconds = 0;
        var match = WhisperXTranscriptRegex.Match(line);
        return match.Success &&
               double.TryParse(match.Groups[2].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out endSeconds);
    }

    private void LogToConsole(string s, bool skipOutputText = false)
    {
        if (!skipOutputText)
        {
            _outputText.Enqueue(s);
        }

        ConsoleLog += s.Trim() + "\n";

        // Tail behavior: keep the console scrolled to the latest line so the user
        // doesn't have to camp on PageDown. CaretIndex / TextBox.ScrollToLine
        // proved unreliable here — BringCaretToView short-circuits while the
        // TextBox is unfocused, and ScrollToLine silently no-ops when the inner
        // TextPresenter isn't templated yet. Drive the inner ScrollViewer
        // directly. Post at Background priority so the Render-priority layout
        // pass has updated Extent for the freshly-appended line first.
        //
        // Scroll BOTH the batch and single-mode TextBoxes — only one is visible
        // at any time, and which one depends on IsBatchMode. Scrolling the hidden
        // one is a harmless no-op; scrolling only the wrong one (the bug before
        // this) left the visible log frozen at the top.
        Dispatcher.UIThread.Post(() =>
        {
            ScrollTextBoxToEnd(TextBoxConsoleLogBatch);
            ScrollTextBoxToEnd(TextBoxConsoleLogSingle);
        }, DispatcherPriority.Background);
    }

    private static void ScrollTextBoxToEnd(TextBox? textBox)
    {
        var scrollViewer = textBox?.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        scrollViewer?.ScrollToEnd();
    }

    private static decimal GetSeconds(string timeCode)
    {
        return (decimal)(TimeCode.ParseToMilliseconds(timeCode) / 1000.0);
    }

    /// <summary>
    /// The "-map" argument for extracting <paramref name="inputFileName"/>'s audio, or an empty
    /// string to leave the choice to ffmpeg's automatic stream selection.
    /// </summary>
    /// <remarks>
    /// A stream index only addresses a stream in the file it was read from, so it is applied to
    /// that file alone: batch mode reuses this view model for other videos, and "transcribe
    /// selected lines" feeds it already-demuxed "se_audioclip_*.wav" clips.
    ///
    /// The trailing "?" (#13621, same fix as in WaveFileExtractor for #10835) only covers stream N
    /// being *missing* - it does nothing when N exists but is the wrong kind. A file whose audio is
    /// stream 0 and video stream 1 (ffmpeg lists streams in container order, and plenty of muxers
    /// put audio first) got "-map 0:1" pointing at its video, which -vn then dropped: "Output file
    /// does not contain any stream", ffmpeg exit -22, and the run aborted with "Generated audio
    /// file not found" (#13781).
    ///
    /// Do not "fix" the no-map fallback to "-map 0:a:0?" (tried in #13787, reverted): ffmpeg's
    /// automatic selection prefers the stream with the default disposition (verified on the
    /// bundled ffmpeg 7.1.1 - a default-flagged stereo track beats a non-flagged 5.1), and that
    /// is the wanted behavior. It is the same track a fresh mpv plays and the main window follows
    /// on open (#13233 - the first track can be commentary or audio description), while the first
    /// track in container order is only mpv's last-resort fallback.
    /// </remarks>
    internal static string BuildAudioMapParameter(string inputFileName, int audioTrackNumber, string? audioTrackVideoFileName)
    {
        if (audioTrackNumber < 0 ||
            string.IsNullOrEmpty(audioTrackVideoFileName) ||
            !string.Equals(inputFileName, audioTrackVideoFileName, StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        return $"-map 0:{audioTrackNumber}?";
    }

    /// <summary>
    /// The 1-based audio track from Purfview XXL's "--ff_track N" ("--ff_track=N") in the extra
    /// parameters, or null when it is not set. XXL counts audio tracks only, from 1.
    /// </summary>
    internal static int? GetPurfviewFfTrack(string? parameters)
    {
        if (string.IsNullOrWhiteSpace(parameters))
        {
            return null;
        }

        var match = Regex.Match(parameters, @"(^|\s)--ff_track(\s+|=)(\d+)(?=\s|$)", RegexOptions.IgnoreCase);
        if (!match.Success || !int.TryParse(match.Groups[3].Value, out var track) || track < 1)
        {
            return null;
        }

        return track;
    }

    /// <summary>
    /// The ffmpeg "-map" for XXL's 1-based "--ff_track N": the N-th audio stream, whatever its
    /// stream index in the container.
    /// </summary>
    internal static string BuildFfTrackMapParameter(int ffTrack)
    {
        return $"-map 0:a:{ffTrack - 1}?";
    }

    /// <summary>
    /// Removes "--ff_track N" ("--ff_track=N") from the parameters.
    /// </summary>
    internal static string RemoveFfTrackParameter(string parameters)
    {
        if (string.IsNullOrEmpty(parameters))
        {
            return parameters;
        }

        var result = Regex.Replace(parameters, @"(^|\s)--ff_track(\s+|=)\S+", " ", RegexOptions.IgnoreCase);
        return Regex.Replace(result, @"\s{2,}", " ").Trim();
    }

    private Process? GetFfmpegProcess(string videoFileName, int audioTrackNumber, string outAudioFile, string audioFormat = "wav")
    {
        if (!File.Exists(Se.Settings.General.FfmpegPath) && Configuration.IsRunningOnWindows)
        {
            return null;
        }

        var audioParameter = BuildAudioMapParameter(videoFileName, audioTrackNumber, _audioTrackVideoFileName);
        if (GetEffectiveSelectedEngine() is WhisperEnginePurfviewFasterWhisperXxl xxlEngine &&
            GetPurfviewFfTrack(xxlEngine.CommandLineParameter) is { } ffTrack)
        {
            // The user's own "--ff_track N" picks the track for the extracted WAV - XXL itself only
            // ever sees that single-track WAV, where the argument would fail (#13786 follow-up).
            audioParameter = BuildFfTrackMapParameter(ffTrack);
        }

        var fFmpegAudioTranscodeSettings = GetFfmpegTranscodeFormatString(audioFormat, _useCenterChannelOnly);

        //-i indicates the input
        //-vn means no video output
        //-ar 16000 indicates the sampling frequency.
        //-b:a indicates the bit rate (only used for the compressed formats)
        //-ac 1 means 1 channel (mono)
        // "-map 0:a:0" is the first audio stream, "-map 0:a:1" is the second audio stream

        var exeFilePath = Se.Settings.General.FfmpegPath;
        if (!File.Exists(exeFilePath))
        {
            exeFilePath = "ffmpeg";
        }

        var parameters = string.Format(fFmpegAudioTranscodeSettings, videoFileName, outAudioFile, audioParameter);
        return new Process
        {
            StartInfo = new ProcessStartInfo(exeFilePath, parameters)
            {
                WindowStyle = ProcessWindowStyle.Hidden,
                CreateNoWindow = true,
                UseShellExecute = false,
            }
        };
    }

    /// <summary>
    /// ffmpeg argument template for transcoding the source audio. WAV stays
    /// lossless 16 kHz mono PCM, unmodified apart from the downmix; the compressed
    /// formats target ~32 kbit/s mono at 16 kHz, which is plenty for speech
    /// recognition and keeps a 2-hour video well under OpenAI's 25 MB upload
    /// limit. Opus is shipped inside a webm container because OpenAI accepts
    /// webm but rejects bare ".opus" uploads.
    /// </summary>
    private static string GetFfmpegTranscodeFormatString(string audioFormat, bool useCenterChannelOnly)
    {
        var normalized = string.IsNullOrWhiteSpace(audioFormat) ? "wav" : audioFormat.Trim().ToLowerInvariant();

        // No "volume=1.75" here, unlike the waveform extraction in WaveFileExtractor where the boost
        // only makes the drawing easier to read. +4.9 dB into 16-bit PCM hard-clips every peak of an
        // already-mastered source - measured at ~5% of all samples pinned to full scale for speech
        // peaking at -0.5 dBFS - and that distortion costs recognition accuracy (#13738). The gain
        // buys nothing in return: whisper's log-mel front end clamps to "max - 8 dB" and rescales,
        // so a uniform gain is normalized away before the model ever sees it.
        // "aresample=async=1:first_pts=0" keeps gaps in the audio timestamps as silence. Without it
        // ffmpeg writes the decoded samples back to back, and every time code after a gap came back
        // early - 0.7 s for the screen recording in issue #15385.
        var channelArgs = useCenterChannelOnly
            ? "-af \"pan=mono|c0=FC,aresample=async=1:first_pts=0\""
            : "-af aresample=async=1:first_pts=0 -ac 1";

        return normalized switch
        {
            "mp3" => "-i \"{0}\" -vn -ar 16000 " + channelArgs + " -c:a libmp3lame -b:a 32k -f mp3 {2} \"{1}\"",
            // Lossless, and about 40% smaller than the equivalent wav. For engines that
            // upload to their own storage rather than through a request body there is no
            // upload cap to design around, so there is nothing to buy by compressing.
            // "-sample_fmt s16" is not optional: without it ffmpeg encodes 24-bit flac from
            // an AAC source, which is 78% larger than the 16-bit file and larger than the
            // raw PCM it replaces (measured on ffmpeg 8.1 and 9.0.1).
            "flac" => "-i \"{0}\" -vn -ar 16000 " + channelArgs + " -c:a flac -sample_fmt s16 -compression_level 8 -f flac {2} \"{1}\"",
            "m4a" => "-i \"{0}\" -vn -ar 16000 " + channelArgs + " -c:a aac -b:a 32k -f ipod {2} \"{1}\"",
            "webm" => "-i \"{0}\" -vn -ar 16000 " + channelArgs + " -c:a libopus -b:a 28k -f webm {2} \"{1}\"",
            // pcm_s16le is already ffmpeg's default for wav, but spell it out: SE's own peak reader
            // (WavePeakGenerator2, shared with MakeWavePeaks) only handles integer PCM, so the sample
            // format must not drift. "-ab" is dropped - it is a no-op for an uncompressed encoder.
            _ => "-i \"{0}\" -vn -ar 16000 " + channelArgs + " -c:a pcm_s16le -f wav {2} \"{1}\"",
        };
    }

    internal void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            // Route through Cancel so Escape during a run aborts the run (like the
            // Cancel button) instead of closing the window over a live engine process.
            Cancel();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/speech-to-text");
        }
    }

    private void RefreshDownloadStatus(WhisperModel? result)
    {
        var engine = GetEffectiveSelectedEngine();

        if (SelectedModel is not SpeechToTextModelDisplay oldModel)
        {
            return;
        }

        Models.Clear();
        foreach (var model in engine.Models)
        {
            Models.Add(new SpeechToTextModelDisplay
            {
                Model = model,
                Engine = engine,
            });
        }

        if (result != null)
        {
            SelectedModel = Models.FirstOrDefault(m => m.Model.Name == result.Name);
        }
        else
        {
            SelectedModel = Models.FirstOrDefault(m => m.Model.Name == oldModel.Model.Name);
        }
    }

    internal void OnEngineChanged(object? sender, SelectionChangedEventArgs e)
    {
        EngineChanged();
    }

    private void EngineChanged()
    {
        var engine = GetEffectiveSelectedEngine();
        UpdateBackendSelectionUi();

        Languages.Clear();
        foreach (var l in GetEngineLanguages(engine))
        {
            Languages.Add(l);
        }

        // Keep the user's current in-session choice when switching engine/backend - jumping
        // back to the last *saved* language on every settings change forced the user to
        // re-pick the language each time (#11744). The saved code is only the fallback when
        // the new engine does not offer the current language.
        WhisperLanguage? language = null;
        if (SelectedLanguage is { } prev)
        {
            language = Languages.FirstOrDefault(p => p.Code == prev.Code)
                       ?? Languages.FirstOrDefault(p => string.Equals(p.Name, prev.Name, StringComparison.OrdinalIgnoreCase));
        }

        var savedCode = Se.Settings.Tools.AudioToText.WhisperLanguageCode;
        if (language == null && !string.IsNullOrEmpty(savedCode))
        {
            language = Languages.FirstOrDefault(p => p.Code == savedCode);
        }

        SelectedLanguage = language ?? PickDefaultLanguage(Languages);

        Models.Clear();
        foreach (var model in engine.Models)
        {
            Models.Add(new SpeechToTextModelDisplay
            {
                Model = model,
                Engine = engine,
            });
        }

        if (Models.Count > 0)
        {
            var model = Models.FirstOrDefault(p => p.Model.Name == Se.Settings.Tools.AudioToText.WhisperModel);
            if (model != null)
            {
                SelectedModel = model;
            }
            else
            {
                SelectedModel = Models.FirstOrDefault();
            }
        }

        var isPurfview = engine.Name == WhisperEnginePurfviewFasterWhisperXxl.StaticName;

        var isOnlineSttEngine = engine is IOnlineSttEngine;

        IsModelSelectionVisible = !isOnlineSttEngine;
        if (!IsModelSelectionVisible)
        {
            SelectedModel = null;
        }

        IsModelDownloadVisible = IsModelSelectionVisible;

        IsLanguageSelectionVisible = !isOnlineSttEngine;
        if (!IsLanguageSelectionVisible)
        {
            SelectedLanguage = null;
        }

        IsOpenAiCompatibleSttVisible = engine is OpenAiCompatibleSttEngine;
        IsOpenRouterSttVisible = engine is OpenRouterSttEngine;
        IsDashScopeSttVisible = engine is DashScopeQwen3SttEngine;
        IsGoogleCloudSttVisible = engine is GoogleCloudSttEngine;
        IsAzureSttVisible = engine is AzureSttEngine;
        IsAdvancedSettingsVisible = !isOnlineSttEngine;

        UpdateTranslateVisibility();

        Parameters = engine.CommandLineParameter;

        UpdateEngineStatusUi(engine);

        SaveSettings();

        if (engine is ICrispAsrEngine && !_crispAsrUpdatePromptShown)
        {
            Dispatcher.UIThread.Post(async () => await CheckCrispAsrForUpdateAsync());
        }
        else if (engine is WhisperEngineCpp or WhisperEngineCppCuBlas or WhisperEngineCppVulkan
                 && !_whisperCppUpdatePromptShown)
        {
            Dispatcher.UIThread.Post(async () => await CheckWhisperCppForUpdateAsync());
        }
        else if (engine is Qwen3AsrCppEngine && !_qwen3AsrCppUpdatePromptShown)
        {
            Dispatcher.UIThread.Post(async () => await CheckQwen3AsrCppForUpdateAsync());
        }
        else if (engine is WhisperEngineWhisperX && !_whisperXUpdatePromptShown)
        {
            Dispatcher.UIThread.Post(async () => await CheckWhisperXForUpdateAsync());
        }
    }

    private void UpdateEngineStatusUi(ISpeechToTextEngine engine)
    {
        var canDownload = engine.CanBeDownloaded();
        var isInstalled = engine.IsEngineInstalled();

        // Settings gear is for downloadable engines that already have a binary on disk.
        // It opens a dialog with the installed backend, status and Re-download — which is
        // also the answer to issue #11022 (switch backend after the initial install).
        IsEngineSettingsButtonVisible = canDownload && isInstalled && IsSettingsCapable(engine);

        if (!canDownload || isInstalled)
        {
            EngineDownloadHint = string.Empty;
            IsEngineDownloadButtonVisible = false;
            return;
        }

        var size = engine.DownloadSizeText;
        EngineDownloadHint = string.IsNullOrEmpty(size)
            ? string.Format(Se.Language.General.DownloadX, engine.Name)
            : string.Format(Se.Language.General.DownloadX, engine.Name) + $" ({size})";
        IsEngineDownloadButtonVisible = true;
    }

    // Show the gear for any engine that is locally downloadable (i.e. produces a binary on disk
    // we can describe, re-download or open the folder for). Whisper.cpp variants and CrispASR
    // additionally have hash tracking so their Status row is meaningful; CTranslate2 / ConstMe /
    // Purfview have no DownloadHashManager entry yet and will show "Unknown" until hashes land.
    private static bool IsSettingsCapable(ISpeechToTextEngine engine)
        => engine is WhisperEngineCpp
                   or WhisperEngineCppCuBlas
                   or WhisperEngineCppVulkan
                   or WhisperEngineCTranslate2
                   or WhisperEngineConstMe
                   or WhisperEnginePurfviewFasterWhisperXxl
                   or WhisperEngineWhisperX
                   or Qwen3AsrCppEngine
                   or ICrispAsrEngine;

    [RelayCommand]
    private async Task DownloadSelectedEngine()
    {
        // Reuses the same prompt flow as the context-menu "Re-download" entry, so
        // CrispASR variant selection and Vulkan-SDK warnings stay in one place.
        // The status indicator next to the combo refreshes from VM properties below; the
        // per-item ✓/⬇ markers in the dropdown reflect what was on disk when the window
        // opened — that's acceptable since the typical path is download → transcribe and
        // the user doesn't revisit the dropdown mid-session.
        await ReDownloadWhisperEngine();
        UpdateEngineStatusUi(GetEffectiveSelectedEngine());
    }

    [RelayCommand]
    private async Task ShowEngineSettings()
    {
        if (Window == null)
        {
            return;
        }

        var engine = GetEffectiveSelectedEngine();
        if (!IsSettingsCapable(engine) || !engine.IsEngineInstalled())
        {
            return;
        }

        await _windowService.ShowDialogAsync<SpeechToTextEngineSettingsWindow, SpeechToTextEngineSettingsViewModel>(
            Window,
            vm => vm.Initialize(engine, async () => await ReDownloadWhisperEngine()));

        UpdateEngineStatusUi(GetEffectiveSelectedEngine());
    }

    private async Task CheckCrispAsrForUpdateAsync()
    {
        if (_crispAsrUpdatePromptShown || Window == null || _windowClosing)
        {
            return;
        }

        var engine = GetEffectiveSelectedEngine();
        if (engine is not ICrispAsrEngine || !engine.IsEngineInstalled())
        {
            return;
        }

        var folder = engine.GetAndCreateWhisperFolder();
        var lookup = TryReadSidecarHash(folder) ?? TryHashInstalledExecutable(engine, folder);
        if (lookup is not var (key, hash))
        {
            return;
        }

        if (DownloadHashManager.GetStatus(key, hash) != DownloadHashManager.UpdateStatus.UpdateAvailable)
        {
            return;
        }

        _crispAsrUpdatePromptShown = true;

        var answer = await MessageBox.Show(
            Window!,
            string.Format(Se.Language.Video.AudioToText.UpdateXTitle, engine.Name),
            string.Format(Se.Language.Video.AudioToText.UpdateXMessage, engine.Name, Environment.NewLine),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        await DownloadCrispAsrUpdateAsync(engine, key);
    }

    /// <summary>Re-downloads CrispASR, keeping the installed variant (CUDA, Vulkan, ...) when known.</summary>
    private async Task<bool> DownloadCrispAsrUpdateAsync(ISpeechToTextEngine engine, string? hashKey)
    {
        var crispVariant = (hashKey == null ? null : DownloadHashManager.GetCrispAsrVariant(hashKey))
                           ?? (OperatingSystem.IsWindows() ? "vulkan" : string.Empty);

        var vm = await _windowService.ShowDialogAsync<DownloadSpeechToTextEngineWindow, DownloadSpeechToTextEngineViewModel>(
            Window!, viewModel =>
            {
                viewModel.Engine = engine;
                viewModel.CrispAsrWindowsVariant = crispVariant;
                viewModel.StartDownload();
            });

        RefreshEngineCombo?.Invoke();
        return vm.OkPressed;
    }

    /// <summary>
    /// Some backends/models need a newer CrispASR than the user may have installed: Index-Echo only
    /// exists in v0.8.41+ (an older binary rejects the backend after a 2.7 GB model download), and
    /// Haas-ja needs v0.8.50+ (an older binary loads it and crashes with an access violation, #16900).
    /// Offers the update before running.
    /// </summary>
    private async Task<bool> EnsureCrispAsrVersionForModelAsync(ISpeechToTextEngine engine, WhisperModel model)
    {
        if (engine is not ICrispAsrEngine crispAsrEngine ||
            crispAsrEngine.GetMinimumCrispAsrVersion(model) is not { } minimumVersion)
        {
            return true;
        }

        var installedVersion = CrispAsrVersion.TryGet(engine.GetExecutable());
        if (CrispAsrVersion.IsAtLeast(installedVersion, minimumVersion))
        {
            return true;
        }

        var answer = await MessageBox.Show(
            Window!,
            string.Format(Se.Language.Video.AudioToText.UpdateXTitle, engine.Name),
            string.Format(Se.Language.Video.AudioToText.XNeedsNewerCrispAsr, engine.Name, minimumVersion, installedVersion),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return false;
        }

        var folder = engine.GetAndCreateWhisperFolder();
        var lookup = TryReadSidecarHash(folder) ?? TryHashInstalledExecutable(engine, folder);
        if (!await DownloadCrispAsrUpdateAsync(engine, lookup?.key))
        {
            return false;
        }

        return CrispAsrVersion.IsAtLeast(CrispAsrVersion.TryGet(engine.GetExecutable()), minimumVersion);
    }

    private async Task CheckQwen3AsrCppForUpdateAsync()
    {
        if (_qwen3AsrCppUpdatePromptShown || Window == null || _windowClosing)
        {
            return;
        }

        var engine = GetEffectiveSelectedEngine();
        if (engine is not Qwen3AsrCppEngine || !engine.IsEngineInstalled())
        {
            return;
        }

        // Sidecar (written since the fix for #11375 landed) or, for every older install,
        // the hash of the unpacked qwen3-asr-cli - that is what recognizes the builds with
        // the broken JSON output that never got replaced.
        var folder = engine.GetAndCreateWhisperFolder();
        var useVulkan = DownloadHashManager.IsQwen3AsrCppVulkanInstall(folder);
        (string key, string hash)? lookup = TryReadSidecarHash(folder);
        if (lookup == null)
        {
            var key = DownloadHashManager.ResolveQwen3AsrCppExecutableKey(useVulkan);
            var hash = key == null ? null : await Sha256Util.ComputeSha256Async(engine.GetExecutable());
            lookup = key == null || hash == null ? null : (key, hash);
        }

        if (lookup is not var (lookupKey, lookupHash))
        {
            return;
        }

        if (DownloadHashManager.GetStatus(lookupKey, lookupHash) != DownloadHashManager.UpdateStatus.UpdateAvailable)
        {
            return;
        }

        _qwen3AsrCppUpdatePromptShown = true;

        var answer = await MessageBox.Show(
            Window!,
            string.Format(Se.Language.Video.AudioToText.UpdateXTitle, engine.Name),
            string.Format(Se.Language.Video.AudioToText.UpdateXMessage, engine.Name, Environment.NewLine),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        await _windowService.ShowDialogAsync<DownloadSpeechToTextEngineWindow, DownloadSpeechToTextEngineViewModel>(
            Window!, viewModel =>
            {
                viewModel.Engine = engine;
                viewModel.Qwen3AsrUseVulkan = useVulkan;
                viewModel.StartDownload();
            });

        RefreshEngineCombo?.Invoke();
    }

    private async Task CheckWhisperCppForUpdateAsync()
    {
        if (_whisperCppUpdatePromptShown || Window == null || _windowClosing)
        {
            return;
        }

        var engine = GetEffectiveSelectedEngine();
        if (engine is not (WhisperEngineCpp or WhisperEngineCppCuBlas or WhisperEngineCppVulkan)
            || !engine.IsEngineInstalled())
        {
            return;
        }

        var folder = engine.GetAndCreateWhisperFolder();
        var lookup = TryReadSidecarHash(folder) ?? TryHashWhisperCppExecutable(engine);
        if (lookup is not var (key, hash))
        {
            return;
        }

        if (DownloadHashManager.GetStatus(key, hash) != DownloadHashManager.UpdateStatus.UpdateAvailable)
        {
            return;
        }

        _whisperCppUpdatePromptShown = true;

        var answer = await MessageBox.Show(
            Window!,
            string.Format(Se.Language.Video.AudioToText.UpdateXTitle, engine.Name),
            string.Format(Se.Language.Video.AudioToText.UpdateXMessage, engine.Name, Environment.NewLine),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        await _windowService.ShowDialogAsync<DownloadSpeechToTextEngineWindow, DownloadSpeechToTextEngineViewModel>(
            Window!, viewModel =>
            {
                viewModel.Engine = engine;
                viewModel.StartDownload();
            });

        RefreshEngineCombo?.Invoke();
    }

    private async Task CheckWhisperXForUpdateAsync()
    {
        if (_whisperXUpdatePromptShown || Window == null || _windowClosing)
        {
            return;
        }

        var engine = GetEffectiveSelectedEngine();
        if (engine is not WhisperEngineWhisperX || !engine.IsEngineInstalled())
        {
            return;
        }

        // Sidecar only: every released build that could install WhisperX also wrote one, so
        // there is no older install to recognize by hashing the executable.
        if (TryReadSidecarHash(engine.GetAndCreateWhisperFolder()) is not var (key, hash))
        {
            return;
        }

        if (DownloadHashManager.GetStatus(key, hash) != DownloadHashManager.UpdateStatus.UpdateAvailable)
        {
            return;
        }

        _whisperXUpdatePromptShown = true;

        var answer = await MessageBox.Show(
            Window!,
            string.Format(Se.Language.Video.AudioToText.UpdateXTitle, engine.Name),
            string.Format(Se.Language.Video.AudioToText.UpdateXMessage, engine.Name, Environment.NewLine),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        await _windowService.ShowDialogAsync<DownloadSpeechToTextEngineWindow, DownloadSpeechToTextEngineViewModel>(
            Window!, viewModel =>
            {
                viewModel.Engine = engine;
                viewModel.StartDownload();
            });

        RefreshEngineCombo?.Invoke();
    }

    private static (string key, string hash)? TryHashWhisperCppExecutable(ISpeechToTextEngine engine)
    {
        try
        {
            var key = DownloadHashManager.ResolveWhisperCppExecutableKey(engine.Choice);
            if (key == null)
            {
                return null;
            }

            var exePath = engine.GetExecutable();
            var hash = Sha256Util.ComputeSha256(exePath);
            return hash == null ? null : (key, hash);
        }
        catch
        {
            return null;
        }
    }

    private static (string key, string hash)? TryReadSidecarHash(string folder)
    {
        var sidecar = Path.Combine(folder, ".installed.sha256");
        if (!File.Exists(sidecar))
        {
            return null;
        }

        try
        {
            var lines = File.ReadAllLines(sidecar);
            if (lines.Length < 2)
            {
                return null;
            }

            var key = lines[0].Trim();
            var hash = lines[1].Trim();
            if (key.Length == 0 || hash.Length == 0)
            {
                return null;
            }

            return (key, hash);
        }
        catch
        {
            return null;
        }
    }

    private static (string key, string hash)? TryHashInstalledExecutable(ISpeechToTextEngine engine, string folder)
    {
        try
        {
            string? variant = null;
            if (OperatingSystem.IsWindows())
            {
                variant = DownloadHashManager.DetectCrispAsrWindowsVariant(folder);
            }
            else if (OperatingSystem.IsLinux()
                     && RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
            {
                variant = DownloadHashManager.DetectCrispAsrLinuxVariant(folder);
            }
            var key = DownloadHashManager.ResolveCrispAsrExecutableKey(variant);
            if (key == null)
            {
                return null;
            }

            var exePath = engine.GetExecutable();
            var hash = Sha256Util.ComputeSha256(exePath);
            return hash == null ? null : (key, hash);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Selects the engine behind <paramref name="choice"/>, including the ones that live as a
    /// backend inside the Whisper.cpp or CrispASR engine entries. No-op for an unknown or empty
    /// choice, leaving the last-used engine selected.
    /// </summary>
    private void TrySelectEngineChoice(string? choice)
    {
        if (string.IsNullOrEmpty(choice) || GetEffectiveSelectedEngine().Choice == choice)
        {
            return;
        }

        var whisperCppEngine = Engines.OfType<WhisperCppEngine>().FirstOrDefault();
        var crispAsrEngine = Engines.OfType<CrispAsrEngine>().FirstOrDefault();
        if (whisperCppEngine != null && whisperCppEngine.TrySelectBackendChoice(choice))
        {
            SelectedEngine = whisperCppEngine;
        }
        else if (crispAsrEngine != null && crispAsrEngine.TrySelectBackendChoice(choice))
        {
            SelectedEngine = crispAsrEngine;
        }
        else
        {
            var engine = Engines.FirstOrDefault(p => p.Choice == choice);
            if (engine == null)
            {
                return;
            }

            SelectedEngine = engine;
        }

        Parameters = GetEffectiveSelectedEngine().CommandLineParameter;
        EngineChanged();
    }

    private static WhisperLanguage? PickDefaultLanguage(IEnumerable<WhisperLanguage> languages)
    {
        var list = languages as IList<WhisperLanguage> ?? languages.ToList();
        return list.FirstOrDefault(p => string.Equals(p.Name, "English", StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(p => p.Code == "en" || p.Code == "eng_Latn")
            ?? list.FirstOrDefault();
    }

    /// <param name="preferredEngineChoice">
    /// A <see cref="WhisperChoice"/> to start on instead of the last-used engine, for callers that
    /// need a specific one - "find the voices in the video" needs an engine that tells speakers
    /// apart. The user can still switch it in the window; nothing is forced beyond the first view.
    /// </param>
    /// <param name="detectSpeakers">
    /// Starts with "Detect speakers" on, so a Crisp ASR backend the user switches to still labels
    /// the speakers. Only for this window: the user's own default is left as it was.
    /// </param>
    internal void Initialize(string? videoFileName, int audioTrackNumber, string? preferredEngineChoice = null, bool detectSpeakers = false)
    {
        _videoFileName = videoFileName;
        _audioTrackNumber = audioTrackNumber;
        _audioTrackVideoFileName = videoFileName;
        TrySelectEngineChoice(preferredEngineChoice);
        if (detectSpeakers)
        {
            DoDetectSpeakers = true;
            _keepDetectSpeakersSetting = true;
        }

        if (string.IsNullOrEmpty(_videoFileName) || !File.Exists(_videoFileName))
        {
            IsBatchModeVisible = false;
            IsSingleModeVisible = false;
            IsBatchMode = true;
        }
        else
        {
            IsBatchModeVisible = true;
            IsSingleModeVisible = false;
            IsBatchMode = false;
        }
    }

    internal void InitializeBatch(List<AudioClip> audioClips, int audioTrackNumber, bool autoStart, string? language)
    {
        _audioTrackNumber = audioTrackNumber;

        // The clips are already-demuxed single-stream wavs, so the video's stream index does not
        // address anything in them - leave the owning file unset and let ffmpeg pick the audio.
        _audioTrackVideoFileName = null;
        IsBatchMode = true;
        _audioClips = audioClips;
        _audioClipsAutoStart = autoStart;
        ResultAudioClips = audioClips.Select(ac => new AudioClip(ac)).ToList();

        // The remembered last-used language wins (SE4 behavior, #11744): the language
        // auto-detected from the selected lines' existing text is only used before any
        // transcription has been run - it must not override the user's choice on every run.
        var savedCode = Se.Settings.Tools.AudioToText.WhisperLanguageCode;
        var hasRememberedLanguage = !string.IsNullOrEmpty(savedCode) && Languages.Any(p => p.Code == savedCode);
        if (language != null && !hasRememberedLanguage)
        {
            var match = Languages.FirstOrDefault(p => p.Code == language)
                        ?? Languages.FirstOrDefault(p => string.Equals(p.Name, language, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                SelectedLanguage = match;
            }
        }
    }

    internal void OnWindowLoaded()
    {
        UiUtil.RestoreWindowPosition(Window);

        if (_audioClips != null)
        {
            Dispatcher.UIThread.Post(async () =>
            {
                await AddFiles(_audioClips.Select(ac => ac.AudioFileName).ToArray());
                if (_audioClipsAutoStart)
                {
                    await Transcribe();
                }
            });
        }
    }

    internal void OnWindowClosing(WindowClosingEventArgs e)
    {
        _timerWhisper.StopAndDispose(OnTimerWhisperOnElapsed);
        _timerAudioExtract.StopAndDispose(OnTimerAudioExtractOnElapsed);

        // The speech isolation runs on its own task, not on one of the timers: _abort is what
        // makes it kill its process and stop before it would start the engine on a closed window.
        _windowClosing = true;
        _abort = true;

        // With the timers gone nothing will ever reap a still-running engine or
        // ffmpeg process - kill them so closing the window mid-run doesn't leave
        // an orphan burning CPU in the background.
        KillRunningProcesses();
        _openAiCts?.Cancel();
        _sleepInhibitor.Dispose();

        UiUtil.SaveWindowPosition(Window);
        Task.Run(() => { DeleteTempFiles(); });
    }

    private void KillRunningProcesses()
    {
        try
        {
            if (!_whisperProcess.HasExited)
            {
#pragma warning disable CA1416
                _whisperProcess.Kill(true);
#pragma warning restore CA1416
            }
        }
        catch
        {
            // never started, already exited/disposed - nothing to reap
        }

        try
        {
            if (_audioExtractProcess is { HasExited: false })
            {
#pragma warning disable CA1416
                _audioExtractProcess.Kill(true);
#pragma warning restore CA1416
            }
        }
        catch
        {
            // never started, already exited/disposed - nothing to reap
        }
    }

    internal void WindowContextMenuOpening(object? sender, EventArgs e)
    {
        var engine = GetEffectiveSelectedEngine();
        if (!engine.CanBeDownloaded())
        {
            IsReDownloadVisible = false;
            return;
        }

        IsReDownloadVisible = true;
        var displayName = engine is ICrispAsrEngine ? CrispAsrEngine.StaticName : engine.Name;
        if (engine.IsEngineInstalled())
        {
            ReDownloadText = string.Format(Se.Language.General.ReDownloadX, displayName);
        }
        else
        {
            ReDownloadText = string.Format(Se.Language.General.DownloadX, displayName);
        }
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

    internal void FileGridOnDrop(object? sender, DragEventArgs e)
    {
        if (!e.DataTransfer.Contains(DataFormat.File))
        {
            return;
        }

        var files = e.DataTransfer.TryGetFiles();
        if (files != null)
        {
            Dispatcher.UIThread.Post(async () =>
            {
                await AddFiles(files.Select(p => p.Path.LocalPath).ToArray());
            });
        }
    }
}