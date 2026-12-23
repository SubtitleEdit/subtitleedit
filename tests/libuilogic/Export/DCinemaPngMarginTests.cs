using System.Xml.Linq;
using Nikse.SubtitleEdit.UiLogic.Export;
using SkiaSharp;

namespace LibUiLogicTests.Export;

public class DCinemaPngMarginTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IndexUsesPerImageMarginsRelativeToAlignedEdges(bool smpte)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            IExportHandler handler = smpte ? new ExportHandlerDCinemaSmpte2014Png() : new ExportHandlerDCinemaInteropPng();
            using var bitmap = new SKBitmap(32, 16);
            var param = new ImageParameter
            {
                Bitmap = bitmap,
                ScreenWidth = 4096,
                ScreenHeight = 2160,
                FramesPerSecond = 24,
                EndTime = TimeSpan.FromSeconds(1),
                LeftRightMargin = 256,
                BottomTopMargin = 50,
            };

            handler.WriteHeader(folder.FullName, param);
            param.Alignment = ExportAlignment.BottomCenter;
            handler.WriteParagraph(param);
            param.BottomTopMargin = 300;
            param.Alignment = ExportAlignment.TopRight;
            handler.WriteParagraph(param);
            param.Alignment = ExportAlignment.MiddleLeft;
            handler.WriteParagraph(param);
            param.Alignment = ExportAlignment.BottomLeft;
            param.BottomTopMargin = param.LeftRightMargin = 0;
            handler.WriteParagraph(param);
            handler.WriteFooter();

            var xml = XDocument.Load(Path.Combine(folder.FullName, "index.xml"));
            var images = xml.Descendants(xml.Root!.Name.Namespace + "Image");
            Assert.Collection(images,
                image => Check(image, "center", "0", "bottom", "2.315"),
                image => Check(image, "right", "6.25", "top", "13.889"),
                image => Check(image, "left", "6.25", "center", "0"),
                image => Check(image, "left", "0", "bottom", "0"));

            void Check(XElement image, string horizontal, string x, string vertical, string y)
            {
                Assert.Equal(horizontal, image.Attribute(smpte ? "Halign" : "HAlign")?.Value);
                Assert.Equal(x, image.Attribute(smpte ? "Hposition" : "HPosition")?.Value);
                Assert.Equal(vertical, image.Attribute(smpte ? "Valign" : "VAlign")?.Value);
                Assert.Equal(y, image.Attribute(smpte ? "Vposition" : "VPosition")?.Value);
            }
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
