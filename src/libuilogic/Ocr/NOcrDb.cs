using System.IO.Compression;
using System.Text;

namespace Nikse.SubtitleEdit.UiLogic.Ocr;

public class NOcrDb
{
    public string FileName { get; set; }
    public List<NOcrChar> OcrCharacters = new();
    public List<NOcrChar> OcrCharactersExpanded = new();

    public int TotalCharacterCount => OcrCharacters.Count + OcrCharactersExpanded.Count;

    private const string Version = "V2";

    // An expanded or single match with too few lines matches almost anything of similar
    // dimensions, so skip it. (Reject the trivial 0-lines case that would let any entry with
    // the right dimensions win against a properly-trained match.)
    private const int MinLinesForExpandedMatch = 1;
    private const int MinLinesForSingleMatch = 1;

    private bool _preferGraveI;
    private bool _spanish;
    private bool _english;
    private bool _dutch;
    private bool _french;
    private bool _italian;
    private bool _german;
    private bool _swedish;
    private bool _norwegian;
    private bool _slovenian;
    private bool _polish;

    // Italian and Vietnamese use ì regularly. Language only breaks ties for
    // ambiguous marks, since a subtitle can switch languages mid-sentence.
    public void SetLanguageHint(string? language)
    {
        var code = language?.Split('-', '_')[0].ToLowerInvariant();
        var preferGraveI = code is "it" or "ita" or "vi" or "vie";
        lock (_lock)
        {
            _italian = code is "it" or "ita";
            _swedish = code is "sv" or "swe";
            _norwegian = code is "no" or "nb" or "nn" or "nor" or "nob" or "nno";
            _polish = code is "pl" or "pol";
            _slovenian = code is "sl" or "slv";
            _german = code is "de" or "deu" or "ger";
            _french = code is "fr" or "fra" or "fre";
            _dutch = code is "nl" or "nld" or "dut";
            _english = code is "en" or "eng";
            _spanish = code is "es" or "spa";
            if (_preferGraveI != preferGraveI)
            {
                _preferGraveI = preferGraveI;
                InvalidateCaches();
            }
        }
    }

    public NOcrDb(string fileName)
    {
        FileName = fileName;
        LoadOcrCharacters();
    }

    public NOcrDb(NOcrDb db, string fileName)
    {
        FileName = fileName;

        _preferGraveI = db._preferGraveI;
        _dutch = db._dutch;
        _italian = db._italian;
        _swedish = db._swedish;
        _norwegian = db._norwegian;
        _slovenian = db._slovenian;
        _polish = db._polish;
        _german = db._german;
        _french = db._french;
        _english = db._english;
        _spanish = db._spanish;
        OcrCharacters = new List<NOcrChar>(db.OcrCharacters);
        OcrCharactersExpanded = new List<NOcrChar>(db.OcrCharactersExpanded);
    }

    public IEnumerable<NOcrChar> OcrCharactersCombined => OcrCharacters.Concat(OcrCharactersExpanded);

    private readonly Lock _lock = new();

    // Subtitle lines repeat the same glyph bitmaps over and over, so cache match results per
    // exact pixel content. Unmatched glyphs benefit the most: a "no match" previously re-ran the
    // whole pass cascade against the full database for every occurrence. The cache is cleared on
    // any mutation (Add/Remove/Load) and on Save, because the edit dialogs mutate the character
    // lists/lines directly and always call Save afterwards.
    private readonly Dictionary<MatchCacheKey, MatchCacheEntry> _matchCache = new();
    private const int MatchCacheMaxEntries = 5000;

    // Exact-match candidates bucketed by (width, height) so the exact pass doesn't scan the
    // whole single-character list per glyph. Rebuilt lazily after mutations; insertion order is
    // preserved within a bucket so the first-match-wins semantics are unchanged.
    private Dictionary<long, List<NOcrChar>>? _exactSizeIndex;

    private sealed class MatchCacheEntry
    {
        public NOcrChar? ExactMatch;
        public NOcrChar? SingleMatch;
    }

    private readonly struct MatchCacheKey : IEquatable<MatchCacheKey>
    {
        private readonly byte[] _pixels;
        private readonly int _width;
        private readonly int _topMargin;
        private readonly int _maxWrongPixels;
        private readonly bool _deepSeek;
        private readonly bool _lastDitch;
        private readonly double _italicFactor;
        private readonly BaselinePlacement _placement;
        private readonly int _hashCode;

        public MatchCacheKey(NikseBitmap2 bitmap, int topMargin, bool deepSeek, int maxWrongPixels, bool lastDitch, double italicFactor, BaselinePlacement placement)
        {
            _pixels = bitmap.GetPixelData().ToArray();
            _width = bitmap.Width;
            _topMargin = topMargin;
            _maxWrongPixels = maxWrongPixels;
            _deepSeek = deepSeek;
            _lastDitch = lastDitch;
            _italicFactor = italicFactor;
            _placement = placement;

            // FNV-1a over the pixel bytes plus the match parameters.
            var hash = unchecked((int)2166136261);
            foreach (var b in _pixels)
            {
                hash = unchecked((hash ^ b) * 16777619);
            }

            hash = unchecked((hash ^ _width) * 16777619);
            hash = unchecked((hash ^ _topMargin) * 16777619);
            hash = unchecked((hash ^ _maxWrongPixels) * 16777619);
            hash = unchecked((hash ^ (_deepSeek ? 1 : 0) ^ (_lastDitch ? 2 : 0)) * 16777619);
            hash = unchecked((hash ^ _italicFactor.GetHashCode()) * 16777619);
            hash = unchecked((hash ^ (int)_placement) * 16777619);
            _hashCode = hash;
        }

        public bool Equals(MatchCacheKey other)
        {
            return _hashCode == other._hashCode &&
                   _width == other._width &&
                   _topMargin == other._topMargin &&
                   _maxWrongPixels == other._maxWrongPixels &&
                   _deepSeek == other._deepSeek &&
                   _lastDitch == other._lastDitch &&
                   _italicFactor.Equals(other._italicFactor) &&
                   _placement == other._placement &&
                   _pixels.AsSpan().SequenceEqual(other._pixels);
        }

        public override bool Equals(object? obj) => obj is MatchCacheKey other && Equals(other);

        public override int GetHashCode() => _hashCode;
    }

    private void InvalidateCaches()
    {
        _matchCache.Clear();
        _exactSizeIndex = null;
    }

    public void Save()
    {
        lock (_lock)
        {
            var tempFileName = FileName + ".tmp";

            // Characters are written a byte at a time - buffered, so the deflater gets 64 KB
            // writes instead of ~2.5 million single-byte ones.
            using (var gz = new GZipStream(File.Create(tempFileName), CompressionMode.Compress))
            using (var buffered = new BufferedStream(gz, 1 << 16))
            {
                var versionBuffer = Encoding.ASCII.GetBytes(Version);
                buffered.Write(versionBuffer, 0, versionBuffer.Length);

                foreach (var ocrChar in OcrCharacters)
                {
                    ocrChar.Save(buffered);
                }

                foreach (var ocrChar in OcrCharactersExpanded)
                {
                    ocrChar.Save(buffered);
                }
            }

            File.Move(tempFileName, FileName, overwrite: true);

            // The edit dialogs mutate OcrCharacters/character lines directly and then call
            // Save, so treat Save as a mutation barrier for the caches.
            InvalidateCaches();
        }
    }

    public void LoadOcrCharacters()
    {
        lock (_lock)
        {
            var list = new List<NOcrChar>();
            var listExpanded = new List<NOcrChar>();

            if (!File.Exists(FileName))
            {
                OcrCharacters = list;
                OcrCharactersExpanded = listExpanded;
                InvalidateCaches();
                return;
            }

            byte[] buffer;
            using (var stream = new MemoryStream())
            {
                using (var gz = new GZipStream(File.OpenRead(FileName), CompressionMode.Decompress))
                {
                    gz.CopyTo(stream);
                }

                buffer = stream.ToArray();
            }

            var versionBuffer = Encoding.ASCII.GetBytes(Version);
            var isVersion2 = buffer.Length >= versionBuffer.Length &&
                             buffer.AsSpan(0, versionBuffer.Length).SequenceEqual(versionBuffer);
            var position = isVersion2 ? versionBuffer.Length : 0;
            var done = false;
            while (!done)
            {
                var ocrChar = new NOcrChar(ref position, buffer, isVersion2);
                if (ocrChar.LoadedOk)
                {
                    if (ocrChar.ExpandCount > 0)
                    {
                        listExpanded.Add(ocrChar);
                    }
                    else
                    {
                        list.Add(ocrChar);
                    }
                }
                else
                {
                    done = true;
                }
            }

            OcrCharacters = list;
            OcrCharactersExpanded = listExpanded;
            InvalidateCaches();
        }
    }

    public void Add(NOcrChar ocrChar)
    {
        lock (_lock)
        {
            if (ocrChar.ExpandCount > 0)
            {
                OcrCharactersExpanded.Insert(0, ocrChar);
            }
            else
            {
                OcrCharacters.Insert(0, ocrChar);
            }

            InvalidateCaches();
        }
    }

    public void Remove(NOcrChar ocrChar)
    {
        lock (_lock)
        {
            if (ocrChar.ExpandCount > 0)
            {
                OcrCharactersExpanded.Remove(ocrChar);
            }
            else
            {
                OcrCharacters.Remove(ocrChar);
            }

            InvalidateCaches();
        }
    }

    public NOcrChar? GetMatchExpanded(NikseBitmap2 nikseBitmap, ImageSplitterItem2 targetItem, int listIndex, List<ImageSplitterItem2> list)
    {
        if (targetItem.NikseBitmap == null || listIndex < 0 || listIndex + 1 >= list.Count || list[listIndex + 1].NikseBitmap == null)
        {
            return null;
        }

        // Templates covering the same number of pieces share their bounds.
        // Check the cheap size limits before walking any foreground lines.
        Span<OcrPoint> sizes = stackalloc OcrPoint[8];
        sizes.Clear();
        var w = targetItem.NikseBitmap.Width;
        for (var i = 0; i < OcrCharactersExpanded.Count; i++)
        {
            var oc = OcrCharactersExpanded[i];
            if (oc.ExpandCount > 1 && oc.Width > w && targetItem.X + oc.Width < nikseBitmap.Width &&
                oc.LinesForeground.Count + oc.LinesBackground.Count >= MinLinesForExpandedMatch)
            {
                var size = GroupSize(sizes, oc.ExpandCount);
                var tolerance = oc.ExactOnly ? 0 : 2;
                if (Math.Abs(size.X - oc.Width) <= tolerance && Math.Abs(size.Y - oc.Height) <= tolerance &&
                    IsExpandedLineMatch(oc, targetItem, nikseBitmap, list, listIndex) &&
                    IsPlausibleGroup(oc, list, listIndex))
                {
                    return oc;
                }
            }
        }

        for (var i = 0; i < OcrCharactersExpanded.Count; i++)
        {
            var oc = OcrCharactersExpanded[i];
            if (!oc.ExactOnly && oc.ExpandCount > 1 && oc.Width > w && targetItem.X + oc.Width < nikseBitmap.Width &&
                oc.LinesForeground.Count + oc.LinesBackground.Count >= MinLinesForExpandedMatch)
            {
                var size = GroupSize(sizes, oc.ExpandCount);
                if (size.X <= 0 || size.Y <= 0)
                {
                    continue;
                }

                var heightToWidthPercent = size.Y * 100.0 / size.X;
                if (Math.Abs(heightToWidthPercent - oc.HeightToWidthPercent) < 15 &&
                    Math.Abs(size.X - oc.Width) < 25 && Math.Abs(size.Y - oc.Height) < 20 &&
                    IsScaleRatioSane(size.X, oc.Width) && IsScaleRatioSane(size.Y, oc.Height) &&
                    IsExpandedLineMatchScaled(oc, targetItem, nikseBitmap, size.X, size.Y, list, listIndex) &&
                    IsPlausibleGroup(oc, list, listIndex))
                {
                    return oc;
                }
            }
        }

        return null;

        OcrPoint GroupSize(Span<OcrPoint> cache, int count)
        {
            if (count >= cache.Length)
            {
                return GetTotalSize(listIndex, list, count);
            }

            if (cache[count].X == 0)
            {
                cache[count] = GetTotalSize(listIndex, list, count);
            }

            return cache[count];
        }
    }

    /// <summary>
    /// An accented letter split into parts ("û" as "u" plus a separate "^") has every part but
    /// the letter itself above the letter's top. Two bars side by side ("ll") or a bar with an
    /// apostrophe next to its top ("I'") fit a slanted "û"/"ù" entry scaled onto them, but no
    /// part of those sits above the other.
    /// </summary>
    private static bool IsPlausibleGroup(NOcrChar oc, List<ImageSplitterItem2> list, int listIndex)
    {
        if (oc.Text.Length != 1 || !char.IsLetter(oc.Text[0]) ||
            oc.Text.Normalize(System.Text.NormalizationForm.FormD).Length < 2 ||
            listIndex < 0 || listIndex + oc.ExpandCount > list.Count)
        {
            return true;
        }

        var parts = list.GetRange(listIndex, oc.ExpandCount);
        if (parts.Any(p => p.NikseBitmap == null))
        {
            return true;
        }

        var letter = parts.MaxBy(p => p.NikseBitmap!.Height)!;
        var tolerance = Math.Max(2, letter.NikseBitmap!.Height / 6);
        return parts.All(p => p == letter || p.Top + p.NikseBitmap!.Height <= letter.Top + tolerance);
    }

    /// <summary>
    /// The scaled expanded pass may only bridge a moderate size difference between the trained
    /// character and the target group. Without this gate the absolute size deltas (±25/±20 px)
    /// let a tiny two-part glyph (a 10x12 double quote) be "scaled" onto a letter-pair group
    /// three to four times its size.
    /// </summary>
    private static bool IsScaleRatioSane(int targetSize, int charSize)
    {
        if (targetSize <= 0 || charSize <= 0)
        {
            return false;
        }

        var big = Math.Max(targetSize, charSize);
        var small = Math.Min(targetSize, charSize);
        return big * 2 <= small * 5; // ratio <= 2.5
    }

    /// <summary>
    /// Scaled expanded match against the actual bounding box of the target group. The old
    /// "scaled" pass walked the character's lines at the character's own size, so an expanded
    /// glyph (e.g. a two-part quote) rendered at a different size than it was trained at could
    /// essentially never match; the single-part fallback then turned every cross-size " into '.
    /// The error budget scales with the number of line points actually walked (~5%), NOT with
    /// the target area: measured legit scaled matches stay under ~2-3% wrong points, while a
    /// wrong expanded character claiming a group of ordinary neighboring letters (e.g. a
    /// trained "fi" pair swallowing "t"+"i") runs at 9%+. An area-based budget grows with the
    /// group being claimed, so it was loosest exactly for those letter-pair steals.
    /// </summary>
    /// <summary>
    /// The scaled pass stretches an entry over a group up to 25 px wider than it was drawn
    /// with, and tolerates a few misplaced points. An entry drawn with a handful of lines then
    /// fits almost any group of the right size: a shipped "%" with five lines claimed a dialog
    /// dash plus an opening quote, its lines all landing on the dash and one quote stroke. A
    /// match that claims a piece none of its foreground lines touches says nothing about that
    /// piece, so every claimed piece must be hit. (The exact pass keeps its own, stricter walk.)
    /// </summary>
    private static bool IsExpandedLineMatchScaled(NOcrChar oc, ImageSplitterItem2 targetItem, NikseBitmap2 nikseBitmap, int targetWidth, int targetHeight, List<ImageSplitterItem2> list, int listIndex)
    {
        var errors = 0;
        var points = 0;
        var scaledMarginTop = (int)Math.Round(oc.MarginTop * targetHeight / (double)Math.Max(1, oc.Height), MidpointRounding.AwayFromZero);
        var originY = targetItem.Y - scaledMarginTop;
        var pieceCount = Math.Min(oc.ExpandCount, list.Count - listIndex);
        Span<bool> touched = pieceCount <= 16 ? stackalloc bool[pieceCount] : new bool[pieceCount];

        foreach (var op in oc.LinesForeground)
        {
            foreach (var point in op.ScaledWalkPoints(oc, targetWidth, targetHeight))
            {
                points++;
                var p = new OcrPoint(point.X + targetItem.X, point.Y + originY);
                // Out-of-bounds foreground points can't be on text - count them as errors.
                var piece = p.X < 0 || p.Y < 0 || p.X >= nikseBitmap.Width || p.Y >= nikseBitmap.Height
                    ? -1
                    : GroupForegroundPiece(list, listIndex, oc.ExpandCount, p.X, p.Y);
                if (piece < 0)
                {
                    errors++;
                }
                else
                {
                    touched[piece] = true;
                }
            }
        }

        for (var i = 0; i < pieceCount; i++)
        {
            if (!touched[i] && list[listIndex + i].NikseBitmap != null)
            {
                return false;
            }
        }

        foreach (var op in oc.LinesBackground)
        {
            foreach (var point in op.ScaledWalkPoints(oc, targetWidth, targetHeight))
            {
                points++;
                var p = new OcrPoint(point.X + targetItem.X, point.Y + originY);
                // Out-of-bounds background points are definitionally "not on text" - fine.
                if (p.X < 0 || p.Y < 0 || p.X >= nikseBitmap.Width || p.Y >= nikseBitmap.Height)
                {
                    continue;
                }

                if (nikseBitmap.GetAlpha(p.X, p.Y) > 150)
                {
                    errors++;
                }
            }
        }

        // A whole word fragment can hide a wrong letter among many correct points
        // ("Indo" fitted "ladu" in "Enceladus"). Require a close fit when scaling it.
        if (oc.Text.Length >= 3 && oc.Text.Length == oc.ExpandCount && oc.Text.All(char.IsLetter))
        {
            // A scaled capital at the start of a fragment inside a word is
            // particularly suspect ("saludos" read as "saIndos").
            if (listIndex > 0 && list[listIndex - 1].NikseBitmap != null && char.IsUpper(oc.Text[0]))
            {
                return errors == 0;
            }

            return errors <= points / 100;
        }

        return errors <= Math.Max(4, points / 20);
    }

