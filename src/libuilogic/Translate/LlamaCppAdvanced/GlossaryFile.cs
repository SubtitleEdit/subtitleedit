using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;

/// <summary>
/// Reads and writes the advanced engines' glossary (#17282) as a file, so a term list from a
/// spreadsheet or a CAT tool does not have to be typed in one term at a time. The glossary box
/// itself stays "source = translation", one per line.
/// <list type="bullet">
/// <item>Tab-separated (.tsv) - a spreadsheet copy or export.</item>
/// <item>Comma-separated (.csv) - quoted fields as in RFC 4180; semicolon lists (Excel in many locales) are detected.</item>
/// <item>Text (.txt) - "source = translation", the glossary box's own format.</item>
/// <item>TBX (.tbx) - TermBase eXchange, from memoQ, Trados MultiTerm, Smartcat and others (TBX 2 and TBX 3 read, TBX 2 written).</item>
/// </list>
/// With more than two languages (a TBX termbase, or a spreadsheet with a language header row) the
/// source and target languages pick the columns; otherwise the first two are used.
/// </summary>
public static class GlossaryFile
{
    public enum Format
    {
        Tsv,
        Csv,
        Text,
        Tbx,
    }

    public static readonly IReadOnlyList<(Format Format, string Extension)> Extensions = new[]
    {
        (Format.Tsv, ".tsv"),
        (Format.Csv, ".csv"),
        (Format.Text, ".txt"),
        (Format.Tbx, ".tbx"),
    };

