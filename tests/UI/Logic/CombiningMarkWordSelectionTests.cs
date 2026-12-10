using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

/// <summary>
/// Combining marks (Arabic tanween, Hebrew niqqud, decomposed accents) belong to the word for
/// double-click selection and Ctrl+Backspace/Delete in every text box (#16750).
/// </summary>
public class CombiningMarkWordSelectionTests
{
    private const string Marhaban = "مرحبًا";   // tanween U+064B at index 4
    private const string Shukran = "شكراً";    // tanween U+064B last

    [Theory]
    [InlineData('ً', true)] // Arabic fathatan (Mn)
    [InlineData('ָ', true)] // Hebrew qamats (Mn)
    [InlineData('́', true)] // combining acute (Mn)
    [InlineData('‌', true)] // ZWNJ (Persian)
    [InlineData('a', true)]
    [InlineData('_', false)]
    [InlineData(' ', false)]
    [InlineData('.', false)]
    public void IsWordChar(char c, bool expected)
    {
        Assert.Equal(expected, CombiningMarkWordSelection.IsWordChar(c));
    }

    [Theory]
    [InlineData(0, 4)] // Avalonia's "مرحب"
    [InlineData(5, 6)] // Avalonia's "ا"
    [InlineData(4, 5)] // just the mark
    public void SnapToWordEdges_WidensToTheWholeWord(int start, int end)
    {
        var text = "يا " + Marhaban + " صديقي";
        var (s, e) = CombiningMarkWordSelection.SnapToWordEdges(text, start + 3, end + 3);
        Assert.Equal(Marhaban, text[s..e]);
    }

    [Fact]
    public void SnapToWordEdges_TrailingMark()
    {
        var text = Shukran + " جزيلا";
        var (s, e) = CombiningMarkWordSelection.SnapToWordEdges(text, 0, 4);
        Assert.Equal(Shukran, text[s..e]);
    }

    [Theory]
    [InlineData("hello brave world", 6, 11)]
    [InlineData("foo_bar baz", 0, 3)]
    [InlineData("hello, world", 5, 6)]
    public void SnapToWordEdges_LeavesPlainTextAlone(string text, int start, int end)
    {
        Assert.Equal((start, end), CombiningMarkWordSelection.SnapToWordEdges(text, start, end));
    }

    [Fact]
    public void PreviousWordStart_IncludesTheMark()
    {
        var text = "قال " + Shukran;
        Assert.Equal(4, CombiningMarkWordSelection.PreviousWordStart(text, text.Length));
    }

    [Fact]
    public void NextWordEnd_IncludesTheMarkAndFollowingSpace()
    {
        var text = Marhaban + " يا";
        Assert.Equal(Marhaban.Length + 1, CombiningMarkWordSelection.NextWordEnd(text, 0));
    }

    private static (Window window, TextBox textBox) Show(string text, FlowDirection flowDirection = FlowDirection.LeftToRight)
    {
        CombiningMarkWordSelection.Register();
        var textBox = new TextBox { AcceptsReturn = true, Text = text, Width = 400, FontSize = 14, FlowDirection = flowDirection };
        var window = new Window { Width = 500, Height = 200, Content = textBox };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        textBox.Focus();
        Dispatcher.UIThread.RunJobs();
        return (window, textBox);
    }

    private static KeyModifiers WordModifiers =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.WholeWordTextActionModifiers ?? KeyModifiers.Control;

    private static RawInputModifiers RawWordModifiers =>
        WordModifiers == KeyModifiers.Alt ? RawInputModifiers.Alt : RawInputModifiers.Control;

