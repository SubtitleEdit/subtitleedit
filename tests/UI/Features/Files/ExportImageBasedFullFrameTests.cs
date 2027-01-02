using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Nikse.SubtitleEdit.Features.Files.ExportImageBased;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.Export;

namespace UITests.Features.Files;

/// <summary>
/// The "full frame image" option: a frame-sized png with the subtitle in its place, which SE4
/// offered for Final Cut Pro and Blu-ray sup. The other image formats place the subtitle from the
/// bitmap size themselves, so the option stays hidden for them.
/// </summary>
public class ExportImageBasedFullFrameTests : IDisposable
{
    private readonly List<Window> _windows = new();

    public void Dispose()
    {
        foreach (var window in _windows)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.Close();
        }

        _windows.Clear();
    }

    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private ExportImageBasedViewModel BuildViewModel(IExportHandler handler)
    {
        var vm = new ExportImageBasedViewModel(
            new FileHelper(),
            new FolderHelper(),
            new WindowService(new NullServiceProvider()));

        var subtitles = new ObservableCollection<SubtitleLineViewModel>
        {
            new SubtitleLineViewModel
            {
                Number = 1,
                Text = "Hello world",
                StartTime = TimeSpan.FromSeconds(1),
                EndTime = TimeSpan.FromSeconds(3),
            },
        };

        vm.Initialize(handler, subtitles, null, null);
        return vm;
    }

    [AvaloniaFact]
    public void SmpteImageExportScalesOnlyElapsedTimeDestinations()
    {
        var settings = Nikse.SubtitleEdit.Core.Common.Configuration.Settings.General;
        var previous = (settings.CurrentFrameRate, settings.CurrentVideoIsSmpte);
        try
        {
            settings.CurrentFrameRate = 29.97;
            settings.CurrentVideoIsSmpte = true;
            foreach (var handler in new IExportHandler[] { new ExportHandlerBluRaySup(), new ExportHandlerDvdSup(),
                         new ExportHandlerVobSub(), new ExportHandlerImscImage(), new ExportHandlerWebVttThumbnail() })
            {
                var vm = BuildViewModel(handler);
                var output = vm.GetImageParameter(0);
                Assert.Equal(1001, output.StartTime.TotalMilliseconds);
                Assert.Equal(3003, output.EndTime.TotalMilliseconds);
                Assert.Equal(1000, vm.Subtitles[0].StartTime.TotalMilliseconds);
            }

            Assert.Equal(1000, BuildViewModel(new ExportHandlerBdnXml()).GetImageParameter(0).StartTime.TotalMilliseconds);
        }
        finally
        {
            (settings.CurrentFrameRate, settings.CurrentVideoIsSmpte) = previous;
        }
    }

    [AvaloniaFact]
    public void SmpteExportsStartWithCurrentReelPropertiesAndNoFont()
    {
        var settings = Nikse.SubtitleEdit.Core.Common.Configuration.Settings.SubtitleSettings;
        var original = (settings.CurrentDCinemaMovieTitle, settings.CurrentDCinemaAnnotation, settings.DCinemaFadeDownTime);
        try
        {
            settings.CurrentDCinemaMovieTitle = "Movie & trailer";
            settings.CurrentDCinemaAnnotation = "Reel one";
            settings.DCinemaFadeDownTime = 6;
            foreach (var handler in new ExportHandlerDCinemaSmpte2014Png[] { new(), new ExportHandlerDCinemaSmpte2014Mxf() })
            {
                Assert.True(BuildViewModel(handler).ShowSmpteProperties);
                Assert.Equal("Movie & trailer", handler.Properties.MovieTitle);
                Assert.Equal("Reel one", handler.Properties.Annotation);
                Assert.Equal(6, handler.Properties.FadeDownFrames);
                Assert.Null(handler.Properties.Font);
            }

            Assert.False(BuildViewModel(new ExportHandlerDCinemaInteropPng()).ShowSmpteProperties);
        }
        finally
        {
            (settings.CurrentDCinemaMovieTitle, settings.CurrentDCinemaAnnotation, settings.DCinemaFadeDownTime) = original;
        }
    }

    private ExportImageBasedWindow BuildWindow(IExportHandler handler)
    {
        var window = new ExportImageBasedWindow(BuildViewModel(handler));
        _windows.Add(window);
        return window;
    }

    private static ToggleSwitch FindFullFrameSwitch(ExportImageBasedWindow window)
    {
        var checkBox = window.GetLogicalDescendants()
            .OfType<ToggleSwitch>()
            .FirstOrDefault(c => AutomationProperties.GetName(c) == Se.Language.File.Export.FullFrameImage);
        Assert.NotNull(checkBox);
        return checkBox;
    }

    [AvaloniaFact]
    public void FullFrameOption_IsShownForFinalCutPro()
    {
        var window = BuildWindow(new ExportHandlerFcp());
        window.Show();

        var checkBox = FindFullFrameSwitch(window);
        Assert.True(checkBox.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void FullFrameOption_IsShownForBluRaySup()
    {
        var window = BuildWindow(new ExportHandlerBluRaySup());
        window.Show();

        var checkBox = FindFullFrameSwitch(window);
        Assert.True(checkBox.IsEffectivelyVisible);
    }

    [AvaloniaFact]
    public void FullFrameOption_IsHiddenForTheOtherFormats()
    {
        var window = BuildWindow(new ExportHandlerVobSub());
        window.Show();

        var checkBox = FindFullFrameSwitch(window);
        Assert.False(checkBox.IsEffectivelyVisible);
    }

    /// <summary>
    /// Only a Blu-ray sup has an HDR palette (issue #16550), and a profile is shared by every
    /// image export.
    /// </summary>
    [AvaloniaFact]
    public void HdrPalette_IsOnlyAppliedToBluRaySup()
    {
        var bluRay = BuildViewModel(new ExportHandlerBluRaySup());
        Assert.True(bluRay.IsHdrPaletteVisible);
        Assert.Equal(0, bluRay.GetImageParameter(0).HdrWhiteNits);

        bluRay.IsHdrPalette = true;
        Assert.Equal(203, bluRay.GetImageParameter(0).HdrWhiteNits);

        var vobSub = BuildViewModel(new ExportHandlerVobSub());
        vobSub.IsHdrPalette = true;
        Assert.False(vobSub.IsHdrPaletteVisible);
        Assert.Equal(0, vobSub.GetImageParameter(0).HdrWhiteNits);
    }

    [AvaloniaFact]
    public void HdrPalette_SwitchRowFitsTheSettingsColumn()
    {
        var vm = BuildViewModel(new ExportHandlerBluRaySup());
        vm.IsHdrPalette = true;
        var window = new ExportImageBasedWindow(vm);
        _windows.Add(window);
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        var combo = window.GetLogicalDescendants().OfType<ComboBox>()
            .First(c => AutomationProperties.GetName(c) == "nits");
        Assert.True(combo.IsEffectivelyVisible);
        var right = combo.TranslatePoint(new Point(combo.Bounds.Width, 0), window)!.Value.X;
        Assert.True(right < 370, $"combo ends at {right}");

        // Closing the window saves this into the profile the other tests load.
        vm.IsHdrPalette = false;
    }

    /// <summary>
    /// A profile is shared by every image export, so a checked box saved from a Final Cut Pro
    /// export must not turn frame-sized images on for a format that never offered the option.
    /// </summary>
    [AvaloniaFact]
    public void FullFrame_IsNotAppliedWhenTheOptionIsHidden()
    {
        var vm = BuildViewModel(new ExportHandlerVobSub());
        vm.IsFullFrame = true;

        Assert.False(vm.GetImageParameter(0).IsFullFrame);
    }

    [AvaloniaFact]
    public void FullFrame_IsAppliedWithItsOwnBackgroundColor()
    {
        var vm = BuildViewModel(new ExportHandlerFcp());
        vm.IsFullFrame = true;
        vm.FullFrameBackgroundColor = Colors.Blue;
        vm.BoxColor = Colors.Red;

        var parameter = vm.GetImageParameter(0);

        Assert.True(parameter.IsFullFrame);
        Assert.Equal(SkiaSharp.SKColors.Blue, parameter.FullFrameBackgroundColor);

        // The box behind the text keeps its own colour.
        Assert.Equal(SkiaSharp.SKColors.Red, parameter.BackgroundColor);
    }
}
