using System;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.Common
{
    /// <summary>
    /// Formatting categories that <see cref="RemoveFormattingUtil"/> can strip from subtitle text.
    /// <see cref="All"/> removes every tag wholesale (HTML plus SSA/ASSA override blocks), which is
    /// broader than the union of the named categories - e.g. positioning tags like <c>{\pos(..)}</c>
    /// only go away with <see cref="All"/>.
    /// </summary>
    [Flags]
    public enum RemoveFormattingType
    {
        None = 0,
        Italic = 1 << 0,
        Bold = 1 << 1,
        Underline = 1 << 2,
        FontName = 1 << 3,
        Alignment = 1 << 4,
        Color = 1 << 5,
        All = 1 << 6,
        FontSize = 1 << 7,
    }

    /// <summary>
    /// Removes formatting tags from subtitle text. Single source of truth for the GUI's batch
    /// convert "Remove formatting" function and seconv's <c>--remove-formatting</c> /
    /// <c>--remove-formatting-rules</c> options, so both strip tags identically (#13518).
    /// </summary>
    public static class RemoveFormattingUtil
    {
        private static readonly Regex OverrideBlock = new Regex(@"\{[^{}]*\}", RegexOptions.Compiled);
        private static readonly Regex FontNameOverride = new Regex(@"\\fn[^\\}]*", RegexOptions.Compiled);
        private static readonly Regex FontSizeOverride = new Regex(@"\\fs\s*(?:[+-]?\d+(?:\.\d+)?)?(?=\s*(?:\\|}|\)))", RegexOptions.Compiled);

        // A transform containing only a size change would otherwise leave an invalid \t().
        private static readonly Regex EmptyTransform = new Regex(@"\\t\([\d.,+\s-]*\)", RegexOptions.Compiled);

        public static string Remove(string text, RemoveFormattingType types)
        {
            if (string.IsNullOrEmpty(text) || types == RemoveFormattingType.None)
            {
                return text;
            }

            if ((types & RemoveFormattingType.All) != 0)
            {
                return HtmlUtil.RemoveHtmlTags(text, true);
            }

            if ((types & RemoveFormattingType.Italic) != 0)
            {
                text = HtmlUtil.RemoveOpenCloseTags(text, HtmlUtil.TagItalic);
                text = text
                    .Replace("{\\i}", string.Empty)
                    .Replace("{\\i0}", string.Empty)
                    .Replace("{\\i1}", string.Empty);
            }

            if ((types & RemoveFormattingType.Bold) != 0)
            {
                text = HtmlUtil.RemoveOpenCloseTags(text, HtmlUtil.TagBold);
                text = text
                    .Replace("{\\b}", string.Empty)
                    .Replace("{\\b0}", string.Empty)
                    .Replace("{\\b1}", string.Empty);
            }

            if ((types & RemoveFormattingType.Underline) != 0)
            {
                text = HtmlUtil.RemoveOpenCloseTags(text, HtmlUtil.TagUnderline);
                text = text
                    .Replace("{\\u}", string.Empty)
                    .Replace("{\\u0}", string.Empty)
                    .Replace("{\\u1}", string.Empty);
            }

            if ((types & RemoveFormattingType.Color) != 0)
            {
                text = text.Trim();
                if (text.Contains("\\c") || text.Contains("\\1c"))
                {
                    text = HtmlUtil.RemoveAssaColor(text);
                }
            }

            text = HtmlUtil.RemoveFontAttributes(text, types);
            var removeName = (types & RemoveFormattingType.FontName) != 0;
            var removeSize = (types & RemoveFormattingType.FontSize) != 0;
            if ((removeName && text.Contains("\\fn")) || (removeSize && text.Contains("\\fs")))
            {
                text = OverrideBlock.Replace(text, block =>
                {
                    var value = block.Value;
                    if (removeName)
                    {
                        value = FontNameOverride.Replace(value, string.Empty);
                    }

                    if (removeSize)
                    {
                        value = FontSizeOverride.Replace(value, string.Empty);
                    }

                    if (value == block.Value)
                    {
                        return value;
                    }

                    if (value.Contains("\\t("))
                    {
                        value = EmptyTransform.Replace(value, string.Empty);
                    }

                    return value == "{}" ? string.Empty : value;
                });
            }

            if ((types & RemoveFormattingType.Alignment) != 0 && text.Contains('{'))
            {
                text = HtmlUtil.RemoveAssAlignmentTags(text);
            }

            return text;
        }
    }
}
