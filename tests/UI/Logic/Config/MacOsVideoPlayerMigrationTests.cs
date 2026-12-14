using Nikse.SubtitleEdit.Logic.Config;
using System.Text.Json;

namespace UITests.Logic.Config;

public class MacOsVideoPlayerMigrationTests
{
    [Fact]
    public void LegacyOpenGlSwitchesToMetalOnceAndRespectsLaterOptOut()
    {
        var settings = JsonSerializer.Deserialize("""{"Video":{"VideoPlayer":"mpv-opengl"}}""", SeJsonContext.Default.Se)!;

        Se.MigrateMacOsVideoPlayer(settings.Video, true);
        Assert.Equal(VideoPlayerName.MpvMetal, settings.Video.VideoPlayer);

        settings.Video.VideoPlayer = VideoPlayerName.MpvOpenGl;
        var json = JsonSerializer.Serialize(settings, SeJsonContext.Default.Se);
        var reloaded = JsonSerializer.Deserialize(json, SeJsonContext.Default.Se)!;
        Se.MigrateMacOsVideoPlayer(reloaded.Video, true);
        Assert.Equal(VideoPlayerName.MpvOpenGl, reloaded.Video.VideoPlayer);
    }

    [Theory]
    [InlineData(VideoPlayerName.MpvMetal)]
    [InlineData(VideoPlayerName.MpvSw)]
    [InlineData(VideoPlayerName.Ffmpeg)]
    public void OtherMacOsPlayersStaySelected(string player)
    {
        var video = new SeVideo { VideoPlayer = player };
        Se.MigrateMacOsVideoPlayer(video, true);
        Assert.Equal(player, video.VideoPlayer);
        Assert.True(video.MacOsMetalMigrationApplied);
    }

    [Fact]
    public void OtherPlatformsKeepOpenGl()
    {
        var video = new SeVideo { VideoPlayer = VideoPlayerName.MpvOpenGl };
        Se.MigrateMacOsVideoPlayer(video, false);
        Assert.Equal(VideoPlayerName.MpvOpenGl, video.VideoPlayer);
        Assert.False(video.MacOsMetalMigrationApplied);
    }
}
