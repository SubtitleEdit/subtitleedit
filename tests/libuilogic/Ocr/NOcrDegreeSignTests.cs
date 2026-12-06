using Nikse.SubtitleEdit.UiLogic.Ocr;
using SkiaSharp;
using System.Text;

namespace LibUiLogicTests.Ocr;

/// <summary>
/// The shipped Latin.nocr had no degree sign, so Italian centuries ("XX°") were read as "XXo"
/// (#17373). With degree entries trained, their ring scaled up fit a plain "o" ("secol°") and
/// scaled down fit a raised apostrophe ("s°est") - a degree sign only floats above the baseline
/// and has a hole.
/// </summary>
public class NOcrDegreeSignTests
{
    private static NOcrDb? ShippedLatinDb()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Ocr", "Latin.nocr")))
        {
            dir = dir.Parent;
        }

        return dir == null ? null : new NOcrDb(Path.Combine(dir.FullName, "Ocr", "Latin.nocr"));
    }

    /// <summary>The app's pipeline: two-color, crop, split with spaces, match per glyph.</summary>
    private static string Recognize(NOcrDb db, string text, float fontSize, bool italic)
    {
        using var bmp = NOcrTrainer.RenderCharacterImage(text, SKTypeface.Default.FamilyName, fontSize, false, italic);
        Assert.NotNull(bmp);
        var parent = new NikseBitmap2(bmp!);
        parent.MakeTwoColor(200);
        parent.CropTop(0, new SKColor(0, 0, 0, 0));
        var letters = NikseBitmapImageSplitter2.SplitBitmapToLettersNew(parent, 12, false, true, 25, true);

        var sb = new StringBuilder();
        for (var i = 0; i < letters.Count; i++)
        {
            var item = letters[i];
            if (item.NikseBitmap == null)
            {
                sb.Append(item.SpecialCharacter);
                continue;
            }

            var match = db.GetMatch(parent, letters, item, item.Top, true, 25, lastDitch: true);
            if (match is { ExpandCount: > 0 })
            {
                i += match.ExpandCount - 1;
            }

            sb.Append(match?.Text ?? "*");
        }

        return sb.ToString();
    }

    [Theory]
    [InlineData("Nel XX° secolo, il 1° posto.", 2, 30f, false)]
    [InlineData("Nel XX° secolo, il 1° posto.", 2, 40f, false)]
    [InlineData("Nel XX° secolo, il 1° posto.", 2, 40f, true)]
    [InlineData("oggi o domani, solo noi tutto.", 0, 40f, false)]
    [InlineData("Que s'est-il passé ? L'Artemis.", 0, 40f, true)]
    [InlineData("Que s'est-il passé ? L'Artemis.", 0, 30f, true)]
    public void ShippedLatinDb_ReadsDegreeSignOnlyWhereItIs(string text, int degreeSigns, float fontSize, bool italic)
    {
        var db = ShippedLatinDb();
        Assert.SkipWhen(db is null, "Ocr/Latin.nocr not found");

        var result = Recognize(db!, text, fontSize, italic);

        Assert.True(result.Count(c => c == '°') == degreeSigns, $"\"{text}\" read as \"{result}\"");
    }

    private static NikseBitmap2 FromRows(string[] rows)
    {
        var bmp = new SKBitmap(rows[0].Length, rows.Length);
        bmp.Erase(SKColors.Transparent);
        for (var y = 0; y < rows.Length; y++)
        {
            for (var x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][x] == '#')
                {
                    bmp.SetPixel(x, y, SKColors.White);
                }
            }
        }

        return new NikseBitmap2(bmp);
    }

    private static string? Match(NOcrDb db, List<ImageSplitterItem2> line)
    {
        var item = line[^1];
        return db.GetMatch(new NikseBitmap2(400, 60), line, item, item.Top, true, 25, lastDitch: true)?.Text;
    }

    /// <summary>The "o" of "secolo" in a Calibri Blu-ray rendering, read as "°" once the database
    /// had degree entries: in a lowercase word it gets no baseline placement.</summary>
    [Fact]
    public void ShippedLatinDb_FullSizeO_IsNotDegreeSign()
    {
        var db = ShippedLatinDb();
        Assert.SkipWhen(db is null, "Ocr/Latin.nocr not found");
        var o = FromRows(new[]
        {
            "........#########........",
            "......#############......",
            "....################.....",
            "...##################....",
            "..##########.#########...",
            "..#######.......#######..",
            ".######..........######..",
            ".######...........######.",
            "######............######.",
            "######.............#####.",
            "#####..............######",
            "#####..............######",
            "#####..............######",
            "#####..............######",
            "#####..............######",
            "#####..............#####.",
            "#####..............#####.",
            "#####..............#####.",
            "######............######.",
            "######............######.",
            "######............#####..",
            ".######..........######..",
            "..######........######...",
            "..#########...########...",
            "...##################....",
            "....################.....",
            ".....##############......",
            ".......##########........",
        });
        var line = new List<ImageSplitterItem2> { new(0, 10, o) { Top = 10, Baseline = 38 } };

        Assert.Equal(NOcrDb.BaselinePlacement.Unknown, NOcrDb.GetBaselinePlacement(line, line[0]));
        Assert.NotEqual("°", Match(db!, line));
    }

    /// <summary>A raised italic apostrophe from a Blu-ray disc ("Que s'est-il passé"), read as
    /// "°" once the database had degree entries: a solid blob has no hole.</summary>
    [Fact]
    public void ShippedLatinDb_RaisedItalicApostrophe_IsNotDegreeSign()
    {
        var db = ShippedLatinDb();
        Assert.SkipWhen(db is null, "Ocr/Latin.nocr not found");
        var apostrophe = FromRows(new[]
        {
            "..######",
            "..######",
            "..######",
            ".#######",
            ".#######",
            ".######.",
            ".######.",
            "#######.",
            "#######.",
            "######..",
            "######..",
            "######..",
            "#####...",
            "#####...",
            "####....",
            "####....",
        });

        // Cap-high letters around it give the line its baseline.
        var line = new List<ImageSplitterItem2>();
        for (var i = 0; i < 3; i++)
        {
            var bar = new SKBitmap(10, 45);
            bar.Erase(SKColors.White);
            line.Add(new ImageSplitterItem2(i * 15, 0, new NikseBitmap2(bar)) { Top = 0, Baseline = 45 });
        }

        line.Add(new ImageSplitterItem2(50, 0, apostrophe) { Top = 0, Baseline = 45 });

        Assert.Equal(NOcrDb.BaselinePlacement.AboveBaseline, NOcrDb.GetBaselinePlacement(line, line[^1]));
        Assert.NotEqual("°", Match(db!, line));
    }
}