    private static bool IsExpandedLineMatch(NOcrChar oc, ImageSplitterItem2 targetItem, NikseBitmap2 nikseBitmap, List<ImageSplitterItem2> list, int listIndex)
    {
        foreach (var op in oc.LinesForeground)
        {
            foreach (var point in op.WalkPoints())
            {
                var p = new OcrPoint(point.X + targetItem.X, point.Y + targetItem.Y - oc.MarginTop);
                // A foreground line point that falls outside the parent bitmap can't possibly be
                // on text — reject the match. (Previously negative Y was silently skipped, which
                // let large-MarginTop expanded chars match by leaving the upper part of every
                // line unchecked.)
                if (p.X < 0 || p.Y < 0 || p.X >= nikseBitmap.Width || p.Y >= nikseBitmap.Height)
                {
                    return false;
                }

                if (!IsGroupForeground(list, listIndex, oc.ExpandCount, p.X, p.Y))
                {
                    return false;
                }
            }
        }

        foreach (var op in oc.LinesBackground)
        {
            foreach (var point in op.WalkPoints())
            {
                var p = new OcrPoint(point.X + targetItem.X, point.Y + targetItem.Y - oc.MarginTop);
                // For background lines, points that fall outside the bitmap are definitionally
                // "not on text", so they pass; only in-bounds points that turn out to be on text
                // (alpha > 150) cause a failure.
                if (p.X < 0 || p.Y < 0 || p.X >= nikseBitmap.Width || p.Y >= nikseBitmap.Height)
                {
                    continue;
                }

                if (nikseBitmap.GetAlpha(p.X, p.Y) > 150)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Foreground test for an expanded candidate: the parent-bitmap pixel at (x, y) counts only
    /// when it belongs to one of the splitter items the candidate would claim. Sampling the
    /// parent bitmap directly let ink of a neighbouring, already-matched glyph satisfy the
    /// candidate's lines - in italic "I'll" the apostrophe sits inside the x-range of the first
    /// "l", so a trained "'ll" still matched when the scan started at that "l", and the
    /// apostrophe came out twice (#14768). Every group item is a disjoint cut of the parent
    /// bitmap, so its own pixels are the group's ink.
    /// </summary>
    private static bool IsGroupForeground(List<ImageSplitterItem2> list, int listIndex, int count, int x, int y)
    {
        return GroupForegroundPiece(list, listIndex, count, x, y) >= 0;
    }

    /// <summary>Index (from the group start) of the claimed piece with ink at (x, y), or -1.</summary>
    private static int GroupForegroundPiece(List<ImageSplitterItem2> list, int listIndex, int count, int x, int y)
    {
        var end = Math.Min(list.Count, listIndex + count);
        for (var i = listIndex; i < end; i++)
        {
            var item = list[i];
            var bmp = item.NikseBitmap;
            if (bmp == null)
            {
                continue;
            }

            var localX = x - item.X;
            var localY = y - item.Y;
            if (localX >= 0 && localY >= 0 && localX < bmp.Width && localY < bmp.Height && bmp.GetAlpha(localX, localY) > 150)
            {
                return i - listIndex;
            }
        }

        return -1;
    }

    private static OcrPoint GetTotalSize(int listIndex, List<ImageSplitterItem2> items, int count)
    {
        if (listIndex + count > items.Count)
        {
            return new OcrPoint(-100, -100);
        }

        var minimumX = int.MaxValue;
        var maximumX = int.MinValue;
        var minimumY = int.MaxValue;
        var maximumY = int.MinValue;

        for (var idx = listIndex; idx < listIndex + count; idx++)
        {
            var item = items[idx];
            if (item.NikseBitmap == null)
            {
                return new OcrPoint(-100, -100);
            }

            if (item.Y < minimumY)
            {
                minimumY = item.Y;
            }

            if (item.Y + item.NikseBitmap.Height > maximumY)
            {
                maximumY = item.Y + item.NikseBitmap.Height;
            }

            if (item.X < minimumX)
            {
                minimumX = item.X;
            }

            if (item.X + item.NikseBitmap.Width > maximumX)
            {
                maximumX = item.X + item.NikseBitmap.Width;
            }
        }

        return new OcrPoint(maximumX - minimumX, maximumY - minimumY);
    }

    /// <param name="italicFactor">
    /// When greater than zero, a glyph that matches nothing upright is de-slanted by this factor
    /// and matched again; a hit is returned as italic. Italic subtitles otherwise fail to match
    /// against upright characters. Pass 0 to disable.
    /// </param>
    public NOcrChar? GetMatch(NikseBitmap2 parentBitmap, List<ImageSplitterItem2> list, ImageSplitterItem2 item, int topMargin, bool deepSeek, int maxWrongPixels, bool lastDitch = false, double italicFactor = 0)
    {
        if (item.NikseBitmap == null)
        {
            return null;
        }

        var placement = GetBaselinePlacement(list, item);
        var match = GetMatch(parentBitmap, list, item, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor, placement);
        if (placement == BaselinePlacement.OnBaseline && match is { Text: "„", ExpandCount: 2 })
        {
            // Both halves of a low quote are commas. A comma and a period side by side (",..")
            // fit a two-part "„" entry too - keep the first glyph on its own then.
            var index = list.IndexOf(item);
            if (index + 1 < list.Count && !HangsBelowBaseline(list[index + 1]))
            {
                match = GetMatchSingle(item.NikseBitmap, topMargin, deepSeek, maxWrongPixels, lastDitch, placement: placement);
            }
        }

        // In French l'"...", the last two of three raised strokes form
        // the opening quote. Leave that closer pair for the next match.
        if (_french && match is { Text: "\"", ExpandCount: 2 } &&
            IsApostropheBeforeQuote(list, list.IndexOf(item)))
        {
            return new NOcrChar(match) { Text = "'", ExpandCount = 0 };
        }

        match ??= MatchUnplacedMark(item, placement, list);
        match = MatchStrokedLInLine(match, list, item, topMargin);
        // A capital-height bar standing alone at the start of an English
        // sentence can match a raised quote or a lowercase l at DVD sizes.
        if (_english && match is { Text: "'" or "l", ExpandCount: <= 1 } && list.Count > 2 &&
            list[0] == item && list[1].SpecialCharacter == " " && item.Baseline is > 0 and var baseline &&
            item.Top <= 1 && item.NikseBitmap.Height >= baseline - 1 &&
            item.NikseBitmap.Width * 4 <= item.NikseBitmap.Height)
        {
            return new NOcrChar(match) { Text = "I" };
        }

        if (match is { Text: "I" or "l", ExpandCount: <= 1 })
        {
            match = ResolveBar(match, parentBitmap, list, item, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor);
        }

        // Batch matching has no configured shear. For an apparent slash
        // only, check the default slant before accepting it in italic text.
        match = ResolveItalicSlash(match, parentBitmap, list, item, topMargin, deepSeek, maxWrongPixels, lastDitch,
            lastDitch && italicFactor == 0 ? 0.2 : italicFactor);
        return PlaceMark(match, placement, item);
    }

    private static bool IsApostropheBeforeQuote(List<ImageSplitterItem2> list, int index)
    {
        if (index < 0 || index + 2 >= list.Count ||
            list[index] is not { NikseBitmap: { } a } first ||
            list[index + 1] is not { NikseBitmap: { } b } second ||
            list[index + 2] is not { NikseBitmap: { } c } third)
        {
            return false;
        }

        var gap = second.X - first.X - a.Width;
        var quoteGap = third.X - second.X - b.Width;
        return quoteGap >= 0 && quoteGap < gap && gap <= a.Height / 2 &&
               Math.Abs(first.Top - third.Top) <= 1 && Math.Abs(a.Height - c.Height) <= 1 &&
               Math.Abs(a.Width - c.Width) <= 1;
    }

    // A solid bar can be identical in "I" and "l". Resolve it outside the
    // bitmap cache so that "I" and "playing" can coexist in the same font.
    private NOcrChar ResolveBar(NOcrChar match, NikseBitmap2 parentBitmap, List<ImageSplitterItem2> list, ImageSplitterItem2 item, int topMargin, bool deepSeek, int maxWrongPixels, bool lastDitch, double italicFactor)
    {
        var bitmap = item.NikseBitmap!;
        var scaled = bitmap.Width != match.Width || bitmap.Height != match.Height;
        var index = list.IndexOf(item);
        if (index < 0)
        {
            return match;
        }

        string Adjacent(int offset) => GetAdjacentText(parentBitmap, list, index + offset, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor);
        string BeyondBars(int direction) => SkipBars(parentBitmap, list, index, direction, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor);

        // A solid vertical stroke has no shape information to distinguish I
        // from l, even when only one of them was trained at this exact size.
        if ((_french || _german) && !match.Italic && bitmap.Width * 4 <= bitmap.Height &&
            IsSolidBar(bitmap))
        {
            if (_german && match.Text == "l" && Adjacent(-1) is "" or "-" or "–" or "—" or "\"" &&
                Adjacent(1) is "c" or "C" && Adjacent(2) == "h" && Adjacent(3) is "" or "." or "," or "!" or "?")
            {
                return new NOcrChar(match) { Text = "I" };
            }

            // The second stroke of French "Ils" can be a capital I in
            // the database. Require a short plural s and a word boundary.
            if (_french && match.Text == "I" && Adjacent(-1) == "I" && Adjacent(-2) is "" or "-" or "–" or "—" &&
                Adjacent(1) is "s" or "S" && list[index + 1].Top > item.Top + bitmap.Height / 8 &&
                Adjacent(2) == "" && IsSentenceStart(parentBitmap, list, index - 1, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor))
            {
                return new NOcrChar(match) { Text = "l" };
            }

            // Only a sentence-initial pair followed by a word, not a Roman
            // numeral after a name or the last two strokes of III.
            if (_french && match.Text == "I" && Adjacent(-1) == "I" && Adjacent(-2) is "" or "-" or "–" or "—" &&
                index + 2 < list.Count && list[index + 1].SpecialCharacter == " " &&
                Adjacent(2) is { Length: > 0 } word && (char.IsLower(word[0]) ||
                 char.IsUpper(word[0]) && list[index + 2].Top > item.Top + bitmap.Height / 8) &&
                (index == 1 || list[index - 2].SpecialCharacter == Environment.NewLine ||
                 Adjacent(-2) != "" || IsSentenceStart(parentBitmap, list, index, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor)))
            {
                return new NOcrChar(match) { Text = "l" };
            }
        }

        // A word in English can start with Ipp (Ippei), but not lpp.
        // Require two actual descenders so a capital abbreviation stays intact.
        if (_english && match.Text == "l" && !match.Italic && bitmap.Width * 3 <= bitmap.Height &&
            index + 3 < list.Count && HangsBelowBaseline(list[index + 1]) && HangsBelowBaseline(list[index + 2]) &&
            IsSolidBar(bitmap, allowedMissingCorners: 2) && Adjacent(-1) is "" or "-" or "–" or "—" &&
            Adjacent(1) is "p" or "P" && Adjacent(2) is "p" or "P" && Adjacent(3) is "a" or "e" or "i" or "o" or "u" &&
            OcrCharacters.Any(c => c.Text == "I"))
        {
            return new NOcrChar(match) { Text = "I" };
        }

        // Context may break a tie between identical bars, but must preserve a distinct trained glyph.
        if (!scaled && IsMatch(bitmap, match, 0))
        {
            var alternative = match.Text == "I" ? "l" : "I";
            // Some English and Spanish fonts use an identical plain stroke for I and l.
            // A rounded corner can leave a single unfilled pixel. Let the
            // existing word rules decide instead of training a competing bar
            // that would also match other fonts when scaled.
            var plainStroke = (_english && match.Text == "I" || _spanish && match.Text == "l") && !match.Italic &&
                              bitmap.Width * 4 <= bitmap.Height && IsSolidBar(bitmap, allowedMissingCorners: 1);
            if (!plainStroke && GetExactMatchSingle(bitmap, match.MarginTop, requiredText: alternative) == null)
            {
                return match;
            }
        }

        var text = match.Text;
        var previous = BeyondBars(-1);
        // The second half of an expanded opening quote looks like a lone
        // apostrophe when queried independently of its first half.
        var afterElision = _french && previous is "'" or "’";
        var quoted = (previous is "'" or "’") && Adjacent(-2) == "\"";
        if (match.Italic && previous == "m" && Adjacent(1) == "h" && Adjacent(-2) == "k" &&
            bitmap.Width * 4 > bitmap.Height && OcrCharacters.Any(c => c.Text == "/"))
        {
            // The slash in km/h can fit a slanted bar.
            return new NOcrChar(match) { Text = "/", Italic = false };
        }

        // Identical bars in French Il/Ils and Spanish llama have different
        // readings. Check the word boundary before skipping either bar.
        if ((_french || _italian) && previous.Length == 0 && Adjacent(-1) == "" && Adjacent(1) is "l" or "I" &&
            (text == "l" || match.Italic) && Adjacent(2) is "" or "s" or "S")
        {
            text = "I";
        }
        else if (_french && match.Italic && previous.Length == 0 && Adjacent(-2) == "" &&
                 Adjacent(-1) is "l" or "I" && Adjacent(1) is "" or "s" or "S")
        {
            text = "l";
        }
        else if (_spanish && (previous.Length == 0 && BeyondBars(1) is "a" or "e" or "o" or "u" or "U" or "í" ||
                              previous == "A" && BeyondBars(1) is "í" or "Í") &&
                 (Adjacent(-1) is "I" or "l" || Adjacent(1) is "I" or "l"))
        {
            text = "l";
        }
        // A speaker label or caption may be entirely in capitals.
        else if (text == "l" && IsCapitalWord())
        {
            text = "I";
        }
        else if (previous.Length > 0 && char.IsLower(previous[^1]) ||
                 previous == "0" && index > 0 && list[index - 1].Top > item.Top + bitmap.Height / 8 &&
                 Adjacent(1) is { Length: > 0 } following && char.IsLower(following[0]))
        {
            // A raw zero at x-height becomes an o in the digit fixer ("PoIice").
            text = "l";
        }
        else if (previous.Length > 0 && char.IsUpper(previous[^1]))
        {
            var next = BeyondBars(1);
            // A short o or s can still be uppercase in the raw matches
            // ("CIOVer", "groWIS"). Use its height before the case fixer runs.
            var shortNeighbor = (_english && next is "O" or "0" or "S" ||
                                 _italian && previous == "A" && next == "Z") &&
                                Adjacent(1) == next &&
                                list[index + 1].Top > item.Top + bitmap.Height / 8;
            // In "All", skipping both bars leaves no following letter.
            if (_spanish && previous is "É" or "A" or "E" && Adjacent(-2) == "" &&
                Adjacent(-1) == previous && Adjacent(1) == "" ||
                next.Length > 0 && char.IsLower(next[0]) && !(next == "s" && IsCapitalWord()) ||
                shortNeighbor && (next != "S" || !IsCapitalWord()) ||
                _english && previous == "A" && next.Length == 0 && (Adjacent(1) is "l" or "I" || Adjacent(-1) is "l" or "I"))
            {
                text = "l";
            }
        }
        else if (previous is [.., '\'' or '’'] &&
                 (BeyondBars(1).Length == 0 && (Adjacent(-1) == "I" || Adjacent(1) == "I") ||
                  _english && BeyondBars(1) is "" or "." or "," or "!" or "?" &&
                  (Adjacent(-1) is "I" or "l" || Adjacent(1) is "I" or "l")))
        {
            // Both bars in "you'II" belong to the contraction, even when the
            // apostrophe shares a glyph with the preceding letter in "they'll".
            text = "l";
        }
        else if (quoted || (afterElision || previous is "" or "¿" or "¡" or "-" or "–" or "—" or "[" or "(" or "\"" or "“" or "." or "…") && Adjacent(-1) == previous)
        {
            var next = Adjacent(1);
            if (next.Length > 0 && next[0] is '\'' or '’')
            {
                // I'm / I'll, but also French l'amour. The bars after the
                // apostrophe haven't been disambiguated yet.
                var after = GetWordTextAfter(parentBitmap, list, index, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor);
                text = ChooseBarLetter("", next, after, () => false);
            }
            // Resolve word-initial bars only in languages where the
            // following letters distinguish I from lowercase l.
            else if (_swedish && next is "å" or "ä" or "ö" or "Ö" or "y" or "j" ||
                     _spanish && next == "í" ||
                     _french && (next == "à" || next == "e" && Adjacent(2) == "") ||
                     _german && previous == "-" && next == "a")
            {
                text = "l";
            }
            else if (_swedish && next is "n" or "d" or "b" ||
                     _norwegian && (next == "n" || next == "k" && Adjacent(2) == "k" || next == "s" && Adjacent(2) == "l") ||
                     _slovenian && (next is "z" or "Z" || next == "m" && Adjacent(2) == "a") ||
                     _german && (next == "c" && Adjacent(2) == "h" || next == "h" && Adjacent(2) is "n" or "r"))
            {
                text = "I";
            }
            else if (_italian && next == "k" && Adjacent(2) is "a" or "e" or "i" or "o" or "u" ||
                     _german && next == "n" && Adjacent(2) == "n")
            {
                text = "I";
            }
            else if (_dutch && next == "k" && (Adjacent(2) is "" or "." or "," or "?" or "!" or "…" or ":" or ";"))
            {
                text = "I";
            }
            else if (_french && (next is "è" or "é" || next == "\"" && IsApostropheBeforeQuote(list, index + 1)))
            {
                text = "l";
            }
            else if ((_french || _dutch) && next is "n" or "r" or "e" or "Q" or "c" or "m" or "d" &&
                     StartsWithFrenchOrDutchCapitalI(GetWordTextAfter(parentBitmap, list, index, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor)))
            {
                text = "I";
            }
            else if (_english && next is "a" or "n" or "m" or "r" or "s" or "S" or "t" or "c" or "d" or "o" &&
                     StartsWithEnglishCapitalI(GetWordTextAfter(parentBitmap, list, index, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor)))
            {
                text = "I";
            }
            else if (_spanish && next is "d" or "g" or "m" or "n" or "r" or "s" or "S" or "o" &&
                     IsSpanishCapitalIWord(GetWordTextAfter(parentBitmap, list, index, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor)))
            {
                text = "I";
            }
            else if (text == "l" && next is "" or "s" or "S" or "t" or "t'" or "t’" or "f" or "n" or "." or "," or "?" or "!" or "…" or "-" or "\"")
            {
                var after = GetWordTextAfter(parentBitmap, list, index, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor);
                if (IsCapitalIWord(after) || (next.Length == 0 || char.IsPunctuation(next[0])) && !FollowsNumber())
                {
                    text = "I";
                }
            }
            else if (text == "I" && next.Length > 0 &&
                     (next[0] is 'a' or 'e' or 'i' or 'o' or 'u' || next is "O" or "0" && list[index + 1].Top > item.Top) &&
                     (_english && !match.Italic || scaled || match.Italic && !IsSentenceStart(parentBitmap, list, index, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor)))
            {
                text = "l";
            }
        }

        bool IsCapitalWord()
        {
            var capitals = 0;
            var letterCount = 1;
            var startsWithVOrX = false;
            for (var direction = -1; direction <= 1; direction += 2)
            {
                for (var i = index + direction; i >= 0 && i < list.Count && list[i].NikseBitmap != null; i += direction)
                {
                    var neighbor = Adjacent(i - index);
                    if (neighbor.Length == 0 || !char.IsLetter(neighbor[0]))
                    {
                        break;
                    }

                    if (list[i].Top > item.Top + Math.Max(2, bitmap.Height / 8))
                    {
                        // Allow the short plural suffix on an acronym ("RIBs").
                        if (direction == 1 && neighbor is "s" or "S" && (capitals >= 2 || _english && capitals == 1 && Adjacent(1) == "D") &&
                            (i + 1 == list.Count || list[i + 1].NikseBitmap == null ||
                             Adjacent(i + 1 - index) is "." or "," or "!" or "?"))
                        {
                            break;
                        }

                        return false;
                    }

                    letterCount += neighbor.Length;
                    if (direction < 0)
                    {
                        startsWithVOrX = neighbor[0] is 'V' or 'X';
                    }

                    foreach (var c in neighbor)
                    {
                        if (c is 'I' or 'l')
                        {
                            continue;
                        }

                        if (!char.IsUpper(c) && c is not ('c' or 'o' or 's' or 'u' or 'v' or 'w' or 'x' or 'z'))
                        {
                            return false;
                        }

                        capitals++;
                    }
                }
            }

            // Three bars alone are the Roman numeral III, not a pronoun.
            if (capitals == 0 && letterCount == 3)
            {
                return true;
            }

            // With a single V or X, allow one to three trailing bars
            // (VI–VIII, XI–XIII) or one leading bar (IV, IX).
            if (capitals == 1 && (startsWithVOrX && letterCount <= 4 ||
                                  letterCount == 2 && Adjacent(1) is "V" or "X"))
            {
                return true;
            }

            // A single preceding capital is also common in names like "Al".
            return capitals >= 2 || capitals == 1 && (Adjacent(1) == "N" || _english && (Adjacent(-1) == "M" || Adjacent(1) is "A" or "D") || _spanish && Adjacent(-1) == "T");
        }

        // Preserve the unit in measurements such as "2 l".
        bool FollowsNumber()
        {
            var i = index - 1;
            while (i >= 0 && list[i].SpecialCharacter == " ")
            {
                i--;
            }

            var before = Adjacent(i - index);
            return before.Length > 0 && char.IsDigit(before[^1]);
        }

        return text != match.Text && OcrCharacters.Any(c => c.Text == text) ? new NOcrChar(match) { Text = text } : match;
    }

    private static bool IsSolidBar(NikseBitmap2 bitmap, int allowedMissingCorners = 0)
    {
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetAlpha(x, y) <= 150)
                {
                    if (allowedMissingCorners > 0 && (x == 0 || x == bitmap.Width - 1) && (y == 0 || y == bitmap.Height - 1))
                    {
                        allowedMissingCorners--;
                        continue;
                    }

                    return false;
                }
            }
        }

        return true;
    }

