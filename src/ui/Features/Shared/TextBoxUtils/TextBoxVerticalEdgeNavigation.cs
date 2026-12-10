using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Nikse.SubtitleEdit.Features.Shared.TextBoxUtils;

/// <summary>
/// Up on the first line moves the caret to the start of the text, and Down on the last line
/// moves it to the end - as most text editors do (#17555).
/// </summary>
/// <remarks>
/// Avalonia's TextBox already does this for Shift+Up/Down (the selection grows to the start or
/// end), but a plain Up/Down on the first/last visual line leaves the caret where it is and the
/// key event unhandled. This listens after the TextBox has had its go, so ordinary line-to-line
/// movement - including within wrapped lines - is untouched.
/// </remarks>
public static class TextBoxVerticalEdgeNavigation
{
    public static void Attach(TextBox textBox)
    {
        textBox.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Handled || e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Up or Key.Down))
            {
                return;
            }

            var text = textBox.Text ?? string.Empty;
            var target = e.Key == Key.Up ? 0 : text.Length;
            if (textBox.CaretIndex == target && textBox.SelectionStart == textBox.SelectionEnd)
            {
                return; // already there - let the key bubble on as before
            }

            textBox.ClearSelection();
            textBox.CaretIndex = target;
            e.Handled = true;
        }, RoutingStrategies.Bubble);
    }
}
