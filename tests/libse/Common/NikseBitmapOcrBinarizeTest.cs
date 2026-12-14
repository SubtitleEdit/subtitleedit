using Nikse.SubtitleEdit.Core.Common;
using SkiaSharp;

namespace LibSETests.Common;

public class NikseBitmapOcrBinarizeTest
{
    // Bright subtitle text of any colour (white, yellow, red, …) must survive the OCR binarization
    // as black "ink"; the dark/transparent background must become white. The old MakeOneColor keyed
    // only on the blue channel, so yellow/red text (blue ≈ 0) was blanked entirely.
    [Fact]
    public void MakeBlackAndWhiteForOcr_KeepsColouredTextAsBlack()
    {
        using var bmp = new SKBitmap(new SKImageInfo(5, 1, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        bmp.SetPixel(0, 0, new SKColor(255, 255, 255)); // white text
        bmp.SetPixel(1, 0, new SKColor(255, 255, 0));   // yellow text
        bmp.SetPixel(2, 0, new SKColor(255, 0, 0));     // red text
        bmp.SetPixel(3, 0, new SKColor(0, 0, 0));       // black background
        bmp.SetPixel(4, 0, new SKColor(0, 0, 0, 0));    // transparent background

        var nbmp = new NikseBitmap(bmp);
        nbmp.MakeBlackAndWhiteForOcr();

        Assert.True(IsBlack(nbmp.GetPixel(0, 0)), "white text should become black ink");
        Assert.True(IsBlack(nbmp.GetPixel(1, 0)), "yellow text should become black ink");
        Assert.True(IsBlack(nbmp.GetPixel(2, 0)), "red text should become black ink");
        Assert.True(IsWhite(nbmp.GetPixel(3, 0)), "black background should become white");
        Assert.True(IsWhite(nbmp.GetPixel(4, 0)), "transparent background should become white");
    }

    [Fact]
    public void VobSub_DropsSaturatedOutlineAndAntialiasing()
    {
        AssertVobSubMask("100", new SKColor(228, 228, 228), new SKColor(228, 0, 215), new SKColor(0, 0, 226));
    }

    [Fact]
    public void VobSub_ExcludesTransparentPixelsFromRangeAndKeepsRedFillAtAlphaCutoff()
    {
        AssertVobSubMask("010", SKColors.Black, new SKColor(255, 0, 0, 100), new SKColor(255, 255, 255, 99));
    }

    [Fact]
    public void VobSub_KeepsOnlyOneBorderlineGreyEdgeAndLeavesGapsOpen()
    {
        var grey = new SKColor(124, 124, 124);
        var fill = new SKColor(253, 253, 253);
        AssertVobSubMask("0110100", SKColors.Black, grey, fill, grey, fill, grey, SKColors.Black);
        AssertVobSubMask("0010", SKColors.Black, new SKColor(100, 100, 100), fill, SKColors.Black);
    }

    [Fact]
    public void VobSub_MidpointEdgeRequiresOpaqueFillInTheSameRow()
    {
        var grey = new SKColor(100, 100, 100);
        var fill = new SKColor(200, 200, 200);
        AssertVobSubMask("011", SKColors.Black, grey, fill);
        AssertVobSubMask("10000", fill, SKColors.Black, grey, SKColors.Transparent, new SKColor(255, 255, 255, 99));

        using var bmp = new SKBitmap(2, 2);
        bmp.SetPixel(0, 0, SKColors.Black);
        bmp.SetPixel(1, 0, grey);
        bmp.SetPixel(0, 1, fill);
        bmp.SetPixel(1, 1, grey);
        var nbmp = new NikseBitmap(bmp);
        nbmp.MakeBlackAndWhiteForVobSubOcr();
        Assert.Equal(SKColors.White, nbmp.GetPixel(1, 0));
        Assert.Equal(SKColors.White, nbmp.GetPixel(1, 1));
    }

    [Fact]
    public void VobSub_DoesNotExtendColouredOrTransparentEdges()
    {
        AssertVobSubMask("001", SKColors.Black, new SKColor(255, 0, 0), new SKColor(154, 154, 154));
        AssertVobSubMask("001", SKColors.Black, new SKColor(124, 124, 124, 99), SKColors.White);
        AssertVobSubMask("1000", SKColors.White, SKColors.Black, new SKColor(124, 124, 124), new SKColor(255, 255, 255, 99));
    }

    [Fact]
    public void VobSub_FallsBackForBlankAndLowContrastFrames()
    {
        AssertVobSubMask("0", SKColors.Transparent);
        AssertVobSubMask("10", SKColors.Red, SKColors.Transparent);
        AssertVobSubMask("11", new SKColor(140, 140, 140), new SKColor(145, 145, 145));
    }

    private static void AssertVobSubMask(string expected, params SKColor[] colors)
    {
        using var bmp = new SKBitmap(colors.Length, 1, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        for (var i = 0; i < colors.Length; i++)
        {
            bmp.SetPixel(i, 0, colors[i]);
        }

        var nbmp = new NikseBitmap(bmp);
        nbmp.MakeBlackAndWhiteForVobSubOcr();

        Assert.Equal(colors.Length, expected.Length);
        for (var i = 0; i < colors.Length; i++)
        {
            Assert.Equal(expected[i] == '1' ? SKColors.Black : SKColors.White, nbmp.GetPixel(i, 0));
        }
    }

    private static bool IsBlack(SKColor c) => c.Red < 64 && c.Green < 64 && c.Blue < 64;

    private static bool IsWhite(SKColor c) => c.Red > 192 && c.Green > 192 && c.Blue > 192;
}
