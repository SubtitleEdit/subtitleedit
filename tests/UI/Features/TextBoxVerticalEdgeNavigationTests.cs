using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared.TextBoxUtils;

namespace UITests.Features;

/// <summary>
/// Up on the first line goes to the start of the text, Down on the last line to the end (#17555).
/// </summary>
public class TextBoxVerticalEdgeNavigationTests
{
    private static (Window Window, TextBox TextBox) Show(string text, int caretIndex)
    {
        var textBox = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Text = text,
        };
        TextBoxVerticalEdgeNavigation.Attach(textBox);

        var window = new Window { Width = 600, Height = 300, Content = textBox };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        textBox.Focus();
        textBox.CaretIndex = caretIndex;
        Dispatcher.UIThread.RunJobs();
        return (window, textBox);
    }

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Up_OnFirstLine_MovesCaretToStart()
    {
        var (window, textBox) = Show("Hello there" + Environment.NewLine + "second line", 5);
        try
        {
            Press(window, PhysicalKey.ArrowUp);
            Assert.Equal(0, textBox.CaretIndex);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Down_OnLastLine_MovesCaretToEnd()
    {
        var text = "Hello there" + Environment.NewLine + "second line";
        var (window, textBox) = Show(text, text.Length - 4);
        try
        {
            Press(window, PhysicalKey.ArrowDown);
            Assert.Equal(text.Length, textBox.CaretIndex);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Down_OnFirstLine_StillMovesToNextLine()
    {
        var text = "Hello there" + Environment.NewLine + "second line";
        var (window, textBox) = Show(text, 3);
        try
        {
            Press(window, PhysicalKey.ArrowDown);
            var secondLineStart = text.IndexOf("second", StringComparison.Ordinal);
            Assert.InRange(textBox.CaretIndex, secondLineStart, text.Length - 1);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Up_OnSecondLine_StillMovesToFirstLine()
    {
        var text = "Hello there" + Environment.NewLine + "second line";
        var (window, textBox) = Show(text, text.Length - 3);
        try
        {
            Press(window, PhysicalKey.ArrowUp);
            Assert.InRange(textBox.CaretIndex, 1, "Hello there".Length);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Up_SingleLine_MovesToStart_AndDown_MovesToEnd()
    {
        var (window, textBox) = Show("Only one line", 4);
        try
        {
            Press(window, PhysicalKey.ArrowDown);
            Assert.Equal("Only one line".Length, textBox.CaretIndex);

            Press(window, PhysicalKey.ArrowUp);
            Assert.Equal(0, textBox.CaretIndex);
        }
        finally
        {
            window.Close();
        }
    }

    // The wiring: without the handler on the main edit text box the feature is dead.
    [AvaloniaFact]
    public void MainEditTextBox_UpOnFirstLine_MovesCaretToStart()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var window = new Window { Width = 1200, Height = 800 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var vm = (MainViewModel)view.DataContext!;
        try
        {
            var line = new SubtitleLineViewModel(new Paragraph("Hello there", 1000, 2000), new SubRip()) { Number = 1 };
            vm.Subtitles.Add(line);
            vm.SelectedSubtitle = line;
            Dispatcher.UIThread.RunJobs();

            var textBox = Assert.IsAssignableFrom<TextBox>(vm.EditTextBox.TextControl);
            textBox.Focus();
            textBox.CaretIndex = 5;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Hello there", textBox.Text);
            Assert.Equal(5, textBox.CaretIndex);
            Assert.True(textBox.IsFocused);

            Press(window, PhysicalKey.ArrowUp);

            Assert.Equal(0, textBox.CaretIndex);
        }
        finally
        {
            window.Closing -= vm.OnClosing;
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Up_WithSelectionOnFirstLine_CollapsesSelectionThenMovesToStart()
    {
        var (window, textBox) = Show("Hello there" + Environment.NewLine + "second line", 0);
        try
        {
            textBox.SelectionStart = 2;
            textBox.SelectionEnd = 5;
            Dispatcher.UIThread.RunJobs();

            // The TextBox's own first press collapses the selection (like Left/Right do)...
            Press(window, PhysicalKey.ArrowUp);
            Assert.Equal(textBox.SelectionStart, textBox.SelectionEnd);

            // ...and the next one goes to the start.
            Press(window, PhysicalKey.ArrowUp);
            Assert.Equal(0, textBox.CaretIndex);
        }
        finally
        {
            window.Close();
        }
    }
}