    private bool StartsWithFrenchOrDutchCapitalI(string after)
    {
        // Neighbours are raw matches. A short v can still read as V.
        var word = new string(after.TakeWhile(char.IsLetter).ToArray()).Replace('V', 'v');
        return word is ['n', 'd' or 'v' or 'u', ..] or ['r', 'e', 'n', ..] ||
               _french && word is "ci" or ['n', 's' or 'c' or 't', ..] or ['m', 'p', ..] or ['d', 'e', 'n', ..] or "rak" ||
               _dutch && word is "Q" or "edere" or "edereen" or "emand" or ['n', 't', ..];
    }

    // A Spanish word cannot start with l followed by these consonant
    // clusters. Keep real l + vowel words, ll and foreign contractions.
    private static bool IsSpanishCapitalIWord(string after)
    {
        var word = new string(after.TakeWhile(char.IsLetter).ToArray()).Replace('S', 's').Replace('V', 'v').Replace('Ó', 'ó');
        return word is "d" or "r" or "owa" ||
               word is ['d' or 'g' or 'm' or 'n' or 'r' or 's', 'a' or 'e' or 'i' or 'o' or 'u' or 'á' or 'é' or 'í' or 'ó' or 'ú', ..] ||
               word is ['g', 'l', ..] or ['s', 'b', ..] ||
               word is ['n', 'c' or 'd' or 'f' or 'g' or 'm' or 's' or 't' or 'v', ..] or ['m', 'p' or 'b', ..];
    }

    // Check whole words for short ambiguous forms (Iowa vs. lowercase "low").
    // Longer consonant clusters distinguish initial I from l even in a prefix.
    private static bool StartsWithEnglishCapitalI(string after)
    {
        var word = new string(after.TakeWhile(char.IsLetter).ToArray()).ToLowerInvariant();
        return word is ['n', 'c' or 'd' or 'f' or 'g' or 'j' or 'l' or 'm' or 'n' or 'p' or 'q' or 's' or 't' or 'v', ..]
            or ['n', 'e', 'r', 't', ..]
            or ['m', 'b' or 'm' or 'p', ..] or ['r', 'a' or 'e' or 'i' or 'o' or 'u', ..]
            or ['s', 'l' or 'i' or 's' or 't', ..] or ['t', 'a', 'l', ..]
            or ['m', 'a', 'g', ..] or ['t', 'e', 'm', ..] or ['c', 'h', 'i', ..] or ['d', 'a', ..]
            or "ts" or "owa" or "ago" or "an";
    }

    private static bool IsCapitalIWord(string after)
    {
        // Neighbors are raw matches, before the case fixer turns a short S
        // into s. Stop at punctuation even without a space.
        var word = new string(after.TakeWhile(c => char.IsLetter(c) || c is '\'' or '’').ToArray())
            .Replace('’', '\'').Replace('S', 's');
        return word is "s" or "sn't" or "t" or "t's" or "t'll" or "t'd" or "f" or "n";
    }

    /// <summary>
    /// A stroked "ł" has no entry in a Latin database: its stem fit a quote entry scaled up
    /// ("mia'em" for "miałem"), and a heavy diagonal stroke fit "f" ("byfo" for "było"). A glyph
    /// that matched nothing, a quote mark or a bar-like letter, and is about as tall as the
    /// tallest glyph on its line - which no comma or apostrophe is - is tried as one. The stroke
    /// test itself rejects a real "f" or "t": their crossbar is level, not rising.
    /// </summary>
    private NOcrChar? MatchStrokedLInLine(NOcrChar? match, List<ImageSplitterItem2> list, ImageSplitterItem2 item, int topMargin)
    {
        if (match != null && match.Text is not ("'" or "’" or "‘" or "´" or "`" or "," or "f" or "t" or "l" or "I" or "|" or "1") ||
            item.NikseBitmap is not { } bitmap)
        {
            return match;
        }

        var index = list.IndexOf(item);
        if (index < 0)
        {
            return match;
        }

        var start = index;
        while (start > 0 && list[start - 1].SpecialCharacter != Environment.NewLine)
        {
            start--;
        }

        // Heights above the baseline where it is known: a descender ("j", "g") makes a glyph
        // taller without making it reach higher.
        static int Ascent(ImageSplitterItem2 it, NikseBitmap2 b) =>
            it.Baseline is { } baseline ? Math.Min(it.Top + b.Height, baseline) - it.Top : b.Height;

        var tallest = 0;
        for (var i = start; i < list.Count && list[i].SpecialCharacter != Environment.NewLine; i++)
        {
            if (list[i].NikseBitmap is { } other)
            {
                tallest = Math.Max(tallest, Ascent(list[i], other));
            }
        }

        // A detached accent on a Polish capital can reach a third higher
        // than the stem of ł. Still require the diagonal stroke below.
        var minimumPercent = _polish ? 75 : 80;
        if (Ascent(item, bitmap) * 100 < tallest * minimumPercent)
        {
            return match;
        }

        return MatchStrokedL(bitmap, topMargin) ?? match;
    }

    // A straightened slash must fit "l" or "I" at least this well to be read as that letter.
    private const double ItalicSlashMaxRate = 0.035;

    // Letters looked at on each side of a slash to decide whether its line is italic.
    private const int ItalicSlashNeighbors = 4;

    /// <summary>
    /// A steep italic "l" or "I" is a slanted bar - the very shape of "/" - and fits the slash
    /// entry almost perfectly, so an italic line read "/ wou/d abso/ute/y /ove". A slash whose
    /// straightened glyph fits "l" or "I" just as well, among letters that are mostly italic, is
    /// that letter. Upright lines and slashes next to a digit ("24/7") keep the slash. Which of
    /// "l" and "I" follows from the word around it (<see cref="ChooseBarLetter"/>). The decision
    /// depends on the neighbors, so it runs after the per-bitmap match cache.
    /// </summary>
    private NOcrChar? ResolveItalicSlash(NOcrChar? match, NikseBitmap2 parentBitmap, List<ImageSplitterItem2> list, ImageSplitterItem2 item, int topMargin, bool deepSeek, int maxWrongPixels, bool lastDitch, double italicFactor)
    {
        if (match is not { Text: "/", Italic: false } || italicFactor <= 0 || item.NikseBitmap is not { } bitmap)
        {
            return match;
        }

        var index = list.IndexOf(item);
        if (index < 0)
        {
            return match;
        }

        NOcrChar? letter = null;
        var letterRate = double.MaxValue;
        foreach (var factor in GetItalicShears(italicFactor))
        {
            var straightened = bitmap.UnItalic(factor);
            if (straightened.Width <= 0 || straightened.Height <= 0)
            {
                continue;
            }

            var candidate = GetMatchSingle(straightened, topMargin, deepSeek, maxWrongPixels, lastDitch: false, skipExactCheck: false, BaselinePlacement.Unknown, out var rate);
            if (candidate?.Text is "l" or "I" && rate < letterRate)
            {
                letter = candidate;
                letterRate = rate;
            }
        }

        if (letter == null || letterRate > ItalicSlashMaxRate)
        {
            return match;
        }

        var previous = GetAdjacentText(parentBitmap, list, index - 1, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor);
        var next = GetAdjacentText(parentBitmap, list, index + 1, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor);
        // Keep the unit intact even if every surrounding letter is italic.
        if (previous.Length > 0 && char.IsDigit(previous[^1]) || next.Length > 0 && char.IsDigit(next[0]) ||
            previous == "m" && next == "h" && GetAdjacentText(parentBitmap, list, index - 2, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor) == "k")
        {
            return match;
        }

        var italic = 0;
        var upright = 0;
        foreach (var direction in new[] { -1, 1 })
        {
            var found = 0;
            for (var i = index + direction; i >= 0 && i < list.Count && found < ItalicSlashNeighbors; i += direction)
            {
                var neighbor = list[i];
                if (neighbor.SpecialCharacter == Environment.NewLine)
                {
                    break;
                }

                if (neighbor.NikseBitmap is not { } neighborBitmap || neighborBitmap.Width * neighborBitmap.Height < SmallGlyphAreaLimit)
                {
                    continue;
                }

                var neighborMatch = GetMatch(parentBitmap, list, neighbor, neighbor.Top, deepSeek, maxWrongPixels, lastDitch, italicFactor, BaselinePlacement.Unknown);
                if (neighborMatch == null || neighborMatch.Text == "/" || !neighborMatch.Text.Any(char.IsLetter))
                {
                    continue;
                }

                found++;
                if (neighborMatch.Italic)
                {
                    italic++;
                }
                else
                {
                    upright++;
                }
            }
        }

        if (italic <= upright)
        {
            return match;
        }

        // A lowercase French article can start a continuation cue.
        var wordAfter = GetWordTextAfter(parentBitmap, list, index, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor);
        if (_french && previous.Length == 0 && wordAfter == "e")
        {
            return new NOcrChar(letter) { Text = "l", Italic = true };
        }

        var text = ChooseBarLetter(
            SkipBars(parentBitmap, list, index, -1, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor),
            SkipBars(parentBitmap, list, index, 1, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor),
            wordAfter,
            () => IsSentenceStart(parentBitmap, list, index, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor));
        return new NOcrChar(letter) { Text = text, Italic = true };
    }

    /// <summary>
    /// "l" or "I" for a bar from the letters around it in its word (empty when the bar starts or
    /// ends the word): after a lowercase letter or an apostrophe ("'ll") it is "l", and so it is
    /// between a capital and a lowercase letter ("Please"); among capitals or alone it is "I".
    /// Starting a word before an apostrophe it is "I" for the English contractions ("I'm",
    /// "I'll", "I've", "I'd") and "l" for the French and Italian article ("l'edificio"). A bar
    /// starting a lowercase word is "I" only at the start of a sentence ("It's"), as "l" is never
    /// capitalized there ("a lot", "love"). <paramref name="wordAfter"/> is the rest of the word.
    /// </summary>
    internal static string ChooseBarLetter(string previous, string next, string wordAfter, Func<bool> isSentenceStart)
    {
        var before = previous.Length > 0 ? previous[^1] : '\0';
        var after = next.Length > 0 ? next[0] : '\0';
        if (char.IsLower(before) || before is '\'' or '’')
        {
            return "l";
        }

        if (before == '\0' && wordAfter.Length > 0 && wordAfter[0] is '\'' or '’')
        {
            // Bars after the apostrophe are as uncertain as this one: "I'II" is "I'll".
            var contraction = new string(wordAfter.Skip(1).TakeWhile(c => char.IsLetter(c) || c is '/' or '|').ToArray())
                .Replace('/', 'l').Replace('|', 'l').Replace('I', 'l').ToLowerInvariant();
            return contraction is "" or "m" or "ma" or "l" or "ll" or "ve" or "d" ? "I" : "l";
        }

        if (char.IsUpper(before))
        {
            return char.IsLower(after) ? "l" : "I";
        }

        if (before is '[' or '(' && after is 'a' or 'e' or 'i' or 'o' or 'u')
        {
            return "l";
        }

        if (before == '\0' && IsCapitalIWord(wordAfter))
        {
            return "I";
        }

        if (before == '\0' && char.IsLower(after))
        {
            return isSentenceStart() ? "I" : "l";
        }

        return "I";
    }

    /// <summary>
    /// The text of the glyphs after <paramref name="index"/> up to the end of its word.
    /// </summary>
    private string GetWordTextAfter(NikseBitmap2 parentBitmap, List<ImageSplitterItem2> list, int index, int topMargin, bool deepSeek, int maxWrongPixels, bool lastDitch, double italicFactor)
    {
        var sb = new StringBuilder();
        for (var i = index + 1; i < list.Count && list[i].NikseBitmap != null && sb.Length < 8; i++)
        {
            // Resolve the bar in "If you" before post-recognition spacing.
            if (_english && sb is ['f'] && NOcrSpaceDetector.UprightWordGap(list[i - 1], list[i]) > 0)
            {
                break;
            }

            sb.Append(GetAdjacentText(parentBitmap, list, i, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor));
        }

        return sb.ToString();
    }

    /// <summary>
    /// The text of the nearest glyph in <paramref name="direction"/> within the same word that is
    /// not another bar - a slash ("ca//ing") or an "I"/"l" whose case is just as uncertain
    /// ("seI/") - or empty at a word boundary.
    /// </summary>
    private string SkipBars(NikseBitmap2 parentBitmap, List<ImageSplitterItem2> list, int index, int direction, int topMargin, bool deepSeek, int maxWrongPixels, bool lastDitch, double italicFactor)
    {
        for (var i = index + direction; ; i += direction)
        {
            var text = GetAdjacentText(parentBitmap, list, i, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor);
            if (text is not ("/" or "I" or "l" or "|"))
            {
                return text;
            }
        }
    }

