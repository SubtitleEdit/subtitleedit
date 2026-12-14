using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.RegularExpressions;
using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.UiLogic.Ocr;
using SeConv.Core;
using WeCantSpell.Hunspell;

public sealed partial class App
{
    private static WordList? _dictionary;
    private static Stream Resource(string name) => typeof(App).Assembly.GetManifestResourceStream(name)!;

    private static WordList Dictionary()
    {
        if (_dictionary != null) return _dictionary;
        using var words = Resource("en_US.dic");
        using var affixes = Resource("en_US.aff");
        return _dictionary = WordList.CreateFromStreams(words, affixes);
    }

    [JSExport]
    public static string[] Suggestions(string word) => Dictionary().Suggest(word).Take(8).ToArray();

    [JSExport]
    public static string[] Spelling()
    {
        var dictionary = Dictionary();
        var unknown = new List<string>();
        var checkedWords = new HashSet<string>();
        for (var i = _from; i <= _through; i++)
        {
            var row = Rows[i];
            foreach (Match match in Regex.Matches(row.Text, @"\p{L}+(?:['’]\p{L}+)*"))
            {
                var word = match.Value;
                if (checkedWords.Add(word) && !dictionary.Check(word.Replace('’', '\'')))
                    unknown.Add(word);
            }
        }
        return unknown.ToArray();
    }

    [JSExport]
    public static string[] PreviewReplace(string find, string replacement, bool matchCase, bool wholeWord)
    {
        _preview = [];
        if (find.Length == 0) return [];
        var pattern = Regex.Escape(find);
        if (wholeWord) pattern = @"(?<![\w'’])" + pattern + @"(?![\w'’])";
        var regex = new Regex(pattern, matchCase ? RegexOptions.None : RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        var copy = ToSubtitle();
        foreach (var p in copy.Paragraphs)
        {
            // Keep formatting tags intact and replace literal text only.
            var parts = Regex.Split(p.Text, "(<[^>]+>)");
            for (var i = 0; i < parts.Length; i += 2)
                parts[i] = regex.Replace(parts[i], _ => replacement);
            var next = string.Concat(parts);
            if (PlainText(next).Length > 0) p.Text = next;
        }
        return Preview(copy);
    }

    private static List<BluRaySupParser.PcsData>? _pictures;
    private static NOcrOcrEngine? _ocr;
    private static Subtitle? _recognized;

    [JSExport]
    public static int StartOcr(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        _pictures = BluRaySupParser.ParseBluRaySup(stream, new StringBuilder(), false, new(), new());
        var folder = Path.GetTempPath();
        foreach (var name in new[] { "Latin.nocr", "en_abbreviations.xml", "en_names.xml", "names.xml" })
        {
            var path = Path.Combine(folder, name);
            if (File.Exists(path)) continue;
            using var source = Resource(name);
            using var output = File.Create(path);
            source.CopyTo(output);
        }

        _ocr = new NOcrOcrEngine(Path.Combine(folder, "Latin.nocr"), ItalicTextMerger.LoadAbbreviations(folder, "en"));
        _recognized = new Subtitle();
        return _pictures.Count;
    }

    [JSExport]
    public static void ReadPicture(int index)
    {
        var picture = _pictures![index];
        using var bitmap = picture.GetBitmap();
        if (bitmap == null || picture.EndTime <= picture.StartTime) return;
        var text = _ocr!.Recognize(bitmap);
        if (string.IsNullOrWhiteSpace(text)) text = "*";
        _recognized!.Paragraphs.Add(new Paragraph(text, picture.StartTime / 90d, picture.EndTime / 90d));
    }

    [JSExport]
    public static string FinishOcr(bool cancel)
    {
        _pictures = null;
        _ocr?.Dispose();
        _ocr = null;
        var result = _recognized;
        _recognized = null;
        if (cancel || result == null) return "";
        result.Renumber();
        return new SubRip().ToText(result, string.Empty);
    }
}
