using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.Common;
using SkiaSharp;

namespace Nikse.SubtitleEdit.UiLogic.Export;

public class ImageParameter
{
    public ExportAlignment Alignment { get; set; }
    public ExportContentAlignment ContentAlignment { get; set; }
    public int PaddingLeftRight { get; set; }
    public int PaddingTopBottom { get; set; }
    public SKBitmap Bitmap { get; set; }
    public string Text { get; set; }
    public string TwoLetterLanguageCode { get; set; } = string.Empty;
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public int Index { get; set; }
    public SKColor FontColor { get; set; }
    public string FontName { get; set; }
    public float FontSize { get; set; }
    public bool IsBold { get; set; }

    /// <summary>
    /// Italic, underline and strikeout for the whole line, as an ASSA style sets them: the text
    /// starts out that way, a "&lt;/i&gt;" (ASSA "{\i0}") can still turn them off, and a reset
    /// (ASSA "{\r}") comes back to them.
    /// </summary>
    public bool IsItalic { get; set; }

    public bool IsUnderline { get; set; }

    public bool IsStrikeout { get; set; }
    public SKColor OutlineColor { get; set; }
    public double OutlineWidth { get; set; }
    public SKColor ShadowColor { get; set; }
    public double ShadowWidth { get; set; }
    public SKColor BackgroundColor { get; set; }
    public double BackgroundCornerRadius { get; set; }
    public int LineSpacingPercent { get; set; }
    public byte[] Buffer { get; set; }
    public int ScreenWidth { get; set; }
    public int ScreenHeight { get; set; }

    /// <summary>
    /// Sample (pixel) aspect ratio of the target frame, see <see cref="ExportPixelAspect"/>.
    /// 1 is square pixels; e.g. 64/45 for PAL 16:9 squeezes the subtitle to 45/64 of its width.
    /// </summary>
    public double PixelAspectRatio { get; set; } = 1;

    public int BottomTopMargin { get; set; }
    public int LeftRightMargin { get; set; }
    public SKPointI? OverridePosition { get; set; }
    public string Error { get; set; }
    public bool IsForced { get; set; }
    public bool CropTransparentPixels { get; set; }

    // Resolve the original anchor before changing the bitmap size. The trimmed PNG's
    // top-left then moves by exactly the transparent columns and rows removed.
    public void ApplyTransparentCrop()
    {
        if (!CropTransparentPixels)
        {
            return;
        }

        var position = FullFrameImage.GetPosition(this, Bitmap.Width, Bitmap.Height);
        var trim = Bitmap.TrimTransparentPixels();
        Bitmap.Dispose();
        Bitmap = trim.TrimmedBitmap;
        OverridePosition = new SKPointI(position.X + trim.Left, position.Y + trim.Top);
    }

    public bool IsFullFrame { get; set; }

    /// <summary>
    /// Background of the frame-sized image made when <see cref="IsFullFrame"/> is set. Separate
    /// from <see cref="BackgroundColor"/>, which is the colour of the box behind the text.
    /// Transparent by default, so a full frame image only pads the subtitle out to the frame.
    /// </summary>
    public SKColor FullFrameBackgroundColor { get; set; } = SKColors.Transparent;

    /// <summary>
    /// Draw the subtitle for a 3D video, once per eye - see <see cref="Stereo3DImage.Apply"/>.
    /// </summary>
    public Export3DMode Mode3D { get; set; }

    /// <summary>
    /// Pixels each eye's copy is moved apart in a 3D image: positive brings the subtitle out of
    /// the screen, negative pushes it back. D-Cinema writes it as the image's Z-position instead.
    /// </summary>
    public int Depth3D { get; set; }

    /// <summary>
    /// The 3D Blu-ray's depth for every frame. When set, each subtitle gets the depth of the frames
    /// it is shown on, and <see cref="Depth3D"/> is only used where the 3D-Plane has none.
    /// </summary>
    public Stereo3DPlane? Plane3D { get; set; }

