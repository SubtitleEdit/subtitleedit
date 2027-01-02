using Avalonia;
using Avalonia.Media;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Nikse.SubtitleEdit.Controls.AudioVisualizerControl;

/// <summary>
/// <see cref="AudioVisualizer"/> that paints with SkiaSharp directly instead of
/// recording Avalonia geometry and text.
/// <para>
/// Everything except drawing is inherited - hit testing, dragging, snapping, events - so it is a
/// drop-in replacement. <see cref="Render"/> only copies the view state into a
/// <see cref="SkiaWaveformFrame"/> on the UI thread (no per-pixel work, no geometry, no text
/// shaping) and hands it to a custom draw operation; <see cref="SkiaWaveformRenderer"/> then
/// builds and rasterizes the whole scene on the render thread.
/// </para>
/// <para>
/// Differences from the classic renderer: the waveform is sampled per device pixel (sharper on
/// high DPI screens) and takes the real min/max of all peaks under a column when zoomed out
/// instead of interpolating one sample; the fancy style is a gradient filled envelope with a
/// continuous amplitude color and glow; the spectrogram is drawn straight from its tiles with
/// sub-pixel scrolling instead of being copied into a new bitmap every frame.
/// </para>
/// <para>
/// The background, grid and waveform are cached together in an offscreen layer anchored to a 256
/// device pixel block, so scrolling inside that block is a blit (see SkiaWaveformRenderer). The
/// cursor, the paragraphs and the classic style's selection are drawn over it on every frame.
/// </para>
/// Turned on by the waveform setting "Use Skia renderer"
/// (<see cref="SeWaveform.UseSkiaRenderer"/>); the control to build is chosen in InitWaveform.
/// </summary>
public class SkiaAudioVisualizer : AudioVisualizer
{
    public static bool UseSkiaRenderer => Se.Settings.Waveform.UseSkiaRenderer;

    private readonly SkiaWaveformRenderer _renderer = new();
    private readonly ConcurrentQueue<SkiaWaveformFrame> _framePool = new();

    private readonly Dictionary<int, string> _numberLabels = new(512);

    // The selected paragraphs inside the view, probed once per visible paragraph - a set, because
    // with "select all" on a large subtitle a list lookup is millions of compares per frame.
    private readonly HashSet<SubtitleLineViewModel> _selectedInView = new();
    private readonly Dictionary<long, string> _timeLabels = new(256);
    private double _timeLabelsVideoOffsetMs = double.NaN;
    private double _timeLabelsFrameNumbersFrameRate;
    private VariableFrameGrid? _timeLabelsGrid;

    private string? _textColorSource;
    private SKColor _textColor = SKColors.White;
    private string? _originalTextColorSource;
    private SKColor _originalTextColor = SKColors.White;
    private string? _fontNameSource;
    private string _fontName = string.Empty;

