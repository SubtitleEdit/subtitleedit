using Nikse.SubtitleEdit.UiLogic.LlamaCpp;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.VideoOcr;

internal sealed class VideoOcrPaddleBatch(Action reportProgress, Action<VideoOcrFrameGroup> addPreviewLine)
{
    internal static LlamaCppModel PaddleModel { get; } =
        LlamaCppServerManager.OcrModels.Single(m => m.FileName == "PaddleOCR-VL-1.8-GGUF.gguf");

    internal static LlamaCppModel GlmModel { get; } =
        LlamaCppServerManager.OcrModels.Single(m => m.FileName == "GLM-OCR-Q8_0.gguf");

    internal static bool HasLocalFiles => LlamaCppServerManager.IsEngineInstalled() &&
        LlamaCppServerManager.IsModelInstalled(PaddleModel) && LlamaCppServerManager.IsModelInstalled(GlmModel);

    private readonly List<VideoOcrFrameGroup> _retries = new();
    public bool HasRetries => _retries.Count > 0;

    public void Report(VideoOcrFrameGroup group, string text, double? score)
    {
        group.Text = VideoOcrLineBuilder.CleanOcrResult(text);
        if (group.Text.Length > 0 && (score < 0.95 || group.Text.Length <= 3))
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
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A broken server must not erase a whole scan. Keep the original text
                    // for this and all remaining retries, and warn once.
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
