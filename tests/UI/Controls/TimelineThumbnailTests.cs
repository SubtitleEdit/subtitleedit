using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Nikse.SubtitleEdit.Controls.AudioVisualizerControl;
using Nikse.SubtitleEdit.Logic.Config;
using System.Reflection;
using System.Text.Json;

namespace UITests.Controls;

public class TimelineThumbnailTests
{
    [Fact]
    public void MissingHeightUsesOriginalSizeAndCustomHeightRoundTrips()
    {
        var settings = JsonSerializer.Deserialize<SeWaveform>("{}")!;
        Assert.Equal(54, settings.TimelineThumbnailHeight);

        settings.TimelineThumbnailHeight = 73;
        var restored = JsonSerializer.Deserialize<SeWaveform>(JsonSerializer.Serialize(settings))!;
        Assert.Equal(73, restored.TimelineThumbnailHeight);
    }

    [AvaloniaTheory]
    [InlineData(-1, 20, 0.5)]
    [InlineData(20, 20, 0.5)]
    [InlineData(54, 54, 1)]
    [InlineData(120, 120, 3)]
    [InlineData(121, 120, 3)]
    public void HeightControlsFilmstripSpacingAndLeavesHiddenRowsEmpty(int value, int height, double step)
    {
        using var scope = new SettingsScope("Waveform.TimelineThumbnailHeight");
        Se.Settings.Waveform.TimelineThumbnailHeight = value;
        using var tracks = new TimelineTracks(showSubtitleRows: false);
        Assert.Equal(height + TimelineTracks.RowGap, tracks.Height);
        Assert.Equal(step, TimelineTracks.GetFilmstripStepSeconds(100));

        tracks.GetHasOriginal = () => true;
        tracks.UpdateTracks();
        Assert.Equal(0, tracks.TrackCount);
        Assert.Equal(height + TimelineTracks.RowGap, tracks.Height);
    }

    [AvaloniaFact]
    public void ChangingHeightInvalidatesCachedAndPendingFramesForTheSameVideo()
    {
        // Seed the paused cache without starting an external ffmpeg process.
        var cache = new TimelineThumbnailCache { Paused = true };
        cache.Get("clip.mp4", 1000, 500, 54);
        using var frame = new RenderTargetBitmap(new PixelSize(96, 54));
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var frames = (Dictionary<long, Bitmap?>)typeof(TimelineThumbnailCache).GetField("_thumbnails", flags)!.GetValue(cache)!;
        frames[2000] = frame;
        Assert.Same(frame, cache.Get("clip.mp4", 2000, 500, 54));

        Assert.Null(cache.Get("clip.mp4", 2000, 500, 120));
        var pending = (List<(long, long)>)typeof(TimelineThumbnailCache).GetField("_pending", flags)!.GetValue(cache)!;
        Assert.Equal((2000L, 500L), Assert.Single(pending));
    }
}
