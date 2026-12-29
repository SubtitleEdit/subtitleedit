using Avalonia.Controls;
using Avalonia.Input;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.EmbeddedSubtitlesEdit;

internal enum EmbeddedVideoFormat
{
    Matroska,
    Mp4,
}

internal static class EmbeddedVideoPicker
{
    private static readonly Dictionary<string, EmbeddedVideoFormat> Formats = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mkv"] = EmbeddedVideoFormat.Matroska,
        [".webm"] = EmbeddedVideoFormat.Matroska,
        [".mp4"] = EmbeddedVideoFormat.Mp4,
        [".m4v"] = EmbeddedVideoFormat.Mp4,
        [".mov"] = EmbeddedVideoFormat.Mp4,
    };

    internal static readonly string Filter = string.Join(";", Formats.Keys.Select(extension => "*" + extension));

    internal static EmbeddedVideoFormat? GetFormat(string? fileName)
    {
        return Formats.TryGetValue(Path.GetExtension(fileName) ?? string.Empty, out var format) ? format : null;
    }

    internal static Task<string> PickAsync(IFileHelper fileHelper, Window window)
    {
        return fileHelper.PickOpenFile(window, Se.Language.General.OpenVideoFileTitle, Se.Language.General.VideoFiles,
            Filter, folderKey: LastOpenFolders.Videos);
    }

    internal static string? GetDroppedVideoFile(DragEventArgs e)
    {
        var fileName = e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.Path?.LocalPath;
        return GetFormat(fileName) != null && File.Exists(fileName) ? fileName : null;
    }
}
