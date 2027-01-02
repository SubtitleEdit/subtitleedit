namespace Nikse.SubtitleEdit.UiLogic.Ocr;

/// <summary>
/// Decides which gaps between glyphs are word spaces, relative to the text size instead of a
/// fixed pixel count. A fixed "pixels are space" value cannot fit every source: DVD-sized text
/// has 7-9 px word spaces (all lost at the default 12), while widely tracked all-caps Blu-ray
/// text has letter gaps of 12 px. Measured on real subtitles, letter gaps stay below ~0.19 of
/// the line's ink height and word spaces start at ~0.22 - except for tracked all-caps lines,
/// where letters sit up to 0.32 apart and spaces start at 0.47. So the threshold is found per
/// image from the biggest jump in its sorted gap sizes, and falls back to the median of earlier
/// images (one-word lines have no jump) or to <see cref="DefaultRelativeThreshold"/>.
/// <para>
/// Split with <see cref="SplitPixelsAreSpace"/> so every gap becomes a space item, then call
/// <see cref="RemoveFalseSpaces"/>. One instance per OCR run, like <see cref="OcrLineHeightTracker"/>.
/// </para>
/// </summary>
public class NOcrSpaceDetector
{
    /// <summary>"Pixels are space" value to split with, so that every gap is reported.</summary>
    public const int SplitPixelsAreSpace = 1;

    private const double DefaultRelativeThreshold = 0.22;
    private const double MinJumpRatio = 1.5;
    private const double MinJumpSize = 0.08;
    private const double MinSpace = 0.18;
    private const double MaxLetterGap = 0.5;
    private const int MaxHistory = 100;

    private readonly Lock _lock = new();
    private readonly List<(double Threshold, bool Overlaps)> _history = new();

    /// <summary>
    /// Removes the space items of <paramref name="letters"/> that are only gaps between letters.
    /// </summary>
    /// <param name="letters">Split with <see cref="SplitPixelsAreSpace"/>.</param>
    /// <param name="pixelsAreSpace">The threshold used, in pixels (of the first text-sized line), for code
    /// that still needs a pixel value.</param>
    public List<ImageSplitterItem2> RemoveFalseSpaces(List<ImageSplitterItem2> letters, out int pixelsAreSpace)
    {
        var lines = GetLines(letters);
        var tallest = lines.Max(line => line.Height);
        var relativeThreshold = FindRelativeThreshold(letters, lines, tallest);

        var result = new List<ImageSplitterItem2>(letters.Count);
        pixelsAreSpace = -1;
        foreach (var (start, end, height) in lines)
        {
            var threshold = Math.Max(2, (int)Math.Round(height * relativeThreshold, MidpointRounding.AwayFromZero));
            if (pixelsAreSpace < 0 && height > 0 && height * 2 >= tallest)
            {
                pixelsAreSpace = threshold;
            }

            var gaps = GetEffectiveGaps(letters, start, end, height, threshold);
            for (var i = start; i < end; i++)
            {
                var item = letters[i];
                if (item.SpecialCharacter == " " && item.NikseBitmap == null && gaps[i - start] < threshold)
                {
                    continue;
                }

                result.Add(item);
            }

            if (end < letters.Count)
            {
                result.Add(letters[end]); // the line break
            }
        }

        if (pixelsAreSpace < 0)
        {
            pixelsAreSpace = 12;
        }

        return result;
    }

    /// <summary>
    /// Recheck gaps once the recognizer knows which letters lean over their neighbours.
    /// A vertical cut can miss an entire space before j or after f, while the gap
    /// between the boxes of o and v can split a single italic word.
    /// </summary>
    public static List<NOcrChar> FixSpacingAfterRecognition(List<NOcrChar> matches, int pixelsAreSpace) =>
        FixSpacingAfterRecognition(matches, pixelsAreSpace, null);

