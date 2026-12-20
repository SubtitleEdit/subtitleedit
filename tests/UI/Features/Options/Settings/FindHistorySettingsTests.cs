using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Features.Options.Settings;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System.Text.Json;

namespace UITests.Features.Options.Settings;

public class FindHistorySettingsTests
{
    [AvaloniaFact]
    public async Task CancelKeepsHistoryAndApplyClearsItForExistingServices()
    {
        var previous = Se.Settings;
        var previousPath = Se.SettingsFilePathOverride;
        try
        {
            Se.SettingsFilePathOverride = Path.Combine(SettingsIsolationFixture.SettingsDirectory, Guid.NewGuid() + ".json");
            Se.Settings = JsonSerializer.Deserialize("""{"Tools":{"FindHistory":["old"]}}""", SeJsonContext.Default.Se)!;
            var service = new FindService();
            var settings = new SettingsViewModel(new StubWindowService(), new FolderHelper());
            Assert.True(settings.RememberFindHistory);
            settings.RememberFindHistory = false;
            settings.CommandCancelCommand.Execute(null);
            Assert.True(Se.Settings.Tools.RememberFindHistory);
            Assert.Equal("old", Assert.Single(service.SearchHistory));

            settings = new SettingsViewModel(new StubWindowService(), new FolderHelper()) { RememberFindHistory = false };
            await settings.ApplyCommand.ExecuteAsync(null);
            Assert.NotNull(settings.AppliedSettingsSnapshot);
            Assert.Empty(service.SearchHistory);
            var saved = JsonSerializer.Deserialize(File.ReadAllText(Se.GetSettingsFilePath()), SeJsonContext.Default.Se)!;
            Assert.False(saved.Tools.RememberFindHistory);
            Assert.Empty(saved.Tools.FindHistory);
        }
        finally
        {
            Se.SettingsFilePathOverride = previousPath;
            Se.Settings = previous;
            Se.UpdateLibSeSettings();
        }
    }

    [Fact]
    public void DialogPrefillPreservesPatternsEvenWithoutAHistoryEntryUntilHistoryIsDisabled()
    {
        using var scope = new SettingsScope("Tools");
        Se.Settings.Tools = new SeTools();
        var service = new FindService { SearchText = " no match " };
        Assert.Equal(" no match ", service.GetSearchTextForDialog());
        service.CurrentFindMode = FindService.FindMode.RegularExpression;
        service.FindNext(@"t.xt", ["text"], 0, 0);
        Assert.Equal("t.xt", service.GetSearchTextForDialog("text"));
        Se.Settings.Tools.RememberFindHistory = false;
        Se.Settings.Tools.RememberFindHistory = true;
        Assert.Empty(service.GetSearchTextForDialog("text"));
    }

    [Fact]
    public void DisabledHistoryKeepsFindAndReplaceWorkingWithoutRememberingTerms()
    {
        using var scope = new SettingsScope("Tools");
        Se.Settings.Tools = new SeTools();
        var service = new FindService();
        var other = new FindService();
        service.FindNext("old", ["old"], 0, 0);
        Assert.Equal("old", service.GetSearchTextForDialog());

        Se.Settings.Tools.RememberFindHistory = false;
        Assert.Empty(service.GetSearchTextForDialog());
        Assert.Empty(service.GetSearchTextForDialog("OLD"));
        Assert.Equal("other", service.GetSearchTextForDialog(" other ", trimSelection: true));
        List<string> lines = ["private text"];
        Assert.Equal(0, service.FindNext("private", lines, 0, 0));
        Assert.Equal(0, service.FindPrevious("text", lines, 0, lines[0].Length - 1));
        Assert.Equal("text", service.SearchText); // F3 still has an active pattern.
        Assert.Equal(1, service.ReplaceAll("private", "new"));
        Assert.Equal("new text", lines[0]);
        Assert.Empty(Se.Settings.Tools.FindHistory);
        Assert.Empty(new FindService().SearchHistory);

        Se.Settings.Tools.RememberFindHistory = true;
        Assert.Empty(service.GetSearchTextForDialog());
        other.FindNext("new", lines, 0, 0);
        Assert.Equal("new", Assert.Single(service.SearchHistory));
    }

    [Theory]
    [InlineData("""{"Tools":{"FindHistory":["old"],"RememberFindHistory":false}}""")]
    [InlineData("""{"Tools":{"RememberFindHistory":false,"FindHistory":["old"]}}""")]
    public void DisabledHistoryDiscardsImportedTermsRegardlessOfPropertyOrder(string json)
    {
        var tools = JsonSerializer.Deserialize(json, SeJsonContext.Default.Se)!.Tools;
        Assert.Empty(tools.FindHistory);
        tools.RememberFindHistory = true;
        Assert.Empty(tools.FindHistory);
    }
}
