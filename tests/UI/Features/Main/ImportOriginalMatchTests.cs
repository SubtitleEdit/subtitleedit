using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Main.MainHelpers;
using System.Collections.ObjectModel;

namespace UITests.Features.Main;

/// <summary>
/// Aligning an original subtitle that does not line up 1:1 with the working rows (#13449). The
/// three matching passes get progressively looser, the last one settling for nothing more than
/// overlapping middles - so without the used-line check one original line spanning two working
/// rows was projected onto both, showing the same source text twice while the line that really
/// had no row of its own turned into a reference-only row.
/// </summary>
public class ImportOriginalMatchTests
{
    private static ObservableCollection<SubtitleLineViewModel> Working(params (int Start, int End)[] times)
    {
        var list = new ObservableCollection<SubtitleLineViewModel>();
        var number = 1;
        foreach (var (start, end) in times)
        {
            list.Add(new SubtitleLineViewModel(new Paragraph("working " + number++, start, end), new SubRip()));
        }

        return list;
    }

    private static Subtitle Original(params (int Start, int End, string Text)[] paragraphs)
    {
        var subtitle = new Subtitle();
        foreach (var (start, end, text) in paragraphs)
        {
            subtitle.Paragraphs.Add(new Paragraph(text, start, end));
        }

        return subtitle;
    }

    private static string Projected(ImportOriginalHelper.OriginalMatch match) =>
        string.Join("|", match.Projection.Paragraphs.Select(p => p.Text));

    private static string Unmatched(ImportOriginalHelper.OriginalMatch match) =>
        string.Join("|", match.Unmatched.Select(p => p.Text));

    // Real subtitles are not evenly spaced - with a fixed gap, "offset by d" and "offset by d
    // minus one gap, one line earlier" fit the times equally well.
    private static (int Start, int End)[] IrregularRows(int count, int seed)
    {
        var random = new Random(seed);
        var rows = new (int Start, int End)[count];
        var time = 5000;
        for (var i = 0; i < count; i++)
        {
            var duration = random.Next(900, 3500);
            rows[i] = (time, time + duration);
            time += duration + random.Next(80, 2500);
        }

        return rows;
    }

    private const string Shape = @"{\p1}m 0 0 l 10 0 10 10 0 10{\p0}";

    private static ObservableCollection<SubtitleLineViewModel> Rows(params (int Start, int End, string Text)[] rows) =>
        new(rows.Select(r => new SubtitleLineViewModel(new Paragraph(r.Text, r.Start, r.End), new SubRip())));

    [Fact]
    public void ABackgroundBoxInFrontOfItsLine_LeavesTheOriginalLineToIt()
    {
        var match = ImportOriginalHelper.MatchOriginalLines(
            Rows((1000, 2000, Shape), (1000, 2000, "one"), (2000, 3000, Shape), (2000, 3000, "two")),
            Original((1000, 2000, "first"), (2000, 3000, "second")));

        Assert.Equal("|first||second", Projected(match));
        Assert.Equal(string.Empty, Unmatched(match));
    }

    [Fact]
    public void AShapeInBothSubtitles_StaysMatched()
    {
        var match = ImportOriginalHelper.MatchOriginalLines(
            Rows((1000, 2000, "one"), (1000, 2000, Shape)),
            Original((1000, 2000, Shape), (1000, 2000, "first")));

        Assert.Equal("first|" + Shape, Projected(match));
        Assert.Equal(string.Empty, Unmatched(match));
    }

    [Fact]
    public void OneOriginalLineSpanningTwoRows_GoesToOneRowOnly()
    {
        // The translator split one original line in two - the usual reason for a count mismatch.
        var match = ImportOriginalHelper.MatchOriginalLines(
            Working((1000, 2000), (2000, 3000)),
            Original((1000, 3000, "long"), (4000, 5000, "second")));

        Assert.Equal("long|", Projected(match));
        Assert.Equal("second", Unmatched(match));
    }

