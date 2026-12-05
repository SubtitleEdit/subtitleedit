using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;

namespace UITests.Logic.Media;

public class SpectrogramStyleTests
{
    [Fact]
    public void GlasslineOutlinesSpeechEnergyAndEmberKeepsItsCopperPalette()
    {
        const int fftSize = 256;
        var samples = new double[fftSize * 16];
        for (var i = fftSize * 4; i < fftSize * 12; i++)
        {
            samples[i] = Math.Sin(2 * Math.PI * 11 * i / fftSize) * 0.4;
        }

        var glassline = new WavePeakGenerator2.SpectrogramDrawer(fftSize,
            WavePeakGenerator2.SpectrogramDrawer.GeneratePalette(SeSpectrogramStyle.Glassline), drawContour: true);
        var ember = new WavePeakGenerator2.SpectrogramDrawer(fftSize,
            WavePeakGenerator2.SpectrogramDrawer.GeneratePalette(SeSpectrogramStyle.Ember));

        using var glassImage = glassline.Draw(samples);
        using var emberImage = ember.Draw(samples);
        var mint = new SKColor(197, 255, 229);
        Assert.Contains(mint, glassImage.Pixels);
        Assert.DoesNotContain(mint, emberImage.Pixels);
        Assert.Contains(emberImage.Pixels, color => color.Red > 180 && color.Red > color.Blue + 40);
        Assert.Equal(new SKColor(16, 26, 33), glassImage.GetPixel(0, 0));
        Assert.Equal(new SKColor(23, 21, 24), emberImage.GetPixel(0, 0));
    }
}
