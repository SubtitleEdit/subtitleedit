using Nikse.SubtitleEdit.UiLogic.AutoTranslate;

namespace LibUiLogicTests.AutoTranslate;

public class ChatGptTranslateModelTests
{
    [Theory]
    [InlineData("gpt-5", ChatGptTranslate.DefaultUrl)]
    [InlineData("gpt-5-mini-2025-08-07", "api.openai.com/v1")]
    [InlineData("gpt-5-nano", "")]
    [InlineData("o3", "https://API.OPENAI.COM")]
    [InlineData("o3-pro-2025-06-10", null)]
    public void RetiredModelOnOpenAiUsesDefault(string model, string? url)
    {
        Assert.Equal(ChatGptTranslate.DefaultModel, ChatGptTranslate.ResolveModel(model, url));
    }

    [Theory]
    [InlineData("gpt-5", "https://api.openai.com.example.org/v1")]
    [InlineData("o3", "https://example.org/api.openai.com")]
    [InlineData("gpt-oss-120b", "localhost:1234")]
    [InlineData("gpt-6.3-astra", ChatGptTranslate.DefaultUrl)]
    [InlineData("gpt-4.1-mini", ChatGptTranslate.DefaultUrl)]
    public void PreservesCustomAndSupportedModels(string model, string url)
    {
        Assert.Equal(model, ChatGptTranslate.ResolveModel(model, url));
    }
}
