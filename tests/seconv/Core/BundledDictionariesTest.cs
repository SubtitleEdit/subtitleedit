using System.IO.Compression;
using SeConv.Core;
using Xunit;

namespace SeConvTests.Core;

public class BundledDictionariesTest
{
    [Fact]
    public void ConcurrentConversions_KeepCompleteBundlesEvenWhenVersionsHaveTheSameSize()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            Parallel.For(0, 12, i =>
            {
                var version = (byte)(i % 2);
                using var stream = new MemoryStream();
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
                {
                    foreach (var name in new[] { "en_US.dic", "en_US.aff" })
                    {
                        var entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
                        entry.LastWriteTime = DateTimeOffset.UnixEpoch.AddYears(40);
                        using var data = entry.Open();
                        data.WriteByte(version);
                    }
                }

                stream.Position = 0;
                var dir = BundledDictionaries.Extract(stream, root.FullName);
                Assert.Equal(version, Assert.Single(File.ReadAllBytes(Path.Combine(dir, "en_US.dic"))));
                Assert.Equal(version, Assert.Single(File.ReadAllBytes(Path.Combine(dir, "en_US.aff"))));
            });
            Assert.Equal(2, root.GetDirectories().Length);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
