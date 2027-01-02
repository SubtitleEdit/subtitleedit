using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine
{
    public class OcrFixReplaceList2
    {
        private static readonly Regex RegExQuestion = new Regex(@"\S\?[A-ZÆØÅÄÖÉÈÀÙÂÊÎÔÛËÏa-zæøåäöéèàùâêîôûëï]", RegexOptions.Compiled);
        private static readonly Regex RegExIAndZero = new Regex(@"[a-zæøåöääöéèàùâêîôûëï][I1]", RegexOptions.Compiled);
        private static readonly Regex RegExTime1 = new Regex(@"[a-zæøåöääöéèàùâêîôûëï]0", RegexOptions.Compiled);
        private static readonly Regex RegExTime2 = new Regex(@"0[a-zæøåöääöéèàùâêîôûëï]", RegexOptions.Compiled);
        // Uppercase "C" was missing (the lowercase run is complete), so this hex bail-out did not
        // recognise e.g. "#0C0d" and the OCR fixer rewrote its "d" to "o".
        private static readonly Regex HexNumber = new Regex(@"^#?[\dABCDEFabcdef]+$", RegexOptions.Compiled);
        private static readonly Regex StartsAndEndsWithNumber = new Regex(@"^\d+.+\d$", RegexOptions.Compiled);

        public readonly Dictionary<string, string> WordReplaceList;
        // Values indicate whether the initial capital depends on the sentence position.
        private readonly Dictionary<string, bool> _imageMatcherWords = new();

        internal bool UsesSentenceCase(string word) => _imageMatcherWords.GetValueOrDefault(word);

        internal string FixImageMatcherWord(string word)
        {
            return _imageMatcherWords.ContainsKey(word) && WordReplaceList.TryGetValue(word, out var replacement)
                ? replacement : word;
        }

        public readonly Dictionary<string, string> PartialLineWordBoundaryReplaceList;
        private readonly Dictionary<string, string> _partialLineAlwaysReplaceList;
        private readonly Dictionary<string, string> _beginLineReplaceList;
        private readonly Dictionary<string, string> _endLineReplaceList;
        private readonly Dictionary<string, string> _wholeLineReplaceList;
        private readonly Dictionary<string, string> _partialWordAlwaysReplaceList;

        // A list of pairs, not a dictionary: the same OCR artifact can have several valid
        // readings (deu ships i->t and i->l, ii->tt and ii->ü), and the letter guesser wants
        // to try them all - each guess is only accepted after a dictionary/names check anyway.
        private readonly List<KeyValuePair<string, string>> _partialWordReplaceList;
        private readonly Dictionary<string, string> _regExList;
        private List<SpellCheckRegex> _regExSpellCheckList;
        private RegexEntry[]? _regexEntries;
        private readonly string _replaceListXmlFileName;

        // Every entry in these two lists used to cost a full substring scan of the line, for every
        // line: 322 PartialLines plus 145 BeginLines for English. The signature below rules most
        // of them out without touching the line again - see BigramSignature.
        private ReplaceEntry[]? _partialLineEntries;
        private ReplaceEntry[]? _beginLineEntries;

        private const string ReplaceListFileNamePostFix = "_OCRFixReplaceList.xml";
        private const string RegularExpressionsName = "RegularExpressions";
        private const string RemovedRegularExpressionsName = "RemovedRegularExpressions";
        private const string SpellCheckRegexName = "RegularExpressionsIfSpelledCorrectly";
        private const string RemovedSpellCheckRegexName = "RemovedRegularExpressionsIfSpelledCorrectly";
        private const string RegexElementName = "RegEx";

        // These are probed once per OCR'd word, so keep them off the per-call path:
        // the arrays used to be allocated inline and the Greek check re-concatenated the
        // file-name suffix and rescanned the whole path every time.
        private static readonly char[] Digits2To9 = { '2', '3', '4', '5', '6', '7', '8', '9' };
        private static readonly char[] Digits1To9 = { '1', '2', '3', '4', '5', '6', '7', '8', '9' };
        private readonly bool _isGreekReplaceList;

        public string ErrorMessage { get; set; }

        public OcrFixReplaceList2(string replaceListXmlFileName)
        {
            ErrorMessage = string.Empty;
            _replaceListXmlFileName = replaceListXmlFileName;
            // Compared on the file name, not the path: the old check looked for a hard-coded
            // "\\ell..." and so never matched on macOS or Linux, where the separator is "/".
            _isGreekReplaceList = !string.IsNullOrEmpty(replaceListXmlFileName) &&
                                  Path.GetFileName(replaceListXmlFileName).StartsWith("ell_", StringComparison.OrdinalIgnoreCase);
            WordReplaceList = new Dictionary<string, string>();
            PartialLineWordBoundaryReplaceList = new Dictionary<string, string>();
            _partialLineAlwaysReplaceList = new Dictionary<string, string>();
            _beginLineReplaceList = new Dictionary<string, string>();
            _endLineReplaceList = new Dictionary<string, string>();
            _wholeLineReplaceList = new Dictionary<string, string>();
            _partialWordAlwaysReplaceList = new Dictionary<string, string>();
            _partialWordReplaceList = new List<KeyValuePair<string, string>>();
            _regExList = new Dictionary<string, string>();

            var doc = LoadXmlReplaceListDocument();
            var userDoc = LoadXmlReplaceListUserDocument();

            WordReplaceList = LoadReplaceList(doc, "WholeWords", _imageMatcherWords);
            _partialWordAlwaysReplaceList = LoadReplaceList(doc, "PartialWordsAlways");
            _partialWordReplaceList = LoadReplaceListPairs(doc, "PartialWords");
            PartialLineWordBoundaryReplaceList = LoadReplaceList(doc, "PartialLines");
            _partialLineAlwaysReplaceList = LoadReplaceList(doc, "PartialLinesAlways");
            _beginLineReplaceList = LoadReplaceList(doc, "BeginLines");
            _endLineReplaceList = LoadReplaceList(doc, "EndLines");
            _wholeLineReplaceList = LoadReplaceList(doc, "WholeLines");
            _regExList = LoadRegExList(doc, "RegularExpressions");
            _regExSpellCheckList = LoadSpellCheckRegexes(doc, userDoc);

            foreach (var kp in LoadReplaceList(userDoc, "RemovedWholeWords"))
            {
                if (WordReplaceList.ContainsKey(kp.Key))
                {
                    WordReplaceList.Remove(kp.Key);
                    _imageMatcherWords.Remove(kp.Key);
                }
            }
            foreach (var kp in LoadReplaceList(userDoc, "WholeWords"))
            {
                if (!WordReplaceList.ContainsKey(kp.Key))
                {
                    WordReplaceList.Add(kp.Key, kp.Value);
                }
            }

            foreach (var kp in LoadReplaceList(userDoc, "RemovedPartialLines"))
            {
                if (PartialLineWordBoundaryReplaceList.ContainsKey(kp.Key))
                {
                    PartialLineWordBoundaryReplaceList.Remove(kp.Key);
                }
            }
            foreach (var kp in LoadReplaceList(userDoc, "PartialLines"))
            {
                if (!PartialLineWordBoundaryReplaceList.ContainsKey(kp.Key))
                {
                    PartialLineWordBoundaryReplaceList.Add(kp.Key, kp.Value);
                }
            }

            foreach (var kp in LoadReplaceList(userDoc, "RemovedPartialWords"))
            {
                _partialWordReplaceList.RemoveAll(p => p.Key == kp.Key);
            }
            foreach (var kp in LoadReplaceListPairs(userDoc, "PartialWords"))
            {
                if (!_partialWordReplaceList.Any(p => p.Key == kp.Key && p.Value == kp.Value))
                {
                    _partialWordReplaceList.Add(kp);
                }
            }

            foreach (var kp in LoadReplaceList(userDoc, "RemovedPartialWordsAlways"))
            {
                if (_partialWordAlwaysReplaceList.ContainsKey(kp.Key))
                {
                    _partialWordAlwaysReplaceList.Remove(kp.Key);
                }
            }
            foreach (var kp in LoadReplaceList(userDoc, "PartialWordsAlways"))
            {
                if (!_partialWordAlwaysReplaceList.ContainsKey(kp.Key))
                {
                    _partialWordAlwaysReplaceList.Add(kp.Key, kp.Value);
                }
            }

            foreach (var kp in LoadReplaceList(userDoc, "RemovedPartialLinesAlways"))
            {
                if (_partialLineAlwaysReplaceList.ContainsKey(kp.Key))
                {
                    _partialLineAlwaysReplaceList.Remove(kp.Key);
                }
            }
            foreach (var kp in LoadReplaceList(userDoc, "PartialLinesAlways"))
            {
                if (!_partialLineAlwaysReplaceList.ContainsKey(kp.Key))
                {
                    _partialLineAlwaysReplaceList.Add(kp.Key, kp.Value);
                }
            }

            foreach (var kp in LoadReplaceList(userDoc, "RemovedBeginLines"))
            {
                if (_beginLineReplaceList.ContainsKey(kp.Key))
                {
                    _beginLineReplaceList.Remove(kp.Key);
                }
            }
            foreach (var kp in LoadReplaceList(userDoc, "BeginLines"))
            {
                if (!_beginLineReplaceList.ContainsKey(kp.Key))
                {
                    _beginLineReplaceList.Add(kp.Key, kp.Value);
                }
            }

            foreach (var kp in LoadReplaceList(userDoc, "RemovedEndLines"))
            {
                if (_endLineReplaceList.ContainsKey(kp.Key))
                {
                    _endLineReplaceList.Remove(kp.Key);
                }
            }
            foreach (var kp in LoadReplaceList(userDoc, "EndLines"))
            {
                if (!_endLineReplaceList.ContainsKey(kp.Key))
                {
                    _endLineReplaceList.Add(kp.Key, kp.Value);
                }
            }

            foreach (var kp in LoadReplaceList(userDoc, "RemovedWholeLines"))
            {
                if (_wholeLineReplaceList.ContainsKey(kp.Key))
                {
                    _wholeLineReplaceList.Remove(kp.Key);
                }
            }
            foreach (var kp in LoadReplaceList(userDoc, "WholeLines"))
            {
                if (!_wholeLineReplaceList.ContainsKey(kp.Key))
                {
                    _wholeLineReplaceList.Add(kp.Key, kp.Value);
                }
            }

            // Removed after the user's own expressions are added, so a disabled user rule stays off too.
            foreach (var kp in LoadRegExList(userDoc, "RegularExpressions"))
            {
                if (!_regExList.ContainsKey(kp.Key))
                {
                    _regExList.Add(kp.Key, kp.Value);
                }
            }
            foreach (var kp in LoadRegExList(userDoc, RemovedRegularExpressionsName))
            {
                _regExList.Remove(kp.Key);
            }
        }

        /// <summary>
        /// The spell-checked expressions: the shipped ones, then the user's own (#16377: these were
        /// only read from the shipped list), minus the ones turned off in the user file.
        /// </summary>
        private static List<SpellCheckRegex> LoadSpellCheckRegexes(XmlDocument doc, XmlDocument userDoc)
        {
            var list = SpellCheckRegex.LoadRegExList(doc, SpellCheckRegexName);
            var finds = new HashSet<string>(list.Select(p => p.Find), StringComparer.Ordinal);
            foreach (var spellCheckRegex in SpellCheckRegex.LoadRegExList(userDoc, SpellCheckRegexName))
            {
                if (finds.Add(spellCheckRegex.Find))
                {
                    list.Add(spellCheckRegex);
                }
            }

            var removed = LoadFindAttributes(userDoc, RemovedSpellCheckRegexName);
            list.RemoveAll(p => removed.Contains(p.Find));
            return list;
        }

        private static HashSet<string> LoadFindAttributes(XmlDocument doc, string sectionName)
        {
            var finds = new HashSet<string>(StringComparer.Ordinal);
            var sections = doc.DocumentElement?.SelectNodes(sectionName);
            if (sections == null)
            {
                return finds;
            }

            foreach (XmlNode section in sections)
            {
                foreach (XmlNode item in section.ChildNodes)
                {
                    var find = item.Attributes?["find"]?.Value;
                    if (!string.IsNullOrEmpty(find))
                    {
                        finds.Add(find);
                    }
                }
            }

            return finds;
        }

        public static OcrFixReplaceList2 FromLanguageId(string languageId)
        {
            return new OcrFixReplaceList2(Path.Combine(SpellCheckConfig.DictionariesFolder(), languageId + ReplaceListFileNamePostFix));
        }

        /// <summary>The "_User" sibling of a replace-list file name.</summary>
        public static string GetUserFileName(string replaceListXmlFileName)
        {
            return Path.Combine(
                Path.GetDirectoryName(replaceListXmlFileName) ?? string.Empty,
                Path.GetFileNameWithoutExtension(replaceListXmlFileName) + "_User" + Path.GetExtension(replaceListXmlFileName));
        }

        private static Dictionary<string, string> LoadReplaceList(XmlDocument doc, string name, Dictionary<string, bool>? imageMatcherWords = null)
        {
            var list = new Dictionary<string, string>();
            if (!IsValidXmlDocument(doc, name))
            {
                return list;
            }

            // SelectNodes, not SelectSingleNode: several shipped lists contain more than one
            // section with the same name (often an empty placeholder first), and reading only
            // the first silently drops every entry in the others.
            var nodes = doc.DocumentElement?.SelectNodes(name);
            if (nodes == null)
            {
                return list;
            }

            foreach (XmlNode node in nodes)
            {
                foreach (XmlNode item in node.ChildNodes)
                {
                    if (!HasValidAttributes(item, false) || item.Attributes == null)
                    {
                        continue;
                    }

                    var to = item.Attributes["to"]?.Value;
                    var from = item.Attributes["from"]?.Value;
                    if (to != null && from != null && !list.ContainsKey(from))
                    {
                        list.Add(from, to);
                        if (imageMatcherWords != null && item.Attributes["imageMatcher"]?.Value == "true")
                        {
                            imageMatcherWords.Add(from, item.Attributes["sentenceCase"]?.Value == "true");
                        }
                    }
                }
            }

            return list;
        }

        private static List<KeyValuePair<string, string>> LoadReplaceListPairs(XmlDocument doc, string name)
        {
            var list = new List<KeyValuePair<string, string>>();
            if (!IsValidXmlDocument(doc, name))
            {
                return list;
            }

            // See LoadReplaceList: duplicate sections must all be read. fin/fra/hun/por/spa
            // ship an empty <PartialWords /> placeholder ahead of the real section.
            var nodes = doc.DocumentElement?.SelectNodes(name);
            if (nodes == null)
            {
                return list;
            }

            foreach (XmlNode node in nodes)
            {
                foreach (XmlNode item in node.ChildNodes)
                {
                    if (!HasValidAttributes(item, false) || item.Attributes == null)
                    {
                        continue;
                    }

                    var to = item.Attributes["to"]?.Value;
                    var from = item.Attributes["from"]?.Value;
                    if (to != null && from != null && !list.Any(p => p.Key == from && p.Value == to))
                    {
                        list.Add(new KeyValuePair<string, string>(from, to));
                    }
                }
            }

            return list;
        }

        private static Dictionary<string, string> LoadRegExList(XmlDocument doc, string name)
        {
            var list = new Dictionary<string, string>();
            if (!IsValidXmlDocument(doc, name))
            {
                return list;
            }

            // See LoadReplaceList: duplicate sections must all be read.
            var nodes = doc.DocumentElement?.SelectNodes(name);
            if (nodes == null)
            {
                return list;
            }

            foreach (XmlNode node in nodes)
            {
                foreach (XmlNode item in node.ChildNodes)
                {
                    if (!HasValidAttributes(item, true) || item.Attributes == null)
                    {
                        continue;
                    }

                    var to = item.Attributes["replaceWith"]?.Value;
                    var from = item.Attributes["find"]?.Value;
                    if (to != null && from != null && !list.ContainsKey(from))
                    {
                        list.Add(from, to);
                    }
                }
            }

            return list;
        }

        private static bool IsValidXmlDocument(XmlDocument doc, string elementName)
        {
            return doc.DocumentElement?.SelectSingleNode(elementName) != null;
        }

        private static bool HasValidAttributes(XmlNode node, bool isRegex)
        {
            if (node?.Attributes == null)
            {
                return false;
            }

            if (isRegex)
            {
                if (node.Attributes["find"] != null && node.Attributes["replaceWith"] != null)
                {
                    var find = node.Attributes["find"]?.Value;
                    if (string.IsNullOrEmpty(find))
                    {
                        return false;
                    }

                    return RegexUtils.IsValidRegex(find);
                }
            }
            else
            {
                if (node.Attributes["from"] != null && node.Attributes["to"] != null)
                {
                    var from = node.Attributes["from"]?.Value;
                    var to = node.Attributes["to"]?.Value;
                    if (from != null && to != null)
                    {
                        return (from != to);
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// A replace-list entry plus the signature bit of its first character pair, so a line that
        /// cannot possibly contain the key is recognised without searching it.
        /// </summary>
        private readonly struct ReplaceEntry
        {
            public readonly string From;
            public readonly string To;

            /// <summary>Signature bit of the key's first character pair, or -1 for one-char keys.</summary>
            public readonly int Bit;

            public ReplaceEntry(string from, string to)
            {
                From = from;
                To = to;
                Bit = from.Length >= 2 ? BigramSignature.BitIndex(from[0], from[1]) : -1;
            }
        }

        /// <summary>
        /// A 256 bit "which character pairs occur in this text" set. If a key's first character
        /// pair is missing from the text, the key cannot be a substring of it, so the key can be
        /// skipped - which keys actually get applied never changes, only how many are searched
        /// for. Collisions and one-char keys just fall through to the real search, so a false
        /// positive costs nothing but the scan that would have happened anyway.
        /// </summary>
        private readonly struct BigramSignature
        {
            private readonly ulong _w0;
            private readonly ulong _w1;
            private readonly ulong _w2;
            private readonly ulong _w3;

            private BigramSignature(ulong w0, ulong w1, ulong w2, ulong w3)
            {
                _w0 = w0;
                _w1 = w1;
                _w2 = w2;
                _w3 = w3;
            }

            public static int BitIndex(char a, char b)
            {
                var h = a * 31 + b;
                return (h ^ (h >> 8)) & 255;
            }

            public static BigramSignature FromText(string text)
            {
                ulong w0 = 0, w1 = 0, w2 = 0, w3 = 0;
                for (var i = 0; i + 1 < text.Length; i++)
                {
                    var bit = BitIndex(text[i], text[i + 1]);

                    // The shift count is masked to 6 bits, so 1UL << bit selects inside the word.
                    switch (bit >> 6)
                    {
                        case 0: w0 |= 1UL << bit; break;
                        case 1: w1 |= 1UL << bit; break;
                        case 2: w2 |= 1UL << bit; break;
                        default: w3 |= 1UL << bit; break;
                    }
                }

                return new BigramSignature(w0, w1, w2, w3);
            }

            public bool MayContain(int bit)
            {
                if (bit < 0)
                {
                    return true; // one-char key - nothing to rule out on
                }

                switch (bit >> 6)
                {
                    case 0: return (_w0 & (1UL << bit)) != 0;
                    case 1: return (_w1 & (1UL << bit)) != 0;
                    case 2: return (_w2 & (1UL << bit)) != 0;
                    default: return (_w3 & (1UL << bit)) != 0;
                }
            }
        }

        /// <summary>
        /// A "RegularExpressions" entry plus the signature bit of a literal every match must
        /// contain (-1 when none could be found), and the expression, compiled on first use.
        /// </summary>
        private sealed class RegexEntry
        {
            public readonly string Pattern;
            public readonly string Replacement;
            public readonly int Bit;
            public Regex? Regex;

            public RegexEntry(string pattern, string replacement)
            {
                Pattern = pattern;
                // "\n" in a replacement means a line break, as in Multiple replace (#16687).
                Replacement = RegexUtils.FixNewLine(replacement);
                var literal = GetRequiredLiteral(pattern);
                Bit = literal != null ? BigramSignature.BitIndex(literal[0], literal[1]) : -1;
            }
        }

        private RegexEntry[] GetRegexEntries()
        {
            var entries = _regexEntries;
            if (entries == null || entries.Length != _regExList.Count)
            {
                entries = new RegexEntry[_regExList.Count];
                var i = 0;
                foreach (var kv in _regExList)
                {
                    entries[i++] = new RegexEntry(kv.Key, kv.Value);
                }

                _regexEntries = entries;
            }

            return entries;
        }

        /// <summary>
        /// Returns the first run of at least two literal characters that every match of the
        /// (case-sensitive) pattern must contain, or null if there is none or the pattern uses
        /// anything this does not understand. Only top-level characters count: nothing inside a
        /// group, no character followed by "?", "*" or "{", and no pattern with a top-level "|".
        /// </summary>
        internal static string? GetRequiredLiteral(string pattern)
        {
            string? best = null;
            var run = new StringBuilder();
            var depth = 0;

            void EndRun()
            {
                if (best == null && run.Length >= 2)
                {
                    best = run.ToString();
                }

                run.Clear();
            }

            for (var i = 0; i < pattern.Length; i++)
            {
                var c = pattern[i];
                if (c == '\\')
                {
                    if (i + 1 >= pattern.Length)
                    {
                        return null;
                    }

                    var next = pattern[i + 1];
                    if (depth == 0)
                    {
                        EndRun();

                        // Anchors, classes and simple one-letter escapes are two characters
                        // long; the rest (\p{..}, \x41, \u0041, \k<..>, back-references) are not.
                        if (char.IsLetterOrDigit(next) && "bBAzZGsSdDwWntrfve".IndexOf(next) < 0)
                        {
                            return null;
                        }
                    }

                    i++;
                    continue;
                }

                if (c == '[')
                {
                    var j = i + 1;
                    if (j < pattern.Length && pattern[j] == '^')
                    {
                        j++;
                    }

                    if (j < pattern.Length && pattern[j] == ']')
                    {
                        j++;
                    }

                    while (j < pattern.Length && pattern[j] != ']')
                    {
                        if (pattern[j] == '\\')
                        {
                            j++;
                        }
                        else if (pattern[j] == '[')
                        {
                            return null; // class subtraction
                        }

                        j++;
                    }

                    if (j >= pattern.Length)
                    {
                        return null;
                    }

                    if (depth == 0)
                    {
                        EndRun();
                    }

                    i = j;
                    continue;
                }

                if (c == '(')
                {
                    if (depth == 0)
                    {
                        EndRun();
                    }

                    // Inline options like "(?i)" change how the rest of the pattern matches.
                    if (i + 2 < pattern.Length && pattern[i + 1] == '?' && "imnsx-".Contains(pattern[i + 2]))
                    {
                        return null;
                    }

                    depth++;
                    continue;
                }

                if (c == ')')
                {
                    depth--;
                    if (depth < 0)
                    {
                        return null;
                    }

                    continue;
                }

                if (depth > 0)
                {
                    continue;
                }

                switch (c)
                {
                    case '|':
                    case '{':
                        return null;
                    case '?':
                    case '*':
                        if (run.Length > 0)
                        {
                            run.Length--; // the character before is optional
                        }

                        EndRun();
                        break;
                    case '+':
                    case '.':
                    case '^':
                    case '$':
                    case ']':
                    case '}':
                        EndRun();
                        break;
                    default:
                        run.Append(c);
                        break;
                }
            }

            if (depth != 0)
            {
                return null;
            }

            EndRun();
            return best;
        }

        private static ReplaceEntry[] BuildEntries(Dictionary<string, string> list)
        {
            var entries = new ReplaceEntry[list.Count];
            var i = 0;
            foreach (var kv in list)
            {
                entries[i++] = new ReplaceEntry(kv.Key, kv.Value);
            }

            return entries;
        }

        private ReplaceEntry[] GetPartialLineEntries()
        {
            if (_partialLineEntries == null || _partialLineEntries.Length != PartialLineWordBoundaryReplaceList.Count)
            {
                _partialLineEntries = BuildEntries(PartialLineWordBoundaryReplaceList);
            }

            return _partialLineEntries;
        }

        private ReplaceEntry[] GetBeginLineEntries()
        {
            if (_beginLineEntries == null || _beginLineEntries.Length != _beginLineReplaceList.Count)
            {
                _beginLineEntries = BuildEntries(_beginLineReplaceList);
            }

            return _beginLineEntries;
        }

        /// <summary>
        /// Applies the line fixes. <paramref name="isKnownWord"/> lets the caller widen "known" beyond
        /// the Hunspell dictionary (names list, user dictionary); the spell-check-gated regexes used
        /// to consult the dictionary only, so words the user had added were still "corrected" (#16378).
        /// </summary>
        public string FixOcrErrorViaLineReplaceList(string input, Subtitle subtitle, int index, ISpellChecker spellCheckManager, List<string> wordsToIgnore, bool spelledOK, Func<string, bool>? isKnownWord = null)
        {
            // Whole fromLine - the dictionary's default comparer is the same ordinal equality
            // the old linear key scan used.
            if (_wholeLineReplaceList.TryGetValue(input, out var wholeLineTo))
            {
                return wholeLineTo;
            }

            var newText = input;
            var pre = string.Empty;
            if (newText.StartsWith("<i>", StringComparison.Ordinal))
            {
                pre += "<i>";
                newText = newText.Remove(0, 3);
            }
            while (newText.Length > 1 && @" -""['¶(".Contains(newText[0]))
            {
                pre += newText[0];
                newText = newText.Substring(1);
            }
            if (newText.StartsWith("<i>", StringComparison.Ordinal))
            {
                pre += "<i>";
                newText = newText.Remove(0, 3);
            }

            // begin fromLine
            var lines = newText.SplitToLines();
            var sb = new StringBuilder(input.Length + 2);
            var beginLineEntries = GetBeginLineEntries();
            foreach (var l in lines)
            {
                var s = l;
                var signature = BigramSignature.FromText(s);
                foreach (var entry in beginLineEntries)
                {
                    if (!signature.MayContain(entry.Bit))
                    {
                        continue;
                    }

                    var from = entry.From;
                    if (s.FastIndexOf(from) >= 0)
                    {
                        var with = entry.To;
                        if (s.StartsWith(from, StringComparison.Ordinal))
                        {
                            s = s.Remove(0, from.Length).Insert(0, with);
                        }
                        else if (s.Length > 1 && s[0] is '«' or '“' or '‘' && s.AsSpan(1).StartsWith(from, StringComparison.Ordinal))
                        {
                            s = s.Remove(1, from.Length).Insert(1, with);
                        }

                        s = s.Replace(". " + from, ". " + with);
                        s = s.Replace("! " + from, "! " + with);
                        s = s.Replace("? " + from, "? " + with);
                        s = s.Replace("؟ " + from, "؟ " + with);
                        if (s.StartsWith("\"" + from, StringComparison.Ordinal) && !from.StartsWith('"'))
                        {
                            s = s.Replace("\"" + from, "\"" + with);
                        }

                        // A replacement can introduce character pairs a later key needs, so the
                        // signature has to follow the line. Only reached when a key actually hit.
                        signature = BigramSignature.FromText(s);
                    }
                }
                sb.AppendLine(s);
            }
            newText = pre + sb.ToString().TrimEnd(Utilities.NewLineChars);

            var post = string.Empty;
            if (newText.EndsWith("</i>", StringComparison.Ordinal))
            {
                newText = newText.Remove(newText.Length - 4, 4);
                post = "</i>";
            }

            foreach (var kv in _endLineReplaceList)
            {
                var from = kv.Key;
                if (newText.EndsWith(from, StringComparison.Ordinal))
                {
                    var position = (newText.Length - from.Length);
                    var toText = kv.Value;

                    if (!SkipAddLineEnding(subtitle, from, toText, index))
                    {
                        newText = newText.Remove(position).Insert(position, toText);
                    }
                }
            }
            newText += post;

            var partialLineSignature = BigramSignature.FromText(newText);
            foreach (var entry in GetPartialLineEntries())
            {
                if (!partialLineSignature.MayContain(entry.Bit))
                {
                    continue;
                }

                if (newText.FastIndexOf(entry.From) >= 0)
                {
                    newText = ReplaceWord(newText, entry.From, entry.To);
                    partialLineSignature = BigramSignature.FromText(newText);
                }
            }

            foreach (var kv in _partialLineAlwaysReplaceList)
            {
                if (newText.FastIndexOf(kv.Key) >= 0)
                {
                    newText = newText.Replace(kv.Key, kv.Value);
                }
            }

            // Same idea as the partial lines above: hrv ships 1843 expressions, and every one of
            // them used to run over every line - and all of them were compiled on the first line.
            // Now an expression whose required literal cannot be in the line is skipped, and an
            // expression is only compiled the first time a line may match it.
            var regexSignature = BigramSignature.FromText(newText);
            foreach (var entry in GetRegexEntries())
            {
                if (!regexSignature.MayContain(entry.Bit))
                {
                    continue;
                }

                var regex = entry.Regex ??= new Regex(entry.Pattern, RegexOptions.Multiline | RegexOptions.Compiled);
                var replaced = regex.Replace(newText, entry.Replacement);
                if (!ReferenceEquals(replaced, newText))
                {
                    newText = replaced;
                    regexSignature = BigramSignature.FromText(newText);
                }
            }

            if (!spelledOK)
            {
                Func<string, bool> dictionaryWord = word => spellCheckManager.IsWordCorrect(word);
                var knownWord = isKnownWord ?? dictionaryWord;
                foreach (var spellCheckRegex in _regExSpellCheckList)
                {
                    if (spellCheckRegex.ImageMatcher)
                    {
                        continue;
                    }

                    // Only the "leave the word alone" test is widened by the caller. What the rule
                    // wants to write must still be a dictionary word, or a name or user word would
                    // also be enough to let a rewrite through.
                    var x = spellCheckRegex.Apply(
                        newText,
                        wordsToIgnore,
                        word => knownWord(word.TrimStart('[').TrimEnd(']')),
                        word => dictionaryWord(word.TrimStart('[').TrimEnd(']')));
                    if (x != newText)
                    {
                        newText = x;
                    }
                }
            }

            return newText;
        }

        // Only explicitly marked image-matcher rules may run before address protection.
        internal string FixImageMatcherAddress(string input, Func<string, bool> knownWord, Func<string, bool> dictionaryWord)
        {
            foreach (var rule in _regExSpellCheckList)
            {
                if (rule.ImageMatcher && rule.CapitalizeAfterPeriod)
                {
                    var result = rule.Apply(input, new List<string>(), knownWord, dictionaryWord);
                    if (result != input)
                    {
                        return result;
                    }
                }
            }

            return input;
        }

        private bool SkipAddLineEnding(Subtitle subtitle, string from, string toText, int index)
        {
            if (!toText.EndsWith('.') || from.EndsWith('.'))
            {
                return false;
            }

            var p = subtitle.GetParagraphOrDefault(index);
            var next = subtitle.GetParagraphOrDefault(index + 1);
            if (p == null || next == null)
            {
                return false;
            }

            if (next.StartTime.TotalMilliseconds - p.EndTime.TotalMilliseconds > 600)
            {
                return false;
            }

            var nextText = HtmlUtil.RemoveHtmlTags(next.Text, true);
            if (string.IsNullOrEmpty(nextText))
            {
                return false;
            }

            var firstLetter = nextText[0];
            if (char.IsLetter(firstLetter) && firstLetter == char.ToLowerInvariant(firstLetter))
            {
                return true;
            }

            return false;
        }

        private static void AddToGuessList(List<string> list, HashSet<string> seen, string guess)
        {
            if (string.IsNullOrEmpty(guess))
            {
                return;
            }

            // "seen" holds what "list" holds - a word with several replaceable letter pairs
            // makes thousands of guesses, and list.Contains compared each against all of them.
            if (seen.Add(guess))
            {
                list.Add(guess);
            }
        }

        public IEnumerable<string> CreateGuessesFromLetters(string word, string threeLetterIsoLanguageName)
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            // The guesses made before the current replace pair: list[0..previousGuessCount).
            // The list only grows at its end, so the count stands in for a copy of it.
            var previousGuessCount = 0;
            foreach (var kv in _partialWordReplaceList)
            {
                var letter = kv.Key;
                var replacement = kv.Value;
                var indexes = new List<int>();
                for (var i = 0; i <= word.Length - letter.Length; i++)
                {
                    if (word.AsSpan(i).StartsWith(letter, StringComparison.Ordinal))
                    {
                        if (i == word.Length - letter.Length && !replacement.Contains(' '))
                        {
                            var guess = word.Remove(i, letter.Length).Insert(i, replacement);
                            AddToGuessList(list, seen, guess);
                        }
                        else
                        {
                            indexes.Add(i);
                            var guess = word.Remove(i, letter.Length).Insert(i, replacement);
                            AddToGuessList(list, seen, guess);
                        }
                    }
                }

                if (indexes.Count > 1)
                {
                    if (!replacement.Contains(' '))
                    {
                        var multiGuess = word;
                        for (var i = indexes.Count - 1; i >= 0; i--)
                        {
                            var idx = indexes[i];
                            multiGuess = multiGuess.Remove(idx, letter.Length).Insert(idx, replacement);
                            AddToGuessList(list, seen, multiGuess);
                        }

                        AddToGuessList(list, seen, word.Replace(letter, replacement));
                    }
                }
                else if (indexes.Count > 0)
                {
                    AddToGuessList(list, seen, word.Replace(letter, replacement));
                }

                if (indexes.Count > 0)
                {
                    for (var i = indexes.Count - 1; i >= 0; i--)
                    {
                        var idx = indexes[i];
                        if (idx > 1 && idx < word.Length - 2)
                        {
                            var guess = word.Remove(idx, letter.Length).Insert(idx, replacement);
                            AddToGuessList(list, seen, guess);
                        }
                    }
                }

                for (var g = 0; g < previousGuessCount; g++)
                {
                    var previousGuess = list[g];
                    for (var i = 0; i <= previousGuess.Length - letter.Length; i++)
                    {
                        if (previousGuess.AsSpan(i).StartsWith(letter, StringComparison.Ordinal))
                        {
                            var guess = previousGuess.Remove(i, letter.Length).Insert(i, replacement);
                            AddToGuessList(list, seen, guess);
                        }
                    }
                }

                previousGuessCount = list.Count;
            }

            if (threeLetterIsoLanguageName != "dan" &&
                threeLetterIsoLanguageName != "eng" &&
                threeLetterIsoLanguageName != "swe")
            {
                return list;
            }

            // do not keep one letter consonants for languages like Danish, English, Swedish
            var results = new List<string>();
            foreach (var s in list)
            {
                var keep = true;
                var words = s.Split(' ');
                foreach (var w in words)
                {
                    if (w.Length == 1 && char.IsLetter(w[0]) && !"aeiouæøåöüäAEIOUÆØÅÖÜÄ".Contains(w))
                    {
                        keep = false;
                    }
                }
                if (keep)
                {
                    results.Add(s);
                }
            }

            return results;
        }

        public string FixCommonWordErrors(string input)
        {
            var word = input;
            if (Configuration.Settings.Tools.OcrFixUseHardcodedRules)
            {
                // A ligature may represent an OCR misread rather than its literal
                // expansion (Swedish sﬁäl -> stjäl). Try its exact spelling first.
                if (word.AsSpan().ContainsAnyInRange('ﬀ', 'ﬄ'))
                {
                    if (WordReplaceList.TryGetValue(word, out var exact))
                    {
                        return exact;
                    }

                    word = word.Replace("ﬀ", "ff");
                    word = word.Replace("ﬁ", "fi");
                    word = word.Replace("ﬂ", "fl");
                    word = word.Replace("ﬃ", "ffi");
                    word = word.Replace("ﬄ", "ffl");
                }

                if (!_isGreekReplaceList)
                {
                    word = word.Replace('ν', 'v'); // first 'v' is U+03BD GREEK SMALL LETTER NU
                }
                word = word.Replace('’', '\'');
                word = word.Replace('`', '\'');
                word = word.Replace('´', '\'');
                word = word.Replace('‘', '\'');
            }

            // An exact whole-word entry is more specific than the always-applied word parts, so it
            // wins: "IVl" -> "M" fixes "IVlust" but must not turn the medical "IVline" into "Mine".
            var wholeWord = StripAffixes(word, out var wholePre, out var wholePost);
            if (wholeWord.Length > 0 && GetReplaceWord(wholePre, wholeWord, wholePost, out var wholeWordResult))
            {
                return wholeWordResult;
            }

            //always replace list
            foreach (var kv in _partialWordAlwaysReplaceList)
            {
                word = word.Replace(kv.Key, kv.Value);
            }

            word = StripAffixes(word, out var pre, out var post);

            var preWordPost = pre + word + post;
            if (word.Length == 0)
            {
                return preWordPost;
            }

            if (word.Contains('?'))
            {
                var match = RegExQuestion.Match(word);
                if (match.Success)
                {
                    word = word.Insert(match.Index + 2, " ");
                }
            }

            if (GetReplaceWord(pre, word, post, out var res))
            {
                return res;
            }

            var oldWord = word;
            if (Configuration.Settings.Tools.OcrFixUseHardcodedRules)
            {
                // uppercase I or 1 inside lowercase fromWord (will be replaced by lowercase L)
                word = FixIor1InsideLowerCaseWord(word);

                // uppercase 0 inside lowercase fromWord (will be replaced by lowercase L)
                word = Fix0InsideLowerCaseWord(word);

                // uppercase I or 1 inside lowercase fromWord (will be replaced by lowercase L)
                word = FixIor1InsideLowerCaseWord(word);

                word = FixLowerCaseLInsideUpperCaseWord(word); // eg. SCARLETTl => SCARLETTI
            }


            if (oldWord != word)
            {
                // Retry fromWord replace list
                if (GetReplaceWord(pre, word, post, out var result))
                {
                    return result;
                }
            }

            return preWordPost;
        }

        private static string StripAffixes(string input, out string pre, out string post)
        {
            var word = input;
            pre = string.Empty;
            post = string.Empty;

            if (word.StartsWith("<i>", StringComparison.Ordinal))
            {
                pre += "<i>";
                word = word.Remove(0, 3);
            }
            while (word.Length > 2 && word.StartsWith(Environment.NewLine, StringComparison.Ordinal))
            {
                pre += Environment.NewLine;
                word = word.Substring(2);
            }
            while (word.Length > 1 && word[0] == '-')
            {
                pre += "-";
                word = word.Substring(1);
            }
            while (word.Length > 1 && word[0] == '.')
            {
                pre += ".";
                word = word.Substring(1);
            }
            while (word.Length > 1 && word[0] == '"')
            {
                pre += "\"";
                word = word.Substring(1);
            }
            if (word.Length > 1 && word[0] == '(')
            {
                pre += "(";
                word = word.Substring(1);
            }
            if (word.StartsWith("<i>", StringComparison.Ordinal))
            {
                pre += "<i>";
                word = word.Remove(0, 3);
            }

            while (word.Length > Environment.NewLine.Length && word.EndsWith(Environment.NewLine, StringComparison.Ordinal))
            {
                post = Environment.NewLine + post;
                word = word.Substring(0, word.Length - Environment.NewLine.Length);
            }
            if (word.EndsWith("</i>", StringComparison.Ordinal))
            {
                post = "</i>" + post;
                word = word.Remove(word.Length - 4, 4);
            }
            while (word.Length > 1 && "\".,!?؟،؛)]:;".Contains(word[word.Length - 1]))
            {
                post = word[word.Length - 1] + post;
                word = word.Substring(0, word.Length - 1);
            }
            if (word.EndsWith("</i>", StringComparison.Ordinal))
            {
                post = "</i>" + post;
                word = word.Remove(word.Length - 4, 4);
            }

            return word;
        }

        private bool GetReplaceWord(string pre, string word, string post, out string result)
        {
            if (string.IsNullOrEmpty(pre) && string.IsNullOrEmpty(post))
            {
                if (WordReplaceList.ContainsKey(word))
                {
                    result = WordReplaceList[word];
                    return true;
                }

                result = string.Empty;
                return false;
            }

            // One hash probe per candidate key, and each key built once. This runs for every
            // word of every OCR'd line, twice per word when the hardcoded rules retry.
            if (WordReplaceList.TryGetValue(pre + word + post, out var replacement))
            {
                result = replacement;
                return true;
            }

            if (WordReplaceList.TryGetValue(pre + word, out replacement))
            {
                result = replacement + post;
                return true;
            }

            if (WordReplaceList.TryGetValue(word + post, out replacement))
            {
                result = pre + replacement;
                return true;
            }

            if (WordReplaceList.TryGetValue(word, out replacement))
            {
                result = pre + replacement + post;
                return true;
            }

            result = string.Empty;
            return false;
        }

        public static string FixLowerCaseLInsideUpperCaseWord(string input)
        {
            var word = input;
            if (word.Length > 3)
            {
                var wordNoLowercaseL = word.RemoveChar('l');
                if (wordNoLowercaseL.ToUpperInvariant().Equals(wordNoLowercaseL, StringComparison.Ordinal))
                {
                    if (!word.Contains('<') && !word.Contains('>') && !word.Contains('\''))
                    {
                        word = word.Replace('l', 'I');
                    }
                }
            }

            return word;
        }

        public static string FixIor1InsideLowerCaseWord(string input)
        {
            var word = input;
            if (StartsAndEndsWithNumber.IsMatch(word))
            {
                return word;
            }

            if (word.Contains(Digits2To9))
            {
                return word;
            }

            if (HexNumber.IsMatch(word))
            {
                return word;
            }

            if (word.LastIndexOf('I') > 0 || word.LastIndexOf('1') > 0)
            {
                var match = RegExIAndZero.Match(word);
                while (match.Success)
                {
                    if (word[match.Index + 1] == 'I' || word[match.Index + 1] == '1')
                    {
                        // Keep the capital I of Mc/Mac names (McIntyre, MacIntosh)
                        var doFix = !(word[match.Index + 1] == 'I' && match.Index >= 1 && word.AsSpan(match.Index - 1).StartsWith("Mc", StringComparison.Ordinal));
                        if (word[match.Index + 1] == 'I' && match.Index >= 2 && word.AsSpan(match.Index - 2).StartsWith("Mac", StringComparison.Ordinal))
                        {
                            doFix = false;
                        }

                        if (doFix)
                        {
                            var oldText = word;
                            word = word.Substring(0, match.Index + 1) + "l";
                            if (match.Index + 2 < oldText.Length)
                            {
                                word += oldText.Substring(match.Index + 2);
                            }
                        }
                    }
                    match = RegExIAndZero.Match(word, match.Index + 1);
                }
            }
            return word;
        }

        public static string Fix0InsideLowerCaseWord(string input)
        {
            var word = input;
            if (StartsAndEndsWithNumber.IsMatch(word))
            {
                return word;
            }

            if (word.Contains(Digits1To9) ||
                word.EndsWith("a.m", StringComparison.Ordinal) ||
                word.EndsWith("p.m", StringComparison.Ordinal) ||
                word.EndsWith("am", StringComparison.Ordinal) ||
                word.EndsWith("pm", StringComparison.Ordinal))
            {
                return word;
            }

            if (HexNumber.IsMatch(word))
            {
                return word;
            }

            if (word.LastIndexOf('0') > 0)
            {
                var match = RegExTime1.Match(word);
                while (match.Success)
                {
                    if (word[match.Index + 1] == '0')
                    {
                        var oldText = word;
                        word = word.Substring(0, match.Index + 1) + "o";
                        if (match.Index + 2 < oldText.Length)
                        {
                            word += oldText.Substring(match.Index + 2);
                        }
                    }
                    match = RegExTime1.Match(word);
                }

                const string expectedDigits = "123456789";
                match = RegExTime2.Match(word);
                while (match.Success)
                {
                    if (word[match.Index] == '0')
                    {
                        if (match.Index == 0 || !expectedDigits.Contains(word[match.Index - 1]))
                        {
                            var oldText = word;
                            word = word.Substring(0, match.Index) + "o";
                            if (match.Index + 1 < oldText.Length)
                            {
                                word += oldText.Substring(match.Index + 1);
                            }
                        }
                    }
                    match = RegExTime2.Match(word, match.Index + 1);
                }
            }
            return word;
        }

        public bool RemoveWordOrPartial(string word)
        {
            if (PartialLineWordBoundaryReplaceList.ContainsKey(word))
            {
                if (DeletePartialLineFromWordList(word))
                {
                    PartialLineWordBoundaryReplaceList.Remove(word);
                    _partialLineEntries = null;
                    return true;
                }
                return false;
            }
            if (DeleteWordFromWordList(word))
            {
                if (WordReplaceList.ContainsKey(word))
                {
                    WordReplaceList.Remove(word);
                }
                return true;
            }
            return false;
        }

        private bool DeleteWordFromWordList(string fromWord)
        {
            const string replaceListName = "WholeWords";

            var doc = LoadXmlReplaceListDocument();
            var list = LoadReplaceList(doc, replaceListName);

            var userDoc = LoadXmlReplaceListUserDocument();
            var userList = LoadReplaceList(userDoc, replaceListName);

            return DeleteFromList(fromWord, userDoc, replaceListName, "Word", list, userList);
        }

        private bool DeletePartialLineFromWordList(string fromWord)
        {
            const string replaceListName = "PartialLines";

            var doc = LoadXmlReplaceListDocument();
            var list = LoadReplaceList(doc, replaceListName);

            var userDoc = LoadXmlReplaceListUserDocument();
            var userList = LoadReplaceList(userDoc, replaceListName);

            return DeleteFromList(fromWord, userDoc, replaceListName, "LinePart", list, userList);
        }

        private bool DeleteFromList(string word, XmlDocument userDoc, string replaceListName, string elementName, Dictionary<string, string> dictionary, Dictionary<string, string> userDictionary)
        {
            if (dictionary == null)
            {
                throw new ArgumentNullException(nameof(dictionary));
            }
            if (userDictionary == null)
            {
                throw new ArgumentNullException(nameof(userDictionary));
            }

            var removed = false;
            if (userDictionary.ContainsKey(word))
            {
                userDictionary.Remove(word);
                XmlNode? wholeWordsNode = userDoc.DocumentElement?.SelectSingleNode(replaceListName);
                if (wholeWordsNode != null)
                {
                    wholeWordsNode.RemoveAll();
                    foreach (var kvp in userDictionary)
                    {
                        XmlNode newNode = userDoc.CreateNode(XmlNodeType.Element, elementName, null);
                        XmlAttribute aFrom = userDoc.CreateAttribute("from");
                        XmlAttribute aTo = userDoc.CreateAttribute("to");
                        aFrom.InnerText = kvp.Key;
                        aTo.InnerText = kvp.Value;
                        if (newNode.Attributes != null)
                        {
                            newNode.Attributes.Append(aTo);
                            newNode.Attributes.Append(aFrom);
                            wholeWordsNode.AppendChild(newNode);
                        }
                    }
                    userDoc.Save(ReplaceListXmlFileNameUser);
                    removed = true;
                }
            }
            if (dictionary.ContainsKey(word))
            {
                XmlNode? wholeWordsNode = userDoc.DocumentElement?.SelectSingleNode("Removed" + replaceListName);
                if (wholeWordsNode != null)
                {
                    XmlNode newNode = userDoc.CreateNode(XmlNodeType.Element, elementName, null);
                    XmlAttribute aFrom = userDoc.CreateAttribute("from");
                    XmlAttribute aTo = userDoc.CreateAttribute("to");
                    aFrom.InnerText = word;
                    aTo.InnerText = string.Empty;
                    if (newNode.Attributes != null)
                    {
                        newNode.Attributes.Append(aTo);
                        newNode.Attributes.Append(aFrom);
                        wholeWordsNode.AppendChild(newNode);
                        userDoc.Save(ReplaceListXmlFileNameUser);
                        removed = true;
                    }
                }
            }
            return removed;
        }

        private XmlDocument LoadXmlReplaceListDocument()
        {
            const string xmlText = "<ReplaceList><WholeWords/><PartialLines/><BeginLines/><EndLines/><WholeLines/><RegularExpressions/></ReplaceList>";
            var doc = new XmlDocument();
            if (!string.IsNullOrEmpty(_replaceListXmlFileName) && File.Exists(_replaceListXmlFileName))
            {
                try
                {
                    LoadXmlFile(doc, _replaceListXmlFileName);
                }
                catch (Exception exception)
                {
                    doc.LoadXml(xmlText);
                    ErrorMessage = $"Unable to load ocr replace list {_replaceListXmlFileName}: " + exception.Message;
                }
            }
            else
            {
                doc.LoadXml(xmlText);
            }
            return doc;
        }

        /// <summary>
        /// Loads a replace list, also when a text editor saved it as ANSI instead of UTF-8 (#16377).
        /// A hand-made "_User" file with "¡" or "Á" in it then failed with "Invalid character in the
        /// given encoding" and was silently replaced by an empty list, so none of its rules ran.
        /// </summary>
        internal static void LoadXmlFile(XmlDocument doc, string fileName)
        {
            try
            {
                doc.Load(fileName);
                return;
            }
            catch (XmlException)
            {
                var bytes = File.ReadAllBytes(fileName);
                if (IsValidUtf8(bytes))
                {
                    throw; // A real XML error, not an encoding one.
                }

                // The declaration may still say encoding="utf-8" - LoadXml reads the already
                // decoded text and ignores it.
                doc.LoadXml(GetAnsiEncoding().GetString(bytes));
            }
        }

        private static bool IsValidUtf8(byte[] bytes)
        {
            try
            {
                _ = new UTF8Encoding(false, true).GetString(bytes);
                return true;
            }
            catch (DecoderFallbackException)
            {
                return false;
            }
        }

        private static Encoding GetAnsiEncoding()
        {
            try
            {
                return Encoding.GetEncoding(1252); // Needs the code pages provider (registered by the app).
            }
            catch
            {
                return Encoding.Latin1;
            }
        }

        private string ReplaceListXmlFileNameUser => GetUserFileName(_replaceListXmlFileName);

        private XmlDocument LoadXmlReplaceListUserDocument()
        {
            const string xmlText = "<ReplaceList><WholeWords/><PartialLines/><BeginLines/><EndLines/><WholeLines/><RegularExpressions/><RemovedWholeWords/><RemovedPartialLines/><RemovedBeginLines/><RemovedEndLines/><RemovedWholeLines/><RemovedRegularExpressions/></ReplaceList>";
            var doc = new XmlDocument();
            if (!string.IsNullOrEmpty(_replaceListXmlFileName) && File.Exists(ReplaceListXmlFileNameUser))
            {
                try
                {
                    LoadXmlFile(doc, ReplaceListXmlFileNameUser);
                }
                catch (Exception exception)
                {
                    doc.LoadXml(xmlText);
                    ErrorMessage = $"Unable to load ocr replace list {ReplaceListXmlFileNameUser}: " + exception.Message;
                }
            }
            else
            {
                doc.LoadXml(xmlText);
            }
            return doc;
        }

        public bool AddWordOrPartial(string fromWord, string toWord)
        {
            if (fromWord.Contains(' '))
            {
                if (SavePartialLineToWordList(fromWord, toWord))
                {
                    if (!PartialLineWordBoundaryReplaceList.ContainsKey(fromWord))
                    {
                        PartialLineWordBoundaryReplaceList.Add(fromWord, toWord);
                        _partialLineEntries = null;
                    }
                    return true;
                }
                return false;
            }

            if (SaveWordToWordList(fromWord, toWord))
            {
                if (!WordReplaceList.ContainsKey(fromWord))
                {
                    WordReplaceList.Add(fromWord, toWord);
                }
                return true;
            }

            return false;
        }

        private bool SaveWordToWordList(string fromWord, string toWord)
        {
            const string replaceListName = "WholeWords";

            var userDoc = LoadXmlReplaceListUserDocument();
            var userList = LoadReplaceList(userDoc, replaceListName);

            return SaveToList(fromWord, toWord, userDoc, replaceListName, "Word", userList);
        }

        private bool SavePartialLineToWordList(string fromWord, string toWord)
        {
            const string replaceListName = "PartialLines";

            var userDoc = LoadXmlReplaceListUserDocument();
            var userList = LoadReplaceList(userDoc, replaceListName);

            return SaveToList(fromWord, toWord, userDoc, replaceListName, "LinePart", userList);
        }

        private bool SaveToList(string fromWord, string toWord, XmlDocument userDoc, string replaceListName, string elementName, Dictionary<string, string> userDictionary)
        {
            if (userDictionary == null)
            {
                throw new ArgumentNullException(nameof(userDictionary));
            }

            if (userDictionary.ContainsKey(fromWord))
            {
                return false;
            }

            userDictionary.Add(fromWord, toWord);
            XmlNode? wholeWordsNode = userDoc.DocumentElement?.SelectSingleNode(replaceListName);

            if (wholeWordsNode == null)
            {
                wholeWordsNode = userDoc.CreateElement(replaceListName);
                userDoc.DocumentElement?.AppendChild(wholeWordsNode);
            }

            XmlNode newNode = userDoc.CreateNode(XmlNodeType.Element, elementName, null);
            XmlAttribute aFrom = userDoc.CreateAttribute("from");
            XmlAttribute aTo = userDoc.CreateAttribute("to");
            aTo.InnerText = toWord;
            aFrom.InnerText = fromWord;
            if (newNode.Attributes != null)
            {
                newNode.Attributes.Append(aFrom);
                newNode.Attributes.Append(aTo);
                wholeWordsNode.AppendChild(newNode);
                userDoc.Save(ReplaceListXmlFileNameUser);
            }

            return true;
        }

        /// <summary>
        /// The shipped and the user's own regular expressions, in file order (shipped first): the plain
        /// ones, then the spell-checked ones. A rule is disabled when its pattern is listed under
        /// "RemovedRegularExpressions" (or "RemovedRegularExpressionsIfSpelledCorrectly") in the user file.
        /// </summary>
        public List<OcrFixRegexRule> GetRegexRules()
        {
            var doc = LoadXmlReplaceListDocument();
            var userDoc = LoadXmlReplaceListUserDocument();
            var builtIn = LoadRegExList(doc, RegularExpressionsName);
            var user = LoadRegExList(userDoc, RegularExpressionsName);
            var removed = LoadRegExList(userDoc, RemovedRegularExpressionsName);

            var rules = new List<OcrFixRegexRule>(builtIn.Count + user.Count);
            foreach (var kp in builtIn)
            {
                rules.Add(new OcrFixRegexRule(kp.Key, kp.Value, false, !removed.ContainsKey(kp.Key)));
            }

            foreach (var kp in user)
            {
                if (!builtIn.ContainsKey(kp.Key))
                {
                    rules.Add(new OcrFixRegexRule(kp.Key, kp.Value, true, !removed.ContainsKey(kp.Key)));
                }
            }

            var removedSpellCheck = LoadFindAttributes(userDoc, RemovedSpellCheckRegexName);
            var spellCheckFinds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (sourceDoc, isUser) in new[] { (doc, false), (userDoc, true) })
            {
                foreach (var r in SpellCheckRegex.LoadRegExList(sourceDoc, SpellCheckRegexName))
                {
                    if (spellCheckFinds.Add(r.Find))
                    {
                        rules.Add(new OcrFixRegexRule(r.Find, r.ReplaceWith, isUser, !removedSpellCheck.Contains(r.Find),
                            r.SpellCheckWord, r.ReplaceAllFrom, r.ReplaceAllTo, r.CapitalizeAfterPeriod));
                    }
                }
            }

            return rules;
        }

        private static string SectionName(bool isSpellChecked) => isSpellChecked ? SpellCheckRegexName : RegularExpressionsName;

        private static string RemovedSectionName(bool isSpellChecked) => isSpellChecked ? RemovedSpellCheckRegexName : RemovedRegularExpressionsName;

        private bool Exists(string find, bool isSpellChecked) =>
            GetRegexRules().Exists(r => r.Find == find && r.IsSpellChecked == isSpellChecked);

        public bool SetRegexRuleEnabled(string find, string replaceWith, bool enabled)
        {
            return SetRegexRulesEnabled(new[] { new KeyValuePair<string, string>(find, replaceWith) }, enabled);
        }

        /// <summary>Enables or disables several plain rules (find -> replace with) with one write of the user file.</summary>
        public bool SetRegexRulesEnabled(IReadOnlyCollection<KeyValuePair<string, string>> rules, bool enabled)
        {
            return SetRegexRulesEnabled(rules.Select(p => new OcrFixRegexRule(p.Key, p.Value, false, !enabled)).ToList(), enabled);
        }

        /// <summary>Enables or disables several rules, plain or spell-checked, with one write of the user file.</summary>
        public bool SetRegexRulesEnabled(IReadOnlyCollection<OcrFixRegexRule> rules, bool enabled)
        {
            var userDoc = LoadXmlReplaceListUserDocument();
            foreach (var rule in rules)
            {
                if (string.IsNullOrEmpty(rule.Find))
                {
                    continue;
                }

                var removedSection = RemovedSectionName(rule.IsSpellChecked);
                RemoveRegexNodes(userDoc, removedSection, rule.Find);
                if (!enabled)
                {
                    AppendRegexNode(userDoc, removedSection, rule.Find, rule.ReplaceWith, rule.SpellCheck);
                }
            }

            if (!SaveUserDocument(userDoc))
            {
                return false;
            }

            foreach (var rule in rules.Where(r => !r.IsSpellChecked))
            {
                if (enabled)
                {
                    _regExList[rule.Find] = rule.ReplaceWith;
                }
                else
                {
                    _regExList.Remove(rule.Find);
                }
            }

            _regexEntries = null;
            ReloadSpellCheckRegexes(userDoc);
            return true;
        }

        private void ReloadSpellCheckRegexes(XmlDocument userDoc)
        {
            _regExSpellCheckList = LoadSpellCheckRegexes(LoadXmlReplaceListDocument(), userDoc);
        }

        /// <summary>
        /// Adds a user regular expression; false if the pattern is invalid or already listed. With a
        /// <paramref name="spellCheck"/> word (e.g. "$1") it is a spell-checked rule.
        /// </summary>
        public bool AddRegexRule(string find, string replaceWith, string spellCheck = "")
        {
            spellCheck ??= string.Empty;
            var isSpellChecked = spellCheck.Length > 0;
            if (!RegexUtils.IsValidRegex(find) || Exists(find, isSpellChecked))
            {
                return false;
            }

            var userDoc = LoadXmlReplaceListUserDocument();
            RemoveRegexNodes(userDoc, RemovedSectionName(isSpellChecked), find);
            AppendRegexNode(userDoc, SectionName(isSpellChecked), find, replaceWith, spellCheck);
            if (!SaveUserDocument(userDoc))
            {
                return false;
            }

            if (isSpellChecked)
            {
                ReloadSpellCheckRegexes(userDoc);
            }
            else
            {
                _regExList[find] = replaceWith;
                _regexEntries = null;
            }

            return true;
        }

        /// <summary>Changes a plain user regular expression in place, keeping its position and enabled state.</summary>
        public bool UpdateUserRegexRule(string oldFind, string newFind, string replaceWith)
        {
            return UpdateUserRegexRule(oldFind, false, newFind, replaceWith, string.Empty);
        }

        /// <summary>
        /// Changes a user regular expression in place, keeping its position and enabled state. When the
        /// spell check word is added or cleared, the rule moves to the other section (at its end).
        /// </summary>
        public bool UpdateUserRegexRule(string oldFind, bool oldIsSpellChecked, string newFind, string replaceWith, string spellCheck)
        {
            spellCheck ??= string.Empty;
            var isSpellChecked = spellCheck.Length > 0;
            if (!RegexUtils.IsValidRegex(newFind) ||
                ((newFind != oldFind || isSpellChecked != oldIsSpellChecked) && Exists(newFind, isSpellChecked)))
            {
                return false;
            }

            var userDoc = LoadXmlReplaceListUserDocument();
            var wasEnabled = true;
            var updated = false;
            if (isSpellChecked == oldIsSpellChecked)
            {
                foreach (var sectionName in new[] { SectionName(isSpellChecked), RemovedSectionName(isSpellChecked) })
                {
                    foreach (var element in FindRegexElements(userDoc, sectionName, oldFind))
                    {
                        element.SetAttribute("find", newFind);
                        element.SetAttribute("replaceWith", replaceWith);
                        if (isSpellChecked)
                        {
                            element.SetAttribute("spellCheck", spellCheck);
                        }

                        if (sectionName == SectionName(isSpellChecked))
                        {
                            updated = true;
                        }
                        else
                        {
                            wasEnabled = false;
                        }
                    }
                }
            }
            else
            {
                updated = RemoveRegexNodes(userDoc, SectionName(oldIsSpellChecked), oldFind);
                wasEnabled = !RemoveRegexNodes(userDoc, RemovedSectionName(oldIsSpellChecked), oldFind);
                if (updated)
                {
                    AppendRegexNode(userDoc, SectionName(isSpellChecked), newFind, replaceWith, spellCheck);
                    if (!wasEnabled)
                    {
                        AppendRegexNode(userDoc, RemovedSectionName(isSpellChecked), newFind, replaceWith, spellCheck);
                    }
                }
            }

            if (!updated || !SaveUserDocument(userDoc))
            {
                return false;
            }

            if (!oldIsSpellChecked)
            {
                _regExList.Remove(oldFind);
            }

            if (!isSpellChecked && wasEnabled)
            {
                _regExList[newFind] = replaceWith;
            }

            _regexEntries = null;
            ReloadSpellCheckRegexes(userDoc);
            return true;
        }

        /// <summary>Deletes a user regular expression - shipped ones can only be disabled.</summary>
        public bool RemoveUserRegexRule(string find, bool isSpellChecked = false)
        {
            var userDoc = LoadXmlReplaceListUserDocument();
            if (!RemoveRegexNodes(userDoc, SectionName(isSpellChecked), find))
            {
                return false;
            }

            RemoveRegexNodes(userDoc, RemovedSectionName(isSpellChecked), find);
            if (!SaveUserDocument(userDoc))
            {
                return false;
            }

            if (isSpellChecked)
            {
                ReloadSpellCheckRegexes(userDoc);
            }
            else if (!LoadRegExList(LoadXmlReplaceListDocument(), RegularExpressionsName).ContainsKey(find))
            {
                _regExList.Remove(find);
                _regexEntries = null;
            }

            return true;
        }

        private static List<XmlElement> FindRegexElements(XmlDocument doc, string sectionName, string find)
        {
            var result = new List<XmlElement>();
            var sections = doc.DocumentElement?.SelectNodes(sectionName);
            if (sections == null)
            {
                return result;
            }

            foreach (XmlNode section in sections)
            {
                foreach (XmlNode item in section.ChildNodes)
                {
                    if (item is XmlElement element && element.GetAttribute("find") == find)
                    {
                        result.Add(element);
                    }
                }
            }

            return result;
        }

        private static bool RemoveRegexNodes(XmlDocument doc, string sectionName, string find)
        {
            var matches = FindRegexElements(doc, sectionName, find);
            foreach (var item in matches)
            {
                item.ParentNode?.RemoveChild(item);
            }

            return matches.Count > 0;
        }

        private static void AppendRegexNode(XmlDocument doc, string sectionName, string find, string replaceWith, string spellCheck = "")
        {
            var root = doc.DocumentElement;
            if (root == null)
            {
                return;
            }

            var section = root.SelectSingleNode(sectionName);
            if (section == null)
            {
                section = doc.CreateElement(sectionName);
                root.AppendChild(section);
            }

            var node = doc.CreateElement(RegexElementName);
            node.SetAttribute("find", find);
            if (!string.IsNullOrEmpty(spellCheck))
            {
                node.SetAttribute("spellCheck", spellCheck);
            }

            node.SetAttribute("replaceWith", replaceWith);
            section.AppendChild(node);
        }

        private bool SaveUserDocument(XmlDocument userDoc)
        {
            if (string.IsNullOrEmpty(_replaceListXmlFileName))
            {
                return false;
            }

            try
            {
                userDoc.Save(ReplaceListXmlFileNameUser);
                return true;
            }
            catch (Exception exception)
            {
                ErrorMessage = $"Unable to save ocr replace list {ReplaceListXmlFileNameUser}: " + exception.Message;
                return false;
            }
        }

        private static readonly SearchValues<char> WordSeparatorChars =SearchValues.Create(@" ¡¿<>-""”“()[]'‘`´¶♪¿¡.…—!?,:;/");

        public static string ReplaceWord(string text, string word, string newWord)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(word))
            {
                return text;
            }

            var sb = new StringBuilder(text.Length);
            if (text.Contains(word))
            {
                var appendFrom = 0;
                for (var i = 0; i < text.Length; i++)
                {
                    // AsSpan instead of Substring - the old code copied the whole tail of the
                    // line for every position where the first character matched.
                    if (text[i] == word[0] && i >= appendFrom && text.AsSpan(i).StartsWith(word, StringComparison.Ordinal))
                    {
                        var startOk = i == 0;
                        if (!startOk)
                        {
                            var prevChar = text[i - 1];
                            startOk = char.IsPunctuation(prevChar) || char.IsWhiteSpace(prevChar) || WordSeparatorChars.Contains(prevChar);
                        }
                        if (!startOk && word.StartsWith(' '))
                        {
                            startOk = true;
                        }
                        if (startOk)
                        {
                            var endOk = i + word.Length == text.Length;
                            if (!endOk)
                            {
                                var nextChar = text[i + word.Length];
                                endOk = char.IsPunctuation(nextChar) || char.IsWhiteSpace(nextChar) || WordSeparatorChars.Contains(nextChar);
                            }
                            if (!endOk)
                            {
                                endOk = newWord.EndsWith(' ');
                            }
                            if (endOk)
                            {
                                sb.Append(newWord);
                                appendFrom = i + word.Length;
                            }
                        }
                    }
                    if (i >= appendFrom)
                    {
                        sb.Append(text[i]);
                    }
                }
            }
            return sb.ToString();
        }
    }
}
