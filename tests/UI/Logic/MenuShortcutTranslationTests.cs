using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic;

public class MenuShortcutTranslationTests
{
    [AvaloniaFact]
    public void ShiftModifierUsesShortcutTranslation()
    {
        var shortcuts = Se.Language.Options.Shortcuts;
        var original = shortcuts.Shift;
        var gesture = new KeyGesture(Key.F, KeyModifiers.Control | KeyModifiers.Shift);
        var item = new MenuItem { Header = "Test", InputGesture = gesture };
        var window = new Window { Content = item };
        try
        {
            shortcuts.Shift = "Maiusc";
            window.Show();
            var label = item.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_InputGestureText");
            Assert.Contains("Maiusc+", label.Text);
            Assert.Same(gesture, item.InputGesture);
        }
        finally
        {
            window.Close();
            shortcuts.Shift = original;
        }
    }
}
