using Nikse.SubtitleEdit.Core.VobSub;
using System.Buffers.Binary;

namespace LibSETests.ContainerFormats;

public sealed class DvdVideoWriterTest : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;
    private string Source => Path.Combine(_root, "title.vob");
    private string Output => Path.Combine(_root, "VIDEO_TS");

    public void Dispose() => Directory.Delete(_root, true);

    // One NAV pack and one video pack every half second. No external tools required.
    private void MakeStream(int count)
    {
        using var file = File.Create(Source);
        var nav = new byte[2048];
        new byte[] { 0, 0, 1, 0xba, 0x44, 0, 4, 0, 4, 1, 1, 0x89, 0xc3, 0xf8, 0, 0, 1, 0xbb, 0, 18 }.CopyTo(nav, 0);
        new byte[] { 0, 0, 1, 0xbf, 3, 0xd4, 0 }.CopyTo(nav, 38);
        new byte[] { 0, 0, 1, 0xbf, 3, 0xfa, 1 }.CopyTo(nav, 1024);
        var video = new byte[2048];
        Array.Copy(nav, video, 14);
        new byte[] { 0, 0, 1, 0xe0, 7, 0xec, 0x80, 0x80, 5 }.CopyTo(video, 14);
        new byte[] { 0, 0, 1, 0, 0, 8, 0, 0, 1, 0, 0, 16 }.CopyTo(video, 28);
        for (var i = 0; i < count; i++)
        {
            var pts = (i + 1L) * 45000;
            video[23] = (byte)(0x21 | ((pts >> 29) & 14));
            video[24] = (byte)(pts >> 22);
            video[25] = (byte)((pts >> 14) | 1);
            video[26] = (byte)(pts >> 7);
            video[27] = (byte)((pts << 1) | 1);
            file.Write(nav);
            file.Write(video);
        }
    }

    private static uint Read(byte[] data, int offset) => BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset));

    [Theory]
    [InlineData(true, 600, 1)]
    [InlineData(true, 1201, 3)]
    [InlineData(false, 1201, 1)]
    public void WritesMenuFreeTitleWithConsistentMapsAndNavigation(bool chapters, int count, int cells)
    {
        MakeStream(count);
        var writer = new DvdVideoWriter(false, true, 0, true, true, chapters);
        writer.Write(Source, Output, TimeSpan.FromSeconds(count * 0.5), null, TestContext.Current.CancellationToken);
        var manager = Path.Combine(Output, "VIDEO_TS.IFO");
        var title = Assert.Single(DvdTitle.Find(manager));
        Assert.True(title.IsComplete);
        Assert.Equal(cells, title.ProgramChain.ProgramCount);
        Assert.Equal(cells, title.ProgramChain.Cells.Count);
        Assert.Equal(count * 2 - 1, title.ProgramChain.Cells.Last().LastSector);
        foreach (var path in new[] { manager, title.IfoFileName })
        {
            Assert.Equal(File.ReadAllBytes(path), File.ReadAllBytes(Path.ChangeExtension(path, ".BUP")));
        }

        var vmg = File.ReadAllBytes(manager);
        Assert.Equal(0x30, vmg[0x4f4]); // JumpTT 1
        Assert.Equal(2, vmg[0x4f5]);
        Assert.Equal(1, vmg[0x4f9]);
        Assert.Equal(cells, vmg[2048 + 11]);
        var ifo = File.ReadAllBytes(title.IfoFileName);
        Assert.Equal(0xc0, ifo[0x201]);
        Assert.Equal(ifo[0x201], vmg[0x1115]);
        var map = (int)Read(ifo, 0xe4) * 2048;
        Assert.Equal((uint)(count * 4 + 3), Read(ifo, map));
        Assert.Equal((uint)(count * 2 - 2), Read(ifo, map + count * 4));
        var vob = File.ReadAllBytes(Assert.Single(title.VobFileNames));
        Assert.Equal(File.ReadAllBytes(Source).AsSpan(2048, 2048).ToArray(), vob.AsSpan(2048, 2048).ToArray());
        Assert.Equal(45000u, Read(vob, 45 + 12));
        Assert.Equal(90000u, Read(vob, 45 + 16));
        Assert.Equal(1u, Read(vob, 1031 + 12));
        Assert.Equal(2u, Read(vob, 4096 + 1031 + 4));
        const int next = 1031 + 234 + 20 * 4;
        Assert.Equal(0x80000002u, Read(vob, next));
        Assert.Equal(0x80000002u, Read(vob, next - 4));
        Assert.Equal(0xc0000028u, Read(vob, next - 16 * 4)); // 10 seconds ahead
        Assert.Equal(0xc0000028u, Read(vob, 20 * 4096 + next + 17 * 4)); // 10 seconds back
        Assert.Equal(0x3fffffffu, Read(vob, next + 4));
        Assert.Equal(0x3fffffffu, Read(vob, (count - 1) * 4096 + next));
        if (cells > 1)
        {
            Assert.Equal(1200, title.ProgramChain.Cells[1].FirstSector);
            Assert.Equal(0x3fffffffu, Read(vob, 599 * 4096 + next));
            Assert.Equal(0x3fffffffu, Read(vob, 600 * 4096 + next + 4));
            Assert.Equal(2, vob[600 * 4096 + 1031 + 27]);
            Assert.Equal(0xc0u, Read(vob, 600 * 4096 + 45 + 24));
        }
    }

    [Fact]
    public void ReferenceEndsBeforePictureStartingInNextPack()
    {
        MakeStream(1);
        var bytes = File.ReadAllBytes(Source);
        var second = bytes[2048..];
        Array.Clear(bytes, 2048 + 34, 6);
        File.WriteAllBytes(Source, bytes.Concat(second).ToArray());
        var writer = new DvdVideoWriter(true, false, 0, false, false, false);
        writer.Write(Source, Output, TimeSpan.FromSeconds(0.5), null, TestContext.Current.CancellationToken);
        var vob = File.ReadAllBytes(Path.Combine(Output, "VTS_01_1.VOB"));
        Assert.Equal(1u, Read(vob, 1031 + 12));
        Assert.Equal(2u, Read(vob, 1031 + 16));
    }

    [Fact]
    public void RejectsBrokenNavAndMissingAudioBeforeWriting()
    {
        MakeStream(2);
        var writer = new DvdVideoWriter(true, false, 1, false, false, false);
        void Write() => writer.Write(Source, Output, TimeSpan.FromSeconds(1), null, TestContext.Current.CancellationToken);
        Assert.Throws<InvalidDataException>(Write);
        writer = new DvdVideoWriter(true, false, 0, false, false, false);
        var bytes = File.ReadAllBytes(Source);
        bytes[1027] = 0;
        File.WriteAllBytes(Source, bytes);
        Assert.Throws<InvalidDataException>(Write);
        File.WriteAllBytes(Source, bytes[..^1]);
        Assert.Throws<InvalidDataException>(Write);
        Assert.False(Directory.Exists(Output));
    }
}
