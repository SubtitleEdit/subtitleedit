using Nikse.SubtitleEdit.Core.Cea608;
using Nikse.SubtitleEdit.Core.ContainerFormats.ProgramStream;

namespace LibSETests.ContainerFormats;

public class DvdLine21WriterTest
{
    private static readonly byte[] DvdHeader = [0, 0, 1, 0xB2, 0x43, 0x43, 1, 0xF8];

    private static ClosedCaptionBytes Captions() => new()
    {
        Field1 = SccBytePairs.FromSccLines(["00:00:00;00\t9420 94ae 9470 c8e9 942f", "00:00:01;00\t942c"]),
        Field2 = SccBytePairs.FromSccLines(["00:00:00:01\t9420 94ae 9470 796f 942f", "00:00:01:01\t942c"]),
    };

    private static byte[] Write(byte[] video, bool elementary, ClosedCaptionBytes? captions = null)
    {
        using var output = new MemoryStream();
        ProgramStreamClosedCaptionWriter.WriteDvd(new MemoryStream(video), output, captions ?? Captions(), elementary, null);
        return output.ToArray();
    }

    [Theory]
    [InlineData("sample_mpg_mpeg2_no_captions.mpg")]
    [InlineData("sample_mpg_dvd_captions.mpg")]
    [InlineData("sample_vob_dvd_captions.vob")]
    public void ProgramStreamReplacesCaptionsAndKeepsBothFields(string name)
    {
        var video = File.ReadAllBytes(Path.Combine("Files", name));
        var output = Write(video, false);
        Assert.True(output.AsSpan().IndexOf(DvdHeader) >= 0);
        Assert.Equal(output, Write(output, false));
        var tracks = ProgramStreamClosedCaptionReader.Read(new MemoryStream(output), 60000, null);
        Assert.Equal("Hi", Assert.Single(tracks[1]).Text);
        Assert.Equal("yo", Assert.Single(tracks[3]).Text);
        Assert.InRange(tracks[1][0].StartTime.TotalMilliseconds, 100, 170);
        Assert.InRange(tracks[1][0].EndTime.TotalMilliseconds, 960, 1040);

        // Switching caption formats replaces the old packets in either direction.
        using var atsc = new MemoryStream();
        ProgramStreamClosedCaptionWriter.Write(new MemoryStream(output), atsc, Captions(), null);
        Assert.Equal(-1, atsc.ToArray().AsSpan().IndexOf(DvdHeader));
        var dvd = Write(atsc.ToArray(), false);
        Assert.Equal(-1, dvd.AsSpan().IndexOf("GA94"u8));
    }

