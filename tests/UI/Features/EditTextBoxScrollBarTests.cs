using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;

namespace UITests.Features;

public class EditTextBoxScrollBarTests
{
    private static (Window Window, MainViewModel Vm) CreateMainView()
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

        return (window, (MainViewModel)view.DataContext!);
    }

    [AvaloniaFact]
    public void SelectingAnotherRow_ScrollsBothEditorsToTop()
    {
        var (window, vm) = CreateMainView();
        try
        {
            vm.Subtitles.Clear();
            vm.ShowColumnOriginalText = true;
            var text = string.Join(Environment.NewLine, Enumerable.Repeat("Long text", 60));
            for (var i = 0; i < 2; i++)
            {
                vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph($"Translation {i} {text}", i * 2000, i * 2000 + 1500), null!)
                {
                    OriginalText = $"Original {i} {text}",
                    Number = i + 1,
                });
            }

            vm.SubtitleGrid.SelectedItem = vm.Subtitles[0];
            Dispatcher.UIThread.RunJobs();

            // Scrolling without moving the caret leaves it at zero on both rows (#17640).
            var editors = new[] { vm.EditTextBox, vm.EditTextBoxOriginal };
            var viewers = editors.Select(editor => editor.TextControl.GetVisualDescendants().OfType<ScrollViewer>().First()).ToArray();
            foreach (var viewer in viewers)
            {
                viewer.Offset = new Vector(0, 200);
            }

            Dispatcher.UIThread.RunJobs();
            Assert.All(viewers, viewer => Assert.True(viewer.Offset.Y > 0));
            Assert.All(editors, editor => Assert.Equal(0, editor.CaretIndex));

            vm.SubtitleGrid.SelectedItem = vm.Subtitles[1];
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(vm.Subtitles[1].Text, vm.EditTextBox.Text);
            Assert.Equal(vm.Subtitles[1].OriginalText, vm.EditTextBoxOriginal.Text);
            Assert.All(viewers, viewer => Assert.Equal(0, viewer.Offset.Y));
        }
        finally
        {
            window.Closing -= vm.OnClosing;
            window.Close();
        }
    }

    /// <summary>
    /// An auto-hiding scrollbar overlays the content it scrolls, so in the edit text box it covered
    /// the last letters of each wrapped line (#15033). The box must give the scrollbar its own column.
    /// </summary>
    [AvaloniaFact]
    public void MainEditTextBox_VerticalScrollBarDoesNotOverlayText()
    {
        var (window, vm) = CreateMainView();
        try
        {
            var textBox = (TextBox)vm.EditTextBox.TextControl;
            Assert.False(ScrollViewer.GetAllowAutoHide(textBox));

            textBox.Text = string.Join(" ", Enumerable.Repeat("word", 2000));
            Dispatcher.UIThread.RunJobs();

            var scrollViewer = textBox.GetVisualDescendants().OfType<ScrollViewer>().First();
            var presenter = scrollViewer.GetVisualDescendants().OfType<ScrollContentPresenter>().First();
            var scrollBar = scrollViewer.GetVisualDescendants().OfType<ScrollBar>()
                .First(sb => sb.Orientation == Avalonia.Layout.Orientation.Vertical);

            Assert.True(scrollBar.IsVisible);
            Assert.True(scrollBar.Bounds.Width > 0);
            Assert.True(presenter.Bounds.Right <= scrollBar.Bounds.Left + 0.5,
                $"text area {presenter.Bounds} runs under the scrollbar {scrollBar.Bounds}");
        }
        finally
        {
            window.Closing -= vm.OnClosing;
            window.Close();
        }
    }
}
