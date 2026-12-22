using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Interfaces;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Logic;

internal sealed class SubtitleFileWriter(
    Action<string, string, string?>? replace = null,
    Action<string, string, bool>? move = null)
{
    // A manual save can follow an auto-save while the first write is still in flight.
    private readonly SemaphoreSlim _gate = new(1, 1);

    // Newest backup this writer made per file, guarded by _gate.
    private readonly Dictionary<string, string> _backups = new();

    internal async Task<bool> WriteBinaryAsync(string fileName, Subtitle subtitle, IBinaryPersistableSubtitle binaryFormat, SubtitleFormat? sourceFormat)
    {
        // EBU STL needs a UI helper to resolve its header; reuse the same one as File > Export.
        if (binaryFormat is Ebu)
        {
            Ebu.EbuUiHelper ??= new UiEbuSaveHelper();
        }

        // The format combo holds its own Pac instance with no code page - write a PAC with
        // the code page(s) it was opened with (a Greek PAC was saved as Latin, all "?").
        if (binaryFormat.GetType() == typeof(Pac) && sourceFormat is Pac loadedPac &&
            loadedPac.GetType() == typeof(Pac) && loadedPac.CodePage >= 0)
        {
            binaryFormat = new Pac { CodePage = loadedPac.CodePage, SecondaryCodePage = loadedPac.LoadedSecondaryCodePage };
        }

        using var ms = new MemoryStream();
        if (!binaryFormat.Save(fileName, ms, subtitle, batchMode: true))
        {
            return false;
        }

        await WriteAsync(fileName, ms.WriteTo);
        return true;
    }

    internal Task WriteTextAsync(string path, string text, TextEncoding selected) =>
        WriteTextAsync(path, text, selected.IsUtf8
            ? new UTF8Encoding(selected.DisplayName == TextEncoding.Utf8WithBom)
            : selected.Encoding);

    internal Task WriteTextAsync(string path, string text, Encoding encoding) =>
        WriteAsync(path, stream =>
        {
            using var writer = new StreamWriter(stream, encoding, leaveOpen: true);
            writer.Write(text);
        });

    internal async Task WriteAsync(string path, Action<Stream> write)
    {
        await _gate.WaitAsync();
        try
        {
            await Task.Run(() => WriteFileAsync(path, write));
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task WriteFileAsync(string path, Action<Stream> write)
    {
        var target = new FileInfo(path);
        if (target.LinkTarget != null)
        {
            target = (FileInfo)target.ResolveLinkTarget(returnFinalTarget: true)!;
        }

        // Replacing a directory entry on Unix can bypass a read-only file's permissions.
        if (target.Exists)
        {
            await RetryFileLockAsync(() =>
            {
                using var check = target.Open(FileMode.Open, FileAccess.Write, FileShare.Read);
            }, target);
        }

        var temp = Path.Combine(target.DirectoryName!, Path.GetRandomFileName());
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows() && target.Exists)
        {
            options.UnixCreateMode = target.UnixFileMode;
        }

        var stream = new FileStream(temp, options);
        try
        {
            using (stream)
            {
                write(stream);
                stream.Flush(flushToDisk: true);
            }

            if (target.Exists)
            {
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(temp, target.UnixFileMode);
                }

                const int unableToRemoveReplaced = unchecked((int)0x80070497); // Win32 1175
                try
                {
                    await RetryFileLockAsync(() => (replace ?? File.Replace)(temp, target.FullName, null), target);
                }
                catch (IOException ex) when (ex.HResult == unableToRemoveReplaced)
                {
                    // Windows can deny deletion while still allowing an in-place write (#17887).
                    OverwriteWithBackup(temp, target);
                    TryDelete(temp);
                }
                catch (Exception ex) when (CanRetryCommit(ex) && File.Exists(temp) && File.Exists(target.FullName))
                {
                    // Some WebDAV drives report "file not found" for ReplaceFile even when
                    // both files exist (#17725). Rename without truncating the original.
                    await RetryFileLockAsync(() => (move ?? File.Move)(temp, target.FullName, true), target);
                }
            }
            else
            {
                try
                {
                    await RetryFileLockAsync(() => (move ?? File.Move)(temp, target.FullName, false));
                }
                catch (Exception ex) when (CanRetryCommit(ex))
                {
                    // A provider without rename support can still create a new file.
                    // Never overwrite a destination that appeared during Save As.
                    await RetryFileLockAsync(() => File.Copy(temp, target.FullName, overwrite: false));
                    TryDelete(temp);
                }
            }
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    private void OverwriteWithBackup(string temp, FileInfo target)
    {
        using var source = File.OpenRead(temp);
        using var destination = target.Open(FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        if (destination.Length != target.Length ||
            File.GetLastWriteTimeUtc(destination.SafeFileHandle) != target.LastWriteTimeUtc)
        {
            throw new IOException($"File changed during save: {target.FullName}");
        }

        // Hold the same handle throughout so another writer cannot slip in after the backup.
        var backupPath = $"{target.FullName}.{Path.GetFileName(temp)}.bak";
        var backup = new FileStream(backupPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (backup)
            {
                destination.CopyTo(backup);
                if (backup.Length != target.Length)
                {
                    throw new IOException($"Incomplete backup: {backupPath}");
                }

                backup.Flush(flushToDisk: true);
            }
        }
        catch
        {
            TryDelete(backupPath);
            throw;
        }

        try
        {
            destination.Position = 0;
            source.CopyTo(destination);
            destination.SetLength(source.Length);
            destination.Flush(flushToDisk: true);
        }
        catch (IOException ex)
        {
            throw new IOException($"{ex.Message} Backup: {backupPath}", ex);
        }

        // Every auto-save of such a file ends up here, so keep only the newest backup.
        // Backups from other sessions or failed saves are not ours to remove.
        if (_backups.TryGetValue(target.FullName, out var previousBackup))
        {
            TryDelete(previousBackup);
        }

        _backups[target.FullName] = backupPath;
    }

    // Retry only the blocked operation so Save As keeps its no-overwrite guarantee (#17828).
    private static async Task RetryFileLockAsync(Action operation, FileInfo? existingTarget = null)
    {
        const int sharingViolation = unchecked((int)0x80070020);
        const int lockViolation = unchecked((int)0x80070021);
        for (var retry = 0; ; retry++)
        {
            try
            {
                operation();
                return;
            }
            catch (IOException ex) when (retry < 3 && ex.HResult is sharingViolation or lockViolation)
            {
                await Task.Delay(50 << retry);
                if (existingTarget != null)
                {
                    // The lock holder may have saved its own edits. Compare fresh metadata
                    // with the snapshot cached by target.Exists before the first attempt.
                    var current = new FileInfo(existingTarget.FullName);
                    if (!current.Exists || current.Length != existingTarget.Length ||
                        current.LastWriteTimeUtc != existingTarget.LastWriteTimeUtc)
                    {
                        throw;
                    }
                }
            }
        }
    }

    private static bool CanRetryCommit(Exception ex)
    {
        const int invalidFunction = unchecked((int)0x80070001);
        const int notSupported = unchecked((int)0x80070032);
        return ex is FileNotFoundException or NotSupportedException ||
               ex is IOException { HResult: invalidFunction or notSupported };
    }

    private static void TryDelete(string temp)
    {
        try { File.Delete(temp); } catch { /* Preserve the save result. */ }
    }
}
