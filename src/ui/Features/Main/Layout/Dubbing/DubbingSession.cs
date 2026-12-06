using Nikse.SubtitleEdit.Features.Video.TextToSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.ActorVoices;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.SpeakFromLine;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Voices;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Main.Layout.Dubbing;

/// <summary>Where a line is in the dubbing workflow of layout 14.</summary>
internal enum DubStatus
{
    /// <summary>No clip yet (or nothing to say on the line).</summary>
    NotVoiced,
    Queued,
    Generating,
    Voiced,
    /// <summary>A clip exists, but the text or the voice changed since it was made.</summary>
    Stale,
    Approved,
    Failed,
}

/// <summary>One generated clip: the speakable text and the voice it was made from.</summary>
internal sealed class DubClip
{
    public required string FileName { get; init; }
    public required string Text { get; init; }
    public required string VoiceKey { get; init; }
    public double? DurationSeconds { get; init; }
    public bool Approved { get; set; }
}

/// <summary>
/// What a line is voiced with: any TTS engine, one of its voices, and - like a row of the Text to
/// Speech cast - an optional model and voice-design instruction.
/// </summary>
internal sealed record DubVoice(ITtsEngine Engine, Voice Voice, TtsLanguage? Language, string? Model = null, string? Instruction = null)
{
    /// <summary>Two voices with the same key make the same clip; a clip made with another key is stale.</summary>
    public string Key => string.Join("|", Engine.Name, Voice.Name, Language?.Name ?? string.Empty, Model ?? string.Empty, Instruction ?? string.Empty);

    public string Label => Voice.DisplayName;
}

/// <summary>
/// The dubbing state of one main window: the default voice and the voice of each speaker, a
/// generated clip per line, and a queue that voices lines one at a time in the background. It
/// outlives layout rebuilds, so switching layouts keeps the clips. Lines are keyed by object, so
/// the clips of a closed file simply fall away with its lines.
/// </summary>
internal sealed class DubbingSession
{
    private static readonly ConditionalWeakTable<MainViewModel, DubbingSession> Sessions = new();

