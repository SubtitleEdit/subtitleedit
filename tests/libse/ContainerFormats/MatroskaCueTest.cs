using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;

namespace LibSETests.ContainerFormats;

public class MatroskaCueTest
{
    // This mkvmerge sample contains two SRT blocks in separate clusters, a SeekHead,
    // a subtitle CueRelativePosition for each block and NUMBER_OF_FRAMES tags.
    private static byte[] Sample() => File.ReadAllBytes(Path.Combine("Files", "sample_MKV_SRT.mkv"));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InfoAfterTracksSetsScaleBeforeExtraction(bool indexed)
    {
        var data = Sample();
        // Info and Tracks are both 156 bytes in this fixture. Swap them and their Seek entries.
        data[0x1041] = 0x1e; // 2,000,000 ns per tick
        data[0x1042] = 0x84;
        data[0x1043] = 0x80;
        var info = data[0x1037..0x10d3];
        Array.Copy(data, 0x10d3, data, 0x1037, info.Length);
        info.CopyTo(data, 0x10d3);
        (data[0x47], data[0x56]) = (data[0x56], data[0x47]);
        if (!indexed) data[0x37] = 0x75;

        var stream = new CountingStream(data);
        using var file = new MatroskaFile(stream);
        var track = Assert.Single(file.GetTracks(true));
        var blocks = file.GetSubtitle(track.TrackNumber, null);
        Assert.Equal(new long[] { 2000, 6048 }, blocks.Select(b => b.Start));
        Assert.Equal(4000, blocks[0].Duration);
        Assert.Equal(!indexed, stream.ReadVideo);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(5938)] // hide the second track's NUMBER_OF_FRAMES
    [InlineData(5957)] // change the second track's count from 1 to 2
    public void InterleavedTracksValidateAllCountsBeforeUsingCues(int corruptOffset)
    {
        // mkvmerge --deterministic 17582 with two SRT inputs, three blocks in one cluster.
        var data = File.ReadAllBytes(Path.Combine("Files", "sample_MKV_two_srt.mks"));
        if (corruptOffset >= 0) data[corruptOffset] = (byte)'2';
        var stream = new CountingStream(data, 4389); // Void after Tracks is read only during a scan.
        using var file = new MatroskaFile(stream);
        var tracks = file.GetTracks(true);
        Assert.Equal(2, tracks.Count);
        var second = file.GetSubtitle(tracks[1].TrackNumber, null);
        var reads = stream.Reads;
        var first = file.GetSubtitle(tracks[0].TrackNumber, null);
        Assert.Equal(reads, stream.Reads);
        Assert.Equal(corruptOffset >= 0, stream.ReadMarker);
        Assert.Equal(new[] { (1000L, "One"), (3000L, "Two") }, first.Select(b => (b.Start, b.GetText(tracks[0]))));
        var only = Assert.Single(second);
        Assert.Equal((1500L, "Three"), (only.Start, only.GetText(tracks[1])));
    }

