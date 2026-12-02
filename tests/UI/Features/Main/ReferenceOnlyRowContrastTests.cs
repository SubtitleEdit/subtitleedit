using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.Layout;

namespace UITests.Features.Main;

/// <summary>
/// Reference-only rows (an original line with no translation, #13449) are dimmed, but their
/// Original cell holds the very text the translator has to read - fading it too made it
/// low-contrast and hard on the eyes (#17363). Only the other cells are dimmed.
/// </summary>
public class ReferenceOnlyRowContrastTests
{
    [AvaloniaFact]
    public void ReferenceOnlyRow_DimsCellsExceptOriginal()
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
            vm.ShowColumnOriginalText = true;
            var working = new SubtitleLineViewModel
            {
                Text = "Hej verden",
                OriginalText = "Hello world",
                StartTime = TimeSpan.FromSeconds(1),
                EndTime = TimeSpan.FromSeconds(3),
            };
            var reference = new SubtitleLineViewModel
            {
                IsReferenceOnly = true,
                Text = string.Empty,
                OriginalText = "Not translated yet",
                StartTime = TimeSpan.FromSeconds(4),
                EndTime = TimeSpan.FromSeconds(6),
            };
            vm.Subtitles.Add(working);
            vm.Subtitles.Add(reference);
            Dispatcher.UIThread.RunJobs();
            vm.SubtitleGrid.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            var referenceRow = vm.SubtitleGrid.ContainerFromItem(reference)!;
            Assert.Equal(1, referenceRow.Opacity);

            var cells = referenceRow.GetVisualDescendants().OfType<TableViewCell>().ToList();
            Assert.NotEmpty(cells);
            var originalCells = cells.Where(IsOriginalCell).ToList();
            Assert.Single(originalCells);
            Assert.Equal(1, originalCells[0].Opacity);
            Assert.All(cells.Where(c => !IsOriginalCell(c)), c => Assert.True(c.Opacity < 1));

            var workingRow = vm.SubtitleGrid.ContainerFromItem(working)!;
            Assert.All(workingRow.GetVisualDescendants().OfType<TableViewCell>(), c => Assert.Equal(1, c.Opacity));
        }
        finally
        {
            window.Closing -= vm.OnClosing;
            window.Close();
        }
    }

    private static bool IsOriginalCell(TableViewCell cell) =>
        cell.GetVisualDescendants().OfType<TextBlock>()
            .Any(t => t.Tag as string == InitListViewAndEditBox.SubtitleGridColumnKeys.OriginalText);
}
