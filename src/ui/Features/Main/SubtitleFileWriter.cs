using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Main;

internal sealed class SubtitleFileWriter
{
    // A manual save can follow an auto-save while the first write is still in flight.
    private readonly SemaphoreSlim _gate = new(1, 1);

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
            await Task.Run(() => Write(path, write));
        }
        finally
        {
            _gate.Release();
        }
    }

    private static void Write(string path, Action<Stream> write)
    {
        var target = new FileInfo(path);
        if (target.LinkTarget != null)
        {
            target = (FileInfo)target.ResolveLinkTarget(returnFinalTarget: true)!;
        }

        // Replacing a directory entry on Unix can bypass a read-only file's permissions.
        if (target.Exists)
        {
            using var check = target.Open(FileMode.Open, FileAccess.Write, FileShare.Read);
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

                File.Replace(temp, target.FullName, null);
            }
            else
            {
                File.Move(temp, target.FullName);
            }
        }
        catch
        {
            try { File.Delete(temp); } catch { /* Preserve the original save error. */ }
            throw;
        }
    }
}
