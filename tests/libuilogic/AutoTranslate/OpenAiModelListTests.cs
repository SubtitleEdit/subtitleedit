using Nikse.SubtitleEdit.UiLogic.AutoTranslate;
using Xunit;

namespace LibUiLogicTests.AutoTranslate;

public class OpenAiModelListTests
{
    [Fact]
    public void ParseModelIds_FiltersProviderModelTypesOnlyWhenRequested()
    {
        const string json = """
            {"data":[
                {"id":"chat-model","type":"chat"},
                {"id":"embedding-model","type":"embedding"},
                {"id":"decision-model","type":"decision"},
                {"id":"untyped-model"}
            ]}
            """;

        Assert.Equal(new[] { "chat-model" }, OpenAiModelList.ParseModelIds(json, modelType: "chat"));
        Assert.Equal(new[] { "chat-model", "embedding-model", "decision-model", "untyped-model" },
            OpenAiModelList.ParseModelIds(json));
    }
}