    public static List<NOcrChar> FixSpacingAfterRecognition(List<NOcrChar> matches, int pixelsAreSpace, List<ImageSplitterItem2>? letters)
    {
        FixStandaloneEllipses(matches);
        JoinSplitQuotes(matches);
        RemoveFalseSpacesInNumbers(matches, pixelsAreSpace);
        RemoveFalseSpacesAroundPunctuation(matches);
        for (var i = matches.Count - 1; i > 0; i--)
        {
            var right = matches[i];
            var hasSpace = matches[i - 1].Text == " ";
            var leftIndex = i - (hasSpace ? 2 : 1);
            // The narrow 1 in the French ordinal "1re" can also fool the
            // italic spacing pass. Keep a tight suffix attached in both styles.
            if (leftIndex >= 0 && matches[leftIndex].Text == "1" && right.Text == "r" &&
                i + 1 < matches.Count && matches[i + 1].Text == "e" &&
                (i + 2 == matches.Count || string.IsNullOrWhiteSpace(matches[i + 2].Text)) &&
                matches[leftIndex].ImageSplitterItem is { NikseBitmap: { } one } digitItem &&
                right.ImageSplitterItem is { } suffix && suffix.X - digitItem.X - one.Width <= one.Height * 0.36)
            {
                if (hasSpace)
                {
                    matches.RemoveAt(i - 1);
                }

                continue;
            }

            // Two capital A's are closest at their feet. A word gap there
            // can fall just short of the threshold for a tall accented line.
            // Check the tracking on both sides before separating a pair.
            if (!hasSpace && i >= 2 && i + 1 < matches.Count &&
                right.Text == "A" && matches[i - 1].Text == "A" &&
                matches[i - 2].ImageSplitterItem is { NikseBitmap: { } prev } before &&
                matches[i - 1].ImageSplitterItem is { NikseBitmap: { } first } a1 &&
                right.ImageSplitterItem is { NikseBitmap: { } second } a2 &&
                matches[i + 1].ImageSplitterItem is { } after &&
                (after.NikseBitmap != null || after.SpecialCharacter == " " && matches[i - 2].Text == "I"))
            {
                var spaceWidth = a2.X - a1.X - first.Width;
                // The second A may be a word on its own ("POLIZIA A SIRENE").
                var tracking = a1.X - before.X - prev.Width;
                if (after.NikseBitmap != null)
                {
                    tracking = Math.Max(tracking, after.X - a2.X - second.Width);
                }

                if (spaceWidth >= Math.Max(first.Height * 0.25, pixelsAreSpace * 0.8) && spaceWidth > 2 * tracking)
                {
                    matches.Insert(i, new NOcrChar(" ") { ImageSplitterItem = new ImageSplitterItem2(" ") { SpacePixels = spaceWidth } });
                    continue;
                }
            }

            // A high threshold can swallow the space between a number
            // and a lowercase word, e.g. "10 o'clock".
            if (!hasSpace && i >= 2 && matches[i - 2].Text is [var digit] && char.IsDigit(digit) &&
                matches[i - 1] is { Text: "O" or "0", ExpandCount: <= 1 } && right.Text is [var letter] && char.IsLower(letter) &&
                matches[i - 1].ImageSplitterItem is { NikseBitmap: { } ring } number &&
                right.ImageSplitterItem is { NikseBitmap: not null } word &&
                word.X - number.X - ring.Width >= ring.Height * 0.35)
            {
                matches.Insert(i, new NOcrChar(" ") { ImageSplitterItem = new ImageSplitterItem2(" ") { SpacePixels = word.X - number.X - ring.Width } });
                continue;
            }

            if (hasSpace && leftIndex >= 0 && IsTightWordFragment(matches, leftIndex))
            {
                matches.RemoveAt(i - 1);
                continue;
            }

            if (!hasSpace && MissingWordGap(matches, i, pixelsAreSpace) is > 0 and var clearance)
            {
                matches.Insert(i, new NOcrChar(" ") { ImageSplitterItem = new ImageSplitterItem2(" ") { SpacePixels = clearance } });
                continue;
            }

            if (leftIndex < 0 || !IsItalicLetterOrDigit(right, !hasSpace))
            {
                continue;
            }

            var left = matches[leftIndex];
            var trailingComma = !hasSpace && left is { Italic: true, ImageSplitterItem.NikseBitmap: not null } &&
                                left.Text.EndsWith(',');
            if (!trailingComma && !IsItalicLetterOrDigit(left, !hasSpace) ||
                char.IsDigit(left.Text[0]) && char.IsDigit(right.Text[0]))
            {
                continue;
            }

            var a = left.ImageSplitterItem!;
            // An italic n, m or h may span a stem and a separate arch.
            // Measure from its last piece on the left and first on the right.
            if (left.ExpandCount > 1)
            {
                if (letters == null)
                {
                    continue;
                }

                var index = letters.IndexOf(a);
                if (index < 0 || index + left.ExpandCount > letters.Count)
                {
                    continue;
                }

                a = letters[index + left.ExpandCount - 1];
                if (a.NikseBitmap == null)
                {
                    continue;
                }
            }

            var b = right.ImageSplitterItem!;
            var height = Math.Max(a.NikseBitmap!.Height, b.NikseBitmap!.Height);

            // Require both the horizontal clearance and the slanted gap to agree.
            // One unusually wide gap can inflate the threshold for the whole
            // image. As with overhangs, accept a large fraction of it here.
            var body = BodyGap(a, b);
            // Include the space above x-height letters. Using just their short
            // boxes makes ordinary kerning look like a word gap ("pr omise").
            // A descender on one side ("for you") extends below the baseline.
            var baseline = Math.Min(a.Top + a.HeightAboveBaseline, b.Top + b.HeightAboveBaseline);
            var minimumBody = char.IsLetter(left.Text[0])
                ? MinimumLetterBodyGap(baseline, left.Text == "f")
                : Math.Max(height, baseline) * WideBodyGapShare;
            // Widely tracked italic capitals can clear the ordinary threshold
            // inside a word. Check the slanted gap even if the splitter added a space.
            var capitals = char.IsUpper(left.Text[^1]) && char.IsUpper(right.Text[0]);
            if (body < 0 || (hasSpace ? !capitals && body >= height * 0.25 : body < minimumBody))
            {
                continue;
            }

            var gap = ItalicEdge(b, false, 0.25) - ItalicEdge(a, true, 0.25) - 1;
            var required = Math.Max(height * 0.20, pixelsAreSpace * WideBoxGapShare);
            if (!hasSpace && !char.IsDigit(left.Text[^1]) && (char.IsLetter(right.Text[0]) || left.Text == "f"))
            {
                // In steep italics the top of f or tail of j can reach into
                // the next box. Project the ink at the steeper angle too.
                gap = Math.Max(gap, ItalicEdge(b, false, 1.0 / 3) - ItalicEdge(a, true, 1.0 / 3) - 1);
                var overhang = right.Text is "j" or "J" || left.Text == "f" && right.Text == "y";
                required = Math.Min(required, baseline * (overhang ? 0.14 : 0.30));
                if (left.Text == "f")
                {
                    required = Math.Min(required, height * 0.18);
                }
            }

            if (capitals)
            {
                required = Math.Max(required, height * 0.25);
            }

            if (!hasSpace && gap >= required)
            {
                var space = new ImageSplitterItem2(" ") { SpacePixels = (int)Math.Round(gap) };
                matches.Insert(i, new NOcrChar { Text = " ", ImageSplitterItem = space });
            }
            else if (hasSpace && gap >= 0 && gap < height * (capitals ? 0.25 : left.ExpandCount > 1 ? 0.18 : 0.125) && char.IsLetter(left.Text[0]) && char.IsLetter(right.Text[0]))
            {
                matches.RemoveAt(i - 1);
            }
        }

        return matches;
    }

