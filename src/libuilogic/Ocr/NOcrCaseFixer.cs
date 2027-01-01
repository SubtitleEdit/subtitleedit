namespace Nikse.SubtitleEdit.UiLogic.Ocr;

public class NOcrCaseFixer : INOcrCaseFixer
{
    /// <summary>
    /// Cyrillic letters whose lowercase is a smaller copy of the uppercase in the usual subtitle
    /// fonts, as lowercase/uppercase pairs. "д", "у", "ц" and "щ" have a descender, so their case
    /// shows in the height above the baseline, not in the whole height.
    /// </summary>
    public const string CyrillicCaseTwins = "вВгГдДжЖзЗиИкКлЛмМнНоОпПсСтТуУхХцЦчЧшШщЩъЪыЫьЬэЭюЮяЯєЄѕЅљЉњЊџЏ";

    private static readonly HashSet<string> UppercaseLikeLowercase = new() { "V", "W", "U", "S", "Z", "O", "X", "Ø", "C" };
    private static readonly HashSet<string> LowercaseLikeUppercase = new() { "v", "w", "u", "s", "z", "o", "x", "ø", "c" };
    private static readonly HashSet<string> UppercaseWithAccent = new() { "Č", "Š", "Ž", "Ś", "Ż", "Ö", "Ü", "Ú", "Ï", "Í", "Ç", "Ì", "Ò", "Ù", "Ó", "Ô", "Û", "Й" };
    private static readonly HashSet<string> LowercaseWithAccent = new() { "č", "š", "ž", "ś", "ż", "ö", "ü", "ú", "ï", "í", "ç", "ì", "ò", "ù", "ó", "ô", "û", "й" };

    private long _ocrLowercaseHeightsTotal;
    private int _ocrLowercaseHeightsTotalCount;
    private long _ocrUppercaseHeightsTotal;
    private int _ocrUppercaseHeightsTotalCount;

    // Heights above the baseline of x-height and cap-height reference letters.
    private long _xHeightTotal;
    private int _xHeightCount;
    private long _capHeightTotal;
    private int _capHeightCount;

    public bool HasWarmedUp { get; set; }

