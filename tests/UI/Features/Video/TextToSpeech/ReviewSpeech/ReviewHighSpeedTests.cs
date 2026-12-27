using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.ReviewSpeech;
using Nikse.SubtitleEdit.Logic.Media;
using System.Globalization;

namespace UITests.Features.Video.TextToSpeech.ReviewSpeech;

/// <summary>Lines that had to be sped up a lot are hard to follow, so the review grid marks them.</summary>
public class ReviewHighSpeedTests
{
    [Theory]
    [InlineData(1.0f, false)]
    [InlineData(1.5f, false)]
    [InlineData(1.504f, false)] // reads "1.5"
    [InlineData(1.51f, true)]
    [InlineData(2.5f, true)]
    public void MarksOnlyHighSpeed(float speedFactor, bool isMarked)
    {
        var row = new ReviewRow();

        row.SetSpeed(speedFactor);

        Assert.Equal(isMarked, IsTinted(row.SpeedBackgroundBrush));
    }

    [AvaloniaFact]
    public void GridShowsTheMarkAndClearsItWhenTheSpeedDrops()
    {
        var vm = new ReviewSpeechViewModel(new FolderHelper(), new StubWindowService());
        var window = new ReviewSpeechWindow(vm);
        try
        {
            var engine = new CosyVoice3CrispAsr();
            var voice = PerLineVoiceClone.CreateVoice();
            TtsStepResult Step(double startMs, float speed) => new()
            {
                Paragraph = new Paragraph("Hallo", startMs, startMs + 1000),
                Text = "Hallo",
                Voice = voice,
                EngineName = engine.Name,
                SpeedFactor = speed,
            };
            vm.Initialize([Step(0, 1.2f), Step(2000, 2.25f)], [engine], engine, [voice], voice, [], null, string.Empty, Path.GetTempPath(), null);
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.False(IsTinted(SpeedCell(window, 1.2).Background));
            var fast = SpeedCell(window, 2.25);
            Assert.True(IsTinted(fast.Background));
            var name = AutomationProperties.GetName(fast.FindAncestorOfType<TableViewRow>()!);
            Assert.Contains(2.25.ToString(CultureInfo.CurrentCulture), name); // read by screen readers

            vm.Lines[1].SetSpeed(1.1f); // what regenerating a shorter text does
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(1.1.ToString(CultureInfo.CurrentCulture), ((TextBlock)fast.Child!).Text);
            Assert.False(IsTinted(fast.Background));
        }
        finally
        {
            window.Close();
        }
    }

    private static Border SpeedCell(Window window, double speed) =>
        window.GetVisualDescendants().OfType<Border>()
            .Single(p => p.Child is TextBlock text && text.DataContext is ReviewRow && text.Text == speed.ToString(CultureInfo.CurrentCulture));

    private static bool IsTinted(IBrush? brush) => brush is ISolidColorBrush { Color.A: > 0 };
}
