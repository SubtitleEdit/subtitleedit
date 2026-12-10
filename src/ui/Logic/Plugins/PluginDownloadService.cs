using Nikse.SubtitleEdit.Logic.Compression;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Download;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Logic.Plugins;

public class PluginDownloadService : IPluginDownloadService
{
    private readonly HttpClient _httpClient;
    private readonly IZipUnpacker _zipUnpacker;
    private readonly IPluginCatalog _pluginCatalog;

    public PluginDownloadService(HttpClient httpClient, IZipUnpacker zipUnpacker, IPluginCatalog pluginCatalog)
    {
        _httpClient = httpClient;
        _zipUnpacker = zipUnpacker;
        _pluginCatalog = pluginCatalog;
    }

    public async Task<PluginIndex> GetIndexAsync(CancellationToken cancellationToken)
    {
        await using var stream = await _httpClient.GetStreamAsync(PluginConstants.OnlineIndexUrl, cancellationToken);
        var index = await JsonSerializer.DeserializeAsync(stream, PluginJsonContext.Default.PluginIndex, cancellationToken);
        if (index == null)
        {
            return new PluginIndex();
        }

        await CacheIndexAsync(index, cancellationToken);
        return index;
    }

    private static async Task CacheIndexAsync(PluginIndex index, CancellationToken cancellationToken)
    {
        var path = Path.Combine(Se.PluginsFolder, PluginConstants.CachedIndexFileName);
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Se.PluginsFolder);
            await using (var stream = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(stream, index, PluginJsonContext.Default.PluginIndex, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Se.LogError(exception, "Failed to cache plugin index: " + path);
        }
        finally
        {
            try
            {
                File.Delete(temporaryPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Se.LogError(exception, "Failed to remove temporary plugin index: " + temporaryPath);
            }
        }
    }

    private static readonly object InstallFolderLock = new();

    public async Task InstallAsync(PluginIndexEntry entry, IProgress<float>? progress, CancellationToken cancellationToken)
    {
        var downloadUrl = PluginPlatform.ResolveDownloadUrl(entry);
        if (string.IsNullOrWhiteSpace(downloadUrl))
        {
            throw new InvalidOperationException($"Plugin '{entry.Name}' has no download for this platform ({PluginPlatform.GetCurrentKey() ?? "unknown"}).");
        }

        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var downloadUri) || downloadUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException($"Plugin '{entry.Name}' download must use HTTPS: {downloadUrl}");
        }

        Directory.CreateDirectory(Se.PluginsFolder);

