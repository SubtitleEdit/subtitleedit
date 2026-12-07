using System.Text.Json;
using Nikse.SubtitleEdit.Logic.Plugins;

namespace UITests.Logic;

/// <summary>
/// "allowEmptySubtitle" lets an importer plugin run with no subtitle loaded (#17464);
/// it must default to false so existing plugins never receive an empty request.
/// </summary>
public class PluginManifestTests
{
    [Fact]
    public void AllowEmptySubtitle_DefaultsToFalse()
    {
        var manifest = JsonSerializer.Deserialize("{\"name\":\"X\"}", PluginJsonContext.Default.PluginManifest);
        Assert.NotNull(manifest);
        Assert.False(manifest!.AllowEmptySubtitle);
    }

    [Fact]
    public void AllowEmptySubtitle_ReadFromCamelCase()
    {
        var manifest = JsonSerializer.Deserialize("{\"name\":\"X\",\"allowEmptySubtitle\":true}", PluginJsonContext.Default.PluginManifest);
        Assert.NotNull(manifest);
        Assert.True(manifest!.AllowEmptySubtitle);
    }
}
