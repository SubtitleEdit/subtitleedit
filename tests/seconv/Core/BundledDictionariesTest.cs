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

    // A scanner can briefly hold a just-extracted file, which fails the publishing rename.
    [Theory]
    [InlineData(2, true)]
    [InlineData(int.MaxValue, false)]
    public void Extract_RetriesAFailedPublishAndLeavesNoStagingFolder(int failures, bool published)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            using var stream = new MemoryStream();
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                using var data = zip.CreateEntry("en_US.dic").Open();
                data.WriteByte(1);
            }

            stream.Position = 0;
            var attempts = 0;
            void Move(string from, string to)
            {
                if (attempts++ < failures)
                {
                    throw new IOException("Access to the path is denied.");
                }

                Directory.Move(from, to);
            }

            if (published)
            {
                var dir = BundledDictionaries.Extract(stream, root.FullName, Move);
                Assert.True(File.Exists(Path.Combine(dir, "en_US.dic")));
                Assert.Equal(failures + 1, attempts);
                Assert.Single(root.GetDirectories());
            }
            else
            {
                Assert.Throws<IOException>(() => BundledDictionaries.Extract(stream, root.FullName, Move));
                Assert.True(attempts > 1);
                Assert.Empty(root.GetDirectories());
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