    // With no neighbouring letters to establish the baseline, three dots
    // can all match raised quotes. Only accept evenly spaced, dot-sized marks
    // occupying a complete line. The punctuation pass joins the dots.
    private static void FixStandaloneEllipses(List<NOcrChar> matches)
    {
        for (var start = 0; start < matches.Count; start++)
        {
            if (start > 0 && matches[start - 1].Text != Environment.NewLine)
            {
                continue;
            }

            var middle = Next(start);
            var end = Next(middle);
            if (end >= matches.Count || end + 1 < matches.Count && matches[end + 1].Text != Environment.NewLine ||
                !IsDot(matches[start]) || !IsDot(matches[middle]) || !IsDot(matches[end]))
            {
                continue;
            }

            var first = matches[start].ImageSplitterItem!;
            var second = matches[middle].ImageSplitterItem!;
            var third = matches[end].ImageSplitterItem!;
            var step = second.X - first.X;
            if (Aligned(second) && Aligned(third) && step > 0 && step <= first.NikseBitmap!.Width * 4 &&
                Math.Abs(third.X - second.X - step) <= 2)
            {
                matches[start].Text = matches[middle].Text = matches[end].Text = ".";
            }

            bool Aligned(ImageSplitterItem2 dot) =>
                Math.Abs(dot.Top - first.Top) <= 1 &&
                Math.Abs(dot.NikseBitmap!.Height - first.NikseBitmap!.Height) <= 1 &&
                Math.Abs(dot.NikseBitmap.Width - first.NikseBitmap.Width) <= 1;
        }

        int Next(int index) => index + 1 < matches.Count && matches[index + 1].Text == " " ? index + 2 : index + 1;

        static bool IsDot(NOcrChar c) => c.Text is "." or "'" or "’" &&
            c.ImageSplitterItem?.NikseBitmap is { } b && b.Width * 4 >= b.Height * 3 && b.Height * 4 >= b.Width * 3;
    }

    private static bool IsTightWordFragment(List<NOcrChar> matches, int index)
    {
        var left = matches[index];
        var right = matches[index + 2];
        // A raised italic apostrophe can leave a wide box gap after
        // a short letter. Only join a complete contraction suffix.
        if (left is { Italic: true, Text: [.., var lastLetter], ImageSplitterItem: { NikseBitmap: { } body } preceding } &&
            char.IsLetter(lastLetter) && right is { Italic: true, Text: "'" or "’", ImageSplitterItem: { } quote } &&
            index + 4 < matches.Count && matches[index + 3] is { Text: "l", ImageSplitterItem.NikseBitmap: { } stroke } &&
            matches[index + 4].Text == "l" &&
            (index + 5 == matches.Count || matches[index + 5].Text is [var c] && !char.IsLetterOrDigit(c) && c is not ('\'' or '’')) &&
            quote.X - preceding.X - body.Width <= stroke.Height / 3)
        {
            return true;
        }

        if (left is not { Italic: false, Text: [var initial], ImageSplitterItem: { NikseBitmap: { } a } first } ||
            right is not { Italic: false, Text: [var next], ImageSplitterItem: { NikseBitmap: not null } second })
        {
            return false;
        }

        // A short line may have no true word gaps from which to learn the
        // threshold. Do not split off a closely spaced initial ("N ova").
        var gap = second.X - first.X - a.Width;
        if (!char.IsLower(next))
        {
            // Widely tracked capitals in a short caption can leave only
            // intra-word gaps to estimate the word spacing from.
            if (!char.IsUpper(initial) || !char.IsUpper(next) || gap < 0)
            {
                return false;
            }

            var height = Math.Min(a.Height, second.NikseBitmap.Height);
            var pair = (index == 0 || string.IsNullOrWhiteSpace(matches[index - 1].Text)) &&
                       index + 3 < matches.Count && matches[index + 3].Text == ".";
            return pair && gap <= height * 0.24 ||
                   gap <= height * 0.28 && matches.All(m => m.Text.All(c => !char.IsLower(c)));
        }

        // Single-letter words, including accented prepositions like À,
        // must keep the following space.
        if (initial is >= 'B' and <= 'Z' and not ('O' or 'Y' or 'E') &&
            (index == 0 || string.IsNullOrWhiteSpace(matches[index - 1].Text) || matches[index - 1].Text is "-" or "¿" or "¡") &&
            (initial != 'I' || next is 'n' or 'k' && index + 3 < matches.Count && matches[index + 3].Text == right.Text))
        {
            return gap >= 0 && gap <= a.Height * 0.24;
        }

        // A single short title-case word split into two pairs ("Da re.").
        return index == 1 && matches.Count == 6 && matches[0].Text is [var capital] && char.IsUpper(capital) &&
               char.IsLower(initial) && matches[4].Text is [var last] && char.IsLower(last) &&
               matches[5].Text is "." or "!" or "?" && gap >= 0 && gap <= a.Height * 0.28;
    }

