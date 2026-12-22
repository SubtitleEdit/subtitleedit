using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

public class ShortcutsMenuCommandNamesTests
{
    [Theory]
    [InlineData(nameof(MainViewModel.ShowToolsMergeTwoSubtitlesCommand))]
    [InlineData(nameof(MainViewModel.ShowSortByCommand))]
    [InlineData(nameof(MainViewModel.ShowToolsRemoveUnicodeCharactersCommand))]
    [InlineData(nameof(MainViewModel.FilePropertiesShowCommand))]
    [InlineData(nameof(MainViewModel.ShowAssaFontCollectorCommand))]
    [InlineData(nameof(MainViewModel.ShowVideoSetOffsetCommand))]
    [InlineData(nameof(MainViewModel.ShowVideoRemuxVideoCommand))]
    [InlineData(nameof(MainViewModel.ShowVideoBackgroundMusicCommand))]
    [InlineData(nameof(MainViewModel.ShowSyncToAudioCommand))]
    [InlineData(nameof(MainViewModel.ShowSyncAudioTrackCommand))]
    public void MenuCommand_HasACleanName(string command)
    {
        var name = ShortcutsMain.GetCommandDisplayName(command);

        Assert.NotEqual(command, name);
        Assert.DoesNotContain("_", name);
        Assert.False(name.EndsWith('.'));
    }
}
