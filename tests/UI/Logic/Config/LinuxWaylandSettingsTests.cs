using Nikse.SubtitleEdit.Features.Main.Layout;
using Nikse.SubtitleEdit.Logic.Config;
using System.Text.Json;

namespace UITests.Logic.Config;

public class LinuxWaylandSettingsTests
{
    [Theory]
    [InlineData("""{"General":{}}""", false)]
    [InlineData("""{"General":{"LinuxUseWayland":true}}""", true)]
    public void LinuxUseWayland_IsOnlyWrittenOnLinux(string json, bool enabled)
    {
        var context = SeJsonContext.Default.Se;
        var settings = JsonSerializer.Deserialize(json, context)!;
        var saved = JsonSerializer.SerializeToElement(settings, context);
        var present = saved.GetProperty("General").TryGetProperty("LinuxUseWayland", out var value);
        Assert.Equal(OperatingSystem.IsLinux(), present);
        if (present)
        {
            Assert.Equal(enabled, value.GetBoolean());
        }
    }

    [Theory]
    [InlineData(VideoPlayerName.Vlc, VideoPlayerName.MpvOpenGl)]
    [InlineData(VideoPlayerName.MpvWid, VideoPlayerName.MpvOpenGl)]
    [InlineData(VideoPlayerName.MpvSw, VideoPlayerName.MpvSw)]
    [InlineData(VideoPlayerName.Ffmpeg, VideoPlayerName.Ffmpeg)]
    public void OnlyWaylandReplacesX11Players(string saved, string wayland)
    {
        Assert.Equal(wayland, InitVideoPlayer.ResolvePlayerName(saved, true));
        Assert.Equal(saved, InitVideoPlayer.ResolvePlayerName(saved, false));
    }
}
