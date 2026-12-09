using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Nikse.SubtitleEdit.Logic;

/// <summary>
/// Keeps italic right to left text from being clipped at the start of its lines (#17531).
///
/// Fonts rarely have a real italic for Arabic script, so italic Persian/Arabic/Hebrew is a
/// synthesized oblique: the glyphs are slanted to the right, while layout still measures their
/// upright advance widths. In left to right text the slant runs into the free space after the
/// line, but a right to left line starts at the right edge, so the top of the first glyph sticks
/// out past the text block - which clips to its bounds and cuts off e.g. a leading alef.
///
/// Gives such a text block padding on its start side (the right, for right to left) wide
/// enough for the slant.
/// </summary>
public static class RtlItalicOverhang
{
    // Skia slants synthetic italic by a quarter of the height; the tallest glyphs reach about
    // one em above the baseline.
    private const double SlantFactor = 0.25;

    public static void Attach(TextBlock textBlock)
    {
        Update(textBlock);
        textBlock.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.InlinesProperty ||
                e.Property == Visual.FlowDirectionProperty ||
                e.Property == TextBlock.FontSizeProperty ||
                e.Property == TextBlock.FontStyleProperty)
            {
                Update(textBlock);
            }
        };
    }

    private static void Update(TextBlock textBlock)
    {
        var padding = GetStartPadding(textBlock.FlowDirection, textBlock.FontSize, HasItalic(textBlock));

        // TextBlock padding is not mirrored by the flow direction: the start of a right to left
        // line is the physical right.
        var thickness = new Thickness(0, 0, padding, 0);
        if (textBlock.Padding != thickness)
        {
            textBlock.Padding = thickness;
        }
    }

    internal static double GetStartPadding(FlowDirection flowDirection, double fontSize, bool hasItalic)
    {
        if (flowDirection != FlowDirection.RightToLeft || !hasItalic || double.IsNaN(fontSize) || fontSize <= 0)
        {
            return 0;
        }

        return Math.Ceiling(fontSize * SlantFactor);
    }

    private static bool HasItalic(TextBlock textBlock)
    {
        if (textBlock.FontStyle != FontStyle.Normal)
        {
            return true;
        }

        return textBlock.Inlines != null && HasItalic(textBlock.Inlines);
    }

    private static bool HasItalic(InlineCollection inlines)
    {
        foreach (var inline in inlines)
        {
            if (inline.FontStyle != FontStyle.Normal)
            {
                return true;
            }

            if (inline is Span span && HasItalic(span.Inlines))
            {
                return true;
            }
        }

        return false;
    }
}
