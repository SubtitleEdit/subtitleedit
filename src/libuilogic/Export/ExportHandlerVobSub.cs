using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.VobSub;

namespace Nikse.SubtitleEdit.UiLogic.Export;

public class ExportHandlerVobSub : IExportHandler, IDisposable
{
    public ExportImageType ExportImageType => ExportImageType.VobSub;
    public string Extension => ".sub";
    public bool UseFileName => true;    
    public string Title => string.Format("Export to {0}", "VobSub/idx");

    public DvdSubtitleLanguage Language { get; init; } = DvdSubtitleLanguage.English;

    private int _width;
    private int _height;
    VobSubWriter? _vobSubWriter;

    public void WriteHeader(string fileOrFolderName, ImageParameter imageParameter)
    {
        _width = imageParameter.ScreenWidth;
        _height = imageParameter.ScreenHeight;
        _vobSubWriter = new VobSubWriter(fileOrFolderName, _width, _height, imageParameter.BottomTopMargin, imageParameter.LeftRightMargin, 32, imageParameter.FontColor, imageParameter.OutlineColor, true, Language);
    }

    public void CreateParagraph(ImageParameter param)
    {
    }

    public void WriteParagraph(ImageParameter param)
    {
        if (_vobSubWriter == null)
        {
            throw new InvalidOperationException("VobSubWriter is not initialized. Call WriteHeader first.");
        }

        var p = new Paragraph(param.Text, param.StartTime.TotalMilliseconds, param.EndTime.TotalMilliseconds)
        {
            // VobSubWriter turns this into display control command 0 (forced start display)
            // instead of 1; without it a forced-narrative line exported to VobSub came out
            // as an ordinary subtitle (#14322).
            Forced = param.IsForced,
        };
        var alignment = MapAlignment(param);

        // "{\pos(x,y)}" (ExportTextTags.ApplyPositionTag) wins over the alignment, as in the
        // other image based handlers.
        _vobSubWriter.WriteParagraph(p, param.Bitmap, alignment, param.OverridePositionPoint);
    }

    private static BluRayContentAlignment MapAlignment(ImageParameter param)
    {
        var alignment = BluRayContentAlignment.BottomCenter;
        switch (param.Alignment)
        {
            case ExportAlignment.BottomLeft:
                alignment = BluRayContentAlignment.BottomLeft;
                break;
            case ExportAlignment.BottomRight:
                alignment = BluRayContentAlignment.BottomRight;
                break;
            case ExportAlignment.MiddleLeft:
                alignment = BluRayContentAlignment.MiddleLeft;
                break;
            case ExportAlignment.MiddleRight:
                alignment = BluRayContentAlignment.MiddleRight;
                break;
            case ExportAlignment.TopLeft:
                alignment = BluRayContentAlignment.TopLeft;
                break;
            case ExportAlignment.TopRight:
                alignment = BluRayContentAlignment.TopRight;
                break;
            case ExportAlignment.TopCenter:
                alignment = BluRayContentAlignment.TopCenter;
                break;
            case ExportAlignment.MiddleCenter:
                alignment = BluRayContentAlignment.MiddleCenter;
                break;
            case ExportAlignment.BottomCenter:
                break;
        }
        return alignment;
    }

    public void WriteFooter()
    {
        if (_vobSubWriter == null)
        {
            throw new InvalidOperationException("VobSubWriter is not initialized. Call WriteHeader first.");
        }

        _vobSubWriter.WriteIdxFile();
        _vobSubWriter.Dispose();
    }

    /// <summary>
    /// Releases the file without finishing it - for an export that failed or was cancelled
    /// half way. <see cref="WriteFooter"/> is the normal end; calling this after it is harmless.
    /// </summary>
    public void Dispose()
    {
        _vobSubWriter?.Dispose();
        _vobSubWriter = null;
    }
}