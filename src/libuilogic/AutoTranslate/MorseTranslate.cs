using Nikse.SubtitleEdit.Core.Settings;

namespace Nikse.SubtitleEdit.UiLogic.AutoTranslate;

public sealed class MorseTranslate : OpenAiCompatibleTranslate
{
    public const string ChatCompletionsUrl = "https://inference.trymorse.ai/v1/chat/completions";
    public const string ModelsUrl = "https://inference.trymorse.ai/v1/models";
    public const string DefaultModel = "z-ai/glm-5.3-flash-uncensored";

    public override string Name => "Morse";
    public override string Url => "https://trymorse.ai/inference/docs";

    public string MorseApiKey { get; set; } = string.Empty;
    public string MorseModel { get; set; } = DefaultModel;

    protected override string Endpoint => ChatCompletionsUrl;
    protected override string ApiKey => MorseApiKey;
    protected override string Model => MorseModel;
    protected override string Prompt { get; } = new ToolsSettings().OpenAiCompatibleTranslatePrompt;
    protected override bool TryDisableThinking => false;
}
