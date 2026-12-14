using Nikse.SubtitleEdit.Logic.Download;
using System.IO;
using System.Threading;
using Nikse.SubtitleEdit.UiLogic;
using Nikse.SubtitleEdit.UiLogic.LlamaCpp;

namespace Nikse.SubtitleEdit.Logic.LlamaCpp;

/// <summary>
/// Update check for the installed llama-server binary. Lives in the UI project (not with
/// <see cref="LlamaCppServerManager"/> in libuilogic) because it depends on
/// <see cref="DownloadHashManager"/>, which only the UI's download services use.
/// </summary>
public static class LlamaCppUpdateStatus
{
    // Hashing a few hundred MB of llama-server takes long enough to stutter a combo box that asks
    // for the status every time a row is realised, so remember the answer for a given file. The
    // identity is path + size + write time: a re-download changes at least one of them.
    private static readonly Lock CacheLock = new Lock();
    private static string? _cachedFileIdentity;
    private static DownloadHashManager.UpdateStatus _cachedStatus;

    internal static (string key, string hash)? TryReadSidecarHash(string folder)
    {
        try
        {
            var sidecar = Path.Combine(folder, ".installed.sha256");
            if (!File.Exists(sidecar))
            {
                return null;
            }

            var lines = File.ReadAllLines(sidecar);
            if (lines.Length < 2)
            {
                return null;
            }

            var key = lines[0].Trim();
            var hash = lines[1].Trim();
            return key.Length == 0 || hash.Length == 0 ? null : (key, hash);
        }
        catch
        {
            return null;
        }
    }

    public static DownloadHashManager.UpdateStatus GetEngineUpdateStatus()
    {
        return GetEngineUpdateStatus(LlamaCppServerManager.GetExecutable(), DownloadHashManager.ResolveLlamaCppExecutableKey());
    }

    internal static DownloadHashManager.UpdateStatus GetEngineUpdateStatus(string exe, string? key)
    {
        if (!File.Exists(exe))
        {
            return DownloadHashManager.UpdateStatus.Unknown;
        }

        if (string.IsNullOrEmpty(key))
        {
            return DownloadHashManager.UpdateStatus.Unknown;
        }

        // macOS releases can share a launcher even when the server library changes.
        // Check the installed archive before consulting the executable cache.
        var archiveKey = key switch
        {
            DownloadHashManager.LlamaCpp.MacOsArm64Executable => DownloadHashManager.LlamaCpp.MacOsArm64,
            DownloadHashManager.LlamaCpp.MacOsX64Executable => DownloadHashManager.LlamaCpp.MacOsX64,
            _ => null,
        };
        if (archiveKey != null && Path.GetDirectoryName(exe) is { } folder &&
            TryReadSidecarHash(folder) is { } installed && installed.key == archiveKey)
        {
            var archiveStatus = DownloadHashManager.GetStatus(archiveKey, installed.hash);
            if (archiveStatus != DownloadHashManager.UpdateStatus.Unknown)
            {
                return archiveStatus;
            }
        }

        try
        {
            var info = new FileInfo(exe);
            var identity = $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{key}";
            lock (CacheLock)
            {
                if (_cachedFileIdentity == identity)
                {
                    return _cachedStatus;
                }
            }

            var hash = Sha256Util.ComputeSha256(exe);
            var status = DownloadHashManager.GetStatus(key, hash);
            lock (CacheLock)
            {
                _cachedFileIdentity = identity;
                _cachedStatus = status;
            }

            return status;
        }
        catch
        {
            return DownloadHashManager.UpdateStatus.Unknown;
        }
    }
}
