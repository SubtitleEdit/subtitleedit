using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;

namespace Nikse.SubtitleEdit.Logic.Config;

public sealed class SeOpenAiAdvancedProfile
{
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public SeLlamaCppAdvanced Settings { get; set; } = new();
}
