using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace Nikse.SubtitleEdit.Controls.AudioVisualizerControl;

/// <summary>How <see cref="TimelineTracks"/> splits the subtitles over rows.</summary>
public enum TimelineTrackGrouping
{
    None,
    Layer,
    Actor,
    Style,
}

/// <summary>
/// The optional video filmstrip and subtitle rows above the waveform can be shown independently.
/// Subtitles can be split over several rows (by layer, actor or style),
/// and a loaded original subtitle gets a row of its own.
/// <para>
/// The control has no time axis of its own - zoom, scroll position, play-head, paragraphs and
/// colors all come from the <see cref="AudioVisualizer"/> below it, so the rows always line up.
/// The rows handle lane targeting and inline text editing. Timing gestures are forwarded to
/// the waveform, which shares their x coordinates, snapping, minimum gap and undo behavior.
/// </para>
/// </summary>
public class TimelineTracks : Control, IDisposable
{
    public static double VideoRowHeight => Se.Settings.Waveform.TimelineThumbnailHeight;
    public const double RowGap = 2;

    public const int MinFontSize = 8;
    public const int MaxFontSize = 40;
    public const int DefaultFontSize = 12;

    /// <summary>Font size of the bar text from the settings (#17184); the rows grow with it.</summary>
    internal static double FontSize
    {
        get
        {
            var size = Se.Settings.Waveform.TimelineTrackFontSize;
            return size <= 0 ? DefaultFontSize : Math.Clamp(size, MinFontSize, MaxFontSize);
        }
    }

    // 30 and 24 at the default 12: room for a line of text plus the bar's inset and padding.
    public static double SubtitleRowHeight => Math.Ceiling(FontSize * 1.25) + 15;
    public static double CompactSubtitleRowHeight => Math.Ceiling(FontSize * 1.25) + 9;

    /// <summary>Height with a single subtitle row, which is what a new layout starts with.</summary>
    public static double TotalHeight => VideoRowHeight + RowGap + SubtitleRowHeight + RowGap;

    // More groups than this share the last row: a timeline taller than the waveform it sits on
    // has stopped being a timeline.
    internal const int MaxGroupTracks = 6;

    // 16:9 at the row height - how much room a frame needs before the next one may start.
    private static double ThumbnailSlotWidth => Math.Round(VideoRowHeight * 16 / 9);

    // Distances between filmstrip frames in seconds. Fixed steps (rather than "one frame per
    // slot width") keep every frame at a time that survives scrolling and small zoom changes,
    // so the cache keeps hitting.
    private static readonly double[] FilmstripSteps =
    {
        0.1, 0.2, 0.25, 0.5, 1, 2, 3, 4, 5, 6, 8, 10, 12, 15, 20, 30, 45, 60, 90, 120, 180, 240, 300, 450, 600, 900, 1200, 1800, 3600,
    };

    private sealed record Track(string Key, string Label, bool IsOriginal, bool IsOverflow = false);

    private readonly TimelineThumbnailCache _thumbnails = new();
    private readonly List<SubtitleLineViewModel> _paragraphs = new();
    private readonly HashSet<SubtitleLineViewModel> _selectedRenderSet = new();
    private readonly HashSet<Guid> _selectedIds = new();
    private readonly Dictionary<SubtitleLineViewModel, (string Source, FormattedText Text)> _textCache = new();
    private readonly Dictionary<SubtitleLineViewModel, (string Source, FormattedText Text)> _originalTextCache = new();
    private readonly Dictionary<string, FormattedText> _labelCache = new();
    private (string Label, FormattedText Text)? _newSelectionDurationCache;
    private readonly Typeface _typeface = new(UiUtil.GetDefaultFontName());

    private List<Track> _tracks = new() { new Track(string.Empty, string.Empty, false) };
    private readonly Dictionary<string, int> _trackIndexByKey = new(StringComparer.OrdinalIgnoreCase);
    internal Func<long>? GetTrackRevision { get; set; }
    private (long Revision, TimelineTrackGrouping Grouping, bool Original, bool Normalize, IReadOnlyList<string>? Styles)? _lastLayout;
    private string? _activeKey;
    private readonly Dictionary<string, SubtitleLineViewModel> _examples = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, (Func<SubtitleLineViewModel, bool> Filter, Action<SubtitleLineViewModel> Prepare)> _targets = new();
    internal Action<SubtitleLineViewModel, Rect>? EditText { get; set; }
    internal Func<bool>? IsEditingOriginal { get; set; }
    internal Action<TimelineTrackGrouping, string>? KeepEmptyLane { get; set; }
    private Point _lanePress;
    private SubtitleLineViewModel? _laneDrag;
    private int _dropLane = -1;
    private double _dragOffsetY;
    private static readonly Cursor LaneMoveCursor = new(StandardCursorType.SizeNorthSouth);
    private static readonly Cursor InvalidDropCursor = new(StandardCursorType.No);
    private static readonly IBrush DragShadow = new SolidColorBrush(Colors.Black, 0.30);
    private IBrush _targetTint = Brushes.Transparent;
    private IPen _dragBorder = new Pen(Brushes.White, 2);
    internal string? ActiveKey => _activeKey;
    private string _defaultStyleKey = "Default";
    private readonly DispatcherTimer _trackTimer;
    private TimelineTrackGrouping _grouping;
    private bool _showVideoRow = true;

    private AudioVisualizer? _source;
    private bool _hooked;
    private long _lastPropertyInvalidateTicks;
    private int _invalidatePosted; // also written from the thumbnail worker thread

    private IBrush _backgroundBrush = Brushes.Black;
    private IBrush _rowBrush = Brushes.Black;
    private IBrush _tileBrush = Brushes.Black;
    private IBrush _labelBrush = Brushes.Black;
    private IBrush _paragraphBrush = Brushes.Gray;
    private IBrush _paragraphSelectedBrush = Brushes.Gray;
    private IPen _paragraphPen = new Pen(Brushes.Gray, 1);
    private IPen _paragraphSelectedPen = new Pen(Brushes.White, 1);
    private IPen _newSelectionPen = new Pen(Brushes.White, 1, dashStyle: DashStyle.Dash);
    private IPen _shotChangePen = new Pen(Brushes.AntiqueWhite, 1);
    private IBrush _textBrush = Brushes.White;
    private (Color, Color, Color, Color, string, Color?) _colorKey;

    /// <summary>The video the filmstrip shows; null or empty for none.</summary>
    public Func<string?>? GetVideoFileName { get; set; }

    /// <summary>All subtitles, not only the visible ones: the rows must not change with scrolling.</summary>
    public Func<IReadOnlyList<SubtitleLineViewModel>>? GetAllParagraphs { get; set; }

    /// <summary>
    /// Style names defined in the subtitle header (ASSA/SSA). When grouping by style and the file
    /// defines at most <see cref="MaxGroupTracks"/> styles, unused header styles are included as
    /// empty rows so the user can draw directly onto them; files with many styles keep used rows
    /// first and leave unused ones out unless pinned.
    /// </summary>
    public Func<IReadOnlyList<string>>? GetDefinedStyleNames { get; set; }

    /// <summary>
    /// Session-pinned empty track keys for a grouping (created via "Add track..."), so newly
    /// added rows stay visible until used or the file is reset.
    /// </summary>
    public Func<TimelineTrackGrouping, IReadOnlyList<string>>? GetPinnedTrackKeys { get; set; }

    /// <summary>
    /// True when empty <see cref="SubtitleLineViewModel.Style"/> should normalize to the default
    /// style (ASSA/SSA), matching the style picker and avoiding separate "-" and "Default" rows.
    /// </summary>
    public Func<bool>? GetNormalizeEmptyStyleToDefault { get; set; }

