using System.Net;
using System.Runtime.InteropServices.JavaScript;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

internal sealed record Cue(int Number, int Start, int End, string Text, string Source, bool Marked = false)
{
    public SkiaParagraph Block => new()
    {
        StartSeconds = Start / 1000d,
        EndSeconds = End / 1000d,
        Lines = Text.Split('\n'),
        RightToLeft = LanguageAutoDetect.ContainsRightToLeftLetter(Text),
    };
}

public sealed partial class App
{
    private sealed record Edit(int Index, Cue? Before, Cue? After);
    private sealed record Change(Edit[] Edits, int Previous, int Revision);
    private static readonly Stack<Change> Undo = new();
    private static readonly Stack<Change> Redo = new();
    private static int _revision;
    private static Edit? _drag;
    private static Edit? _dragNext;

    [JSImport("setCaptions", "media")]
    private static partial void SetCaptions(double[] times, string[] texts);

    [JSImport("updateCaption", "media")]
    private static partial void UpdateCaption(int index, double start, double end, string text);

    [JSImport("historyChanged", "media")]
    private static partial void HistoryChanged(bool canUndo, bool canRedo, int index, int revision);

    [JSExport]
    public static int LoadSubtitles(string name, string content)
    {
        var format = 0;
        var subtitle = name.Length == 0 ? new Subtitle() : ReadFile(name, content, out format);
        var loaded = new List<Cue>();
        foreach (var p in subtitle.Paragraphs.OrderBy(p => p.StartTime.TotalMilliseconds))
        {
            var start = Math.Max(0, (int)Math.Round(p.StartTime.TotalMilliseconds));
            var end = (int)Math.Round(p.EndTime.TotalMilliseconds);
            var text = PlainText(p.Text);
            if (end <= start || text.Length == 0) continue;
            loaded.Add(new Cue(loaded.Count + 1, start, end, text, p.Text));
        }

        if (name.Length != 0 && loaded.Count == 0) return 0;
        return SetDocument(loaded, format);
    }

    private static int SetDocument(List<Cue> loaded, int format)
    {
        _format = format;
        _drag = _dragNext = null;
        _preview = [];
        Undo.Clear();
        Redo.Clear();
        _revision = 0;
        if (_table != null) _table.ItemsSource = null;
        Rows.Clear();
        foreach (var row in loaded) Rows.Add(row);
        if (_table != null) _table.ItemsSource = Rows;
        Refresh();
        HistoryChanged(false, false, Rows.Count == 0 ? -1 : 0, 0);
        return Rows.Count;
    }

    private static string PlainText(string source) =>
        WebUtility.HtmlDecode(HtmlUtil.RemoveHtmlTags(source, true)).Trim().ReplaceLineEndings("\n");

    private static void Refresh()
    {
        Timeline.SetCues(Rows.Select(row => row.Block).ToArray());
        SetCaptions(Rows.SelectMany(row => new[] { row.Start / 1000d, row.End / 1000d }).ToArray(),
            Rows.Select(row => row.Text).ToArray());
    }

    private static void Replace(int index, Cue row)
    {
        Rows[index] = row;
        Timeline.Replace(index, row.Block);
        UpdateCaption(index, row.Start / 1000d, row.End / 1000d, row.Text);
        SelectRow(index);
    }

    private static void Apply(Change change, bool forward)
    {
        var first = change.Edits[0];
        var index = change.Edits.Min(edit => edit.Index);
        if (change.Edits.Length == 1 && first.Before != null && first.After != null)
        {
            Replace(index, forward ? first.After : first.Before);
            // The gap reported on the next row depends on this end time.
            if (index + 1 < Rows.Count) Rows[index + 1] = Rows[index + 1] with { };
        }
        else
        {
            // Invert structural edits in reverse order so indices keep their meaning.
            if (_table != null) _table.ItemsSource = null;
            foreach (var item in forward ? change.Edits : change.Edits.Reverse())
            {
                var old = forward ? item.Before : item.After;
                var value = forward ? item.After : item.Before;
                if (value == null) Rows.RemoveAt(item.Index);
                else if (old == null) Rows.Insert(item.Index, value);
                else Rows[item.Index] = value;
            }
            for (var i = index; i < Rows.Count; i++)
            {
                if (Rows[i].Number != i + 1) Rows[i] = Rows[i] with { Number = i + 1 };
            }
            if (_table != null) _table.ItemsSource = Rows;
            Refresh();
        }
        HistoryChanged(Undo.Count > 0, Redo.Count > 0, Math.Min(index, Rows.Count - 1),
            forward ? change.Revision : change.Previous);
    }

