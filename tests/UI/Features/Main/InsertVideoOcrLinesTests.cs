using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;

namespace UITests.Features.Main;

/// <summary>
/// Lines from "OCR burned-in text for new selection" go in between the existing lines (#18027).
/// </summary>
public class InsertVideoOcrLinesTests
{
    [AvaloniaFact]
    public void Lines_AreInsertedAtTheirTimes_AndExistingLinesAreKept()
    {
        using var layout = new MainLayoutScope();
        var (window, vm) = CreateMainViewModel();
        try
        {
            AddLine(vm, "Answer one", 1000, 2000);
            AddLine(vm, "Answer two", 9000, 10000);

            vm.InsertVideoOcrLines(Ocr(("Question two?", 4000, 5500), ("Question three?", 12000, 13250)));
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(new[] { "Answer one", "Question two?", "Answer two", "Question three?" }, vm.Subtitles.Select(p => p.Text));
            Assert.Equal(new[] { 1, 2, 3, 4 }, vm.Subtitles.Select(p => p.Number));
            Assert.Equal(4000, vm.Subtitles[1].StartTime.TotalMilliseconds);
            Assert.Equal(5500, vm.Subtitles[1].EndTime.TotalMilliseconds);
            Assert.Equal(1500, vm.Subtitles[1].Duration.TotalMilliseconds);
            Assert.Equal(13250, vm.Subtitles[3].EndTime.TotalMilliseconds);
            Assert.Same(vm.Subtitles[1], vm.SelectedSubtitle);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void SmpteTiming_TimesAreBroughtBackToTheRowsClock()
    {
        using var layout = new MainLayoutScope();
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.IsSmpteTimingEnabled = true;

            vm.InsertVideoOcrLines(Ocr(("Question?", 1_001_000, 1_003_002)));

            var row = Assert.Single(vm.Subtitles);
            Assert.Equal(1_000_000, row.StartTime.TotalMilliseconds);
            Assert.Equal(1_002_000, row.EndTime.TotalMilliseconds);
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    [AvaloniaFact]
    public void Assa_LinesGetAStyleAndAssaTags()
    {
        using var layout = new MainLayoutScope();
        var (window, vm) = CreateMainViewModel();
        try
        {
            vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(p => p is AdvancedSubStationAlpha);
            Dispatcher.UIThread.RunJobs();

            vm.InsertVideoOcrLines(Ocr(("<i>Question?</i>", 4000, 5500)));

            var row = Assert.Single(vm.Subtitles);
            Assert.Equal("{\\i1}Question?{\\i0}", row.Text);
            Assert.False(string.IsNullOrEmpty(row.Style));
        }
        finally
        {
            CloseWindow(window, vm);
        }
    }

    private static Subtitle Ocr(params (string Text, int StartMs, int EndMs)[] lines)
    {
        var subtitle = new Subtitle();
        foreach (var (text, startMs, endMs) in lines)
        {
            subtitle.Paragraphs.Add(new Paragraph(text, startMs, endMs));
        }

        return subtitle;
    }

    private static void AddLine(MainViewModel vm, string text, int startMs, int endMs)
    {
        vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph(text, startMs, endMs), null!)
        {
            Number = vm.Subtitles.Count + 1,
        });
    }

    private static (Window Window, MainViewModel Vm) CreateMainViewModel()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        Locator.Services = services.BuildServiceProvider();

        var window = new Window { Width = 1400, Height = 900 };
        MainView.NextHostWindow = window;
        var view = new MainView();
        window.Content = view;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var vm = (MainViewModel)view.DataContext!;
        window.SuppressSaveChangesPromptOnClose(vm);
        return (window, vm);
    }

    private static void CloseWindow(Window window, MainViewModel vm)
    {
        vm.IsSmpteTimingEnabled = false; // mirrored to global settings that frame math reads
        Dispatcher.UIThread.RunJobs(); // the insert posts a select-and-scroll job
        window.Closing -= vm.OnClosing;
        if (window.IsVisible)
        {
            window.Close();
        }
    }
}