    /// <summary>Whether an original subtitle is loaded, which adds the original row.</summary>
    public Func<bool>? GetHasOriginal { get; set; }

    /// <summary>
    /// Whether the original row may be dragged: an editable original is open and its time codes
    /// are not locked to the translation's. The waveform only drags the translation, so this
    /// control drags the original row itself.
    /// </summary>
    public Func<bool>? GetCanEditOriginalTimeCodes { get; set; }

    /// <summary>Whether a row stands for a line of the original, which gives it a block in the original row.</summary>
    public Func<SubtitleLineViewModel, bool>? HasOriginalLine { get; set; }

    /// <summary>
    /// The read-only original's own time codes by line id, or null when the original is editable.
    /// A read-only original never moves, but the rows' original time codes follow the translation
    /// while it is retimed.
    /// </summary>
    public Func<IReadOnlyDictionary<Guid, (TimeSpan Start, TimeSpan End)>?>? GetReadOnlyOriginalTimeCodes { get; set; }

    /// <summary>Writes new time codes to the original line a row stands for.</summary>
    public Action<SubtitleLineViewModel, TimeSpan, TimeSpan>? SetOriginalTimeCodes { get; set; }

    /// <summary>Selects a row in the grid, for a block this control drags itself.</summary>
    public Action<SubtitleLineViewModel>? SelectParagraph { get; set; }

    /// <summary>Label of the original row.</summary>
    public string OriginalLabel { get; set; } = string.Empty;

    /// <summary>Label of the text row when it has the original row for company.</summary>
    public string TextLabel { get; set; } = string.Empty;

    /// <summary>Prefix of the row labels when grouping by layer ("Layer" gives "Layer 0").</summary>
    public string LayerLabel { get; set; } = string.Empty;

    /// <summary>Label of the row for subtitles without an actor or style.</summary>
    public string NoneLabel { get; set; } = "-";

    /// <summary>
    /// Raised when the waveform appears or disappears, or the user regroups rows through
    /// <see cref="Grouping"/> or switches the video row through <see cref="ShowVideoRow"/> - so
    /// the layout can give the timeline that much more (or less) room. Rows that come and go
    /// with the data (a new actor, an original being loaded) do not raise it: a splitter the
    /// user has placed is not moved behind their back.
    /// </summary>
    public event Action<double>? LayoutHeightChanged;

    internal double VisibleHeight => IsVisible ? Height : 0;

    private readonly bool _showSubtitleRows;

    public TimelineTracks(bool showSubtitleRows = true)
    {
        _showSubtitleRows = showSubtitleRows;
        if (!showSubtitleRows)
        {
            _tracks.Clear();
        }

        Height = GetTotalHeight(_tracks.Count);
        ClipToBounds = true;
        FlowDirection = FlowDirection.LeftToRight;
        _thumbnails.ThumbnailReady += PostInvalidate;

        // Coalesce bulk changes outside Render, where changing the control height is safe.
        // An unchanged document only needs a revision and header check.
        _trackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _trackTimer.Tick += (_, _) =>
        {
            UpdateTracks();

            // Nothing may be drawn right after playback stops, and the frames queued while it
            // played should still come.
            UpdateThumbnailsPaused();
        };

        PointerEntered += (_, e) => Forward(e, e.GetPosition(this));
        PointerMoved += OnPointerMoved;
        PointerPressed += OnPointerPressed;
        PointerReleased += OnPointerReleased;
        PointerCaptureLost += OnPointerCaptureLost;
        PointerWheelChanged += (_, e) => Forward(e, null);
        PointerExited += OnPointerExited;
        Tapped += (_, e) =>
        {
            if (!_ownPress)
            {
                Forward(e, e.GetPosition(this));
            }
        };
        DoubleTapped += (_, e) =>
        {
            if (!_ownPress && TryEdit(e.GetPosition(this)))
            {
                e.Handled = true;
                return;
            }
            if (!_ownPress)
            {
                Forward(e, e.GetPosition(this));
            }
        };
    }

    /// <summary>The waveform whose time axis, paragraphs and colors this control follows.</summary>
    public AudioVisualizer? Source
    {
        get => _source;
        set
        {
            if (ReferenceEquals(_source, value))
            {
                return;
            }

            Unhook();
            _source = value;
            if (this.IsAttachedToVisualTree())
            {
                Hook();
            }

            InvalidateVisual();
        }
    }

    /// <summary>How the subtitles are split over rows.</summary>
    public TimelineTrackGrouping Grouping
    {
        get => _grouping;
        set
        {
            if (_grouping == value)
            {
                return;
            }

            ClearLaneDrag();
            _activeKey = null;
            _targets.Clear();
            _grouping = value;
            var before = Height;
            UpdateTracks();
            RestoreWaveformTarget();
            if (IsVisible && Math.Abs(Height - before) > 0.5)
            {
                LayoutHeightChanged?.Invoke(Height - before);
            }
        }
    }

    /// <summary>
    /// Whether the filmstrip row is there at all. Without it no frames are extracted, which
    /// matters on a slow disk or a network share, and the subtitle rows move up into its place.
    /// </summary>
    public bool ShowVideoRow
    {
        get => _showVideoRow;
        set
        {
            if (_showVideoRow == value)
            {
                return;
            }

            _showVideoRow = value;
            var before = Height;
            Height = GetTotalHeight(_tracks.Count, _showVideoRow);
            InvalidateVisual();
            if (IsVisible && Math.Abs(Height - before) > 0.5)
            {
                LayoutHeightChanged?.Invoke(Height - before);
            }
        }
    }

    /// <summary>
    /// Refreshes the track rows after an explicit user action (such as adding a track) and asks
    /// the containing layout row to grow or shrink by the height delta so the waveform keeps its
    /// size.
    /// </summary>
    internal void RefreshAndActivate(string? key)
    {
        var before = Height;
        UpdateTracks();
        Activate(key?.Trim());
        if (IsVisible && Math.Abs(Height - before) > 0.5)
        {
            LayoutHeightChanged?.Invoke(Height - before);
        }
    }

    /// <summary>Where the subtitle rows start: below the video row, or at the top without one.</summary>
    internal double SubtitleRowsTop => _showVideoRow ? VideoRowHeight + RowGap : 0;

    /// <summary>Number of subtitle rows, the original row included.</summary>
    internal int TrackCount => _tracks.Count;

    internal string GetTrackLabel(int index) => _tracks[index].Label;

    private double RowHeight => GetRowHeight(_tracks.Count);

    private static double GetRowHeight(int trackCount) => trackCount > 2 ? CompactSubtitleRowHeight : SubtitleRowHeight;