    /// <summary>
    /// No glyph before the word at <paramref name="index"/> in the image, or the glyph before it
    /// ends a sentence or opens a dialog line.
    /// </summary>
    private bool IsSentenceStart(NikseBitmap2 parentBitmap, List<ImageSplitterItem2> list, int index, int topMargin, bool deepSeek, int maxWrongPixels, bool lastDitch, double italicFactor)
    {
        var i = index - 1;
        while (i >= 0 && list[i].NikseBitmap != null)
        {
            i--;
        }

        while (i >= 0 && list[i].NikseBitmap == null)
        {
            i--;
        }

        if (i < 0)
        {
            return true;
        }

        var text = GetAdjacentText(parentBitmap, list, i, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor);
        return text.Length > 0 && text[^1] is '.' or '!' or '?' or '…' or '-' or '♪' or '"';
    }

    /// <summary>
    /// The text matched for the glyph at <paramref name="index"/>, or empty for a space, a line
    /// break or no glyph.
    /// </summary>
    private string GetAdjacentText(NikseBitmap2 parentBitmap, List<ImageSplitterItem2> list, int index, int topMargin, bool deepSeek, int maxWrongPixels, bool lastDitch, double italicFactor)
    {
        if (index < 0 || index >= list.Count || list[index].NikseBitmap is null)
        {
            return string.Empty;
        }

        var neighbor = list[index];
        var match = GetMatch(parentBitmap, list, neighbor, neighbor.Top, deepSeek, maxWrongPixels, lastDitch, italicFactor, BaselinePlacement.Unknown);
        if (match?.Text is "f" or "I" or "l" && neighbor.NikseBitmap!.Height * 2 < neighbor.Baseline)
        {
            match = PlaceMark(match, GetBaselinePlacement(list, neighbor), neighbor);
        }

        return match?.Text ?? string.Empty;
    }

    /// <summary>
    /// Shears tried to straighten a slanted glyph: the configured italic factor, and steeper ones
    /// for fonts slanted more than it - a steep italic "t" half straightened still fits "l".
    /// </summary>
    private static double[] GetItalicShears(double italicFactor) =>
        [italicFactor, italicFactor * ItalicChallengeSteeperShear, italicFactor * ItalicChallengeSteepestShear];

    // Share of wrong points a comma/apostrophe shape may have when its position is ignored.
    private const double UnplacedMarkMaxRate = 0.15;

    // An upright match with a higher share of wrong points than this is challenged by the
    // straightened glyph (sheared by the italic factor, 1.5 x and 2 x it), which wins when its
    // share is at most two thirds of the upright one. Measured on 38 Blu-ray discs: a steep bold
    // italic went from "/f* accogd/ng fo plan" to "/t* accord/ng to plan" while upright discs
    // were byte-identical. The 2 x shear fits a font slanted by a third ("aboul lhe" -> "about
    // the" on Trespass), which 1.5 x leaves half straightened.
    private const double ItalicChallengeMinRate = 0.02;
    private const double ItalicChallengeRatio = 1.5;
    private const double ItalicChallengeSteeperShear = 1.5;
    private const double ItalicChallengeSteepestShear = 2;

