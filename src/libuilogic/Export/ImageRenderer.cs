using System.Globalization;
using SkiaSharp;
using SkiaSharp.HarfBuzz;
using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.Common;

namespace Nikse.SubtitleEdit.UiLogic.Export;

/// <summary>
/// Headless image renderer for image-based subtitle output formats. Extracted from
/// SE's ExportImageBasedViewModel so it's callable from seconv (no Avalonia / no MVVM).
/// All UI consumers should call this and then convert the SKBitmap if needed.
/// </summary>
public static class ImageRenderer
{
    public static SKBitmap GenerateBitmap(ImageParameter ip)
    {
        var bitmap = RenderBitmap(ip, GetTextEffects(ip));
        if (ip.TagRotation % 360 != 0)
        {
            bitmap = Replace(bitmap, Rotate(bitmap, ip.TagRotation));
        }

        // Non-square SD pixels (PAL/NTSC 4:3 and 16:9): squeeze so the player's stretch
        // gives the glyphs their normal shape again.
        bitmap = Replace(bitmap, ExportPixelAspect.Apply(bitmap, ip.PixelAspectRatio));

        if (ip.AlphaPercent >= 100)
        {
            return bitmap;
        }

        // "{\alpha&H80&}" - one blend over the finished subtitle, so text, outline, shadow and
        // box all end up at the asked for alpha instead of showing through each other.
        var alpha = (byte)(Math.Clamp(ip.AlphaPercent, 0, 100) * 255 / 100);
        var faded = new SKBitmap(bitmap.Width, bitmap.Height, bitmap.ColorType, bitmap.AlphaType);
        using (var canvas = new SKCanvas(faded))
        using (var paint = new SKPaint { Color = SKColors.White.WithAlpha(alpha) })
        {
            canvas.Clear(SKColors.Transparent);
            canvas.DrawBitmap(bitmap, 0, 0, paint);
        }

        return Replace(bitmap, faded);
    }

    /// <summary>
    /// "{\frz..}": the finished subtitle - box and padding included, like libass turns the box -
    /// turned counter-clockwise by <paramref name="degrees"/> around its centre, on a bitmap
    /// just big enough for the turned rectangle, so the centre stays where it was. libass turns
    /// around the "\org" point (by default the alignment point), so a big angle can sit a
    /// little differently than in a player; the image itself is the same.
    /// </summary>
    private static SKBitmap Rotate(SKBitmap bitmap, float degrees)
    {
        var radians = degrees * Math.PI / 180.0;
        var cos = Math.Abs(Math.Cos(radians));
        var sin = Math.Abs(Math.Sin(radians));

        // Rounded, not ceilinged: 90 degrees comes out as 6e-17 rather than 0 and would add a
        // pixel for nothing.
        var width = Math.Max(1, (int)Math.Round(bitmap.Width * cos + bitmap.Height * sin));
        var height = Math.Max(1, (int)Math.Round(bitmap.Width * sin + bitmap.Height * cos));

        var rotated = new SKBitmap(width, height);
        using var canvas = new SKCanvas(rotated);
        using var image = SKImage.FromBitmap(bitmap);
        using var paint = new SKPaint { IsAntialias = true };
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(width / 2f, height / 2f);

        // Screen y points down, so Skia's positive angle is clockwise - ASSA's is not.
        canvas.RotateDegrees(-degrees);
        canvas.DrawImage(image, -bitmap.Width / 2f, -bitmap.Height / 2f, new SKSamplingOptions(SKFilterMode.Linear), paint);
        return rotated;
    }

    /// <summary>
    /// The effects the subtitle renders with: <see cref="ImageParameter.TextEffects"/>, with the
    /// line's "{\fsp..}"/"{\blur..}" tags on top. Letter spacing and blur only exist in the
    /// effects pipeline, so a classic render with one of those tags gets effects that draw the
    /// classic look - one outline ring, one hard shadow, the segment colours.
    /// </summary>
    private static TextEffects? GetTextEffects(ImageParameter ip)
    {
        if (ip.TagLetterSpacing == null && ip.TagBlur == null)
        {
            return ip.TextEffects;
        }

        var effects = ip.TextEffects;
        if (effects == null)
        {
            effects = new TextEffects();
            if (ip.OutlineWidth > 0)
            {
                effects.Strokes.Add(new TextEffectStroke
                {
                    Width = (float)ip.OutlineWidth,
                    Fill = TextEffectFill.Solid(ip.OutlineColor),
                });
            }

            if (ip.ShadowWidth > 0)
            {
                // ASSA blurs the shadow along with the edges.
                effects.Shadows.Add(new TextEffectShadow
                {
                    Dx = (float)ip.ShadowWidth,
                    Dy = (float)ip.ShadowWidth,
                    Blur = ip.TagBlur ?? 0,
                    Color = ip.ShadowColor,
                });
            }
        }

        if (ip.TagLetterSpacing is { } letterSpacing)
        {
            effects.LetterSpacing = letterSpacing;
        }

        if (ip.TagBlur is { } blur)
        {
            effects.EdgeBlur = blur;
        }

        return effects;
    }

    private static SKBitmap RenderBitmap(ImageParameter ip, TextEffects? effects)
    {
        var fontName = ip.FontName;
        var fontSize = ip.FontSize;
        var fontColor = ip.FontColor;

        var outlineColor = ip.OutlineColor;
        var outlineWidth = ip.OutlineWidth;

        var shadowColor = ip.ShadowColor;
        var shadowWidth = ip.ShadowWidth;

        // Parse text and create text segments with styling
        var text = ReverseNumberAndLatinOnly(ip.Text, ip.IsRightToLeft);

        var baseStyle = new TextStyle(ip.IsItalic, false, fontColor, IsUnderline: ip.IsUnderline, IsStrikeout: ip.IsStrikeout);
        var segments = ParseTextWithStyling(text, baseStyle);

        // Create fonts. The font name is a face name from FontFaces (e.g. "Segoe UI
        // Semibold", "Arial Black"), so resolution goes through the face map - bold and
        // italic are applied relative to the face's own weight/slant (issue #12537).
        // A segment inside a "<font face=.. size=..>" tag gets its own font, so the fonts are
        // made on demand and cached for this render (discussion #14476).
        using var fonts = new FontSet(fontName, fontSize, ip.IsBold, ip.TagFontSizeScale, ip.TagScaleX, ip.TagScaleY);
        var regularFont = fonts.Default;

        // Split segments into lines
        var lines = SplitIntoSegments(segments);

        // Empty/whitespace-only subtitles draw nothing, so TrimTransparentPixels would
        // fall back to the full oversized temp canvas below - larger than the video
        // plane, which makes e.g. BDSup2Sub reject the exported file. Return a tiny
        // transparent bitmap instead.
        if (lines.All(line => line.All(segment => string.IsNullOrWhiteSpace(segment.Text))))
        {
            var emptyBitmap = new SKBitmap(2, 2);
            emptyBitmap.Erase(SKColors.Transparent);
            return emptyBitmap;
        }

        var fontMetrics = regularFont.Metrics;

        // Calculate line spacing
        var baseLineHeight = Math.Abs(fontMetrics.Ascent) + Math.Abs(fontMetrics.Descent);
        var lineSpacing = (float)(baseLineHeight * ip.LineSpacingPercent / 100.0);

        // Each line's box comes from the tallest tagged font on it, so a "<font size=..>"
        // segment makes only its own line taller; untagged lines keep the dialog font's box.
        var lineMetrics = MeasureLines(lines, fonts);
        var baselines = GetBaselineOffsets(lineMetrics, lineSpacing);

        // Render text to temporary bitmap to measure actual bounds.
        // textStartY must be at least as large as the ascent + effects so the top of
        // the first line is never above y=0 in the temp bitmap.
        var margin = 10;
        // Advanced effects (blurred shadows, glow, extrude) draw further out than the classic
        // outline+shadow, so pad the scratch canvas with their own safety margin too.
        var effectMargin = effects?.GetSafetyMargin() ?? 0f;
        if (effects is { ArcBendPercent: not 0 } arcEffects)
        {
            // Arc rise is width-dependent (~ w * bend / 400); the line width is not known yet,
            // so pad conservatively from the target frame width.
            var arcWidth = Math.Max(ip.ScreenWidth, 1000);
            effectMargin += Math.Abs(arcEffects.ArcBendPercent) / 400f * arcWidth;
        }
        var textStartX = (int)(Math.Abs(shadowWidth) + Math.Abs(outlineWidth) + margin + effectMargin);
        var textStartY = (int)(lineMetrics[0].Ascent + Math.Abs(shadowWidth) + Math.Abs(outlineWidth) + margin + effectMargin);

        // Oversized scratch canvas (with fixed margin for effects). At 4000x2000 it is 32 MB that
        // has to be cleared and scanned for the drawn bounds on every line - most of the time an
        // export spends per subtitle. The classic path first tries a canvas sized from the text
        // with a wide safety margin: it has the same origin, so whatever lands inside it is the
        // same pixels. Should the drawing reach its right or bottom edge (or draw nothing), the
        // line is drawn again on the full-size canvas, so the result never depends on the guess.
        var fullWidth = Math.Max(4000, ip.ScreenWidth);
        var fullHeight = Math.Max(2000, ip.ScreenHeight);
        var tempWidth = fullWidth;
        var tempHeight = fullHeight;
        if (effects == null)
        {
            var estimatedWidth = 0f;
            foreach (var line in lines)
            {
                var lineWidth = 0f;
                foreach (var segment in line)
                {
                    var font = fonts.Get(segment);
                    lineWidth += font.MeasureText(segment.Text) + font.Size;
                }

                estimatedWidth = Math.Max(estimatedWidth, lineWidth);
            }

            var estimatedHeight = textStartY + baselines[^1] + lineMetrics[^1].Descent;
            tempWidth = (int)Math.Min(fullWidth, 2 * textStartX + estimatedWidth * 1.5f + 256);
            tempHeight = (int)Math.Min(fullHeight, 2 * textStartY + estimatedHeight + 256);
        }

        var tempBitmap = RenderScratch(tempWidth, tempHeight, out var drawnBounds);
        if (tempWidth < fullWidth || tempHeight < fullHeight)
        {
            if (drawnBounds.IsEmpty ||
                tempWidth < fullWidth && drawnBounds.Right >= tempWidth - 1 ||
                tempHeight < fullHeight && drawnBounds.Bottom >= tempHeight - 1)
            {
                tempBitmap.Dispose();
                tempBitmap = RenderScratch(fullWidth, fullHeight, out drawnBounds);
            }
        }

        using var scratchBitmap = tempBitmap;

        SKBitmap RenderScratch(int width, int height, out SkiaExt.NonTransparentBounds bounds)
        {
            var bitmap = new SKBitmap(width, height);
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                RenderTextToCanvas(canvas, lines, ip, effects, fonts, textStartX, textStartY, baselines,
                    outlineColor, shadowColor, outlineWidth, shadowWidth);
            }

            bounds = bitmap.GetNonTransparentBounds();
            return bitmap;
        }