    [Fact]
    public void ClusterPaddingBeforeTimestampDoesNotForceScan()
    {
        var data = Sample();
        // Replace the timestamp and first video block with CRC-32, Void, timestamp, Void.
        byte[] prefix = [0xbf, 0x84, 0, 0, 0, 0, 0xec, 0x80, 0xe7, 0x81, 0, 0xec, 0x41, 0x3a];
        prefix.CopyTo(data, 0x15c1);
        var stream = new CountingStream(data, 5897); // next video block
        using var file = new MatroskaFile(stream);
        var track = Assert.Single(file.GetTracks(true));
        Assert.Equal(2, file.GetSubtitle(track.TrackNumber, null).Count);
        Assert.False(stream.ReadMarker);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LinkedSeekHeadLocatesCuesAndTagsUnlessCyclic(bool cyclic)
    {
        var data = Sample();
        // Move the last two entries to a second SeekHead in the reserved space.
        Array.Copy(data, 87, data, 4468, 30);
        data[56] = 0xad; // first SeekHead payload = 45 bytes
        byte[] link = [0x4d, 0xbb, 0x8c, 0x53, 0xab, 0x84, 0x11, 0x4d, 0x9b, 0x74, 0x53, 0xac, 0x82, 0x11, 0x3b];
        if (cyclic) link[^2] = link[^1] = 0; // point back to the first SeekHead
        link.CopyTo(data, 87);
        byte[] padding = [0xec, 0x4f, 0xce];
        padding.CopyTo(data, 102);
        byte[] head = [0x11, 0x4d, 0x9b, 0x74, 0x9e];
        head.CopyTo(data, 4463);
        byte[] remainder = [0xec, 0x44, 0x26];
        remainder.CopyTo(data, 4498);
        var stream = new CountingStream(data);
        using var file = new MatroskaFile(stream);
        var track = Assert.Single(file.GetTracks(true));
        Assert.Equal(2, file.GetSubtitle(track.TrackNumber, null).Count);
        Assert.Equal(cyclic, stream.ReadVideo);
    }

    [Fact]
    public void IndexedReadsSkipVideoAndReuseTracksAndSubtitles()
    {
        var stream = new CountingStream(Sample());
        using var file = new MatroskaFile(stream);
        var track = Assert.Single(file.GetTracks(true));
        var reads = stream.Reads;
        Assert.Single(file.GetTracks(true));
        Assert.Equal(reads, stream.Reads);

        var subtitles = file.GetSubtitle(track.TrackNumber, null);
        Assert.Equal(new long[] { 1000, 3024 }, subtitles.Select(s => s.Start));
        Assert.False(stream.ReadVideo);
        reads = stream.Reads;
        Assert.Same(subtitles, file.GetSubtitle(track.TrackNumber, null));
        Assert.Equal(reads, stream.Reads);
    }

    [Fact]
    public void WithoutSeekHeadTheScanContinuesAfterTracksWithoutRewinding()
    {
        var data = Sample();
        data[0x37] = 0x75; // unknown element instead of SeekHead, preserving its size
        var stream = new CountingStream(data);
        using var file = new MatroskaFile(stream);
        var track = Assert.Single(file.GetTracks(true));
        Assert.Equal(2, file.GetSubtitle(track.TrackNumber, null).Count);
        Assert.True(stream.ReadVideo);
        Assert.Equal(0, stream.Rewinds);
    }

    [Fact]
    public void DamagedClusterRecoversNextSubtitleWithoutRewinding()
    {
        var data = Sample();
        data[0x37] = 0x75; // disable the index
        data[0x15bb] = 0; // corrupt the first cluster ID
        var stream = new CountingStream(data);
        using var file = new MatroskaFile(stream);
        var track = Assert.Single(file.GetTracks(true));
        var block = Assert.Single(file.GetSubtitle(track.TrackNumber, null));
        Assert.Equal(3024, block.Start);
        Assert.Equal(0, stream.Rewinds);
    }

    [Theory]
    [InlineData(0x6d79, 1)] // second subtitle cue now points to a different track
    [InlineData(0x6d81, 0)] // wrong relative offset after one successful block
    [InlineData(0x6d74, 0)] // wrong cue timestamp
    [InlineData(0x6d7f, 0xff)] // invalid size in nested cue
    [InlineData(0x6d30, 0)] // absent Cues
    [InlineData(0x70, 0)] // absent Tags seek position
    [InlineData(0x7010, 0x58)] // subtitle statistics copied from a different writing app
    public void IncompleteIndexFallsBackWithoutLosingOrDuplicatingBlocks(int offset, byte value)
    {
        var data = Sample();
        data[offset] = value;
        var stream = new CountingStream(data);
        using var actual = new MatroskaFile(stream);
        using var expected = new MatroskaFile(new MemoryStream(Sample()));
        var track = Assert.Single(actual.GetTracks(true));
        var blocks = actual.GetSubtitle(track.TrackNumber, null);
        Assert.True(stream.ReadVideo);
        var reference = expected.GetSubtitle(track.TrackNumber, null);
        Assert.Equal(reference.Select(b => (b.Start, b.Duration, b.GetText(track))),
            blocks.Select(b => (b.Start, b.Duration, b.GetText(track))));
    }

    private sealed class CountingStream(byte[] data, long marker = -1) : MemoryStream(data)
    {
        public int Rewinds { get; private set; }

        public override long Seek(long offset, SeekOrigin origin)
        {
            var previous = Position;
            var result = base.Seek(offset, origin);
            if (Position < previous) Rewinds++;
            return result;
        }

        public int Reads { get; private set; }
        public bool ReadVideo { get; private set; }
        public bool ReadMarker { get; private set; }

        private void Record()
        {
            Reads++;
            if (Position == marker) ReadMarker = true;
            // The first video packet starts immediately after the first cluster timestamp.
            if (Position is >= 0x15c4 and < 0x205d) ReadVideo = true;
        }

        public override int ReadByte()
        {
            Record();
            return base.ReadByte();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Record();
            return base.Read(buffer, offset, count);
        }
    }
}