    private readonly ConditionalWeakTable<SubtitleLineViewModel, DubClip> _clips = new();
    private readonly ConditionalWeakTable<SubtitleLineViewModel, string> _errors = new();
    private readonly Queue<SubtitleLineViewModel> _queue = new();
    private readonly HashSet<SubtitleLineViewModel> _queued = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, DubVoice> _actorVoices = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "se-dub-" + Guid.NewGuid().ToString("N"));
    private CancellationTokenSource _cts = new();
    private SubtitleLineViewModel? _generating;
    private DateTime _generatingStartedUtc;
    private double _generatedSeconds;
    private int _generatedCount;
    private bool _running;
    private bool _restoreTried;
    private LibMpvDynamicPlayer? _player;
    private List<ITtsEngine>? _engines;

    public static DubbingSession For(MainViewModel vm) => Sessions.GetValue(vm, _ => new DubbingSession());

    /// <summary>The voice of lines without a speaker voice of their own.</summary>
    public DubVoice? DefaultVoice { get; private set; }

    /// <summary>The voice of each speaker (the line's Actor), from the cast dialog.</summary>
    public IReadOnlyDictionary<string, DubVoice> ActorVoices => _actorVoices;

    /// <summary>
    /// One instance of every engine for the whole session, so a local engine starts its server
    /// once. Replaceable in tests.
    /// </summary>
    internal List<ITtsEngine> Engines
    {
        get => _engines ??= Locator.Services?.GetService(typeof(ITtsDownloadService)) is ITtsDownloadService downloadService
            ? TtsEngineCatalog.CreateAll(downloadService)
            : new List<ITtsEngine>();
        set => _engines = value;
    }

    /// <summary>Makes one clip of the text with the voice; null when there is nothing to say. Replaceable in tests.</summary>
    internal Func<string, DubVoice, string, CancellationToken, Task<string?>> Generator { get; set; } = GenerateWithEngineAsync;

    /// <summary>The length of a clip in seconds, null when unknown. Replaceable in tests.</summary>
    internal Func<string, double?> MeasureDuration { get; set; } = MeasureWithFfmpeg;

    /// <summary>A line's status, clip or error changed (raised on the thread that changed it - the UI thread).</summary>
    public event Action<SubtitleLineViewModel>? LineChanged;

    /// <summary>The default voice or the cast changed: every line may have gone stale.</summary>
    public event Action? VoicesChanged;

    public bool HasVoice => DefaultVoice != null;

    /// <summary>
    /// The session's own instance of an engine picked in a dialog (which makes its own): the
    /// dialog's instance takes the place of the session's, so there stays one per engine.
    /// </summary>
    public ITtsEngine AdoptEngine(ITtsEngine engine)
    {
        var engines = Engines;
        var index = engines.FindIndex(e => e.Name == engine.Name);
        if (index >= 0)
        {
            engines[index] = engine;
        }
        else
        {
            engines.Add(engine);
        }

        return engine;
    }

    public ITtsEngine? GetEngine(string? name) => string.IsNullOrEmpty(name) ? null : Engines.FirstOrDefault(e => e.Name == name);

    /// <summary>Sets the default voice. Clips made with another voice turn stale.</summary>
    public void SetDefaultVoice(DubVoice voice)
    {
        DefaultVoice = voice;
        VoicesChanged?.Invoke();
    }

    /// <summary>Sets (or with null clears) one speaker's voice.</summary>
    public void SetActorVoice(string actor, DubVoice? voice)
    {
        actor = actor.Trim();
        if (voice == null)
        {
            _actorVoices.Remove(actor);
        }
        else
        {
            _actorVoices[actor] = voice;
        }

        VoicesChanged?.Invoke();
    }

    /// <summary>
    /// Takes the cast from the Text to Speech cast dialog's saved mappings (the dialog itself
    /// saves them): each listed speaker gets the engine, voice, model and instruction of their
    /// row; a speaker without a usable row falls back to the default voice.
    /// </summary>
    public async Task ApplyCastAsync(IEnumerable<string> actors, IEnumerable<ActorVoiceMapping> mappings)
    {
        var byActor = mappings
            .Where(m => !string.IsNullOrWhiteSpace(m.Actor))
            .GroupBy(m => m.Actor.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var actor in actors.Select(a => a.Trim()).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            _actorVoices.Remove(actor);
            if (byActor.TryGetValue(actor, out var mapping) && await ResolveAsync(mapping) is { } voice)
            {
                _actorVoices[actor] = voice;
            }
        }

        VoicesChanged?.Invoke();
    }

    private async Task<DubVoice?> ResolveAsync(ActorVoiceMapping mapping)
    {
        var engine = GetEngine(mapping.EngineName);
        if (engine == null || string.IsNullOrEmpty(mapping.VoiceName))
        {
            return null;
        }

        try
        {
            var voice = (await engine.GetVoices(string.Empty)).FirstOrDefault(v => v.Name == mapping.VoiceName);
            if (voice == null)
            {
                return null;
            }

            return new DubVoice(engine, voice, await GetLanguageAsync(engine, voice, TextToSpeechViewModel.GetSavedLanguageName(engine)),
                string.IsNullOrEmpty(mapping.Model) ? null : mapping.Model,
                string.IsNullOrWhiteSpace(mapping.Instruction) ? null : mapping.Instruction.Trim());
        }
        catch (Exception ex)
        {
            Se.LogError(ex, $"Dubbing: loading the voice of {mapping.Actor} failed");
            return null;
        }
    }

    private static async Task<TtsLanguage?> GetLanguageAsync(ITtsEngine engine, Voice voice, string? preferred)
    {
        if (!engine.HasLanguageParameter)
        {
            return null;
        }

        var languages = await engine.GetLanguages(voice, null);
        return languages.FirstOrDefault(l => l.Name == preferred) ?? languages.FirstOrDefault();
    }

    /// <summary>
    /// Takes the dubbing voice saved last time, and the remembered cast of the given speakers, when
    /// the engines are installed - so a single line can be voiced again without a dialog. Tried
    /// once per session.
    /// </summary>
    public async Task<bool> TryRestoreFromSettingsAsync(IEnumerable<string> actors)
    {
        if (HasVoice || _restoreTried)
        {
            return HasVoice;
        }

        _restoreTried = true;
        var settings = Se.Settings.Video.TextToSpeech;
        try
        {
            var engine = GetEngine(settings.DubbingEngine);
            if (engine == null || !await engine.IsInstalled(engine.HasRegion ? settings.AzureRegion : null))
            {
                return false;
            }

            var voice = (await engine.GetVoices(string.Empty)).FirstOrDefault(v => v.Name == settings.DubbingVoice);
            if (voice == null || !engine.IsVoiceInstalled(voice) || HasVoice)
            {
                return HasVoice;
            }

            DefaultVoice = new DubVoice(engine, voice, await GetLanguageAsync(engine, voice, settings.DubbingLanguage));
            await ApplyCastAsync(actors, settings.LastActorVoiceMappings ?? []);
            return true;
        }
        catch (Exception ex)
        {
            Se.LogError(ex, "Dubbing: restoring the voice failed");
            return false;
        }
    }

    public DubVoice? GetVoice(SubtitleLineViewModel line)
    {
        return !string.IsNullOrWhiteSpace(line.Actor) && _actorVoices.TryGetValue(line.Actor.Trim(), out var voice)
            ? voice
            : DefaultVoice;
    }

    internal string GetVoiceKey(SubtitleLineViewModel line) => GetVoice(line)?.Key ?? string.Empty;

    public static string GetSpeakableText(SubtitleLineViewModel line) => SpeakFromLineReader.GetSpeakableText(line.Text ?? string.Empty);

    public DubClip? GetClip(SubtitleLineViewModel line) => _clips.TryGetValue(line, out var clip) ? clip : null;

    public string? GetError(SubtitleLineViewModel line) => _errors.TryGetValue(line, out var error) ? error : null;

    public DubStatus GetStatus(SubtitleLineViewModel line)
    {
        if (ReferenceEquals(_generating, line))
        {
            return DubStatus.Generating;
        }

        if (_queued.Contains(line))
        {
            return DubStatus.Queued;
        }

        if (_errors.TryGetValue(line, out _))
        {
            return DubStatus.Failed;
        }

        if (!_clips.TryGetValue(line, out var clip))
        {
            return DubStatus.NotVoiced;
        }

        if (clip.Text != GetSpeakableText(line) || clip.VoiceKey != GetVoiceKey(line))
        {
            return DubStatus.Stale;
        }

        return clip.Approved ? DubStatus.Approved : DubStatus.Voiced;
    }

    /// <summary>
    /// How many seconds the clip runs past the start of the next line (past its own end for the
    /// last line); null when it fits or its length is unknown.
    /// </summary>
    public double? GetOverrunSeconds(SubtitleLineViewModel line, SubtitleLineViewModel? next)
    {
        if (!_clips.TryGetValue(line, out var clip) || clip.DurationSeconds is not { } duration)
        {
            return null;
        }

        var available = next != null
            ? (next.StartTime - line.StartTime).TotalSeconds
            : (line.EndTime - line.StartTime).TotalSeconds;
        var overrun = duration - available;
        return overrun > 0.05 ? overrun : null;
    }

    /// <summary>Marks a voiced line as approved, or takes the approval back.</summary>
    public void ToggleApproved(SubtitleLineViewModel line)
    {
        var status = GetStatus(line);
        if (status is DubStatus.Voiced or DubStatus.Approved && _clips.TryGetValue(line, out var clip))
        {
            clip.Approved = !clip.Approved;
            LineChanged?.Invoke(line);
        }
    }

    /// <summary>Approves voiced lines, or takes the approval back; lines without a current clip are left alone.</summary>
    public void SetApproved(IEnumerable<SubtitleLineViewModel> lines, bool approved)
    {
        foreach (var line in lines)
        {
            if (GetStatus(line) is DubStatus.Voiced or DubStatus.Approved && _clips.TryGetValue(line, out var clip) && clip.Approved != approved)
            {
                clip.Approved = approved;
                LineChanged?.Invoke(line);
            }
        }
    }

    /// <summary>Throws away the clips of the lines, so they are not voiced any more.</summary>
    public void DeleteClips(IEnumerable<SubtitleLineViewModel> lines)
    {
        foreach (var line in lines)
        {
            var had = _errors.Remove(line);
            if (_clips.TryGetValue(line, out var clip))
            {
                StopPlayback(); // the clip may be the one playing
                TryDeleteClip(clip.FileName);
                _clips.Remove(line);
                had = true;
            }

            if (had)
            {
                LineChanged?.Invoke(line);
            }
        }
    }

    /// <summary>Queues lines for voicing; lines with nothing to say, without a voice, or already queued, are skipped.</summary>
    public void Enqueue(IEnumerable<SubtitleLineViewModel> lines)
    {
        foreach (var line in lines)
        {
            if (GetVoice(line) == null || string.IsNullOrEmpty(GetSpeakableText(line)) || _queued.Contains(line) || ReferenceEquals(_generating, line))
            {
                continue;
            }

            if (!_running && _queue.Count == 0)
            {
                BatchTotal = 0; // a new run
                BatchDone = 0;
            }

            _errors.Remove(line);
            BatchTotal++;
            _queue.Enqueue(line);
            _queued.Add(line);
            LineChanged?.Invoke(line);
        }

        if (!_running && _queue.Count > 0)
        {
            _ = RunQueueAsync();
        }
    }

    /// <summary>Whether a line needs voicing: never voiced, changed since, or failed last time.</summary>
    public bool NeedsVoicing(SubtitleLineViewModel line)
    {
        return GetStatus(line) is DubStatus.NotVoiced or DubStatus.Stale or DubStatus.Failed &&
               !string.IsNullOrEmpty(GetSpeakableText(line));
    }

    public bool IsBusy => _running;

    public int QueueLength => _queue.Count + (_generating != null ? 1 : 0);

    /// <summary>Lines queued in the current run (since the queue was last empty), less any stopped.</summary>
    public int BatchTotal { get; private set; }

    /// <summary>Lines of the current run that are finished, voiced or not.</summary>
    public int BatchDone { get; private set; }

    /// <summary>The line being generated right now, if any.</summary>
    public SubtitleLineViewModel? GeneratingLine => _generating;

    /// <summary>How long the line being generated has been at it.</summary>
    public TimeSpan GeneratingElapsed(DateTime utcNow) => _generating == null ? TimeSpan.Zero : utcNow - _generatingStartedUtc;

    /// <summary>
    /// Progress of the current run from 0 to 1. The line being generated counts in part, guessed from
    /// how long lines have taken so far, and never as done - so slow engines still show the bar moving.
    /// </summary>
    public double GetProgress(DateTime utcNow)
    {
        if (BatchTotal <= 0)
        {
            return 0;
        }

        var done = (double)BatchDone;
        if (_generating != null && _generatedCount > 0)
        {
            var average = _generatedSeconds / _generatedCount;
            if (average > 0)
            {
                done += Math.Min(GeneratingElapsed(utcNow).TotalSeconds / average, 0.95);
            }
        }

        return Math.Clamp(done / BatchTotal, 0, 1);
    }

    /// <summary>Raised when the queue starts or finishes running.</summary>
    public event Action? BusyChanged;

    /// <summary>Empties the queue and cancels the line being generated.</summary>
    public void Stop()
    {
        var dropped = new List<SubtitleLineViewModel>(_queue);
        _queue.Clear();
        _queued.Clear();
        BatchTotal = Math.Max(BatchDone, BatchTotal - dropped.Count);
        _cts.Cancel();
        _cts.Dispose();
        _cts = new CancellationTokenSource();
        foreach (var line in dropped)
        {
            LineChanged?.Invoke(line);
        }
    }

    /// <summary>The queue runs on the UI thread's context; the engines do their work off it.</summary>
    internal async Task RunQueueAsync()
    {
        _running = true;
        BusyChanged?.Invoke();
        try
        {
            while (_queue.Count > 0)
            {
                var line = _queue.Dequeue();
                _queued.Remove(line);
                var voice = GetVoice(line);
                var text = GetSpeakableText(line);
                if (voice == null || string.IsNullOrEmpty(text))
                {
                    BatchDone++;
                    LineChanged?.Invoke(line);
                    continue;
                }

                var token = _cts.Token;
                _generating = line;
                _generatingStartedUtc = DateTime.UtcNow;
                LineChanged?.Invoke(line);
                try
                {
                    var folder = Path.Combine(_folder, Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(folder);
                    var fileName = await Generator(text, voice, folder, token);
                    token.ThrowIfCancellationRequested();
                    _generatedSeconds += (DateTime.UtcNow - _generatingStartedUtc).TotalSeconds;
                    _generatedCount++;
                    if (fileName != null)
                    {
                        var duration = await Task.Run(() => MeasureDuration(fileName), token);
                        if (_clips.TryGetValue(line, out var old))
                        {
                            TryDeleteClip(old.FileName);
                        }

                        _clips.AddOrUpdate(line, new DubClip { FileName = fileName, Text = text, VoiceKey = voice.Key, DurationSeconds = duration });
                    }
                }
                catch (OperationCanceledException)
                {
                    // stopped
                }
                catch (Exception ex)
                {
                    Se.LogError(ex, "Dubbing: voicing a line failed");
                    _errors.AddOrUpdate(line, ex.Message);
                }
                finally
                {
                    _generating = null;
                    BatchDone++;
                    LineChanged?.Invoke(line);
                }
            }
        }
        finally
        {
            _running = false;
            BusyChanged?.Invoke();
        }
    }

    /// <summary>
    /// Voices one line the way the Text to Speech dialog does: the voice-design instruction is
    /// applied around the call, and the engine runs off the UI thread.
    /// </summary>
    private static async Task<string?> GenerateWithEngineAsync(string text, DubVoice voice, string folder, CancellationToken cancellationToken)
    {
        var region = voice.Engine.HasRegion ? Se.Settings.Video.TextToSpeech.AzureRegion : null;
        var result = await TtsInstructionSwap.RunAsync(voice.Engine, voice.Instruction,
            () => voice.Engine.Speak(text, folder, voice.Voice, voice.Language, region, voice.Model, cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();
        if (result.Error || string.IsNullOrEmpty(result.FileName) || !File.Exists(result.FileName))
        {
            throw new InvalidOperationException(string.IsNullOrEmpty(result.ErrorMessage)
                ? $"{voice.Engine.Name} did not produce any audio."
                : result.ErrorMessage);
        }

        return result.FileName;
    }

    /// <summary>Plays a line's clip; false when it has none.</summary>
    public async Task<bool> PlayClipAsync(SubtitleLineViewModel line)
    {
        if (!_clips.TryGetValue(line, out var clip) || !File.Exists(clip.FileName))
        {
            return false;
        }

        _player ??= SpeakFromLineReader.CreatePlayer();
        await _player.LoadAudio(clip.FileName);
        _player.Play();
        return true;
    }

    public void StopPlayback()
    {
        _player?.Pause();
    }

    private static double? MeasureWithFfmpeg(string fileName)
    {
        try
        {
            return FfmpegMediaInfo2.Parse(fileName).Duration?.TotalSeconds;
        }
        catch
        {
            return null;
        }
    }

    private static void TryDeleteClip(string fileName)
    {
        try
        {
            var folder = Path.GetDirectoryName(fileName);
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }
        catch
        {
            // a clip that is still playing can't be deleted; the temp folder is cleaned later
        }
    }
}
