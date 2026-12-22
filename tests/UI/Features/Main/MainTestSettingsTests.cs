using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

public class MainTestSettingsTests
{
    [Fact]
    public void VideoLookupFixture_RestoresParentFolderSearch()
    {
        using var original = new SettingsScope("Video.OpenSearchParentFolder");
        Se.Settings.Video.OpenSearchParentFolder = true;
        using (new OcrImportVideoLookupTests())
        {
            Assert.False(Se.Settings.Video.OpenSearchParentFolder);
        }

        Assert.True(Se.Settings.Video.OpenSearchParentFolder);
    }

    [Fact]
    public void LayoutScope_RestoresMutableStateAndLayoutNumber()
    {
        var general = Se.Settings.General;
        var widths = general.SubtitleGridColumnWidths;
        var positions = general.WindowPositions;
        var layout = Se.Settings.Appearance.CurrentLayoutPositions;
        var number = general.LayoutNumber;
        using (new MainLayoutScope())
        {
            Assert.NotSame(widths, general.SubtitleGridColumnWidths);
            Assert.NotSame(positions, general.WindowPositions);
            Assert.NotSame(layout, Se.Settings.Appearance.CurrentLayoutPositions);
            general.SubtitleGridColumnWidths["Number"] = 123;
            general.LayoutNumber = number == 1 ? 2 : 1;
        }

        Assert.Same(widths, general.SubtitleGridColumnWidths);
        Assert.Same(positions, general.WindowPositions);
        Assert.Same(layout, Se.Settings.Appearance.CurrentLayoutPositions);
        Assert.Equal(number, general.LayoutNumber);
    }
}
