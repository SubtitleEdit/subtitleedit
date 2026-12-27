using Avalonia.Controls;
using Avalonia.Controls.Presenters;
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
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.MainHelpers;
using Nikse.SubtitleEdit.Logic.Config;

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
    public void MainWindowConfiguresBothSubtitleEditors(bool colorTags)
    {
        using var settings = new SettingsScope("Appearance.SubtitleTextBoxColorTags", "General.LibMpvPath");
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
}
