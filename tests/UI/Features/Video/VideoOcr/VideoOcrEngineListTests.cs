using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Ocr.Engines;
using Nikse.SubtitleEdit.Features.Video.VideoOcr;

namespace UITests.Features.Video.VideoOcr;

/// <summary>
/// Video OCR recommendations respect platform availability and exclude the Python engine.
/// </summary>
public class VideoOcrEngineListTests
{
    [Fact]
    public void Engines_DoNotOfferPaddlePython()
    {
        Assert.DoesNotContain(VideoOcrEngineItem.GetEngines(),
            engine => engine.EngineType == OcrEngineType.PaddleOcrPython);
    }

    [Fact]
    public void Engines_FollowRecommendationOrderForPlatform()
    {
        var expected = new List<OcrEngineType>();
        if (AppleVisionOcr.IsAvailable())
        {
            expected.Add(OcrEngineType.AppleVision);
        }

        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
        {
            expected.Add(OcrEngineType.PaddleOcrStandalone);
        }

        expected.Add(OcrEngineType.LlamaCpp);
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            expected.Add(OcrEngineType.PaddleGlmHybrid);
        }

        if (CrispEmbedEngine.CanBeDownloaded())
        {
            expected.Add(OcrEngineType.CrispEmbed);
        }

        expected.Add(OcrEngineType.Ollama);
        expected.Add(OcrEngineType.OpenAiCompatible);
        expected.Add(OcrEngineType.Glm);

        Assert.Equal(expected, VideoOcrEngineItem.GetEngines().Select(engine => engine.EngineType));
    }
}

/// <summary>
/// The video window offers only the CrispEmbed backends that measured well on burned-in
/// video, best first - not the full list the subtitle-bitmap OCR window shows.
/// </summary>
public class VideoOcrCrispEmbedBackendListTests
{
    [AvaloniaFact]
    public void CrispEmbedBackends_AreTheMeasuredVideoSet_BestFirst()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        using var provider = services.BuildServiceProvider();
        var viewModel = provider.GetRequiredService<VideoOcrViewModel>();

        Assert.Equal(new[] { "GLM-OCR", "DeepSeek-OCR-2", "PP-OCRv6" },
            viewModel.CrispEmbedBackends.Select(p => p.Name));
    }
}
