using System.Runtime.InteropServices.JavaScript;
using System.Text.RegularExpressions;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;

public sealed partial class App
{
    private static Edit[] _preview = [];
    private static int _from, _through;

    [JSExport]
    public static void SetToolRange(int first, int last)
    {
        _preview = [];
        if (first < 1 || last < first || last > Rows.Count)
            throw new ArgumentException("Choose a valid range of cue numbers.");
        _from = first - 1;
        _through = last - 1;
    }

    [JSExport]
    public static string[] PreviewShift(int milliseconds)
    {
        _preview = [];
        if (Rows.Count == 0 || milliseconds == 0) return [];
        if (Rows[_from].Start + milliseconds < 0)
            throw new ArgumentException($"The first selected cue can move earlier by at most {Rows[_from].Start} ms.");
        if ((long)Rows[_through].End + milliseconds > 86400000)
            throw new ArgumentException($"The last selected cue can move later by at most {86400000 - Rows[_through].End} ms.");
        var copy = ToSubtitle();
        for (var i = _from; i <= _through; i++)
        {
            copy.Paragraphs[i].StartTime.TotalMilliseconds += milliseconds;
            copy.Paragraphs[i].EndTime.TotalMilliseconds += milliseconds;
        }
        return Preview(copy);
    }

    private static void ConfigureTools()
    {
        var general = Configuration.Settings.General;
        general.SubtitleLineMaximumLength = _rules.SubtitleLineMaximumLength;
        general.MaxNumberOfLines = _rules.MaxNumberOfLines;
        general.MergeLinesShorterThan = Math.Min(33, _rules.SubtitleLineMaximumLength);
        general.SubtitleMaximumCharactersPerSeconds = (double)_rules.SubtitleMaximumCharactersPerSeconds;
        general.SubtitleOptimalCharactersPerSeconds = (double)_rules.SubtitleOptimalCharactersPerSeconds;
        general.SubtitleMaximumWordsPerMinute = (double)_rules.SubtitleMaximumWordsPerMinute;
        general.SubtitleMinimumDisplayMilliseconds = _rules.SubtitleMinimumDisplayMilliseconds;
        general.SubtitleMaximumDisplayMilliseconds = _rules.SubtitleMaximumDisplayMilliseconds;
        general.MinimumMillisecondsBetweenLines = _rules.MinimumMillisecondsBetweenLines;
        general.CpsLineLengthStrategy = _counter.GetType().Name;
    }

    [JSExport]
    public static string[] PreviewConversion(double from, double to)
    {
        _preview = [];
        if (!double.IsFinite(from) || !double.IsFinite(to) || from is < 1 or > 240 || to is < 1 or > 240)
            throw new ArgumentException("Enter frame rates between 1 and 240.");
        var copy = ToSubtitle();
        copy.ChangeFrameRateWholeMilliseconds(from, to);
        for (var i = _from; i <= _through; i++)
        {
            if (copy.Paragraphs[i].EndTime.TotalMilliseconds > 86400000)
                throw new ArgumentException("The new timing exceeds 24 hours.");
        }
        return Preview(copy);
    }

    [JSExport]
    public static string[] PreviewTextTool(string mode, string casing)
    {
        _preview = [];
        ConfigureTools();
        var copy = ToSubtitle();
        var maxLength = _rules.SubtitleLineMaximumLength;
        foreach (var p in copy.Paragraphs)
        {
            var next = mode switch
            {
                "balance" when _rules.MaxNumberOfLines == 1 => Utilities.UnbreakLine(p.Text),
                "balance" => Utilities.AutoBreakLine(Utilities.UnbreakLine(p.Text), maxLength, Math.Min(33, maxLength), "en"),
                "unbreak" => Utilities.UnbreakLine(p.Text),
                "strip" => HtmlUtil.RemoveHtmlTags(p.Text, true),
                "casing" => Regex.Replace(p.Text, @"<[^>]+>|&[\w#]+;|[\p{L}\p{M}]+", m =>
                    m.Value[0] is '<' or '&' ? m.Value :
                    casing == "upper" ? m.Value.ToUpperInvariant() : m.Value.ToLowerInvariant()),
                _ => throw new ArgumentException("Unknown text tool.")
            };
            if (PlainText(next).Length > 0) p.Text = next;
        }
        return Preview(copy);
    }

