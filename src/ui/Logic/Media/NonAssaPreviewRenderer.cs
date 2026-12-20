using Nikse.SubtitleEdit.Core.Common;
using SkiaSharp;
using System.IO;

namespace Nikse.SubtitleEdit.Logic.Media;

/// <summary>
/// Renders a single-frame libass preview via ffmpeg (lavfi transparent color + subtitles filter),
/// so the style preview matches the generated video exactly (font metrics, spacing, boxes).
/// </summary>
public static class NonAssaPreviewRenderer
{
    public static SKBitmap? Render(Subtitle subtitle, int width, int height)
    {
        var fileName = FfmpegGenerator.GetScreenShotWithSubtitle(subtitle, width, height);
        if (fileName == null)
        {
            return null;
        }

        try
        {
            return SKBitmap.Decode(fileName);
        }
        finally
        {
            try
            {
                File.Delete(fileName);
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
    }
}
