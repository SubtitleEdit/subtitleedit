using Nikse.SubtitleEdit.Controls;
using SkiaSharp;

namespace UITests.Controls;

public class AboutTimelineBackdropTests
{
    [Theory]
    [InlineData(2026, 12, 30, "None")]
    [InlineData(2026, 12, 31, "NewYear")]
    [InlineData(2027, 1, 1, "NewYear")]
    [InlineData(2027, 1, 2, "None")]
    [InlineData(2026, 12, 23, "None")]
    [InlineData(2026, 12, 24, "Christmas")]
    [InlineData(2026, 12, 25, "Christmas")]
    [InlineData(2026, 12, 26, "Christmas")]
    [InlineData(2026, 12, 27, "None")]
    [InlineData(2026, 10, 30, "None")]
    [InlineData(2026, 10, 31, "Halloween")]
    [InlineData(2026, 11, 1, "None")]
    [InlineData(2026, 4, 4, "None")]
    [InlineData(2026, 4, 5, "Easter")]
    [InlineData(2027, 3, 28, "Easter")]
    [InlineData(2027, 3, 29, "None")]
    [InlineData(2026, 2, 16, "None")]
    [InlineData(2026, 2, 17, "LunarNewYear")]
    [InlineData(2027, 2, 6, "LunarNewYear")]
    [InlineData(2027, 2, 7, "None")]
    [InlineData(1900, 2, 1, "None")]
    [InlineData(2102, 2, 1, "None")]
    public void SelectsTheHolidayForTheLocalDate(int year, int month, int day, string expected)
    {
        Assert.Equal(expected, AboutBackdropCalendar.GetHoliday(new DateTime(year, month, day)).ToString());
    }

    [Theory]
    [InlineData(2026, 12, 31, 2.7)]
    [InlineData(2026, 12, 25, 4)]
    [InlineData(2026, 10, 31, 3.5)]
    [InlineData(2026, 4, 5, 1.5)]
    [InlineData(2026, 2, 17, 4)]
    public void HolidayFrameAddsArtworkToTheTimeline(int year, int month, int day, double seconds)
    {
        var holiday = AboutBackdropCalendar.GetHoliday(new DateTime(year, month, day));
        using var neutral = Render(AboutBackdropHoliday.None, seconds);
        using var decorated = Render(holiday, seconds);

        Assert.False(neutral.Pixels.AsSpan().SequenceEqual(decorated.Pixels));
    }

    private static SKBitmap Render(AboutBackdropHoliday holiday, double seconds)
    {
        var bitmap = new SKBitmap(520, 380);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        var renderer = new AboutTimelineBackdrop.TimelineHandler(true, holiday);
        renderer.DrawFrame(canvas, bitmap.Width, bitmap.Height, seconds, AboutTimelineBackdrop.ArtworkOpacity);
        return bitmap;
    }
}
