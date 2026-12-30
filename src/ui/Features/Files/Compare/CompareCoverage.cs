using System.Collections.Generic;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Files.Compare;

/// <summary>
/// Find rows containing time covered by only one subtitle. Compare whole tracks so a
/// sentence split into two lines on the other side does not look like missing speech.
/// </summary>
internal static class CompareCoverage
{
    internal static HashSet<int> FindGaps(IReadOnlyList<CompareItem> left, IReadOnlyList<CompareItem> right, int toleranceMs)
    {
        var gaps = new HashSet<int>();
        var current = Cues(left);
        var reference = Cues(right);
        Collect(current, reference);
        Collect(reference, current);
        return gaps;

        void Collect(Cue[] source, Cue[] other)
        {
            // Sweep in start order. Before testing a cue, extend coverage through
            // every touching or overlapping interval, including nested ones.
            var next = 0;
            var coveredUntil = double.NegativeInfinity;
            foreach (var cue in source)
            {
                while (next < other.Length && other[next].Start - toleranceMs <= System.Math.Max(cue.Start, coveredUntil))
                {
                    coveredUntil = System.Math.Max(coveredUntil, other[next].End + toleranceMs);
                    next++;
                }

                if (cue.End > coveredUntil)
                {
                    gaps.Add(cue.Row);
                }
            }
        }
    }

    private readonly record struct Cue(int Row, double Start, double End);

    private static Cue[] Cues(IReadOnlyList<CompareItem> items) =>
        items.Select((item, row) => (item, row))
            .Where(p => p.item.EndTime > p.item.StartTime && !string.IsNullOrWhiteSpace(p.item.Text))
            .Select(p => new Cue(p.row, p.item.StartTime.TotalMilliseconds, p.item.EndTime.TotalMilliseconds))
            .OrderBy(p => p.Start)
            .ToArray();
}
