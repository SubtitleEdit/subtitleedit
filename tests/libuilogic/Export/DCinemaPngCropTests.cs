using System.Xml.Linq;
using Nikse.SubtitleEdit.UiLogic.Export;
using SkiaSharp;

namespace LibUiLogicTests.Export;

public class DCinemaPngCropTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CroppedPngRetainsFaintPixelsAndOriginalScreenPosition(bool smpte)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            IExportHandler handler = smpte ? new ExportHandlerDCinemaSmpte2014Png() : new ExportHandlerDCinemaInteropPng();
            var param = new ImageParameter
            {
                Bitmap = new SKBitmap(20, 10),
                ScreenWidth = 200,
                ScreenHeight = 100,
                Alignment = ExportAlignment.BottomCenter,
                BottomTopMargin = 10,
                FramesPerSecond = 24,
                EndTime = TimeSpan.FromSeconds(1),
                CropTransparentPixels = true,
            };
            param.Bitmap.Erase(SKColors.Transparent);
            param.Bitmap.SetPixel(2, 3, SKColors.White.WithAlpha(1));
            param.Bitmap.SetPixel(15, 7, SKColors.White);
            param.ApplyTransparentCrop();
            using var cropped = param.Bitmap;

            handler.WriteHeader(folder.FullName, param);
            handler.WriteParagraph(param);
            handler.WriteFooter();

            using var png = SKBitmap.Decode(Assert.Single(Directory.GetFiles(folder.FullName, "*.png")));
            Assert.Equal(14, png.Width);
            Assert.Equal(5, png.Height);
            Assert.Equal(1, png.GetPixel(0, 0).Alpha);
            Assert.Equal(SKColors.White, png.GetPixel(13, 4));

            // Original top-left (90, 80) plus the trimmed (2, 3) gives (92, 83).
            var xml = XDocument.Load(Path.Combine(folder.FullName, "index.xml"));
            var image = Assert.Single(xml.Descendants(xml.Root!.Name.Namespace + "Image"));
            Assert.Equal("left", image.Attribute(smpte ? "Halign" : "HAlign")?.Value);
            Assert.Equal("top", image.Attribute(smpte ? "Valign" : "VAlign")?.Value);
            Assert.Equal("46", image.Attribute(smpte ? "Hposition" : "HPosition")?.Value);
            Assert.Equal("83", image.Attribute(smpte ? "Vposition" : "VPosition")?.Value);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void CropIsOffByDefault()
    {
        using var bitmap = new SKBitmap(20, 10);
        var param = new ImageParameter { Bitmap = bitmap };
        param.ApplyTransparentCrop();
        Assert.Same(bitmap, param.Bitmap);
        Assert.Null(param.OverridePosition);
    }
}
