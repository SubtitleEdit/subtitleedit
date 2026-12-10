using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using System;
using System.Globalization;

namespace Nikse.SubtitleEdit.Logic;

/// <summary>
/// Word-level editing fixes for every text box. Also: Ctrl+Backspace removes just the word (not the
/// space before it), and Ctrl+Left/Right follow the screen in right to left text boxes (#17559).
/// Keeps combining marks inside the word for double-click selection and Ctrl+Backspace/Delete in
/// every text box. Avalonia's word logic only counts letters and digits as word characters, so a
/// non-spacing mark - Arabic tanween in "مرحبًا", Hebrew niqqud, a decomposed accent - split the word
/// in two: double-click selected one half, Ctrl+Backspace removed only the mark (#16750).
/// The pointer handlers run after Avalonia's own and only touch selections that end next to such a
/// mark; the key handlers tunnel ahead of the TextBox and either pick the range it then deletes or
/// do the RTL word move themselves.
/// </summary>
public static class CombiningMarkWordSelection
{
    private static TextBox? _wordDragTextBox;
    private static bool _registered;

    /// <summary>
    /// Letters, digits, combining marks and the zero-width (non-)joiners Persian uses inside words.
    /// '_' is deliberately left out to keep Avalonia's word stops for plain text.
    /// </summary>
    public static bool IsWordChar(char c)
    {
        if (char.IsLetterOrDigit(c) || c == '‌' || c == '‍')
        {
            return true;
        }

        return IsCombiningMark(c);
    }

    public static bool IsCombiningMark(char c)
    {
        var category = CharUnicodeInfo.GetUnicodeCategory(c);
        return category is UnicodeCategory.NonSpacingMark or
                           UnicodeCategory.SpacingCombiningMark or
                           UnicodeCategory.EnclosingMark;
    }

    /// <summary>
    /// Widens a selection whose ends cut through a word at a combining mark. Ends that already sit
    /// on a word boundary are returned unchanged.
    /// </summary>
    public static (int Start, int End) SnapToWordEdges(string text, int start, int end)
    {
        if (string.IsNullOrEmpty(text) || start >= end)
        {
            return (start, end);
        }

        start = Math.Clamp(start, 0, text.Length);
        end = Math.Clamp(end, 0, text.Length);

        while (start > 0 && start < text.Length && IsWordChar(text[start - 1]) && IsWordChar(text[start]))
        {
            start--;
        }

        while (end > 0 && end < text.Length && IsWordChar(text[end - 1]) && IsWordChar(text[end]))
        {
            end++;
        }

        return (start, end);
    }

    private enum CharClass
    {
        WhiteSpace,
        Word,
        Other,
    }

    private static CharClass GetCharClass(char c) =>
        char.IsWhiteSpace(c) ? CharClass.WhiteSpace : IsWordChar(c) ? CharClass.Word : CharClass.Other;

    private static int LineStart(string text, int index)
    {
        while (index > 0 && text[index - 1] != '\n' && text[index - 1] != '\r')
        {
            index--;
        }

        return index;
    }

    private static int LineEnd(string text, int index)
    {
        while (index < text.Length && text[index] != '\n' && text[index] != '\r')
        {
            index++;
        }

        return index;
    }

    /// <summary>Start of the next line when <paramref name="index"/> is at a line end, else the index.</summary>
    internal static int NextLineStart(string text, int index)
    {
        if (index < text.Length && text[index] == '\r')
        {
            index++;
        }

        if (index < text.Length && text[index] == '\n')
        {
            index++;
        }

        return index;
    }

    /// <summary>End of the previous line when <paramref name="index"/> is at a line start, else the index.</summary>
    internal static int PreviousLineEnd(string text, int index)
    {
        if (index > 0 && text[index - 1] == '\n')
        {
            index--;
        }

        if (index > 0 && text[index - 1] == '\r')
        {
            index--;
        }

        return index;
    }