    [JSExport]
    public static string[] PreviewFixes(string options)
    {
        _preview = [];
        ConfigureTools();
        var copy = ToSubtitle();
        var enabled = options.Split(',').ToHashSet();
        var callbacks = new EmptyFixCallback();
        if (enabled.Contains("spaces")) new FixUnneededSpaces().Fix(copy, callbacks);
        if (enabled.Contains("missing")) new FixMissingSpaces().Fix(copy, callbacks);
        if (enabled.Contains("lines")) new FixLongLines().Fix(copy, callbacks);
        if (enabled.Contains("overlap")) new FixOverlappingDisplayTimes().Fix(copy, callbacks);
        if (enabled.Contains("short")) new FixShortDisplayTimes().Fix(copy, callbacks);
        if (enabled.Contains("long")) new FixLongDisplayTimes().Fix(copy, callbacks);
        if (enabled.Contains("gaps")) new FixShortGaps().Fix(copy, callbacks);
        return Preview(copy);
    }

    [JSExport]
    public static string[] PreviewDurations(string method, double value)
    {
        _preview = [];
        if (!double.IsFinite(value)) throw new ArgumentException("Enter a duration value.");
        var copy = ToSubtitle();
        for (var i = _from; i <= _through; i++)
        {
            var row = Rows[i];
            var length = row.End - row.Start;
            var target = method switch
            {
                "percent" => length * value / 100,
                "offset" => length + value,
                "fixed" => value,
                "reading" => Math.Clamp((double)_counter.CountCharacters(row.Text, true) * 1000d /
                    (double)_rules.SubtitleOptimalCharactersPerSeconds, _rules.SubtitleMinimumDisplayMilliseconds,
                    _rules.SubtitleMaximumDisplayMilliseconds),
                _ => throw new ArgumentException("Unknown duration method.")
            };
            var ceiling = i == Rows.Count - 1 ? 86400000 : Rows[i + 1].Start - _rules.MinimumMillisecondsBetweenLines;
            var end = row.Start + Math.Max(100, Math.Round(target));
            copy.Paragraphs[i].EndTime.TotalMilliseconds = Math.Min(end, Math.Max(ceiling, row.End));
        }
        return Preview(copy);
    }

