using Nikse.SubtitleEdit.Core.Settings;
using System.Net.Http.Headers;
using System.Reflection;

namespace Nikse.SubtitleEdit.UiLogic.AutoTranslate;

public sealed class OpenCodeGoTranslate : OpenAiCompatibleTranslate
{
    public const string ChatCompletionsUrl = "https://opencode.ai/inference/go/openai/v1/chat/completions";
    public const string ModelsUrl = "https://opencode.ai/inference/go/v1/models";
    public const string DefaultModel = "glm-5.3-flash";

    public override string Name => "OpenCode Go";
    public override string Url => "https://opencode.ai/docs/console/go/";

    public string GoApiKey { get; set; } = string.Empty;
    public string GoModel { get; set; } = DefaultModel;

    protected override string Endpoint => ChatCompletionsUrl;
    protected override string ApiKey => GoApiKey;
    protected override string Model => GoModel;
    protected override string Prompt { get; } = new ToolsSettings().OpenAiCompatibleTranslatePrompt;
    protected override bool TryDisableThinking => false;

    protected override void ConfigureRequestHeaders(HttpRequestHeaders headers)
    {
        // Initialize creates a new client for each translation run.
        headers.Add("x-opencode-session", "ses_" + Guid.NewGuid().ToString("N"));
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown";
        headers.UserAgent.Add(new ProductInfoHeaderValue("SubtitleEdit", version));
    }
}
