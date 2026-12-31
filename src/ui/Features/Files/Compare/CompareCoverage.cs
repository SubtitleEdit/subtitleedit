using System;
using System.Collections.Generic;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Files.Compare;

/// <summary>
/// Find rows containing time covered by only one subtitle. Compare whole tracks so a
/// sentence split into two lines on the other side does not look like missing speech.
/// </summary>
internal static class CompareCoverage
{
    internal static HashSet<int> FindGaps(IReadOnlyList<CompareItem> left, IReadOnlyList<CompareItem> right, int toleranceMs,
        Func<TimeSpan, TimeSpan, bool> isTimeSame)
    {
        var gaps = new HashSet<int>();
        var current = Cues(left);
        var reference = Cues(right);
        Collect(current, reference);
        Collect(reference, current);
        return gaps;

        bool Reaches(TimeSpan end, TimeSpan start) => end >= start || isTimeSame(end, start);

        // Across an internal pause, both edges contribute their tolerance.
        bool Touches(TimeSpan end, TimeSpan start) =>
            start.TotalMilliseconds - end.TotalMilliseconds <= 2.0 * toleranceMs || isTimeSame(end, start);

        void Collect(Cue[] source, Cue[] other)
        {
            // Sweep in start order. Before testing a cue, extend coverage through
            // every touching or overlapping interval, including nested ones.
            var next = 0;
            TimeSpan? coveredUntil = null;
            foreach (var cue in source)
            {
                while (next < other.Length)
                {
                    var candidate = other[next];
                    if (!Reaches(cue.Start, candidate.Start) &&
                        !(coveredUntil is { } end && Touches(end, candidate.Start)))
                    {
                        break;
                    }

                    if (coveredUntil == null || candidate.End > coveredUntil)
                    {
                        coveredUntil = candidate.End;
                    }

                    next++;
                }

                if (coveredUntil == null || !Reaches(coveredUntil.Value, cue.End))
                {
                    gaps.Add(cue.Row);
                }
            }
        }
    }

    private readonly record struct Cue(int Row, TimeSpan Start, TimeSpan End);

    private static Cue[] Cues(IReadOnlyList<CompareItem> items) =>
        items.Select((item, row) => (item, row))
            .Where(p => p.item.Line?.IsComment != true && p.item.EndTime > p.item.StartTime && !string.IsNullOrWhiteSpace(p.item.Text))
            .Select(p => new Cue(p.row, p.item.StartTime, p.item.EndTime))
            .OrderBy(p => p.Start)
            .ToArray();
}
