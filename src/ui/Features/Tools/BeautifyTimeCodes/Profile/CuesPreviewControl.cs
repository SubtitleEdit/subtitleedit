using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Globalization;

namespace Nikse.SubtitleEdit.Features.Tools.BeautifyTimeCodes.Profile;

/// <summary>
/// Lightweight custom-drawn preview: gray bg, two paragraph blocks straddling a
/// center shot-change line, with red/green zones overlaid. Mirrors the SE4
/// <c>CuesPreviewView</c> appearance pixel-for-pixel.
/// </summary>
public sealed class CuesPreviewControl : Control
{
    private const double WindowSeconds = 3.0;

    private double _frameRate = 25.0;
    private string _previewText = string.Empty;
    private int _leftGap;
    private int _leftRedZone = 7;
    private int _leftGreenZone = 12;
    private int _rightGap;
    private int _rightRedZone = 7;
    private int _rightGreenZone = 12;

    // Render() is called on every NUD change; cache the brushes / typeface
    // once instead of allocating fresh ones each draw.
    private static readonly IBrush BackgroundBrush = new ImmutableSolidColorBrush(Color.FromRgb(168, 168, 168));
    private static readonly IBrush GreenBrush = new ImmutableSolidColorBrush(Color.FromRgb(0, 110, 0));
    private static readonly IBrush RedBrush = new ImmutableSolidColorBrush(Color.FromRgb(178, 34, 34));
    private static readonly IBrush ParagraphBrush = new ImmutableSolidColorBrush(Color.FromArgb(180, 0, 0, 0));
    private static readonly IBrush TextBrush = new ImmutableSolidColorBrush(Colors.White);
    private static readonly IBrush ShotChangeBrush = new ImmutableSolidColorBrush(Color.FromRgb(152, 251, 152));
    private static readonly Typeface LabelTypeface = new Typeface(FontFamily.Default);

    public double FrameRate { get => _frameRate; set { _frameRate = value; InvalidateVisual(); } }
    public string PreviewText { get => _previewText; set { _previewText = value; InvalidateVisual(); } }
    public int LeftGap { get => _leftGap; set { _leftGap = value; InvalidateVisual(); } }
    public int LeftRedZone { get => _leftRedZone; set { _leftRedZone = value; InvalidateVisual(); } }
    public int LeftGreenZone { get => _leftGreenZone; set { _leftGreenZone = value; InvalidateVisual(); } }
    public int RightGap { get => _rightGap; set { _rightGap = value; InvalidateVisual(); } }
    public int RightRedZone { get => _rightRedZone; set { _rightRedZone = value; InvalidateVisual(); } }
    public int RightGreenZone { get => _rightGreenZone; set { _rightGreenZone = value; InvalidateVisual(); } }

    public CuesPreviewControl()
    {
        MinHeight = 70;
        Height = 70;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        ClipToBounds = true;

        // Custom-drawn control with no automation peer of its own; give it a name so
        // screen readers announce it instead of an unlabeled element (issue #11553).
        AutomationProperties.SetName(this, Se.Language.General.Preview);
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0 || _frameRate <= 0)
        {
            return;
        }

        var rect = new Rect(0, 0, w, h);
        using var _ = context.PushClip(rect);

        // Background (gap area) — lighter than the dark-mode window background so paragraph blocks stand out
        context.FillRectangle(BackgroundBrush, rect);

        var pxPerFrame = w / (SubtitleFormat.GetTimeCodeFrameRate(_frameRate) * WindowSeconds);
        var center = w / 2.0;

        // Green zones
        if (_leftGreenZone > 0)
        {
            var width = _leftGreenZone * pxPerFrame;
            context.FillRectangle(GreenBrush, new Rect(center - width, 0, width, h));
        }
        if (_rightGreenZone > 0)
        {
            context.FillRectangle(GreenBrush, new Rect(center, 0, _rightGreenZone * pxPerFrame, h));
        }

        // Red zones (drawn on top of green)
        if (_leftRedZone > 0)
        {
            var width = _leftRedZone * pxPerFrame;
            context.FillRectangle(RedBrush, new Rect(center - width, 0, width, h));
        }
        if (_rightRedZone > 0)
        {
            context.FillRectangle(RedBrush, new Rect(center, 0, _rightRedZone * pxPerFrame, h));
        }

        // Paragraph blocks (semi-transparent black) — left ends before gap, right starts after gap
        var leftEnd = center - _leftGap * pxPerFrame;
        var rightStart = center + _rightGap * pxPerFrame;
        if (leftEnd > 0)
        {
            context.FillRectangle(ParagraphBrush, new Rect(0, 0, leftEnd, h));
        }
        if (rightStart < w)
        {
            context.FillRectangle(ParagraphBrush, new Rect(rightStart, 0, w - rightStart, h));
        }

        // Subtitle labels (only when the paragraph has enough room)
        if (_leftGap <= 12 && leftEnd > 40)
        {
            DrawLabel(context, LabelTypeface, TextBrush, 4, 4, leftEnd - 8, h - 8, 1000, GetLeftOutCueMs());
        }
        if (_rightGap <= 12 && (w - rightStart) > 40)
        {
            DrawLabel(context, LabelTypeface, TextBrush, rightStart + 4, 4, w - rightStart - 8, h - 8, GetRightInCueMs(), 5000);
        }

        // Shot change line — pale green, 3px
        context.FillRectangle(ShotChangeBrush, new Rect(center - 1.5, 0, 3, h));
    }

    private double GetLeftOutCueMs() => 3000 - _leftGap * (1000.0 / SubtitleFormat.GetTimeCodeFrameRate(_frameRate));
    private double GetRightInCueMs() => 3000 + _rightGap * (1000.0 / SubtitleFormat.GetTimeCodeFrameRate(_frameRate));

    private void DrawLabel(DrawingContext context, Typeface typeface, IBrush brush,
        double x, double y, double maxW, double maxH, double startMs, double endMs)
    {
        if (maxW <= 0 || maxH <= 0)
        {
            return;
        }

        var label = $"{FormatTimeCode(startMs)} --> {FormatTimeCode(endMs)}\n{_previewText}";
        var ft = new FormattedText(
            label,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            11,
            brush)
        {
            MaxTextWidth = maxW,
            MaxTextHeight = maxH,
            TextAlignment = TextAlignment.Left,
        };

        using var _ = context.PushClip(new Rect(x, y, maxW, maxH));
        context.DrawText(ft, new Point(x, y));
    }

    private static string FormatTimeCode(double totalMs)
    {
        var ts = TimeSpan.FromMilliseconds(totalMs);
        return $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2},{ts.Milliseconds:D3}";
    }
}
