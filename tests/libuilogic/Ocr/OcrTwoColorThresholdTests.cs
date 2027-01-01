using Nikse.SubtitleEdit.UiLogic.Ocr;
using SkiaSharp;

namespace LibUiLogicTests.Ocr;

/// <summary>
/// "3D" subtitles carry a grey drop shadow that the fixed two-color threshold of 200 keeps as
/// ink, fusing it with the letters; the threshold switches to Otsu's value only then.
/// </summary>
public class OcrTwoColorThresholdTests
{
    private static NikseBitmap2 Make(SKColor fill, int fillPixels, SKColor edge, int edgePixels)
    {
        using var bitmap = new SKBitmap(100, 10);
        bitmap.Erase(SKColors.Transparent);
        var n = 0;
        for (var y = 0; y < 10; y++)
        {
            for (var x = 0; x < 100; x++, n++)
            {
                if (n < fillPixels)
                {
                    bitmap.SetPixel(x, y, fill);
                }
                else if (n < fillPixels + edgePixels)
                {
                    bitmap.SetPixel(x, y, edge);
                }
            }
        }

        return new NikseBitmap2(bitmap);
    }

    [Theory]
    [InlineData(128, 160, true)]
    [InlineData(128, 180, false)]
    [InlineData(90, 160, false)]
    public void KeepSparseHalfBrightEdges(int grey, int edges, bool keep)
    {
        var bitmap = new NikseBitmap2(100, 10);
        var edge = new SKColor((byte)grey, (byte)grey, (byte)grey);
        for (var i = 0; i < 1000; i++)
        {
            bitmap.SetPixel(i % 100, i / 100, i < 320 ? SKColors.Black :
                i < 320 + edges ? edge : SKColors.White);
        }

        Assert.Equal(keep ? OcrTwoColorThreshold.Default : grey * 3 + 1, OcrTwoColorThreshold.Get(bitmap));
    }

    [Theory]
    [InlineData(124, 253, 253, 253, 540, 450, true)]
    [InlineData(90, 192, 192, 11, 210, 170, true)]
    [InlineData(124, 253, 253, 253, 80, 450, false)]
    [InlineData(124, 253, 253, 253, 470, 450, false)]
    public void ThreeTonePalette_SeparatesHeavyOutlines(int grey, int red, int green, int blue,
        int outlineCount, int fillCount, bool heavy)
    {
        var bitmap = new NikseBitmap2(100, 20);
        for (var i = 0; i < 2000; i++)
        {
            var color = i < 1000 ? SKColors.Black :
                i < 1000 + outlineCount ? new SKColor((byte)grey, (byte)grey, (byte)grey) :
                i < 1000 + outlineCount + fillCount ? new SKColor((byte)red, (byte)green, (byte)blue) :
                SKColors.Transparent;
            bitmap.SetPixel(i % 100, i / 100, color);
        }

        Assert.Equal(heavy ? grey * 3 + 1 : OcrTwoColorThreshold.Default, OcrTwoColorThreshold.Get(bitmap));
    }

    [Fact]
    public void WhiteTextWithBlackOutline_KeepsDefault()
    {
        var bitmap = Make(SKColors.White, 400, SKColors.Black, 300);

        Assert.Equal(OcrTwoColorThreshold.Default, OcrTwoColorThreshold.Get(bitmap));
    }

    [Fact]
    public void FewAntiAliasedGreyPixels_KeepsDefault()
    {
        var bitmap = Make(SKColors.White, 400, new SKColor(90, 90, 90), 30);

        Assert.Equal(OcrTwoColorThreshold.Default, OcrTwoColorThreshold.Get(bitmap));
    }

    [Fact]
    public void WhiteTextWithTranslucentEdges_KeepsDefault()
    {
        var bitmap = Make(SKColors.White, 400, new SKColor(255, 255, 255, 150), 300);

        Assert.Equal(OcrTwoColorThreshold.Default, OcrTwoColorThreshold.Get(bitmap));
    }

    [Fact]
    public void GreenOnBlack_PreservesDimmerStrokes()
    {
        var bitmap = Make(SKColors.Lime, 250, new SKColor(0, 115, 0), 200);

        Assert.InRange(OcrTwoColorThreshold.Get(bitmap), 1, 115);
    }

    [Fact]
    public void GreenAndWhiteText_KeepsBothSpeakers()
    {
        var bitmap = Make(SKColors.Lime, 250, SKColors.White, 250);

        Assert.InRange(OcrTwoColorThreshold.Get(bitmap), 1, 115);
    }

    [Fact]
    public void GreyDropShadow_IsThresholdedAway()
    {
        // Light grey fill with a large mid-grey (sum 240) shadow, which 200 would keep as ink.
        var bitmap = Make(new SKColor(220, 220, 220), 400, new SKColor(80, 80, 80), 300);

        var threshold = OcrTwoColorThreshold.Get(bitmap);

        Assert.InRange(threshold, 241, 660);
    }
}
