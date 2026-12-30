using Nikse.SubtitleEdit.UiLogic.Ocr;
using SkiaSharp;

namespace LibUiLogicTests.Ocr;

public class NOcrLatinSubtitleTests
{
    private static NOcrDb LoadLatin()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Ocr", "Latin.nocr")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return new NOcrDb(Path.Combine(dir.FullName, "Ocr", "Latin.nocr"));
    }

    [Fact]
    public void ShippedDatabase_DvdLowercaseTDoesNotMatchSmallComma()
    {
        Check(LoadLatin(), "t", 3, false, """
            ..###..
            ..###..
            ..###..
            #######
            #######
            ..###..
            ..###..
            ..###..
            ..###..
            ..###..
            ..###..
            ..###..
            ..###..
            ..###..
            ..#####
            ...####
            """);
    }

    [Fact]
    public void ShippedDatabase_DottedIAndFlatTopFive()
    {
        var db = LoadLatin();

        Check(db, "i", 0, false, """
            ....#....
            ..#####..
            .#######.
            .########
            #########
            #########
            .#######.
            ..#####..
            ...###...
            .........
            .........
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            .#######.
            """);
        Check(db, "5", 0, false, """
            ..######################..
            ..######################..
            ..######################..
            ..######################..
            ..######################..
            ..######################..
            ..######################..
            ..######..................
            ..######..................
            .#######..................
            .#######..................
            .#######..................
            .#######....####..........
            .######...##########......
            .######.#############.....
            .######################...
            .######################...
            .#######################..
            .########################.
            #########.......#########.
            ########..........########
            .#####............########
            ...................#######
            ...................#######
            ...................#######
            ...................#######
            ...................#######
            #######...........########
            ########.........########.
            .#########.....##########.
            .#######################..
            ..######################..
            ...####################...
            ....##################....
            ......##############......
            ........##########........
            """);
    }

    [Fact]
    public void ShippedDatabase_ContainsBothReadingsOfIdenticalSubtitleBars()
    {
        var db = LoadLatin();
        // The upright bar starts "Is" and occurs inside "Olvasta".
        // The italic bar occurs in both "I" and "jövendöléseit".
        using var solid = new SKBitmap(5, 42);
        solid.Erase(SKColors.White);
        var upright = new NikseBitmap2(solid);
        var italicBar = new NikseBitmap2(14, 42);
        const double slope = 0.214;
        for (var y = 0; y < italicBar.Height; y++)
        {
            var left = 8 - (int)(y * slope);
            var right = 13 - (int)((y + 0.5) * slope);
            for (var x = left; x <= right; x++)
            {
                italicBar.SetPixel(x, y, SKColors.White);
            }
        }

        foreach (var text in new[] { "I", "l" })
        {
            Assert.Contains(db.OcrCharacters, c => c.Text == text && c.Width == 5 && c.Height == 42 &&
                c.MarginTop == 0 && !c.Italic && NOcrDb.IsMatch(upright, c, 0));
            Assert.Contains(db.OcrCharacters, c => c.Text == text && c.Width == 14 && c.Height == 42 &&
                c.MarginTop == 0 && c.Italic && NOcrDb.IsMatch(italicBar, c, 0));
        }
    }

    [Fact]
    public void ShippedDatabase_SmallLettersAndTouchingItalics()
    {
        var db = LoadLatin();

        // Two-color splitter output, independent of fonts installed on the test host.
        Check(db, "t", 1, false, """
            ..#...
            .##...
            .##...
            .##...
            .###..
            #####.
            #####.
            .##...
            .##...
            .##...
            .##...
            .##...
            .##...
            .##...
            .##...
            .##...
            .##...
            .####.
            ..####
            ...##.
            """);
        Check(db, "í", 0, false, """
            ..###
            ..##.
            .###.
            .##..
            .##..
            ##...
            ##...
            .....
            .....
            .....
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            ##...
            """);
        Check(db, "!", 2, false, """
            ###
            ###
            ###
            ###
            ###
            ###
            ###
            ###
            ###
            ###
            ##.
            ##.
            ##.
            ##.
            ##.
            ##.
            ##.
            ...
            ...
            ###
            ###
            ###
            ###
            """);
        Check(db, "t", 1, false, """
            .##.....
            .##.....
            .##.....
            .##.....
            ########
            ########
            .##.....
            .##.....
            .##.....
            .##.....
            .##.....
            .##.....
            .##.....
            .##.....
            .###....
            .#######
            ..######
            """);
        Check(db, "t", 1, false, """
            .###.....
            .###.....
            .###.....
            .###.....
            #########
            #########
            #########
            .###.....
            .###.....
            .###.....
            .###.....
            .###.....
            .###.....
            .###.....
            .###.....
            .####....
            .####....
            ..#######
            ...######
            """);
        Check(db, "it", 0, true, """
            ........######.............
            ........######......#......
            ........######.....##......
            ........######...####......
            ........######..#####......
            ................#####......
            ................#####......
            ................#####......
            ................#####......
            ................#####......
            ................#####......
            ......######....#####......
            ......####################.
            ......####################.
            ......#####.##############.
            .....######.##############.
            .....######.##############.
            .....######.....#####......
            .....######.....#####......
            ....######......#####......
            ....######......#####......
            ....######......#####......
            ....######......#####......
            ....#####.......#####......
            ...######.......#####......
            ...######.......#####......
            ...######.......#####......
            ...######.......#####......
            ..######........#####......
            ..######........#####......
            ..######........#####......
            ..######........#####......
            ..######........#####......
            .######.........#####......
            .######.........#####......
            .######.........#####......
            .######.........#####......
            .#####..........######.....
            ######..........#######....
            ######..........###########
            ######..........###########
            ######...........##########
            .................##########
            ...................########
            """);

        // A stray single-column outline has no gap between a stem and a dot.
        // Scaling down the narrow exclamation mark previously accepted this.
        using var solid = new SKBitmap(1, 14);
        solid.Erase(SKColors.White);
        Assert.NotEqual("!", db.GetMatchSingle(new NikseBitmap2(solid), 11, true, 25, lastDitch: true)?.Text);
    }

    [Fact]
    public void ShippedDatabase_SimilarLettersAndDigits()
    {
        var db = LoadLatin();

        // The small Danish a and o matched 8 and 0. Keep the zero in "6.00" distinct.
        Check(db, "a", 8, false, """
            ...#####..
            ..#######.
            ..########
            ..#....###
            .......###
            .......###
            ....######
            ..########
            .#########
            .####..###
            ###....###
            ###....###
            ###....###
            ###....###
            .###..####
            .#########
            ..########
            ...###....
            """);

        Check(db, "o", 8, false, """
            ...#####..
            ..#######.
            .########.
            .###..####
            ###....###
            ###....###
            ###....###
            ###.....##
            ###.....##
            ###.....##
            ###....###
            ###....###
            ###....###
            .###...###
            .####.###.
            .########.
            ..######..
            ....###...
            """);

        Check(db, "0", 0, false, """
            ....###....
            ...######..
            ..########.
            .###....##.
            .##.....##.
            .##......##
            ###......##
            ###......##
            ###......##
            ###......##
            ##.......##
            ##.......##
            ##.......##
            ###......##
            ###......##
            .##......##
            .##.....###
            .###....##.
            ..###.####.
            ...######..
            ....###....
            """);

        Check(db, "ż", 0, false, """
            ....##.....
            ....##.....
            ....##.....
            ...........
            ...........
            ...........
            ...........
            ##########.
            ##########.
            .......##..
            ......###..
            .....###...
            .....##....
            ....###....
            ...###.....
            ..###......
            ..###......
            .###.......
            ###........
            ##########.
            ###########
            """);

        Check(db, "ęł", 1, false, """
            .................###..
            .................###..
            .................###..
            .................###..
            .................###..
            .................###..
            .................###..
            ....######.......###..
            ...#########.....###..
            ..###########....#####
            .####....####....#####
            .###......####...#####
            .###.......###...####.
            ###........###..####..
            ####################..
            ####################..
            ##############.#####..
            #############....###..
            ###..............###..
            ####........#....###..
            ####.......###...###..
            .####.....####...###..
            .#####...#####...###..
            ..###########....###..
            ...#########.....###..
            ....#######......###..
            ......................
            ......................
            ....##................
            ....##................
            ....##................
            ...###................
            ...####...............
            ....######............
            ....######............
            .....#####............
            """);
    }

    [Fact]
    public void ShippedDatabase_InvertedPunctuation()
    {
        var db = LoadLatin();

        // The Spanish opening marks matched k and i. The same font also has a dotted i.
        Check(db, "¿", 10, false, """
            ..........#######.........
            ..........#######.........
            ..........#######.........
            ..........#######.........
            ..........#######.........
            ..........#######.........
            ..........#######.........
            ..........................
            ..........................
            ..........................
            ..........#######.........
            ..........#######.........
            ..........#######.........
            .........########.........
            .........########.........
            ........#########.........
            .......##########.........
            ......##########..........
            .....###########..........
            ....###########...........
            ...###########............
            ..###########.............
            .###########..............
            .#########................
            #########.................
            ########..................
            ########..................
            #######...................
            #######...................
            ########..........#######.
            ########..........########
            ########.........#########
            .########.......##########
            .##########...###########.
            ..#######################.
            ...#####################..
            ....###################...
            .....################.....
            .......############.......
            """);

        Check(db, "¡", 11, false, """
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            .......
            .......
            .......
            .#####.
            .#####.
            .#####.
            .#####.
            .#####.
            .#####.
            .#####.
            .#####.
            .#####.
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            """);

        Check(db, "i", 1, false, """
            #######
            #######
            #######
            #######
            #######
            #######
            .......
            .......
            .......
            .......
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            #######
            """);
    }

    [Fact]
    public void ShippedDatabase_SlantedAndAccentedLetters()
    {
        var db = LoadLatin();

        // The italic h and r matched ñ and g. The Lithuanian į matched a bracket.
        Check(db, "h", 1, true, """
            ............#####...........
            ...........######...........
            ...........#####............
            ...........#####............
            ..........######............
            ..........#####.............
            ..........#####.............
            .........#####..............
            .........#####......####....
            .........#####..##########..
            ........###################.
            ........####################
            .......#####################
            .......#########.....#######
            .......#######........######
            ......#######.........######
            ......######..........######
            ......#####...........#####.
            .....######...........#####.
            .....#####...........######.
            .....#####...........#####..
            ....#####............#####..
            ....#####...........#####...
            ...######...........#####...
            ...#####............#####...
            ...#####...........#####....
            ..######...........#####....
            ..#####...........######....
            ..#####...........#####.....
            .#####............#####.....
            .#####...........######.....
            .#####...........#####......
            #####............#####......
            #####...........#####.......
            """);

        Check(db, "r", 8, true, """
            ....................##.
            .........#####...######
            .........#####.########
            ........#####.#########
            ........##############.
            ........##########.....
            .......#########.......
            .......#######.........
            ......#######..........
            ......######...........
            ......#####............
            .....######............
            .....#####.............
            .....#####.............
            ....#####..............
            ....#####..............
            ....#####..............
            ...#####...............
            ...#####...............
            ..######...............
            ..#####................
            ..#####................
            .######................
            .#####.................
            .#####.................
            #####..................
            """);

        Check(db, "į", 1, false, """
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            ............
            ............
            ............
            ............
            ............
            ............
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            .#####......
            ####........
            ####........
            ####........
            ####........
            ####........
            #####.......
            #####.......
            #######..###
            ############
            .###########
            .###########
            ..########..
            """);

        Check(db, "[", 0, false, """
            ####
            ###.
            ##..
            ##..
            ##..
            ##..
            ##..
            ##..
            ##..
            ##..
            ##..
            ##..
            ##..
            ##..
            ##..
            ##..
            ##..
            ##..
            ###.
            ####
            """);
    }

    [Fact]
    public void ShippedDatabase_ItalicDRequiresInkInThePeriodToMatchBothCharacters()
    {
        var db = LoadLatin();
        const string withPeriod = """
            .................................######
            ................................######.
            ................................######.
            ................................######.
            ...............................######..
            ...............................######..
            ...............................######..
            ..............................######...
            ..............................######...
            ..............................######...
            .............................######....
            .............................######....
            .............................######....
            ............................######.....
            ...............########.....######.....
            .............###########....######.....
            ...........##############..######......
            ..........################.######......
            .........########################......
            ........########......##########.......
            .......#######.........#########.......
            ......#######...........########.......
            .....#######............#######........
            .....######..............######........
            ....######...............######........
            ...#######..............######.........
            ...######...............######.........
            ...######...............######.........
            ..######...............######..........
            ..######...............######..........
            .#######...............######..........
            .######...............######...........
            .######...............######...........
            .######...............######...........
            #######..............######............
            #######..............######............
            #######.............######.............
            #######.............######.............
            #######...........########.............
            #######..........########..........##..
            ########........#########........#####.
            #########....############.......######.
            .#######################.......#######.
            .################.######.......#######.
            ..##############..######.......#######.
            ...###########....#####........######..
            .....######.....................###....
            """;

        Check(db, "d.", 0, true, withPeriod);

        // A slanted ascender gives a plain d the same bounding box as d followed by a period.
        var rows = withPeriod.ReplaceLineEndings("\n").Split('\n');
        for (var y = 39; y < rows.Length; y++)
        {
            rows[y] = rows[y][..30].PadRight(rows[y].Length, '.');
        }

        Check(db, "d", 0, true, string.Join('\n', rows));
    }

    [Fact]
    public void ShippedDatabase_SlantedQuoteStillConsumesBothMarks()
    {
        var db = LoadLatin();
        var mark = FromMask("""
            ....######
            ....######
            ...#######
            ...######.
            ...######.
            ..######..
            ..######..
            ..######..
            .######...
            .######...
            .#####....
            .#####....
            .####.....
            .####.....
            ####......
            """);
        var first = new ImageSplitterItem2(0, 0, mark) { Top = 0 };
        var second = new ImageSplitterItem2(10, 0, mark) { Top = 0 };
        var parent = new NikseBitmap2(24, 42);
        for (var y = 0; y < mark.Height; y++)
        {
            for (var x = 0; x < mark.Width; x++)
            {
                if (mark.GetPixel(x, y).Alpha > 0)
                {
                    parent.SetPixel(x, y, SKColors.White);
                    parent.SetPixel(x + second.X, y, SKColors.White);
                }
            }
        }

        foreach (var batch in new[] { true, false })
        {
            var match = db.GetMatch(parent, [first, second], first, 0, true, 25,
                lastDitch: batch, italicFactor: batch ? 0 : 0.2);
            Assert.Equal("\"", match?.Text);
            Assert.Equal(2, match!.ExpandCount);
        }
    }

    // Two-color splitter output from PGS cues. Include the real characters that
    // previously won the match so training a similar shape cannot displace them.
    [Theory]
    [InlineData("italic-w", "w", 20, true)]
    [InlineData("ae", "æ", 8, false)]
    [InlineData("italic-apostrophe-s", "'s", 1, true)]
    [InlineData("italic-zero", "0", 0, true)]
    [InlineData("italic-capital-o", "O", 0, true)]
    [InlineData("slashed-o", "Ø", 0, false)]
    [InlineData("italic-one", "1", 1, true)]
    [InlineData("italic-capital-b", "B", 5, true)]
    [InlineData("italic-eight", "8", 4, true)]
    [InlineData("italic-capital-j", "J", 1, true)]
    [InlineData("italic-l", "l", 0, true)]
    [InlineData("italic-capital-i", "I", 1, true)]
    [InlineData("slash", "/", 0, true)]
    [InlineData("italic-fly-period", "fly.", 0, true)]
    [InlineData("e-circumflex-dot", "ệ", 0, false)]
    [InlineData("a-breve-acute", "ắ", 0, false)]
    [InlineData("a-circumflex-acute", "ấ", 0, false)]
    [InlineData("italic-y", "y", 20, true)]
    [InlineData("italic-s", "s", 20, true)]
    [InlineData("italic-f", "f", 0, true)]
    [InlineData("italic-af", "af", 0, true)]
    [InlineData("italic-a", "a", 19, true)]
    [InlineData("italic-p", "p", 16, true)]
    [InlineData("italic-fr", "fr", 0, true)]
    [InlineData("italic-fi", "fi", 0, true)]
    [InlineData("italic-fl", "fl", 0, true)]
    [InlineData("italic-k", "k", 0, true)]
    [InlineData("italic-b", "b", 0, true)]
    [InlineData("italic-i", "i", 6, true)]
    [InlineData("italic-o", "o", 20, true)]
    [InlineData("italic-ly", "ly", 0, true)]
    [InlineData("italic-of", "of", 0, true)]
    [InlineData("italic-ny", "ny", 20, true)]
    [InlineData("italic-period", ".", 39, true)]
    [InlineData("italic-capital-f", "F", 3, true)]
    [InlineData("italic-c", "c", 20, true)]
    [InlineData("o-acute", "ó", 0, false)]
    [InlineData("a-ring", "å", 0, false)]
    [InlineData("italic-open-counter-o", "o", 10, true)]
    [InlineData("condensed-e", "e", 17, false)]
    [InlineData("condensed-a", "a", 17, false)]
    [InlineData("condensed-acute-e", "é", 3, false)]
    [InlineData("condensed-j", "j", 0, false)]
    [InlineData("condensed-j", "j", 16, false)]
    [InlineData("condensed-italic-e", "e", 19, true)]
    [InlineData("condensed-italic-q", "Q", 4, true)]
    [InlineData("condensed-asterisk", "*", 1, false)]
    [InlineData("sup-inverted-question", "¿", 12, false)]
    [InlineData("sup-italic-inverted-question", "¿", 11, true)]
    [InlineData("sup-a-acute", "á", 0, false)]
    [InlineData("sup-a-grave", "à", 0, false)]
    [InlineData("sup-italic-i-circumflex", "î", 0, true)]
    [InlineData("inverted-question", "¿", 10, false)]
    [InlineData("inverted-question-wide", "¿", 11, false)]
    [InlineData("inverted-exclamation", "¡", 9, false)]
    [InlineData("inverted-exclamation-thin", "¡", 9, false)]
    [InlineData("capital-i-acute", "Í", 0, false)]
    [InlineData("u-acute", "ú", 1, false)]
    [InlineData("lower-i", "i", 1, false)]
    [InlineData("lower-k", "k", 0, false)]
    [InlineData("italic-capital-e", "E", 1, true)]
    [InlineData("italic-descending-g", "g", 9, true)]
    [InlineData("eight-wide", "8", 2, false)]
    [InlineData("italic-eight-wide", "8", 2, true)]
    [InlineData("round-period", ".", 27, false)]
    [InlineData("narrow-period", ".", 27, false)]
    [InlineData("italic-thin-f", "f", 1, true)]
    [InlineData("dutch-e-acute", "é", 1, false)]
    [InlineData("dutch-e-grave", "è", 1, false)]
    [InlineData("fraction-slash", "/", 0, false)]
    [InlineData("italic-r", "r", 12, true)]
    [InlineData("percent-wide", "%", 0, false)]
    [InlineData("joined-qu", "Qu", 3, false)]
    [InlineData("eighth-note", "♪", 9, false)]
    [InlineData("italic-fa", "fa", 0, true)]
    [InlineData("italic-l-period", "l.", 0, true)]
    [InlineData("italic-ry", "ry", 14, true)]
    [InlineData("italic-ry-period", "ry.", 14, true)]
    [InlineData("italic-zy", "zy", 15, true)]
    [InlineData("italic-ryt", "ryt", 6, true)]
    [InlineData("swedish-a-ring", "å", 0, false)]
    [InlineData("italic-gj", "gj", 1, true)]
    [InlineData("italic-oy-slash", "øy", 9, true)]
    [InlineData("c-caron", "Č", 0, false)]
    [InlineData("italic-h", "h", 0, true)]
    [InlineData("sharp-s", "ß", 0, false)]
    [InlineData("joined-wi", "wi", 1, false)]
    [InlineData("italic-ffi", "ffi", 0, true)]
    [InlineData("italic-i-diaeresis", "ï", 1, true)]
    [InlineData("capital-a-ring", "Å", 0, false)]
    [InlineData("joined-yf", "yf", 0, false)]
    [InlineData("gradient-w", "W", 1, false)]
    [InlineData("small-c-caron", "č", 1, false)]
    [InlineData("small-s-caron", "š", 1, false)]
    [InlineData("italic-rfo-slash", "rfø", 0, true)]
    [InlineData("italic-ffe-acute", "ffé", 0, true)]
    [InlineData("italic-fa-ring", "få", 0, true)]
    [InlineData("italic-a-diaeresis", "Ä", 0, true)]
    [InlineData("italic-note", "♪", 3, true)]
    [InlineData("italic-e-circumflex", "ê", 0, true)]
    [InlineData("italic-e-acute", "é", 0, true)]
    [InlineData("italic-e-grave", "è", 0, true)]
    [InlineData("norwegian-italic-j", "J", 4, true)]
    [InlineData("dvd-comma", ",", 16, false)]
    [InlineData("dvd-italic-r", "r", 6, true)]
    [InlineData("dvd-joined-es", "es", 6, false)]
    [InlineData("dvd-capital-j", "J", 0, false)]
    [InlineData("dvd-italic-l", "l", 0, true)]
    [InlineData("dvd-joined-et", "et", 3, false)]
    [InlineData("dvd-joined-cy", "cy", 6, false)]
    [InlineData("dvd-italic-sharp-s", "ß", 0, true)]
    [InlineData("dvd-italic-slash-h", "/h", 0, true)]
    [InlineData("dvd-italic-o-diaeresis", "ö", 0, true)]
    [InlineData("dvd-italic-st", "St", 0, true)]
    [InlineData("dvd-italic-23", "23", 0, true)]
    [InlineData("english-percent", "%", 3, false)]
    [InlineData("dvd-pound", "£", 1, false)]
    [InlineData("dvd-capital-m", "M", 0, false)]
    [InlineData("dvd-joined-ttl", "ttl", 0, false)]
    [InlineData("dvd-joined-la", "la", 0, false)]
    [InlineData("dvd-three", "3", 1, false)]
    [InlineData("italic-joined-3t", "3t", 0, true)]
    [InlineData("joined-fj", "fj", 0, false)]
    [InlineData("joined-z-period", "z.", 11, false)]
    [InlineData("joined-dash-s", "-S", 0, false)]
    [InlineData("joined-fj-narrow", "fj", 0, false)]
    [InlineData("joined-dash-j", "-J", 0, false)]
    [InlineData("dvd-joined-lt", "lt", 0, false)]
    [InlineData("spanish-exclamation", "!", 0, false)]
    [InlineData("italic-open-bracket", "[", 0, true)]
    [InlineData("italic-close-bracket", "]", 0, true)]
    [InlineData("italic-close-bracket-wide", "]", 3, true)]
    [InlineData("small-comma", ",", 16, false)]
    [InlineData("joined-t-period", "t.", 2, false)]
    [InlineData("capital-q", "Q", 2, false)]
    [InlineData("slanted-comma", ",", 34, false)]
    [InlineData("narrow-zero", "0", 2, false)]
    [InlineData("fraction-slash-upright", "/", 0, false)]
    [InlineData("upright-bold-a", "a", 9, false)]
    [InlineData("italic-round-e", "e", 15, true)]
    [InlineData("sup-polish-z-dot", "Ż", 0, false)]
    [InlineData("sup-polish-z-acute", "Ź", 0, false)]
    [InlineData("sup-polish-c-acute", "ć", 9, false)]
    [InlineData("sup-polish-a-ogonek-z-dot", "ąż", 2, false)]
    [InlineData("sup-polish-italic-l-stroke", "ł", 0, true)]
    [InlineData("sup-polish-n-acute", "ń", 0, false)]
    [InlineData("sup-italic-tall-p", "p", 7, true)]
    [InlineData("sup-joined-tw", "tw", 9, false)]
    [InlineData("sup-tall-j", "j", 2, false)]
    [InlineData("sup-polish-fi", "fi", 0, false)]
    [InlineData("sup-polish-pl-stroke", "pł", 1, false)]
    [InlineData("sup-polish-wi", "wi", 1, false)]
    [InlineData("sup-polish-rm", "rm", 6, true)]
    [InlineData("sup-polish-wl-stroke", "wł", 0, false)]
    [InlineData("sup-polish-ly-stroke", "ły", 0, false)]
    public void ShippedDatabase_LargeLatinGlyphs(string fixture, string text, int top, bool italic)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Ocr", "LargeLatin", fixture + ".png");
        using var image = SKBitmap.Decode(path);
        Assert.NotNull(image);
        Check(LoadLatin(), text, top, italic, new NikseBitmap2(image));
    }

    [Theory]
    [InlineData("percent-three-pieces", "fr", "%")]
    [InlineData("percent-three-pieces-wide", "fr", "%")]
    [InlineData("french-il", "fr", "Il")]
    [InlineData("spanish-llame", "es", "llame")]
    [InlineData("spanish-el", "es", "Él")]
    [InlineData("ikari", "it", "Ikari")]
    [InlineData("il", "it", "Il")]
    [InlineData("inneren", "de", "Inneren")]
    [InlineData("el", "es", "El")]
    [InlineData("ingen", "sv", "Ingen")]
    [InlineData("ici", "fr", "Ici")]
    [InlineData("iz", "sl", "Iz")]
    [InlineData("fbis", "nb", "FBIs")]
    [InlineData("three-percent", "en", "3%")]
    [InlineData("its-joined", "en", "It's")]
    [InlineData("dvd-right", "en", "Right.")]
    [InlineData("dvd-im", "en", "I'm")]
    [InlineData("theyll-joined", "en", "They'll")]
    [InlineData("its", "en", "Its")]
    [InlineData("item", "en", "Item")]
    [InlineData("ichigaki", "en", "Ichigaki")]
    [InlineData("imagine", "en", "Imagine")]
    [InlineData("ida", "en", "Ida")]
    [InlineData("iowa", "en", "Iowa")]
    public void ShippedDatabase_SplitWord(string fixture, string language, string expected)
    {
        using var image = SKBitmap.Decode(Path.Combine(AppContext.BaseDirectory, "Ocr", "LargeLatin", $"sup-{fixture}.png"));
        using var padded = new SKBitmap(image.Width + 4, image.Height + 4);
        using var canvas = new SKCanvas(padded);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawBitmap(image, 2, 2);
        var parent = new NikseBitmap2(padded);
        var letters = NikseBitmapImageSplitter2.SplitBitmapToLettersNew(parent, 12, false, true, 20, true);
        var db = LoadLatin();
        db.SetLanguageHint(language);
        foreach (var batch in new[] { true, false })
        {
            var text = "";
            var caseFixer = new NOcrCaseFixer();
            for (var i = 0; i < letters.Count; i++)
            {
                var item = letters[i];
                var match = db.GetMatch(parent, letters, item, item.Top, true, 25, lastDitch: batch, italicFactor: batch ? 0 : 0.2);
                Assert.NotNull(match);
                text += caseFixer.FixUppercaseLowercaseIssues(item, match);
                i += Math.Max(0, match.ExpandCount - 1);
            }

            Assert.Equal(expected, text);
        }
    }

    [Theory]
    [InlineData("sup-ten-thousand", "en", 20, "10,000")]
    [InlineData("sup-berlin-percent", "en", 12, "Dear % friend...")]
    [InlineData("sup-corbel-percent", "en", 12, "Dear % friend...")]
    [InlineData("sup-tahoma-percent", "en", 12, "Dear % friend...")]
    [InlineData("sup-times-percent", "en", 12, "Dear % friend...")]
    [InlineData("sup-berlin-pronoun", "en", 12, "I am writing in % to you.")]
    [InlineData("sup-corbel-pronoun", "en", 12, "I am writing in % to you.")]
    [InlineData("sup-polish-fox", "pl", 32, "- Prawda, panie Fox? - Święte słowa.")]
    [InlineData("sup-polish-accents", "pl", 32, "Wiesz, czemu upadamy? Żebyśmy mogli się pozbierać.")]
    [InlineData("sup-polish-rachel", "pl", 12, "Rachel, pokaż to!")]
    [InlineData("sup-english-iago", "en", 24, "the character of Iago in Shakespeare's play Othello,")]
    [InlineData("sup-english-youre", "en", 24, "that you're talking about having kids when we--")]
    [InlineData("sup-english-growls", "en", 32, "[growls]")]
    [InlineData("sup-english-clover", "en", 32, "[Ava] Clover, what you got for me?")]
    [InlineData("sup-english-gloss", "en", 32, "gloss over or completely ignore.")]
    [InlineData("sup-english-ids", "en", 32, "but I made copies of their IDs, just in case.")]
    [InlineData("sup-italic-bergman", "en", 32, "BERGMAN: ... the terseness of Kraft and the grim lines of Jim McDivitt.")]
    [InlineData("sup-italic-chattering", "en", 32, "(INDISTINCT CHATTERING)")]
    [InlineData("sup-danish-ikke", "da", 26, "Ikke for meget.")]
    [InlineData("sup-english-apostrophe", "en", 26, "so I don't really have any business asking you for this...")]
    [InlineData("sup-pound-five", "en", 35, "£5 a quarter.")]
    [InlineData("sup-riff-bracket", "en", 35, "[Riff] Hey, Barb?")]
    [InlineData("sup-laughter-bracket", "en", 35, "[laughter]")]
    [InlineData("sup-how-apostrophe", "en", 35, "How'd you know that?")]
    [InlineData("sup-italic-hyphen-c", "en", 35, "n'est-ce pas?")]
    [InlineData("sup-quote-who", "en", 35, "\"who liveth upon the damned,")]
    [InlineData("sup-italian-piu", "it", 35, "Abbi più fiducia in te.")]
    [InlineData("sup-italian-ferita", "it", 35, "Sta' tranquilla. È ferita meno gravemente di te.")]
    [InlineData("sup-italian-unica", "it", 35, "È l'unica foto che ha.")]
    [InlineData("sup-italic-edificio", "it", 35, "dovreste liberare l'edificio della sua recente \"infestazione\",")]
    [InlineData("sup-italian-certo", "it", 36, "- Sì, certo. <- È una cosa...")]
    [InlineData("sup-italian-che", "it", 36, "- Che maraviglia! - È fichissimo!")]
    [InlineData("sup-polish-juz", "pl", 44, "Teraz to już nieważne. Dzieciak jest sztywny.")]
    [InlineData("sup-german-ich", "de", 33, "Ich hab alles getan.")]
    [InlineData("sup-french-socrate", "fr", 30, "Il pensa à Socrate qui, mis à part son génie philosophique,..")]
    [InlineData("sup-italic-hurts", "en", 35, "♪ And it hurts the most ♪")]
    [InlineData("sup-french-sursaute", "fr", 30, "Il sursaute.")]
    [InlineData("sup-czech-caron", "cs", 22, "Otoč ho k sobě čelem. Poznej se s nepřítelem.")]
    [InlineData("sup-danish-maaske", "da", 21, "- En biltyv, der mister herredømmet? - Måske. Se det her.")]
    [InlineData("sup-danish-age", "da", 21, "Bibliotekar, 34 år, ugift. Bor hos sin mor.")]
    [InlineData("sup-danish-number", "da", 21, "Han blev bundet, tævet og kvalt. Desuden havde han 133 gamle sår.")]
    [InlineData("sup-danish-loebe", "da", 21, "- Hvorfor fanden lod du ham løbe? - Han stak bare af.")]
    [InlineData("sup-polish-duszac", "pl", 17, "DUSZĄC SIĘ: Panie Mietku...")]
    [InlineData("sup-polish-small-period", "pl", 17, "- No. - Rankiem.")]
    [InlineData("sup-polish-zginal", "pl", 17, "Pani wiedziała, jak zginął. AREK: Słuchaj.")]
    [InlineData("sup-polish-sasiad", "pl", 17, "Sąsiad poprosił o pozwolenie na broń.")]
    [InlineData("sup-hi-period", "en", 33, "Hi.")]
    [InlineData("sup-capital-quickly", "en", 16, "Climb! Quickly!")]
    [InlineData("sup-percent-success", "en", 16, "Yes! There is a 99% chance of success!")]
    [InlineData("sup-percent-decimal", "en", 16, "That's 99.9%!")]
    [InlineData("sup-percent-efficiency", "en", 16, "Sir. Efficiency is 0.6% lower than expected..")]
    [InlineData("sup-percent-output", "en", 16, "Engine output 80%.")]
    [InlineData("sup-percent-chance", "en", 16, "and a 50% chance that it's a trap.")]
    [InlineData("sup-percent-complete", "en", 16, "Voltes V is 90% complete.")]
    [InlineData("sup-condensed-because", "en", 14, "Because you have to!")]
    [InlineData("sup-joined-hyphen-y", "en", 14, "Y-Yes, sir!")]
    [InlineData("sup-gamilas-base", "en", 35, "Gamilas Pluto Forward Base")]
    [InlineData("sup-glad", "en", 35, "Glad to hear it.")]
    [InlineData("sup-joined-y-apostrophe", "en", 35, "Seems they've been trying to take over the dig")]
    [InlineData("sup-height-fractions", "en", 35, "Height, 7 1/2 inches. Depth, 5 1/4 inches.")]
    [InlineData("sup-polish-detached-hook", "pl", 12, "Zaraz rozwalę ci łeb!")]
    [InlineData("sup-polish-capital-hooks", "pl", 20, "WYSTĘPUJĄ")]
    [InlineData("sup-polish-single-hook", "pl", 12, "WYSTĄPILI")]
    [InlineData("sup-polish-muzyka", "pl", 20, "MUZYKA")]
    [InlineData("sup-polish-sultanami", "pl", 20, "Jesteśmy robotnikami, nie sułtanami.")]
    [InlineData("sup-polish-pamietasz", "pl", 20, "- Pamiętasz? - Przyjaciół byś zbadała.")]
    [InlineData("sup-polish-three-hooks", "pl", 12, "Ale tę śliczną buźkę zachowam w pamięci.")]
    [InlineData("sup-polish-azjaci", "pl", 20, "BAJECZNIE BOGACI AZJACI")]
    [InlineData("sup-polish-zyje", "pl", 44, "Żyję po obu stronach płotu i moja trawa zawsze jest zielona.")]
    [InlineData("sup-polish-szczesc", "pl", 17, "Szczęść Boże. Ja wiedziałam, że ksiądz żyje!")]
    [InlineData("sup-polish-gdzie", "pl", 17, "Gdzie ona mieszka? Na Bocznej, dzielnica Zarzekowice.")]
    [InlineData("sup-czech-dot-i", "cs", 20, "Bud' střelcem, bud' i dámou. Jen útoč dál.")]
    [InlineData("sup-danish-antemortal", "da", 21, "- Antemortal? Blev han bundet i live? - Det undersøger jeg i morgen.")]
    [InlineData("sup-danish-aner", "da", 21, "- Aner det ikke. - Et sikkert hus?")]
    [InlineData("sup-bracket-gasps", "en", 36, "[gasps]")]
    [InlineData("sup-bracket-yelps", "en", 36, "[yelps]")]
    [InlineData("sup-joined-everywhere", "en", 36, "You've been just about everywhere.")]
    [InlineData("sup-joined-water", "en", 36, "Ugh. Water everywhere!")]
    [InlineData("sup-bracket-peeps", "en", 36, "[peeps]")]
    [InlineData("sup-bracket-yelping", "en", 36, "[yelping]")]
    [InlineData("sup-warrant-will", "en", 34, "and a warrant will be issued for your immediate apprehension.")]
    [InlineData("sup-really", "en", 34, "Really?")]
    [InlineData("sup-should", "en", 34, "But she should know about it too.")]
    [InlineData("sup-cloud", "en", 34, "Not to me. I'm the type of cloud that goes for...")]
    [InlineData("sup-family", "en", 34, "Tonight is about family, love and music.")]
    [InlineData("sup-trolls", "en", 34, "King Trollex of the Techno Trolls, right?")]
    [InlineData("sup-if-we-lose", "en", 34, "If we lose our string, we lose our music.")]
    [InlineData("sup-all-right", "en", 34, "All right, Queen Poppy, I've prepared an agenda for the day.")]
    [InlineData("sup-should-i", "en", 34, "What should I name him?")]
    [InlineData("sup-joined-awful", "en", 34, "That was awful. So smooth and easy and awful.")]
    [InlineData("sup-bracket-gulping", "en", 34, "[gulping]")]
    [InlineData("sup-polish-wytwarzanie", "pl", 23, "Proszę wrócić do firmy i zacząć wytwarzanie odtrutki.")]
    [InlineData("sup-inmate-number", "en", 34, "Inmate 2537.")]
    [InlineData("sup-alright", "en", 34, "It's alright, ma'am, welcome aboard.")]
    [InlineData("sup-all-day", "en", 34, "I don't have all day, buddy. It's 68 bucks.")]
    [InlineData("sup-focus-enemy", "en", 16, "We're in live combat now! Focus on the enemy!")]
    [InlineData("sup-ippei", "en", 16, "Ippei Mine")]
    [InlineData("sup-megumi-ippei", "en", 16, "Megumi, Ippei! Let's go!")]
    [InlineData("sup-ippei-come-back", "en", 16, "Ippei! Come back!")]
    [InlineData("sup-ippei-hyphen", "en", 16, "I-Ippei!")]
    [InlineData("sup-inertial-control", "en", 35, "Inertial control isn’t on in here, right?")]
    [InlineData("sup-lucky", "en", 16, "You got lucky this time...")]
    [InlineData("sup-french-violin", "fr", 32, "Violon envoûtant")]
    [InlineData("sup-french-ils", "fr", 32, "Ils arrivèrent la nuit suivante.")]
    [InlineData("sup-danish-minute", "da", 32, "Bliv liggende! 1 minut.")]
    [InlineData("sup-turnover", "en", 36, "Turnover $1.1 billion.")]
    [InlineData("sup-spanish-castilla", "es", 27, "¿Una mujer reina de Castilla?")]
    [InlineData("sup-spanish-majestad", "es", 27, "¿Qué ha sido? Niña, majestad.")]
    [InlineData("sup-spanish-guerra", "es", 27, "Maldita guerra, que no se acaba. Os necesito aquí, conmigo.")]
    [InlineData("sup-spanish-exclamation", "es", 27, "¡Majestad!")]
    [InlineData("sup-spanish-accedi", "es", 27, "¡Pero no accedí a que me faltara al respeto")]
    [InlineData("sup-spanish-iglesia", "es", 27, "Pero no serán las debilidades de este siervo de la Iglesia")]
    [InlineData("sup-spanish-rey", "es", 27, "¿Ahora la reina oculta secretos de Estado al rey?")]
    [InlineData("sup-spanish-alli", "es", 27, "Allí van los mejores hombres para luchar por la mejor causa.")]
    [InlineData("sup-spanish-ironico", "es", 27, "(Irónico): Ahora sí soy digno de ser informado.")]
    [InlineData("sup-heavy-justified", "en", 40, "I was justified when I was five")]
    [InlineData("sup-heavy-hour", "en", 40, "Zero hour, 9:00 a.m.")]
    [InlineData("sup-heavy-back", "en", 40, "I'm a bitch, I'm a bitch Oh, the bitch is back!")]
    [InlineData("sup-heavy-pre-flight", "en", 40, "She packed my bags Last night pre-flight")]
    [InlineData("sup-northern-galaxy", "en", 27, "...even my Northern Galaxy will be destroyed!")]
    [InlineData("sup-legendary-saiyan", "en", 27, "Now that Broli has gotten out of my control, and become the Legendary Saiyan,")]
    [InlineData("sup-handwritten-beach", "en", 32, "At the Beach With Friends")]
    [InlineData("sup-handwritten-yen", "en", 32, "200 Yen")]
    [InlineData("sup-handwritten-fireworks", "en", 32, "Fireworks Ta-dah! Let's set off fireworks when it's a little darker.")]
    [InlineData("sup-italian-alza", "it", 32, "- Ho fatto qualcosa di sbagliato ? - Chiudi quella cazzo di bocca ! Alza le mani !")]
    [InlineData("sup-of-tong", "en", 32, "To avenge the death of Master, to avenge the name of Tong Saan,")]
    [InlineData("sup-large-opening-quotes", "en", 65, "\"eXistenZ.\"")]
    [InlineData("sup-large-apostrophes", "en", 65, "It's new, it's from Antenna Research and it's here,")]
    [InlineData("sup-large-dots", "en", 65, "So...")]
    [InlineData("sup-large-exclamation", "en", 65, "Ahh!")]
    [InlineData("sup-contact-antenna", "en", 65, "I will contact Antenna right away and have them come to collect you.")]
    [InlineData("sup-large-trailing-dots", "en", 65, "- Here we go. - You...")]
    [InlineData("sup-large-slash", "en", 65, "I-/ didn't mean to say that.")]
    [InlineData("sup-large-closing-quotes", "en", 65, "Yeah. Their corporate slogan should be \"Enemies of Reality.\"")]
    [InlineData("sup-large-ill", "en", 65, "I'll have some. If you make sure there's some mutated amphibian...")]
    [InlineData("sup-dutch-raised-quote", "nl", 65, "Ze zou ze 't liefst aan niemand tonen.")]
    [InlineData("sup-dutch-contraction", "nl", 65, "en je verknalde m'n cocon.")]
    [InlineData("sup-dutch-antenna", "nl", 65, "Ik laat Antenna meteen enkele mensen sturen.")]
    [InlineData("sup-dutch-final-dot", "nl", 65, "Wilt u deze ? - Ja.")]
    [InlineData("sup-dutch-trailing-dots", "nl", 65, "Gewoon...")]
    [InlineData("sup-dutch-infected", "nl", 65, "Ben ik geïnfecteerd ? Wacht even.")]
    [InlineData("sup-dutch-intussen", "nl", 65, "Intussen kunnen we niet spelen.")]
    [InlineData("sup-dutch-influence", "nl", 65, "Zijn beïnvloeding beviel me niet.")]
    [InlineData("sup-italian-vai", "it", 30, "Vai!")]
    [InlineData("sup-italian-bello", "it", 30, "È fantastico. Che bello. Uscire è bello. Con chi?")]
    [InlineData("sup-italian-online", "it", 30, "È un appuntamento online.")]
    [InlineData("sup-italian-compatibility", "it", 30, "A quanto pare siamo compatibili all'82%, dovrebbe andare bene.")]
    [InlineData("sup-italian-polizia", "it", 30, "(POLIZIA A SIRENE SPIEGATE)")]
    public void ShippedDatabase_RecognizesSubtitleLines(string fixture, string language, int minHeight, string expected)
    {
        foreach (var batch in new[] { false, true })
        {
            Assert.Equal(expected, RecognizeSubtitle(fixture, language, minHeight, batch));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShippedDatabase_PreservesStrokedLBelowAnAccentedCapital(bool batch)
    {
        var text = RecognizeSubtitle("sup-polish-stroke", "pl", 12, batch);
        // The case fixer learns capital heights from preceding subtitles.
        Assert.EndsWith("Żebrał jak pies.", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ShippedDatabase_FrenchElisionDoesNotBecomeAnEnglishContraction()
    {
        var text = RecognizeSubtitle("sup-french-elision", "fr", 24, true);
        Assert.Contains("qu'Il a", text);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ShippedDatabase_SeparatesPolishDescendersAndAccentsWithoutABlankRow(bool batch, bool trimPadding)
    {
        var text = RecognizeSubtitle("sup-polish-touching", "pl", 44, batch, trimPadding);
        // The case fixer learns reference heights from earlier cues in the track.
        Assert.Equal("Znów mamy kogoś na komendzie. Śmieszny, mały Żyd, dużo mówi.", text, ignoreCase: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShippedDatabase_AdaptsToLargerPolishLettersAfterCredits(bool batch)
    {
        var caseFixer = new NOcrCaseFixer();
        string Read(string fixture) => RecognizeSubtitle(fixture, "pl", 40, batch, caseFixer: caseFixer);

        Assert.Equal("PRO MOTION I BEST FILM przedstawiają", Read("sup-slevin-credits"));
        Assert.Equal("W rolach głównych", Read("sup-slevin-cast"));
        Assert.Equal("ZABÓJCZY NUMER", Read("sup-slevin-title"));
        Assert.Equal("Źle mnie zrozumiałeś.", Read("sup-slevin-acute"));
    }

    [Theory]
    [InlineData("sup-danish-maaske", "sup-danish-undskyld", "da", 21, "Undskyld.")]
    [InlineData("sup-all-day", "sup-price", "en", 34, "$145.00")]
    [InlineData("sup-percent-efficiency", "sup-remote-control", "en", 16, "I'll dispatch Fighter Two by remote control.")]
    [InlineData("sup-polish-sasiad", "sup-polish-drzacym", "pl", 17, "DRŻĄCYM GŁOSEM: Ksiądz Mateusz? Mateusz.")]
    [InlineData("sup-spanish-guerra", "sup-spanish-alli", "es", 27, "Allí van los mejores hombres para luchar por la mejor causa.")]
    [InlineData("sup-spanish-guerra", "sup-spanish-ironico", "es", 27, "(Irónico): Ahora sí soy digno de ser informado.")]
    public void ShippedDatabase_RecognizesSubtitleWithEarlierLetterHeights(string reference, string fixture, string language, int minHeight, string expected)
    {
        foreach (var batch in new[] { false, true })
        {
            var caseFixer = new NOcrCaseFixer();
            RecognizeSubtitle(reference, language, minHeight, batch, caseFixer: caseFixer);
            Assert.Equal(expected, RecognizeSubtitle(fixture, language, minHeight, batch, caseFixer: caseFixer));
        }
    }

    [Theory]
    [InlineData("sup-italic-yourself", "en", 32, "<i>You're</i> the one who should brace <i>yourself!</i>")]
    [InlineData("sup-italic-luckily", "en", 36, "<i>Luckily, I met the Browns,</i>")]
    [InlineData("sup-narrator-bracket", "en", 42, "[narrator] <i>Way up in the Arctic,</i>")]
    [InlineData("sup-italic-hi-period", "en", 33, "<i>Hi. This Ok-Ja.</i>")]
    [InlineData("sup-italic-ive", "en", 16, "<i>But I've already destroyed that base.</i>")]
    [InlineData("sup-italic-apostrophe", "en", 36, "<i>You’re on his island and you only have one man for security?</i>")]
    [InlineData("sup-italic-salazar", "en", 36, "<i>-Where are you? -I’m on Salazar’s island.</i>")]
    [InlineData("sup-adjusted", "en", 36, "- Sjøhus, two degrees cooler. - Sjøhus: <i>Temperature adjusted</i>.")]
    [InlineData("sup-danish-sikkerhed", "da", 21, "<i>Han sagde: \"Ingen sikkerhed.\"</i>")]
    [InlineData("sup-danish-mishandling", "da", 21, "<i>Nogen har udsat ham for langvarig mishandling.</i>")]
    [InlineData("sup-italic-cast", "en", 16, "<i>We'll cast ourselves into the maelstrom of war</i>")]
    [InlineData("sup-italic-solace", "en", 16, "<i>will find solace at their side again</i>")]
    [InlineData("sup-italic-attack", "en", 16, "<i>They'll attack us, I'm sure of it...</i>")]
    [InlineData("sup-italic-au-revoir", "en", 35, "Thank you, Miss Lemon. <i>Au revoir.</i>")]
    [InlineData("sup-italic-voila", "en", 35, "<i>Voilà.</i>")]
    [InlineData("sup-danish-braende", "da", 21, "<i>Vi ville bare brænde gummi...</i>")]
    [InlineData("sup-italic-sons", "en", 16, "<i>Dr. Mitsuyo... I will protect your sons!</i>")]
    [InlineData("sup-italic-dad", "en", 16, "<i>D-Dad!</i>")]
    [InlineData("sup-italic-secret-base", "en", 16, "<i>I moved him to my second secret base a long time ago!</i>")]
    [InlineData("sup-italic-follow", "en", 36, "<i>…and it's bucketing down. Follow these simple rules</i>")]
    [InlineData("sup-italic-school", "en", 36, "<i>Once Jade left for school,</i>")]
    [InlineData("sup-bracket-peppy", "en", 34, "[King Peppy] <i>Until one day, someone made a sound.</i>")]
    [InlineData("sup-italic-anywhere", "en", 35, "<i>at a better price with better service anywhere in Hill Valley.</i>")]
    [InlineData("sup-italic-everywhere", "en", 35, "<i>are happening everywhere.</i>")]
    [InlineData("sup-italic-hold", "en", 16, "<i>That day when I hold my father in my arms...</i>")]
    [InlineData("sup-italic-contraction-gap", "en", 16, "<i>We'll cast ourselves into the maelstrom of war</i>")]
    [InlineData("sup-italic-must", "en", 16, "No, they <i>must</i> work together!")]
    [InlineData("sup-italic-dangerous", "en", 16, "<i>No... I can't use something that I know is so dangerous...</i>")]
    [InlineData("sup-italic-chance", "en", 16, "<i>I'll bet everything I have on that chance!</i>")]
    [InlineData("sup-italic-then", "en", 16, "<i>Then I'll kill that wretched Heine,</i>")]
    [InlineData("sup-italic-trolls", "en", 34, "<i>♪ Yeah, Trolls just wanna have fun ♪</i>")]
    [InlineData("sup-italic-perfect", "en", 34, "<i>could live in perfect harmony.</i>")]
    [InlineData("sup-italic-daisuke", "en", 35, "<i>Listen, Daisuke.</i>")]
    [InlineData("sup-italic-yamato", "en", 35, "This is the <i>Yamato</i>!")]
    [InlineData("sup-italic-simply", "en", 36, "<i>And you can no longer simply turn up at the station and get a home.</i>")]
    [InlineData("sup-italic-colonnello", "it", 32, "<i>Sì, eccellente lavoro, colonnello Katsuragi.</i>")]
    [InlineData("sup-italic-pistol", "da", 32, "<i>Hvis hun ikke havde haft en far med en pistol,</i>")]
    [InlineData("sup-italic-offices", "en", 34, "<i>For Tom Hansen to find it now in a city of 400,000 offices...</i>")]
    [InlineData("sup-galaxy-attack", "en", 27, "<i>The Southern Galaxy has fallen under Super Saiyan attack.</i>")]
    [InlineData("sup-italic-infants", "en", 27, "<i>The two infants, born on the same day and laid down in adjoining beds...</i>")]
    [InlineData("sup-handwritten-ramen", "en", 32, "<i>Salt Ramen</i>")]
    [InlineData("sup-music-ill", "en", 34, "<i>♪ Just like my Aunt Queen Poppy Someday I'll sit on the throne ♪</i>")]
    [InlineData("sup-rock-n-roll", "en", 35, "<i>Mr. Rock 'n' Roll...</i>")]
    [InlineData("sup-italic-crawl", "en", 35, "<i>Gave him a thrill to help a youngster crawl off the shit heap.</i>")]
    [InlineData("sup-italic-prowl", "en", 34, "<i>-Catwoman is on the prowl again.</i> -We're on our way.")]
    [InlineData("sup-german-toll", "de", 34, "<i>Es würde toll werden. Ich bräuchte nur Zeit.</i>")]
    [InlineData("sup-upright-capital-z", "en", 65, "capital C, capital Z, transCendenZ.")]
    [InlineData("sup-italic-last-stroke", "en", 30, "<i>My name is Kara Zor-El.</i>")]
    [InlineData("sup-speaker-colon", "en", 30, "MAN: <i>Good morning</i>, <i>National City. Our top story,</i>")]
    [InlineData("sup-italic-comma-group", "en", 30, "VARTOX: <i>I'm communicating at 50,000 hertz.</i>")]
    [InlineData("sup-italian-italic-article", "it", 30, "<i>Il mio nome è Kara Zor-El.</i>")]
    [InlineData("sup-italian-italic-grave", "it", 30, "<i>Ho dormito lì per 24 anni finché in qualche modo sono arrivata qui.</i>")]
    [InlineData("sup-italian-italic-question", "it", 30, "<i>Chi è?</i>")]
    [InlineData("sup-italic-period-group", "it", 30, "VARTOX: <i>Sto comunicando a 50.000 Hertz.</i>")]
    public void ShippedDatabase_PreservesItalicPunctuation(string fixture, string language, int minHeight, string expected)
    {
        foreach (var batch in new[] { false, true })
        {
            Assert.Equal(expected, RecognizeFormattedSubtitle(fixture, language, minHeight, batch));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShippedDatabase_RecognizesFinalStrokeAfterLearningLetterHeights(bool batch)
    {
        var caseFixer = new NOcrCaseFixer();
        RecognizeSubtitle("sup-of-tong", "en", 32, batch, caseFixer: caseFixer);
        var text = RecognizeSubtitle("sup-painful", "en", 32, batch, caseFixer: caseFixer);
        Assert.Equal("Why are you suddenly feeling painful?", text);
    }

    [Theory]
    [InlineData("sup-italic-betting", "<i>We're betting it all on Voltes V!</i>")]
    [InlineData("sup-italic-risky", "<i>It's risky, but we'll need to evacuate with Voltes' help.</i>")]
    public void ShippedDatabase_RecognizesItalicBarsAfterLearningLetterHeights(string fixture, string expected)
    {
        foreach (var batch in new[] { false, true })
        {
            var caseFixer = new NOcrCaseFixer();
            RecognizeFormattedSubtitle("sup-italic-attack", "en", 16, batch, caseFixer: caseFixer);
            var text = RecognizeFormattedSubtitle(fixture, "en", 16, batch, caseFixer: caseFixer);
            Assert.Equal(expected, text);
        }
    }

    private static string RecognizeSubtitle(string fixture, string language, int minHeight, bool batch, bool trimPadding = false, NOcrCaseFixer? caseFixer = null)
        => RecognizeFormattedSubtitle(fixture, language, minHeight, batch, trimPadding, caseFixer).Replace("<i>", "").Replace("</i>", "");

    private static string RecognizeFormattedSubtitle(string fixture, string language, int minHeight, bool batch, bool trimPadding = false, NOcrCaseFixer? caseFixer = null)
    {
        using var image = SKBitmap.Decode(Path.Combine(AppContext.BaseDirectory, "Ocr", "LargeLatin", fixture + ".png"));
        var parent = new NikseBitmap2(image);
        if (trimPadding)
        {
            parent = parent.CopyRectangle(new NikseRectangle(0, 0, parent.Width, parent.GetNonTransparentHeight()));
        }

        var letters = NikseBitmapImageSplitter2.SplitBitmapToLettersNew(parent, NOcrSpaceDetector.SplitPixelsAreSpace, false, true, minHeight, true);
        letters = new NOcrSpaceDetector().RemoveFalseSpaces(letters, out var pixelsAreSpace);
        var db = LoadLatin();
        db.SetLanguageHint(language);
        caseFixer ??= new NOcrCaseFixer();
        var matches = new List<NOcrChar>();
        for (var i = 0; i < letters.Count; i++)
        {
            var item = letters[i];
            if (item.NikseBitmap == null)
            {
                matches.Add(new NOcrChar { Text = item.SpecialCharacter!, ImageSplitterItem = item });
                continue;
            }

            var match = db.GetMatch(parent, letters, item, item.Top, true, 25, lastDitch: batch, italicFactor: batch ? 0 : 0.2);
            Assert.NotNull(match);
            matches.Add(new NOcrChar
            {
                Text = caseFixer.FixUppercaseLowercaseIssues(item, match),
                Italic = match.Italic,
                ExpandCount = match.ExpandCount,
                ImageSplitterItem = item,
            });
            i += Math.Max(0, match.ExpandCount - 1);
        }

        var spaced = NOcrSpaceDetector.FixSpacingAfterRecognition(matches, pixelsAreSpace, letters);
        NOcrCaseFixer.FixUppercaseWords(spaced);
        return ItalicTextMerger.MergeWithItalicTags(spaced).ReplaceLineEndings(" ");
    }

    [Fact]
    public void FrenchPronoun_DoesNotChangeTheLastStrokeOfRomanThree()
    {
        using var image = SKBitmap.Decode(Path.Combine(AppContext.BaseDirectory, "Ocr", "LargeLatin", "sup-spanish-llame.png"));
        var pieces = NikseBitmapImageSplitter2.SplitBitmapToLettersNew(new NikseBitmap2(image), 12, false, true, 20, true);
        var bar = pieces[0].NikseBitmap!;
        var parent = new NikseBitmap2(3 * (bar.Width + 1), bar.Height);
        var strokes = new List<ImageSplitterItem2>();
        for (var i = 0; i < 3; i++)
        {
            var left = i * (bar.Width + 1);
            strokes.Add(new ImageSplitterItem2(left, 0, bar));
            for (var y = 0; y < bar.Height; y++)
            {
                for (var x = 0; x < bar.Width; x++)
                {
                    parent.SetPixel(left + x, y, bar.GetPixel(x, y));
                }
            }
        }

        var db = LoadLatin();
        db.SetLanguageHint("fr");
        Assert.All(strokes, stroke => Assert.Equal("I", db.GetMatch(parent, strokes, stroke, 0, true, 25)?.Text));
        Assert.Equal("l", db.GetMatch(parent, strokes[1..], strokes[2], 0, true, 25)?.Text);
    }

    [Fact]
    public void FrenchElision_LeavesTheCloserPairForTheOpeningQuote()
    {
        using var image = SKBitmap.Decode(Path.Combine(AppContext.BaseDirectory, "Ocr", "LargeLatin", "sup-raised-apostrophe.png"));
        var parent = new NikseBitmap2(36, 18);
        var marks = new List<ImageSplitterItem2>();
        foreach (var x in new[] { 1, 13, 23 })
        {
            var bitmap = new NikseBitmap2(image);
            marks.Add(new ImageSplitterItem2(x, 1, bitmap) { Top = 1 });
            for (var y = 0; y < image.Height; y++)
            {
                for (var column = 0; column < image.Width; column++)
                {
                    parent.SetPixel(x + column, y + 1, bitmap.GetPixel(column, y));
                }
            }
        }

        var db = LoadLatin();
        db.SetLanguageHint("fr");
        Assert.Equal("'", db.GetMatch(parent, marks, marks[0], 1, true, 25)?.Text);
        var quote = db.GetMatch(parent, marks, marks[1], 1, true, 25);
        Assert.Equal("\"", quote?.Text);
        Assert.Equal(2, quote!.ExpandCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void CondensedFrench_BarsAndRaisedApostrophe(int offset)
    {
        ImageSplitterItem2 Piece(string name, int left, int top)
        {
            using var image = SKBitmap.Decode(Path.Combine(AppContext.BaseDirectory, "Ocr", "LargeLatin", $"condensed-{name}.png"));
            return new ImageSplitterItem2(left, top + offset, new NikseBitmap2(image))
            {
                Top = top + offset,
                Baseline = 47 + offset,
            };
        }

        var db = LoadLatin();
        db.SetLanguageHint("fr");
        var upper = Piece("capital-i", 0, 3);
        var lower = Piece("lower-l", 14, 0);
        var parent = new NikseBitmap2(80, 60);
        List<ImageSplitterItem2> line = [upper, lower, new(" "), Piece("lower-l", 39, 0), Piece("apostrophe", 49, 4), Piece("a", 54, 17)];
        string? Read(int i) => db.GetMatch(parent, line, line[i], line[i].Top, true, 25)?.Text;
        Assert.Equal("I", Read(0));
        Assert.Equal("l", Read(1));
        Assert.Equal("l", Read(3));
        Assert.Equal("'", Read(4));
    }

    [Fact]
    public void DvdItalicCommaKeepsItsSlantAtTheBaseline()
    {
        var bitmap = FromMask("""
            ..###
            .###.
            .###.
            ..##.
            .##..
            ##...
            """);
        var comma = new ImageSplitterItem2(0, 16, bitmap) { Top = 16, Baseline = 19 };
        List<ImageSplitterItem2> letters = [Letter("a", 9), Letter("b", 0), Letter("e", 9), comma];
        var db = LoadLatin();
        foreach (var batch in new[] { false, true })
        {
            var match = db.GetMatch(bitmap, letters, comma, comma.Top, true, 25, lastDitch: batch, italicFactor: batch ? 0 : 0.2);
            Assert.Equal(",", match?.Text);
            Assert.True(match!.Italic);
        }
    }

    [Fact]
    public void RaisedItalicApostrophe_UsesLineBaseline()
    {
        using var image = SKBitmap.Decode(Path.Combine(AppContext.BaseDirectory, "Ocr", "LargeLatin", "sup-raised-apostrophe.png"));
        var mark = new ImageSplitterItem2(0, 0, new NikseBitmap2(image)) { Baseline = 43 };
        List<ImageSplitterItem2> letters = [mark, Letter("a", 9), Letter("b", 0), Letter("e", 9)];
        Assert.Equal("'", LoadLatin().GetMatch(mark.NikseBitmap!, letters, mark, 0, true, 25)?.Text);
    }

    [Fact]
    public void ItalicDoubleQuoteConsumesTwoStrokesButLeavesSingleApostropheAlone()
    {
        var db = LoadLatin();
        var left = new ImageSplitterItem2(1, 0, FromMask("""
            ..#######
            ..#######
            ..#######
            ..######.
            ..######.
            ..######.
            .#######.
            .#######.
            .######..
            .######..
            .######..
            .######..
            .######..
            ######...
            """));
        var right = new ImageSplitterItem2(12, 0, FromMask("""
            ..######
            ..######
            .#######
            .#######
            .#######
            .######.
            .######.
            .######.
            #######.
            #######.
            ######..
            ######..
            ######..
            ######..
            """));
        var parent = new NikseBitmap2(21, 14);
        foreach (var piece in new[] { left, right })
        {
            var bitmap = piece.NikseBitmap!;
            for (var y = 0; y < bitmap.Height; y++)
            {
                for (var x = 0; x < bitmap.Width; x++)
                {
                    parent.SetPixel(piece.X + x, y, bitmap.GetPixel(x, y));
                }
            }
        }

        foreach (var batch in new[] { false, true })
        {
            var match = db.GetMatch(parent, [left, right], left, 0, true, 25, lastDitch: batch, italicFactor: batch ? 0 : 0.2);
            Assert.Equal("\"", match?.Text);
            Assert.Equal(2, match!.ExpandCount);
            Assert.True(match.Italic);
            Assert.Equal("'", db.GetMatch(parent, [left], left, 0, true, 25, lastDitch: batch, italicFactor: batch ? 0 : 0.2)?.Text);
        }
    }

    [Theory]
    [InlineData("percent-upper", "percent-lower", 1, "%", false)]
    [InlineData("italic-apostrophe", "italic-t", 2, "'t", true)]
    public void ShippedDatabase_ConsumesBothOverlappingPieces(string first, string second, int secondTop, string text, bool italic)
    {
        var db = LoadLatin();
        var parent = new NikseBitmap2(46, 46);
        ImageSplitterItem2 Piece(string name, int left, int top)
        {
            using var image = SKBitmap.Decode(Path.Combine(AppContext.BaseDirectory, "Ocr", "LargeLatin", name + ".png"));
            for (var y = 0; y < image.Height; y++)
            {
                for (var x = 0; x < image.Width; x++)
                {
                    if (image.GetPixel(x, y).Alpha > 150)
                    {
                        parent.SetPixel(left + x, y + top, SKColors.White);
                    }
                }
            }

            return new ImageSplitterItem2(left, top, new NikseBitmap2(image)) { Top = top };
        }

        var left = Piece(first, 1, 1);
        var right = Piece(second, 9, secondTop);
        foreach (var batch in new[] { true, false })
        {
            var match = db.GetMatch(parent, [left, right], left, 1, true, 25, lastDitch: batch, italicFactor: batch ? 0 : 0.2);
            Assert.Equal(text, match?.Text);
            Assert.Equal(italic, match!.Italic);
            Assert.Equal(2, match.ExpandCount);
        }
    }

    [Fact]
    public void DutchSubtitle_IdenticalBarsInPronounNumeralsAndWords()
    {
        var db = LoadLatin();
        ImageSplitterItem2 Bar()
        {
            using var image = new SKBitmap(6, 43);
            image.Erase(SKColors.White);
            return new ImageSplitterItem2(0, 0, new NikseBitmap2(image));
        }

        var bar = Bar();
        var second = Bar();
        var v = Letter("roman-v", 0);
        var k = Letter("dutch-k", 0);
        string? Read(List<ImageSplitterItem2> word) =>
            db.GetMatch(bar.NikseBitmap!, word, bar, 0, true, 25)?.Text;

        Assert.Equal("l", Read([bar, k]));
        db.SetLanguageHint("nl-NL");
        Assert.Equal("I", Read([bar, k]));
        Assert.Equal("I", Read([v, bar]));
        Assert.Equal("I", Read([v, bar, second]));
        Assert.Equal("I", Read([v, second, bar]));
        Assert.Equal("I", Read([bar, v]));
        Assert.Equal("I", Read([v, second, Bar(), bar]));
        Assert.Equal("l", Read([v, second, Bar(), Bar(), bar]));
        Assert.Equal("l", Read([second, v, bar]));
        Assert.Equal("l", Read([v, bar, Letter("a", 9), k]));
        Assert.Equal("l", Read([Letter("e", 9), bar, k]));
        db.SetLanguageHint("en");
        Assert.Equal("l", Read([bar, k]));
    }

    [Theory]
    [InlineData("s", "l", 0)]
    [InlineData("r", "e", 9)]
    public void EnglishHintResolvesInitialBarWithoutChangingOtherLanguages(string first, string second, int top)
    {
        var db = LoadLatin();
        var bar = Letter("bar", 0);
        List<ImageSplitterItem2> letters = [bar, Letter(first, 9), Letter(second, top), Letter("a", 9)];
        string? Read() => db.GetMatch(bar.NikseBitmap!, letters, bar, 0, true, 25, lastDitch: true)?.Text;

        db.SetLanguageHint("en-US");
        Assert.Equal("I", Read());
        db.SetLanguageHint("fr");
        Assert.Equal("l", Read());
    }

    private static ImageSplitterItem2 Letter(string name, int top)
    {
        using var image = SKBitmap.Decode(Path.Combine(AppContext.BaseDirectory, "Ocr", "LargeLatin", $"word-{name}.png"));
        return new ImageSplitterItem2(0, top, new NikseBitmap2(image)) { Top = top };
    }

    [Fact]
    public void SpanishHint_ResolvesInitialBarInContextEvenAfterCacheHit()
    {
        var db = LoadLatin();
        var bar = Letter("bar", 0);
        List<ImageSplitterItem2> name = [bar, Letter("s", 9), Letter("a", 9), Letter("b", 0), Letter("e", 9), Letter("l", 0)];
        string? Read(List<ImageSplitterItem2> letters) =>
            db.GetMatch(bar.NikseBitmap!, letters, bar, 0, true, 25, lastDitch: true)?.Text;

        Assert.Equal("l", Read(name));
        db.SetLanguageHint("es-MX");
        Assert.Equal("I", Read(name));
        Assert.Equal("l", Read([bar, Letter("a", 9), Letter("s", 9)]));
        db.SetLanguageHint("fr");
        Assert.Equal("l", Read(name));
        db.SetLanguageHint("spa");
        Assert.Equal("I", Read(name));
    }

    [Fact]
    public void KilometresPerHour_SlashIsNotAnItalicBar()
    {
        var slash = Letter("slash", 0);
        List<ImageSplitterItem2> letters = [Letter("k", 0), Letter("m", 9), slash, Letter("h", 0)];
        var match = LoadLatin().GetMatch(slash.NikseBitmap!, letters, slash, 0, true, 25, lastDitch: true);
        Assert.Equal("/", match?.Text);
        Assert.False(match!.Italic);
    }

    private static NikseBitmap2 FromMask(string mask)
    {
        var rows = mask.ReplaceLineEndings("\n").Split('\n');
        var bitmap = new NikseBitmap2(rows[0].Length, rows.Length);
        for (var y = 0; y < rows.Length; y++)
        {
            Assert.Equal(bitmap.Width, rows[y].Length);
            for (var x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][x] == '#')
                {
                    bitmap.SetPixel(x, y, SKColors.White);
                }
            }
        }

        return bitmap;
    }

    private static void Check(NOcrDb db, string text, int top, bool italic, string mask)
        => Check(db, text, top, italic, FromMask(mask));

    private static void Check(NOcrDb db, string text, int top, bool italic, NikseBitmap2 bitmap)
    {
        var item = new ImageSplitterItem2(0, 0, bitmap) { Top = top };
        foreach (var batch in new[] { true, false })
        {
            var match = db.GetMatch(bitmap, [item], item, top, true, 25, lastDitch: batch, italicFactor: batch ? 0 : 0.2);
            Assert.Equal(text, match?.Text);
            Assert.Equal(italic, match!.Italic);
        }
    }
}
