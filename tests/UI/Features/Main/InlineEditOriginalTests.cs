using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

/// <summary>
/// With the "Inline editing" text box position, the original text box floats over the Original
/// text cell of the selected row just like the text box over the Text cell (#17329) - before,
/// only the Text cell got an editor and the original could not be edited at all.
/// </summary>
public class InlineEditOriginalTests
{
    [AvaloniaTheory]
    [InlineData(FlowDirection.LeftToRight)]
    [InlineData(FlowDirection.RightToLeft)]
    public void InlineMode_EditableOriginal_EditorsCoverTheirOwnCells(FlowDirection direction)
    {
        var (window, vm, oldPosition) = CreateInlineMainViewModel();
        try
        {
            vm.SubtitleGrid.FlowDirection = direction;
            AddLines(vm);
            vm.ShowColumnOriginalText = true;
            vm.IsOriginalReadOnly = false;
            vm.SubtitleGrid.SelectedItem = vm.Subtitles[1];
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            var textHost = GetHost(vm.EditTextBox.TextControl);
            var originalHost = GetHost(vm.EditTextBoxOriginal.TextControl);
            Assert.True(textHost.IsVisible);
            Assert.True(originalHost.IsVisible);
            Assert.Same(textHost.Parent, originalHost.Parent);

            var row = (Control)vm.SubtitleGrid.ContainerFromItem(vm.Subtitles[1])!;
            AssertOverCell(textHost, InitListViewAndEditBox.SubtitleGridColumnKeys.Text);
            AssertOverCell(originalHost, InitListViewAndEditBox.SubtitleGridColumnKeys.OriginalText);

            void AssertOverCell(Border host, string key)
            {
                var label = row.GetVisualDescendants().OfType<TextBlock>().Single(t => Equals(t.Tag, key));
                var cell = (Control)label.Parent!;
                var center = cell.TranslatePoint(new Rect(cell.Bounds.Size).Center, (Canvas)host.Parent!)!.Value;
                Assert.True(host.Bounds.Contains(center));
                Assert.Equal(cell.Bounds.Width, host.Bounds.Width, 1);
                Assert.Equal(center.X, host.Bounds.Center.X, 1);
            }

            // Side by side on the same row, not on top of each other.
            Assert.Equal(Canvas.GetTop(textHost), Canvas.GetTop(originalHost), 1);
            Assert.False(new Rect(Canvas.GetLeft(textHost), 0, textHost.Width, 1)
                .Intersects(new Rect(Canvas.GetLeft(originalHost), 0, originalHost.Width, 1)));
        }
        finally
        {
            Close(window, vm, oldPosition);
        }
    }

    [AvaloniaFact]
    public void InlineMode_ReadOnlyOriginal_DoesNotFloatAnEditor()
    {
        var (window, vm, oldPosition) = CreateInlineMainViewModel();
        try
        {
            AddLines(vm);
            vm.ShowColumnOriginalText = true;
            vm.IsOriginalReadOnly = true;
            vm.SubtitleGrid.SelectedItem = vm.Subtitles[1];
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            Assert.True(GetHost(vm.EditTextBox.TextControl).IsVisible);
            Assert.False(GetHost(vm.EditTextBoxOriginal.TextControl).IsVisible);
        }
        finally
        {
            Close(window, vm, oldPosition);
        }
    }

    [AvaloniaFact]
    public void InlineMode_TextError_ShowsAsBorderAroundTextEditor()
    {
        var oldColorTooLong = Se.Settings.General.ColorTextTooLong;
        var oldMaxLength = Se.Settings.General.SubtitleLineMaximumLength;
        Se.Settings.General.ColorTextTooLong = true;
        Se.Settings.General.SubtitleLineMaximumLength = 20;
        var (window, vm, oldPosition) = CreateInlineMainViewModel();
        try
        {
            AddLines(vm);
            vm.ShowColumnOriginalText = true;
            vm.IsOriginalReadOnly = false;
            vm.SubtitleGrid.SelectedItem = vm.Subtitles[1];
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            // The border is always there, so the text does not move when an error appears (#17394).
            var textHost = GetHost(vm.EditTextBox.TextControl);
            var originalHost = GetHost(vm.EditTextBoxOriginal.TextControl);
            Assert.Equal(new Thickness(2, 1), textHost.BorderThickness);
            Assert.Equal(new Thickness(2, 1), originalHost.BorderThickness);
            Assert.Equal(0, BorderAlpha(textHost));

            // Too long: the cell's error color, now clearly visible around the editor.
            vm.Subtitles[1].Text = "This line is far too long for the limit";
            Dispatcher.UIThread.RunJobs();
            var errorColor = ((ISolidColorBrush)vm.Subtitles[1].TextBackgroundBrush).Color;
            var borderColor = ((ISolidColorBrush)textHost.BorderBrush!).Color;
            Assert.True(borderColor.A >= 220);
            Assert.Equal((errorColor.R, errorColor.G, errorColor.B), (borderColor.R, borderColor.G, borderColor.B));

            // The original cell has no error background, so its editor never gets the border.
            Assert.Equal(0, BorderAlpha(originalHost));

            // Fixed while typing: the border goes away again.
            vm.Subtitles[1].Text = "Short";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, BorderAlpha(textHost));
        }
        finally
        {
            Close(window, vm, oldPosition);
            Se.Settings.General.ColorTextTooLong = oldColorTooLong;
            Se.Settings.General.SubtitleLineMaximumLength = oldMaxLength;
        }
    }

    private static byte BorderAlpha(Border host) => host.BorderBrush is ISolidColorBrush brush ? brush.Color.A : (byte)0;

    private static Border GetHost(Control editor)
    {
        var host = editor.GetVisualAncestors().OfType<Border>().First();
        Assert.IsType<Canvas>(host.Parent);
        return host;
    }

    private static void AddLines(MainViewModel vm)
    {
        for (var i = 0; i < 3; i++)
        {
            vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph($"Translated {i}", i * 2000, i * 2000 + 1500), null!)
            {
                OriginalText = $"Original {i}",
                Number = i + 1,
            });
        }
    }

    private static (Window Window, MainViewModel Vm, string OldPosition) CreateInlineMainViewModel()
    {
        var oldPosition = Se.Settings.Appearance.SubtitleEditBoxPosition;
        Se.Settings.Appearance.SubtitleEditBoxPosition = nameof(SubtitleEditBoxPosition.Inline);

        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var window = new Window { Width = 1200, Height = 800 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        return (window, (MainViewModel)view.DataContext!, oldPosition);
    }

    private static void Close(Window window, MainViewModel vm, string oldPosition)
    {
        Se.Settings.Appearance.SubtitleEditBoxPosition = oldPosition;
        window.Closing -= vm.OnClosing;
        window.Close();
    }
}
