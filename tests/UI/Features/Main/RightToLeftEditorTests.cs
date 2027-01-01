using System;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Controls;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Edit.Find;
using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.MainHelpers;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Features.Shared.TextBoxUtils;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.ValueConverters;

namespace UITests.Features.Main;

public class RightToLeftEditorTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }
    }

    private (Window Window, TextBox Box, TextPresenter Presenter) Show(bool colorTags, string text)
    {
        TextBox box = colorTags ? new SyntaxHighlightingTextBox() : new TextBox();
        box.AcceptsReturn = true;
        box.TextWrapping = TextWrapping.Wrap;
        box.FontSize = 24;
        RightToLeftHelper.FollowContentDirection(box);
        box.Text = text;

        var window = new Window { Content = box, Width = 520, Height = 200 };
        _windows.Add(window);
        window.Styles.Add((Styles)AvaloniaXamlLoader.Load(new Uri("avares://SubtitleEdit/Styles.axaml")));
        window.Show();
        Settle(window);
        box.Focus();
        Assert.True(box.IsFocused);
        return (window, box, box.GetVisualDescendants().OfType<TextPresenter>().Single());
    }

    private static void Settle(Window window)
    {
        for (var pump = 0; pump < 5; pump++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }

    [AvaloniaTheory]
    [InlineData(false, "\r\n", "שלום עולם")]
    [InlineData(true, "\r\n", "שלום עולם")]
    [InlineData(false, "\n", "שלום עולם")]
    [InlineData(true, "\n", "שלום עולם")]
    [InlineData(false, "\n", "שלום abc")]
    [InlineData(true, "\n", "שלום abc")]
    [InlineData(false, "\n", "שלום 😀")]
    [InlineData(true, "\n", "שלום 😀")]
    [InlineData(false, "\n", "שָׁלוֹם")]
    [InlineData(true, "\n", "שָׁלוֹם")]
    public void EndInHebrewStopsBeforeTheLineBreak(bool colorTags, string lineBreak, string first)
    {
        var (window, box, presenter) = Show(colorTags, first + lineBreak + "שורה שנייה");
        box.CaretIndex = 2;
        Settle(window);
        var caretY = presenter.CursorRectangle.Y;

        window.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, string.Empty);
        Settle(window);

        Assert.Equal(first.Length, box.CaretIndex);
        Assert.Equal(first.Length, presenter.CaretIndex);
        Assert.Equal(caretY, presenter.CursorRectangle.Y);
        window.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, string.Empty);
        Settle(window);
        Assert.Equal(first.Length, box.CaretIndex);
        Assert.Equal(first.Length, presenter.CaretIndex);
        window.KeyTextInput("!");
        Settle(window);
        Assert.Equal(first + "!" + lineBreak + "שורה שנייה", box.Text);
    }

    [AvaloniaTheory]
    [InlineData(false, "\n")]
    [InlineData(true, "\n")]
    [InlineData(false, "\r\n")]
    [InlineData(true, "\r\n")]
    public void ShiftEndInHebrewKeepsTheNextLineSeparate(bool colorTags, string lineBreak)
    {
        const string line = "שלום עולם";
        var last = lineBreak + "שורה שנייה";
        var (window, box, presenter) = Show(colorTags, line + last);
        box.CaretIndex = 5;
        Settle(window);
        var y = presenter.CursorRectangle.Y;

        window.KeyPress(Key.End, RawInputModifiers.Shift, PhysicalKey.End, string.Empty);
        Settle(window);

        Assert.Equal("עולם", box.SelectedText);
        Assert.Equal(line.Length, presenter.CaretIndex);
        Assert.Equal(y, presenter.CursorRectangle.Y);
        window.KeyTextInput("!");
        Settle(window);
        Assert.Equal("שלום !" + last, box.Text);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void RtlLineBreaksRespectTheColorTagsSetting(bool colorTags)
    {
        var (_, _, presenter) = Show(colorTags, "<i>שלום</i> עולם\nשורה שנייה");
        var foregrounds = presenter.TextLayout.TextLines[0].TextRuns
            .Where(run => !run.Text.IsEmpty && !string.IsNullOrWhiteSpace(run.Text.ToString()))
            .Select(run => run.Properties?.ForegroundBrush)
            .Distinct();

        Assert.Equal(colorTags, foregrounds.Count() > 1);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ControlShiftOverridesContentDirectionWhileEditing(bool colorTags)
    {
        var (window, box, _) = Show(colorTags, "שלום עולם");
        Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);

        window.KeyPress(Key.LeftShift, RawInputModifiers.Control | RawInputModifiers.Shift,
            PhysicalKey.ShiftLeft, string.Empty);
        window.KeyRelease(Key.LeftShift, RawInputModifiers.Control, PhysicalKey.ShiftLeft, string.Empty);
        Settle(window);
        Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);

        box.CaretIndex = box.Text!.Length;
        window.KeyTextInput("!");
        Settle(window);
        Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);
        Assert.Equal("שלום עולם!", box.Text);

        window.KeyPress(Key.RightShift, RawInputModifiers.Control | RawInputModifiers.Shift,
            PhysicalKey.ShiftRight, string.Empty);
        window.KeyRelease(Key.RightShift, RawInputModifiers.Control, PhysicalKey.ShiftRight, string.Empty);
        Settle(window);
        Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);
    }

    [AvaloniaFact]
    public void DisablingControlShiftRestoresContentDirectionAndIgnoresBothShiftKeys()
    {
        var general = Se.Settings.General;
        var original = general.AllowCtrlShiftToChangeTextDirection;
        try
        {
            general.AllowCtrlShiftToChangeTextDirection = true;
            var (window, box, _) = Show(true, "שלום עולם");
            void PressControlShift(Key key, PhysicalKey physicalKey)
            {
                window.KeyPress(key, RawInputModifiers.Control | RawInputModifiers.Shift, physicalKey, string.Empty);
                window.KeyRelease(key, RawInputModifiers.Control, physicalKey, string.Empty);
                Settle(window);
            }

            PressControlShift(Key.LeftShift, PhysicalKey.ShiftLeft);
            Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);

            general.AllowCtrlShiftToChangeTextDirection = false;
            RightToLeftHelper.SetRightToLeftForDataGridAndText(window);
            Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);
            PressControlShift(Key.LeftShift, PhysicalKey.ShiftLeft);
            Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);

            box.Text = "English";
            PressControlShift(Key.RightShift, PhysicalKey.ShiftRight);
            Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);
        }
        finally
        {
            general.AllowCtrlShiftToChangeTextDirection = original;
        }
    }

    [AvaloniaFact]
    public void DirectionOverrideSurvivesContentAndModeChangesAndPreservesSelection()
    {
        var (window, box, _) = Show(true, "שלום עולם");
        box.SelectionStart = 2;
        box.SelectionEnd = 5;
        Settle(window);
        var caret = box.CaretIndex;

        window.KeyPress(Key.LeftShift, RawInputModifiers.Shift, PhysicalKey.ShiftLeft, string.Empty);
        window.KeyPress(Key.RightCtrl, RawInputModifiers.Control | RawInputModifiers.Shift,
            PhysicalKey.ControlRight, string.Empty);
        window.KeyRelease(Key.RightCtrl, RawInputModifiers.Shift, PhysicalKey.ControlRight, string.Empty);
        window.KeyRelease(Key.LeftShift, RawInputModifiers.None, PhysicalKey.ShiftLeft, string.Empty);
        Settle(window);

        Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);
        Assert.Equal("שלום עולם", box.Text);
        Assert.Equal(2, box.SelectionStart);
        Assert.Equal(5, box.SelectionEnd);
        Assert.Equal(caret, box.CaretIndex);

        box.Text = "שורה אחרת";
        RightToLeftHelper.SetRightToLeftForDataGridAndText(window);
        Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);

        window.KeyPress(Key.RightShift, RawInputModifiers.Shift, PhysicalKey.ShiftRight, string.Empty);
        window.KeyPress(Key.LeftCtrl, RawInputModifiers.Control | RawInputModifiers.Shift,
            PhysicalKey.ControlLeft, string.Empty);
        window.KeyRelease(Key.RightShift, RawInputModifiers.Control, PhysicalKey.ShiftRight, string.Empty);
        window.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, string.Empty);
        Settle(window);
        box.Text = "English text";
        Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);
    }

    [AvaloniaFact]
    public void ControlShiftLetterDoesNotOverrideDirectionEvenWhenTheWindowHandlesIt()
    {
        var (window, box, _) = Show(false, "שלום עולם");
        window.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.S)
            {
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        window.KeyPress(Key.LeftShift, RawInputModifiers.Control | RawInputModifiers.Shift,
            PhysicalKey.ShiftLeft, string.Empty);
        window.KeyPress(Key.S, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.S, string.Empty);
        window.KeyRelease(Key.LeftShift, RawInputModifiers.Control, PhysicalKey.ShiftLeft, string.Empty);
        Settle(window);

        Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);
    }

    [AvaloniaFact]
    public void LosingFocusCancelsPendingDirectionChange()
    {
        var (window, box, _) = Show(false, "שלום עולם");
        window.KeyPress(Key.LeftShift, RawInputModifiers.Control | RawInputModifiers.Shift,
            PhysicalKey.ShiftLeft, string.Empty);
        window.Focusable = true;
        window.Focus();
        Assert.False(box.IsFocused);
        box.Focus();
        window.KeyRelease(Key.LeftShift, RawInputModifiers.Control, PhysicalKey.ShiftLeft, string.Empty);
        Settle(window);

        Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);
        box.Text = "English";
        Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void BidiMarkersPreserveTextSelectionAndDeletion(bool colorTags)
    {
        const string controls = "\u061C\u200E\u200F\u202A\u202B\u202C\u202D\u202E\u2066\u2067\u2068\u2069";
        var (window, box, presenter) = Show(colorTags, "a\u200Fb");
        var hiddenWidth = presenter.TextLayout.Width;
        box.SelectionStart = 1;
        box.SelectionEnd = 2;
        box.SetValue(SyntaxHighlightingTextPresenter.ShowBidiMarkersProperty, true);
        Settle(window);
        Assert.True(presenter.TextLayout.Width > hiddenWidth + box.FontSize);
        Assert.Equal("\u200F", box.SelectedText);
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, string.Empty);
        Assert.Equal("ab", box.Text);

        foreach (var control in controls)
        {
            box.Text = control.ToString();
            Settle(window);
            Assert.True(presenter.TextLayout.WidthIncludingTrailingWhitespace > box.FontSize,
                $"No marker for U+{(int)control:X4}");
            Assert.Equal(control.ToString(), box.Text);
        }

        box.Text = "a\u200Fb";
        box.SetValue(SyntaxHighlightingTextPresenter.ShowBidiMarkersProperty, false);
        Settle(window);
        Assert.Equal(hiddenWidth, presenter.TextLayout.Width);
    }

    [AvaloniaTheory]
    [InlineData(false, "سلام\nHello!", 1)]
    [InlineData(true, "Hello!\r\nسلام", 0)]
    public void BilingualEditorUsesEachLinesDirection(bool colorTags, string text, int english)
    {
        var (window, box, presenter) = Show(colorTags, text);
        var lines = presenter.TextLayout.TextLines;
        Assert.Equal(2, lines.Count);
        Assert.Equal(0, lines[english].Start);
        Assert.True(lines[1 - english].Start > 100);
        box.CaretIndex = text.IndexOf("Hello", StringComparison.Ordinal);
        Settle(window);
        Assert.True(presenter.CursorRectangle.X < 5);
        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, string.Empty);
        Settle(window);
        Assert.Equal(text.IndexOf("Hello", StringComparison.Ordinal) + 1, box.CaretIndex);
        window.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, string.Empty);
        Settle(window);
        Assert.Equal(text.IndexOf('!') + 1, box.CaretIndex);
        Assert.Equal(text, box.Text);

        var persianStart = text.IndexOf("سلام", StringComparison.Ordinal);
        box.CaretIndex = persianStart;
        Settle(window);
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, string.Empty);
        Settle(window);
        Assert.Equal(persianStart + 1, box.CaretIndex);
        Assert.Equal(0, presenter.TextLayout.TextLines[english].Start);

        // A manual override must invalidate the layout even if the box is already RTL.
        window.KeyPress(Key.RightShift, RawInputModifiers.Control | RawInputModifiers.Shift,
            PhysicalKey.ShiftRight, string.Empty);
        window.KeyRelease(Key.RightShift, RawInputModifiers.Control, PhysicalKey.ShiftRight, string.Empty);
        Settle(window);
        Assert.All(presenter.TextLayout.TextLines, line => Assert.True(line.Start > 100));
    }

    [AvaloniaFact]
    public void GridKeepsControlsInvisibleWhenEditorMarkersAreEnabled()
    {
        using var settings = new SettingsScope("Appearance.SubtitleGridFormattingType", "Appearance.ShowUnicodeControlCharacters");
        Se.Settings.Appearance.ShowUnicodeControlCharacters = true;
        var converter = new TextWithSubtitleSyntaxHighlightingConverter();
        const string text = "abc\u202Bسلام\u202C!";
        foreach (var mode in Enum.GetValues<SubtitleGridFormattingTypes>())
        {
            Se.Settings.Appearance.SubtitleGridFormattingType = (int)mode;
            var inlines = (InlineCollection)converter.Convert($"<i>{text}</i>", typeof(InlineCollection), null, CultureInfo.InvariantCulture);
            var runs = inlines.OfType<Run>().ToList();
            Assert.Contains(text, string.Concat(runs.Select(r => r.Text)));
            Assert.DoesNotContain(runs, r => r.FontFamily == BidiMarkers.Font);
            if (mode == SubtitleGridFormattingTypes.ShowFormatting)
            {
                Assert.Equal(FontStyle.Italic, runs.Single(r => r.Text!.Contains("سلام")).FontStyle);
            }
        }
    }

    [AvaloniaFact]
    public void UnicodeButtonsAreOptInAndPreserveSelectedText()
    {
        Assert.Empty(new SeAppearance().TextBoxUnicodeButtons);
        var (window, box, _) = Show(true, "abc");
        var wrapper = new TextBoxWrapper(box);
        foreach (var choice in BidiControlButton.Choices)
        {
            box.Text = "abc";
            wrapper.Select(1, 0);
            choice.Insert(wrapper);
            Assert.Equal($"a{choice.Character}bc", box.Text);
            Assert.Equal(2, box.CaretIndex);

            box.Text = "abc";
            box.SelectionStart = 2;
            box.SelectionEnd = 1;
            choice.Insert(wrapper);
            Settle(window);
            var expected = choice.Label switch
            {
                "LRE" or "RLE" => $"a{choice.Character}b\u202Cc",
                "LRI" or "RLI" => $"a{choice.Character}b\u2069c",
                "PDF" or "PDI" => $"ab{choice.Character}c",
                _ => $"a{choice.Character}bc",
            };
            Assert.Equal(expected, box.Text);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void MainWindowConfiguresBothSubtitleEditors(bool colorTags)
    {
        using var settings = new SettingsScope("Appearance.SubtitleTextBoxColorTags", "General.LibMpvPath",
            "Appearance.TextBoxUnicodeButtons", "Appearance.ShowUnicodeControlCharacters");
        Se.Settings.Appearance.TextBoxUnicodeButtons = ["LRI", BidiControlButton.VisibilityKey];
        Se.Settings.Appearance.ShowUnicodeControlCharacters = false;
        Se.Settings.Appearance.SubtitleTextBoxColorTags = colorTags;
        // No video is loaded; suppress the Windows startup download prompt so it
        // cannot disable keyboard input to the main window under test.
        Se.Settings.General.LibMpvPath = "headless-test-no-video";
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        var previousServices = Locator.Services;
        using var provider = services.BuildServiceProvider();
        var window = new Window { Width = 1400, Height = 900 };
        MainViewModel? vm = null;
        try
        {
            Locator.Services = provider;
            MainView.NextHostWindow = window;
            var view = new MainView();
            window.Content = view;
            window.Show();
            Settle(window);
            vm = (MainViewModel)view.DataContext!;
            vm.ShowColumnOriginalText = true;
            vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph("שלום עולם\nשורה שנייה", 0, 2000), null!)
            {
                OriginalText = "שלום עולם\nשורה שנייה",
                Number = 1,
            });
            vm.SelectedSubtitleIndex = 0;
            vm.SubtitleGrid.SelectedItem = vm.Subtitles[0];
            Settle(window);

            foreach (var wrapper in new[] { vm.EditTextBox, vm.EditTextBoxOriginal })
            {
                var box = Assert.IsAssignableFrom<TextBox>(wrapper.TextControl);
                Assert.Equal(colorTags, box is SyntaxHighlightingTextBox);
                Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);
                box.Focus();
                Assert.True(box.IsFocused);
                window.KeyPress(Key.LeftShift, RawInputModifiers.Control | RawInputModifiers.Shift,
                    PhysicalKey.ShiftLeft, string.Empty);
                window.KeyRelease(Key.LeftShift, RawInputModifiers.Control, PhysicalKey.ShiftLeft, string.Empty);
                Settle(window);
                Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);

                box.CaretIndex = 2;
                window.KeyPress(Key.End, RawInputModifiers.None, PhysicalKey.End, string.Empty);
                Settle(window);
                Assert.Equal("שלום עולם".Length, box.CaretIndex);

                var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content is "LRI");
                wrapper.Select(0, 4);
                TextBoxButtonTestHelper.Click(window, button);
                Assert.StartsWith("\u2066שלום\u2069", wrapper.Text);
                var toggle = window.GetVisualDescendants().OfType<ToggleButton>()
                    .Single(b => b.Content is BidiControlButton.VisibilitySymbol);
                Assert.False(toggle.IsChecked);
                TextBoxButtonTestHelper.Click(window, toggle);
                Assert.True(toggle.IsChecked);
                Assert.True(Se.Settings.Appearance.ShowUnicodeControlCharacters);
                Assert.True(box.GetValue(SyntaxHighlightingTextPresenter.ShowBidiMarkersProperty));
                Assert.True(wrapper.IsFocused);
                Assert.Equal("שלום", wrapper.SelectedText);
                vm.ToggleUnicodeControlCharactersCommand.Execute(null);
                Settle(window);
                Assert.False(toggle.IsChecked);
                Assert.False(box.GetValue(SyntaxHighlightingTextPresenter.ShowBidiMarkersProperty));
            }
        }
        finally
        {
            if (vm != null)
            {
                window.Closing -= vm.OnClosing;
            }
            window.Close();
            Locator.Services = previousServices;
        }
    }

    // نیم‌فاصله with an explicit ZWNJ (U+200C) between the two segments. In a
    // left-to-right paragraph Avalonia renders this with the segments swapped, so
    // the box must flow right-to-left for the text to read correctly.
    private const string PersianWithZwnj = "نیم\u200Cفاصله";

    private Window ShowContent(Control content)
    {
        RightToLeftHelper.RegisterTextDirectionHandlers();
        var window = new Window { Content = content, Width = 520, Height = 200 };
        _windows.Add(window);
        window.Show();
        Settle(window);
        return window;
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DialogTextBoxFollowsContentInEitherMode(bool rightToLeftMode)
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = rightToLeftMode;

        var box = new TextBox();
        ShowContent(box);

        // Empty: typing starts on the side matching the active mode.
        Assert.Equal(
            rightToLeftMode ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            box.FlowDirection);

        box.Text = PersianWithZwnj;
        Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);

        // A single letter the old word-list detection missed still counts.
        box.Text = "ژ";
        Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);

        box.Text = "English";
        Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);

        box.Text = string.Empty;
        Assert.Equal(
            rightToLeftMode ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            box.FlowDirection);
    }

    [AvaloniaFact]
    public void AutoCompleteAndEditableComboBoxInnerTextBoxesFollowContent()
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = false;

        var autoComplete = new AutoCompleteBox { Text = PersianWithZwnj };
        var comboBox = new ComboBox { IsEditable = true, Text = PersianWithZwnj };
        var window = ShowContent(new StackPanel { Children = { autoComplete, comboBox } });
        Settle(window);

        var innerBoxes = window.GetVisualDescendants().OfType<TextBox>().ToList();
        Assert.Equal(2, innerBoxes.Count);
        Assert.All(innerBoxes, box => Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection));
    }

    [AvaloniaFact]
    public void PasswordAndNumericInnerTextBoxesStayLeftToRight()
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = false;

        var password = new TextBox { PasswordChar = '●', Text = PersianWithZwnj };
        var numeric = new NumericUpDown { Value = 12 };
        var timeCode = new TimeCodeUpDown();
        var window = ShowContent(new StackPanel { Children = { password, numeric, timeCode } });
        Settle(window);

        Assert.Equal(FlowDirection.LeftToRight, password.FlowDirection);

        // Even if right-to-left text is forced into them, digits and mask literals
        // keep their left-to-right order.
        var innerBoxes = window.GetVisualDescendants().OfType<TextBox>()
            .Where(box => box != password)
            .ToList();
        Assert.Equal(2, innerBoxes.Count);
        foreach (var inner in innerBoxes)
        {
            inner.Text = PersianWithZwnj;
            Assert.Equal(FlowDirection.LeftToRight, inner.FlowDirection);
        }
    }

    [AvaloniaFact]
    public void TextBlockWithRightToLeftTextFollowsContentAndLatinBlocksAreLeftAlone()
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = false;

        var block = new TextBlock { Text = PersianWithZwnj };
        var latinBlock = new TextBlock { Text = "English", FlowDirection = FlowDirection.RightToLeft };
        var inlinesBlock = new TextBlock { Inlines = new InlineCollection { new Run(PersianWithZwnj) } };
        ShowContent(new StackPanel { Children = { block, latinBlock, inlinesBlock } });

        Assert.Equal(FlowDirection.RightToLeft, block.FlowDirection);
        Assert.Equal(FlowDirection.RightToLeft, inlinesBlock.FlowDirection);

        // Never held right-to-left text: the direction it was given stands.
        Assert.Equal(FlowDirection.RightToLeft, latinBlock.FlowDirection);

        // Once flipped, a block keeps following its content.
        block.Text = "English";
        Assert.Equal(FlowDirection.LeftToRight, block.FlowDirection);
    }

    [AvaloniaFact]
    public void TextBlockFollowsInlineCollectionChangesAfterLoad()
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = false;
        RightToLeftHelper.RegisterTextDirectionHandlers();

        // RegexRulesWindow.RenderSegments clears and refills the same
        // collection, which raises no InlinesProperty change.
        var block = new SelectableTextBlock { Inlines = new InlineCollection { new Run("English") } };
        var window = ShowContent(block);
        Settle(window);
        Assert.Equal(FlowDirection.LeftToRight, block.FlowDirection);

        block.Inlines!.Clear();
        block.Inlines.Add(new Run(PersianWithZwnj));
        Settle(window);
        Assert.Equal(FlowDirection.RightToLeft, block.FlowDirection);

        block.Inlines.Clear();
        block.Inlines.Add(new Span { Inlines = new InlineCollection { new Run("English") } });
        Settle(window);
        Assert.Equal(FlowDirection.LeftToRight, block.FlowDirection);
    }

    [AvaloniaFact]
    public void TextBlockWithLatinRunsIsLeftToRightEvenInRightToLeftMode()
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = true;
        RightToLeftHelper.RegisterTextDirectionHandlers();

        var block = new TextBlock { Inlines = new InlineCollection { new Run(PersianWithZwnj) } };
        var window = ShowContent(block);
        Settle(window);
        Assert.Equal(FlowDirection.RightToLeft, block.FlowDirection);

        // Inline-only content leaves Text empty; Latin runs are still
        // left-to-right content, not a reason to fall back to the mode.
        block.Inlines = new InlineCollection { new Run("English") };
        Settle(window);
        Assert.Equal(FlowDirection.LeftToRight, block.FlowDirection);

        // Only empty or whitespace-only content falls back to the mode.
        block.Inlines = new InlineCollection { new Run("   ") };
        Settle(window);
        Assert.Equal(FlowDirection.RightToLeft, block.FlowDirection);
    }

    [AvaloniaFact]
    public void TextBlockFollowsRunTextEditedInPlace()
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = false;
        RightToLeftHelper.RegisterTextDirectionHandlers();

        var run = new Run("English");
        var block = new TextBlock { Inlines = new InlineCollection { run } };
        var window = ShowContent(block);
        Settle(window);
        Assert.Equal(FlowDirection.LeftToRight, block.FlowDirection);

        // Editing a run in place raises no collection change.
        run.Text = PersianWithZwnj;
        Settle(window);
        Assert.Equal(FlowDirection.RightToLeft, block.FlowDirection);

        run.Text = "English";
        Settle(window);
        Assert.Equal(FlowDirection.LeftToRight, block.FlowDirection);
    }

    [AvaloniaFact]
    public void TextBlockWithManyRunsAddedOneByOneFollowsContent()
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = false;
        RightToLeftHelper.RegisterTextDirectionHandlers();

        // Previews add runs one by one; direction tracking must stay
        // incremental instead of rescanning every run on each addition.
        var block = new SelectableTextBlock { Inlines = new InlineCollection() };
        var window = ShowContent(block);
        Settle(window);

        for (var i = 0; i < 8000; i++)
        {
            block.Inlines!.Add(new Run("a"));
        }

        Settle(window);
        Assert.Equal(FlowDirection.LeftToRight, block.FlowDirection);

        block.Inlines.Add(new Run(PersianWithZwnj));
        Settle(window);
        Assert.Equal(FlowDirection.RightToLeft, block.FlowDirection);

        block.Inlines.Clear();
        block.Inlines.Add(new Run("English"));
        Settle(window);
        Assert.Equal(FlowDirection.LeftToRight, block.FlowDirection);
    }

    [AvaloniaFact]
    public void TextBlockCountsReAddedInlinesAgain()
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = false;
        RightToLeftHelper.RegisterTextDirectionHandlers();

        var span = new Span { Inlines = new InlineCollection { new Run(PersianWithZwnj) } };
        var persian = new InlineCollection { span };
        var block = new TextBlock { Inlines = persian };
        var window = ShowContent(block);
        Settle(window);
        Assert.Equal(FlowDirection.RightToLeft, block.FlowDirection);

        // Removing and re-adding the same span instance must recount it.
        block.Inlines!.Remove(span);
        block.Inlines.Add(new Run("English"));
        Settle(window);
        Assert.Equal(FlowDirection.LeftToRight, block.FlowDirection);

        block.Inlines.Clear();
        block.Inlines.Add(span);
        Settle(window);
        Assert.Equal(FlowDirection.RightToLeft, block.FlowDirection);

        // Switching the whole collection away and back must recount it too.
        block.Inlines = new InlineCollection { new Run("English") };
        Settle(window);
        Assert.Equal(FlowDirection.LeftToRight, block.FlowDirection);

        block.Inlines = persian;
        Settle(window);
        Assert.Equal(FlowDirection.RightToLeft, block.FlowDirection);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void MixedScriptFilePathKeepsLeftToRightVisualOrder(bool rightToLeftMode)
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = rightToLeftMode;
        RightToLeftHelper.RegisterTextDirectionHandlers();

        // Recent-file header configuration from InitMenu.PopulateRecentMenu.
        const string path = "/Users/me/فیلم/movie.srt";
        var block = new TextBlock
        {
            Text = path,
            TextTrimming = TextTrimming.PrefixCharacterEllipsis,
            MaxWidth = 600,
        };
        RightToLeftHelper.KeepLeftToRight(block);
        var box = new TextBox { Text = path };
        var window = ShowContent(new StackPanel { Children = { block, box } });
        Settle(window);

        Assert.Equal(FlowDirection.LeftToRight, block.FlowDirection);
        Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);

        // Visual order: the root slash stays left of the file name.
        var line = block.TextLayout.TextLines[0];
        var slash = line.GetTextBounds(0, 1)[0].Rectangle;
        var fileName = line.GetTextBounds(path.IndexOf("movie", StringComparison.Ordinal), 5)[0].Rectangle;
        Assert.True(slash.X < fileName.X, $"slash at {slash.X}, file name at {fileName.X}");

        var presenter = box.GetVisualDescendants().OfType<TextPresenter>().Single();
        var editorLine = presenter.TextLayout.TextLines[0];
        Assert.True(editorLine.GetTextBounds(0, 1)[0].Rectangle.X <
                    editorLine.GetTextBounds(path.IndexOf("movie", StringComparison.Ordinal), 5)[0].Rectangle.X);

        RightToLeftHelper.SetRightToLeftForDataGridAndText(window);
        Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);
    }

    [AvaloniaTheory]
    [InlineData(@"C:\Users\فیلم\movie.srt")]
    [InlineData(@"\\server\فیلم\movie.srt")]
    [InlineData("~/فیلم/movie.srt")]
    [InlineData("../فیلم/movie.srt")]
    [InlineData("./فیلم/movie.srt")]
    [InlineData("https://example.org/فیلم/movie.srt")]
    public void EditingMixedScriptPathsKeepsComponentOrder(string path)
    {
        var box = new TextBox();
        ShowContent(box);
        box.Text = PersianWithZwnj;
        Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);
        box.Text = path;
        Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);
        box.Text = PersianWithZwnj;
        Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);
    }

    [AvaloniaTheory]
    [InlineData(PersianWithZwnj + " https://example.org")]
    [InlineData("https://example.org " + PersianWithZwnj)]
    [InlineData(@"\s+" + PersianWithZwnj)]
    public void RtlTextWithUrlOrRegexEscapeIsNotAPath(string text)
    {
        var box = new TextBox { Text = text };
        var block = new TextBlock { Text = text };
        ShowContent(new StackPanel { Children = { block, box } });
        Assert.Equal(FlowDirection.RightToLeft, box.FlowDirection);
        Assert.Equal(FlowDirection.RightToLeft, block.FlowDirection);
    }

    [AvaloniaFact]
    public void PathFieldKeepsRelativePathsLeftToRight()
    {
        var box = new TextBox().KeepLeftToRight();
        var window = ShowContent(box);
        box.Text = "videos/فیلم/movie.srt";
        Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);
        RightToLeftHelper.SetRightToLeftForDataGridAndText(window);
        Assert.Equal(FlowDirection.LeftToRight, box.FlowDirection);
    }

    [AvaloniaFact]
    public void MenuItemWithRightToLeftHeaderFollowsContent()
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = false;

        var menu = new Menu { Items = { new MenuItem { Header = PersianWithZwnj } } };
        var window = ShowContent(menu);
        Settle(window);

        var header = window.GetVisualDescendants().OfType<TextBlock>()
            .Single(block => block.Text == PersianWithZwnj);
        Assert.Equal(FlowDirection.RightToLeft, header.FlowDirection);
    }

    [AvaloniaFact]
    public void FindWindowSearchBoxFollowsContent()
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = false;
        RightToLeftHelper.RegisterTextDirectionHandlers();

        var vm = new FindViewModel();
        var window = new FindWindow(vm);
        _windows.Add(window);
        window.Show();
        Settle(window);

        vm.SearchText = PersianWithZwnj;
        Settle(window);
        var inner = window.GetVisualDescendants().OfType<TextBox>().Single();
        Assert.Equal(FlowDirection.RightToLeft, inner.FlowDirection);

        vm.SearchText = "English";
        Settle(window);
        Assert.Equal(FlowDirection.LeftToRight, inner.FlowDirection);
    }

    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    [AvaloniaFact]
    public void MultipleReplaceTypeInAndInlineEditorFollowContent()
    {
        using var settings = new SettingsScope("Appearance.RightToLeft");
        Se.Settings.Appearance.RightToLeft = false;
        RightToLeftHelper.RegisterTextDirectionHandlers();

        var vm = new MultipleReplaceViewModel(new WindowService(new NullServiceProvider()), new FileHelper());
        vm.Nodes.Clear();
        var category = new RuleTreeNode(true) { CategoryName = "c1", IsActive = true };
        vm.Nodes.Add(category);
        var rule = new RuleTreeNode(false)
        {
            Find = PersianWithZwnj,
            ReplaceWith = "x",
            IsActive = true,
            Parent = category,
            Type = MultipleReplaceType.CaseInsensitive,
        };
        category.SubNodes!.Add(rule);

        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Text.", 0, 2000));
        vm.Initialize(subtitle);

        var window = new MultipleReplaceWindow(vm);
        _windows.Add(window);
        window.Show();
        Settle(window);
        vm.SelectedCategory = category;
        Settle(window);

        // The type-in row for new rules.
        vm.NewFind = PersianWithZwnj;
        Settle(window);
        Assert.NotNull(vm.NewFindTextBox);
        Assert.Equal(FlowDirection.RightToLeft, vm.NewFindTextBox!.FlowDirection);

        // The inline editor created by the cell template when the rule is edited.
        vm.SelectedNode = rule;
        Settle(window);
        vm.RulesTableDoubleTapped(nameof(RuleTreeNode.Find));
        Settle(window);
        var inlineBox = window.FocusManager?.GetFocusedElement() as TextBox;
        Assert.NotNull(inlineBox);
        Assert.Equal(FlowDirection.RightToLeft, inlineBox!.FlowDirection);
    }

    [Fact]
    public void ContainsRightToLeftLetterCoversTheWholeScript()
    {
        Assert.True(LanguageAutoDetect.ContainsRightToLeftLetter(PersianWithZwnj));
        Assert.True(LanguageAutoDetect.ContainsRightToLeftLetter("ژ"));
        Assert.True(LanguageAutoDetect.ContainsRightToLeftLetter("ث"));
        Assert.True(LanguageAutoDetect.ContainsRightToLeftLetter("ض"));
        Assert.True(LanguageAutoDetect.ContainsRightToLeftLetter("שלום"));
        Assert.False(LanguageAutoDetect.ContainsRightToLeftLetter("English 123"));
        // Arabic-Indic digits alone are not letters and do not flip a box.
        Assert.False(LanguageAutoDetect.ContainsRightToLeftLetter("١٢٣"));
        Assert.False(LanguageAutoDetect.ContainsRightToLeftLetter(string.Empty));
    }
}
