using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests;

public class FreshSettingsTests
{
    [Fact]
    public void Dispose_RestoresOriginalObjectsAndSettingsFileAfterAnException()
    {
        var original = Se.Settings;
        var tools = Configuration.Settings.Tools;
        var path = Se.GetSettingsFilePath();
        void RunWithTemporarySettings()
        {
            using var scope = new FreshSettings();
            Assert.NotSame(original.General.WindowPositions, Se.Settings.General.WindowPositions);
            Assert.NotSame(tools, Configuration.Settings.Tools);
            Assert.NotEqual(path, Se.GetSettingsFilePath());
            throw new InvalidOperationException("test failure");
        }

        Assert.Equal("test failure", Assert.Throws<InvalidOperationException>(RunWithTemporarySettings).Message);
        Assert.Same(original, Se.Settings);
        Assert.Same(tools, Configuration.Settings.Tools);
        Assert.Equal(path, Se.GetSettingsFilePath());
    }
}
