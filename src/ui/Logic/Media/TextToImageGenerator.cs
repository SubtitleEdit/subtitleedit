using SkiaSharp;
using System;
using System.Collections.Generic;
using Nikse.SubtitleEdit.Core.Common;

namespace Nikse.SubtitleEdit.Logic.Media;

public static class TextToImageGenerator
{
    public static SKBitmap GenerateImageWithPadding(
     string text,
     string fontName,
     float fontSize,
     bool isBold,
     SKColor textColor,
     SKColor outlineColor,
     SKColor shadowColor,
     SKColor backgroundColor,
     float outlineWidth,
     float shadowWidth,
     float cornerRadius = 1.0f, // Parameter for rounded corners
     int padding = 20,
     bool isItalic = false,
     bool isUnderline = false,
     bool isStrikeout = false,
     SKTypeface? typeface = null // e.g. an attached font that is not installed; owned by the caller
 )
    {
        outlineWidth *= 1.7f; // factor to match ASSA

        using var installedTypeface = typeface == null
            ? SKTypeface.FromFamilyName(fontName, isBold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, isItalic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright)
            : null;
        using var paint = new SKPaint
        {
            IsAntialias = true
        };

        using var font = new SKFont(typeface ?? installedTypeface, fontSize);
        if (typeface != null && isBold && !typeface.IsBold)
        {
            font.Embolden = true; // the given face has no bold weight, so fake it like libass does
        }

        if (isItalic)
        {
            font.SkewX = -0.25f; // synthetic slant so italic shows even when the font has no italic face
        }

        // MeasureText and GetTextPath are single-run APIs with no notion of a line break - a "\n"
        // became a .notdef glyph and every line was drawn side by side on one baseline. The Set
        // text dialog feeds this user text from a multi-line TextBox and writes the result straight
        // into a VobSub/Blu-ray subtitle, so a normal two-line caption came out as one long line.
        var lines = (text ?? string.Empty).SplitToLines();
        if (lines.Count == 0)
        {
            lines = new List<string> { string.Empty };
        }

        var lineBounds = new SKRect[lines.Count];
        var maxLineWidth = 0f;
        for (var i = 0; i < lines.Count; i++)
        {
            font.MeasureText(lines[i], out lineBounds[i], paint);
            maxLineWidth = Math.Max(maxLineWidth, lineBounds[i].Width);
        }

        var metrics = font.Metrics;
        var lineHeight = Math.Abs(metrics.Ascent) + Math.Abs(metrics.Descent);
        var lineStep = lineHeight + Math.Abs(metrics.Leading);

        var width = (int)(maxLineWidth + padding * 2 + outlineWidth * 2 + shadowWidth);
        var height = (int)(lineHeight + (lines.Count - 1) * lineStep + padding * 2 + outlineWidth * 2 + shadowWidth);

        var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(backgroundColor);

        var x = padding + outlineWidth;
        var firstBaseline = padding + outlineWidth + Math.Abs(metrics.Ascent);
        var y = firstBaseline;

        for (var i = 0; i < lines.Count; i++)
        {
            y = firstBaseline + i * lineStep;

            // Create a path for the line
            using var textPath = font.GetTextPath(lines[i], new SKPoint(x, y));

            // Draw shadow (includes both text and outline with rounded corners)
            if (shadowWidth > 0)
            {
                DrawTextWithRoundedOutline(x + shadowWidth, y + shadowWidth, shadowColor, shadowColor, textPath, x, y, cornerRadius, outlineWidth, paint, canvas);
            }

            // Draw main text with rounded outline
            DrawTextWithRoundedOutline(x, y, textColor, outlineColor, textPath, x, y, cornerRadius, outlineWidth, paint, canvas);

            DrawUnderlineAndStrikeout(canvas, font, textColor, x, y, lineBounds[i].Width, fontSize, isUnderline, isStrikeout);
        }

        return bitmap;
    }

    private static void DrawUnderlineAndStrikeout(SKCanvas canvas, SKFont font, SKColor color, float x, float baselineY, float textWidth, float fontSize, bool isUnderline, bool isStrikeout)
    {
        if (!isUnderline && !isStrikeout)
        {
            return;
        }

        var metrics = font.Metrics;
        using var linePaint = new SKPaint { Color = color, Style = SKPaintStyle.Fill, IsAntialias = true };

        if (isUnderline)
        {
            var thickness = metrics.UnderlineThickness ?? Math.Max(1f, fontSize / 14f);
            var position = metrics.UnderlinePosition ?? fontSize * 0.1f;
            canvas.DrawRect(x, baselineY + position, textWidth, thickness, linePaint);
        }

        if (isStrikeout)
        {
            var thickness = metrics.StrikeoutThickness ?? Math.Max(1f, fontSize / 14f);
            var position = metrics.StrikeoutPosition ?? -fontSize * 0.3f;
            canvas.DrawRect(x, baselineY + position, textWidth, thickness, linePaint);
        }
    }