    /// <summary>
    /// The word stop before the caret, as Avalonia's Ctrl+Left computes it - one run of word
    /// characters, punctuation or whitespace (whitespace takes the run before it too) - but with
    /// combining marks counted as word characters. Stays on the caret's line: at the start of a
    /// line it returns the caret.
    /// </summary>
    public static int PreviousWordStart(string text, int caret)
    {
        var index = Math.Clamp(caret, 0, text.Length);
        var lineStart = LineStart(text, index);
        if (index == lineStart)
        {
            return index;
        }

        var charClass = GetCharClass(text[index - 1]);
        while (index > lineStart && GetCharClass(text[index - 1]) == charClass)
        {
            index--;
        }

        if (charClass == CharClass.WhiteSpace && index > lineStart)
        {
            charClass = GetCharClass(text[index - 1]);
            while (index > lineStart && GetCharClass(text[index - 1]) == charClass)
            {
                index--;
            }
        }

        return index;
    }

    /// <summary>
    /// The word stop after the caret, as Avalonia's Ctrl+Right computes it - whitespace, then one run
    /// of word characters or punctuation - with combining marks counted as word characters. Stays on
    /// the caret's line: at the end of a line it returns the caret.
    /// </summary>
    public static int NextWordStop(string text, int caret)
    {
        var index = Math.Clamp(caret, 0, text.Length);
        var lineEnd = LineEnd(text, index);
        while (index < lineEnd && char.IsWhiteSpace(text[index]))
        {
            index++;
        }

        if (index >= lineEnd)
        {
            return index;
        }

        var charClass = GetCharClass(text[index]);
        while (index < lineEnd && GetCharClass(text[index]) == charClass)
        {
            index++;
        }

        return index;
    }

    /// <summary>End of the word Ctrl+Delete removes: one word, then the whitespace after it.</summary>
    public static int NextWordEnd(string text, int caret)
    {
        var index = Math.Clamp(caret, 0, text.Length);
        while (index < text.Length && IsWordChar(text[index]))
        {
            index++;
        }

        while (index < text.Length && text[index] != '\r' && text[index] != '\n' && char.IsWhiteSpace(text[index]))
        {
            index++;
        }

        return index;
    }

