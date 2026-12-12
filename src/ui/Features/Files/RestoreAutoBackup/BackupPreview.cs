using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace Nikse.SubtitleEdit.Features.Files.RestoreAutoBackup;

internal sealed record BackupPreview(string Summary, string Text, string Differences)
{
    internal static BackupPreview Load(string path, Subtitle? current, CancellationToken token)
    {
        // Previewing a backup must not change the editor's frame rate or shared format state.
        var backup = ConcurrentSubtitleParser.Parse(path);
        token.ThrowIfCancellationRequested();
        if (backup == null || backup.Paragraphs.Count == 0)
        {
            return new BackupPreview(Se.Language.General.UnableToGeneratePreview, string.Empty, string.Empty);
        }

        return Build(backup, current);
    }

    internal static BackupPreview Build(Subtitle backup, Subtitle? current)
    {
        var lines = backup.Paragraphs;
        var duration = lines.Max(p => p.EndTime.TotalMilliseconds) - lines.Min(p => p.StartTime.TotalMilliseconds);
        var summary = $"{lines.Count:N0} {Se.Language.General.Subtitles}    ·    {Se.Language.General.Duration} {new TimeCode(duration)}";
        var text = new StringBuilder();
        for (var i = 0; i < Math.Min(5, lines.Count); i++)
        {
            AppendLine(text, lines[i], i);
        }

        if (lines.Count > 10)
        {
            text.AppendLine("…");
        }

        for (var i = Math.Max(5, lines.Count - 5); i < lines.Count; i++)
        {
            AppendLine(text, lines[i], i);
        }

        var differences = new StringBuilder();
        if (current != null)
        {
            AppendUnmatched(differences, Se.Language.Options.Settings.AutoBackupOn, backup, current);
            differences.AppendLine();
            AppendUnmatched(differences, Se.Language.File.CompareCurrent, current, backup);
        }

        return new BackupPreview(summary, text.ToString().TrimEnd(), differences.ToString().TrimEnd());
    }

    private static void AppendLine(StringBuilder output, Paragraph line, int index)
    {
        output.AppendLine($"#{index + 1}   {line.StartTime} → {line.EndTime}");
        output.AppendLine(line.Text);
    }

    // Match by cue, not row number. Inserting a line should not mark the entire file changed.
    // Count duplicates separately and show up to five examples from each version.
    private static void AppendUnmatched(StringBuilder output, string label, Subtitle source, Subtitle other)
    {
        static (double, double, string) Key(Paragraph p) =>
            (Math.Round(p.StartTime.TotalMilliseconds), Math.Round(p.EndTime.TotalMilliseconds), p.Text.ReplaceLineEndings());

        var remaining = other.Paragraphs.CountBy(Key).ToDictionary();
        var count = 0;
        var examples = new StringBuilder();
        for (var i = 0; i < source.Paragraphs.Count; i++)
        {
            var line = source.Paragraphs[i];
            var key = Key(line);
            if (remaining.TryGetValue(key, out var matches) && matches > 0)
            {
                remaining[key] = matches - 1;
                continue;
            }

            if (++count <= 5)
            {
                AppendLine(examples, line, i);
            }
        }

        output.AppendLine($"{label}  ·  {count:N0}");
        output.Append(examples);
        if (count > 5)
        {
            output.AppendLine("…");
        }
    }
}
