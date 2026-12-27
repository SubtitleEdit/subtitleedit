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

            if (eligible && capitals >= 2 && capitals < end - start && capitals * 2 >= end - start &&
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