    private static int MissingWordGap(List<NOcrChar> matches, int index, int threshold)
    {
        var left = matches[index - 1];
        var right = matches[index];
        if (left.ExpandCount > 1 || left.ImageSplitterItem is not { NikseBitmap: { } a } first ||
            right.ImageSplitterItem is not { NikseBitmap: not null } second || right.Text is not [var c])
        {
            return 0;
        }

        var gap = second.X - first.X - a.Width;
        // A currency symbol starts a new amount after a word ("Turnover $1").
        if (c is '$' or '£' or '€' && left.Text is [var before] && char.IsLower(before) &&
            index + 1 < matches.Count && matches[index + 1].Text is [var digit] && char.IsDigit(digit))
        {
            return UprightWordGap(first, second);
        }

        if (!char.IsLetter(c))
        {
            return 0;
        }

        // A capital with a projecting crossbar or hook may start the
        // next sentence well before the usual word gap. Exclude initials.
        if (left.Text == "." && char.IsUpper(c) && index >= 2 &&
            matches[index - 2].Text is [.., var last] && char.IsLower(last))
        {
            var minimumGap = c switch
            {
                'J' when right.Italic => 0.12,
                'J' => 0.20,
                _ => 0.28
            };
            return gap >= second.NikseBitmap.Height * minimumGap ? gap : 0;
        }

        // A comma before a hooked j or a raised possessive apostrophe
        // can leave less horizontal space than an ordinary word gap.
        if (left.Text == "," && gap >= a.Height * 0.4 ||
            left.Text is "’" or "'" && left.Italic && index >= 2 && matches[index - 2].Text == "s" &&
            right.Italic && gap >= a.Height * 0.5)
        {
            return gap;
        }

        if (left.Italic || right.Italic || left.Text.Length == 0 || !char.IsLower(left.Text[^1]))
        {
            return 0;
        }

        // A t crossbar and the foot of a capital A narrow the box gap
        // in words such as "contact Antenna". Check the ink as well.
        if (left.Text == "t" && c == 'A' && gap >= a.Height * 0.3 &&
            index + 1 < matches.Count && matches[index + 1].Text is [var following] && char.IsLower(following))
        {
            return UprightWordGap(first, second);
        }

        // A projecting f and T can leave a narrow gap in "of Tong".
        // Require a separate word "of" and a capital followed by lowercase.
        if (left.Text == "f" && c == 'T' && index >= 2 && matches[index - 2].Text == "o" &&
            (index == 2 || string.IsNullOrWhiteSpace(matches[index - 3].Text)) &&
            index + 1 < matches.Count && matches[index + 1].Text is [var next] && char.IsLower(next) &&
            gap >= a.Height * 0.15)
        {
            return gap;
        }

        // A few very widely spaced words can inflate the threshold for
        // the entire cue. Recover large gaps between ordinary letters too.
        if (char.IsUpper(c) && (index == 1 || string.IsNullOrWhiteSpace(matches[index - 2].Text)) &&
            gap >= second.NikseBitmap.Height * 0.25)
        {
            return gap;
        }

        // Wide letters like m can have more tracking. A joined glyph
        // spans several letters, so its full width overstates their size.
        var letterSize = left.Text.Length == 1 ? Math.Max(a.Height, a.Width) : a.Height;
        return c is 'y' or 'w' or 'V' or 'v' or 'j' or 'f' or 't' or 's' ||
               threshold > a.Height * 0.5 && gap >= letterSize * 0.45
            ? UprightWordGap(first, second)
            : 0;
    }

    // At DVD resolution even adjacent letters can have five clear pixels
    // between their strokes (e.g. the italic nn in Gewinner at 19 px).
    // Keep the wider clearance up to six pixels, then let the proportional
    // threshold take over for larger glyphs and overhanging italic f.
    private static double MinimumLetterBodyGap(int baseline, bool italicF = false) =>
        Math.Max(baseline * (italicF ? 0.23 : 0.25), Math.Min(6, baseline * WideBodyGapShare));

    // A crossbar or descender can conceal a word boundary. Require
    // clearance both between boxes and on every row shared by the letters.
    internal static int UprightWordGap(ImageSplitterItem2? left, ImageSplitterItem2? right)
    {
        if (left?.NikseBitmap == null || right?.NikseBitmap == null)
        {
            return 0;
        }

        var baseline = Math.Min(left.Top + left.HeightAboveBaseline, right.Top + right.HeightAboveBaseline);
        var gap = right.X - left.X - left.NikseBitmap.Width;
        return baseline > 0 && gap >= baseline * 0.16 && BodyGap(left, right) >= MinimumLetterBodyGap(baseline) ? gap : 0;
    }

    // Two aligned, closely spaced apostrophes can match individually before
    // the matcher gets to try a two-piece double quote.
    private static void JoinSplitQuotes(List<NOcrChar> matches)
    {
        for (var i = 1; i < matches.Count; i++)
        {
            var left = matches[i - 1];
            var right = matches[i];
            if (left.Text is not ("'" or "‘" or "’") || left.Italic != right.Italic ||
                left.ExpandCount > 1 || right.ExpandCount > 1 ||
                left.ImageSplitterItem is not { NikseBitmap: { } a } first ||
                right.ImageSplitterItem is not { NikseBitmap: { } b } second)
            {
                continue;
            }

            var gap = second.X - first.X - a.Width;
            // A slanted opening stroke can touch the following capital.
            // Keep the letter on its original bitmap for subsequent spacing.
            if (right.Text is ['\'', var initial] && char.IsUpper(initial) && left.Italic &&
                gap is >= -1 and <= 1 && Math.Abs(first.Top - second.Top) <= 1 && a.Height * 2 < b.Height)
            {
                left.Text = "\"";
                right.Text = initial.ToString();
                continue;
            }

            if (right.Text is not ("'" or "‘" or "’"))
            {
                continue;
            }

            // Condensed quote strokes can be narrower than the gap between them.
            var height = Math.Min(a.Height, b.Height);
            var maxGap = Math.Max(a.Width, b.Width) * 4 <= height ? height / 3 : height / 4;
            if (gap >= (left.Italic ? -1 : 0) && gap <= maxGap &&
                Math.Abs(first.Top - second.Top) <= 1 && Math.Abs(a.Height - b.Height) <= 1 &&
                Math.Abs(a.Width - b.Width) <= 1 && a.Height > a.Width && b.Height > b.Width)
            {
                left.Text = "\"";
                left.ExpandCount = 2;
                matches.RemoveAt(i);

                // Measure from the second stroke before losing its position.
                // A closing quote in "Hi" to ... leans back over the next word.
                if (left.Italic && i < matches.Count && IsItalicLetterOrDigit(matches[i]) &&
                    matches[i].ImageSplitterItem!.X - second.X - b.Width >= height * 0.4)
                {
                    matches.Insert(i, new NOcrChar(" ") { ImageSplitterItem = new ImageSplitterItem2(" ") });
                }
                else if (!left.Italic && i >= 2 && i < matches.Count && matches[i].Text is [var c] && char.IsLetter(c) &&
                         matches[i - 2] is { Text: "f", ImageSplitterItem: { NikseBitmap: { } f } previous } &&
                         first.X - previous.X - f.Width >= height * 0.6)
                {
                    matches.Insert(i - 1, new NOcrChar(" ") { ImageSplitterItem = new ImageSplitterItem2(" ") });
                }
            }
        }
    }

