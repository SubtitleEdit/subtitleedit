using Nikse.SubtitleEdit.UiLogic.Ocr;
using SkiaSharp;

namespace LibUiLogicTests.Ocr;

/// <summary>
/// A steep italic "l" or "I" is a slanted bar - the shape of "/" - so an italic line read
/// "/ wou/d abso/ute/y /ove". Among italic letters, a slash whose straightened glyph is a bar is
/// read as "l" or "I" by the letters around it.
/// </summary>
public class NOcrDbItalicSlashTests
{
    private const double Slant = 0.3;

    private static NikseBitmap2 Draw(int width, int height, Action<SKCanvas, SKPaint> draw)
    {
        var bmp = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.Transparent);
            using var paint = new SKPaint { Color = SKColors.White, IsAntialias = false };
            draw(canvas, paint);
        }

        return new NikseBitmap2(bmp);
    }

    private static NikseBitmap2 Bar() => Draw(6, 30, (c, p) => c.DrawRect(0, 0, 6, 30, p));

    /// <summary>A ring that sits on the baseline, 20 px high.</summary>
    private static NikseBitmap2 Ring() => Draw(20, 20, (c, p) =>
    {
        c.DrawRect(0, 0, 20, 5, p);
        c.DrawRect(0, 15, 20, 5, p);
        c.DrawRect(0, 0, 5, 20, p);
        c.DrawRect(15, 0, 5, 20, p);
    });

    /// <summary>Slants an upright glyph: each row moves left by its distance from the top x factor.</summary>
    private static NikseBitmap2 Shear(NikseBitmap2 upright, double factor)
    {
        var maxShift = (int)Math.Round((upright.Height - 1) * factor, MidpointRounding.AwayFromZero);
        var sheared = new NikseBitmap2(upright.Width + maxShift, upright.Height);
        for (var y = 0; y < upright.Height; y++)
        {
            var offset = maxShift - (int)Math.Round(y * factor, MidpointRounding.AwayFromZero);
            for (var x = 0; x < upright.Width; x++)
            {
                if (upright.GetAlpha(x, y) > 0)
                {
                    sheared.SetPixel(x + offset, y, upright.GetPixel(x, y));
                }
            }
        }

        return sheared;
    }

    private static NOcrChar Entry(string text, NikseBitmap2 bitmap, int marginTop, bool italic = false)
    {
        var oc = new NOcrChar(text) { Width = bitmap.Width, Height = bitmap.Height, MarginTop = marginTop, Italic = italic };
        NOcrChar.GenerateLineSegments(60, false, oc, bitmap, NOcrLineAlgorithm.Random, new Random(1));
        return oc;
    }

    /// <summary>"/" is the slanted bar itself, "l" the upright bar, "o" the ring (italic or not).</summary>
    private static NOcrDb Db(bool italicRing)
    {
        var db = new NOcrDb(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".nocr"));
        db.Add(Entry("/", Shear(Bar(), Slant), 0));
        db.Add(Entry("l", Bar(), 0));
        db.Add(Entry("o", Shear(Ring(), Slant), 10, italicRing));
        return db;
    }

    [Fact]
    public void DistinctSerifCapitalI_AfterLowercase_KeepsExactMatch()
    {
        var db = new NOcrDb(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".nocr"));
        var serif = Draw(16, 30, (c, p) =>
        {
            c.DrawRect(5, 0, 6, 30, p);
            c.DrawRect(0, 0, 16, 4, p);
            c.DrawRect(0, 26, 16, 4, p);
        });
        db.Add(Entry("l", Bar(), 0));
        db.Add(Entry("I", serif, 0));
        db.Add(Entry("c", Ring(), 10));
        var parent = new NikseBitmap2(100, 40);
        var first = new ImageSplitterItem2(0, 10, Ring()) { Top = 10 };
        var capital = new ImageSplitterItem2(25, 0, serif) { Top = 0 };

        // The cI in McIntyre must survive contextual disambiguation.
        Assert.Equal("I", db.GetMatch(parent, [capital], capital, 0, true, 25)?.Text);
        Assert.Equal("I", db.GetMatch(parent, [first, capital], capital, 0, true, 25)?.Text);
    }

    [Theory]
    [InlineData(0, "l")]
    [InlineData(10, "I")] // A bar trained at another vertical position isn't an exact alternative.
    public void SameBarInDifferentWords_ResolvesAfterCacheLookup(int lowercaseTop, string expectedMiddle)
    {
        var db = new NOcrDb(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".nocr"));
        db.Add(Entry("l", Bar(), lowercaseTop));
        db.Add(Entry("I", Bar(), 0)); // most recently trained entry wins the exact match
        db.Add(Entry("o", Ring(), 10));
        var parent = new NikseBitmap2(100, 40);
        var bar = new ImageSplitterItem2(25, 0, Bar()) { Top = 0 };
        var first = new ImageSplitterItem2(0, 10, Ring()) { Top = 10 };
        var last = new ImageSplitterItem2(35, 10, Ring()) { Top = 10 };

        Assert.Equal("I", db.GetMatch(parent, [bar], bar, 0, true, 25)?.Text);
        Assert.Equal(expectedMiddle, db.GetMatch(parent, [first, bar, last], bar, 0, true, 25)?.Text);
        Assert.Equal("I", db.GetMatch(parent, [bar], bar, 0, true, 25)?.Text);
    }

    [Theory]
    [InlineData("o", "l")]
    [InlineData("t", "I")]
    public void ScaledBarAtCueStart_DistinguishesLookFromIt(string next, string expected)
    {
        var db = new NOcrDb(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".nocr"));
        db.Add(Entry("l", Shear(Bar(), Slant), 0, true));
        db.Add(Entry("I", Bar(), 0));
        db.Add(Entry(next, Ring(), 10));
        var glyph = Draw(6, 29, (c, p) => c.DrawRect(0, 0, 6, 29, p));
        var bar = new ImageSplitterItem2(0, 0, glyph) { Top = 0 };
        var following = new ImageSplitterItem2(10, 10, Ring()) { Top = 10 };

        Assert.Equal("I", db.GetMatchSingle(glyph, 0, true, 25)?.Text);
        var match = db.GetMatch(new NikseBitmap2(100, 40), [bar, following], bar, 0, true, 25);
        Assert.Equal(expected, match?.Text);
    }

    [Theory]
    [InlineData("R|Bs.", "l", "I")]
    [InlineData("PATR|cK", "l", "I")]
    [InlineData("P0|ice", "I", "l")]
    [InlineData("10|2", "I", "I")]
    public void AmbiguousBar_UsesNeighborHeightBeforeCaseAndDigitFixes(string raw, string initial, string expected)
    {
        var db = new NOcrDb(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".nocr"));
        var bar = new ImageSplitterItem2(0, 0, Bar());
        db.Add(Entry(initial == "I" ? "l" : "I", bar.NikseBitmap!, 0));
        db.Add(Entry(initial, bar.NikseBitmap!, 0));

        var items = new List<ImageSplitterItem2>();
        foreach (var c in raw)
        {
            if (c == '|')
            {
                items.Add(bar);
                continue;
            }

            // The raw c in PATRICK is cap height. The raw zero in Police is x-height.
            var top = c == 's' || c == '0' && raw.StartsWith('P') ? 10 : 0;
            var width = 16 + items.Count;
            var glyph = Draw(width, 30 - top, (canvas, paint) => canvas.DrawRect(0, 0, width, 30 - top, paint));
            db.Add(Entry(c.ToString(), glyph, top));
            items.Add(new ImageSplitterItem2(0, top, glyph) { Top = top });
        }

        Assert.Equal(expected, db.GetMatch(new NikseBitmap2(240, 40), items, bar, 0, true, 25)?.Text);
    }

    [Theory]
    [InlineData("[student] |s it", "I")]
    [InlineData("-|f she", "I")]
    [InlineData("do | need", "I")]
    [InlineData("|t’S fine", "I")]
    [InlineData("…| need", "I")]
    [InlineData("a |ittle", "l")]
    [InlineData("2 |.", "l")]
    [InlineData("jövendö|éseit", "l")]
    [InlineData("when | speak", "I", true)]
    [InlineData("|'m home", "I")]
    [InlineData("-|sn't that", "I")]
    [InlineData("-| have", "I")]
    [InlineData("ache. | feel", "I")]
    [InlineData("-|s she", "I")]
    [InlineData("|t's a boy", "I")]
    [InlineData("—|t’s a boy", "I")]
    [InlineData("|'amour", "l")]
    [InlineData("-|’Italie", "l")]
    [InlineData("|ook", "l")]
    [InlineData("be|ly", "l")]
    [InlineData("2 |", "l")]
    [InlineData("DR|VER:", "I", false, false)]
    [InlineData("S|D:", "I", false, false)]
    [InlineData("|N SPANISH", "I", false, false)]
    [InlineData("MÁG|AÜGY", "I", false, false)]
    [InlineData("A|", "l", false, false)]
    [InlineData("[student] |s it", "I", false, false)]
    [InlineData("do | need", "I", false, false)]
    [InlineData("|t'll work", "I", false, false)]
    [InlineData("|'amour", "l", false, false)]
    [InlineData("2 |", "l", false, false)]
    public void AmbiguousBar_UsesWordAndSentenceContext(string line, string expected, bool scaled = false, bool italic = true)
    {
        var db = new NOcrDb(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".nocr"));
        var glyph = italic ? Shear(Bar(), Slant) : Bar();
        db.Add(Entry("I", glyph, 0, italic));
        db.Add(Entry("l", glyph, 0, italic));
        if (scaled)
        {
            glyph = Shear(Draw(6, 29, (canvas, paint) => canvas.DrawRect(0, 0, 6, 29, paint)), Slant);
        }

        var bar = new ImageSplitterItem2(0, 0, glyph);
        var items = new List<ImageSplitterItem2>();
        // Distinct widths give each surrounding character an unambiguous exact match.
        foreach (var c in line)
        {
            if (c == '|')
            {
                items.Add(bar);
            }
            else if (c == ' ')
            {
                items.Add(new ImageSplitterItem2(" "));
            }
            else
            {
                var width = 16 + items.Count;
                var bitmap = Draw(width, 20, (canvas, paint) => canvas.DrawRect(0, 0, width, 20, paint));
                db.Add(Entry(c.ToString(), bitmap, 0));
                items.Add(new ImageSplitterItem2(0, 0, bitmap));
            }
        }

        Assert.Equal("l", db.GetMatchSingle(glyph, 0, true, 25)?.Text);
        var match = db.GetMatch(new NikseBitmap2(300, 40), items, bar, 0, true, 25);
        Assert.Equal(expected, match?.Text);
        Assert.Equal(italic, match!.Italic);
    }

    /// <summary>"o/o" with the bar in the middle.</summary>
    private static string? MatchMiddle(NOcrDb db)
    {
        var line = new List<ImageSplitterItem2>
        {
            new(0, 10, Shear(Ring(), Slant)) { Top = 10 },
            new(30, 0, Shear(Bar(), Slant)) { Top = 0 },
            new(50, 10, Shear(Ring(), Slant)) { Top = 10 },
        };

        return db.GetMatch(new NikseBitmap2(100, 40), line, line[1], 0, true, 25, italicFactor: Slant)?.Text;
    }

    [Fact]
    public void ItalicKilometresPerHour_PreservesSlash()
    {
        var db = Db(italicRing: true);
        var line = new List<ImageSplitterItem2>();
        foreach (var c in "km/h")
        {
            var width = 16 + line.Count * 5;
            var bitmap = c == '/' ? Shear(Bar(), Slant) :
                Shear(Draw(width, 20, (canvas, paint) => canvas.DrawRect(0, 0, width, 20, paint)), Slant);
            if (c != '/')
            {
                db.Add(Entry(c.ToString(), bitmap, 0, italic: true));
            }

            line.Add(new ImageSplitterItem2(40 * line.Count, 0, bitmap));
        }

        var match = db.GetMatch(new NikseBitmap2(160, 40), line, line[2], 0, true, 25, italicFactor: Slant);
        Assert.Equal("/", match?.Text);
    }

    [Fact]
    public void SlashAmongItalicLetters_IsAnL()
    {
        Assert.Equal("l", MatchMiddle(Db(italicRing: true)));
    }

    [Fact]
    public void SlashAmongUprightLetters_StaysASlash()
    {
        Assert.Equal("/", MatchMiddle(Db(italicRing: false)));
    }

    [Theory]
    [InlineData("[", "o", "oud", true, "l")]
    [InlineData("", "f", "f", false, "I")]
    [InlineData("", "t", "t’S", false, "I")]
    [InlineData("", "'m", "'m", false, "I")]
    [InlineData("a", "i", "ing", false, "l")] // "ca/ling"
    [InlineData("P", "e", "ease", false, "l")] // "P/ease"
    [InlineData("H", "L", "L", false, "I")] // all capitals
    [InlineData("", "", "", false, "I")] // "/ would"
    [InlineData("", "'", "'m", false, "I")] // "/'m"
    [InlineData("", "'", "'II", false, "I")] // "/'II" = "I'll"
    [InlineData("", "'", "'edificio", false, "l")] // Italian "l'edificio"
    [InlineData("", "o", "ove", false, "l")] // "would absolutely /ove"
    [InlineData("", "t", "t's", true, "I")] // "/t's time"
    [InlineData("'", "", "", false, "l")] // "that'/"
    public void ChooseBarLetter_FollowsTheWord(string previous, string next, string wordAfter, bool sentenceStart, string expected)
    {
        Assert.Equal(expected, NOcrDb.ChooseBarLetter(previous, next, wordAfter, () => sentenceStart));
    }
}
