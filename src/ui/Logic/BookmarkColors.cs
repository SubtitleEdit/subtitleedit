using Avalonia.Media;
using Nikse.SubtitleEdit.Logic.Config;

namespace Nikse.SubtitleEdit.Logic;

/// <summary>
/// A bookmark uses one of six colors (<see cref="Features.Main.SubtitleLineViewModel.BookmarkColor"/>),
/// set in Settings &gt; Appearance as Bookmark color, Bookmark color 2 ... Bookmark color 6.
/// The index is what gets saved, so the first three (orange, blue, green) keep their old
/// indexes and the newer colors (red, yellow, purple) are appended.
/// </summary>
public static class BookmarkColors
{
    public const int Count = 6;

    public const string DefaultHex4 = "#D03B3B"; // red
    public const string DefaultHex5 = "#D4AC0D"; // yellow
    public const string DefaultHex6 = "#8E4EC6"; // purple

    /// <summary>Indexes in rainbow order: red, orange, yellow, green, blue, purple.</summary>
    public static readonly int[] DisplayOrder = [3, 0, 4, 2, 1, 5];

    public static string GetHex(int index)
    {
        var appearance = Se.Settings.Appearance;
        return index switch
        {
            1 => appearance.BookmarkColor2,
            2 => appearance.BookmarkColor3,
            3 => string.IsNullOrEmpty(appearance.BookmarkColor4) ? DefaultHex4 : appearance.BookmarkColor4,
            4 => string.IsNullOrEmpty(appearance.BookmarkColor5) ? DefaultHex5 : appearance.BookmarkColor5,
            5 => string.IsNullOrEmpty(appearance.BookmarkColor6) ? DefaultHex6 : appearance.BookmarkColor6,
            _ => appearance.BookmarkColor,
        };
    }

    public static Color Get(int index) => GetHex(index).FromHexToColor();

    public static string GetName(int index)
    {
        var l = Se.Language.Options.Settings;
        return index switch
        {
            1 => l.BookmarkColor2,
            2 => l.BookmarkColor3,
            3 => l.BookmarkColor4,
            4 => l.BookmarkColor5,
            5 => l.BookmarkColor6,
            _ => l.BookmarkColor,
        };
    }
}
