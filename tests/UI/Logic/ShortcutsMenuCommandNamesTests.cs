using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

public class ShortcutsMenuCommandNamesTests
{
    [Theory]
    [InlineData("_Sort subtitles...", "Sort subtitles")]
    [InlineData("字型收集器(_F)...", "字型收集器")]
    [InlineData("字体收集器（_F）...", "字体收集器")]
    [InlineData("重新封裝視訊…", "重新封裝視訊")]
    public void MenuTextToName_DropsAccessKeyAndDots(string menuText, string expected)
    {
        Assert.Equal(expected, ShortcutsMain.MenuTextToName(menuText));
    }

    [Theory]
    [InlineData(nameof(MainViewModel.ShowToolsMergeTwoSubtitlesCommand))]
    [InlineData(nameof(MainViewModel.ShowSortByCommand))]
    [InlineData(nameof(MainViewModel.ShowToolsRemoveUnicodeCharactersCommand))]
    [InlineData(nameof(MainViewModel.FilePropertiesShowCommand))]
    [InlineData(nameof(MainViewModel.ShowAssaFontCollectorCommand))]
    [InlineData(nameof(MainViewModel.ShowVideoSetOffsetCommand))]
    [InlineData(nameof(MainViewModel.ShowVideoRemuxVideoCommand))]
    [InlineData(nameof(MainViewModel.ShowVideoBackgroundMusicCommand))]
    [InlineData(nameof(MainViewModel.ShowVideoRemoveSwearWordsCommand))]
    [InlineData(nameof(MainViewModel.ShowVideoTranslateSpeechCommand))]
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
