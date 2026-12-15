using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using Nikse.SubtitleEdit.UiLogic.BatchConvert;
using System.Collections.Specialized;

namespace UITests.Features.Tools.BatchConvert;

public class BatchFileCollectionTests
{
    [Fact]
    public void RemoveSelection_PreservesGridOrderAndFilteredOutTracks()
    {
        var items = Enumerable.Range(0, 6).Select(_ => new BatchConvertItem { FileName = "video.mkv" }).ToList();
        var visible = new BatchFileCollection { items[5], items[3], items[2], items[1], items[0] };
        var all = items.ToList();
        var events = new List<NotifyCollectionChangedAction>();
        visible.CollectionChanged += (_, e) => events.Add(e.Action);

        var next = visible.RemoveSelection(all, [items[1], items[3]]);

        Assert.Same(items[2], next);
        Assert.Equal([items[5], items[2], items[0]], visible);
        Assert.Equal([items[0], items[2], items[4], items[5]], all);
        Assert.Equal(NotifyCollectionChangedAction.Reset, Assert.Single(events));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RemoveSelection_AtEndSelectsLastSurvivorOrNull(int count)
    {
        var visible = new BatchFileCollection { new(), new(), new() };
        var all = visible.ToList();
        var expected = all.Take(3 - count).ToArray();

        var next = visible.RemoveSelection(all, all.TakeLast(count).ToList());

        Assert.Same(expected.LastOrDefault(), next);
        Assert.Equal(expected, visible);
        Assert.Equal(expected, all);
    }
}
