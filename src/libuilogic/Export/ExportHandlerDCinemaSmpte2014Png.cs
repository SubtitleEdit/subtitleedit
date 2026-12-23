using Nikse.SubtitleEdit.Core.Common;
using System.Globalization;
using Nikse.SubtitleEdit.Core.ContainerFormats.MaterialExchangeFormat;
using System.Xml;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace Nikse.SubtitleEdit.UiLogic.Export;

public sealed record DCinemaPngFont(string Id, Guid ResourceId, string FileName);

public sealed record DCinemaPngProperties
{
    public string MovieTitle { get; init; } = "Movie Title";
    public string Annotation { get; init; } = "This is a subtitle file";
    public string Language { get; init; } = "en";
    public int ReelNumber { get; init; } = 1;
    public string StartTime { get; init; } = "00:00:00:00";
    public int FadeUpFrames { get; init; }
    public int FadeDownFrames { get; init; }
    public DCinemaPngFont? Font { get; init; }
}

public class ExportHandlerDCinemaSmpte2014Png : IExportHandler
{
    public ExportImageType ExportImageType => ExportImageType.DCinemaPng;
    public virtual string Extension => "";
    public virtual bool UseFileName => false;
    public virtual string Title => string.Format("Export to {0}", "DCinema SMPTE 2014/png");
    public double FrameRate { get; set; } = 23.976;

    public DCinemaPngProperties Properties { get; set; } = new();

    private readonly XmlDocument _doc = new();
    private XmlElement _subtitleList = null!;
    private string _folderName = string.Empty;
    private int _rate;
    private int _spotNumber;

    private XmlElement Add(XmlNode parent, string name, string? value = null)
    {
        var element = _doc.CreateElement(name, "http://www.smpte-ra.org/schemas/428-7/2014/DCST");
        if (value != null)
        {
            element.InnerText = value;
        }

        parent.AppendChild(element);
        return element;
    }

    public void WriteHeader(string fileOrFolderName, ImageParameter imageParameter)
    {
        if (imageParameter.FramesPerSecond > 0)
        {
            FrameRate = imageParameter.FramesPerSecond;
        }

        // A 23.976 video uses a 24 fps cinema time code.
        _rate = (int)Math.Round(FrameRate, MidpointRounding.AwayFromZero);
        var rate = _rate.ToString(CultureInfo.InvariantCulture);
        _doc.RemoveAll();
        _spotNumber = 0;
        var root = Add(_doc, "SubtitleReel");
        Add(root, "Id", "urn:uuid:" + Guid.NewGuid());
        Add(root, "ContentTitleText", Properties.MovieTitle);
        Add(root, "AnnotationText", Properties.Annotation);
        Add(root, "IssueDate", DateTime.Now.ToString("s", CultureInfo.InvariantCulture));
        Add(root, "ReelNumber", Properties.ReelNumber.ToString(CultureInfo.InvariantCulture));
        Add(root, "Language", Properties.Language);
        Add(root, "EditRate", rate + " 1");
        Add(root, "TimeCodeRate", rate);
        Add(root, "StartTime", Properties.StartTime);
        if (Properties.Font is { } font)
        {
            Add(root, "LoadFont", "urn:uuid:" + font.ResourceId).SetAttribute("ID", font.Id);
        }

        _subtitleList = Add(root, "SubtitleList");
        PrepareOutput(fileOrFolderName);
    }

    public void CreateParagraph(ImageParameter param)
    {
    }

    public void WriteParagraph(ImageParameter param)
    {
        var uuid = Guid.NewGuid().ToString();
        SaveImage(uuid, param.Bitmap.ToPngArray());

        var cue = Add(_subtitleList, "Subtitle");
        cue.SetAttribute("SpotNumber", (++_spotNumber).ToString(CultureInfo.InvariantCulture));
        cue.SetAttribute("FadeUpTime", TimedTextMxfWriter.ToTimeCode(Properties.FadeUpFrames, _rate));
        cue.SetAttribute("FadeDownTime", TimedTextMxfWriter.ToTimeCode(Properties.FadeDownFrames, _rate));
        cue.SetAttribute("TimeIn", TimedTextMxfWriter.ToTimeCode(param.StartTime, _rate));
        cue.SetAttribute("TimeOut", TimedTextMxfWriter.ToTimeCode(param.EndTime, _rate));

        var (horizontalAlignment, verticalAlignment, hPos, vPos) = DCinemaImagePosition.Get(param);
        var image = Add(cue, "Image", "urn:uuid:" + uuid);
        image.SetAttribute("Vposition", vPos);
        image.SetAttribute("Hposition", hPos);
        if (param.Depth3D != 0)
        {
            image.SetAttribute("Zposition", param.Depth3D.ToString(CultureInfo.InvariantCulture));
        }

        image.SetAttribute("Valign", verticalAlignment);
        image.SetAttribute("Halign", horizontalAlignment);
    }

    public void WriteFooter()
    {
        SaveXml(SubtitleFormat.ToUtf8XmlString(_doc).Replace("encoding=\"utf-8\"", "encoding=\"UTF-8\""));
    }

    /// <summary>
    /// The PNGs and index.xml go into a folder; see <see cref="ExportHandlerDCinemaSmpte2014Mxf"/>
    /// for the same subtitles wrapped in one MXF track file.
    /// </summary>
    protected virtual void PrepareOutput(string fileOrFolderName)
    {
        _folderName = fileOrFolderName;
        if (!Directory.Exists(_folderName))
        {
            Directory.CreateDirectory(_folderName);
        }
    }

    protected virtual void SaveImage(string uuid, byte[] png)
    {
        File.WriteAllBytes(Path.Combine(_folderName, uuid + ".png"), png);
    }

    protected virtual void SaveXml(string xml)
    {
        File.WriteAllText(Path.Combine(_folderName, "index.xml"), xml);
    }
}