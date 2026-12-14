using Nikse.SubtitleEdit.UiLogic.Ocr;

namespace Nikse.SubtitleEdit.Logic.Config;

// Shared by image and video OCR. Other OpenAI-compatible features may point at different hosts.
public record SeOpenAiCompatibleOcr
{
    public string Url { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    public string ApiKey { get; init; } = string.Empty;
    public string Prompt { get; init; } = SeOcrDefaults.LlamaCppOcrPrompt;
    public int TimeoutMinutes { get; init; } = 5;
}
