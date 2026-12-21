using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Main;

public class NewAssaResolutionTests
{
    [AvaloniaTheory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task VideoAlreadyOpen_NewAssaUsesVideoSizeWhenEnabled(bool newKeepVideo, bool autoSet)
    {
        using var settings = new SettingsScope("General.DefaultSubtitleFormat", "Assa.AutoSetResolution");
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.ass");
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        var picker = new AssaPicker(path);
        services.AddSingleton<IFileHelper>(picker);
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
            Se.Settings.Assa.AutoSetResolution = autoSet;
            picker.Format = vm.SubtitleFormats.First(f => f is AdvancedSubStationAlpha);
            var media = FfmpegMediaInfo2.ParseLog("  Stream #0:0: Video: h264, yuv420p, 1080x1920, 25 fps");
            Assert.Equal(1920, media.Dimension.Height);
            typeof(MainViewModel).GetField("_mediaInfo", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(vm, media);
            if (newKeepVideo)
            {
                Se.Settings.General.DefaultSubtitleFormat = picker.Format.FriendlyName;
                await vm.CommandFileNewKeepVideoCommand.ExecuteAsync(null);
            }
            else
            {
                vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f is SubRip);
            }

            vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph("Hello", 0, 1000), null!) { Number = 1 });
            if (newKeepVideo)
            {
                CheckHeader(vm.GetUpdateSubtitle().Header, autoSet);
                // Save As must preserve the authored resolution even if the video size differs.
                media.Dimension = new(1920, 1080);
            }

            await vm.CommandFileSaveAsCommand.ExecuteAsync(null);
            CheckHeader(vm.GetUpdateSubtitle().Header, autoSet);
            CheckHeader(File.ReadAllText(path), autoSet);
        }
        finally
        {
            window.SuppressSaveChangesPromptOnClose(vm);
            window.Close();
            File.Delete(path);
        }
    }

    private static void CheckHeader(string header, bool enabled)
    {
        if (enabled)
        {
            Assert.Contains("PlayResX: 1080", header);
            Assert.Contains("PlayResY: 1920", header);
            Assert.Contains("LayoutResX: 1080", header);
            Assert.Contains("LayoutResY: 1920", header);
        }
        else
        {
            Assert.DoesNotContain("PlayRes", header);
        }
    }

    private sealed class AssaPicker(string path) : StubFileHelper
    {
        public SubtitleFormat Format { get; set; } = null!;

        public override Task<FileHelperSubtitleSavePickerResult?> PickSaveSubtitleFileAs(Visual sender, SubtitleFormat currentFormat, string suggestedFileName, string title)
            => Task.FromResult<FileHelperSubtitleSavePickerResult?>(new() { FileName = path, SubtitleFormat = Format });
    }
}
