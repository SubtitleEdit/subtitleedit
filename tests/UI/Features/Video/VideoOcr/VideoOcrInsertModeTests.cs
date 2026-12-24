using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Video.VideoOcr;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Video.VideoOcr;

/// <summary>
/// The OCR window opened on a waveform selection (#18027): it scans the selected range, and OK
/// hands the lines over for insertion without touching the saved scan area.
/// </summary>
public class VideoOcrInsertModeTests
{
    [Theory]
    [InlineData(62.5, 68.25, "1:02.500-1:08.250")]
    [InlineData(0, 0.4, "0:00.000-0:00.400")]
    [InlineData(3599.9996, 3725.007, "1:00:00.000-1:02:05.007")]
    [InlineData(90000.5, 90002, "25:00:00.500-25:00:02.000")]
    public void FormatRange_KeepsMilliseconds_AndParsesBack(double start, double end, string expected)
    {
        var text = VideoOcrTimeRanges.FormatRange(new VideoOcrTimeRange(start, end));

        Assert.Equal(expected, text);
        var range = Assert.Single(VideoOcrTimeRanges.Parse(text, 100_000, out _)!);
        Assert.Equal(start, range.StartSeconds, 2);
        Assert.Equal(end, range.EndSeconds, 2);
    }

    [AvaloniaFact]
    public void InsertMode_PrefillsTheRange_AndOffersInsertInsteadOfOk()
    {
        using var provider = MakeProvider();
        var vm = provider.GetRequiredService<VideoOcrViewModel>();
        vm.InitializeForInsert("video.mp4", new VideoOcrTimeRange(62.5, 68.25));
        var buttons = new VideoOcrWindow(vm).GetLogicalDescendants().OfType<Button>().ToList();

        Assert.Equal("1:02.500-1:08.250", vm.TimeRanges);
        Assert.Equal(Se.Language.Video.VideoOcr.InsertIntoCurrentSubtitle, buttons.Single(b => b.Command == vm.OkCommand).Content);
        Assert.False(buttons.Single(b => b.Command == vm.RemoveBurnedInCommand).IsVisible);
    }

    [AvaloniaFact]
    public void NormalMode_KeepsOkAndRemoveBurnedIn()
    {
        using var provider = MakeProvider();
        var vm = provider.GetRequiredService<VideoOcrViewModel>();
        vm.Initialize("video.mp4");
        var buttons = new VideoOcrWindow(vm).GetLogicalDescendants().OfType<Button>().ToList();

        Assert.Equal(string.Empty, vm.TimeRanges);
        Assert.NotEqual(Se.Language.Video.VideoOcr.InsertIntoCurrentSubtitle, buttons.Single(b => b.Command == vm.OkCommand).Content);
        Assert.True(buttons.Single(b => b.Command == vm.RemoveBurnedInCommand).IsVisible);
    }

    [AvaloniaTheory]
    [InlineData(true, 12.0)]
    [InlineData(false, 50.0)]
    public void Ok_SavesTheScanArea_OnlyInNormalMode(bool insertMode, double expectedCropYPercent)
    {
        using var scope = new SettingsScope("Video.VideoOcr.CropXPercent", "Video.VideoOcr.CropYPercent",
            "Video.VideoOcr.CropWidthPercent", "Video.VideoOcr.CropHeightPercent");
        Se.Settings.Video.VideoOcr.CropYPercent = 12;
        using var provider = MakeProvider();
        var vm = provider.GetRequiredService<VideoOcrViewModel>();
        if (insertMode)
        {
            vm.InitializeForInsert("video.mp4", new VideoOcrTimeRange(1, 2));
        }
        else
        {
            vm.Initialize("video.mp4");
        }

        vm.VideoWidth = 1000;
        vm.VideoHeight = 500;
        vm.SelectionY = 250;
        vm.SelectionWidth = 100;
        vm.SelectionHeight = 100;
        vm.Lines.Add(new VideoOcrLineItem { Text = "Why?", StartTime = TimeSpan.FromSeconds(1), EndTime = TimeSpan.FromSeconds(2) });

        vm.OkCommand.Execute(null);

        Assert.True(vm.OkPressed);
        Assert.Equal("Why?", Assert.Single(vm.ResultSubtitle.Paragraphs).Text);
        Assert.Equal(expectedCropYPercent, Se.Settings.Video.VideoOcr.CropYPercent, 3);
    }

    private static ServiceProvider MakeProvider()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        return services.BuildServiceProvider();
    }
}