    private static void Commit(params Edit[] edits)
    {
        if (edits.Length == 0 || (edits.Length == 1 && edits[0].Before == edits[0].After)) return;
        var change = new Change(edits, Undo.TryPeek(out var prior) ? prior.Revision : 0, ++_revision);
        Undo.Push(change);
        Redo.Clear();
        Apply(change, true);
    }

    [JSExport]
    public static void History(bool redo)
    {
        if (_drag != null || !(redo ? Redo : Undo).TryPop(out var change)) return;
        (redo ? Undo : Redo).Push(change);
        Apply(change, redo);
    }

    [JSExport]
    public static bool EditTiming(int index, int start, int duration)
    {
        if (_drag != null || index < 0 || index >= Rows.Count || start < 0 ||
            duration < OriginalTimeCodeDrag.MinDuration.TotalMilliseconds || (long)start + duration > 86400000)
            return false;
        var cue = Rows[index];
        var gap = _rules.MinimumMillisecondsBetweenLines;
        if (index > 0 && start < Math.Min(cue.Start, Rows[index - 1].End + gap)) return false;
        if (index + 1 < Rows.Count)
        {
            // Existing overlaps may remain, but the start times must stay in row order.
            var nextStart = Rows[index + 1].Start;
            if (start > nextStart || start + duration > Math.Max(cue.End, nextStart - gap)) return false;
        }
        Commit(new Edit(index, cue, cue with { Start = start, End = start + duration }));
        return true;
    }

    [JSExport]
    public static void EditText(int index, string text)
    {
        text = text.Trim();
        if (_drag != null || index < 0 || index >= Rows.Count || text.Length == 0 || Rows[index].Text == text) return;
        Commit(new Edit(index, Rows[index], Rows[index] with { Text = text, Source = text }));
    }

    [JSExport]
    public static void DeleteCue(int index)
    {
        if (_drag == null && index >= 0 && index < Rows.Count) Commit(new Edit(index, Rows[index], null));
    }

    [JSExport]
    public static bool SplitCue(int index, int caret, double seconds)
    {
        if (_drag != null || index < 0 || index >= Rows.Count) return false;
        var cue = Rows[index];
        var gap = _rules.MinimumMillisecondsBetweenLines;
        var minimum = (int)OriginalTimeCodeDrag.MinDuration.TotalMilliseconds;
        var available = cue.End - cue.Start - gap;
        if (available < 2 * minimum) return false;
        if (caret <= 0 || caret >= cue.Text.Length)
        {
            caret = Enumerable.Range(1, cue.Text.Length - 1).Where(i => char.IsWhiteSpace(cue.Text[i]))
                .OrderBy(i => Math.Abs(i - cue.Text.Length / 2)).FirstOrDefault();
        }
        if (caret == 0 || char.IsLowSurrogate(cue.Text[caret])) return false;
        var left = cue.Text[..caret].Trim();
        var right = cue.Text[caret..].Trim();
        if (left.Length == 0 || right.Length == 0) return false;
        var time = (int)Math.Round(seconds * 1000);
        if (time < cue.Start + minimum || time > cue.End - gap - minimum)
            time = cue.Start + Math.Clamp((int)(available * ((double)caret / cue.Text.Length)), minimum, available - minimum);
        if (index + 1 < Rows.Count && time + gap >= Rows[index + 1].Start) return false;
        Commit(new Edit(index, cue, cue with { End = time, Text = left, Source = left }),
            new Edit(index + 1, null, new Cue(index + 2, time + gap, cue.End, right, right)));
        return true;
    }

    [JSExport]
    public static void MergeNext(int index)
    {
        if (_drag != null || index < 0 || index + 1 >= Rows.Count) return;
        var first = Rows[index];
        var next = Rows[index + 1];
        var combined = first with
        {
            Text = first.Text + "\n" + next.Text,
            Source = first.Source + "\n" + next.Source,
            Marked = first.Marked || next.Marked,
            End = Math.Max(first.End, next.End)
        };
        Commit(new Edit(index, first, combined), new Edit(index + 1, next, null));
    }

    [JSExport]
    public static void ToggleBookmark(int index)
    {
        if (_drag != null || index < 0 || index >= Rows.Count) return;
        var cue = Rows[index];
        Commit(new Edit(index, cue, cue with { Marked = !cue.Marked }));
    }

