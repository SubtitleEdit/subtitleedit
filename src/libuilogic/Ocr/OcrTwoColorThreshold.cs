namespace Nikse.SubtitleEdit.UiLogic.Ocr;

/// <summary>
/// Picks the brightness threshold (sum of R+G+B) for <see cref="NikseBitmap2.MakeTwoColor(int)"/>
/// before matching. The usual 200 keeps a white or yellow fill and drops a black outline, but a
/// grey drop shadow ("3D" subtitles) sums to 190-290 and fuses with the letters, so whole words
/// came out as "*". When a large share of what 200 would keep is mid-grey that Otsu's method
/// puts on the dark side, use Otsu's threshold instead. Normal subtitles keep 200: there only
/// anti-aliased edge pixels fall in that band (under 10% on real discs, against over 30% for
/// shadowed text), and a higher threshold would thin the glyphs compared to the database.
/// </summary>
public static class OcrTwoColorThreshold
{
    public const int Default = 200;
    private const double ShadowShare = 0.2;

    public static int Get(NikseBitmap2 bitmap)
    {
        var data = bitmap.GetPixelData();
        var whiteOnTransparent = true;
        var brightPixels = 0;
        var primaryPixels = 0;
        var histogram = new double[766];
        for (var i = 0; i + 3 < data.Length; i += 4)
        {
            var alpha = data[i + 3];
            if (alpha == 0)
            {
                continue;
            }

            var brightness = data[i] + data[i + 1] + data[i + 2];
            histogram[brightness] += alpha / 255.0;
            if (brightness >= Default)
            {
                brightPixels++;
                if (brightness < 330 && brightness - Math.Max(data[i], Math.Max(data[i + 1], data[i + 2])) < 40)
                {
                    primaryPixels++;
                }
            }

            // Skia stores premultiplied white as (alpha, alpha, alpha). Its
            // translucent edges can form a large grey peak without a shadow.
            if (alpha >= 32 && brightness < 3 * alpha - 6)
            {
                whiteOnTransparent = false;
            }
        }

        if (whiteOnTransparent)
        {
            return Default;
        }

        // Pure red, green or blue has only one bright channel. A cutoff
        // of 200 removes most of the anti-aliasing and breaks thin strokes.
        // Lower the threshold only for predominantly saturated text.
        if (primaryPixels > brightPixels * 0.8)
        {
            return Default / 2;
        }

        var otsu = GetOtsuThreshold(histogram);
        if (otsu <= Default)
        {
            return GetPaletteThreshold(histogram, Default);
        }

        double kept = 0;
        double shadow = 0;
        for (var i = Default; i < histogram.Length; i++)
        {
            kept += histogram[i];
            if (i < otsu)
            {
                shadow += histogram[i];
            }
        }

        if (kept == 0 || shadow / kept <= ShadowShare)
        {
            return Default;
        }

        // A sparse half-bright edge in a DVD palette can carry entire strokes.
        // Keep it when it accounts for at most a quarter of the visible ink.
        if (otsu > 350 && shadow <= kept / 4 && primaryPixels == 0)
        {
            return GetPaletteThreshold(histogram, otsu);
        }

        // Otsu can mistake a colored speaker for a shadow beside white
        // text. Keep the colored line and its less intense edge pixels.
        return primaryPixels > brightPixels * ShadowShare ? Default / 2 : otsu;
    }

    // A three-tone DVD palette can have more grey outline than ink.
    // Otsu may separate the black background alone, joining adjacent letters.
    // Only drop the middle tone when it dominates a distinct bright fill.
    private static int GetPaletteThreshold(double[] histogram, int fallback)
    {
        Span<int> levels = stackalloc int[3];
        var count = 0;
        for (var i = 0; i < histogram.Length; i++)
        {
            if (histogram[i] > 0)
            {
                if (count == levels.Length)
                {
                    return fallback;
                }

                levels[count++] = i;
            }
        }

        if (count != 3 || levels[0] >= Default || levels[1] < Default)
        {
            return fallback;
        }

        var middle = levels[1];
        var fill = levels[2];
        if (fallback > Default)
        {
            return fill >= 700 && middle * 2 >= fill ? Default : fallback;
        }

        return fill - middle >= 100 && histogram[middle] > histogram[fill] * 1.1 ? middle + 1 : Default;
    }

    private static int GetOtsuThreshold(double[] histogram)
    {
        double total = 0;
        double sumAll = 0;
        for (var i = 0; i < histogram.Length; i++)
        {
            total += histogram[i];
            sumAll += i * histogram[i];
        }

        double weightBackground = 0;
        double sumBackground = 0;
        var bestVariance = -1.0;
        var threshold = Default;
        for (var i = 0; i < histogram.Length; i++)
        {
            weightBackground += histogram[i];
            if (weightBackground == 0)
            {
                continue;
            }

            var weightForeground = total - weightBackground;
            if (weightForeground <= 0)
            {
                break;
            }

            sumBackground += i * histogram[i];
            var meanBackground = sumBackground / weightBackground;
            var meanForeground = (sumAll - sumBackground) / weightForeground;
            var variance = weightBackground * weightForeground * (meanBackground - meanForeground) * (meanBackground - meanForeground);
            if (variance > bestVariance)
            {
                bestVariance = variance;
                threshold = i + 1;
            }
        }

        return threshold;
    }
}
