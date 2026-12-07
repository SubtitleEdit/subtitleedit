using CommunityToolkit.Mvvm.ComponentModel;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Plugins;
using System.Collections.Generic;
using System.Linq;

namespace Nikse.SubtitleEdit.Features.Options.Settings;

/// <summary>
/// One enabled plugin in Options > Settings > Toolbar: whether it gets a toolbar button, and
/// which icon the button shows.
/// </summary>
public partial class PluginToolbarSettingItem : ObservableObject
{
    public InstalledPlugin Plugin { get; }
    public string Name => Plugin.DisplayName;
    public bool HasCustomIcon { get; }

    [ObservableProperty] private bool _isVisible;
    [ObservableProperty] private string _iconName = PluginToolbarIcons.Default;

    public PluginToolbarSettingItem(InstalledPlugin plugin)
    {
        Plugin = plugin;
        HasCustomIcon = PluginToolbarIcons.GetCustomIconPath(plugin) != null;
    }

    /// <summary>The icons offered in the picker: the theme's ten, then the plugin's own if it has one.</summary>
    public IReadOnlyList<string> IconChoices => HasCustomIcon
        ? PluginToolbarIcons.BuiltIn.Append(PluginToolbarIcons.Custom).ToList()
        : PluginToolbarIcons.BuiltIn;

    public void Load(SePlugins settings)
    {
        IsVisible = settings.ToolbarPluginNames.Contains(Plugin.Manifest.Name);
        IconName = PluginToolbarIcons.GetIconName(Plugin, settings.ToolbarIcons);
    }

    public void Save(SePlugins settings)
    {
        var name = Plugin.Manifest.Name;
        settings.ToolbarPluginNames.RemoveAll(p => p == name);
        if (IsVisible)
        {
            settings.ToolbarPluginNames.Add(name);
        }

        // Only a real choice is stored, so a plugin that ships its own icon in a later version
        // still gets it unless the user picked something else.
        var defaultIcon = HasCustomIcon ? PluginToolbarIcons.Custom : PluginToolbarIcons.Default;
        if (IconName == defaultIcon)
        {
            settings.ToolbarIcons.Remove(name);
        }
        else
        {
            settings.ToolbarIcons[name] = IconName;
        }
    }

    /// <summary>The enabled plugins, in Plugins-menu order.</summary>
    public static IReadOnlyList<PluginToolbarSettingItem> CreateItems(IEnumerable<InstalledPlugin> plugins, SePlugins settings)
    {
        return plugins
            .Where(p => !settings.DisabledPluginNames.Contains(p.Manifest.Name))
            .OrderBy(p => p.Manifest.Name)
            .Select(p => new PluginToolbarSettingItem(p))
            .ToList();
    }
}
