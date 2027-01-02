using Nikse.SubtitleEdit.Core.Cea608;
using Nikse.SubtitleEdit.Core.Cea708;

namespace LibSETests.Cea708;

public class DtvccServiceWriterTest
{
    [Fact]
    public void SpansPacketsAndKeepsRowsItalicsAndExtendedCharacters()
    {
        // Italic row 14, then "yo" on row 15. The trademark needs a two-byte G2 escape.
        var pairs = SccBytePairs.FromSccLines(new[]
        {
            "00:00:00:00\t1420 142e 144e 4142 4344 4546 4748 494a 4b4c 4d4e 4f50 5180 1134 1470 796f 142f",
            "00:00:03:00\t142c",
        });
        var data = DtvccServiceWriter.FromField1(pairs);
        var decoder = new DtvccServiceDecoder();
        var remaining = 0;
        var packet = 0;
        foreach (var triplet in data)
        {
            if (triplet.Type == 3)
            {
                Assert.Equal(0, remaining);
                Assert.Equal(packet++ % 4, triplet.Data1 >> 6);
                Assert.Equal(1, triplet.Data2 >> 5);
                remaining = triplet.Data1 & 63;
            }

            remaining--;
            decoder.Add(triplet.Type, triplet.Data1, triplet.Data2, triplet.Milliseconds);
        }

        Assert.True(packet >= 3);
        Assert.Equal(0, remaining);
        var cue = Assert.Single(decoder.Finish()[1]);
        Assert.Equal("<i>ABCDEFGHIJKLMNOPQ™" + Environment.NewLine + "</i>yo", cue.Text);
        Assert.InRange(cue.EndTime.TotalMilliseconds, 3000, 3010);
    }

    [Theory]
    [InlineData("1420 142e 1470 4869 142f")]
    [InlineData("1c20 1c2e 1c70 4869 1c2f")]
    public void LastCaptionWithoutEraseStaysVisibleUntilVideoEnds(string words)
    {
        var pairs = SccBytePairs.FromSccLines(new[] { "00:00:01:00\t" + words });
        var decoder = new DtvccServiceDecoder();
        foreach (var triplet in DtvccServiceWriter.FromField1(pairs))
        {
            decoder.Add(triplet.Type, triplet.Data1, triplet.Data2, triplet.Milliseconds);
        }

        var cue = Assert.Single(decoder.Finish(6000)[1]);
        Assert.Equal("Hi", cue.Text);
        Assert.Equal(6000, cue.EndTime.TotalMilliseconds);
    }

    [Fact]
    public void NoTextProducesNoService()
    {
        Assert.Empty(DtvccServiceWriter.FromField1(SccBytePairs.FromSccLines(new[] { "00:00:00:00\t9420 942c" })));
    }
}
