using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.UiLogic.SubtitleLoading;
using SkiaSharp;
using System.IO.Compression;
using System.Text;

namespace LibUiLogicTests.SubtitleLoading;

public class CompressedPgsRecoveryTests
{
    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public void RecoveryStopsAtTruncatedMember(bool truncateChecksum, int expectedCount)
    {
        var path = Path.GetTempFileName();
        try
        {
            using var bitmap = new SKBitmap(64, 32);
            using var file = new MemoryStream();
            byte[] header = [0x50, 0x47, 0, 0, 0, 1, 0, 0, 0, 0];
            file.Write(header);
            long secondImageEnd = 0;
            for (var i = 0; i < 2; i++)
            {
                bitmap.Erase(i == 0 ? SKColors.White : SKColors.Yellow);
                var picture = new BluRaySupPicture
                {
                    Width = 720,
                    Height = 480,
                    CompositionNumber = i * 2,
                    StartTime = 1000 + i * 4000,
                    EndTime = 4000 + i * 4000,
                };
                var sup = BluRaySupPicture.CreateSupFrame(picture, bitmap, SKColors.White, 25, 10, 10, BluRayContentAlignment.BottomCenter).ToArray();
                File.WriteAllBytes(path, sup);
                Assert.False(CompressedPgsRecovery.IsCandidate(path));

                for (var pos = 0; pos < sup.Length;)
                {
                    using var member = new MemoryStream();
                    using (var zlib = new ZLibStream(member, CompressionLevel.SmallestSize, true))
                    {
                        byte type;
                        do
                        {
                            type = sup[pos + 10];
                            var size = sup[pos + 11] * 256 + sup[pos + 12];
                            zlib.Write(sup, pos + 10, size + 3);
                            pos += size + 13;
                        } while (type != 0x80);
                    }

                    var bytes = member.ToArray();
                    file.Write(bytes, 0, 5);
                    file.Write(header);
                    file.Write(bytes, 5, bytes.Length - 5);
                    if (i == 1 && secondImageEnd == 0)
                    {
                        secondImageEnd = file.Length;
                    }
                }
            }

            if (truncateChecksum)
            {
                file.SetLength(secondImageEnd - 2);
            }
            else
            {
                file.Write([0x78, 0xda, 0x01]);
            }

            File.WriteAllBytes(path, file.ToArray());
            Assert.True(CompressedPgsRecovery.IsCandidate(path));
            var log = new StringBuilder();
            var images = CompressedPgsRecovery.Load(path, log);
            Assert.Equal(expectedCount, images.Count);
            Assert.Contains("incomplete", log.ToString());
            BluRaySupParser.SetPlaceholderTimings(images);
            Assert.True(images[0].EndTime > images[0].StartTime);
            foreach (var image in images)
            {
                using var decoded = image.GetBitmap();
                Assert.NotNull(decoded);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void RejectsCompressedDataThatIsNotPgs()
    {
        var path = Path.GetTempFileName();
        try
        {
            using (var file = File.Create(path))
            {
                file.Write([0x50, 0x47, 0, 0, 0, 0, 0, 0, 0, 0]);
                using var zlib = new ZLibStream(file, CompressionLevel.SmallestSize);
                zlib.Write("Not subtitle data"u8);
            }

            Assert.Empty(CompressedPgsRecovery.Load(path, new StringBuilder()));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
