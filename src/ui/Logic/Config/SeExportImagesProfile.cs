using Nikse.SubtitleEdit.Features.Video.BurnIn;
using Nikse.SubtitleEdit.UiLogic.Export;
using SkiaSharp;
using System;

namespace Nikse.SubtitleEdit.Logic.Config;

public class SeExportImagesProfile
{
    public string ProfileName { get; set; } = "Default";
    public ExportAlignment Alignment { get; set; }
    public ExportContentAlignment ContentAlignment { get; set; }
    public string Text { get; set; }
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public int Index { get; set; }
    public string FontColor { get; set; }
    public string FontName { get; set; }
    public float FontSize { get; set; }
    public bool IsBold { get; set; }

    /// <summary>
    /// Right-to-left text (Arabic, Persian, Hebrew): numbers and Latin runs are kept in reading
    /// order. Saved so batch convert, which renders from this profile, honors it (#16831).
    /// </summary>
    public bool IsRightToLeft { get; set; }
    public string OutlineColor { get; set; }
    public double OutlineWidth { get; set; }
    public string ShadowColor { get; set; }
    public double ShadowWidth { get; set; }
    public string BackgroundColor { get; set; }
    public double BackgroundCornerRadius { get; set; }
    public int ScreenWidth { get; set; }
    public int ScreenHeight { get; set; }

    /// <summary>
    /// Sample (pixel) aspect ratio like "64:45" for PAL 16:9 (see <see cref="ExportPixelAspect"/>);
    /// empty for square pixels.
    /// </summary>
    public string PixelAspect { get; set; } = string.Empty;
    public int BottomTopMargin { get; set; }
    public int LeftRightMargin { get; set; }
    public string OverridePosition { get; set; }
    public string Error { get; set; }
    public bool IsForced { get; set; }
    public bool CropTransparentPixels { get; set; }
    public bool IsFullFrame { get; set; }
    public string FullFrameBackgroundColor { get; set; }
    public Export3DMode Mode3D { get; set; }
    public int Depth3D { get; set; }
    public double FramesPerSecond { get; set; }
    public int PaddingLeftRight { get; set; }
    public int PaddingTopBottom { get; set; }
    public int LineSpacingPercent { get; set; }
    public FontBoxType BoxType { get; set; }

    /// <summary>Blu-ray sup for HDR video: BT.2020 + ST 2084 PQ palette.</summary>
    public bool IsHdrPalette { get; set; }

    /// <summary>The luminance of white in the HDR palette. 203 is the graphics white of BT.2408.</summary>
    public int HdrWhiteNits { get; set; } = 203;

    /// <summary>Name of the <see cref="TextEffectPreset"/>; empty = classic rendering.</summary>
    public string TextEffect { get; set; } = string.Empty;

    public bool TextEffectEnabled { get; set; }
    public int TextEffectStrength { get; set; } = 100;
    public int TextEffectLetterSpacing { get; set; }
    public int TextEffectArcBend { get; set; }
    public int TextEffectWave { get; set; }

    public int BoxPaddingLeft { get; set; }
    public int BoxPaddingRight { get; set; }
    public int BoxPaddingTop { get; set; }
    public int BoxPaddingBottom { get; set; }

    public SeExportImagesProfile()
    {
        ProfileName = "Default";
        Alignment = ExportAlignment.BottomCenter;
        Text = string.Empty;
        FontColor = SKColors.White.ToHex(true);
        FontName = string.Empty;
        FontSize = 26;
        OutlineColor = SKColors.Black.ToHex(true);
        OutlineWidth = 2;
        ShadowColor = SKColors.Black.ToHex(true);
        ShadowWidth = 2;
        BackgroundColor = new SKColor(0, 0, 0, 180).ToHex(true);
        // Transparent: a full frame image should only pad the subtitle out to the frame size,
        // so it can go on a track above the video.
        FullFrameBackgroundColor = SKColors.Transparent.ToHex(true);
        BackgroundCornerRadius = 0;
        ScreenWidth = 1920;
        ScreenHeight = 1080;
        BottomTopMargin = 10;
        LeftRightMargin = 10;
        Error = string.Empty;
        FramesPerSecond = 25;
        OverridePosition = string.Empty;
        LineSpacingPercent = 0;
        BoxType = FontBoxType.None;
        PaddingLeftRight = 2;
        PaddingTopBottom = 2;
        BoxPaddingLeft = 5;
        BoxPaddingRight = 5;
        BoxPaddingTop = 3;
        BoxPaddingBottom = 3;
    }

    public override string ToString()
    {
        return ProfileName;
    }
}