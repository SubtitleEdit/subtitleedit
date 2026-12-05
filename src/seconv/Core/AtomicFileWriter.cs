using System.Collections.Concurrent;
using System.Text;

namespace SeConv.Core;

/// <summary>
/// Writes output files via a temp file in the same folder that is then renamed over the target,
/// so an interrupted write (killed process, crash, power loss) leaves either the old file or the
/// new one - never a truncated one. With --overwrite the target is often the input itself, and
/// File.WriteAllText truncates before it writes (issue #15829).
/// </summary>
internal static class AtomicFileWriter
{
    // Temp files being written right now. The temp names have no leading dot (#17404), so a hard
    // stop mid-write (second Ctrl+C, SIGTERM) would leave a visible "name.xxx.tmp" or
    // "name.tmp_xxx.sup" next to the output; these are deleted when the process exits.
    private static readonly ConcurrentDictionary<string, byte> ActiveTempFiles = new(StringComparer.Ordinal);

    static AtomicFileWriter()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => DeleteActiveTempFiles();
    }

    /// <summary>
    /// Deletes the temp files of writes still in progress. Called when the process is about to
    /// end (second Ctrl+C, process exit); the targets are untouched, so the old outputs stay.
    /// </summary>
    public static void DeleteActiveTempFiles() => DeleteActiveTempFiles(folder: null);

    /// <summary>Only those in <paramref name="folder"/> when given (tests run in parallel).</summary>
    internal static void DeleteActiveTempFiles(string? folder)
    {
        foreach (var path in ActiveTempFiles.Keys)
        {
            if (folder != null && !string.Equals(Path.GetDirectoryName(path), folder, StringComparison.Ordinal))
            {
                continue;
            }

            TryDelete(path);
            ActiveTempFiles.TryRemove(path, out _);
        }
    }

    internal static IReadOnlyCollection<string> GetActiveTempFiles() => ActiveTempFiles.Keys.ToList();

    public static void WriteAllText(string path, string content, Encoding encoding)
    {
        Write(path, stream =>
        {
            // StreamWriter writes the encoding's preamble at position 0, like File.WriteAllText.
            using var writer = new StreamWriter(stream, encoding, bufferSize: -1, leaveOpen: true);
            writer.Write(content);
        });
    }

    public static void Write(string path, Action<Stream> write)
    {
        var target = ResolveTarget(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(target));
        if (string.IsNullOrEmpty(directory))
        {
            directory = Directory.GetCurrentDirectory();
        }

        // Same folder, so the rename stays on one volume and is atomic. No leading dot: on some
        // macOS volumes (SMB shares, cloud folders) a new dot-file gets a real hidden flag, which
        // the rename then carries over to the output (issue #17404).
        var tempPath = Path.Combine(directory, Path.GetFileName(target) + "." + Path.GetRandomFileName().Replace('.', '_') + ".tmp");
        FileStream tempStream;
        try
        {
            tempStream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // The folder is not writable (the file may still be) - write in place as before.
            using var fs = new FileStream(target, FileMode.Create, FileAccess.Write);
            write(fs);
            return;
        }

        ActiveTempFiles[tempPath] = 0;
        try
        {
            using (tempStream)
            {
                write(tempStream);
                tempStream.Flush(flushToDisk: true);
            }

            CopyUnixFileMode(target, tempPath);
            var wasHidden = IsHiddenByFlag(target);
            ReplaceFile(tempPath, target);
            RestoreHiddenFlag(target, wasHidden);
        }
        finally
        {
            TryDelete(tempPath);
            ActiveTempFiles.TryRemove(tempPath, out _);
        }
    }

    /// <summary>
    /// The same for writers that open the file themselves (the Blu-ray sup / DVD sup / VobSub
    /// export handlers): <paramref name="write"/> gets a temp path in the target's folder with the
    /// target's extension, and on success that file - plus any companion that sits next to it
    /// with one of <paramref name="companionExtensions"/>, e.g. VobSub's ".idx" - is renamed over
    /// the target. On failure the temp files are deleted and the old output is left as it was.
    /// <paramref name="write"/> must have closed its files when it returns or throws.
    /// </summary>
    public static void WriteViaTempPath(string path, Action<string> write, params string[] companionExtensions)
    {
        var target = ResolveTarget(path);
        var directory = Path.GetDirectoryName(Path.GetFullPath(target));
        if (string.IsNullOrEmpty(directory))
        {
            directory = Directory.GetCurrentDirectory();
        }

        // Ends in the target's own extension: VobSubWriter derives the .idx name from it.
        // No leading dot, see Write (issue #17404).
        var tempPath = Path.Combine(directory,
            Path.GetFileNameWithoutExtension(target) + ".tmp_" + Path.GetRandomFileName().Replace('.', '_') + Path.GetExtension(target));
        try
        {
            // Reserve the name; also tells whether the folder is writable at all.
            new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None).Dispose();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // The folder is not writable (the file may still be) - write in place as before.
            write(target);
            return;
        }

        var companions = companionExtensions
            .Select(ext => (Temp: Path.ChangeExtension(tempPath, ext), Target: Path.ChangeExtension(target, ext)))
            .ToList();
        ActiveTempFiles[tempPath] = 0;
        foreach (var (temp, _) in companions)
        {
            ActiveTempFiles[temp] = 0;
        }

        try
        {
            write(tempPath);
            CopyUnixFileMode(target, tempPath);
            var wasHidden = IsHiddenByFlag(target);
            ReplaceFile(tempPath, target);
            RestoreHiddenFlag(target, wasHidden);
            foreach (var (temp, final) in companions)
            {
                if (File.Exists(temp))
                {
                    CopyUnixFileMode(final, temp);
                    var companionWasHidden = IsHiddenByFlag(final);
                    ReplaceFile(temp, final);
                    RestoreHiddenFlag(final, companionWasHidden);
                }
            }
        }
        finally
        {
            TryDelete(tempPath);
            ActiveTempFiles.TryRemove(tempPath, out _);
            foreach (var (temp, _) in companions)
            {
                TryDelete(temp);
                ActiveTempFiles.TryRemove(temp, out _);
            }
        }
    }

    /// <summary>
    /// A rename over a symbolic link would replace the link with a regular file - write to the
    /// file it points at instead.
    /// </summary>
    private static string ResolveTarget(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.Exists && info.LinkTarget != null)
            {
                return info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? path;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Fall back to the given path.
        }

        return path;
    }

    private static void CopyUnixFileMode(string from, string to)
    {
        if (OperatingSystem.IsWindows() || !File.Exists(from))
        {
            return;
        }

        try
        {
            File.SetUnixFileMode(to, File.GetUnixFileMode(from));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The new file keeps the default (umask) mode.
        }
    }

    /// <summary>
    /// Whether an existing file carries a hidden flag of its own (macOS/BSD UF_HIDDEN, which .NET
    /// reports as <see cref="FileAttributes.Hidden"/>). Dot-files count as hidden by name anyway.
    /// </summary>
    private static bool IsHiddenByFlag(string path)
    {
        if (OperatingSystem.IsWindows() || Path.GetFileName(path).StartsWith('.'))
        {
            return false;
        }

        try
        {
            return File.Exists(path) && (File.GetAttributes(path) & FileAttributes.Hidden) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The rename keeps the temp file's flags, not the target's: give the output the hidden state
    /// the old file had (not hidden for a new file). Windows keeps attributes via File.Replace.
    /// </summary>
    private static void RestoreHiddenFlag(string path, bool hidden)
    {
        if (OperatingSystem.IsWindows() || Path.GetFileName(path).StartsWith('.'))
        {
            return;
        }

        try
        {
            var attributes = File.GetAttributes(path);
            var isHidden = (attributes & FileAttributes.Hidden) != 0;
            if (isHidden != hidden)
            {
                File.SetAttributes(path, hidden ? attributes | FileAttributes.Hidden : attributes & ~FileAttributes.Hidden);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The output is written; only its hidden flag may be off.
        }
    }

    private static void ReplaceFile(string tempPath, string target)
    {
        if (OperatingSystem.IsWindows() && File.Exists(target))
        {
            try
            {
                // Keeps the target's attributes, ACLs and creation time.
                File.Replace(tempPath, target, destinationBackupFileName: null, ignoreMetadataErrors: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                // E.g. some network shares - a plain rename below.
            }
        }

        File.Move(tempPath, target, overwrite: true);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temp file is harmless; the target is intact.
        }
    }
}