    private static bool ContainsCombiningMark(string text, int start, int end)
    {
        for (var i = Math.Max(0, start); i < Math.Min(end, text.Length); i++)
        {
            if (IsCombiningMark(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Registers the app-wide text box handlers. Idempotent - safe to call again (e.g. from tests).</summary>
    public static void Register()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;

        // Bubble + handledEventsToo: TextBox marks these handled after making its own selection,
        // and class handlers added here run after TextBox's built-in ones.
        InputElement.PointerPressedEvent.AddClassHandler<TextBox>(OnPointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
        InputElement.PointerMovedEvent.AddClassHandler<TextBox>(OnPointerMoved, RoutingStrategies.Bubble, handledEventsToo: true);
        InputElement.PointerReleasedEvent.AddClassHandler<TextBox>((_, _) => _wordDragTextBox = null, RoutingStrategies.Bubble, handledEventsToo: true);

        // Tunnel: select the whole word before TextBox runs its own Ctrl+Backspace/Delete, which then
        // just deletes the selection (keeping undo).
        InputElement.KeyDownEvent.AddClassHandler<TextBox>(OnKeyDown, RoutingStrategies.Tunnel);
    }

    private static void OnPointerPressed(TextBox textBox, PointerPressedEventArgs e)
    {
        _wordDragTextBox = null;
        if (e.ClickCount != 2 || !e.GetCurrentPoint(textBox).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _wordDragTextBox = textBox;
        SnapSelection(textBox);
    }

    private static void OnPointerMoved(TextBox textBox, PointerEventArgs e)
    {
        // Dragging after a double-click extends by words; Avalonia recomputes the range on every move.
        if (ReferenceEquals(_wordDragTextBox, textBox) && e.GetCurrentPoint(textBox).Properties.IsLeftButtonPressed)
        {
            SnapSelection(textBox);
        }
    }

    internal static void SnapSelection(TextBox textBox)
    {
        var text = textBox.Text;
        if (string.IsNullOrEmpty(text) || textBox.PasswordChar != default)
        {
            return;
        }

        var anchor = textBox.SelectionStart;
        var active = textBox.SelectionEnd;
        var (start, end) = SnapToWordEdges(text, Math.Min(anchor, active), Math.Max(anchor, active));
        if (start == Math.Min(anchor, active) && end == Math.Max(anchor, active))
        {
            return;
        }

        if (anchor <= active)
        {
            textBox.SelectionStart = start;
            textBox.SelectionEnd = end;
        }
        else
        {
            textBox.SelectionStart = end;
            textBox.SelectionEnd = start;
        }
    }

    private static void OnKeyDown(TextBox textBox, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right)
        {
            MoveWordRightToLeft(textBox, e);
            return;
        }

        if (e.Key is not (Key.Back or Key.Delete) || textBox.IsReadOnly || textBox.PasswordChar != default)
        {
            return;
        }

        if (e.KeyModifiers != WordModifiers || textBox.SelectionStart != textBox.SelectionEnd)
        {
            return;
        }

        var text = textBox.Text ?? string.Empty;
        var caret = Math.Clamp(textBox.CaretIndex, 0, text.Length);
        if (e.Key == Key.Back)
        {
            // Avalonia's Ctrl+Backspace also eats the space before the word when a space follows the
            // caret ("this series| and" -> "this and"). Select just the word, like Notepad and
            // browsers do, so "this  and" is left (#17559). Line starts are left to Avalonia, which
            // joins the lines.
            var start = PreviousWordStart(text, caret);
            if (start < caret)
            {
                textBox.SelectionStart = start;
                textBox.SelectionEnd = caret;
            }

            return;
        }

        var end = NextWordEnd(text, caret);
        if (caret < end && ContainsCombiningMark(text, caret, end))
        {
            textBox.SelectionStart = caret;
            textBox.SelectionEnd = end;
        }
    }

    private static KeyModifiers WordModifiers =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.WholeWordTextActionModifiers ?? KeyModifiers.Control;

    /// <summary>
    /// In a right to left text box Avalonia moves the caret visually for Left/Right (Left goes
    /// forward through the text) but logically for Ctrl+Left/Right (Ctrl+Right goes forward), so
    /// Ctrl+Shift+Right followed by Shift+Left grew the selection instead of shrinking it (#17559).
    /// Mirror the word moves so both go the same way on screen.
    /// </summary>
    private static void MoveWordRightToLeft(TextBox textBox, KeyEventArgs e)
    {
        if (textBox.FlowDirection != FlowDirection.RightToLeft || textBox.PasswordChar != default)
        {
            return;
        }

        var wordModifiers = WordModifiers;
        var selecting = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        if ((e.KeyModifiers & ~KeyModifiers.Shift) != wordModifiers)
        {
            return;
        }

        var text = textBox.Text ?? string.Empty;
        var anchor = Math.Clamp(textBox.SelectionStart, 0, text.Length);
        var active = Math.Clamp(textBox.SelectionEnd, 0, text.Length);
        var target = e.Key == Key.Left
            ? NextWordStop(text, active)
            : PreviousWordStart(text, active);
        if (target == active)
        {
            target = e.Key == Key.Left ? NextLineStart(text, active) : PreviousLineEnd(text, active);
        }

        if (selecting)
        {
            textBox.SelectionStart = anchor;
            textBox.SelectionEnd = target;
        }
        else
        {
            textBox.SelectionStart = target;
            textBox.SelectionEnd = target;
            textBox.CaretIndex = target;
        }

        e.Handled = true;
    }
}
