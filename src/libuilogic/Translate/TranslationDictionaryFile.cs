using System.Text;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;

namespace Nikse.SubtitleEdit.UiLogic.Translate;

/// <summary>
/// Import and export of the Auto Translate post-processing dictionary (#17282), so rules can be
/// shared or written in a spreadsheet instead of being added one at a time.
/// <list type="bullet">
/// <item>JSON (.json) - the dictionary's own format, with every rule detail and the target language.</item>
/// <item>Tab-separated (.tsv) and comma-separated (.csv) - one rule per row. Export writes a header row:
/// Source language, Source, Engine translation, Replacement, Suggestions (" | " between them), Note.
/// Without a header row the columns are Source, Engine translation, Replacement, Note, and the
/// source language is the one selected in the window.</item>
/// </list>
/// </summary>
public static class TranslationDictionaryFile
{
    public enum Format
    {
        Json,
        Tsv,
        Csv,
    }

    public sealed record ReadResult(string? Target, IReadOnlyList<TranslationPostProcessDictionary.Entry> Entries);

    public const string SuggestionSeparator = " | ";

    private enum Column
    {
        Language,
        Source,
        Draft,
        Replacement,
        Suggestions,
        Note,
    }

    private static readonly Dictionary<string, Column> HeaderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["source language"] = Column.Language,
        ["source_language"] = Column.Language,
        ["language"] = Column.Language,
        ["source"] = Column.Source,
        ["source cue"] = Column.Source,
        ["engine translation"] = Column.Draft,
        ["draft"] = Column.Draft,
        ["replacement"] = Column.Replacement,
        ["output"] = Column.Replacement,
        ["suggestions"] = Column.Suggestions,
        ["note"] = Column.Note,
    };

    public static Format? GetFormat(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".json" => Format.Json,
        ".tsv" => Format.Tsv,
        ".csv" => Format.Csv,
        ".txt" => Format.Tsv,
        _ => null,
    };

    /// <param name="defaultSourceLanguage">The source language of rows that do not name one.</param>
    public static ReadResult Read(string fileName, string defaultSourceLanguage)
    {
        var format = GetFormat(fileName) ?? Format.Tsv;
        if (format == Format.Json)
        {
            using var stream = File.OpenRead(fileName);
            var (target, entries) = TranslationPostProcessDictionary.ReadJson(stream);
            return new ReadResult(target, entries);
        }

        return Parse(GlossaryFile.ReadText(fileName), format, defaultSourceLanguage);
    }

    public static ReadResult Parse(string text, Format format, string defaultSourceLanguage)
    {
        text = (text ?? string.Empty).TrimStart('﻿');
        if (format == Format.Json)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
            var (target, entries) = TranslationPostProcessDictionary.ReadJson(stream);
            return new ReadResult(target, entries);
        }

        var separator = format == Format.Tsv ? '\t' : GlossaryFile.DetectCsvSeparator(text);
        var rows = GlossaryFile.SplitRows(text, separator, quoted: format == Format.Csv)
            .Where(row => row.Any(cell => cell.Trim().Length > 0))
            .ToList();

        var columns = new Dictionary<Column, int>
        {
            [Column.Source] = 0,
            [Column.Draft] = 1,
            [Column.Replacement] = 2,
            [Column.Note] = 3,
        };
        if (rows.Count > 0 && TryReadHeader(rows[0], out var header))
        {
            columns = header;
            rows.RemoveAt(0);
        }

        var result = new List<TranslationPostProcessDictionary.Entry>();
        foreach (var row in rows)
        {
            string Cell(Column column) => columns.TryGetValue(column, out var index) && index < row.Count ? row[index].Trim() : string.Empty;

            var source = Cell(Column.Source);
            if (source.StartsWith('#'))
            {
                continue;
            }

            var language = Cell(Column.Language);
            var replacement = Cell(Column.Replacement);
            var suggestions = Cell(Column.Suggestions)
                .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var note = Cell(Column.Note);
            var rule = new TranslationPostProcessDictionary.Rule(
                replacement.Length > 0 ? replacement : null,
                replacement.Length > 0 ? Array.Empty<string>() : suggestions,
                note.Length > 0 ? note : null);
            result.Add(new TranslationPostProcessDictionary.Entry(
                language.Length > 0 ? language.Replace('_', '-') : defaultSourceLanguage, source, Cell(Column.Draft), rule));
        }

        return new ReadResult(null, result);
    }

    public static void Write(string fileName, string target, IReadOnlyList<TranslationPostProcessDictionary.Entry> entries, Format format)
    {
        if (format == Format.Json)
        {
            using var stream = File.Create(fileName);
            TranslationPostProcessDictionary.WriteJson(stream, target, entries);
            return;
        }

        // UTF-8 with BOM: Excel opens a .csv/.tsv without one as ANSI.
        File.WriteAllText(fileName, ToText(entries, format), new UTF8Encoding(true));
    }

    public static string ToText(IReadOnlyList<TranslationPostProcessDictionary.Entry> entries, Format format)
    {
        var sb = new StringBuilder();
        void Row(params string[] cells)
        {
            sb.Append(string.Join(format == Format.Tsv ? "\t" : ",",
                cells.Select(cell => format == Format.Tsv ? cell.Replace('\t', ' ') : GlossaryFile.CsvField(cell))));
            sb.Append(Environment.NewLine);
        }

        Row("Source language", "Source", "Engine translation", "Replacement", "Suggestions", "Note");
        foreach (var entry in entries)
        {
            Row(entry.SourceLanguage, entry.Source, entry.Draft, entry.Rule.Replacement ?? string.Empty,
                string.Join(SuggestionSeparator, entry.Rule.Suggestions), entry.Rule.Note ?? string.Empty);
        }

        return sb.ToString();
    }

    /// <summary>Adds <paramref name="added"/>; a rule for the same source language, cue and engine translation is replaced.</summary>
    public static List<TranslationPostProcessDictionary.Entry> Merge(
        IEnumerable<TranslationPostProcessDictionary.Entry> existing, IEnumerable<TranslationPostProcessDictionary.Entry> added)
    {
        var result = existing.ToList();
        foreach (var entry in added)
        {
            var key = TranslationPostProcessDictionary.GetKey(entry);
            var index = result.FindIndex(e => TranslationPostProcessDictionary.GetKey(e) == key);
            if (index >= 0)
            {
                result[index] = entry;
            }
            else
            {
                result.Add(entry);
            }
        }

        return result;
    }

    private static bool TryReadHeader(List<string> row, out Dictionary<Column, int> columns)
    {
        columns = new Dictionary<Column, int>();
        for (var i = 0; i < row.Count; i++)
        {
            var name = row[i].Trim();
            if (name.Length == 0)
            {
                continue;
            }

            if (!HeaderNames.TryGetValue(name, out var column))
            {
                return false;
            }

            columns.TryAdd(column, i);
        }

        return columns.ContainsKey(Column.Source) && columns.ContainsKey(Column.Draft);
    }
}
