using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;

namespace SeConv.Core;

/// <summary>
/// Extracts the dictionaries bundled into the seconv assembly (Hunspell + *_OCRFixReplaceList.xml)
/// so the "Fix common OCR errors" pass works without supplying --dictionary-folder (#11744).
/// </summary>
internal static class BundledDictionaries
{
    private const string ResourceName = "SeConv.Dictionaries.zip";
    private const int MoveAttempts = 10;
    private static readonly FolderCache Folder = new(ExtractBundle, message => Console.Error.WriteLine(message));

    public static string GetFolder() => Folder.GetFolder();

    internal sealed class FolderCache(Func<string> extract, Action<string> warn)
    {
        private readonly Lock _gate = new();
        private string? _folder;
        private bool _warned;

        public string GetFolder()
        {
            lock (_gate)
            {
                if (_folder != null && Directory.Exists(_folder))
                {
                    return _folder;
                }

                _folder = null;
                try
                {
                    _folder = extract();
                    _warned = false;
                    return _folder;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
                {
                    // Several OCR components request dictionaries during a single conversion.
                    if (!_warned)
                    {
                        warn($"Warning: Could not load bundled dictionaries: {ex.Message} " +
                             "Continuing without them. Use --dictionary-folder to supply dictionaries.");
                        _warned = true;
                    }

                    return string.Empty;
                }
            }
        }
    }

    private static string ExtractBundle()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException($"Missing embedded resource {ResourceName}.");
        return Extract(stream, Path.GetTempPath());
    }

    internal static string Extract(Stream stream, string root) => Extract(stream, root, Directory.Move);

    internal static string Extract(Stream stream, string root, Action<string, string> move)
    {
        // Never delete another conversion's dictionaries, even across versions.
        // Equal-length bundles can contain different OCR replacement lists.
        var dir = Path.Combine(root, "seconv-dictionaries-" + Convert.ToHexString(SHA256.HashData(stream)));
        if (Directory.Exists(dir))
        {
            return dir;
        }

        // Publish the entire bundle in one rename. A concurrent reader must
        // never see the .dic before its companion .aff has been extracted.
        var staging = dir + "." + Path.GetRandomFileName();
        try
        {
            stream.Position = 0;
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            zip.ExtractToDirectory(staging);
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    move(staging, dir);
                    break;
                }
                catch (IOException) when (Directory.Exists(dir))
                {
                    // Another process finished extracting this same bundle first.
                    break;
                }
                catch (IOException) when (attempt < MoveAttempts)
                {
                    // A scanner or indexer can briefly hold a just-extracted file.
                    Thread.Sleep(100);
                }
            }

            return dir;
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                try
                {
                    Directory.Delete(staging, recursive: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Preserve the original failure or the bundle published by a concurrent job.
                    Console.Error.WriteLine($"Warning: Could not remove dictionary staging folder '{staging}': {ex.Message}");
                }
            }
        }
    }
}