        //System.IO.File.WriteAllBytes(@"C:\temp\debug_raw.png", tempBitmap.ToPngArray());

        // The tight glyph-bound trim would make the bitmap height depend on the glyphs
        // present (ascenders/descenders), so bottom-anchored exports (PGS, VobSub,
        // BDN-XML) would place subtitles with and without descenders at different
        // vertical positions (issue #13202). Anchor the bitmap to the font's line box
        // instead: top = first baseline - ascent, bottom = last baseline + descent,
        // plus room for outline and shadow. The height then depends only on the line
        // count, and the baselines land at fixed screen positions for every alignment.
        //
        // Measuring the drawn bounds and cropping to the union of them and the line box
        // is one copy of the scratch canvas; trimming tight and re-padding afterwards
        // was two.
        if (drawnBounds.IsEmpty)
        {
            // Text that draws nothing despite not being whitespace (an unsupported codepoint,
            // say). TrimTransparentPixels fell back to a copy of the whole scratch canvas here,
            // so keep that shape rather than changing what those exports contain.
            drawnBounds = new SkiaExt.NonTransparentBounds
            {
                Left = 0,
                Top = 0,
                Right = tempBitmap.Width - 1,
                Bottom = tempBitmap.Height - 1,
            };
        }

        var firstBaseline = textStartY;
        var lastBaseline = textStartY + baselines[^1];
        // Floor/ceiling, not (int) truncation - truncation rounds toward zero, which
        // would wobble the padding by 0-1 px depending on the fractional font metrics.
        var lineBoxTop = (int)Math.Floor(firstBaseline - lineMetrics[0].Ascent - Math.Abs(outlineWidth));
        var lineBoxBottom = (int)Math.Ceiling(lastBaseline + lineMetrics[^1].Descent + Math.Abs(outlineWidth) + Math.Abs(shadowWidth));

        // The line box can only fall outside the scratch canvas for text taller than the
        // canvas, which is already clipped; keep the transparent rows for it anyway so the
        // exported height stays a function of the line count alone.
        var bitmapTop = Math.Min(drawnBounds.Top, lineBoxTop);

        // Row of the first line's ascent top inside the finished bitmap. The crop deliberately
        // keeps outlineWidth rows above it (and outline + shadow below the last descender), so a
        // box drawn from row 0 sits that much too high: the bottom padding came out as
        // padBottom - 2 * outlineWidth, i.e. negative at the shipped defaults, and the outline
        // under g/p/y was drawn outside the box.
        var firstLineTopInBitmap = firstBaseline - lineMetrics[0].Ascent - bitmapTop;

        // Same for the left edge: the crop starts at the outline's left edge, not at textStartX,
        // so per-line boxes laid out from column 0 sat outlineWidth too far left.
        var textLeftInBitmap = textStartX - drawnBounds.Left;

        var cropTop = Math.Max(0, bitmapTop);
        var cropBottom = Math.Min(tempBitmap.Height - 1, Math.Max(drawnBounds.Bottom, lineBoxBottom));
        var overflowTop = cropTop - bitmapTop;
        var overflowBottom = Math.Max(drawnBounds.Bottom, lineBoxBottom) - cropBottom;

        var textBitmap = tempBitmap.CropTo(drawnBounds.Left, cropTop, drawnBounds.Right, cropBottom);
        if (overflowTop > 0 || overflowBottom > 0)
        {
            textBitmap = Replace(textBitmap, textBitmap.AddTransparentMargins(0, overflowTop, 0, overflowBottom));
        }

        if (ip.BoxType != ExportBoxType.None)
        {
            textBitmap = Replace(textBitmap, DrawBoxBehindText(textBitmap, lines, ip, fonts, lineMetrics, lineSpacing, firstLineTopInBitmap, textLeftInBitmap));
        }

        if (ip.PaddingTopBottom == 0 && ip.PaddingLeftRight == 0)
        {
            return textBitmap;
        }

        var bitmapWithMargins = Replace(textBitmap,
            textBitmap.AddTransparentMargins(ip.PaddingLeftRight, ip.PaddingTopBottom, ip.PaddingLeftRight, ip.PaddingTopBottom));
        //System.IO.File.WriteAllBytes(@"C:\temp\debug_with_margins.png", bitmapWithMargins.ToPngArray());

