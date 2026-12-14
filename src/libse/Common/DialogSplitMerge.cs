using Nikse.SubtitleEdit.Core.Enums;
using System;
using System.Collections.Generic;
using System.Text;

namespace Nikse.SubtitleEdit.Core.Common
{
    public class DialogSplitMerge
    {
        public DialogType DialogStyle { get; set; }
        public ContinuationStyle ContinuationStyle { get; set; }
        public string TwoLetterLanguageCode { get; set; }
        public bool SkipLineEndingCheck { get; set; }

        public static char GetDashChar() => '-';

        /// <summary>
        /// Every IsDialog variant needs a line starting with a dash, so text without one is
        /// returned as is - without splitting it and stripping tags for the dialog checks.
        /// </summary>
        private static bool CannotBeDialog(string input) =>
            input != null && input.IndexOf(GetDashChar()) < 0 && input.IndexOf(GetAlternateDashChar()) < 0;
        public static char GetAlternateDashChar() => '‐'; // Unicode En Dash (\u2010)

        public string FixDashesAndSpaces(string input)
        {
            return FixSpaces(FixDashes(input));
        }

        public string FixDashesAndSpaces(string input, Paragraph p, Paragraph prev)
        {
            return FixSpaces(FixDashes(input, p, prev));
        }

        public string FixSpaces(string input)
        {
            if (CannotBeDialog(input))
            {
                return input;
            }

            var lines = input.SplitToLines();
            if (!IsDialog(lines))
            {
                return input;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                var pre = GetStartTags(l);
                l = NormalizeLeadingAlternateDash(l.Remove(0, pre.Length));
                switch (DialogStyle)
                {
                    case DialogType.DashBothLinesWithSpace:
                        if (l.TrimStart().StartsWith(GetDashChar()))
                        {
                            var rest = l.Remove(0, l.IndexOf(GetDashChar()) + 1);
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + rest.TrimStart());
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    case DialogType.DashSecondLineWithSpace:
                        if (i > 0 && l.TrimStart().StartsWith(GetDashChar()))
                        {
                            var rest = l.Remove(0, l.IndexOf(GetDashChar()) + 1);
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + rest.TrimStart());
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    case DialogType.DashBothLinesWithoutSpace:
                        if (l.TrimStart().StartsWith(GetDashChar()))
                        {
                            var rest = l.Remove(0, l.IndexOf(GetDashChar()) + 1);
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + rest.TrimStart());
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    case DialogType.DashSecondLineWithoutSpace:
                        if (i > 0 && l.TrimStart().StartsWith(GetDashChar()))
                        {
                            var rest = l.Remove(0, l.IndexOf(GetDashChar()) + 1);
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + rest.TrimStart());
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }
            return sb.ToString().TrimEnd();
        }

        public string AddSpaces(string input)
        {
            if (CannotBeDialog(input))
            {
                return input;
            }

            var lines = input.SplitToLines();
            if (!IsDialog(lines))
            {
                return input;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                var pre = GetStartTags(l);
                l = l.Remove(0, pre.Length);
                switch (DialogStyle)
                {
                    case DialogType.DashBothLinesWithSpace:
                        if (l.TrimStart().StartsWith(GetDashChar()))
                        {
                            var rest = l.Remove(0, l.IndexOf(GetDashChar()) + 1);
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + rest.TrimStart());
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    case DialogType.DashSecondLineWithSpace:
                        if (i > 0 && l.TrimStart().StartsWith(GetDashChar()))
                        {
                            var rest = l.Remove(0, l.IndexOf(GetDashChar()) + 1);
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + rest.TrimStart());
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    default:
                        sb.AppendLine(pre + l);
                        break;
                }
            }
            return sb.ToString().TrimEnd();
        }

        public string RemoveSpaces(string input)
        {
            if (CannotBeDialog(input))
            {
                return input;
            }

            var lines = input.SplitToLines();
            if (!IsDialog(lines))
            {
                return input;
            }

            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                var pre = GetStartTags(l);
                l = l.Remove(0, pre.Length);
                switch (DialogStyle)
                {
                    case DialogType.DashBothLinesWithSpace:
                    case DialogType.DashSecondLineWithSpace:
                        sb.AppendLine(pre + l);
                        break;
                    case DialogType.DashBothLinesWithoutSpace:
                        if (l.TrimStart().StartsWith(GetDashChar()))
                        {
                            var rest = l.Remove(0, l.IndexOf(GetDashChar()) + 1);
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + rest.TrimStart());
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    case DialogType.DashSecondLineWithoutSpace:
                        if (i > 0 && l.TrimStart().StartsWith(GetDashChar()))
                        {
                            var rest = l.Remove(0, l.IndexOf(GetDashChar()) + 1);
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + rest.TrimStart());
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }
            return sb.ToString().TrimEnd();
        }

        public string FixDashes(string input, Paragraph p, Paragraph prev)
        {
            if (CannotBeDialog(input))
            {
                return input;
            }

            var lines = input.SplitToLines();
            if (!IsDialog(lines, p, prev))
            {
                return input;
            }

            var isDialogThreeLinesTwoOne = lines.Count == 3 && IsDialogThreeLinesTwoOne(lines[0], lines[1], lines[2]);
            var isDialogThreeLinesOneTwo = lines.Count == 3 && IsDialogThreeLinesOneTwo(lines[0], lines[1], lines[2]);

            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                var pre = GetStartTags(l);
                l = l.Remove(0, pre.Length);
                // NIT2 strip path: only DashSecondLine first lines are stripped
                // below; normalize a leading U+2010 there so it is stripped
                // like '-'. Other styles already rewrite alt dashes to '-'.
                if (i == 0 && (DialogStyle == DialogType.DashSecondLineWithSpace || DialogStyle == DialogType.DashSecondLineWithoutSpace))
                {
                    l = NormalizeLeadingAlternateDash(l);
                }

                switch (DialogStyle)
                {
                    case DialogType.DashBothLinesWithSpace:
                        if (isDialogThreeLinesTwoOne && i == 1 || isDialogThreeLinesOneTwo && i == 2)
                        {
                            sb.AppendLine(pre + l);
                        }
                        else if (!l.TrimStart().StartsWith(GetDashChar()))
                        {
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + l.TrimStart().TrimStart(GetAlternateDashChar()));
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    case DialogType.DashSecondLineWithSpace:
                        if (i > 0 && !l.TrimStart().StartsWith(GetDashChar()))
                        {
                            if (isDialogThreeLinesTwoOne && i == 1 || isDialogThreeLinesOneTwo && i == 2)
                            {
                                sb.AppendLine(pre + l);
                            }
                            else
                            {
                                sb.AppendLine(pre + GetLineStartFromDashStyle(i) + l.TrimStart().TrimStart(GetAlternateDashChar()));
                            }
                        }
                        else if (i == 0 && l.TrimStart().StartsWith(GetDashChar()))
                        {
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + l.Remove(0, l.IndexOf(GetDashChar()) + 1).TrimStart());
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    case DialogType.DashBothLinesWithoutSpace:
                        if (isDialogThreeLinesTwoOne && i == 1 || isDialogThreeLinesOneTwo && i == 2)
                        {
                            sb.AppendLine(pre + l);
                        }
                        else if (!l.TrimStart().StartsWith(GetDashChar()))
                        {
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + l.TrimStart().TrimStart(GetAlternateDashChar()));
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    case DialogType.DashSecondLineWithoutSpace:
                        if (i > 0 && !l.TrimStart().StartsWith(GetDashChar()))
                        {
                            if (isDialogThreeLinesTwoOne && i == 1 || isDialogThreeLinesOneTwo && i == 2)
                            {
                                sb.AppendLine(pre + l);
                            }
                            else
                            {
                                sb.AppendLine(pre + GetLineStartFromDashStyle(i) + l.TrimStart().TrimStart(GetAlternateDashChar()));
                            }
                        }
                        else if (i == 0 && l.TrimStart().StartsWith(GetDashChar()))
                        {
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + l.Remove(0, l.IndexOf(GetDashChar()) + 1).TrimStart().TrimStart(GetAlternateDashChar()));
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }
            return sb.ToString().TrimEnd();
        }

        public string FixDashes(string input)
        {
            if (CannotBeDialog(input))
            {
                return input;
            }

            var lines = input.SplitToLines();
            if (!IsDialog(lines))
            {
                return input;
            }

            var isDialogThreeLinesTwoOne = lines.Count == 3 && IsDialogThreeLinesTwoOne(lines[0], lines[1], lines[2]);
            var isDialogThreeLinesOneTwo = lines.Count == 3 && IsDialogThreeLinesOneTwo(lines[0], lines[1], lines[2]);

            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                var l = lines[i];
                var pre = GetStartTags(l);
                l = l.Remove(0, pre.Length);
                // NIT2 strip path: only DashSecondLine first lines are stripped
                // below; normalize a leading U+2010 there so it is stripped
                // like '-'. Other styles already rewrite alt dashes to '-'.
                if (i == 0 && (DialogStyle == DialogType.DashSecondLineWithSpace || DialogStyle == DialogType.DashSecondLineWithoutSpace))
                {
                    l = NormalizeLeadingAlternateDash(l);
                }

                switch (DialogStyle)
                {
                    case DialogType.DashBothLinesWithSpace:
                        if (isDialogThreeLinesTwoOne && i == 1 || isDialogThreeLinesOneTwo && i == 2)
                        {
                            sb.AppendLine(pre + l);
                        }
                        else if (!l.TrimStart().StartsWith(GetDashChar()))
                        {
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + l.TrimStart().TrimStart(GetAlternateDashChar()));
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    case DialogType.DashSecondLineWithSpace:
                        if (i > 0 && !l.TrimStart().StartsWith(GetDashChar()))
                        {
                            if (isDialogThreeLinesTwoOne && i == 1 || isDialogThreeLinesOneTwo && i == 2)
                            {
                                sb.AppendLine(pre + l);
                            }
                            else
                            {
                                sb.AppendLine(pre + GetLineStartFromDashStyle(i) + l.TrimStart().TrimStart(GetAlternateDashChar()));
                            }
                        }
                        else if (i == 0 && l.TrimStart().StartsWith(GetDashChar()))
                        {
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + l.Remove(0, l.IndexOf(GetDashChar()) + 1).TrimStart());
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    case DialogType.DashBothLinesWithoutSpace:
                        if (isDialogThreeLinesTwoOne && i == 1 || isDialogThreeLinesOneTwo && i == 2)
                        {
                            sb.AppendLine(pre + l);
                        }
                        else if (!l.TrimStart().StartsWith(GetDashChar()))
                        {
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + l.TrimStart().TrimStart(GetAlternateDashChar()));
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    case DialogType.DashSecondLineWithoutSpace:
                        if (i > 0 && !l.TrimStart().StartsWith(GetDashChar()))
                        {
                            if (isDialogThreeLinesTwoOne && i == 1 || isDialogThreeLinesOneTwo && i == 2)
                            {
                                sb.AppendLine(pre + l);
                            }
                            else
                            {
                                sb.AppendLine(pre + GetLineStartFromDashStyle(i) + l.TrimStart().TrimStart(GetAlternateDashChar()));
                            }
                        }
                        else if (i == 0 && l.TrimStart().StartsWith(GetDashChar()))
                        {
                            sb.AppendLine(pre + GetLineStartFromDashStyle(i) + l.Remove(0, l.IndexOf(GetDashChar()) + 1).TrimStart().TrimStart(GetAlternateDashChar()));
                        }
                        else
                        {
                            sb.AppendLine(pre + l);
                        }
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }
            return sb.ToString().TrimEnd();
        }

        public static string RemoveStartDash(string input)
        {
            var pre = GetStartTags(input);
            var s = input.Remove(0, pre.Length);

            if (!s.TrimStart().StartsWith(GetDashChar()) && !s.TrimStart().StartsWith(GetAlternateDashChar()))
            {
                return input;
            }

            return pre + s.TrimStart().TrimStart(GetDashChar(), GetAlternateDashChar()).TrimStart();
        }

        public static string GetStartTags(string input)
        {
            var pre = new StringBuilder();
            var s = input;
            while (s.StartsWith("{\\") && s.Contains('}'))
            {
                var assaPre = s.Substring(0, s.IndexOf('}') + 1);
                s = s.Remove(0, assaPre.Length);
                pre.Append(assaPre);
            }

            while (s.StartsWith("<") && s.Contains('>'))
            {
                var htmlPre = s.Substring(0, s.IndexOf('>') + 1);
                s = s.Remove(0, htmlPre.Length);
                pre.Append(htmlPre);
            }

            return pre.ToString();
        }

        /// <summary>
        /// A line starting with a dialog dash: "-text" or "- text", but not a negative
        /// number ("-5" or "- 5") or a doubled dash ("--text").
        /// </summary>
        private static bool StartsWithDialogDash(string line)
        {
            var trimmed = line.TrimStart();
            if (trimmed.Length < 2 || (trimmed[0] != GetDashChar() && trimmed[0] != GetAlternateDashChar()))
            {
                return false;
            }

            var next = trimmed[1];
            var rest = trimmed.Substring(1).TrimStart();
            return !char.IsDigit(next) && next != GetDashChar() && next != GetAlternateDashChar() &&
                   rest.Length > 0 && !char.IsDigit(rest[0]);
        }

        /// <summary>
        /// First letter of a (tag-stripped) line, after an optional leading dialog dash,
        /// is uppercase. The both-dashed dialog rule requires this so a dash bullet list
        /// ("- apples\n- oranges") keeps its bullets, while dialog ("- Bla, ...\n- Yes, ...")
        /// is still recognized without terminal punctuation. Caseless scripts (no uppercase)
        /// fall back to the sentence-ending / no-periods clauses, as on HEAD.
        /// </summary>
        private static bool StartsWithCapitalizedWord(string line)
        {
            var trimmed = line.TrimStart();
            if (trimmed.Length > 0 && (trimmed[0] == GetDashChar() || trimmed[0] == GetAlternateDashChar()))
            {
                trimmed = trimmed.Substring(1).TrimStart();
            }

            foreach (var c in trimmed)
            {
                if (char.IsLetter(c))
                {
                    return char.IsUpper(c);
                }

                if (char.IsDigit(c))
                {
                    return false;
                }
            }

            return false;
        }

        // NIT2: rewrite a leading alternate dash (U+2010) as '-' so the
        // FixDashes/FixSpaces strip/rewrite paths below, which look for '-',
        // emit a consistent dash instead of mixed alt/plain output.
        private static string NormalizeLeadingAlternateDash(string line)
        {
            var i = 0;
            while (i < line.Length && char.IsWhiteSpace(line[i]))
            {
                i++;
            }

            return i < line.Length && line[i] == GetAlternateDashChar()
                ? line.Substring(0, i) + GetDashChar() + line.Substring(i + 1)
                : line;
        }

        // DashSecondLine styles write the first line without a dash, so after
        // FixDashes strips it the dialog shape is undashed + dashed.
        private bool IsSecondLineDialog(string l0, string l1)
        {
            if (DialogStyle != DialogType.DashSecondLineWithSpace && DialogStyle != DialogType.DashSecondLineWithoutSpace)
            {
                return false;
            }

            var strippedL0 = HtmlUtil.RemoveHtmlTags(l0, true);
            var first = strippedL0.TrimStart();
            if (first.Length == 0 || first[0] == GetDashChar() || first[0] == GetAlternateDashChar() ||
                !StartsWithDialogDash(l1) || EndsWithSingleHyphen(strippedL0))
            {
                return false;
            }

            // M3 (narrow): "I was going,\n-to the store" is a same-speaker comma
            // continuation, not a new speaker. Only a lowercase continuation with
            // the dash attached directly to the word ("-to") is excluded - a
            // detached dash ("- what", e.g. after FixDashes stripped the first
            // dash from "- Wait,\n- what") is dialog and must normalize
            // consistently in FixSpaces too. Uppercase still counts as dialog,
            // and languages without case (IsLower false for caseless scripts)
            // keep the old behaviour. The both-dashed rule is intentionally unchanged.
            if (strippedL0.TrimEnd().EndsWith(",", StringComparison.Ordinal))
            {
                var rest = l1.TrimStart().Substring(1);
                if (rest.Length > 0 && !char.IsWhiteSpace(rest[0]) && char.IsLower(rest[0]))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool EndsWithSingleHyphen(string line)
        {
            // Strip tags (incl. SSA/ASS) first so "-I was going-{\i0}" still
            // counts as a hyphen continuation - see N1.
            var trimmed = HtmlUtil.RemoveHtmlTags(line, true).TrimEnd();
            return trimmed.Length > 1 && trimmed[trimmed.Length - 1] == GetDashChar() &&
                   trimmed[trimmed.Length - 2] != GetDashChar() && char.IsLetterOrDigit(trimmed[trimmed.Length - 2]);
        }

        public bool IsDialog(List<string> lines)
        {
            if (lines.Count < 2 || lines.Count > 3)
            {
                return false;
            }

            var l0 = HtmlUtil.RemoveHtmlTags(lines[0], true);
            var l1 = HtmlUtil.RemoveHtmlTags(lines[1], true);
            var noLineEnding = SkipLineEndingCheck || LanguageAutoDetect.IsLanguageWithoutPeriods(TwoLetterLanguageCode);

            if (lines.Count == 2)
            {
                if ((l0.HasSentenceEnding(TwoLetterLanguageCode) || noLineEnding) &&
                    (l1.TrimStart().StartsWith(GetDashChar()) || l1.TrimStart().StartsWith(GetAlternateDashChar())))
                {
                    return true;
                }

                // #14222: a dash at the start of both lines is a dialog even when the
                // first line has no sentence-ending punctuation. In DashSecondLine
                // styles the undashed + dashed shape (after FixDashes strips the
                // first dash) is a dialog too. A single trailing hyphen
                // ("-I was going-\n-to the store") is a continuation, not a new speaker.
                // Bullet lists keep their dashes: the both-dashed rule requires a
                // capitalized first word on line 0, so "- apples\n- oranges" is not
                // dialog, while the reporter's "- Bla, bla, bla\n- Yes, bla, bla" is.
                // Caseless scripts fall back to the clauses above, as on HEAD.
                // 3-line shapes are unchanged (NIT3, out of scope for #14222).
                if ((StartsWithDialogDash(l0) && StartsWithDialogDash(l1) && !EndsWithSingleHyphen(l0) &&
                     StartsWithCapitalizedWord(l0)) ||
                    IsSecondLineDialog(l0, l1))
                {
                    return true;
                }

                if ((l0.TrimStart().StartsWith(GetDashChar()) || l0.TrimStart().StartsWith(GetAlternateDashChar())) &&
                    l0.EndsWith("--", StringComparison.Ordinal) && !l0.EndsWith("---", StringComparison.Ordinal) &&
                    (l1.TrimStart().StartsWith(GetDashChar()) || l1.TrimStart().StartsWith(GetAlternateDashChar())))
                {
                    var trimmed = l0.TrimEnd('-').TrimEnd();
                    if (trimmed.Length > 0 && char.IsLetterOrDigit(trimmed[trimmed.Length - 1]))
                    {
                        return true;
                    }
                }
            }

            if (lines.Count == 3)
            {
                var l2 = HtmlUtil.RemoveHtmlTags(lines[2], true);

                // - I'm fine today, but I would have
                // been better if I had a some candy.
                // - How are you?
                if (IsDialogThreeLinesTwoOne(l0, l1, l2))
                {
                    return true;
                }

                // - How are you?
                // - I'm fine today, but I would have
                // been better if I had a some candy.
                if (IsDialogThreeLinesOneTwo(l0, l1, l2))
                {
                    return true;
                }

                if ((l0.HasSentenceEnding(TwoLetterLanguageCode) || noLineEnding) &&
                    (l1.TrimStart().StartsWith(GetDashChar()) || l1.TrimStart().StartsWith(GetAlternateDashChar())) &&
                    (l1.HasSentenceEnding(TwoLetterLanguageCode) || noLineEnding) &&
                    (l2.TrimStart().StartsWith(GetDashChar()) || l2.TrimStart().StartsWith(GetAlternateDashChar())))
                {
                    return true;
                }
            }

            return false;
        }


        public bool IsDialog(List<string> lines, Paragraph p, Paragraph prev)
        {
            if (lines.Count < 2 || lines.Count > 3)
            {
                return false;
            }

            var l0 = HtmlUtil.RemoveHtmlTags(lines[0], true);
            var l1 = HtmlUtil.RemoveHtmlTags(lines[1], true);
            var noLineEnding = SkipLineEndingCheck || LanguageAutoDetect.IsLanguageWithoutPeriods(TwoLetterLanguageCode);

            if (lines.Count == 2)
            {
                if ((l0.HasSentenceEnding(TwoLetterLanguageCode) || noLineEnding) &&
                    (l1.TrimStart().StartsWith(GetDashChar()) || l1.TrimStart().StartsWith(GetAlternateDashChar())))
                {
                    return true;
                }

                // #14222: a dash at the start of both lines is a dialog even when the
                // first line has no sentence-ending punctuation. In DashSecondLine
                // styles the undashed + dashed shape (after FixDashes strips the
                // first dash) is a dialog too. A single trailing hyphen
                // ("-I was going-\n-to the store") is a continuation, not a new speaker.
                // Bullet lists keep their dashes: the both-dashed rule requires a
                // capitalized first word on line 0, so "- apples\n- oranges" is not
                // dialog, while the reporter's "- Bla, bla, bla\n- Yes, bla, bla" is.
                // Caseless scripts fall back to the clauses above, as on HEAD.
                // 3-line shapes are unchanged (NIT3, out of scope for #14222).
                if ((StartsWithDialogDash(l0) && StartsWithDialogDash(l1) && !EndsWithSingleHyphen(l0) &&
                     StartsWithCapitalizedWord(l0)) ||
                    IsSecondLineDialog(l0, l1))
                {
                    return true;
                }

                var prevEnding = prev == null ||
                    prev.Text.HasSentenceEnding(TwoLetterLanguageCode) ||
                    p.StartTime.TotalMilliseconds - prev.EndTime.TotalMilliseconds > 3000;
                if (prevEnding &&
                    (l0.StartsWith(GetDashChar()) || l0.StartsWith(GetAlternateDashChar())) &&
                    l0.HasSentenceEnding(TwoLetterLanguageCode))
                {
                    return true;
                }
            }

            if (lines.Count == 3)
            {
                var l2 = HtmlUtil.RemoveHtmlTags(lines[2], true);

                // - I'm fine today, but I would have
                // been better if I had a some candy.
                // - How are you?
                if (IsDialogThreeLinesTwoOne(l0, l1, l2))
                {
                    return true;
                }

                // - How are you?
                // - I'm fine today, but I would have
                // been better if I had a some candy.
                if (IsDialogThreeLinesOneTwo(l0, l1, l2))
                {
                    return true;
                }

                if ((l0.HasSentenceEnding(TwoLetterLanguageCode) || noLineEnding) &&
                    (l1.TrimStart().StartsWith(GetDashChar()) || l1.TrimStart().StartsWith(GetAlternateDashChar())) &&
                    (l1.HasSentenceEnding(TwoLetterLanguageCode) || noLineEnding) &&
                    (l2.TrimStart().StartsWith(GetDashChar()) || l2.TrimStart().StartsWith(GetAlternateDashChar())))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsDialogThreeLinesOneTwo(string l0, string l1, string l2)
        {
            return l0.HasSentenceEnding(TwoLetterLanguageCode) &&
                   (l1.TrimStart().StartsWith(GetDashChar()) || l1.TrimStart().StartsWith(GetAlternateDashChar())) &&
                   !l1.HasSentenceEnding(TwoLetterLanguageCode) &&
                   !(l2.TrimStart().StartsWith(GetDashChar()) || l2.TrimStart().StartsWith(GetAlternateDashChar()));
        }

        private bool IsDialogThreeLinesTwoOne(string l0, string l1, string l2)
        {
            return !l0.HasSentenceEnding(TwoLetterLanguageCode) &&
                   l1.HasSentenceEnding(TwoLetterLanguageCode) &&
                   !(l1.TrimStart().StartsWith(GetDashChar()) || l1.TrimStart().StartsWith(GetAlternateDashChar())) &&
                   (l2.TrimStart().StartsWith(GetDashChar()) || l2.TrimStart().StartsWith(GetAlternateDashChar()));
        }

        private string GetLineStartFromDashStyle(int lineIndex)
        {
            switch (DialogStyle)
            {
                case DialogType.DashBothLinesWithSpace:
                    return GetDashChar() + " ";
                case DialogType.DashBothLinesWithoutSpace:
                    return GetDashChar().ToString();
                case DialogType.DashSecondLineWithSpace:
                    return lineIndex == 0 ? string.Empty : GetDashChar() + " ";
                case DialogType.DashSecondLineWithoutSpace:
                    return lineIndex == 0 ? string.Empty : GetDashChar().ToString();
                default:
                    return string.Empty;
            }
        }
    }
}
