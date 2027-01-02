using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Tools.BeautifyTimeCodes.Profile;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Tools.BeautifyTimeCodes;

public partial class BeautifyTimeCodesViewModel : ObservableObject, IDisposable
{
    public Window? Window { get; set; }
    public bool OkPressed { get; private set; }

    private readonly System.Timers.Timer _timerUpdatePreview;
    private UiTickPump? _positionTimer; // posted ticks, not a DispatcherTimer - see UiTickPump
    private volatile bool _dirty;
    private volatile bool _updateInProgress;
    private readonly Lock _timerLock = new Lock();
    private readonly List<SubtitleLineViewModel> _allSubtitles;
    private readonly List<SubtitleLineViewModel> _originalSubtitles;
    private readonly List<SubtitleLineViewModel> _beautifiedSubtitles;
    private List<double> _shotChanges;
    private List<double> _timeCodes;

    internal List<double>? FrameTimesFor(string? videoFileName) =>
        _videoFileName == videoFileName && _timeCodes.Count > 1 ? _timeCodes : null;

    /// <summary>Shared "none" list - the beautifier only reads it, and the preview re-runs often.</summary>
    private static readonly List<double> NoTimeCodes = new List<double>();
    private double _frameRate = 25.0;
    private double TimingRate => SubtitleFormat.GetTimeCodeFrameRate(_frameRate);
    private double _videoDurationSeconds;
    private double _timelineOffsetMs;
    private string _videoFileName = string.Empty;
    private CancellationTokenSource? _extractCancellation;
    private volatile bool _disposed;

    private readonly IWindowService _windowService;

    /// <summary>Indices into _beautifiedSubtitles whose start or end differs from the original.</summary>
    private readonly List<int> _changedIndices = new();
    private int _currentChangeIndex = -1;

    [ObservableProperty] private Controls.AudioVisualizerControl.AudioVisualizer? _audioVisualizerOriginal;
    [ObservableProperty] private Controls.AudioVisualizerControl.AudioVisualizer? _audioVisualizerBeautified;

    [ObservableProperty] private string _statsLine = string.Empty;
    [ObservableProperty] private string _changePositionLabel = string.Empty;
    [ObservableProperty] private string _changeDetail = string.Empty;
    [ObservableProperty] private string _changeNotes = string.Empty;
    [ObservableProperty] private bool _hasChanges;
    [ObservableProperty] private bool _canGoPrevious;
    [ObservableProperty] private bool _canGoNext;

    [ObservableProperty] private bool _useExactTimeCodes;
    [ObservableProperty] private bool _canExtractTimeCodes;
    [ObservableProperty] private bool _isExtractingTimeCodes;
    [ObservableProperty] private double _extractProgressValue;
    [ObservableProperty] private string _timeCodesStatus = string.Empty;

    public BeautifyTimeCodesViewModel(IWindowService windowService)
    {
        _windowService = windowService;
        _allSubtitles = new List<SubtitleLineViewModel>();
        _originalSubtitles = new List<SubtitleLineViewModel>();
        _beautifiedSubtitles = new List<SubtitleLineViewModel>();
        _shotChanges = new List<double>();
        _timeCodes = new List<double>();

        _timerUpdatePreview = new System.Timers.Timer(500);
        _timerUpdatePreview.AutoReset = false;
        _timerUpdatePreview.Elapsed += TimerUpdatePreviewElapsed;
    }

    private void TimerUpdatePreviewElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        // Dispose() (wired from the window's Closing) may run on the UI thread while this handler
        // runs on a thread-pool thread; Start() on the disposed timer throws ObjectDisposedException
        // (no longer swallowed on modern .NET), so bail out and never restart once disposed. (#12739)
        if (_disposed)
        {
            return;
        }

        if (!_dirty || _updateInProgress)
        {
            if (!_disposed)
            {
                _timerUpdatePreview.Start();
            }

            return;
        }

        lock (_timerLock)
        {
            if (!_dirty || _updateInProgress)
            {
                if (!_disposed)
                {
                    _timerUpdatePreview.Start();
                }

                return;
            }

            _dirty = false;
            _updateInProgress = true;
        }

