using Nikse.SubtitleEdit.Features.Shared.TextBoxUtils;

namespace Nikse.SubtitleEdit.Features.Main.Layout;

internal sealed record BidiControlButton(string Label, char Character, string Name, char? Closing = null)
{
    internal const string VisibilityKey = "ToggleVisibility";
    internal const string VisibilitySymbol = "¶";

    internal static readonly BidiControlButton[] Choices =
    [
        new("LRM", '\u200E', "Left-to-right mark"),
        new("RLM", '\u200F', "Right-to-left mark"),
        new("LRE", '\u202A', "Left-to-right embedding", '\u202C'),
        new("RLE", '\u202B', "Right-to-left embedding", '\u202C'),
        new("PDF", '\u202C', "Pop directional formatting"),
        new("LRI", '\u2066', "Left-to-right isolate", '\u2069'),
        new("RLI", '\u2067', "Right-to-left isolate", '\u2069'),
        new("PDI", '\u2069', "Pop directional isolate"),
    ];

    internal string Hint => $"{Name} (U+{(int)Character:X4})";

    internal void Insert(ITextBoxWrapper editor)
    {
        if (editor.IsReadOnly)
        {
            return;
        }

        var start = editor.SelectionStart;
        if (editor.SelectionLength > 0 && Closing is { } closing)
        {
            var selected = editor.SelectedText;
            editor.SelectedText = $"{Character}{selected}{closing}";
            editor.Select(start + 1, selected.Length);
        }
        else
        {
            // A standalone mark or terminator must never replace a selected phrase.
            var position = Character is '\u202C' or '\u2069' ? editor.SelectionEnd : start;
            editor.Select(position, 0);
            editor.SelectedText = Character.ToString();
            editor.Select(position + 1, 0);
        }

        editor.Focus();
    }
}
