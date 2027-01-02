using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.ContainerFormats.MaterialExchangeFormat;
using SkiaSharp;
using Nikse.SubtitleEdit.UiLogic.Export;

namespace SeConv.Core;

/// <summary>
/// Renders text subtitles into image-based output formats (Blu-Ray sup, DVD sup, VobSub,
/// BDN-XML, IMSC image, DOST, FCP, D-Cinema, images-with-time-code, WebVTT thumbnails). Each paragraph is
/// rendered to an SKBitmap via <see cref="ImageRenderer.GenerateBitmap"/> and fed through
/// the format-specific <see cref="IExportHandler"/>.
/// </summary>
internal static class ImageOutputWriter
{
    public const string DCinemaSmpte2014PngMxfName = "D-Cinema SMPTE 2014/png MXF";

    public static IExportHandler? TryCreateHandler(string normalizedFormat)
    {
        var n = normalizedFormat.Trim();
        return n switch
        {
            var x when x.Equals("Blu-ray sup", StringComparison.OrdinalIgnoreCase) || x.Equals("BluRaySup", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerBluRaySup(),
            // SP-wrapped DVD subpictures, the .sup that DVD authoring and ripping tools use.
            var x when x.Equals("DVD sup", StringComparison.OrdinalIgnoreCase) || x.Equals("DvdSup", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerDvdSup(),
            var x when x.Equals("VobSub", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerVobSub(),
            var x when x.Equals("BDN-XML", StringComparison.OrdinalIgnoreCase) || x.Equals("BdnXml", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerBdnXml(),
            // Same output, but with 8-bit palette-indexed PNGs - what Blu-ray authoring
            // tools expect (issue #13452).
            var x when x.Equals("BDN-XML 8-bit", StringComparison.OrdinalIgnoreCase) || x.Equals("BdnXml8Bit", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerBdnXml(true),
            // IMSC 1.1 image profile: one .ttml with each cue's PNG embedded as base64.
            var x when x.Equals("IMSC image", StringComparison.OrdinalIgnoreCase) || x.Equals("ImscImage", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerImscImage(),
            var x when x.Equals("DOST/image", StringComparison.OrdinalIgnoreCase) || x.Equals("Dost", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerDost(),
            var x when x.Equals("FCP/image", StringComparison.OrdinalIgnoreCase) || x.Equals("FcpImage", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerFcp(),
            var x when x.Equals("D-Cinema interop/png", StringComparison.OrdinalIgnoreCase) || x.Equals("DCinemaInterop", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerDCinemaInteropPng(),
            var x when x.Equals("D-Cinema SMPTE 2014/png", StringComparison.OrdinalIgnoreCase) || x.Equals("DCinemaSmpte2014", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerDCinemaSmpte2014Png(),
            // The same images and XML as one SMPTE ST 429-5 track file - the subtitle asset of a SMPTE DCP.
            var x when x.Equals(DCinemaSmpte2014PngMxfName, StringComparison.OrdinalIgnoreCase) || x.Equals("DCinemaSmpte2014PngMxf", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerDCinemaSmpte2014Mxf(),
            var x when x.Equals("Images with time codes in file name", StringComparison.OrdinalIgnoreCase) || x.Equals("ImagesWithTimeCodes", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerImagesWithTimeCode(),
            // WebVTT thumbnail bundle: a directory of numbered PNG sprites plus an
            // index.vtt that references each by start/end time. The handler treats
            // the output path as a folder (creates it, writes PNGs + index.vtt
            // inside), so e.g. `seconv movie.srt webvttthumbnail` produces
            // `movie.vtt/0001.png`, `0002.png`, ..., `index.vtt`.
            var x when x.Equals("WebVTT Thumbnail", StringComparison.OrdinalIgnoreCase) || x.Equals("WebVttThumbnail", StringComparison.OrdinalIgnoreCase)
                => new ExportHandlerWebVttThumbnail(),
            _ => null,
        };
    }

    public static void Write(Subtitle subtitle, string filePath, IExportHandler handler, ConversionOptions options)
    {
        if (subtitle.Paragraphs.Count == 0)
        {
            throw new InvalidOperationException("No paragraphs to render.");
        }

        WriteStaged(handler, filePath, path => WriteRendered(subtitle, path, handler, options));
    }

    private static void WriteRendered(Subtitle subtitle, string filePath, IExportHandler handler, ConversionOptions options)
    {

        var (screenWidth, screenHeight) = options.Resolution ?? (1920, 1080);
        ApplyReelDuration(handler, options);

        // "{\pos(x,y)}" is in the script's own resolution, the export canvas may be another one.
        var (scriptWidth, scriptHeight) = ExportTextTags.GetScriptResolution(subtitle.Header);

        // ASSA/SSA input - a header with styles - is drawn with each line's own style unless
        // --no-assa-styles.
        var assaStyles = options.ImageStyle.UseAssaStyles ? ExportAssaStyles.FromHeader(subtitle.Header) : null;
        if (assaStyles != null)
        {
            (scriptWidth, scriptHeight) = assaStyles.ScriptResolution;
        }

        // Pre-render header with the first paragraph as a representative
        var firstParam = BuildParameter(subtitle.Paragraphs[0], 0, screenWidth, screenHeight, scriptHeight, options, assaStyles);
        firstParam.Bitmap = ImageRenderer.GenerateBitmap(firstParam);
        handler.WriteHeader(filePath, firstParam);
        firstParam.Bitmap?.Dispose();

        // Written in time order, not in the order of the lines: an ASSA script is often grouped
        // by what the author worked on, and a Blu-ray sup written in that order jumps back in
        // time - a decoder drops what comes after the timeline has passed it (issue #16714).
        // OrderBy is stable, so lines starting together keep their order. The index is the
        // position in the file: the Blu-ray composition numbers count up with it.
        var paragraphs = subtitle.Paragraphs.OrderBy(p => p.StartTime.TotalMilliseconds).ToList();
        var apply3D = Stereo3DImage.IsModeSupported(handler.ExportImageType);
        for (var i = 0; i < paragraphs.Count; i++)
        {
            CliCancellation.ThrowIfCancellationRequested();
            var p = paragraphs[i];
            var ip = BuildParameter(p, i, screenWidth, screenHeight, scriptHeight, options, assaStyles);
            ip.Bitmap = ImageRenderer.GenerateBitmap(ip);
            // Needs the rendered size, so it cannot happen in BuildParameter.
            ExportTextTags.ApplyPositionTag(ip, p.Text, scriptWidth, scriptHeight);
            if (apply3D)
            {
                // Last: each eye's copy goes where the flat subtitle ended up.
                Stereo3DImage.Apply(ip);
            }

            handler.CreateParagraph(ip);
            handler.WriteParagraph(ip);
            ip.Bitmap?.Dispose();
        }
        handler.WriteFooter();
    }

    /// <summary>
    /// The single-file binary outputs (Blu-ray sup, DVD sup, VobSub .sub + .idx) are written to a
    /// temp file and renamed into place when complete, like the text formats: a failed or
    /// Ctrl+C'd export no longer leaves a truncated file over the old output, and the handler's
    /// file is closed on failure. Folder-style outputs (BDN-XML, PNG sets, ...) write directly.
    /// </summary>
    private static void WriteStaged(IExportHandler handler, string filePath, Action<string> write)
    {
        string[]? companions = handler.ExportImageType switch
        {
            ExportImageType.BluRaySup or ExportImageType.DvdSup => [],
            ExportImageType.VobSub => [".idx"],
            _ => null,
        };

        if (companions is null || handler is not IDisposable disposable)
        {
            write(filePath);
            return;
        }

        AtomicFileWriter.WriteViaTempPath(filePath, path =>
        {
            try
            {
                write(path);
            }
            catch
            {
                disposable.Dispose();
                throw;
            }
        }, companions);
    }

    /// <summary>
    /// --reel-duration for the D-Cinema MXF track: hh:mm:ss:ff at the output frame rate.
    /// </summary>
    private static void ApplyReelDuration(IExportHandler handler, ConversionOptions options)
    {
        if (handler is not ExportHandlerDCinemaSmpte2014Mxf mxf || string.IsNullOrWhiteSpace(options.ReelDuration))
        {
            return;
        }

        var frameRate = (int)Math.Round(options.TargetFps ?? options.Fps ?? 25.0, MidpointRounding.AwayFromZero);
        if (!TimedTextMxfWriter.TryParseTimeCode(options.ReelDuration, frameRate, out var frames))
        {
            throw new InvalidOperationException($"--reel-duration must be hh:mm:ss:ff, not '{options.ReelDuration}'.");
        }

        // A time code is a frame count already - converting it to seconds at the integer rate and
        // back at the real (e.g. 23.976) rate would shrink it.
        mxf.ReelFrames = frames;
    }

    /// <summary>
    /// Image-to-image variant: write a sequence of pre-rendered bitmaps (Blu-Ray .sup,
    /// VobSub, MKV PGS, DVB-sub) into <paramref name="handler"/> without going through
    /// <see cref="ImageRenderer"/>. Source dimensions baked into each
    /// <see cref="BitmapSubtitleLoader.BitmapSubtitleItem"/> override
    /// <see cref="ConversionOptions.Resolution"/> when present, so e.g. a 1920x1080
    /// Blu-Ray sup re-exports as 1920x1080 BDN-XML even if the CLI's default
    /// <c>--resolution</c> is something else.
    /// </summary>
    public static void WritePreservedBitmaps(
        IReadOnlyList<BitmapSubtitleLoader.BitmapSubtitleItem> items,
        string filePath,
        IExportHandler handler,
        ConversionOptions options)
    {
        if (items.Count == 0)
        {
            throw new InvalidOperationException("No bitmaps to write.");
        }

        WriteStaged(handler, filePath, path => WritePreserved(items, path, handler, options));
    }

    private static void WritePreserved(
        IReadOnlyList<BitmapSubtitleLoader.BitmapSubtitleItem> items,
        string filePath,
        IExportHandler handler,
        ConversionOptions options)
    {
        var (defaultWidth, defaultHeight) = options.Resolution ?? (1920, 1080);

        var first = items[0];
        var firstParam = BuildPreservedParameter(first, 0, defaultWidth, defaultHeight, options);
        ApplyReelDuration(handler, options);
        handler.WriteHeader(filePath, firstParam);

        var apply3D = Stereo3DImage.IsModeSupported(handler.ExportImageType);
        for (var i = 0; i < items.Count; i++)
        {
            CliCancellation.ThrowIfCancellationRequested();
            var item = items[i];
            var ip = BuildPreservedParameter(item, i, defaultWidth, defaultHeight, options);
            if (apply3D)
            {
                // A 2D Blu-ray/DVB/VobSub track made into a 3D one - from where the source put it.
                Stereo3DImage.Apply(ip, disposeSource: false);
            }

            handler.CreateParagraph(ip);
            handler.WriteParagraph(ip);
            // We do NOT dispose item.Bitmap here — ownership stays with BitmapSubtitleItem;
            // the caller disposes the whole list when done. Disposing twice would crash.
            // A 3D image made above is ours, though.
            if (!ReferenceEquals(ip.Bitmap, item.Bitmap))
            {
                ip.Bitmap.Dispose();
            }
        }
        handler.WriteFooter();
    }

    /// <summary>
    /// SE4's transport-stream "override original X/Y position": replace one or both axes of the
    /// source position with the spot <see cref="ImageExportStyle.Alignment"/> and the margins
    /// would put the bitmap at. An axis that is not overridden keeps the source value; when
    /// there is no usable source position, that axis is placed by alignment as well.
    /// </summary>
    internal static SKPointI? ApplyPositionOverride(SKPointI? sourcePosition, SKBitmap bitmap, int screenWidth, int screenHeight, ImageExportStyle style)
    {
        if (!style.OverridePositionX && !style.OverridePositionY)
        {
            return sourcePosition;
        }

        var leftRightMargin = style.LeftRightMargin ?? (int)(screenWidth * 0.05);
        var bottomTopMargin = style.BottomTopMargin ?? (int)(screenHeight * 0.05);

        var alignedX = style.Alignment switch
        {
            ExportAlignment.TopLeft or ExportAlignment.MiddleLeft or ExportAlignment.BottomLeft => leftRightMargin,
            ExportAlignment.TopRight or ExportAlignment.MiddleRight or ExportAlignment.BottomRight => screenWidth - leftRightMargin - bitmap.Width,
            _ => (screenWidth - bitmap.Width) / 2,
        };
        var alignedY = style.Alignment switch
        {
            ExportAlignment.TopLeft or ExportAlignment.TopCenter or ExportAlignment.TopRight => bottomTopMargin,
            ExportAlignment.MiddleLeft or ExportAlignment.MiddleCenter or ExportAlignment.MiddleRight => (screenHeight - bitmap.Height) / 2,
            _ => screenHeight - bottomTopMargin - bitmap.Height,
        };

        var x = style.OverridePositionX || sourcePosition is null ? alignedX : sourcePosition.Value.X;
        var y = style.OverridePositionY || sourcePosition is null ? alignedY : sourcePosition.Value.Y;
        return new SKPointI(Math.Max(0, x), Math.Max(0, y));
    }

    private static ImageParameter BuildPreservedParameter(
        BitmapSubtitleLoader.BitmapSubtitleItem item,
        int index,
        int defaultWidth,
        int defaultHeight,
        ConversionOptions options)
    {
        var screenWidth = item.ScreenWidth ?? defaultWidth;
        var screenHeight = item.ScreenHeight ?? defaultHeight;

        // The source's own position, in the frame the bitmap came from - kept as-is because
        // the item's screen size travels with it. Handlers ignore a position outside the
        // frame and fall back to the alignment below, so an unusable one costs nothing.
        var position = item.Position;
        if (position is { } p &&
            (p.X < 0 || p.X >= screenWidth || p.Y < 0 || p.Y >= screenHeight))
        {
            position = null;
        }

        var style = options.ImageStyle;
        position = ApplyPositionOverride(position, item.Bitmap, screenWidth, screenHeight, style);
        return new ImageParameter
        {
            Index = index,
            Text = string.Empty,
            Bitmap = item.Bitmap,
            StartTime = item.StartTime.TimeSpan,
            EndTime = item.EndTime.TimeSpan,
            Alignment = style.Alignment,
            OverridePosition = position,
            ContentAlignment = style.ContentAlignment,
            // Font/colour fields are still required by the ImageParameter contract even
            // though no rendering happens — handlers read them for metadata in some
            // formats (e.g. FCP XML). Mirror BuildParameter's resolved style.
            FontName = style.FontName,
            FontSize = style.FontSize,
            FontColor = style.FontColor,
            IsBold = style.IsBold,
            OutlineColor = style.OutlineColor,
            OutlineWidth = style.OutlineWidth,
            ShadowColor = style.ShadowColor,
            ShadowWidth = style.ShadowWidth,
            BackgroundColor = style.BackgroundColor,
            BackgroundCornerRadius = style.BackgroundCornerRadius,
            LineSpacingPercent = style.LineSpacingPercent,
            ScreenWidth = screenWidth,
            ScreenHeight = screenHeight,
            BottomTopMargin = style.BottomTopMargin ?? (int)(screenHeight * 0.05),
            LeftRightMargin = style.LeftRightMargin ?? (int)(screenWidth * 0.05),
            PaddingLeftRight = 0,
            PaddingTopBottom = 0,
            FramesPerSecond = options.TargetFps ?? options.Fps ?? 25.0,
            IsRightToLeft = false,
            IsForced = item.IsForced,
            IsFullFrame = style.IsFullFrame,
            FullFrameBackgroundColor = style.FullFrameBackgroundColor,
            Mode3D = style.Mode3D,
            Depth3D = style.Depth3D,
            Plane3D = style.Plane3D,
            Error = string.Empty,
        };
    }

    private static ImageParameter BuildParameter(Paragraph p, int index, int screenWidth, int screenHeight, int scriptHeight, ConversionOptions options, ExportAssaStyles? assaStyles = null)
    {
        var style = options.ImageStyle;

        // "{\an8}" & co. position the single paragraph; --alignment is only the fallback for
        // untagged lines. Without this the tag was rendered as literal text at the bottom of
        // the frame (issue #13025) - as were "{\i1}", "{\b1}" and "{\c&H..&}", which
        // ToRenderableText turns into the HTML tags the renderer understands.
        var text = p.Text ?? string.Empty;
        var imageParameter = new ImageParameter
        {
            Index = index,
            Text = ExportTextTags.ToRenderableText(text, assaStyles, p.Extra),
            StartTime = p.StartTime.TimeSpan,
            EndTime = p.EndTime.TimeSpan,
            Alignment = ExportTextTags.GetAlignment(text, style.Alignment),
            ContentAlignment = style.ContentAlignment,
            FontName = style.FontName,
            FontSize = style.FontSize,
            FontColor = style.FontColor,
            IsBold = style.IsBold,
            OutlineColor = style.OutlineColor,
            OutlineWidth = style.OutlineWidth,
            ShadowColor = style.ShadowColor,
            ShadowWidth = style.ShadowWidth,
            BackgroundColor = style.BackgroundColor,
            BackgroundCornerRadius = style.BackgroundCornerRadius,
            BoxType = style.EffectiveBoxType,
            BoxPaddingLeft = style.BoxPaddingLeft,
            BoxPaddingRight = style.BoxPaddingRight,
            BoxPaddingTop = style.BoxPaddingTop,
            BoxPaddingBottom = style.BoxPaddingBottom,
            LineSpacingPercent = style.LineSpacingPercent,
            ScreenWidth = screenWidth,
            ScreenHeight = screenHeight,
            BottomTopMargin = style.BottomTopMargin ?? (int)(screenHeight * 0.05),
            LeftRightMargin = style.LeftRightMargin ?? (int)(screenWidth * 0.05),
            PaddingLeftRight = 0,
            PaddingTopBottom = 0,
            FramesPerSecond = options.TargetFps ?? options.Fps ?? 25.0,
            IsRightToLeft = false,
            IsForced = false,
            // "Full frame" pads the cropped bitmap out to the video frame - only the FCP and
            // Blu-Ray sup handlers act on it, the rest ignore it (SubtitleConverter warns).
            IsFullFrame = style.IsFullFrame,
            FullFrameBackgroundColor = style.FullFrameBackgroundColor,
            Mode3D = style.Mode3D,
            Depth3D = style.Depth3D,
            Plane3D = style.Plane3D,
            Error = string.Empty,
        };

        // The line's own style first, so the override tags below win over it.
        assaStyles?.Apply(imageParameter, p.Extra, text, p.Margin.Left, p.Margin.Right, p.Margin.Vertical);

        // "{\3c..}"/"{\4c..}"/"{\bord..}"/"{\shad..}", "{\fad(..)}" and "{\alpha&H..&}"
        // change what is drawn, so they have to be read before the bitmap is rendered -
        // overrides first, the transparencies fade whatever colours are on the parameter.
        ExportTextTags.ApplyStyleOverrideTags(imageParameter, text, scriptHeight);
        ExportTextTags.ApplyTransparencyTags(imageParameter, text);

        return imageParameter;
    }
}