    [JSExport]
    public static int[] Bookmarks() => Rows.Where(c => c.Marked).Select(c => c.Number - 1).ToArray();

    [JSExport]
    public static bool InsertAdjacent(int index, bool before, double duration)
    {
        if (_drag != null || index < 0 || index >= Rows.Count) return false;
        var slot = before ? index : index + 1;
        var gap = _rules.MinimumMillisecondsBetweenLines;
        var start = 0;
        for (var i = 0; i < slot; i++) start = Math.Max(start, Rows[i].End + gap);
        var end = (int)Math.Floor(duration * 1000);
        if (slot < Rows.Count) end = Math.Min(end, Rows[slot].Start - gap);
        if (end - start < OriginalTimeCodeDrag.MinDuration.TotalMilliseconds) return false;
        var length = Math.Clamp(2000, _rules.SubtitleMinimumDisplayMilliseconds, _rules.SubtitleMaximumDisplayMilliseconds);
        if (before) start = Math.Max(start, end - length);
        else end = Math.Min(end, start + length);
        InsertCue(slot, start, end);
        return true;
    }

    [JSExport]
    public static bool Duplicate(int index, double duration)
    {
        if (_drag != null || index < 0 || index >= Rows.Count) return false;
        var source = Rows[index];
        var gap = _rules.MinimumMillisecondsBetweenLines;
        var start = source.End + gap;
        var end = Math.Min((int)Math.Floor(duration * 1000), start + source.End - source.Start);
        if (index + 1 < Rows.Count) end = Math.Min(end, Rows[index + 1].Start - gap);
        if (end - start < OriginalTimeCodeDrag.MinDuration.TotalMilliseconds) return false;
        Commit(new Edit(index + 1, null, source with { Marked = false, Number = index + 2, Start = start, End = end }));
        return true;
    }

    [JSExport]
    public static bool AddCue(double seconds, double duration)
    {
        if (_drag != null) return false;
        int start = (int)Math.Round(seconds * 1000);
        var index = 0;
        while (index < Rows.Count && Rows[index].Start <= start)
        {
            start = Math.Max(start, Rows[index].End);
            index++;
        }
        var gap = _rules.MinimumMillisecondsBetweenLines;
        if (index > 0) start = Math.Max(start, Rows[index - 1].End + gap);
        var length = Math.Clamp(2000, _rules.SubtitleMinimumDisplayMilliseconds, _rules.SubtitleMaximumDisplayMilliseconds);
        var end = Math.Min((int)Math.Floor(duration * 1000), start + length);
        if (index < Rows.Count) end = Math.Min(end, Rows[index].Start - gap);
        if (end - start < OriginalTimeCodeDrag.MinDuration.TotalMilliseconds) return false;
        InsertCue(index, start, end);
        return true;
    }

    private static void InsertCue(int index, int start, int end) =>
        Commit(new Edit(index, null, new Cue(index + 1, start, end, "New subtitle", "New subtitle")));

    // Bound the selection to the empty interval containing the initial press, in either direction.
    [JSExport]
    public static bool DrawCue(double anchor, double pointer, double duration, bool commit)
    {
        Timeline.PreviewRange(0, 0);
        if (_drag != null || duration <= 0) return false;
        int first = (int)Math.Round(anchor * 1000), last = (int)Math.Round(pointer * 1000);
        int left = 0, right = (int)Math.Floor(duration * 1000);
        var gap = _rules.MinimumMillisecondsBetweenLines;
        var index = 0;
        while (index < Rows.Count && Rows[index].Start <= first)
        {
            if (Rows[index].End > first) return false;
            left = Math.Max(left, Rows[index++].End + gap);
        }
        if (index < Rows.Count) right = Math.Min(right, Rows[index].Start - gap);
        var start = Math.Max(left, Math.Min(first, last));
        var end = Math.Min(right, Math.Max(first, last));
        if (!commit) Timeline.PreviewRange(start, end);
        if (end - start < OriginalTimeCodeDrag.MinDuration.TotalMilliseconds) return false;
        if (commit) InsertCue(index, start, end);
        return true;
    }

    [JSExport]
    public static void CancelDraw() => Timeline.PreviewRange(0, 0);

    private static Subtitle ToSubtitle()
    {
        var subtitle = new Subtitle();
        foreach (var cue in Rows)
            subtitle.Paragraphs.Add(new Paragraph(cue.Source, cue.Start, cue.End) { Number = cue.Number });
        return subtitle;
    }