    /// <summary>
    /// Recover distinctive punctuation missed by the regular matcher. For small
    /// marks, try the trained comma and apostrophe shapes without their top margin.
    /// Their placement determines the final result (see <see cref="PlaceMark"/>).
    /// </summary>
    private NOcrChar? MatchUnplacedMark(ImageSplitterItem2 item, BaselinePlacement placement, List<ImageSplitterItem2> list)
    {
        if (item.NikseBitmap is { } mark && item.Baseline is { } lineHeight)
        {
            NOcrChar Symbol(string text) => new(text) { Width = mark.Width, Height = mark.Height, MarginTop = item.Top };

            // A tall opening curve in a sound description can be thinner than
            // any trained parenthesis. Require its reflected partner on this line.
            if (item.Top <= 2 && mark.Width >= 4 && mark.Height >= 3 * mark.Width &&
                mark.Height > lineHeight && HasClosingCurve(list, item, mark))
            {
                return Symbol("(");
            }

            if (mark.Width is >= 2 and <= 4 && Math.Abs(item.Top + mark.Height - lineHeight) <= 1 &&
                item.Top <= 2 && mark.Height >= 5 * mark.Width && IsExclamationMark(mark))
            {
                return Symbol("!");
            }

            // Tiny rounded dots and high quotes lose their corner pixels
            // in low resolution subtitles. Require a solid core and position.
            if (mark.Width == 3 && mark.Height == 3 && lineHeight >= 16 &&
                Math.Abs(item.Top + mark.Height - lineHeight) <= 1 &&
                RowInk(mark, 0) >= 2 && RowInk(mark, 1) == 3 && RowInk(mark, 2) >= 2 &&
                mark.GetAlpha(1, 0) > 150 && mark.GetAlpha(1, 2) > 150)
            {
                return Symbol(".");
            }

            if (mark.Width == 3 && mark.Height == 7 && item.Top <= 2 && lineHeight >= 18 &&
                RowInk(mark, 1) == 3 && RowInk(mark, 2) == 2 && RowInk(mark, 3) == 2 &&
                RowInk(mark, 4) == 1 && RowInk(mark, 5) == 1 && RowInk(mark, 6) == 1 &&
                mark.GetAlpha(1, 4) > 150 && mark.GetAlpha(1, 5) > 150 && mark.GetAlpha(1, 6) > 150)
            {
                return Symbol("'");
            }

            // Downsampling can disconnect the tail of a comma. The broad head
            // sits on the baseline and only the thin tail descends below it.
            if (mark.Width is 2 or 3 && mark.Height is >= 7 and <= 10 &&
                lineHeight - item.Top is >= 3 and <= 5 && item.Top + mark.Height - lineHeight >= 3 &&
                IsBrokenComma(mark))
            {
                return Symbol(",");
            }
        }

        // A thin DVD colon can be two identical square dots with a gap
        // much larger than either dot. Require both solid dots and a clear
        // gap so a dotted i or an exclamation mark cannot qualify.
        if (item.NikseBitmap is { Width: >= 2 and <= 4 } dots && dots.Height >= 4 * dots.Width &&
            dots.Height <= 10 * dots.Width && HasSquareDots(dots))
        {
            return new NOcrChar(":") { Width = dots.Width, Height = dots.Height, MarginTop = item.Top };
        }

        if (placement == BaselinePlacement.Unknown || item.NikseBitmap is not { } bitmap ||
            item.Baseline is not { } baseline || bitmap.Height * 2 > baseline)
        {
            return null;
        }

        var (comma, commaRate) = FindBestByText(bitmap, ",", UnplacedMarkMaxRate);
        var (apostrophe, apostropheRate) = FindBestByText(bitmap, "'", UnplacedMarkMaxRate);
        return comma != null && (apostrophe == null || commaRate <= apostropheRate) ? comma : apostrophe;

        static bool HasSquareDots(NikseBitmap2 bitmap)
        {
            for (var y = 0; y < bitmap.Height; y++)
            {
                var ink = y < bitmap.Width || y >= bitmap.Height - bitmap.Width;
                for (var x = 0; x < bitmap.Width; x++)
                {
                    if ((bitmap.GetAlpha(x, y) > 150) != ink)
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }

    private static bool HasClosingCurve(List<ImageSplitterItem2> list, ImageSplitterItem2 item, NikseBitmap2 mark)
    {
        var right = mark.Width - 1;
        if (mark.GetAlpha(right, 0) <= 150 || mark.GetAlpha(right, mark.Height - 1) <= 150 ||
            mark.GetAlpha(0, mark.Height / 2) <= 150 || mark.GetAlpha(right, mark.Height / 2) > 150 ||
            mark.GetAlpha(0, 0) > 150 || mark.GetAlpha(0, mark.Height - 1) > 150)
        {
            return false;
        }

        for (var i = list.IndexOf(item) + 2; i < list.Count; i++)
        {
            var next = list[i];
            if (next.NikseBitmap is not { } other || next.Y != item.Y || next.X <= item.X ||
                other.Width != mark.Width || other.Height != mark.Height)
            {
                continue;
            }

            var differences = 0;
            for (var y = 0; y < mark.Height && differences <= 1; y++)
            {
                for (var x = 0; x < mark.Width; x++)
                {
                    if ((mark.GetAlpha(x, y) > 150) != (other.GetAlpha(right - x, y) > 150))
                    {
                        differences++;
                    }
                }
            }

            if (differences <= 1)
            {
                return true;
            }
        }

        return false;
    }

    private static int RowInk(NikseBitmap2 mark, int y)
    {
        var count = 0;
        for (var x = 0; x < mark.Width; x++)
        {
            if (mark.GetAlpha(x, y) > 150)
            {
                count++;
            }
        }

        return count;
    }

    private static bool IsExclamationMark(NikseBitmap2 mark)
    {
        // The stem narrows towards a small gap above a square dot.
        var y = 0;
        while (y < mark.Height && mark.GetAlpha(mark.Width / 2, y) > 150)
        {
            y++;
        }

        if (y * 3 < mark.Height * 2 || y >= mark.Height || RowInk(mark, y) != 0 ||
            RowInk(mark, 1) != mark.Width || RowInk(mark, y - 1) >= mark.Width)
        {
            return false;
        }

        while (y < mark.Height && RowInk(mark, y) == 0)
        {
            y++;
        }

        if (Math.Abs(mark.Height - y - mark.Width) > 1 || y + 1 >= mark.Height || RowInk(mark, y + 1) != mark.Width)
        {
            return false;
        }

        for (; y < mark.Height; y++)
        {
            if (RowInk(mark, y) == 0)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsBrokenComma(NikseBitmap2 mark)
    {
        if (RowInk(mark, 2) != mark.Width || RowInk(mark, 3) != mark.Width ||
            RowInk(mark, mark.Height - 1) != 1 || RowInk(mark, mark.Height - 2) != 1)
        {
            return false;
        }

        var gap = false;
        for (var y = 4; y < mark.Height - 2; y++)
        {
            var ink = RowInk(mark, y);
            if (ink > 1)
            {
                return false;
            }

            gap |= ink == 0;
        }

        return gap;
    }

    /// <summary>
    /// The glyph reaches more than a twentieth of the line height below the baseline, like a
    /// comma's tail (a period sits on it).
    /// </summary>
    private static bool HangsBelowBaseline(ImageSplitterItem2 item) =>
        item.Baseline is { } baseline && item.NikseBitmap != null &&
        item.Top + item.NikseBitmap.Height - baseline > Math.Max(1, baseline / 20);

    private NOcrChar? GetMatch(NikseBitmap2 parentBitmap, List<ImageSplitterItem2> list, ImageSplitterItem2 item, int topMargin, bool deepSeek, int maxWrongPixels, bool lastDitch, double italicFactor, BaselinePlacement placement)
    {
        // The public GetMatch returns early for an item without a bitmap.
        var bitmap = item.NikseBitmap!;
        var key = new MatchCacheKey(bitmap, topMargin, deepSeek, maxWrongPixels, lastDitch, italicFactor, placement);
        MatchCacheEntry? cached;
        lock (_lock)
        {
            _matchCache.TryGetValue(key, out cached);
        }

        if (cached != null)
        {
            if (cached.ExactMatch != null)
            {
                return ComposeYery(cached.ExactMatch, list, item, deepSeek, maxWrongPixels, lastDitch);
            }

            // The expanded scan depends on the neighboring splitter items and the parent
            // bitmap, so it can't be cached per glyph bitmap - always evaluate it live.
            return GetMatchExpanded(parentBitmap, item, list.IndexOf(item), list) ?? ComposeYery(cached.SingleMatch, list, item, deepSeek, maxWrongPixels, lastDitch);
        }

        // A perfect single match (exact size, 0 errors) means the user has explicitly added an
        // entry for this bitmap, so prefer it over a possibly-greedy expanded match.
        var exactSingle = GetExactMatchSingle(bitmap, topMargin, placement);
        if (exactSingle != null)
        {
            CacheMatch(key, new MatchCacheEntry { ExactMatch = exactSingle });
            return ComposeYery(exactSingle, list, item, deepSeek, maxWrongPixels, lastDitch);
        }

        var expandedResult = GetMatchExpanded(parentBitmap, item, list.IndexOf(item), list);
        if (expandedResult != null)
        {
            // Nothing cached: the single-match result was never computed, and the expanded
            // result must not be cached (see above).
            return expandedResult;
        }

        // skipExactCheck: the exact scan already ran (and missed) above - without the flag,
        // GetMatchSingle re-scanned the whole single-character list a second time for every
        // glyph that wasn't an exact match.
        var single = GetMatchSingle(bitmap, topMargin, deepSeek, maxWrongPixels, lastDitch: false, skipExactCheck: true, placement, out var singleRate);

        // A slanted glyph often still fits some entry loosely - an italic "t" read as an italic
        // "f", "r" as "g", "y" as "x" - and a loose hit used to end the search before the
        // straightened glyph was ever tried. When the upright match is not a close one, match the
        // straightened glyph too and keep whichever fits clearly better. A slanted "o" fits the
        // slashed "Ø" closely ("brØther"), so that one is always challenged - a real "Ø" keeps
        // its slash when straightened, which "o" can't fit.
        if (single != null && italicFactor > 0 &&
            (singleRate > ItalicChallengeMinRate || single.Text is "Ø" or "ø") &&
            bitmap.Width * bitmap.Height >= SmallGlyphAreaLimit)
        {
            // Slants differ between fonts: a bold italic sheared by the configured factor is
            // still half slanted, and a half-straightened "h" fits "b". Try a steeper shear too
            // and keep the better fit.
            NOcrChar? challenger = null;
            var challengerRate = double.MaxValue;
            foreach (var factor in GetItalicShears(italicFactor))
            {
                // Straightening a slanted glyph narrows its ink, while an upright one comes out
                // wider and slanted back - and a back-slanted serif "I" fits "X".
                var straightened = bitmap.UnItalic(factor);
                if (straightened.Width <= 0 || straightened.Height <= 0 || straightened.Width * 10 > bitmap.Width * 11 + 20)
                {
                    continue;
                }

                var candidate = GetMatchSingle(straightened, topMargin, deepSeek, maxWrongPixels, lastDitch: false, skipExactCheck: false, placement, out var candidateRate);
                if (candidate != null && candidateRate < challengerRate)
                {
                    challenger = candidate;
                    challengerRate = candidateRate;
                }
            }

            // A mark may not replace a mark: a straightened comma is a period, which says
            // nothing about slant. A slash is the exception: a steep italic "!" is a slash with
            // a dot ("Help/"), and a straightened slash isn't one. A slash straightened into a
            // bar is left to ResolveItalicSlash, which reads "l" or "I" from the word around it.
            if (challenger != null && challengerRate * ItalicChallengeRatio <= singleRate &&
                (singleRate > ItalicChallengeMinRate || challenger.Text is "o" or "O") &&
                (single.Text == "/"
                    ? challenger.Text is "!" or "?" ||
                      challenger.Text is not ("l" or "I" or "|") && challenger.Text.All(char.IsLetterOrDigit)
                    : single.Text.All(char.IsLetterOrDigit) || challenger.Text.All(char.IsLetterOrDigit)))
            {
                single = new NOcrChar(challenger) { Italic = true };
                singleRate = challengerRate;
            }
        }

        // A trained two-letter entry ("fw") fits other touching pairs loosely ("tw" in "between"
        // read as "befween"). When the fit is not a close one, cut the glyph in two as for a
        // pair that matched nothing, and keep the halves if they fit clearly better.
        if (single is { Text.Length: > 1 } && singleRate > ItalicChallengeMinRate && single.Text.All(char.IsLetter))
        {
            var pair = MatchTouchingLetters(bitmap, topMargin, maxWrongPixels, depth: 0, out var pairRate);
            if (pair != null && pair.Text != single.Text && pairRate * ItalicChallengeRatio <= singleRate)
            {
                single = pair;
                singleRate = pairRate;
            }
        }

        // An accented letter the database has no entry for ("ż", "ś", "ń" in a Latin database)
        // is a letter it knows with a mark over it. A loose match to another accented letter is
        // challenged by that reading too: a "ć" fit "á" at a tenth of its points wrong. So is any
        // very loose match: a small "ż" fit an italic "k" at an eighth wrong.
        if (single == null)
        {
            single = MatchComposedAccent(bitmap, topMargin, maxWrongPixels) ?? MatchOgonek(bitmap, topMargin);
        }
        else if (singleRate > ItalicChallengeMinRate && single.Text.Length == 1 &&
                 (single.Text.Normalize(System.Text.NormalizationForm.FormD).Length > 1 || singleRate > ComposedBodyMaxRate * 2) &&
                 MatchComposedAccent(bitmap, topMargin, maxWrongPixels, out var composedRate) is { } composed &&
                 composed.Text != single.Text && composedRate * ItalicChallengeRatio <= singleRate)
        {
            single = new NOcrChar(composed) { Italic = composed.Italic || single.Italic };
        }

        // Two letters drawn touching ("av", "wt", "As") are one glyph that fits nothing. Read it
        // as two unless the last-ditch pass finds a single character that fits better than the
        // worse of the two halves: a touching "ay" beat a loose "U" ("alwUs"), while a "D" the
        // last-ditch pass read right must not turn into "77".
        if (single == null)
        {
            var pair = MatchTouchingLetters(bitmap, topMargin, maxWrongPixels, depth: 0, out var pairRate);
            NOcrChar? guess = null;
            var guessRate = double.MaxValue;
            if (lastDitch)
            {
                guess = GetMatchSingle(bitmap, topMargin, deepSeek, maxWrongPixels, true, true, placement, out guessRate);
            }

            single = pair != null && (guess == null || pairRate < guessRate) ? pair : guess;
        }

        if (single == null && italicFactor > 0)
        {
            // Nothing matched upright. Straighten the glyph and try once more - this is how an
            // italic 'l' stops being read as an 'i'. A hit is italic by construction, so flag a
            // copy; the database entry itself must stay upright. Two touching italic letters
            // ("fa", "is", "ts", "rs" in a bold italic) are cut along a vertical column too, which
            // on the slanted pair leaves ragged halves that fit nothing - so the straightened
            // glyph gets the touching-pair split as well.
            var unItalic = bitmap.UnItalic(italicFactor);
            if (unItalic.Width > 0 && unItalic.Height > 0)
            {
                var italicMatch = GetMatchSingle(unItalic, topMargin, deepSeek, maxWrongPixels, lastDitch, placement: placement)
                                  ?? MatchTouchingLetters(unItalic, topMargin, maxWrongPixels, depth: 0, out _, returnStrokeEnds: true);
                if (italicMatch != null)
                {
                    single = new NOcrChar(italicMatch) { Italic = true };
                }
            }
        }

        // A dotted i can fit a bar, a slash, an accented I or a j. Check the original
        // pixels before caching, leaving exact user-trained matches alone.
        if (single?.Text is "I" or "l" or "/" or "j" or "í" or "Í" or "ì" or "Ì" &&
            IsDottedStem(bitmap, out var slanted) && (slanted || single.Text != "/") && OcrCharacters.Any(c => c.Text == "i"))
        {
            single = new NOcrChar("i") { Italic = slanted, Width = bitmap.Width, Height = bitmap.Height, MarginTop = topMargin };
        }
        else if (single?.Text == "#" && MatchItalicPairEndingInJ(bitmap) is { } pairText)
        {
            single = new NOcrChar(pairText) { Italic = true, Width = bitmap.Width, Height = bitmap.Height, MarginTop = topMargin };
        }

        CacheMatch(key, new MatchCacheEntry { SingleMatch = single });
        return ComposeYery(single, list, item, deepSeek, maxWrongPixels, lastDitch);
    }

    // In italic Dutch text the hook of j curls under i or f, so no vertical
    // cut separates them. Split the two runs of ink on each row instead.
    private string? MatchItalicPairEndingInJ(NikseBitmap2 bitmap)
    {
        var width = bitmap.Width;
        var height = bitmap.Height;
        if (height < 25 || width >= height)
        {
            return null;
        }

        var left = new NikseBitmap2(width, height);
        var right = new NikseBitmap2(width, height);
        var belowStem = false;
        for (var y = 0; y < height; y++)
        {
            // Above the stems, f continues through the gap under the dot
            // of j. Below the stems, even a two-piece hook belongs to j.
            var runs = 0;
            var split = width;
            for (var x = 0; x < width; x++)
            {
                if (bitmap.GetAlpha(x, y) > 150 && (x == 0 || bitmap.GetAlpha(x - 1, y) <= 150))
                {
                    if (++runs == 2)
                    {
                        split = x;
                    }
                }
            }

            // Across the middle both stems must be present and separate.
            if (runs > 2 || y * 3 >= height && y * 3 < height * 2 && runs != 2)
            {
                return null;
            }

            belowStem |= y * 3 >= height * 2 && runs == 1;
            for (var x = 0; x < width; x++)
            {
                var part = belowStem || x >= split ? right : left;
                part.SetPixel(x, y, bitmap.GetPixel(x, y));
            }
        }

        var first = TrimToInkBox(left, out _, out _);
        var j = TrimToInkBox(right, out _, out _);
        if (first == null || j == null || first.Height * 10 > height * 9 ||
            !HasGapOrNeck(j) || FindBestByText(j, "j", 0.05).Match == null)
        {
            return null;
        }

        if (IsDottedStem(first, out var italic) && italic && OcrCharacters.Any(c => c.Text == "i"))
        {
            return "ij";
        }

        return FindBestByText(first, "f", 0.05).Match != null ? "fj" : null;
    }

    // Follow both edges of the stem to its last row (a j hooks away).
    // The dot can be round or square, but unlike an accent it stays centered
    // above the stem after accounting for the slant.
    private static bool IsDottedStem(NikseBitmap2 bitmap, out bool slanted)
    {
        slanted = false;
        var height = bitmap.Height;
        var width = bitmap.Width;
        if (height < 16 || width * 2 > height)
        {
            return false;
        }

        (int Left, int Right) Bounds(int y)
        {
            var left = 0;
            while (left < width && bitmap.GetAlpha(left, y) <= 150)
            {
                left++;
            }

            var right = width;
            while (right > left && bitmap.GetAlpha(right - 1, y) <= 150)
            {
                right--;
            }

            return (left, right);
        }

        var gap = 0;
        while (gap < height && Bounds(gap).Left < width)
        {
            gap++;
        }

        var stem = gap;
        while (stem < height && Bounds(stem).Left == width)
        {
            stem++;
        }

        if (gap * 10 < height || gap * 4 > height || stem == gap || stem * 5 < height || stem * 3 > height)
        {
            return false;
        }

        // Skip the short horizontal flag on some upright i stems.
        var start = height * 2 / 5;
        var first = Bounds(start);
        var last = Bounds(height - 1);
        var stroke = first.Right - first.Left;
        var slope = (first.Left + first.Right - last.Left - last.Right) / (2.0 * (height - 1 - start));
        if (stroke * 12 < height || stroke * 5 > height || slope < 0 || slope > 0.45)
        {
            return false;
        }

        slanted = slope > 0.1;
        var dotWidth = 0;
        var dotOffset = 0.0;
        for (var y = 0; y < height; y++)
        {
            if (y >= gap && y < start)
            {
                continue;
            }

            var (left, right) = Bounds(y);
            var expected = first.Left + slope * (start - y);
            if (y < gap)
            {
                dotWidth = Math.Max(dotWidth, right - left);
                var offset = (left + right - stroke) / 2.0 - expected;
                if (y == 0)
                {
                    dotOffset = offset;
                }

                // An acute accent moves sideways relative to the stem, even
                // when its entire width fits within the alignment tolerance.
                if (Math.Abs(offset) > 1.5 || Math.Abs(offset - dotOffset) > 1.1)
                {
                    return false;
                }
            }
            else if (Math.Abs(left - expected) > 1.5 || Math.Abs(right - stroke - expected) > 1.5)
            {
                return false;
            }
        }

        return dotWidth * 4 >= stroke * 3 && dotWidth * 3 <= stroke * 4;
    }

    /// <summary>
    /// Reads a glyph that matched nothing as two touching letters: cut it at one of the
    /// thinnest columns of its middle half, trim each side to its ink and match both strictly
    /// (no deep-seek or last-ditch guessing). One side may itself be a touching pair ("ryw").
    /// Only letters and digits count, so a stray mark can't make a split look good - except a
    /// question or exclamation mark ending the pair, which touches the letter before it in some
    /// fonts ("What?" read as "Wha*").
    /// </summary>
    private NOcrChar? MatchTouchingLetters(NikseBitmap2 bitmap, int topMargin, int maxWrongPixels, int depth, out double rate, bool returnStrokeEnds = false)
    {
        rate = double.MaxValue;
        var width = bitmap.Width;
        var height = bitmap.Height;
        if (width < 10 || width * 10 < height * 7)
        {
            return null;
        }

        var ink = new int[width];
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                if (bitmap.GetAlpha(x, y) > 150)
                {
                    ink[x]++;
                }
            }
        }

        var cuts = Enumerable.Range(width / 4, width / 2 + 1)
            .Where(x => x > 0 && x < width - 1)
            .OrderBy(x => ink[x])
            .ThenBy(x => Math.Abs(x - width / 2))
            .ToList();
        // Up to three cuts; for a straightened italic glyph (returnStrokeEnds) each is tried with
        // and without a stroke end given back to its letter (see ReturnStrokeEnds; a cut through
        // the dot of an "i" moves the dot's remainder too). The best fit over all of them wins
        // rather than the first that fits: the thinnest column of "fw" is inside the "w".
        var tried = new List<int>();
        NOcrChar? bestPair = null;
        var bestPairRate = double.MaxValue;
        foreach (var cut in cuts)
        {
            if (tried.Count == 3)
            {
                break;
            }

            if (tried.Any(t => Math.Abs(t - cut) <= 2))
            {
                continue;
            }

            tried.Add(cut);
            var plainLeft = bitmap.CopyRectangle(new NikseRectangle(0, 0, cut, height));
            var plainRight = bitmap.CopyRectangle(new NikseRectangle(cut + 1, 0, width - cut - 1, height));
            var returnedRight = returnStrokeEnds ? new NikseBitmap2(plainRight) : plainRight;
            var returnedLeft = returnStrokeEnds ? ReturnStrokeEnds(bitmap, cut, plainLeft, returnedRight) : plainLeft;
            var attempts = ReferenceEquals(returnedLeft, plainLeft)
                ? new[] { (plainLeft, plainRight) }
                : new[] { (returnedLeft, returnedRight), (plainLeft, plainRight) };
            foreach (var (leftHalf, rightHalf) in attempts)
            {
                var left = TrimToInk(leftHalf, out var leftTop);
                var right = TrimToInk(rightHalf, out var rightTop);
                if (left == null || right == null)
                {
                    continue;
                }

                var leftMatch = MatchLetterOrPair(left, topMargin + leftTop, maxWrongPixels, depth, out var leftRate, returnStrokeEnds);
                if (leftMatch == null || leftRate >= bestPairRate)
                {
                    continue;
                }

                var rightMatch = MatchLetterOrPair(right, topMargin + rightTop, maxWrongPixels, depth, out var rightRate, returnStrokeEnds, allowEndMark: depth == 0);
                var endMark = rightMatch?.Text is "?" or "!";
                if (rightMatch == null || endMark && !leftMatch.Text.All(char.IsLetter) ||
                    !endMark && leftMatch.Text.All(char.IsDigit) != rightMatch.Text.All(char.IsDigit))
                {
                    // Touching letters or touching digits, never one of each: an "M" cut in two
                    // read as "b1" or "A4".
                    continue;
                }

                var attemptRate = Math.Max(leftRate, rightRate);
                if (attemptRate >= bestPairRate)
                {
                    continue;
                }

                // A "w" cut down its middle is two "v"s - it was one letter all along.
                var text = HarmonizeCase(leftMatch.Text, rightMatch.Text, left, right, leftTop, rightTop) switch
                {
                    "vv" => "w",
                    "VV" => "W",
                    var pair => pair,
                };

                bestPairRate = attemptRate;
                bestPair = new NOcrChar(text)
                {
                    Width = width,
                    Height = height,
                    MarginTop = topMargin,
                    Italic = leftMatch.Italic && rightMatch.Italic,
                };
            }
        }

        rate = bestPairRate;
        return bestPair;
    }

    // Base letters a composed mark may sit on: not the dotted or tall thin ones, where a dot or
    // an accent is part of the letter ("i", "j") or a caron is drawn beside it ("ď", "ť", "ľ").
    private const string ComposableBaseLetters = "aceinorsuyzACEGINORSUYZgwWlL";
    private const double ComposedBodyMaxRate = 0.05;

    /// <summary>
    /// Reads a glyph that matched nothing as a letter with a mark over it: the rows above the
    /// first blank row in its top half are the mark, the rest is the body. The body must match a
    /// letter on its own; the mark is told by its shape (one dot, two dots, a stroke rising to the
    /// right or to the left, a "v" or a "^"), and the two compose into one precomposed letter
    /// ("ż", "ś", "ć", "ń", "č", "ê"). A database without Polish or Czech entries read those as
    /// "*" ("Mo*e" for "Może").
    /// </summary>
    private NOcrChar? MatchComposedAccent(NikseBitmap2 bitmap, int topMargin, int maxWrongPixels) =>
        MatchComposedAccent(bitmap, topMargin, maxWrongPixels, out _);

    private NOcrChar? MatchComposedAccent(NikseBitmap2 bitmap, int topMargin, int maxWrongPixels, out double bodyRate)
    {
        bodyRate = double.MaxValue;
        var width = bitmap.Width;
        var height = bitmap.Height;
        if (height < 10 || width < 4)
        {
            return null;
        }

        var rowInk = new int[height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (bitmap.GetAlpha(x, y) > 150)
                {
                    rowInk[y]++;
                }
            }
        }

        // The mark: ink from the top down to the first blank row, within the top 45%.
        var gapStart = -1;
        for (var y = 1; y < height * 45 / 100; y++)
        {
            if (rowInk[y] == 0 && rowInk[y - 1] > 0)
            {
                gapStart = y;
                break;
            }
        }

        if (gapStart < 0)
        {
            return null;
        }

        var bodyStart = gapStart;
        while (bodyStart < height && rowInk[bodyStart] == 0)
        {
            bodyStart++;
        }

        if (height - bodyStart < height / 2)
        {
            return null;
        }

        var markPart = TrimToInkBox(bitmap.CopyRectangle(new NikseRectangle(0, 0, width, gapStart)), out _, out _);
        var bodyPart = TrimToInkBox(bitmap.CopyRectangle(new NikseRectangle(0, bodyStart, width, height - bodyStart)), out _, out var bodyTop);
        if (markPart == null || bodyPart == null || markPart.Width * markPart.Height < 4)
        {
            return null;
        }

        var body = GetMatchSingle(bodyPart, topMargin + bodyStart + bodyTop, false, maxWrongPixels, false, false, BaselinePlacement.Unknown, out bodyRate);
        if (body is not { Text.Length: 1 } || bodyRate > ComposedBodyMaxRate || !ComposableBaseLetters.Contains(body.Text[0]))
        {
            return null;
        }

        var mark = ClassifyMark(markPart, bodyPart.Width);
        if (mark == null)
        {
            return null;
        }

        var baseText = body.Text switch
        {
            // A dotless body under a mark: the matcher reads it as "l"/"I"/"ı" by its shape.
            "l" or "I" when bodyPart.Height * 10 < height * 7 => "i",
            "l" or "L" => null,
            _ => body.Text,
        };

        if (baseText == null || baseText == "i" && mark == '\u0307')
        {
            return null;
        }

        var text = (baseText + mark).Normalize(System.Text.NormalizationForm.FormC);
        if (text.Length != 1 || text[0] < '\u00C0' || text[0] > '\u017F')
        {
            return null;
        }

        return new NOcrChar(text)
        {
            Width = width,
            Height = height,
            MarginTop = topMargin,
            Italic = body.Italic,
        };
    }

    /// <summary>
    /// "ł" or "Ł": a stem through the whole glyph with a stroke crossing it in the middle rows,
    /// rising to the right (ink on both sides of the stem, lower on the left), and for "Ł" a foot
    /// along the bottom to the right. A plain "l" has no ink beside its stem, and a comma or an
    /// apostrophe has its head beside the top of it.
    /// </summary>
    private static NOcrChar? MatchStrokedL(NikseBitmap2 bitmap, int topMargin)
    {
        var width = bitmap.Width;
        var height = bitmap.Height;
        if (height < 10 || width < 4 || width * 10 > height * 9)
        {
            return null;
        }

        var columnInk = new int[width];
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                if (bitmap.GetAlpha(x, y) > 150)
                {
                    columnInk[x]++;
                }
            }
        }

        // The stem: the run of columns inked over 80% of the height.
        var stemStart = -1;
        var stemEnd = -1;
        for (var x = 0; x < width; x++)
        {
            if (columnInk[x] * 10 < height * 8)
            {
                continue;
            }

            if (stemStart >= 0 && x != stemEnd + 1)
            {
                return null;
            }

            if (stemStart < 0)
            {
                stemStart = x;
            }

            stemEnd = x;
        }

        if (stemStart <= 0 || stemEnd >= width - 1 || (stemEnd - stemStart + 1) * 10 > width * 7)
        {
            return null;
        }

        // Ink beside the stem: where it is, rows and sides. Every row has ink - a blank row is
        // the gap of a "!".
        var footRows = Math.Max(2, height / 6);
        long leftY = 0, rightY = 0;
        int leftCount = 0, rightCount = 0, footRight = 0, leftRows = 0, rightRows = 0;
        for (var y = 0; y < height; y++)
        {
            var rowHasInk = false;
            var rowHasLeft = false;
            var rowHasRight = false;
            for (var x = 0; x < width; x++)
            {
                rowHasInk |= bitmap.GetAlpha(x, y) > 150;
                if ((x >= stemStart && x <= stemEnd) || bitmap.GetAlpha(x, y) <= 150)
                {
                    continue;
                }

                if (y >= height - footRows && x > stemEnd)
                {
                    footRight++;
                    continue;
                }

                if (y < height / 5 || y > height * 4 / 5)
                {
                    // Nothing beside the top or the bottom of the stem but a pixel of its edge:
                    // the head of a comma or an apostrophe is there.
                    if (x < stemStart - 1 || x > stemEnd + 1)
                    {
                        return null;
                    }

                    continue;
                }

                if (x < stemStart)
                {
                    leftY += y;
                    leftCount++;
                    rowHasLeft = true;
                }
                else
                {
                    rightY += y;
                    rightCount++;
                    rowHasRight = true;
                }
            }

            if (!rowHasInk)
            {
                return null;
            }

            leftRows += rowHasLeft ? 1 : 0;
            rightRows += rowHasRight ? 1 : 0;
        }

        // Each end of the stroke is short; a taper or a bulge runs along the stem.
        if (leftRows * 100 > height * 35 || rightRows * 100 > height * 35)
        {
            return null;
        }

        // The stroke rises to the right: its left end is clearly lower than its right end, while a
        // tapered "!" or a serif has ink on both sides at the same rows.
        if (leftCount < 2 || rightCount < 2 ||
            (leftY / (double)leftCount - rightY / (double)rightCount) * 12 < Math.Max(12, height))
        {
            return null;
        }

        var capital = footRight >= footRows * (width - stemEnd - 1) * 6 / 10 && width - stemEnd - 1 >= (stemEnd - stemStart + 1);
        return new NOcrChar(capital ? "Ł" : "ł")
        {
            Width = width,
            Height = height,
            MarginTop = topMargin,
        };
    }