    // Narrow punctuation has more blank space on either side than a letter.
    // Use the glyph sizes, as the space threshold can vary even within one font.
    private static void RemoveFalseSpacesAroundPunctuation(List<NOcrChar> matches)
    {
        for (var i = 1; i + 1 < matches.Count; i++)
        {
            if (matches[i].Text != " ")
            {
                continue;
            }

            var left = matches[i - 1];
            var right = matches[i + 1];
            // The first piece of a split quote gives its left edge.
            if (left.ExpandCount > 1 || right.ExpandCount > 1 && right.Text != "\"" ||
                left.ImageSplitterItem?.NikseBitmap is not { } a ||
                right.ImageSplitterItem?.NikseBitmap is not { } b)
            {
                continue;
            }

            var gap = right.ImageSplitterItem.X - left.ImageSplitterItem.X - a.Width;
            if (gap <= 0)
            {
                continue;
            }

            // Walking forward puts the first two dots together before checking
            // the third. Only join an ellipsis to the next word at line start.
            var limit = (left.Text, right.Text) switch
            {
                // A raised apostrophe can leave a gap after the n in rock 'n' roll.
                ("n", "'" or "’") when i >= 2 && matches[i - 2].Text is "'" or "‘" or "’" => a.Height * 0.35,
                // Italic slant moves raised punctuation away from the baseline.
                ("L", "'" or "’") when left.Italic && right.Italic &&
                    i + 2 < matches.Count && IsAlphanumeric(matches[i + 2]) => a.Height * 0.35,
                ("." or ",", "\"") when right.Italic && (i + 2 == matches.Count ||
                    matches[i + 2].Text == " " || matches[i + 2].Text == Environment.NewLine) => b.Height,
                (_, "\"") when IsItalicLetterOrDigit(left) && right.Italic &&
                    (i + 2 == matches.Count || matches[i + 2].Text == " " || matches[i + 2].Text == Environment.NewLine ||
                     matches[i + 2].Text is "." or "," or "!" or "?") => a.Height * 0.35,
                (_, "'" or "’") when IsItalicLetterOrDigit(left) && right.Italic &&
                    i + 2 < matches.Count && matches[i + 2].Text is "d" or "s" or "m" or "t" &&
                    (i + 3 == matches.Count || matches[i + 3].Text is not ("'" or "’") &&
                        !IsAlphanumeric(matches[i + 3])) => a.Height * 0.35,
                // Short exclamations can set the space threshold from
                // the gap between repeated letters alone ("Ah h!").
                _ when left.Text == right.Text && left.Text is [var letter] && char.IsLetter(letter) && a.Height == b.Height &&
                    FollowedBy(i + 1, "!", 1) => a.Height * 0.21,
                // On short lines such as "Ik..." the ellipsis can lower the
                // space threshold below the side bearings of the capital I.
                ("I", "k") when (i == 1 || string.IsNullOrWhiteSpace(matches[i - 2].Text)) &&
                    (i + 2 == matches.Count || !IsAlphanumeric(matches[i + 2])) => a.Height * 0.25,
                ("-", "-") => Math.Min(a.Width, b.Width) * 0.5,
                (".", ".") when IsEllipsisGap(i) => Math.Min(a.Height, b.Height) * 3,
                (".", _) when StartsWithEllipsis(i) && IsAlphanumeric(right) => a.Height * 1.5,
                ("¿" or "¡", _) when IsAlphanumeric(right) => a.Height * 0.25,
                (_, ",") when IsAlphanumeric(left) => a.Height * 0.15,
                // The gap before an ellipsis can match the tracking
                // between its dots, even after a short lowercase letter.
                (_, ".") when IsAlphanumeric(left) && FollowedBy(i + 1, ".", 2) => Math.Max(b.Height * 1.8, a.Height * 0.25),
                (_, ".") when IsAlphanumeric(left) => Math.Max(Math.Ceiling(b.Height * 1.2), a.Height * 0.25),
                // The hollow hook can inflate the measured gap. Require the
                // opening ¿ so French question spacing is left alone.
                (_, "?") when IsAlphanumeric(left) && matches.FindLastIndex(i - 1, m => m.Text is "¿" or "?") is >= 0 and var mark &&
                              matches[mark].Text == "¿" => b.Height * 0.2,
                // Narrow letters leave extra side bearings before punctuation.
                ("i", "!") when a.Width * 5 <= a.Height && b.Width * 5 <= b.Height => b.Height * 0.3,
                ("è", "?") when left.Italic && right.Italic => b.Height * 0.22,
                (_, ":") when left.Text is [var capital] && char.IsUpper(capital) && i >= 2 &&
                    matches[i - 2].Text is [var prior] && char.IsUpper(prior) &&
                    i + 2 < matches.Count && matches[i + 2].Text == " " => a.Height * 0.27,
                (_, "!") when IsAlphanumeric(left) => Math.Round(b.Height * 0.25, MidpointRounding.AwayFromZero),
                _ => 0,
            };

            if (gap <= limit)
            {
                matches.RemoveAt(i);
            }
        }

        // A space before the next punctuation mark may still be pending removal.
        bool FollowedBy(int index, string mark, int count)
        {
            for (var n = 0; n < count; n++)
            {
                var previous = matches[index].ImageSplitterItem;
                index++;
                if (index < matches.Count && matches[index].Text == " ")
                {
                    index++;
                }

                if (index >= matches.Count || matches[index].Text != mark ||
                    previous?.NikseBitmap is not { } before ||
                    matches[index].ImageSplitterItem is not { NikseBitmap: { } after } next)
                {
                    return false;
                }

                // Do not infer an ellipsis or an attached exclamation mark
                // across a gap that would keep the punctuation separate.
                var gap = next.X - previous.X - before.Width;
                var limit = mark == "." ? Math.Min(before.Height, after.Height) * 3
                    : Math.Round(after.Height * 0.25, MidpointRounding.AwayFromZero);
                if (gap > limit)
                {
                    return false;
                }
            }

            return true;
        }

        bool IsEllipsisGap(int i)
        {
            if (i >= 2 && matches[i - 2].Text == "." || i + 2 < matches.Count && matches[i + 2].Text == ".")
            {
                return true;
            }

            // In ". . ." verify the second gap too before removing the first.
            if (i + 3 >= matches.Count || matches[i + 2].Text != " " || matches[i + 3].Text != "." ||
                matches[i + 3].ImageSplitterItem?.NikseBitmap is not { } last)
            {
                return false;
            }

            var middle = matches[i + 1].ImageSplitterItem!;
            var gap = matches[i + 3].ImageSplitterItem!.X - middle.X - middle.NikseBitmap!.Width;
            return gap > 0 && gap <= Math.Min(middle.NikseBitmap.Height, last.Height) * 3;
        }

        bool StartsWithEllipsis(int i) =>
            i >= 3 && matches[i - 2].Text == "." && matches[i - 3].Text == "." &&
            (i == 3 || matches[i - 4].Text == Environment.NewLine);

        static bool IsAlphanumeric(NOcrChar ch) => ch.Text.Length == 1 && char.IsLetterOrDigit(ch.Text[0]);
    }

