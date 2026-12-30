using Nikse.SubtitleEdit.Logic.Config;
using System.Text.Json;

namespace UITests.Logic.Config;

public class LinuxWaylandSettingsTests
{
    [Fact]
    public void LinuxUseWayland_DefaultsOffAndPreservesOptIn()
    {
        var context = SeJsonContext.Default.Se;
        var existing = JsonSerializer.Deserialize("""{"General":{}}""", context);
        Assert.False(existing!.General.LinuxUseWayland);

        var enabled = JsonSerializer.Deserialize("""{"General":{"LinuxUseWayland":true}}""", context);
        var saved = JsonSerializer.Serialize(enabled!, context);
        Assert.True(JsonSerializer.Deserialize(saved, context)!.General.LinuxUseWayland);
    }
}