    // Letters that take an ogonek ("ą", "ę", "ų"), and how well the body must fit one of them.
    private const string OgonekBaseLetters = "aeuAEU";
    private const double OgonekBodyMaxRate = 0.04;

    /// <summary>
    /// Reads a glyph that matched nothing as a letter with an ogonek - the hook under the right
    /// side of "ą" and "ę" that no Latin database entry has, so Polish text came out as "si*",
    /// "Wygl*da". The hook joins the letter, so there is no blank row to cut at: each cut in the
    /// bottom 45% is tried, and the body above it must fit one of the ogonek letters while the
    /// ink below it is a small piece leaning right.
    /// </summary>
    private NOcrChar? MatchOgonek(NikseBitmap2 bitmap, int topMargin)
    {
        var width = bitmap.Width;
        var height = bitmap.Height;
        if (height < 12 || width < 6)
        {
            return null;
        }

        var total = 0;
        var rowInk = new int[height];
        var rowSumX = new long[height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (bitmap.GetAlpha(x, y) > 150)
                {
                    rowInk[y]++;
                    rowSumX[y] += x;
                    total++;
                }
            }
        }

        NOcrChar? best = null;
        var bestRate = OgonekBodyMaxRate;
        long tailInk = 0;
        long tailSumX = 0;
        var tailWidest = 0;
        for (var cut = height - 1; cut >= height * 55 / 100; cut--)
        {
            // Rows cut .. height-1 are the hook: a narrow stroke, so cutting a wide row - the
            // bottom of the letter's own bowl - ends the search.
            tailInk += rowInk[cut];
            tailSumX += rowSumX[cut];
            tailWidest = Math.Max(tailWidest, rowInk[cut]);
            if (tailWidest * 100 > width * 60)
            {
                break;
            }

            // The hook hangs under the middle or the right of the letter (some fonts draw it
            // detached, under the middle), never off its left edge.
            if (tailInk == 0 || tailInk * 10 > total * 3 || tailSumX < tailInk * width * 2 / 10 || rowInk[cut - 1] == 0)
            {
                continue;
            }

            var body = TrimToInkBox(bitmap.CopyRectangle(new NikseRectangle(0, 0, width, cut)), out _, out _);
            if (body == null || body.Width * 10 < width * 6 || body.Width * body.Height < SmallGlyphAreaLimit)
            {
                continue;
            }

            foreach (var letter in OgonekBaseLetters)
            {
                var (match, rate) = FindBestByText(body, letter.ToString(), bestRate);
                if (match != null && rate < bestRate)
                {
                    best = match;
                    bestRate = rate;
                }
            }
        }

        // A plain letter that only missed the error budget fits its own entries whole about as
        // well as with its bottom cut off.
        if (best == null || FindBestByText(bitmap, best.Text, bestRate + 0.005).Match != null)
        {
            return null;
        }

