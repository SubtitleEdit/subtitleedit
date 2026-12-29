using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Interfaces;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Features.Main;

public class SaveLinesAsTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory();
    private readonly SettingsScope _settings = new("General.ForceCrLfOnSave");
    private readonly long _offset = Se.Settings.General.CurrentVideoOffsetInMs;
    private Window? _window;

    public void Dispose()
    {
        _window?.Close();
        _settings.Dispose();
        Se.Settings.General.CurrentVideoOffsetInMs = _offset;
        _folder.Delete(true);
    }

    private sealed class Picker(string path) : StubFileHelper
    {
        public override Task<string> PickSaveSubtitleFile(Visual sender, SubtitleFormat currentFormat, string suggestedFileName, string title)
            => Task.FromResult(path);
    }

    private MainViewModel Open(SubtitleFormat format, string path)
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        services.AddSingleton<IFileHelper>(new Picker(path));
        Locator.Services = services.BuildServiceProvider();
        _window = new Window { Width = 1200, Height = 800 };
        MainView.NextHostWindow = _window;
        var view = new MainView();
        _window.Content = view;
        _window.Show();
        Dispatcher.UIThread.RunJobs();
        var vm = (MainViewModel)view.DataContext!;
        _window.SuppressSaveChangesPromptOnClose(vm);
        // PAC is a binary export format outside the default combo, and DecliningFormat is a test double.
        if (format is Pac or DecliningFormat)
        {
            vm.SubtitleFormats.Add(format);
        }

        vm.SelectedSubtitleFormat = vm.SubtitleFormats.First(f => f.GetType() == format.GetType());
        Assert.IsType(format.GetType(), vm.SelectedSubtitleFormat);
        vm.Subtitles.Add(new SubtitleLineViewModel(new Paragraph("Omit me", 0, 900), format));
        var row = new SubtitleLineViewModel(new Paragraph("Hello world Ω", 1000, 2000), format) { Forced = true };
        vm.Subtitles.Add(row);
        vm.SubtitleGrid.SelectedItem = row;
        return vm;
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SubsetKeepsAssStylesAndAppliesOffsetOnce(bool forced)
    {
        var path = Path.Combine(_folder.FullName, "subset.ass");
        var vm = Open(new AdvancedSubStationAlpha(), path);
        vm.Subtitles[1].Style = "Sign";
        var source = vm.GetUpdateSubtitle();
        source.Header = AdvancedSubStationAlpha.DefaultHeader.Replace("Style: Default,", "Style: Sign,");
        Se.Settings.General.CurrentVideoOffsetInMs = 5000;
        Se.Settings.General.ForceCrLfOnSave = true;
        vm.SelectedEncoding = vm.Encodings.First(e => e.DisplayName == TextEncoding.Utf8WithoutBom);
        var hash = vm.GetFastHash();

        await (forced ? vm.SaveForcedLinesAsCommand : vm.SaveSelectedLinesAsCommand).ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));

        var text = await File.ReadAllTextAsync(path);
        Assert.Contains("Style: Sign,", text);
        Assert.Contains("0:00:06.00,0:00:07.00,Sign,", text);
        Assert.DoesNotContain("Omit me", text);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
        Assert.False(File.ReadAllBytes(path).AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));
        Assert.Equal(hash, vm.GetFastHash());
        Assert.Equal(2, source.Paragraphs.Count);
        Assert.Equal(TimeSpan.FromSeconds(1), vm.Subtitles[1].StartTime);
    }

    [AvaloniaFact]
    public async Task ForcedTeletextPreservesPageLanguageAndHearingImpairedFlag()
    {
        var path = Path.Combine(_folder.FullName, "forced.dvbttx");
        var vm = Open(new DvbTeletext(), path);
        vm.Subtitles[1].Text = "Hello";
        var header = DvbTeletext.CreateHeader(777, "fre", hearingImpaired: true);
        vm.GetUpdateSubtitle().Header = header;

        await vm.SaveForcedLinesAsCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));

        var loaded = new Subtitle();
        new DvbTeletext().LoadSubtitle(loaded, null, path);
        Assert.Equal(header, loaded.Header);
        Assert.Equal("Hello", Assert.Single(loaded.Paragraphs).Text);
    }

    [AvaloniaFact]
    public async Task SelectedPacUsesLoadedCodePageEvenWhenMostLettersAreLatin()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var path = Path.Combine(_folder.FullName, "subset.pac");
        var vm = Open(new Pac(), path);
        vm.GetUpdateSubtitle().OriginalFormat = new Pac { CodePage = Pac.CodePageGreek };

        await vm.SaveSelectedLinesAsCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));

        var loaded = new Subtitle();
        new Pac { CodePage = Pac.CodePageGreek }.LoadSubtitle(loaded, await File.ReadAllBytesAsync(path));
        Assert.Equal("Hello world Ω", Assert.Single(loaded.Paragraphs).Text);
    }

    private sealed class DecliningFormat : SubRip, IBinaryPersistableSubtitle
    {
        public bool Save(string fileName, Stream stream, Subtitle subtitle, bool batchMode) => false;
    }

    [AvaloniaFact]
    public async Task DeclinedBinarySavePreservesDestinationAndReportsFailure()
    {
        var path = Path.Combine(_folder.FullName, "existing.bin");
        File.WriteAllText(path, "existing");
        var vm = Open(new DecliningFormat(), path);

        await vm.SaveForcedLinesAsCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("existing", File.ReadAllText(path));
        Assert.Equal(string.Format(Se.Language.General.CouldNotSaveFileXErrorY, path, string.Empty), vm.StatusTextLeft);
    }
}
