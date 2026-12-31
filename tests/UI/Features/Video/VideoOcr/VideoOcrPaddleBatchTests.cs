using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Ocr.Engines;
using Nikse.SubtitleEdit.Features.Video.VideoOcr;
using System.Text.Json;

namespace UITests.Features.Video.VideoOcr;

public class VideoOcrPaddleBatchTests
{
    [Fact]
    public void StandalonePaddlePublishesTheResultBeforeReportReturns()
    {
        var groups = new[] { new VideoOcrFrameGroup(), new VideoOcrFrameGroup() };
        var done = 0;
        var previews = new List<string>();
        var progress = new VideoOcrViewModel.StandalonePaddleProgress(groups, () => done++, g => previews.Add(g.Text));
        progress.Report(new() { Index = 1, Text = "**Ja**", Confidence = 0.75 });
        Assert.Equal("Ja", Assert.Single(previews));
        Assert.Equal(0.75, groups[1].Confidence);
        Assert.Empty(groups[0].Text);
        Assert.Equal(1, done);
    }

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
        Assert.Equal("PaddleOCR-VL-1.8-GGUF.gguf", VideoOcrPaddleBatch.PaddleModel.FileName);
        Assert.NotNull(VideoOcrPaddleBatch.PaddleModel.MmprojFileName);
        Assert.Equal("GLM-OCR-Q8_0.gguf", VideoOcrPaddleBatch.GlmModel.FileName);
        Assert.NotNull(VideoOcrPaddleBatch.GlmModel.MmprojFileName);
    }

    [Theory]
    [InlineData("", 0.0, false)]
    [InlineData("  ", 0.1, false)]
    [InlineData("Ja.", 1.0, true)]
    [InlineData("Nee!", 0.95, false)]
    [InlineData("Four", 0.9499, true)]
    [InlineData("Long subtitle", 0.99, false)]
    [InlineData("Long subtitle", null, false)]
    [InlineData("Ja.", null, true)]
    public void HybridRetriesOnlyShortOrUncertainText(string text, double? score, bool expected)
    {
        var batch = new VideoOcrPaddleBatch(() => { }, _ => { });
        batch.Report(new(), text, score);
        Assert.Equal(expected, batch.HasRetries);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"logprobs\":null}")]
    [InlineData("{\"logprobs\":{\"content\":[]}}")]
    public void MissingTokenScoresAreUnknown(string json)
    {
        using var doc = JsonDocument.Parse(json);
        Assert.Null(LlamaCppOcr.ReadTokenScore(doc.RootElement));
    }

    [Fact]
    public async Task LowTokenScoreTriggersRetryOnTheOriginalFrame()
    {
        var group = new VideoOcrFrameGroup { RepresentativeFileName = "original.jpg" };
        var done = 0;
        var previews = new List<string>();
        var batch = new VideoOcrPaddleBatch(() => done++, g => previews.Add(g.Text));
        using var doc = JsonDocument.Parse("""{"logprobs":{"content":[{"logprob":0},{"logprob":-0.2}]}}""");
        var score = LlamaCppOcr.ReadTokenScore(doc.RootElement);
        Assert.Equal(Math.Exp(-0.1), score!.Value, 6);
        batch.Report(group, "First\nSecond", score);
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
        var batch = new VideoOcrPaddleBatch(() => done++, _ => { });
        batch.Report(groups[1], "V", 0.5);
        batch.Report(groups[0], "Keep this.", 0.98);
        await batch.RetryAsync(_ => Task.FromResult(""), CancellationToken.None);
        Assert.Equal("Keep this.", groups[0].Text);
        Assert.Equal(1, groups[0].Confidence);
        Assert.Empty(groups[1].Text);
        Assert.Equal(2, done);
    }

    [Fact]
    public async Task FailedRetryKeepsCorrectedAndPendingResultsAndStopsCallingGlm()
    {
        var groups = Enumerable.Range(0, 3).Select(_ => new VideoOcrFrameGroup()).ToArray();
        var previews = new List<string>();
        var batch = new VideoOcrPaddleBatch(() => { }, g => previews.Add(g.Text));
        for (var i = 0; i < groups.Length; i++)
        {
            batch.Report(groups[i], $"A{i}", 0.8);
        }

        var calls = 0;
        var error = await batch.RetryAsync(_ => ++calls == 1
            ? Task.FromResult("Corrected") : throw new TimeoutException(), CancellationToken.None);

        Assert.IsType<TimeoutException>(error);
        Assert.Equal(2, calls);
        Assert.Equal(new[] { "Corrected", "A1", "A2" }, previews);
    }

    [Fact]
    public async Task CancellationDoesNotPublishPendingRetry()
    {
        var batch = new VideoOcrPaddleBatch(() => Assert.Fail(), _ => Assert.Fail());
        batch.Report(new(), "Ja", 1);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            batch.RetryAsync(_ => throw new InvalidOperationException(), new CancellationToken(true)));
    }
}
