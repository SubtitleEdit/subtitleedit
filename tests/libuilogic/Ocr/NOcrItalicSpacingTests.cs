using Nikse.SubtitleEdit.UiLogic.Ocr;
using SkiaSharp;

namespace LibUiLogicTests.Ocr;

public class NOcrItalicSpacingTests
{
    [Fact]
    public void ShippedLatinDb_ItalicTwoKeepsTimeInOneRun()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Ocr", "Latin.nocr")))
        {
            dir = dir.Parent;
        }

        Assert.SkipWhen(dir == null, "Ocr/Latin.nocr not found");
        var db = new NOcrDb(Path.Combine(dir!.FullName, "Ocr", "Latin.nocr"));

        NOcrChar ReadTwo(string pixels)
        {
            var rows = pixels.ReplaceLineEndings("\n").Split('\n');
            var bitmap = new NikseBitmap2(rows[0].Length, rows.Length);
            for (var y = 0; y < rows.Length; y++)
            {
                for (var x = 0; x < rows[y].Length; x++)
                {
                    if (rows[y][x] == '#')
                    {
                        bitmap.SetPixel(x, y, SKColors.White);
                    }
                }
            }

            var item = new ImageSplitterItem2(0, 0, bitmap);
            var match = db.GetMatch(bitmap, [item], item, 0, true, 25, italicFactor: 0.2);
            Assert.Equal("2", match?.Text);
            return match!;
        }

        var italic = ReadTwo("""
            ..............###..........
            .........#############.....
            .......#################...
            ......###################..
            .....#####################.
            .....######################
            ....#########....##########
            .....######........########
            ......####..........#######
            ........#...........#######
            .....................######
            ....................#######
            ....................#######
            ....................#######
            ...................#######.
            ...................#######.
            ..................########.
            ..................#######..
            .................#######...
            ................########...
            ...............########....
            ...............#######.....
            ..............########.....
            .............########......
            ............########.......
            ...........########........
            ...........########........
            ..........########.........
            .........########..........
            ........########...........
            ........#######............
            .......########............
            ......########.............
            .....########..............
            ....########...............
            ....########...............
            ...########................
            ..#######################..
            .########################..
            #########################..
            #########################..
            ########################...
            ########################...
            """);
        var upright = ReadTwo("""
            ....###...
            ..######..
            .########.
            ##########
            ###...####
            ##.....###
            .......###
            .......###
            .......###
            .......###
            .......###
            ......####
            ......###.
            .....####.
            .....###..
            ....####..
            ...####...
            ...###....
            ..####....
            .####.....
            ####......
            ##########
            ##########
            ##########
            """);
        Assert.False(upright.Italic);
        var chars = new List<NOcrChar> { italic };
        chars.AddRange(" p.m. tomorrow.".Select(c => new NOcrChar(c.ToString()) { Italic = char.IsLetter(c) }));
        Assert.Equal("<i>2 p.m. tomorrow.</i>", ItalicTextMerger.MergeWithItalicTags(chars));
    }

    // A 40 px stem leans nine pixels over its neighbour.
    private static NOcrChar Stem(string text, int x, bool italic = true)
    {
        var bitmap = new NikseBitmap2(15, 40);
        for (var y = 0; y < 40; y++)
        {
            for (var i = 0; i < 6; i++)
            {
                bitmap.SetPixel(9 - y / 4 + i, y, SKColors.White);
            }
        }

        return new NOcrChar(text) { Italic = italic, ImageSplitterItem = new ImageSplitterItem2(x, 0, bitmap) };
    }

    private static string Fix(params NOcrChar[] chars) =>
        string.Concat(NOcrSpaceDetector.FixSpacingAfterRecognition(chars.ToList(), 16).Select(c => c.Text));

    [Fact]
    public void QuotedDoubleL_KeepsThePrecedingSpace()
    {
        Assert.Equal("the 'll'", Fix(Stem("t", 0), Stem("h", 9), Stem("e", 18), new NOcrChar(" "),
            Stem("'", 40), Stem("l", 49), Stem("l", 58), Stem("'", 67)));
    }

    [Fact]
    public void AdjacentBoxes_ClearWordSpaceAlongSlant()
    {
        // A 12 px gap along the stems leaves only three columns between the boxes.
        Assert.Equal("l j", Fix(Stem("l", 0), Stem("j", 18)));
        Assert.Equal("3 m", Fix(Stem("3", 0), Stem("m", 18)));
        Assert.Equal("a b c", Fix(Stem("a", 0), Stem("b", 18), Stem("c", 36)));
    }

    [Fact]
    public void ShortItalicLetters_UseLineHeightForWordGap()
    {
        var left = Stem("r", 0);
        var right = Stem("o", 18);
        left.ImageSplitterItem!.Top = 14;
        right.ImageSplitterItem!.Top = 14;

        Assert.Equal("ro", Fix(left, right));
    }

    [Fact]
    public void SingleDescender_DoesNotRaiseWordGapThreshold()
    {
        var left = Stem("r", 0);
        var right = Stem("y", 21);
        right.ImageSplitterItem!.Top = 14;

        Assert.Equal("r y", Fix(left, right));
    }

    [Fact]
    public void CloseItalicLetters_DropSpuriousSpace()
    {
        var left = Stem("o", 0);
        var right = Stem("v", 10);
        Assert.Equal("ov", Fix(left, new NOcrChar(" "), right));
        Assert.Equal("o v", Fix(left, new NOcrChar(" "), Stem("v", 24)));
        Assert.Equal("o" + Environment.NewLine + "v", Fix(left, new NOcrChar(Environment.NewLine), right));
    }

    [Fact]
    public void SplitItalicLetter_UsesThePieceFacingTheGap()
    {
        var t = Stem("t", 0);
        var m = Stem("m", 18);
        m.ExpandCount = 2;
        var arch = Stem("", 30);
        var next = Stem("t", 42);
        var result = NOcrSpaceDetector.FixSpacingAfterRecognition([t, m, new NOcrChar(" "), next], 16,
            [t.ImageSplitterItem!, m.ImageSplitterItem!, arch.ImageSplitterItem!, next.ImageSplitterItem!]);

        Assert.Equal("t mt", string.Concat(result.Select(c => c.Text)));
    }

    [Fact]
    public void NonLettersAndUprightOrExpandedMatches_KeepTheirSpacing()
    {
        Assert.Equal("10", Fix(Stem("1", 0), Stem("0", 18)));
        Assert.Equal("f.", Fix(Stem("f", 0), Stem(".", 18)));
        Assert.Equal("To", Fix(Stem("T", 0, false), Stem("o", 18)));
        var expanded = Stem("ë", 0);
        expanded.ExpandCount = 2;
        Assert.Equal("ën", Fix(expanded, Stem("n", 18)));
    }
}
