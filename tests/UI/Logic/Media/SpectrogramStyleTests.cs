using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;

namespace UITests.Logic.Media;

public class SpectrogramStyleTests
{
    private const int FftSize = 256;
    private const int ToneBin = 11;
    private const double SecondsPerColumn = FftSize / 16000d;

    [Fact]
    public void GlasslineTracesTheToneAtItsLogFrequency()
    {
        using var image = MakeDrawer(SeSpectrogramStyle.Glassline).Draw(MakeToneBurst());
        var row = (int)Math.Round((image.Height - 1) * (1 - Math.Log(1 + ToneBin) / Math.Log(image.Height)));

        var trace = image.GetPixel(16, row);
        Assert.True(trace.Green > 210 && trace.Green > trace.Red);
        Assert.True(trace.Green > image.GetPixel(16, image.Height - 1 - ToneBin).Green);
        Assert.Equal(new SKColor(16, 26, 33), image.GetPixel(0, 0));
    }

    [Fact]
    public void EmberBrightensTheAttackAndLetsTheTrailFade()
    {
        var samples = MakeToneBurst();
        var drawer = MakeDrawer(SeSpectrogramStyle.Ember);
        using var image = drawer.Draw(samples);
        const int bands = 40;
        var hz = ToneBin / SecondsPerColumn;
        var band = (int)Math.Round((bands + 1) * Math.Log(1 + hz / 700) /
            Math.Log(1 + (FftSize / 2 - 0.5) / SecondsPerColumn / 700)) - 1;
        var row = image.Height - (band + 1) * image.Height / bands;
        var onset = image.GetPixel(8, row);
        var sustain = image.GetPixel(22, row);
        Assert.True(onset.Green > sustain.Green && sustain.Red > sustain.Blue);
        Assert.Equal(new SKColor(23, 21, 24), image.GetPixel(39, row));

        // A fresh worker gets audio before the tile boundary and produces the same trail.
        using var tile = MakeDrawer(SeSpectrogramStyle.Ember).Draw(samples[(FftSize * 2)..], leadingColumns: 10);
        Assert.Equal(image.GetPixel(12, row), tile.GetPixel(0, row));
    }

    private static double[] MakeToneBurst()
    {
        var samples = new double[FftSize * 40];
        for (var i = FftSize * 8; i < FftSize * 26; i++)
        {
            samples[i] = Math.Sin(2 * Math.PI * ToneBin * i / FftSize) * 0.4;
        }

        return samples;
    }

    private static WavePeakGenerator2.SpectrogramDrawer MakeDrawer(SeSpectrogramStyle style) =>
        new(FftSize, WavePeakGenerator2.SpectrogramDrawer.GeneratePalette(style), style, SecondsPerColumn);
}
