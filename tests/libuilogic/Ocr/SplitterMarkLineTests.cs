using Nikse.SubtitleEdit.UiLogic.Ocr;
using SkiaSharp;

namespace LibUiLogicTests.Ocr;

/// <summary>
/// In large text with no ascender over the accents, the accent band of "À trois heures." and
/// the i-dot of "camion," were cut off as a line of their own (#17285).
/// </summary>
public class SplitterMarkLineTests
{
    [Fact]
    public void TransparentClearFrameHasNoGlyphsOrLineBreaks()
    {
        var bitmap = new NikseBitmap2(1920, 1080);
        Assert.Empty(NikseBitmapImageSplitter2.SplitBitmapToLettersNew(bitmap, 1, false, true, 25, true));
    }

    [Theory]
    [InlineData(30)]
    [InlineData(130)]
    public void DescenderOverlapsTheNextLineWithoutTouchingIt(int lowerX)
    {
        var letters = Split(62, 16, (canvas, paint) =>
        {
            canvas.DrawRect(20, 0, 40, 24, paint);
            canvas.DrawRect(56, 24, 4, 6, paint);
            canvas.DrawRect(lowerX, 26, 4, 8, paint);
            canvas.DrawRect(lowerX, 34, 40, 28, paint);
        });

        Assert.Equal(2, GlyphLineCount(letters));
        Assert.Equal(new[] { 30, 36 }, letters.Where(l => l.NikseBitmap != null).Select(l => l.NikseBitmap!.Height));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    public void AccentSeparatedByThreeRows_BelongsToLowerLine(int width)
    {
        var letters = Split(112, 30, (canvas, paint) =>
        {
            canvas.DrawRect(20, 0, 20, 50, paint);
            canvas.DrawRect(24, 52, width, 8, paint);
            canvas.DrawRect(20, 63, 20, 49, paint);
        });

        Assert.Equal(2, GlyphLineCount(letters));
        Assert.Equal(new[] { 50, 60 }, letters.Where(l => l.NikseBitmap != null).Select(l => l.NikseBitmap!.Height));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void DetachedOgonekStaysWithUpperLine(int gap)
    {
        var letters = Split(78, 20, (canvas, paint) =>
        {
            canvas.DrawRect(20, 0, 20, 26, paint);
            canvas.DrawRect(28, 26 + gap, 2, 8, paint);
            canvas.DrawRect(28, 31 + gap, 6, 3, paint);
            canvas.DrawRect(20, 46, 20, 26, paint);
        });

        Assert.Equal(2, GlyphLineCount(letters));
        Assert.Equal(new[] { 34 + gap, 26 }, letters.Where(l => l.NikseBitmap != null).Select(l => l.NikseBitmap!.Height));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void PeriodAtUpperBaseline_StaysWithUpperLine(int gap)
    {
        var letters = Split(100 + gap, 30, (canvas, paint) =>
        {
            canvas.DrawRect(20, 0, 20, 50, paint);
            canvas.DrawRect(46, 44, 6, 6, paint);
            canvas.DrawRect(40, 50 + gap, 20, 50, paint);
        });

        Assert.Equal(2, GlyphLineCount(letters));
        var firstLine = letters.TakeWhile(l => l.SpecialCharacter != Environment.NewLine);
        Assert.Equal(new[] { 50, 6 }, firstLine.Where(l => l.NikseBitmap != null).Select(l => l.NikseBitmap!.Height));
    }

    private static List<ImageSplitterItem2> Split(int height, int minLineHeight, Action<SKCanvas, SKPaint> draw)
    {
        var bmp = new SKBitmap(700, height);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.Transparent);
            using var paint = new SKPaint { Color = SKColors.White };
            draw(canvas, paint);
        }

        return NikseBitmapImageSplitter2.SplitBitmapToLettersNew(new NikseBitmap2(bmp), 12, false, true, minLineHeight, true);
    }

    /// <summary>Lines with glyphs in them (an empty trailing line item doesn't count).</summary>
    private static int GlyphLineCount(List<ImageSplitterItem2> letters)
    {
        var count = 0;
        var lineHasGlyph = false;
        foreach (var letter in letters)
        {
            if (letter.SpecialCharacter == Environment.NewLine)
            {
                count += lineHasGlyph ? 1 : 0;
                lineHasGlyph = false;
            }
            else if (letter.NikseBitmap != null)
            {
                lineHasGlyph = true;
            }
        }

        return count + (lineHasGlyph ? 1 : 0);
    }

    // The pixels of "À trois" from the issue's image: a 14 px accent, 7 rows over the cap height,
    // and the empty rows the top-only crop leaves under the text.
    private static void DrawAGraveTrois(SKCanvas canvas, SKPaint paint)
    {
        canvas.DrawRect(26, 0, 20, 14, paint);   // grave accent
        canvas.DrawRect(0, 21, 78, 79, paint);   // "A"
        canvas.DrawRect(112, 25, 30, 75, paint); // "t"
        canvas.DrawRect(148, 43, 34, 57, paint); // "r"
        canvas.DrawRect(186, 43, 56, 57, paint); // "o"
    }

    [Theory]
    [InlineData(12)]
    [InlineData(54)]
    [InlineData(61)]
    public void CapitalAccentOverLine_StaysInTheLine(int minLineHeight)
    {
        var letters = Split(137, minLineHeight, DrawAGraveTrois);

        Assert.Equal(1, GlyphLineCount(letters));
        var first = letters.First(l => l.NikseBitmap != null);
        Assert.Equal(0, first.Y);
        Assert.Equal(100, first.NikseBitmap!.Height); // "À" as one glyph, accent included
    }

    [Theory]
    [InlineData(12)]
    [InlineData(54)]
    public void IDotInLineWithoutAscenders_StaysOnTheI(int minLineHeight)
    {
        var letters = Split(157, minLineHeight, (canvas, paint) =>
        {
            canvas.DrawRect(0, 22, 54, 64, paint);   // "c"
            canvas.DrawRect(60, 22, 56, 64, paint);  // "a"
            canvas.DrawRect(222, 0, 12, 16, paint);  // dot
            canvas.DrawRect(222, 19, 12, 67, paint); // stem
            canvas.DrawRect(246, 22, 58, 64, paint); // "o"
        });

        Assert.Equal(1, GlyphLineCount(letters));
        var i = Assert.Single(letters, l => l.NikseBitmap != null && l.X >= 221 && l.X <= 223);
        Assert.Equal(86, i.NikseBitmap!.Height);
    }

    [Fact]
    public void TwoTextLines_StayTwoLines()
    {
        var letters = Split(240, 54, (canvas, paint) =>
        {
            canvas.DrawRect(0, 0, 60, 86, paint);
            canvas.DrawRect(80, 22, 56, 64, paint);
            canvas.DrawRect(0, 120, 60, 86, paint);
            canvas.DrawRect(80, 142, 56, 64, paint);
        });

        Assert.Equal(2, GlyphLineCount(letters));
    }

    [Fact]
    public void SmallLineFarAboveText_StaysOwnLine()
    {
        // "..." on a line of its own: short, but a full line gap away.
        var letters = Split(220, 25, (canvas, paint) =>
        {
            canvas.DrawRect(0, 0, 12, 12, paint);
            canvas.DrawRect(20, 0, 12, 12, paint);
            canvas.DrawRect(40, 0, 12, 12, paint);
            canvas.DrawRect(0, 50, 60, 86, paint);
            canvas.DrawRect(80, 72, 56, 64, paint);
        });

        Assert.Equal(2, GlyphLineCount(letters));
    }
}
