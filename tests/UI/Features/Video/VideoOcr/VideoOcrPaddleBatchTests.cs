using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Ocr;
using Nikse.SubtitleEdit.Features.Ocr.Engines;
using Nikse.SubtitleEdit.Features.Video.VideoOcr;
using Nikse.SubtitleEdit.UiLogic.Ocr.Paddle;

namespace UITests.Features.Video.VideoOcr;

public class VideoOcrPaddleBatchTests
{
    [AvaloniaFact]
    public void HybridUsesPaddleLanguageAndFixedLocalGlmModel()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        using var provider = services.BuildServiceProvider();
        var vm = provider.GetRequiredService<VideoOcrViewModel>();
        vm.SelectedEngine = vm.Engines.Single(e => e.EngineType == OcrEngineType.LlamaCpp);
        var selected = vm.SelectedLlamaCppModel;
        vm.SelectedEngine = vm.Engines.Single(e => e.EngineType == OcrEngineType.PaddleGlmHybrid);
        Assert.True(vm.IsPaddleEngine);
        Assert.True(vm.IsHybridEngine);
        Assert.False(vm.IsLlamaCppEngine);
        Assert.Same(selected, vm.SelectedLlamaCppModel);
        Assert.Equal("GLM-OCR-Q8_0.gguf", VideoOcrPaddleBatch.GlmModel.FileName);
        Assert.NotNull(VideoOcrPaddleBatch.GlmModel.MmprojFileName);
    }

    [Theory]
    [InlineData("", 0, false)]
    [InlineData("  ", 0.1, false)]
    [InlineData("Ja.", 1, true)]
    [InlineData("Nee!", 0.95, false)]
    [InlineData("Four", 0.9499, true)]
    [InlineData("Long subtitle", 0.99, false)]
    public void HybridRetriesOnlyShortOrUncertainText(string text, double score, bool expected)
    {
        var batch = new VideoOcrPaddleBatch([new()], true, () => { }, _ => { });
        batch.Report(new PaddleOcrBatchProgress { Text = text, LowestConfidence = score });
        Assert.Equal(expected, batch.HasRetries);
    }

    [Fact]
    public async Task WeakRegionTriggersRetryEvenWhenAverageIsHigh()
    {
        var group = new VideoOcrFrameGroup { RepresentativeFileName = "original.jpg" };
        var done = 0;
        var previews = new List<string>();
        var batch = new VideoOcrPaddleBatch([group], true, () => done++, g => previews.Add(g.Text));
        var paddle = new PaddleOcr();
        paddle.InitializeForTest([new() { Index = 0, FileName = "masked.jpg" }], batch);
        paddle.CreatePoller(Path.GetTempPath());
        paddle.ReportResult(0,
        [
            new PaddleOcrTextRegion { Text = "First", Confidence = 1 },
            new PaddleOcrTextRegion { Text = "Second", Confidence = 0.93 },
        ]);

        Assert.True(group.Confidence > 0.95);
        Assert.True(batch.HasRetries);
        Assert.Empty(previews);
        Assert.Equal(0, done);
        await batch.RetryAsync(g =>
        {
            Assert.Equal("original.jpg", g.RepresentativeFileName);
            return Task.FromResult("First\nCorrected");
        }, CancellationToken.None);

        Assert.Equal(1, done);
        Assert.Equal("First\nCorrected", Assert.Single(previews));
        Assert.Equal(1, group.Confidence);
    }

    [Fact]
    public async Task EmptyGlmReadClearsFalsePositiveAndPreservesOtherGroups()
    {
        var groups = new[] { new VideoOcrFrameGroup(), new VideoOcrFrameGroup() };
        var done = 0;
        var batch = new VideoOcrPaddleBatch(groups, true, () => done++, _ => { });
        batch.Report(new() { Index = 1, Text = "V" });
        batch.Report(new() { Index = 0, Text = "Keep this.", Confidence = 0.98 });
        await batch.RetryAsync(_ => Task.FromResult(""), CancellationToken.None);
        Assert.Equal("Keep this.", groups[0].Text);
        Assert.Equal(0.98, groups[0].Confidence);
        Assert.Empty(groups[1].Text);
        Assert.Equal(2, done);
    }

    [Fact]
    public async Task FailedRetryKeepsCorrectedAndPendingResultsAndStopsCallingGlm()
    {
        var groups = Enumerable.Range(0, 3).Select(_ => new VideoOcrFrameGroup()).ToArray();
        var previews = new List<string>();
        var batch = new VideoOcrPaddleBatch(groups, true, () => { }, g => previews.Add(g.Text));
        for (var i = 0; i < groups.Length; i++)
        {
            batch.Report(new() { Index = i, Text = $"A{i}", Confidence = 0.8 });
        }

        var calls = 0;
        var error = await batch.RetryAsync(_ => ++calls == 1
            ? Task.FromResult("Corrected") : throw new TimeoutException(), CancellationToken.None);

        Assert.IsType<TimeoutException>(error);
        Assert.Equal(2, calls);
        Assert.Equal(new[] { "Corrected", "A1", "A2" }, previews);
        Assert.Equal(0.8, groups[1].Confidence);
    }

    [Fact]
    public async Task CancellationDoesNotPublishPendingRetry()
    {
        var batch = new VideoOcrPaddleBatch([new()], true, () => Assert.Fail(), _ => Assert.Fail());
        batch.Report(new() { Text = "Ja" });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            batch.RetryAsync(_ => throw new InvalidOperationException(), new CancellationToken(true)));
    }

    [Fact]
    public void StandalonePaddleDoesNotRetry()
    {
        var group = new VideoOcrFrameGroup();
        var batch = new VideoOcrPaddleBatch([group], false, () => { }, _ => { });
        batch.Report(new() { Text = "Ja", LowestConfidence = 0.4 });
        Assert.False(batch.HasRetries);
        Assert.Equal("Ja", group.Text);
    }
}