    [JSExport]
    public static int[] DragTarget(double seconds, double tolerance)
    {
        var (index, part) = Timeline.DragTarget(seconds, tolerance);
        return [index, (int)part];
    }

    [JSExport]
    public static void Drag(int index, int part, double deltaSeconds, double duration)
    {
        if (index < 0 || index >= Rows.Count) return;
        _drag ??= new Edit(index, Rows[index], Rows[index]);
        if (_drag.Index != index) return;
        var row = _drag.Before!;
        var edge = (OriginalDragEdge)part;
        var gap = _rules.MinimumMillisecondsBetweenLines;
        var left = index == 0 ? 0 : Math.Min(row.Start, Rows[index - 1].End + gap);
        var right = (int)Math.Floor(duration * 1000);
        if (index + 1 < Rows.Count) right = Math.Min(right, Rows[index + 1].Start - gap);
        right = Math.Max(row.End, right);

        // Clamp the displacement as a unit so moving into a neighbour never trims the cue.
        var delta = Math.Round(deltaSeconds * 1000);
        if (edge != OriginalDragEdge.End) delta = Math.Max(delta, left - row.Start);
        if (edge != OriginalDragEdge.Start) delta = Math.Min(delta, right - row.End);
        if (edge == OriginalDragEdge.Start && index + 1 < Rows.Count)
            delta = Math.Min(delta, Rows[index + 1].Start - row.Start);
        var (start, end) = OriginalTimeCodeDrag.Apply(TimeSpan.FromMilliseconds(row.Start),
            TimeSpan.FromMilliseconds(row.End), TimeSpan.FromMilliseconds(delta), edge);
        // A short imported cue may need more space than the pointer has
        // travelled to meet the minimum. Wait until it can fit within the gap.
        var next = row with { Start = (int)start.TotalMilliseconds, End = (int)end.TotalMilliseconds };
        if (row.End - row.Start < OriginalTimeCodeDrag.MinDuration.TotalMilliseconds &&
            ((edge == OriginalDragEdge.Start && next.Start < row.Start + delta) ||
             (edge == OriginalDragEdge.End && next.End > row.End + delta)))
            next = row;
        if (next == _drag.After) return;
        _drag = _drag with { After = next };
        Replace(index, next);
    }

    // Move the out-point and following in-point by the same amount, preserving
    // their original gap even when the pointer hits either duration limit.
    [JSExport]
    public static void DragBoundary(int index, double deltaSeconds, double duration)
    {
        if (index < 0 || index + 1 >= Rows.Count || Rows[index].End > Rows[index + 1].Start) return;
        _drag ??= new Edit(index, Rows[index], Rows[index]);
        if (_drag.Index != index) return;
        _dragNext ??= new Edit(index + 1, Rows[index + 1], Rows[index + 1]);
        var left = _drag.Before!;
        var right = _dragNext.Before!;
        var minimum = (int)OriginalTimeCodeDrag.MinDuration.TotalMilliseconds;
        var lower = left.Start + minimum - left.End;
        var upper = Math.Min(right.End - minimum, (int)Math.Floor(duration * 1000)) - right.Start;
        if (index + 2 < Rows.Count) upper = Math.Min(upper, Rows[index + 2].Start - right.Start);
        // Zero must remain reachable even for imported cues that start outside
        // the video or are already too short. Never move against the pointer.
        var delta = (int)Math.Round(deltaSeconds * 1000);
        if ((lower > 0 && delta < lower) || (upper < 0 && delta > upper) || lower > upper)
            delta = 0;
        else
            delta = Math.Clamp(delta, lower, upper);
        var first = left with { End = left.End + delta };
        if (first == _drag.After) return;
        var second = right with { Start = right.Start + delta };
        _drag = _drag with { After = first };
        _dragNext = _dragNext with { After = second };
        Replace(index + 1, second);
        Replace(index, first);
    }

    [JSExport]
    public static void FinishDrag(bool cancel)
    {
        if (_drag is not { } edit) return;
        var next = _dragNext;
        _drag = _dragNext = null;
        if (cancel)
        {
            if (next != null) Replace(next.Index, next.Before!);
            Replace(edit.Index, edit.Before!);
        }
        else if (next == null) Commit(edit);
        else if (edit.Before != edit.After) Commit(edit, next);
    }
}