    private static bool IsItalicLetterOrDigit(NOcrChar match, bool allowLigatures = false) =>
        match is { Italic: true, Text.Length: > 0, ImageSplitterItem.NikseBitmap: not null } &&
        (match.ExpandCount <= 1 || match.Text is "n" or "m" or "h" or "u") &&
        (match.Text.Length == 1 ? char.IsLetterOrDigit(match.Text[0]) : allowLigatures && match.Text.All(char.IsLetter));

    // Project the outermost ink of each row onto the same slant without
    // allocating a straightened bitmap. Keep the line-relative top offsets.
    private static double ItalicEdge(ImageSplitterItem2 item, bool right, double slant)
    {
        var bitmap = item.NikseBitmap!;
        var edge = right ? double.NegativeInfinity : double.PositiveInfinity;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = right ? bitmap.Width - 1 : 0; x >= 0 && x < bitmap.Width; x += right ? -1 : 1)
            {
                if (bitmap.GetAlpha(x, y) > 150)
                {
                    var position = item.X + x + (item.Top + y) * slant;
                    edge = right ? Math.Max(edge, position) : Math.Min(edge, position);
                    break;
                }
            }
        }

        return edge;
    }

    /// <summary>
    /// Drops word spaces inside numbers. The narrow "1" leaves most of its advance width empty
    /// on both sides, so the gap next to it beats the space threshold while the gaps between
    /// the other digits of the same number do not ("1 5", "1 940", "61 1", "15 1"). Between two
    /// digits (italic too), and from an upright "1" to a period, comma or colon ("1 .21",
    /// "1 :18"), the gap may be up to twice the threshold (a real space there is rare); from an
    /// upright "1" to anything else only slightly above it ("1 van" and "141 - RAF" have a
    /// full word space). Other italic gaps are left alone: the slant already closes them.
    /// <paramref name="pixelsAreSpace"/> is the threshold the line was split with.
    /// </summary>
    public static List<NOcrChar> RemoveFalseSpacesInNumbers(List<NOcrChar> matches, int pixelsAreSpace)
    {
        // A four-digit year followed by a period can end a sentence.
        // A thousands separator follows at most three consecutive digits.
        bool HasShortDigitGroup(int separator)
        {
            var start = separator;
            while (start > 0 && matches[start - 1].Text is [var digit] && char.IsDigit(digit))
            {
                start--;
                if (separator - start > 3)
                {
                    return false;
                }
            }

            return start < separator;
        }

        List<NOcrChar>? deleteItems = null;
        for (var i = 0; i < matches.Count - 1; i++)
        {
            var match = matches[i];
            // A low thousands separator can leave a word-sized gap before
            // three italic digits. Use their height when the threshold is low.
            if (match.Text is "," or "." && i > 0 && i + 4 < matches.Count &&
                HasShortDigitGroup(i) &&
                matches[i + 1].Text == " " && matches[i + 2] is { Italic: true, Text: [var a] } &&
                matches[i + 3].Text is [var b] && matches[i + 4].Text is [var c] &&
                char.IsDigit(a) && char.IsDigit(b) && char.IsDigit(c) &&
                (i + 5 == matches.Count || matches[i + 5].Text is not [var nextDigit, ..] || !char.IsDigit(nextDigit)) &&
                matches[i + 1].ImageSplitterItem?.SpacePixels is > 0 and var gap &&
                (match.Text == "," && gap <= pixelsAreSpace * 1.25 ||
                 matches[i - 1].Italic && matches[i + 3].Italic && matches[i + 4].Italic &&
                 gap <= matches[i + 2].ImageSplitterItem?.NikseBitmap?.Height * 0.3))
            {
                (deleteItems ??= new()).Add(matches[i + 1]);
                continue;
            }

            if (match.Text.Length == 0 || !char.IsDigit(match.Text[match.Text.Length - 1]))
            {
                continue;
            }

            var nextMatch = matches[i + 1];
            var space = nextMatch.ImageSplitterItem;
            if (space == null || space.SpecialCharacter != " " || space.NikseBitmap != null)
            {
                continue;
            }

            var endsWithOne = match.Text.EndsWith('1');
            var following = i + 2 < matches.Count ? matches[i + 2].Text : string.Empty;
            var next = following.Length > 0 ? following[0] : '\0';
            // A whole number followed by a fraction needs the gap before
            // the numerator, even when either side of the gap is a narrow 1.
            if (char.IsDigit(next) && i + 4 < matches.Count && matches[i + 3].Text == "/")
            {
                var end = i + 4;
                while (end < matches.Count && matches[end].Text is [var denominatorDigit] && char.IsDigit(denominatorDigit))
                {
                    end++;
                }

                // A second slash indicates a split date such as "1 2/31/2026".
                if (end > i + 4 && (end == matches.Count || matches[end].Text != "/"))
                {
                    continue;
                }
            }

            // The digit fixer needs the ring joined to the number. Check
            // the entire run before applying either spacing limit so a
            // narrow gap before "One" or "O'Connor" survives as well.
            var zero = endsWithOne && following == "O";
            if (zero)
            {
                var end = i + 3;
                while (end < matches.Count && matches[end].Text == "O")
                {
                    end++;
                }

                if (end < matches.Count && (matches[end].Text is "'" or "’" || matches[end].Text.Any(char.IsLetter)))
                {
                    continue;
                }
            }

            int limit;
            if ((char.IsDigit(next) && (endsWithOne || next == '1')) || zero)
            {
                limit = pixelsAreSpace * 2;
            }
            else if (match.Italic || !endsWithOne)
            {
                continue;
            }
            else if (next is '.' or ',' or ':')
            {
                limit = pixelsAreSpace * 2;
            }
            else
            {
                limit = pixelsAreSpace + Math.Max(1, (int)Math.Round(pixelsAreSpace * 0.3, MidpointRounding.AwayFromZero));
            }

            // Even the extra side bearing of a narrow 1 cannot explain
            // this much clearance before a word ("1 minut", "1.1 billion").
            if (char.IsLower(next) && match.ImageSplitterItem?.NikseBitmap is { } one &&
                space.SpacePixels >= one.Height * 0.6)
            {
                continue;
            }

            if (space.SpacePixels < limit)
            {
                deleteItems ??= new List<NOcrChar>();
                deleteItems.Add(nextMatch);
            }
        }

        if (deleteItems != null)
        {
            foreach (var deleteItem in deleteItems)
            {
                matches.Remove(deleteItem);
            }
        }

        return matches;
    }

    private double FindRelativeThreshold(List<ImageSplitterItem2> letters, List<(int Start, int End, int Height)> lines, int tallest)
    {
        // A line of dots has gaps wider than its own height. Including those in
        // the search can make even word spaces on the text line look too small.
        var gaps = new List<double>();
        foreach (var (start, end, height) in lines)
        {
            if (height <= 0 || height * 2 < tallest)
            {
                continue;
            }

            for (var i = start; i < end; i++)
            {
                var item = letters[i];
                if (item.SpecialCharacter == " " && item.NikseBitmap == null)
                {
                    gaps.Add(item.SpacePixels / (double)height);
                }
            }
        }

        gaps.Sort();
        var bestRatio = 0.0;
        var bestThreshold = -1.0;
        for (var i = 0; i + 1 < gaps.Count; i++)
        {
            var low = gaps[i];
            var high = gaps[i + 1];
            if (high < MinSpace || low > MaxLetterGap || high - low < MinJumpSize)
            {
                continue;
            }

            var ratio = high / Math.Max(low, 0.02);
            if (ratio > bestRatio)
            {
                bestRatio = ratio;
                bestThreshold = (low + high) / 2;
            }
        }

        var overlaps = lines.Count == 2 && letters[lines[0].End].OverlapsPreviousLine;
        lock (_lock)
        {
            if (bestRatio >= MinJumpRatio)
            {
                if (_history.Count >= MaxHistory)
                {
                    _history.RemoveAt(0);
                }

                _history.Add((bestThreshold, overlaps));
                return bestThreshold;
            }

            if (_history.Count > 0)
            {
                // Overlapping lines include long descenders and high accents.
                // Their relative gaps can be smaller, so give ordinary lines
                // twice the weight when estimating an ordinary line's spacing.
                var sorted = new List<double>(_history.Count * 2);
                foreach (var sample in _history)
                {
                    sorted.Add(sample.Threshold);
                    if (!overlaps && !sample.Overlaps)
                    {
                        sorted.Add(sample.Threshold);
                    }
                }

                sorted.Sort();
                return sorted[sorted.Count / 2];
            }
        }

        return DefaultRelativeThreshold;
    }

    // Share of the extra width the glyph bodies leave that counts towards the gap.
    private const double BodyGapWeight = 0.25;

    // The same share once the box gap itself is most of a space already and a glyph overhangs it.
    private const double WideBodyGapWeight = 0.5;
    private const double WideBoxGapShare = 0.6;
    private const double MinOverhangShare = 0.1;
    private const double WideBodyGapShare = 0.30;
    private const double SlantedTopShare = 0.15;

    /// <summary>
    /// Width of each gap item of one text line (indexed from <paramref name="start"/>), widened
    /// by part of the room between the glyph bodies on either side. Overhangs - the hook of
    /// "f", the tail of "y"/"j", the bar of "T" - reach into the space, so the gap between the
    /// boxes understates it ("ofyou", "ifwe", "wasjust"). Only a quarter of the extra counts,
    /// so a kerned pair inside a word ("To", "Ty", box gap near zero) stays a letter gap, and
    /// only between letter-sized glyphs. Once the box gap is already most of the threshold
    /// and a glyph really overhangs it - the arm of "f"/"r"/"T" over its own foot, the hook of
    /// "j" under its own stem (a bold "f je", "r jou", "t jij": box 0.65-0.8, bodies 1.2-1.7 of
    /// the threshold) - half of the extra counts; a kerned pair never gets that far on the
    /// boxes alone. The body gap of "e?" or "n?" is as wide (the hook of "?" is hollow), but
    /// neither glyph overhangs, so that pair keeps the quarter. A wide gap across all
    /// shared rows can count in full for hooks, slanted stems and short arms. The
    /// threshold itself still comes from the box gaps.
    /// </summary>
    private static double[] GetEffectiveGaps(List<ImageSplitterItem2> letters, int start, int end, int height, int threshold)
    {
        var gaps = new double[end - start];
        for (var i = start; i < end; i++)
        {
            var item = letters[i];
            if (item.SpecialCharacter != " " || item.NikseBitmap != null)
            {
                continue;
            }

            gaps[i - start] = item.SpacePixels;
            var before = i - 1;
            while (before >= start && letters[before].NikseBitmap == null)
            {
                before--;
            }

            var after = i + 1;
            while (after < end && letters[after].NikseBitmap == null)
            {
                after++;
            }

            // Letters on both sides: an apostrophe, quote or period shares few rows with its
            // neighbour, and a colon is two dots - their "body gap" says nothing about the space.
            if (before >= start && after < end &&
                IsLetterSized(letters[before].NikseBitmap!, height) &&
                IsLetterSized(letters[after].NikseBitmap!, height))
            {
                var body = BodyGap(letters[before], letters[after]);
                if (body > item.SpacePixels)
                {
                    var left = letters[before].NikseBitmap!;
                    var right = letters[after].NikseBitmap!;
                    var minOverhang = Math.Max(2, height * MinOverhangShare);
                    var hook = LeftOverhang(right, right.Height / 2);
                    var weight = BodyGapWeight;
                    var arm = RightOverhang(left);
                    if (arm + hook >= minOverhang)
                    {
                        // A hooked j or a slanted letter can almost fill a word space
                        // ("probeer je", "haar jongen"). Trust a wide gap on every
                        // shared row for these or an x-height arm ("r"). A full-height
                        // upright T overhangs its neighbour even within "To".
                        // A wide capital A also has empty space at its upper
                        // left. Counting it as a hook splits "WAS" and "TA".
                        var narrowHook = hook >= minOverhang && right.Width * 4 <= right.Height * 3;
                        if (body >= height * WideBodyGapShare &&
                            (narrowHook || letters[before].Top >= minOverhang ||
                             LeftOverhang(left, left.Height / 4) >= left.Height * SlantedTopShare))
                        {
                            weight = 1;
                        }
                        else if (item.SpacePixels >= threshold * WideBoxGapShare)
                        {
                            // The crossbar of a narrow f is level with the top of v
                            // or w ("Vijf van", "of we"). It hides a word space even
                            // on the closest shared row. Measure from the stem too.
                            if (left.Width * 2 <= left.Height && arm >= minOverhang &&
                                letters[after].Top - letters[before].Top >= minOverhang)
                            {
                                body = Math.Max(body, item.SpacePixels + arm);
                            }

                            weight = WideBodyGapWeight;
                        }
                    }

                    gaps[i - start] = item.SpacePixels + weight * (body - item.SpacePixels);
                }
            }
        }

        return gaps;
    }

    /// <summary>
    /// How far the glyph's box reaches right of its ink in the lower half of its rows: the arm
    /// of "f", "r" and "t", the bar of "T", the open top of "V" and "W". Zero for "n", "e", "o".
    /// </summary>
    private static int RightOverhang(NikseBitmap2 bitmap)
    {
        var right = -1;
        for (var y = bitmap.Height / 2; y < bitmap.Height; y++)
        {
            for (var x = bitmap.Width - 1; x > right; x--)
            {
                if (bitmap.GetAlpha(x, y) > 150)
                {
                    right = x;
                    break;
                }
            }
        }

        return right < 0 ? 0 : bitmap.Width - 1 - right;
    }

    /// <summary>
    /// How far the glyph extends left of the ink in its first few rows. The upper
    /// half reveals the hook of "j", the upper quarter the lean of an italic stem.
    /// </summary>
    private static int LeftOverhang(NikseBitmap2 bitmap, int rows)
    {
        var left = int.MaxValue;
        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < left && x < bitmap.Width; x++)
            {
                if (bitmap.GetAlpha(x, y) > 150)
                {
                    left = x;
                    break;
                }
            }
        }

        return left == int.MaxValue ? 0 : left;
    }

    /// <summary>At least 45% of the line height, with ink on at least three quarters of its rows.</summary>
    private static bool IsLetterSized(NikseBitmap2 bitmap, int lineHeight)
    {
        if (bitmap.Height * 100 < lineHeight * 45)
        {
            return false;
        }

        var inkRows = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetAlpha(x, y) > 150)
                {
                    inkRows++;
                    break;
                }
            }
        }

        return inkRows * 4 >= bitmap.Height * 3;
    }

    /// <summary>
    /// Closest horizontal distance between the ink of <paramref name="left"/> and
    /// <paramref name="right"/> on the rows where both have ink, or -1 when no row has both.
    /// </summary>
    private static int BodyGap(ImageSplitterItem2 left, ImageSplitterItem2 right)
    {
        var a = left.NikseBitmap!;
        var b = right.NikseBitmap!;
        var top = Math.Max(left.Top, right.Top);
        var bottom = Math.Min(left.Top + a.Height, right.Top + b.Height);
        var best = int.MaxValue;
        for (var y = top; y < bottom; y++)
        {
            var rightEdge = -1;
            for (var x = a.Width - 1; x >= 0; x--)
            {
                if (a.GetAlpha(x, y - left.Top) > 150)
                {
                    rightEdge = left.X + x;
                    break;
                }
            }

            if (rightEdge < 0)
            {
                continue;
            }

            for (var x = 0; x < b.Width; x++)
            {
                if (b.GetAlpha(x, y - right.Top) > 150)
                {
                    best = Math.Min(best, right.X + x - rightEdge - 1);
                    break;
                }
            }
        }

        return best == int.MaxValue ? -1 : best;
    }

    /// <summary>Item ranges per text line (end exclusive, at the line break) with the line's ink height.</summary>
    private static List<(int Start, int End, int Height)> GetLines(List<ImageSplitterItem2> letters)
    {
        var lines = new List<(int, int, int)>();
        var start = 0;
        while (start <= letters.Count)
        {
            var end = start;
            var top = int.MaxValue;
            var bottom = int.MinValue;
            while (end < letters.Count && letters[end].SpecialCharacter != Environment.NewLine)
            {
                var bitmap = letters[end].NikseBitmap;
                if (bitmap != null)
                {
                    top = Math.Min(top, letters[end].Top);
                    bottom = Math.Max(bottom, letters[end].Top + bitmap.Height);
                }

                end++;
            }

            lines.Add((start, end, bottom > top ? bottom - top : 0));
            if (end >= letters.Count)
            {
                break;
            }

            start = end + 1;
        }

        return lines;
    }
}
