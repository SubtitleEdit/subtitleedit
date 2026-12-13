using System.Runtime.InteropServices.JavaScript;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

public sealed partial class App
{
    // Use explicit factories so the trimmed WASM build retains only supported text codecs.
    private sealed record Codec(string Label, string Extensions, Func<SubtitleFormat> Create);
    private static readonly Codec[] Formats =
    [
        new("SubRip", "srt", () => new SubRip()),
        new("WebVTT", "vtt webvtt", () => new WebVTT()),
        new("Advanced SubStation Alpha", "ass", () => new AdvancedSubStationAlpha()),
        new("SubStation Alpha", "ssa", () => new SubStationAlpha()),
        new("TTML 1.0", "ttml dfxp xml", () => new TimedText10()),
        new("iTunes Timed Text", "itt", () => new ItunesTimedText()),
        new("YouTube SBV", "sbv", () => new YouTubeSbv()),
        new("YouTube Timed Text", "ytt srv3", () => new YouTubeTimedText()),
        new("SAMI", "smi sami", () => new Sami()),
        new("MicroDVD", "sub", () => new MicroDvd()),
        new("SubViewer 2.0", "sub", () => new SubViewer20()),
        new("MPL2", "mpl mpl2 txt", () => new MPlayer2()),
        new("LRC", "lrc", () => new Lrc3DigitsMs()),
        new("Spruce STL", "stl", () => new Spruce()),
        new("DVD Studio Pro", "stl", () => new DvdStudioPro()),
        new("Adobe Encore", "txt", () => new AdobeEncore()),
        new("Avid Caption", "txt", () => new AvidCaption()),
        new("QuickTime Text", "txt", () => new QuickTimeText()),
        new("GPAC TTXT", "ttxt", () => new GpacTtxt()),
        new("RealText", "rt", () => new RealTime()),
        new("JACOsub", "jss", () => new JacoSub()),
        new("AQTitle", "aqt", () => new AQTitle()),
        new("CSV (Subtitle Edit)", "csv", () => new Csv()),
        new("JSON (Subtitle Edit)", "json", () => new Json()),
    ];

    [JSExport]
    public static string[] FormatList() => Formats.SelectMany(f => new[] { f.Label, f.Extensions }).ToArray();

    [JSExport]
    public static void SetFps(double fps)
    {
        if (double.IsFinite(fps) && fps is >= 1 and <= 240) Configuration.Settings.General.CurrentFrameRate = fps;
    }

    private static int _format;
    [JSExport]
    public static int SourceFormat() => _format;

    [JSExport]
    public static string ExportFormat(int index) => Formats[index].Create().ToText(ToSubtitle(), string.Empty);

    private static Subtitle ReadFile(string name, string content, out int index)
    {
        var ext = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
        var lines = content.TrimStart('\uFEFF').ReplaceLineEndings("\n").Split('\n').ToList();
        var options = Enumerable.Range(0, Formats.Length).Where(i => Formats[i].Extensions.Split(' ').Contains(ext)).ToList();
        foreach (var i in options)
        {
            var format = Formats[i].Create();
            if (options.Count > 1 && !format.IsMine(lines, name)) continue;
            var subtitle = new Subtitle();
            format.LoadSubtitle(subtitle, lines, name);
            if (subtitle.Paragraphs.Count == 0) continue;
            if (format is AdvancedSubStationAlpha or SubStationAlpha)
            {
                subtitle.Paragraphs.RemoveAll(p => p.IsComment);
                format.RemoveNativeFormatting(subtitle, new SubRip());
            }
            index = i;
            return subtitle;
        }
        throw new ArgumentException("Unrecognized or empty subtitle file.");
    }

    [JSExport]
    public static string[] DraftSources() => Rows.Select(row => row.Source).ToArray();

    [JSExport]
    public static int RestoreDraft(int[] times, string[] sources, int format, int[] bookmarks)
    {
        if (sources.Length == 0 || times.Length != sources.Length * 2 || format < 0 || format >= Formats.Length) return 0;
        var marked = bookmarks.ToHashSet();
        var rows = new List<Cue>();
        for (var i = 0; i < sources.Length; i++)
        {
            var start = times[2 * i];
            var end = times[2 * i + 1];
            if (start < 0 || end <= start || (i > 0 && start < rows[^1].Start)) return 0;
            rows.Add(new Cue(i + 1, start, end, PlainText(sources[i]), sources[i], marked.Contains(i)));
        }
        return SetDocument(rows, format);
    }
}
