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
    private static readonly Lazy<string> Folder = new(ExtractBundle);

    public static string GetFolder() => Folder.Value;

    private static string ExtractBundle()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
            return stream == null ? string.Empty : Extract(stream, Path.GetTempPath());
        }
        catch
        {
            return string.Empty;
        }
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
                    // A scanner or indexer can briefly hold a just-extracted file. Giving up
                    // leaves this whole process without dictionaries.
                    Thread.Sleep(100);
                }
            }

            return dir;
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
    }
}
