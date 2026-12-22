using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.UndoRedo;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

/// <summary>
/// Thread-safe undo/redo manager with automatic change detection.
/// </summary>
public sealed class UndoRedoManager : IUndoRedoManager
{
    private readonly List<UndoRedoItem> _undoList = new();
    private readonly List<UndoRedoItem> _redoList = new();
    private readonly Lock _lock = new();

    private Timer? _changeDetectionTimer;
    // `volatile` so the lock-free pre-check in CheckForChanges doesn't tear-read
    // the reference on weak memory architectures (ARM). Writers still assign
    // under _lock for ordering vs other field mutations.
    private volatile IUndoRedoClient? _undoRedoClient;
    private volatile bool _isChangeDetectionActive;
    // Set by SuspendChangeDetection: ticks do nothing while it is set, whatever
    // Start/StopChangeDetection calls happen in between.
    private volatile bool _isChangeDetectionSuspended;
    // Int (instead of `volatile bool`) so Dispose() can use Interlocked.Exchange
    // to atomically check-and-set — concurrent Dispose() calls can't both pass
    // the gate and double-dispose the timer. Reads outside the lock use
    // Volatile.Read so the disposal flag is still observed promptly across
    // threads (plain int reads aren't guaranteed visible on weak memory
    // architectures).
    private int _disposed;
    // Reentrancy gate for CheckForChanges. The timer fires every 333ms on the thread
    // pool regardless of whether the previous tick finished; when the UI thread is
    // busy for a long stretch (e.g. parsing a large file), each tick would otherwise
    // pile up blocked in the client's dispatcher marshaling and force the pool to
    // inject hundreds of threads — issue #12683. Interlocked so overlapping ticks
    // return immediately instead of queueing.
    private int _checkForChangesInProgress;
    // Narrowed from 1s to reduce the window in which two distinct user actions
    // (e.g. text edit + waveform drag) get bundled into a single undo entry —
    // issue #11280. CheckForChanges is gated by IsUserEditing() and IsAlreadyTracked()
    // so most ticks are nearly free when nothing has changed; a tick that does see a
    // change deep-copies the whole subtitle, so 333ms rather than 250ms keeps #11280
    // fixed while paying that cost less often — issue #13234.
    private TimeSpan _detectionInterval = TimeSpan.FromMilliseconds(333);

    private const int MaxUndoItems = 100;
    private const int MaxPreviewLength = 50;
    private const int MaxLinesToList = 5;

    // -------------------------------------------------------------------------
    // Interface: IReadOnlyList properties
    // -------------------------------------------------------------------------

    public IReadOnlyList<UndoRedoItem> UndoList
    {
        get { lock (_lock) { return [.. _undoList]; } }
    }

    public IReadOnlyList<UndoRedoItem> RedoList
    {
        get { lock (_lock) { return [.. _redoList]; } }
    }

    public bool CanUndo
    {
        get
        {
            // Read the hash outside the lock so client.GetFastHash() (which
            // enumerates the subtitle collection) can't invert lock order with
            // any caller holding a collection-side lock while waiting on _lock.
            var currentHash = _undoRedoClient?.GetFastHash() ?? 0;
            lock (_lock)
            {
                if (_undoList.Count == 0)
                {
                    return false;
                }
                return _undoList.Last().Hash != currentHash || _undoList.Count > 1;
            }
        }
    }

    public bool CanRedo
    {
        get { lock (_lock) { return _redoList.Count > 0; } }
    }

    public int UndoCount
    {
        get { lock (_lock) { return _undoList.Count; } }
    }

    public int RedoCount
    {
        get { lock (_lock) { return _redoList.Count; } }
    }

    // -------------------------------------------------------------------------
    // Change-detection setup
    // -------------------------------------------------------------------------