    private static readonly HashSet<string> HeaderWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "source", "target", "term", "terms", "translation", "translations", "original", "from", "to",
        "source term", "target term", "source language", "target language", "src", "tgt",
    };

    private static readonly Regex LanguageCode = new(@"^[a-zA-Z]{2,3}([-_][a-zA-Z0-9]{2,8})*$", RegexOptions.Compiled);

    public static Format? GetFormat(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        foreach (var (format, ext) in Extensions)
        {
            if (ext.Equals(extension, StringComparison.OrdinalIgnoreCase))
            {
                return format;
            }
        }

        return null;
    }

    /// <summary>Reads a glossary file; the format comes from the extension, or from the content when that is unknown.</summary>
    public static List<KeyValuePair<string, string>> Read(string fileName, string? sourceLanguage = null, string? targetLanguage = null)
    {
        var text = ReadText(fileName);
        return Parse(text, GetFormat(fileName) ?? Detect(text), sourceLanguage, targetLanguage);
    }

    public static List<KeyValuePair<string, string>> Parse(string text, Format format, string? sourceLanguage = null, string? targetLanguage = null)
    {
        text = (text ?? string.Empty).TrimStart('﻿');
        var pairs = format switch
        {
            Format.Tbx => ParseTbx(text, sourceLanguage, targetLanguage),
            Format.Text => LlamaCppAdvancedProtocol.ParseGlossary(text),
            Format.Tsv => ParseTable(SplitRows(text, '\t', quoted: false), sourceLanguage, targetLanguage),
            _ => ParseTable(SplitRows(text, DetectCsvSeparator(text), quoted: true), sourceLanguage, targetLanguage),
        };

        return Distinct(pairs);
    }

    public static void Write(string fileName, IReadOnlyList<KeyValuePair<string, string>> pairs, Format format, string? sourceLanguage = null, string? targetLanguage = null)
    {
        // UTF-8 with BOM: Excel opens a .csv/.tsv without one as ANSI.
        File.WriteAllText(fileName, ToText(pairs, format, sourceLanguage, targetLanguage), new UTF8Encoding(true));
    }

    public static string ToText(IReadOnlyList<KeyValuePair<string, string>> pairs, Format format, string? sourceLanguage = null, string? targetLanguage = null)
    {
        if (format == Format.Tbx)
        {
            return ToTbx(pairs, sourceLanguage, targetLanguage);
        }

        var sb = new StringBuilder();
        if (format is Format.Tsv or Format.Csv && pairs.Count > 0 &&
            IsHeader(new List<string> { OneLine(pairs[0].Key), OneLine(pairs[0].Value) }, null, null))
        {
            // A first term like "original = original" or "no = is" would be read back as the header
            // row and lost, so a real header row goes before it.
            sb.Append("Source").Append(format == Format.Tsv ? '\t' : ',').Append("Target").Append(Environment.NewLine);
        }

        foreach (var pair in pairs)
        {
            var source = OneLine(pair.Key);
            var target = OneLine(pair.Value);
            switch (format)
            {
                case Format.Tsv:
                    sb.Append(source.Replace('\t', ' ')).Append('\t').Append(target.Replace('\t', ' '));
                    break;
                case Format.Csv:
                    sb.Append(CsvField(source)).Append(',').Append(CsvField(target));
                    break;
                default:
                    sb.Append(source).Append(" = ").Append(target);
                    break;
            }

            sb.Append(Environment.NewLine);
        }

        return sb.ToString();
    }

    /// <summary>The glossary box text for <paramref name="pairs"/>: "source = translation" per line.</summary>
    public static string ToGlossaryText(IEnumerable<KeyValuePair<string, string>> pairs) =>
        string.Join(Environment.NewLine, pairs.Select(pair => OneLine(pair.Key) + " = " + OneLine(pair.Value)));

    /// <summary>
    /// Adds <paramref name="added"/> to <paramref name="existing"/>; a term already there (case-insensitive)
    /// takes the imported translation.
    /// </summary>
    public static List<KeyValuePair<string, string>> Merge(IEnumerable<KeyValuePair<string, string>> existing, IEnumerable<KeyValuePair<string, string>> added)
    {
        var result = existing.ToList();
        foreach (var pair in added)
        {
            var index = result.FindIndex(p => p.Key.Equals(pair.Key, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                result[index] = pair;
            }
            else
            {
                result.Add(pair);
            }
        }

        return result;
    }

    internal static string ReadText(string fileName)
    {
        var bytes = File.ReadAllBytes(fileName);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        }

        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // Not UTF-8: an old export in the system's ANSI code page.
            return Encoding.Latin1.GetString(bytes);
        }
    }

    private static Format Detect(string text)
    {
        var trimmed = text.TrimStart('﻿', ' ', '\t', '\r', '\n');
        if (trimmed.StartsWith('<'))
        {
            return Format.Tbx;
        }

        var firstLine = trimmed.Split('\n')[0];
        if (firstLine.Contains('\t'))
        {
            return Format.Tsv;
        }

        return firstLine.Contains('=') ? Format.Text : Format.Csv;
    }

    /// <summary>
    /// The separator used most in the first row. Those inside a quoted field are text, and quotes
    /// are read as in <see cref="SplitRows"/>: one opens a field only at its start.
    /// </summary>
    internal static char DetectCsvSeparator(string text)
    {
        int commas = 0, semicolons = 0;
        var inQuotes = false;
        var atFieldStart = true;
        foreach (var c in text)
        {
            if (inQuotes)
            {
                // A doubled quote closes and opens again, which needs atFieldStart to stay true.
                inQuotes = c != '"';
            }
            else if (c == '"' && atFieldStart)
            {
                inQuotes = true;
            }
            else if (c == ',' || c == ';')
            {
                commas += c == ',' ? 1 : 0;
                semicolons += c == ';' ? 1 : 0;
                atFieldStart = true;
            }
            else if (c == '\r' || c == '\n')
            {
                break;
            }
            else if (!char.IsWhiteSpace(c))
            {
                atFieldStart = false;
            }
        }

        return semicolons > commas ? ';' : ',';
    }

    internal static List<List<string>> SplitRows(string text, char separator, bool quoted)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    inQuotes = false;
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (quoted && c == '"' && field.ToString().Trim().Length == 0)
            {
                field.Clear();
                inQuotes = true;
            }
            else if (c == separator)
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                row.Add(field.ToString());
                field.Clear();
                rows.Add(row);
                row = new List<string>();
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            rows.Add(row);
        }

        return rows;
    }

    private static List<KeyValuePair<string, string>> ParseTable(List<List<string>> rows, string? sourceLanguage, string? targetLanguage)
    {
        rows = rows.Where(r => r.Any(cell => cell.Trim().Length > 0)).ToList();
        if (rows.Count == 0)
        {
            return new List<KeyValuePair<string, string>>();
        }

        int sourceColumn = 0, targetColumn = 1;
        var header = rows[0].Select(cell => cell.Trim()).ToList();
        if (IsHeader(header, sourceLanguage, targetLanguage))
        {
            rows.RemoveAt(0);
            var source = FindLanguageColumn(header, sourceLanguage);
            var target = FindLanguageColumn(header, targetLanguage);
            if (source >= 0 && target >= 0 && source != target)
            {
                sourceColumn = source;
                targetColumn = target;
            }
        }

        var result = new List<KeyValuePair<string, string>>();
        foreach (var row in rows)
        {
            if (row.Count <= Math.Max(sourceColumn, targetColumn))
            {
                continue;
            }

            var source = OneLine(row[sourceColumn]);
            var target = OneLine(row[targetColumn]);
            if (source.Length > 0 && target.Length > 0 && !IsComment(source))
            {
                result.Add(new KeyValuePair<string, string>(source, target));
            }
        }

        return result;
    }

    /// <summary>A "# comment" row. Without the space it is a term, like "#MeToo".</summary>
    private static bool IsComment(string source) =>
        source[0] == '#' && (source.Length == 1 || char.IsWhiteSpace(source[1]));

    /// <summary>
    /// A first row of column names ("Source", "Target") or of language codes ("en", "de-DE"). Codes
    /// look like short words ("no", "is"), so when the languages are known the row must name them.
    /// </summary>
    private static bool IsHeader(List<string> cells, string? sourceLanguage, string? targetLanguage)
    {
        var named = cells.Where(cell => cell.Length > 0).ToList();
        if (named.Count < 2)
        {
            return false;
        }

        if (named.All(HeaderWords.Contains))
        {
            return true;
        }

        if (!named.All(cell => LanguageCode.IsMatch(cell) && IsCulture(cell)))
        {
            return false;
        }

        return !IsKnownLanguage(sourceLanguage) || !IsKnownLanguage(targetLanguage) ||
               (FindLanguageColumn(cells, sourceLanguage) >= 0 && FindLanguageColumn(cells, targetLanguage) >= 0);
    }

    private static bool IsCulture(string tag)
    {
        try
        {
            System.Globalization.CultureInfo.GetCultureInfo(tag.Replace('_', '-'), predefinedOnly: true);
            return true;
        }
        catch (System.Globalization.CultureNotFoundException)
        {
            return false;
        }
    }

    private static int FindLanguageColumn(List<string> header, string? language)
    {
        if (!IsKnownLanguage(language))
        {
            return -1;
        }

        var exact = header.FindIndex(cell => SameLanguageTag(cell, language!));
        return exact >= 0 ? exact : header.FindIndex(cell => SamePrimaryLanguage(cell, language!));
    }

    private static List<KeyValuePair<string, string>> ParseTbx(string text, string? sourceLanguage, string? targetLanguage)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(text, LoadOptions.None);
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException("Invalid TBX file: " + ex.Message, ex);
        }

        // TBX 2 (martif): termEntry/langSet/tig/term (or ntig/termGrp/term).
        // TBX 3: conceptEntry/langSec/termSec/term. Namespaces differ between versions and dialects.
        var entries = document.Descendants()
            .Where(e => e.Name.LocalName is "termEntry" or "conceptEntry")
            .Select(entry => entry.Elements()
                .Where(e => e.Name.LocalName is "langSet" or "langSec")
                .Select(langSet => (Language: (string?)langSet.Attribute(XNamespace.Xml + "lang") ?? (string?)langSet.Attribute("lang") ?? string.Empty,
                    Term: langSet.Descendants().FirstOrDefault(e => e.Name.LocalName == "term")?.Value))
                .Where(t => !string.IsNullOrWhiteSpace(t.Term))
                .ToList())
            .ToList();

        // Languages in the order they first appear - the first two are the fallback pair.
        var languages = entries.SelectMany(e => e.Select(t => t.Language)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var source = PickLanguage(languages, sourceLanguage) ?? languages.FirstOrDefault();
        var target = PickLanguage(languages.Where(l => !l.Equals(source, StringComparison.OrdinalIgnoreCase)).ToList(), targetLanguage)
                     ?? languages.FirstOrDefault(l => !l.Equals(source, StringComparison.OrdinalIgnoreCase));
        if (source == null || target == null)
        {
            return new List<KeyValuePair<string, string>>();
        }

        var result = new List<KeyValuePair<string, string>>();
        foreach (var entry in entries)
        {
            var sourceTerm = entry.FirstOrDefault(t => t.Language.Equals(source, StringComparison.OrdinalIgnoreCase)).Term;
            var targetTerm = entry.FirstOrDefault(t => t.Language.Equals(target, StringComparison.OrdinalIgnoreCase)).Term;
            if (sourceTerm != null && targetTerm != null)
            {
                result.Add(new KeyValuePair<string, string>(OneLine(sourceTerm), OneLine(targetTerm)));
            }
        }

        return result;
    }

    private static string? PickLanguage(List<string> languages, string? wanted)
    {
        if (!IsKnownLanguage(wanted))
        {
            return null;
        }

        return languages.FirstOrDefault(l => SameLanguageTag(l, wanted!)) ?? languages.FirstOrDefault(l => SamePrimaryLanguage(l, wanted!));
    }

    private static string ToTbx(IReadOnlyList<KeyValuePair<string, string>> pairs, string? sourceLanguage, string? targetLanguage)
    {
        // TBX 2 (TBX-Basic): the version CAT tools import most widely.
        var source = IsKnownLanguage(sourceLanguage) ? sourceLanguage! : "und";
        var target = IsKnownLanguage(targetLanguage) ? targetLanguage! : "und";
        var body = new XElement("body");
        var id = 1;
        foreach (var pair in pairs)
        {
            body.Add(new XElement("termEntry", new XAttribute("id", "c" + id++),
                LangSet(source, OneLine(pair.Key)),
                LangSet(target, OneLine(pair.Value))));
        }

        var document = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement("martif", new XAttribute("type", "TBX-Basic"), new XAttribute(XNamespace.Xml + "lang", source),
                new XElement("martifHeader",
                    new XElement("fileDesc",
                        new XElement("sourceDesc", new XElement("p", "Subtitle Edit glossary")))),
                new XElement("text", body)));

        var sb = new StringBuilder();
        using (var writer = XmlWriter.Create(new StringWriterUtf8(sb), new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
        {
            document.Save(writer);
        }

        return sb.ToString();
    }

    private static XElement LangSet(string language, string term) =>
        new("langSet", new XAttribute(XNamespace.Xml + "lang", language), new XElement("tig", new XElement("term", term)));

    private static bool IsKnownLanguage(string? language) =>
        !string.IsNullOrWhiteSpace(language) && !language.Equals("auto", StringComparison.OrdinalIgnoreCase) && !language.Equals("und", StringComparison.OrdinalIgnoreCase);

    private static bool SameLanguageTag(string a, string b) =>
        a.Replace('_', '-').Equals(b.Replace('_', '-'), StringComparison.OrdinalIgnoreCase);

    private static bool SamePrimaryLanguage(string a, string b) =>
        PrimaryLanguage(a).Equals(PrimaryLanguage(b), StringComparison.OrdinalIgnoreCase);

    private static string PrimaryLanguage(string tag) => tag.Split('-', '_')[0];

    private static List<KeyValuePair<string, string>> Distinct(List<KeyValuePair<string, string>> pairs) => Merge(Array.Empty<KeyValuePair<string, string>>(), pairs);

    /// <summary>The glossary is one term per line: line breaks inside a cell become spaces.</summary>
    private static string OneLine(string text) => Regex.Replace(text ?? string.Empty, @"\s*[\r\n]+\s*", " ").Trim();

    internal static string CsvField(string text) =>
        text.IndexOfAny(new[] { ',', ';', '"', '\r', '\n' }) >= 0 || text != text.Trim()
            ? "\"" + text.Replace("\"", "\"\"") + "\""
            : text;

    private sealed class StringWriterUtf8(StringBuilder sb) : StringWriter(sb)
    {
        public override Encoding Encoding => new UTF8Encoding(false);
    }
}
