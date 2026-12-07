using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Svg.Skia;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nikse.SubtitleEdit.Logic.Plugins;

/// <summary>
/// Toolbar icons for plugins: one of the theme's generic plugin icons (Themes/&lt;theme&gt;/Plugin*.svg,
/// so they follow the theme like the built-in buttons) or the plugin's own "icon" file.
/// </summary>
public static class PluginToolbarIcons
{
    /// <summary>Stored choice meaning the plugin's own icon from plugin.json.</summary>
    public const string Custom = "Custom";

    public const string Default = "PluginPuzzle";

    public static readonly IReadOnlyList<string> BuiltIn =
    [
        "PluginPuzzle",
        "PluginBolt",
        "PluginWand",
        "PluginCube",
        "PluginFlask",
        "PluginMusic",
        "PluginImport",
        "PluginExport",
        "PluginText",
        "PluginGlobe",
        "PluginScissors",
        "PluginClock",
    ];

    /// <summary>
    /// Full path of the plugin's own icon (PNG or SVG inside its folder), or null when it has
    /// none, the file is missing, or the path points outside the plugin folder.
    /// </summary>
    public static string? GetCustomIconPath(InstalledPlugin plugin)
    {
        var icon = plugin.Manifest.Icon;
        if (string.IsNullOrWhiteSpace(icon))
        {
            return null;
        }

        try
        {
            var folder = Path.GetFullPath(plugin.FolderPath);
            var path = Path.GetFullPath(Path.Combine(folder, icon));
            var folderWithSeparator = folder.EndsWith(Path.DirectorySeparatorChar) ? folder : folder + Path.DirectorySeparatorChar;
            if (!path.StartsWith(folderWithSeparator, StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
            {
                return null;
            }

            var extension = Path.GetExtension(path).ToLowerInvariant();
            return extension is ".png" or ".svg" ? path : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// The icon to show for a plugin: the user's choice when still valid, else the plugin's own
    /// icon, else <see cref="Default"/>.
    /// </summary>
    public static string GetIconName(InstalledPlugin plugin, IReadOnlyDictionary<string, string> savedIcons)
    {
        var hasCustom = GetCustomIconPath(plugin) != null;
        if (savedIcons.TryGetValue(plugin.Manifest.Name, out var saved))
        {
            if (saved == Custom && hasCustom)
            {
                return Custom;
            }

            if (BuiltIn.Contains(saved))
            {
                return saved;
            }
        }

        return hasCustom ? Custom : Default;
    }

    public static Image MakeImage(InstalledPlugin plugin, string iconName)
    {
        if (iconName == Custom)
        {
            var path = GetCustomIconPath(plugin);
            if (path != null)
            {
                try
                {
                    return new Image
                    {
                        Source = LoadFile(path),
                        Stretch = Stretch.Uniform,
                        Width = ThemeIcon.LayoutSize,
                        Height = ThemeIcon.LayoutSize,
                    };
                }
                catch (Exception e)
                {
                    Se.LogError(e, $"Could not load icon \"{path}\" of plugin \"{plugin.Manifest.Name}\"");
                }
            }

            iconName = Default;
        }

        return InitToolbar.MakeImage(BuiltIn.Contains(iconName) ? iconName : Default);
    }

    private static IImage LoadFile(string path)
    {
        if (path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
        {
            using var stream = File.OpenRead(path);
            return new SvgImage { Source = SvgSource.LoadFromStream(stream) };
        }

        return new Bitmap(path);
    }
}
