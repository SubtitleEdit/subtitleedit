using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.GetAudioClips;
using Nikse.SubtitleEdit.Features.Shared.PromptFileSaved;
using Nikse.SubtitleEdit.Features.Shared.PromptTextBox;
using Nikse.SubtitleEdit.Features.Tools.MergeContinuationLines;
using Nikse.SubtitleEdit.Features.Video.BackgroundMusic;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.ActorVoices;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.AdvancedTtsSettings;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.CloneReferenceCleaning;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.DownloadTts;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.EncodingSettings;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.DetectSpeakers;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.SkipNoiseLines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.ReviewSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.VoiceCloneConsent;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Voices;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.VoiceSettings;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.VoiceManager;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;
using ReviewSpeechViewModel = Nikse.SubtitleEdit.Features.Video.TextToSpeech.ReviewSpeech.ReviewSpeechViewModel;
using Timer = System.Timers.Timer;
using Nikse.SubtitleEdit.UiLogic.Media;

namespace Nikse.SubtitleEdit.Features.Video.TextToSpeech;

public partial class TextToSpeechViewModel : ObservableObject
{
    [ObservableProperty] private ObservableCollection<ITtsEngine> _engines;
    [ObservableProperty] private ITtsEngine? _selectedEngine;
    [ObservableProperty] private ObservableCollection<Voice> _voices;
    [ObservableProperty] private Voice? _selectedVoice;
    [ObservableProperty] private ObservableCollection<TtsLanguage> _languages;
    [ObservableProperty] private TtsLanguage? _selectedLanguage;
    [ObservableProperty] private ObservableCollection<string> _regions;
    [ObservableProperty] private string? _selectedRegion;
    [ObservableProperty] private ObservableCollection<string> _models;
    [ObservableProperty] private string? _selectedModel;
    [ObservableProperty] private bool _hasLanguageParameter;
    [ObservableProperty] private bool _hasApiKey;
    [ObservableProperty] private string _apiKey;
    [ObservableProperty] private bool _hasRegion;
    [ObservableProperty] private string _region;
    [ObservableProperty] private string _regionLabel;
    [ObservableProperty] private bool _hasModel;
    [ObservableProperty] private bool _isVoiceCountVisible;
    [ObservableProperty] private string _linesInfo = string.Empty;
    [ObservableProperty] private bool _hasVideoFile;
    [ObservableProperty] private string _videoInfo = string.Empty;
    [ObservableProperty] private string _engineDescription = string.Empty;
    [ObservableProperty] private bool _hasEngineDescription;
    [ObservableProperty] private string _progressPercentText = string.Empty;
    [ObservableProperty] private string _progressEtaText = string.Empty;
    [ObservableProperty] private bool _isVoiceTestEnabled;
    [ObservableProperty] private bool _isVoiceComboEnabled;
    [ObservableProperty] private bool _doReviewAudioClips;
    [ObservableProperty] private bool _doGenerateVideoFile;
    [ObservableProperty] private bool _doAddBackgroundMusic;
    [ObservableProperty] private bool _isEdgeTtsEngine;
    [ObservableProperty] private bool _isGenerating;
    [ObservableProperty] private bool _isEngineSettingsVisible;
    [ObservableProperty] private bool _isModelDownloadVisible;
    [ObservableProperty] private string _progressText;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private double _progressOpacity;
    [ObservableProperty] private bool _hasKeyFile;
    [ObservableProperty] private string _keyFile;
    [ObservableProperty] private bool _hasInstruction;
    [ObservableProperty] private bool _isInstructionTextVisible;
    [ObservableProperty] private bool _isInstructionPickerVisible;
    [ObservableProperty] private bool _isInstructionPickerEnabled;
    [ObservableProperty] private bool _isInstructionVoiceHintVisible;
    [ObservableProperty] private string _instruction;
    [ObservableProperty] private string _selectedOmniVoiceGender;
    [ObservableProperty] private string _selectedOmniVoiceAge;
    [ObservableProperty] private string _selectedOmniVoicePitch;
    [ObservableProperty] private string _selectedOmniVoiceAccent;
    [ObservableProperty] private bool _omniVoiceWhisper;
    [ObservableProperty] private bool _hasCast;
    [ObservableProperty] private string _castButtonText;

    // Per-actor (ASSA) or per-voice (WebVTT) mappings the user has configured via the Cast
    // dialog. When empty, every paragraph falls back to the global SelectedEngine/SelectedVoice.
    private readonly List<ActorVoiceMapping> _actorVoiceMappings = new();
    private ActorVoiceDetector.CastKind _castKind = ActorVoiceDetector.CastKind.None;

    public Window? Window { get; set; }
    public bool OkPressed { get; private set; }

    // Set by the window; re-evaluates the install-status dots in the engine and model combos.
    public Action? RefreshDownloadDots { get; set; }

    // The OmniVoice TTS voice-design keyword picker - one combo box per mutually exclusive
    // group. omnivoice-tts' --instruct only accepts these keyword values.
    public ObservableCollection<string> OmniVoiceGenders { get; }
    public ObservableCollection<string> OmniVoiceAges { get; }
    public ObservableCollection<string> OmniVoicePitches { get; }
    public ObservableCollection<string> OmniVoiceAccents { get; }

    // Text edits from OK'ed review sessions in this window, keyed by the lines' original time
    // codes. The main window applies these to the subtitle when this window is closed with OK
    // (#12093). A later session's edit to the same line replaces the earlier one.
    public List<ReviewTextChange> ReviewTextChanges { get; } = new();

    // Set when the user accepted the merge-continuation-lines step: the subtitle actually sent
    // to the TTS engine. The main window applies the merges on OK so the subtitle stays in sync
    // with the generated audio; Cancel discards them.
    public Subtitle? MergedSubtitle { get; private set; }

    private Subtitle _subtitle = new();
    private readonly Dictionary<Paragraph, string> _spokenTextOverrides = new(ReferenceEqualityComparer.Instance);

    // The source-language subtitle, when one is loaded - the transcript of what the video says.
    private Subtitle? _originalSubtitle;

    /// <summary>Code of the language a video is being dubbed into, or empty for plain text to speech.</summary>
    private string _translateSpeechLanguage = string.Empty;
    private int _audioTrackFfIndex = -1;

    /// <summary>
    /// Start of the line after the ones to speak when they are only a selection, so the speech of
    /// the last one does not run into it. Null when all lines are spoken.
    /// </summary>
    public double? FollowingLineStartMs { get; set; }

    private (bool RemoveOriginalSpeech, bool VadSilenceCompression, bool HighQualityTimeStretch)? _settingsToRestore;
    private Dictionary<long, Paragraph>? _originalByStartMs;

    // Reference clip per paragraph for the per-line clone voice, cut before generation starts.
    private Dictionary<Paragraph, string> _perLineCloneClips = new();
    private readonly IFileHelper _fileHelper;
    private readonly IAceStepAudioCppDownloadService _aceStepDownloadService;

    /// <summary>
    /// Music generated in this window's session (from the background music settings or a previous
    /// run), reused while the prompt, tempo and length are unchanged - it takes a minute or two.
    /// </summary>
    private GeneratedMusic? _backgroundMusic;
    private string _waveFolder;
    private CancellationTokenSource _cancellationTokenSource;
    private CancellationToken _cancellationToken;
    // Held while generating, so a long run is not cut short by the machine idling into sleep
    // (#15552). Driven by IsGenerating, which every end-of-run path resets.
    private readonly SleepInhibitorScope _sleepInhibitor = new(Se.Language.Video.TextToSpeech.Title);
    private WavePeakData2? _wavePeakData;
    private FfmpegMediaInfo? _mediaInfo;
    private string _videoFileName = string.Empty;
    private LibMpvDynamicPlayer? _mpvContext;
    private Lock _playLock;
    private readonly Timer _timer;
    private readonly IWindowService _windowService;
    private bool _suppressKeywordSync;
    private const string OmniVoiceAny = "(any)";

    public TextToSpeechViewModel(ITtsDownloadService ttsDownloadService, IWindowService windowService, IFileHelper fileHelper, IAceStepAudioCppDownloadService aceStepDownloadService)
    {
        _windowService = windowService;
        _fileHelper = fileHelper;
        _aceStepDownloadService = aceStepDownloadService;

        Engines = new ObservableCollection<ITtsEngine>();
        Voices = new ObservableCollection<Voice>();
        Regions = new ObservableCollection<string>();
        Models = new ObservableCollection<string>();
        Languages = new ObservableCollection<TtsLanguage>();
        ApiKey = string.Empty;
        Region = string.Empty;
        RegionLabel = Se.Language.General.Region;
        ProgressText = string.Empty;
        IsVoiceTestEnabled = true;
        IsVoiceComboEnabled = true;
        IsGenerating = false;
        KeyFile = string.Empty;
        Instruction = string.Empty;
        CastButtonText = Se.Language.Video.TextToSpeech.SetupCast;

        OmniVoiceGenders = BuildKeywordOptions(OmniVoiceTtsCpp.InstructionGenders);
        OmniVoiceAges = BuildKeywordOptions(OmniVoiceTtsCpp.InstructionAges);
        OmniVoicePitches = BuildKeywordOptions(OmniVoiceTtsCpp.InstructionPitches);
        OmniVoiceAccents = BuildKeywordOptions(OmniVoiceTtsCpp.InstructionAccents);

        _suppressKeywordSync = true;
        SelectedOmniVoiceGender = OmniVoiceAny;
        SelectedOmniVoiceAge = OmniVoiceAny;
        SelectedOmniVoicePitch = OmniVoiceAny;
        SelectedOmniVoiceAccent = OmniVoiceAny;
        _suppressKeywordSync = false;

        _cancellationTokenSource = new CancellationTokenSource();
        _playLock = new Lock();
        _timer = new Timer(100);
        _timer.Elapsed += OnTimerOnElapsed;
        _waveFolder = string.Empty;
        _wavePeakData = new WavePeakData2(1, new List<WavePeak2>());
        _mediaInfo = null;

        // Which engines exist, and in which order, lives in TtsEngineCatalog - the waveform's
        // "Clone voice to" menu reads the cloning half of the same list.
        Engines = new ObservableCollection<ITtsEngine>(TtsEngineCatalog.CreateAll(ttsDownloadService));
    }

    [RelayCommand]
    private async Task EditSpokenText()
    {
        if (Window == null || _subtitle.Paragraphs.Count == 0)
        {
            return;
        }

        var rows = _subtitle.Paragraphs.Select(paragraph =>
            new SpokenTextWindow.Row(paragraph, _spokenTextOverrides.GetValueOrDefault(paragraph))).ToArray();
        if (!await new SpokenTextWindow(rows).ShowDialog<bool>(Window))
        {
            return;
        }

        _spokenTextOverrides.Clear();
        foreach (var row in rows)
        {
            SetSpokenText(row.Paragraph, row.SpokenText);
        }
    }

    private void SetSpokenText(Paragraph paragraph, string? text)
    {
        if (TtsSpokenText.NormalizeOverride(text) is { } spokenText)
        {
            _spokenTextOverrides[paragraph] = spokenText;
        }
        else
        {
            _spokenTextOverrides.Remove(paragraph);
        }
    }

    private void OnTimerOnElapsed(object? sender, ElapsedEventArgs args)
    {
        lock (_playLock)
        {
            if (_mpvContext == null)
            {
                IsVoiceTestEnabled = true;
            }
            else
            {
                IsVoiceTestEnabled = _mpvContext.IsPaused;
            }
        }
    }

    private bool IsTranslatingSpeech => !string.IsNullOrEmpty(_translateSpeechLanguage);

    /// <summary>
    /// For "Translate speech": starts ready to dub the video into another language - each line in the
    /// voice that says it in the video, with the original speech taken out. A translation often
    /// takes longer to say, so what makes speeding up sound better is on too. The user can still
    /// change all of it, and what Text to Speech itself was last used with is left as it was.
    /// </summary>
    /// <param name="audioTrackFfIndex">The audio track with the speech, or -1 for the first one.</param>
    public void PrepareForTranslatedSpeech(string languageCode, int audioTrackFfIndex)
    {
        _translateSpeechLanguage = languageCode;
        _audioTrackFfIndex = audioTrackFfIndex;

        // The advanced window shows and edits the settings themselves; closing puts them back.
        var settings = Se.Settings.Video.TextToSpeech;
        _settingsToRestore = (settings.RemoveOriginalSpeech, settings.VadSilenceCompressionEnabled, settings.HighQualityTimeStretchEnabled);
        settings.RemoveOriginalSpeech = true;
        settings.VadSilenceCompressionEnabled = true;
        settings.HighQualityTimeStretchEnabled = true;
    }

    /// <summary>The engine chosen last time for the same language, else the one that suits it.</summary>
    private ITtsEngine? PickTranslateSpeechEngine()
    {
        var settings = Se.Settings.Video.TextToSpeech;
        var remembered = settings.TranslateSpeechLanguage == _translateSpeechLanguage
            ? Engines.FirstOrDefault(p => p.Name == settings.TranslateSpeechEngine)
            : null;
        return remembered ?? TranslateSpeechDefaults.PickEngine(Engines, _translateSpeechLanguage);
    }

    /// <summary>"Clone from video" when translating speech; null when the last used voice is wanted.</summary>
    private Voice? FindTranslateSpeechVoice() =>
        IsTranslatingSpeech ? Voices.FirstOrDefault(PerLineVoiceClone.IsSelected) : null;

