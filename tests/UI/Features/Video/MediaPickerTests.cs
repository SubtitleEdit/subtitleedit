using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Shared.BinaryEdit;
using Nikse.SubtitleEdit.Features.Assa.ResolutionResampler;
using Nikse.SubtitleEdit.Features.Files.ImportDvd;
using Nikse.SubtitleEdit.Features.Video.BurnIn;
using Nikse.SubtitleEdit.Features.Video.RemuxVideo;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Video;

public class MediaPickerTests
{
    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    [AvaloniaFact]
    public async Task ImageSubtitleImportsAndBinaryEditor_UseSubtitleFolder()
    {
        var picker = new RecordingMediaPicker();
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        services.AddSingleton<IFileHelper>(picker);
        using var provider = services.BuildServiceProvider();
        var previousTitleProvider = UiUtil.CurrentSubtitleFileNameProvider;
        var window = new Window();
        try
        {
            var main = provider.GetRequiredService<MainViewModel>();
            main.Window = window;
            await main.ImportImageSubtitleForOcrCommand.ExecuteAsync(null);
            await main.ImportImageSubtitleForEditCommand.ExecuteAsync(null);

            var editor = provider.GetRequiredService<BinaryEditViewModel>();
            editor.Window = window;
            await editor.FileOpenCommand.ExecuteAsync(null);
            await editor.AppendSubtitleCommand.ExecuteAsync(null);
            Assert.Equal(4, picker.FolderKeys.Count);
            Assert.All(picker.FolderKeys, key => Assert.Equal(LastOpenFolders.Subtitles, key));
        }
        finally
        {
            UiUtil.CurrentSubtitleFileNameProvider = previousTitleProvider;
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task RemuxAndBurnIn_UseVideoAndSubtitleFolders()
    {
        var picker = new RecordingMediaPicker();
        var service = new WindowService(new NullServiceProvider());
        var window = new Window();
        try
        {
            var remux = new RemuxVideoViewModel(picker, new FolderHelper(), service) { Window = window };
            await remux.BrowseVideoCommand.ExecuteAsync(null);
            await remux.AddSubtitleCommand.ExecuteAsync(null);

            var burnIn = new BurnInViewModel(new FolderHelper(), picker, service)
            {
                Window = window,
                SelectedJobItem = new BurnInJobItem("movie.mkv", 1920, 1080)
            };
            await burnIn.PickSubtitleCommand.ExecuteAsync(null);
            Assert.Equal([LastOpenFolders.Videos, LastOpenFolders.Subtitles, LastOpenFolders.Subtitles], picker.FolderKeys);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ResamplerAndDvd_UseVideoFolder()
    {
        var picker = new RecordingMediaPicker();
        var window = new Window();
        try
        {
            var resampler = new AssaResolutionResamplerViewModel(picker) { Window = window };
            await resampler.SourceFromVideoCommand.ExecuteAsync(null);
            await resampler.TargetFromVideoCommand.ExecuteAsync(null);
            var dvd = new ImportDvdViewModel(picker) { Window = window };
            await dvd.BrowseIfoCommand.ExecuteAsync(null);
            await dvd.AddVobCommand.ExecuteAsync(null);
            Assert.Equal(4, picker.FolderKeys.Count);
            Assert.All(picker.FolderKeys, key => Assert.Equal(LastOpenFolders.Videos, key));
        }
        finally
        {
            window.Close();
        }
    }
}
