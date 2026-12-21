using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Nikse.SubtitleEdit.UiLogic.Media;

public static class FileNameLengthHelper
{
    public enum Unit { Utf8Bytes, Utf16Units }

    // Reserve both UTF-16 units of a supplementary character on macOS too.
    // 125 emoji plus ".srt" fit on the tested Mac volume, 126 do not.
    public static Unit PlatformUnit => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? Unit.Utf16Units : Unit.Utf8Bytes;

    private static int Measure(ReadOnlySpan<char> value, Unit unit) =>
        unit == Unit.Utf8Bytes ? Encoding.UTF8.GetByteCount(value) : value.Length;

    /// <summary>Fit one generated component. Only the stem may be shortened.</summary>
    public static string Fit(string stem, string suffix, string prefix = "", int limit = 255)
    {
        return prefix + FitStem(stem, suffix, PlatformUnit, limit - Measure(prefix, PlatformUnit)) + suffix;
    }

    public static string Combine(string folder, string stem, string suffix)
    {
        return Path.Combine(folder, Fit(stem, suffix));
    }

    // Reserve the extension even when the native picker supplies it itself.
    public static string Suggest(string path, string extension)
    {
        var name = Path.GetFileName(path);
        var hasExtension = extension.Length > 0 && name.EndsWith(extension, StringComparison.OrdinalIgnoreCase);
        var stem = hasExtension ? name[..^extension.Length] : name;
        if (Measure(stem, PlatformUnit) + Measure(extension, PlatformUnit) <= 255)
        {
            return name;
        }

        var parsed = SubtitleFileNameLanguage.Parse(stem, includeEnglishNames: true);
        var baseLength = parsed.BaseName.Length;
        // A previous batch save may already have inserted a counter before the language.
        var underscore = parsed.BaseName.LastIndexOf('_');
        if (underscore > 0 && int.TryParse(parsed.BaseName.AsSpan(underscore + 1),
                NumberStyles.None, CultureInfo.InvariantCulture, out var counter) && counter >= 2)
        {
            baseLength = underscore;
        }

        var suffix = stem[baseLength..] + extension;
        var shortened = FitStem(stem[..baseLength], suffix, PlatformUnit);
        return shortened + name[baseLength..];
    }

    public static string FitStem(string stem, string suffix, Unit unit, int limit = 255)
    {
        var remaining = limit - Measure(suffix, unit);
        if (Measure(stem, unit) <= remaining)
        {
            return stem;
        }

        if (remaining < 1)
        {
            throw new PathTooLongException("The generated prefix and suffix leave no room for a file name.");
        }

        // Keep combining marks, emoji modifiers and joined emoji with their base.
        var length = 0;
        while (length < stem.Length)
        {
            var next = StringInfo.GetNextTextElementLength(stem.AsSpan(length));
            remaining -= Measure(stem.AsSpan(length, next), unit);
            if (remaining < 0)
            {
                break;
            }

            length += next;
        }

        return length == 0 ? "_" : stem[..length];
    }
}
