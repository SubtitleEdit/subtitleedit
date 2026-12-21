using System.IO.Compression;
using SeConv.Core;
using Xunit;

namespace SeConvTests.Core;

public class BundledDictionariesTest
{
    [Fact]
    public void GetFolder_WarnsOnceDuringFailureThenCachesOnlySuccessfulExtraction()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var warnings = new List<string>();
            var attempts = 0;
            var cache = new BundledDictionaries.FolderCache(
                () => ++attempts <= 2 ? throw new IOException("Folder locked") : root.FullName,
                warnings.Add);

            Assert.Empty(cache.GetFolder());
            Assert.Empty(cache.GetFolder());
            var warning = Assert.Single(warnings);
            Assert.Contains("Folder locked", warning);
            Assert.Contains("--dictionary-folder", warning);

            Parallel.For(0, 12, _ => Assert.Equal(root.FullName, cache.GetFolder()));
            Assert.Equal(3, attempts);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void GetFolder_RecreatesRemovedBundle()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var cache = new BundledDictionaries.FolderCache(
                () => root.CreateSubdirectory("bundle").FullName, Assert.Fail);
            var folder = cache.GetFolder();
            Directory.Delete(folder);
            Assert.Equal(folder, cache.GetFolder());
            Assert.True(Directory.Exists(folder));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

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
                Assert.Equal(10, attempts);
                Assert.Empty(root.GetDirectories());
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