    /// <summary>
    /// Transparency of the whole rendered subtitle, 0-100, from an ASSA "{\alpha&amp;H80&amp;}"
    /// tag (see <see cref="ExportTextTags.ApplyTransparencyTags"/>). 100 - fully opaque - unless
    /// the text asks for less.
    /// </summary>
    public int AlphaPercent { get; set; } = 100;

    /// <summary>
    /// The "{\fad(..)}"/"{\fade(..)}" curve of the subtitle, or null when it has no fade tag.
    /// Only used by the Blu-ray sup writer, which can fade with palette updates; the other
    /// image formats have no way to animate a subtitle and ignore it.
    /// </summary>
    public List<ExportFadeKeyframe>? FadeKeyframes { get; set; }

    /// <summary>
    /// Blu-ray sup: write an HDR palette (BT.2020 + ST 2084 PQ) with white at this luminance.
    /// 0 is the usual BT.709 palette.
    /// </summary>
    public int HdrWhiteNits { get; set; }

    public double FramesPerSecond { get; set; }
    public bool IsRightToLeft { get; set; } = false;
    public ExportBoxType BoxType { get; set; } = ExportBoxType.None;
    public int BoxPaddingLeft { get; set; } = 0;
    public int BoxPaddingRight { get; set; } = 0;
    public int BoxPaddingTop { get; set; } = 0;
    public int BoxPaddingBottom { get; set; } = 0;

    /// <summary>
    /// Advanced text formatting (gradient fills, multiple outlines, soft shadows, glow, 3D
    /// extrude, bevel). Null renders through the classic fill/outline/shadow path; when set,
    /// <see cref="OutlineWidth"/> and <see cref="ShadowWidth"/> are ignored - the effects
    /// describe the whole look.
    /// </summary>
    public TextEffects? TextEffects { get; set; }

    /// <summary>
    /// Multiplier for the sizes in "&lt;font size=..&gt;" tags. 1 for SRT-like input, where the
    /// size is in the same unit as <see cref="FontSize"/>. ASSA "{\fs..}" is in the script's
    /// resolution, so <see cref="ExportTextTags.ApplyStyleOverrideTags"/> sets this to
    /// ScreenHeight / PlayResY (discussion #14476).
    /// </summary>
    public float TagFontSizeScale { get; set; } = 1f;

    /// <summary>
    /// Pixels between glyphs from an ASSA "{\fsp..}" tag, already scaled to the canvas, or null
    /// when the line has none. Set by <see cref="ExportTextTags.ApplyStyleOverrideTags"/>; wins
    /// over the letter spacing of <see cref="TextEffects"/>.
    /// </summary>
    public float? TagLetterSpacing { get; set; }

    /// <summary>
    /// Edge softness (blur sigma in pixels) from ASSA "{\blur..}"/"{\be..}" tags, already scaled
    /// to the canvas, or null when the line has none. Set by
    /// <see cref="ExportTextTags.ApplyStyleOverrideTags"/>; wins over the edge blur of
    /// <see cref="TextEffects"/>.
    /// </summary>
    public float? TagBlur { get; set; }

    /// <summary>
    /// Horizontal glyph scale in percent from an ASSA "{\fscx..}" tag; 100 is unscaled. Set by
    /// <see cref="ExportTextTags.ApplyStyleOverrideTags"/>.
    /// </summary>
    public float TagScaleX { get; set; } = 100f;

    /// <summary>
    /// Vertical glyph scale in percent from an ASSA "{\fscy..}" tag; 100 is unscaled. The line
    /// height follows it, like in libass. Set by <see cref="ExportTextTags.ApplyStyleOverrideTags"/>.
    /// </summary>
    public float TagScaleY { get; set; } = 100f;

    /// <summary>
    /// Rotation in degrees from an ASSA "{\frz..}"/"{\fr..}" tag, counter-clockwise like in ASSA;
    /// 0 is none. The finished bitmap turns around its centre. Set by
    /// <see cref="ExportTextTags.ApplyStyleOverrideTags"/>.
    /// </summary>
    public float TagRotation { get; set; }

