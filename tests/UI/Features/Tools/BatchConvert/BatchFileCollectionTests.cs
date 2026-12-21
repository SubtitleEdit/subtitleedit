using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using Nikse.SubtitleEdit.UiLogic.BatchConvert;
using System.Collections.Specialized;

namespace UITests.Features.Tools.BatchConvert;

public class BatchFileCollectionTests : TestWithFreshSettings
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

    [AvaloniaFact]
    public async Task RemoveSelectedFiles_GridSelectsOnlyTheFirstGapAfterReset()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        using var provider = services.BuildServiceProvider();
        var vm = provider.GetRequiredService<BatchConvertViewModel>();
        var window = new BatchConvertWindow(vm);
        var prompt = Se.Settings.General.PromptBeforeDelete;
        try
        {
            Se.Settings.General.PromptBeforeDelete = false;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var items = Enumerable.Range(0, 5).Select(i => new BatchConvertItem { FileName = $"{i}.srt" }).ToArray();
            foreach (var item in items)
            {
                vm.BatchItems.Add(item);
            }

            vm.FileGrid.SelectedItem = items[3];
            vm.FileGrid.SelectedItems!.Add(items[1]);
            await vm.RemoveSelectedFilesCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(3, vm.BatchItems.Count);
            Assert.Same(items[2], vm.SelectedBatchItem);
            Assert.Same(items[2], Assert.Single(vm.FileGrid.SelectedItems!.Cast<BatchConvertItem>()));
        }
        finally
        {
            Se.Settings.General.PromptBeforeDelete = prompt;
            window.Close();
        }
    }
}