        return new NOcrChar((best.Text + "\u0328").Normalize(System.Text.NormalizationForm.FormC))
        {
            Width = width,
            Height = height,
            MarginTop = topMargin,
            Italic = best.Italic,
        };
    }

    /// <summary>
    /// The combining mark a small piece of ink over a letter is: two blobs side by side are a
    /// diaeresis, a stroke whose top leans right an acute and left a grave, a compact blob a dot,
    /// a "v" (ink low in the middle, high at the sides) a caron and a "^" a circumflex. Null when
    /// it is none of these.
    /// </summary>
    internal static char? ClassifyMark(NikseBitmap2 mark, int bodyWidth)
    {
        var width = mark.Width;
        var height = mark.Height;
        bool Ink(int x, int y) => mark.GetAlpha(x, y) > 150;

        var columnInk = new int[width];
        var total = 0;
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                if (Ink(x, y))
                {
                    columnInk[x]++;
                    total++;
                }
            }
        }

        // Two blobs: a blank column between two inked runs.
        var runs = 0;
        for (var x = 0; x < width; x++)
        {
            if (columnInk[x] > 0 && (x == 0 || columnInk[x - 1] == 0))
            {
                runs++;
            }
        }

        if (runs == 2)
        {
            return '\u0308';
        }

        if (runs != 1 || width > bodyWidth * 1.2)
        {
            return null;
        }

        // Where the ink is in the top and bottom rows, as the mean x of each.
        double MeanX(int y0, int y1)
        {
            double sum = 0;
            var count = 0;
            for (var y = y0; y < y1; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    if (Ink(x, y))
                    {
                        sum += x;
                        count++;
                    }
                }
            }

            return count == 0 ? width / 2.0 : sum / count;
        }

        var band = Math.Max(1, height / 3);
        var topX = MeanX(0, band);
        var bottomX = MeanX(height - band, height);
        var lean = (topX - bottomX) / width;
        if (lean > 0.2)
        {
            return '\u0301';
        }

        if (lean < -0.2)
        {
            return '\u0300';
        }

        // A dot: about as wide as tall and mostly ink. A small acute is a compact blob too, so
        // the lean is checked first.
        if (width * 10 <= height * 16 && height * 10 <= width * 16 && total * 10 >= width * height * 6)
        {
            return '\u0307';
        }

        if (width * 10 < height * 13)
        {
            return null;
        }

        // A "v" or a "^": compare the ink spread across the top and the bottom rows.
        int Spread(int y0, int y1)
        {
            var min = width;
            var max = -1;
            for (var y = y0; y < y1; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    if (Ink(x, y))
                    {
                        min = Math.Min(min, x);
                        max = Math.Max(max, x);
                    }
                }
            }

            return max < 0 ? 0 : max - min + 1;
        }

        var topSpread = Spread(0, band);
        var bottomSpread = Spread(height - band, height);
        if (topSpread * 10 >= bottomSpread * 15)
        {
            return '\u030C';
        }

        if (bottomSpread * 10 >= topSpread * 15)
        {
            return '\u0302';
        }

        return null;
    }

    /// <summary>The inked box of <paramref name="bitmap"/>, and its offset; null when blank.</summary>
    private static NikseBitmap2? TrimToInkBox(NikseBitmap2 bitmap, out int left, out int top)
    {
        left = 0;
        top = 0;
        int minX = bitmap.Width, minY = bitmap.Height, maxX = -1, maxY = -1;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetAlpha(x, y) > 150)
                {
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            }
        }

        if (maxX < 0)
        {
            return null;
        }

        left = minX;
        top = minY;
        return bitmap.CopyRectangle(new NikseRectangle(minX, minY, maxX - minX + 1, maxY - minY + 1));
    }

    // Letters whose capital is the same shape as the lowercase, only taller.
    private const string SameShapeCapitals = "CKOPSUVWXZ";

    /// <summary>
    /// Each half is matched on its own, so a lowercase "s" the height of its neighbour "r" can
    /// come back as a scaled "S" ("rS", "Vv"). Two halves of the same height and top are the
    /// same case: a capital is taller than an x-height letter next to it.
    /// </summary>
    internal static string HarmonizeCase(string leftText, string rightText, NikseBitmap2 left, NikseBitmap2 right, int leftTop, int rightTop)
    {
        if (leftText.Length != 1 || rightText.Length != 1)
        {
            return leftText + rightText;
        }

        var tolerance = Math.Max(2, Math.Max(left.Height, right.Height) / 8);
        var sameSize = Math.Abs(left.Height - right.Height) <= tolerance && Math.Abs(leftTop - rightTop) <= tolerance;
        if (!sameSize)
        {
            return leftText + rightText;
        }

        var l = leftText[0];
        var r = rightText[0];
        if (char.IsLower(l) && char.IsUpper(r) && SameShapeCapitals.Contains(r))
        {
            r = char.ToLowerInvariant(r);
        }
        else if (char.IsUpper(l) && char.IsLower(r) && SameShapeCapitals.Contains(l))
        {
            l = char.ToLowerInvariant(l);
        }

        return string.Concat(l, r);
    }

    /// <summary>
    /// The cut runs down a column, so the arm of an "f" or the crossbar of a "t" reaching over
    /// the next letter leaves its end on that letter's side ("fa": a stub above the "a" that
    /// reads as an accent, "Ià", while the "f" without its arm reads as "I"). A piece of ink in
    /// the right half that is not that half's main body, touches the cut, and continues through
    /// the cut column in the whole glyph is such a stroke end: it goes back to the left half.
    /// The dot of an "i" or an accent next to the cut does not continue through it and stays.
    /// </summary>
    internal static NikseBitmap2 ReturnStrokeEnds(NikseBitmap2 whole, int cut, NikseBitmap2 left, NikseBitmap2 right)
    {
        var width = right.Width;
        var height = right.Height;
        if (width <= 0 || height <= 0)
        {
            return left;
        }

        var label = new int[width * height];
        var sizes = new List<int> { 0 };
        var continues = new List<bool> { false };
        var maxX = new List<int> { 0 };
        var minY = new List<int> { 0 };
        var maxY = new List<int> { 0 };
        var stack = new Stack<int>();
        for (var start = 0; start < label.Length; start++)
        {
            if (label[start] != 0 || right.GetAlpha(start % width, start / width) <= 150)
            {
                continue;
            }

            var id = sizes.Count;
            sizes.Add(0);
            continues.Add(false);
            maxX.Add(0);
            minY.Add(height);
            maxY.Add(0);
            label[start] = id;
            stack.Push(start);
            while (stack.Count > 0)
            {
                var index = stack.Pop();
                var x = index % width;
                var y = index / width;
                sizes[id]++;
                maxX[id] = Math.Max(maxX[id], x);
                minY[id] = Math.Min(minY[id], y);
                maxY[id] = Math.Max(maxY[id], y);
                if (x == 0 && whole.GetAlpha(cut, y) > 150)
                {
                    continues[id] = true;
                }

                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var nx = x + dx;
                        var ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                        {
                            continue;
                        }

                        var n = ny * width + nx;
                        if (label[n] == 0 && right.GetAlpha(nx, ny) > 150)
                        {
                            label[n] = id;
                            stack.Push(n);
                        }
                    }
                }
            }
        }

        if (sizes.Count <= 2)
        {
            return left; // one piece: nothing to give back
        }

        var main = 1;
        for (var id = 2; id < sizes.Count; id++)
        {
            if (sizes[id] > sizes[main])
            {
                main = id;
            }
        }

        // A stroke end is a sliver: no taller than a stroke is thick and far smaller than the
        // letter. The top curl of an "s" cut through its spine, or the middle of a "w", is
        // neither and stays where it is.
        var extent = 0;
        for (var id = 1; id < sizes.Count; id++)
        {
            if (id != main && continues[id] && (maxY[id] - minY[id] + 1) * 4 <= height && sizes[id] * 4 <= sizes[main])
            {
                extent = Math.Max(extent, maxX[id] + 1);
            }
            else
            {
                continues[id] = false;
            }
        }

        if (extent == 0)
        {
            return left;
        }

        // Widen the left half over the cut column and the stroke ends, and move them across.
        var widened = new NikseBitmap2(cut + 1 + extent, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < cut; x++)
            {
                var alpha = left.GetAlpha(x, y);
                if (alpha > 0)
                {
                    widened.SetPixel(x, y, left.GetPixel(x, y));
                }
            }
        }

        for (var index = 0; index < label.Length; index++)
        {
            var id = label[index];
            if (id == 0 || id == main || !continues[id])
            {
                continue;
            }

            var x = index % width;
            var y = index / width;
            widened.SetPixel(cut + 1 + x, y, right.GetPixel(x, y));
            right.SetAlpha(x, y, 0);
            if (x == 0 && whole.GetAlpha(cut, y) > 150)
            {
                widened.SetPixel(cut, y, whole.GetPixel(cut, y));
            }
        }

        return widened;
    }

    private NOcrChar? MatchLetterOrPair(NikseBitmap2 part, int topMargin, int maxWrongPixels, int depth, out double rate, bool returnStrokeEnds, bool allowEndMark = false)
    {
        var match = GetMatchSingle(part, topMargin, false, maxWrongPixels, false, false, BaselinePlacement.Unknown, out rate);
        if (match != null)
        {
            return match.Text.All(char.IsLetterOrDigit) || allowEndMark && match.Text is "?" or "!" ? match : null;
        }

        rate = double.MaxValue;
        return depth == 0 ? MatchTouchingLetters(part, topMargin, maxWrongPixels, depth + 1, out rate, returnStrokeEnds) : null;
    }

    /// <summary>The part of <paramref name="bitmap"/> that has ink, and how many rows were cut off its top.</summary>
    private static NikseBitmap2? TrimToInk(NikseBitmap2 bitmap, out int top)
    {
        top = 0;
        int minX = bitmap.Width, minY = bitmap.Height, maxX = -1, maxY = -1;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetAlpha(x, y) > 150)
                {
                    minX = Math.Min(minX, x);
                    maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                }
            }
        }

        // Too small to be a letter: a sliver of the neighbour's stroke.
        if (maxX < 0 || maxX - minX + 1 < 3 || maxY - minY + 1 < bitmap.Height / 3)
        {
            return null;
        }

        top = minY;
        return bitmap.CopyRectangle(new NikseRectangle(minX, minY, maxX - minX + 1, maxY - minY + 1));
    }

    /// <summary>
    /// "ы"/"Ы" is a soft sign plus a separate bar. The trained two-part entries only fit fonts
    /// with a similar gap and weight - in a heavy outlined font the pair is far wider than any
    /// trained one and came out as "ьІ". A soft sign directly followed (no space) by a dotless bar
    /// of the same height and top is that letter in any font: a capital "І" after a lowercase
    /// "ь" is taller, and a dotted "і"/"ї" is taller than its neighbours too. In heavy italic the
    /// soft sign half can read as a hard sign and the bar as "Ї" or "/" ("тъЇ", "мъ/"); neither
    /// "ъ" nor "ь" is ever followed by such a bar, so those count as well.
    /// </summary>
    private NOcrChar? ComposeYery(NOcrChar? softSign, List<ImageSplitterItem2> list, ImageSplitterItem2 item, bool deepSeek, int maxWrongPixels, bool lastDitch)
    {
        if (softSign?.Text is not ("ь" or "Ь" or "ъ" or "Ъ") || item.NikseBitmap == null)
        {
            return softSign;
        }

        var index = list.IndexOf(item);
        var next = index >= 0 && index + 1 < list.Count ? list[index + 1] : null;
        if (next?.NikseBitmap == null)
        {
            return softSign;
        }

        var height = item.NikseBitmap.Height;
        var tolerance = Math.Max(2, height / 8);
        if (Math.Abs(next.NikseBitmap.Height - height) > tolerance ||
            Math.Abs(next.Top - item.Top) > tolerance ||
            next.NikseBitmap.Width >= item.NikseBitmap.Width)
        {
            return softSign;
        }

        var bar = GetMatchSingle(next.NikseBitmap, next.Top, deepSeek, maxWrongPixels, lastDitch);
        if (bar?.Text is not ("І" or "і" or "Ї" or "ї" or "l" or "I" or "|" or "/" or "1"))
        {
            return softSign;
        }

        return new NOcrChar(softSign)
        {
            Text = softSign.Text is "ь" or "ъ" ? "ы" : "Ы",
            ExpandCount = 2,
        };
    }

    private void CacheMatch(MatchCacheKey key, MatchCacheEntry entry)
    {
        lock (_lock)
        {
            if (_matchCache.Count >= MatchCacheMaxEntries)
            {
                _matchCache.Clear();
            }

            _matchCache[key] = entry;
        }
    }

    private NOcrChar? GetExactMatchSingle(NikseBitmap2 bitmap, int topMargin, BaselinePlacement placement = BaselinePlacement.Unknown, string? requiredText = null)
    {
        var index = _exactSizeIndex;
        if (index == null)
        {
            lock (_lock)
            {
                index = _exactSizeIndex;
                if (index == null)
                {
                    index = new Dictionary<long, List<NOcrChar>>();
                    foreach (var oc in OcrCharacters)
                    {
                        var k = ((long)oc.Width << 32) | (uint)oc.Height;
                        if (!index.TryGetValue(k, out var bucket))
                        {
                            bucket = new List<NOcrChar>();
                            index[k] = bucket;
                        }

                        bucket.Add(oc);
                    }

                    _exactSizeIndex = index;
                }
            }
        }

        if (!index.TryGetValue(((long)bitmap.Width << 32) | (uint)bitmap.Height, out var candidates))
        {
            return null;
        }

        foreach (var oc in candidates)
        {
            if ((requiredText == null || oc.Text == requiredText) &&
                (Math.Abs(oc.MarginTop - topMargin) < 5 || MatchesByBaseline(bitmap, oc, placement)) &&
                FitsBaselinePlacement(oc, placement) && IsMatch(bitmap, oc, 0))
            {
                return oc;
            }
        }

        return null;
    }

    public NOcrChar? GetMatchSingle(NikseBitmap2 bitmap, int topMargin, bool deepSeek, int maxWrongPixels, bool lastDitch = false, bool skipExactCheck = false, BaselinePlacement placement = BaselinePlacement.Unknown)
    {
        return GetMatchSingle(bitmap, topMargin, deepSeek, maxWrongPixels, lastDitch, skipExactCheck, placement, out _);
    }

    /// <param name="matchRate">The winner's share of wrong points (0 for an exact match, <see cref="double.MaxValue"/> for none).</param>
    private NOcrChar? GetMatchSingle(NikseBitmap2 bitmap, int topMargin, bool deepSeek, int maxWrongPixels, bool lastDitch, bool skipExactCheck, BaselinePlacement placement, out double matchRate)
    {
        matchRate = double.MaxValue;
        if (!skipExactCheck)
        {
            var exact = GetExactMatchSingle(bitmap, topMargin, placement);
            if (exact != null)
            {
                matchRate = 0;
                return exact;
            }
        }

        var heightToWidthPercent = bitmap.Height * 100.0 / bitmap.Width;

        // Scale the loose passes' error budgets with the glyph's pixel area: 20 wrong pixels is
        // nothing on a 25x35 letter but lets a ~50-pixel apostrophe, dash or dot match almost
        // anything (e.g. "-" was claimed by "." in the last-ditch pass). One error per 8 pixels
        // of area leaves normal letters unaffected and only tightens tiny glyphs; the floor of 8
        // keeps cross-size matching of small glyphs possible.
        var areaErrorCap = Math.Max(8, bitmap.Width * bitmap.Height / 8);
        var hasRowGap = HasGapOrNeck(bitmap);

        // A degree sign or ordinal "º" is a ring; scaled down to a raised italic apostrophe it fit
        // that solid blob within the loose budgets ("s°est"). Only glyphs above the baseline may
        // be one.
        var hasHole = placement == BaselinePlacement.AboveBaseline && HasEnclosedHole(bitmap);

        foreach (var pass in MatchPasses)
        {
            if (pass.RequireDeepSeek && !deepSeek)
            {
                continue;
            }

            if (pass.RequireLastDitch && !lastDitch)
            {
                continue;
            }

            if (maxWrongPixels < pass.MinAllowance)
            {
                continue;
            }

            var errorsAllowed = pass.ErrorsAllowed(maxWrongPixels);

            // Best-match within the pass: the first candidate that fits the error budget used to
            // win outright, so with generous budgets a mediocre early entry beat a near-perfect
            // later one. Now the candidate with the lowest share of wrong points wins; ties keep
            // list order (newest first), so a user's just-added character still takes precedence
            // over an equally-good older one. Ranking by share instead of by count matters once
            // entries differ in line count: a 100-line entry (from Train nOCR) used to beat a
            // 300-line one on a count that was low only because fewer points were checked, which
            // read "o" as a sparsely trained "ø" and "i" as "ì".
            NOcrChar? best = null;
            var bestRate = double.MaxValue;
            NOcrChar? scaledBest = null;
            var scaledRate = double.MaxValue;
            var bestScore = double.MaxValue;
            NOcrChar? bestUpper = null;
            var bestUpperRate = double.MaxValue;
            NOcrChar? bestLower = null;
            var bestLowerRate = double.MaxValue;
            foreach (var oc in OcrCharacters)
            {
                if (oc.ExactOnly || !PassFilter(bitmap, heightToWidthPercent, oc, topMargin, pass, placement) || !FitsBaselinePlacement(oc, placement) ||
                    !hasRowGap && (IsDottedOrAccentedI(oc.Text) || oc.Text == "!") || !hasHole && IsRaisedRing(oc.Text))
                {
                    continue;
                }

                // Sensitive characters (O/o/0, quotes, dashes, ...) get a tighter budget within
                // the same pass instead of being deferred to a later pass: excluding them
                // entirely let non-sensitive lookalikes (Q, C, .) claim their glyphs at up to
                // 20 errors before the sensitive candidate was ever considered.
                var candidateAllowed = oc.IsSensitive && pass.ErrorsAllowedSensitive != null
                    ? pass.ErrorsAllowedSensitive(maxWrongPixels)
                    : errorsAllowed;

                // The number of points walked grows with the glyph's size, so a character trained
                // at 20 px and matched at 40 px collects twice the errors for the same fit.
                var scale = bitmap.Height / (double)oc.Height;
                if (scale > 1)
                {
                    candidateAllowed = (int)Math.Round(candidateAllowed * scale);
                }

                var budget = Math.Min(candidateAllowed, areaErrorCap);

                // A candidate can only win with a lower share than the best so far, and its share
                // is at least errors / (all its points). Check that after counting: the point
                // bound scales every line of the entry, which costs more than the counting it
                // could cut short, as most candidates exceed the plain budget within a few lines.
                if (TryCountErrors(bitmap, oc, budget, out var errors, out var points) && points > 0 &&
                    (best == null || errors < (bestRate + CaseTwinRateMargin) * CountPointsUpperBound(oc, bitmap.Width, bitmap.Height)))
                {
                    var rate = errors / (double)points;
                    if (IsCaseTwinLetter(oc.Text))
                    {
                        if (char.IsUpper(oc.Text[0]) && rate < bestUpperRate)
                        {
                            bestUpper = oc;
                            bestUpperRate = rate;
                        }
                        else if (char.IsLower(oc.Text[0]) && rate < bestLowerRate)
                        {
                            bestLower = oc;
                            bestLowerRate = rate;
                        }
                    }

                    // Rank scaled letters separately. Punctuation, numbers and
                    // joined glyphs have very different size distributions.
                    var score = rate + ScalingPenalty(scale, bitmap.Height);
                    if (score < bestScore)
                    {
                        scaledBest = oc;
                        scaledRate = rate;
                        bestScore = score;
                    }

                    if (rate < bestRate)
                    {
                        best = oc;
                        bestRate = rate;
                        if (rate == 0 && score == 0 && !IsCaseTwinLetter(oc.Text))
                        {
                            break;
                        }
                    }
                }
            }

            if (scaledBest != best && CanCompareScale(best, scaledBest))
            {
                best = scaledBest;
                bestRate = scaledRate;
            }

            if (best != null && IsCaseTwinLetter(best.Text) && (bestUpper == null || bestLower == null))
            {
                // The strict passes gate on size, so the other case (smaller or bigger by
                // definition) is often not even a candidate in the pass that found this one.
                var twinText = char.IsUpper(best.Text[0]) ? best.Text.ToLowerInvariant() : best.Text.ToUpperInvariant();
                var (twin, twinRate) = FindBestByText(bitmap, twinText, bestRate + CaseTwinRateMargin);
                if (char.IsUpper(twinText[0]))
                {
                    (bestUpper, bestUpperRate) = (twin, twinRate);
                }
                else
                {
                    (bestLower, bestLowerRate) = (twin, twinRate);
                }
            }

            best = ResolveCaseTwin(best, bestRate, bestUpper, bestUpperRate, bestLower, bestLowerRate, bitmap.Height, topMargin);
            best = PreferUnaccented(bitmap, best, bestRate, hasRowGap);

            if (best != null)
            {
                matchRate = bestRate;
                return best;
            }
        }

        return null;
    }

    /// <summary>
    /// Where a glyph's bottom is relative to its line's baseline: dots, commas and low quotes
    /// sit on it, dashes and raised quotes float above it. Pixels alone can't tell a heavy dot
    /// from a short dash (both a solid blob), and the loose passes' top-margin tolerance let a
    /// dash entry claim the period at the end of a line.
    /// </summary>
    public enum BaselinePlacement
    {
        Unknown,
        OnBaseline,
        AboveBaseline,
    }

    /// <summary>
    /// For a small mark in a line of text: <see cref="BaselinePlacement.OnBaseline"/> when its
    /// bottom is within a tenth of the line height of the baseline (or below it),
    /// <see cref="BaselinePlacement.AboveBaseline"/> when it is at least a fifth of the line height
    /// above it, otherwise unknown. Also unknown unless at least three glyphs in the line are half
    /// as tall again as this one - in a line of nothing but marks ("■ ■ ■") the median bottom is
    /// no baseline, and letters don't need the check.
    /// </summary>
    public static BaselinePlacement GetBaselinePlacement(List<ImageSplitterItem2> list, ImageSplitterItem2 item)
    {
        if (item.Baseline is not { } baseline || item.NikseBitmap == null || baseline <= 0)
        {
            return BaselinePlacement.Unknown;
        }

        var index = list.IndexOf(item);
        var start = index;
        while (start > 0 && list[start - 1].SpecialCharacter != Environment.NewLine)
        {
            start--;
        }

        var tallerGlyphs = 0;
        for (var i = start; i < list.Count && list[i].SpecialCharacter != Environment.NewLine; i++)
        {
            if (list[i].NikseBitmap is { } bitmap && bitmap.Height * 2 >= item.NikseBitmap.Height * 3)
            {
                tallerGlyphs++;
            }
        }

        if (index < 0 || tallerGlyphs < 3)
        {
            return BaselinePlacement.Unknown;
        }

        var gap = baseline - (item.Top + item.NikseBitmap.Height);
        if (gap <= Math.Max(2, baseline / 10))
        {
            return BaselinePlacement.OnBaseline;
        }

        if (gap >= Math.Max(3, baseline / 5))
        {
            return BaselinePlacement.AboveBaseline;
        }

        return BaselinePlacement.Unknown;
    }

    /// <summary>
    /// Marks whose shape has no lookalike at the other height: a dash or a degree sign never sits
    /// on the baseline, a period, ellipsis or underscore never floats above it - nor do the marks
    /// that end in a dot on it ("!", "?", ":", ";"), whose scaled-down bar fit an apostrophe
    /// ("can!t", "We!re").
    /// A degree sign or ordinal "º" needs a placement above the baseline: its ring scaled up is
    /// an "o", and placement is only known for marks that are small next to their line - a
    /// full-size "o" or one half of a touching "to" is Unknown, and read as "°" once the database
    /// had degree entries ("secol°", #17373).
    /// </summary>
    private static bool FitsBaselinePlacement(NOcrChar oc, BaselinePlacement placement) => IsRaisedRing(oc.Text)
        ? placement == BaselinePlacement.AboveBaseline
        : placement switch
    {
        BaselinePlacement.OnBaseline => oc.Text is not ("-" or "‐" or "–" or "—" or "^"),
        BaselinePlacement.AboveBaseline => oc.Text is not ("." or "…" or "_" or "!" or "?" or ":" or ";" or "¡" or "¿"),
        _ => true,
    };

    /// <summary>
    /// Commas and quotes are the same shapes at different heights: a comma above the baseline
    /// is an apostrophe ("we,ve"), a raised quote on the baseline is a comma or a low quote. A
    /// "comma" that doesn't hang below the baseline and is about as wide as tall is a period -
    /// in heavy fonts a solid dot fits a comma entry scaled down.
    /// </summary>
    private static NOcrChar? PlaceMark(NOcrChar? match, BaselinePlacement placement, ImageSplitterItem2 item)
    {
        var text = (placement, match?.Text) switch
        {
            (BaselinePlacement.OnBaseline, ",") when !HangsBelowBaseline(item) &&
                                                     item.NikseBitmap!.Height * 3 <= item.NikseBitmap.Width * 4 => ".",
            // A narrow upright apostrophe can be identical to a scaled I or l.
            // Require a short, raised stroke to avoid changing full-height bars.
            (BaselinePlacement.AboveBaseline, "I" or "l") when item.NikseBitmap!.Height * 2 < item.Baseline &&
                item.NikseBitmap.Height >= 3 * item.NikseBitmap.Width => "'",
            (BaselinePlacement.AboveBaseline, "f" or "ł") when item.NikseBitmap!.Height * 2 < item.Baseline => "'",
            (BaselinePlacement.AboveBaseline, ",") => "'",
            (BaselinePlacement.AboveBaseline, "„") => "\"",
            (BaselinePlacement.AboveBaseline, "o" or "O" or "0" or "Q") when HasEnclosedHole(item.NikseBitmap!) => "°",
            (BaselinePlacement.OnBaseline, "'" or "’" or "‘" or "`" or "´") => ",",
            (BaselinePlacement.OnBaseline, "\"" or "“" or "”") => "„",
            _ => null,
        };

        // The copy constructor doesn't carry ExpandCount - a two-part quote must still consume
        // both parts.
        return text == null ? match : new NOcrChar(match!) { Text = text, ExpandCount = match!.ExpandCount };
    }

    // Below this pixel area a glyph is a "small glyph" (dot, comma, dash, apostrophe, ...):
    // pixel evidence barely discriminates solid blobs, so shape gating must come from the
    // aspect ratio instead.
    private const int SmallGlyphAreaLimit = 150;
    private const double SmallGlyphMaxAspectRatio = 2.0;
    private const int SmallGlyphMaxAreaRatio = 5;

    /// <summary>
    /// A period, comma or low quote sitting on the baseline is matched by that position instead of
    /// by the top margin it was trained at. The trained margin is a line-height artefact - a "."
    /// learnt in a 90 px line (top 54) can't fit a dot of the same pixel size in a 57 px line (top
    /// 32) through any pass's top gate, although the baseline already says what it is. Only marks
    /// that <see cref="FitsBaselinePlacement"/> keeps on the baseline anyway; dashes, apostrophes
    /// and quotes still have to be at the right height, or a dash entry could claim a dot.
    /// </summary>
    private static bool MatchesByBaseline(NikseBitmap2 bitmap, NOcrChar oc, BaselinePlacement placement) =>
        placement == BaselinePlacement.OnBaseline &&
        bitmap.Width * bitmap.Height < SmallGlyphAreaLimit &&
        IsBaselineMark(oc.Text);

    private static bool IsBaselineMark(string text) => text is "." or "…" or "," or "„" or "_";

    private static bool PassFilter(NikseBitmap2 bitmap, double heightToWidthPercent, NOcrChar oc, int topMargin, in MatchPass pass, BaselinePlacement placement)
    {
        // A small entry (dot, comma, apostrophe) carries only a few lines of evidence, and since
        // every gate below scales with the glyph, it fits a much bigger glyph once stretched
        // onto it: an apostrophe trained at 3x9 read the stem of a 8x22 "t" with zero errors.
        // Allow about twice the size per axis, as between a DVD and a Blu-ray rendering.
        var area = bitmap.Width * bitmap.Height;
        var ocArea = oc.Width * oc.Height;
        // A three-pixel dot has too little detail to distinguish a period from
        // the head of a comma when scaled up. Keep these dots at native size.
        if (oc.Text == "." && oc.Width <= 3 && oc.Height <= 3 &&
            (bitmap.Width != oc.Width || bitmap.Height != oc.Height))
        {
            return false;
        }

        var smallArea = Math.Min(area, ocArea);
        if (smallArea < SmallGlyphAreaLimit && Math.Max(area, ocArea) > smallArea * SmallGlyphMaxAreaRatio)
        {
            return false;
        }

        if (bitmap.Width * bitmap.Height < SmallGlyphAreaLimit)
        {
            // Small glyphs: absolute h/w% deltas are useless here - a dot (aspect ~100) vs a
            // dash (~40) differ by 60 points while two apostrophes can differ by 100+ points,
            // and the wide passes have no aspect gate at all (which let "." claim "-" through
            // the 8px size-tolerance pass on 0 pixel errors, since a solid blob's lines all hit
            // a solid dash). Compare aspect as a ratio instead, in every pass.
            var big = Math.Max(heightToWidthPercent, oc.HeightToWidthPercent);
            var small = Math.Min(heightToWidthPercent, oc.HeightToWidthPercent);
            if (small <= 0 || big / small > SmallGlyphMaxAspectRatio)
            {
                return false;
            }
        }
        else
        {
            // Sensitive characters may use their own (typically looser) aspect gate - O/o/0
            // vary more in aspect between fonts than their pixel shapes suggest.
            var aspectMaxDelta = oc.IsSensitive && pass.AspectMaxDeltaSensitive != 0
                ? pass.AspectMaxDeltaSensitive
                : pass.AspectMaxDelta;
            // Relative difference, in percent of the narrower aspect: an absolute h/w-% delta
            // treated tall glyphs unfairly - "i" at 4x21 vs 6x43 is 525 vs 717, so a delta of 190
            // shut it out of every pass although the shapes are the same.
            var aspectDelta = Math.Abs(heightToWidthPercent - oc.HeightToWidthPercent) * 100.0 /
                              Math.Min(heightToWidthPercent, oc.HeightToWidthPercent);
            if (aspectMaxDelta != int.MaxValue && aspectDelta >= aspectMaxDelta)
            {
                return false;
            }
        }

        if (pass.SizeMaxDelta != int.MaxValue &&
            (Math.Abs(bitmap.Width - oc.Width) >= pass.SizeMaxDelta ||
             Math.Abs(bitmap.Height - oc.Height) >= pass.SizeMaxDelta))
        {
            return false;
        }

        // Top margin and its tolerance are pixels at the size the character was trained at; scale
        // both to the glyph being matched, or a "." trained at 30 px can never match one at 60 px
        // (expected top 18, actual 36), while an "8" passes for an "e" at a smaller size.
        var scale = bitmap.Height / (double)oc.Height;
        var expectedTop = oc.MarginTop * scale;
        var topTolerance = pass.MarginTopMaxDelta * Math.Max(1.0, scale);
        if (Math.Abs(expectedTop - topMargin) >= topTolerance && !MatchesByBaseline(bitmap, oc, placement))
        {
            return false;
        }

        if (pass.MinLineCount > 0 &&
            oc.LinesForeground.Count + oc.LinesBackground.Count < pass.MinLineCount)
        {
            return false;
        }

        return pass.Sensitivity switch
        {
            SensitivityFilter.OnlySensitive => oc.IsSensitive,
            SensitivityFilter.NotSensitive => !oc.IsSensitive,
            _ => true,
        };
    }

    private enum SensitivityFilter { Either, NotSensitive, OnlySensitive }

    /// <summary>
    /// One row in the match cascade run by <see cref="GetMatchSingle"/>. Earlier rows are stricter
    /// and run first; the function returns the first <see cref="NOcrChar"/> any row accepts.
    /// </summary>
    /// <remarks>
    /// Conditions are "fail if &gt;= delta" (equivalent to the original "&lt; delta" pass condition).
    /// Use <see cref="int.MaxValue"/> to disable a delta check entirely.
    /// </remarks>
    private readonly struct MatchPass
    {
        public int MinAllowance { get; init; }       // run only if maxWrongPixels >= this (0 = always)
        public bool RequireDeepSeek { get; init; }
        public bool RequireLastDitch { get; init; }  // run only when the caller opted in (batch convert)
        public int AspectMaxDelta { get; init; }     // int.MaxValue = no aspect-ratio check
        public int SizeMaxDelta { get; init; }       // int.MaxValue = no width/height check; otherwise applied to both
        public int MarginTopMaxDelta { get; init; }
        public int MinLineCount { get; init; }       // 0 = no line-count check
        public SensitivityFilter Sensitivity { get; init; }
        public Func<int, int> ErrorsAllowed { get; init; }
        public Func<int, int>? ErrorsAllowedSensitive { get; init; } // budget for IsSensitive candidates (null = same as ErrorsAllowed)
        public int AspectMaxDeltaSensitive { get; init; }            // aspect gate for IsSensitive candidates (0 = same as AspectMaxDelta)
    }

    private static readonly Func<int, int> ErrorsZero = _ => 0;
    private static readonly Func<int, int> ErrorsOne = _ => 1;
    private static readonly Func<int, int> ErrorsTen = _ => 10;
    private static readonly Func<int, int> ErrorsCappedAtThree = max => Math.Min(3, max);
    private static readonly Func<int, int> ErrorsCappedAtTwenty = max => Math.Min(20, max);
    private static readonly Func<int, int> ErrorsAsRequested = max => max;
    private static readonly Func<int, int> ErrorsAsRequestedDoubled = max => max * 2;

    private static readonly MatchPass[] MatchPasses =
    {
        // very accurate (size + aspect, 0 errors)
        new MatchPass
        {
            AspectMaxDelta = 15, SizeMaxDelta = 5, MarginTopMaxDelta = 5,
            ErrorsAllowed = ErrorsZero,
        },
        // 4-px size tolerance, 1 error
        new MatchPass
        {
            MinAllowance = 1,
            AspectMaxDelta = int.MaxValue, SizeMaxDelta = 4, MarginTopMaxDelta = 8,
            ErrorsAllowed = ErrorsOne,
        },
        // 8-px size tolerance, 1 error
        new MatchPass
        {
            MinAllowance = 1,
            AspectMaxDelta = int.MaxValue, SizeMaxDelta = 8, MarginTopMaxDelta = 8,
            ErrorsAllowed = ErrorsOne,
        },
        // aspect-only screen, errors capped at 3
        new MatchPass
        {
            MinAllowance = 2,
            AspectMaxDelta = 20, SizeMaxDelta = int.MaxValue, MarginTopMaxDelta = 15,
            ErrorsAllowed = ErrorsCappedAtThree,
        },
        // wide tolerance, requires many lines, errors capped at 20 - sensitive chars (O, o, 0,
        // quotes, dashes, ...) compete in the SAME ranking with a tighter budget (10) and a
        // looser aspect gate (30). They used to run in a separate later pass, which let
        // non-sensitive lookalikes (Q, C, .) claim their glyphs unopposed at up to 20 errors.
        new MatchPass
        {
            MinAllowance = 10,
            AspectMaxDelta = 20, SizeMaxDelta = int.MaxValue, MarginTopMaxDelta = 15,
            MinLineCount = 41,
            ErrorsAllowed = ErrorsCappedAtTwenty,
            ErrorsAllowedSensitive = ErrorsTen,
            AspectMaxDeltaSensitive = 30,
        },
        // deepSeek: very wide aspect, requires lots of lines, errors as requested
        new MatchPass
        {
            RequireDeepSeek = true,
            AspectMaxDelta = 60, SizeMaxDelta = int.MaxValue, MarginTopMaxDelta = 17,
            MinLineCount = 51,
            ErrorsAllowed = ErrorsAsRequested,
        },
        // last-ditch: opt-in from batch contexts where the user can't fix asterisks inline.
        // Drop the MinLineCount gate that blocks sparsely-trained DB characters and double the
        // error budget so we return a best-guess character instead of "*". Wrong guesses can
        // still be cleaned up by the "fix common OCR errors" and replace-list passes; an
        // asterisk blocks them entirely. (#10766)
        new MatchPass
        {
            RequireLastDitch = true,
            AspectMaxDelta = 80, SizeMaxDelta = int.MaxValue, MarginTopMaxDelta = 25,
            MinLineCount = 15,
            ErrorsAllowed = ErrorsAsRequestedDoubled,
        },
    };

    // Letters whose upper and lower case differ only in size ("o"/"O", "s"/"S", ...): scaled to
    // the glyph they fit equally well, so pixels alone can't pick the case. Cyrillic has many
    // more of them than Latin ("о"/"О", "т"/"Т", "и"/"И", ...).
    private const string CaseTwinLetters = "cCoOsSuUvVwWxXzZøØ" + NOcrCaseFixer.CyrillicCaseTwins;
    private const double CaseTwinRateMargin = 0.01;

    /// <summary>
    /// "i", "j" and their accented forms are a stem with a separate dot or accent above it, so the
    /// glyph has an empty row between them. A slanted italic "l" is one solid stroke and fitted
    /// an italic "ì"/"Ì" entry, whose grave continues the slant of the stem ("shouìders").
    /// </summary>
    private static bool IsDottedOrAccentedI(string text) =>
        text.Length == 1 && "iìíîïjĵÌÍÎÏĴ".Contains(text[0]);

    /// <summary>
    /// The glyph has a row between a top part and the rest that is empty, or a neck: at most 40%
    /// of the ink of both the widest row above it and the row below it. In rounded bold fonts the
    /// corners of the stem reach into the gap under the dot of "i", so the gap row isn't quite
    /// empty. A solid stroke ("l") keeps its width, and a "t" is wider at the crossbar than below.
    /// </summary>
    /// <summary>The ring marks that sit above the baseline: degree sign and masculine ordinal.</summary>
    internal static bool IsRaisedRing(string text) => text is "°" or "º";

    /// <summary>
    /// Whether some background pixel is walled in by ink - the inside of a ring ("°", "o"), which
    /// a solid blob (apostrophe, dot) doesn't have.
    /// </summary>
    private static bool HasEnclosedHole(NikseBitmap2 bitmap)
    {
        var width = bitmap.Width;
        var height = bitmap.Height;
        if (width < 3 || height < 3)
        {
            return false;
        }

        var reached = new bool[width * height];
        var stack = new Stack<int>();
        var background = 0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (bitmap.GetAlpha(x, y) > 150)
                {
                    continue;
                }

                background++;
                if (x == 0 || y == 0 || x == width - 1 || y == height - 1)
                {
                    reached[y * width + x] = true;
                    stack.Push(y * width + x);
                }
            }
        }

        var reachedCount = stack.Count;
        while (stack.Count > 0)
        {
            var index = stack.Pop();
            var x = index % width;
            var y = index / width;
            foreach (var (nx, ny) in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
            {
                if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                {
                    continue;
                }

                var next = ny * width + nx;
                if (!reached[next] && bitmap.GetAlpha(nx, ny) <= 150)
                {
                    reached[next] = true;
                    reachedCount++;
                    stack.Push(next);
                }
            }
        }

        return reachedCount < background;
    }

    private static bool HasGapOrNeck(NikseBitmap2 bitmap)
    {
        var counts = new int[bitmap.Height];
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetAlpha(x, y) > 150)
                {
                    counts[y]++;
                }
            }
        }

        var maxAbove = counts.Length > 0 ? counts[0] : 0;
        for (var y = 1; y < counts.Length - 1; y++)
        {
            if (counts[y] == 0 ||
                counts[y] * 10 <= Math.Min(maxAbove, counts[y + 1]) * 4)
            {
                return true;
            }

            maxAbove = Math.Max(maxAbove, counts[y]);
        }

        return false;
    }

    // Scale is a poor guide to case. A taller template can turn ó into Ó,
    // which then makes the final bar of Hungarian "Jól" look like a capital I.
    private static bool CanCompareScale(NOcrChar? best, NOcrChar? challenger) =>
        best?.Text is [var a] && challenger?.Text is [var b] &&
        a is not ('I' or 'l') && b is not ('I' or 'l') &&
        (char.IsLower(a) && char.IsLower(b) || char.IsUpper(a) && char.IsUpper(b));

    private static double ScalingPenalty(double scale, int height)
    {
        // Large upscalings hide detail in sparse templates. Allow ordinary
        // variation, then charge at most half a percentage point at 2x.
        // Small DVD glyphs routinely need downscaled templates.
        return height < 24 ? 0 : Math.Clamp(scale - 1.5, 0, 0.5) * 0.01;
    }

    private NOcrChar? PreferUnaccented(NikseBitmap2 bitmap, NOcrChar? best, double bestRate, bool hasRowGap)
    {
        // On a large umlaut there should be a gap or neck below the dots.
        // Keep joined accents unless the plain letter is also a close fit.
        if (!hasRowGap && bitmap.Height >= 24 && best?.Text is "ä" or "Ä" or "ö" or "Ö" or "ü" or "Ü")
        {
            var plain = best.Text.Normalize(NormalizationForm.FormD)[0].ToString();
            return FindBestByText(bitmap, plain, bestRate + 0.005).Match ?? best;
        }

        if (best?.Text is "ø" or "Ø")
        {
            // A diagonal stroke crosses the middle even in slanted fonts.
            // Only challenge a hollow ring when a plain O also fits.
            if (bitmap.Width < 10 || bitmap.Height < 12)
            {
                return best;
            }

            for (var y = bitmap.Height * 2 / 5; y < bitmap.Height * 3 / 5; y++)
            {
                for (var x = bitmap.Width * 2 / 5; x < bitmap.Width * 3 / 5; x++)
                {
                    if (bitmap.GetAlpha(x, y) > 150)
                    {
                        return best;
                    }
                }
            }

            return FindBestByText(bitmap, best.Text == "ø" ? "o" : "O", bestRate + 0.03).Match ?? best;
        }

        if (best?.Text is not ("ì" or "Ì"))
        {
            return best;
        }

        // A grave slopes down to the right. A round dot can match the
        // stem just as well, especially on italic text.
        var margin = GraveMargin(bitmap);
        return margin == 0 ? best : FindBestByText(bitmap, best.Text == "ì" ? "i" : "I", bestRate + margin).Match ?? best;
    }

    private double GraveMargin(NikseBitmap2 bitmap)
    {
        var first = -1;
        var last = -1;
        for (var y = 0; y < bitmap.Height / 3; y++)
        {
            var left = 0;
            while (left < bitmap.Width && bitmap.GetAlpha(left, y) <= 150)
            {
                left++;
            }

            if (left == bitmap.Width)
            {
                if (y >= 4 && first >= 0)
                {
                    // Twice the shift of the mark's centre from top to bottom.
                    if (last - first >= y)
                    {
                        return 0;
                    }

                    if (last <= first)
                    {
                        return 0.04;
                    }
                }

                break;
            }

            var right = bitmap.Width - 1;
            while (bitmap.GetAlpha(right, y) <= 150)
            {
                right--;
            }

            last = left + right;
            if (first < 0)
            {
                first = last;
            }
        }

        return _preferGraveI ? 0.005 : 0.02;
    }

    private static bool IsCaseTwinLetter(string text) => text.Length == 1 && CaseTwinLetters.Contains(text[0]);

    /// <summary>
    /// When the winner is a case-twin letter and its other case scored within
    /// <see cref="CaseTwinRateMargin"/>, pick the case whose trained top margin, scaled to the
    /// glyph, is closer to where the glyph sits in its line. The case fixer does this from the
    /// heights seen so far, but has nothing to go on for the first lines of a file.
    /// </summary>
    private static NOcrChar? ResolveCaseTwin(NOcrChar? best, double bestRate, NOcrChar? upper, double upperRate, NOcrChar? lower, double lowerRate, int height, int topMargin)
    {
        if (best == null || !IsCaseTwinLetter(best.Text) || upper == null || lower == null ||
            !string.Equals(upper.Text, lower.Text, StringComparison.OrdinalIgnoreCase) ||
            Math.Max(upperRate, lowerRate) > bestRate + CaseTwinRateMargin)
        {
            return best;
        }

        double TopDistance(NOcrChar oc) => Math.Abs(oc.MarginTop * height / (double)oc.Height - topMargin);
        return TopDistance(upper) <= TopDistance(lower) ? upper : lower;
    }

    /// <summary>
    /// The entry with text <paramref name="text"/> and a similar aspect that fits
    /// <paramref name="bitmap"/> best, if its share of wrong points is below <paramref name="maxRate"/>.
    /// </summary>
    private (NOcrChar? Match, double Rate) FindBestByText(NikseBitmap2 bitmap, string text, double maxRate)
    {
        NOcrChar? best = null;
        var bestRate = maxRate;
        var heightToWidthPercent = bitmap.Height * 100.0 / bitmap.Width;
        foreach (var oc in OcrCharacters)
        {
            if (oc.ExactOnly || oc.Text != text ||
                Math.Abs(heightToWidthPercent - oc.HeightToWidthPercent) * 100.0 / Math.Min(heightToWidthPercent, oc.HeightToWidthPercent) >= 30)
            {
                continue;
            }

            var maxPoints = CountPointsUpperBound(oc, bitmap.Width, bitmap.Height);
            if (TryCountErrors(bitmap, oc, (int)Math.Ceiling(bestRate * maxPoints), out var errors, out var points) &&
                points > 0 && errors / (double)points <= bestRate)
            {
                best = oc;
                bestRate = errors / (double)points;
            }
        }

        return (best, bestRate);
    }

    /// <summary>
    /// Number of points <see cref="TryCountErrors"/> walks for <paramref name="oc"/> at the given
    /// size if none of them falls outside the bitmap.
    /// </summary>
    private static int CountPointsUpperBound(NOcrChar oc, int width, int height)
    {
        var points = 0;
        foreach (var op in oc.LinesForeground)
        {
            var start = op.GetScaledStart(oc, width, height);
            var end = op.GetScaledEnd(oc, width, height);
            points += Math.Max(Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y)) + 1;
        }

        foreach (var op in oc.LinesBackground)
        {
            var start = op.GetScaledStart(oc, width, height);
            var end = op.GetScaledEnd(oc, width, height);
            points += Math.Max(Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y)) + 1;
        }

        return points;
    }

    /// <summary>
    /// Like <see cref="IsMatch"/> but reports how many pixels disagreed, so callers can rank
    /// candidates that all fit the budget, and how many points were checked. Returns false (and
    /// unspecified counts) as soon as the budget is exceeded.
    /// </summary>
    private static bool TryCountErrors(NikseBitmap2 bitmap, NOcrChar oc, int errorsAllowed, out int errors, out int points)
    {
        errors = 0;
        points = 0;
        if (errorsAllowed < 0)
        {
            return false;
        }

        // Same zero-line guard as IsMatch: an entry with no lines would "match" anything.
        if (oc.LinesForeground.Count + oc.LinesBackground.Count < MinLinesForSingleMatch)
        {
            return false;
        }

        var width = bitmap.Width;
        var height = bitmap.Height;
        var pixelData = bitmap.GetPixelData();
        var widthX4 = width * 4;

        foreach (var op in oc.LinesForeground)
        {
            foreach (var point in op.ScaledWalkPoints(oc, width, height))
            {
                if ((uint)point.X < (uint)width && (uint)point.Y < (uint)height)
                {
                    points++;
                    var a = pixelData[point.X * 4 + point.Y * widthX4 + 3];
                    if (a <= 150)
                    {
                        if (++errors > errorsAllowed)
                        {
                            return false;
                        }
                    }
                }
            }
        }

        foreach (var op in oc.LinesBackground)
        {
            foreach (var point in op.ScaledWalkPoints(oc, width, height))
            {
                if ((uint)point.X < (uint)width && (uint)point.Y < (uint)height)
                {
                    points++;
                    var a = pixelData[point.X * 4 + point.Y * widthX4 + 3];
                    if (a > 150)
                    {
                        if (++errors > errorsAllowed)
                        {
                            return false;
                        }
                    }
                }
            }
        }

        return true;
    }

    public static bool IsMatch(NikseBitmap2 bitmap, NOcrChar oc, int errorsAllowed)
    {
        // A zero-line entry would skip both foreach loops below and return true, matching any
        // bitmap with the right dimensions. Reject that here.
        if (oc.LinesForeground.Count + oc.LinesBackground.Count < MinLinesForSingleMatch)
        {
            return false;
        }

        var errors = 0;
        var width = bitmap.Width;
        var height = bitmap.Height;
        var pixelData = bitmap.GetPixelData();
        var widthX4 = width * 4;

        foreach (var op in oc.LinesForeground)
        {
            foreach (var point in op.ScaledWalkPoints(oc, width, height))
            {
                if ((uint)point.X < (uint)width && (uint)point.Y < (uint)height)
                {
                    var a = pixelData[point.X * 4 + point.Y * widthX4 + 3];
                    if (a <= 150)
                    {
                        if (++errors > errorsAllowed)
                        {
                            return false;
                        }
                    }
                }
            }
        }

        foreach (var op in oc.LinesBackground)
        {
            foreach (var point in op.ScaledWalkPoints(oc, width, height))
            {
                if ((uint)point.X < (uint)width && (uint)point.Y < (uint)height)
                {
                    var a = pixelData[point.X * 4 + point.Y * widthX4 + 3];
                    if (a > 150)
                    {
                        if (++errors > errorsAllowed)
                        {
                            return false;
                        }
                    }
                }
            }
        }

        return true;
    }

    public static List<string> GetDatabases(string ocrFolder)
    {
        if (string.IsNullOrEmpty(ocrFolder) || !Directory.Exists(ocrFolder))
        {
            return [];
        }

        return Directory
            .GetFiles(ocrFolder.TrimEnd(Path.DirectorySeparatorChar), "*.nocr")
            .Select(Path.GetFileNameWithoutExtension)
            .OrderBy(p => p)
            .ToList()!;
    }
}