    [Fact]
    public void IdenticalOriginalLines_AreHandedOutOnePerRow()
    {
        // Two original lines with the same text and timings are still two lines.
        var match = ImportOriginalHelper.MatchOriginalLines(
            Working((1000, 2000), (1000, 2000)),
            Original((1000, 2000, "same"), (1000, 2000, "same")));

        Assert.Equal("same|same", Projected(match));
        Assert.Equal(string.Empty, Unmatched(match));
        Assert.NotSame(match.Projection.Paragraphs[0], match.Projection.Paragraphs[1]);
    }

    [Fact]
    public void FewerOriginalLinesThanRows_LeavesTheExtraRowsEmpty()
    {
        var match = ImportOriginalHelper.MatchOriginalLines(
            Working((1000, 2000), (3000, 4000), (5000, 6000)),
            Original((1000, 2000, "first")));

        Assert.Equal("first||", Projected(match));
        Assert.Equal(string.Empty, Unmatched(match));
    }

    [Fact]
    public void EveryRowMatching_StillProjectsOneForOne()
    {
        var match = ImportOriginalHelper.MatchOriginalLines(
            Working((1000, 2000), (3000, 4000)),
            Original((1000, 2000, "a"), (3000, 4000, "b")));

        Assert.Equal("a|b", Projected(match));
        Assert.Equal(string.Empty, Unmatched(match));
    }

    // Every original line lands in exactly one place: a working row, or the unmatched list.
    [Fact]
    public void NoOriginalLineIsUsedTwiceOrLost()
    {
        var original = Original(
            (1000, 5000, "wide"),
            (1200, 1800, "inside a"),
            (2000, 2500, "inside b"),
            (9000, 9500, "far away"));

        var match = ImportOriginalHelper.MatchOriginalLines(
            Working((1000, 2000), (2000, 3000), (3000, 4000)),
            original);

        var placed = match.Projection.Paragraphs
            .Where(p => !string.IsNullOrEmpty(p.Text))
            .Concat(match.Unmatched)
            .ToList();

        Assert.Equal(original.Paragraphs.Count, placed.Count);
        foreach (var paragraph in original.Paragraphs)
        {
            Assert.Single(placed, p => ReferenceEquals(p, paragraph));
        }
    }

    [Fact]
    public void ARowWithoutAnOriginalLine_DoesNotTakeItsNeighboursLine()
    {
        // The translator added a long line of their own (A). It overlaps the next row's original
        // line by middle time only - matching row by row, A grabbed it and B was left empty.
        var match = ImportOriginalHelper.MatchOriginalLines(
            Working((1000, 3500), (2850, 3900), (4000, 5000)),
            Original((2800, 3900, "b"), (4000, 5000, "c")));

        Assert.Equal("|b|c", Projected(match));
        Assert.Equal(string.Empty, Unmatched(match));
    }

    [Fact]
    public void AnOriginalOffsetByMoreThanTheTolerance_StillLandsOnItsOwnRows()
    {
        // #17483: an original 1.5 s later than the working subtitle. Each row's middle falls
        // inside the PREVIOUS original line, so loose matching shifted the whole column one row.
        var rows = Enumerable.Range(0, 20).Select(i => (2000 * i + 10_000, 2000 * i + 11_800)).ToArray();
        var lines = Enumerable.Range(0, 20).Select(i => (2000 * i + 11_500, 2000 * i + 13_300, "line " + i)).ToArray();

        var match = ImportOriginalHelper.MatchOriginalLines(Working(rows), Original(lines));

        Assert.Equal(string.Join("|", lines.Select(l => l.Item3)), Projected(match));
        Assert.Equal(string.Empty, Unmatched(match));
    }

    [Fact]
    public void AnOffsetOriginalWithAnExtraLine_KeepsEveryOtherLineInPlace()
    {
        // Offset AND a line count mismatch: the music cue the translator skipped stays unmatched.
        var rows = Enumerable.Range(0, 12).Select(i => (3000 * i + 10_000, 3000 * i + 12_000)).ToList();
        var lines = rows.Select((r, i) => (r.Item1 + 1200, r.Item2 + 1200, "line " + i)).ToList();
        lines.Insert(6, (rows[5].Item2 + 1300, rows[5].Item2 + 1900, "music"));
        rows.Insert(9, (rows[8].Item2 + 100, rows[8].Item2 + 800)); // a row of the translator's own

        var match = ImportOriginalHelper.MatchOriginalLines(Working(rows.ToArray()), Original(lines.ToArray()));

        Assert.Equal("line 0|line 1|line 2|line 3|line 4|line 5|line 6|line 7|line 8||line 9|line 10|line 11", Projected(match));
        Assert.Equal("music", Unmatched(match));
    }