    private static byte[] ElementaryVideo(int gops, bool repeat)
    {
        // NTSC sequence header, sequence extension, unrelated user data.
        var video = new List<byte> { 0, 0, 1, 0xB3, 0x2D, 1, 0xE0, 0x34, 0x12, 0x4F, 0xA3, 0x80,
            0, 0, 1, 0xB5, 0x14, 0x82, 0, 1, 0, 0, 0, 0, 1, 0xB2, 65, 66, 67, 68 };
        for (var i = 0; i < gops; i++)
        {
            video.AddRange([0, 0, 1, 0xB8, 0, 8, 0, 0x40]);
            foreach (var tr in new[] { 0, 2, 1 })
            {
                video.AddRange([0, 0, 1, 0, 0, (byte)(tr << 6 | 8), 0xFF, 0xF8]);
                video.AddRange([0, 0, 1, 0xB5, 0x8F, 0xFF, 3, (byte)(repeat ? 0x82 : 0x80), 0x80]);
                video.AddRange([0, 0, 1, 1, 0x42, 0x42]);
            }
        }

        return video.ToArray();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ElementaryStreamPreservesVideoAndCountsDisplayedFields(bool repeat)
    {
        var input = ElementaryVideo(12, repeat);
        var output = Write(input, true);
        Assert.Equal(output, Write(output, true));
        var stripped = new List<byte>();
        var position = 0;
        for (var g = 0; g < 12; g++)
        {
            var index = output.AsSpan(position).IndexOf(DvdHeader);
            Assert.True(index >= 0);
            stripped.AddRange(output.AsSpan(position, index).ToArray());
            position += index;
            var count = repeat ? (g % 2 == 0 ? 5 : 4) : 3;
            Assert.Equal(0x80 | count << 1, output[position + 8]);
            if (g == 0)
            {
                Assert.Equal(new byte[] { 0xFF, 0x94, 0x20, 0xFE, 0x80, 0x80 }, output[(position + 9)..(position + 15)]);
            }

            position += 9 + count * 6;
        }

        stripped.AddRange(output[position..]);
        Assert.Equal(input, stripped);
        var tracks = ProgramStreamClosedCaptionReader.ReadElementaryStream(new MemoryStream(output), 60000, null);
        Assert.Equal("Hi", Assert.Single(tracks[1]).Text);
        Assert.Equal("yo", Assert.Single(tracks[3]).Text);
        Assert.InRange(tracks[1][0].EndTime.TotalMilliseconds, 980, 1020);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void InspectionUsesPacketsActuallyPresentOnDisc(bool first, bool second)
    {
        var captions = Captions();
        if (!first)
        {
            captions.Field1.Clear();
        }

        if (!second)
        {
            captions.Field2 = SccBytePairs.FromSccLines(["00:01:00:00\t9420"]);
        }

        var bytes = Write(ElementaryVideo(12, true), true, captions);
        using var input = new MemoryStream(bytes);
        var info = ProgramStreamClosedCaptionWriter.InspectDvdTitle(input, false, true, null);
        Assert.Equal(first, info.Field1);
        Assert.Equal(second, info.Field2);
        Assert.Equal(54 * 1001.0 / 30, info.Duration.TotalMilliseconds, 2);
        Assert.Throws<InvalidDataException>(() =>
            ProgramStreamClosedCaptionWriter.InspectDvdTitle(new MemoryStream(bytes), true, true, null));
        Assert.Throws<InvalidDataException>(() =>
            ProgramStreamClosedCaptionWriter.InspectDvdTitle(new MemoryStream(bytes), false, false, null));
    }

    [Fact]
    public void BroadcastOffsetBringsSccIntoRange()
    {
        var video = ElementaryVideo(30, false);
        var path = Path.Combine("Files", "scc_16038_pop_on.scc");
        Assert.Throws<InvalidDataException>(() => Write(video, true, ClosedCaptionBytes.FromFile(path)));
        var output = Write(video, true, ClosedCaptionBytes.FromFile(path, TimeSpan.FromHours(1)));
        var tracks = ProgramStreamClosedCaptionReader.ReadElementaryStream(new MemoryStream(output), 60000, null);
        Assert.Equal("Behind me is", tracks[1][0].Text);
        Assert.InRange(tracks[1][0].StartTime.TotalMilliseconds, 430, 440);
    }

    [Fact]
    public void KeepsRawRollUpPaintOnAndItalicCommandsAcrossGops()
    {
        var pairs = SccBytePairs.FromSccLines(["00:00:00:00\t9425 946e c8e9 94ad 9429 9470 796f 942c 942c"]);
        var output = Write(ElementaryVideo(3, false), true, new ClosedCaptionBytes { Field1 = pairs });
        var offset = 0;
        foreach (var pair in pairs)
        {
            if (pair.Slot % 3 == 0)
            {
                offset += output.AsSpan(offset).IndexOf(DvdHeader) + 9;
            }

            Assert.Equal(0xFF, output[offset]);
            Assert.Equal(pair.Data1, output[offset + 1]);
            Assert.Equal(pair.Data2, output[offset + 2]);
            offset += 6;
        }
    }

    [Fact]
    public void RejectsPalMissingGopAndEmptyCaptions()
    {
        var video = ElementaryVideo(1, false);
        Assert.Throws<InvalidDataException>(() => Write(video, true, new ClosedCaptionBytes()));
        Assert.Throws<InvalidDataException>(() => Write(ElementaryVideo(0, false), true));
        video[7] = 0x33;
        Assert.Throws<InvalidDataException>(() => Write(video, true));
    }
}