    public ImageParameter()
    {
        Bitmap = new SKBitmap(1, 1, true);
        Text = string.Empty;
        FontName = string.Empty;
        Buffer = [];
        Error = string.Empty;
    }

    /// <summary>
    /// <see cref="OverridePosition"/> - the bitmap's top left corner - in the shape the VobSub
    /// and DVD sup writers take it. They range check it themselves and fall back to
    /// <see cref="Alignment"/> when it falls outside the frame.
    /// </summary>
    public SKPoint? OverridePositionPoint =>
        OverridePosition.HasValue ? new SKPoint(OverridePosition.Value.X, OverridePosition.Value.Y) : null;

    /// <summary>
    /// <see cref="ContentAlignment"/> with <see cref="ExportContentAlignment.FromAlignment"/>
    /// resolved against <see cref="Alignment"/> - the alignment the "{\anX}" tag of the line
    /// already put on the parameter. Left/right placed subtitles then get left/right justified
    /// lines instead of the one justification picked for the whole export (issue #14202).
    /// </summary>
    public ExportContentAlignment ResolvedContentAlignment => ContentAlignment switch
    {
        ExportContentAlignment.LeftDialogOnly => IsDialog() ? ExportContentAlignment.Left : ExportContentAlignment.Center,
        ExportContentAlignment.FromAlignment => Alignment switch
        {
            ExportAlignment.TopLeft or ExportAlignment.MiddleLeft or ExportAlignment.BottomLeft
                => ExportContentAlignment.Left,
            ExportAlignment.TopRight or ExportAlignment.MiddleRight or ExportAlignment.BottomRight
                => ExportContentAlignment.Right,
            _ => ExportContentAlignment.Center,
        },
        _ => ContentAlignment,
    };

    private bool IsDialog()
    {
        if (string.IsNullOrEmpty(Text))
        {
            return false;
        }

        var lines = Utilities.RemoveUnneededSpaces(Text, TwoLetterLanguageCode).SplitToLines();
        var helper = new DialogSplitMerge { TwoLetterLanguageCode = TwoLetterLanguageCode };
        // SE 4.x also recognized two lines with speaker labels instead of dialog dashes.
        return helper.IsDialog(lines) ||
               (lines.Count == 2 && lines[0].HasSentenceEnding() && HasSpeakerLabel(lines[0]) && HasSpeakerLabel(lines[1]));
    }

    private static bool HasSpeakerLabel(string line)
    {
        var text = HtmlUtil.RemoveHtmlTags(line, true).Trim();
        var colon = text.IndexOf(':');
        if (colon <= 0 || colon == text.Length - 1)
        {
            return false;
        }

        // Exclude times, ratios and URL schemes even when preceded by words.
        return !(char.IsDigit(text[colon - 1]) && char.IsDigit(text[colon + 1])) &&
               !text.AsSpan(colon + 1).StartsWith("//", StringComparison.Ordinal) &&
               text[..colon].Any(char.IsLetter);
    }

    public BluRayContentAlignment BluRayContentAlignment => Alignment switch
    {
        ExportAlignment.TopLeft => BluRayContentAlignment.TopLeft,
        ExportAlignment.TopCenter => BluRayContentAlignment.TopCenter,
        ExportAlignment.TopRight => BluRayContentAlignment.TopRight,
        ExportAlignment.MiddleLeft => BluRayContentAlignment.MiddleLeft,
        ExportAlignment.MiddleCenter => BluRayContentAlignment.MiddleCenter,
        ExportAlignment.MiddleRight => BluRayContentAlignment.MiddleRight,
        ExportAlignment.BottomLeft => BluRayContentAlignment.BottomLeft,
        ExportAlignment.BottomCenter => BluRayContentAlignment.BottomCenter,
        ExportAlignment.BottomRight => BluRayContentAlignment.BottomRight,
        _ => BluRayContentAlignment.BottomCenter,
    };
}