    internal static void DrawPreviewBackground(SKCanvas canvas, int width, int height, int backgroundIndex)
    {
        if (backgroundIndex == 2)
        {
            canvas.Clear(new SKColor(232, 233, 236));
        }
        else if (backgroundIndex == 1)
        {
            const int cell = 24;
            canvas.Clear(new SKColor(70, 70, 70));
            using var paint = new SKPaint { Color = new SKColor(100, 100, 100) };
            for (var y = 0; y < height; y += cell)
            {
                for (var x = (y / cell) % 2 * cell; x < width; x += cell * 2)
                {
                    canvas.DrawRect(x, y, cell, cell, paint);
                }
            }
        }
        else
        {
            canvas.Clear(new SKColor(40, 40, 40));
            using var border = new SKPaint { Color = new SKColor(90, 90, 90), Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
            canvas.DrawRect(1, 1, width - 2, height - 2, border);
        }
    }

    /// <summary>
    /// Places a generated text bitmap onto a video-frame-proportioned canvas, positioned by the
    /// CEA/ASSA numpad alignment (1-9) and the margins, so the preview reflects the style layout.
    /// </summary>
    public static SKBitmap ComposeOnPreviewFrame(SKBitmap textBitmap, int alignment, int marginLeft, int marginRight, int marginVertical, int backgroundIndex = 0)
    {
        var frameWidth = Math.Max(640, textBitmap.Width + 160);
        var frameHeight = Math.Max((int)Math.Round(frameWidth * 9.0 / 16.0), textBitmap.Height + 60);

        var frame = new SKBitmap(frameWidth, frameHeight);
        using var canvas = new SKCanvas(frame);
        DrawPreviewBackground(canvas, frameWidth, frameHeight, backgroundIndex);

        // numpad alignment: 1/4/7 left, 2/5/8 center, 3/6/9 right; 1/2/3 bottom, 4/5/6 middle, 7/8/9 top
        var isLeft = alignment == 1 || alignment == 4 || alignment == 7;
        var isRight = alignment == 3 || alignment == 6 || alignment == 9;
        var isTop = alignment >= 7;
        var isMiddle = alignment >= 4 && alignment <= 6;

        float x;
        if (isLeft)
        {
            x = marginLeft;
        }
        else if (isRight)
        {
            x = frameWidth - textBitmap.Width - marginRight;
        }
        else
        {
            x = (frameWidth - textBitmap.Width) / 2f;
        }

        float yy;
        if (isTop)
        {
            yy = marginVertical;
        }
        else if (isMiddle)
        {
            yy = (frameHeight - textBitmap.Height) / 2f;
        }
        else
        {
            yy = frameHeight - textBitmap.Height - marginVertical;
        }

        x = Math.Max(0, Math.Min(x, frameWidth - textBitmap.Width));
        yy = Math.Max(0, Math.Min(yy, frameHeight - textBitmap.Height));

        canvas.DrawBitmap(textBitmap, x, yy);
        return frame;
    }

    private static void DrawTextWithRoundedOutline(float xPos, float yPos, SKColor fillColor, SKColor strokeColor, SKPath textPath, float x, float y, float cornerRadius, float outlineWidth, SKPaint paint, SKCanvas canvas)
    {
        // Translate the path to the current position
        using var translatedPath = new SKPath();
        textPath.Transform(SKMatrix.CreateTranslation(xPos - x, yPos - y), translatedPath);

        // Set the path effect for rounded corners
        using var pathEffect = SKPathEffect.CreateCorner(cornerRadius);

        // Draw the outline
        if (outlineWidth > 0)
        {
            paint.Color = strokeColor;
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = outlineWidth;
            paint.PathEffect = pathEffect; // Apply rounded corners to the paint
            canvas.DrawPath(translatedPath, paint);
        }

        // Draw the fill
        paint.Color = fillColor;
        paint.Style = SKPaintStyle.Fill;
        paint.PathEffect = null; // Remove path effect for the fill
        canvas.DrawPath(translatedPath, paint);
    }

    public static SKBitmap AddShadowToBitmap(SKBitmap originalBitmap, int shadowWidth, SKColor shadowColor)
    {
        var offset = 2;

        // Calculate new dimensions
        var newWidth = originalBitmap.Width + shadowWidth + offset;
        var newHeight = originalBitmap.Height + shadowWidth + offset;

        // Create a new bitmap with increased size
        using var surface = SKSurface.Create(new SKImageInfo(newWidth, newHeight));
        var canvas = surface.Canvas;

        // Clear the canvas with transparent color
        canvas.Clear(SKColors.Transparent);

        // Draw the shadow
        using (var paint = new SKPaint
        {
            Color = shadowColor,
            Style = SKPaintStyle.Fill
        })
        {
            // Draw bottom shadow
            canvas.DrawRect(0 + offset, originalBitmap.Height, newWidth, shadowWidth, paint);

            // Draw right shadow
            canvas.DrawRect(originalBitmap.Width, 0 + offset, shadowWidth + offset, originalBitmap.Height, paint);
        }

        // Draw the original bitmap
        canvas.DrawBitmap(originalBitmap, 0, 0);

        // Create a new bitmap from the surface
        using (var image = surface.Snapshot())
        {
            return SKBitmap.FromImage(image);
        }
    }
}
