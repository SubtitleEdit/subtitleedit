using Nikse.SubtitleEdit.Features.Ocr;
using Nikse.SubtitleEdit.Features.Ocr.Download;
using Nikse.SubtitleEdit.Features.Ocr.Engines;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.LlamaCpp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.VideoOcr;

// The Paddle poller calls Report serially. Consume results inline: Progress<T> would post
// them asynchronously, so the second pass could start before the retry list was complete.
internal sealed class VideoOcrPaddleBatch(
    IReadOnlyList<VideoOcrFrameGroup> groups,
    bool hybrid,
    Action reportProgress,
    Action<VideoOcrFrameGroup> addPreviewLine) : IProgress<PaddleOcrBatchProgress>
{
    internal static OcrEngineType PaddleEngine => OperatingSystem.IsMacOS()
        ? OcrEngineType.PaddleOcrPython : OcrEngineType.PaddleOcrStandalone;

    internal static LlamaCppModel GlmModel { get; } =
        LlamaCppServerManager.OcrModels.Single(m => m.FileName == "GLM-OCR-Q8_0.gguf");

    // The dot covers the files SE manages. Check the user-installed Python command
    // separately on launch, since finding it can involve a recursive directory scan.
    internal static bool HasLocalFiles =>
        (OperatingSystem.IsMacOS() ? Directory.Exists(Se.PaddleOcrModelsFolder) : PaddleOcrInstallHelper.IsStandaloneInstalled()) &&
        LlamaCppServerManager.IsEngineInstalled() && LlamaCppServerManager.IsModelInstalled(GlmModel);

    private readonly List<VideoOcrFrameGroup> _retries = new();
    public bool HasRetries => _retries.Count > 0;

    public void Report(PaddleOcrBatchProgress result)
    {
        var group = groups[result.Index];
        group.Text = VideoOcrLineBuilder.CleanOcrResult(result.Text);
        group.Confidence = result.Confidence;
        if (hybrid && group.Text.Length > 0 && (result.LowestConfidence < 0.95 || group.Text.Length <= 3))
        {
            _retries.Add(group);
            return;
        }

        Complete(group);
    }

    public async Task<Exception?> RetryAsync(Func<VideoOcrFrameGroup, Task<string>> recognize, CancellationToken cancellationToken)
    {
        Exception? failure = null;
        foreach (var group in _retries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (failure == null)
            {
                try
                {
                    var text = await recognize(group);
                    cancellationToken.ThrowIfCancellationRequested();
                    group.Text = VideoOcrLineBuilder.CleanOcrResult(text);
                    group.Confidence = 1; // GLM has no score. Do not weight its text with Paddle's score.
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A broken server must not erase a whole scan. Keep the original text
                    // and score for this and all remaining retries, and warn once.
                    failure = ex;
                }
            }

            Complete(group);
        }

        return failure;
    }

    private void Complete(VideoOcrFrameGroup group)
    {
        reportProgress();
        addPreviewLine(group);
    }
}