    private ITtsEngine? RestoreEngine(string? name)
    {
        if (Engines.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)) is { } engine)
        {
            return engine;
        }

        // Only offer a legacy engine once saved settings or session data refer to it.
        var legacyEngine = TtsEngineCatalog.CreateLegacyEngine(name);
        if (legacyEngine != null)
        {
            Engines.Add(legacyEngine);
        }

        return legacyEngine;
    }

    private void LoadSettings()
    {
        // Migrate the pre-rename engine name so users who had "Chatterbox TTS" saved
        // before the rename to "Chatterbox TTS (CrispASR)" land on the same engine.
        // Cheap enough to do unconditionally; only kicks in once per affected install.
        var savedEngine = Se.Settings.Video.TextToSpeech.Engine ?? string.Empty;
        if (savedEngine == "Chatterbox TTS")
        {
            savedEngine = "Chatterbox TTS (CrispASR)";
        }

        var lastEngine = (IsTranslatingSpeech ? PickTranslateSpeechEngine() : null) ?? RestoreEngine(savedEngine);
        if (lastEngine != null)
        {
            SelectedEngine = lastEngine;
        }

        if (SelectedEngine != null)
        {
            HasLanguageParameter = SelectedEngine.HasLanguageParameter;
            HasApiKey = SelectedEngine.HasApiKey;
            HasRegion = SelectedEngine.HasRegion;
            RegionLabel = GetRegionLabel(SelectedEngine);
            HasModel = SelectedEngine.HasModel;
            HasKeyFile = SelectedEngine.HasKeyFile;
            IsEdgeTtsEngine = SelectedEngine is EdgeTts;
        }

        ApplyInstructionForEngine(SelectedEngine);

        var lastVoice = FindTranslateSpeechVoice() ?? Voices.FirstOrDefault(v => v.Name == Se.Settings.Video.TextToSpeech.Voice);
        if (lastVoice == null)
        {
            lastVoice = Voices.FirstOrDefault(p => p.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase) ||
                                                        p.Name.Contains("English", StringComparison.OrdinalIgnoreCase));
            SelectedVoice = lastVoice ?? Voices.FirstOrDefault();
        }
        else
        {
            SelectedVoice = lastVoice;
        }

        DoReviewAudioClips = Se.Settings.Video.TextToSpeech.ReviewAudioClips;
        DoGenerateVideoFile = IsTranslatingSpeech || Se.Settings.Video.TextToSpeech.GenerateVideoFile;
        DoAddBackgroundMusic = Se.Settings.Video.BackgroundMusic.AddToTextToSpeech;

        if (SelectedEngine is AzureSpeech)
        {
            ApiKey = Se.Settings.Video.TextToSpeech.AzureApiKey;
            SelectedRegion = Se.Settings.Video.TextToSpeech.AzureRegion;
        }
        else if (SelectedEngine is ElevenLabs)
        {
            ApiKey = Se.Settings.Video.TextToSpeech.ElevenLabsApiKey;
        }
        else if (SelectedEngine is MistralSpeech)
        {
            ApiKey = Se.Settings.Providers.MistralApiKey;
        }
        else if (SelectedEngine is OpenAiCompatibleSpeech)
        {
            ApiKey = OpenAiCompatibleSpeech.GetApiKey(OpenAiCompatibleSpeech.SavedProvider);
        }
        else if (SelectedEngine is Murf)
        {
            ApiKey = Se.Settings.Video.TextToSpeech.MurfApiKey;
        }
        else if (SelectedEngine is GoogleSpeech)
        {
            ApiKey = Se.Settings.Video.TextToSpeech.GoogleApiKey;
            KeyFile = Se.Settings.Video.TextToSpeech.GoogleKeyFile;
        }
    }

    private void SaveSettings()
    {
        // The language a video is dubbed into is not what the user picked for the engine itself.
        var languageName = (IsTranslatingSpeech ? GetSavedLanguageName(SelectedEngine) : SelectedLanguage?.Name) ?? string.Empty;
        if (IsTranslatingSpeech)
        {
            Se.Settings.Video.TextToSpeech.TranslateSpeechEngine = SelectedEngine?.Name ?? string.Empty;
            Se.Settings.Video.TextToSpeech.TranslateSpeechLanguage = _translateSpeechLanguage;
        }
        else
        {
            Se.Settings.Video.TextToSpeech.Engine = SelectedEngine?.Name ?? string.Empty;
            Se.Settings.Video.TextToSpeech.Voice = SelectedVoice?.Name ?? string.Empty;
            Se.Settings.Video.TextToSpeech.GenerateVideoFile = DoGenerateVideoFile;
        }

        Se.Settings.Video.TextToSpeech.ReviewAudioClips = DoReviewAudioClips;
        Se.Settings.Video.BackgroundMusic.AddToTextToSpeech = DoAddBackgroundMusic;

        if (SelectedEngine is AzureSpeech)
        {
            Se.Settings.Video.TextToSpeech.AzureApiKey = ApiKey;
            Se.Settings.Video.TextToSpeech.AzureRegion = SelectedRegion ?? string.Empty;
        }
        else if (SelectedEngine is ElevenLabs)
        {
            Se.Settings.Video.TextToSpeech.ElevenLabsApiKey = ApiKey;
            Se.Settings.Video.TextToSpeech.ElevenLabsModel = SelectedModel ?? string.Empty;
            // Read back by name on model change (this file + ReviewSpeechViewModel) but was never
            // written anywhere, so the language choice silently reset to English every time.
            Se.Settings.Video.TextToSpeech.ElevenLabsLanguage = languageName;
        }
        else if (SelectedEngine is MistralSpeech)
        {
            Se.Settings.Providers.MistralApiKey = ApiKey;
            Se.Settings.Video.TextToSpeech.MistralModel = SelectedModel ?? "voxtral-mini-tts-2603";
        }
        else if (SelectedEngine is OpenAiCompatibleSpeech)
        {
            var provider = OpenAiCompatibleSpeech.ResolveProvider(SelectedRegion ?? OpenAiCompatibleSpeech.SavedProvider);
            Se.Settings.Video.TextToSpeech.OpenAiCompatibleProvider = provider;
            OpenAiCompatibleSpeech.SetApiKey(provider, ApiKey);
            if (!string.IsNullOrEmpty(SelectedModel))
            {
                OpenAiCompatibleSpeech.SetSavedModel(provider, SelectedModel);
            }
        }
        else if (SelectedEngine is Qwen3TtsCpp)
        {
            Se.Settings.Video.TextToSpeech.Qwen3TtsCppModel = SelectedModel ?? Qwen3TtsCpp.DefaultModelKey;
            Se.Settings.Video.TextToSpeech.Qwen3TtsCppInstruction = (Instruction ?? string.Empty).Trim();
        }
        else if (SelectedEngine is Qwen3TtsCrispAsr)
        {
            Se.Settings.Video.TextToSpeech.Qwen3TtsCrispAsrModel = SelectedModel ?? Qwen3TtsCrispAsr.DefaultModelKey;
            // Shared instruction text with the qwen3-tts.cpp engine so the same voice
            // description applies whichever Qwen3 backend the user picks.
            Se.Settings.Video.TextToSpeech.Qwen3TtsCppInstruction = (Instruction ?? string.Empty).Trim();
            Se.Settings.Video.TextToSpeech.Qwen3TtsCrispAsrLanguage = languageName;
        }
        else if (SelectedEngine is VibeVoiceCrispAsr)
        {
            Se.Settings.Video.TextToSpeech.VibeVoiceCrispAsrModel = SelectedModel ?? VibeVoiceCrispAsr.DefaultModelKey;
        }
        else if (SelectedEngine is IndexTtsCrispAsr)
        {
            Se.Settings.Video.TextToSpeech.IndexTtsCrispAsrModel = SelectedModel ?? IndexTtsCrispAsr.DefaultModelKey;
        }
        else if (SelectedEngine is PocketTtsCrispAsr)
        {
            Se.Settings.Video.TextToSpeech.PocketTtsCrispAsrModel = SelectedModel ?? PocketTtsCrispAsr.DefaultModelKey;
        }
        else if (SelectedEngine is DotsTtsCrispAsr)
        {
            Se.Settings.Video.TextToSpeech.DotsTtsCrispAsrModel = SelectedModel ?? DotsTtsCrispAsr.DefaultModelKey;
        }
        else if (SelectedEngine is Confucius4TtsCrispAsr)
        {
            Se.Settings.Video.TextToSpeech.Confucius4TtsCrispAsrModel = SelectedModel ?? Confucius4TtsCrispAsr.DefaultModelKey;
            Se.Settings.Video.TextToSpeech.Confucius4TtsCrispAsrLanguage = languageName;
        }
        else if (SelectedEngine is IndexTts25AudioCpp)
        {
            Se.Settings.Video.TextToSpeech.IndexTts25AudioCppModel = SelectedModel ?? IndexTts25AudioCpp.DefaultModelKey;
        }
        else if (SelectedEngine is HiggsTtsAudioCpp)
        {
            Se.Settings.Video.TextToSpeech.HiggsTtsAudioCppModel = SelectedModel ?? HiggsTtsAudioCpp.DefaultModelKey;
        }
        else if (SelectedEngine is FishTtsAudioCpp)
        {
            Se.Settings.Video.TextToSpeech.FishTtsAudioCppModel = SelectedModel ?? FishTtsAudioCpp.DefaultModelKey;
        }
        else if (SelectedEngine is BreezeTtsAudioCpp)
        {
            Se.Settings.Video.TextToSpeech.BreezeTtsAudioCppModel = SelectedModel ?? BreezeTtsAudioCpp.DefaultModelKey;
            Se.Settings.Video.TextToSpeech.BreezeTtsAudioCppInstruction = (Instruction ?? string.Empty).Trim();
        }
        else if (SelectedEngine is FireRedTts3AudioCpp)
        {
            Se.Settings.Video.TextToSpeech.FireRedTts3AudioCppModel = SelectedModel ?? FireRedTts3AudioCpp.DefaultModelKey;
            Se.Settings.Video.TextToSpeech.FireRedTts3AudioCppLanguage = languageName;
        }
        else if (SelectedEngine is KugelAudioAudioCpp)
        {
            Se.Settings.Video.TextToSpeech.KugelAudioAudioCppModel = SelectedModel ?? KugelAudioAudioCpp.DefaultModelKey;
            // A preset id, or the name of a reference WAV to clone from.
            if (SelectedVoice?.EngineVoice is KugelAudioVoice kugelVoice && !string.IsNullOrEmpty(kugelVoice.Voice))
            {
                Se.Settings.Video.TextToSpeech.KugelAudioAudioCppVoice = kugelVoice.Voice;
            }
            else if (SelectedVoice?.EngineVoice is IndexTtsVoice kugelCloneVoice && !string.IsNullOrEmpty(kugelCloneVoice.Voice))
            {
                Se.Settings.Video.TextToSpeech.KugelAudioAudioCppVoice = kugelCloneVoice.Voice;
            }
        }
        else if (SelectedEngine is VoxtralTtsAudioCpp)
        {
            Se.Settings.Video.TextToSpeech.VoxtralTtsAudioCppModel = SelectedModel ?? VoxtralTtsAudioCpp.DefaultModelKey;
            if (SelectedVoice?.EngineVoice is VoxtralTtsVoice voxtralVoice && !string.IsNullOrEmpty(voxtralVoice.Voice))
            {
                Se.Settings.Video.TextToSpeech.VoxtralTtsAudioCppVoice = voxtralVoice.Voice;
            }
        }
        else if (SelectedEngine is CosyVoice3CrispAsr)
        {
            Se.Settings.Video.TextToSpeech.CosyVoice3CrispAsrModel = SelectedModel ?? CosyVoice3CrispAsr.DefaultModelKey;
            Se.Settings.Video.TextToSpeech.CosyVoice3CrispAsrLanguage = languageName;
        }
        else if (SelectedEngine is F5TtsCrispAsr)
        {
            Se.Settings.Video.TextToSpeech.F5TtsCrispAsrModel = SelectedModel ?? F5TtsCrispAsr.DefaultModelKey;
        }
        else if (SelectedEngine is VoxCPM2CrispAsr)
        {
            Se.Settings.Video.TextToSpeech.VoxCPM2CrispAsrModel = SelectedModel ?? VoxCPM2CrispAsr.DefaultModelKey;
        }
        else if (SelectedEngine is OmniVoiceCrispAsr)
        {
            Se.Settings.Video.TextToSpeech.OmniVoiceCrispAsrModel = SelectedModel ?? OmniVoiceCrispAsr.DefaultModelKey;
            Se.Settings.Video.TextToSpeech.OmniVoiceCrispAsrLanguage = languageName;
        }
        else if (SelectedEngine is MossTtsCrispAsr)
        {
            Se.Settings.Video.TextToSpeech.MossTtsCrispAsrModel = SelectedModel ?? MossTtsCrispAsr.DefaultModelKey;
            Se.Settings.Video.TextToSpeech.MossTtsCrispAsrLanguage = languageName;
        }
        else if (SelectedEngine is OmniVoiceTtsCpp)
        {
            Se.Settings.Video.TextToSpeech.OmniVoiceTtsCppInstruction = (Instruction ?? string.Empty).Trim();
        }
        else if (SelectedEngine is ChatterboxTtsCpp)
        {
            Se.Settings.Video.TextToSpeech.ChatterboxModel = SelectedModel ?? ChatterboxTtsCpp.DefaultModelKey;

            // Turbo is English-only and offers just "Auto" - saving that would discard the
            // language the user picked for the multilingual Base model.
            if (ChatterboxTtsCpp.ResolveModelKey(SelectedModel) != ChatterboxTtsCpp.ModelKeyTurbo)
            {
                Se.Settings.Video.TextToSpeech.ChatterboxCrispAsrLanguage = languageName;
            }
        }
        else if (SelectedEngine is SupertonicCrispAsr)
        {
            Se.Settings.Video.TextToSpeech.SupertonicCrispAsrLanguage = languageName;
        }
        else if (SelectedEngine is KokoroTtsCpp)
        {
            if (SelectedVoice?.EngineVoice is Voices.KokoroVoice kokoroVoice && !string.IsNullOrEmpty(kokoroVoice.Voice))
            {
                Se.Settings.Video.TextToSpeech.KokoroVoice = kokoroVoice.Voice;
            }
        }
        else if (SelectedEngine is Murf)
        {
            Se.Settings.Video.TextToSpeech.MurfApiKey = ApiKey;
        }
        else if (SelectedEngine is GoogleSpeech)
        {
            Se.Settings.Video.TextToSpeech.GoogleApiKey = ApiKey;
            Se.Settings.Video.TextToSpeech.GoogleKeyFile = KeyFile;
        }

        Se.SaveSettings();
    }

    // The instruction control is shared in the UI; each engine that supports it keeps its own
    // persisted value, so it always reflects the currently selected engine. Both Qwen3 engines
    // (qwen3-tts.cpp and CrispASR) share the same Qwen3TtsCppInstruction setting so users get
    // the same voice description whichever backend they're testing with.
    private static string GetInstructionForEngine(ITtsEngine? engine) => engine switch
    {
        Qwen3TtsCpp => Se.Settings.Video.TextToSpeech.Qwen3TtsCppInstruction ?? string.Empty,
        Qwen3TtsCrispAsr => Se.Settings.Video.TextToSpeech.Qwen3TtsCppInstruction ?? string.Empty,
        OmniVoiceTtsCpp => Se.Settings.Video.TextToSpeech.OmniVoiceTtsCppInstruction ?? string.Empty,
        BreezeTtsAudioCpp => Se.Settings.Video.TextToSpeech.BreezeTtsAudioCppInstruction ?? string.Empty,
        _ => string.Empty,
    };

    // Loads the saved instruction value for the engine and refreshes which instruction control
    // is shown (free-text box for Qwen3 VoiceDesign, keyword picker for OmniVoice).
    private void ApplyInstructionForEngine(ITtsEngine? engine)
    {
        Instruction = GetInstructionForEngine(engine);

        if (engine is OmniVoiceTtsCpp)
        {
            SyncOmniVoicePickerFromInstruction();
        }

        RefreshInstructionVisibility();
        UpdateVoiceLock();
        UpdateOmniVoicePickerState();
    }

    // Qwen3's free-text instruction only does anything on the VoiceDesign model - the 0.6B and
    // 1.7B Base models are not instruction-tuned. Breeze TTS 2 always takes one (voice design
    // for "Default", delivery direction for a clone). OmniVoice always shows its keyword picker.
    private void RefreshInstructionVisibility()
    {
        IsInstructionTextVisible =
            (SelectedEngine is Qwen3TtsCpp && Qwen3TtsCpp.IsVoiceDesignModel(SelectedModel))
            || (SelectedEngine is Qwen3TtsCrispAsr && Qwen3TtsCrispAsr.IsVoiceDesignModel(SelectedModel))
            || SelectedEngine is BreezeTtsAudioCpp;
        IsInstructionPickerVisible = SelectedEngine is OmniVoiceTtsCpp;
        HasInstruction = IsInstructionTextVisible || IsInstructionPickerVisible;
    }

    // The Qwen3 VoiceDesign model has no speaker encoder - the voice is defined entirely by the
    // instruction. Lock the voice combo to the "Default" entry so an imported voice cannot route
    // through the (unsupported) cloning path. Applies to both Qwen3 engines (qwen3-tts.cpp and
    // CrispASR) when the VoiceDesign model is selected.
    private void UpdateVoiceLock()
    {
        var isVoiceDesign =
            (SelectedEngine is Qwen3TtsCpp && Qwen3TtsCpp.IsVoiceDesignModel(SelectedModel))
            || (SelectedEngine is Qwen3TtsCrispAsr && Qwen3TtsCrispAsr.IsVoiceDesignModel(SelectedModel));
        IsVoiceComboEnabled = !isVoiceDesign;

        if (isVoiceDesign
            && SelectedVoice?.EngineVoice is Voices.Qwen3TtsVoice currentVoice
            && !string.IsNullOrEmpty(currentVoice.FilePath))
        {
            var defaultVoice = Voices.FirstOrDefault(v =>
                v.EngineVoice is Voices.Qwen3TtsVoice q && string.IsNullOrEmpty(q.FilePath));
            if (defaultVoice != null)
            {
                SelectedVoice = defaultVoice;
            }
        }
    }

    private static string GetRegionLabel(ITtsEngine engine) =>
        engine is OpenAiCompatibleSpeech ? Se.Language.Video.TextToSpeech.Provider : Se.Language.General.Region;

    partial void OnSelectedRegionChanged(string? value)
    {
        // For the OpenAI-compatible engine the region combo picks the provider. Each provider
        // keeps its own API key and model, so stash the typed key under the old provider and
        // load the new provider's key, models and voices.
        if (SelectedEngine is not OpenAiCompatibleSpeech || string.IsNullOrEmpty(value))
        {
            return;
        }

        var oldProvider = OpenAiCompatibleSpeech.SavedProvider;
        var newProvider = OpenAiCompatibleSpeech.ResolveProvider(value);
        if (newProvider == oldProvider)
        {
            return;
        }

        OpenAiCompatibleSpeech.SetApiKey(oldProvider, ApiKey);
        Se.Settings.Video.TextToSpeech.OpenAiCompatibleProvider = newProvider;
        Dispatcher.UIThread.PostSafe(async () => await ReloadOpenAiCompatibleAsync(providerChanged: true));
    }

    private async Task ReloadOpenAiCompatibleAsync(bool providerChanged)
    {
        if (SelectedEngine is not OpenAiCompatibleSpeech engine)
        {
            return;
        }

        var provider = OpenAiCompatibleSpeech.SavedProvider;
        if (providerChanged)
        {
            ApiKey = OpenAiCompatibleSpeech.GetApiKey(provider);

            var models = await engine.GetModels();
            var savedModel = OpenAiCompatibleSpeech.GetSavedModel(provider);
            var model = models.FirstOrDefault(m => m == savedModel) ?? models.FirstOrDefault();

            // Saved first, so the SelectedModel assignment below is a no-op for
            // OnSelectedModelChanged instead of a second voice reload.
            OpenAiCompatibleSpeech.SetSavedModel(provider, model);
            Models.Clear();
            foreach (var m in models)
            {
                Models.Add(m);
            }

            SelectedModel = model;
        }

        Voice[] voices;
        try
        {
            voices = await engine.GetVoices(string.Empty);
        }
        catch (Exception ex)
        {
            SeLogger.Error(ex, "OpenAI-compatible TTS: loading voices failed");
            voices = [];
        }

        var currentVoiceName = SelectedVoice?.Name;
        Voices.Clear();
        foreach (var voice in voices)
        {
            Voices.Add(voice);
        }

        IsVoiceCountVisible = Voices.Count > 0;
        SelectedVoice = Voices.FirstOrDefault(v => v.Name == currentVoiceName)
                        ?? Voices.FirstOrDefault(v => v.Name == Se.Settings.Video.TextToSpeech.Voice)
                        ?? RealtimeFallbackVoice()
                        ?? Voices.FirstOrDefault();

        // Fable, Onyx and Nova aren't realtime voices - land on the same voice SpeakRealtime falls back to.
        Voice? RealtimeFallbackVoice()
        {
            return OpenAiRealtimeSpeech.IsRealtimeModel(SelectedModel)
                ? Voices.FirstOrDefault(v => v.EngineVoice is OpenAiCompatibleVoice { VoiceId: OpenAiRealtimeSpeech.DefaultVoice })
                : null;
        }
    }

    partial void OnSelectedModelChanged(string? value)
    {
        RefreshInstructionVisibility();
        UpdateVoiceLock();

        // OpenAI (tts-1 vs gpt-4o-mini-tts) and every OpenRouter model have their own voice
        // list. GetVoices reads the saved model, so persist it before reloading. The equality
        // check skips the engine-switch restore, which selects the saved model itself.
        if (SelectedEngine is OpenAiCompatibleSpeech
            && !string.IsNullOrEmpty(value)
            && value != OpenAiCompatibleSpeech.GetSavedModel(OpenAiCompatibleSpeech.SavedProvider))
        {
            OpenAiCompatibleSpeech.SetSavedModel(OpenAiCompatibleSpeech.SavedProvider, value);
            Dispatcher.UIThread.PostSafe(async () => await ReloadOpenAiCompatibleAsync(providerChanged: false));
        }

        // Qwen3 (CrispASR) returns a different voice list per model — VoiceDesign exposes
        // "Default", CustomVoice exposes the nine fixed built-in speakers, and Voice clone
        // lists the imported reference WAVs. Persist the model change first so GetVoices reads
        // the new value, then
        // re-pull the voice list. Wrap the fire-and-forget in a try/catch so any throw doesn't
        // surface later as an unobserved task exception; the worst case is the combo keeps
        // showing the old voice list.
        if (SelectedEngine is Qwen3TtsCrispAsr engine)
        {
            Se.Settings.Video.TextToSpeech.Qwen3TtsCrispAsrModel = value ?? Qwen3TtsCrispAsr.DefaultModelKey;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Dispatcher.UIThread.InvokeAsync(async () => await RefreshVoices(engine));
                }
                catch (Exception ex)
                {
                    Se.LogError(ex, "Qwen3 TTS (CrispASR): refreshing voices on model change failed");
                }
            });
        }
    }

    // omnivoice-tts applies voice-design keywords only without a reference WAV, so the picker
    // is usable for the "Default" voice but disabled (with a note) for cloned voices.
    private void UpdateOmniVoicePickerState()
    {
        var isOmniVoice = SelectedEngine is OmniVoiceTtsCpp;
        var isDefaultVoice = SelectedVoice?.EngineVoice is Voices.OmniVoice omniVoice
                             && string.IsNullOrEmpty(omniVoice.FilePath);

        IsInstructionPickerEnabled = isOmniVoice && isDefaultVoice;
        IsInstructionVoiceHintVisible = isOmniVoice && !isDefaultVoice;
    }

    partial void OnSelectedVoiceChanged(Voice? value)
    {
        UpdateOmniVoicePickerState();
        // Fire-and-forget: when the user picks a CosyVoice3 or F5-TTS clone voice that has
        // no .txt sidecar, immediately prompt for the transcription. Writes the sidecar and
        // refreshes the voice list so the engine picks up the new RefText on the next synth.
        // Without this the user only sees the failure at Generate time with a confusing
        // "add a .txt sidecar" message, which is hard to act on inside the SE UI.
        _ = EnsureClonedVoiceRefTextAsync(value);
    }

    /// <summary>
    /// Second half of the first-clone gate (the first is the voice-import dialog): asks before
    /// synthesising with a cloned voice, and reports whether to go ahead. A no-op for baked-in
    /// voices and once the terms have been accepted.
    /// </summary>
    /// <remarks>
    /// The import dialog alone would miss every clone that reached the voices folder another way —
    /// copied in by hand, seeded from a voice pack, or restored as a cast mapping — and would also
    /// never reach users who imported their clones before this gate existed. Synthesis is the point
    /// where the cloned audio actually comes into being, so it is the honest place to ask.
    /// </remarks>
    private async Task<bool> EnsureVoiceCloningConsentAsync(Voice? voice)
    {
        if (Window == null || !VoiceCloningConsent.IsCloneVoice(voice) || VoiceCloningConsent.IsAccepted)
        {
            return true;
        }

        var result = await _windowService.ShowDialogAsync<VoiceCloneConsentWindow, VoiceCloneConsentViewModel>(Window, _ => { });

        // Re-check the stored answer rather than trusting OkPressed alone: closing the window by
        // any other route must not count as consent.
        if (!result.OkPressed || !VoiceCloningConsent.IsAccepted)
        {
            await MessageBox.Show(
                Window,
                Se.Language.Video.TextToSpeech.VoiceCloneConsentTitle,
                Environment.NewLine + Se.Language.Video.TextToSpeech.VoiceCloneConsentDeclined,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return false;
        }

        return true;
    }

    private bool _isPromptingForRefText;

    // Reference WAVs whose transcript prompt the user dismissed this session. Selection changes
    // re-fire the prompt (engine switch, voice-list refresh, re-picking the same voice), so
    // without this memory a declined prompt kept coming back - "prompts several times for
    // transcript". Cancel now means "not for this voice, stop asking" until the window reopens.
    private readonly HashSet<string> _refTextPromptDeclined = new(StringComparer.OrdinalIgnoreCase);

    private async Task EnsureClonedVoiceRefTextAsync(Voice? voice)
    {
        if (_isPromptingForRefText || Window == null || voice == null)
        {
            return;
        }

        // CosyVoice3 requires ref-text (server fails outright). F5-TTS recommends it strongly
        // (cloning falls back to a generic voice without it). Both prompt the same way.
        string? wavPath = null;
        bool isCosyVoice3 = false;
        bool isVoxCPM2 = false;
        bool isOmniVoiceCrispAsr = false;
        bool isMossTts = false;
        bool isQwen3Clone = false;
        bool isFireRedTts3 = false;
        if (voice.EngineVoice is CosyVoice3Voice cosy && !string.IsNullOrEmpty(cosy.FilePath) && string.IsNullOrEmpty(cosy.RefText))
        {
            wavPath = cosy.FilePath;
            isCosyVoice3 = true;
        }
        else if (voice.EngineVoice is F5TtsVoice f5 && !string.IsNullOrEmpty(f5.FilePath))
        {
            var existing = TryReadRefTextSibling(f5.FilePath);
            if (string.IsNullOrEmpty(existing))
            {
                wavPath = f5.FilePath;
            }
        }
        else if (voice.EngineVoice is VoxCPM2Voice vox && !string.IsNullOrEmpty(vox.FilePath))
        {
            var existing = TryReadRefTextSibling(vox.FilePath);
            if (string.IsNullOrEmpty(existing))
            {
                wavPath = vox.FilePath;
                isVoxCPM2 = true;
            }
        }
        else if (voice.EngineVoice is OmniVoiceCrispAsrVoice omniCrisp && !string.IsNullOrEmpty(omniCrisp.FilePath))
        {
            // Empty FilePath means the built-in voice, which clones nothing and needs no ref-text.
            var existing = TryReadRefTextSibling(omniCrisp.FilePath);
            if (string.IsNullOrEmpty(existing))
            {
                wavPath = omniCrisp.FilePath;
                isOmniVoiceCrispAsr = true;
            }
        }
        else if (voice.EngineVoice is MossTtsVoice moss && !string.IsNullOrEmpty(moss.FilePath))
        {
            var existing = TryReadRefTextSibling(moss.FilePath);
            if (string.IsNullOrEmpty(existing))
            {
                wavPath = moss.FilePath;
                isMossTts = true;
            }
        }
        else if (voice.EngineVoice is IndexTtsVoice audioCppVoice
                 && !string.IsNullOrEmpty(audioCppVoice.FilePath)
                 && SelectedEngine is FireRedTts3AudioCpp)
        {
            // IndexTtsVoice is shared by the four audio.cpp engines, and only FireRedTTS3 cannot
            // clone without the transcript (its prompt pairs the reference audio with its text;
            // without it the model returns noise - #14480). The others clone from the audio
            // alone, so the engine decides, not the voice type.
            var existing = Qwen3TtsCrispAsr.TryReadUsableTranscript(audioCppVoice.FilePath);
            if (string.IsNullOrEmpty(existing))
            {
                wavPath = audioCppVoice.FilePath;
                isFireRedTts3 = true;
            }
        }
        else if (voice.EngineVoice is Voices.Qwen3TtsVoice qwen3 && !string.IsNullOrEmpty(qwen3.FilePath))
        {
            // Only the Voice clone (Base) model carries a FilePath; CustomVoice/VoiceDesign leave
            // it empty, so this never fires for them. A usable transcript may already exist —
            // imported by the user, or filled from the OmniVoice pack by NormalizeVoiceTranscripts.
            var existing = Qwen3TtsCrispAsr.TryReadUsableTranscript(qwen3.FilePath);
            if (string.IsNullOrEmpty(existing))
            {
                wavPath = qwen3.FilePath;
                isQwen3Clone = true;
            }
        }

        if (string.IsNullOrEmpty(wavPath) || _refTextPromptDeclined.Contains(wavPath))
        {
            return;
        }

        _isPromptingForRefText = true;
        try
        {
            var audioFileName = wavPath;
            // Qwen3 (CrispASR) clone: auto-run Whisper first so the user rarely has to type the
            // transcript (the sibling engines keep their type-or-click-STT prompt). The result is
            // still shown for a quick review/correction since clone quality is sensitive to it.
            var initialText = string.Empty;
            if (isQwen3Clone || isFireRedTts3)
            {
                initialText = await RunSpeechToTextForRefTextAsync(audioFileName) ?? string.Empty;
            }

            var result = await _windowService.ShowDialogAsync<PromptTextBoxWindow, PromptTextBoxViewModel>(Window, vm =>
            {
                vm.Initialize(
                    Se.Language.Video.TextToSpeech.VoiceCloneTranscriptTitle,
                    initialText,
                    500,
                    150);
                vm.ConfigureExtraButton(
                    Se.Language.Video.TextToSpeech.UseSpeechToTextDotDotDot,
                    () => RunSpeechToTextForRefTextAsync(audioFileName));
            });

            if (!result.OkPressed || string.IsNullOrWhiteSpace(result.Text))
            {
                _refTextPromptDeclined.Add(wavPath);
                return;
            }

            bool written;
            if (isCosyVoice3)
            {
                written = CosyVoice3CrispAsr.TryWriteRefTextSidecar(wavPath, result.Text);
            }
            else if (isVoxCPM2)
            {
                written = VoxCPM2CrispAsr.TryWriteRefTextSidecar(wavPath, result.Text);
            }
            else if (isOmniVoiceCrispAsr)
            {
                written = OmniVoiceCrispAsr.TryWriteRefTextSidecar(wavPath, result.Text);
            }
            else if (isMossTts)
            {
                written = MossTtsCrispAsr.TryWriteRefTextSidecar(wavPath, result.Text);
            }
            else if (isQwen3Clone || isFireRedTts3)
            {
                written = Qwen3TtsCrispAsr.TryWriteRefTextSidecar(wavPath, result.Text);
            }
            else
            {
                written = F5TtsCrispAsr.TryWriteRefTextSidecar(wavPath, result.Text);
            }

            if (!written || SelectedEngine == null)
            {
                return;
            }

            // Re-pull the voice list so the picked entry now carries RefText and the engine's
            // (model, voice, refText) cache key on the running server picks up the change.
            await RefreshVoices(SelectedEngine);
        }
        finally
        {
            _isPromptingForRefText = false;
        }
    }

    private static string? TryReadRefTextSibling(string wavPath)
    {
        try
        {
            var sidecar = Path.ChangeExtension(wavPath, ".txt");
            if (!File.Exists(sidecar))
            {
                return null;
            }

            // An attribution-blurb sidecar (pre-filter seeding) is not a transcript - report it
            // as missing so the transcript prompt still fires instead of being suppressed.
            var text = File.ReadAllText(sidecar).Trim();
            return Qwen3TtsCrispAsr.LooksLikeUnusableTranscript(text) ? null : text;
        }
        catch
        {
            return null;
        }
    }

    private async Task<string?> RunSpeechToTextForRefTextAsync(string audioFileName)
    {
        if (Window == null)
        {
            return null;
        }

        var sttResult = await _windowService.ShowDialogAsync<SpeechToTextWindow, SpeechToTextViewModel>(Window, vm =>
        {
            vm.Initialize(audioFileName, -1);
        });

        if (!sttResult.OkPressed || sttResult.TranscribedSubtitle == null || sttResult.TranscribedSubtitle.Paragraphs.Count == 0)
        {
            return null;
        }

        return BuildRefTextFromTranscription(sttResult.TranscribedSubtitle.Paragraphs.Select(p => p.Text));
    }

    /// <summary>
    /// Flattens a transcription into the single plain sentence a cloning backend wants as ref-text.
    /// </summary>
    /// <remarks>
    /// Strips subtitle markup and drops cues whose text the result already contains. Both matter
    /// because the transcription comes from whatever the user has configured under Audio to text,
    /// and a karaoke setup — faster-whisper's <c>--highlight_words</c>, whisper.cpp's <c>-owts</c> —
    /// emits one cue per word, each repeating the entire sentence with the current word wrapped in
    /// <c>&lt;u&gt;</c>. Joining that raw produced kilobytes of tag-laced repetition, which
    /// CosyVoice3 then rendered instead of the line it was asked to speak. With the markup gone
    /// those cues are identical, so the containment check collapses them back to one sentence.
    /// </remarks>
    internal static string BuildRefTextFromTranscription(IEnumerable<string?> paragraphTexts)
    {
        var parts = new List<string>();
        foreach (var raw in paragraphTexts)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var text = HtmlUtil.RemoveHtmlTags(raw, true)
                .Replace('\n', ' ')
                .Replace('\r', ' ')
                .Trim();
            text = Regex.Replace(text, @"\s{2,}", " ");
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            // Skip a cue the result already covers: identical karaoke repeats, and the growing
            // prefixes some word-timestamp modes emit. Cheap because ref-text stays short.
            if (parts.Any(p => CoversWords(p, text)))
            {
                continue;
            }

            // Conversely, drop an earlier part this cue supersedes.
            parts.RemoveAll(p => CoversWords(text, p));
            parts.Add(text);
        }

        return string.Join(' ', parts);
    }

    /// <summary>
    /// True when <paramref name="inner"/>'s words appear as a contiguous run inside
    /// <paramref name="outer"/>'s words.
    /// </summary>
    /// <remarks>
    /// Whole words, not raw substrings: a plain <c>Contains</c> also matches inside a word, so a
    /// cue of "Yes" was dropped by a later "Yesterday we left.", and "I" — about as common as cues
    /// get — by any later cue containing "It". The ref-text then no longer matched the reference
    /// audio, which is the mismatch that degrades cloning in the first place.
    /// </remarks>
    private static bool CoversWords(string outer, string inner)
    {
        var outerWords = SplitWords(outer);
        var innerWords = SplitWords(inner);
        if (innerWords.Length == 0 || innerWords.Length > outerWords.Length)
        {
            return false;
        }

        for (var start = 0; start + innerWords.Length <= outerWords.Length; start++)
        {
            var matched = true;
            for (var i = 0; i < innerWords.Length; i++)
            {
                if (!string.Equals(outerWords[start + i], innerWords[i], StringComparison.OrdinalIgnoreCase))
                {
                    matched = false;
                    break;
                }
            }

            if (matched)
            {
                return true;
            }
        }

        return false;
    }

    private static string[] SplitWords(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static ObservableCollection<string> BuildKeywordOptions(string[] keywords)
    {
        var options = new ObservableCollection<string> { OmniVoiceAny };
        foreach (var keyword in keywords)
        {
            options.Add(keyword);
        }
        return options;
    }

    private static bool IsRealOmniVoiceKeyword(string? value)
    {
        return !string.IsNullOrEmpty(value) && value != OmniVoiceAny;
    }

    partial void OnSelectedOmniVoiceGenderChanged(string value) => OnOmniVoicePickerChanged();
    partial void OnSelectedOmniVoiceAgeChanged(string value) => OnOmniVoicePickerChanged();
    partial void OnSelectedOmniVoicePitchChanged(string value) => OnOmniVoicePickerChanged();
    partial void OnSelectedOmniVoiceAccentChanged(string value) => OnOmniVoicePickerChanged();
    partial void OnOmniVoiceWhisperChanged(bool value) => OnOmniVoicePickerChanged();

    private void OnOmniVoicePickerChanged()
    {
        if (!_suppressKeywordSync)
        {
            Instruction = BuildOmniVoiceInstruction();
        }
    }

    private string BuildOmniVoiceInstruction()
    {
        var parts = new List<string>();
        if (IsRealOmniVoiceKeyword(SelectedOmniVoiceGender))
        {
            parts.Add(SelectedOmniVoiceGender);
        }
        if (IsRealOmniVoiceKeyword(SelectedOmniVoiceAge))
        {
            parts.Add(SelectedOmniVoiceAge);
        }
        if (IsRealOmniVoiceKeyword(SelectedOmniVoicePitch))
        {
            parts.Add(SelectedOmniVoicePitch);
        }
        if (IsRealOmniVoiceKeyword(SelectedOmniVoiceAccent))
        {
            parts.Add(SelectedOmniVoiceAccent);
        }
        if (OmniVoiceWhisper)
        {
            parts.Add(OmniVoiceTtsCpp.InstructionWhisper);
        }
        return string.Join(", ", parts);
    }

    // Reflects the saved instruction string into the picker controls, then rewrites Instruction
    // from the picker so any unrecognised text (e.g. legacy free-text values from before the
    // picker existed) is dropped instead of failing omnivoice-tts.
    private void SyncOmniVoicePickerFromInstruction()
    {
        var present = (Instruction ?? string.Empty)
            .Split(',')
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        _suppressKeywordSync = true;
        SelectedOmniVoiceGender = MatchOmniVoiceGroup(OmniVoiceTtsCpp.InstructionGenders, present);
        SelectedOmniVoiceAge = MatchOmniVoiceGroup(OmniVoiceTtsCpp.InstructionAges, present);
        SelectedOmniVoicePitch = MatchOmniVoiceGroup(OmniVoiceTtsCpp.InstructionPitches, present);
        SelectedOmniVoiceAccent = MatchOmniVoiceGroup(OmniVoiceTtsCpp.InstructionAccents, present);
        OmniVoiceWhisper = present.Contains(OmniVoiceTtsCpp.InstructionWhisper);
        _suppressKeywordSync = false;

        Instruction = BuildOmniVoiceInstruction();
    }

    // The first keyword from the group present in the saved instruction, or "(any)" if none.
    private static string MatchOmniVoiceGroup(string[] group, HashSet<string> present)
    {
        return Array.Find(group, present.Contains) ?? OmniVoiceAny;
    }

    public void Initialize(Subtitle subtitle, string videoFileName, WavePeakData2? wavePeakData, string waveFolder)
        => Initialize(subtitle, null, videoFileName, wavePeakData, waveFolder);

    /// <param name="originalSubtitle">
    /// The subtitle in the video's own language, when one is loaded next to the translation. Used
    /// only by <see cref="PerLineVoiceClone"/>, as the transcript of the reference clip cut from
    /// the video - it is what is actually spoken there, unlike the translated text being dubbed.
    /// </param>
    public void Initialize(
        Subtitle subtitle,
        SubtitleFormat? format,
        string videoFileName,
        WavePeakData2? wavePeakData,
        string waveFolder,
        Subtitle? originalSubtitle = null)
    {
        _subtitle = subtitle;
        _spokenTextOverrides.Clear();
        _subtitle.RemoveEmptyLines();
        _originalSubtitle = originalSubtitle;
        _originalByStartMs = null;

        _videoFileName = videoFileName;
        _wavePeakData = wavePeakData;

        // Context line under the title: what is about to be spoken, and whether a video is
        // loaded (the add-to-video option depends on it).
        var subtitleName = Path.GetFileName(subtitle.FileName ?? string.Empty);
        LinesInfo = string.IsNullOrEmpty(subtitleName)
            ? string.Format(Se.Language.Video.TextToSpeech.XLines, subtitle.Paragraphs.Count)
            : string.Format(Se.Language.Video.TextToSpeech.XLinesFromY, subtitle.Paragraphs.Count, subtitleName);
        HasVideoFile = !string.IsNullOrEmpty(videoFileName);
        // Just the file name - the video chip shows a movie icon instead of a "Video:" label.
        VideoInfo = HasVideoFile
            ? CapFileName(Path.GetFileName(videoFileName), 40)
            : string.Empty;

        _cancellationTokenSource = new CancellationTokenSource();
        _cancellationToken = _cancellationTokenSource.Token;
        IsGenerating = false;
        IsEngineSettingsVisible = false;
        IsModelDownloadVisible = false;
        ProgressText = string.Empty;
        ProgressValue = 0.0;

        // Own folder per run rather than writing loose into the caller's scratch location: every
        // pipeline step emits a file per subtitle line, and nothing used to remove any of them
        // (#13332). OnClosing sweeps this folder in one go. The caller's folder is only the
        // fallback base - a configured generation folder wins.
        _waveFolder = TtsRunFolder.Create(waveFolder);

        RefreshCast(ActorVoiceDetector.Detect(subtitle, format), subtitle);
    }

    /// <summary>
    /// Recomputes the cast state (kind, button, saved mappings) from <paramref name="subtitle"/>.
    /// Called at window setup, and again when the detect-speakers prompt writes actors into the
    /// working subtitle mid-flow.
    /// </summary>
    private void RefreshCast(ActorVoiceDetector.CastKind castKind, Subtitle subtitle)
    {
        _castKind = castKind;
        // Only surface the cast button when there's actually more than one actor/voice to assign
        // — a single-speaker subtitle uses the global engine/voice and the button would be a no-op.
        var actorCount = _castKind == ActorVoiceDetector.CastKind.None
            ? 0
            : ActorVoiceDetector.GetNames(subtitle, _castKind).Count;
        HasCast = actorCount > 1;
        CastButtonText = HasCast
            ? string.Format("{0} ({1})", Se.Language.Video.TextToSpeech.SetupCast.TrimEnd('.'), actorCount)
            : Se.Language.Video.TextToSpeech.SetupCast;

        // Seed from last session's persisted cast so users don't have to re-assign every time
        // they open the same set of actors. The Cast dialog merges fresh edits back on save.
        _actorVoiceMappings.Clear();
        if (HasCast)
        {
            var actorNames = ActorVoiceDetector.GetNames(subtitle, _castKind)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var saved in Se.Settings.Video.TextToSpeech.LastActorVoiceMappings ?? new List<ActorVoiceMapping>())
            {
                if (saved == null || string.IsNullOrWhiteSpace(saved.Actor))
                {
                    continue;
                }

                // Trim before probing the set — the set was built from ActorVoiceDetector.GetNames
                // which trims, but a legacy saved entry might have stored whitespace around the
                // actor name and the case-insensitive Contains() still treats trailing spaces
                // as a mismatch.
                var actorKey = saved.Actor.Trim();
                if (actorNames.Contains(actorKey))
                {
                    RestoreEngine(saved.EngineName);
                    _actorVoiceMappings.Add(new ActorVoiceMapping
                    {
                        Actor = actorKey,
                        EngineName = saved.EngineName ?? string.Empty,
                        VoiceName = saved.VoiceName ?? string.Empty,
                        Model = saved.Model ?? string.Empty,
                        Instruction = saved.Instruction ?? string.Empty,
                    });
                }
            }
        }
    }


    /// <summary>
    /// The language name saved for <paramref name="engine"/>, or null when that engine keeps no
    /// per-engine language. Each engine has its own settings key, so reading one engine's key
    /// from another engine's code path silently drops the user's choice.
    /// </summary>
    internal static string? GetSavedLanguageName(ITtsEngine? engine) => engine switch
    {
        OmniVoiceCrispAsr => Se.Settings.Video.TextToSpeech.OmniVoiceCrispAsrLanguage,
        MossTtsCrispAsr => Se.Settings.Video.TextToSpeech.MossTtsCrispAsrLanguage,
        Confucius4TtsCrispAsr => Se.Settings.Video.TextToSpeech.Confucius4TtsCrispAsrLanguage,
        CosyVoice3CrispAsr => Se.Settings.Video.TextToSpeech.CosyVoice3CrispAsrLanguage,
        Qwen3TtsCrispAsr => Se.Settings.Video.TextToSpeech.Qwen3TtsCrispAsrLanguage,
        ChatterboxTtsCpp => Se.Settings.Video.TextToSpeech.ChatterboxCrispAsrLanguage,
        SupertonicCrispAsr => Se.Settings.Video.TextToSpeech.SupertonicCrispAsrLanguage,
        FireRedTts3AudioCpp => Se.Settings.Video.TextToSpeech.FireRedTts3AudioCppLanguage,
        ElevenLabs => Se.Settings.Video.TextToSpeech.ElevenLabsLanguage,
        _ => null,
    };

    [RelayCommand]
    private async Task ShowCast()
    {
        if (Window == null || !HasCast)
        {
            return;
        }

        var actorNames = ActorVoiceDetector.GetNames(_subtitle, _castKind);
        if (actorNames.Count == 0 && Window != null)
        {
            await MessageBox.Show(
                Window,
                Se.Language.Video.TextToSpeech.ActorVoicesTitle,
                _castKind == ActorVoiceDetector.CastKind.AssaActors
                    ? Se.Language.Video.TextToSpeech.NoActorsFoundMessage
                    : Se.Language.Video.TextToSpeech.NoWebVttVoicesFoundMessage,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        // Same filter the Review window uses — only show engines that are usable right now
        // (have credentials / are installed). Otherwise the user can pick an engine the cast
        // can't actually drive, BuildCastContextAsync silently swallows the GetVoices failure,
        // and the row quietly falls back to the global voice.
        var usableEngines = ActorVoiceDetector.FilterUsableEngines(Engines).ToList();
        var result = await _windowService.ShowDialogAsync<ActorVoiceMappingWindow, ActorVoiceMappingViewModel>(Window!, vm =>
        {
            vm.Initialize(actorNames, usableEngines, _actorVoiceMappings, SelectedEngine, SelectedVoice, _castKind, _waveFolder);
        });

        if (result.OkPressed)
        {
            _actorVoiceMappings.Clear();
            _actorVoiceMappings.AddRange(result.Mappings);
        }
    }

    [RelayCommand]
    public async Task BrowseKeyFile()
    {
        var fileName = await _fileHelper.PickOpenFile(Window!, "Open key file", "json files", "*.json");
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        KeyFile = fileName;
    }

    private async Task PromptMergeContinuationLines()
    {
        if (Window == null || _subtitle.Paragraphs.Count < 2)
        {
            return;
        }

        var language = LanguageAutoDetect.AutoDetectGoogleLanguage(_subtitle);

        var format = _subtitle.OriginalFormat ?? new SubRip();
        var viewModels = _subtitle.Paragraphs
            .Select(p => new SubtitleLineViewModel(p, format))
            .ToList();

        const int maxGapMs = 500;
        const int maxCharacters = 500;
        var candidates = MergeContinuationLinesHelper.Detect(viewModels, language, maxGapMs, maxCharacters);
        if (candidates.Count == 0)
        {
            return;
        }

        var explain = await MessageBox.Show(
            Window!,
            Se.Language.Video.TextToSpeech.MergeContinuationLinesPromptTitle,
            Se.Language.Video.TextToSpeech.MergeContinuationLinesPromptMessage,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (explain != MessageBoxResult.Yes)
        {
            return;
        }

        var result = await _windowService
            .ShowDialogAsync<MergeContinuationLinesWindow, MergeContinuationLinesViewModel>(
                Window!, vm => vm.Initialize(viewModels, language, maxGapMs, maxCharacters));

        if (!result.OkPressed || result.AllSubtitlesFixed.Count == _subtitle.Paragraphs.Count)
        {
            return;
        }

        // Clone via copy constructor to preserve Header/Footer/OriginalEncoding and any other
        // metadata, then replace Paragraphs with the merged set. The caller's Subtitle is untouched.
        var merged = new Subtitle(_subtitle);
        merged.Paragraphs.Clear();
        foreach (var line in result.AllSubtitlesFixed)
        {
            merged.Paragraphs.Add(line.ToParagraph(_subtitle.OriginalFormat));
        }

        // Spoken-text overrides are keyed by paragraph instance; move them to the new paragraphs.
        var remapped = TtsSpokenText.RemapAfterMerge(_subtitle.Paragraphs, _spokenTextOverrides, merged.Paragraphs);
        _spokenTextOverrides.Clear();
        foreach (var (paragraph, spokenText) in remapped)
        {
            _spokenTextOverrides[paragraph] = spokenText;
        }

        _subtitle = merged;
        MergedSubtitle = merged;
    }

    /// <summary>
    /// Lines the user chose to leave silent in this generation run (SDH sound/music annotations
    /// like "♪" or "[door slams]" - see <see cref="NoiseLineDetector"/>). Held by reference:
    /// the set is filled from and checked against the same <see cref="_subtitle"/> instance,
    /// after any merge prompt has replaced it.
    /// </summary>
    private readonly HashSet<Paragraph> _skipNoiseParagraphs = new();

    /// <summary>
    /// Like the merge-continuation-lines prompt: sound/music-only lines get read aloud or
    /// hallucinated into made-up words by TTS engines (#14106), so before generating, the lines
    /// that carry no speech are offered for review and left silent. Runs after the merge prompt -
    /// that one can replace <see cref="_subtitle"/>.
    /// </summary>
    private async Task PromptSkipNoiseLines()
    {
        _skipNoiseParagraphs.Clear();
        if (Window == null)
        {
            return;
        }

        var noiseLines = NoiseLineDetector.Detect(_subtitle);
        if (noiseLines.Count == 0)
        {
            return;
        }

        var answer = await MessageBox.Show(
            Window!,
            Se.Language.Video.TextToSpeech.SkipNoiseLinesPromptTitle,
            Se.Language.Video.TextToSpeech.SkipNoiseLinesPromptMessage,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<SkipNoiseLinesWindow, SkipNoiseLinesViewModel>(
            Window!, vm => vm.Initialize(noiseLines));
        if (!result.OkPressed)
        {
            return;
        }

        foreach (var paragraph in result.SelectedParagraphs)
        {
            _skipNoiseParagraphs.Add(paragraph);
        }
    }

    /// <summary>
    /// The third generate-time prompt: SDH speaker tags written into the text ("MIKE: text",
    /// "[NARRATOR] text") become actors so "Set up cast" can give each speaker a voice, and the
    /// names are not read aloud (#14106). Only the TTS working copy changes - the subtitle in the
    /// main window keeps its text (Tools → Convert actors is the way to persist actors). Runs
    /// before the merge prompt: tag-free text merges better, and the merge rebuilds
    /// <see cref="_subtitle"/> while carrying actors through.
    /// </summary>
    private async Task PromptDetectSpeakers()
    {
        if (Window == null || _castKind != ActorVoiceDetector.CastKind.None)
        {
            return;
        }

        var candidates = TextSpeakerDetector.Detect(_subtitle);
        var speakerCount = candidates
            .Where(c => TextSpeakerDetector.IsConfidentSpeakerName(c.Speaker))
            .Select(c => c.Speaker)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        if (speakerCount < 2)
        {
            // One speaker needs no cast, and a subtitle with no confident tag is most likely not
            // SDH at all - prompting on every "Warning:" would teach users to click prompts away.
            return;
        }

        var answer = await MessageBox.Show(
            Window!,
            Se.Language.Video.TextToSpeech.DetectSpeakersPromptTitle,
            Se.Language.Video.TextToSpeech.DetectSpeakersPromptMessage,
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<DetectSpeakersWindow, DetectSpeakersViewModel>(
            Window!, vm => vm.Initialize(candidates));
        if (!result.OkPressed || result.ConfirmedCandidates.Count == 0)
        {
            return;
        }

        TextSpeakerDetector.Apply(_subtitle, result.ConfirmedCandidates, result.StickySpeakers);

        // The actors exist only in the TTS working copy, so cast detection is not re-run against
        // the main window's format - the copy holds ASSA-style actors now, whatever the file is.
        RefreshCast(ActorVoiceDetector.CastKind.AssaActors, _subtitle);

        // Straight into voice assignment - the whole point of confirming the speakers.
        if (HasCast)
        {
            await ShowCast();
        }
    }

    /// <summary>
    /// Stop the crispasr.exe servers of every CrispASR-based TTS engine EXCEPT
    /// <paramref name="keepAlive"/>. Pass null to stop all four. Called before starting synth
    /// (Test Voice / Generate TTS) and on window close, so models from previously selected
    /// engines don't pile up in VRAM and OOM the next load — typical user GPUs (8 GB) can fit
    /// at most one of these engines at a time once you account for the codec/vocoder and KV
    /// cache. No-op for engines that aren't currently running. Cheap when nothing's running.
    /// </summary>
    private static void StopOtherCrispAsrServers(ITtsEngine? keepAlive)
    {
        if (keepAlive is not Qwen3TtsCrispAsr)
        {
            Qwen3TtsCrispAsr.StopServer();
        }
        if (keepAlive is not VibeVoiceCrispAsr)
        {
            VibeVoiceCrispAsr.StopServer();
        }
        if (keepAlive is not IndexTtsCrispAsr)
        {
            IndexTtsCrispAsr.StopServer();
        }
        if (keepAlive is not PocketTtsCrispAsr)
        {
            PocketTtsCrispAsr.StopServer();
        }
        if (keepAlive is not SupertonicCrispAsr)
        {
            SupertonicCrispAsr.StopServer();
        }
        if (keepAlive is not DotsTtsCrispAsr)
        {
            DotsTtsCrispAsr.StopServer();
        }
        if (keepAlive is not Confucius4TtsCrispAsr)
        {
            Confucius4TtsCrispAsr.StopServer();
        }
        if (keepAlive is not IndexTts25AudioCpp)
        {
            IndexTts25AudioCpp.StopServer();
        }
        if (keepAlive is not HiggsTtsAudioCpp)
        {
            HiggsTtsAudioCpp.StopServer();
        }
        if (keepAlive is not FishTtsAudioCpp)
        {
            FishTtsAudioCpp.StopServer();
        }
        if (keepAlive is not BreezeTtsAudioCpp)
        {
            BreezeTtsAudioCpp.StopServer();
        }
        if (keepAlive is not FireRedTts3AudioCpp)
        {
            FireRedTts3AudioCpp.StopServer();
        }
        if (keepAlive is not KugelAudioAudioCpp)
        {
            KugelAudioAudioCpp.StopServer();
        }
        if (keepAlive is not PhononAudioCpp)
        {
            PhononAudioCpp.StopServer();
        }

        if (keepAlive is not VoxtralTtsAudioCpp)
        {
            VoxtralTtsAudioCpp.StopServer();
        }
        if (keepAlive is not CosyVoice3CrispAsr)
        {
            CosyVoice3CrispAsr.StopServer();
        }
        if (keepAlive is not ChatterboxTtsCpp)
        {
            ChatterboxTtsCpp.StopServer();
        }
        if (keepAlive is not VoxCPM2CrispAsr)
        {
            VoxCPM2CrispAsr.StopServer();
        }
        if (keepAlive is not OmniVoiceCrispAsr)
        {
            OmniVoiceCrispAsr.StopServer();
        }
        if (keepAlive is not MossTtsCrispAsr)
        {
            MossTtsCrispAsr.StopServer();
        }
        if (keepAlive is not IrodoriTtsCrispAsr)
        {
            IrodoriTtsCrispAsr.StopServer();
        }
        if (keepAlive is not ZonosTtsCrispAsr)
        {
            ZonosTtsCrispAsr.StopServer();
        }
    }

    private static void StopAllCrispAsrServers() => StopOtherCrispAsrServers(null);

    [RelayCommand]
    public async Task GenerateTts()
    {
        var engine = SelectedEngine;
        if (engine == null)
        {
            return;
        }

        var isInstalled = await IsEngineInstalled(engine);
        if (!isInstalled)
        {
            return;
        }

        // The engine and/or its models may have just been downloaded - refresh the combo dots.
        RefreshDownloadDots?.Invoke();

        if (Se.Settings.Tools.TextToSpeechPromptDetectSpeakers)
        {
            await PromptDetectSpeakers();
        }

        if (Se.Settings.Tools.TextToSpeechPromptMergeContinuationLines)
        {
            await PromptMergeContinuationLines();
        }

        // Cleared unconditionally so a run with the prompt turned off never inherits skips from
        // an earlier run in the same window.
        _skipNoiseParagraphs.Clear();
        if (Se.Settings.Tools.TextToSpeechPromptSkipNoiseLines)
        {
            await PromptSkipNoiseLines();
        }

        var voice = SelectedVoice;
        if (voice == null)
        {
            // A failed engine switch (network blip, missing API key) legitimately leaves the
            // voice list empty now - without this, Generate ended instantly with no message.
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                Se.Language.Video.TextToSpeech.NoVoicesLoaded,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        if (!await TtsVoiceInstaller.EnsureVoiceInstalled(engine, voice, Window, _windowService))
        {
            return;
        }

        if (!await EnsureVoiceCloningConsentAsync(voice))
        {
            return;
        }

        // Free GPU memory held by any other CrispASR-based engine before we load this one's
        // model. Without this, switching between Qwen3 / VibeVoice / IndexTTS / Chatterbox
        // within a session stacks crispasr.exe processes (each holding 1-3 GB of GGUFs)
        // until the next load OOMs on a typical 8 GB GPU. Each StopServer does Kill +
        // WaitForExit(2000), so do it off the UI thread — calling synchronously here can
        // freeze the app for up to 4 × 2 s when multiple engines have been used in the
        // session.
        await Task.Run(() => StopOtherCrispAsrServers(engine));

        _cancellationTokenSource = new();
        _cancellationToken = _cancellationTokenSource.Token;
        ProgressValue = 0;
        ProgressText = string.Empty;
        ProgressPercentText = string.Empty;
        ProgressEtaText = string.Empty;
        _generateStopwatch.Restart();
        IsGenerating = true;
        ProgressOpacity = 1.0;
        SaveSettings();

        // Checked before the speech run, not after it: a missing music model found once all the
        // lines are synthesised would leave the user choosing between a 6 GB download and redoing it.
        if (DoAddBackgroundMusic && !await EnsureBackgroundMusicInstalled())
        {
            ResetGeneratingUiState();
            return;
        }

        // Same reasoning: ask for the separation runtime and model now, not after the speech run.
        if (ShouldRemoveOriginalSpeech() && !await EnsureSpeechRemovalInstalled())
        {
            ResetGeneratingUiState();
            return;
        }

        Se.WriteToolsLog(
            $"Text-to-speech: engine={engine.Name}" +
            $", voice={SelectedVoice?.Name ?? "(none)"}" +
            $", language={SelectedLanguage?.Code ?? "(default)"}" +
            $", region={SelectedRegion ?? "(default)"}" +
            $", model={SelectedModel ?? "(default)"}" +
            $", segments={_subtitle.Paragraphs.Count}" +
            $", reviewAudioClips={DoReviewAudioClips}" +
            $", generateVideoFile={DoGenerateVideoFile}");

        // The speed/merge stages shell out to ffmpeg, so record which build actually runs - a too
        // old or missing ffmpeg is a common cause of "stuck"/failed generation in bug reports
        // (#12093). Gated on the setting so the version probe only runs when logging is on.
        if (Se.Settings.Tools.WriteToolsLog)
        {
            var ffmpegPath = string.IsNullOrEmpty(Se.Settings.General.FfmpegPath) ? "ffmpeg" : Se.Settings.General.FfmpegPath;
            var banner = FfmpegHelper.GetVersionBanner(ffmpegPath);
            Se.WriteToolsLog($"Text-to-speech: ffmpeg=\"{ffmpegPath}\" - {(string.IsNullOrEmpty(banner) ? "version probe failed (ffmpeg missing or not runnable?)" : banner)}");
        }

        // Every step below reports expected failures by returning null (after logging/showing the
        // error itself). This catch is the safety net for everything unexpected: without it, an
        // exception escaping the async command was swallowed and the window stayed disabled on the
        // last progress text forever - the "stuck on Adjusting speed" state in #12093.
        try
        {
            // Generate
            var generateSpeechResult = await GenerateSpeech(_cancellationToken);
            if (generateSpeechResult == null)
            {
                ResetGeneratingUiState();
                return;
            }

            // Fix speed
            var fixSpeedResult = await FixSpeed(generateSpeechResult, _cancellationToken);
            if (fixSpeedResult == null)
            {
                ResetGeneratingUiState();
                return;
            }

            // Post-processing (pro audio chain, silence padding, sample rate)
            var postProcessResult = await ApplyPostProcessing(fixSpeedResult, _cancellationToken);
            if (postProcessResult == null)
            {
                ResetGeneratingUiState();
                return;
            }

            // Review audio clips
            if (DoReviewAudioClips)
            {
                var reviewAudioClipsResult = await ReviewAudioClips(postProcessResult);
                if (reviewAudioClipsResult == null)
                {
                    ResetGeneratingUiState();
                    return;
                }

                postProcessResult = reviewAudioClipsResult;
            }

            await MergeAndAddToVideo(postProcessResult);
        }
        catch (OperationCanceledException)
        {
            ResetGeneratingUiState();
        }
        catch (Exception ex)
        {
            SeLogger.Error(ex, "Text-to-speech: generation failed unexpectedly");
            Se.WriteToolsLog("Text-to-speech failed unexpectedly: " + ex, true);
            ResetGeneratingUiState();

            if (Window != null)
            {
                await MessageBox.Show(
                    Window,
                    Se.Language.General.Error,
                    string.Format(Se.Language.Video.TextToSpeech.TextToSpeechFailedX, ex.Message) + Environment.NewLine + Environment.NewLine + Se.Language.General.SeeErrorLogForDetails,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }

    partial void OnIsGeneratingChanged(bool value) => _sleepInhibitor.SetActive(value);

    /// <summary>
    /// Returns the window from "generating" (buttons disabled, progress showing) to its idle state.
    /// </summary>
    private void ResetGeneratingUiState()
    {
        _generateStopwatch.Stop();
        ProgressPercentText = string.Empty;
        ProgressEtaText = string.Empty;
        IsGenerating = false;
        ProgressOpacity = 0;
    }

    [RelayCommand]
    private async Task ShowEngineSettings()
    {
        if (SelectedEngine is OpenAiCompatibleSpeech)
        {
            // The reload below reads the key back from settings - don't lose one just typed.
            OpenAiCompatibleSpeech.SetApiKey(OpenAiCompatibleSpeech.SavedProvider, ApiKey);
        }

        await TtsEngineSettingsDialog.ShowAsync(SelectedEngine, Window!, _windowService);

        // The custom server's URL, models and voices are edited in the settings dialog.
        if (SelectedEngine is OpenAiCompatibleSpeech)
        {
            await ReloadOpenAiCompatibleAsync(providerChanged: true);
        }

        // An engine may have been (re)downloaded inside its settings dialog - re-check the
        // install-status dots in the engine and model combos.
        RefreshDownloadDots?.Invoke();
    }

    // Downloads the selected engine's currently selected model up front, instead of waiting for
    // the user to click "Generate speech from text". Reuses IsEngineInstalled - the same path
    // Generate/Test use - so the runtime and the model are fetched (with the usual size prompts)
    // and no download logic is duplicated. Only shown for local per-model engines via
    // IsModelDownloadVisible.
    [RelayCommand]
    private async Task DownloadModel()
    {
        var engine = SelectedEngine;
        if (engine == null || Window == null)
        {
            return;
        }

        // Already present? The combo's green dot already says so, and IsEngineInstalled would
        // just return true with no visible feedback - so offer a re-download instead (e.g. to
        // repair a corrupted or partial download).
        if (IsSelectedModelInstalled())
        {
            var sizeText = GetModelDownloadSizeText(engine, SelectedModel);
            var sizeSuffix = string.IsNullOrEmpty(sizeText) ? string.Empty : $" ({sizeText})";
            var downloadName = engine is IrodoriTtsCrispAsr ? engine.Name : SelectedModel;
            var answer = await MessageBox.Show(
                Window,
                string.Format(Se.Language.General.ReDownloadX, downloadName),
                Environment.NewLine + string.Format(Se.Language.Video.TextToSpeech.XAlreadyDownloadedYRedownload, downloadName, sizeSuffix),
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);

            if (answer == MessageBoxResult.Yes)
            {
                await RedownloadSelectedModel(engine);
                RefreshDownloadDots?.Invoke();
            }

            return;
        }

        await IsEngineInstalled(engine);
        RefreshDownloadDots?.Invoke();
    }

    // Re-fetches the selected model's files (overwriting what's on disk) via the per-engine model
    // download dialog. The StartDownload*Models calls download unconditionally - unlike
    // IsEngineInstalled, which skips already-installed models - so this is the path for repairing
    // or refreshing a model the user already has.
    private async Task RedownloadSelectedModel(ITtsEngine engine)
    {
        switch (engine)
        {
            case Qwen3TtsCpp:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadQwen3TtsModels(Qwen3TtsCpp.ResolveModelKey(SelectedModel)));
                break;
            case Qwen3TtsCrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadQwen3TtsCrispAsrModels(Qwen3TtsCrispAsr.ResolveModelKey(SelectedModel)));
                break;
            case VibeVoiceCrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadVibeVoiceCrispAsrModels(VibeVoiceCrispAsr.ResolveModelKey(SelectedModel)));
                break;
            case IndexTtsCrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadIndexTtsCrispAsrModels(IndexTtsCrispAsr.ResolveModelKey(SelectedModel)));
                break;
            case PocketTtsCrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadPocketTtsCrispAsrModels(PocketTtsCrispAsr.ResolveModelKey(SelectedModel)));
                break;
            case DotsTtsCrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadDotsTtsCrispAsrModels(DotsTtsCrispAsr.ResolveModelKey(SelectedModel)));
                break;
            case Confucius4TtsCrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadConfucius4TtsCrispAsrModels(Confucius4TtsCrispAsr.ResolveModelKey(SelectedModel)));
                break;
            case IndexTts25AudioCpp:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadIndexTts25AudioCppModels(IndexTts25AudioCpp.ResolveModelKey(SelectedModel)));
                break;
            case HiggsTtsAudioCpp:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadHiggsTtsAudioCppModels(HiggsTtsAudioCpp.ResolveModelKey(SelectedModel)));
                break;
            case FishTtsAudioCpp:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadFishTtsAudioCppModels(FishTtsAudioCpp.ResolveModelKey(SelectedModel)));
                break;
            case BreezeTtsAudioCpp:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadBreezeTtsAudioCppModels(BreezeTtsAudioCpp.ResolveModelKey(SelectedModel)));
                break;
            case FireRedTts3AudioCpp:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadFireRedTts3AudioCppModels(FireRedTts3AudioCpp.ResolveModelKey(SelectedModel)));
                break;
            case KugelAudioAudioCpp:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadKugelAudioAudioCppModels(KugelAudioAudioCpp.ResolveModelKey(SelectedModel)));
                break;
            case PhononAudioCpp:
                PhononAudioCpp.StopServer();
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadPhonon(forceModel: true));
                break;
            case VoxtralTtsAudioCpp:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadVoxtralTtsAudioCppModels(VoxtralTtsAudioCpp.ResolveModelKey(SelectedModel)));
                break;
            case CosyVoice3CrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadCosyVoice3CrispAsrModels(CosyVoice3CrispAsr.ResolveModelKey(SelectedModel)));
                break;
            case F5TtsCrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadF5TtsCrispAsrModels(F5TtsCrispAsr.ResolveModelKey(SelectedModel)));
                break;
            case VoxCPM2CrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadVoxCPM2CrispAsrModels(VoxCPM2CrispAsr.ResolveModelKey(SelectedModel)));
                break;
            case OmniVoiceCrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadOmniVoiceCrispAsrModels(OmniVoiceCrispAsr.ResolveModelKey(SelectedModel)));
                break;
            case MossTtsCrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadMossTtsCrispAsrModels(MossTtsCrispAsr.ResolveModelKey(SelectedModel)));
                break;
            case IrodoriTtsCrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadIrodoriTtsModels(forceRedownload: true));
                break;
            case ZonosTtsCrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadZonosTtsCrispAsrModels());
                break;
            case SupertonicCrispAsr:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadSupertonicCrispAsrModels());
                break;
            case ChatterboxTtsCpp:
                await _windowService.ShowDialogAsync<DownloadTtsWindow, DownloadTtsViewModel>(Window!, vm => vm.StartDownloadChatterboxModels(ChatterboxTtsCpp.ResolveModelKey(SelectedModel)));
                break;
        }
    }

    private bool IsSelectedModelInstalled()
    {
        return GetModelDotStatus(SelectedEngine, SelectedModel) == DownloadDotStatus.UpToDate;
    }

    // Approximate on-disk download size for a per-model engine's model key, e.g. "~1.6 GB".
    // Single source of truth for the size shown in the model combo and the download-confirmation
    // prompts in IsEngineInstalled. Returns string.Empty when the engine has no per-model
    // download, or when the model key already embeds its size in the label (VibeVoice / IndexTTS
    // keys read like "Q8_0 (~2.8 GB)").
    public string GetModelDownloadSizeText(ITtsEngine? engine, string? modelKey)
    {
        return TtsEngineInstaller.GetModelDownloadSizeText(engine, modelKey);
    }

    // Display text for a model combo entry: the model key plus its approximate download size when
    // known (e.g. "1.7B  (~1.6 GB)"), so the cost is visible before downloading.
    public string GetModelDisplayText(string modelKey)
    {
        var size = GetModelDownloadSizeText(SelectedEngine, modelKey);
        return string.IsNullOrEmpty(size) ? modelKey : $"{modelKey}  ({size})";
    }

    // Install-status dot for a model in the model combo. Local engines (Qwen3, Chatterbox, ...)
    // get a green/grey dot per model; cloud engines (ElevenLabs, Mistral) have nothing to install.
    public DownloadDotStatus GetModelDotStatus(ITtsEngine? engine, string? modelKey)
    {
        if (engine is PhononAudioCpp)
        {
            return PhononAudioCpp.Ready ? DownloadDotStatus.UpToDate : DownloadDotStatus.NotInstalled;
        }

        if (engine is IrodoriTtsCrispAsr)
        {
            return IrodoriTtsCrispAsr.AreModelsInstalled() ? DownloadDotStatus.UpToDate : DownloadDotStatus.NotInstalled;
        }

        if (string.IsNullOrEmpty(modelKey))
        {
            return DownloadDotStatus.None;
        }

        return engine switch
        {
            Qwen3TtsCpp => Qwen3TtsCpp.IsModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            Qwen3TtsCrispAsr => Qwen3TtsCrispAsr.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            VibeVoiceCrispAsr => VibeVoiceCrispAsr.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            IndexTtsCrispAsr => IndexTtsCrispAsr.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            PocketTtsCrispAsr => PocketTtsCrispAsr.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            DotsTtsCrispAsr => DotsTtsCrispAsr.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            Confucius4TtsCrispAsr => Confucius4TtsCrispAsr.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            IndexTts25AudioCpp => IndexTts25AudioCpp.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            HiggsTtsAudioCpp => HiggsTtsAudioCpp.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            FishTtsAudioCpp => FishTtsAudioCpp.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            BreezeTtsAudioCpp => BreezeTtsAudioCpp.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            FireRedTts3AudioCpp => FireRedTts3AudioCpp.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            KugelAudioAudioCpp => KugelAudioAudioCpp.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            VoxtralTtsAudioCpp => VoxtralTtsAudioCpp.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            CosyVoice3CrispAsr => CosyVoice3CrispAsr.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            F5TtsCrispAsr => F5TtsCrispAsr.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            VoxCPM2CrispAsr => VoxCPM2CrispAsr.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            OmniVoiceCrispAsr => OmniVoiceCrispAsr.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            MossTtsCrispAsr => MossTtsCrispAsr.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            ZonosTtsCrispAsr => ZonosTtsCrispAsr.AreModelsInstalled()
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            SupertonicCrispAsr => SupertonicCrispAsr.IsModelInstalled()
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            ChatterboxTtsCpp => ChatterboxTtsCpp.AreModelsInstalled(modelKey)
                ? DownloadDotStatus.UpToDate
                : DownloadDotStatus.NotInstalled,
            _ => DownloadDotStatus.None,
        };
    }

    [RelayCommand]
    private async Task TestVoice()
    {
        var engine = SelectedEngine;
        var voice = SelectedVoice;
        if (engine == null || voice == null || Window == null || IsGenerating)
        {
            // IsGenerating guard: the button's IsVoiceTestEnabled binding is timer-driven (mpv
            // idle) and stays true during a generate run, so this can be clicked mid-pipeline.
            return;
        }

        var isInstalled = await IsEngineInstalled(engine);
        if (!isInstalled)
        {
            return;
        }

        RefreshDownloadDots?.Invoke();

        if (!await TtsVoiceInstaller.EnsureVoiceInstalled(engine, voice, Window, _windowService))
        {
            return;
        }

        if (!await EnsureVoiceCloningConsentAsync(voice))
        {
            return;
        }

        // "Clone from video" has no voice of its own to test, so test the one the video's longest
        // line would be cloned from - the closest thing to "what will this sound like".
        if (PerLineVoiceClone.IsSelected(voice))
        {
            var previewVoice = await MakePerLineClonePreviewVoiceAsync(engine, CancellationToken.None);
            if (previewVoice == null)
            {
                await MessageBox.Show(
                    Window,
                    Se.Language.General.Error,
                    string.IsNullOrEmpty(_videoFileName)
                        ? Se.Language.Video.TextToSpeech.CloneVoicePerLineNeedsVideo
                        : Se.Language.Video.TextToSpeech.CloneVoicePerLineNoClips,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            voice = previewVoice;
        }

        SaveSettings();

        // Free GPU memory held by any other CrispASR engine — see GenerateTts for rationale.
        // Off the UI thread so a Kill + WaitForExit on a sluggish process doesn't freeze
        // the test-voice button for a few seconds.
        await Task.Run(() => StopOtherCrispAsrServers(engine));

        var text = Se.Settings.Video.TextToSpeech.VoiceTestText;
        if (engine is IrodoriTtsCrispAsr &&
            (string.IsNullOrWhiteSpace(text) || text == "Hello, how are you doing?"))
        {
            text = "こんにちは。音声のテストです。";
        }
        else if (string.IsNullOrEmpty(text))
        {
            text = "This is a test";
        }
        text = Utilities.UnbreakLine(text);

        var generatingAudioVm = _windowService.ShowWindow<GeneratingAudioWindow, GeneratingAudioViewModel>(Window!);
        // A local token only: assigning the popup's CTS into the shared _cancellationTokenSource/
        // _cancellationToken fields hijacked a running generate pipeline (the pipeline re-reads
        // the fields per stage) - the popup's Cancel then aborted the whole run, and the main
        // Cancel button cancelled the popup instead of the generation.
        var testVoiceToken = generatingAudioVm.CancellationTokenSource.Token;
        try
        {
            // Off the UI thread — Speak() does its server startup synchronously before its first
            // await, so awaiting it directly kept the dispatcher busy and left the "please wait"
            // popup above unpainted for the whole spawn (#12878).
            var result = await Task.Run(() =>
                engine.Speak(text, _waveFolder, voice, SelectedLanguage, SelectedRegion, SelectedModel, testVoiceToken));
            if (!testVoiceToken.IsCancellationRequested)
            {
                if (result.Error || string.IsNullOrEmpty(result.FileName) || !File.Exists(result.FileName))
                {
                    // Engines that fail via TtsResult (e.g. the ElevenLabs 429/401 text) carry the
                    // actual reason in ErrorMessage - showing only the empty output path made the
                    // dialog useless for exactly the failures users report (#12093).
                    var detail = string.IsNullOrEmpty(result.ErrorMessage)
                        ? $"Output audio file was not generated: {result.FileName}"
                        : result.ErrorMessage;
                    await MessageBox.Show(
                        Window,
                        Se.Language.Video.TextToSpeech.TestVoiceError,
                        detail,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);

                    return;
                }

                IsVoiceTestEnabled = false;
                await PlayAudio(result.FileName);
            }
        }
        catch (OperationCanceledException)
        {
            // User clicked Cancel on the GeneratingAudio window — close quietly.
        }
        catch (Exception ex)
        {
            // Anything else (engine startup failure, server crash, network error, ...) must
            // not propagate or the Avalonia dispatcher tears the whole app down. Surface a
            // dialog with the message instead.
            Se.LogError(ex, "Test voice failed.");
            if (Window != null)
            {
                await MessageBox.Show(
                    Window,
                    Se.Language.Video.TextToSpeech.TestVoiceError,
                    ex.Message,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
        finally
        {
            generatingAudioVm.Close();
        }
    }


    [RelayCommand]
    private async Task ShowTestVoiceSettings()
    {
        var engine = SelectedEngine;
        if (engine == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<VoiceSettingsWindow, VoiceSettingsViewModel>(Window!, vm => 
        {
            vm.Initialize(engine);
        });

        if (result.RefreshVoices)
        {
            await RefreshVoices(engine);
        }
    }

    /// <summary>
    /// Opens the voice manager on the current engine; every engine whose voices folder it changed
    /// is re-listed afterwards so the combo (and a cast pointing at a renamed voice) stay right.
    /// </summary>
    [RelayCommand]
    private async Task ShowVoiceManager()
    {
        if (Window == null)
        {
            return;
        }

        var engine = SelectedEngine;
        var result = await _windowService.ShowDialogAsync<VoiceManagerWindow, VoiceManagerViewModel>(Window, vm =>
        {
            vm.Initialize(Engines, engine);
        });

        // Same bookkeeping as RenameVoice/DeleteVoice below: a cast row or the saved pick that
        // named the old voice follows the rename, and one naming a deleted voice falls back to
        // the global voice rather than to whichever voice the engine lists first.
        foreach (var change in result.Renames.Concat(result.Deletes))
        {
            foreach (var mapping in _actorVoiceMappings)
            {
                if (mapping.VoiceName == change.OldName &&
                    (string.IsNullOrEmpty(mapping.EngineName) || string.Equals(mapping.EngineName, change.EngineName, StringComparison.OrdinalIgnoreCase)))
                {
                    mapping.VoiceName = change.NewName;
                }
            }

            if (engine != null && string.Equals(engine.Name, change.EngineName, StringComparison.OrdinalIgnoreCase) &&
                Se.Settings.Video.TextToSpeech.Voice == change.OldName)
            {
                Se.Settings.Video.TextToSpeech.Voice = change.NewName;
            }
        }

        if (engine != null && result.ChangedEngineNames.Contains(engine.Name))
        {
            await RefreshVoices(engine);
        }
    }

    /// <summary>
    /// Puts "Clone from video" at the top of the voice list when the engine can take a reference
    /// per line and there is a video to take it from.
    /// </summary>
    /// <remarks>
    /// First rather than last: on a video with several speakers it is the pick that needs no setup
    /// at all, so it should be the one seen before scrolling a list of imported clones.
    /// </remarks>
    private void AddPerLineCloneVoiceIfSupported(ITtsEngine engine)
    {
        PerLineVoiceClone.InsertIfSupported(Voices, engine, _videoFileName);
    }

    /// <summary>
    /// The first voice that speaks for itself, used wherever a default has to be picked. Cloning
    /// every speaker in the video is never something to fall into by default - it only happens
    /// because the user asked for it, or picked it last time.
    /// </summary>
    private Voice? FirstOrdinaryVoice() => Voices.FirstOrDefault(v => !PerLineVoiceClone.IsSelected(v));

    private async Task RefreshVoices(ITtsEngine engine)
    {
        Voice[] voices;
        try
        {
            voices = await engine.RefreshVoices(string.Empty, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The voice-list downloads throw on HTTP failure (so an error body cannot overwrite
            // the cached list). Keep the current voices and tell the user instead of crashing
            // whichever command triggered the refresh.
            SeLogger.Error(ex, $"Refreshing voices for {engine.Name} failed - keeping the cached voice list");
            if (Window != null)
            {
                await MessageBox.Show(
                    Window,
                    Se.Language.General.Error,
                    string.Format(Se.Language.Video.TextToSpeech.RefreshingVoicesFailedX, ex.Message),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }

            return;
        }

        // Keep the user's current pick across the refresh: this runs right after the ref-text
        // prompt and after the voice-settings dialog, and re-selecting by the *saved* settings
        // voice - only written on Generate/Test voice/OK, so stale mid-session - silently
        // switched the combo to another voice. The user then generated with a different voice
        // than the one they had just picked and transcribed.
        var currentVoiceName = SelectedVoice?.Name;

        Voices.Clear();
        foreach (var voice in voices)
        {
            Voices.Add(voice);
        }

        AddPerLineCloneVoiceIfSupported(engine);
        SelectedVoice = Voices.FirstOrDefault(v => v.Name == currentVoiceName)
                        ?? Voices.FirstOrDefault(v => v.Name == Se.Settings.Video.TextToSpeech.Voice)
                        ?? FirstOrdinaryVoice();
        IsVoiceCountVisible = Voices.Count > 0;
    }

    /// <summary>Whether the voice combo's "Rename voice..." applies to the current pick.</summary>
    public bool CanRenameSelectedVoice() => VoiceFileRename.CanRename(SelectedVoice);

    [RelayCommand]
    private async Task RenameVoice()
    {
        var engine = SelectedEngine;
        var voice = SelectedVoice;
        if (Window == null || engine == null || voice == null || !VoiceFileRename.CanRename(voice))
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<PromptTextBoxWindow, PromptTextBoxViewModel>(Window, vm =>
        {
            vm.Initialize(Se.Language.Video.TextToSpeech.RenameVoiceTitle, voice.Name, 400, 30, returnSubmits: true);
        });

        if (!result.OkPressed || string.IsNullOrWhiteSpace(result.Text) || result.Text.Trim() == voice.Name)
        {
            return;
        }

        var oldName = voice.Name;
        var newFileName = VoiceFileRename.Rename(voice, result.Text, out var error);
        if (newFileName == null)
        {
            await MessageBox.Show(
                Window,
                Se.Language.Video.TextToSpeech.RenameVoiceTitle,
                string.Format(Se.Language.Video.TextToSpeech.VoiceXCouldNotBeRenamedX, oldName, error),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        // The engines derive the shown name from the file name, so re-read the folder and
        // re-point everything that referenced the old name: the pick itself and any cast row.
        var newName = Path.GetFileNameWithoutExtension(newFileName).Replace('_', ' ');
        foreach (var mapping in _actorVoiceMappings)
        {
            if (mapping.VoiceName == oldName &&
                (string.IsNullOrEmpty(mapping.EngineName) || string.Equals(mapping.EngineName, engine.Name, StringComparison.OrdinalIgnoreCase)))
            {
                mapping.VoiceName = newName;
            }
        }

        if (Se.Settings.Video.TextToSpeech.Voice == oldName)
        {
            Se.Settings.Video.TextToSpeech.Voice = newName;
        }

        await RefreshVoices(engine);
        var renamed = Voices.FirstOrDefault(v => v.Name == newName);
        if (renamed != null)
        {
            SelectedVoice = renamed;
        }
    }

    [RelayCommand]
    private async Task DeleteVoice()
    {
        var engine = SelectedEngine;
        var voice = SelectedVoice;
        if (Window == null || engine == null || voice == null || !VoiceFileRename.CanRename(voice))
        {
            return;
        }

        var answer = await MessageBox.Show(
            Window,
            Se.Language.Video.TextToSpeech.DeleteVoiceTitle,
            string.Format(Se.Language.Video.TextToSpeech.DeleteVoiceXQuestion, voice.Name),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        if (!VoiceFileRename.Delete(voice, out var error))
        {
            await MessageBox.Show(
                Window,
                Se.Language.Video.TextToSpeech.DeleteVoiceTitle,
                string.Format(Se.Language.Video.TextToSpeech.VoiceXCouldNotBeDeletedX, voice.Name, error),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        // Cast rows that pointed at the deleted voice fall back to the global voice rather than
        // silently landing on whichever voice the engine lists first.
        foreach (var mapping in _actorVoiceMappings)
        {
            if (mapping.VoiceName == voice.Name &&
                (string.IsNullOrEmpty(mapping.EngineName) || string.Equals(mapping.EngineName, engine.Name, StringComparison.OrdinalIgnoreCase)))
            {
                mapping.VoiceName = string.Empty;
            }
        }

        if (Se.Settings.Video.TextToSpeech.Voice == voice.Name)
        {
            Se.Settings.Video.TextToSpeech.Voice = string.Empty;
        }

        await RefreshVoices(engine);
    }

    [RelayCommand]
    private async Task ShowEncodingSettings()
    {
        await _windowService.ShowDialogAsync<EncodingSettingsWindow, EncodingSettingsViewModel>(Window!, vm => { });
    }

    [RelayCommand]
    private async Task ShowBackgroundMusicSettings()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<BackgroundMusicWindow, BackgroundMusicViewModel>(Window, vm =>
        {
            vm.InitializeForTextToSpeech(_videoFileName, _backgroundMusic);
        });

        if (result.Generated != null)
        {
            _backgroundMusic = result.Generated;
        }

        if (result.OkPressed)
        {
            DoAddBackgroundMusic = true;
        }
    }

    private bool ShouldRemoveOriginalSpeech()
    {
        return Se.Settings.Video.TextToSpeech.RemoveOriginalSpeech &&
               DoGenerateVideoFile &&
               !string.IsNullOrEmpty(_videoFileName) &&
               File.Exists(_videoFileName);
    }

    private async Task<bool> EnsureSpeechRemovalInstalled()
    {
        var featureName = Se.Language.Video.TextToSpeech.RemoveOriginalSpeech;
        if (!await TtsVoiceInstaller.EnsureCrispAsrForSpeechRemoval(Window, _windowService, featureName))
        {
            return false;
        }

        if (Se.Settings.Video.TextToSpeech.RemoveOriginalSpeechFast)
        {
            return await SpeechIsolationModelDownload.EnsureModelDownloadedAsync(
                Window!, _windowService, new CrispAsrCohere(), HtDemucsModel.ToWhisperModel(), HtDemucsModel.DisplayName, featureName);
        }

        return await SpeechIsolationModelDownload.EnsureDownloadedAsync(Window!, _windowService, new CrispAsrCohere(), featureName);
    }

    /// <summary>
    /// The original sound of the video without its speech - music and sound effects only - as a
    /// 44.1 kHz stereo wav in <paramref name="workFolder"/>, or null when it could not be made.
    /// </summary>
    private async Task<string?> MakeSpeechFreeBackground(string workFolder, CancellationToken cancellationToken)
    {
        var fast = Se.Settings.Video.TextToSpeech.RemoveOriginalSpeechFast;
        var crispAsr = new CrispAsrCohere();
        var executable = crispAsr.GetExecutable();
        var modelFileName = crispAsr.GetModelForCmdLine(fast ? HtDemucsModel.FileName : SpeechIsolationModel.FileName);
        if (!File.Exists(executable) || !File.Exists(modelFileName))
        {
            return null;
        }

        var originalAudioFileName = Path.Combine(workFolder, "original.wav");
        await FfmpegGenerator.ExtractAudioForSeparation(_videoFileName, originalAudioFileName, _audioTrackFfIndex).StartAndWaitAsync(cancellationToken);
        if (!File.Exists(originalAudioFileName))
        {
            Se.WriteToolsLog($"TTS remove original speech: ffmpeg could not extract the audio of \"{_videoFileName}\"", true);
            return null;
        }

        var stems = fast ? HtDemucsModel.BackgroundStems : new[] { SpeechIsolationModel.BackgroundStem };
        var arguments = SpeechIsolationModel.BuildSeparateArguments(modelFileName, originalAudioFileName, workFolder, string.Join(",", stems));
        Se.WriteToolsLog($"{executable} {arguments}");

        // The separator's per-chunk lines on stderr are the only measure of how far it is - and
        // on a machine without a GPU it is minutes per minute of video (#15176). They drive the
        // percentage and the time-left estimate; the GPU path prints none and is quick. The
        // output is also kept: when the separator fails it is the only clue to why.
        var progress = new SpeechIsolationProgress(fast
            ? SpeechIsolationProgress.GetChunkCountFromWaveFile(originalAudioFileName, HtDemucsModel.ChunkSamples, HtDemucsModel.StrideSamples)
            : SpeechIsolationProgress.GetChunkCountFromWaveFile(originalAudioFileName));
        var separateLog = new StringBuilder();
        DataReceivedEventHandler onLine = (_, args) =>
        {
            if (string.IsNullOrWhiteSpace(args.Data))
            {
                return;
            }

            lock (separateLog)
            {
                separateLog.AppendLine(args.Data);
            }

            ReportSpeechRemovalProgress(progress, args.Data);
        };
        using var separateProcess = new Process
        {
            StartInfo = new ProcessStartInfo(executable, arguments)
            {
                WorkingDirectory = Path.GetDirectoryName(executable),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            }
        };
        separateProcess.OutputDataReceived += onLine;
        separateProcess.ErrorDataReceived += onLine;
        await separateProcess.StartAndWaitAsync(cancellationToken);

        var stemFileNames = stems.Select(stem => SpeechIsolationModel.GetStemFileName(originalAudioFileName, workFolder, stem)).ToList();
        if (separateProcess.ExitCode != 0 || !stemFileNames.All(File.Exists))
        {
            lock (separateLog)
            {
                Se.WriteToolsLog($"TTS remove original speech: separation failed with exit code {separateProcess.ExitCode}:{Environment.NewLine}{separateLog}", true);
            }

            return null;
        }

        if (stemFileNames.Count == 1)
        {
            return stemFileNames[0];
        }

        var backgroundFileName = Path.Combine(workFolder, "background.wav");
        using var mixProcess = FfmpegGenerator.MixStems(stemFileNames, backgroundFileName);
        await mixProcess.StartAndWaitAsync(cancellationToken);
        if (mixProcess.ExitCode != 0 || !File.Exists(backgroundFileName))
        {
            Se.WriteToolsLog($"TTS remove original speech: ffmpeg could not mix the stems (exit code {mixProcess.ExitCode})", true);
            return null;
        }

        return backgroundFileName;
    }

    private void ReportSpeechRemovalProgress(SpeechIsolationProgress progress, string? line)
    {
        if (!progress.TryUpdate(line) || progress.Fraction is not { } fraction)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (IsGenerating)
            {
                ProgressValue = fraction * 100.0;
            }
        });
    }

    private async Task<bool> EnsureBackgroundMusicInstalled()
    {
        var l = Se.Language.Video.BackgroundMusic;
        try
        {
            return await BackgroundMusicGenerator.EnsureInstalledAsync(
                Window!,
                _windowService,
                _aceStepDownloadService,
                () => ProgressText = l.DownloadingModel,
                new Progress<float>(p =>
                {
                    ProgressValue = p * 100.0;
                    ProgressText = $"{l.DownloadingModel} {Math.Floor(p * 100.0).ToString(CultureInfo.CurrentCulture)}%";
                }),
                _cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// Replaces the merged speech file with speech + generated music (looped to the video's length,
    /// or the speech's when there is no video) that dips under the voice. A failure here shows an
    /// error and keeps the speech-only file, so the synthesised lines are never lost.
    /// </summary>
    private async Task AddBackgroundMusicUnderSpeech(string speechFileName, CancellationToken cancellationToken)
    {
        var l = Se.Language.Video.BackgroundMusic;
        var settings = Se.Settings.Video.BackgroundMusic;
        var tempFolder = Path.Combine(Path.GetTempPath(), "SubtitleEdit-TtsMusic-" + Guid.NewGuid().ToString("N"));
        try
        {
            var prompt = settings.Prompt;
            if (string.IsNullOrWhiteSpace(prompt))
            {
                var preset = BackgroundMusicPreset.GetAll().FirstOrDefault(p => p.Key == settings.Preset && !p.IsCustom)
                             ?? BackgroundMusicPreset.GetAll().First(p => !p.IsCustom);
                prompt = preset.Prompt;
            }

            var speechSeconds = await Task.Run(() => FfmpegMediaInfo2.Parse(speechFileName).Duration?.TotalSeconds ?? 0, cancellationToken);
            var videoSeconds = 0.0;
            if (DoGenerateVideoFile && !string.IsNullOrEmpty(_videoFileName) && File.Exists(_videoFileName))
            {
                videoSeconds = await Task.Run(() => FfmpegMediaInfo2.Parse(_videoFileName).Duration?.TotalSeconds ?? 0, cancellationToken);
            }

            var target = Math.Max(speechSeconds, videoSeconds);
            if (target <= 0)
            {
                return;
            }

            var music = _backgroundMusic;
            if (music == null || !music.Matches(prompt, settings.Bpm, settings.GenerateSeconds, target))
            {
                ProgressText = l.GeneratingBackgroundMusicDotDotDot;
                ProgressValue = 0;
                var seed = settings.UseRandomSeed ? Random.Shared.NextInt64(1, int.MaxValue) : settings.Seed;
                var progress = new Progress<MusicGenerationProgress>(p =>
                {
                    ProgressValue = p.Percent;
                    ProgressText = $"{l.GeneratingBackgroundMusicDotDotDot} {Math.Floor(p.Percent).ToString(CultureInfo.CurrentCulture)}%";
                });
                music = await BackgroundMusicGenerator.GenerateAsync(prompt, settings.Bpm, settings.GenerateSeconds, target, seed, tempFolder, progress, cancellationToken);
                _backgroundMusic = music;
            }

            ProgressText = l.MixingBackgroundMusicDotDotDot;
            Directory.CreateDirectory(tempFolder);
            var musicFileName = Path.Combine(tempFolder, "music.wav");
            var mixedFileName = Path.Combine(tempFolder, "mixed.wav");
            var generated = music;
            await Task.Run(() => generated.Render(target).WritePcm16Wav(musicFileName), cancellationToken);
            await BackgroundMusicGenerator.MixUnderSpeechAsync(speechFileName, musicFileName, mixedFileName, settings.TextToSpeechMusicVolumePercent, cancellationToken);
            File.Move(mixedFileName, speechFileName, true);
            Se.WriteToolsLog($"TTS: background music mixed under \"{speechFileName}\" ({target:0.0} s, volume {settings.TextToSpeechMusicVolumePercent}%)");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Se.LogError(ex, "TTS: adding background music failed");
            if (Window != null)
            {
                await MessageBox.Show(Window, l.UnableToGenerateMusic, ex.Message, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempFolder))
                {
                    Directory.Delete(tempFolder, true);
                }
            }
            catch
            {
                // best effort
            }
        }
    }

    [RelayCommand]
    private async Task ShowAdvancedSettings()
    {
        await _windowService.ShowDialogAsync<AdvancedTtsSettingsWindow, AdvancedTtsSettingsViewModel>(Window!, vm =>
        {
            vm.IsEdgeTtsEngine = SelectedEngine is EdgeTts;
        });
    }

    [RelayCommand]
    private async Task Import()
    {
        if (Window == null)
        {
            return;
        }

        _cancellationTokenSource = new CancellationTokenSource();
        _cancellationToken = _cancellationTokenSource.Token;

        // The pattern must start with '*' as-is: passing "SubtitleEditTts.json" would get a "*."
        // prefix from PickOpenFile, and that pattern cannot match the exported file itself (Export
        // writes exactly "SubtitleEditTts.json"), hiding it in SE's own open dialog (#12093).
        var fileName = await _fileHelper.PickOpenFile(Window, "Open SubtitleEditTts.json file", "TTS json files", "*SubtitleEditTts.json");
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        await using var stream = File.OpenRead(fileName);
        var importExport = await JsonSerializer.DeserializeAsync<TtsImportExport>(stream, cancellationToken: _cancellationToken);
        if (importExport == null)
        {
            var answer = await MessageBox.Show(
                Window,
                Se.Language.Video.TextToSpeech.Title,
                Se.Language.General.NothingToImport,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);

            return;
        }

        // Restore the cast that travelled with the export so re-generating uses the same voices.
        if (importExport.ActorVoiceMappings != null && importExport.ActorVoiceMappings.Count > 0)
        {
            _actorVoiceMappings.Clear();
            _actorVoiceMappings.AddRange(importExport.ActorVoiceMappings);
            foreach (var mapping in _actorVoiceMappings)
            {
                RestoreEngine(mapping.EngineName);
            }
        }

        // Resolve each line's Voice against the engine that *generated* it (per-line
        // EngineName), not the currently selected engine — otherwise cast lines from another
        // engine would land with Voice = null and click-to-sync/regenerate would break. Load
        // each distinct engine's voice list once and reuse it for every line referencing that
        // engine.
        var voicesByEngine = new Dictionary<string, Voice[]>(StringComparer.OrdinalIgnoreCase);
        var engineNames = importExport.Items
            .Select(i => i.EngineName ?? string.Empty)
            .Where(n => !string.IsNullOrEmpty(n))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var engineName in engineNames)
        {
            var matchingEngine = RestoreEngine(engineName);
            if (matchingEngine == null)
            {
                continue;
            }
            try
            {
                voicesByEngine[engineName] = await matchingEngine.GetVoices(string.Empty);
            }
            catch (Exception ex)
            {
                SeLogger.Error(ex, $"Import: loading voices for engine '{engineName}' failed — lines using it will fall back to the global voice list.");
            }
        }

        var stepResults = new List<TtsStepResult>();
        var jsonFolder = Path.GetDirectoryName(fileName) ?? string.Empty;
        for (var index = 0; index < importExport.Items.Count; index++)
        {
            var item = importExport.Items[index];
            var paragraph = new Paragraph(item.Text, item.StartMs, item.EndMs) { Number = index + 1 };
            Voice? voice = null;
            if (!string.IsNullOrEmpty(item.EngineName)
                && voicesByEngine.TryGetValue(item.EngineName, out var perEngineVoices))
            {
                voice = perEngineVoices.FirstOrDefault(v => string.Equals(v.Name, item.VoiceName, StringComparison.OrdinalIgnoreCase));
            }

            // A cloned voice that is not in the engine's voice list - the per-line "clone from
            // video" cuts one reference per line and never imports any of them - is rebuilt from
            // the recording the export copied along. Without this the line came back voice-less,
            // and regenerating it either spoke in whatever voice happened to be selected or failed
            // outright with "Voice is not an OmniVoice" (#14095).
            voice ??= RebuildClonedVoice(item, jsonFolder);

            voice ??= Voices.FirstOrDefault(v => v.Name == item.VoiceName);
            stepResults.Add(new TtsStepResult
            {
                Text = item.Text,
                SpokenText = item.SpokenText,
                CurrentFileName = ResolveImportedAudioFileName(item.AudioFileName, jsonFolder),
                Paragraph = paragraph,
                SpeedFactor = item.SpeedFactor <= 0 ? 1.0f : item.SpeedFactor,
                Voice = voice,
                // Restore the per-line engine snapshot so the review window's click-to-sync
                // (and any future regeneration) can recover the exact engine/model/instruction
                // each line was produced with.
                EngineName = item.EngineName ?? string.Empty,
                Model = item.Model ?? string.Empty,
                Instruction = item.Instruction ?? string.Empty,
                Include = item.Include,
            });
        }

        // Prefer the video referenced in the imported JSON — the user is reopening that specific
        // TTS session and the main TTS window may have been opened without a video at all.
        var videoFileNameForReview = !string.IsNullOrEmpty(importExport.VideoFileName) && File.Exists(importExport.VideoFileName)
            ? importExport.VideoFileName
            : _videoFileName;
        if (string.IsNullOrEmpty(_videoFileName) && !string.IsNullOrEmpty(videoFileNameForReview))
        {
            _videoFileName = videoFileNameForReview;
        }

        // The review window needs at least one engine to offer regeneration; an empty global
        // voice list is fine (each imported line resolved its own engine's voices above, and
        // the review window guards regenerate on a missing voice) - blocking on it rejected
        // perfectly reviewable sessions whenever the *selected* engine's voice load failed.
        if (Engines.Count == 0)
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Error,
                Se.Language.Video.TextToSpeech.NoUsableTtsEngines,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        // Try to populate _wavePeakData synchronously from the on-disk cache (fast, no ffmpeg).
        // If the cache miss, GenerateWavePeaksIfNeededAsync below kicks off a background ffmpeg
        // job and pushes the result into the review VM once ready.
        var peaksForReview = TryLoadWavePeaksFromDisk(videoFileNameForReview) ?? _wavePeakData;

        var result = await _windowService.ShowDialogAsync<ReviewSpeechWindow, ReviewSpeechViewModel>(Window, vm =>
        {
            vm.Initialize(
                stepResults.ToArray(),
                Engines.ToArray(),
                SelectedEngine ?? Engines.First(),
                Voices.ToArray(),
                SelectedVoice ?? Voices.FirstOrDefault(),
                Languages.ToArray(),
                SelectedLanguage,
                videoFileNameForReview,
                // Scratch folder for regenerate intermediates - NOT the imported JSON's folder:
                // using that folder filled the user's own export folder with GUID-named temp
                // wavs on every regenerate (#12093). The run folder the fresh Generate flow uses,
                // so these intermediates get swept on close like the rest (#13332).
                _waveFolder,
                peaksForReview);
            // Forward the imported cast so a subsequent Export round-trips the mappings instead
            // of writing ActorVoiceMappings = [] back to SubtitleEditTts.json.
            vm.ActorVoiceMappings.AddRange(_actorVoiceMappings);
            vm.SubtitleFileName = GetLoadedSubtitleFileName();
            // So a regenerate that has to cut its own reference clip transcribes it with what the
            // video says, not with the translation being dubbed over it.
            vm.ReferenceTextOf = GetSpokenTextInVideo;
            vm.AudioTrackFfIndex = videoFileNameForReview == _videoFileName ? _audioTrackFfIndex : -1;

            if (peaksForReview == null || peaksForReview.Peaks.Count == 0)
            {
                _ = GenerateWavePeaksIfNeededAsync(videoFileNameForReview, vm);
            }
        });

        // OK means "publish": run the same merge/add-to-video tail as the generate pipeline.
        // This result used to be discarded, so OK after an import behaved exactly like Cancel -
        // no merged wav, no dialog, nothing (#12093).
        if (result.OkPressed)
        {
            // Text edits from an imported session can also apply to the open subtitle - the
            // time-code matching in the main window simply won't find a line when the imported
            // session belongs to a different subtitle.
            CollectReviewTextChanges(result.TextChanges);

            // Enter the same visible "generating" state as a fresh Generate run - progress bar,
            // status text and a working Cancel button. Without this the merge ran with the
            // window looking completely idle, giving no sign anything was happening (#12093).
            ProgressValue = 0;
            ProgressText = string.Empty;
            ProgressPercentText = string.Empty;
            ProgressEtaText = string.Empty;
            IsGenerating = true;
            ProgressOpacity = 1.0;

            try
            {
                await MergeAndAddToVideo(result.StepResults);
            }
            catch (OperationCanceledException)
            {
                ResetGeneratingUiState();
            }
            catch (Exception ex)
            {
                SeLogger.Error(ex, "Text-to-speech: merging imported audio segments failed");
                Se.WriteToolsLog("Text-to-speech: merging imported audio segments failed: " + ex, true);
                ResetGeneratingUiState();

                await MessageBox.Show(
                    Window,
                    Se.Language.General.Error,
                    string.Format(Se.Language.Video.TextToSpeech.MergingAudioSegmentsFailedX, ex.Message) + Environment.NewLine + Environment.NewLine + Se.Language.General.SeeErrorLogForDetails,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }

    /// <summary>
    /// The voice an imported line clones from, rebuilt from the reference recording that travelled
    /// with the export. Null when the line's voice clones from nothing, when the recording is not
    /// there, or when its engine cannot be given a recording directly.
    /// </summary>
    private Voice? RebuildClonedVoice(TtsImportExportItem item, string jsonFolder)
    {
        if (string.IsNullOrEmpty(item.VoiceFileName) || string.IsNullOrEmpty(item.EngineName))
        {
            return null;
        }

        var engine = Engines.FirstOrDefault(e => string.Equals(e.Name, item.EngineName, StringComparison.OrdinalIgnoreCase));
        if (engine == null)
        {
            return null;
        }

        var clipFileName = ResolveImportedAudioFileName(item.VoiceFileName, jsonFolder);
        return File.Exists(clipFileName)
            ? PerLineVoiceClone.MakeVoiceForClip(engine, clipFileName, item.VoiceName)
            : null;
    }

    /// <summary>
    /// Resolves an imported item's audio file. New exports store just the file name (resolved
    /// against the JSON's own folder, so the export folder can be moved or shared); older exports
    /// stored absolute paths - honored when they still exist, otherwise the same name is tried
    /// next to the JSON.
    /// </summary>
    private static string ResolveImportedAudioFileName(string? audioFileName, string jsonFolder)
    {
        if (string.IsNullOrEmpty(audioFileName))
        {
            return string.Empty;
        }

        // A Windows path is not recognized as rooted on Unix ("C:\...", "\\server\share\...",
        // "\folder\..."), so Path.IsPathRooted alone let legacy Windows exports opened on
        // macOS/Linux fall through to a garbage jsonFolder + "C:\..." combine - skipping the
        // sibling retry that would find the file. New-format exports store bare file names
        // (never containing a backslash), so any backslash marks a legacy Windows path.
        var isLegacyWindowsPath = audioFileName.Contains('\\');

        if (Path.IsPathRooted(audioFileName) || isLegacyWindowsPath)
        {
            if (File.Exists(audioFileName))
            {
                return audioFileName;
            }

            // Path.GetFileName does not treat '\' as a separator on Unix - split on both.
            var separatorIndex = Math.Max(audioFileName.LastIndexOf('\\'), audioFileName.LastIndexOf('/'));
            var name = separatorIndex >= 0 ? audioFileName.Substring(separatorIndex + 1) : audioFileName;
            var siblingFileName = Path.Combine(jsonFolder, name);
            return File.Exists(siblingFileName) ? siblingFileName : audioFileName;
        }

        return Path.Combine(jsonFolder, audioFileName);
    }

    private static WavePeakData2? TryLoadWavePeaksFromDisk(string videoFileName)
    {
        if (string.IsNullOrEmpty(videoFileName) || !File.Exists(videoFileName))
        {
            return null;
        }

        try
        {
            var peakWaveFileName = WavePeakGenerator2.GetPeakWaveFileName(videoFileName);
            if (File.Exists(peakWaveFileName))
            {
                return WavePeakData2.FromDisk(peakWaveFileName);
            }
        }
        catch (Exception ex)
        {
            SeLogger.Error(ex, $"Failed to load cached wave peaks for '{videoFileName}'");
        }

        return null;
    }

    // Background peak generation for imported TTS sessions. The review window opens immediately
    // with a blank waveform; when ffmpeg finishes, the resulting peaks are pushed into the VM
    // and the AudioVisualizer's WavePeaks binding picks them up.
    private static async Task GenerateWavePeaksIfNeededAsync(string videoFileName, ReviewSpeechViewModel reviewVm)
    {
        if (string.IsNullOrEmpty(videoFileName) || !File.Exists(videoFileName))
        {
            return;
        }

        if (!FfmpegHelper.IsFfmpegInstalled())
        {
            return;
        }

        var tempWaveFileName = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.wav");
        try
        {
            var peakWaveFileName = WavePeakGenerator2.GetPeakWaveFileName(videoFileName);

            using (var process = WaveFileExtractor.GetCommandLineProcess(
                videoFileName,
                -1,
                tempWaveFileName,
                "acodec=s16l",
                out _))
            {
                process.Start();
                await process.WaitForExitAsync();
                if (process.ExitCode != 0)
                {
                    SeLogger.Error($"ffmpeg exited with code {process.ExitCode} extracting wave for TTS review: '{videoFileName}'");
                    return;
                }
            }

            if (!File.Exists(tempWaveFileName))
            {
                return;
            }

            WavePeakData2? peaks;
            using (var waveFile = new WavePeakGenerator2(tempWaveFileName))
            {
                // Cached as the main window's waveform, so on its timeline (#16966).
                peaks = waveFile.GeneratePeaks(WaveFileExtractor.GetTimelineOffsetMilliseconds(videoFileName), peakWaveFileName);
            }

            if (peaks != null)
            {
                await Dispatcher.UIThread.InvokeAsync(() => reviewVm.WavePeakData = peaks);
            }
        }
        catch (Exception ex)
        {
            SeLogger.Error(ex, $"Background wave-peak generation failed for '{videoFileName}'");
        }
        finally
        {
            try { File.Delete(tempWaveFileName); } catch { /* best effort */ }
        }
    }

    // OK closes the window accepting the session's subtitle changes: the main window then
    // applies merged lines and review text edits (MergedSubtitle/ReviewTextChanges) to the
    // open subtitle. Cancel (or Escape / title-bar close) discards them.
    //
    // Every step is guarded and logged: a report of the whole app dying on OK (#12626) could
    // not be tied to any step here, so nothing in the close path may throw its way out of the
    // command, and the tools-log breadcrumbs bisect where a hard (native) crash happens.
    [RelayCommand]
    private void Ok()
    {
        Se.WriteToolsLog("TTS window: OK clicked - closing");

        try
        {
            SaveSettings();
        }
        catch (Exception ex)
        {
            SeLogger.Error(ex, "TTS window: saving settings on OK failed");
        }

        try
        {
            _cancellationTokenSource.Cancel();
        }
        catch (Exception ex)
        {
            // Cancel() runs registered callbacks synchronously - a throwing callback lands here.
            SeLogger.Error(ex, "TTS window: cancelling the pipeline token on OK failed");
        }

        IsGenerating = false;
        ProgressOpacity = 0;
        OkPressed = true;

        // Tear the preview player down here, before the window starts closing, so libmpv's
        // native teardown is never concurrent with Avalonia's window teardown (#13376).
        DisposePreviewPlayer();

        Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        // During a run: stop the pipeline but keep the window open (same as Escape), so the
        // user can adjust settings and generate again.
        if (IsGenerating)
        {
            Se.WriteToolsLog("TTS window: Cancel clicked during generation - stopping pipeline");
            try
            {
                _cancellationTokenSource.Cancel();
            }
            catch (Exception ex)
            {
                SeLogger.Error(ex, "TTS window: cancelling the running pipeline failed");
            }

            IsGenerating = false;
            ProgressOpacity = 0;
            return;
        }

        // Idle: close without applying anything to the main window (OkPressed stays false).
        Se.WriteToolsLog("TTS window: Cancel clicked - closing");
        Close();
    }

    private void Close()
    {
        Dispatcher.UIThread.Post(CloseWindowSafely);
    }

    /// <summary>
    /// Closes the window without letting a failure escape, for every path that closes the TTS
    /// window (#12626). An exception thrown out of a dispatcher callback is unhandled and takes
    /// the whole process down, which is what the crash report shows for the OK button:
    /// <c>Window.CloseInternal()</c> under the <c>Close</c> command's dispatcher lambda. #12628
    /// guarded the steps inside the close sequence; this guards the close call itself.
    /// <para>
    /// Caveat: this can only contain a <em>managed</em> exception. The reporter's Event Viewer
    /// entry is an access violation (<c>c0000005</c> in coreclr.dll), which no catch block can
    /// intercept - if that is the real fault, the crash needs a different root cause.
    /// </para>
    /// </summary>
    private void CloseWindowSafely()
    {
        try
        {
            // Breadcrumb on both sides of Close(): the reported hard crash (#13567) is a native
            // access violation inside Window.Close() that no catch can see, so a tools log that
            // ends between these two lines pinpoints it.
            Se.WriteToolsLog("TTS window: calling Window.Close()");
            Window?.Close();
            Se.WriteToolsLog("TTS window: Window.Close() returned");
        }
        catch (Exception ex)
        {
            SeLogger.Error(ex, "TTS window: Window.Close() failed");
            Se.WriteToolsLog("TTS window: Window.Close() failed: " + ex, true);
        }
    }

    /// <summary>
    /// Drops the voice-preview player and destroys its mpv core on a worker thread.
    /// <para>
    /// <c>mpv_terminate_destroy</c> blocks until every mpv worker has exited and runs libmpv's
    /// native win32/audio deinit, so it must not run on the UI thread while a window is closing:
    /// doing it inline in <c>OnClosing</c> left <c>Window.CloseInternal()</c> to make its next COM
    /// call (<c>IFrameworkInputPane.Unadvise</c>) into an apartment libmpv's teardown had already
    /// disturbed - an access violation no catch block can intercept (#13376, same crash reported
    /// as #12626). Same reasoning as <c>VideoPlayerControl.CloseAndDisposePlayer</c> (#11176).
    /// </para>
    /// Safe to call more than once - the second call finds no player and does nothing.
    /// </summary>
    private void DisposePreviewPlayer()
    {
        LibMpvDynamicPlayer? player;
        lock (_playLock)
        {
            player = _mpvContext;
            _mpvContext = null;
        }

        if (player == null)
        {
            return;
        }

        Se.WriteToolsLog("TTS window: disposing audio preview player (mpv) on worker thread");
        Task.Run(() =>
        {
            try
            {
                // Stop first so the core tears down from an idle state instead of mid-playback.
                player.Stop();
                player.Dispose();
                Se.WriteToolsLog("TTS window: audio preview player (mpv) destroyed");
            }
            catch (Exception ex)
            {
                SeLogger.Error(ex, "TTS window: disposing the audio preview player failed");
            }
        });
    }

    private async Task PlayAudio(string fileName)
    {
        DisposePreviewPlayer();

        LibMpvDynamicPlayer player;
        lock (_playLock)
        {
            player = new LibMpvDynamicPlayer();
            player.LoadLib(); // core not initialized"
            var err = player.Initialize();
            if (err < 0)
            {
                throw new InvalidOperationException($"Failed to initialize mpv: {player.GetErrorString(err)}");
            }

            _mpvContext = player;
        }

        // Through the local: a close running now can null the field out from under us.
        await player.LoadAudio(fileName);
    }

    private async Task<bool> IsEngineInstalled(ITtsEngine engine)
    {
        return await TtsEngineInstaller.EnsureEngineInstalled(engine, Window, _windowService, SelectedRegion, SelectedModel, ApiKey, KeyFile, () => RefreshVoices(engine));
    }

    private async Task MergeAndAddToVideo(TtsStepResult[] fixSpeedResult)
    {
        // Merge audio paragraphs
        var mergedAudioFileName = await MergeAudioParagraphs(fixSpeedResult, _cancellationToken);
        if (string.IsNullOrEmpty(mergedAudioFileName))
        {
            ResetGeneratingUiState();
            return;
        }

        // Save dialog with the subtitle's name as the default, instead of a folder picker plus
        // a silently chosen name. The old exists-check fallback chain (video name -> subtitle
        // name -> GUID) gave repeated exports to the same folder a different name every run,
        // ending in a bare GUID (#12093). The native dialog owns the overwrite confirmation.
        var audioFileName = await _fileHelper.PickSaveFile(Window!, ".wav", GetSuggestedMergedAudioFileName(), Se.Language.General.SaveFileAsTitle);
        if (string.IsNullOrEmpty(audioFileName))
        {
            ResetGeneratingUiState();
            return;
        }
        var outputFolder = Path.GetDirectoryName(audioFileName)!;

        File.Move(mergedAudioFileName, audioFileName, true);
        Se.WriteToolsLog($"TTS merge done: wrote \"{audioFileName}\"");

        if (DoAddBackgroundMusic)
        {
            try
            {
                await AddBackgroundMusicUnderSpeech(audioFileName, _cancellationToken);
            }
            catch (OperationCanceledException)
            {
                ResetGeneratingUiState();
                return;
            }
        }

        await HandleAddToVideo(audioFileName, outputFolder, _cancellationToken);

        ResetGeneratingUiState();
    }

    private async Task HandleAddToVideo(string mergedAudioFileName, string outputFolder, CancellationToken cancellationToken)
    {
        if (DoGenerateVideoFile && !string.IsNullOrEmpty(_videoFileName))
        {
            var outputFileName = await AddAudioToVideoFile(mergedAudioFileName, outputFolder, cancellationToken);
            if (!string.IsNullOrEmpty(outputFileName) && Window != null)
            {
                await _windowService.ShowDialogAsync<PromptFileSavedWindow, PromptFileSavedViewModel>(Window, vm =>
                {
                    vm.Initialize(
                        Se.Language.General.VideoFileGenerated,
                        string.Format(Se.Language.General.VideoFileGeneratedX, outputFileName),
                        outputFileName,
                        true,
                        true);
                });
            }
        }
        else if (Window != null)
        {
            // The bare-audio ending used to pop the output folder with no in-app confirmation at
            // all - the saved-file prompt confirms the wav and offers show-in-folder/play instead.
            await _windowService.ShowDialogAsync<PromptFileSavedWindow, PromptFileSavedViewModel>(Window, vm =>
            {
                vm.Initialize(
                    Se.Language.General.AudioFileSaved,
                    string.Format(Se.Language.General.FileSavedToX, mergedAudioFileName),
                    mergedAudioFileName,
                    true,
                    true);
            });
        }
    }

    private async Task<string?> AddAudioToVideoFile(string audioFileName, string outputFolder, CancellationToken cancellationToken)
    {
        var videoExt = ".mkv";
        if (_videoFileName.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
        {
            videoExt = ".mp4";
        }

        ProgressText = Se.Language.Video.TextToSpeech.AddingAudioToVideoFileDotDotDot;
        var outputFileName = FileNameLengthHelper.Combine(outputFolder, Path.GetFileNameWithoutExtension(audioFileName), videoExt);

        // Never let the output collide with the source video: picking the video's own folder as
        // the output folder can make the paths identical, and ffmpeg runs with -y - depending on
        // the build that either aborts or *truncates the user's source video* before reading it.
        if (string.Equals(Path.GetFullPath(outputFileName), Path.GetFullPath(_videoFileName), StringComparison.OrdinalIgnoreCase) ||
            (Path.GetFileName(outputFileName) != Path.GetFileNameWithoutExtension(audioFileName) + videoExt && Path.Exists(outputFileName)))
        {
            outputFileName = MediaOutputPath.Available(outputFolder, Path.GetFileNameWithoutExtension(audioFileName), "_tts", videoExt);
        }

        var useCustomAudioEncoding = !string.IsNullOrEmpty(Se.Settings.Video.TextToSpeech.CustomAudioEncoding);
        var audioEncoding = Se.Settings.Video.TextToSpeech.CustomAudioEncoding;
        if (string.IsNullOrWhiteSpace(audioEncoding) || !useCustomAudioEncoding)
        {
            audioEncoding = string.Empty;
        }

        bool? stereo = null;
        if (Se.Settings.Video.TextToSpeech.CustomAudioStereo && useCustomAudioEncoding)
        {
            stereo = true;
        }

        var ducking = Se.Settings.Video.TextToSpeech.AudioDuckingEnabled;
        var duckingVolume = Se.Settings.Video.TextToSpeech.AudioDuckingOriginalVolume;

        // The separation works in 44.1 kHz stereo - over a gigabyte of wav for a feature film -
        // so its files get a folder of their own that is gone as soon as the video is written.
        string? separationFolder = null;
        var ffmpegOutput = new FfmpegOutputTail();
        var ffmpegExitCode = 0;
        // Skip the progress lines, or a long run leaves only those in the log and pushes out the
        // warnings that explain a bad result (e.g. "Non-monotonic DTS" where the video stopped).
        DataReceivedEventHandler ffmpegOutputHandler = (_, e) =>
        {
            var line = e.Data?.TrimStart();
            if (!string.IsNullOrEmpty(line) && !line.StartsWith("frame=", StringComparison.Ordinal) && !line.StartsWith("size=", StringComparison.Ordinal))
            {
                ffmpegOutput.Add(e.Data!);
            }
        };
        try
        {
            string? backgroundFileName = null;
            if (ShouldRemoveOriginalSpeech())
            {
                ProgressText = Se.Language.Video.TextToSpeech.RemovingOriginalSpeech;
                ProgressValue = 0; // a stage of its own: the bar and the time-left estimate restart here
                separationFolder = Path.Combine(Path.GetTempPath(), "se-tts-separation-" + Guid.NewGuid());
                Directory.CreateDirectory(separationFolder);
                backgroundFileName = await MakeSpeechFreeBackground(separationFolder, cancellationToken);
                if (backgroundFileName == null)
                {
                    Se.WriteToolsLog(Se.Language.Video.TextToSpeech.RemoveOriginalSpeechFailed, true);
                }

                ProgressText = Se.Language.Video.TextToSpeech.AddingAudioToVideoFileDotDotDot;
            }

            // With the speech gone there is nothing left for the new speech to compete with, so
            // the music and effects play at full volume unless ducking asks for less.
            using var addAudioProcess = backgroundFileName != null
                ? FfmpegGenerator.AddAudioTrackWithBackground(_videoFileName, backgroundFileName, audioFileName, outputFileName, audioEncoding, stereo, ducking ? duckingVolume : 100, ffmpegOutputHandler)
                : ducking
                    ? FfmpegGenerator.AddAudioTrackWithDucking(_videoFileName, audioFileName, outputFileName, audioEncoding, stereo, duckingVolume, ffmpegOutputHandler, _audioTrackFfIndex)
                    : FfmpegGenerator.AddAudioTrack(_videoFileName, audioFileName, outputFileName, audioEncoding, stereo, ffmpegOutputHandler);
            await addAudioProcess.StartAndWaitAsync(cancellationToken);
            ffmpegExitCode = addAudioProcess.ExitCode;
        }
        finally
        {
            if (separationFolder != null)
            {
                try
                {
                    Directory.Delete(separationFolder, true);
                }
                catch
                {
                    // ignore
                }
            }
        }

        ProgressText = string.Empty;

        // ffmpeg failures (bad custom encoding string, codec/container mismatch, ...) used to go
        // unnoticed here, and the caller then showed "Video file generated" for a file that does
        // not exist. Verify the output and report instead.
        if (!File.Exists(outputFileName) || new FileInfo(outputFileName).Length == 0)
        {
            SeLogger.Error($"TextToSpeech: adding audio to video failed - no output produced (encoding=\"{audioEncoding}\", ducking={Se.Settings.Video.TextToSpeech.AudioDuckingEnabled}, exit code {ffmpegExitCode}){Environment.NewLine}{ffmpegOutput}");
            Se.WriteToolsLog($"TTS add-to-video failed: ffmpeg produced no output for \"{outputFileName}\" (encoding=\"{audioEncoding}\", ducking={Se.Settings.Video.TextToSpeech.AudioDuckingEnabled})", true);
            if (Window != null)
            {
                await MessageBox.Show(
                    Window,
                    Se.Language.General.Error,
                    Se.Language.Video.TextToSpeech.AddingAudioTrackFailed + Environment.NewLine + Environment.NewLine + Se.Language.General.SeeErrorLogForDetails,
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }

            return null;
        }

        if (ffmpegExitCode != 0)
        {
            SeLogger.Error($"TextToSpeech: ffmpeg exited with code {ffmpegExitCode} while adding audio to \"{outputFileName}\"{Environment.NewLine}{ffmpegOutput}");
        }

        await WarnIfVideoTruncated(outputFileName, ffmpegOutput, cancellationToken);

        return outputFileName;
    }

    /// <summary>
    /// The video is stream-copied, and on some sources ffmpeg stops copying it early while the new
    /// audio runs to the end - the picture then freezes after a minute (#15265). The container
    /// still reports the full length, so compare the video streams themselves.
    /// </summary>
    private async Task WarnIfVideoTruncated(string outputFileName, FfmpegOutputTail ffmpegOutput, CancellationToken cancellationToken)
    {
        ProgressText = Se.Language.Video.TextToSpeech.AddingAudioToVideoFileDotDotDot;
        var sourceSeconds = await VideoStreamDuration.GetSecondsAsync(_videoFileName, cancellationToken);
        var outputSeconds = sourceSeconds == null ? null : await VideoStreamDuration.GetSecondsAsync(outputFileName, cancellationToken);
        ProgressText = string.Empty;
        if (sourceSeconds == null || outputSeconds == null || !VideoStreamDuration.IsTruncated(sourceSeconds.Value, outputSeconds.Value))
        {
            return;
        }

        var source = TimeSpan.FromSeconds(sourceSeconds.Value);
        var output = TimeSpan.FromSeconds(outputSeconds.Value);
        SeLogger.Error($"TextToSpeech: video stream in \"{outputFileName}\" is {output:hh\\:mm\\:ss\\.fff} long, source \"{_videoFileName}\" is {source:hh\\:mm\\:ss\\.fff}{Environment.NewLine}{ffmpegOutput}");
        if (Window != null)
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Warning,
                string.Format(Se.Language.Video.TextToSpeech.VideoTruncatedWarning, FormatDuration(output), FormatDuration(source)),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private static string FormatDuration(TimeSpan duration)
    {
        return duration.TotalHours >= 1 ? duration.ToString(@"h\:mm\:ss") : duration.ToString(@"m\:ss");
    }

    // Merged track format: what the old ffmpeg amix chain produced - 44.1 kHz (its anullsrc
    // base) and mono (its aevalsrc pad), stereo only with the custom-encoding stereo setting.
    private const int MergeSampleRate = 44100;

    private async Task<string?> MergeAudioParagraphs(TtsStepResult[] previousStepResult, CancellationToken cancellationToken)
    {
        // No engine/voice needed here - each step result carries its own audio file. An
        // engine/voice null-guard used to silently abort the merge for imported sessions
        // whose selected engine had no loadable voice list ("OK does nothing", #12093).
        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        var forceStereo = Se.Settings.Video.TextToSpeech.CustomAudioStereo &&
                          !string.IsNullOrEmpty(Se.Settings.Video.TextToSpeech.CustomAudioEncoding);
        var channels = forceStereo ? 2 : 1;

        ProgressText = Se.Language.Video.TextToSpeech.PreparingMergeDotDotDot;
        ProgressValue = 0;

        var mergedFileName = GetUniqueWaveFolderFileName("merged", ".wav");
        var rawFileName = GetUniqueWaveFolderFileName("merge_segment", ".raw");

        // One silent base track, and each segment added into just its own region (#16767). The
        // old chain re-read and re-wrote the whole full-length track per line through ffmpeg
        // amix, so a 2-hour, 1,500-line project wrote terabytes to temp and took hours.
        var mixer = new PcmWaveMixer(mergedFileName, MergeSampleRate, channels, GetMergeDurationSeconds(previousStepResult));
        var completed = false;
        try
        {
            for (var index = 0; index < previousStepResult.Length; index++)
            {
                ProgressText = string.Format(Se.Language.Video.TextToSpeech.MergingAudioSegmentXOfY, index + 1, previousStepResult.Length);

                var item = previousStepResult[index];

                // Upstream steps can drop a segment's audio (failed generation kept by the user,
                // deleted files in an imported session). Leave silence for it instead of feeding
                // ffmpeg a nonexistent input.
                if (string.IsNullOrEmpty(item.CurrentFileName) || !File.Exists(item.CurrentFileName))
                {
                    Se.WriteToolsLog($"TTS merge: segment {index + 1} has no audio file - leaving silence", true);
                    continue;
                }

                // ffmpeg still does the decoding, resampling and channel mapping, so every
                // engine's output format works - but only over this segment's few seconds.
                DeleteFileNoError(rawFileName);
                var decodeProcess = FfmpegGenerator.DecodeToRawPcm(item.CurrentFileName, rawFileName, MergeSampleRate, channels);
                await decodeProcess.StartAndWaitAsync(cancellationToken);

                // A failed segment stops the merge with an error instead of silently leaving a
                // hole that only surfaces far downstream.
                if (!File.Exists(rawFileName) || new FileInfo(rawFileName).Length == 0)
                {
                    SeLogger.Error($"TextToSpeech: merging segment {index + 1} produced no output (input=\"{item.CurrentFileName}\")");
                    Se.WriteToolsLog($"TTS merge: segment {index + 1} failed - ffmpeg produced no output for \"{item.CurrentFileName}\"", true);
                    await Dispatcher.UIThread.InvokeAsync(async () =>
                    {
                        if (Window != null)
                        {
                            await MessageBox.Show(
                                Window,
                                Se.Language.General.Error,
                                string.Format(Se.Language.Video.TextToSpeech.MergingAudioFailedAtSegmentX, index + 1) + Environment.NewLine + Environment.NewLine + Se.Language.General.SeeErrorLogForDetails,
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Error);
                        }
                    });
                    return null;
                }

                var pcm = await File.ReadAllBytesAsync(rawFileName, cancellationToken);
                mixer.Mix(item.Paragraph.StartTime.TotalSeconds, pcm);

                ProgressValue = (double)(index + 1) / previousStepResult.Length * 100.0;
            }

            mixer.Complete();
            completed = true;
            ProgressValue = 100;

            // The fully merged track (or the bare silence track if every segment was skipped -
            // still a valid, if empty, result the user gets told about via the forced
            // tools-log entries above).
            return mergedFileName;
        }
        catch (OperationCanceledException)
        {
            ProgressText = Se.Language.General.Cancelled;
            return null;
        }
        finally
        {
            mixer.Dispose();
            DeleteFileNoError(rawFileName);
            if (!completed)
            {
                DeleteFileNoError(mergedFileName);
            }
        }
    }

    private string GetUniqueWaveFolderFileName(string baseName, string extension)
    {
        var fileName = Path.Combine(_waveFolder, baseName + extension);
        return File.Exists(fileName)
            ? Path.Combine(_waveFolder, $"{baseName}_{Guid.NewGuid()}{extension}")
            : fileName;
    }

    private static void DeleteFileNoError(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch
        {
            // ignored
        }
    }

    private double GetMergeDurationSeconds(TtsStepResult[] stepResults)
    {
        var durationInSeconds = 10d;
        if (_mediaInfo != null)
        {
            durationInSeconds = _mediaInfo.Duration.TotalSeconds;
        }
        else if (_subtitle.Paragraphs.Count > 0)
        {
            durationInSeconds = _subtitle.Paragraphs.Max(p => p.EndTime.TotalSeconds);
        }

        // An imported session can outlast the subtitle currently open in the main window (or
        // there may be no video at all) - the silence base track must cover every segment being
        // merged. (A segment running past it still extends the track rather than being cut.)
        if (stepResults.Length > 0)
        {
            durationInSeconds = Math.Max(durationInSeconds, stepResults.Max(r => r.Paragraph.EndTime.TotalSeconds));
        }

        return durationInSeconds;
    }

    /// <summary>
    /// Default name offered in the merged-wav save dialog: the subtitle's own name (what the
    /// user asked for in #12093), the video's name when the subtitle is unsaved, and a generic
    /// name as the last resort. Returns a full path when the source's folder is known, so the
    /// dialog also starts in that folder.
    /// </summary>
    private string GetSuggestedMergedAudioFileName()
    {
        var subtitleFileName = GetLoadedSubtitleFileName();
        var sourceFileName = !string.IsNullOrEmpty(subtitleFileName)
            ? subtitleFileName
            : _videoFileName;
        if (string.IsNullOrEmpty(sourceFileName))
        {
            return "SubtitleEditTts.wav";
        }

        var folder = Path.GetDirectoryName(sourceFileName);
        var name = FileNameLengthHelper.Fit(Path.GetFileNameWithoutExtension(sourceFileName), ".wav");
        return string.IsNullOrEmpty(folder) ? name : Path.Combine(folder, name);
    }

    /// <summary>
    /// Full path of the loaded subtitle file, or empty for a never-saved subtitle (whose
    /// literal FileName is "Untitled" - no path/extension).
    /// </summary>
    private string GetLoadedSubtitleFileName()
    {
        var subtitleFileName = _subtitle.FileName;
        return !string.IsNullOrEmpty(subtitleFileName) && subtitleFileName != "Untitled"
            ? subtitleFileName
            : string.Empty;
    }

    private async Task<TtsStepResult[]?> GenerateSpeech(CancellationToken cancellationToken)
    {
        var engine = SelectedEngine;
        var voice = SelectedVoice;
        if (engine == null || voice == null || cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        try
        {
            var resultList = new List<TtsStepResult>();
            ProgressValue = 0;

            // Resolved per-actor cast (engine + voice + instruction). When _actorVoiceMappings is
            // empty, every paragraph falls back to the globally selected engine/voice.
            var castContext = await BuildCastContextAsync();

            // "Clone from video": cut every line's reference before synthesising anything, so a
            // missing video or a dead ffmpeg is reported once, up front, instead of failing line
            // by line halfway through a long generation.
            if (PerLineVoiceClone.IsSelected(voice) && !await PreparePerLineCloneClipsAsync(engine, cancellationToken))
            {
                return null;
            }

            // Distinct failure reasons reported by the engines, so the dialogs below can say *why*
            // segments failed (e.g. the ElevenLabs 429 text) instead of a bare count (#12093).
            var errorMessages = new List<string>();
            _speakRetryFailures = 0;
            var skippedNoiseCount = 0;

            for (var index = 0; index < _subtitle.Paragraphs.Count; index++)
            {
                ProgressText = string.Format(Se.Language.Video.TextToSpeech.GeneratingSpeechSegmentXOfY, index + 1, _subtitle.Paragraphs.Count);
                var paragraph = _subtitle.Paragraphs[index];

                // A line the user chose to leave silent gets no step result at all - exactly like
                // a failed line downstream (FixSpeed drops it, the merge keeps the base silence
                // track over its span) but without counting as a failure anywhere.
                if (_skipNoiseParagraphs.Contains(paragraph))
                {
                    skippedNoiseCount++;
                    ProgressValue = (double)(index + 1) / _subtitle.Paragraphs.Count * 100.0;
                    continue;
                }

                var resolution = ResolveVoiceForParagraph(paragraph, castContext, engine, voice);
                // When the row's engine differs from the globally selected engine, the global
                // SelectedLanguage/SelectedRegion/SelectedModel were resolved for a different
                // engine and don't apply (e.g. ElevenLabs voice IDs would be passed to Edge
                // TTS). Pass null in that case and let the row's engine fall back to its own
                // defaults.
                var isCrossEngine = !ReferenceEquals(resolution.Engine, engine);
                var language = isCrossEngine ? null : SelectedLanguage;
                var region = isCrossEngine ? null : SelectedRegion;
                var model = resolution.Model ?? (isCrossEngine ? null : SelectedModel);
                // Per-actor cast workflow: rows can target different engines (e.g. Alice uses
                // Qwen3, Bob uses VibeVoice). Free GPU memory held by any *other* CrispASR
                // engine before this Speak so they don't stack — see StopOtherCrispAsrServers
                // for VRAM math. No-op when the engine doesn't change between rows or when
                // the row's engine isn't CrispASR-backed. Off the UI thread because Kill +
                // WaitForExit can take a few seconds per stuck process.
                await Task.Run(() => StopOtherCrispAsrServers(resolution.Engine));
                var speakResult = await SpeakOneParagraphAsync(
                    resolution, language, region, model, cancellationToken);
                if (speakResult.Error || string.IsNullOrEmpty(speakResult.FileName))
                {
                    var swapped = await SpeakWithFallbackReferenceAsync(
                        resolution, index, language, region, model, cancellationToken);
                    if (swapped != null)
                    {
                        resolution = swapped.Value.Resolution;
                        speakResult = swapped.Value.Result;
                    }
                }

                if (speakResult.Error && !string.IsNullOrEmpty(speakResult.ErrorMessage) && !errorMessages.Contains(speakResult.ErrorMessage))
                {
                    errorMessages.Add(speakResult.ErrorMessage);
                }
                resultList.Add(new TtsStepResult
                {
                    // The subtitle's own (cleaned) text; what was actually spoken lives in
                    // SpokenText when the user set an override.
                    Text = TtsSpokenText.Clean(GetSubtitleTextWithoutVoiceTags(paragraph)),
                    SpokenText = _spokenTextOverrides.GetValueOrDefault(paragraph),
                    CurrentFileName = speakResult.FileName,
                    Paragraph = paragraph,
                    SpeedFactor = 1.0f,
                    Voice = resolution.Voice,
                    EngineName = resolution.Engine.Name,
                    // Record the model the engine actually saw: empty for cross-engine lines
                    // with no per-row override (which used the engine's own default), the
                    // override when set, or the global SelectedModel for same-engine lines.
                    // Avoids snapshotting a global model that belongs to a different engine.
                    Model = model ?? string.Empty,
                    Instruction = resolution.Instruction,
                });
                ProgressValue = (double)(index + 1) / _subtitle.Paragraphs.Count * 100.0;

                if (cancellationToken.IsCancellationRequested)
                {
                    return null;
                }

                // Surviving a crash mid-batch (see SpeakOneParagraphAsync) is worth it because
                // there is finished work to save. When nothing has succeeded yet and the engine has
                // now failed a retry twice in a row, it is not crashing - it is not working at all
                // (missing executable, bad settings), and grinding through the remaining lines only
                // delays the same error. Stop here; the "failed for all segments" report below
                // names the reason.
                if (_speakRetryFailures >= 2 && resultList.TrueForAll(r => string.IsNullOrEmpty(r.CurrentFileName)))
                {
                    SeLogger.Error($"TextToSpeech: giving up after {resultList.Count} segments - the engine failed every attempt.");
                    break;
                }
            }
            ProgressValue = 100;

            if (skippedNoiseCount > 0)
            {
                Se.WriteToolsLog($"TTS generation: left {skippedNoiseCount} sound/music lines silent (skipped by user choice)");
            }

            var failedCount = resultList.Count(r => string.IsNullOrEmpty(r.CurrentFileName));
            // First engine-reported failure reason, e.g. the ElevenLabs 429 text. The generic
            // rate/pitch hint only applies when no engine said anything more specific.
            var firstError = errorMessages.Count > 0
                ? errorMessages[0]
                : "Check the engine settings (rate/pitch/volume must be a signed integer, e.g. \"+10\") and try again.";
            if (failedCount == resultList.Count && resultList.Count > 0)
            {
                var msg = $"Text-to-speech failed for all {failedCount} segments." +
                          Environment.NewLine + Environment.NewLine + firstError;
                SeLogger.Error(msg);
                await Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    if (Window != null)
                    {
                        await MessageBox.Show(Window, Se.Language.General.Error, msg, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                });
                return null;
            }

            if (failedCount > 0)
            {
                // Failed segments were silent before (log only), so users ended up with audio
                // missing lines and no idea why (#12093) - tell them and let them stop the run.
                SeLogger.Error($"TextToSpeech: {failedCount} of {resultList.Count} segments failed to generate; continuing with the rest.");
                Se.WriteToolsLog($"TTS generation: {failedCount} of {resultList.Count} segments failed - see error-log.txt for the engine errors", true);

                var proceed = await Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    if (Window == null)
                    {
                        return true;
                    }

                    var detail = errorMessages.Count > 0
                        ? Environment.NewLine + Environment.NewLine + errorMessages[0]
                        : string.Empty;
                    var answer = await MessageBox.Show(
                        Window,
                        Se.Language.General.Warning,
                        string.Format(Se.Language.Video.TextToSpeech.XOfYSegmentsFailedZContinue, failedCount, resultList.Count, detail),
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning);
                    return answer == MessageBoxResult.Yes;
                });

                if (!proceed)
                {
                    return null;
                }
            }
            else
            {
                Se.WriteToolsLog($"TTS generation done: all {resultList.Count} segments generated");
            }

            return resultList.ToArray();
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (HttpRequestException ex)
        {
            SeLogger.Error(ex, "TTS server error during speech generation.");
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (Window != null)
                {
                    await MessageBox.Show(
                        Window,
                        Se.Language.General.Error,
                        string.Format(Se.Language.Video.TextToSpeech.TtsServerErrorX, ex.Message),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            });
            return null;
        }
        catch (Exception ex)
        {
            // Anything else (engine startup failure, server segfault, native crash, ...)
            // must not propagate or the Avalonia dispatcher tears the whole app down.
            SeLogger.Error(ex, "Unexpected error during speech generation.");
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (Window != null)
                {
                    await MessageBox.Show(
                        Window,
                        Se.Language.General.Error,
                        ex.Message,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            });
            return null;
        }
    }

    /// <summary>
    /// Number of retries in <see cref="SpeakOneParagraphAsync"/> that failed in a row. Reset at the
    /// start of every generation run.
    /// </summary>
    private int _speakRetryFailures;

    /// <summary>
    /// Synthesises one paragraph, turning an engine that *throws* into an errored
    /// <see cref="TtsResult"/> instead of letting the failure unwind the whole run.
    /// </summary>
    /// <remarks>
    /// A local-server engine can die in the middle of a batch: CrispASR's chatterbox backend
    /// crashes at the first autoregressive step after a cloned-voice change - on the CUDA and the
    /// Vulkan build alike (#13572).
    /// That arrived here as an exception, escaped the generate loop into its catch-all, and
    /// returned null - so every segment already synthesised (five to ten minutes of work in that
    /// report) was discarded because of one bad line. Now the line is recorded as failed and the
    /// run continues; the existing "N of M segments failed - continue?" prompt reports it.
    ///
    /// One retry per line, because the engines stop their crashed server on the way out, so the
    /// retry's Speak() starts a fresh one and a transient crash costs nothing. Retrying stops once
    /// two retries in a row have also failed: that is a broken engine rather than a transient
    /// crash, and there is no point paying for a second attempt on every remaining line.
    /// </remarks>
    private async Task<TtsResult> SpeakOneParagraphAsync(
        ResolvedVoice resolution,
        TtsLanguage? language,
        string? region,
        string? model,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await TtsInstructionSwap.RunAsync(
                resolution.Engine,
                resolution.Instruction,
                () => resolution.Engine.Speak(resolution.Text, _waveFolder, resolution.Voice,
                    language, region, model, cancellationToken));

            // The counter tracks failures *in a row*, so a line that succeeds first time
            // clears it. Without this it accumulated over the whole run and retries were
            // switched off permanently after the second failure, however far apart.
            _speakRetryFailures = 0;
            return result;
        }
        catch (OperationCanceledException)
        {
            throw; // user cancel - not a segment failure
        }
        catch (Exception ex)
        {
            SeLogger.Error(ex, $"TextToSpeech: engine '{resolution.Engine.Name}' threw while generating a segment.");
            Se.WriteToolsLog($"TTS generation: engine '{resolution.Engine.Name}' failed on a segment - {ex.Message}", true);

            if (_speakRetryFailures >= 2)
            {
                return new TtsResult { Error = true, ErrorMessage = ex.Message };
            }

            try
            {
                var retried = await TtsInstructionSwap.RunAsync(
                    resolution.Engine,
                    resolution.Instruction,
                    () => resolution.Engine.Speak(resolution.Text, _waveFolder, resolution.Voice,
                        language, region, model, cancellationToken));
                _speakRetryFailures = 0; // see the reset on first-attempt success below too
                Se.WriteToolsLog("TTS generation: the segment succeeded on retry");
                return retried;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception retryException)
            {
                _speakRetryFailures++;
                SeLogger.Error(retryException, $"TextToSpeech: engine '{resolution.Engine.Name}' threw again on retry.");
                return new TtsResult { Error = true, ErrorMessage = retryException.Message };
            }
        }
    }

    /// <summary>
    /// A "Clone from video" line that failed on its own clip is tried again on the clips of the
    /// lines around it. Returns null when the line is not a per-line clone, there is no other
    /// clip, or the other clips fail too - the caller then records the line as failed.
    /// </summary>
    /// <remarks>
    /// Every retry in <see cref="SpeakOneParagraphAsync"/> and inside the engines reuses the
    /// line's own clip, which does nothing for a line whose clip is the problem: Higgs Audio v3
    /// ran to max_tokens four times in a row on one film line's reference (#15020). See
    /// <see cref="PerLineVoiceClone.GetFallbackReferenceClips"/> for which clips are tried.
    /// Skipped once the engine looks broken rather than unlucky, like the retries are.
    /// </remarks>
    private async Task<(ResolvedVoice Resolution, TtsResult Result)?> SpeakWithFallbackReferenceAsync(
        ResolvedVoice resolution,
        int index,
        TtsLanguage? language,
        string? region,
        string? model,
        CancellationToken cancellationToken)
    {
        var paragraph = _subtitle.Paragraphs[index];
        if (_speakRetryFailures >= 2
            || !_perLineCloneClips.TryGetValue(paragraph, out var ownClip)
            || !string.Equals(PerLineVoiceClone.TryGetReferenceClip(resolution.Voice), ownClip, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var fallbackClips = PerLineVoiceClone.GetFallbackReferenceClips(
            _subtitle.Paragraphs,
            index,
            _perLineCloneClips,
            p => ActorVoiceDetector.GetParagraphActor(p, _castKind));

        foreach (var clipFileName in fallbackClips)
        {
            var voice = PerLineVoiceClone.MakeVoiceForClip(resolution.Engine, clipFileName);
            if (voice == null)
            {
                continue;
            }

            try
            {
                var result = await TtsInstructionSwap.RunAsync(
                    resolution.Engine,
                    resolution.Instruction,
                    () => resolution.Engine.Speak(resolution.Text, _waveFolder, voice,
                        language, region, model, cancellationToken));
                if (result.Error || string.IsNullOrEmpty(result.FileName))
                {
                    continue;
                }

                _speakRetryFailures = 0;
                Se.WriteToolsLog($"TTS generation: line {index + 1} failed on its own reference clip and was cloned from {Path.GetFileName(clipFileName)} instead", true);
                return (new ResolvedVoice(resolution.Engine, voice, resolution.Model, resolution.Text, resolution.Instruction), result);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                SeLogger.Error(exception, $"TextToSpeech: line {index + 1} also failed on the reference clip {Path.GetFileName(clipFileName)}.");
            }
        }

        return null;
    }

    private sealed class CastContext
    {
        public Dictionary<string, ActorVoiceMapping> ByActor { get; init; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, ITtsEngine> EnginesByName { get; init; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Voice[]> VoicesByEngine { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    }

    // Loads voices for every engine referenced by a mapping once, so the per-paragraph lookup
    // in the generate loop is a cheap dictionary hit. Engines whose GetVoices() throws (e.g.
    // missing API key) are skipped silently — those mappings fall through to the global voice.
    private async Task<CastContext> BuildCastContextAsync()
    {
        var ctx = new CastContext();
        if (_actorVoiceMappings.Count == 0 || _castKind == ActorVoiceDetector.CastKind.None)
        {
            return ctx;
        }

        foreach (var m in _actorVoiceMappings)
        {
            if (!string.IsNullOrWhiteSpace(m.Actor))
            {
                ctx.ByActor[m.Actor.Trim()] = m;
            }
        }

        var engineNames = _actorVoiceMappings
            .Select(m => m.EngineName)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var name in engineNames)
        {
            var engine = Engines.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
            if (engine == null)
            {
                continue;
            }

            ctx.EnginesByName[name] = engine;
            try
            {
                ctx.VoicesByEngine[name] = await engine.GetVoices(string.Empty);
            }
            catch (Exception ex)
            {
                SeLogger.Error(ex, $"Cast: loading voices for engine '{name}' failed - mappings using it will fall back to the global voice.");
            }
        }

        return ctx;
    }

    /// <summary>
    /// Cuts the per-line reference clips for "Clone from video", reporting progress, and returns
    /// whether generation may go ahead.
    /// </summary>
    private async Task<bool> PreparePerLineCloneClipsAsync(ITtsEngine engine, CancellationToken cancellationToken)
    {
        _perLineCloneClips = new Dictionary<Paragraph, string>();

        if (string.IsNullOrEmpty(_videoFileName) || !File.Exists(_videoFileName))
        {
            await MessageBox.Show(
                Window!,
                Se.Language.General.Error,
                Se.Language.Video.TextToSpeech.CloneVoicePerLineNeedsVideo,
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return false;
        }

        // FireRedTTS3, OmniVoice TTS and Qwen3 refuse a clip without a transcript
        // (MakePerLineCloneVoice returns null), and the transcripts come from the
        // original-language subtitle. Without one loaded every line would silently fall back to
        // an ordinary voice - a run that "does not clone" (#14480) - so ask up front, while the
        // user is still there, whether speech-to-text should supply them (#15145).
        var transcribeClips = false;
        if (PerLineVoiceClone.NeedsTranscript(engine))
        {
            var linesWithoutTranscript = _subtitle.Paragraphs.Count(p => GetSpokenTextInVideo(p) == null);
            if (linesWithoutTranscript > 0)
            {
                var answer = await MessageBox.Show(
                    Window!,
                    Se.Language.Video.TextToSpeech.VoiceCloneTranscriptTitle,
                    string.Format(Se.Language.Video.TextToSpeech.CloneVoicePerLineTranscribeClipsXYZ, engine.Name, linesWithoutTranscript, _subtitle.Paragraphs.Count),
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);
                if (answer != MessageBoxResult.Yes && answer != MessageBoxResult.No)
                {
                    return false;
                }

                transcribeClips = answer == MessageBoxResult.Yes;
            }
        }

        // A fresh folder per run: the clips of a previous run belong to whatever the subtitle
        // looked like then, and the review window still points at the current run's files. The
        // same goes for the copies an engine keeps in its own voices folder.
        PerLineVoiceClone.ResetStagedReferences(engine);
        var clipFolder = Path.Combine(_waveFolder, "clone-references");
        try
        {
            if (Directory.Exists(clipFolder))
            {
                Directory.Delete(clipFolder, true);
            }
        }
        catch (Exception exception)
        {
            SeLogger.Error(exception, "Per-line voice clone: could not clear the previous reference clips");
        }

        ProgressText = Se.Language.Video.TextToSpeech.CloneVoicePerLinePreparing;
        ProgressValue = 0;

        var videoDurationSeconds = _mediaInfo?.Duration.TotalSeconds ?? 0;
        _perLineCloneClips = await PerLineVoiceClone.CutReferenceClipsAsync(
            _videoFileName,
            _subtitle.Paragraphs,
            GetSpokenTextInVideo,
            clipFolder,
            videoDurationSeconds,
            audioTrackFfIndex: _audioTrackFfIndex,
            // The progress bar is 0-100, like every other stage reports (a raw 0-1 fraction
            // left it pinned at 0 for the whole clip-cutting phase).
            progress: (done, total) => ProgressValue = total == 0 ? 0 : (double)done / total * 100.0,
            cancellationToken);

        // Before speech-to-text, which also hears the speech better without the music under it.
        if (_perLineCloneClips.Count > 0 && await EnsureCloneReferenceCleanerAsync())
        {
            ProgressText = Se.Language.Video.TextToSpeech.CleaningCloneReferencesDotDotDot;
            ProgressValue = 0;
            await CloneReferenceCleaner.CleanFolderAsync(
                clipFolder,
                PerLineVoiceClone.ReferenceSampleRate,
                (done, total) => Dispatcher.UIThread.Post(() => ProgressValue = total == 0 ? 0 : (double)done / total * 100.0),
                cancellationToken);
        }

        if (transcribeClips && !await TranscribePerLineCloneClipsAsync())
        {
            return false;
        }

        if (_perLineCloneClips.Count > 0)
        {
            return true;
        }

        await MessageBox.Show(
            Window!,
            Se.Language.General.Error,
            Se.Language.Video.TextToSpeech.CloneVoicePerLineNoClips,
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
        return false;
    }

    /// <summary>
    /// A voice for "Test voice" when the per-line clone is selected: the longest line's speaker,
    /// since that line has the most audio to clone from.
    /// </summary>
    private async Task<Voice?> MakePerLineClonePreviewVoiceAsync(ITtsEngine engine, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(_videoFileName) || !File.Exists(_videoFileName) || _subtitle.Paragraphs.Count == 0)
        {
            return null;
        }

        var longest = _subtitle.Paragraphs
            .Select((paragraph, index) => (paragraph, index))
            .OrderByDescending(p => p.paragraph.Duration.TotalMilliseconds)
            .First();

        var clipFileName = await PerLineVoiceClone.CutReferenceClipAsync(
            _videoFileName,
            _subtitle.Paragraphs,
            longest.index,
            GetSpokenTextInVideo(longest.paragraph),
            Path.Combine(_waveFolder, "clone-reference-preview"),
            _mediaInfo?.Duration.TotalSeconds ?? 0,
            audioTrackFfIndex: _audioTrackFfIndex,
            cancellationToken);

        if (clipFileName != null && await EnsureCloneReferenceCleanerAsync())
        {
            await CloneReferenceCleaner.CleanFileAsync(clipFileName, PerLineVoiceClone.ReferenceSampleRate, cancellationToken);
        }

        return clipFileName == null ? null : PerLineVoiceClone.MakeVoiceForClip(engine, clipFileName);
    }

    /// <summary>
    /// True when "Clean voice-clone references" is on and Sidon is ready, asking for the runtime
    /// update and the model download when needed. False means clone from the uncleaned clips.
    /// </summary>
    private async Task<bool> EnsureCloneReferenceCleanerAsync() =>
        CloneReferenceCleaner.IsEnabled && await CloneReferenceCleaner.EnsureInstalledAsync(Window!, _windowService);

    /// <summary>
    /// Runs speech-to-text over the reference clips that have no transcript and writes what it
    /// hears as their sidecars. False when the user backed out of it, which stops the run.
    /// </summary>
    /// <remarks>
    /// Per clip rather than once over the whole video: the transcript has to be what is said in
    /// that clip and nothing else, and a clip is often wider than its line (a short line borrows
    /// from the silence around it), so no cue of a whole-video transcription lines up with it. A
    /// clip nothing was heard in keeps no sidecar and its line falls back to an ordinary voice.
    /// </remarks>
    private async Task<bool> TranscribePerLineCloneClipsAsync()
    {
        var clipFileNames = PerLineVoiceClone.GetClipsWithoutTranscript(_perLineCloneClips.Values);
        if (clipFileNames.Count == 0 || Window == null)
        {
            return true;
        }

        var audioClips = clipFileNames
            .Select(clip => new AudioClip(clip, new SubtitleLineViewModel()))
            .ToList();

        // No auto-start and no language hint: the language spoken in the video is not the one
        // picked in this window (that is the language of the dub), so the user has to say.
        var result = await _windowService.ShowDialogAsync<SpeechToTextWindow, SpeechToTextViewModel>(Window, vm =>
        {
            vm.InitializeBatch(audioClips, -1, autoStart: false, language: null);
        });

        // Whatever was transcribed is kept even when the dialog was closed on a failed clip -
        // OkPressed only tells a run that was abandoned before it produced anything.
        var written = PerLineVoiceClone.WriteTranscripts(
            result.ResultAudioClips.Select(clip => (clip.AudioFileName, clip.Transcription.Paragraphs.Select(p => p.Text))),
            BuildRefTextFromTranscription);
        Se.WriteToolsLog($"Per-line voice clone: speech-to-text gave {written} of {clipFileNames.Count} reference clips a transcript");

        return result.OkPressed || written > 0;
    }

    /// <summary>
    /// What the video says during <paramref name="paragraph"/> - the reference clip's transcript -
    /// or null when that is not known.
    /// </summary>
    /// <remarks>
    /// The source-language line when a subtitle in the video's own language is loaded next to the
    /// translation, matched by start time rather than by index so a translation with merged or
    /// split lines still lines up. Without an original loaded the answer is null, NOT the line's
    /// own text: the cloning engines put that transcript in the same prompt as the text to speak,
    /// and when the "transcript" is the translation of what the clip says, they are told the clip
    /// already contains the target text - and Fish Audio S2 Pro then replays the clip (the
    /// original-language audio) instead of speaking the line (#14480). A missing transcript
    /// merely costs some clone fidelity on the engines that use it; a wrong one costs the dub.
    /// </remarks>
    internal string? GetSpokenTextInVideo(Paragraph paragraph)
    {
        if (_originalSubtitle == null || _originalSubtitle.Paragraphs.Count == 0)
        {
            return null;
        }

        // Exact start time is the normal case (a translation keeps the original's timings); the
        // scan below is for the lines a merge or split moved, and only runs for those.
        _originalByStartMs ??= _originalSubtitle.Paragraphs
            .GroupBy(p => (long)Math.Round(p.StartTime.TotalMilliseconds))
            .ToDictionary(g => g.Key, g => g.First());

        var startMs = (long)Math.Round(paragraph.StartTime.TotalMilliseconds);
        if (!_originalByStartMs.TryGetValue(startMs, out var best))
        {
            // Closest start time, earliest line on a tie - one pass, not a sort per moved line.
            var bestDistance = double.MaxValue;
            foreach (var p in _originalSubtitle.Paragraphs)
            {
                var distance = Math.Abs(p.StartTime.TotalMilliseconds - paragraph.StartTime.TotalMilliseconds);
                if (best == null || distance < bestDistance)
                {
                    best = p;
                    bestDistance = distance;
                }
            }
        }

        if (best == null || Math.Abs(best.StartTime.TotalMilliseconds - paragraph.StartTime.TotalMilliseconds) > 500)
        {
            return null;
        }

        // A merged line says all of the original lines it covers. With only the first of them as the
        // transcript, an engine takes the rest of the clip for the start of what it is to speak.
        var spoken = _originalSubtitle.Paragraphs
            .Where(p => ReferenceEquals(p, best) ||
                        (p.StartTime.TotalMilliseconds > best.StartTime.TotalMilliseconds &&
                         p.EndTime.TotalMilliseconds <= paragraph.EndTime.TotalMilliseconds + 1))
            .OrderBy(p => p.StartTime.TotalMilliseconds)
            .Select(p => Utilities.UnbreakLine(HtmlUtil.RemoveHtmlTags(p.Text ?? string.Empty, alsoSsaTags: true)))
            .Where(p => !string.IsNullOrWhiteSpace(p));
        var original = string.Join(' ', spoken);
        return original.Length == 0 ? null : original;
    }

    /// <summary>
    /// Swaps the "Clone from video" marker for a real voice built from this paragraph's own clip.
    /// Any other voice is returned untouched.
    /// </summary>
    /// <remarks>
    /// Lines whose clip could not be cut keep the marker out of the engine's way by falling back
    /// to the engine's first ordinary voice - one line in the engine's own voice is a better
    /// outcome than one line that fails.
    /// </remarks>
    private Voice ResolvePerLineCloneVoice(ITtsEngine engine, Voice voice, Paragraph paragraph)
    {
        if (!PerLineVoiceClone.IsSelected(voice))
        {
            return voice;
        }

        if (_perLineCloneClips.TryGetValue(paragraph, out var clipFileName))
        {
            var cloned = PerLineVoiceClone.MakeVoiceForClip(engine, clipFileName);
            if (cloned != null)
            {
                return cloned;
            }
        }

        return Voices.FirstOrDefault(v => !PerLineVoiceClone.IsSelected(v)) ?? voice;
    }

    private readonly struct ResolvedVoice
    {
        public ResolvedVoice(ITtsEngine engine, Voice voice, string? model, string text, string instruction)
        {
            Engine = engine;
            Voice = voice;
            Model = model;
            Text = text;
            Instruction = instruction;
        }

        public ITtsEngine Engine { get; }
        public Voice Voice { get; }
        public string? Model { get; }
        public string Text { get; }
        public string Instruction { get; }
    }

    // Picks engine + voice + text for a paragraph. For WebVTT it also strips the <v ...> wrapper
    // out of the text so the engine doesn't speak the tag. Falls back to the global engine/voice
    // when the paragraph has no actor, the mapping points at an unknown engine, or that engine's
    // voice list couldn't be loaded.
    private string GetSubtitleTextWithoutVoiceTags(Paragraph paragraph) =>
        _castKind == ActorVoiceDetector.CastKind.WebVttVoices
            ? ActorVoiceDetector.StripWebVttVoiceTags(paragraph.Text)
            : paragraph.Text;

    private ResolvedVoice ResolveVoiceForParagraph(Paragraph paragraph, CastContext ctx, ITtsEngine defaultEngine, Voice defaultVoice)
    {
        var actor = ActorVoiceDetector.GetParagraphActor(paragraph, _castKind);
        var rawText = GetSubtitleTextWithoutVoiceTags(paragraph);
        // Strip formatting markup (<i>…</i>, <font …>, {\an8}, …) before synthesis. TTS engines
        // don't interpret subtitle tags, and some — notably MOSS-TTS (CrispASR) — vocalize them
        // ("<i>" spoken as "I") or run away into garbled audio rather than ignoring them (#12757).
        // No engine should ever receive them, so strip HTML + SSA/ASS tags centrally.
        var text = TtsSpokenText.Resolve(rawText, _spokenTextOverrides.GetValueOrDefault(paragraph));

        // Fallbacks must carry the panel's instruction, not "": TtsInstructionSwap swaps the
        // engine's saved instruction to whatever is passed here for the duration of the Speak
        // call, so an empty fallback silently wiped the user's typed voice-design instruction
        // for every line without an actor mapping - i.e. for every line of a normal subtitle.
        var globalInstruction = Instruction ?? string.Empty;

        if (string.IsNullOrEmpty(actor) || !ctx.ByActor.TryGetValue(actor, out var mapping))
        {
            return new ResolvedVoice(defaultEngine, ResolvePerLineCloneVoice(defaultEngine, defaultVoice, paragraph), null, text, globalInstruction);
        }

        if (!ctx.EnginesByName.TryGetValue(mapping.EngineName, out var mappedEngine)
            || !ctx.VoicesByEngine.TryGetValue(mapping.EngineName, out var voices))
        {
            return new ResolvedVoice(defaultEngine, ResolvePerLineCloneVoice(defaultEngine, defaultVoice, paragraph), null, text, globalInstruction);
        }

        var mappedVoice = voices.FirstOrDefault(v => string.Equals(v.Name, mapping.VoiceName, StringComparison.OrdinalIgnoreCase));
        if (mappedVoice == null)
        {
            return new ResolvedVoice(defaultEngine, ResolvePerLineCloneVoice(defaultEngine, defaultVoice, paragraph), null, text, globalInstruction);
        }

        // Per-row model overrides the global one; empty string means "use the global model".
        var modelOverride = string.IsNullOrWhiteSpace(mapping.Model) ? null : mapping.Model;
        // A mapped row with no instruction of its own, on the globally selected engine, follows
        // the panel instruction - otherwise mapping an actor to the same engine/voice made that
        // actor's lines drop the voice design every unmapped line gets.
        var instruction = string.IsNullOrWhiteSpace(mapping.Instruction) && ReferenceEquals(mappedEngine, defaultEngine)
            ? globalInstruction
            : mapping.Instruction ?? string.Empty;
        return new ResolvedVoice(mappedEngine, mappedVoice, modelOverride, text, instruction);
    }

    private async Task<TtsStepResult[]?> FixSpeed(TtsStepResult[] previousStepResult, CancellationToken cancellationToken)
    {
        var engine = SelectedEngine;
        var voice = SelectedVoice;
        if (engine == null || voice == null || cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        var doVad = Se.Settings.Video.TextToSpeech.VadSilenceCompressionEnabled;
        var vadMaxSilence = Se.Settings.Video.TextToSpeech.VadMaxSilenceSeconds;
        // Without librubberband in ffmpeg every high-quality stretch fails and is redone with
        // atempo - two ffmpeg runs per line - so check the (cached) filter list once instead.
        var doHighQualityStretch = Se.Settings.Video.TextToSpeech.HighQualityTimeStretchEnabled &&
                                   await FfmpegGenerator.IsRubberbandAvailableAsync();

        // Generous per-ffmpeg-call bound: each call processes a single subtitle's audio (seconds
        // long), so minutes means ffmpeg is wedged - kill it and surface an error instead of
        // waiting forever with the window disabled (#12093).
        var segmentOperationTimeout = TimeSpan.FromMinutes(5);

        var skippedNoAudioCount = 0;
        var skippedNoDurationCount = 0;
        var stretchedCount = 0;
        var failedCount = 0;

        try
        {
            var resultList = new List<TtsStepResult>();
            ProgressValue = 0;
            var lastLineLimitMs = await TtsLineTiming.GetLastLineLimitMsAsync(_videoFileName, FollowingLineStartMs);
            for (var index = 0; index < previousStepResult.Length; index++)
            {
                ProgressText = string.Format(Se.Language.Video.TextToSpeech.AdjustingSpeedSegmentXOfY, index + 1, _subtitle.Paragraphs.Count);
                ProgressValue = (double)index / _subtitle.Paragraphs.Count * 100;

                var item = previousStepResult[index];
                var p = item.Paragraph;
                var next = index + 1 < previousStepResult.Length ? previousStepResult[index + 1] : null;

                if (string.IsNullOrEmpty(item.CurrentFileName) || !File.Exists(item.CurrentFileName))
                {
                    skippedNoAudioCount++;
                    SeLogger.Error($"TextToSpeech: skipping segment {index + 1} in FixSpeed - upstream produced no audio file");
                    continue;
                }

                // A single bad segment (corrupt audio, wedged/failed ffmpeg call) must not kill the
                // whole run: keep its audio at original speed, log it, and continue with the rest -
                // same policy as the generation step. Cancellation still aborts the run.
                try
                {
                    // Silence is judged relative to this clip's own peak: a fixed -40 dBFS trimmed
                    // the soft final consonant off quiet voice-clone output, cutting the last word
                    // of the line (#14480). Null (unreadable file) falls back to the old threshold.
                    var peakDbfs = await TtsSilenceThreshold.MeasurePeakDbfsAsync(item.CurrentFileName, cancellationToken, segmentOperationTimeout);
                    Se.WriteToolsLog($"TTS FixSpeed: segment {index + 1} peak {FormatDb(peakDbfs)} - silence threshold {TtsSilenceThreshold.DbLiteral(peakDbfs)}");

                    // Step 1: Trim silence from start and end
                    var outputFileName1 = Path.Combine(Path.GetDirectoryName(item.CurrentFileName)!, Guid.NewGuid() + ".wav");
                    var trimProcess = FfmpegGenerator.TrimSilenceStartAndEnd(item.CurrentFileName, outputFileName1, TtsSilenceThreshold.Amplitude(peakDbfs));
                    await trimProcess.StartAndWaitAsync(cancellationToken, segmentOperationTimeout);

                    var currentFile = outputFileName1;

                    var addDuration = TtsLineTiming.GetBorrowedMs(p, next?.Paragraph, lastLineLimitMs);
                    var mediaInfo = FfmpegMediaInfo.Parse(currentFile);

                    // Step 2: VAD-based internal silence compression
                    // Compress pauses between words/phrases before touching tempo.
                    // This preserves phoneme quality by only removing redundant silence.
                    // A line that fits keeps its natural pauses.
                    if (doVad && mediaInfo.Duration?.TotalMilliseconds > p.DurationTotalMilliseconds + addDuration)
                    {
                        var vadOutput = Path.Combine(Path.GetDirectoryName(item.CurrentFileName)!, $"vad_{Guid.NewGuid()}.wav");
                        var vadProcess = FfmpegGenerator.CompressInternalSilence(currentFile, vadOutput, vadMaxSilence, TtsSilenceThreshold.DbLiteral(peakDbfs));
                        await vadProcess.StartAndWaitAsync(cancellationToken, segmentOperationTimeout);

                        if (File.Exists(vadOutput) && new FileInfo(vadOutput).Length > 0)
                        {
                            currentFile = vadOutput;
                            mediaInfo = FfmpegMediaInfo.Parse(currentFile);
                        }
                    }

                    if (mediaInfo.Duration == null)
                    {
                        // The trim/VAD output is missing or unreadable (ffmpeg problem). Keep the
                        // engine's original audio at original speed - same policy as the other
                        // failure paths - instead of silently dropping the line from the output.
                        skippedNoDurationCount++;
                        Se.WriteToolsLog($"TTS FixSpeed: segment {index + 1} - could not read duration of \"{currentFile}\" (trim output missing or unreadable; ffmpeg problem?) - keeping original audio", true);
                        resultList.Add(new TtsStepResult
                        {
                            Paragraph = p,
                            Text = item.Text,
                            SpokenText = item.SpokenText,
                            CurrentFileName = item.CurrentFileName,
                            SpeedFactor = 1.0f,
                            Voice = item.Voice,
                            EngineName = item.EngineName,
                            Model = item.Model,
                            Instruction = item.Instruction,
                        });
                        continue;
                    }

                    // If audio already fits after silence removal/compression, no time-stretching needed
                    if (mediaInfo.Duration.TotalMilliseconds <= p.DurationTotalMilliseconds + addDuration)
                    {
                        resultList.Add(new TtsStepResult
                        {
                            Paragraph = p,
                            Text = item.Text,
                            SpokenText = item.SpokenText,
                            CurrentFileName = currentFile,
                            SpeedFactor = 1.0f,
                            Voice = item.Voice,
                            EngineName = item.EngineName,
                            Model = item.Model,
                            Instruction = item.Instruction,
                        });
                        continue;
                    }

                    var divisor = (decimal)(p.DurationTotalMilliseconds + addDuration);
                    if (divisor <= 0)
                    {
                        resultList.Add(new TtsStepResult
                        {
                            Paragraph = p,
                            Text = item.Text,
                            SpokenText = item.SpokenText,
                            CurrentFileName = item.CurrentFileName,
                            SpeedFactor = 1.0f,
                            Voice = item.Voice,
                            EngineName = item.EngineName,
                            Model = item.Model,
                            Instruction = item.Instruction,
                        });

                        SeLogger.Error($"TextToSpeech: Duration is zero (skipping): {item.CurrentFileName}, {p}");
                        continue;
                    }

                    // Step 3: Time-stretching (only for audio that still exceeds subtitle duration)
                    var ext = ".wav";
                    var factor = (decimal)mediaInfo.Duration.TotalMilliseconds / divisor;
                    var outputFileName2 = Path.Combine(_waveFolder, $"{index}_{Guid.NewGuid()}{ext}");
                    var overrideFileName = string.Empty;
                    if (!string.IsNullOrEmpty(overrideFileName) && File.Exists(Path.Combine(_waveFolder, overrideFileName)))
                    {
                        outputFileName2 = Path.Combine(_waveFolder, $"{Path.GetFileNameWithoutExtension(overrideFileName)}_{Guid.NewGuid()}{ext}");
                    }

                    resultList.Add(new TtsStepResult
                    {
                        Paragraph = p,
                        Text = item.Text,
                        SpokenText = item.SpokenText,
                        CurrentFileName = outputFileName2,
                        SpeedFactor = (float)factor,
                        Voice = item.Voice,
                        EngineName = item.EngineName,
                        Model = item.Model,
                        Instruction = item.Instruction,
                    });

                    // Use rubberband (WSOLA) for high-quality pitch-preserving stretch, or atempo as fallback
                    Process speedProcess;
                    if (doHighQualityStretch)
                    {
                        speedProcess = FfmpegGenerator.ChangeSpeedHighQuality(currentFile, outputFileName2, (float)factor);
                    }
                    else
                    {
                        speedProcess = FfmpegGenerator.ChangeSpeed(currentFile, outputFileName2, (float)factor);
                    }
                    await speedProcess.StartAndWaitAsync(cancellationToken, segmentOperationTimeout);

                    // Fallback: if rubberband failed (not available in FFmpeg build), retry with atempo
                    if (doHighQualityStretch && (!File.Exists(outputFileName2) || new FileInfo(outputFileName2).Length == 0))
                    {
                        var fallbackProcess = FfmpegGenerator.ChangeSpeed(currentFile, outputFileName2, (float)factor);
                        await fallbackProcess.StartAndWaitAsync(cancellationToken, segmentOperationTimeout);
                    }

                    if (!File.Exists(outputFileName2) || new FileInfo(outputFileName2).Length == 0)
                    {
                        // Speed change produced nothing - fall back to the un-stretched audio so the
                        // segment is not lost (it may overlap the next line slightly).
                        failedCount++;
                        resultList[resultList.Count - 1].CurrentFileName = currentFile;
                        resultList[resultList.Count - 1].SpeedFactor = 1.0f;
                        Se.WriteToolsLog($"TTS FixSpeed: segment {index + 1} speed change (factor {factor:0.###}) produced no output - keeping original speed", true);
                    }
                    else
                    {
                        stretchedCount++;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Keep the segment at original speed and continue with the rest.
                    failedCount++;
                    SeLogger.Error(ex, $"TextToSpeech: FixSpeed failed for segment {index + 1} - keeping original audio");
                    Se.WriteToolsLog($"TTS FixSpeed: segment {index + 1} failed ({ex.Message}) - keeping original audio", true);

                    // The stretch path adds its result entry before running ffmpeg, so this
                    // segment may already be in the list - point that entry back at the original
                    // audio instead of adding a duplicate.
                    if (resultList.Count > 0 && ReferenceEquals(resultList[resultList.Count - 1].Paragraph, p))
                    {
                        resultList[resultList.Count - 1].CurrentFileName = item.CurrentFileName;
                        resultList[resultList.Count - 1].SpeedFactor = 1.0f;
                    }
                    else
                    {
                        resultList.Add(new TtsStepResult
                        {
                            Paragraph = p,
                            Text = item.Text,
                            SpokenText = item.SpokenText,
                            CurrentFileName = item.CurrentFileName,
                            SpeedFactor = 1.0f,
                            Voice = item.Voice,
                            EngineName = item.EngineName,
                            Model = item.Model,
                            Instruction = item.Instruction,
                        });
                    }
                }
            }
            ProgressValue = 100;

            Se.WriteToolsLog(
                $"TTS FixSpeed done: {resultList.Count} of {previousStepResult.Length} segments" +
                $", stretched={stretchedCount}" +
                $", skippedNoAudio={skippedNoAudioCount}" +
                $", skippedNoDuration={skippedNoDurationCount}" +
                $", failed={failedCount}",
                force: skippedNoAudioCount + skippedNoDurationCount + failedCount > 0);

            return resultList.ToArray();
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            // Unexpected failure outside the per-segment guard (e.g. ffmpeg missing entirely).
            // Report it instead of leaving the window disabled on the last progress text (#12093).
            SeLogger.Error(ex, "TextToSpeech: FixSpeed failed");
            Se.WriteToolsLog("TTS FixSpeed failed: " + ex, true);
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (Window != null)
                {
                    await MessageBox.Show(
                        Window,
                        Se.Language.General.Error,
                        string.Format(Se.Language.Video.TextToSpeech.AdjustingAudioSpeedFailedX, ex.Message) + Environment.NewLine + Environment.NewLine + Se.Language.General.SeeErrorLogForDetails,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            });
            return null;
        }
    }

    private async Task<TtsStepResult[]?> ApplyPostProcessing(TtsStepResult[] previousStepResult, CancellationToken cancellationToken)
    {
        var doProChain = Se.Settings.Video.TextToSpeech.ProAudioChainEnabled;
        var silencePaddingMs = Se.Settings.Video.TextToSpeech.SilencePaddingMs;
        var outputSampleRate = Se.Settings.Video.TextToSpeech.OutputSampleRate;

        if (!doProChain && silencePaddingMs <= 0 && outputSampleRate <= 0)
        {
            return previousStepResult;
        }

        try
        {
            var resultList = new List<TtsStepResult>();
            var failedCount = 0;
            ProgressValue = 0;

            for (var index = 0; index < previousStepResult.Length; index++)
            {
                ProgressText = string.Format(Se.Language.Video.TextToSpeech.PostProcessingSegmentXOfY, index + 1, previousStepResult.Length);
                var item = previousStepResult[index];

                if (string.IsNullOrEmpty(item.CurrentFileName) || !File.Exists(item.CurrentFileName))
                {
                    SeLogger.Error($"TextToSpeech: skipping segment {index + 1} in post-processing - no audio file");
                    continue;
                }

                var processedFile = item.CurrentFileName;
                try
                {
                    processedFile = await TtsPostProcessor.ApplyPostProcessing(item.CurrentFileName, Path.GetDirectoryName(item.CurrentFileName)!, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Keep the unprocessed audio and continue with the rest - one bad segment
                    // must not abort the whole run (#12093).
                    failedCount++;
                    SeLogger.Error(ex, $"TextToSpeech: post-processing failed for segment {index + 1} - keeping unprocessed audio");
                    Se.WriteToolsLog($"TTS post-processing: segment {index + 1} failed ({ex.Message}) - keeping unprocessed audio", true);
                }

                resultList.Add(new TtsStepResult
                {
                    Paragraph = item.Paragraph,
                    Text = item.Text,
                    SpokenText = item.SpokenText,
                    CurrentFileName = processedFile,
                    SpeedFactor = item.SpeedFactor,
                    Voice = item.Voice,
                    EngineName = item.EngineName,
                    Model = item.Model,
                    Instruction = item.Instruction,
                });

                ProgressValue = (double)(index + 1) / previousStepResult.Length * 100.0;

                if (cancellationToken.IsCancellationRequested)
                {
                    return null;
                }
            }

            ProgressValue = 100;

            Se.WriteToolsLog(
                $"TTS post-processing done: {resultList.Count} of {previousStepResult.Length} segments, failed={failedCount}",
                force: failedCount > 0);

            return resultList.ToArray();
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            SeLogger.Error(ex, "TextToSpeech: post-processing failed");
            Se.WriteToolsLog("TTS post-processing failed: " + ex, true);
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (Window != null)
                {
                    await MessageBox.Show(
                        Window,
                        Se.Language.General.Error,
                        string.Format(Se.Language.Video.TextToSpeech.AudioPostProcessingFailedX, ex.Message) + Environment.NewLine + Environment.NewLine + Se.Language.General.SeeErrorLogForDetails,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            });
            return null;
        }
    }

    private async Task<TtsStepResult[]?> ReviewAudioClips(TtsStepResult[] previousStepResult)
    {
        if (!DoReviewAudioClips)
        {
            return previousStepResult;
        }

        var engine = SelectedEngine;
        var voice = SelectedVoice;
        if (engine == null || voice == null)
        {
            return previousStepResult;
        }

        var result = await _windowService.ShowDialogAsync<ReviewSpeechWindow, ReviewSpeechViewModel>(Window!, vm =>
        {
            vm.Initialize(
                previousStepResult,
                Engines.ToArray(),
                engine,
                Voices.ToArray(),
                voice,
                Languages.ToArray(),
                SelectedLanguage,
                _videoFileName,
                _waveFolder,
                _wavePeakData);
            vm.ActorVoiceMappings.AddRange(_actorVoiceMappings);
            vm.SubtitleFileName = GetLoadedSubtitleFileName();
            vm.ReferenceTextOf = GetSpokenTextInVideo;
            vm.AudioTrackFfIndex = _audioTrackFfIndex;
            vm.FollowingLineStartMs = FollowingLineStartMs;
        });

        if (result.OkPressed)
        {
            CollectReviewTextChanges(result.TextChanges);
            foreach (var row in result.Lines)
            {
                SetSpokenText(row.StepResult.Paragraph, row.SpokenText);
            }

            return result.StepResults;
        }

        return null;
    }

    // Merge one review session's text edits into ReviewTextChanges, letting the newest edit to
    // a line (same original time codes) win over one from an earlier session in this window.
    private void CollectReviewTextChanges(List<ReviewTextChange> changes)
    {
        foreach (var change in changes)
        {
            ReviewTextChanges.RemoveAll(c => Math.Abs(c.StartMs - change.StartMs) < 0.5 &&
                                             Math.Abs(c.EndMs - change.EndMs) < 0.5);
            ReviewTextChanges.Add(change);
        }
    }

    // The compact cloud-engine descriptions ("pay/fast/good") read like debug output - expand
    // them into words; free-form descriptions (the CrispASR engines) are shown as-is. The
    // source strings are hardcoded English in the engines, so this map matches that.
    private static string FormatDb(double? dbfs)
    {
        return dbfs == null ? "(unknown)" : dbfs.Value.ToString("0.0", CultureInfo.InvariantCulture) + " dBFS";
    }

    // Middle-truncates a file name so the tail (and thus the extension) stays visible.
    private static string CapFileName(string fileName, int maxLength)
    {
        if (fileName.Length <= maxLength)
        {
            return fileName;
        }

        const int keepEnd = 12;
        return string.Concat(fileName.AsSpan(0, maxLength - keepEnd - 1), "…", fileName.AsSpan(fileName.Length - keepEnd));
    }

    private static string PrettifyEngineDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return string.Empty;
        }

        var parts = description.Split('/');
        if (parts.Length < 2 || parts.Any(x => x.Contains(' ')))
        {
            return description;
        }

        var words = parts.Select(x => x.Trim().ToLowerInvariant() switch
        {
            "free" => "Free",
            "pay" => "Paid",
            "fast" => "Fast",
            "slow" => "Slow",
            "good" => "good quality",
            "ok" => "ok quality",
            "multilingual" => "multilingual",
            _ => x.Trim(),
        });
        return string.Join(" \u00b7 ", words);
    }

    // Elapsed/remaining for the progress row. Driven by ProgressValue changes (always raised on
    // the UI thread by the pipeline); the estimate is a simple rate projection and only shows
    // once enough progress exists for it not to jump around.
    private readonly Stopwatch _generateStopwatch = new();

    // ProgressValue is driven 0->100 once per stage (generate, fix speed, post-process,
    // merge), so the whole-run elapsed cannot be projected against it - that read "18:00
    // left" seconds before finishing. Time each stage separately for the projection and
    // keep the run stopwatch for the elapsed figure.
    private readonly Stopwatch _stageStopwatch = new();
    private double _lastProgressValue;

    partial void OnProgressValueChanged(double value)
    {
        if (!IsGenerating || value <= 0)
        {
            _stageStopwatch.Restart(); // a stage boundary resets the bar to 0
            _lastProgressValue = 0;
            return;
        }

        // The import/merge path enters the generating state without starting the run
        // stopwatch, which would otherwise still hold a previous run's elapsed.
        if (!_generateStopwatch.IsRunning)
        {
            _generateStopwatch.Restart();
        }

        if (value < _lastProgressValue)
        {
            _stageStopwatch.Restart();
        }

        _lastProgressValue = value;

        ProgressPercentText = $"{Math.Clamp((int)Math.Round(value), 0, 100)}%";

        var elapsed = _generateStopwatch.Elapsed;
        if (elapsed.TotalSeconds < 3)
        {
            return;
        }

        var stageElapsed = _stageStopwatch.IsRunning ? _stageStopwatch.Elapsed : elapsed;
        if (value >= 3 && value <= 100 && stageElapsed.TotalSeconds >= 1)
        {
            var remaining = TimeSpan.FromSeconds(stageElapsed.TotalSeconds * (100 - value) / value);
            ProgressEtaText = string.Format(Se.Language.Video.TextToSpeech.XElapsedYLeft, FormatProgressDuration(elapsed), FormatProgressDuration(remaining));
        }
        else
        {
            ProgressEtaText = string.Format(Se.Language.Video.TextToSpeech.XElapsed, FormatProgressDuration(elapsed));
        }
    }

    private static string FormatProgressDuration(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";

    internal void SelectedEngineChanged(object? sender, SelectionChangedEventArgs e)
    {
        var engine = SelectedEngine;
        if (engine == null)
        {
            return;
        }

        Dispatcher.UIThread.PostSafe(async () =>
        {
            // Captured before any SelectedModel assignment below: OnSelectedModelChanged
            // persists the Qwen3 (CrispASR) model on every change, so the generic
            // "SelectedModel = Models.FirstOrDefault()" default overwrote the saved model
            // with "1.7B VoiceDesign" right before the engine block tried to restore it -
            // the user's model choice never survived a window open or engine re-switch.
            var savedQwen3CrispAsrModel = Se.Settings.Video.TextToSpeech.Qwen3TtsCrispAsrModel;

            IsEngineSettingsVisible = false;
            IsModelDownloadVisible = false;

            // Engine capability flags first, and never skipped: when the voice load below fails
            // or returns nothing (missing API key, no network), the user must still get the new
            // engine's own fields (API key, region, model, ...) to fix the cause. The old flow
            // returned early on an empty voice list, leaving every panel flag - and the voice
            // list itself - describing the *previous* engine, so Generate could then hand the
            // wrong engine's Voice object to Speak.
            HasLanguageParameter = engine.HasLanguageParameter;
            HasApiKey = engine.HasApiKey;
            HasRegion = engine.HasRegion;
            RegionLabel = GetRegionLabel(engine);
            HasModel = engine.HasModel;
            HasKeyFile = engine.HasKeyFile;
            IsEdgeTtsEngine = engine is EdgeTts;
            EngineDescription = PrettifyEngineDescription(engine.Description);
            HasEngineDescription = !string.IsNullOrEmpty(EngineDescription);

            Voice[] voices;
            try
            {
                voices = await engine.GetVoices(SelectedLanguage?.Code ?? string.Empty);
            }
            catch (Exception ex)
            {
                // PostSafe used to swallow this, skipping the whole engine switch. Show an empty
                // voice list for the new engine instead of the previous engine's voices.
                SeLogger.Error(ex, $"Loading voices for {engine.Name} failed");
                voices = [];
            }

            Voices.Clear();
            foreach (var vo in voices)
            {
                Voices.Add(vo);
            }

            AddPerLineCloneVoiceIfSupported(engine);
            IsVoiceCountVisible = Voices.Count > 0;

            var lastVoice = FindTranslateSpeechVoice() ?? Voices.FirstOrDefault(v => v.Name == Se.Settings.Video.TextToSpeech.Voice);
            if (lastVoice == null)
            {
                lastVoice = Voices.FirstOrDefault(p => p.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase) ||
                                                       p.Name.Contains("English", StringComparison.OrdinalIgnoreCase));
            }
            SelectedVoice = lastVoice ?? FirstOrdinaryVoice();

            // Unconditional (handles a null voice fine): gating this on a loaded voice left the
            // previous engine's instruction box and voice-combo lock in place when the new
            // engine's voice list failed to load or was empty.
            ApplyInstructionForEngine(engine);

            if (HasLanguageParameter && SelectedVoice != null)
            {
                var languages = await engine.GetLanguages(SelectedVoice, SelectedModel);
                Languages.Clear();
                foreach (var language in languages)
                {
                    Languages.Add(language);
                }

                // OmniVoice has 646 alphabetically-sorted languages behind its "Auto" entry;
                // falling through to the first *language* ("Abadi") would be a useless default,
                // so omnivoice-tts asks for English explicitly and stays usable out of the box.
                // The CrispASR cloning engines restore the saved pick (their lists lead with
                // "Auto", which is also the right fallback - it reproduces the
                // pre-language-selection behaviour).
                SelectedLanguage = engine switch
                {
                    OmniVoiceTtsCpp => Languages.FirstOrDefault(l => l.Code == "en") ?? Languages.FirstOrDefault(),
                    OmniVoiceCrispAsr => Languages.FirstOrDefault(l => l.Name == Se.Settings.Video.TextToSpeech.OmniVoiceCrispAsrLanguage)
                                         ?? Languages.FirstOrDefault(),
                    MossTtsCrispAsr => Languages.FirstOrDefault(l => l.Name == Se.Settings.Video.TextToSpeech.MossTtsCrispAsrLanguage)
                                       ?? Languages.FirstOrDefault(),
                    Confucius4TtsCrispAsr => Languages.FirstOrDefault(l => l.Name == Se.Settings.Video.TextToSpeech.Confucius4TtsCrispAsrLanguage)
                                             ?? Languages.FirstOrDefault(),
                    CosyVoice3CrispAsr => Languages.FirstOrDefault(l => l.Name == Se.Settings.Video.TextToSpeech.CosyVoice3CrispAsrLanguage)
                                          ?? Languages.FirstOrDefault(),
                    Qwen3TtsCrispAsr => Languages.FirstOrDefault(l => l.Name == Se.Settings.Video.TextToSpeech.Qwen3TtsCrispAsrLanguage)
                                        ?? Languages.FirstOrDefault(),
                    ChatterboxTtsCpp => Languages.FirstOrDefault(l => l.Name == Se.Settings.Video.TextToSpeech.ChatterboxCrispAsrLanguage)
                                        ?? Languages.FirstOrDefault(),
                    // Supertonic leads with English too: it cannot detect a language, and English
                    // is the backend's own default.
                    SupertonicCrispAsr => Languages.FirstOrDefault(l => l.Name == Se.Settings.Video.TextToSpeech.SupertonicCrispAsrLanguage)
                                          ?? Languages.FirstOrDefault(),
                    // FireRedTTS3 leads with English too: no detection, and audio.cpp's own
                    // fallback for an unset tag is Chinese.
                    FireRedTts3AudioCpp => Languages.FirstOrDefault(l => l.Name == Se.Settings.Video.TextToSpeech.FireRedTts3AudioCppLanguage)
                                           ?? Languages.FirstOrDefault(),
                    _ => Languages.FirstOrDefault(),
                };

                if (IsTranslatingSpeech)
                {
                    // With no entry for it, "Auto" or nothing lets the engine tell from the text;
                    // the usual default would have it speak the text as if it were English.
                    SelectedLanguage = TranslateSpeechDefaults.FindLanguage(Languages, _translateSpeechLanguage)
                                       ?? Languages.FirstOrDefault(p => string.IsNullOrEmpty(p.Code));
                }
            }
            else if (SelectedVoice == null)
            {
                // No voices for the new engine - don't keep listing the previous engine's
                // languages next to it.
                Languages.Clear();
                SelectedLanguage = null;
            }

            if (HasRegion)
            {
                var regions = await engine.GetRegions();
                Regions.Clear();
                foreach (var region in regions)
                {
                    Regions.Add(region);
                }

                // The OpenAI-compatible engine's "region" is its provider; start on the saved
                // one so OnSelectedRegionChanged doesn't read the default as a provider switch.
                SelectedRegion = engine is OpenAiCompatibleSpeech
                    ? OpenAiCompatibleSpeech.SavedProvider
                    : Regions.FirstOrDefault();
            }

            if (HasModel)
            {
                var models = await engine.GetModels();
                Models.Clear();
                foreach (var model in models)
                {
                    Models.Add(model);
                }

                SelectedModel = engine is OpenAiCompatibleSpeech
                    ? Models.FirstOrDefault(p => p == OpenAiCompatibleSpeech.GetSavedModel(OpenAiCompatibleSpeech.SavedProvider)) ?? Models.FirstOrDefault()
                    : Models.FirstOrDefault();
            }

            if (SelectedEngine is AzureSpeech)
            {
                ApiKey = Se.Settings.Video.TextToSpeech.AzureApiKey;
                SelectedRegion = Se.Settings.Video.TextToSpeech.AzureRegion;
                if (string.IsNullOrEmpty(SelectedRegion))
                {
                    SelectedRegion = "westeurope";
                }
            }
            else if (SelectedEngine is ElevenLabs)
            {
                ApiKey = Se.Settings.Video.TextToSpeech.ElevenLabsApiKey;
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.ElevenLabsModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.First();
                }
                IsEngineSettingsVisible = true;
            }
            else if (SelectedEngine is MistralSpeech)
            {
                ApiKey = Se.Settings.Providers.MistralApiKey;
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.MistralModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
            }
            else if (SelectedEngine is OpenAiCompatibleSpeech)
            {
                ApiKey = OpenAiCompatibleSpeech.GetApiKey(OpenAiCompatibleSpeech.SavedProvider);
                IsEngineSettingsVisible = true;
            }
            else if (SelectedEngine is Qwen3TtsCpp)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.Qwen3TtsCppModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is Qwen3TtsCrispAsr)
            {
                SelectedModel = Models.FirstOrDefault(p => p == savedQwen3CrispAsrModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is VibeVoiceCrispAsr)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.VibeVoiceCrispAsrModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is IndexTtsCrispAsr)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.IndexTtsCrispAsrModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is PocketTtsCrispAsr)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.PocketTtsCrispAsrModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is DotsTtsCrispAsr)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.DotsTtsCrispAsrModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is Confucius4TtsCrispAsr)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.Confucius4TtsCrispAsrModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is IndexTts25AudioCpp)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.IndexTts25AudioCppModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is HiggsTtsAudioCpp)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.HiggsTtsAudioCppModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is FishTtsAudioCpp)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.FishTtsAudioCppModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is BreezeTtsAudioCpp)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.BreezeTtsAudioCppModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is FireRedTts3AudioCpp)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.FireRedTts3AudioCppModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is CosyVoice3CrispAsr)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.CosyVoice3CrispAsrModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is VoxCPM2CrispAsr)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.VoxCPM2CrispAsrModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is OmniVoiceCrispAsr)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.OmniVoiceCrispAsrModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is MossTtsCrispAsr)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.MossTtsCrispAsrModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is F5TtsCrispAsr)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.F5TtsCrispAsrModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is ZonosTtsCrispAsr or IrodoriTtsCrispAsr)
            {
                // Minimal engine: one fixed model set (no model dropdown) and no settings
                // dialog. Show only the model-download button so the user can fetch the files.
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is KugelAudioAudioCpp)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.KugelAudioAudioCppModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }

                var savedVoice = Se.Settings.Video.TextToSpeech.KugelAudioAudioCppVoice;
                var match = Voices.FirstOrDefault(v => v.EngineVoice is KugelAudioVoice kv && kv.Voice == savedVoice)
                            ?? Voices.FirstOrDefault(v => v.EngineVoice is IndexTtsVoice iv && iv.Voice == savedVoice);
                if (match != null)
                {
                    SelectedVoice = match;
                }

                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is VoxtralTtsAudioCpp)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.VoxtralTtsAudioCppModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }

                var savedVoice = Se.Settings.Video.TextToSpeech.VoxtralTtsAudioCppVoice;
                var match = Voices.FirstOrDefault(v => v.EngineVoice is VoxtralTtsVoice vv && vv.Voice == savedVoice);
                if (match != null)
                {
                    SelectedVoice = match;
                }

                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is PhononAudioCpp)
            {
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is SupertonicCrispAsr)
            {
                // One fixed GGUF (no model dropdown); the settings dialog carries the speed.
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is ChatterboxTtsCpp)
            {
                SelectedModel = Models.FirstOrDefault(p => p == Se.Settings.Video.TextToSpeech.ChatterboxModel);
                if (string.IsNullOrEmpty(SelectedModel))
                {
                    SelectedModel = Models.FirstOrDefault();
                }
                IsEngineSettingsVisible = true;
                IsModelDownloadVisible = true;
            }
            else if (SelectedEngine is OmniVoiceTtsCpp)
            {
                IsEngineSettingsVisible = true;
            }
            else if (SelectedEngine is Piper)
            {
                IsEngineSettingsVisible = true;
            }
            else if (SelectedEngine is KokoroTtsCpp)
            {
                var savedVoice = Se.Settings.Video.TextToSpeech.KokoroVoice;
                if (!string.IsNullOrEmpty(savedVoice))
                {
                    var match = Voices.FirstOrDefault(v =>
                        v.EngineVoice is Voices.KokoroVoice kv && kv.Voice == savedVoice);
                    if (match != null)
                    {
                        SelectedVoice = match;
                    }
                }
                IsEngineSettingsVisible = true;
            }
            else if (SelectedEngine is Murf)
            {
                ApiKey = Se.Settings.Video.TextToSpeech.MurfApiKey;
            }
            else if (SelectedEngine is GoogleSpeech)
            {
                ApiKey = Se.Settings.Video.TextToSpeech.GoogleApiKey;
                KeyFile = Se.Settings.Video.TextToSpeech.GoogleKeyFile;
            }
        });
    }

    internal void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            // Escape during a run cancels the run (like the Cancel button) instead of closing
            // the window over a live pipeline - closing also fires StopAllCrispAsrServers,
            // killing the engine server an in-flight Speak is talking to.
            if (IsGenerating)
            {
                _cancellationTokenSource?.Cancel();
                return;
            }

            // Same guard as the Close command: Escape reaches Avalonia's close machinery through
            // exactly the same path, so it must not be able to take the app down either (#12626).
            CloseWindowSafely();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/text-to-speech");
        }
    }

    internal void OnClosing(WindowClosingEventArgs e)
    {
        // Each teardown step is guarded and bracketed by tools-log breadcrumbs: a report of the
        // whole app dying when this window closes (#12626) left nothing in error-log.txt, which
        // points at a hard (native) crash - the last breadcrumb then names the step that died.
        Se.WriteToolsLog($"TTS window: closing (okPressed={OkPressed})");

        if (_settingsToRestore is { } restore)
        {
            var settings = Se.Settings.Video.TextToSpeech;
            settings.RemoveOriginalSpeech = restore.RemoveOriginalSpeech;
            settings.VadSilenceCompressionEnabled = restore.VadSilenceCompression;
            settings.HighQualityTimeStretchEnabled = restore.HighQualityTimeStretch;
        }

        // Title-bar close during a run: cancel the pipeline so it unwinds instead of running
        // headless against a closed window (progress writes, folder picker, message boxes) while
        // StopAllCrispAsrServers below kills the engine server it is talking to.
        try
        {
            _cancellationTokenSource?.Cancel();
        }
        catch (Exception ex)
        {
            SeLogger.Error(ex, "TTS window close: cancelling the pipeline failed");
        }

        // An enabled System.Timers.Timer is rooted: without stopping it here, every open/close
        // of this window leaked a view model whose Elapsed handler kept firing every 100 ms for
        // the rest of the session (ReviewSpeechViewModel already does this on close).
        try
        {
            _timer.StopAndDispose(OnTimerOnElapsed);
        }
        catch (Exception ex)
        {
            SeLogger.Error(ex, "TTS window close: stopping the playback timer failed");
        }

        // A close mid-run cancels the pipeline but does not always reach ResetGeneratingUiState.
        _sleepInhibitor.Dispose();

        // Only present when Test voice played a clip, and normally already gone: OK disposes it
        // before the close starts. This covers the paths that close without OK (Cancel, Escape,
        // title bar). Never dispose it inline here - see DisposePreviewPlayer (#13376).
        try
        {
            DisposePreviewPlayer();
        }
        catch (Exception ex)
        {
            SeLogger.Error(ex, "TTS window close: disposing the audio preview player failed");
        }

        // Release VRAM held by any still-running crispasr.exe servers so models don't stay
        // pinned for the rest of the SE session, then sweep the run's generation folder. Both
        // fire-and-forget on the threadpool — each StopServer is Kill + WaitForExit(2000), so
        // doing this on the UI thread could block the close by up to 4 × 2 s if all four engines
        // were used. AppDomain.ProcessExit performs the same teardown if SE exits before the task
        // completes, so nothing is left running.
        //
        // The sweep runs after the engines are stopped: a live server can still hold its last
        // clip open, which fails the recursive delete on Windows. Nothing the user asked to keep
        // lives in there — the merged wav is moved to the picked path before this point, and
        // Export copies the clips it writes (#13332).
        var runFolder = _waveFolder;
        var deleteTempFiles = Se.Settings.Video.TextToSpeech.DeleteTempFiles;
        _ = Task.Run(async () =>
        {
            StopAllCrispAsrServers();
            if (deleteTempFiles)
            {
                await TtsRunFolder.DeleteAsync(runFolder);
            }
            else
            {
                TtsRunFolder.DeleteIfEmpty(runFolder);
            }
        });

        try
        {
            UiUtil.SaveWindowPosition(Window);
        }
        catch (Exception ex)
        {
            SeLogger.Error(ex, "TTS window close: saving the window position failed");
        }

        Se.WriteToolsLog("TTS window: close cleanup done");
    }

    internal void OnLoaded(RoutedEventArgs e)
    {
        UiUtil.RestoreWindowPosition(Window);
        LoadSettings();
        _timer.Start();
    }

    internal void SelectedLanguageChanged(object? sender, SelectionChangedEventArgs e)
    {
        var engine = SelectedEngine;
        if (engine == null)
        {
            return;
        }

        if (engine is Murf murf)
        {
            Dispatcher.UIThread.PostSafe(async () =>
            {
                var voices = await murf.GetVoices(SelectedLanguage?.Code ?? string.Empty);
                Voices.Clear();
                Voices.AddRange(voices);

                var lastVoice = Voices.FirstOrDefault(v => v.Name == Se.Settings.Video.TextToSpeech.Voice);
                if (lastVoice == null)
                {
                    lastVoice = Voices.FirstOrDefault(p => p.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase) ||
                                                           p.Name.Contains("English", StringComparison.OrdinalIgnoreCase));
                }
                SelectedVoice = lastVoice ?? Voices.First();
            });
        }
    }

    internal void SelectedModelChanged(object? sender, SelectionChangedEventArgs e)
    {
        var engine = SelectedEngine;
        var voice = SelectedVoice;
        var model = SelectedModel;
        if (engine == null || voice == null || model == null)
        {
            return;
        }

        var previousLanguageName = SelectedLanguage?.Name;

        Dispatcher.UIThread.PostSafe(async () =>
        {
            if (engine.HasLanguageParameter)
            {
                var languages = await engine.GetLanguages(voice, model);
                Languages.Clear();
                foreach (var language in languages)
                {
                    Languages.Add(language);
                }

                // Keep the language the user already picked when it survives the model switch -
                // otherwise a MOSS-TTS quant change (Q4_K <-> F16) silently re-selects English.
                // Ask for THIS engine's saved language. Consulting the ElevenLabs key here meant
                // that e.g. Chatterbox Base -> Turbo -> Base landed on "Auto" instead of the saved
                // German, and the next Generate then persisted "Auto" over it.
                var savedLanguageName = GetSavedLanguageName(SelectedEngine);
                SelectedLanguage = Languages.FirstOrDefault(p => p.Name == previousLanguageName)
                                   ?? (string.IsNullOrEmpty(savedLanguageName)
                                       ? null
                                       : Languages.FirstOrDefault(p => p.Name == savedLanguageName));
                if (SelectedLanguage == null)
                {
                    // Fall back to the list's first entry so the combo is never left empty -
                    // Chatterbox Turbo, for example, offers only "Auto", whose code is not "en".
                    SelectedLanguage = Languages.FirstOrDefault(p => p.Code == "en") ?? Languages.FirstOrDefault();
                }
            }
        });
    }
}