using Nikse.SubtitleEdit.Core.VobSub;
using System.Buffers.Binary;
using System.Text;

namespace LibSETests.ContainerFormats;

public sealed class DvdIsoWriterTest : IDisposable
{
    private const int Block = 2048;
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private readonly string[] _names = ["VIDEO_TS.IFO", "VIDEO_TS.BUP", "VTS_01_0.IFO", "VTS_01_1.VOB", "VTS_01_2.VOB", "VTS_01_0.BUP"];

    public DvdIsoWriterTest()
    {
        for (var i = 0; i < _names.Length; i++)
        {
            File.WriteAllBytes(Path.Combine(_folder, _names[i]), Enumerable.Repeat((byte)(i + 1), Block * (i + 1)).ToArray());
        }
    }

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData("A film (2026)", "A_FILM__2026")]
    [InlineData("...", "DVD_VIDEO")]
    [InlineData("123456789012345678901234567890123", "123456789012345678901234567890")]
    public void LabelUsesCommonCharacterSet(string name, string expected) =>
        Assert.Equal(expected, DvdIsoWriter.VolumeLabel(name));

    private static int Int(byte[] b, int offset) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(offset));

    [Fact]
    public void BothDirectoryTreesPointToTheSameDvdSectors()
    {
        var writer = new DvdIsoWriter(_folder, "Test disc");
        using var output = new MemoryStream();
        var progress = new List<double>();
        writer.Write(output, progress.Add, TestContext.Current.CancellationToken);
        var b = output.ToArray();
        Assert.Equal(writer.ImageSize, output.Length);
        Assert.Equal(1, progress.Last());
        Assert.True(progress.SequenceEqual(progress.Order()));
        Assert.Equal("CD001", Encoding.ASCII.GetString(b, 16 * Block + 1, 5));
        Assert.Equal("TEST_DISC", Encoding.ASCII.GetString(b, 16 * Block + 40, 9));
        Assert.Equal(b.Length / Block, Int(b, 16 * Block + 80));
        Assert.Equal("NSR02", Encoding.ASCII.GetString(b, 19 * Block + 1, 5));
        foreach (var anchor in new[] { 256, b.Length / Block - 1 })
        {
            Assert.Equal(2, b[anchor * Block]);
            Assert.Equal(anchor, Int(b, anchor * Block + 12));
            Assert.Equal(32, Int(b, anchor * Block + 20));
            Assert.Equal(48, Int(b, anchor * Block + 28));
        }

        // Follow the ISO root, VIDEO_TS directory and file records.
        var iso = new Dictionary<string, int>();
        var root = Int(b, 16 * Block + 158) * Block;
        var video = 0;
        for (var r = root; b[r] != 0; r += b[r])
        {
            if (Encoding.ASCII.GetString(b, r + 33, b[r + 32]) == "VIDEO_TS")
            {
                video = Int(b, r + 2) * Block;
            }
        }

        Assert.NotEqual(0, video);
        for (var r = video; b[r] != 0; r += b[r])
        {
            if (b[r + 25] == 0)
            {
                var name = Encoding.ASCII.GetString(b, r + 33, b[r + 32] - 2);
                var sector = Int(b, r + 2);
                Assert.Equal(sector, BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(r + 6)));
                iso.Add(name, sector);
                Assert.Equal(File.ReadAllBytes(Path.Combine(_folder, name)), b.AsSpan(sector * Block, Int(b, r + 10)).ToArray());
            }
        }

        Assert.Equal(_names.Length, iso.Count);
        Assert.Equal(32, iso["VTS_01_0.IFO"] - iso["VIDEO_TS.IFO"]);
        for (var i = 3; i < _names.Length; i++)
        {
            Assert.Equal(iso[_names[i - 1]] + i, iso[_names[i]]);
        }

        // Resolve UDF file identifiers and short allocation descriptors independently.
        var partition = Int(b, 34 * Block + 188);
        int Data(int entry)
        {
            var start = (partition + entry) * Block;
            Assert.Equal(132, Int(b, start + 168));
            return partition + Int(b, start + 180 + Int(b, start + 168));
        }

        int Child(int entry, string name)
        {
            var start = Data(entry) * Block;
            for (var r = start; r < start + Block && b[r] == 1; r += (38 + b[r + 19] + 3) & ~3)
            {
                if (b[r + 19] > 0 && Encoding.ASCII.GetString(b, r + 39, b[r + 19] - 1) == name)
                {
                    return Int(b, r + 24);
                }
            }

            throw new InvalidDataException(name);
        }

        var udfRoot = Int(b, partition * Block + 404);
        var udfVideo = Child(udfRoot, "VIDEO_TS");
        foreach (var name in _names)
        {
            Assert.Equal(iso[name], Data(Child(udfVideo, name)));
        }
    }

    [Fact]
    public void RejectsNonEmptyOutputBeforeWriting()
    {
        var writer = new DvdIsoWriter(_folder, "Disc");
        using var output = new MemoryStream(new byte[] { 42 });
        Assert.Throws<ArgumentException>(() => writer.Write(output, null, TestContext.Current.CancellationToken));
        Assert.Equal(42, output.ReadByte());
    }

    [Fact]
    public void CancellationStopsBeforeFinalAnchor()
    {
        using var cancel = new CancellationTokenSource();
        using var output = new MemoryStream();
        var writer = new DvdIsoWriter(_folder, "Disc");
        Assert.Throws<OperationCanceledException>(() => writer.Write(output, _ => cancel.Cancel(), cancel.Token));
        Assert.True(output.Length < writer.ImageSize);
    }

    [Fact]
    public void RejectsUnalignedAndMissingVobs()
    {
        var path = Path.Combine(_folder, _names[3]);
        File.WriteAllBytes(path, [1]);
        Assert.Throws<InvalidDataException>(() => new DvdIsoWriter(_folder, "Disc"));
        File.Delete(path);
        Assert.Throws<InvalidDataException>(() => new DvdIsoWriter(_folder, "Disc"));
    }
}
