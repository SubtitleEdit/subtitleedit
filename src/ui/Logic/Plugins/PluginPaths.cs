using System;
using System.IO;
using System.Linq;

namespace Nikse.SubtitleEdit.Logic.Plugins;

/// <summary>
/// Path helpers that keep names and paths coming from the plugin index or a plugin's
/// manifest inside the folder they belong to (no "..", rooted paths or separators).
/// </summary>
public static class PluginPaths
{
    public static StringComparison PathComparison =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    /// <summary>
    /// Turns a plugin name into a single, safe folder name: invalid file name characters and
    /// both path separators become '_', and names that are empty or only dots ("." / "..")
    /// become <paramref name="fallback"/>.
    /// </summary>
    public static string ToSafeFolderName(string? name, string fallback)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return fallback;
        }

        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name
            .Select(c => invalid.Contains(c) || c == '/' || c == '\\' ? '_' : c)
            .ToArray()).Trim();

        return cleaned.Length == 0 || cleaned.All(c => c == '.') ? fallback : cleaned;
    }

    /// <summary>
    /// True when <paramref name="path"/> resolves to something strictly below
    /// <paramref name="root"/> (never the root itself).
    /// </summary>
    public static bool IsStrictlyInside(string root, string path)
    {
        try
        {
            var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            return fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, PathComparison);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Resolves a relative path from a manifest against <paramref name="root"/>. Returns the
    /// full path, or null when the value is empty, rooted, or resolves outside the root.
    /// </summary>
    public static string? ResolveInside(string root, string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
        {
            return null;
        }

        try
        {
            var path = Path.GetFullPath(Path.Combine(Path.GetFullPath(root), relativePath));
            return IsStrictlyInside(root, path) ? path : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
