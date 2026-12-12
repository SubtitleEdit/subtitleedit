using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;

namespace LibSETests.ContainerFormats;

public class MatroskaReadAheadTest
{
    [Theory]
    [InlineData(FileOptions.None)]
    [InlineData(FileOptions.Asynchronous)]
    public void ReadAheadHandlesPageBoundariesAndSeeksWithoutOwningFile(FileOptions options)
    {
        const int page = 1024 * 1024;
        var bytes = new byte[7 * page + 31];
        new Random(17582).NextBytes(bytes);
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, bytes);
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, options);
            var type = typeof(MatroskaFile).Assembly.GetType("Nikse.SubtitleEdit.Core.ContainerFormats.Matroska.MatroskaReadAheadStream", true)!;
            using (var stream = (Stream)Activator.CreateInstance(type, file)!)
            {
                Assert.Equal(bytes[0], stream.ReadByte());
                stream.Seek(page - 3, SeekOrigin.Current);
                var actual = new byte[2 * page + 17];
                stream.ReadExactly(actual);
                Assert.Equal(bytes.AsSpan(page - 2, actual.Length).ToArray(), actual);

                stream.Seek(-1, SeekOrigin.End);
                Assert.Equal(bytes[^1], stream.ReadByte());
                Assert.Equal(-1, stream.ReadByte());
                stream.Seek(5, SeekOrigin.Begin);
                Assert.Equal(bytes[5], stream.ReadByte());
            }

            Assert.Equal(bytes[0], file.ReadByte());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
