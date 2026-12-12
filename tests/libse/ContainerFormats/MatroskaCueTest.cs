using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;

namespace LibSETests.ContainerFormats;

public class MatroskaCueTest
{
    // This mkvmerge sample contains two SRT blocks in separate clusters, a SeekHead,
    // a subtitle CueRelativePosition for each block and NUMBER_OF_FRAMES tags.
    private static byte[] Sample() => File.ReadAllBytes(Path.Combine("Files", "sample_MKV_SRT.mkv"));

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

    private sealed class CountingStream(byte[] data) : MemoryStream(data)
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

        private void Record()
        {
            Reads++;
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