    [AvaloniaFact]
    public void SnapSelection_FixesAvaloniasHalfWordSelection()
    {
        var (window, textBox) = Show(Marhaban + " يا");
        try
        {
            textBox.SelectionStart = 0;
            textBox.SelectionEnd = 4; // what Avalonia's double-click selected
            CombiningMarkWordSelection.SnapSelection(textBox);
            Assert.Equal(Marhaban, textBox.SelectedText);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void DoubleClick_SelectsWholeWordWithMark()
    {
        var (window, textBox) = Show("hello " + Marhaban + " world");
        try
        {
            var presenter = textBox.GetVisualDescendants().OfType<TextPresenter>().First();
            var rect = presenter.TextLayout.HitTestTextPosition(7);
            var point = presenter.TranslatePoint(new Point(rect.X + 1, rect.Y + rect.Height / 2), window)!.Value;

            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(Marhaban, textBox.SelectedText);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void WordBackspace_DeletesWholeWordWithTrailingMark()
    {
        var (window, textBox) = Show("قال " + Shukran);
        try
        {
            textBox.CaretIndex = textBox.Text!.Length;
            window.KeyPress(Key.Back, RawWordModifiers, PhysicalKey.Backspace, null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("قال ", textBox.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void WordDelete_DeletesWholeWordWithMark()
    {
        var (window, textBox) = Show(Marhaban + " يا");
        try
        {
            textBox.CaretIndex = 0;
            window.KeyPress(Key.Delete, RawWordModifiers, PhysicalKey.Delete, null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("يا", textBox.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void WordBackspace_PlainTextUnchanged()
    {
        var (window, textBox) = Show("hello world");
        try
        {
            textBox.CaretIndex = textBox.Text!.Length;
            window.KeyPress(Key.Back, RawWordModifiers, PhysicalKey.Backspace, null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("hello ", textBox.Text);
        }
        finally
        {
            window.Close();
        }
    }
    private const string Series = "هذا المسلسل وكل ما فيه";   // "المسلسل" is 4..11

    [AvaloniaTheory]
    [InlineData("this series and all", 11, "this  and all")]
    [InlineData("ab\tcd ef", 5, "ab\t ef")]
    [InlineData("هذا المسلسل وكل ما فيه", 11, "هذا  وكل ما فيه")]
    [InlineData("foo... bar", 6, "foo bar")]
    public void WordBackspace_KeepsTheSpaceBeforeTheWord(string text, int caret, string expected)
    {
        var (window, textBox) = Show(text);
        try
        {
            textBox.CaretIndex = caret;
            window.KeyPress(Key.Back, RawWordModifiers, PhysicalKey.Backspace, null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(expected, textBox.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void WordBackspace_AtLineStartJoinsLines()
    {
        var (window, textBox) = Show("foo\nbar");
        try
        {
            textBox.CaretIndex = 4;
            window.KeyPress(Key.Back, RawWordModifiers, PhysicalKey.Backspace, null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("foobar", textBox.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RightToLeft_ShiftLeftShrinksWordSelectionFromCtrlShiftRight()
    {
        var (window, textBox) = Show(Series, FlowDirection.RightToLeft);
        try
        {
            // Caret on the visual right of "المسلسل" (its logical start); Ctrl+Shift+Right selects
            // the word before it on screen, Ctrl+Shift+Left the word itself.
            textBox.CaretIndex = 11;
            PressWord(window, Key.Right, shift: true);
            Assert.Equal("المسلسل", textBox.SelectedText);

            PressShift(window, Key.Left);
            Assert.Equal("لمسلسل", textBox.SelectedText);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RightToLeft_ShiftRightShrinksWordSelectionFromCtrlShiftLeft()
    {
        var (window, textBox) = Show(Series, FlowDirection.RightToLeft);
        try
        {
            textBox.CaretIndex = 4;
            PressWord(window, Key.Left, shift: true);
            Assert.Equal("المسلسل", textBox.SelectedText);

            PressShift(window, Key.Right);
            Assert.Equal("المسلس", textBox.SelectedText);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RightToLeft_CtrlArrowsMoveCaretWithTheScreen()
    {
        var (window, textBox) = Show(Series, FlowDirection.RightToLeft);
        try
        {
            textBox.CaretIndex = 0;
            PressWord(window, Key.Left, shift: false);
            Assert.Equal(3, textBox.CaretIndex);
            Assert.Equal(textBox.SelectionStart, textBox.SelectionEnd);

            PressWord(window, Key.Right, shift: false);
            Assert.Equal(0, textBox.CaretIndex);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RightToLeft_CtrlArrowsCrossLines()
    {
        var (window, textBox) = Show("هذا\r\nوكل", FlowDirection.RightToLeft);
        try
        {
            textBox.CaretIndex = 3;
            PressWord(window, Key.Left, shift: false);
            Assert.Equal(5, textBox.CaretIndex);

            PressWord(window, Key.Right, shift: false);
            Assert.Equal(3, textBox.CaretIndex);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void LeftToRight_CtrlArrowsUnchanged()
    {
        var (window, textBox) = Show("this series and all");
        try
        {
            textBox.CaretIndex = 11;
            PressWord(window, Key.Left, shift: true);
            Assert.Equal("series", textBox.SelectedText);

            PressShift(window, Key.Right);
            Assert.Equal("eries", textBox.SelectedText);
        }
        finally
        {
            window.Close();
        }
    }

    private static void PressWord(Window window, Key key, bool shift)
    {
        var modifiers = RawWordModifiers | (shift ? RawInputModifiers.Shift : RawInputModifiers.None);
        window.KeyPress(key, modifiers, key == Key.Left ? PhysicalKey.ArrowLeft : PhysicalKey.ArrowRight, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void PressShift(Window window, Key key)
    {
        window.KeyPress(key, RawInputModifiers.Shift, key == Key.Left ? PhysicalKey.ArrowLeft : PhysicalKey.ArrowRight, null);
        Dispatcher.UIThread.RunJobs();
    }
}
