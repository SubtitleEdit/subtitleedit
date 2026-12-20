using Nikse.SubtitleEdit.UiLogic.Ocr;
using SkiaSharp;

namespace SeConv.Core;

/// <summary>
/// In-process OCR via Subtitle Edit's nOCR matcher. Requires a <c>.nocr</c> database file
/// (typically shipped with SE under <c>%AppData%\Subtitle Edit\OCR\</c>; pass the path
/// via <c>--ocr-db</c>).
/// </summary>
internal sealed class NOcrOcrEngine : IOcrEngine
{
    private readonly IReadOnlySet<string> _abbreviations;
    private readonly OcrLineHeightTracker _lineHeightTracker = new();
    public string Name => "nocr";
    private readonly NOcrDb _db;
    private readonly NOcrCaseFixer _caseFixer = new();
    private const int MaxWrongPixels = 25;
    private readonly NOcrSpaceDetector _spaceDetector = new();

    public NOcrOcrEngine(string nOcrDbPath, IReadOnlySet<string> abbreviations, string? language = null)
    {
        _abbreviations = abbreviations;
        if (!File.Exists(nOcrDbPath))
        {
            throw new FileNotFoundException(
                $"nOCR database not found: {nOcrDbPath}. Use --ocr-db to point to a .nocr file " +
                "(typically %AppData%\\Subtitle Edit\\OCR\\Latin.nocr or similar).", nOcrDbPath);
        }
        _db = new NOcrDb(nOcrDbPath);
        _db.SetLanguageHint(language);
        if (_db.TotalCharacterCount == 0)
        {
            throw new InvalidOperationException($"nOCR database is empty: {nOcrDbPath}");
        }
    }

    public string Recognize(SKBitmap bitmap)
    {
        if (bitmap is null || bitmap.Width == 0 || bitmap.Height == 0)
        {
            return string.Empty;
        }

        var parent = new NikseBitmap2(bitmap);
        parent.MakeTwoColor(OcrTwoColorThreshold.Get(parent));
        parent.CropTop(0, new SKColor(0, 0, 0, 0));
        var letters = NikseBitmapImageSplitter2.SplitBitmapToLettersNew(
            parent, NOcrSpaceDetector.SplitPixelsAreSpace, rightToLeft: false, topToBottom: true,
            _lineHeightTracker.GetMinLineHeight(), autoHeight: true, _lineHeightTracker.GetAverageLineHeight());
        _lineHeightTracker.Update(letters);
        letters = _spaceDetector.RemoveFalseSpaces(letters, out var pixelsAreSpace);

        var matches = new List<NOcrChar>();
        var i = 0;
        while (i < letters.Count)
        {
            var item = letters[i];
            if (item.NikseBitmap == null)
            {
                if (item.SpecialCharacter != null)
                {
                    matches.Add(new NOcrChar { Text = item.SpecialCharacter, ImageSplitterItem = item });
                }
            }
            else
            {
                var match = _db.GetMatch(parent, letters, item, item.Top, true, MaxWrongPixels, lastDitch: true);
                if (match is { ExpandCount: > 0 })
                {
                    i += match.ExpandCount - 1;
                }
                if (match == null)
                {
                    matches.Add(new NOcrChar { Text = "*", ImageSplitterItem = item });
                }
                else
                {
                    matches.Add(new NOcrChar
                    {
                        Text = _caseFixer.FixUppercaseLowercaseIssues(item, match),
                        Italic = match.Italic,
                        ExpandCount = match.ExpandCount,
                        ImageSplitterItem = item,
                    });
                }
            }
            i++;
        }

        matches = NOcrSpaceDetector.FixSpacingAfterRecognition(matches, pixelsAreSpace, letters);
        NOcrCaseFixer.FixUppercaseWords(matches);
        return ItalicTextMerger.MergeWithItalicTags(matches, _abbreviations).Trim();
    }

    public void Dispose() { /* no-op */ }
}
