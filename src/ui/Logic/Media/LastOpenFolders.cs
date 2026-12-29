using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nikse.SubtitleEdit.Logic.Media;

/// <summary>
/// Remembers the folder each kind of file was last opened from. An open picker whose caller has
/// no better folder starts there, instead of where the last file of any kind was opened (#17824).
/// </summary>
internal static class LastOpenFolders
{
    internal const string Subtitles = "subtitles";
    internal const string Videos = "videos";
    internal const string Images = "images";

    /// <summary>Pickers with the same file filter share a folder.</summary>
    internal static string GetKind(IEnumerable<string> patterns)
    {
        return string.Join(';', patterns.Select(p => p.ToLowerInvariant()).Order(StringComparer.Ordinal));
    }

    internal static string? GetStartFolder(string kind, string? suggestedFolder)
    {
        if (!string.IsNullOrEmpty(suggestedFolder) && Directory.Exists(suggestedFolder))
        {
            return suggestedFolder;
        }

        return Se.Settings.File.LastOpenFolders.TryGetValue(kind, out var folder) && Directory.Exists(folder)
            ? folder
            : null;
    }

    // A current file of the other kind is a fallback, e.g. Open Video with only a subtitle loaded.
    internal static string? GetMediaStartFolder(string kind, string fileName)
    {
        var folder = Path.GetDirectoryName(fileName);
        var extension = Path.GetExtension(fileName);
        var isVideoOrAudio = Utilities.VideoFileExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase) ||
                             Utilities.AudioFileExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
        var currentKind = isVideoOrAudio ? Videos : Subtitles;
        if (kind == currentKind)
        {
            return GetStartFolder(kind, folder);
        }

        return GetStartFolder(kind, null) ?? (Directory.Exists(folder) ? folder : null);
    }

    internal static void Remember(string kind, string fileName)
    {
        // A portal path is a per-file grant, not a folder the user can browse.
        var folder = Path.GetDirectoryName(fileName);
        if (string.IsNullOrEmpty(folder) || DocumentPortal.IsPortalPath(fileName))
        {
            return;
        }

        Se.Settings.File.LastOpenFolders[kind] = folder;
    }
}
