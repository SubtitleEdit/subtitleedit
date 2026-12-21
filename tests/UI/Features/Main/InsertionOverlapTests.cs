using System.Collections.ObjectModel;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;

namespace UITests.Features.Main;

public class InsertionOverlapTests
{
    [Fact]
    public void OverlapMatchesPairwiseCheckForSortedAndUnsortedTimings()
    {
        var random = new Random(42);
        for (var trial = 0; trial < 400; trial++)
        {
            var rows = Enumerable.Range(0, random.Next(12)).Select(_ =>
            {
                var start = random.Next(40);
                return new SubtitleLineViewModel
                {
                    StartTime = TimeSpan.FromMilliseconds(start),
                    EndTime = TimeSpan.FromMilliseconds(start + random.Next(5))
                };
            }).ToList();
            var incoming = Enumerable.Range(0, random.Next(1, 10)).Select(_ =>
            {
                var start = random.Next(40);
                return new Paragraph("", start, start + random.Next(5));
            }).ToList();
            if (trial % 2 == 0)
            {
                rows.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));
            }

            if (trial % 4 < 2)
            {
                incoming.Sort((a, b) => a.StartTime.TotalMilliseconds.CompareTo(b.StartTime.TotalMilliseconds));
            }

            var first = incoming[0].StartTime.TotalMilliseconds;
            var position = random.Next(40) + (trial % 3 == 0 ? 0.5 : 0);
            var expected = incoming.Any(p => rows.Any(r =>
                p.StartTime.TotalMilliseconds - first + position < r.EndTime.TotalMilliseconds &&
                p.EndTime.TotalMilliseconds - first + position > r.StartTime.TotalMilliseconds));
            Assert.Equal(expected, MainViewModel.HasInsertionOverlap(new ObservableCollection<SubtitleLineViewModel>(rows),
                incoming, first, position));
        }
    }
}