    [Fact]
    public void SmallJitter_IsNotMistakenForAnOffset()
    {
        // Times off by a few tens of ms (frame rounding) are matched as they are.
        var rows = Enumerable.Range(0, 10).Select(i => (2500 * i, 2500 * i + 2000)).ToArray();
        var lines = Enumerable.Range(0, 10).Select(i => (2500 * i + 40, 2500 * i + 2010, "line " + i)).ToArray();

        var match = ImportOriginalHelper.MatchOriginalLines(Working(rows), Original(lines));

        Assert.Equal(string.Join("|", lines.Select(l => l.Item3)), Projected(match));
    }

    [Fact]
    public void ExactMatches_AreKeptWhenALooseLineCouldCrossThem()
    {
        // Row 1 overlaps "first" loosely, but "first" lines up exactly with row 0.
        var match = ImportOriginalHelper.MatchOriginalLines(
            Working((1000, 2000), (1200, 2600), (3000, 4000)),
            Original((1000, 2000, "first"), (3000, 4000, "third")));

        Assert.Equal("first||third", Projected(match));
    }

    [Fact]
    public void ASlowlyDriftingOriginal_IsFollowed()
    {
        // A slightly different frame rate: the original runs 0.2% slow, 2.4 s behind by the end.
        var rows = IrregularRows(400, seed: 1);
        var lines = rows.Select((r, i) => ((int)(r.Start * 1.002), (int)(r.End * 1.002), "line " + i)).ToArray();

        var match = ImportOriginalHelper.MatchOriginalLines(Working(rows), Original(lines));

        Assert.Equal(string.Join("|", lines.Select(l => l.Item3)), Projected(match));
    }

    [Fact]
    public void AnOffsetThatChangesPartWay_IsFollowed()
    {
        // In sync for the first half, then 1.6 s late (a scene cut in one of the two versions).
        var rows = IrregularRows(120, seed: 2);
        var lines = rows.Select((r, i) => i < 60 ? (r.Start, r.End, "line " + i) : (r.Start + 1600, r.End + 1600, "line " + i)).ToArray();

        var match = ImportOriginalHelper.MatchOriginalLines(Working(rows), Original(lines));

        Assert.Equal(string.Join("|", lines.Select(l => l.Item3)), Projected(match));
    }

    [Fact]
    public void AMergedRow_TakesTheLineItStartsWith()
    {
        // #17483: the translator merged two original lines into one row. The row's text begins
        // with the first line, so that is the one to show - even though the second overlaps more.
        var match = ImportOriginalHelper.MatchOriginalLines(
            Working((10_410, 13_180)),
            Original((10_500, 11_300, "first half"), (11_366, 12_866, "second half")));

        Assert.Equal("first half", Projected(match));
        Assert.Equal("second half", Unmatched(match));
    }

    [Fact]
    public void RowsWithTheSameTimes_TakeTheSameTimedOriginalLinesInFileOrder()
    {
        // Exact time codes are looked up by key: each row still takes the first unused original
        // line with its times, so duplicates are handed out one each, in order.
        var match = ImportOriginalHelper.MatchOriginalLines(
            Working((1000, 2000), (1000, 2000), (5000, 6000)),
            Original((1000, 2000, "first"), (5000, 6000, "third"), (1000, 2000, "second"), (1000, 2000, "spare")));

        Assert.Equal("first|second|third", Projected(match));
        Assert.Equal("spare", Unmatched(match));
    }

    [Fact]
    public void AnOriginalLineAlreadyUsed_IsNotTakenByAnExactMatch()
    {
        var used = new[] { true, false };
        var assignment = ImportOriginalHelper.AlignRows(
            Working((1000, 2000)), _ => true, Original((1000, 2000, "taken"), (1000, 2000, "free")), used);

        Assert.Equal(new[] { 1 }, assignment);
        Assert.True(used[1]);
    }
}
