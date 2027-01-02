using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using System.Text;

namespace Nikse.SubtitleEdit.UiLogic.Export;

public class ExportHandlerDost : IExportHandler
{
    public ExportImageType ExportImageType => ExportImageType.Dost;
    public string Extension => "";
    public bool UseFileName => false;
    public string Title => string.Format("Export to {0}", "Dost/image");
    public double FrameRate { get; set; } = 23.976;

    private string _folderName = string.Empty; 
    private int _count = 0;
    private StringBuilder _sb = new StringBuilder();

    public void WriteHeader(string fileOrFolderName, ImageParameter imageParameter)
    {
        // Nothing sets the FrameRate property, so the chosen frame rate only ever reached this
        // handler through the image parameters - and every time code was written at the 23.976
        // default (whose fractional part also triggered the NTSC pull-down). Take it from the
        // parameters, like the BDN XML and FCP handlers do.
        if (imageParameter.FramesPerSecond > 0)
        {
            FrameRate = imageParameter.FramesPerSecond;
        }

        _folderName = fileOrFolderName;
        if (!Directory.Exists(_folderName))
        {
            Directory.CreateDirectory(_folderName);
        }

        _sb.Clear();
        _count = 0;
    }

    public void CreateParagraph(ImageParameter param)
    {

    }

    public void WriteParagraph(ImageParameter param)
    {
        _count++;
        string numberString = string.Format("{0:0000}", _count);
        var stem = Path.GetFileNameWithoutExtension(_folderName).Replace(" ", "_");
        var fileName = NumberedPng.Write(_folderName, stem, _count, param.Bitmap.ToPngArray());

        const string paragraphWriteFormat = "{0}\t{1}\t{2}\t{4}\t{5}\t{3}\t0\t0";

        int top = param.ScreenHeight - (param.Bitmap.Height + param.BottomTopMargin);
        int left = (param.ScreenWidth - param.Bitmap.Width) / 2;
        if (param.Alignment == ExportAlignment.BottomLeft || param.Alignment == ExportAlignment.MiddleLeft || param.Alignment == ExportAlignment.TopLeft)
        {
            left = param.LeftRightMargin;
        }
        else if (param.Alignment == ExportAlignment.BottomRight || param.Alignment == ExportAlignment.MiddleRight || param.Alignment == ExportAlignment.TopRight)
        {
            left = param.ScreenWidth - param.Bitmap.Width - param.LeftRightMargin;
        }

        if (param.Alignment == ExportAlignment.TopLeft || param.Alignment == ExportAlignment.TopCenter || param.Alignment == ExportAlignment.TopRight)
        {
            top = param.BottomTopMargin;
        }

        if (param.Alignment == ExportAlignment.MiddleLeft || param.Alignment == ExportAlignment.MiddleCenter || param.Alignment == ExportAlignment.MiddleRight)
        {
            top = (param.ScreenHeight - param.Bitmap.Height) / 2;
        }

        // OverridePosition carries screen coordinates (typically from a source-format's
        // declared display area, e.g. DVD PCS); validate against screen dims, not the
        // bitmap's own. The prior check against Bitmap.W/H rejected almost every
        // realistic override since subtitle bitmaps are smaller than the screen.
        if (param.OverridePosition.HasValue &&
            param.OverridePosition.Value.X >= 0 && param.OverridePosition.Value.X < param.ScreenWidth &&
            param.OverridePosition.Value.Y >= 0 && param.OverridePosition.Value.Y < param.ScreenHeight)
        {
            left = param.OverridePosition.Value.X;
            top = param.OverridePosition.Value.Y;
        }

        string startTime = ToHHMMSSFF(new TimeCode(param.StartTime));
        string endTime = ToHHMMSSFF(new TimeCode(param.EndTime));
        _sb.AppendLine(string.Format(paragraphWriteFormat, numberString, startTime, endTime, Path.GetFileName(fileName), left, top));
    }

    public void WriteFooter()
    {
        var header = @"$FORMAT=480
$VERSION=1.2
$ULEAD=TRUE
$DROP=[DROPVALUE]" + Environment.NewLine + Environment.NewLine +
"NO\tINTIME\t\tOUTTIME\t\tXPOS\tYPOS\tFILENAME\tFADEIN\tFADEOUT";

        var dropValue = Math.Round(FrameRate * TimeCode.BaseUnit).ToString(System.Globalization.CultureInfo.InvariantCulture);
        header = header.Replace("[DROPVALUE]", dropValue);
        File.WriteAllText(Path.Combine(_folderName, "index.dost"), header + Environment.NewLine + _sb.ToString());
    }

    private string ToHHMMSSFF(TimeCode timeCode) =>
        SmpteTiming.ToNonDropTimeCode(timeCode.TotalMilliseconds, FrameRate);
}