    public void SetupChangeDetection(IUndoRedoClient client, TimeSpan? interval = null)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        lock (_lock)
        {
            _undoRedoClient = client;
            // Keep the field-initializer default (333ms) when caller passes null
            // — see the comment on _detectionInterval for the rationale.
            _detectionInterval = interval ?? _detectionInterval;

            _changeDetectionTimer?.Dispose();
            _changeDetectionTimer = new Timer(
                CheckForChanges, null,
                Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    public void StartChangeDetection()
    {
        lock (_lock)
        {
            // Not an error: a command still running when its window closes restarts detection
            // when it finishes. Checked under _lock, which Dispose takes to stop the timer.
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            if (_changeDetectionTimer is null)
                throw new InvalidOperationException(
                    "Call SetupChangeDetection() before StartChangeDetection().");

            if (_isChangeDetectionActive)
            {
                return;
            }
            _isChangeDetectionActive = true;
            _changeDetectionTimer.Change(_detectionInterval, _detectionInterval);
        }
    }

    public void StopChangeDetection()
    {
        lock (_lock)
        {
            if (!_isChangeDetectionActive)
            {
                return;
            }
            _isChangeDetectionActive = false;
            _changeDetectionTimer?.Change(
                Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    public void SuspendChangeDetection()
    {
        _isChangeDetectionSuspended = true;
    }

    public void ResumeChangeDetection()
    {
        _isChangeDetectionSuspended = false;
    }

    // -------------------------------------------------------------------------
    // Core Do / Undo / Redo
    // -------------------------------------------------------------------------

    public void Do(UndoRedoItem action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (_lock) { DoCore(action); }
    }

    private void DoCore(UndoRedoItem action)
    {
        // A check already running when the window closed must not store a copy again.
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _undoList.Add(action);
        _redoList.Clear();

        if (_undoList.Count > MaxUndoItems)
        {
            _undoList.RemoveAt(0);
        }
    }

    public UndoRedoItem? Undo()
    {
        // Capture the client + read the live hash outside the lock — see the
        // CanUndo / CheckForChanges comments for why.
        var client = _undoRedoClient;
        var currentHash = client?.GetFastHash() ?? 0;

        // First lock: decide which path to take. If the top of the undo stack
        // matches the live state, the resolution is purely internal (pop/push)
        // and we can return immediately without calling back into the client.
        lock (_lock)
        {
            if (_undoList.Count == 0)
            {
                return null;
            }

            if (_undoList.Last().Hash == currentHash)
            {
                if (_undoList.Count == 1)
                {
                    return null;
                }
                PushIfNew(_redoList, PopLast(_undoList));
                return UndoRedoItem.Clone(_undoList.Last());
            }
        }

        // Else: live state has unrecorded changes. Snapshot it OUTSIDE the lock
        // because MakeUndoRedoObject enumerates the subtitle collection — see
        // issue #11280 for why we need the snapshot in the first place. The
        // unrecorded edit is a divergence from any prior redo timeline (same
        // semantic as DoCore clearing redo on a new explicit action).
        var live = client?.MakeUndoRedoObject("Unrecorded changes");

        lock (_lock)
        {
            // Re-check: another thread may have cleared the undo list (Reset)
            // between the two locks. Bail safely instead of returning a stale ref.
            if (_undoList.Count == 0)
            {
                return null;
            }

            if (live is not null)
            {
                _redoList.Clear();
                _redoList.Add(live);
            }

            return UndoRedoItem.Clone(_undoList.Last());
        }
    }

    public UndoRedoItem? Redo()
    {
        lock (_lock)
        {
            if (_redoList.Count == 0)
            {
                return null;
            }

            var item = PopLast(_redoList);

            // Add to undo without clearing redo (unlike DoCore which clears
            // redo for new user actions, redo should preserve remaining entries).
            _undoList.Add(UndoRedoItem.Clone(item)!);
            if (_undoList.Count > MaxUndoItems)
            {
                _undoList.RemoveAt(0);
            }

            return UndoRedoItem.Clone(item);
        }
    }

    // -------------------------------------------------------------------------
    // Automatic change detection (TimerCallback signature required by interface)
    // -------------------------------------------------------------------------

    public void CheckForChanges(object? state)
    {
        // Capture the client once so subsequent calls see a consistent reference
        // even if SetupChangeDetection races with us. `_undoRedoClient` is
        // volatile so this read isn't torn.
        var client = _undoRedoClient;
        if (client is null || !_isChangeDetectionActive || _isChangeDetectionSuspended || Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        if (client.IsUserEditing())
        {
            return;
        }

        // See the field comment: only one tick may run at a time.
        if (Interlocked.CompareExchange(ref _checkForChangesInProgress, 1, 0) != 0)
        {
            return;
        }

        try
        {
            // Both GetFastHash and MakeUndoRedoObject enumerate the subtitle
            // collection; calling them under _lock would invert lock order with
            // anything on the UI thread that holds a collection lock and is
            // waiting on _lock. Do all client calls outside the lock.
            var currentHash = client.GetFastHash();

            bool alreadyTracked;
            UndoRedoItem? lastRecorded;
            lock (_lock)
            {
                alreadyTracked = IsAlreadyTracked(currentHash);
                lastRecorded = _undoList.LastOrDefault();
            }
            if (alreadyTracked)
            {
                return;
            }

            client.OnChangeDetected(lastRecorded);

            var snapshot = client.MakeUndoRedoObject("Changes detected");
            if (snapshot is null)
            {
                return;
            }

            // Re-check: the user may have started a continuous edit while this tick was hashing
            // and snapshotting (both marshal to the UI thread). Without this, a tick that slipped
            // through the gate above right as a waveform drag began recorded a state from a few
            // frames into the drag - an undo step landing in the middle of the drag (#13636).
            if (client.IsUserEditing())
            {
                return;
            }

            lock (_lock)
            {
                // Re-validate after the lock release/reacquire window — another
                // tick or an explicit Do() may have captured this hash already.
                if (IsAlreadyTracked(snapshot.Hash))
                {
                    return;
                }

                var last = _undoList.LastOrDefault();
                if (last is not null && !HasChanges(last, snapshot))
                {
                    return;
                }

                DoCore(snapshot);
            }
        }
        catch (Exception ex)
        {
            // Change detection must never crash the application, but swallowing
            // silently used to hide real bugs in MakeUndoRedoObject and friends.
            // Log so they're at least diagnosable.
            Se.LogError(ex, "UndoRedoManager.CheckForChanges");
        }
        finally
        {
            Volatile.Write(ref _checkForChangesInProgress, 0);
        }
    }

    // Hash on UndoRedoItem and the value returned by GetFastHash are both int;
    // accepting `long` here silently widened both sides on every call.
    private bool IsAlreadyTracked(int hash) =>
        _undoList.LastOrDefault()?.Hash == hash ||
        _redoList.LastOrDefault()?.Hash == hash;

    // -------------------------------------------------------------------------
    // Change description helpers
    // -------------------------------------------------------------------------

    private static bool HasChanges(UndoRedoItem prev, UndoRedoItem next)
    {
        var oldCount = prev.Subtitles.Length;
        var newCount = next.Subtitles.Length;

        if (oldCount != newCount)
        {
            next.Description = oldCount > newCount
                ? string.Format(Se.Language.General.LinesDeletedX, oldCount - newCount)
                : string.Format(Se.Language.General.LinesAddedX, newCount - oldCount);
            return true;
        }

        return DetectContentChanges(prev, next);
    }

    private static bool DetectContentChanges(UndoRedoItem prev, UndoRedoItem next)
    {
        var changedLines = new List<int>();
        var textChanges = 0;
        var timingChanges = 0;

        for (var i = 0; i < prev.Subtitles.Length; i++)
        {
            var o = prev.Subtitles[i];
            var n = next.Subtitles[i];

            // OriginalText must be compared here: the undo hash covers the original column
            // (see GetUndoRedoHash), so if this comparison ignores it, loading or editing an
            // original changes the hash without ever producing an undo entry - and the next
            // undo restores a snapshot whose originals are stale or empty, wiping the whole
            // original column (#12952).
            var textChanged = o.Text != n.Text || o.OriginalText != n.OriginalText;
            var timingChanged =
                Math.Abs(o.StartTime.TotalMilliseconds - n.StartTime.TotalMilliseconds) > 0.5 ||
                Math.Abs(o.EndTime.TotalMilliseconds - n.EndTime.TotalMilliseconds) > 0.5 ||
                o.OriginalStartTime != n.OriginalStartTime ||
                o.OriginalEndTime != n.OriginalEndTime;
            var bookmarkChanged = o.Bookmark != n.Bookmark || o.BookmarkColor != n.BookmarkColor;

            // Same rule as OriginalText above: every field the undo hash covers must be
            // compared here, or changing it (assigning a style/actor/layer) shifts the
            // hash without recording an entry - undo then reverts it bundled into the
            // previous action, and the detector re-snapshots every tick until the next
            // text or timing edit.
            var metadataChanged =
                o.Style != n.Style ||
                o.Extra != n.Extra ||
                o.Actor != n.Actor ||
                o.Layer != n.Layer ||
                o.MarginV != n.MarginV ||
                o.Number != n.Number;

            if (!textChanged && !timingChanged && !bookmarkChanged && !metadataChanged)
            {
                continue;
            }

            changedLines.Add(i + 1);
            if (textChanged)
            {
                textChanges++;
            }
            if (timingChanged)
            {
                timingChanges++;
            }
        }

        if (changedLines.Count == 0)
        {
            // File-level state (file name, encoding, headers, original-subtitle file
            // properties) is also part of the undo hash and can change with no line
            // changes at all - e.g. loading an original subtitle sets its file name.
            if (prev.SubtitleFileName != next.SubtitleFileName ||
                prev.SelectedEncodingDisplayName != next.SelectedEncodingDisplayName ||
                prev.SubtitleHeader != next.SubtitleHeader ||
                prev.SubtitleFooter != next.SubtitleFooter ||
                prev.SubtitleFileNameOriginal != next.SubtitleFileNameOriginal ||
                prev.SubtitleHeaderOriginal != next.SubtitleHeaderOriginal ||
                prev.SubtitleFooterOriginal != next.SubtitleFooterOriginal)
            {
                next.Description = "File properties changed";
                return true;
            }

            return false;
        }

        next.Description = changedLines.Count switch
        {
            1 => SingleLineDescription(changedLines[0], prev, next),
            <= MaxLinesToList => MultiLineDescription(changedLines, textChanges, timingChanges),
            _ => SummaryDescription(changedLines.Count, textChanges, timingChanges)
        };

        return true;
    }

    private static string SingleLineDescription(int line, UndoRedoItem prev, UndoRedoItem next)
    {
        var o = prev.Subtitles[line - 1];
        var n = next.Subtitles[line - 1];

        var textChanged = o.Text != n.Text;
        var originalTextChanged = o.OriginalText != n.OriginalText;
        var timingChanged =
            Math.Abs(o.StartTime.TotalMilliseconds - n.StartTime.TotalMilliseconds) > 0.5 ||
            Math.Abs(o.EndTime.TotalMilliseconds - n.EndTime.TotalMilliseconds) > 0.5;

        return (textChanged || originalTextChanged, timingChanged) switch
        {
            (true, true) => string.Format(Se.Language.Main.LineXTextAndTimingChanged, line),
            (true, false) => textChanged
                ? string.Format(Se.Language.Main.LineXTextChangedFromYToZ,
                    line, Truncate(o.Text), Truncate(n.Text))
                : string.Format(Se.Language.Main.LineXTextChangedFromYToZ,
                    line, Truncate(o.OriginalText), Truncate(n.OriginalText)),
            (false, true) => string.Format(Se.Language.Main.LineXTimingChanged, line),
            _ => $"Line {line}: modified"
        };
    }

    private static string MultiLineDescription(
        List<int> lines, int textChanges, int timingChanges) =>
        $"Lines {string.Join(", ", lines)}: {FormatChangeTypes(textChanges, timingChanges)} changes";

    private static string SummaryDescription(
        int lineCount, int textChanges, int timingChanges) =>
        $"{lineCount} lines modified: {FormatChangeTypes(textChanges, timingChanges)} changes";

    private static string FormatChangeTypes(int textChanges, int timingChanges)
    {
        var parts = new List<string>(2);
        if (textChanges > 0)
        {
            parts.Add($"{textChanges} text");
        }
        if (timingChanges > 0)
        {
            parts.Add($"{timingChanges} timing");
        }
        return string.Join(" and ", parts);
    }

    private static string Truncate(string text) =>
        text.Length > MaxPreviewLength
            ? string.Concat(text.AsSpan(0, MaxPreviewLength), "...")
            : text;

    // -------------------------------------------------------------------------
    // Lifecycle
    // -------------------------------------------------------------------------

    public void Reset()
    {
        bool wasActive;
        lock (_lock)
        {
            wasActive = _isChangeDetectionActive;
            if (wasActive)
            {
                _isChangeDetectionActive = false;
                _changeDetectionTimer?.Change(
                    Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            }
            _undoList.Clear();
            _redoList.Clear();
        }

        if (wasActive)
        {
            StartChangeDetection();
        }
    }

    public void Dispose()
    {
        // Interlocked.Exchange is atomic — concurrent Dispose() calls can't
        // both pass the check-and-set and double-dispose the timer (Timer.Dispose
        // is idempotent today, but the previous `if (_disposed) return; _disposed = true;`
        // pattern was a TOCTOU race regardless).
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        StopChangeDetection();
        lock (_lock)
        {
            _changeDetectionTimer?.Dispose();

            // The service container holds on to this object until the app exits, so drop the
            // editor window behind the client and up to 100 copies of its subtitle.
            _undoRedoClient = null;
            _undoList.Clear();
            _redoList.Clear();
        }
    }

    // -------------------------------------------------------------------------
    // Private helpers
    // -------------------------------------------------------------------------

    /// <summary>Adds a clone of <paramref name="item"/> only if the stack top differs by hash.</summary>
    private static void PushIfNew(List<UndoRedoItem> stack, UndoRedoItem item)
    {
        if (stack.LastOrDefault()?.Hash != item.Hash)
        {
            stack.Add(UndoRedoItem.Clone(item)!);
        }
    }

    private static UndoRedoItem PopLast(List<UndoRedoItem> list)
    {
        var item = list[^1];
        list.RemoveAt(list.Count - 1);
        return item;
    }
}