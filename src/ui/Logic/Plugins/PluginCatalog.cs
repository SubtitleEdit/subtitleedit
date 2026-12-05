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

    private static string? ResolveLaunchPath(string folder, PluginManifest manifest, bool usesDotnet)
    {
        if (usesDotnet)
        {
            if (string.IsNullOrWhiteSpace(manifest.Entry))
            {
                return null;
            }

            var entryPath = Path.Combine(folder, manifest.Entry);
            return File.Exists(entryPath) ? entryPath : null;
        }

        var executable = GetExecutableForCurrentOs(manifest.Executables);
        if (string.IsNullOrWhiteSpace(executable))
        {
            return null;
        }

        var path = Path.Combine(folder, executable);
        return File.Exists(path) ? path : null;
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
