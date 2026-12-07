using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Plugins;

namespace UITests.Logic;

/// <summary>
/// Plugin toolbar buttons (discussion #17464): the icon is one of the theme's twelve Plugin* icons
/// or the plugin's own "icon" file, chosen per plugin in Options > Settings > Toolbar.
/// </summary>
public class PluginToolbarIconsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "se-plugin-icon-" + Guid.NewGuid().ToString("N"));

    public PluginToolbarIconsTests()
    {
        Directory.CreateDirectory(_folder);
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, true); } catch { /* best effort */ }
    }

    private InstalledPlugin MakePlugin(string? icon, string name = "Lyrics")
    {
        return new InstalledPlugin
        {
            Manifest = new PluginManifest { Name = name, Icon = icon },
            FolderPath = _folder,
            ManifestPath = Path.Combine(_folder, "plugin.json"),
        };
    }

    [Fact]
    public void CustomIconPath_ExistingPngInFolder()
    {
        File.WriteAllBytes(Path.Combine(_folder, "icon.png"), [1]);
        Assert.Equal(Path.Combine(_folder, "icon.png"), PluginToolbarIcons.GetCustomIconPath(MakePlugin("icon.png")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("missing.png")]
    [InlineData("icon.ico")]
    [InlineData("../outside.png")]
    public void CustomIconPath_NullWhenMissingUnsupportedOrOutside(string? icon)
    {
        File.WriteAllBytes(Path.Combine(_folder, "icon.ico"), [1]);
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(_folder)!, "outside.png"), [1]);
        Assert.Null(PluginToolbarIcons.GetCustomIconPath(MakePlugin(icon)));
    }

    [Fact]
    public void IconName_DefaultsToOwnIconThenPuzzle()
    {
        File.WriteAllBytes(Path.Combine(_folder, "icon.svg"), [1]);
        var empty = new Dictionary<string, string>();
        Assert.Equal(PluginToolbarIcons.Custom, PluginToolbarIcons.GetIconName(MakePlugin("icon.svg"), empty));
        Assert.Equal(PluginToolbarIcons.Default, PluginToolbarIcons.GetIconName(MakePlugin(null), empty));
    }

    [Fact]
    public void IconName_SavedChoiceWinsWhenValid()
    {
        var saved = new Dictionary<string, string> { ["Lyrics"] = "PluginMusic" };
        Assert.Equal("PluginMusic", PluginToolbarIcons.GetIconName(MakePlugin(null), saved));

        // "Custom" without an icon file, or an unknown name, falls back to the default.
        saved["Lyrics"] = PluginToolbarIcons.Custom;
        Assert.Equal(PluginToolbarIcons.Default, PluginToolbarIcons.GetIconName(MakePlugin(null), saved));
        saved["Lyrics"] = "NoSuchIcon";
        Assert.Equal(PluginToolbarIcons.Default, PluginToolbarIcons.GetIconName(MakePlugin(null), saved));
    }

    [Fact]
    public void BuiltInIcons_ExistInEveryTheme()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Themes", "Light")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var themes = Path.Combine(dir!.FullName, "Themes");
        foreach (var theme in Directory.GetDirectories(themes))
        {
            foreach (var icon in PluginToolbarIcons.BuiltIn)
            {
                Assert.True(File.Exists(Path.Combine(theme, icon + ".svg")), $"{theme}/{icon}.svg");
            }
        }
    }

    [Fact]
    public void SettingItem_SaveAndLoadRoundTrip()
    {
        var settings = new SePlugins();
        var item = new PluginToolbarSettingItem(MakePlugin(null)) { IsVisible = true, IconName = "PluginBolt" };
        item.Save(settings);
        Assert.Equal(["Lyrics"], settings.ToolbarPluginNames);
        Assert.Equal("PluginBolt", settings.ToolbarIcons["Lyrics"]);

        var loaded = new PluginToolbarSettingItem(MakePlugin(null));
        loaded.Load(settings);
        Assert.True(loaded.IsVisible);
        Assert.Equal("PluginBolt", loaded.IconName);

        // Hiding keeps the icon choice; choosing the default stores nothing.
        loaded.IsVisible = false;
        loaded.Save(settings);
        Assert.Empty(settings.ToolbarPluginNames);
        Assert.Equal("PluginBolt", settings.ToolbarIcons["Lyrics"]);
        loaded.IconName = PluginToolbarIcons.Default;
        loaded.Save(settings);
        Assert.False(settings.ToolbarIcons.ContainsKey("Lyrics"));
    }

    [Fact]
    public void SettingItems_SkipDisabledPlugins()
    {
        var settings = new SePlugins { DisabledPluginNames = ["Off"] };
        var items = PluginToolbarSettingItem.CreateItems([MakePlugin(null, "B"), MakePlugin(null, "Off"), MakePlugin(null, "A")], settings);
        Assert.Equal(["A", "B"], items.Select(p => p.Plugin.Manifest.Name));
    }
}
