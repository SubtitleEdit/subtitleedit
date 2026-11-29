using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Features.Ocr;
using Nikse.SubtitleEdit.Logic.Config;
using SkiaSharp;
using System.Text;

namespace UITests.Features.Ocr;

/// <summary>
/// #17294: the OCR window shows how many lines the image stream flags forced (signs, foreign
/// dialogue) - but only when there is at least one - and OK hands the flag to the main window.
/// </summary>
public class OcrForcedCountBadgeTests
{
    private static List<BluRaySupParser.PcsData> MakePcsList(params bool[] forced)
    {
        var sup = new List<byte>();
        for (var i = 0; i < forced.Length; i++)
        {
            using var bitmap = new SKBitmap(64, 32);
            using (var canvas = new SKCanvas(bitmap))
            using (var paint = new SKPaint { Color = SKColors.White })
            {
                canvas.Clear(SKColors.Transparent);
                canvas.DrawRect(new SKRect(4, 4, 60, 28), paint);
            }

            var pic = new BluRaySupPicture
            {
                StartTime = 1000 + i * 4000,
                EndTime = 3000 + i * 4000,
                Width = 1920,
                Height = 1080,
                CompositionNumber = i * 2,
                IsForced = forced[i],
            };
            sup.AddRange(BluRaySupPicture.CreateSupFrame(pic, bitmap, SKColors.White, 25, 10, 10, BluRayContentAlignment.BottomCenter));
        }

        var path = Path.Combine(Path.GetTempPath(), "se-ocr-forced-" + Guid.NewGuid().ToString("N") + ".sup");
        try
        {
            File.WriteAllBytes(path, sup.ToArray());
            return BluRaySupParser.ParseBluRaySup(path, new StringBuilder());
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static (OcrWindow Window, OcrViewModel Vm, StackPanel Badge) Show(params bool[] forced)
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        var vm = services.BuildServiceProvider().GetRequiredService<OcrViewModel>();
        vm.Initialize(MakePcsList(forced), "Movie.sup");

        var window = new OcrWindow(vm);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var badge = window.GetVisualDescendants().OfType<StackPanel>()
            .Single(p => AutomationProperties.GetName(p) == Se.Language.General.Forced);
        return (window, vm, badge);
    }

    [AvaloniaFact]
    public void ForcedLines_BadgeShowsCount()
    {
        var (window, vm, badge) = Show(false, true, false, true, false);
        try
        {
            Assert.True(vm.HasForcedSubtitles);
            Assert.True(badge.IsVisible);
            var text = badge.GetVisualDescendants().OfType<TextBlock>().Single();
            Assert.Equal(string.Format(Se.Language.Ocr.XForced, 2), text.Text);
            Assert.Equal(string.Format(Se.Language.Ocr.XOfYLinesFlaggedForced, 2, 5), vm.ForcedCountHint);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Ok_KeepsForcedFlagOnOcredLines()
    {
        var (window, vm, _) = Show(false, true, false, true);
        for (var i = 0; i < vm.OcrSubtitleItems.Count; i++)
        {
            vm.OcrSubtitleItems[i].Text = "Line " + (i + 1);
        }

        vm.OkCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(vm.OkPressed);
        Assert.Equal(new[] { false, true, false, true }, vm.OcredSubtitle.Select(p => p.Forced));
        if (window.IsVisible)
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void NoForcedLines_BadgeHidden()
    {
        var (window, vm, badge) = Show(false, false, false);
        try
        {
            Assert.False(vm.HasForcedSubtitles);
            Assert.False(badge.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }
}