    private SpectrogramData2? _spectrogramSource;
    private readonly Dictionary<int, SKImage> _spectrogramImages = new();

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _renderer.ReleaseLayerCache();
    }

    public override void Render(DrawingContext context)
    {
        // The shared empty view paints the theme tile underneath the grid and hint buttons.
        if (WavePeaks == null)
        {
            base.Render(context);
            return;
        }

        var drawOperation = CreateDrawOperation();
        if (drawOperation != null)
        {
            context.Custom(drawOperation);
        }

        RaiseRendered();
    }

    internal override void DrawTracksPlayhead(DrawingContext context, double x, Size size, bool isOnShotChange)
    {
        // Compared as a float, like the renderer does for the waveform's own cursor.
        if ((float)x < 0 || (float)x >= (float)size.Width)
        {
            return;
        }

        context.Custom(new SkiaPlayheadDrawOperation(new Rect(size), (float)x, ToSkColor(WaveformCursorColor, SKColors.Cyan), isOnShotChange));
    }

    /// <summary>
    /// The UI-thread half of a frame: snapshots the view into a draw operation. Disposing the
    /// operation (the compositor does it when the next frame replaces it) returns its frame to the pool.
    /// </summary>
    internal SkiaWaveformDrawOperation? CreateDrawOperation()
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        if (!_framePool.TryDequeue(out var frame))
        {
            frame = new SkiaWaveformFrame(BookmarkColors.Count);
        }

        FillFrame(frame, width, height);
        return new SkiaWaveformDrawOperation(new Rect(0, 0, width, height), frame, _renderer, _framePool);
    }

    private void FillFrame(SkiaWaveformFrame f, double width, double height)
    {
        var peaks = WavePeaks;
        var settings = Se.Settings;

        f.Width = (float)width;
        f.Height = (float)height;
        f.Peaks = peaks is { IsPlaceholder: true } ? null : peaks; // a placeholder only sets the time scale
        f.SampleRate = peaks?.SampleRate ?? 0;
        f.HighestPeak = Math.Max(1, peaks?.HighestPeak ?? 1);
        // Sampled once per frame on the UI thread, so the cursor, all scrolling layers and the
        // timeline tracks share a timestamp.
        var playhead = GetFramePlayhead();
        f.StartSeconds = playhead.StartPositionSeconds;
        f.ZoomFactor = ZoomFactor;
        f.VerticalZoomFactor = VerticalZoomFactor;
        f.EndSeconds = f.PixelsPerSecond > 0 ? f.StartSeconds + width / f.PixelsPerSecond : f.StartSeconds;
        f.DisplayMode = GetDisplayMode();
        f.DrawStyle = WaveformDrawStyle;
        f.WaveformHeight = f.DisplayMode == WaveformDisplayMode.WaveformAndSpectrogram
            ? (float)(height * WaveformHeightPercentage / 100.0)
            : f.Height;

        // The color properties have no default; the dialogs that never set them get the same
        // fallbacks the classic renderer's initial pens use.
        f.BackgroundColor = ToSkColor(WaveformBackgroundColor, new SKColor(70, 70, 70, 90));
        f.WaveformColor = ToSkColor(WaveformColor, new SKColor(144, 238, 144, 150));
        f.SelectedColor = ToSkColor(WaveformSelectedColor, new SKColor(254, 10, 10, 210));
        f.FancyHighColor = ToSkColor(WaveformFancyHighColor, SKColors.Orange);
        f.CursorColor = ToSkColor(WaveformCursorColor, SKColors.Cyan);
        f.ShotChangeColor = ToSkColor(WaveformShotChangeColor, SKColors.AntiqueWhite);
        f.GridColor = ToSkColor(WaveformGridColor, new SKColor(169, 169, 169, 90));
        f.ParagraphLeftColor = ToSkColor(WaveformParagraphLeftColor, new SKColor(0, 255, 0, 60));
        f.ParagraphRightColor = ToSkColor(WaveformParagraphRightColor, new SKColor(255, 0, 0, 100));
        f.ParagraphBackgroundColor = ToSkColor(ParagraphBackground, SKColors.Transparent);
        f.ParagraphSelectedBackgroundColor = ToSkColor(ParagraphSelectedBackground, SKColors.Transparent);
        f.TextColor = GetTextColor(WaveformColors.CurrentTextHex);
        var originalTextHex = settings.Waveform.WaveformOriginalTextColor;
        f.OriginalTextColor = string.IsNullOrEmpty(originalTextHex) ? f.TextColor : GetOriginalTextColor(originalTextHex);
        for (var i = 0; i < f.BookmarkColors.Length; i++)
        {
            f.BookmarkColors[i] = ToSkColor(BookmarkColors.Get(i), SKColors.Orange);
        }

        f.FontName = GetFontName(settings.Appearance.FontName);
        f.FontSize = (float)settings.Waveform.WaveformTextFontSize;
        f.FontBold = settings.Waveform.WaveformTextFontBold;
        f.UnwrapText = settings.Waveform.WaveformUnwrapText;
        f.BlurText = BlurText;
        f.EditOriginal = EditOriginalTimeCodes;

        f.DrawGridLines = DrawGridLines;
        f.FrameMode = settings.General.UseFrameMode;
        f.FrameRate = SubtitleFormat.GetTimeCodeFrameRate(settings.General.CurrentFrameRate);
        f.FrameGridOffsetSeconds = FrameGridOffsetSeconds;
        f.ExactGrid = ExactFrameGrid;

        f.IsFocused = IsFocused;
        f.HintButtons.Clear();
        foreach (var button in GetHintButtons())
        {
            var r = button.Rect;
            f.HintButtons.Add(new SkiaHintButton(button.Text, new SKRect((float)r.Left, (float)r.Top, (float)r.Right, (float)r.Bottom), button.IsHovered));
        }

        if (f.SampleRate == 0)
        {
            return;
        }

        AddTimeLabels(f, settings.General.CurrentVideoOffsetInMs);
        AddSelectedRanges(f);
        AddParagraphs(f, settings.Waveform.WaveformShowNumberAndDuration, settings.Waveform.WaveformShowCps);
        AddOriginalSubtitleCues(f);
        AddShotChanges(f);
        AddChapters(f);
        AddSpectrogram(f);

        f.CursorSeconds = playhead.PositionSeconds;
        f.CursorOnShotChange = f.CursorSeconds >= 0 && GetShotChangeIndex(f.CursorSeconds) >= 0;

        var newSelection = NewSelectionParagraph;
        if (newSelection != null)
        {
            f.HasNewSelection = true;
            f.NewSelectionStartSeconds = newSelection.StartTime.TotalSeconds;
            f.NewSelectionEndSeconds = newSelection.EndTime.TotalSeconds;
            var durationMs = (newSelection.EndTime - newSelection.StartTime).TotalMilliseconds;
            f.NewSelectionLabel = durationMs >= 10 ? FormatSelectionDuration(newSelection.StartTime, newSelection.EndTime) : null;
        }
    }

    private void AddTimeLabels(SkiaWaveformFrame f, double videoOffsetMs)
    {
        // Labels are formatted here (GetDisplayTime reads settings) and cached per whole second,
        // so a playing waveform does not allocate a string per label per frame.
        var frameNumbersFrameRate = TimeLabelFrameNumbersFrameRate;
        if (f.ExactGrid != _timeLabelsGrid || !videoOffsetMs.Equals(_timeLabelsVideoOffsetMs) ||
            !frameNumbersFrameRate.Equals(_timeLabelsFrameNumbersFrameRate) ||
            _timeLabels.Count > 8000)
        {
            _timeLabels.Clear();
            _timeLabelsGrid = f.ExactGrid;
            _timeLabelsVideoOffsetMs = videoOffsetMs;
            _timeLabelsFrameNumbersFrameRate = frameNumbersFrameRate;
        }

        var labelEverySecond = f.PixelsPerSecond > 38;
        var first = (long)Math.Floor(f.StartSeconds) - 1;
        var last = (long)Math.Ceiling(f.EndSeconds) + 1;
        for (var second = Math.Max(0, first); second <= last; second++)
        {
            if (!labelEverySecond && second % 5 != 0)
            {
                continue;
            }

            if (!_timeLabels.TryGetValue(second, out var label))
            {
                label = GetDisplayTime(second);
                _timeLabels[second] = label;
            }

            f.TimeLabels.Add(new SkiaTimeLabel(second, label));
        }
    }

    private void AddSelectedRanges(SkiaWaveformFrame f)
    {
        _selectedInView.Clear();
        var selection = AllSelectedParagraphs;
        if (selection == null)
        {
            return;
        }

        for (var i = 0; i < selection.Count; i++)
        {
            var p = selection[i];
            var start = p.StartTime.TotalSeconds;
            var end = p.EndTime.TotalSeconds;
            if (end >= f.StartSeconds && start <= f.EndSeconds && end > start)
            {
                f.SelectedRanges.Add((start, end));
                _selectedInView.Add(p);
            }
        }

        f.SelectedRanges.Sort(static (a, b) => a.Start.CompareTo(b.Start));
    }

    private void AddParagraphs(SkiaWaveformFrame f, bool showNumberAndDuration, bool showCps)
    {
        var paragraphs = DisplayableParagraphs;
        var showOriginal = ShowOriginalTextInWaveform;
        var audioLengthProvider = ParagraphAudioLengthProvider;
        var showBookmarks = Se.Settings.Waveform.WaveformShowBookmarks;
        var n = f.PixelsPerSecond;

        f.WorkingTextHeight = IsOriginalSubtitleOverlayVisible ? f.Height / 2 : f.Height;

        for (var i = 0; i < paragraphs.Count; i++)
        {
            var p = paragraphs[i];
            var start = p.StartTime.TotalSeconds;
            var end = p.EndTime.TotalSeconds;
            if (end < f.StartSeconds || start > f.EndSeconds)
            {
                continue;
            }

            var prepared = GetPreparedParagraphText(!ShowParagraphText ? string.Empty : showOriginal ? p.OriginalText : p.Text);
            var item = new SkiaParagraph
            {
                StartSeconds = start,
                EndSeconds = end,
                IsSelected = _selectedInView.Contains(p),
                Lines = prepared.Lines,
                Unwrapped = prepared.Unwrapped,
                RightToLeft = prepared.RightToLeft,
                AudioSeconds = audioLengthProvider?.Invoke(p) ?? 0,
            };

            if (showNumberAndDuration && n > 15)
            {
                item.NumberLabel = GetNumberLabel(p.Number);
                item.NumberAndDurationLabel = n > 51 ? GetCachedNumberAndDurationLabel(p) : null;
            }

            if (showBookmarks && p.Bookmark != null)
            {
                item.BookmarkLabel = GetBookmarkLabel(p.Bookmark);
                item.BookmarkColor = f.BookmarkColors[Math.Clamp(p.BookmarkColor, 0, f.BookmarkColors.Length - 1)];
            }

            if (showCps && n > 99 && p.Duration.TotalMilliseconds > 0)
            {
                item.CpsLabel = GetCachedCpsLabel(showOriginal ? p.OriginalCharactersPerSecond : p.CharactersPerSecond);
            }

            f.Paragraphs.Add(item);
        }
    }

    private readonly Dictionary<string, string> _bookmarkLabelCache = new(64);

    private string GetBookmarkLabel(string bookmark)
    {
        if (!_bookmarkLabelCache.TryGetValue(bookmark, out var label))
        {
            if (_bookmarkLabelCache.Count > 500)
            {
                _bookmarkLabelCache.Clear();
            }

            label = WaveformBookmark.GetLabel(bookmark);
            _bookmarkLabelCache[bookmark] = label;
        }

        return label;
    }

    private void AddOriginalSubtitleCues(SkiaWaveformFrame f)
    {
        if (!IsOriginalSubtitleOverlayVisible)
        {
            return;
        }

        var cues = OriginalSubtitleCues;
        var startIndex = FindFirstIndexAfterTime(OriginalSubtitleCueMaxEnds, f.StartSeconds, static maxEnd => maxEnd);
        var lastStart = -1d;
        var count = 0;
        var sortedRunEnd = -1;
        var minSpacing = GetThinnedSpacingSeconds(f.PixelsPerSecond);
        var i = startIndex;
        while (i < cues.Count)
        {
            var cue = cues[i];
            if (cue.StartSeconds > f.EndSeconds)
            {
                break;
            }

            if (cue.EndSeconds < f.StartSeconds)
            {
                i++;
                continue;
            }

            // No cap on the count, see LoadParagraphsInLock (issue #15587).
            if (count > ParagraphsBeforeThinning)
            {
                if (cue.StartSeconds - lastStart < minSpacing)
                {
                    if (i >= sortedRunEnd)
                    {
                        sortedRunEnd = FindSortedRunEnd(cues, i, f.EndSeconds, static c => c.StartSeconds);
                    }

                    i = FindFirstIndexAtOrAfterStart(cues, i + 1, sortedRunEnd, lastStart + minSpacing, static c => c.StartSeconds);
                    continue;
                }

                if (cue.EndSeconds - cue.StartSeconds < 0.00001)
                {
                    i++;
                    continue;
                }
            }

            i++;
            lastStart = cue.StartSeconds;
            count++;
            var prepared = GetPreparedParagraphText(ShowParagraphText ? cue.Text : string.Empty);
            f.OriginalCues.Add(new SkiaParagraph
            {
                StartSeconds = cue.StartSeconds,
                EndSeconds = cue.EndSeconds,
                Lines = prepared.Lines,
                Unwrapped = prepared.Unwrapped,
                RightToLeft = prepared.RightToLeft,
            });
        }
    }

    private void AddShotChanges(SkiaWaveformFrame f)
    {
        var shotChanges = ShotChanges;
        if (shotChanges == null || shotChanges.Count == 0)
        {
            return;
        }

        var low = 0;
        var high = shotChanges.Count;
        while (low < high)
        {
            var mid = low + (high - low) / 2;
            if (shotChanges[mid] < f.StartSeconds)
            {
                low = mid + 1;
            }
            else
            {
                high = mid;
            }
        }

        for (var i = low; i < shotChanges.Count && shotChanges[i] <= f.EndSeconds; i++)
        {
            f.ShotChanges.Add(shotChanges[i]);
        }
    }

    private void AddChapters(SkiaWaveformFrame f)
    {
        var chapters = Chapters;
        var flagSeconds = 170 / f.PixelsPerSecond; // a chapter left of the view can own a visible flag
        for (var i = 0; i < chapters.Count; i++)
        {
            var chapter = chapters[i];
            if (chapter.Seconds > f.EndSeconds)
            {
                break;
            }

            if (chapter.Seconds + flagSeconds < f.StartSeconds)
            {
                continue;
            }

            var next = i + 1 < chapters.Count ? chapters[i + 1].Seconds : double.MaxValue;
            f.Chapters.Add(new SkiaChapter(chapter.Seconds, next, chapter.Title));
        }
    }

    private void AddSpectrogram(SkiaWaveformFrame f)
    {
        var spectrogram = GetSpectrogram();
        if (f.DisplayMode == WaveformDisplayMode.OnlyWaveform || spectrogram?.Images == null ||
            spectrogram.Images.Count == 0 || spectrogram.SampleDuration <= 0 || spectrogram.ImageWidth <= 0)
        {
            return;
        }

        // The tiles are SKBitmaps the control disposes on the UI thread when the spectrogram is
        // replaced, so the render thread gets immutable SKImage copies - made lazily for the tiles
        // actually on screen, and dropped (never disposed under a frame still using them) when
        // the spectrogram changes.
        if (!ReferenceEquals(spectrogram, _spectrogramSource) || _spectrogramImages.Count > 32)
        {
            _spectrogramImages.Clear();
            _spectrogramSource = spectrogram;
        }

        var secondsPerImage = spectrogram.SampleDuration * spectrogram.ImageWidth;
        var first = Math.Max(0, (int)Math.Floor(f.StartSeconds / secondsPerImage));
        var last = Math.Min(spectrogram.Images.Count - 1, (int)Math.Floor(f.EndSeconds / secondsPerImage));
        if (last - first > 64)
        {
            return;
        }

        for (var index = first; index <= last; index++)
        {
            if (!_spectrogramImages.TryGetValue(index, out var image))
            {
                var bitmap = spectrogram.Images[index];
                if (bitmap == null)
                {
                    continue;
                }

                image = SKImage.FromBitmap(bitmap);
                _spectrogramImages[index] = image;
            }

            f.SpectrogramImages.Add((index, image));
        }

        f.SpectrogramSampleDuration = spectrogram.SampleDuration;
        f.SpectrogramImageWidth = spectrogram.ImageWidth;
    }

    private string GetNumberLabel(int number)
    {
        if (!_numberLabels.TryGetValue(number, out var label))
        {
            if (_numberLabels.Count > 8000)
            {
                _numberLabels.Clear();
            }

            label = "#" + number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _numberLabels[number] = label;
        }

        return label;
    }

    private SKColor GetTextColor(string hex)
    {
        if (!ReferenceEquals(hex, _textColorSource))
        {
            _textColorSource = hex;
            _textColor = ToSkColor(hex.FromHexToColor(), SKColors.White);
        }

        return _textColor;
    }

    private SKColor GetOriginalTextColor(string hex)
    {
        if (!ReferenceEquals(hex, _originalTextColorSource))
        {
            _originalTextColorSource = hex;
            _originalTextColor = ToSkColor(hex.FromHexToColor(), SKColors.White);
        }

        return _originalTextColor;
    }

    private string GetFontName(string appearanceFontName)
    {
        // UiUtil.GetDefaultFontName scans the system fonts when no UI font is set - not per frame.
        if (_fontName.Length == 0 || !ReferenceEquals(appearanceFontName, _fontNameSource))
        {
            _fontNameSource = appearanceFontName;
            _fontName = UiUtil.GetDefaultFontName();
        }

        return _fontName;
    }

    private static SKColor ToSkColor(Color color, SKColor fallback) =>
        color == default ? fallback : new SKColor(color.R, color.G, color.B, color.A);
}
