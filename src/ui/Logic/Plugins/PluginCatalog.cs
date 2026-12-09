using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Nikse.SubtitleEdit.Logic.Plugins;

public class PluginCatalog : IPluginCatalog
{
    public IReadOnlyList<InstalledPlugin> GetPlugins()
    {
        var result = new List<InstalledPlugin>();
        var root = Se.PluginsFolder;
        if (!Directory.Exists(root))
        {
            return result;
        }

        var indexEntries = ReadCachedIndex(root);
        foreach (var folder in Directory.EnumerateDirectories(root))
        {
            // Dot-folders are the installer's temp/backup folders and "Data" holds every
            // plugin's private data - neither is an installed plugin (nor may be removed as one).
            var folderName = Path.GetFileName(folder);
            if (folderName.StartsWith('.') ||
                folderName.Equals(Path.GetFileName(Se.PluginsDataFolder), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var manifestPath = Path.Combine(folder, PluginConstants.ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                continue;
            }

            try
            {
                using var stream = File.OpenRead(manifestPath);
                var manifest = JsonSerializer.Deserialize(stream, PluginJsonContext.Default.PluginManifest);
                if (manifest == null || string.IsNullOrWhiteSpace(manifest.Name))
                {
                    continue;
                }

                var usesDotnet = string.Equals(manifest.Runtime, PluginConstants.RuntimeDotnet, StringComparison.OrdinalIgnoreCase);
                var launchPath = ResolveLaunchPath(folder, manifest, usesDotnet);

                indexEntries.TryGetValue(manifest.Name, out var indexEntry);
                result.Add(new InstalledPlugin
                {
                    Manifest = manifest,
                    IndexEntry = indexEntry,
                    FolderPath = folder,
                    ManifestPath = manifestPath,
                    LaunchPath = launchPath,
                    UsesDotnetRuntime = usesDotnet,
                });
            }
            catch (Exception exception)
            {
                Se.LogError(exception, "Failed to read plugin manifest: " + manifestPath);
            }
        }

        return result;
    }

    private static Dictionary<string, PluginIndexEntry> ReadCachedIndex(string root)
    {
        var path = Path.Combine(root, PluginConstants.CachedIndexFileName);
        if (File.Exists(path))
        {
            try
            {
                using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                var index = JsonSerializer.Deserialize(stream, PluginJsonContext.Default.PluginIndex);
                if (index != null)
                {
                    return index.Plugins.Where(entry => !string.IsNullOrEmpty(entry.Name))
                        .GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
                }
            }
            catch (Exception exception)
            {
                Se.LogError(exception, "Failed to read cached plugin index: " + path);
            }
        }

        return new Dictionary<string, PluginIndexEntry>(StringComparer.OrdinalIgnoreCase);
    }

    internal static string? ResolveLaunchPath(string folder, PluginManifest manifest, bool usesDotnet)
    {
        if (usesDotnet)
        {
            var entryPath = PluginPaths.ResolveInside(folder, manifest.Entry);
            return entryPath != null && File.Exists(entryPath) ? entryPath : null;
        }

        // Rooted paths and ".." are rejected: a plugin may only launch files inside its own folder.
        var path = PluginPaths.ResolveInside(folder, GetExecutableForCurrentOs(manifest.Executables));
        return path != null && File.Exists(path) ? path : null;
    }

    private static string? GetExecutableForCurrentOs(PluginExecutables? executables)
    {
        if (executables == null)
        {
            return null;
        }

        if (OperatingSystem.IsWindows())
        {
            return executables.Windows;
        }

        if (OperatingSystem.IsMacOS())
        {
            return executables.Macos;
        }

        return executables.Linux;
    }
}
