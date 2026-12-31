using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Files.ImportPlainText;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.PromptFileSaved;
using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.SpeakFromLine;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using Nikse.SubtitleEdit.UiLogic.Media;
using ClipCheck = Nikse.SubtitleEdit.Features.Video.RemoveSwearWords.SwearWordVoiceCloner.ClipCheck;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

/// <param name="Code">Two-letter code, or empty for "Auto".</param>
public sealed record SwearWordLanguage(string Code, string Name)
{
    public override string ToString() => Name;
}

public sealed record SwearWordAudioTrack(FfmpegTrackInfo Track, string Name)
{
    public override string ToString() => Name;
}

public partial class RemoveSwearWordsViewModel : ObservableObject, IDisposable
{
    private const double PlayMarginSeconds = 1.0;

    [ObservableProperty] private ObservableCollection<SwearWordLanguage> _languages = new();
    [ObservableProperty] private SwearWordLanguage? _selectedLanguage;
    [ObservableProperty] private ObservableCollection<SwearWordAudioTrack> _audioTracks = new();
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanReplaceAudio))] private SwearWordAudioTrack? _selectedAudioTrack;
    [ObservableProperty] private bool _hasSeveralAudioTracks;
    [ObservableProperty] private bool _includeMildWords;
    [ObservableProperty] private bool _isolateSpeech;
    [ObservableProperty] private bool _keepBackground;
    [ObservableProperty] private int _startEarlierMilliseconds;
    [ObservableProperty] private ObservableCollection<ITtsEngine> _voiceEngines = new();
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanReplaceAudio))] private ITtsEngine? _selectedVoiceEngine;
    [ObservableProperty] private bool _speakWholeSentence;

    [ObservableProperty] private ObservableCollection<SwearWordItem> _items = new();
    [ObservableProperty] private SwearWordItem? _selectedItem;
    [ObservableProperty] private bool _hasSelectedItem;
    [ObservableProperty] private bool _hasItems;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private string _selectionText = string.Empty;
    [ObservableProperty] private string _emptyTitle;
    [ObservableProperty] private string _emptyHint;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanReplaceAudio))] private bool _isIdle = true;
    [ObservableProperty] private bool _isProgressIndeterminate;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private string _progressText = string.Empty;
    [ObservableProperty] private string _statusText;

    [ObservableProperty] private bool _hasLoadedSubtitle;
    [ObservableProperty] private bool _updateSubtitleText;
    [ObservableProperty] private bool _hasSelectedWords;
    public bool OkPressed { get; private set; }

    public Window? Window { get; set; }
    public VideoPlayerControl? VideoPlayer { get; set; }
    public AudioVisualizer? AudioVisualizer { get; set; }

    /// <summary>Asks the view to bring a row into view; the list is the view's to scroll.</summary>
    public Action<SwearWordItem>? ScrollIntoView { get; set; }

    private readonly IWindowService _windowService;
    private readonly IFileHelper _fileHelper;
    private readonly CrispAsrParakeet _engine = new();
    private readonly SleepInhibitorScope _sleepInhibitor = new("Remove swear words in speech");
    private readonly string _workFolder = Path.Combine(Path.GetTempPath(), "se-swear-words-" + Guid.NewGuid());
    private SwearWordVoiceCloner _voiceCloner;
    private readonly Dictionary<string, (string FileName, double StartSeconds)> _previews = new();
    private string _videoFileName = string.Empty;
    private int _initialAudioStreamIndex = -1;
    private FfmpegMediaInfo2? _mediaInfo;

    /// <summary>What was heard, and from which track in which way - so a changed word list needs no new listening.</summary>
    private List<SpeechToTextCheck.HeardWord> _words = new();
    private (int StreamIndex, bool IsolateSpeech, string Language)? _wordsSource;
    private string _languageCode = "en";

    private CancellationTokenSource? _cancellation;
    private UiTickPump? _positionTimer;
    private double? _playUntilSeconds;
    private long _playStartedTicks;
    private LibMpvDynamicPlayer? _resultPlayer;
    private bool _isUpdating;
    private bool _disposed;

    public RemoveSwearWordsViewModel(IWindowService windowService, IFileHelper fileHelper)
    {
        _windowService = windowService;
        _fileHelper = fileHelper;
        _voiceCloner = new SwearWordVoiceCloner(_workFolder);

        var l = Se.Language.Video.RemoveSwearWords;
        _statusText = l.Intro;
        _emptyTitle = l.NothingFoundYet;
        _emptyHint = l.NothingFoundYetHint;

        var settings = Se.Settings.Video.RemoveSwearWords;
        _includeMildWords = settings.IncludeMildWords;
        _isolateSpeech = settings.IsolateSpeech;
        _keepBackground = settings.KeepBackground;
        _startEarlierMilliseconds = Math.Clamp(settings.StartEarlierMilliseconds, 0, 500);
        _speakWholeSentence = settings.SpeakWholeSentence;
        LoadLanguages(settings.Language);
    }

    private static SwearWordAction DefaultAction =>
        Enum.TryParse<SwearWordAction>(Se.Settings.Video.RemoveSwearWords.Action, out var action) ? action : SwearWordAction.Mute;

    /// <param name="audioStreamIndex">The ffmpeg stream index of the audio track in use, or -1 for the first one.</param>
    public void Initialize(string videoFileName, int audioStreamIndex, AudioVisualizer? mainVisualizer, bool hasLoadedSubtitle = false)
    {
        HasLoadedSubtitle = hasLoadedSubtitle;
        _videoFileName = videoFileName;
        _initialAudioStreamIndex = audioStreamIndex;
        var peaks = mainVisualizer?.WavePeaks is { IsPlaceholder: false } mainPeaks
            ? mainPeaks
            : WavePeakData2.TryFromCache(videoFileName, audioStreamIndex);
        if (AudioVisualizer is { } visualizer)
        {
            visualizer.WavePeaks = peaks;
            visualizer.UpdateTheme();
        }
    }

    private bool _isWaveformReplacement;

    public bool CanReplaceAudio => IsIdle && SelectedAudioTrack != null && SelectedVoiceEngine != null &&
                                   !string.IsNullOrWhiteSpace(SelectedItem?.Replacement);

    internal void InitializeReplacement(string videoFileName, int audioStreamIndex, double start, double end)
    {
        _isWaveformReplacement = true;
        _videoFileName = videoFileName;
        _initialAudioStreamIndex = audioStreamIndex;
        StatusText = string.Empty;
        // Free text does not require a swear word dictionary for the language.
        Languages = new ObservableCollection<SwearWordLanguage>(CultureInfo.GetCultures(CultureTypes.NeutralCultures)
            .Where(c => c.Name.Length == 2).OrderBy(c => c.EnglishName)
            .Select(c => new SwearWordLanguage(c.Name, c.EnglishName)));
        SelectedLanguage = Languages.FirstOrDefault(l => l.Code == Se.Settings.Video.RemoveSwearWords.Language)
                           ?? Languages.First(l => l.Code == "en");
        var item = new SwearWordItem(string.Empty, string.Empty, string.Empty, -1, -1, start, end,
            SwearWordAction.Replace, string.Empty, _ => OnPropertyChanged(nameof(CanReplaceAudio)));
        Items.Add(item);
        SelectedItem = item;
    }

    internal List<SwearWordEdit> PlanEdits(SwearWordItem? preview = null)
    {
        if (!_isWaveformReplacement)
        {
            return SwearWordEditPlanner.Plan(GetSelections(preview), _words, SpeakWholeSentence);
        }

        if (SelectedItem is not { } item || string.IsNullOrWhiteSpace(item.Replacement) || item.EndSeconds <= item.StartSeconds)
        {
            return new();
        }

        var edit = SwearWordEditPlanner.Plan(new[] { item.ToSelection() }, _words, false).Single();
        return new() { edit with { IsWaveformReplacement = true, SlotEndSeconds = edit.EndSeconds } };
    }

    internal void OnLoaded()
    {
        Directory.CreateDirectory(_workFolder);
        if (AudioVisualizer is { } visualizer)
        {
            // A plain click only raises OnPrimarySingleClicked - and only while something listens
            // to OnVideoPositionChanged.
            visualizer.OnVideoPositionChanged += (_, e) => SeekTo(e.PositionInSeconds);
            visualizer.OnPrimarySingleClicked += (_, e) =>
            {
                SelectItemAt(e.Seconds);
                SeekTo(e.Seconds);
            };
            visualizer.OnPrimaryDoubleClicked += (_, e) =>
            {
                SelectItemAt(e.Seconds);
                PlayOriginal();
            };
        }

        if (VideoPlayer != null)
        {
            _ = OpenVideoAsync(VideoPlayer);
            _positionTimer = new UiTickPump(TimeSpan.FromMilliseconds(50));
            _positionTimer.Tick += (_, _) => OnPositionTick();
            _positionTimer.Start();
        }

        _ = LoadVoiceEnginesAsync();
        _ = Task.Run(() =>
        {
            var mediaInfo = FfmpegMediaInfo2.Parse(_videoFileName);
            Dispatcher.UIThread.Post(() => SetMediaInfo(mediaInfo));
        });
    }

    internal void SetMediaInfo(FfmpegMediaInfo2 mediaInfo)
    {
        _mediaInfo = mediaInfo;
        AudioTracks.Clear();
        foreach (var track in mediaInfo.Tracks.Where(p => p is { TrackType: FfmpegTrackType.Audio, StreamIndex: >= 0 }))
        {
            var language = string.IsNullOrEmpty(track.Language) ? string.Empty : track.Language + " - ";
            AudioTracks.Add(new SwearWordAudioTrack(track, $"#{AudioTracks.Count + 1}: {language}{track.TrackInfo}"));
        }

        HasSeveralAudioTracks = AudioTracks.Count > 1;
        SelectedAudioTrack = AudioTracks.FirstOrDefault(p => p.Track.StreamIndex == _initialAudioStreamIndex) ?? AudioTracks.FirstOrDefault();
        if (AudioTracks.Count == 0)
        {
            StatusText = Se.Language.Video.RemoveSwearWords.NoAudioTrack;
        }
    }

    private async Task OpenVideoAsync(VideoPlayerControl player)
    {
        try
        {
            await player.Open(_videoFileName);
            await player.WaitForPlayersReadyAsync(); // the track list is empty until then
            SelectAudioTrackInPlayer();
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Remove swear words: unable to open " + _videoFileName);
        }
    }

    private void SelectAudioTrackInPlayer()
    {
        if (_disposed || VideoPlayer?.VideoPlayer is not { } player || SelectedAudioTrack == null)
        {
            return;
        }

        var track = player.GetAudioTracks().FirstOrDefault(p => p.FfIndex == SelectedAudioTrack.Track.StreamIndex);
        if (track != null)
        {
            player.SetAudioTrack(track.Id);
        }
    }

    private void LoadLanguages(string selectedCode)
    {
        Languages.Clear();
        Languages.Add(new SwearWordLanguage(string.Empty, Se.Language.General.Auto));
        foreach (var language in SwearWordListFile.GetLanguages(Se.DictionariesFolder)
                     .Select(code => new SwearWordLanguage(code, GetLanguageName(code)))
                     .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            Languages.Add(language);
        }

        SelectedLanguage = Languages.FirstOrDefault(p => p.Code == selectedCode) ?? Languages[0];
    }

    internal static string GetLanguageName(string code)
    {
        try
        {
            return CultureInfo.GetCultureInfo(code).EnglishName;
        }
        catch (CultureNotFoundException)
        {
            return code;
        }
    }

    private async Task LoadVoiceEnginesAsync()
    {
        var engines = SwearWordVoiceCloner.GetEngines();
        ITtsEngine? firstInstalled = null;
        foreach (var engine in engines)
        {
            VoiceEngines.Add(engine);
            if (firstInstalled == null && await engine.IsInstalled(null))
            {
                firstInstalled = engine;
            }
        }

        var saved = Se.Settings.Video.RemoveSwearWords.VoiceEngine;
        SelectedVoiceEngine = VoiceEngines.FirstOrDefault(p => p.Name == saved) ?? firstInstalled ?? VoiceEngines.FirstOrDefault();
    }

    partial void OnSelectedAudioTrackChanged(SwearWordAudioTrack? oldValue, SwearWordAudioTrack? newValue)
    {
        SelectAudioTrackInPlayer();
        ForgetMadeAudio();
        if (oldValue != null && newValue != null && AudioVisualizer is { } visualizer)
        {
            // Without a saved waveform for this track, one is made when its words are looked for.
            visualizer.WavePeaks = WavePeakData2.TryFromCache(_videoFileName, newValue.Track.StreamIndex);
        }

        if (_wordsSource is { } source && source.StreamIndex != newValue?.Track.StreamIndex)
        {
            // Another track says other things at other times, so its words must be found first.
            var l = Se.Language.Video.RemoveSwearWords;
            _words = new();
            _wordsSource = null;
            Items.Clear();
            UpdateSelection();
            ReloadWaveform();
            EmptyTitle = l.NothingFoundYet;
            EmptyHint = l.NothingFoundYetHint;
            StatusText = l.Intro;
        }
    }

    /// <summary>The previews and cloned clips come from the sound as it was then.</summary>
    private void ForgetMadeAudio()
    {
        _previews.Clear();
        _voiceCloner = new SwearWordVoiceCloner(_workFolder);
    }

    partial void OnIncludeMildWordsChanged(bool value) => FindInHeardWords();
    partial void OnSelectedLanguageChanged(SwearWordLanguage? value) => FindInHeardWords();
    partial void OnKeepBackgroundChanged(bool value) => ForgetMadeAudio();

    partial void OnStartEarlierMillisecondsChanged(int value)
    {
        foreach (var item in Items.Where(p => !p.IsMovedByHand && p.FirstWordIndex >= 0))
        {
            item.SetTimes(GetStart(item.FirstWordIndex), item.EndSeconds);
        }

        ReloadWaveform();
    }

    partial void OnSelectedItemChanged(SwearWordItem? value)
    {
        HasSelectedItem = value != null;
        if (value == null)
        {
            return;
        }

        ScrollIntoView?.Invoke(value);
        CenterWaveformOn((value.StartSeconds + value.EndSeconds) / 2);
        if (VideoPlayer is { IsPlaying: false })
        {
            VideoPlayer.Position = value.StartSeconds;
        }

        ReloadWaveform();
    }

    partial void OnIsBusyChanged(bool value)
    {
        IsIdle = !value;
        _sleepInhibitor.SetActive(value);
    }

    private double GetStart(int wordIndex) => SwearWordEditPlanner.GetStart(_words, wordIndex, StartEarlierMilliseconds / 1000.0);

    // Parakeet cannot transcribe these three languages. Use a track tag in Auto mode
    // to choose the backend before we have a transcript to detect the language from.
    internal static string SpeechLanguage(string? selected, string trackLanguage)
    {
        if (!string.IsNullOrEmpty(selected))
        {
            return selected;
        }

        return trackLanguage.ToLowerInvariant() switch
        {
            "fo" or "fao" => "fo",
            "is" or "isl" or "ice" => "is",
            "no" or "nor" or "nb" or "nob" or "nn" or "nno" => "no",
            _ => string.Empty,
        };
    }

    internal (CrispAsrEngineBase Engine, WhisperModel Model, string Language) PickTranscription(string language)
    {
        var omniLanguage = language switch
        {
            "fo" => "fao_Latn",
            "is" => "isl_Latn",
            "no" => "nob_Latn",
            _ => null,
        };
        if (omniLanguage != null)
        {
            var omni = new CrispAsrOmni();
            var models = omni.Models;
            return (omni, models.FirstOrDefault(m => File.Exists(omni.GetModelForCmdLine(m.Name))) ?? models[0], omniLanguage);
        }

        var model = ImproveTimeCodesAligners.PickSpeechToTextModel(_engine, language, p => File.Exists(_engine.GetModelForCmdLine(p.Name)));
        return (_engine, model, string.IsNullOrEmpty(language) ? "auto" : language);
    }

    [RelayCommand]
    private async Task FindSwearWords()
    {
        var l = Se.Language.Video.RemoveSwearWords;
        if (IsBusy || Window == null || SelectedAudioTrack is not { } audioTrack)
        {
            return;
        }

        SaveSettings();
        var source = (audioTrack.Track.StreamIndex, IsolateSpeech, Language: SpeechLanguage(SelectedLanguage?.Code, audioTrack.Track.Language));
        if (_wordsSource == source)
        {
            FindInHeardWords();
            return;
        }

        var (engine, model, languageCode) = PickTranscription(source.Language);
        if (!await EnsureModelsAsync(source.IsolateSpeech, model, engine))
        {
            return;
        }

        VideoPlayer?.VideoPlayer.Pause();
        await RunAsync(async cancellationToken =>
        {
            var audioFileName = Path.Combine(_workFolder, "audio.wav");
            await Task.Run(() => SwearWordAudioProcessor.ExtractForSpeechToTextAsync(_videoFileName, audioTrack.Track.StreamIndex, audioFileName, cancellationToken), cancellationToken);
            await EnsureWaveformAsync(audioFileName);

            if (source.IsolateSpeech)
            {
                SetProgress(l.IsolatingSpeech, null);
                var separationModel = _engine.GetModelForCmdLine(SpeechIsolationModel.FileName);
                audioFileName = await Task.Run(() => SwearWordAudioProcessor.IsolateSpeechAsync(_engine.GetExecutable(), separationModel, audioFileName, _workFolder,
                    percent => Dispatcher.UIThread.Post(() => SetProgress(l.IsolatingSpeech, percent)), cancellationToken), cancellationToken);
            }

            SetProgress(l.Listening, null);
            var progress = new Progress<double>(percent => SetProgress(l.Listening, percent));
            var transcriber = MakeTranscriber(engine, model);
            _words = await Task.Run(() => transcriber.TranscribeAsync(audioFileName, languageCode, progress, cancellationToken), cancellationToken);
            _wordsSource = source;
            Items.Clear();
            FindInHeardWords();
        });
    }

    /// <summary>The waveform of a video the main window has made none for.</summary>
    private async Task EnsureWaveformAsync(string audioFileName)
    {
        if (AudioVisualizer is not { WavePeaks: null } visualizer)
        {
            return;
        }

        visualizer.WavePeaks = await Task.Run(() =>
        {
            using var generator = new WavePeakGenerator2(audioFileName);
            return generator.GeneratePeaks(0, Path.Combine(_workFolder, "audio.peaks"));
        });
    }

    /// <summary>
    /// Looks the heard words up in the list again. Words that were found before keep what the user
    /// did to them.
    /// </summary>
    private void FindInHeardWords()
    {
        if (_words.Count == 0 && _wordsSource == null)
        {
            // A word marked by hand can still be replaced, in this language.
            _languageCode = SelectedLanguage is { Code.Length: > 0 } language ? language.Code : _languageCode;
            return;
        }

        var l = Se.Language.Video.RemoveSwearWords;
        _languageCode = SpeechLanguage(SelectedLanguage?.Code, SelectedAudioTrack?.Track.Language ?? string.Empty);
        if (_languageCode.Length == 0)
        {
            _languageCode = DetectLanguage();
        }

        var hasList = Languages.Any(p => p.Code == _languageCode);
        var list = hasList ? SwearWordListFile.Load(Se.DictionariesFolder, _languageCode) : new List<SwearWord>();
        SetFoundItems(_words, new SwearWordMatcher(list, IncludeMildWords).Find(_words));

        var languageName = GetLanguageName(_languageCode);
        EmptyTitle = l.NoneFound;
        EmptyHint = _words.Count == 0 ? l.NoSpeechHeard : hasList ? l.NoneFoundHint : string.Format(l.NoWordListForX, languageName);
        StatusText = Items.Count > 0 ? string.Format(l.FoundXInLanguageY, Items.Count, languageName) : EmptyHint;
    }

    internal void SetFoundItems(List<SpeechToTextCheck.HeardWord> words, List<SwearWordHit> hits)
    {
        _words = words;
        var before = Items.Where(p => p.FirstWordIndex >= 0).ToDictionary(p => p.FirstWordIndex);
        var markedByHand = Items.Where(p => p.FirstWordIndex < 0).ToList();
        var selectedIndex = SelectedItem?.FirstWordIndex;
        var sentences = SwearWordEditPlanner.GetSentences(words);
        var items = new List<SwearWordItem>();
        foreach (var hit in hits)
        {
            var said = Join(words, hit.FirstIndex, hit.LastIndex);
            var replacement = GetReplacement(hit, said);
            if (before.TryGetValue(hit.FirstIndex, out var existing) && existing.LastWordIndex == hit.LastIndex)
            {
                existing.SetListReplacement(replacement);
                items.Add(existing);
                continue;
            }

            var (first, last) = sentences.First(p => hit.FirstIndex >= p.First && hit.FirstIndex <= p.Last);
            var textBefore = Join(words, first, hit.FirstIndex - 1);
            var textAfter = Join(words, hit.LastIndex + 1, last);

            // The punctuation belongs to the sentence, not to the word.
            var word = said.TrimEnd('.', ',', '!', '?', ';', ':', '\u2026', '"', '\u201d', '\u00bb');
            items.Add(new SwearWordItem(
                word,
                textBefore.Length == 0 ? string.Empty : textBefore + " ",
                said[word.Length..] + (textAfter.Length == 0 ? string.Empty : " " + textAfter),
                hit.FirstIndex, hit.LastIndex, GetStart(hit.FirstIndex), words[hit.LastIndex].EndSeconds,
                DefaultAction, replacement, OnItemChanged)
            {
                DetectedStartSeconds = words[hit.FirstIndex].StartSeconds,
            });
        }

        _isUpdating = true;
        Items.Clear();
        foreach (var item in items.Concat(markedByHand).OrderBy(p => p.StartSeconds))
        {
            Items.Add(item);
        }

        _isUpdating = false;
        UpdateSelection();
        SelectedItem = Items.FirstOrDefault(p => p.FirstWordIndex == selectedIndex) ?? Items.FirstOrDefault();
        ReloadWaveform();
    }

    /// <summary>"the shit's broken" becomes "the crap's broken".</summary>
    private static string GetReplacement(SwearWordHit hit, string said) =>
        hit.Word.Replacement.Length > 0 && SwearWordMatcher.IsPossessive(SwearWordMatcher.Normalize(said))
            ? hit.Word.Replacement + "'s"
            : hit.Word.Replacement;

    private static string Join(List<SpeechToTextCheck.HeardWord> words, int first, int last) =>
        last < first ? string.Empty : string.Join(' ', words.Skip(first).Take(last - first + 1).Select(p => p.Word));

    private string DetectLanguage()
    {
        var subtitle = new Subtitle();
        foreach (var (first, last) in SwearWordEditPlanner.GetSentences(_words))
        {
            subtitle.Paragraphs.Add(new Paragraph(Join(_words, first, last), _words[first].StartSeconds * 1000, _words[last].EndSeconds * 1000));
        }

        return LanguageAutoDetect.AutoDetectGoogleLanguage(subtitle) ?? "en";
    }

    private void OnItemChanged(SwearWordItem item)
    {
        if (!_isUpdating)
        {
            UpdateSelection();
        }
    }

    private void UpdateSelection()
    {
        var selected = Items.Count(p => p.IsSelected);
        HasItems = Items.Count > 0;
        HasSelection = selected > 0;
        HasSelectedWords = Items.Any(p => p.IsSelected && p.FirstWordIndex >= 0);
        SelectionText = HasItems ? string.Format(Se.Language.Video.RemoveSwearWords.XOfYSelected, selected, Items.Count) : string.Empty;
    }

    [RelayCommand]
    private void SelectAll() => ForAll(p => p.IsSelected = true);

    [RelayCommand]
    private void SelectNone() => ForAll(p => p.IsSelected = false);

    [RelayCommand]
    private void SetAllActions(SwearWordAction action)
    {
        Se.Settings.Video.RemoveSwearWords.Action = action.ToString();
        ForAll(p => p.Action = action);
    }

    private void ForAll(Action<SwearWordItem> action)
    {
        _isUpdating = true;
        foreach (var item in Items)
        {
            action(item);
        }

        _isUpdating = false;
        UpdateSelection();
    }

    [RelayCommand]
    private async Task EditWordList()
    {
        if (Window == null)
        {
            return;
        }

        var code = SelectedLanguage is { Code.Length: > 0 } language ? language.Code : _languageCode;
        var result = await _windowService.ShowDialogAsync<SwearWordListWindow, SwearWordListViewModel>(Window, vm => vm.Initialize(code));
        if (result.OkPressed)
        {
            LoadLanguages(SelectedLanguage?.Code ?? string.Empty);
            FindInHeardWords();
        }
    }

    /// <summary>Adds a word speech-to-text did not hear, marked in the waveform.</summary>
    [RelayCommand]
    private void AddMarked()
    {
        if (AudioVisualizer?.NewSelectionParagraph is not { } marked)
        {
            return;
        }

        AudioVisualizer.NewSelectionParagraph = null;
        var item = new SwearWordItem(Se.Language.Video.RemoveSwearWords.MarkedByHand, string.Empty, string.Empty, -1, -1,
            marked.StartTime.TotalSeconds, marked.EndTime.TotalSeconds, SwearWordAction.Mute, string.Empty, OnItemChanged) { IsMovedByHand = true };
        var index = Items.TakeWhile(p => p.StartSeconds < item.StartSeconds).Count();
        Items.Insert(index, item);
        UpdateSelection();
        SelectedItem = item;
    }

    internal void OnWaveformDragEnded()
    {
        if (SelectedItem is { } item)
        {
            item.OnTimesChanged();
        }
    }

    internal void OnWaveformDragStarted(SubtitleLineViewModel? line)
    {
        if (Items.FirstOrDefault(p => ReferenceEquals(p.Line, line)) is { } item)
        {
            item.IsMovedByHand = true;
            SelectedItem = item;
        }
    }

    internal SwearWordItem? SelectItemAt(double seconds)
    {
        var item = Items.FirstOrDefault(p => p.StartSeconds <= seconds && seconds <= p.EndSeconds);
        if (item != null)
        {
            SelectedItem = item;
        }

        return item;
    }

    /// <summary>
    /// The waveform only keeps the blocks around the view it was last given, so the window calls
    /// this too when that view moves (#15102).
    /// </summary>
    internal void ReloadWaveform()
    {
        if (AudioVisualizer is not { } visualizer)
        {
            return;
        }

        visualizer.SetPosition(visualizer.StartPositionSeconds, Items.Select(p => p.Line).ToList(), visualizer.CurrentVideoPositionSeconds,
            SelectedItem == null ? -1 : Items.IndexOf(SelectedItem), new List<SubtitleLineViewModel>());
        visualizer.InvalidateVisual();
    }

    private void CenterWaveformOn(double seconds)
    {
        if (AudioVisualizer is not { WavePeaks: { } peaks } visualizer || visualizer.Bounds.Width <= 0 || visualizer.ZoomFactor <= 0)
        {
            return;
        }

        // Not when it is in view already: the waveform would jump away under a click or a drag.
        var visibleSeconds = visualizer.Bounds.Width / (visualizer.ZoomFactor * peaks.SampleRate);
        if (seconds > visualizer.StartPositionSeconds && seconds < visualizer.StartPositionSeconds + visibleSeconds)
        {
            return;
        }

        visualizer.StartPositionSeconds = Math.Max(0, seconds - (visibleSeconds / 2));
    }

    private void OnPositionTick()
    {
        if (AudioVisualizer is not { } visualizer || VideoPlayer is not { } player)
        {
            return;
        }

        // The player reports the old position for a moment after a seek, which may be past the end.
        var position = player.Position;
        if (player.IsPlaying && _playUntilSeconds is { } until && position >= until && Environment.TickCount64 - _playStartedTicks > 300)
        {
            player.VideoPlayer.Pause();
            _playUntilSeconds = null;
        }

        if (player.IsPlaying && !visualizer.IsScrolling && (position > visualizer.EndPositionSeconds || position < visualizer.StartPositionSeconds))
        {
            visualizer.StartPositionSeconds = Math.Max(0, position - 0.25);
        }

        visualizer.CurrentVideoPositionSeconds = position;
        visualizer.InvalidateVisual();
    }

    private void SeekTo(double seconds)
    {
        if (VideoPlayer != null)
        {
            _playUntilSeconds = null;
            VideoPlayer.Position = Math.Max(0, seconds);
        }
    }

    [RelayCommand]
    private void TogglePlayPause()
    {
        _playUntilSeconds = null;
        StopResult();
        VideoPlayer?.VideoPlayer.PlayOrPause();
    }

    [RelayCommand]
    private void PlayOriginal()
    {
        if (SelectedItem is not { } item || VideoPlayer == null)
        {
            return;
        }

        StopResult();
        VideoPlayer.Position = Math.Max(0, item.StartSeconds - PlayMarginSeconds);
        _playUntilSeconds = item.EndSeconds + PlayMarginSeconds;
        _playStartedTicks = Environment.TickCount64;
        VideoPlayer.VideoPlayer.Play();
    }

    /// <summary>Makes the change to the selected word and plays it, with a little of what is around it.</summary>
    [RelayCommand]
    private async Task PlayResult()
    {
        if (IsBusy || SelectedItem is not { } item || SelectedAudioTrack == null)
        {
            return;
        }

        VideoPlayer?.VideoPlayer.Pause();
        StopResult();

        // Planned with the whole list, as the other words of the sentence decide how it is replaced.
        var edit = PlanEdits(item)
            .FirstOrDefault(p => p.StartSeconds <= item.StartSeconds && p.EndSeconds >= item.EndSeconds);
        if (edit == null)
        {
            return;
        }

        var key = $"{edit}|{SelectedVoiceEngine?.Name}|{_languageCode}";
        if (!_previews.TryGetValue(key, out var preview))
        {
            if (!await EnsureReadyToEditAsync(new[] { edit }))
            {
                return;
            }

            var processor = MakeProcessor(SelectedAudioTrack.Track);
            var fileName = Path.Combine(_workFolder, $"preview{Guid.NewGuid():N}.wav");
            var isDone = await RunAsync(async cancellationToken =>
            {
                var start = await Task.Run(() => processor.SavePreviewAsync(edit, fileName, _workFolder, new Progress<SwearWordProgress>(ShowProgress), cancellationToken), cancellationToken);
                preview = (fileName, start);
            });
            if (!isDone)
            {
                return;
            }

            if (processor.MutedReplacements.Count > 0)
            {
                await ShowMutedReplacementsAsync(processor);
            }
            else
            {
                _previews[key] = preview;
            }
        }

        try
        {
            _resultPlayer = SpeakFromLineReader.CreatePlayer();
            await _resultPlayer.LoadAudio(preview.FileName);
            _resultPlayer?.Play();
        }
        catch (Exception exception)
        {
            await ShowErrorAsync(exception);
        }
    }

    private void StopResult()
    {
        SpeakFromLineReader.DisposePlayer(_resultPlayer);
        _resultPlayer = null;
    }

    private List<SwearWordSelection> GetSelections(SwearWordItem? alwaysInclude = null) =>
        Items.Where(p => p.IsSelected || ReferenceEquals(p, alwaysInclude)).Select(p => p.ToSelection()).ToList();

    [RelayCommand]
    private async Task SaveVideo()
    {
        var l = Se.Language.Video.RemoveSwearWords;
        if (IsBusy || Window == null || SelectedAudioTrack is not { } audioTrack || _mediaInfo == null)
        {
            return;
        }

        var edits = PlanEdits();
        if (edits.Count == 0)
        {
            await MessageBox.Show(Window, l.Title, l.NothingSelected, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        SaveSettings();
        if (!await EnsureReadyToEditAsync(edits))
        {
            return;
        }

        VideoPlayer?.VideoPlayer.Pause();
        StopResult();
        var extension = Path.GetExtension(_videoFileName);
        var suggestedName = FileNameLengthHelper.Combine(Path.GetDirectoryName(_videoFileName) ?? string.Empty,
            Path.GetFileNameWithoutExtension(_videoFileName), (_isWaveformReplacement ? "_replaced" : "_clean") + extension);
        var outputFileName = await _fileHelper.PickSaveFile(Window, extension, suggestedName, l.SaveVideoDotDotDot);
        if (string.IsNullOrEmpty(outputFileName))
        {
            return;
        }

        if (string.Equals(Path.GetFullPath(outputFileName), Path.GetFullPath(_videoFileName), StringComparison.OrdinalIgnoreCase))
        {
            await MessageBox.Show(Window, Se.Language.General.Error, l.CannotOverwriteInput, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var processor = MakeProcessor(audioTrack.Track);
        var tracks = SwearWordVideoExport.GetTracks(_mediaInfo.Tracks);
        var duration = _mediaInfo.Duration?.TotalSeconds ?? 0;
        var isDone = await RunAsync(cancellationToken => Task.Run(
            () => processor.SaveVideoAsync(edits, tracks, duration, outputFileName, _workFolder, new Progress<SwearWordProgress>(ShowProgress), cancellationToken), cancellationToken));
        if (!isDone)
        {
            return;
        }

        await ShowMutedReplacementsAsync(processor);
        await _windowService.ShowDialogAsync<PromptFileSavedWindow, PromptFileSavedViewModel>(Window, vm =>
            vm.Initialize(Se.Language.General.FileSaved, string.Format(Se.Language.General.FileSavedToX, outputFileName), outputFileName, true, true));
    }

    private async Task ShowMutedReplacementsAsync(SwearWordAudioProcessor processor)
    {
        if (processor.MutedReplacements.Count > 0)
        {
            var l = Se.Language.Video.RemoveSwearWords;
            await MessageBox.Show(Window!, l.Title,
                string.Format(l.MutedReplacementsX, processor.MutedReplacements.Count, string.Join(", ", processor.MutedReplacements.Distinct().Take(10))),
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private SwearWordAudioProcessor MakeProcessor(FfmpegTrackInfo audioTrack)
    {
        var engine = SelectedVoiceEngine;
        var languageCode = _languageCode;
        return new SwearWordAudioProcessor(_videoFileName, audioTrack, _engine.GetExecutable(),
            KeepBackground ? _engine.GetModelForCmdLine(SpeechIsolationModel.FileName) : null,
            (edit, reference, cancellationToken) => _voiceCloner.SpeakAsync(engine!, languageCode, edit, reference,
                (clip, token) => CheckClipAsync(clip, languageCode, edit.SpokenText, token), cancellationToken));
    }

    private async Task<ClipCheck> CheckClipAsync(string clipFileName, string languageCode, string spokenText, CancellationToken cancellationToken)
    {
        var (engine, model, language) = PickTranscription(languageCode);
        if (!File.Exists(engine.GetModelForCmdLine(model.Name)))
        {
            return ClipCheck.Accepted; // nothing to listen with - only words marked by hand
        }

        var audioFileName = clipFileName + ".16.wav";
        List<SpeechToTextCheck.HeardWord> heard;
        try
        {
            if (!spokenText.Any(char.IsWhiteSpace))
            {
                await SwearWordAudioProcessor.PrepareWordCheckAsync(clipFileName, audioFileName, cancellationToken);
            }
            else
            {
                await SwearWordAudioProcessor.ExtractForSpeechToTextAsync(clipFileName, 0, audioFileName, cancellationToken);
            }

            // VAD can discard an entire single-word replacement.
            var transcriber = new CrispAsrWordTranscriber(engine.GetExecutable(), engine.BackendName, engine.GetModelForCmdLine(model.Name), vadModel: null);
            heard = await transcriber.TranscribeAsync(audioFileName, language, null, cancellationToken);
        }
        finally
        {
            TryDelete(audioFileName);
        }

        if (heard.Count == 0)
        {
            return ClipCheck.NoSpeech;
        }

        var matcher = new SwearWordMatcher(SwearWordListFile.Load(Se.DictionariesFolder, languageCode), IncludeMildWords);
        return matcher.HasUnexpectedSwearWord(spokenText, heard) ? ClipCheck.SwearWord : ClipCheck.Accepted;
    }

    private static CrispAsrWordTranscriber MakeTranscriber(CrispAsrEngineBase engine, WhisperModel model) =>
        new(engine.GetExecutable(), engine.BackendName, engine.GetModelForCmdLine(model.Name),
            CrispAsrWordTranscriber.FindVadModel(engine, Se.Settings.Tools.AudioToText.CrispAsrVad));

    /// <summary>Everything the edits need, asked for before the work starts.</summary>
    private async Task<bool> EnsureReadyToEditAsync(IReadOnlyList<SwearWordEdit> edits)
    {
        if (KeepBackground && !await EnsureModelsAsync(isSeparationNeeded: true, speechToTextModel: null, _engine))
        {
            return false;
        }

        return edits.All(p => p.Action != SwearWordAction.Replace) ||
               (SelectedVoiceEngine != null && await SwearWordVoiceCloner.EnsureReadyAsync(SelectedVoiceEngine, Window!, _windowService));
    }

    /// <summary>One question for all missing models, not one after each download (#16598).</summary>
    private async Task<bool> EnsureModelsAsync(bool isSeparationNeeded, WhisperModel? speechToTextModel, CrispAsrEngineBase engine)
    {
        if (!await TtsVoiceInstaller.EnsureCrispAsrForSpeechRemoval(Window, _windowService,
                _isWaveformReplacement ? Se.Language.Waveform.ReplaceAudio : Se.Language.Video.RemoveSwearWords.Title))
        {
            return false;
        }

        var missing = new List<(WhisperModel Model, string Name)>();
        if (speechToTextModel != null)
        {
            missing.Add((speechToTextModel, speechToTextModel.Name));
        }

        if (isSeparationNeeded)
        {
            missing.Add((SpeechIsolationModel.ToWhisperModel(), SpeechIsolationModel.DisplayName));
        }

        missing.RemoveAll(p => File.Exists(engine.GetModelForCmdLine(p.Model.Name)));
        if (missing.Count == 0)
        {
            return true;
        }

        var title = missing.Count == 1
            ? string.Format(Se.Language.General.DownloadXQuestion, missing[0].Name)
            : string.Format(Se.Language.Video.TextToSpeech.DownloadXModelsQuestion, missing.Count);
        var list = string.Join(Environment.NewLine, missing.Select(p => $"\u2022 {p.Name} ({p.Model.Size})"));
        if (await MessageBox.Show(Window!, title, list, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question) != MessageBoxResult.Yes)
        {
            return false;
        }

        foreach (var (model, name) in missing)
        {
            if (!await SpeechIsolationModelDownload.DownloadModelAsync(Window!, _windowService, engine, model, name))
            {
                return false;
            }
        }

        return true;
    }

    /// <returns>False when it was cancelled or failed; a failure has been shown to the user.</returns>
    private async Task<bool> RunAsync(Func<CancellationToken, Task> work)
    {
        using var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        SetProgress(Se.Language.Video.RemoveSwearWords.ReadingAudio, null);
        IsBusy = true;
        Exception? error = null;
        try
        {
            await work(cancellation.Token);
            return true;
        }
        catch (Exception) when (cancellation.IsCancellationRequested)
        {
            // Whatever a killed process or a closed pipe threw, the user asked for it.
            StatusText = Se.Language.General.Cancelled;
        }
        catch (Exception exception)
        {
            error = exception;
        }
        finally
        {
            _cancellation = null;
            IsBusy = false;
            if (_disposed)
            {
                DeleteWorkFolder();
            }
        }

        if (error != null)
        {
            await ShowErrorAsync(error);
        }

        return false;
    }

    private async Task ShowErrorAsync(Exception exception)
    {
        Se.LogError(exception, "Remove swear words");
        if (Window != null && !_disposed)
        {
            var message = _isWaveformReplacement
                ? exception is SwearWordVoiceCloner.RejectedClipException ? Se.Language.Waveform.ReplacementFailed : exception.Message
                : string.Format(Se.Language.Video.RemoveSwearWords.FailedX, exception.Message);
            await MessageBox.Show(Window, Se.Language.General.Error, message,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowProgress(SwearWordProgress progress)
    {
        var l = Se.Language.Video.RemoveSwearWords;
        SetProgress(progress.Step switch
        {
            SwearWordStep.SeparatingSpeech => l.SeparatingSpeech,
            SwearWordStep.MakingSpeech => l.MakingSpeech,
            SwearWordStep.SavingVideo => l.SavingVideo,
            _ => l.ReadingAudio,
        }, progress.Percent);
    }

    private void SetProgress(string text, double? percent)
    {
        IsProgressIndeterminate = percent == null;
        ProgressValue = percent ?? 0;
        ProgressText = percent == null ? text : $"{text} {percent:0}%";
    }

    private void SaveSettings()
    {
        if (_isWaveformReplacement)
        {
            return;
        }

        var settings = Se.Settings.Video.RemoveSwearWords;
        settings.Language = SelectedLanguage?.Code ?? string.Empty;
        settings.IncludeMildWords = IncludeMildWords;
        settings.IsolateSpeech = IsolateSpeech;
        settings.KeepBackground = KeepBackground;
        settings.StartEarlierMilliseconds = StartEarlierMilliseconds;
        settings.VoiceEngine = SelectedVoiceEngine?.Name ?? settings.VoiceEngine; // none until they are loaded
        settings.SpeakWholeSentence = SpeakWholeSentence;
    }

    [RelayCommand]
    private void Ok()
    {
        if (IsBusy || !HasLoadedSubtitle || !UpdateSubtitleText || !HasSelectedWords)
        {
            return;
        }

        OkPressed = true;
        Window?.Close();
    }

    /// <summary>Stops what is running; closes the window when nothing is.</summary>
    [RelayCommand]
    private void Cancel()
    {
        if (IsBusy)
        {
            _cancellation?.Cancel();
            return;
        }

        Window?.Close();
    }

    internal void OnSpaceKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None && e.Source is not TextBox)
        {
            e.Handled = true;
            TogglePlayPause();
        }
    }

    internal void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
        }
        else if (e.Key == Key.F5)
        {
            e.Handled = true;
            if (e.KeyModifiers == KeyModifiers.Shift)
            {
                PlayOriginal();
            }
            else
            {
                PlayResultCommand.Execute(null);
            }
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/remove-swear-words");
        }
    }

    private static void TryDelete(string fileName)
    {
        try
        {
            File.Delete(fileName);
        }
        catch
        {
            // best effort
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        SaveSettings();
        _cancellation?.Cancel();
        _positionTimer?.Dispose();
        _sleepInhibitor.Dispose();
        StopResult();

        // Here, not from Closed: mpv's render context is freed before that (#15971).
        VideoPlayer?.CloseAndDisposePlayer();
        if (!IsBusy)
        {
            DeleteWorkFolder(); // else when the cancelled work has ended
        }
    }

    private void DeleteWorkFolder()
    {
        try
        {
            Directory.Delete(_workFolder, true);
        }
        catch
        {
            // Temp cleanup is best effort.
        }
    }
}
