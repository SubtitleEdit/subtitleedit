using Avalonia.Media;

namespace Nikse.SubtitleEdit.Logic;

internal static class BidiMarkers
{
    // The font uses required substitutions to give default-ignorable controls
    // visible glyphs. Keep the actual code points for bidi layout and editing.
    internal static readonly FontFamily Font = new("avares://SubtitleEdit/Assets/Bidi#SE Bidi Markers");

    internal static bool IsControl(char c) =>
        c is '\u061C' or '\u200E' or '\u200F' or >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069';
}
