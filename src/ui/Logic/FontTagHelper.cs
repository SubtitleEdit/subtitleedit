using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Logic;

internal static class FontTagHelper
{
    // Match complete overrides, leaving comments, transforms and similar tags (fscx, fsp) alone.
    private static readonly Regex AssBlocks = new(@"\{[^{}]*\}");
    private static readonly Regex AssTags = new(@"\\(?:[^\\(){}]|\((?:[^()]|\([^()]*\))*\))*");
    private static readonly Regex Size = new(@"^\\fs(?:[+-]?(?:\d+(?:\.\d*)?|\.\d+))?\s*$", RegexOptions.IgnoreCase);

    private static bool IsTarget(string tag, bool size) =>
        size ? Size.IsMatch(tag) : tag.StartsWith(@"\fn", StringComparison.OrdinalIgnoreCase);

    private static string StripAss(string text, bool size) =>
        AssBlocks.Replace(text, block =>
        {
            var result = AssTags.Replace(block.Value, tag => IsTarget(tag.Value, size) ? "" : tag.Value);
            return result == "{}" && result != block.Value ? "" : result;
        });

    // A selection may end inside a run with a different font from the style default.
    internal static string RestoreAss(string beforeEnd, bool size)
    {
        var reset = size ? @"\fs" : @"\fn";
        var active = reset;
        foreach (Match block in AssBlocks.Matches(beforeEnd))
        {
            foreach (Match tag in AssTags.Matches(block.Value))
            {
                if (tag.Value.StartsWith(@"\r", StringComparison.OrdinalIgnoreCase))
                {
                    active = reset;
                }
                else if (IsTarget(tag.Value, size))
                {
                    active = tag.Value;
                }
            }
        }

        return "{" + active + "}";
    }

    private static string StripHtml(string text, string attribute)
    {
        var removed = new Stack<bool>();
        var pattern = @"\s+" + attribute + @"\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)";
        return Regex.Replace(text, @"</?font\b[^>]*>", match =>
        {
            if (match.Value[1] == '/')
            {
                return removed.TryPop(out var skip) && skip ? "" : match.Value;
            }

            var result = Regex.Replace(match.Value, pattern, "", RegexOptions.IgnoreCase);
            var empty = Regex.IsMatch(result, @"^<font\s*>$", RegexOptions.IgnoreCase);
            removed.Push(empty);
            return empty ? "" : result;
        }, RegexOptions.IgnoreCase);
    }

    internal static string StripFontNameTags(string text, bool isAssa) =>
        isAssa ? StripAss(text, false) : StripHtml(text, "face");

    internal static string ApplyFontSizeTag(string text, int start, int len, int size, bool isAssa)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return text;
        }

        var wholeLine = len == 0 || len == text.Length;
        var selected = wholeLine ? text : text.Substring(start, len);
        string formatted;
        if (isAssa)
        {
            formatted = $"{{\\fs{size}}}" + StripAss(selected, true);
            if (!wholeLine)
            {
                formatted += RestoreAss(text[..(start + len)], true);
            }
        }
        else
        {
            formatted = $"<font size=\"{size}\">" + StripHtml(selected, "size") + "</font>";
        }

        return wholeLine ? formatted : text.Remove(start, len).Insert(start, formatted);
    }
}