        UpdatePreview();
    }

    private void UpdatePreview()
    {
        if (AudioVisualizerBeautified == null || _allSubtitles.Count == 0)
        {
            _updateInProgress = false;
            if (!_disposed)
            {
                _timerUpdatePreview.Start();
            }
            return;
        }

        // Build a Subtitle from the current row values and run the full libse
        // beautifier — it reads the profile directly from Configuration.Settings.BeautifyTimeCodes.
        var subtitle = BuildSubtitleFromRows();

        var beautifier = new Core.Forms.TimeCodesBeautifier(subtitle, _frameRate, ActiveTimeCodes(), _shotChanges, _timelineOffsetMs);
        beautifier.Beautify();

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed && AudioVisualizerBeautified != null)
            {
                _beautifiedSubtitles.Clear();
                var subRipFormat = new SubRip();
                for (int i = 0; i < subtitle.Paragraphs.Count; i++)
                {
                    var p = subtitle.Paragraphs[i];
                    var vm = new SubtitleLineViewModel(p, subRipFormat) { Number = i + 1 };
                    _beautifiedSubtitles.Add(vm);
                }

                // Push the paragraphs into the visualizer's _displayableParagraphs via SetPosition.
                PushParagraphsToVisualizers();
                RecomputeChanges();
            }

            _updateInProgress = false;
            if (!_disposed)
            {
                _timerUpdatePreview.Start();
            }
        });
    }

    private void PushParagraphsToVisualizers()
    {
        if (AudioVisualizerOriginal != null)
        {
            AudioVisualizerOriginal.SetPosition(
                AudioVisualizerOriginal.StartPositionSeconds,
                _originalSubtitles,
                AudioVisualizerOriginal.CurrentVideoPositionSeconds,
                -1,
                new List<SubtitleLineViewModel>());
        }

        if (AudioVisualizerBeautified != null)
        {
            AudioVisualizerBeautified.SetPosition(
                AudioVisualizerBeautified.StartPositionSeconds,
                _beautifiedSubtitles,
                AudioVisualizerBeautified.CurrentVideoPositionSeconds,
                -1,
                new List<SubtitleLineViewModel>());
        }
    }

    /// <summary>Walk original vs beautified and rebuild the navigable list of differences.</summary>
    private void RecomputeChanges()
    {
        _changedIndices.Clear();

        var n = Math.Min(_originalSubtitles.Count, _beautifiedSubtitles.Count);
        for (var i = 0; i < n; i++)
        {
            var o = _originalSubtitles[i];
            var b = _beautifiedSubtitles[i];
            if (Math.Abs(o.StartTime.TotalMilliseconds - b.StartTime.TotalMilliseconds) > 0.5 ||
                Math.Abs(o.EndTime.TotalMilliseconds - b.EndTime.TotalMilliseconds) > 0.5)
            {
                _changedIndices.Add(i);
            }
        }

        HasChanges = _changedIndices.Count > 0;
        if (_currentChangeIndex < 0 || _currentChangeIndex >= _changedIndices.Count)
        {
            _currentChangeIndex = _changedIndices.Count > 0 ? 0 : -1;
        }

        UpdateStatsLine();
        UpdateChangeView();
    }

    private void UpdateStatsLine()
    {
        var lang = Se.Language.Tools.BeautifyTimeCodes;
        var fps = _frameRate.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        // With exact time codes the frame grid comes from the video, so showing only the nominal
        // frame rate would misrepresent what the cues are being snapped to.
        var frameSource = UseExactTimeCodes && _timeCodes.Count > 0
            ? $"{fps} ({lang.UseExactTimeCodes})"
            : fps;

        StatsLine = $"{lang.SubtitlesCount}: {_originalSubtitles.Count}   ·   " +
                    $"{lang.ChangedCount}: {_changedIndices.Count}   ·   " +
                    $"{Se.Language.General.FrameRate}: {frameSource}   ·   " +
                    $"{lang.ShotChangesCount}: {_shotChanges.Count}";
    }

    private void UpdateChangeView()
    {
        if (_currentChangeIndex < 0 || _changedIndices.Count == 0)
        {
            ChangePositionLabel = string.Empty;
            ChangeDetail = Se.Language.Tools.BeautifyTimeCodes.NoChanges;
            ChangeNotes = string.Empty;
            CanGoPrevious = false;
            CanGoNext = false;
            if (AudioVisualizerOriginal != null)
            {
                AudioVisualizerOriginal.AllSelectedParagraphs = new List<SubtitleLineViewModel>();
            }
            if (AudioVisualizerBeautified != null)
            {
                AudioVisualizerBeautified.AllSelectedParagraphs = new List<SubtitleLineViewModel>();
            }
            return;
        }

        CanGoPrevious = _currentChangeIndex > 0;
        CanGoNext = _currentChangeIndex < _changedIndices.Count - 1;
        ChangePositionLabel = string.Format(
            Se.Language.General.ChangeXOfY,
            _currentChangeIndex + 1, _changedIndices.Count);

        var idx = _changedIndices[_currentChangeIndex];
        var o = _originalSubtitles[idx];
        var b = _beautifiedSubtitles[idx];

        ChangeDetail = BuildChangeDetail(o, b);
        ChangeNotes = BuildChangeNotes(idx);

        // Center both visualizers on the *midpoint* of the (beautified) paragraph
        var midSeconds = (b.StartTime.TotalSeconds + b.EndTime.TotalSeconds) / 2.0;
        CenterVisualizerOn(AudioVisualizerOriginal, midSeconds);
        CenterVisualizerOn(AudioVisualizerBeautified, midSeconds);

        if (AudioVisualizerOriginal != null)
        {
            AudioVisualizerOriginal.SetPosition(
                AudioVisualizerOriginal.StartPositionSeconds,
                _originalSubtitles,
                AudioVisualizerOriginal.CurrentVideoPositionSeconds,
                idx,
                new List<SubtitleLineViewModel>());
            AudioVisualizerOriginal.InvalidateVisual();
        }

        if (AudioVisualizerBeautified != null)
        {
            AudioVisualizerBeautified.SetPosition(
                AudioVisualizerBeautified.StartPositionSeconds,
                _beautifiedSubtitles,
                AudioVisualizerBeautified.CurrentVideoPositionSeconds,
                idx,
                new List<SubtitleLineViewModel>());
            AudioVisualizerBeautified.InvalidateVisual();
        }
    }

    private string BuildChangeDetail(SubtitleLineViewModel original, SubtitleLineViewModel beautified)
    {
        var sb = new System.Text.StringBuilder();

        sb.Append('#').Append(beautified.Number).Append("   ");

        var startDeltaMs = beautified.StartTime.TotalMilliseconds - original.StartTime.TotalMilliseconds;
        if (Math.Abs(startDeltaMs) > 0.5)
        {
            sb.Append(Se.Language.General.StartTime).Append(": ")
              .Append(FormatTime(original.StartTime))
              .Append(" → ")
              .Append(FormatTime(beautified.StartTime))
              .Append("  ")
              .Append(FormatDelta(startDeltaMs));
        }

        var endDeltaMs = beautified.EndTime.TotalMilliseconds - original.EndTime.TotalMilliseconds;
        if (Math.Abs(endDeltaMs) > 0.5)
        {
            if (sb.Length > 6)
            {
                sb.Append("    ");
            }
            sb.Append(Se.Language.General.EndTime).Append(": ")
              .Append(FormatTime(original.EndTime))
              .Append(" → ")
              .Append(FormatTime(beautified.EndTime))
              .Append("  ")
              .Append(FormatDelta(endDeltaMs));
        }

        return sb.ToString();
    }

    private string BuildChangeNotes(int idx)
    {
        var lang = Se.Language.Tools.BeautifyTimeCodes;
        var original = _originalSubtitles[idx];
        var beautified = _beautifiedSubtitles[idx];
        var prevO = _originalSubtitles.ElementAtOrDefault(idx - 1);
        var prevB = _beautifiedSubtitles.ElementAtOrDefault(idx - 1);
        var nextO = _originalSubtitles.ElementAtOrDefault(idx + 1);
        var nextB = _beautifiedSubtitles.ElementAtOrDefault(idx + 1);

        var parts = new System.Collections.Generic.List<string>();

        var startChanged = Math.Abs(beautified.StartTime.TotalMilliseconds - original.StartTime.TotalMilliseconds) > 0.5;
        if (startChanged)
        {
            var reason = DetectStartReason(original, beautified, prevO, prevB) ?? lang.NoReasonNote;
            parts.Add(Se.Language.General.StartTime + ": " + reason);
        }

        var endChanged = Math.Abs(beautified.EndTime.TotalMilliseconds - original.EndTime.TotalMilliseconds) > 0.5;
        if (endChanged)
        {
            var reason = DetectEndReason(original, beautified, nextO, nextB) ?? lang.NoReasonNote;
            parts.Add(Se.Language.General.EndTime + ": " + reason);
        }

        // Duration reason — applies regardless of which side moved
        var durationReason = DetectDurationReason(original, beautified);
        if (durationReason != null)
        {
            parts.Add(Se.Language.General.Duration + ": " + durationReason);
        }

        return string.Join("    ·    ", parts);
    }

    internal string? DetectStartReason(
        SubtitleLineViewModel original,
        SubtitleLineViewModel beautified,
        SubtitleLineViewModel? originalPrev,
        SubtitleLineViewModel? beautifiedPrev) =>
        DetectCueReason(original.StartTime, beautified.StartTime, originalPrev?.EndTime, beautifiedPrev?.EndTime, isOutCue: false);

    internal string? DetectEndReason(
        SubtitleLineViewModel original,
        SubtitleLineViewModel beautified,
        SubtitleLineViewModel? originalNext,
        SubtitleLineViewModel? beautifiedNext) =>
        DetectCueReason(original.EndTime, beautified.EndTime, originalNext?.StartTime, beautifiedNext?.StartTime, isOutCue: true);

    private string? DetectCueReason(TimeSpan original, TimeSpan result, TimeSpan? neighbor, TimeSpan? newNeighbor, bool isOutCue)
    {
        if (_frameRate <= 0)
        {
            return null;
        }

        var before = FrameOf(original.TotalMilliseconds);
        var after = FrameOf(result.TotalMilliseconds);
        var lang = Se.Language.Tools.BeautifyTimeCodes;
        // A gap fix can move the other cue while this one only rounds to its own frame.
        if (before == after)
        {
            return IsAligned(result) && !IsAligned(original) ? lang.SnappedToFrame : null;
        }

        var profile = Configuration.Settings.BeautifyTimeCodes.Profile;
        var direction = isOutCue ? 1 : -1;
        int? oldGap = neighbor.HasValue ? direction * (FrameOf(neighbor.Value.TotalMilliseconds) - before) : null;
        int? newGap = newNeighbor.HasValue ? direction * (FrameOf(newNeighbor.Value.TotalMilliseconds) - after) : null;
        foreach (var shot in _shotChanges)
        {
            var shotFrame = FrameOf(shot * TimeCode.BaseUnit);
            if (IsShotChangeSnap(before - shotFrame, after - shotFrame, oldGap, newGap, isOutCue))
            {
                return lang.SnappedToShotChange;
            }
        }

        return oldGap < profile.Gap && newGap == profile.Gap ? lang.MinGapEnforced : null;
    }

    // Positions are signed frame offsets from the shot. A connected pair can be moved
    // by either cue, with the other cue placed exactly one profile gap farther out.
    private static bool IsShotChangeSnap(int before, int after, int? oldGap, int? newGap, bool isOutCue)
    {
        var p = Configuration.Settings.BeautifyTimeCodes.Profile;
        if (oldGap.HasValue && newGap.HasValue)
        {
            var oldEnd = isOutCue ? before : before - oldGap.Value;
            var oldStart = isOutCue ? before + oldGap.Value : before;
            var end = isOutCue ? after : after - newGap.Value;
            var start = isOutCue ? after + newGap.Value : after;

            if ((end == -p.ConnectedSubtitlesInCueClosestLeftGap && start == p.ConnectedSubtitlesInCueClosestRightGap) ||
                (end == -p.ConnectedSubtitlesOutCueClosestLeftGap && start == p.ConnectedSubtitlesOutCueClosestRightGap))
            {
                return true;
            }

            bool InLeftZone(int frame) => frame > -p.ConnectedSubtitlesLeftGreenZone && frame < -p.ConnectedSubtitlesLeftRedZone;
            bool InRightZone(int frame) => frame > p.ConnectedSubtitlesRightRedZone && frame < p.ConnectedSubtitlesRightGreenZone;
            if (newGap == p.Gap &&
                ((start == -p.ConnectedSubtitlesLeftGreenZone && (InLeftZone(oldStart) || InLeftZone(oldEnd))) ||
                 (end == p.ConnectedSubtitlesRightGreenZone && (InRightZone(oldEnd) || InRightZone(oldStart)))))
            {
                return true;
            }
        }

        var leftRed = isOutCue ? p.OutCuesLeftRedZone : p.InCuesLeftRedZone;
        var rightRed = isOutCue ? p.OutCuesRightRedZone : p.InCuesRightRedZone;
        var leftGreen = isOutCue ? p.OutCuesLeftGreenZone : p.InCuesLeftGreenZone;
        var rightGreen = isOutCue ? p.OutCuesRightGreenZone : p.InCuesRightGreenZone;
        return (after == (isOutCue ? -p.OutCuesGap : p.InCuesGap) && before >= -leftRed && before <= rightRed) ||
               (after == -leftGreen && before > -leftGreen && before < -leftRed) ||
               (after == rightGreen && before > rightRed && before < rightGreen);
    }

    /// <summary>Nearest frame, on the same grid the beautifier uses (exact time codes when active).</summary>
    private int FrameOf(double milliseconds)
    {
        var codes = ActiveTimeCodes();
        var videoMs = milliseconds - _timelineOffsetMs;
        if (codes.Count == 0)
        {
            return Math.Max(0, SubtitleFormat.MillisecondsToFrames(videoMs, _frameRate));
        }

        // Match TimeCodesBeautifier's millisecond distances and tie-breaking. Comparing
        // in seconds instead can round an exact midpoint toward the earlier frame.
        var index = codes.BinarySearch(videoMs / TimeCode.BaseUnit);
        if (index >= 0)
        {
            return index;
        }

        var next = ~index;
        if (next == 0 || next == codes.Count)
        {
            return next == 0 ? 0 : next - 1;
        }

        var previousMs = codes[next - 1] * TimeCode.BaseUnit + _timelineOffsetMs;
        var nextMs = codes[next] * TimeCode.BaseUnit + _timelineOffsetMs;
        return milliseconds - previousMs < nextMs - milliseconds ? next - 1 : next;
    }

    private bool IsAligned(TimeSpan time)
    {
        var codes = ActiveTimeCodes();
        if (codes.Count == 0)
        {
            return FrameGridSnap.IsOnFrame(time.TotalMilliseconds, _frameRate, _timelineOffsetMs);
        }

        var seconds = time.TotalSeconds - _timelineOffsetMs / TimeCode.BaseUnit;
        return Math.Abs(codes[codes.ClosestIndexTo(seconds)] - seconds) <= 0.000500001;
    }

    private string? DetectDurationReason(SubtitleLineViewModel original, SubtitleLineViewModel beautified)
    {
        var newDuration = beautified.EndTime.TotalMilliseconds - beautified.StartTime.TotalMilliseconds;
        var oldDuration = original.EndTime.TotalMilliseconds - original.StartTime.TotalMilliseconds;
        if (Math.Abs(newDuration - oldDuration) < 1.0)
        {
            return null; // duration didn't change meaningfully
        }

        var minMs = Configuration.Settings.General.SubtitleMinimumDisplayMilliseconds;
        var maxMs = Configuration.Settings.General.SubtitleMaximumDisplayMilliseconds;
        var tol = _frameRate > 0 ? 1000.0 / TimingRate * 0.5 : 5.0; // half-frame tolerance

        if (oldDuration < minMs && Math.Abs(newDuration - minMs) <= tol)
        {
            return Se.Language.Tools.BeautifyTimeCodes.MinDurationEnforced;
        }
        if (oldDuration > maxMs && Math.Abs(newDuration - maxMs) <= tol)
        {
            return Se.Language.Tools.BeautifyTimeCodes.MaxDurationEnforced;
        }

        return null;
    }

    private string FormatTime(TimeSpan t) =>
        $"{(int)t.TotalHours:D2}:{t.Minutes:D2}:{t.Seconds:D2},{t.Milliseconds:D3}";

    private string FormatDelta(double ms)
    {
        var sign = ms >= 0 ? "+" : "−"; // U+2212 minus for nicer look
        var absMs = Math.Abs(ms);
        if (_frameRate > 0)
        {
            var frames = absMs * TimingRate / 1000.0;
            return $"({sign}{absMs:0} ms / {sign}{frames:0.#} f)";
        }
        return $"({sign}{absMs:0} ms)";
    }

    private void CenterVisualizerOn(Controls.AudioVisualizerControl.AudioVisualizer? av, double seconds)
    {
        if (av == null)
        {
            return;
        }

        var peaks = av.WavePeaks;
        if (peaks == null || av.Bounds.Width <= 0 || av.ZoomFactor <= 0)
        {
            return;
        }

        var visibleSeconds = av.Bounds.Width / (av.ZoomFactor * peaks.SampleRate);
        av.StartPositionSeconds = Math.Max(0, seconds - visibleSeconds / 2.0);
    }

    /// <param name="audioVisualizer">The main window's waveform, or null when its layout shows none -
    /// then the cached peaks and shot changes of the video are used.</param>
    public void Initialize(List<SubtitleLineViewModel> subtitles, Controls.AudioVisualizerControl.AudioVisualizer? audioVisualizer, string videoFileName, int audioTrackNumber = -1)
    {
        _allSubtitles.Clear();
        // Preview rows and their original neighbors must share the beautifier's stable start order.
        _allSubtitles.AddRange(subtitles.OrderBy(p => p.StartTime).Select(p => new SubtitleLineViewModel(p)));

        _originalSubtitles.Clear();
        _originalSubtitles.AddRange(_allSubtitles.Select(p => new SubtitleLineViewModel(p)));

        _shotChanges = audioVisualizer != null
            ? audioVisualizer.ShotChanges ?? new List<double>()
            : ShotChangesHelper.FromDisk(videoFileName, audioTrackNumber);
        // The main waveform may hold only the silent "empty waveform" placeholder.
        var wavePeaks = audioVisualizer?.WavePeaks is { IsPlaceholder: false } mainPeaks
            ? mainPeaks
            : WavePeakData2.TryFromCache(videoFileName, audioTrackNumber) ?? audioVisualizer?.WavePeaks;

        // Without a readable video, use the project frame rate (the toolbar's) - the rate the
        // rest of the app snaps to - not a fixed 25 fps, which put 23.976 content on the wrong grid.
        _frameRate = Se.Settings.General.CurrentFrameRate > 0 ? Se.Settings.General.CurrentFrameRate : 25.0;
        _videoDurationSeconds = 0;
        _timelineOffsetMs = 0;
        _videoFileName = string.Empty;
        if (!string.IsNullOrEmpty(videoFileName) && System.IO.File.Exists(videoFileName))
        {
            _videoFileName = videoFileName;

            // Shot changes and the player count from the file's start time; the frame grid must too.
            _timelineOffsetMs = Logic.Media.WaveFileExtractor.GetTimelineOffsetMilliseconds(videoFileName);
            try
            {
                var mediaInfo = Logic.Media.FfmpegMediaInfo2.Parse(videoFileName);
                if (mediaInfo.FramesRate > 0)
                {
                    _frameRate = (double)mediaInfo.FramesRate;
                }

                _videoDurationSeconds = mediaInfo.Duration?.TotalSeconds ?? 0;
            }
            catch
            {
                // keep the project frame rate
            }
        }

        // Extracting time codes means decoding the whole video, so a previous run is reused.
        _timeCodes = TimeCodesHelper.LoadUsable(_videoFileName, _videoDurationSeconds);
        UseExactTimeCodes = Se.Settings.BeautifyTimeCodes.ExtractExactTimeCodes && _timeCodes.Count > 0;
        UpdateTimeCodesStatus();
        UpdateStatsLine();

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (AudioVisualizerOriginal == null || AudioVisualizerBeautified == null)
            {
                return;
            }

            foreach (var av in new[] { AudioVisualizerOriginal, AudioVisualizerBeautified })
            {
                av.WavePeaks = wavePeaks;
                av.ShotChanges = new List<double>(_shotChanges);
                if (audioVisualizer != null)
                {
                    av.StartPositionSeconds = audioVisualizer.StartPositionSeconds;
                    av.ZoomFactor = audioVisualizer.ZoomFactor;
                    av.VerticalZoomFactor = audioVisualizer.VerticalZoomFactor;
                }

                av.UpdateTheme();
            }

            // Push original paragraphs immediately so the user sees them while the
            // first beautify pass runs in the background.
            AudioVisualizerOriginal.SetPosition(
                AudioVisualizerOriginal.StartPositionSeconds,
                _originalSubtitles,
                AudioVisualizerOriginal.CurrentVideoPositionSeconds,
                -1,
                new List<SubtitleLineViewModel>());

            _dirty = true;
            AudioVisualizerOriginal.InvalidateVisual();
            AudioVisualizerBeautified.InvalidateVisual();

            if (!_disposed)
            {
                _timerUpdatePreview.Start();
                StartPositionTimer();
            }
        });
    }

    private void StartPositionTimer()
    {
        _positionTimer = new UiTickPump(TimeSpan.FromMilliseconds(100));
        _positionTimer.Tick += (s, e) =>
        {
            if (AudioVisualizerOriginal != null && AudioVisualizerBeautified != null)
            {
                AudioVisualizerBeautified.CurrentVideoPositionSeconds = AudioVisualizerOriginal.CurrentVideoPositionSeconds;
                AudioVisualizerOriginal.InvalidateVisual();
                AudioVisualizerBeautified.InvalidateVisual();
            }
        };
        _positionTimer.Start();
    }

    private void StopPositionTimer()
    {
        if (_positionTimer != null)
        {
            _positionTimer.Stop();
            _positionTimer = null;
        }
    }

    [RelayCommand]
    private async Task EditProfile()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<BeautifyTimeCodesProfileWindow, BeautifyTimeCodesProfileViewModel>(Window, vm =>
        {
            vm.Initialize();
        });

        if (result.OkPressed)
        {
            _dirty = true; // re-run beautify with the new profile
        }
    }

    /// <summary>
    /// The time codes the beautifier should use. Empty unless the user asked for exact time codes
    /// and a usable set is loaded - the beautifier then falls back to n/fps arithmetic.
    /// </summary>
    private List<double> ActiveTimeCodes()
    {
        return UseExactTimeCodes ? _timeCodes : NoTimeCodes;
    }

    partial void OnUseExactTimeCodesChanged(bool value)
    {
        Se.Settings.BeautifyTimeCodes.ExtractExactTimeCodes = value;
        // Mirror into libse too: the profile dialog does
        // Se.Settings.BeautifyTimeCodes.CopyFrom(Configuration.Settings.BeautifyTimeCodes),
        // so leaving the libse copy stale let opening that dialog revert this tick.
        Configuration.Settings.BeautifyTimeCodes.ExtractExactTimeCodes = value;
        UpdateTimeCodesStatus();
        _dirty = true; // re-run beautify against the other frame grid
    }

    private void UpdateTimeCodesStatus()
    {
        var lang = Se.Language.Tools.BeautifyTimeCodes;

        if (IsExtractingTimeCodes)
        {
            TimeCodesStatus = lang.ExtractingTimeCodes;
        }
        else
        {
            TimeCodesStatus = _timeCodes.Count > 0
                ? string.Format(lang.XTimeCodesLoaded, _timeCodes.Count)
                : lang.NoTimeCodesLoaded;
        }

        CanExtractTimeCodes = !IsExtractingTimeCodes &&
                              !string.IsNullOrEmpty(_videoFileName);

        UpdateStatsLine();
    }

    [RelayCommand]
    private async Task ExtractTimeCodes()
    {
        if (IsExtractingTimeCodes || string.IsNullOrEmpty(_videoFileName))
        {
            return;
        }

        IsExtractingTimeCodes = true;
        ExtractProgressValue = 0;
        UpdateTimeCodesStatus();

        using var cancellationSource = new CancellationTokenSource();
        _extractCancellation = cancellationSource;

        var progress = new Progress<int>(percent =>
        {
            if (!_disposed)
            {
                ExtractProgressValue = percent;
            }
        });

        var extracted = new List<double>();
        try
        {
            extracted = await TimeCodesGenerator.ExtractAsync(_videoFileName, _videoDurationSeconds, progress, cancellationSource.Token);
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Extracting video time codes failed");
        }

        // Read the flag while the source is still alive, then unpublish it so Dispose() cannot
        // reach the instance this method is about to dispose.
        var cancelled = cancellationSource.IsCancellationRequested;
        _extractCancellation = null;
        IsExtractingTimeCodes = false;

        // A completed run decoded the whole video, so its last frame time is the real duration -
        // this keeps completed extractions usable when ffmpeg reported no duration up front
        // (IsUsableFor rejects any list it cannot check against a known length).
        if (!cancelled && _videoDurationSeconds <= 0 && extracted.Count > 0)
        {
            _videoDurationSeconds = extracted[extracted.Count - 1];
        }

        // A short list is worse than none: the beautifier maps frame number to list index, so cues
        // past the end of a partial extraction would snap to the wrong frames rather than fall
        // back to n/fps. Cancelling mid-way lands here too.
        if (!cancelled && TimeCodesHelper.IsUsableFor(extracted, _videoDurationSeconds))
        {
            _timeCodes = extracted;
            try
            {
                TimeCodesHelper.Save(_videoFileName, extracted);
            }
            catch (Exception exception)
            {
                Se.LogError(exception, "Saving video time codes failed");
            }

            UseExactTimeCodes = true;
            _dirty = true; // OnUseExactTimeCodesChanged does not fire if the box was already ticked
        }
        else if (!cancelled)
        {
            TimeCodesStatus = Se.Language.Tools.BeautifyTimeCodes.TimeCodesExtractFailed;
            CanExtractTimeCodes = !string.IsNullOrEmpty(_videoFileName);
            return;
        }

        UpdateTimeCodesStatus();
    }

    [RelayCommand]
    private void PreviousChange()
    {
        if (_currentChangeIndex > 0)
        {
            _currentChangeIndex--;
            UpdateChangeView();
        }
    }

    [RelayCommand]
    private void NextChange()
    {
        if (_currentChangeIndex < _changedIndices.Count - 1)
        {
            _currentChangeIndex++;
            UpdateChangeView();
        }
    }

    private void FirstChange()
    {
        if (_changedIndices.Count > 0 && _currentChangeIndex != 0)
        {
            _currentChangeIndex = 0;
            UpdateChangeView();
        }
    }

    private void LastChange()
    {
        var last = _changedIndices.Count - 1;
        if (last >= 0 && _currentChangeIndex != last)
        {
            _currentChangeIndex = last;
            UpdateChangeView();
        }
    }

    [RelayCommand]
    private void Ok()
    {
        StopPositionTimer();
        _timerUpdatePreview.StopAndDispose(TimerUpdatePreviewElapsed);

        CommitBeautifiedTimes(_allSubtitles, _frameRate, _shotChanges, ActiveTimeCodes(), _timelineOffsetMs);

        OkPressed = true;
        Window?.Close();
    }

    /// <summary>
    /// Runs the final beautify and writes the new times back onto the existing rows (sorted by
    /// start time, as the beautifier expects). The rows keep all their view-model-only state -
    /// the previous rebuild from Paragraphs silently dropped OriginalText, Id and the ASSA style.
    /// </summary>
    internal static void CommitBeautifiedTimes(List<SubtitleLineViewModel> rows, double frameRate, List<double> shotChanges, List<double>? timeCodes = null, double timelineOffsetMs = 0)
    {
        var ordered = rows.OrderBy(p => p.StartTime.TotalMilliseconds).ToList();
        var subtitle = new Subtitle();
        foreach (var vm in ordered)
        {
            subtitle.Paragraphs.Add(vm.ToParagraph());
        }

        var beautifier = new Core.Forms.TimeCodesBeautifier(subtitle, frameRate, timeCodes ?? new List<double>(), shotChanges, timelineOffsetMs);
        beautifier.Beautify();

        // Beautify adjusts cue boundaries only, so the paragraphs still line up with the rows.
        for (var i = 0; i < ordered.Count && i < subtitle.Paragraphs.Count; i++)
        {
            ordered[i].StartTime = TimeSpan.FromMilliseconds(subtitle.Paragraphs[i].StartTime.TotalMilliseconds);
            ordered[i].EndTime = TimeSpan.FromMilliseconds(subtitle.Paragraphs[i].EndTime.TotalMilliseconds);
            ordered[i].UpdateDuration();
        }

        rows.Clear();
        rows.AddRange(ordered);
    }

    [RelayCommand]
    private void Cancel()
    {
        StopPositionTimer();
        _timerUpdatePreview.StopAndDispose(TimerUpdatePreviewElapsed);
        Window?.Close();
    }

    public List<SubtitleLineViewModel> GetBeautifiedSubtitles()
    {
        return new List<SubtitleLineViewModel>(_allSubtitles);
    }

    private Subtitle BuildSubtitleFromRows()
    {
        var subtitle = new Subtitle();
        foreach (var p in _allSubtitles.Select(p => p.ToParagraph()))
        {
            subtitle.Paragraphs.Add(p);
        }

        return subtitle;
    }

    internal void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/beautify-time-codes");
        }
        else if (e.KeyModifiers == KeyModifiers.None)
        {
            // Keyboard navigation between changes - the window has no text input, so the plain
            // arrow/paging keys are free. Mirrors the ▲/▼ buttons in the change navigator.
            switch (e.Key)
            {
                case Key.Up:
                case Key.Left:
                case Key.PageUp:
                    e.Handled = true;
                    PreviousChange();
                    break;
                case Key.Down:
                case Key.Right:
                case Key.PageDown:
                    e.Handled = true;
                    NextChange();
                    break;
                case Key.Home:
                    e.Handled = true;
                    FirstChange();
                    break;
                case Key.End:
                    e.Handled = true;
                    LastChange();
                    break;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopPositionTimer();
        _timerUpdatePreview.StopAndDispose(TimerUpdatePreviewElapsed);

        // Closing the window must not leave an ffmpeg decode of the whole video running. The
        // extract command owns and disposes the source, so only signal it here.
        try
        {
            _extractCancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // the extraction finished between the null check and Cancel()
        }
    }
}
