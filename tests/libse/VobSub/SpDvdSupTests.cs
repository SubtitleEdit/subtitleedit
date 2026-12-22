using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.VobSub;
using SkiaSharp;

namespace LibSETests.VobSub;

public class SpDvdSupTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void UnoutlinedPattern_WithDetachedMark_DoesNotDisappear(int size)
    {
        var path = Path.GetTempFileName();
        try
        {
            using (var bitmap = new SKBitmap(80, 48))
            using (var canvas = new SKCanvas(bitmap))
            using (var paint = new SKPaint { Color = SKColors.White })
            using (var writer = new DvdSupWriter(path, 720, 576, 10, 10, SKColors.White, SKColors.Black, false))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.DrawRect(20, 8, 40, 32, paint);
                paint.Color = SKColors.Black;
                canvas.DrawRect(64, 10, size, size, paint);
                writer.WriteParagraph(new Paragraph("", 1000, 3000), bitmap, BluRayContentAlignment.BottomCenter);
            }

            var header = Assert.Single(SpDvdSupParser.Parse(path));
            using var image = header.Picture.GetDvdSupBitmap();
            Assert.Equal(SKColors.White, image.GetPixel(image.Width / 2, image.Height / 2));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SingleCue_DetectsStreamAndReadsEnclosedFill(bool swapped)
    {
        var path = Path.GetTempFileName();
        try
        {
            using (var bitmap = new SKBitmap(80, 48))
            using (var canvas = new SKCanvas(bitmap))
            using (var paint = new SKPaint { Color = SKColors.Black })
            using (var writer = new DvdSupWriter(path, 720, 576, 10, 10,
                       swapped ? SKColors.Black : SKColors.White, swapped ? SKColors.White : SKColors.Black, false))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.DrawRect(20, 8, 40, 32, paint);
                paint.Color = SKColors.White;
                canvas.DrawRect(24, 12, 32, 24, paint);
                writer.WriteParagraph(new Paragraph("", 1000, 3000), bitmap, BluRayContentAlignment.BottomCenter);
            }

            Assert.True(FileUtil.IsSpDvdSup(path));
            var header = Assert.Single(SpDvdSupParser.Parse(path));
            using var image = header.Picture.GetDvdSupBitmap();
            var center = image.Width / 2;
            Assert.Equal(SKColors.White, image.GetPixel(center, image.Height / 2));
            Assert.Equal(SKColors.Black, image.GetPixel(center + 18, image.Height / 2));

            using (var stream = File.OpenWrite(path))
            {
                stream.SetLength(stream.Length - 1);
            }

            Assert.False(FileUtil.IsSpDvdSup(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
