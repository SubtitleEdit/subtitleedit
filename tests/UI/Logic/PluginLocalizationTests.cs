using Nikse.SubtitleEdit.Logic.Plugins;
using System.Text.Json;

namespace UITests.Logic;

public class PluginLocalizationTests
{
    [Fact]
    public void ReadsPublishedTranslationsAndFallsBackPerField()
    {
        const string json = """
            {
              "plugins": [
                {
                  "name": "Tight hyphen",
                  "description": "Original description",
                  "translations": {
                    "Japanese": { "name": "会話のハイフン後の空白を削除", "description": " " },
                    "French": { "description": "Supprime l’espace après le tiret." }
                  }
                },
                { "name": "Haxor" }
              ]
            }
            """;

        var index = JsonSerializer.Deserialize(json, PluginJsonContext.Default.PluginIndex)!;
        var plugin = index.Plugins[0];

        Assert.Equal("Tight hyphen", plugin.Name);
        Assert.Equal("会話のハイフン後の空白を削除", plugin.GetDisplayName("japanese"));
        Assert.Equal("Original description", plugin.GetDisplayDescription("Japanese", plugin.Description));
        Assert.Equal("Tight hyphen", plugin.GetDisplayName("French"));
        Assert.Equal("Supprime l’espace après le tiret.", plugin.GetDisplayDescription("French", plugin.Description));
        Assert.Equal("Tight hyphen", plugin.GetDisplayName(null));
        Assert.Equal("Haxor", index.Plugins[1].GetDisplayName("Japanese"));
    }
}
