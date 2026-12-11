using Avalonia.Media;
using System;
using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Logic;

/// <summary>
/// Decides whether an authored color (an ASSA <c>\c</c> value, an HTML <c>color</c>) can be seen
/// at all against the active theme background. Shared by the subtitle grid, which uses it for the
/// colored subtitle text, and by both syntax highlighters, which paint a color tag's value in the
/// color it names - white <c>&amp;HFFFFFF&amp;</c> on a white theme vanished (#17542).
/// </summary>
internal static class ColorLegibility
{
    // Below this WCAG contrast ratio a color is treated as unusable against the background
    // (pure white on white is 1.0; white on the default dark background is ~17).
    //
    // 1.3 caught colors that were perfectly legible: on the mid-grey theme in #13929 a speaker's
    // #5C1FF4 sits at 1.268 and lost its color, while the three other speakers in the same file
    // kept theirs. The cases this guard exists for are far lower - a color matching the
    // background exactly is 1.0, and the #232323-on-dark case from #13824 is 1.06-1.15 - so the
    // threshold can come down without letting any of them back in.
    internal const double MinimumVisibleContrast = 1.2;

    /// <summary>
    /// Test hook: the background normally follows the active theme, which headless unit tests do
    /// not set up consistently.
    /// </summary>
    internal static Func<Color>? BackgroundOverride { get; set; }

    internal static Color GetBackgroundColor()
    {
        var backgroundOverride = BackgroundOverride;
        if (backgroundOverride != null)
        {
            return backgroundOverride();
        }

        // Not just white for "not dark": SE also ships the Classic (gray) and Pastel
        // (lavender) light themes, and contrast has to be measured against the real
        // background. Also swallows a malformed DarkModeBackgroundColor rather than
        // letting it throw out of a renderer.
        return UiTheme.GetThemeBackgroundColor();
    }

    // Visibility verdicts memoized per (color, background): the same few authored colors repeat
    // down a whole file and this runs per tag per repaint. Keyed on the background too so a
    // theme switch cannot serve stale verdicts; capped and dropped wholesale because the colors
    // are arbitrary user data.
    private static readonly Dictionary<(Color Foreground, Color Background), bool> VisibilityCache = new();
    private const int VisibilityCacheLimit = 256;
    private static readonly object VisibilityCacheLock = new();

    /// <summary>
    /// Whether an authored color is readable at all against the current theme background.
    /// </summary>
    internal static bool IsVisible(Color color)
    {
        var background = GetBackgroundColor();
        var key = (color, background);
        lock (VisibilityCacheLock)
        {
            if (VisibilityCache.TryGetValue(key, out var cached))
            {
                return cached;
            }
        }

        var luminance = RelativeLuminance(CompositeOver(color, background));
        var visible = ContrastRatio(luminance, RelativeLuminance(background)) >= MinimumVisibleContrast;
        lock (VisibilityCacheLock)
        {
            if (VisibilityCache.Count >= VisibilityCacheLimit)
            {
                VisibilityCache.Clear();
            }

            VisibilityCache[key] = visible;
        }

        return visible;
    }

    /// <summary>
    /// The candidate with the best contrast against the theme background, or null when even the
    /// best would be near-invisible. On equal contrast the later candidate wins.
    /// </summary>
    internal static Color? PickMostVisible(ReadOnlySpan<Color> candidates)
    {
        var background = GetBackgroundColor();
        var backgroundLuminance = RelativeLuminance(background);

        Color? best = null;
        var bestContrast = 0.0;
        foreach (var candidate in candidates)
        {
            var luminance = RelativeLuminance(CompositeOver(candidate, background));
            var contrast = ContrastRatio(luminance, backgroundLuminance);
            if (contrast >= bestContrast)
            {
                best = candidate;
                bestContrast = contrast;
            }
        }

        return bestContrast >= MinimumVisibleContrast ? best : null;
    }

    // WCAG AA for normal text. Below this the theme's own text color is swapped for black or
    // white on a colored grid cell.
    internal const double MinimumTextContrast = 4.5;

    /// <summary>
    /// The text color to use on a cell filled with <paramref name="fill"/> (painted over
    /// <paramref name="background"/>), or null when <paramref name="themeForeground"/> is already
    /// readable on it. The error color is one setting for every theme, so a solid dark color
    /// chosen under a dark theme left black text on dark navy in the light themes (#17584).
    /// </summary>
    internal static Color? GetReadableForeground(Color fill, Color background, Color themeForeground, double minimumContrast = MinimumTextContrast)
    {
        if (fill.A == 0)
        {
            return null;
        }

        // The grid's text is not always opaque (#E4000000 in the Fluent light themes), so it is
        // measured as drawn over the fill.
        var fillColor = CompositeOver(fill, background);
        var fillLuminance = RelativeLuminance(fillColor);
        if (ContrastRatio(fillLuminance, RelativeLuminance(CompositeOver(themeForeground, fillColor))) >= minimumContrast)
        {
            return null;
        }

        // Black against luminance L is (L + 0.05) / 0.05, white is 1.05 / (L + 0.05).
        return ContrastRatio(fillLuminance, 0) >= ContrastRatio(fillLuminance, 1)
            ? Colors.Black
            : Colors.White;
    }

    /// <summary>
    /// Composites a (possibly semi-transparent) color over the given background.
    /// </summary>
    internal static Color CompositeOver(Color color, Color background)
    {
        if (color.A == byte.MaxValue)
        {
            return color;
        }

        var alpha = color.A / 255.0;
        return Color.FromRgb(
            (byte)Math.Round(color.R * alpha + background.R * (1 - alpha)),
            (byte)Math.Round(color.G * alpha + background.G * (1 - alpha)),
            (byte)Math.Round(color.B * alpha + background.B * (1 - alpha)));
    }

    /// <summary>
    /// WCAG relative luminance (0 = black, 1 = white).
    /// </summary>
    private static double RelativeLuminance(Color color)
    {
        return 0.2126 * Linearize(color.R) + 0.7152 * Linearize(color.G) + 0.0722 * Linearize(color.B);

        static double Linearize(byte value)
        {
            var channel = value / 255.0;
            return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }
    }

    /// <summary>
    /// WCAG contrast ratio between two relative luminances (1 = identical, 21 = black/white).
    /// </summary>
    private static double ContrastRatio(double luminance1, double luminance2)
    {
        var lighter = Math.Max(luminance1, luminance2);
        var darker = Math.Min(luminance1, luminance2);
        return (lighter + 0.05) / (darker + 0.05);
    }
}