        return bitmapWithMargins;
    }

    /// <summary>
    /// Each of the wrapping steps returns a new bitmap, and every SKBitmap holds a native pixel
    /// buffer - a feature-length export runs this 2000+ times, so the intermediates have to go
    /// back straight away instead of waiting for a finalizer.
    /// </summary>
    private static SKBitmap Replace(SKBitmap previous, SKBitmap replacement)
    {
        if (!ReferenceEquals(previous, replacement))
        {
            previous.Dispose();
        }

        return replacement;
    }

    // FontFaces.CreateTypeface may return null when the requested face is missing and Skia
    // has no name match either. Passing a null typeface into SKFont / SKShaper risks a
    // native crash, so fall back to the default typeface.
    private static SKTypeface ResolveTypeface(string fontName, bool bold, bool italic)
    {
        return FontFaces.CreateTypeface(fontName, bold, italic)
            ?? SKTypeface.FromFamilyName(null, bold ? SKFontStyle.Bold : SKFontStyle.Normal)
            ?? SKTypeface.Default;
    }

    /// <summary>
    /// The fonts of one render. The dialog font is the default; a segment inside a
    /// "&lt;font face=.. size=..&gt;" tag gets its own font, made on first use and shared by
    /// every segment with the same face, size and style. Bold from the dialog applies to every
    /// font, the way the old fixed regular/bold/italic/bold-italic set did.
    /// </summary>
    private sealed class FontSet : IDisposable
    {
        private readonly Dictionary<(string Face, float Size, bool Bold, bool Italic), SKFont> _fonts = new();
        private readonly Dictionary<(string Text, SKFont Font), (float Width, SKTextBlob? Blob)> _shaped = new();
        private readonly List<SKTypeface> _typefaces = new();
        private readonly string _defaultFace;
        private readonly float _defaultSize;
        private readonly bool _bold;
        private readonly float _tagSizeScale;
        private readonly float _scaleY;
        private readonly float _widthRatio;

        /// <summary>
        /// <paramref name="scaleXPercent"/>/<paramref name="scaleYPercent"/> are "{\fscx}"/"{\fscy}":
        /// the vertical scale goes into the font size, so the line heights follow it the
        /// way libass does, and the horizontal one is the width relative to that height.
        /// </summary>
        public FontSet(string defaultFace, float defaultSize, bool bold, float tagSizeScale, float scaleXPercent = 100f, float scaleYPercent = 100f)
        {
            _defaultFace = defaultFace;
            _bold = bold;
            _tagSizeScale = tagSizeScale > 0 ? tagSizeScale : 1f;

            // 0% would draw nothing at all and make Skia measure zero-sized fonts.
            _scaleY = Math.Max(scaleYPercent, 1f) / 100f;
            _widthRatio = Math.Max(scaleXPercent, 1f) / 100f / _scaleY;
            _defaultSize = defaultSize * _scaleY;
            Default = Get(defaultFace, _defaultSize, bold, italic: false);
        }

        /// <summary>The dialog font: regular, or bold when the dialog says bold.</summary>
        public SKFont Default { get; }

        public SKFont Get(TextSegment segment)
        {
            var face = string.IsNullOrWhiteSpace(segment.FontName) ? _defaultFace : segment.FontName;
            var size = segment.FontSize is { } tagSize && tagSize > 0 ? tagSize * _tagSizeScale * _scaleY : _defaultSize;
            return Get(face, size, _bold || segment.IsBold, segment.IsItalic);
        }

        /// <summary>True when the segment asks for a face or size other than the dialog's.</summary>
        public bool IsTagged(TextSegment segment) =>
            !string.IsNullOrWhiteSpace(segment.FontName) || segment.FontSize is > 0;

        private SKFont Get(string face, float size, bool bold, bool italic)
        {
            var key = (face, size, bold, italic);
            if (_fonts.TryGetValue(key, out var font))
            {
                return font;
            }

            var typeface = ResolveTypeface(face, bold, italic);
            _typefaces.Add(typeface);

            // Hinting snaps glyph edges to the pixel grid, which breaks the registration
            // between the fill and the outline stroked from the raw glyph path - thin
            // outlines then vanish on horizontal edges (issue #12206). Export renders at
            // video resolution, so hinting is not needed.
            font = new SKFont(typeface, size, _widthRatio)
            {
                Hinting = SKFontHinting.None,
                Subpixel = true,
            };
            _fonts[key] = font;
            return font;
        }

        // Per-line boxes can reuse the classic pass. Effects may only need a width.
        public float Measure(string text, SKFont font) =>
            _shaped.TryGetValue((text, font), out var shaped) ? shaped.Width : MeasureTextWithShaping(text, font);

        // Keep the measured glyph positions for the shadow and foreground of this cue.
        public (float Width, SKTextBlob? Blob) Shape(string text, SKFont font)
        {
            if (!_shaped.TryGetValue((text, font), out var shaped))
            {
                using var builder = new SKTextBlobBuilder();
                var width = MeasureTextWithShaping(text, font, builder);
                shaped = (width, builder.Build());
                _shaped.Add((text, font), shaped);
            }

            return shaped;
        }

        public void Dispose()
        {
            foreach (var shaped in _shaped.Values)
            {
                shaped.Blob?.Dispose();
            }

            foreach (var font in _fonts.Values)
            {
                font.Dispose();
            }

            foreach (var typeface in _typefaces)
            {
                // The shared default typeface is Skia's own; disposing it would break later renders.
                if (!ReferenceEquals(typeface, SKTypeface.Default))
                {
                    typeface.Dispose();
                }
            }
        }
    }

    /// <summary>Ascent and descent (both positive) of one rendered line.</summary>
    private readonly record struct LineMetrics(float Ascent, float Descent);

    /// <summary>
    /// The line box of every line. Untagged segments do not count - bold and italic variants
    /// of the dialog font have slightly different metrics, and letting those in would move the
    /// baselines of a subtitle with an "&lt;i&gt;" against one without (issue #13202). Only a
    /// tagged face/size can grow a line, never shrink it below the dialog font's box.
    /// </summary>
    private static LineMetrics[] MeasureLines(List<List<TextSegment>> lines, FontSet fonts)
    {
        var defaultMetrics = fonts.Default.Metrics;
        var defaultAscent = Math.Abs(defaultMetrics.Ascent);
        var defaultDescent = Math.Abs(defaultMetrics.Descent);

        var result = new LineMetrics[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            var ascent = defaultAscent;
            var descent = defaultDescent;
            foreach (var segment in lines[i])
            {
                if (!fonts.IsTagged(segment))
                {
                    continue;
                }

                var metrics = fonts.Get(segment).Metrics;
                ascent = Math.Max(ascent, Math.Abs(metrics.Ascent));
                descent = Math.Max(descent, Math.Abs(metrics.Descent));
            }

            result[i] = new LineMetrics(ascent, descent);
        }

        return result;
    }

    /// <summary>
    /// Baseline of every line relative to the first line's baseline: the previous line's
    /// descent, the line spacing, then this line's ascent.
    /// </summary>
    private static float[] GetBaselineOffsets(LineMetrics[] lineMetrics, float lineSpacing)
    {
        var offsets = new float[lineMetrics.Length];
        for (var i = 1; i < lineMetrics.Length; i++)
        {
            offsets[i] = offsets[i - 1] + lineMetrics[i - 1].Descent + lineSpacing + lineMetrics[i].Ascent;
        }

        return offsets;
    }

    private static SKBitmap DrawBoxBehindText(
        SKBitmap textBitmap,
        List<List<TextSegment>> lines,
        ImageParameter ip,
        FontSet fonts,
        LineMetrics[] lineMetrics,
        float lineSpacing,
        float firstLineTopInBitmap,
        float textLeftInBitmap)
    {
        var padLeft = ip.BoxPaddingLeft;
        var padRight = ip.BoxPaddingRight;
        var padTop = ip.BoxPaddingTop;
        var padBottom = ip.BoxPaddingBottom;
        var resultWidth = textBitmap.Width + padLeft + padRight;
        var resultHeight = textBitmap.Height + padTop + padBottom;
        var result = new SKBitmap(resultWidth, resultHeight);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Transparent);

        using var boxPaint = new SKPaint
        {
            Color = ip.BackgroundColor,
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };

        var radius = (float)ip.BackgroundCornerRadius;

        if (ip.BoxType == ExportBoxType.OneBox)
        {
            canvas.DrawRoundRect(
                new SKRoundRect(new SKRect(0, 0, resultWidth, resultHeight), radius, radius),
                boxPaint);
        }
        else if (ip.BoxType == ExportBoxType.BoxPerLine)
        {
            // Pre-calculate line widths (same logic as RenderTextToCanvas, including the RTL
            // segment order the 0.17em styled-segment padding depends on)
            var lineWidths = new float[lines.Count];
            for (var li = 0; li < lines.Count; li++)
            {
                var line = ip.IsRightToLeft ? lines[li].AsEnumerable().Reverse().ToList() : lines[li];
                for (var j = 0; j < line.Count; j++)
                {
                    var seg = line[j];
                    var font = fonts.Get(seg);
                    lineWidths[li] += fonts.Measure(seg.Text, font);
                    lineWidths[li] += GetStyledSegmentGap(line, j, font, ip.IsRightToLeft);
                }
            }
            var maxLineWidth = lineWidths.Length > 0 ? lineWidths.Max() : 0f;
            var contentAlignment = ip.ResolvedContentAlignment;

            // Draw one box per line, aligned the same way as text rendering
            var currentY = padTop + firstLineTopInBitmap;
            for (var li = 0; li < lines.Count; li++)
            {
                var lineWidth = lineWidths[li];
                var lineHeight = lineMetrics[li].Ascent + lineMetrics[li].Descent;
                var textX = GetLineStartX(contentAlignment, padLeft + textLeftInBitmap, maxLineWidth, lineWidth);

                canvas.DrawRoundRect(
                    new SKRoundRect(new SKRect(textX - padLeft, currentY - padTop, textX + lineWidth + padRight, currentY + lineHeight + padBottom), radius, radius),
                    boxPaint);

                currentY += lineHeight + lineSpacing;
            }
        }

        // Draw the already-rendered text bitmap on top of the boxes, offset by padding
        canvas.DrawBitmap(textBitmap, padLeft, padTop);
        return result;
    }

    private static void RenderTextToCanvas(
        SKCanvas canvas,
        List<List<TextSegment>> lines,
        ImageParameter ip,
        TextEffects? effects,
        FontSet fonts,
        float textStartX,
        float textStartY,
        float[] baselines,
        SKColor outlineColor,
        SKColor shadowColor,
        double outlineWidth,
        double shadowWidth)
    {
        if (effects != null)
        {
            RenderTextWithEffects(canvas, lines, ip, effects, fonts, textStartX, textStartY, baselines);
            return;
        }

        // Pre-calculate all line widths so alignment is relative to the widest line,
        // not the canvas width (which would push text far right or off-canvas).
        var lineWidths = new float[lines.Count];
        for (var li = 0; li < lines.Count; li++)
        {
            // Measure in the SAME order the line is drawn in. Reversing for RTL changes which
            // segment is last, and the 0.17em styled-segment padding is only added to "not the
            // last one" - so an RTL line was measured with that padding on a different segment
            // than it was rendered with, shifting centered/right-aligned text and, through
            // maxLineWidth, every other line of the same subtitle.
            var line = ip.IsRightToLeft ? lines[li].AsEnumerable().Reverse().ToList() : lines[li];
            for (var j = 0; j < line.Count; j++)
            {
                var seg = line[j];
                var font = fonts.Get(seg);
                lineWidths[li] += fonts.Shape(seg.Text, font).Width;
                lineWidths[li] += GetStyledSegmentGap(line, j, font, ip.IsRightToLeft);
            }
        }
        var maxLineWidth = lineWidths.Length > 0 ? lineWidths.Max() : 0f;
        var contentAlignment = ip.ResolvedContentAlignment;

        var lineIndex = 0;

        foreach (var line in lines)
        {
            // Reverse segments for RTL languages
            var segmentsToRender = ip.IsRightToLeft ? line.AsEnumerable().Reverse().ToList() : line;

            var lineWidth = lineWidths[lineIndex];
            var currentY = baselines[lineIndex];
            lineIndex++;

            float currentX;

            // Calculate X position based on content alignment, relative to the widest line.
            // This keeps all lines within [textStartX, textStartX + maxLineWidth].
            // "Right" is the visual right edge for right-to-left text too: DrawShapedText
            // always draws from x rightwards, so the RTL flag changes the segment order
            // but not which edge the lines share - and the box behind the text already
            // used the visual edge (issue #14696).
            currentX = GetLineStartX(contentAlignment, textStartX, maxLineWidth, lineWidth);

            for (var i = 0; i < segmentsToRender.Count; i++)
            {
                var segment = segmentsToRender[i];
                var currentFont = fonts.Get(segment);

                // Outlines are stroked on the raw glyph path with doubled width: the fill
                // drawn on top covers the inner half, so the visible outline matches the
                // requested width. Stroking through the glyph rasterizer instead loses thin
                // horizontal outline edges entirely (issue #12206).
                var (segmentWidth, blob) = fonts.Shape(segment.Text, currentFont);
                var gap = GetStyledSegmentGap(segmentsToRender, i, currentFont, ip.IsRightToLeft);
                using var decorationPath = GetDecorationPath(segment, currentFont, currentX, textStartY + currentY, segmentWidth + gap);
                using var textPath = outlineWidth > 0
                    ? GetShapedTextPath(segment.Text, currentX, textStartY + currentY, currentFont)
                    : null;
                if (textPath != null && decorationPath != null)
                {
                    textPath.AddPath(decorationPath);
                }

                using var outlinePaint = textPath == null ? null : new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = (float)outlineWidth * 2,
                    StrokeJoin = SKStrokeJoin.Round,
                    StrokeCap = SKStrokeCap.Round,
                };

                // Offset the source path before stroking. Translating an already expanded
                // outline changes antialias coverage at the edges of some glyphs.
                if (shadowWidth > 0)
                {
                    var shadowOffsetX = currentX + (float)shadowWidth;
                    var shadowOffsetY = textStartY + currentY + (float)shadowWidth;

                    if (textPath != null && outlinePaint != null)
                    {
                        outlinePaint.Color = shadowColor;
                        using var shadowPath = new SKPath(textPath);
                        shadowPath.Offset((float)shadowWidth, (float)shadowWidth);
                        canvas.DrawPath(shadowPath, outlinePaint);
                    }

                    using var shadowTextPaint = new SKPaint
                    {
                        Color = shadowColor,
                        IsAntialias = true,
                        Style = SKPaintStyle.Fill,
                    };

                    if (blob != null)
                    {
                        canvas.DrawText(blob, shadowOffsetX, shadowOffsetY, shadowTextPaint);
                    }

                    if (decorationPath != null)
                    {
                        using var shadowDecorationPath = new SKPath(decorationPath);
                        shadowDecorationPath.Offset((float)shadowWidth, (float)shadowWidth);
                        canvas.DrawPath(shadowDecorationPath, shadowTextPaint);
                    }
                }

                if (textPath != null && outlinePaint != null)
                {
                    outlinePaint.Color = outlineColor;
                    canvas.DrawPath(textPath, outlinePaint);
                }

                // Draw the main text on top
                using var textPaint = new SKPaint
                {
                    Color = segment.Color,
                    IsAntialias = true,
                    Style = SKPaintStyle.Fill,
                };

                if (blob != null)
                {
                    canvas.DrawText(blob, currentX, textStartY + currentY, textPaint);
                }

                if (decorationPath != null)
                {
                    canvas.DrawPath(decorationPath, textPaint);
                }

                // Update X position for next segment, with the small spacing after styled
                // segments that prevents crowding
                currentX += segmentWidth + gap;
            }
        }
    }

    /// <summary>
    /// A text segment laid out for the effects pipeline: where DrawShapedText will draw it,
    /// with which font, and its classic per-segment color (used when the effects have no fill).
    /// </summary>
    private sealed record EffectSegmentDraw(string Text, float X, float Y, SKFont Font, SKColor Color, SKPath? Decoration);

    /// <summary>
    /// The advanced-formatting counterpart of <see cref="RenderTextToCanvas"/>: same layout
    /// (widest-line-relative alignment, RTL segment order, styled-segment spacing), but painting
    /// goes through <see cref="ImageParameter.TextEffects"/> layers. The classic outline/shadow
    /// widths are not used here - the effects describe the whole look.
    /// </summary>
    private static void RenderTextWithEffects(
        SKCanvas canvas,
        List<List<TextSegment>> lines,
        ImageParameter ip,
        TextEffects effects,
        FontSet fonts,
        float textStartX,
        float textStartY,
        float[] baselines)
    {
        if (effects.HasGlyphGeometry)
        {
            RenderTextWithGlyphGeometry(canvas, lines, ip, effects, fonts, textStartX, textStartY, baselines);
            return;
        }

        var lineWidths = new float[lines.Count];
        for (var li = 0; li < lines.Count; li++)
        {
            // Measure in the SAME order the line is drawn in. Reversing for RTL changes which
            // segment is last, and the 0.17em styled-segment padding is only added to "not the
            // last one" - so an RTL line was measured with that padding on a different segment
            // than it was rendered with, shifting centered/right-aligned text and, through
            // maxLineWidth, every other line of the same subtitle.
            var line = ip.IsRightToLeft ? lines[li].AsEnumerable().Reverse().ToList() : lines[li];
            for (var j = 0; j < line.Count; j++)
            {
                var seg = line[j];
                var font = fonts.Get(seg);
                lineWidths[li] += MeasureTextWithShaping(seg.Text, font);
                lineWidths[li] += GetStyledSegmentGap(line, j, font, ip.IsRightToLeft);
            }
        }

        var maxLineWidth = lineWidths.Length > 0 ? lineWidths.Max() : 0f;
        var contentAlignment = ip.ResolvedContentAlignment;

        // Collect the glyph outline path of the whole subtitle plus per-segment draw records.
        // Edge-tracing effects (strokes, glow, extrude, bevel) work on the combined path; fills
        // go through DrawShapedText so glyph rasterization matches the classic path (and glyphs
        // without an outline, like color emoji, still render).
        using var combinedPath = new SKPath();
        var segmentDraws = new List<EffectSegmentDraw>();

        for (var li = 0; li < lines.Count; li++)
        {
            var line = lines[li];
            var segmentsToRender = ip.IsRightToLeft ? line.AsEnumerable().Reverse().ToList() : line;
            var lineWidth = lineWidths[li];
            var currentY = baselines[li];

            var currentX = GetLineStartX(contentAlignment, textStartX, maxLineWidth, lineWidth);

            for (var i = 0; i < segmentsToRender.Count; i++)
            {
                var segment = segmentsToRender[i];
                var font = fonts.Get(segment);
                var y = textStartY + currentY;

                using (var segmentPath = GetShapedTextPath(segment.Text, currentX, y, font))
                {
                    combinedPath.AddPath(segmentPath);
                }

                var segmentWidth = MeasureTextWithShaping(segment.Text, font);
                var gap = GetStyledSegmentGap(segmentsToRender, i, font, ip.IsRightToLeft);
                var decoration = GetDecorationPath(segment, font, currentX, y, segmentWidth + gap);
                if (decoration != null)
                {
                    combinedPath.AddPath(decoration);
                }

                segmentDraws.Add(new EffectSegmentDraw(segment.Text, currentX, y, font, segment.Color, decoration));

                currentX += segmentWidth + gap;
            }
        }

        try
        {
            PaintEffectLayers(canvas, combinedPath, segmentDraws, null, effects);
        }
        finally
        {
            foreach (var draw in segmentDraws)
            {
                draw.Decoration?.Dispose();
            }
        }
    }

    private sealed record GeometryGlyph(SKPath? Path, float X, float Advance, SKColor Color);

    /// <summary>
    /// The per-glyph geometry variant: letter spacing, arc bend and baseline wave need each
    /// glyph as its own positioned path, so fills draw from paths here instead of
    /// DrawShapedText (glyphs with no outline, like color emoji, are skipped).
    /// </summary>
    private static void RenderTextWithGlyphGeometry(
        SKCanvas canvas,
        List<List<TextSegment>> lines,
        ImageParameter ip,
        TextEffects effects,
        FontSet fonts,
        float textStartX,
        float textStartY,
        float[] baselines)
    {
        var spacing = effects.LetterSpacing;

        // 1) Shape every line into glyphs at line-relative positions, letter spacing applied.
        var lineGlyphs = new List<List<GeometryGlyph>>();
        var lineWidths = new List<float>();
        foreach (var line in lines)
        {
            var segmentsToRender = ip.IsRightToLeft ? line.AsEnumerable().Reverse().ToList() : line;
            var glyphs = new List<GeometryGlyph>();
            var x = 0f;

            for (var i = 0; i < segmentsToRender.Count; i++)
            {
                var segment = segmentsToRender[i];
                var font = fonts.Get(segment);
                var segmentStart = x;
                ForEachFontRun(segment.Text, font, (runText, runFont) =>
                {
                    using var shaper = new SKShaper(runFont.Typeface);
                    var result = shaper.Shape(runText, runFont);

                    for (var g = 0; g < result.Codepoints.Length; g++)
                    {
                        var glyphPath = runFont.GetGlyphPath((ushort)result.Codepoints[g]);
                        var gx = x + result.Points[g].X + g * spacing;
                        var next = g + 1 < result.Points.Length ? result.Points[g + 1].X : result.Width;
                        glyphs.Add(new GeometryGlyph(
                            glyphPath is { IsEmpty: false } ? glyphPath : null,
                            gx,
                            next - result.Points[g].X,
                            segment.Color));
                    }

                    x += result.Width + result.Codepoints.Length * spacing;
                });

                // The bars run under/through the spaced glyphs as one more "glyph" at the
                // baseline, so the wave and arc move them along with the letters.
                var gap = GetStyledSegmentGap(segmentsToRender, i, font, ip.IsRightToLeft);
                var decorationWidth = x - segmentStart - spacing + gap;
                var decoration = GetDecorationPath(segment, font, 0, 0, decorationWidth);
                if (decoration != null)
                {
                    glyphs.Add(new GeometryGlyph(decoration, segmentStart, decorationWidth, segment.Color));
                }

                x += gap;

            }

            lineGlyphs.Add(glyphs);
            lineWidths.Add(glyphs.Count > 0 ? Math.Max(0, x - spacing) : 0);
        }

        var maxLineWidth = lineWidths.Count > 0 ? lineWidths.Max() : 0f;
        var contentAlignment = ip.ResolvedContentAlignment;

        // Arc: bend maps to a circle radius derived from the widest line, so the same value
        // gives the same visual bend regardless of text length or resolution.
        var radius = 0f;
        if (effects.ArcBendPercent != 0 && maxLineWidth > 0)
        {
            var totalAngle = Math.Clamp(effects.ArcBendPercent, -100, 100) / 100f * 2.0f; // radians
            radius = maxLineWidth / totalAngle;
        }

        var waveLength = effects.WaveLength > 0 ? effects.WaveLength : fonts.Default.Size * 4.5f;
        var blockCenterX = textStartX + maxLineWidth / 2f;

        // 2) Assemble the combined path plus per-color groups (for classic per-segment colors).
        using var combinedPath = new SKPath();
        var groupsByColor = new Dictionary<SKColor, SKPath>();

        for (var li = 0; li < lineGlyphs.Count; li++)
        {
            var lineWidth = lineWidths[li];
            var lineLeft = GetLineStartX(contentAlignment, textStartX, maxLineWidth, lineWidth);

            var baseline = textStartY + baselines[li];

            foreach (var glyph in lineGlyphs[li])
            {
                if (glyph.Path == null)
                {
                    continue;
                }

                var mid = lineLeft + glyph.X + glyph.Advance / 2f;
                var m = SKMatrix.CreateTranslation(lineLeft + glyph.X, baseline);

                if (effects.WaveAmplitude > 0)
                {
                    var dy = effects.WaveAmplitude * MathF.Sin(mid * 2f * MathF.PI / waveLength);
                    m = SKMatrix.Concat(SKMatrix.CreateTranslation(0, dy), m);
                }

                if (radius != 0)
                {
                    // Place the glyph on the circle through (blockCenterX, baseline) and rotate
                    // it to the local tangent.
                    var theta = (mid - blockCenterX) / radius;
                    var px = blockCenterX + radius * MathF.Sin(theta);
                    var py = baseline + radius - radius * MathF.Cos(theta);

                    var arc = SKMatrix.CreateTranslation(-mid, -baseline);
                    arc = SKMatrix.Concat(SKMatrix.CreateRotation(theta), arc);
                    arc = SKMatrix.Concat(SKMatrix.CreateTranslation(px, py), arc);
                    m = SKMatrix.Concat(arc, m);
                }

                combinedPath.AddPath(glyph.Path, in m);

                if (!groupsByColor.TryGetValue(glyph.Color, out var groupPath))
                {
                    groupPath = new SKPath();
                    groupsByColor[glyph.Color] = groupPath;
                }

                groupPath.AddPath(glyph.Path, in m);
                glyph.Path.Dispose();
            }
        }

        var colorGroups = groupsByColor.Select(kv => (kv.Value, kv.Key)).ToList();
        try
        {
            PaintEffectLayers(canvas, combinedPath, null, colorGroups, effects);
        }
        finally
        {
            foreach (var (groupPath, _) in colorGroups)
            {
                groupPath.Dispose();
            }
        }
    }

    /// <summary>
    /// Paints the effect layers back to front: extrude, shadows, glow, outline rings, fill,
    /// bevel. Outline rings use the doubled-stroke-width trick from the classic path (issue
    /// #12206), generalized to multiple rings: outermost first, each inner ring covers the
    /// inner half of the one below it, and the fill covers the innermost half.
    /// </summary>
    private static void PaintEffectLayers(
        SKCanvas canvas,
        SKPath path,
        List<EffectSegmentDraw>? segments,
        List<(SKPath Path, SKColor Color)>? pathGroups,
        TextEffects effects)
    {
        var bounds = path.TightBounds;
        var totalStrokeWidth = 0f;
        foreach (var stroke in effects.Strokes)
        {
            totalStrokeWidth += stroke.Width;
        }

        if (effects.Extrude is { } extrude)
        {
            using var paint = new SKPaint { IsAntialias = true };
            for (var i = extrude.Depth; i >= 1; i--)
            {
                paint.Color = LerpColor(extrude.NearColor, extrude.FarColor, (float)i / extrude.Depth);
                using var offsetPath = new SKPath(path);
                offsetPath.Offset(extrude.Dx * i, extrude.Dy * i);
                paint.Style = SKPaintStyle.Fill;
                canvas.DrawPath(offsetPath, paint);

                // Stroke each step too, so the extrusion is solid instead of showing seams
                // between the stepped copies.
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = Math.Max(1.5f, MathF.Sqrt(extrude.Dx * extrude.Dx + extrude.Dy * extrude.Dy));
                canvas.DrawPath(offsetPath, paint);
            }
        }

        foreach (var shadow in effects.Shadows)
        {
            using var paint = new SKPaint { IsAntialias = true, Color = shadow.Color };
            if (shadow.Blur > 0)
            {
                paint.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, shadow.Blur);
            }

            if (totalStrokeWidth > 0)
            {
                using var shadowPath = new SKPath(path);
                shadowPath.Offset(shadow.Dx, shadow.Dy);
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = totalStrokeWidth * 2;
                paint.StrokeJoin = SKStrokeJoin.Round;
                canvas.DrawPath(shadowPath, paint);
            }

            paint.Style = SKPaintStyle.Fill;
            if (segments != null)
            {
                foreach (var seg in segments)
                {
                    DrawShapedText(canvas, seg.Text, seg.X + shadow.Dx, seg.Y + shadow.Dy, seg.Font, paint);
                    if (seg.Decoration != null)
                    {
                        using var decoration = new SKPath(seg.Decoration);
                        decoration.Offset(shadow.Dx, shadow.Dy);
                        canvas.DrawPath(decoration, paint);
                    }
                }
            }
            else
            {
                using var shadowFillPath = new SKPath(path);
                shadowFillPath.Offset(shadow.Dx, shadow.Dy);
                canvas.DrawPath(shadowFillPath, paint);
            }
        }

        if (effects.Glow is { } glow)
        {
            // Repeated blurred draws saturate into a halo around the glyphs.
            using var paint = new SKPaint
            {
                IsAntialias = true,
                Color = glow.Color,
                Style = SKPaintStyle.StrokeAndFill,
                StrokeWidth = totalStrokeWidth * 2 + 2,
                StrokeJoin = SKStrokeJoin.Round,
                MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, glow.Radius),
            };
            for (var i = 0; i < glow.Passes; i++)
            {
                canvas.DrawPath(path, paint);
            }
        }

        for (var i = effects.Strokes.Count - 1; i >= 0; i--)
        {
            var cumulative = 0f;
            for (var j = 0; j <= i; j++)
            {
                cumulative += effects.Strokes[j].Width;
            }

            var stroke = effects.Strokes[i];
            using var paint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = cumulative * 2,
                StrokeJoin = SKStrokeJoin.Round,
                StrokeCap = SKStrokeCap.Round,
            };
            stroke.Fill.ApplyTo(paint, SKRect.Inflate(bounds, cumulative, cumulative));
            var strokeBlur = Math.Max(stroke.Blur, effects.EdgeBlur);
            if (strokeBlur > 0)
            {
                paint.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, strokeBlur);
            }

            canvas.DrawPath(path, paint);
        }

        using (var fillPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill })
        {
            // With outline rings the edge blur lives on the rings; without them it softens
            // the fill itself.
            if (effects.EdgeBlur > 0 && effects.Strokes.Count == 0)
            {
                fillPaint.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, effects.EdgeBlur);
            }

            if (effects.Fill != null)
            {
                effects.Fill.ApplyTo(fillPaint, bounds);
                if (segments != null)
                {
                    foreach (var seg in segments)
                    {
                        DrawShapedText(canvas, seg.Text, seg.X, seg.Y, seg.Font, fillPaint);
                        if (seg.Decoration != null)
                        {
                            canvas.DrawPath(seg.Decoration, fillPaint);
                        }
                    }
                }
                else
                {
                    canvas.DrawPath(path, fillPaint);
                }
            }
            else if (segments != null)
            {
                foreach (var seg in segments)
                {
                    fillPaint.Color = seg.Color;
                    DrawShapedText(canvas, seg.Text, seg.X, seg.Y, seg.Font, fillPaint);
                    if (seg.Decoration != null)
                    {
                        canvas.DrawPath(seg.Decoration, fillPaint);
                    }
                }
            }
            else if (pathGroups != null)
            {
                foreach (var (groupPath, color) in pathGroups)
                {
                    fillPaint.Color = color;
                    canvas.DrawPath(groupPath, fillPaint);
                }
            }
        }

        if (effects.Bevel is { } bevel)
        {
            // Light from the top-left, shade from the bottom-right, clipped inside the glyphs.
            canvas.Save();
            canvas.ClipPath(path, SKClipOperation.Intersect, antialias: true);

            using (var highlightPaint = new SKPaint
                   {
                       IsAntialias = true,
                       Style = SKPaintStyle.Stroke,
                       StrokeWidth = bevel.Depth * 2,
                       Color = bevel.Highlight,
                       MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, bevel.Depth),
                   })
            using (var highlightPath = new SKPath(path))
            {
                highlightPath.Offset(bevel.Depth * 0.7f, bevel.Depth * 0.7f);
                canvas.DrawPath(highlightPath, highlightPaint);
            }

            using (var shadePaint = new SKPaint
                   {
                       IsAntialias = true,
                       Style = SKPaintStyle.Stroke,
                       StrokeWidth = bevel.Depth * 2,
                       Color = bevel.Shade,
                       MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, bevel.Depth),
                   })
            using (var shadePath = new SKPath(path))
            {
                shadePath.Offset(-bevel.Depth * 0.7f, -bevel.Depth * 0.7f);
                canvas.DrawPath(shadePath, shadePaint);
            }

            canvas.Restore();
        }
    }

    private static SKColor LerpColor(SKColor a, SKColor b, float t)
    {
        return new SKColor(
            (byte)(a.Red + (b.Red - a.Red) * t),
            (byte)(a.Green + (b.Green - a.Green) * t),
            (byte)(a.Blue + (b.Blue - a.Blue) * t),
            (byte)(a.Alpha + (b.Alpha - a.Alpha) * t));
    }

    /// <summary>
    /// The x where a line starts so the lines of one subtitle share the chosen edge, relative
    /// to the widest line. The edge is the visual one for every script: shaped text is drawn
    /// from x rightwards whatever its direction (issue #14696).
    /// </summary>
    private static float GetLineStartX(ExportContentAlignment alignment, float textStartX, float maxLineWidth, float lineWidth)
    {
        return alignment switch
        {
            ExportContentAlignment.Center => textStartX + (maxLineWidth - lineWidth) / 2,
            ExportContentAlignment.Right => textStartX + maxLineWidth - lineWidth,
            _ => textStartX,
        };
    }

    // Glyph fallback typefaces by (family, weight, width, slant, code point). Shared across
    // renders and threads; the typefaces live for the process, like Skia's own font cache.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Family, int Weight, int Width, SKFontStyleSlant Slant, int CodePoint), SKTypeface?> FallbackTypefaces = new();

    /// <summary>
    /// Splits text into runs that each have glyphs in one typeface and calls back for every
    /// run in logical order. Characters the font has no glyph for - like "♪" in many text
    /// fonts (issue #15499) - get a fallback typeface from the system font manager, the way
    /// a text box would show them, instead of rendering as nothing. Marks, joiners and
    /// variation selectors stay in the run of the character they belong to. The fallback
    /// fonts only exist during the callback. Text that HarfBuzz shapes right-to-left (its
    /// first letter is RTL) gets its runs in reverse, so they line up left to right the way
    /// the unsplit string would have been drawn.
    /// </summary>
    private static void ForEachFontRun(string text, SKFont font, Action<string, SKFont> action)
    {
        var primary = font.Typeface;
        if (string.IsNullOrEmpty(text) || primary.ContainsGlyphs(text))
        {
            action(text, font);
            return;
        }

        // 1) Letters and characters the font lacks decide their typeface. Neutral characters -
        //    spaces, punctuation, digits - are left open, and marks follow their base.
        var style = primary.FontStyle;
        var runes = text.EnumerateRunes().ToArray();
        var typefaces = new SKTypeface?[runes.Length];
        for (var i = 0; i < runes.Length; i++)
        {
            var rune = runes[i];
            if (StaysInRun(rune) && !System.Text.Rune.IsWhiteSpace(rune))
            {
                continue; // takes the typeface of the character before it, below
            }

            if (!primary.ContainsGlyph(rune.Value))
            {
                typefaces[i] = GetFallbackTypeface(primary.FamilyName, style, rune.Value) ?? primary;
            }
            else if (System.Text.Rune.IsLetter(rune))
            {
                typefaces[i] = primary;
            }
        }

        // 2) A neutral character joins the run before it, or else the run after it, when that
        //    typeface has a glyph for it. Splitting "- (" off an Arabic line would shape it as a
        //    separate left-to-right run and break the line's order and mirroring.
        for (var i = 0; i < runes.Length; i++)
        {
            if (typefaces[i] != null)
            {
                continue;
            }

            var rune = runes[i];
            if (StaysInRun(rune) && !System.Text.Rune.IsWhiteSpace(rune))
            {
                typefaces[i] = i > 0 ? typefaces[i - 1] : null;
                if (typefaces[i] != null)
                {
                    continue;
                }
            }

            var previous = i > 0 ? typefaces[i - 1] : null;
            SKTypeface? next = null;
            for (var j = i + 1; j < runes.Length && next == null; j++)
            {
                if (System.Text.Rune.IsLetter(runes[j]) || !primary.ContainsGlyph(runes[j].Value))
                {
                    next = typefaces[j];
                }
            }

            typefaces[i] = previous != null && previous.ContainsGlyph(rune.Value) ? previous
                : next != null && next.ContainsGlyph(rune.Value) ? next
                : primary;
        }

        var runStart = 0;
        SKTypeface? runTypeface = null;
        var runs = new List<(string Text, SKTypeface Typeface)>();
        var fallbackFonts = new Dictionary<SKTypeface, SKFont>();
        try
        {
            var index = 0;
            for (var i = 0; i < runes.Length; i++)
            {
                var typeface = typefaces[i] ?? primary;
                if (runTypeface != null && !ReferenceEquals(typeface, runTypeface))
                {
                    runs.Add((text.Substring(runStart, index - runStart), runTypeface));
                    runStart = index;
                }

                runTypeface = typeface;
                index += runes[i].Utf16SequenceLength;
            }

            runs.Add((text.Substring(runStart), runTypeface ?? primary));
            if (StartsRightToLeft(text))
            {
                runs.Reverse();

                // A run with no letter or digit - "- (" next to Arabic in a font without those
                // glyphs - is shaped left-to-right on its own, so lay it out the way the
                // right-to-left line would have: characters reversed, brackets mirrored.
                for (var i = 0; i < runs.Count; i++)
                {
                    if (IsNeutralRun(runs[i].Text))
                    {
                        runs[i] = (ReverseAndMirror(runs[i].Text), runs[i].Typeface);
                    }
                }
            }

            foreach (var run in runs)
            {
                action(run.Text, GetRunFont(run.Typeface));
            }
        }
        finally
        {
            foreach (var fallbackFont in fallbackFonts.Values)
            {
                fallbackFont.Dispose();
            }
        }

        SKFont GetRunFont(SKTypeface typeface)
        {
            if (ReferenceEquals(typeface, primary))
            {
                return font;
            }

            if (!fallbackFonts.TryGetValue(typeface, out var fallbackFont))
            {
                fallbackFont = new SKFont(typeface, font.Size, font.ScaleX, font.SkewX)
                {
                    Hinting = font.Hinting,
                    Subpixel = font.Subpixel,
                    Edging = font.Edging,
                    Embolden = font.Embolden,
                };
                fallbackFonts[typeface] = fallbackFont;
            }

            return fallbackFont;
        }
    }

    // HarfBuzz picks the direction of a buffer from the script of its first letter.
    private static bool StartsRightToLeft(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (System.Text.Rune.IsLetter(rune))
            {
                return LanguageAutoDetect.ContainsRightToLeftLetter(rune.ToString());
            }
        }

        return false;
    }

    private static bool IsNeutralRun(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (System.Text.Rune.IsLetterOrDigit(rune))
            {
                return false;
            }
        }

        return true;
    }

    private static string ReverseAndMirror(string text)
    {
        var runes = text.EnumerateRunes().ToArray();
        var sb = new System.Text.StringBuilder(text.Length);
        for (var i = runes.Length - 1; i >= 0; i--)
        {
            var rune = runes[i];
            var mirrored = rune.Value switch
            {
                '(' => ")", ')' => "(",
                '[' => "]", ']' => "[",
                '{' => "}", '}' => "{",
                '<' => ">", '>' => "<",
                '«' => "»", '»' => "«",
                _ => null,
            };

            if (mirrored != null)
            {
                sb.Append(mirrored);
            }
            else
            {
                sb.Append(rune.ToString());
            }
        }

        return sb.ToString();
    }

    private static bool StaysInRun(System.Text.Rune rune)
    {
        if (System.Text.Rune.IsWhiteSpace(rune) || System.Text.Rune.IsControl(rune))
        {
            return true;
        }

        var category = System.Text.Rune.GetUnicodeCategory(rune);
        return category is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.SpacingCombiningMark
            or UnicodeCategory.EnclosingMark
            or UnicodeCategory.Format;
    }

    private static SKTypeface? GetFallbackTypeface(string family, SKFontStyle style, int codePoint)
    {
        return FallbackTypefaces.GetOrAdd((family ?? string.Empty, style.Weight, style.Width, style.Slant, codePoint), key =>
        {
            var match = SKFontManager.Default.MatchCharacter(key.Family, key.Weight, key.Width, key.Slant, null, key.CodePoint);
            return match != null && match.ContainsGlyph(key.CodePoint) ? match : null;
        });
    }

    // Helper method to measure text with HarfBuzz shaping via SKShaper
    private static float MeasureTextWithShaping(string text, SKFont font, SKTextBlobBuilder? builder = null)
    {
        var advance = 0f;
        var visualRight = 0f;
        ForEachFontRun(text, font, (runText, runFont) =>
        {
            using var shaper = new SKShaper(runFont.Typeface);
            var result = shaper.Shape(runText, runFont);

            // The visual right edge (glyph overhang, e.g. italics) comes from the SHAPED glyphs.
            // SKFont.MeasureText on the string measures the unshaped, isolated forms - for
            // Arabic that is up to 40% wider than what is drawn, so right/center aligned lines
            // ended at different edges (issue #14696).
            if (result.Codepoints.Length > 0)
            {
                var glyphs = new ushort[result.Codepoints.Length];
                for (var i = 0; i < glyphs.Length; i++)
                {
                    glyphs[i] = (ushort)result.Codepoints[i];
                }

                if (builder != null)
                {
                    var run = builder.AllocatePositionedRun(runFont, glyphs.Length);
                    glyphs.AsSpan().CopyTo(run.Glyphs);
                    var positions = run.Positions;
                    for (var i = 0; i < glyphs.Length; i++)
                    {
                        positions[i] = new SKPoint(advance + result.Points[i].X, result.Points[i].Y);
                    }
                }

                runFont.GetGlyphWidths(glyphs, out var glyphBounds);
                for (var i = 0; i < glyphs.Length; i++)
                {
                    visualRight = Math.Max(visualRight, advance + result.Points[i].X + glyphBounds[i].Right);
                }
            }

            advance += result.Width;
        });

        // Use the maximum of advance width and visual right edge
        return Math.Max(advance, visualRight);
    }

    // Helper method to draw shaped text using SKShaper
    private static void DrawShapedText(SKCanvas canvas, string text, float x, float y, SKFont font, SKPaint paint)
    {
        ForEachFontRun(text, font, (runText, runFont) =>
        {
            using var shaper = new SKShaper(runFont.Typeface);
            var result = shaper.Shape(runText, runFont);
            canvas.DrawShapedText(shaper, runText, x, y, SKTextAlign.Left, runFont, paint);
            x += result.Width;
        });
    }

    /// <summary>
    /// The small space after an italic segment that keeps its slanted last letter from touching
    /// an upright letter right after it. Only there: between two italic segments - a colour
    /// change inside italic text - the letters lean the same way, bold has no slant, and a
    /// space at the boundary already keeps them apart. The gap was added after every italic or
    /// bold segment, so a coloured word in an italic or bold line stood out with extra space
    /// on both sides. <paramref name="segments"/> are in drawing order.
    /// </summary>
    private static float GetStyledSegmentGap(IReadOnlyList<TextSegment> segments, int index, SKFont font, bool isRightToLeft)
    {
        if (index >= segments.Count - 1)
        {
            return 0f;
        }

        var segment = segments[index];
        var next = segments[index + 1];
        if (!segment.IsItalic || next.IsItalic)
        {
            return 0f;
        }

        // The characters that meet: drawn left to right, the end of this segment and the start
        // of the next - for right-to-left text the other way round.
        var left = isRightToLeft ? segment.Text.FirstOrDefault() : segment.Text.LastOrDefault();
        var right = isRightToLeft ? next.Text.LastOrDefault() : next.Text.FirstOrDefault();
        return char.IsWhiteSpace(left) || char.IsWhiteSpace(right) ? 0f : font.Size * 0.17f;
    }

    /// <summary>
    /// The underline and/or strikeout bars of a segment drawn from <paramref name="x"/> at the
    /// baseline <paramref name="y"/>, <paramref name="width"/> wide - or null when it has neither.
    /// The bars are paths so they get the outline and shadow of the letters, like in libass.
    /// Fonts without the metrics fall back to the usual proportions.
    /// </summary>
    private static SKPath? GetDecorationPath(TextSegment segment, SKFont font, float x, float y, float width)
    {
        if (!segment.IsUnderline && !segment.IsStrikeout || width <= 0)
        {
            return null;
        }

        var metrics = font.Metrics;
        var path = new SKPath();
        if (segment.IsUnderline)
        {
            // Both relative to the baseline, positive is down.
            var thickness = metrics.UnderlineThickness is > 0 and var t ? t : font.Size / 15f;
            var top = metrics.UnderlinePosition ?? font.Size / 10f;
            path.AddRect(new SKRect(x, y + top, x + width, y + top + thickness));
        }

        if (segment.IsStrikeout)
        {
            var thickness = metrics.StrikeoutThickness is > 0 and var t ? t : font.Size / 15f;
            var top = metrics.StrikeoutPosition is < 0 and var p ? p : -Math.Abs(metrics.XHeight) / 2f - thickness / 2f;
            path.AddRect(new SKRect(x, y + top, x + width, y + top + thickness));
        }

        return path;
    }

    // Builds the combined glyph outline path for shaped text, positioned like
    // DrawShapedText draws it. Glyphs without an outline (whitespace, color emoji)
    // are skipped - they get no stroke, but the fill still renders them.
    private static SKPath GetShapedTextPath(string text, float x, float y, SKFont font)
    {
        var path = new SKPath();
        ForEachFontRun(text, font, (runText, runFont) =>
        {
            using var shaper = new SKShaper(runFont.Typeface);
            var result = shaper.Shape(runText, x, y, runFont);
            for (var i = 0; i < result.Codepoints.Length; i++)
            {
                using var glyphPath = runFont.GetGlyphPath((ushort)result.Codepoints[i]);
                if (glyphPath == null || glyphPath.IsEmpty)
                {
                    continue;
                }

                path.AddPath(glyphPath, result.Points[i].X, result.Points[i].Y);
            }

            x += result.Width;
        });

        return path;
    }

    private static List<List<TextSegment>> SplitIntoSegments(List<TextSegment> segments)
    {
        var lines = new List<List<TextSegment>>();
        var currentLine = new List<TextSegment>();

        foreach (var segment in segments)
        {
            var text = segment.Text;
            var parts = text.SplitToLines();

            for (var i = 0; i < parts.Count; i++)
            {
                var part = parts[i];

                if (!string.IsNullOrEmpty(part))
                {
                    currentLine.Add(segment with { Text = part });
                }

                // Add line break (except for the last part)
                if (i < parts.Count - 1)
                {
                    if (currentLine.Count > 0)
                    {
                        lines.Add(currentLine);
                        currentLine = new List<TextSegment>();
                    }
                    else
                    {
                        // Empty line
                        lines.Add(new List<TextSegment>());
                    }
                }
            }
        }

        // Add the last line if it has content
        if (currentLine.Count > 0)
        {
            lines.Add(currentLine);
        }

        // Ensure we have at least one line
        if (lines.Count == 0)
        {
            lines.Add(new List<TextSegment>());
        }

        return lines;
    }

    private static List<TextSegment> ParseTextWithStyling(string text, TextStyle baseStyle)
    {
        var segments = new List<TextSegment>();
        var currentPos = 0;
        var styleStack = new Stack<TextStyle>();
        var defaultFontColor = baseStyle.Color;
        var currentStyle = baseStyle;

        while (currentPos < text.Length)
        {
            var nextTagPos = FindNextTag(text, currentPos);

            if (nextTagPos == -1)
            {
                // No more tags, add remaining text
                if (currentPos < text.Length)
                {
                    var remainingText = text.Substring(currentPos);
                    if (!string.IsNullOrEmpty(remainingText))
                    {
                        segments.Add(currentStyle.ToSegment(remainingText));
                    }
                }

                break;
            }

            // Add text before the tag
            if (nextTagPos > currentPos)
            {
                var beforeTag = text.Substring(currentPos, nextTagPos - currentPos);
                if (!string.IsNullOrEmpty(beforeTag))
                {
                    segments.Add(currentStyle.ToSegment(beforeTag));
                }
            }

            // Process the tag
            var tagInfo = ParseTag(text, nextTagPos, defaultFontColor);
            if (tagInfo != null)
            {
                switch (tagInfo.TagType)
                {
                    case TagType.ItalicOpen:
                        styleStack.Push(currentStyle);
                        currentStyle = currentStyle with { IsItalic = true };
                        break;
                    case TagType.ItalicClose:
                        if (styleStack.Count > 0)
                        {
                            currentStyle = styleStack.Pop() with { IsUnderline = currentStyle.IsUnderline, IsStrikeout = currentStyle.IsStrikeout };
                        }
                        else
                        {
                            currentStyle = currentStyle with { IsItalic = false };
                        }

                        break;
                    case TagType.BoldOpen:
                        styleStack.Push(currentStyle);
                        currentStyle = currentStyle with { IsBold = true };
                        break;
                    case TagType.BoldClose:
                        if (styleStack.Count > 0)
                        {
                            currentStyle = styleStack.Pop() with { IsUnderline = currentStyle.IsUnderline, IsStrikeout = currentStyle.IsStrikeout };
                        }
                        else
                        {
                            currentStyle = currentStyle with { IsBold = false };
                        }

                        break;
                    // Underline and strikeout are on/off switches outside the stack: ASSA turns
                    // them on and off on their own ("{\s1\i1}Hel{\i0}lo" strikes the whole
                    // word), so closing an italic must not take them back.
                    case TagType.UnderlineOpen:
                    case TagType.UnderlineClose:
                        currentStyle = currentStyle with { IsUnderline = tagInfo.TagType == TagType.UnderlineOpen };
                        break;
                    case TagType.StrikeoutOpen:
                    case TagType.StrikeoutClose:
                        currentStyle = currentStyle with { IsStrikeout = tagInfo.TagType == TagType.StrikeoutOpen };
                        break;
                    // ASSA "{\r}": back to how the line started, whatever is open.
                    case TagType.Reset:
                        styleStack.Clear();
                        currentStyle = baseStyle;
                        break;
                    case TagType.FontOpen:
                        // Each attribute stands on its own: "<font size=..>" inside a
                        // "<font color=..>" keeps the colour, and vice versa.
                        styleStack.Push(currentStyle);
                        currentStyle = currentStyle with
                        {
                            Color = tagInfo.Color ?? currentStyle.Color,
                            FontName = tagInfo.FontName ?? currentStyle.FontName,
                            FontSize = tagInfo.FontSize ?? currentStyle.FontSize,
                        };
                        break;
                    case TagType.FontClose:
                        if (styleStack.Count > 0)
                        {
                            currentStyle = styleStack.Pop() with { IsUnderline = currentStyle.IsUnderline, IsStrikeout = currentStyle.IsStrikeout };
                        }
                        else
                        {
                            currentStyle = currentStyle with { Color = defaultFontColor, FontName = null, FontSize = null };
                        }

                        break;
                }

                currentPos = tagInfo.EndPosition;
            }
            else
            {
                // Not a tag we know (a literal "<", "<br>", ...). The text before it has already
                // been emitted above, so advancing by one made the next iteration find the same
                // bracket and emit that same text again, minus one leading character, until
                // currentPos caught up - "Wait < 5 minutes" rendered as "Wait ait it t   5 minutes".
                // Emit the bracket as text and move past it.
                segments.Add(currentStyle.ToSegment(text.Substring(nextTagPos, 1)));
                currentPos = nextTagPos + 1;
            }
        }

        // Filter out empty segments
        return segments.Where(s => !string.IsNullOrEmpty(s.Text)).ToList();
    }

    private static int FindNextTag(string text, int startPos)
    {
        var openBracket = text.IndexOf('<', startPos);
        return openBracket;
    }

    private static TagInfo? ParseTag(string text, int startPos, SKColor defaultFontColor)
    {
        if (startPos >= text.Length || text[startPos] != '<')
        {
            return null;
        }

        var endBracket = text.IndexOf('>', startPos);
        if (endBracket == -1)
        {
            return null;
        }

        var tagContent = text.Substring(startPos + 1, endBracket - startPos - 1);
        var endPosition = endBracket + 1;

        // Check for specific tags
        if (tagContent.Equals("i", StringComparison.OrdinalIgnoreCase))
        {
            return new TagInfo(TagType.ItalicOpen, endPosition);
        }

        if (tagContent.Equals("/i", StringComparison.OrdinalIgnoreCase))
        {
            return new TagInfo(TagType.ItalicClose, endPosition);
        }

        if (tagContent.Equals("b", StringComparison.OrdinalIgnoreCase))
        {
            return new TagInfo(TagType.BoldOpen, endPosition);
        }

        if (tagContent.Equals("/b", StringComparison.OrdinalIgnoreCase))
        {
            return new TagInfo(TagType.BoldClose, endPosition);
        }

        if (tagContent.Equals("u", StringComparison.OrdinalIgnoreCase))
        {
            return new TagInfo(TagType.UnderlineOpen, endPosition);
        }

        if (tagContent.Equals("/u", StringComparison.OrdinalIgnoreCase))
        {
            return new TagInfo(TagType.UnderlineClose, endPosition);
        }

        if (tagContent.Equals("s", StringComparison.OrdinalIgnoreCase))
        {
            return new TagInfo(TagType.StrikeoutOpen, endPosition);
        }

        if (tagContent.Equals("/s", StringComparison.OrdinalIgnoreCase))
        {
            return new TagInfo(TagType.StrikeoutClose, endPosition);
        }

        if (tagContent.Equals("r", StringComparison.OrdinalIgnoreCase))
        {
            return new TagInfo(TagType.Reset, endPosition);
        }

        if (tagContent.Equals("/font", StringComparison.OrdinalIgnoreCase))
        {
            return new TagInfo(TagType.FontClose, endPosition);
        }

        // "<font color=.. face=.. size=..>" - any of the three, in any order, quoted or not.
        if (tagContent.StartsWith("font", StringComparison.OrdinalIgnoreCase))
        {
            return new TagInfo(
                TagType.FontOpen,
                endPosition,
                ParseColorFromFontTag(tagContent, defaultFontColor),
                ParseFaceFromFontTag(tagContent),
                ParseSizeFromFontTag(tagContent));
        }

        return null;
    }

    // name="value", name='value' or a bare name=value ended by whitespace or the closing bracket
    private static readonly System.Text.RegularExpressions.Regex FontTagAttributeRegex = new(
        @"\b(?<name>color|face|size)\s*=\s*(?:""(?<dq>[^""]*)""|'(?<sq>[^']*)'|(?<bare>[^\s""'>]+))",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    private static string? GetFontTagAttribute(string tagContent, string name)
    {
        foreach (System.Text.RegularExpressions.Match match in FontTagAttributeRegex.Matches(tagContent))
        {
            if (!match.Groups["name"].Value.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = match.Groups["dq"].Success ? match.Groups["dq"].Value
                : match.Groups["sq"].Success ? match.Groups["sq"].Value
                : match.Groups["bare"].Value;
            return value.Trim();
        }

        return null;
    }

    /// <summary>The "face" attribute, or null when the tag has none (the segment keeps the current face).</summary>
    private static string? ParseFaceFromFontTag(string tagContent)
    {
        var face = GetFontTagAttribute(tagContent, "face");
        return string.IsNullOrWhiteSpace(face) ? null : face;
    }

    /// <summary>
    /// The "size" attribute as a font size in the renderer's own unit (the same one
    /// <see cref="ImageParameter.FontSize"/> uses - what SE4 did, and what libass does for a
    /// "&lt;font size&gt;" in an SRT), or null when the tag has none or it is not a number.
    /// </summary>
    private static float? ParseSizeFromFontTag(string tagContent)
    {
        var size = GetFontTagAttribute(tagContent, "size");
        if (string.IsNullOrWhiteSpace(size))
        {
            return null;
        }

        // "size=24px" / "size=24pt" - the unit is dropped, the number is used as is.
        var digits = size.TrimEnd();
        while (digits.Length > 0 && !char.IsDigit(digits[^1]) && digits[^1] != '.')
        {
            digits = digits[..^1];
        }

        return float.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : null;
    }

    /// <summary>The "color" attribute, or null when the tag has none (the segment keeps the current colour).</summary>
    private static SKColor? ParseColorFromFontTag(string tagContent, SKColor defaultFontColor)
    {
        var colorValue = GetFontTagAttribute(tagContent, "color");
        if (string.IsNullOrWhiteSpace(colorValue))
        {
            return null;
        }

        // Handle hex colors
        if (colorValue.StartsWith("#") && colorValue.Length == 7)
        {
            try
            {
                var hex = colorValue.Substring(1);
                var r = Convert.ToByte(hex.Substring(0, 2), 16);
                var g = Convert.ToByte(hex.Substring(2, 2), 16);
                var b = Convert.ToByte(hex.Substring(4, 2), 16);
                return new SKColor(r, g, b, defaultFontColor.Alpha);
            }
            catch
            {
                return defaultFontColor;
            }
        }

        // Handle named colors (basic set)
        // A colour tag only says which colour, never how transparent - a "{\\1a&H80&}" on the
        // line reached the default colour's alpha, so carry that over to the tag colours too.
        var named = colorValue.ToLowerInvariant() switch
        {
            "red" => SKColors.Red,
            "green" => SKColors.Green,
            "blue" => SKColors.Blue,
            "white" => SKColors.White,
            "black" => SKColors.Black,
            "yellow" => SKColors.Yellow,
            "orange" => SKColors.Orange,
            "purple" => SKColors.Purple,
            "pink" => SKColors.Pink,
            "gray" or "grey" => SKColors.Gray,
            _ => defaultFontColor
        };

        return named.WithAlpha(defaultFontColor.Alpha);
    }

    // Pre-handler: reverse only Latin letters and ASCII digits in RTL mode, leave tags/entities untouched
    private static string ReverseNumberAndLatinOnly(string input, bool isRightToLeft)
    {
        if (!isRightToLeft || string.IsNullOrEmpty(input))
        {
            return input;
        }

        // The pre-reverse exists only to cancel out SKShaper reversing the line, and HarfBuzz
        // reverses only when the line itself resolves right-to-left. A line with no RTL letter -
        // a song title, a credit, a bare number - resolves left-to-right, so pre-reversing it just
        // rendered it mirrored ("ABC" as "CBA", "123" as "321").
        if (!LanguageAutoDetect.ContainsRightToLeftLetter(input))
        {
            return input;
        }

        var sb = new System.Text.StringBuilder(input.Length);
        int i = 0;
        while (i < input.Length)
        {
            var c = input[i];

            // Preserve HTML-like tags: <...>
            if (c == '<')
            {
                int end = input.IndexOf('>', i);
                if (end == -1)
                {
                    sb.Append(input.AsSpan(i));
                    break;
                }
                sb.Append(input.AsSpan(i, end - i + 1));
                i = end + 1;
                continue;
            }

            // Preserve ASS/SSA override blocks: {\...}
            if (c == '{')
            {
                int end = input.IndexOf('}', i);
                if (end == -1)
                {
                    sb.Append(input.AsSpan(i));
                    break;
                }
                sb.Append(input.AsSpan(i, end - i + 1));
                i = end + 1;
                continue;
            }

            // Preserve HTML entities: &...;
            if (c == '&')
            {
                int end = input.IndexOf(';', i);
                if (end > i)
                {
                    sb.Append(input.AsSpan(i, end - i + 1));
                    i = end + 1;
                    continue;
                }
            }

            if (IsLatinLetterOrAsciiDigit(c))
            {
                int start = i;
                int j = i;
                while (j < input.Length && IsLatinLetterOrAsciiDigit(input[j]))
                {
                    j++;
                }
                // reverse slice [start, j)
                for (int k = j - 1; k >= start; k--)
                {
                    sb.Append(input[k]);
                }
                i = j;
                continue;
            }

            sb.Append(c);
            i++;
        }

        return sb.ToString();
    }

    private static bool IsLatinLetterOrAsciiDigit(char c)
    {
        if (c >= '0' && c <= '9')
        {
            return true; // ASCII digits only
        }

        if (!char.IsLetter(c))
        {
            return false;
        }

        // Basic Latin and Latin-1 Supplement and Latin Extended-A/B
        var code = (int)c;
        return (code >= 0x0041 && code <= 0x005A) || // A-Z
               (code >= 0x0061 && code <= 0x007A) || // a-z
               (code >= 0x00C0 && code <= 0x00FF) || // Latin-1 letters
               (code >= 0x0100 && code <= 0x024F);   // Latin Extended-A/B
    }

    /// <summary>
    /// A run of text with one look. <paramref name="FontName"/> and <paramref name="FontSize"/>
    /// are null unless a "&lt;font face=.. size=..&gt;" tag set them - the dialog font applies.
    /// </summary>
    record TextSegment(string Text, bool IsItalic, bool IsBold, SKColor Color, string? FontName = null, float? FontSize = null, bool IsUnderline = false, bool IsStrikeout = false);

    record TextStyle(bool IsItalic = false, bool IsBold = false, SKColor Color = default, string? FontName = null, float? FontSize = null, bool IsUnderline = false, bool IsStrikeout = false)
    {
        public SKColor Color { get; init; } = Color == default ? SKColors.Black : Color;

        public TextSegment ToSegment(string text) => new(text, IsItalic, IsBold, Color, FontName, FontSize, IsUnderline, IsStrikeout);
    }

    record TagInfo(TagType TagType, int EndPosition, SKColor? Color = null, string? FontName = null, float? FontSize = null);

    enum TagType
    {
        ItalicOpen,
        ItalicClose,
        BoldOpen,
        BoldClose,
        FontOpen,
        FontClose,
        UnderlineOpen,
        UnderlineClose,
        StrikeoutOpen,
        StrikeoutClose,
        Reset,
    }

}
