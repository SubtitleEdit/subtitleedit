using Nikse.SubtitleEdit.Features.Shared.ColorPicker;
using SkiaSharp;

namespace UITests.Features.Shared;

public class ColorWheelControlTests
{
    [Fact]
    public void WheelHasTransparentMarginsAndCorrectHueAndSaturation()
    {
        using var bitmap = ColorWheelControl.BuildWheelBitmap(35, 29, new SKPoint(17, 14), 10);
        Assert.Equal(0, bitmap.GetPixel(28, 14).Alpha);
        Assert.Equal(0, bitmap.GetPixel(0, 0).Alpha);
        Assert.Equal(SKColors.White, bitmap.GetPixel(17, 14));
        Assert.Equal(SKColors.Red, bitmap.GetPixel(27, 14));
        Assert.Equal(SKColor.FromHsv(180, 50, 100), bitmap.GetPixel(12, 14));
        Assert.Equal(SKColor.FromHsv(270, 100, 100), bitmap.GetPixel(17, 4));
    }
}
