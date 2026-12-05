using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Files.FormatProperties.DvdStudioProProperties;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Files;

public class DvdStudioProPropertiesTests
{
    private static DvdStudioProPropertiesViewModel MakeViewModel()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<DvdStudioProPropertiesViewModel>();
    }

    [AvaloniaFact]
    public void Window_OpensWithDefaultHeader()
    {
        Se.Settings.Formats = new SeFormats();

        var vm = MakeViewModel();
        var window = new DvdStudioProPropertiesWindow(vm);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(SeFormats.DefaultDvdStudioProHeader, vm.Header);
            Assert.Contains("$VertAlign", vm.Header);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Ok_SavesHeader_AndDvdStudioProWritesIt()
    {
        Se.Settings.Formats = new SeFormats();
        var oldHeader = Configuration.Settings.SubtitleSettings.DvdStudioProHeader;

        var vm = MakeViewModel();
        var window = new DvdStudioProPropertiesWindow(vm);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            vm.Header = "$FontName = Arial\n$FontSize = 32\n$Bold = TRUE";
            vm.OkCommand.Execute(null);

            Assert.Equal("$FontName = Arial\r\n$FontSize = 32\r\n$Bold = TRUE", Se.Settings.Formats.DvdStudioProHeader);

            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph("Hello", 1000, 2000));
            var text = new DvdStudioPro().ToText(subtitle, string.Empty);
            Assert.StartsWith("$FontName = Arial\r\n$FontSize = 32\r\n$Bold = TRUE", text);
            Assert.DoesNotContain("$TextContrast", text);
        }
        finally
        {
            window.Close();
            Configuration.Settings.SubtitleSettings.DvdStudioProHeader = oldHeader;
            Se.Settings.Formats = new SeFormats();
        }
    }

    [AvaloniaFact]
    public void Reset_RestoresDefaultHeader()
    {
        Se.Settings.Formats = new SeFormats { DvdStudioProHeader = "$Bold = TRUE" };

        var vm = MakeViewModel();
        Assert.Equal("$Bold = TRUE", vm.Header);

        vm.ResetCommand.Execute(null);

        Assert.Equal(SeFormats.DefaultDvdStudioProHeader, vm.Header);
        Se.Settings.Formats = new SeFormats();
    }

    [Theory]
    [InlineData("DVD Studio Pro", true)]
    [InlineData("DVD Studio Pro with space", true)]
    [InlineData("DVD Studio Pro with one space", true)]
    [InlineData("DVD Studio Pro with one space/semicolon", true)]
    [InlineData("SubRip", false)]
    [InlineData(null, false)]
    public void IsDvdStudioProFormat_MatchesAllVariants(string? name, bool expected)
    {
        Assert.Equal(expected, DvdStudioProPropertiesViewModel.IsDvdStudioProFormat(name));
    }
}
