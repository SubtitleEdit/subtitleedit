using Nikse.SubtitleEdit.Features.Main;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

internal static partial class SwearWordSubtitleEditor
{
    // Match markup first so a style, speaker name or tag attribute never becomes dialogue.
    [GeneratedRegex(@"<[^>]*>|\{[^}]*\}|\\[Nnh]|(?<word>[\p{L}\p{M}\p{Nd}]+(?:['’][\p{L}\p{M}\p{Nd}]+)*)")]
    private static partial Regex TokenRegex();

    private sealed record Token(int Start, int End, string Word);
    private sealed class Cue(SubtitleLineViewModel line)
    {
        public Token[] Words { get; } = Tokens(line.Text);
        public int NextWord { get; set; }
        public List<(int Start, int End, string Text)> Edits { get; } = new();
    }

    private static Token[] Tokens(string text) => TokenRegex().Matches(text)
        .Where(m => m.Groups["word"].Success)
        .Select(m => new Token(m.Index, m.Index + m.Length, SwearWordMatcher.Normalize(m.Value))).ToArray();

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
