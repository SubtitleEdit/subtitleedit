using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Nikse.SubtitleEdit.Core.Common
{
    public static class CsvUtil
    {
        internal static string TsvTextField(string text)
        {
            var field = string.Join(" ", text.SplitToLines()).Replace('\t', ' ');
            return field.Contains('"') ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;
        }

        public static List<List<string>> CsvSplitLines(List<string> lines, char separator)
        {
            return new List<List<string>>(CsvSplitLinesLazy(lines, separator));
        }

        /// <summary>
        /// Same rows as <see cref="CsvSplitLines"/>, produced one at a time, so a reader that
        /// gives up after a few bad rows does not split the rest of a large file first.
        /// </summary>
        public static IEnumerable<List<string>> CsvSplitLinesLazy(IEnumerable<string> lines, char separator)
        {
            var continuation = false;
            var lineResult = new List<string>();
            foreach (var line in lines)
            {
                if (!continuation)
                {
                    var parts = CsvSplit(line, false, out var con, separator);
                    continuation = con;

                    lineResult.AddRange(parts);

                    if (!continuation)
                    {
                        yield return lineResult;
                        lineResult = new List<string>();
                    }
                }
                else
                {
                    var parts = CsvSplit(line, true, out var con, separator).ToList();
                    continuation = con;

                    if (parts.Count > 0)
                    {
                        if (lineResult.Count > 0)
                        {
                            lineResult[lineResult.Count - 1] += Environment.NewLine + parts[0];
                        }
                        else
                        {
                            lineResult.Add(parts[0]);
                        }

                        parts.RemoveAt(0);
                        lineResult.AddRange(parts);
                    }

                    if (!continuation)
                    {
                        yield return lineResult;
                        lineResult = new List<string>();
                    }
                }
            }

            if (lineResult.Count > 0)
            {
                yield return lineResult;
            }

        }

        public static string[] CsvSplit(string line, bool quoteOn, out bool continuation, char separator = ',')
        {
            var lines = new List<string>();
            // A continuation line resumes inside the field the previous line left open, so it
            // starts "in a string" too. Starting at false handed the first character of such a
            // line to the not-in-a-string branches below: a line beginning with the closing
            // quote appended it as literal text and never closed the field (swallowing the rest
            // of the file), and a line beginning with the separator split a field that is
            // inside quotes.
            var stringOn = quoteOn;
            var item = new StringBuilder();
            var sawSeparator = false;
            var index = 0;
            while (index < line.Length)
            {
                var ch = line[index];
                char? next = null;
                if (index < line.Length - 1)
                {
                    next = line[index + 1];
                }

                if (stringOn)
                {
                    switch (ch)
                    {
                        // Any separator, not just comma/semicolon/tab: the import window's
                        // detection also picks '|', and an unhandled separator left the whole
                        // row in the first field with every other column empty.
                        case var _ when !quoteOn && ch == separator:
                            lines.Add(item.ToString());
                            item.Clear();
                            sawSeparator = true;
                            index++;
                            stringOn = false;
                            continue;
                        case '"' when !quoteOn:
                            item.Append(ch);
                            index++;
                            continue;
                        case '"':
                            {
                                if (next == '"')
                                {
                                    item.Append(ch);
                                    index++;
                                }
                                else
                                {
                                    quoteOn = false;
                                }

                                index++;
                                continue;
                            }
                        default:
                            item.Append(ch);
                            break;
                    }
                }
                else if (ch == '"' && !quoteOn)
                {
                    stringOn = true;
                    quoteOn = true;
                    index++;
                    continue;
                }
                else if (ch == separator)
                {
                    lines.Add(item.ToString());
                    item.Clear();
                    sawSeparator = true;
                    index++;
                    continue;
                }
                else
                {
                    item.Append(ch);
                    stringOn = true;
                    index++;
                    continue;
                }

                index++;
            }

            // "sawSeparator" keeps a trailing empty field: "a," is two columns, the second one
            // empty, and dropping it made every row that ends on an empty column one field short.
            // A line with no separator and no content stays zero fields, as before.
            if (item.Length > 0 || sawSeparator)
            {
                lines.Add(item.ToString());
            }

            continuation = quoteOn;

            return lines.ToArray();
        }
    }
}