    [JSExport]
    public static string[] PreviewTimingTool(string mode, int limit, double first, double last)
    {
        _preview = [];
        var copy = ToSubtitle();
        var removed = new HashSet<int>();
        var marked = new HashSet<int>();
        var gap = _rules.MinimumMillisecondsBetweenLines;
        var origin = Rows[_from].Start;
        var span = Rows[_through].Start - origin;
        if (mode == "sync" && (span <= 0 || !double.IsFinite(first) || !double.IsFinite(last) ||
            first < 0 || last <= first || last > 86400))
            throw new ArgumentException("Enter increasing target times for two distinct cue starts.");

        var previous = _from;
        for (var i = _from; i <= _through; i++)
        {
            var row = Rows[i];
            var p = copy.Paragraphs[i];
            var ceiling = i + 1 == Rows.Count ? 86400000 : Rows[i + 1].Start - gap;
            switch (mode)
            {
                case "limits":
                    var wanted = Math.Clamp(row.End - row.Start, _rules.SubtitleMinimumDisplayMilliseconds,
                        _rules.SubtitleMaximumDisplayMilliseconds);
                    p.EndTime.TotalMilliseconds = Math.Min(row.Start + wanted, Math.Max(row.End, ceiling));
                    break;
                case "minimumGap":
                    if (i + 1 < Rows.Count)
                    {
                        var latest = Rows[i + 1].Start - limit;
                        if (row.End > latest && latest >= row.Start + 100)
                            p.EndTime.TotalMilliseconds = latest;
                    }
                    break;
                case "bridge":
                    if (i + 1 < Rows.Count && ceiling > row.End && Rows[i + 1].Start - row.End <= limit)
                        p.EndTime.TotalMilliseconds = ceiling;
                    break;
                case "sync":
                    double Map(int ms) => 1000 * (first + (ms - origin) * (last - first) / span);
                    p.StartTime.TotalMilliseconds = Math.Round(Map(row.Start));
                    p.EndTime.TotalMilliseconds = Math.Round(Map(row.End));
                    if (p.EndTime.TotalMilliseconds > 86400000)
                        throw new ArgumentException("The new timing exceeds 24 hours.");
                    break;
                case "duplicates":
                    var prior = copy.Paragraphs[previous];
                    if (i > _from && row.Source == prior.Text && row.Start - prior.EndTime.TotalMilliseconds <= limit)
                    {
                        prior.EndTime.TotalMilliseconds = Math.Max(prior.EndTime.TotalMilliseconds, row.End);
                        if (row.Marked) marked.Add(previous);
                        removed.Add(i);
                    }
                    else previous = i;
                    break;
                case "descriptions":
                    var cleaned = Regex.Replace(row.Source, @"\[[^\[\]\r\n]+\]", "");
                    if (cleaned == row.Source) break;
                    p.Text = string.Join("\n", cleaned.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
                    if (PlainText(p.Text).Length == 0) removed.Add(i);
                    break;
            }
        }
        if (removed.Count == Rows.Count)
            throw new ArgumentException("This would remove every subtitle.");
        return Preview(copy, removed, marked);
    }

    private static string[] Preview(Subtitle copy, HashSet<int>? removed = null, HashSet<int>? marked = null)
    {
        var edits = new List<Edit>();
        var preview = new List<string>();
        for (var i = _from; i <= _through; i++)
        {
            var before = Rows[i];
            var p = copy.Paragraphs[i];
            var start = (int)Math.Round(p.StartTime.TotalMilliseconds);
            var end = (int)Math.Round(p.EndTime.TotalMilliseconds);
            var gap = _rules.MinimumMillisecondsBetweenLines;
            if (i == _from && i > 0 && start < Math.Min(before.Start, Rows[i - 1].End + gap) ||
                i == _through && i + 1 < Rows.Count &&
                (start > Rows[i + 1].Start || end > Math.Max(before.End, Rows[i + 1].Start - gap)))
                throw new InvalidOperationException("The selected range would run into a neighboring cue.");
            if (start < 0 || end <= start || (i > _from && start < copy.Paragraphs[i - 1].StartTime.TotalMilliseconds))
                throw new InvalidOperationException($"Cue {i + 1} would have invalid timing. Review the selected fixes.");
            Cue? after = removed?.Contains(i) == true ? null : before with { Marked = before.Marked || marked?.Contains(i) == true, Start = start, End = end, Source = p.Text, Text = PlainText(p.Text) };
            if (before == after) continue;
            edits.Add(new Edit(i, before, after));
            preview.Add($"#{i + 1}   {Format(start)} – {Format(end)}");
            preview.Add($"{Format(before.Start)} – {Format(before.End)}\n{before.Source}");
            preview.Add(after == null ? "Remove cue" : $"{Format(start)} – {Format(end)}\n{after.Source}");
        }
        // Delete from the bottom. Undo inserts in ascending order at the original indices.
        if (removed?.Count > 0) edits.Reverse();
        _preview = edits.ToArray();
        return preview.ToArray();
    }

    [JSExport]
    public static void ApplyPreview()
    {
        if (_drag == null && _preview.All(e => e.Index < Rows.Count && Rows[e.Index] == e.Before))
            Commit(_preview);
        _preview = [];
    }
}
