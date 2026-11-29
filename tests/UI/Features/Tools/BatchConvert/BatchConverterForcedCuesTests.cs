using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Ocr.OcrSubtitle;
using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.BatchConvert;
using SkiaSharp;
using System.Text;

namespace UITests.Features.Tools.BatchConvert;

/// <summary>
/// "Forced cues" (#17294): a Blu-ray sup that mixes regular cues with cues flagged forced
/// gives the full subtitle and/or a forced-only copy from one OCR run.
/// </summary>
public class BatchConverterForcedCuesTests
{
    private static OcrSubtitleBluRay MakeImageSubtitle(params bool[] forced)
    {
        var sup = new List<byte>();
        for (var i = 0; i < forced.Length; i++)
        {
            using var bitmap = new SKBitmap(64, 32);
            using (var canvas = new SKCanvas(bitmap))
            using (var paint = new SKPaint { Color = SKColors.White })
            {
                canvas.Clear(SKColors.Transparent);
                canvas.DrawRect(new SKRect(4, 4, 60, 28), paint);
            }

            var pic = new BluRaySupPicture
            {
                StartTime = 1000 + i * 4000,
                EndTime = 3000 + i * 4000,
                Width = 1920,
                Height = 1080,
                CompositionNumber = i * 2,
                IsForced = forced[i],
            };
            sup.AddRange(BluRaySupPicture.CreateSupFrame(pic, bitmap, SKColors.White, 25, 10, 10, BluRayContentAlignment.BottomCenter));
        }

        var path = Path.Combine(Path.GetTempPath(), "se-forced-cues-" + Guid.NewGuid().ToString("N") + ".sup");
        try
        {
            File.WriteAllBytes(path, sup.ToArray());
            return new OcrSubtitleBluRay(BluRaySupParser.ParseBluRaySup(path, new StringBuilder()));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // What the OCR runners leave behind: one paragraph per image, no forced flag.
    private static Subtitle OcrResult(OcrSubtitleBluRay images)
    {
        var subtitle = new Subtitle();
        for (var i = 0; i < images.Count; i++)
        {
            subtitle.Paragraphs.Add(new Paragraph("Line " + (i + 1), images.GetStartTime(i).TotalMilliseconds, images.GetEndTime(i).TotalMilliseconds));
        }

        return subtitle;
    }

    private static BatchConverter MakeConverter(string forcedCues, string targetFormat = "SubRip")
    {
        var converter = new BatchConverter(null!, null!, null!);
        converter.Initialize(new BatchConvertConfig
        {
            TargetFormatName = targetFormat,
            ForcedCues = forcedCues,
        });
        return converter;
    }

    private static BatchConvertItem MakeItem(Subtitle subtitle) =>
        new("Movie.en.sup", 1, BatchConverter.FormatBluRaySup, subtitle);

    [Fact]
    public void Both_ReturnsFullThenForcedOnlyCopy()
    {
        var images = MakeImageSubtitle(false, true, false, true, false);
        Assert.Equal(new[] { false, true, false, true, false }, Enumerable.Range(0, images.Count).Select(images.GetIsForced));
        var item = MakeItem(OcrResult(images));

        var variants = MakeConverter(SeBatchConvert.ForcedCuesBoth).GetForcedCuesVariants(item, images, out var forcedCount, out var cueCount);

        Assert.NotNull(variants);
        Assert.Equal(2, variants.Count);
        Assert.False(variants[0].IsForced);
        Assert.Equal(5, variants[0].Subtitle.Paragraphs.Count);
        Assert.True(variants[1].IsForced);
        Assert.Equal(new[] { "Line 2", "Line 4" }, variants[1].Subtitle.Paragraphs.Select(p => p.Text));
        Assert.Equal(new[] { 1, 2 }, variants[1].Subtitle.Paragraphs.Select(p => p.Number));
        Assert.Equal(2, forcedCount);
        Assert.Equal(5, cueCount);
    }

    [Fact]
    public void Only_ReturnsForcedCopyOnly()
    {
        var images = MakeImageSubtitle(true, false, true);
        var item = MakeItem(OcrResult(images));

        var variants = MakeConverter(SeBatchConvert.ForcedCuesOnly).GetForcedCuesVariants(item, images, out _, out _);

        var single = Assert.Single(variants!);
        Assert.True(single.IsForced);
        Assert.Equal(new[] { "Line 1", "Line 3" }, single.Subtitle.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void Only_NoForcedCues_ReturnsEmptyList()
    {
        var images = MakeImageSubtitle(false, false);
        var item = MakeItem(OcrResult(images));

        var variants = MakeConverter(SeBatchConvert.ForcedCuesOnly).GetForcedCuesVariants(item, images, out var forcedCount, out _);

        Assert.NotNull(variants);
        Assert.Empty(variants);
        Assert.Equal(0, forcedCount);
    }

    [Fact]
    public void Both_NoForcedCues_ReturnsFullOnly()
    {
        var images = MakeImageSubtitle(false, false);
        var item = MakeItem(OcrResult(images));

        var variants = MakeConverter(SeBatchConvert.ForcedCuesBoth).GetForcedCuesVariants(item, images, out _, out _);

        var single = Assert.Single(variants!);
        Assert.False(single.IsForced);
    }

    [Fact]
    public void All_OrImageTarget_DoesNotApply()
    {
        var images = MakeImageSubtitle(false, true);

        Assert.Null(MakeConverter(SeBatchConvert.ForcedCuesAll).GetForcedCuesVariants(MakeItem(OcrResult(images)), images, out _, out _));
        Assert.Null(MakeConverter(SeBatchConvert.ForcedCuesBoth, BatchConverter.FormatBluRaySup).GetForcedCuesVariants(MakeItem(OcrResult(images)), images, out _, out _));
    }

    [Fact]
    public void TagForcedCues_RunnerDroppedABlankImage_MatchesByStartTime()
    {
        var images = MakeImageSubtitle(false, true, true);
        var subtitle = OcrResult(images);
        subtitle.Paragraphs.RemoveAt(1); // blank OCR result dropped

        BatchConverter.TagForcedCues(subtitle, images);

        Assert.Equal(new[] { false, true }, subtitle.Paragraphs.Select(p => p.Forced));
        Assert.Equal("Line 3", subtitle.Paragraphs[1].Text);
    }
}
