using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Logic.Platform.Windows;

[SupportedOSPlatform("windows")]
internal static partial class FileTypeAssociationsHelper
{
    private const string AppName = "SubtitleEdit5";
    private const string CapabilitiesPath = @"Software\SubtitleEdit5\Capabilities";
    private const int SHCNE_ASSOCCHANGED = 0x08000000;
    private const uint SHCNF_FLUSH = 0x1000;
    private const int S_FALSE = 1;
    private const uint ASSOCSTR_EXECUTABLE = 2;

    [LibraryImport("Shell32.dll")]
    private static partial void SHChangeNotify(int eventId, uint flags, nint item1, nint item2);

    [LibraryImport("Shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int AssocQueryStringW(uint flags, uint query, string extension,
        string verb, char* output, ref uint length);

    // Ask the shell so an "Open with" choice using a different ProgID also counts.
    internal static unsafe bool IsDefault(string extension)
    {
        uint length = 0;
        if (AssocQueryStringW(0, ASSOCSTR_EXECUTABLE, extension, "open", null, ref length) != S_FALSE || length == 0)
        {
            return false;
        }

        fixed (char* buffer = new char[length])
        {
            return AssocQueryStringW(0, ASSOCSTR_EXECUTABLE, extension, "open", buffer, ref length) == 0 &&
                   string.Equals(new string(buffer), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
        }
    }

    // Register the available handlers independently of the user's chosen defaults.
    internal static Task RegisterAsync(string exePath, IEnumerable<(string Extension, string IconPath)> formats)
    {
        return Task.Run(() =>
        {
            WriteRegistration(Registry.CurrentUser, exePath, formats);
            SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_FLUSH, nint.Zero, nint.Zero);
        });
    }

    internal static void WriteRegistration(RegistryKey root, string exePath, IEnumerable<(string Extension, string IconPath)> formats)
    {
        using var capabilities = root.CreateSubKey(CapabilitiesPath);
        capabilities.SetValue("ApplicationName", "Subtitle Edit");
        capabilities.SetValue("ApplicationDescription", "Subtitle editor");
        capabilities.SetValue("ApplicationIcon", $"\"{exePath}\",0");
        using var associations = capabilities.CreateSubKey("FileAssociations");
        foreach (var (ext, iconPath) in formats)
        {
            var progId = AppName + ext;
            using var handler = root.CreateSubKey($@"Software\Classes\{progId}");
            handler.SetValue("", $"{GetFriendlyName(ext)} Subtitle File");
            using var icon = handler.CreateSubKey("DefaultIcon");
            icon.SetValue("", $"\"{(File.Exists(iconPath) ? iconPath : exePath)}\",0");
            using var command = handler.CreateSubKey(@"shell\open\command");
            command.SetValue("", $"\"{exePath}\" \"%1\"");
            using var openWith = root.CreateSubKey($@"Software\Classes\{ext}\OpenWithProgids");
            openWith.SetValue(progId, Array.Empty<byte>(), RegistryValueKind.None);
            associations.SetValue(ext, progId);
        }

        using var apps = root.CreateSubKey(@"Software\RegisteredApplications");
        apps.SetValue(AppName, CapabilitiesPath);
    }

    private static string GetFriendlyName(string ext) => ext.ToLowerInvariant() switch
    {
        ".srt" => "SubRip",
        ".ass" => "Advanced Sub Station Alpha",
        ".ssa" => "Sub Station Alpha",
        ".vtt" => "WebVTT",
        ".sup" => "Blu-ray PGS",
        _ => ext.TrimStart('.').ToUpper()
    };
}
