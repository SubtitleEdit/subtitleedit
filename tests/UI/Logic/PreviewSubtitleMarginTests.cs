using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.VideoPlayers.Ffmpeg;

namespace UITests.Logic;

/// <summary>
/// The video preview margin is vertical only, as in SE4; the side margins have a setting of their
/// own, so a large vertical margin no longer squeezes the line width (#17599).
/// </summary>
public class PreviewSubtitleMarginTests
{
    [Fact]
    public void Defaults_HorizontalMarginIsSmall()
    {
        var settings = new SeVideo();

        Assert.Equal(10, settings.MpvPreviewMarginVertical);
        Assert.Equal(5, settings.MpvPreviewMarginHorizontal);
    }

    [Fact]
    public void MpvPreviewStyle_VerticalMarginDoesNotChangeSideMargins()
    {
        var settings = new SeVideo { MpvPreviewMarginVertical = 80, MpvPreviewMarginHorizontal = 5 };

        var style = MpvReloader.GetMpvPreviewStyle(settings);

        Assert.Equal(80, style.MarginVertical);
        Assert.Equal(5, style.MarginLeft);
        Assert.Equal(5, style.MarginRight);
    }

    [Fact]
    public void SoftwarePreviewStyle_UsesHorizontalMarginForTheSides()
    {
        var settings = new SeVideo { MpvPreviewMarginVertical = 80, MpvPreviewMarginHorizontal = 7 };

        var style = FfmpegPreviewSubtitle.TextStyle.FromSettings(settings);

        Assert.Equal(80, style.Margin);
        Assert.Equal(7, style.MarginLeft);
        Assert.Equal(7, style.MarginRight);
    }
}