    /// <summary>Use local letter heights to resolve case in titles, credits and short captions.</summary>
    public static void FixUppercaseWords(List<NOcrChar> matches, IReadOnlySet<ImageSplitterItem2>? manualEntries = null)
    {
        var start = 0;
        while (start < matches.Count)
        {
            var end = start;
            var capitals = 0;
            var eligible = true;
            var minHeight = int.MaxValue;
            var maxHeight = 0;
            while (end < matches.Count && matches[end].Text is [var letter] && char.IsLetter(letter))
            {
                var glyph = matches[end++];
                // Respect characters entered for this occurrence in the OCR window.
                if (glyph.ImageSplitterItem is { } item && manualEntries?.Contains(item) == true)
                {
                    eligible = false;
                }
                else if (letter == 'I' && end >= start + 3 && end < matches.Count &&
                         matches[end - 2].Text is "a" or "e" or "i" or "o" or "u" &&
                         matches[end].Text is "d" or "k" or "l" &&
                         glyph.ImageSplitterItem is { HeightAboveBaseline: >= 10 })
                {
                    // A tall stroke inside a lowercase cluster, as in shouId, taIk or TeIl.
                    glyph.Text = "l";
                    eligible = false;
                }
                else if (letter == 'Y' && glyph.ImageSplitterItem is { Baseline: >= 12 and var baseline, NikseBitmap: { } bitmap } y &&
                         y.Top * 6 >= baseline && y.Top + bitmap.Height - baseline >= Math.Max(3, baseline / 7))
                {
                    // In small DVD fonts a lowercase y can be as tall as Y,
                    // but its fork starts lower and its tail passes the baseline.
                    glyph.Text = "y";
                    eligible = false;
                }
                else if (UppercaseLikeLowercase.Contains(glyph.Text) && HasLocalXHeight(end - 1))
                {
                    glyph.Text = glyph.Text.ToLowerInvariant();
                    eligible = false;
                }
                else if (letter == 'P' && IsLowercaseP(end - 1))
                {
                    glyph.Text = "p";
                    eligible = false;
                }
                else if (letter is 'Í' or 'Ó' && end - start >= 2 &&
                         glyph.ImageSplitterItem?.HeightAboveBaseline is >= 15 and var accentedHeight &&
                         matches[end - 2].ImageSplitterItem?.HeightAboveBaseline is > 0 and var previousHeight)
                {
                    // Before the track has supplied reference heights, compare
                    // the accent in Allí or Irónico with the preceding letter.
                    var previous = matches[end - 2].Text;
                    if (previous is "l" or "b" or "d" or "h" && Math.Abs(accentedHeight - previousHeight) <= 2 ||
                        previous is "a" or "e" or "m" or "n" or "r" && previousHeight >= accentedHeight * 0.7 && previousHeight < accentedHeight)
                    {
                        glyph.Text = glyph.Text.ToLowerInvariant();
                    }
                }

                // The accent on É extends above the cap height in SPÉCIMEN.
                // Use the other letters to establish the common height.
                if (letter == 'É')
                {
                    continue;
                }

                var height = glyph.ImageSplitterItem?.HeightAboveBaseline ?? 0;
                minHeight = Math.Min(minHeight, height);
                maxHeight = Math.Max(maxHeight, height);
                if (letter is >= 'A' and <= 'Z' and not 'I')
                {
                    capitals++;
                }
                else if (letter is not ('l' or 'I' or 'y') && !LowercaseLikeUppercase.Contains(glyph.Text))
                {
                    // Mixed case, accented or non-Latin word. Leave it intact.
                    eligible = false;
                }
            }

            // The matcher sees raw O/U/W before the case pass makes them
            // lowercase. Recheck a final stroke or pair in Roll, painful and
            // prowl once the preceding letter's size and case are known.
            if (end - start >= 3 && matches[end - 1].Text == "I" &&
                (end == matches.Count || IsBoundary(matches[end].Text)))
            {
                var first = matches[end - 2].Text is "I" or "l" ? end - 2 : end - 1;
                if (matches[first - 1].Text is "o" or "u" or "w" &&
                    matches[first - 1].ImageSplitterItem?.HeightAboveBaseline is > 0 and var body &&
                    matches[end - 1].ImageSplitterItem?.HeightAboveBaseline >= body * 1.15)
                {
                    for (var i = first; i < end; i++)
                    {
                        if (matches[i].ImageSplitterItem is { } stroke && manualEntries?.Contains(stroke) != true)
                        {
                            matches[i].Text = "l";
                        }
                    }
                }
            }

            // In contractions the two bars after an apostrophe are lowercase
            // even when one fit an I template ("You’Il", "I’lI"). Keep quoted
            // Roman numerals and all-capital words intact.
            if (end == start + 2 && start >= 2 && matches[start - 1].Text is "'" or "’" &&
                matches[start - 2].Text is [var preceding] && (char.IsLower(preceding) || preceding == 'I') &&
                // "you'll" ends in u, but French "qu'Il" is an elision.
                !(preceding == 'u' && start >= 3 && matches[start - 3].Text == "q") &&
                matches[start].Text is "I" or "l" && matches[start + 1].Text is "I" or "l" &&
                (end == matches.Count || IsBoundary(matches[end].Text)))
            {
                for (var i = start; i < end; i++)
                {
                    if (matches[i].ImageSplitterItem is { } bar && manualEntries?.Contains(bar) != true)
                    {
                        matches[i].Text = "l";
                    }
                }
            }

            // At the start of dialogue, two upright strokes before lowercase text
            // often spell French or Italian Il. Keep standalone II and numerals
            // following a name or title (Henry II, Part II).
            if (end == start + 2 && end + 1 < matches.Count &&
                matches[start].Text == "I" && matches[start + 1].Text == "I" &&
                matches[end].Text == " " && matches[end + 1].Text is [var nextLetter] && char.IsLower(nextLetter) &&
                matches[start + 1].ImageSplitterItem is { HeightAboveBaseline: >= 10 } secondBar &&
                manualEntries?.Contains(secondBar) != true && IsDialogueStart(start))
            {
                matches[start + 1].Text = "l";
            }

            // The first speaker label can precede reliable capital-height samples.
            // Compare its initial with two adjacent lowercase bodies on the same line.
            if (start > 0 && end >= start + 3 && matches[start - 1].Text == "[" &&
                LowercaseLikeUppercase.Contains(matches[start].Text) &&
                matches[start].ImageSplitterItem is { HeightAboveBaseline: >= 12 } initial &&
                manualEntries?.Contains(initial) != true &&
                IsShortBody(matches[start + 1], initial) && IsShortBody(matches[start + 2], initial))
            {
                matches[start].Text = matches[start].Text.ToUpperInvariant();
            }

            // Revisit a leading stroke after the final word breaks are known.
            // A missing space during matching can turn "and I feel" into "and l feel".
            if (end > start && matches[start].Text == "l" &&
                matches[start].ImageSplitterItem is { HeightAboveBaseline: >= 10 } strokeItem &&
                manualEntries?.Contains(strokeItem) != true && IsInitialI(start, end))
            {
                matches[start].Text = "I";
            }

            // In two-letter capitals like IM, the leading bar is unambiguous.
            // A trailing bar could instead be part of a name such as Al.
            var leadingBar = end == start + 2 && matches[start].Text == "l" && capitals == 1;
            if (eligible && (capitals >= 2 || leadingBar) && capitals < end - start && capitals * 2 >= end - start &&
                (start == 0 || IsBoundary(matches[start - 1].Text)) &&
                (end == matches.Count || IsBoundary(matches[end].Text)) &&
                minHeight >= 10 && maxHeight - minHeight <= Math.Max(2, maxHeight / 10))
            {
                for (var i = start; i < end; i++)
                {
                    var glyph = matches[i];
                    glyph.Text = glyph.Text == "l" ? "I" : glyph.Text.ToUpperInvariant();
                }
            }

            start = end + 1;
        }

        static bool IsShortBody(NOcrChar glyph, ImageSplitterItem2 initial) =>
            glyph.Text is "a" or "e" or "m" or "n" or "o" or "r" or "s" or "u" &&
            glyph.ImageSplitterItem is { HeightAboveBaseline: >= 8 } body &&
            body.Baseline == initial.Baseline && body.Top >= initial.Top + 3 &&
            body.HeightAboveBaseline <= initial.HeightAboveBaseline * 0.85;

        bool IsDialogueStart(int index)
        {
            // A wrapped title may end in a Roman numeral on the next line
            // ("World War" / "II was"). A dialogue dash starts a new turn.
            if (index >= 2 && matches[index - 1].Text is "\n" or "\r\n" &&
                matches[index - 2].Text is [.., var previous] && char.IsLower(previous))
            {
                return false;
            }

            while (index > 0 && matches[index - 1].Text is " " or "-" or "–" or "—" or "“" or "«")
            {
                index--;
            }

            return index == 0 || matches[index - 1].Text is "\n" or "\r\n" or "." or "!" or "?";
        }

        bool IsInitialI(int first, int end)
        {
            if (first > 0 && !string.IsNullOrWhiteSpace(matches[first - 1].Text) &&
                matches[first - 1].Text is not ("-" or "–" or "—" or "(" or "[" or "\"" or "“" or "…"))
            {
                return false;
            }

            // Match complete short words only. For example, German Ich,
            // Dutch Ik and French Ils can all start with a plain vertical bar.
            if (end - first is >= 2 and <= 5 && (end == matches.Count || IsBoundary(matches[end].Text)))
            {
                Span<char> letters = stackalloc char[end - first - 1];
                for (var i = 0; i < letters.Length; i++)
                {
                    letters[i] = matches[first + i + 1].Text[0];
                }

                ReadOnlySpan<char> ending = letters;
                if (ending is "s" or "t" or "f" or "n" or "k" or "ch" or "st" or "ls" or "kke" or "tt" or
                    "hnen" or "hr" or "hre" or "hrem" or "hren" or "hrer" or "hres")
                {
                    return true;
                }

                // Preserve measurements (500 lm) and standalone Roman numerals.
                if (ending is "l" or "m" && end + 1 < matches.Count && matches[end].Text == " " &&
                    matches[end + 1].Text is [var next] && char.IsLower(next) &&
                    (first < 2 || matches[first - 2].Text is not [var prior] || !char.IsDigit(prior)))
                {
                    return true;
                }
            }

            // At a word boundary a tall stroke before "s" and a lowercase
            // letter usually begins Is- (Isak, Isabel, Island). Keep internal
            // strokes such as the l in "also" and mixed-case identifiers.
            if (end >= first + 3 && matches[first + 1].Text == "s" &&
                matches[first + 2].Text is [var thirdLetter] && char.IsLower(thirdLetter) &&
                (end == matches.Count || IsBoundary(matches[end].Text)))
            {
                return true;
            }

            // In- and Im- before a consonant, as in Inspector and Impossible.
            if (end >= first + 3 && matches[first + 1].Text is "n" or "m")
            {
                var third = matches[first + 2].Text;
                return matches[first + 1].Text == "m"
                    ? third is "b" or "m" or "p"
                    : third is "c" or "d" or "f" or "g" or "j" or "m" or "n" or "p" or "s" or "t" or "v";
            }

            if (end != first + 1 || end + 1 >= matches.Count)
            {
                return false;
            }

            // Only complete contractions. Leave elisions such as l'amour alone.
            if (matches[end].Text is "'" or "’")
            {
                var suffix = matches[end + 1].Text;
                return suffix is "m" or "d" && EndsAt(end + 2) ||
                       end + 2 < matches.Count && EndsAt(end + 3) &&
                       (suffix == "v" && matches[end + 2].Text == "e" ||
                        suffix is "l" or "I" && matches[end + 2].Text is "l" or "I");
            }

            // A joined glyph can end the preceding word ("sorry I was") or
            // begin the next one. Accept a dialogue dash but keep units in "2 l milk".
            if (matches[end].Text != " " || matches[end + 1].Text is not [var after, ..] || !char.IsLower(after))
            {
                return false;
            }

            if (first == 0 || matches[first - 1].Text.Contains('\n'))
            {
                return true;
            }

            if (first < 2 || matches[first - 1].Text != " ")
            {
                return false;
            }

            var previous = matches[first - 2].Text;
            // In fragmented text, a split inside a word can look like a space.
            return previous is "-" or "–" or "—" ||
                   previous is [.., var before] && char.IsLetter(before) &&
                   (previous.Length == 1 || end + 2 >= matches.Count || matches[end + 2].Text != "*");

            bool EndsAt(int index) => index == matches.Count || IsBoundary(matches[index].Text);
        }

        // Early in a track, the running cap height can still be an estimate.
        // Look for a nearby x-height letter on this line, even in a different
        // word ("What iS that?"). Require space above the glyph as well so
        // that capitals in mixed-case names stay intact.
        bool HasLocalXHeight(int index)
        {
            if (matches[index].ImageSplitterItem is not { Baseline: >= 12 and var baseline } item ||
                item.Top * 6 < baseline)
            {
                return false;
            }

            for (var direction = -1; direction <= 1; direction += 2)
            {
                for (var distance = 1; distance <= 6; distance++)
                {
                    var i = index + direction * distance;
                    if (i < 0 || i >= matches.Count || matches[i].Text.Contains('\n'))
                    {
                        break;
                    }

                    if (matches[i].Text is "a" or "e" or "m" or "n" or "r" &&
                        matches[i].ImageSplitterItem is { } reference && reference.Baseline == baseline &&
                        Math.Abs(reference.HeightAboveBaseline - item.HeightAboveBaseline) <= 1)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // In short labels like [gasps], brackets and descenders outnumber
        // baseline letters. Compare the bowl with a neighbouring lowercase
        // letter and require the stem to extend clearly below it.
        bool IsLowercaseP(int index)
        {
            if (matches[index].ImageSplitterItem is not { NikseBitmap: { } bitmap } item || item.Top < Math.Max(3, bitmap.Height / 6))
            {
                return false;
            }

            return DescendsPast(-1) || DescendsPast(1);

            bool DescendsPast(int direction)
            {
                var i = index + direction;
                // Look past a second p in words like "Peppy".
                if (i >= 0 && i < matches.Count && matches[i].Text is "p" or "P")
                {
                    i += direction;
                }

                if (i < 0 || i >= matches.Count || matches[i].ImageSplitterItem is not { NikseBitmap: { } other } neighbor ||
                    item.Top + bitmap.Height - neighbor.Top - other.Height < Math.Max(3, bitmap.Height / 6))
                {
                    return false;
                }

                return matches[i].Text switch
                {
                    "a" or "e" or "o" or "s" or "u" => Math.Abs(neighbor.Top - item.Top) <= 2,
                    "i" or "l" => neighbor.Top + bitmap.Height / 6 <= item.Top,
                    _ => false,
                };
            }
        }

        // A joined glyph or an unknown match can hide part of a mixed-case word.
        static bool IsBoundary(string text) => string.IsNullOrWhiteSpace(text) ||
            text is [var c] && char.IsPunctuation(c) && c is not ('*' or '#');
    }

    /// <summary>
    /// Fix uppercase/lowercase issues (not I/l)
    /// </summary>
    public string FixUppercaseLowercaseIssues(ImageSplitterItem2 targetItem, NOcrChar result)
    {
        if (targetItem.NikseBitmap == null)
        {
            return result.Text;
        }

        // "p" and "P" are the same shape; only "p" hangs below the baseline ("oPPonent").
        if (result.Text is "p" or "P" && targetItem.Baseline is { } baseline)
        {
            var descent = targetItem.Top + targetItem.NikseBitmap.Height - baseline;
            // Brackets around a short speaker label can lower the estimated baseline.
            return descent > Math.Max(2, baseline / 10) || descent >= 4 && targetItem.Top >= baseline * 0.25 ? "p" : "P";
        }

        // Reference heights: letters with no lookalike in the other case. Only x-height letters:
        // "d" and "t" reach up to about the capital height, and a steep italic "t" read right
        // instead of as "l" pulled the "lowercase" height up until "Well" came out as "well".
        if (result.Text is "e" or "a" or "n" or "r" or "m" or "а" or "е")
        {
            _ocrLowercaseHeightsTotalCount++;
            _ocrLowercaseHeightsTotal += targetItem.NikseBitmap.Height;
            if (_ocrUppercaseHeightsTotalCount < 3)
            {
                _ocrUppercaseHeightsTotalCount++;
                _ocrUppercaseHeightsTotal += targetItem.NikseBitmap.Height + 10;
            }
        }

        if (result.Text is "E" or "H" or "R" or "D" or "T" or "M" or "Б" or "Е" or "Р" or "А")
        {
            _ocrUppercaseHeightsTotalCount++;
            _ocrUppercaseHeightsTotal += targetItem.NikseBitmap.Height;
            if (_ocrLowercaseHeightsTotalCount < 3 && targetItem.NikseBitmap.Height > 20)
            {
                _ocrLowercaseHeightsTotalCount++;
                _ocrLowercaseHeightsTotal += targetItem.NikseBitmap.Height - 10;
            }
        }

        if (result.Text is "e" or "a" or "а" or "е")
        {
            _xHeightTotal += targetItem.HeightAboveBaseline;
            _xHeightCount++;
        }
        else if (result.Text is "E" or "H" or "R" or "D" or "T" or "M" or "Б" or "Е" or "Р" or "А")
        {
            _capHeightTotal += targetItem.HeightAboveBaseline;
            _capHeightCount++;
        }

        // Merged letter pairs ("гу", "жд" drawn as one connected glyph) are case twins as a
        // whole when both letters are twins of the same case.
        if (result.Text.Length > 0 && result.Text.All(c => CyrillicCaseTwins.Contains(c)) &&
            (result.Text.All(char.IsLower) || result.Text.All(char.IsUpper)))
        {
            return FixCyrillicCase(targetItem, result);
        }

        if (_ocrLowercaseHeightsTotalCount <= 2 || _ocrUppercaseHeightsTotalCount <= 2)
        {
            // Before the reference heights have warmed up, a short glyph
            // resting on a known baseline is evidence of lowercase.
            if (UppercaseLikeLowercase.Contains(result.Text) && targetItem.Baseline is >= 20 and var line &&
                targetItem.Top >= line * 0.22 && Math.Abs(targetItem.Top + targetItem.NikseBitmap.Height - line) <= 2)
            {
                return result.Text.ToLowerInvariant();
            }

            return result.Text;
        }

        // A larger font after the opening credits can have an x-height equal
        // to the old cap height. Prefer the original template size when the
        // current line also places the glyph below the cap line. Allow a
        // taller x-height when the saved top margin matches as well.
        if (LowercaseLikeUppercase.Contains(result.Text) && result.Height == targetItem.NikseBitmap.Height &&
            result.Width == targetItem.NikseBitmap.Width && targetItem.Baseline is >= 20 and var currentLine &&
            (targetItem.Top >= currentLine * 0.22 || targetItem.Top == result.MarginTop && targetItem.Top * 6 >= currentLine) &&
            Math.Abs(targetItem.Top + result.Height - currentLine) <= 2)
        {
            return result.Text;
        }

        // In the larger font the acute accent can put a lowercase ó or ś
        // above the previous cap height. Look for a detached accent and
        // a short body. The body of Ó or Ś fills more of the same box.
        if (result.Text is "ó" or "ś" && targetItem.NikseBitmap.Height >= 30)
        {
            var bitmap = targetItem.NikseBitmap;
            var row = 0;
            while (row < bitmap.Height / 3 && !bitmap.IsHorizontalLineTransparent(row))
            {
                row++;
            }

            var accentHeight = row;
            while (row < bitmap.Height / 2 && bitmap.IsHorizontalLineTransparent(row))
            {
                row++;
            }

            if (accentHeight < bitmap.Height / 3 && row >= bitmap.Height * 0.30)
            {
                return result.Text;
            }
        }

        // The initial capital height is estimated from lowercase letters.
        // Prefer a template at its original size and position while the
        // reference sample is small, especially for tall lowercase accents.
        if (_capHeightCount < 2 && result.Height == targetItem.NikseBitmap.Height &&
            result.Width == targetItem.NikseBitmap.Width && Math.Abs(targetItem.Top - result.MarginTop) <= 1 &&
            (LowercaseWithAccent.Contains(result.Text) || _capHeightCount == 0 && targetItem.Top <= 2 && UppercaseLikeLowercase.Contains(result.Text)))
        {
            return result.Text;
        }

        // Latin letters where lowercase versions look like uppercase version
        if (UppercaseLikeLowercase.Contains(result.Text))
        {
            var (averageLowercase, averageUppercase) = GetExpectedHeights(result.Text);
            if (Math.Abs(averageLowercase - targetItem.NikseBitmap.Height) < Math.Abs(averageUppercase - targetItem.NikseBitmap.Height))
            {
                return result.Text.ToLowerInvariant();
            }

            return result.Text;
        }

        if (LowercaseLikeUppercase.Contains(result.Text))
        {
            var (averageLowercase, averageUppercase) = GetExpectedHeights(result.Text);
            if (Math.Abs(averageLowercase - targetItem.NikseBitmap.Height) > Math.Abs(averageUppercase - targetItem.NikseBitmap.Height))
            {
                return result.Text.ToUpperInvariant();
            }

            return result.Text;
        }

        if ((UppercaseWithAccent.Contains(result.Text) || LowercaseWithAccent.Contains(result.Text)) &&
            FixAccentedCaseFromBaseline(targetItem, result.Text) is { } fromBaseline)
        {
            return fromBaseline;
        }

        if (UppercaseWithAccent.Contains(result.Text))
        {
            var averageUppercase = _ocrUppercaseHeightsTotal / (double)_ocrUppercaseHeightsTotalCount;
            if (targetItem.NikseBitmap.Height < averageUppercase + 3)
            {
                return result.Text.ToLowerInvariant();
            }

            return result.Text;
        }

        if (LowercaseWithAccent.Contains(result.Text))
        {
            var averageUppercase = _ocrUppercaseHeightsTotal / (double)_ocrUppercaseHeightsTotalCount;
            if (targetItem.NikseBitmap.Height > averageUppercase + 4)
            {
                return result.Text.ToUpperInvariant();
            }
        }

        return result.Text;
    }

    /// <summary>
    /// The heights a lowercase and an uppercase <paramref name="text"/> are expected to have: the
    /// average x-height and capital heights seen so far, except for "ø"/"Ø", whose slash reaches
    /// past the ring - a lowercase "ø" stands about a quarter taller than the x-height and read as
    /// "Ø" ("prØvde") once the x-height came from x-height letters only.
    /// </summary>
    private (double Lowercase, double Uppercase) GetExpectedHeights(string text)
    {
        var averageLowercase = _ocrLowercaseHeightsTotal / (double)_ocrLowercaseHeightsTotalCount;
        var averageUppercase = _ocrUppercaseHeightsTotal / (double)_ocrUppercaseHeightsTotalCount;
        return text is "ø" or "Ø"
            ? (averageLowercase * 1.25, averageUppercase * 1.1)
            : (averageLowercase, averageUppercase);
    }

    /// <summary>
    /// Case of an accented letter from its height above the baseline: an accent on a capital
    /// ("Ì") stands well above the cap height, one on a lowercase letter ("ì") reaches about the
    /// cap height - the old "taller than the average capital + 3 px" read an Italian "così" as
    /// "cosÌ". A mark below the letter (cedilla) leaves the body to tell: x-height or cap height.
    /// Null until the cap and x-heights have been seen a few times.
    /// </summary>
    private string? FixAccentedCaseFromBaseline(ImageSplitterItem2 targetItem, string text)
    {
        if (_capHeightCount <= 2 || _xHeightCount <= 2 || !targetItem.Baseline.HasValue)
        {
            return null;
        }

        var capHeight = _capHeightTotal / (double)_capHeightCount;
        var xHeight = _xHeightTotal / (double)_xHeightCount;
        var height = targetItem.HeightAboveBaseline;
        var markBelow = text.Normalize(System.Text.NormalizationForm.FormD).Any(c => c is '̧' or '̨');
        var upper = markBelow
            ? Math.Abs(height - capHeight) < Math.Abs(height - xHeight)
            : height > capHeight * 1.18;
        return upper ? text.ToUpperInvariant() : text.ToLowerInvariant();
    }

    /// <summary>
    /// Picks the case of a Cyrillic case-twin letter from its height above the baseline: closer
    /// to the x-height of "а"/"е" is lowercase, closer to the cap height of "Б"/"Е"/"Р"/"А" is
    /// uppercase. Until both have been seen a few times the matcher's choice stands, and so does
    /// a lowercase entry that was trained as tall as a capital: that shape is lowercase only (the
    /// "∂"-like "д" of some fonts, which has no descender and reaches the cap height).
    /// </summary>
    private string FixCyrillicCase(ImageSplitterItem2 targetItem, NOcrChar result)
    {
        var text = result.Text;
        if (_xHeightCount <= 2 || _capHeightCount <= 2 ||
            char.IsLower(text[0]) && result.MarginTop * 10 <= result.Height)
        {
            return text;
        }

        var xHeight = _xHeightTotal / (double)_xHeightCount;
        var capHeight = _capHeightTotal / (double)_capHeightCount;
        var height = targetItem.HeightAboveBaseline;
        return Math.Abs(height - xHeight) < Math.Abs(height - capHeight)
            ? text.ToLowerInvariant()
            : text.ToUpperInvariant();
    }
}
