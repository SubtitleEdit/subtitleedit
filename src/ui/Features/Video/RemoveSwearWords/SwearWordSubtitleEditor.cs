using Nikse.SubtitleEdit.Features.Main;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

internal static partial class SwearWordSubtitleEditor
{
    [GeneratedRegex(@"<[^>]*>|\{[^}]*\}|\\[Nnh]")]
    private static partial Regex MarkupRegex();

    [GeneratedRegex(@"[\p{L}\p{M}\p{Nd}]+(?:['’-][\p{L}\p{M}\p{Nd}]+)*")]
    private static partial Regex WordRegex();

    private sealed record Token(int Start, int End, string Word);
    private sealed class Cue(SubtitleLineViewModel line)
    {
        public Token[] Words { get; } = Tokens(line.Text);
        public int NextWord { get; set; }
        public List<(int Start, int End, string Text)> Edits { get; } = new();
    }

    private static Token[] Tokens(string text)
    {
        if (!MarkupRegex().IsMatch(text))
        {
            return WordRegex().Matches(text)
                .Select(m => new Token(m.Index, m.Index + m.Length, SwearWordMatcher.Normalize(m.Value))).ToArray();
        }

        // Match visible words so inline styling cannot turn part of a word into a hit.
        // Map back to the original offsets and never replace through a formatting tag.
        var visible = new char[text.Length];
        var offsets = new int[text.Length];
        var length = 0;
        var source = 0;
        foreach (var tag in MarkupRegex().EnumerateMatches(text))
        {
            while (source < tag.Index)
            {
                offsets[length] = source;
                visible[length++] = text[source++];
            }

            // ASS line breaks, hard spaces and HTML breaks separate visible words.
            var markup = text.AsSpan(tag.Index, tag.Length);
            if (markup[0] == '\\' || markup.StartsWith("<br", StringComparison.OrdinalIgnoreCase) &&
                (markup[3] is '>' or '/' || char.IsWhiteSpace(markup[3])))
            {
                offsets[length] = tag.Index;
                visible[length++] = ' ';
            }

            source = tag.Index + tag.Length;
        }

        while (source < text.Length)
        {
            offsets[length] = source;
            visible[length++] = text[source++];
        }

        return WordRegex().Matches(new string(visible, 0, length))
            .Select(m => new Token(offsets[m.Index], offsets[m.Index + m.Length - 1] + 1, SwearWordMatcher.Normalize(m.Value)))
            .ToArray();
    }

    internal static int Apply(IEnumerable<SubtitleLineViewModel> subtitles, IEnumerable<SwearWordItem> items)
    {
        var lines = subtitles.Where(p => !p.IsReferenceOnly && !p.IsComment && !string.IsNullOrWhiteSpace(p.Text)).ToArray();
        var cues = new Dictionary<SubtitleLineViewModel, Cue>();
        foreach (var item in items.Where(p => p.FirstWordIndex >= 0).OrderBy(p => p.FirstWordIndex))
        {
            var phrase = Tokens(item.Word);
            if (phrase.Length == 0)
            {
                continue;
            }

            // Prefer the cue with the greatest overlap when a word straddles a boundary.
            var wordStart = item.IsMovedByHand ? item.StartSeconds : item.DetectedStartSeconds;
            double Overlap(SubtitleLineViewModel line) =>
                Math.Min(line.EndTime.TotalSeconds, item.EndSeconds) - Math.Max(line.StartTime.TotalSeconds, wordStart);

            foreach (var line in lines.Where(p => Overlap(p) > 0).OrderByDescending(Overlap))
            {
                if (!cues.TryGetValue(line, out var cue))
                {
                    cues[line] = cue = new Cue(line);
                }

                var index = Find(line.Text, cue.Words, phrase, cue.NextWord);
                if (index < 0)
                {
                    continue;
                }

                // Unchecked occurrences also take their place in "hell, hell!".
                cue.NextWord = index + phrase.Length;
                if (!item.IsSelected)
                {
                    break;
                }

                var start = cue.Words[index].Start;
                var end = cue.Words[cue.NextWord - 1].End;
                // A style change inside a word makes it unsafe to replace, but the
                // occurrence still counts so we don't censor the next word instead.
                if (MarkupRegex().IsMatch(line.Text.AsSpan(start, end - start)))
                {
                    break;
                }

                var replacement = item.IsReplace && !string.IsNullOrWhiteSpace(item.Replacement) ? item.Replacement.Trim() : "***";
                if (line.Text[start..end] != replacement)
                {
                    cue.Edits.Add((start, end, replacement));
                }

                break;
            }
        }

        foreach (var (line, cue) in cues)
        {
            if (cue.Edits.Count == 0)
            {
                continue;
            }

            var text = line.Text;
            foreach (var edit in cue.Edits.AsEnumerable().Reverse())
            {
                text = text[..edit.Start] + edit.Text + text[edit.End..];
            }

            line.Text = text;
        }

        return cues.Values.Sum(p => p.Edits.Count);
    }

    private static int Find(string text, Token[] words, Token[] phrase, int start)
    {
        for (var i = start; i <= words.Length - phrase.Length; i++)
        {
            var j = 0;
            while (j < phrase.Length && words[i + j].Word == phrase[j].Word)
            {
                // Never drop formatting tags or punctuation between the words of a phrase.
                if (j > 0 && !text.AsSpan(words[i + j - 1].End, words[i + j].Start - words[i + j - 1].End).IsWhiteSpace())
                {
                    break;
                }

                j++;
            }

            if (j == phrase.Length)
            {
                return i;
            }
        }

        return -1;
    }
}