    internal static double GetTotalHeight(int trackCount, bool showVideoRow = true)
    {
        return (showVideoRow ? VideoRowHeight + RowGap : 0) + trackCount * (GetRowHeight(trackCount) + RowGap);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Hook();
        UpdateTracks();
        _trackTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // The waveform outlives every layout rebuild while this control does not, so a handler
        // left on it would keep each discarded instance alive.
        _trackTimer.Stop();
        Unhook();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_hooked)
        {
            _source?.SetTimelineTracksHeight(IsVisible ? e.NewSize.Height : 0);
        }
    }

    public void Dispose()
    {
        _trackTimer.Stop();
        Unhook();
        _thumbnails.ThumbnailReady -= PostInvalidate;
    }

    private void Hook()
    {
        if (_hooked || _source == null)
        {
            return;
        }

        _hooked = true;
        _source.PropertyChanged += OnSourcePropertyChanged;
        _source.Rendered += OnSourceRendered;
        _source.AddHandler(KeyDownEvent, OnWaveformKeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
        IsVisible = _source.WavePeaks != null;
        _source.SetTimelineTracksHeight(VisibleHeight);
        if (_showSubtitleRows)
        {
            _source.IsSameTrack = (a, b) => _grouping == TimelineTrackGrouping.None ||
                string.Equals(GetGroupKey(a), GetGroupKey(b), StringComparison.OrdinalIgnoreCase);
            _source.ResetTimelineTarget = () => Activate(null);
            RestoreWaveformTarget();
        }
    }

    private void Unhook()
    {
        if (!_hooked || _source == null)
        {
            return;
        }

        ClearLaneDrag();
        _source.PropertyChanged -= OnSourcePropertyChanged;
        _source.Rendered -= OnSourceRendered;
        _source.RemoveHandler(KeyDownEvent, OnWaveformKeyDown);
        _source.SetTimelineTracksHeight(0);
        _source.HitTestFilter = null;
        _source.IsSameTrack = null;
        _source.ResetTimelineTarget = null;
        _source.PrepareNewParagraph = null;
        _hooked = false;
    }

    private void OnSourcePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == AudioVisualizer.WavePeaksProperty)
        {
            // Placeholder peaks also provide an editable time axis.
            var before = VisibleHeight;
            IsVisible = _source?.WavePeaks != null;
            _source?.SetTimelineTracksHeight(VisibleHeight);
            if (VisibleHeight != before)
            {
                LayoutHeightChanged?.Invoke(VisibleHeight - before);
            }
        }

        if (e.Property == BoundsProperty ||
            e.Property == AudioVisualizer.StartPositionSecondsProperty ||
            e.Property == AudioVisualizer.ZoomFactorProperty ||
            e.Property == AudioVisualizer.CurrentVideoPositionSecondsProperty ||
            e.Property == AudioVisualizer.WavePeaksProperty ||
            e.Property == AudioVisualizer.AllSelectedParagraphsProperty)
        {
            // Same frame as the waveform's own repaint, so the rows never trail it in a scroll.
            _lastPropertyInvalidateTicks = Environment.TickCount64;
            InvalidateVisual();
        }
    }

    private void OnSourceRendered(object? sender, EventArgs e)
    {
        // Everything that repaints the waveform without moving a property (a drag, an edited
        // text, a changed selection) arrives here. A repaint that a property change caused has
        // been handled above already; following it again would draw every frame twice.
        if (Environment.TickCount64 - _lastPropertyInvalidateTicks > 30)
        {
            PostInvalidate();
        }
    }

    private void PostInvalidate()
    {
        if (Interlocked.Exchange(ref _invalidatePosted, 1) == 1)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _invalidatePosted, 0);
            InvalidateVisual();
        }, DispatcherPriority.Render);
    }

    // ------------------------------------------------------------------ rows

    /// <summary>
    /// Works out the rows from the whole subtitle and resizes the control when their number
    /// changed. Cheap enough for a timer: one pass collecting distinct keys.
    /// </summary>
    internal void UpdateTracks()
    {
        if (!_showSubtitleRows)
        {
            return;
        }

        var definedStyles = _grouping == TimelineTrackGrouping.Style ? GetDefinedStyleNames?.Invoke() : null;
        var original = GetHasOriginal?.Invoke() == true;
        if (GetTrackRevision != null)
        {
            var layout = (GetTrackRevision(), _grouping, original, GetNormalizeEmptyStyleToDefault?.Invoke() == true, definedStyles);
            if (_lastLayout == layout)
            {
                return;
            }

            _lastLayout = layout;
        }

        _examples.Clear();
        var tracks = new List<Track>();
        if (_grouping == TimelineTrackGrouping.None)
        {
            tracks.Add(new Track(string.Empty, string.Empty, false));
        }
        else
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pinned = new List<string>();
            _defaultStyleKey = ResolveDefaultStyleKey(definedStyles);
            var all = GetAllParagraphs?.Invoke();
            if (all != null)
            {
                for (var i = 0; i < all.Count; i++)
                {
                    var row = all[i];
                    if (!row.IsReferenceOnly)
                    {
                        _examples.TryAdd(GetGroupKey(row), row);
                    }
                }
            }

            keys.UnionWith(_examples.Keys);
            var pinnedKeys = GetPinnedTrackKeys?.Invoke(_grouping);
            if (pinnedKeys != null)
            {
                foreach (var raw in pinnedKeys)
                {
                    var key = NormalizePinnedKey(raw);
                    if (key != null)
                    {
                        keys.Add(key);
                        pinned.Add(key);
                    }
                }
            }

            if (_grouping == TimelineTrackGrouping.Style &&
                definedStyles is { Count: > 0 and <= MaxGroupTracks })
            {
                // Include unused header styles only when they fit without forcing an overflow
                // bucket, so clean multi-style templates (e.g. Default + Top) appear ready to
                // draw on while 20-style fansub files stay focused on used tracks.
                var combinedCount = keys.Count;
                foreach (var style in definedStyles)
                {
                    var trimmed = style?.Trim();
                    if (!string.IsNullOrEmpty(trimmed) && !keys.Contains(trimmed))
                    {
                        combinedCount++;
                    }
                }

                if (combinedCount <= MaxGroupTracks)
                {
                    foreach (var style in definedStyles)
                    {
                        var trimmed = style?.Trim();
                        if (!string.IsNullOrEmpty(trimmed))
                        {
                            keys.Add(trimmed);
                        }
                    }
                }
            }

            if (keys.Count == 0)
            {
                keys.Add(_grouping switch
                {
                    TimelineTrackGrouping.Layer => "0",
                    TimelineTrackGrouping.Style when GetNormalizeEmptyStyleToDefault?.Invoke() == true => _defaultStyleKey,
                    _ => string.Empty,
                });
            }

            var sorted = SortKeys(keys);
            if (sorted.Count <= MaxGroupTracks)
            {
                foreach (var key in sorted)
                {
                    tracks.Add(new Track(key, GetGroupLabel(key), false));
                }
            }
            else
            {
                // When even the pinned lanes exceed the limit, keep the most
                // recently requested ones visible so Add track still works.
                var dedicated = new HashSet<string>(pinned.TakeLast(MaxGroupTracks - 1), StringComparer.OrdinalIgnoreCase);
                foreach (var key in sorted)
                {
                    if (dedicated.Count == MaxGroupTracks - 1)
                    {
                        break;
                    }

                    dedicated.Add(key);
                }

                foreach (var key in SortKeys(dedicated))
                {
                    tracks.Add(new Track(key, GetGroupLabel(key), false));
                }

                // Remaining keys share the last row rather than growing the timeline without limit.
                var firstOverflowKey = sorted.First(k => !dedicated.Contains(k));
                tracks.Add(new Track(firstOverflowKey, GetGroupLabel(firstOverflowKey) + " ...", false, IsOverflow: true));
            }
        }

        if (original)
        {
            if (tracks.Count == 1 && string.IsNullOrEmpty(tracks[0].Label))
            {
                tracks[0] = new Track(tracks[0].Key, TextLabel, false);
            }

            tracks.Add(new Track(string.Empty, OriginalLabel, true));
        }

        if (tracks.SequenceEqual(_tracks))
        {
            return;
        }

        ClearLaneDrag();
        _targets.Clear();
        _tracks = tracks;
        _trackIndexByKey.Clear();
        for (var i = 0; i < tracks.Count; i++)
        {
            if (!tracks[i].IsOriginal)
            {
                _trackIndexByKey[tracks[i].Key] = i;
            }
        }

        if (_activeKey != null && (!_trackIndexByKey.TryGetValue(_activeKey, out var active) || _tracks[active].IsOverflow))
        {
            _activeKey = null;
        }
        RestoreWaveformTarget();
        Height = GetTotalHeight(tracks.Count, _showVideoRow);
        InvalidateVisual();
    }

    private List<string> SortKeys(IEnumerable<string> keys)
    {
        return _grouping == TimelineTrackGrouping.Layer
            ? keys.OrderBy(static k => int.TryParse(k, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue).ToList()
            : keys.OrderBy(static k => k, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private string? NormalizePinnedKey(string? raw)
    {
        var trimmed = raw?.Trim();
        // The unnamed actor is a real lane. Keep it available after moving its last cue.
        if (string.IsNullOrEmpty(trimmed))
        {
            return _grouping == TimelineTrackGrouping.Actor ? trimmed : null;
        }

        if (_grouping == TimelineTrackGrouping.Layer)
        {
            return int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var layer)
                ? layer.ToString(CultureInfo.InvariantCulture)
                : null;
        }

        return trimmed;
    }

    private static string ResolveDefaultStyleKey(IReadOnlyList<string>? definedStyles)
    {
        if (definedStyles is { Count: > 0 })
        {
            var defaultMatch = definedStyles.FirstOrDefault(static s => string.Equals(s, "Default", StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(defaultMatch))
            {
                return defaultMatch;
            }

            var first = definedStyles[0]?.Trim();
            if (!string.IsNullOrEmpty(first))
            {
                return first;
            }
        }

        return "Default";
    }

    private string GetGroupKey(SubtitleLineViewModel paragraph)
    {
        return _grouping switch
        {
            TimelineTrackGrouping.Layer => paragraph.Layer.ToString(CultureInfo.InvariantCulture),
            TimelineTrackGrouping.Actor => paragraph.Actor?.Trim() ?? string.Empty,
            TimelineTrackGrouping.Style => string.IsNullOrWhiteSpace(paragraph.Style) && GetNormalizeEmptyStyleToDefault?.Invoke() == true
                ? _defaultStyleKey
                : paragraph.Style?.Trim() ?? string.Empty,
            _ => string.Empty,
        };
    }

    private void ApplyTrackKey(string key, SubtitleLineViewModel paragraph)
    {
        switch (_grouping)
        {
            case TimelineTrackGrouping.Layer:
                if (int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var layer))
                {
                    paragraph.Layer = layer;
                }

                break;
            case TimelineTrackGrouping.Actor:
                paragraph.Actor = key;
                break;
            case TimelineTrackGrouping.Style:
                paragraph.Style = key;
                break;
        }
    }

    private string GetGroupLabel(string key)
    {
        if (_grouping == TimelineTrackGrouping.Layer)
        {
            return (LayerLabel + " " + key).Trim();
        }

        return string.IsNullOrEmpty(key) ? NoneLabel : key;
    }

    /// <summary>The row a subtitle's own text is drawn in (never the original row).</summary>
    internal int GetGroupTrackIndex(SubtitleLineViewModel paragraph)
    {
        if (_grouping == TimelineTrackGrouping.None)
        {
            return 0;
        }

        if (_trackIndexByKey.TryGetValue(GetGroupKey(paragraph), out var index))
        {
            return index;
        }

        // Beyond MaxGroupTracks, or a key newer than the last look at the subtitle.
        var last = _tracks.Count - 1;
        return _tracks[last].IsOriginal ? Math.Max(0, last - 1) : last;
    }

    private Rect GetTrackRect(int index, double width)
    {
        var rowHeight = RowHeight;
        return new Rect(0, SubtitleRowsTop + index * (rowHeight + RowGap), width, rowHeight);
    }

    /// <summary>The subtitle row at a y coordinate, or -1 for the video row.</summary>
    internal int GetTrackIndexAt(double y)
    {
        var top = SubtitleRowsTop;
        if (y < top)
        {
            return -1;
        }

        return Math.Min(_tracks.Count - 1, (int)((y - top) / (RowHeight + RowGap)));
    }

    // ------------------------------------------------------------- filmstrip

    /// <summary>
    /// The distance in seconds between two filmstrip frames: the smallest fixed step that leaves
    /// each frame at least its own width.
    /// </summary>
    internal static double GetFilmstripStepSeconds(double pixelsPerSecond)
    {
        if (pixelsPerSecond <= 0)
        {
            return FilmstripSteps[^1];
        }

        var minimum = ThumbnailSlotWidth / pixelsPerSecond;
        foreach (var step in FilmstripSteps)
        {
            if (step >= minimum)
            {
                return step;
            }
        }

        return FilmstripSteps[^1];
    }

    /// <summary>
    /// The time a filmstrip tile takes its frame from. The very start of a video is black more
    /// often than not, so the first tile looks a little way in.
    /// </summary>
    internal static long GetFilmstripFrameMilliseconds(long tileIndex, double stepSeconds)
    {
        if (tileIndex <= 0)
        {
            return (long)Math.Round(Math.Min(stepSeconds / 2.0, 1.0) * 1000.0);
        }

        return (long)Math.Round(tileIndex * stepSeconds * 1000.0);
    }

    // ---------------------------------------------------------------- render

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var source = _source;
        UpdateBrushes(source);

        var bounds = new Rect(0, 0, width, height);
        var videoRow = new Rect(0, 0, width, VideoRowHeight);
        if (source?.DrawEmptyBackground(context, bounds, forTimelineTracks: true) != true)
        {
            context.DrawRectangle(_backgroundBrush, null, bounds);
            if (_showVideoRow)
            {
                context.DrawRectangle(_rowBrush, null, videoRow);
            }

            for (var i = 0; i < _tracks.Count; i++)
            {
                context.DrawRectangle(_rowBrush, null, GetTrackRect(i, width));
            }
        }

        var sampleRate = source?.SampleRate ?? 0;
        if (source == null || sampleRate == 0 || source.ZoomFactor <= 0)
        {
            DrawLabels(context, width);
            return;
        }

        var pixelsPerSecond = sampleRate * source.ZoomFactor;
        var playhead = source.GetFramePlayhead();
        var startSeconds = playhead.StartPositionSeconds;
        var endSeconds = startSeconds + width / pixelsPerSecond;

        using (context.PushClip(bounds))
        {
            if (_showVideoRow)
            {
                DrawFilmstrip(context, source, videoRow, startSeconds, endSeconds, pixelsPerSecond);
            }

            if (_showSubtitleRows)
            {
                if (_dropLane >= 0)
                {
                    context.DrawRectangle(_targetTint, null, GetTrackRect(_dropLane, width));
                }

                DrawSubtitles(context, source, width, startSeconds, pixelsPerSecond);
                if (_laneDrag is { } cue)
                {
                    DrawLaneDrag(context, cue, width, startSeconds, pixelsPerSecond);
                }
            }

            DrawLabels(context, width);

            if (playhead.PositionSeconds >= 0)
            {
                source.DrawTracksPlayhead(context, (playhead.PositionSeconds - startSeconds) * pixelsPerSecond, bounds.Size,
                    source.GetShotChangeIndex(playhead.PositionSeconds) >= 0);
            }
        }
    }

    private void DrawFilmstrip(DrawingContext context, AudioVisualizer source, Rect row, double startSeconds, double endSeconds, double pixelsPerSecond)
    {
        var videoFileName = GetVideoFileName?.Invoke();
        var step = GetFilmstripStepSeconds(pixelsPerSecond);
        var tileWidth = step * pixelsPerSecond;
        var firstTile = Math.Max(0, (long)Math.Floor(startSeconds / step));

        // A keyframe within half a tile is the right picture for it, and much cheaper to get
        var toleranceMilliseconds = (long)Math.Round(step * 500.0);
        var isPlaying = UpdateThumbnailsPaused();

        // No tiles past the end of the media (as far as the waveform knows it): there is no
        // picture there, only an ffmpeg run per tile to find that out.
        var lastTileSeconds = endSeconds;
        if (source.WavePeaks is { LengthInSeconds: > 0 } wavePeaks)
        {
            lastTileSeconds = Math.Min(endSeconds, wavePeaks.LengthInSeconds);
        }

        // While paused, the next screen is fetched too, so playback finds its frames there. It is
        // asked for first: the newest request is served first, so the visible tiles go before it.
        if (!isPlaying)
        {
            var aheadEndSeconds = endSeconds + (endSeconds - startSeconds);
            if (source.WavePeaks is { LengthInSeconds: > 0 } peaks)
            {
                aheadEndSeconds = Math.Min(aheadEndSeconds, peaks.LengthInSeconds);
            }

            for (var tile = Math.Max(firstTile, (long)Math.Ceiling(endSeconds / step)); tile * step < aheadEndSeconds; tile++)
            {
                _thumbnails.Get(videoFileName, GetFilmstripFrameMilliseconds(tile, step), toleranceMilliseconds, (int)row.Height);
            }
        }

        for (var tile = firstTile; tile * step < lastTileSeconds; tile++)
        {
            var x = Math.Round((tile * step - startSeconds) * pixelsPerSecond);
            var tileRect = new Rect(x, row.Y, Math.Max(1, tileWidth - 1), row.Height);
            context.DrawRectangle(_tileBrush, null, tileRect);

            var bitmap = _thumbnails.Get(videoFileName, GetFilmstripFrameMilliseconds(tile, step), toleranceMilliseconds, (int)row.Height);
            if (bitmap == null || bitmap.Size.Height <= 0)
            {
                continue;
            }

            var bitmapWidth = bitmap.Size.Width * row.Height / bitmap.Size.Height;
            using (context.PushClip(tileRect))
            {
                context.DrawImage(bitmap, new Rect(x, row.Y, bitmapWidth, row.Height));
            }
        }

        // Sorted (see AudioVisualizer.ShotChanges), and this runs per frame.
        var shotChanges = source.ShotChanges;
        var firstShotChange = shotChanges.BinarySearch(startSeconds);
        if (firstShotChange < 0)
        {
            firstShotChange = ~firstShotChange;
        }

        for (var i = firstShotChange; i < shotChanges.Count && shotChanges[i] <= endSeconds; i++)
        {
            var x = Math.Round((shotChanges[i] - startSeconds) * pixelsPerSecond);
            context.DrawLine(_shotChangePen, new Point(x, row.Y), new Point(x, row.Bottom));
        }
    }

    /// <summary>
    /// No frames are extracted while the video plays (see <see cref="TimelineThumbnailCache"/>).
    /// Returns whether it plays.
    /// </summary>
    private bool UpdateThumbnailsPaused()
    {
        var isPlaying = _source?.GetIsVideoPlaying?.Invoke() == true;
        if (_thumbnails.Paused != isPlaying)
        {
            _thumbnails.Paused = isPlaying;
        }

        return isPlaying;
    }

    private void DrawSubtitles(DrawingContext context, AudioVisualizer source, double width, double startSeconds, double pixelsPerSecond)
    {
        source.CopyDisplayableParagraphs(_paragraphs);

        // List.Contains per visible block was O(selection) - millions of compares per frame after
        // "select all" on a large subtitle. Probe a set of the selected blocks that are drawn
        // (same visibility test as below), as AudioVisualizer.DrawParagraphs does.
        _selectedRenderSet.Clear();
        var selected = source.AllSelectedParagraphs;
        if (selected != null)
        {
            foreach (var paragraph in selected)
            {
                var x1 = (paragraph.StartTime.TotalSeconds - startSeconds) * pixelsPerSecond;
                var x2 = (paragraph.EndTime.TotalSeconds - startSeconds) * pixelsPerSecond;
                if (!(x2 < 0 || x1 > width))
                {
                    _selectedRenderSet.Add(paragraph);
                }
            }
        }

        foreach (var paragraph in _paragraphs)
        {
            var x1 = (paragraph.StartTime.TotalSeconds - startSeconds) * pixelsPerSecond;
            var x2 = (paragraph.EndTime.TotalSeconds - startSeconds) * pixelsPerSecond;
            if (!(x2 < 0 || x1 > width))
            {
                var row = GetTrackRect(GetGroupTrackIndex(paragraph), width);
                if (ReferenceEquals(paragraph, _laneDrag))
                {
                    // Leave the original time span visible without duplicating the moving text.
                    context.DrawRectangle(null, _newSelectionPen, BlockRect(row, x1, x2), 3, 3);
                }
                else
                {
                    DrawBlock(context, paragraph, row, x1, x2, _selectedRenderSet.Contains(paragraph), false);
                }
            }
        }

        var newSelection = source.NewSelectionParagraph;
        if (newSelection != null)
        {
            var durationMs = (newSelection.EndTime - newSelection.StartTime).TotalMilliseconds;
            if (durationMs >= 10)
            {
                var x1 = (newSelection.StartTime.TotalSeconds - startSeconds) * pixelsPerSecond;
                var x2 = (newSelection.EndTime.TotalSeconds - startSeconds) * pixelsPerSecond;
                if (!(x2 < 0 || x1 > width))
                {
                    DrawNewSelectionBlock(context, newSelection, GetTrackRect(GetGroupTrackIndex(newSelection), width), x1, x2);
                }
            }
        }

        var rows = GetAllParagraphs?.Invoke();
        var originalTrack = _tracks.FindIndex(static t => t.IsOriginal);
        if (originalTrack < 0 || rows == null)
        {
            return;
        }

        // The original row is drawn from all rows (display-only reference rows included), and
        // the selection is not culled by the translation's times, which may be off screen.
        // Only built here: hashing a "select all" per frame is a waste without an original row.
        _selectedIds.Clear();
        if (selected != null)
        {
            foreach (var paragraph in selected)
            {
                _selectedIds.Add(paragraph.Id);
            }
        }

        var readOnlyTimeCodes = GetReadOnlyOriginalTimeCodes?.Invoke();
        foreach (var row in rows)
        {
            if (!RowHasOriginalLine(row))
            {
                continue;
            }

            var (start, end) = readOnlyTimeCodes != null &&
                               row.ReferenceParagraphId is { } id &&
                               readOnlyTimeCodes.TryGetValue(id, out var timeCodes)
                ? timeCodes
                : (row.EffectiveOriginalStartTime, row.EffectiveOriginalEndTime);
            var x1 = (start.TotalSeconds - startSeconds) * pixelsPerSecond;
            var x2 = (end.TotalSeconds - startSeconds) * pixelsPerSecond;
            if (!(x2 < 0 || x1 > width))
            {
                DrawBlock(context, row, GetTrackRect(originalTrack, width), x1, x2, _selectedIds.Contains(row.Id), true);
            }
        }
    }

    private bool RowHasOriginalLine(SubtitleLineViewModel row) => HasOriginalLine?.Invoke(row) ?? !row.IsReferenceOnly;

    private static Rect BlockRect(Rect row, double x1, double x2) =>
        new Rect(Math.Round(x1) + 0.5, row.Y + 1.5, Math.Max(2, Math.Round(x2 - x1) - 1), row.Height - 3);

    private void DrawLaneDrag(DrawingContext context, SubtitleLineViewModel cue, double width, double startSeconds, double scale)
    {
        var row = GetTrackRect(GetGroupTrackIndex(cue), width);
        var y = row.Y + _dragOffsetY;
        if (_dropLane >= 0)
        {
            // Ease into the target while retaining some motion under the pointer.
            var targetY = GetTrackRect(_dropLane, width).Y;
            y = targetY + Math.Clamp((y - targetY) * 0.4, -5, 5);
        }

        // Match the exact horizontal span of the final drop, even if the pointer drifts.
        var left = (cue.StartTime.TotalSeconds - startSeconds) * scale;
        var right = (cue.EndTime.TotalSeconds - startSeconds) * scale;
        var preview = new Rect(0, Math.Round(y), width, row.Height);
        var block = BlockRect(preview, left, right);
        using (context.PushClip(new Rect(0, SubtitleRowsTop, width, Math.Max(0, Bounds.Height - SubtitleRowsTop))))
        using (context.PushOpacity(_dropLane >= 0 ? 0.96 : 0.65))
        {
            context.DrawRectangle(DragShadow, null, block.Translate(new Vector(0, 3)), 4, 4);
            DrawBlock(context, cue, preview, left, right, true, false);
            context.DrawRectangle(null, _dragBorder, block, 3, 3);
        }
    }

    private void DrawBlock(DrawingContext context, SubtitleLineViewModel paragraph, Rect row, double x1, double x2, bool isSelected, bool original)
    {
        var block = BlockRect(row, x1, x2);
        context.DrawRectangle(
            isSelected ? _paragraphSelectedBrush : _paragraphBrush,
            isSelected ? _paragraphSelectedPen : _paragraphPen,
            block, 3, 3);

        if (block.Width < 14)
        {
            return;
        }

        var text = GetText(paragraph, original);
        var textPosition = new Point(block.X + 5, block.Y + (block.Height - text.Height) / 2);
        using (context.PushClip(block.Deflate(new Thickness(4, 0, 3, 0))))
        using (_source?.BlurText == true ? context.PushEffect(AudioVisualizer.TextBlurEffect, new Rect(textPosition, new Size(text.Width, text.Height))) : (IDisposable?)null)
        {
            context.DrawText(text, textPosition);
        }
    }

    private void DrawNewSelectionBlock(DrawingContext context, SubtitleLineViewModel selection, Rect row, double x1, double x2)
    {
        var block = BlockRect(row, x1, x2);
        context.DrawRectangle(_paragraphSelectedBrush, _newSelectionPen, block, 3, 3);

        if (block.Width < 24)
        {
            return;
        }

        var label = _source!.FormatSelectionDuration(selection.StartTime, selection.EndTime);
        FormattedText text;
        if (_newSelectionDurationCache is { } cached && cached.Label == label)
        {
            text = cached.Text;
        }
        else
        {
            text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _typeface, Math.Max(MinFontSize, FontSize - 1), _textBrush);
            _newSelectionDurationCache = (label, text);
        }

        if (text.Width >= block.Width - 6)
        {
            return;
        }

        using (context.PushClip(block.Deflate(new Thickness(3, 0))))
        {
            context.DrawText(text, new Point(block.X + (block.Width - text.Width) / 2, block.Y + (block.Height - text.Height) / 2));
        }
    }

    private void DrawLabels(DrawingContext context, double width)
    {
        if (_tracks.Count < 2 && _grouping == TimelineTrackGrouping.None)
        {
            return; // a single row needs no name
        }

        for (var i = 0; i < _tracks.Count; i++)
        {
            var label = _tracks[i].Label;
            if (string.IsNullOrEmpty(label))
            {
                continue;
            }

            if (!_labelCache.TryGetValue(label, out var text))
            {
                text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _typeface, Math.Max(MinFontSize, FontSize - 2), _textBrush);
                _labelCache[label] = text;
            }

            var row = GetTrackRect(i, width);
            var active = _laneDrag != null
                ? i == _dropLane
                : !_tracks[i].IsOriginal && string.Equals(_activeKey, _tracks[i].Key, StringComparison.OrdinalIgnoreCase);
            context.DrawRectangle(active ? _paragraphSelectedBrush : _labelBrush, null,
                new Rect(0, row.Y, Math.Min(width, text.Width + 8), row.Height));
            if (active)
            {
                context.DrawLine(_paragraphSelectedPen, new Point(0, row.Bottom - 1), new Point(width, row.Bottom - 1));
            }
            context.DrawText(text, new Point(4, row.Y + (row.Height - text.Height) / 2));
        }
    }

    private FormattedText GetText(SubtitleLineViewModel paragraph, bool original)
    {
        var cache = original ? _originalTextCache : _textCache;
        var source = (original ? paragraph.OriginalText : paragraph.Text) ?? string.Empty;
        if (cache.TryGetValue(paragraph, out var cached) && ReferenceEquals(cached.Source, source))
        {
            return cached.Text;
        }

        if (cache.Count > 1000)
        {
            cache.Clear();
        }

        var plain = HtmlUtil.RemoveHtmlTags(source, true).Replace("\r\n", " ").Replace('\n', ' ').Trim();
        var text = new FormattedText(plain, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _typeface, FontSize, _textBrush);
        cache[paragraph] = (source, text);
        return text;
    }

    private void UpdateBrushes(AudioVisualizer? source)
    {
        var background = source?.WaveformBackgroundColor ?? Colors.Black;
        var key = (
            background,
            source?.ParagraphBackground ?? Colors.Gray,
            source?.WaveformSelectedColor ?? Colors.White,
            source?.WaveformShotChangeColor ?? Colors.AntiqueWhite,
            WaveformColors.CurrentTextHex,
            GetOwnBarColor());
        if (key == _colorKey)
        {
            return;
        }

        _colorKey = key;

        // The rows are told apart from the gaps between them by a slight shift towards the
        // opposite of the background, which works for dark and light waveform themes alike.
        var isDark = background.R + background.G + background.B < 384;
        var contrast = isDark ? Colors.White : Colors.Black;
        _backgroundBrush = new SolidColorBrush(background);
        _rowBrush = new SolidColorBrush(Blend(background, contrast, 0.06));
        _tileBrush = new SolidColorBrush(Blend(background, contrast, 0.12));
        _labelBrush = new SolidColorBrush(Blend(background, contrast, 0.06), 0.85);

        // The waveform's paragraph colors are translucent overlays for a busy background; on a
        // plain row they are blended into it and drawn solid instead.
        // A bar color of its own (#17184) is drawn as picked: its alpha says how much of the
        // background shows through, so an opaque pick is exactly the color on screen.
        var paragraph = key.Item6 is { } own
            ? Blend(background, Opaque(own), own.A / 255.0)
            : Blend(background, Opaque(key.Item2), 0.75);
        var paragraphSelected = Blend(background, Opaque(key.Item3), 0.55);
        _paragraphBrush = new SolidColorBrush(paragraph);
        _paragraphSelectedBrush = new SolidColorBrush(paragraphSelected);
        _paragraphPen = new Pen(new SolidColorBrush(Blend(paragraph, contrast, 0.25)), 1);
        var selectedBorderBrush = new SolidColorBrush(Opaque(key.Item3));
        _paragraphSelectedPen = new Pen(selectedBorderBrush, 1);
        var accent = Blend(Opaque(key.Item3), contrast, 0.35);
        _targetTint = new SolidColorBrush(accent, 0.18);
        _dragBorder = new Pen(new SolidColorBrush(accent), 2);
        _newSelectionPen = new Pen(selectedBorderBrush, 1, dashStyle: DashStyle.Dash);
        _shotChangePen = new Pen(new SolidColorBrush(key.Item4), 2);
        _textBrush = new SolidColorBrush(key.Item5.FromHexToColor());
        _textCache.Clear();
        _originalTextCache.Clear();
        _labelCache.Clear();
        _newSelectionDurationCache = null;
    }

    /// <summary>
    /// The bar color from the settings, or null to derive it from the paragraph color. A theme
    /// with a waveform palette of its own wins, as it does for every other waveform color.
    /// </summary>
    private static Color? GetOwnBarColor()
    {
        var hex = Se.Settings.Waveform.TimelineTrackBarColor;
        if (string.IsNullOrEmpty(hex) || UiTheme.GetThemeWaveformColors() != null)
        {
            return null;
        }

        return hex.FromHexToColor();
    }

    private static Color Opaque(Color color) => Color.FromRgb(color.R, color.G, color.B);

    private static Color Blend(Color from, Color to, double amount)
    {
        return Color.FromRgb(
            (byte)Math.Round(from.R + (to.R - from.R) * amount),
            (byte)Math.Round(from.G + (to.G - from.G) * amount),
            (byte)Math.Round(from.B + (to.B - from.B) * amount));
    }

    // ----------------------------------------------------------------- input

    private bool TryGetSeconds(double x, out double seconds)
    {
        seconds = 0;
        var source = _source;
        var sampleRate = source?.SampleRate ?? 0;
        if (source == null || sampleRate == 0 || source.ZoomFactor <= 0)
        {
            return false;
        }

        seconds = source.StartPositionSeconds + x / (sampleRate * source.ZoomFactor);
        return true;
    }

    /// <summary>The subtitle whose block is at a point of this control, or null.</summary>
    internal SubtitleLineViewModel? HitTestParagraph(Point point)
    {
        var track = GetTrackIndexAt(point.Y);
        if (_source == null || track < 0 || !TryGetSeconds(point.X, out var seconds))
        {
            return null;
        }

        _source.CopyDisplayableParagraphs(_paragraphs);
        var milliseconds = seconds * 1000.0;
        foreach (var paragraph in _paragraphs)
        {
            if (milliseconds >= paragraph.StartTime.TotalMilliseconds &&
                milliseconds <= paragraph.EndTime.TotalMilliseconds &&
                IsInTrack(paragraph, track))
            {
                return paragraph;
            }
        }

        return null;
    }

    // Every subtitle has a block in the original row.
    private bool IsInTrack(SubtitleLineViewModel paragraph, int track) =>
        _tracks[track].IsOriginal || GetGroupTrackIndex(paragraph) == track;

    /// <summary>
    /// Hands a pointer event to the waveform. With a position, the waveform's hit test is first
    /// narrowed to the row under the pointer, so of two overlapping subtitles the one whose
    /// block is pointed at gets picked; the video row picks none (a press there starts a new
    /// selection, like a press on empty waveform).
    /// </summary>
    private void Forward(RoutedEventArgs e, Point? position)
    {
        var source = _source;
        if (source == null)
        {
            return;
        }

        // A hover may target a different row, but keyboard commands still belong
        // to the active lane. Scope the pointer overrides to this routed event.
        var filter = source.HitTestFilter;
        var prepare = source.PrepareNewParagraph;
        try
        {
            if (position != null)
            {
                SetTarget(source, GetTrackIndexAt(position.Value.Y));
            }

            source.RaiseEvent(e);
            Cursor = source.Cursor;
        }
        finally
        {
            source.HitTestFilter = filter;
            source.PrepareNewParagraph = prepare;
        }
    }

    private void Activate(string? key)
    {
        _activeKey = key != null && _trackIndexByKey.TryGetValue(key, out var index) && !_tracks[index].IsOverflow
            ? _tracks[index].Key : null;
        RestoreWaveformTarget();
        InvalidateVisual();
    }

    private void RestoreWaveformTarget()
    {
        if (!_hooked || !_showSubtitleRows || _source == null)
        {
            return;
        }

        if (_activeKey != null && _trackIndexByKey.TryGetValue(_activeKey, out var index))
        {
            SetTarget(_source, index);
        }
        else
        {
            _source.HitTestFilter = null;
            _source.PrepareNewParagraph = PrepareAutomatic;
        }
    }

    private void PrepareAutomatic(SubtitleLineViewModel line) => Prepare(line, null);

    // Reuse delegates across mouse moves. A context menu can retain the pressed row's
    // callbacks even when the pointer leaves the timeline before the command executes.
    private void SetTarget(AudioVisualizer source, int index)
    {
        if (index < 0 || _tracks[index].IsOriginal)
        {
            source.HitTestFilter = index < 0 || IsDraggableOriginalTrack(index) ? static _ => false : null;
            source.PrepareNewParagraph = null;
            return;
        }

        if (!_targets.TryGetValue(index, out var target))
        {
            var track = _tracks[index];
            target = (p => track.IsOverflow
                    ? GetGroupTrackIndex(p) == index
                    : string.Equals(GetGroupKey(p), track.Key, StringComparison.OrdinalIgnoreCase),
                p => Prepare(p, _grouping == TimelineTrackGrouping.None ? null : track.Key, track.IsOverflow ? index : -1));
            _targets.Add(index, target);
        }

        source.HitTestFilter = _tracks.Count == 1 ? null : target.Filter;
        source.PrepareNewParagraph = target.Prepare;
    }

    private void Prepare(SubtitleLineViewModel line, string? key, int overflowLane = -1)
    {
        if (_source == null)
        {
            return;
        }

        // Inspect only the visible cues on press, never the entire file on pointer moves.
        _source.CopyDisplayableParagraphs(_paragraphs);
        SubtitleLineViewModel? nearest = null;
        var best = double.MaxValue;
        var matchLane = key != null && _examples.ContainsKey(key);
        var time = line.StartTime.TotalMilliseconds;
        foreach (var cue in _paragraphs)
        {
            if (cue.IsReferenceOnly || (overflowLane >= 0
                ? GetGroupTrackIndex(cue) != overflowLane
                : matchLane && !string.Equals(GetGroupKey(cue), key, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var distance = Math.Max(0, Math.Max(cue.StartTime.TotalMilliseconds - time, time - cue.EndTime.TotalMilliseconds));
            if (distance < best || (distance == best && cue.StartTime <= line.StartTime))
            {
                nearest = cue;
                best = distance;
            }
        }

        // The overflow row combines several keys. Preserve the nearest cue's
        // actual value, falling back to the row's first key for a long gap.
        if (overflowLane >= 0 && nearest != null)
        {
            key = GetGroupKey(nearest);
        }

        if (nearest == null && key != null)
        {
            _examples.TryGetValue(key, out nearest);
        }

        nearest ??= _source.FindCueNearGap(line.StartTime) ?? _source.AllSelectedParagraphs.FirstOrDefault();
        if (nearest is { IsReferenceOnly: false })
        {
            line.Style = nearest.Style;
            line.Actor = nearest.Actor;
            line.Layer = nearest.Layer;
        }

        if (key != null)
        {
            ApplyTrackKey(key, line);
        }
    }

    private bool TryEdit(Point point)
    {
        var index = GetTrackIndexAt(point.Y);
        // The waveform's IsReadOnly locks timing, not the working subtitle's text.
        if (EditText == null || index < 0 || _tracks[index].IsOriginal || _source == null ||
            _source.EditOriginalTimeCodes || IsEditingOriginal?.Invoke() == true ||
            HitTestParagraph(point) is not { IsReferenceOnly: false } cue)
        {
            return false;
        }

        var row = GetTrackRect(index, Bounds.Width);
        var scale = _source.SampleRate * _source.ZoomFactor;
        var start = _source.GetFramePlayhead().StartPositionSeconds;
        var left = Math.Max(0, (cue.StartTime.TotalSeconds - start) * scale);
        var right = Math.Min(Bounds.Width, (cue.EndTime.TotalSeconds - start) * scale);
        var width = Math.Min(Bounds.Width, Math.Max(240, right - left));
        SelectParagraph?.Invoke(cue);
        EditText(cue, new Rect(Math.Min(left, Bounds.Width - width), row.Y, width, row.Height));
        return true;
    }

    // ------------------------------------------------------- original drag

    // The waveform drags the translation's time codes; the original row is dragged here, so both
    // can be edited side by side.

    private static readonly Cursor ResizeCursor = new(StandardCursorType.SizeWestEast);
    private static readonly Cursor MoveCursor = new(StandardCursorType.Hand);

    private SubtitleLineViewModel? _dragRow;
    private OriginalDragEdge _dragEdge;
    private double _dragPressX;
    private TimeSpan _dragStart;
    private TimeSpan _dragEnd;
    private bool _ownPress;

    private bool IsDraggableOriginalTrack(int track)
    {
        if (track < 0 || track >= _tracks.Count || _source == null || _source.IsReadOnly)
        {
            return false;
        }

        return _tracks[track].IsOriginal && GetCanEditOriginalTimeCodes?.Invoke() == true;
    }

    /// <summary>The original block at a point, and which part of it.</summary>
    private SubtitleLineViewModel? HitTestOriginalBlock(Point point, int track, out OriginalDragEdge edge)
    {
        edge = OriginalDragEdge.Move;
        var rows = GetAllParagraphs?.Invoke();
        var source = _source;
        if (rows == null || source == null || !TryGetSeconds(point.X, out var seconds))
        {
            return null;
        }

        var tolerance = OriginalTimeCodeDrag.EdgeGrabPixels / (source.SampleRate * source.ZoomFactor);
        return OriginalTimeCodeDrag.HitTest(rows, RowHasOriginalLine, seconds, tolerance, out edge);
    }

    private void ApplyDrag(double x)
    {
        var source = _source;
        var row = _dragRow;
        if (row == null || source == null || source.SampleRate == 0 || source.ZoomFactor <= 0)
        {
            return;
        }

        var delta = TimeSpan.FromSeconds((x - _dragPressX) / (source.SampleRate * source.ZoomFactor));
        var (start, end) = OriginalTimeCodeDrag.Apply(_dragStart, _dragEnd, delta, _dragEdge);
        SetOriginalTimeCodes?.Invoke(row, start, end);
        InvalidateVisual();
    }

    private int DropLaneAt(Point point, SubtitleLineViewModel cue)
    {
        var index = GetTrackIndexAt(point.Y);
        if (index < 0 || !GetTrackRect(index, Bounds.Width).Contains(point) ||
            _tracks[index].IsOriginal || _tracks[index].IsOverflow || index == GetGroupTrackIndex(cue))
        {
            return -1;
        }

        return index;
    }

    private void OnWaveformKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ClearLaneDrag();
        }
    }

    private void ClearLaneDrag()
    {
        if (_laneDrag == null)
        {
            return;
        }

        _laneDrag = null;
        _dropLane = -1;
        _dragOffsetY = 0;
        Cursor = _source?.Cursor;
        _source?.EndLaneMove();
        InvalidateVisual();
    }

    private bool HandleLaneDrag(PointerEventArgs e, Point point)
    {
        if (_source?.LaneMoveCandidate is not { IsReferenceOnly: false } cue ||
            !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            ClearLaneDrag();
            return false;
        }

        if (_laneDrag == null)
        {
            var delta = point - _lanePress;
            var from = GetTrackIndexAt(_lanePress.Y);
            if (_grouping == TimelineTrackGrouping.None || _tracks.Count < 2 || from < 0 ||
                _tracks[from].IsOriginal || IsEditingOriginal?.Invoke() == true ||
                Math.Abs(delta.Y) <= Math.Max(AudioVisualizer.ClickDragSlopPixels, Math.Abs(delta.X)))
            {
                return false;
            }

            // Lock the gesture to vertical reassignment. Small horizontal drift must
            // never retime the cue. Only the drop changes the document.
            _laneDrag = cue;
            _ownPress = true;
            e.Pointer.Capture(this);
        }

        var target = DropLaneAt(point, cue);
        var offset = Math.Round(point.Y - _lanePress.Y);
        if (_dropLane != target || _dragOffsetY != offset)
        {
            _dropLane = target;
            _dragOffsetY = offset;
            Cursor = target >= 0 || GetTrackRect(GetGroupTrackIndex(cue), Bounds.Width).Contains(point)
                ? LaneMoveCursor : InvalidDropCursor;
            InvalidateVisual();
        }

        e.Handled = true;
        return true;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // A press focuses the focusable control it lands on; this one is not, and keyboard
        // shortcuts for the waveform should work after a click on its rows too.
        _source?.Focus();
        _ownPress = false;

        var point = e.GetPosition(this);
        _lanePress = point;
        var track = GetTrackIndexAt(point.Y);
        if (track >= 0 && _grouping != TimelineTrackGrouping.None && !_tracks[track].IsOriginal &&
            e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            var lane = _tracks[track];
            var onLabel = _labelCache.TryGetValue(lane.Label, out var label) && point.X <= label.Width + 8;
            Activate(lane.IsOverflow || (onLabel && _activeKey == lane.Key) ? null : lane.Key);
            if (onLabel)
            {
                _ownPress = true;
                e.Handled = true;
                return;
            }
        }

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && IsDraggableOriginalTrack(track))
        {
            var row = HitTestOriginalBlock(point, track, out var edge);
            if (row != null)
            {
                _ownPress = true;
                _dragRow = row;
                _dragEdge = edge;
                _dragPressX = point.X;
                (_dragStart, _dragEnd) = (row.EffectiveOriginalStartTime, row.EffectiveOriginalEndTime);
                SelectParagraph?.Invoke(row);
                e.Pointer.Capture(this);
                e.Handled = true;
                return;
            }
        }

        Forward(e, point);
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        var point = e.GetPosition(this);
        if (_dragRow != null)
        {
            ApplyDrag(point.X);
            e.Handled = true;
            return;
        }

        if (HandleLaneDrag(e, point))
        {
            return;
        }

        var track = GetTrackIndexAt(point.Y);
        if (IsDraggableOriginalTrack(track) && HitTestOriginalBlock(point, track, out var edge) != null)
        {
            Cursor = edge == OriginalDragEdge.Move ? MoveCursor : ResizeCursor;
            return;
        }

        Forward(e, point);
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_laneDrag is { } cue)
        {
            var target = DropLaneAt(e.GetPosition(this), cue);
            if (target >= 0 && ReferenceEquals(cue, _source?.LaneMoveCandidate))
            {
                var key = _tracks[target].Key;
                // Pinning a hidden source key could evict the destination lane.
                if (!_tracks[GetGroupTrackIndex(cue)].IsOverflow)
                {
                    KeepEmptyLane?.Invoke(_grouping, GetGroupKey(cue));
                }

                ApplyTrackKey(key, cue);
                Activate(key);
                SelectParagraph?.Invoke(cue);
            }

            ClearLaneDrag();
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }

        if (_dragRow != null)
        {
            _dragRow = null;
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }

        if (!_ownPress)
        {
            Forward(e, e.GetPosition(this));
        }
    }

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        ClearLaneDrag();
        if (_dragRow != null)
        {
            _dragRow = null;
            return;
        }

        Forward(e, null);
    }

    private void OnPointerExited(object? sender, PointerEventArgs e)
    {
        Forward(e, null);
        RestoreWaveformTarget();
    }
}
