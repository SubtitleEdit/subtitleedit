using Nikse.SubtitleEdit.UiLogic.AutoTranslate;

namespace LibUiLogicTests.AutoTranslate;

public class OpenRouterTranslateModelTests
{
    private const string RetiredFreeModel = "baidu/ernie-5.5-flash-preview:free";

    [Fact]
    public void RetiredFreeModelUsesAvailableFreePreset()
    {
        var model = OpenRouterTranslate.ResolveModel(RetiredFreeModel, OpenRouterTranslate.DefaultUrl);
        Assert.EndsWith(":free", model);
        Assert.Contains(model, OpenRouterTranslate.Models);
    }

    [Fact]
    public void RetiredFreeModelIsPreservedOnCustomHost()
    {
        Assert.Equal(RetiredFreeModel, OpenRouterTranslate.ResolveModel(RetiredFreeModel, "https://openrouter.ai.example.org"));
    }
}