        // Unpack into a temp folder inside the plugins folder so the final move stays on the same volume.
        var tempDirectory = Path.Combine(Se.PluginsFolder, ".tmp-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDirectory);

            using var zipStream = new MemoryStream();
            await DownloadHelper.DownloadFileAsync(_httpClient, downloadUrl, zipStream, progress, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            // Unzip and the subsequent file moves are synchronous; running them on a worker
            // thread keeps the UI responsive (notably for the cancel-download button) and lets
            // ThrowIfCancellationRequested between phases stop work as soon as the user reacts.
            await Task.Run(() =>
            {
                zipStream.Position = 0;
                _zipUnpacker.UnpackZipStream(zipStream, tempDirectory);
                cancellationToken.ThrowIfCancellationRequested();

                var rootEntries = Directory.GetFileSystemEntries(tempDirectory);
                var source = rootEntries.Length == 1 && Directory.Exists(rootEntries[0])
                    ? rootEntries[0]
                    : tempDirectory;

                // The install folder is always named from the index entry, never from the
                // archive's root folder, so one plugin's archive cannot replace another's folder.
                // One install at a time from catalog lookup to swap: Get plugins online and the
                // manager's Update all can run together, and two installs choosing a folder from
                // the same catalog state could both pick "name (2)" and replace each other.
                lock (InstallFolderLock)
                {
                    var installed = _pluginCatalog.GetPlugins();
                    var existing = installed
                        .FirstOrDefault(p => p.Manifest.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase));

                    // Before install folders were named from the index entry, a different plugin may
                    // already live in the folder this name maps to - never replace that one.
                    var otherPluginFolders = installed
                        .Where(p => !p.Manifest.Name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase))
                        .Select(p => p.FolderPath);
                    var targetPath = ChooseInstallFolderPath(Se.PluginsFolder, entry.Name, otherPluginFolders);
                    var foldersToReplace = new List<string>();
                    if (existing != null &&
                        PluginPaths.IsStrictlyInside(Se.PluginsFolder, existing.FolderPath) &&
                        !IsDataFolderOrInside(existing.FolderPath))
                    {
                        foldersToReplace.Add(Path.GetFullPath(existing.FolderPath));
                    }

                    foldersToReplace.Add(targetPath);

                    // Last chance to abort: from here the swap either completes or is rolled back,
                    // so cancelling can never leave the user without the previously installed copy.
                    cancellationToken.ThrowIfCancellationRequested();
                    ReplaceFolders(Se.PluginsFolder, source, targetPath, foldersToReplace);
                }
            }, cancellationToken);
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDirectory))
                {
                    Directory.Delete(tempDirectory, recursive: true);
                }
            }
            catch
            {
                // ignore - leftover temp folder, harmless
            }
        }
    }

    /// <summary>
    /// Full path of the folder a plugin is installed into: a single sanitized folder name strictly
    /// inside the plugins folder, never "." / "..", and never the shared plugin data folder.
    /// </summary>
    internal static string GetInstallFolderPath(string pluginsFolder, string? entryName)
    {
        // Leading dots are dropped too: dot-folders (".tmp-", ".old-") are the installer's own.
        var name = PluginPaths.ToSafeFolderName(entryName?.Trim().TrimStart('.'), "Plugin");
        if (name.Equals(Path.GetFileName(Se.PluginsDataFolder), StringComparison.OrdinalIgnoreCase))
        {
            name += "_";
        }

        var path = Path.GetFullPath(Path.Combine(pluginsFolder, name));
        if (!PluginPaths.IsStrictlyInside(pluginsFolder, path))
        {
            throw new InvalidOperationException($"Invalid plugin folder name: '{entryName}'.");
        }

        return path;
    }

    /// <summary>
    /// <see cref="GetInstallFolderPath"/>, or - when that folder belongs to another installed
    /// plugin - the first free "name (2)", "name (3)", ... so installing never deletes it.
    /// </summary>
    internal static string ChooseInstallFolderPath(string pluginsFolder, string? entryName, IEnumerable<string> otherPluginFolders)
    {
        var taken = new HashSet<string>(
            otherPluginFolders.Select(f => Path.TrimEndingDirectorySeparator(Path.GetFullPath(f))),
            PluginPaths.PathComparison == StringComparison.Ordinal ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);

        var path = GetInstallFolderPath(pluginsFolder, entryName);
        var baseName = Path.GetFileName(path);
        for (var i = 2; taken.Contains(path); i++)
        {
            path = GetInstallFolderPath(pluginsFolder, $"{baseName} ({i})");
        }

        return path;
    }

    private static bool IsDataFolderOrInside(string path)
    {
        var dataFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Se.PluginsDataFolder));
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return fullPath.Equals(dataFolder, PluginPaths.PathComparison) ||
               PluginPaths.IsStrictlyInside(dataFolder, fullPath);
    }

    /// <summary>
    /// Moves <paramref name="source"/> to <paramref name="targetPath"/>, replacing the given
    /// folders. Old folders are first moved aside and only deleted once the new copy is in
    /// place; if anything fails they are moved back.
    /// </summary>
    internal static void ReplaceFolders(string pluginsFolder, string source, string targetPath, IEnumerable<string> foldersToReplace)
    {
        var backups = new List<(string Original, string Backup)>();
        try
        {
            foreach (var folder in foldersToReplace.Distinct(PluginPaths.PathComparison == StringComparison.Ordinal
                         ? StringComparer.Ordinal
                         : StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(folder))
                {
                    continue;
                }

                if (!PluginPaths.IsStrictlyInside(pluginsFolder, folder))
                {
                    throw new InvalidOperationException("Refusing to replace a folder outside the plugins folder: " + folder);
                }

                var backup = Path.Combine(pluginsFolder, ".old-" + Guid.NewGuid().ToString("N"));
                Directory.Move(folder, backup);
                backups.Add((folder, backup));
            }

            Directory.Move(source, targetPath);
        }
        catch
        {
            for (var i = backups.Count - 1; i >= 0; i--)
            {
                var (original, backup) = backups[i];
                try
                {
                    if (!Directory.Exists(original))
                    {
                        Directory.Move(backup, original);
                    }
                }
                catch (Exception exception)
                {
                    Se.LogError(exception, "Failed to restore plugin folder: " + original);
                }
            }

            throw;
        }

        foreach (var (_, backup) in backups)
        {
            try
            {
                Directory.Delete(backup, recursive: true);
            }
            catch (Exception exception)
            {
                Se.LogError(exception, "Failed to remove old plugin folder: " + backup);
            }
        }
    }
}
