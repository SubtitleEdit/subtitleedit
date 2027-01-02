using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Common.TextLengthCalculator;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Shared.ErrorList;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using SkiaSharp;
using SkiaSharp.HarfBuzz;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Avalonia.Media.Immutable;

namespace Nikse.SubtitleEdit.Features.Main;

public partial class SubtitleLineViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NumberDisplay))]
    private int _number;

    /// <summary>
    /// A display-only row: it exists so that a line in the reference original that has no
    /// counterpart in the working subtitle is still visible in the grid, side by side with the rest
    /// (issue #13449). It is never part of the working subtitle - it is filtered out of
    /// <see cref="MainViewModel.GetUpdateSubtitle"/> (so it can never be saved), out of the change
    /// hash, out of numbering and out of the waveform. Only <see cref="OriginalText"/> and the time
    /// codes carry data; <see cref="Text"/> stays empty until the user types into it, which
    /// promotes the row to an ordinary working line keeping the reference timings (#13594).
    /// Observable so the promotion re-renders the row live (dim, number).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NumberDisplay))]
    private bool _isReferenceOnly;

    /// <summary>
    /// The <see cref="Paragraph.Id"/> of the original-subtitle line this row displays - matched
    /// working rows and reference-only rows alike. The assignment is made once, when the original
    /// is opened (or the grid rebuilt wholesale), and then sticks: retiming or editing a row never
    /// re-matches it onto a different original line, so rows do not shuffle around under the user
    /// (#13594). Null when no original line belongs to this row.
    /// </summary>
    public Guid? ReferenceParagraphId { get; set; }

    /// <summary>
    /// The number column's text: blank for a reference-only row, which has no number because it is
    /// not part of the working subtitle.
    /// </summary>
    public string NumberDisplay => IsReferenceOnly ? string.Empty : Number.ToString(CultureInfo.InvariantCulture);

    [ObservableProperty]
    private string? _bookmark;

    /// <summary>Which of the six bookmark colors (0-5) the bookmark uses; reset when the bookmark is removed.</summary>
    [ObservableProperty]
    private int _bookmarkColor;

    partial void OnBookmarkChanged(string? value)
    {
        if (value == null)
        {
            BookmarkColor = 0;
        }
    }

    /// <summary>
    /// The forced-narrative mark: a line that must also go into the separate forced subtitle
    /// many clients ask for alongside the full file (#14322). Observable so the "Forced"
    /// column follows the toggle, undo and reload. Kept in the same sidecar as the bookmarks
    /// (<see cref="Nikse.SubtitleEdit.UiLogic.Common.SubtitleMarksPersistence"/>) - almost no subtitle format has
    /// anywhere to put it, though the image formats do (Blu-ray sup, VobSub, BDN xml).
    /// </summary>
    [ObservableProperty]
    private bool _forced;

    [ObservableProperty]
    private TimeSpan _startTime;

    [ObservableProperty]
    private TimeSpan _endTime;

    [ObservableProperty]
    private TimeSpan _duration;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TeletextDisplay))]
    [NotifyPropertyChangedFor(nameof(TeletextTextAlignment))]
    private string _text;

    [ObservableProperty]
    private string _originalText;

    /// <summary>
    /// The original line's own time codes, when they differ from this row's. Null means the
    /// original line follows the row.
    /// </summary>
    [ObservableProperty]
    private TimeSpan? _originalStartTime;

    [ObservableProperty]
    private TimeSpan? _originalEndTime;

    public bool HasOwnOriginalTimeCodes => OriginalStartTime.HasValue && OriginalEndTime.HasValue;
    public TimeSpan EffectiveOriginalStartTime => HasOwnOriginalTimeCodes ? OriginalStartTime!.Value : StartTime;
    public TimeSpan EffectiveOriginalEndTime => HasOwnOriginalTimeCodes ? OriginalEndTime!.Value : EndTime;

    public void SetOriginalTimeCodes(TimeSpan? start, TimeSpan? end)
    {
        OriginalStartTime = start;
        OriginalEndTime = end;
    }

    partial void OnStartTimeChanged(TimeSpan oldValue, TimeSpan newValue)
    {
        if (OriginalStartTime is { } originalStart && Se.Settings.General.LockOriginalToTranslation)
        {
            OriginalStartTime = originalStart + (newValue - oldValue);
        }
    }

    partial void OnEndTimeChanged(TimeSpan oldValue, TimeSpan newValue)
    {
        if (OriginalEndTime is { } originalEnd && Se.Settings.General.LockOriginalToTranslation)
        {
            OriginalEndTime = originalEnd + (newValue - oldValue);
        }
    }

    [ObservableProperty]
    private string _style;

    [ObservableProperty]
    private string _actor;

    [ObservableProperty]
    private int _layer;

    [ObservableProperty]
    private double _gap;

    [ObservableProperty]
    private double _previousGap;

    [ObservableProperty]
    private bool _isHidden;

    /// <summary>
    /// Re-raises change notification for the text columns so the grid re-runs its converters
    /// (e.g. after a theme change, where the syntax highlighting colors differ).
    /// </summary>
    public void RefreshTextRendering()
    {
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(OriginalText));
    }

    public Paragraph? Paragraph { get; set; }
    public string Extra { get; set; }
    public string Language { get; set; }
    public string Region { get; set; }
    private string? ImscImportedAlignment { get; set; }
    private bool NVivoHasExplicitEndTime { get; set; }
    public string Effect { get; set; }
    public bool IsComment { get; set; }
    public string MarginL { get; set; }
    public string MarginR { get; set; }
    /// <summary>
    /// For EBU STL this is the teletext row the subtitle starts on (1..23, matching the format's
    /// VerticalPosition field). Observable so the "TT" column follows undo and reload, which
    /// assign it without going through the teletext dialog.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TeletextDisplay))]
    private string _marginV;

    public string TeletextDisplay
    {
        get
        {
            var hasRow = int.TryParse(MarginV, out var ebuLine) &&
                         ebuLine >= 1 &&
                         ebuLine <= 23;

            var alignment = GetLeadingAlignmentDigit(Text) switch
            {
                '1' or '4' or '7' => "L",
                '3' or '6' or '9' => "R",
                '2' or '5' or '8' => "C",
                _ => string.Empty,
            };

            if (!hasRow)
            {
                // A line without a teletext row (e.g. a converted SRT) should not pretend
                // to be positioned; show only an explicitly set alignment, if any.
                return alignment;
            }

            return $"{ebuLine} {(alignment.Length == 0 ? "C" : alignment)}";
        }
    }

    /// <summary>
    /// True while a teletext subtitle is open (DVB teletext, or EBU STL whose header says teletext
    /// rather than open subtitling), so a row wider than a teletext page counts as a "text too long"
    /// error. Set from MainViewModel when the format, the file or the EBU header changes.
    /// </summary>
    public static bool UseTeletextLineLength { get; set; }

    /// <summary>
    /// True while an ASSA/SSA subtitle is open. Those loaders turn every \N into a real line break,
    /// so any empty line is a lift-up-the-screen \N and is left out of the "too many lines" count
    /// (#15531). Set from MainViewModel when the format changes.
    /// </summary>
    public static bool SkipEmptyLinesInLineCount { get; set; }

    // A teletext row holds 40 characters, of which the box and double-height control codes take
    // the first few; a colour change costs one more. These are the safe widths rather than the
    // header's MaximumNumberOfDisplayableCharactersInAnyTextRow, which is not reachable from a
    // per-line view model.
    private const int TeletextMaxCharacters = 37;
    private const int TeletextMaxCharactersWithColor = 36;

    public TextAlignment TeletextTextAlignment
    {
        get
        {
            return GetLeadingAlignmentDigit(Text) switch
            {
                '1' or '4' or '7' => TextAlignment.Left,
                '3' or '6' or '9' => TextAlignment.Right,
                _ => TextAlignment.Center,
            };
        }
    }

    /// <summary>
    /// The digit of a leading "{\anX}" tag, or '\0'. An ordinal check: the culture-aware
    /// StartsWith calls this replaced ran up to nine times per row bind and per keystroke.
    /// </summary>
    private static char GetLeadingAlignmentDigit(string? text)
    {
        if (text == null || text.Length < 6 || text[0] != '{' || text[1] != '\\' || text[2] != 'a' || text[3] != 'n' || text[5] != '}')
        {
            return '\0';
        }

        var digit = text[4];
        return digit >= '1' && digit <= '9' ? digit : '\0';
    }

    public bool NewSection { get; set; }
    public Guid Id { get; set; }
    public bool IsCpsColumnVisible { get; set; } = true;
    public bool IsDefault => Text == string.Empty && Number == 0 && Duration == TimeSpan.Zero && StartTime == TimeSpan.Zero;


    private bool _skipUpdate = false;

    private static IBrush _errorBrush = new ImmutableSolidColorBrush(Se.Settings.General.ErrorColor.FromHexToColor());
    private static readonly IBrush _pixelWidthErrorBrush = new ImmutableSolidColorBrush(Color.FromArgb(80, 0, 180, 0));
    private static readonly IBrush _transparentBrush = new ImmutableSolidColorBrush(Colors.Transparent);
    public static Color ErrorColor
    {
        get => field;
        set
        {
            field = value;
            _errorBrush = new ImmutableSolidColorBrush(value);
        }
    } = Se.Settings.General.ErrorColor.FromHexToColor();

    public SubtitleLineViewModel()
    {
        Text = string.Empty;
        OriginalText = string.Empty;
        Extra = string.Empty;
        Language = string.Empty;
        Region = string.Empty;
        Effect = string.Empty;
        MarginL = string.Empty;
        MarginR = string.Empty;
        MarginV = string.Empty;
        Style = string.Empty;
        Actor = string.Empty;
        Layer = 0;
        Id = Guid.NewGuid();
    }

    public SubtitleLineViewModel(SubtitleLineViewModel p, bool generateNewId = false)
    {
        // The observable properties are written as backing fields, not through their setters.
        // Nothing can be subscribed to an object still inside its own constructor, so every
        // notification the setters raise is discarded - but ObservableObject allocates a
        // PropertyChanging/PropertyChangedEventArgs for each one anyway, and the Text and
        // StartTime/EndTime setters fan out to a dozen more raises via their partial hooks.
        // That was ~40 dead allocations per line, and undo snapshots this whole collection
        // (issue #13234). The hooks are notification-only apart from UpdateDuration, which is
        // what _duration is set to below.
        _text = p.Text;
        _originalText = p.OriginalText;
        _originalStartTime = p.OriginalStartTime;
        _originalEndTime = p.OriginalEndTime;
        _startTime = p.StartTime;
        _endTime = p.EndTime;
        _duration = p.EndTime - p.StartTime;
        _style = p.Style;
        _actor = p.Actor;
        _layer = p.Layer;
        _number = p.Number;
        Language = p.Language;
        Region = p.Region;
        ImscImportedAlignment = p.ImscImportedAlignment;
        NVivoHasExplicitEndTime = p.NVivoHasExplicitEndTime;
        Extra = p.Extra;
        Effect = p.Effect;
        IsComment = p.IsComment;
        MarginL = p.MarginL;
        MarginR = p.MarginR;
        MarginV = p.MarginV;
        NewSection = p.NewSection;
        _forced = p.Forced;
        _bookmark = p.Bookmark;
        _bookmarkColor = p.Bookmark != null ? p.BookmarkColor : 0;
        _isReferenceOnly = p.IsReferenceOnly;
        ReferenceParagraphId = p.ReferenceParagraphId;

        Id = generateNewId ? Guid.NewGuid() : p.Id;

        if (p.Paragraph != null)
        {
            Paragraph = new Paragraph(p.Paragraph, generateNewId);
        }
    }

    public SubtitleLineViewModel(Paragraph paragraph, SubtitleFormat subtitleFormat)
    {
        Text = paragraph.Text;
        OriginalText = string.Empty;
        Extra = paragraph.Extra;
        Language = paragraph.Language;
        Region = paragraph.Region;
        ImscImportedAlignment = paragraph.ImscImportedAlignment;
        NVivoHasExplicitEndTime = paragraph.NVivoHasExplicitEndTime;
        Effect = paragraph.Effect;
        IsComment = paragraph.IsComment;
        MarginL = paragraph.Margin.Left;
        MarginR = paragraph.Margin.Right;
        MarginV = paragraph.Margin.Vertical;
        NewSection = paragraph.NewSection;
        Forced = paragraph.Forced;
        Style = paragraph.Style;
        Actor = paragraph.Actor;
        Layer = paragraph.Layer;
        Number = paragraph.Number;
        StartTime = TimeSpan.FromMilliseconds(paragraph.StartTime.TotalMilliseconds);
        EndTime = TimeSpan.FromMilliseconds(paragraph.EndTime.TotalMilliseconds);
        UpdateDuration();
        Id = paragraph.Id ?? Guid.NewGuid();
        Paragraph = paragraph;
        Bookmark = paragraph.Bookmark;
        BookmarkColor = paragraph.BookmarkColor;

        if (subtitleFormat is AdvancedSubStationAlpha or SubStationAlpha)
        {
            Style = paragraph.Extra;
        }
    }

    public Paragraph ToParagraph(SubtitleFormat? subtitleFormat = null)
    {
        // The (start, end, text) constructor: "new Paragraph()" makes two TimeCodes of its own
        // that the initializer then replaced - and this runs for every row on every
        // GetUpdateSubtitle.
        // TrimEnd: the edit text box is bound raw, so a trailing Enter lives in Text
        // until the row loses selection - it must never reach saved files or tools
        // (SE4 kept the same invariant by trimming in the TextChanged handler) - #13389.
        var p = new Paragraph(new TimeCode(StartTime), new TimeCode(EndTime), Text.TrimEnd())
        {
            Number = Number,
            Actor = Actor,
            Style = Style,
            Language = Language,
            Region = Region,
            ImscImportedAlignment = ImscImportedAlignment,
            NVivoHasExplicitEndTime = NVivoHasExplicitEndTime,
            Effect = Effect,
            IsComment = IsComment,
            Margin = { Left = MarginL, Right = MarginR, Vertical = MarginV },
            NewSection = NewSection,
            Forced = Forced,
            Layer = Layer,
            Bookmark = Bookmark,
            BookmarkColor = BookmarkColor,
        };

        if (subtitleFormat is AdvancedSubStationAlpha or SubStationAlpha)
        {
            p.Extra = Style;
        }

        return p;
    }

    public Paragraph ToParagraphOriginal(SubtitleFormat? subtitleFormat = null)
    {
        var p = new Paragraph(new TimeCode(EffectiveOriginalStartTime), new TimeCode(EffectiveOriginalEndTime), OriginalText.TrimEnd())
        {
            Number = Number,
            Actor = Actor,
            Style = Style,
            Language = Language,
            Region = Region,
            ImscImportedAlignment = ImscImportedAlignment,
            NVivoHasExplicitEndTime = NVivoHasExplicitEndTime,
            Effect = Effect,
            IsComment = IsComment,
            Margin = { Left = MarginL, Right = MarginR, Vertical = MarginV },
            NewSection = NewSection,
            Forced = Forced,
            Layer = Layer,
            Bookmark = Bookmark,
            BookmarkColor = BookmarkColor,
        };

        if (subtitleFormat is AdvancedSubStationAlpha or SubStationAlpha)
        {
            p.Extra = Style;
        }

        return p;
    }

    // Read-time memo for the html-stripped, line-split text: the pixel width column, the text
    // error verdict, GetErrors and the edit box's line-length panel all need it, and each used
    // to strip and split the text again - three times per line for a single error scan. Keyed
    // on the text instance like the memos below. The returned string/list are shared, so
    // callers must only read them.
    private string? _strippedLinesCacheText;
    private string? _strippedTextCacheValue;
    private List<string>? _strippedLinesCacheValue;

    private void EnsureStrippedCache()
    {
        if (_strippedLinesCacheValue == null || !ReferenceEquals(_strippedLinesCacheText, Text))
        {
            _strippedTextCacheValue = SubtitleTextInfoHelper.StripHtml(Text);
            _strippedLinesCacheValue = _strippedTextCacheValue.SplitToLines();
            _strippedLinesCacheText = Text;
        }
    }

    internal string GetStrippedText()
    {
        EnsureStrippedCache();
        return _strippedTextCacheValue!;
    }

    internal List<string> GetStrippedLines()
    {
        EnsureStrippedCache();
        return _strippedLinesCacheValue!;
    }

    /// <summary>
    /// Line count for the "too many lines" rule - empty ASSA \N lines are not counted (#15531).
    /// </summary>
    internal int GetLineCountForMaxLines()
        => SubtitleTextInfoHelper.GetLineCountForMaxLines(Text, GetStrippedLines().Count, SkipEmptyLinesInLineCount);

    // Read-time memos for the two WebVTT grid columns below, keyed on the text instance like
    // the memos around them - both parse the text, and a cell binding re-reads its value on
    // every repaint.
    private string? _webVttStyleCacheText;
    private string? _webVttStyleCacheValue;
    private string? _webVttVoiceCacheText;
    private string? _webVttVoiceCacheValue;

    /// <summary>
    /// The WebVTT cue classes of this line ("&lt;c.loud.red&gt;" shows as "loud, red"), for the
    /// grid's Style column in WebVTT. WebVTT keeps them inside the cue text rather than in a
    /// field of its own, so unlike the ASSA style this is derived from <see cref="Text"/>.
    /// </summary>
    public string WebVttStyle
    {
        get
        {
            if (!ReferenceEquals(_webVttStyleCacheText, Text) || _webVttStyleCacheValue == null)
            {
                var styles = WebVttHelper.GetParagraphStyles(Text);
                _webVttStyleCacheValue = string.Join(", ", styles.Select(p => p.TrimStart('.')));
                _webVttStyleCacheText = Text;
            }

            return _webVttStyleCacheValue;
        }
    }

    /// <summary>
    /// The WebVTT voice of this line (the "&lt;v Name&gt;" tag), for the grid's Voice column -
    /// WebVTT's counterpart of the ASSA actor. Derived from <see cref="Text"/>, see
    /// <see cref="WebVttStyle"/>.
    /// </summary>
    public string WebVttVoice
    {
        get
        {
            if (!ReferenceEquals(_webVttVoiceCacheText, Text) || _webVttVoiceCacheValue == null)
            {
                _webVttVoiceCacheValue = WebVTT.GetVoice(Text);
                _webVttVoiceCacheText = Text;
            }

            return _webVttVoiceCacheValue;
        }
    }

    // Read-time memo, see CharactersPerSecond below: the pixel-width column binding re-reads this
    // on every cell repaint and each read shapes every line with HarfBuzz.
    private string? _pixelWidthCacheText;
    private string? _pixelWidthCacheFontName;
    private int _pixelWidthCacheFontSize;
    private AssaMeasureStyle? _pixelWidthCacheStyle;
    private int _pixelWidthCacheValue;

    public IBrush PixelWidthBackgroundBrush => IsPixelWidthExceeded(out _) ? _pixelWidthErrorBrush : _transparentBrush;

    private bool IsPixelWidthExceeded(out int limit)
    {
        var general = Se.Settings.General;
        limit = general.ColorTextTooWidePixels;
        if (!general.ColorTextTooWide)
        {
            return false;
        }

        limit = GetPixelWidthLimit(limit, GetAssaMeasureStyle());
        return PixelWidth > limit;
    }

    public int PixelWidth
    {
        get
        {
            var general = Se.Settings.General;
            if (!general.ShowColumnPixelWidth && !general.ColorTextTooWide)
            {
                return 0;
            }

            var measureStyle = GetAssaMeasureStyle();
            if (ReferenceEquals(_pixelWidthCacheText, Text) &&
                _pixelWidthCacheFontName == general.ColorTextTooWideFontName &&
                _pixelWidthCacheFontSize == general.ColorTextTooWideFontSize &&
                _pixelWidthCacheStyle == measureStyle)
            {
                return _pixelWidthCacheValue;
            }

            var maxWidth = 0;
            foreach (var width in GetLinePixelWidths(measureStyle))
            {
                if (width > maxWidth)
                {
                    maxWidth = width;
                }
            }

            _pixelWidthCacheText = Text;
            _pixelWidthCacheFontName = general.ColorTextTooWideFontName;
            _pixelWidthCacheFontSize = general.ColorTextTooWideFontSize;
            _pixelWidthCacheStyle = measureStyle;
            _pixelWidthCacheValue = maxWidth;
            return maxWidth;
        }
    }

    // Read-time memo for CPS/WPM: each value is read by its own column binding AND by the
    // Cps/Wpm/Duration background brushes during the same row repaint, and every computation
    // strips html tags and walks the text. Keyed on the exact inputs, so any Text or time
    // change simply recomputes on the next read - no invalidation wiring to get wrong.
    private string? _cpsCacheText;
    private TimeSpan _cpsCacheStart;
    private TimeSpan _cpsCacheEnd;
    private double _cpsCacheValue;

    private string? _wpmCacheText;
    private TimeSpan _wpmCacheStart;
    private TimeSpan _wpmCacheEnd;
    private double _wpmCacheValue;

    public double CharactersPerSecond
    {
        get
        {
            if (string.IsNullOrEmpty(Text))
            {
                return 0;
            }

            if (Duration.TotalMilliseconds <= 1.0)
            {
                return 999.0;
            }

            if (!ReferenceEquals(_cpsCacheText, Text) || _cpsCacheStart != StartTime || _cpsCacheEnd != EndTime)
            {
                _cpsCacheText = Text;
                _cpsCacheStart = StartTime;
                _cpsCacheEnd = EndTime;
                _cpsCacheValue = SubtitleTextInfoHelper.GetCharactersPerSecond(Text, StartTime, EndTime);
            }

            return _cpsCacheValue;
        }
    }

    private string? _cpsOriginalCacheText;
    private TimeSpan _cpsOriginalCacheStart;
    private TimeSpan _cpsOriginalCacheEnd;
    private double _cpsOriginalCacheValue;

    /// <summary>
    /// Characters per second of the original text - what the waveform footer shows while it draws
    /// the original instead of the translation ("toggle translation and original in video/audio
    /// preview", #14252). Memoized exactly like <see cref="CharactersPerSecond"/>: the footer reads
    /// it for every visible paragraph on every painted frame.
    /// </summary>
    public double OriginalCharactersPerSecond
    {
        get
        {
            if (string.IsNullOrEmpty(OriginalText))
            {
                return 0;
            }

            var start = EffectiveOriginalStartTime;
            var end = EffectiveOriginalEndTime;
            if ((end - start).TotalMilliseconds <= 1.0)
            {
                return 999.0;
            }

            if (!ReferenceEquals(_cpsOriginalCacheText, OriginalText) ||
                _cpsOriginalCacheStart != start ||
                _cpsOriginalCacheEnd != end)
            {
                _cpsOriginalCacheText = OriginalText;
                _cpsOriginalCacheStart = start;
                _cpsOriginalCacheEnd = end;
                _cpsOriginalCacheValue = SubtitleTextInfoHelper.GetCharactersPerSecond(OriginalText, start, end);
            }

            return _cpsOriginalCacheValue;
        }
    }

    public double WordsPerMinute // WPM
    {
        get
        {
            if (string.IsNullOrEmpty(Text))
            {
                return 0;
            }

            if (Duration.TotalMilliseconds <= 1.0)
            {
                return 999.0;
            }

            if (!ReferenceEquals(_wpmCacheText, Text) || _wpmCacheStart != StartTime || _wpmCacheEnd != EndTime)
            {
                _wpmCacheText = Text;
                _wpmCacheStart = StartTime;
                _wpmCacheEnd = EndTime;
                _wpmCacheValue = 60.0 / Duration.TotalSeconds * Text.CountWords();
            }

            return _wpmCacheValue;
        }
    }

    // Read-time memo for the text error highlight, same idea as the CPS/WPM memos above: the
    // grid re-reads this getter on every cell repaint, and each evaluation strips html, splits
    // into lines and (with ColorTextTooWide on) shapes every line with HarfBuzz. The key is the
    // text plus every setting the answer depends on, so a settings change simply recomputes on
    // the next read. Only the verdict is memoized, never the brush - the error brush instance is
    // replaced when the user picks another error color.
    private string? _textErrorCacheText;
    private TextErrorSettings _textErrorCacheSettings;
    private AssaMeasureStyle? _textErrorCacheStyle;
    private bool _textErrorCacheValue;

    // The same memo for the user's custom error rules (#10136): keyed on the text and the
    // compiled rule set, which is a new instance whenever the rules or their switch change.
    private string? _customRuleCacheText;
    private CustomErrorRuleMatcher.RuleSet? _customRuleCacheRules;
    private CustomErrorRuleMatcher.CompiledRule? _customRuleCacheValue;

    /// <summary>The first custom error rule whose pattern matches the text, or null.</summary>
    public CustomErrorRuleMatcher.CompiledRule? GetMatchingCustomErrorRule()
    {
        var rules = CustomErrorRuleMatcher.Current;
        if (rules.Rules.Count == 0)
        {
            return null;
        }

        if (!ReferenceEquals(_customRuleCacheText, Text) || !ReferenceEquals(_customRuleCacheRules, rules))
        {
            _customRuleCacheText = Text;
            _customRuleCacheRules = rules;
            _customRuleCacheValue = rules.Match(Text);
        }

        return _customRuleCacheValue;
    }

    private readonly record struct TextErrorSettings(
        bool ColorTextTooLong,
        int MaxLineLength,
        bool ColorTextTooWide,
        int MaxPixelWidth,
        string FontName,
        int FontSize,
        bool ColorTextTooManyLines,
        int MaxNumberOfLines,
        string? LengthStrategy,
        bool UseTeletextLineLength,
        bool SkipEmptyLinesInLineCount)
    {
        public static TextErrorSettings Current()
        {
            var general = Se.Settings.General;
            return new TextErrorSettings(
                general.ColorTextTooLong,
                general.SubtitleLineMaximumLength,
                general.ColorTextTooWide,
                general.ColorTextTooWidePixels,
                general.ColorTextTooWideFontName,
                general.ColorTextTooWideFontSize,
                general.ColorTextTooManyLines,
                general.MaxNumberOfLines,
                // GetLineLength counts through this strategy, so it belongs in the key too.
                Configuration.Settings.General.CpsLineLengthStrategy,
                SubtitleLineViewModel.UseTeletextLineLength,
                SubtitleLineViewModel.SkipEmptyLinesInLineCount);
        }
    }

    // A built-in text error wins; otherwise a matching custom rule paints the cell in its own color.
    public IBrush TextBackgroundBrush => HasTextRuleError() || HasTextQualityError()
        ? _errorBrush
        : GetMatchingCustomErrorRule()?.Brush ?? _transparentBrush;

    /// <summary>
    /// Zero (or negative) duration - always an error, whatever the minimum duration setting is,
    /// so a 00:00:00:00 line is flagged even with "duration too short" turned off.
    /// </summary>
    private bool IsZeroDuration => Math.Round(Duration.TotalMilliseconds, 3, MidpointRounding.AwayFromZero) <= 0;

    /// <summary>
    /// The typo checks on the text: doubled punctuation and double spaces (always on) and
    /// asterisks (Settings &gt; Syntax coloring). Cheap scans of the memoized stripped text.
    /// </summary>
    private bool HasTextQualityError()
    {
        if (string.IsNullOrEmpty(Text))
        {
            return false;
        }

        var text = GetStrippedText();
        return TextQualityChecker.FindDoublePunctuation(text) >= 0 ||
               TextQualityChecker.FindDoubleSpace(text) >= 0 ||
               (Se.Settings.General.ColorTextAsterisk && TextQualityChecker.FindAsterisk(text) >= 0);
    }

    /// <summary>The typo checks as typed entries for "List errors" - one per type, showing the first hit.</summary>
    private void AddTextQualityErrors(List<LineError> errors)
    {
        if (string.IsNullOrEmpty(Text))
        {
            return;
        }

        var text = GetStrippedText();
        var index = TextQualityChecker.FindDoublePunctuation(text);
        if (index >= 0)
        {
            errors.Add(new LineError(LineErrorType.DoublePunctuation, TextQualityChecker.Excerpt(text, index, 2)));
        }

        index = TextQualityChecker.FindDoubleSpace(text);
        if (index >= 0)
        {
            errors.Add(new LineError(LineErrorType.DoubleSpace, TextQualityChecker.Excerpt(text, index, 2)));
        }

        if (Se.Settings.General.ColorTextAsterisk)
        {
            index = TextQualityChecker.FindAsterisk(text);
            if (index >= 0)
            {
                errors.Add(new LineError(LineErrorType.Asterisk, TextQualityChecker.Excerpt(text, index, 1)));
            }
        }
    }

    /// <summary>
    /// The memoized "text too long / too wide / too many lines" verdict behind
    /// <see cref="TextBackgroundBrush"/>. Also read by <see cref="AccessibleErrorText"/> and
    /// <see cref="HasErrors"/>, so scanning the file for errors twice (list errors, go to
    /// next error) never re-strips or re-shapes a line whose text is unchanged.
    /// </summary>
    private bool HasTextRuleError()
    {
        if (string.IsNullOrEmpty(Text))
        {
            return false;
        }

        var settings = TextErrorSettings.Current();
        var measureStyle = settings.ColorTextTooWide ? GetAssaMeasureStyle() : null;
        if (!ReferenceEquals(_textErrorCacheText, Text) || !_textErrorCacheSettings.Equals(settings) || _textErrorCacheStyle != measureStyle)
        {
            _textErrorCacheText = Text;
            _textErrorCacheSettings = settings;
            _textErrorCacheStyle = measureStyle;
            _textErrorCacheValue = HasTextError(settings, measureStyle);
        }

        return _textErrorCacheValue;
    }

    private bool HasTextError(TextErrorSettings settings, AssaMeasureStyle? measureStyle)
    {
        // The stripped lines are memoized (GetStrippedLines), so the enabled branches share them.
        if (settings.ColorTextTooLong)
        {
            foreach (var line in GetStrippedLines())
            {
                if (SubtitleTextInfoHelper.GetLineLength(line) > settings.MaxLineLength)
                {
                    return true;
                }
            }
        }

        if (settings.ColorTextTooWide)
        {
            var limit = GetPixelWidthLimit(settings.MaxPixelWidth, measureStyle);
            foreach (var width in GetLinePixelWidths(measureStyle))
            {
                if (width > limit)
                {
                    return true;
                }
            }
        }

        if (settings.ColorTextTooManyLines)
        {
            if (GetLineCountForMaxLines() > settings.MaxNumberOfLines)
            {
                return true;
            }
        }

        // A teletext page is narrower than the general maximum, and every character takes a cell,
        // so this counts raw length rather than going through the CPS length strategy.
        if (settings.UseTeletextLineLength)
        {
            var maxCharacters = Text.Contains("<font color=", StringComparison.OrdinalIgnoreCase)
                ? TeletextMaxCharactersWithColor
                : TeletextMaxCharacters;

            foreach (var line in GetStrippedLines())
            {
                if (line.Length > maxCharacters)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static readonly Dictionary<(string name, int size), (SKFont font, SKShaper shaper)> _fontCache = [];
    private static bool _skipCalculatePixelWidth = false;

    private static int CalculatePixelWidth(string line)
    {
        if (string.IsNullOrEmpty(line) || _skipCalculatePixelWidth)
        {
            return 0;
        }

        try
        {
            var entry = GetPixelWidthFont();
            var result = entry.shaper.Shape(line, entry.font);
            if (result.Points.Length == 0)
            {
                return 0;
            }

            return (int)Math.Ceiling(result.Points.Last().X + entry.font.Size);
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Error calculating pixel width for line: " + line);
            _skipCalculatePixelWidth = true;
            return 0;
        }
    }

    private static (SKFont font, SKShaper shaper) GetPixelWidthFont()
    {
        var general = Se.Settings.General;
        var key = (name: general.ColorTextTooWideFontName, size: general.ColorTextTooWideFontSize);

        if (!_fontCache.TryGetValue(key, out var entry))
        {
            var typeface = SKTypeface.FromFamilyName(key.name) ?? SKTypeface.Default;
            entry = (new SKFont(typeface, key.size), new SKShaper(typeface));
            _fontCache[key] = entry;
        }

        return entry;
    }

    // Shape at a common size so identical absolute overrides give identical advances
    // across styles. ASS sizes describe the font height in script coordinates.
    private const int AssaMeasureSize = 100;
    private static readonly Dictionary<(string Name, bool Bold, bool Italic), (SKFont Font, SKShaper Shaper)> AssaFonts = [];

    private static int CalculatePixelWidth(List<AssaFontScaleRun> runs, AssaMeasureStyle style)
    {
        if (_skipCalculatePixelWidth || runs.Count == 0)
        {
            return 0;
        }

        try
        {
            lock (AssaStyleCacheLock)
            {
                var key = (style.FontName, style.Bold, style.Italic);
                if (!AssaFonts.TryGetValue(key, out var entry))
                {
                    var typeface = SKTypeface.FromFamilyName(style.FontName,
                        style.Bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
                        SKFontStyleWidth.Normal, style.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright)
                        ?? SKTypeface.Default;
                    entry = (new SKFont(typeface, AssaMeasureSize), new SKShaper(typeface));
                    AssaFonts[key] = entry;
                }

                var metrics = entry.Font.Metrics;
                var height = metrics.Descent - metrics.Ascent;
                var scale = style.FontSize / (height > 0 ? height : AssaMeasureSize) * style.ScaleX / 100;
                double width = 0;
                foreach (var run in runs)
                {
                    var text = SubtitleTextInfoHelper.StripHtml(run.Text);
                    if (!string.IsNullOrEmpty(text))
                    {
                        width += entry.Shaper.Shape(text, entry.Font).Width * run.Scale;
                    }
                }

                return (int)Math.Ceiling(width * scale);
            }
        }
        catch (Exception exception)
        {
            // A failing style font must not disable measurements for every other font.
            Se.LogError(exception, "Error calculating pixel width for ASSA line");
            return 0;
        }
    }

    private IEnumerable<int> GetLinePixelWidths(AssaMeasureStyle? style)
    {
        if (style != null)
        {
            foreach (var runs in AssaFontScaleRuns.GetLines(Text, style.FontSize, style.ScaleX))
            {
                yield return CalculatePixelWidth(runs, style);
            }

            yield break;
        }

        foreach (var line in GetStrippedLines())
        {
            yield return CalculatePixelWidth(line);
        }
    }

    // ASS/SSA widths are in script pixels. Even a generous user limit cannot fit more than the canvas.
    private static int GetPixelWidthLimit(int configured, AssaMeasureStyle? style)
        => style == null ? configured : Math.Min(configured, style.ScriptWidth);

    private sealed record AssaMeasureStyle(string FontName, double FontSize, double ScaleX, bool Bold, bool Italic, int ScriptWidth);

    /// <summary>
    /// Returns the header of the open subtitle while it is ASSA/SSA, otherwise null. Set from
    /// MainViewModel when the format changes. Read on demand rather than copied, as the header
    /// string is replaced whenever styles are edited.
    /// </summary>
    public static Func<string?>? AssaHeaderProvider { get; set; }

    private static readonly object AssaStyleCacheLock = new();
    private static string? _assaStyleCacheHeader;
    private static int _assaScriptWidth;
    private static readonly Dictionary<string, AssaMeasureStyle> AssaStyleCache = new(StringComparer.Ordinal);
    private static string? _assaDefaultHeader;

    private AssaMeasureStyle? GetAssaMeasureStyle()
    {
        var provider = AssaHeaderProvider;
        if (provider == null)
        {
            return null;
        }

        var header = provider();
        if (string.IsNullOrWhiteSpace(header))
        {
            // A new ASSA subtitle gets the default header on save.
            header = _assaDefaultHeader ??= AdvancedSubStationAlpha.DefaultHeader;
        }

        var styleName = Style ?? string.Empty;
        lock (AssaStyleCacheLock)
        {
            if (!ReferenceEquals(_assaStyleCacheHeader, header))
            {
                AssaStyleCache.Clear();
                foreach (var entry in AssaFonts.Values)
                {
                    entry.Shaper.Dispose();
                    entry.Font.Dispose();
                }

                AssaFonts.Clear();
                _assaScriptWidth = AdvancedSubStationAlpha.GetPlayResolution(header).Width;
                _assaStyleCacheHeader = header;
            }

            if (!AssaStyleCache.TryGetValue(styleName, out var measureStyle))
            {
                // The ASS writer assigns the first style to an empty event style. SSA
                // uses Default, as do events that reference a missing style.
                var name = styleName;
                if (name.Length == 0)
                {
                    name = header.Contains("[V4+ Styles]", StringComparison.OrdinalIgnoreCase)
                        ? AdvancedSubStationAlpha.GetStylesFromHeader(header).FirstOrDefault() ?? "Default"
                        : "Default";
                }

                var style = AdvancedSubStationAlpha.GetSsaStyle(name, header);
                if (!style.LoadedFromHeader && name != "Default")
                {
                    style = AdvancedSubStationAlpha.GetSsaStyle("Default", header);
                }

                measureStyle = new AssaMeasureStyle(style.FontName, Math.Max(1, (double)style.FontSize),
                    style.ScaleX > 0 ? (double)style.ScaleX : 100, style.Bold, style.Italic, _assaScriptWidth);
                AssaStyleCache[styleName] = measureStyle;
            }

            return measureStyle;
        }
    }

    public IBrush DurationBackgroundBrush
    {
        get
        {
            var general = Se.Settings.General;

            // Rounded exactly as HasErrors/GetErrorList round - a cell tinted on the raw value
            // while the error list rounds meant a red cell that "list errors" and error
            // navigation could not see (CPS 20.004 against a maximum of 20).
            var durMsRounded = Math.Round(Duration.TotalMilliseconds, 3, MidpointRounding.AwayFromZero);
            if (durMsRounded <= 0 ||
                (general.ColorDurationTooShort && durMsRounded < general.SubtitleMinimumDisplayMilliseconds) ||
                (general.ColorDurationTooLong && durMsRounded > general.SubtitleMaximumDisplayMilliseconds) ||
                // SE4 fallback: when the CPS column is hidden, surface CPS-too-high on the Duration cell instead
                ((!general.ShowColumnCps || !IsCpsColumnVisible) && general.ColorCharactersPerSecond && CpsRounded > general.SubtitleMaximumCharactersPerSeconds))
            {
                return _errorBrush;
            }

            return _transparentBrush;
        }
    }

    public IBrush EndTimeBackgroundBrush =>
        HasTimeCodeGapError(Se.Settings.General, Gap) ? _errorBrush : _transparentBrush;

    public IBrush StartTimeBackgroundBrush =>
        HasTimeCodeGapError(Se.Settings.General, PreviousGap) ? _errorBrush : _transparentBrush;

    /// <summary>
    /// Show/Hide cell tint for a gap: overlaps always, and - when the Gap column is hidden
    /// (it is by default) - "gap too short"/"gap in range" too, so those rules are visible
    /// without the Gap column (same idea as CPS falling back to the Duration cell).
    /// </summary>
    private static bool HasTimeCodeGapError(SeGeneral general, double gapMs)
        => gapMs < 0
            ? general.ColorTimeCodeOverlap
            : !general.ShowColumnGap && HasGapError(general, gapMs);

    public IBrush CpsBackgroundBrush
    {
        get
        {
            if (Se.Settings.General.ColorCharactersPerSecond &&
                CpsRounded > Se.Settings.General.SubtitleMaximumCharactersPerSeconds)
            {
                return _errorBrush;
            }

            return _transparentBrush;
        }
    }

    public IBrush WpmBackgroundBrush
    {
        get
        {
            if (Se.Settings.General.ColorWordsPerMinute &&
                WordsPerMinute > Se.Settings.General.SubtitleMaximumWordsPerMinute)
            {
                return _errorBrush;
            }

            return _transparentBrush;
        }
    }

    partial void OnGapChanged(double value)
    {
        if (_skipUpdate)
        {
            return;
        }

        OnPropertyChanged(nameof(GapBackgroundBrush));
        OnPropertyChanged(nameof(EndTimeBackgroundBrush));
        OnPropertyChanged(nameof(AccessibleErrorText));
    }

    partial void OnPreviousGapChanged(double value)
    {
        OnPropertyChanged(nameof(StartTimeBackgroundBrush));
        OnPropertyChanged(nameof(AccessibleErrorText));
    }

    // Signed distance from the start/end to the nearest shot change, for the "Shot in"/"Shot out"
    // columns (NaN = no shot change nearby). Set by MainViewModel.UpdateShotChangeOffsets, only
    // while one of the columns is visible.
    private double _shotInMs = double.NaN;
    private int _shotInFrames;
    private bool _shotInWarning;
    private double _shotOutMs = double.NaN;
    private int _shotOutFrames;
    private bool _shotOutWarning;

    public string ShotInDisplay => FormatShotChangeOffset(_shotInMs, _shotInFrames);
    public string ShotOutDisplay => FormatShotChangeOffset(_shotOutMs, _shotOutFrames);
    public IBrush ShotInBackgroundBrush => _shotInWarning ? _errorBrush : _transparentBrush;
    public IBrush ShotOutBackgroundBrush => _shotOutWarning ? _errorBrush : _transparentBrush;

    private static string FormatShotChangeOffset(double ms, int frames)
    {
        if (double.IsNaN(ms))
        {
            return string.Empty;
        }

        return Se.Settings.General.UseFrameMode
            ? frames.ToString("+0;-0;0", CultureInfo.InvariantCulture)
            : Math.Round(ms, MidpointRounding.AwayFromZero).ToString("+0;-0;0", CultureInfo.InvariantCulture);
    }

    public void SetShotChangeOffsets(double inMs, int inFrames, bool inWarning, double outMs, int outFrames, bool outWarning)
    {
        if (!_shotInMs.Equals(inMs) || _shotInFrames != inFrames)
        {
            _shotInMs = inMs;
            _shotInFrames = inFrames;
            OnPropertyChanged(nameof(ShotInDisplay));
        }

        if (_shotInWarning != inWarning)
        {
            _shotInWarning = inWarning;
            OnPropertyChanged(nameof(ShotInBackgroundBrush));
            OnPropertyChanged(nameof(AccessibleErrorText));
        }

        if (!_shotOutMs.Equals(outMs) || _shotOutFrames != outFrames)
        {
            _shotOutMs = outMs;
            _shotOutFrames = outFrames;
            OnPropertyChanged(nameof(ShotOutDisplay));
        }

        if (_shotOutWarning != outWarning)
        {
            _shotOutWarning = outWarning;
            OnPropertyChanged(nameof(ShotOutBackgroundBrush));
            OnPropertyChanged(nameof(AccessibleErrorText));
        }
    }

    public IBrush GapBackgroundBrush
    {
        get
        {
            if (Se.Settings.General.ColorGapTooShort &&
                Gap < Se.Settings.General.MinimumBetweenLines.GetMilliseconds())
            {
                return _errorBrush;
            }

            if (IsGapInColorRange(Se.Settings.General, Gap))
            {
                return _errorBrush;
            }

            return _transparentBrush;
        }
    }

    /// <summary>
    /// Screen-reader text for the rule violations the grid shows as cell tints.
    /// The tints are color-only, so this mirrors the *BackgroundBrush conditions
    /// and is appended to the row's AutomationProperties.Name binding (empty when
    /// the line is clean). English on purpose, same as GetErrors/the error list.
    /// </summary>
    public string AccessibleErrorText
    {
        get
        {
            var general = Se.Settings.General;
            StringBuilder? errors = null;

            void Add(string error)
            {
                errors ??= new StringBuilder(" - ");
                if (errors.Length > 3)
                {
                    errors.Append(", ");
                }

                errors.Append(error);
            }

            if (general.ColorTimeCodeOverlap && PreviousGap < 0)
            {
                Add("overlap with previous");
            }

            if (general.ColorTimeCodeOverlap && Gap < 0)
            {
                Add("overlap with next");
            }
            else if (general.ColorGapTooShort && Gap < general.MinimumBetweenLines.GetMilliseconds())
            {
                Add("gap too short");
            }
            else if (IsGapInColorRange(general, Gap))
            {
                Add("gap in range");
            }

            if (_shotInWarning)
            {
                Add("start too close to shot change");
            }

            if (_shotOutWarning)
            {
                Add("end too close to shot change");
            }

            var durMsRounded = Math.Round(Duration.TotalMilliseconds, 3, MidpointRounding.AwayFromZero);
            if (general.ColorDurationTooShort && durMsRounded < general.SubtitleMinimumDisplayMilliseconds)
            {
                Add("duration too short");
            }

            if (general.ColorDurationTooLong && durMsRounded > general.SubtitleMaximumDisplayMilliseconds)
            {
                Add("duration too long");
            }

            if (general.ColorCharactersPerSecond && CpsRounded > general.SubtitleMaximumCharactersPerSeconds)
            {
                Add("CPS " + Math.Round(CharactersPerSecond, 1));
            }

            if (general.ColorWordsPerMinute && WordsPerMinute > general.SubtitleMaximumWordsPerMinute)
            {
                Add("WPM " + Math.Round(WordsPerMinute));
            }

            // Memoized by (Text, settings) - the same verdict the Text cell tint uses.
            if (HasTextRuleError())
            {
                Add(UseTeletextLineLength ? "text too long or wide for teletext" : "text too long or wide");
            }

            if (IsZeroDuration)
            {
                Add("zero duration");
            }

            if (HasTextQualityError())
            {
                Add("double punctuation, double space or asterisk");
            }

            if (GetMatchingCustomErrorRule() is { } customRule)
            {
                Add("matches rule " + customRule.DisplayName);
            }

            return errors?.ToString() ?? string.Empty;
        }
    }

    public TimeSpan StartTimeOnly
    {
        get => StartTime;
        set
        {
            if (StartTime == value)
            {
                return;
            }

            if (_skipUpdate)
            {
                return;
            }

            _skipUpdate = true;
            SetStartTimeOnly(value);
            _skipUpdate = false;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Binding target for the start-time editor in "keep duration" mode (used when
    /// no separate end-time editor is shown). Programmatic callers should use
    /// <see cref="SetStartTimeKeepDuration"/> so the side effect reads as an action.
    /// </summary>
    public TimeSpan StartTimeKeepDuration
    {
        get => StartTime;
        set
        {
            if (StartTime == value || _skipUpdate)
            {
                return;
            }

            SetStartTimeKeepDuration(value);
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Sets the start time and shifts the end time by the same amount, preserving
    /// the line's duration ("move the whole line"). Plain <see cref="StartTime"/>
    /// assignment and <see cref="SetStartTimeOnly"/>, by contrast, keep the end fixed.
    /// </summary>
    internal void SetStartTimeKeepDuration(TimeSpan timeSpan)
    {
        // SetTimes applies start/end atomically (no transient start > end exposed
        // to the bound editor controls); the span comes from the live times.
        SetTimes(timeSpan, timeSpan + (EndTime - StartTime));
    }

    partial void OnStartTimeChanged(TimeSpan value)
    {
        OnPropertyChanged(nameof(StartTimeOnly));
        OnPropertyChanged(nameof(StartTimeKeepDuration));

        if (_skipUpdate)
        {
            return;
        }

        // Plain, safe default: move the start and recompute duration, leaving the
        // end time fixed. To move the whole line keeping its duration, assign
        // StartTimeKeepDuration instead.
        _skipUpdate = true;
        UpdateDuration();
        _skipUpdate = false;
    }

    partial void OnEndTimeChanged(TimeSpan value)
    {
        if (_skipUpdate)
        {
            return;
        }

        // UpdateDuration raises the timing-derived notifications (CPS/WPM/brushes);
        // raising them here as well made every EndTime assignment notify twice, and the
        // grid re-evaluates the bound getters per notification.
        _skipUpdate = true;
        UpdateDuration();
        _skipUpdate = false;
    }

    partial void OnDurationChanged(TimeSpan value)
    {
        if (_skipUpdate)
        {
            return;
        }

        var newEndTime = StartTime + value;
        if (Math.Abs(newEndTime.TotalMilliseconds - EndTime.TotalMilliseconds) > 0.001)
        {
            EndTime = newEndTime;

            OnPropertyChanged(nameof(CharactersPerSecond));
            OnPropertyChanged(nameof(DurationBackgroundBrush));
            OnPropertyChanged(nameof(CpsBackgroundBrush));
            OnPropertyChanged(nameof(WordsPerMinute));
            OnPropertyChanged(nameof(WpmBackgroundBrush));
            OnPropertyChanged(nameof(AccessibleErrorText));
        }
    }

    internal void UpdateDuration()
    {
        var newDuration = EndTime - StartTime;
        if (Math.Abs(newDuration.TotalMilliseconds - Duration.TotalMilliseconds) > 0.001)
        {
            Duration = EndTime - StartTime;

            // Single raise site for everything derived from the times. TextBackgroundBrush
            // is deliberately absent: it depends only on Text (see the getter), and its
            // getter shapes the text with HarfBuzz - raising it at waveform-drag rate is
            // expensive. CpsBackgroundBrush/WpmBackgroundBrush are raised here so start-time
            // drags repaint them too (previously only end-time changes did).
            OnPropertyChanged(nameof(CharactersPerSecond));
            OnPropertyChanged(nameof(WordsPerMinute));
            OnPropertyChanged(nameof(DurationBackgroundBrush));
            OnPropertyChanged(nameof(CpsBackgroundBrush));
            OnPropertyChanged(nameof(WpmBackgroundBrush));
            OnPropertyChanged(nameof(AccessibleErrorText));
        }
    }

    partial void OnTextChanged(string value)
    {
        OnPropertyChanged(nameof(CharactersPerSecond));
        OnPropertyChanged(nameof(TextBackgroundBrush));
        OnPropertyChanged(nameof(CpsBackgroundBrush));
        // DurationBackgroundBrush now also reacts to CPS-too-high, and text edits change
        // CPS (numerator), so the Duration cell must repaint on text changes too.
        OnPropertyChanged(nameof(DurationBackgroundBrush));
        OnPropertyChanged(nameof(WordsPerMinute));
        OnPropertyChanged(nameof(WpmBackgroundBrush));
        OnPropertyChanged(nameof(PixelWidth));
        OnPropertyChanged(nameof(PixelWidthBackgroundBrush));
        OnPropertyChanged(nameof(AccessibleErrorText));
        // WebVTT keeps the cue classes and the voice inside the text, so those two columns
        // change with it.
        OnPropertyChanged(nameof(WebVttStyle));
        OnPropertyChanged(nameof(WebVttVoice));
    }

    partial void OnStyleChanged(string value) => RefreshStyleMeasurement();

    internal void RefreshStyleMeasurement()
    {
        var general = Se.Settings.General;
        if (AssaHeaderProvider != null && (general.ShowColumnPixelWidth || general.ColorTextTooWide))
        {
            OnPropertyChanged(nameof(PixelWidth));
            OnPropertyChanged(nameof(PixelWidthBackgroundBrush));
            OnPropertyChanged(nameof(TextBackgroundBrush));
            OnPropertyChanged(nameof(AccessibleErrorText));
        }
    }

    public void RefreshText()
    {
        OnPropertyChanged(nameof(Text));
    }

    /// <summary>
    /// Removes trailing whitespace - typically an empty line left by pressing Enter at the
    /// end of the text - from <see cref="Text"/> and <see cref="OriginalText"/>. Called when
    /// the row loses selection, so the line count/CPS shown in the grid match what
    /// <see cref="ToParagraph"/> commits (#13389). Not safe to run while the row is still
    /// bound to the edit text box: the TwoWay binding would push the trimmed value back and
    /// delete a newline the user just typed.
    /// </summary>
    public void TrimTrailingTextWhitespace()
    {
        var trimmed = Text.TrimEnd();
        if (trimmed.Length != Text.Length)
        {
            Text = trimmed;
        }

        var trimmedOriginal = OriginalText.TrimEnd();
        if (trimmedOriginal.Length != OriginalText.Length)
        {
            OriginalText = trimmedOriginal;
        }
    }

    /// <summary>
    /// Raises change notifications for properties whose values depend on
    /// <see cref="Se.Settings"/> (CPS strategy, line-length limit, colour
    /// toggles, error colour, etc.). The grid's per-cell bindings cache the
    /// last value, so when a setting changes mid-session the rows keep
    /// showing stale CPS numbers and stale error highlights until something
    /// on the row itself changes. Call this once per row after
    /// <see cref="Se.Settings"/> is updated.
    /// </summary>
    /// <summary>
    /// Drops the memos keyed on the text instance whose value also depends on how the text is
    /// stripped before counting (<see cref="CalcFactory.IgnoreAssaCommentBlocks"/>), so the next
    /// read measures the unchanged text again.
    /// </summary>
    internal void ClearStrippedTextCaches()
    {
        _strippedLinesCacheText = null;
        _strippedLinesCacheValue = null;
        _pixelWidthCacheText = null;
        _cpsCacheText = null;
        _cpsOriginalCacheText = null;
        _textErrorCacheText = null;
        _customRuleCacheText = null;
    }

    /// <summary>Re-renders the text cell - for formatting that depends on more than the text (YouTube timed text pens).</summary>
    public void RefreshTextFormatting()
    {
        OnPropertyChanged(nameof(Text));
    }

    public void RefreshAfterSettingsChanged()
    {
        OnPropertyChanged(nameof(CharactersPerSecond));
        OnPropertyChanged(nameof(WordsPerMinute));
        OnPropertyChanged(nameof(TextBackgroundBrush));
        OnPropertyChanged(nameof(DurationBackgroundBrush));
        OnPropertyChanged(nameof(CpsBackgroundBrush));
        OnPropertyChanged(nameof(WpmBackgroundBrush));
        OnPropertyChanged(nameof(GapBackgroundBrush));
        OnPropertyChanged(nameof(StartTimeBackgroundBrush));
        OnPropertyChanged(nameof(EndTimeBackgroundBrush));
        OnPropertyChanged(nameof(ShotInDisplay));
        OnPropertyChanged(nameof(ShotOutDisplay));
        OnPropertyChanged(nameof(ShotInBackgroundBrush));
        OnPropertyChanged(nameof(ShotOutBackgroundBrush));
        OnPropertyChanged(nameof(PixelWidth));
        OnPropertyChanged(nameof(PixelWidthBackgroundBrush));
        OnPropertyChanged(nameof(AccessibleErrorText));

        // The grid Text/OriginalText columns render through a converter that honors the
        // "single line" + separator appearance settings, so re-notify them too; otherwise
        // toggling single-line (or applying the SE4 look) wouldn't refresh the grid live.
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(OriginalText));
    }

    /// <summary>Updates all display properties from a fixed <see cref="Paragraph"/> in-place.</summary>
    internal void UpdateFrom(Paragraph p, SubtitleFormat? subtitleFormat)
    {
        Paragraph = p;
        Text = p.Text;
        Actor = p.Actor;
        Style = p.Style;
        Layer = p.Layer;
        Extra = p.Extra;
        Language = p.Language;
        Region = p.Region;
        ImscImportedAlignment = p.ImscImportedAlignment;
        NVivoHasExplicitEndTime = p.NVivoHasExplicitEndTime;
        Effect = p.Effect;
        IsComment = p.IsComment;
        MarginL = p.Margin.Left;
        MarginR = p.Margin.Right;
        MarginV = p.Margin.Vertical;
        NewSection = p.NewSection;
        Forced = p.Forced;
        Bookmark = p.Bookmark;
        BookmarkColor = p.BookmarkColor;
        if (subtitleFormat is AdvancedSubStationAlpha or SubStationAlpha)
        {
            Style = p.Extra;
        }
        _skipUpdate = true;
        StartTime = TimeSpan.FromMilliseconds(p.StartTime.TotalMilliseconds);
        EndTime = TimeSpan.FromMilliseconds(p.EndTime.TotalMilliseconds);
        _skipUpdate = false;
        UpdateDuration();
    }

    /// <summary>Updates all display properties from another <see cref="SubtitleLineViewModel"/> in-place.</summary>
    internal void UpdateFrom(SubtitleLineViewModel src)
    {
        if (src.Paragraph != null)
        {
            Paragraph = src.Paragraph;
        }
        Text = src.Text;
        Actor = src.Actor;
        Style = src.Style;
        Layer = src.Layer;
        Extra = src.Extra;
        Language = src.Language;
        Region = src.Region;
        ImscImportedAlignment = src.ImscImportedAlignment;
        NVivoHasExplicitEndTime = src.NVivoHasExplicitEndTime;
        Effect = src.Effect;
        IsComment = src.IsComment;
        MarginL = src.MarginL;
        MarginR = src.MarginR;
        MarginV = src.MarginV;
        NewSection = src.NewSection;
        Forced = src.Forced;
        Bookmark = src.Bookmark;
        BookmarkColor = src.BookmarkColor;
        _skipUpdate = true;
        StartTime = src.StartTime;
        EndTime = src.EndTime;
        _skipUpdate = false;
        UpdateDuration();
    }

    internal void SetStartTimeOnly(TimeSpan timeSpan)
    {
        _skipUpdate = true;
        StartTime = timeSpan;
        _skipUpdate = false;

        UpdateDuration();
    }

    /// <summary>
    /// Sets start and end time together without ever publishing an invalid
    /// intermediate state (e.g. start &gt; end / negative duration). Updating
    /// the two times separately can briefly expose such a state to the live
    /// editor controls bound to the selected line; the duration up/down clamps
    /// the negative value and writes it back, corrupting the end time. Suppress
    /// notifications while both values are assigned, then recompute duration once.
    /// </summary>
    internal void SetTimes(TimeSpan startTime, TimeSpan endTime)
    {
        _skipUpdate = true;
        StartTime = startTime;
        EndTime = endTime;
        _skipUpdate = false;

        UpdateDuration();
    }

    internal void Adjust(double factor, double adjustmentInSeconds)
    {
        if (StartTime.IsMaxTime())
        {
            return;
        }

        // Set both times atomically via SetTimes; updating start then end
        // separately can briefly expose start > end to the bound editor
        // controls, which clamp the negative duration and corrupt the end time.
        //
        // Round to whole milliseconds via start + scaled duration, not start and end
        // independently: with independent rounding, lines of equal length scale to durations
        // that differ by 1 ms depending on where they sit, flipping min-duration/CPS warnings
        // on some rows and not others (#14056).
        var newStart = TimeSpanExtensions.FromMillisecondsWholeMilliseconds(StartTime.TotalMilliseconds * factor + adjustmentInSeconds * TimeCode.BaseUnit);
        var newDuration = TimeSpanExtensions.FromMillisecondsWholeMilliseconds((EndTime.TotalMilliseconds - StartTime.TotalMilliseconds) * factor);
        SetTimes(newStart, newStart + newDuration);
    }

    internal double GetCharactersPerSecond()
    {
        if (Duration.TotalMilliseconds < 1)
        {
            return 999;
        }

        return SubtitleTextInfoHelper.GetCharactersPerSecond(Text, StartTime, EndTime);
    }

    /// <summary>
    /// Whether <see cref="GetErrors"/> would report anything, without building the message.
    /// Same rules, but allocation-free and short-circuiting, and the text rules go through the
    /// memoized verdict - the error scans (list errors, go to next/previous error) only need
    /// the yes/no answer, and they ask it for every line of the file.
    /// </summary>
    /// <summary>
    /// The CPS the error rules compare against. The cell tints have to use this too, or a row can
    /// be painted red and still be invisible to "list errors" and to error navigation.
    /// </summary>
    private double CpsRounded => CpsHelper.Round(CharactersPerSecond);

    public bool HasErrors(SubtitleLineViewModel? prev, SubtitleLineViewModel? next)
    {
        var general = Se.Settings.General;

        if (general.ColorCharactersPerSecond && CpsRounded > general.SubtitleMaximumCharactersPerSeconds)
        {
            return true;
        }

        var durMsRounded = Math.Round(Duration.TotalMilliseconds, 3, MidpointRounding.AwayFromZero);
        if (durMsRounded <= 0)
        {
            return true;
        }

        if (general.ColorDurationTooShort && durMsRounded < general.SubtitleMinimumDisplayMilliseconds)
        {
            return true;
        }

        if (general.ColorDurationTooLong && durMsRounded > general.SubtitleMaximumDisplayMilliseconds)
        {
            return true;
        }

        if (prev != null && HasGapError(general, (StartTime - prev.EndTime).TotalMilliseconds))
        {
            return true;
        }

        if (next != null && HasGapError(general, (next.StartTime - EndTime).TotalMilliseconds))
        {
            return true;
        }

        // Last, because these are the only rules that touch the text (and, with
        // "text too wide" on, shape every line with HarfBuzz).
        return HasTextRuleError() || HasTextQualityError() || GetMatchingCustomErrorRule() != null;
    }

    private static bool HasGapError(SeGeneral general, double gapMs)
        => gapMs < 0
            ? general.ColorTimeCodeOverlap
            : (general.ColorGapTooShort && gapMs < general.MinimumBetweenLines.GetMilliseconds()) ||
              IsGapInColorRange(general, gapMs);

    /// <summary>
    /// True when "Color gap in range" is on and the gap is inside GapRangeMin..GapRangeMax
    /// (both inclusive). In frame mode the gap is rounded to whole frames first, so a 3 frame
    /// gap matches a min of 3 frames even when its millisecond value is off by rounding.
    /// </summary>
    public static bool IsGapInColorRange(SeGeneral general, double gapMs)
    {
        // The last line has Gap = double.MaxValue (no next line).
        if (!general.ColorGapInRange || gapMs < 0 || gapMs > int.MaxValue)
        {
            return false;
        }

        if (general.UseFrameMode)
        {
            var frames = SubtitleFormat.MillisecondsToFrames(gapMs);
            return frames >= general.GapRangeMin.Frames && frames <= general.GapRangeMax.Frames;
        }

        var ms = Math.Round(gapMs, MidpointRounding.AwayFromZero);
        return ms >= general.GapRangeMin.Milliseconds && ms <= general.GapRangeMax.Milliseconds;
    }

    /// <summary>All errors as one newline-separated string (batch error list, tooltips).</summary>
    public string GetErrors(SubtitleLineViewModel? prev, SubtitleLineViewModel? next)
    {
        var errors = new StringBuilder();
        foreach (var error in GetErrorList(prev, next))
        {
            errors.AppendLine(error.ToString());
        }

        return errors.ToString();
    }

    /// <summary>
    /// The errors on this line as typed entries, so "List errors" can count and filter
    /// by class. Same rules as <see cref="HasErrors"/>; keep the two in sync.
    /// </summary>
    public List<LineError> GetErrorList(SubtitleLineViewModel? prev, SubtitleLineViewModel? next)
    {
        var errors = new List<LineError>();
        var general = Se.Settings.General;
        var l = Se.Language.ErrorList;

        if (general.ColorTextTooManyLines)
        {
            var lineCount = GetLineCountForMaxLines();
            if (lineCount > general.MaxNumberOfLines)
            {
                errors.Add(new LineError(LineErrorType.TooManyLines, string.Format(l.DetailXGreaterThanY, lineCount, general.MaxNumberOfLines)));
            }
        }

        var cpsRounded = CpsRounded;
        if (cpsRounded > general.SubtitleMaximumCharactersPerSeconds && general.ColorCharactersPerSecond)
        {
            errors.Add(new LineError(LineErrorType.CharactersPerSecond, string.Format(l.DetailXGreaterThanY, cpsRounded, general.SubtitleMaximumCharactersPerSeconds)));
        }

        var durMsRounded = Math.Round(Duration.TotalMilliseconds, 3, MidpointRounding.AwayFromZero);
        if (durMsRounded <= 0)
        {
            // Reported on its own rather than also as "too short" - one row for one problem.
            errors.Add(new LineError(LineErrorType.ZeroDuration, string.Format(l.DetailXMs, durMsRounded)));
        }
        else if (durMsRounded < general.SubtitleMinimumDisplayMilliseconds && general.ColorDurationTooShort)
        {
            errors.Add(new LineError(LineErrorType.DurationTooShort, string.Format(l.DetailXLessThanY, durMsRounded, general.SubtitleMinimumDisplayMilliseconds)));
        }

        if (durMsRounded > general.SubtitleMaximumDisplayMilliseconds && general.ColorDurationTooLong)
        {
            errors.Add(new LineError(LineErrorType.DurationTooLong, string.Format(l.DetailXGreaterThanY, durMsRounded, general.SubtitleMaximumDisplayMilliseconds)));
        }

        if (general.ColorTextTooLong)
        {
            foreach (var line in GetStrippedLines())
            {
                var lineLength = SubtitleTextInfoHelper.GetLineLength(line);
                if (lineLength > general.SubtitleLineMaximumLength)
                {
                    errors.Add(new LineError(LineErrorType.LineTooLong, string.Format(l.DetailXGreaterThanY, SubtitleTextInfoHelper.FormatLength(lineLength), general.SubtitleLineMaximumLength)));
                }
            }
        }

        if (general.ColorTextTooWide)
        {
            var measureStyle = GetAssaMeasureStyle();
            var limit = GetPixelWidthLimit(general.ColorTextTooWidePixels, measureStyle);
            foreach (var pixelWidth in GetLinePixelWidths(measureStyle))
            {
                if (pixelWidth > limit)
                {
                    errors.Add(new LineError(LineErrorType.LineTooWide, string.Format(l.DetailXGreaterThanY, pixelWidth, limit)));
                }
            }
        }

        // Teletext page width - applies to EBU/teletext-sourced subtitles regardless of the
        // general "too long" setting, matching the teletext branch in HasTextError.
        if (UseTeletextLineLength)
        {
            var maxCharacters = Text.Contains("<font color=", StringComparison.OrdinalIgnoreCase)
                ? TeletextMaxCharactersWithColor
                : TeletextMaxCharacters;

            foreach (var line in GetStrippedLines())
            {
                if (line.Length > maxCharacters)
                {
                    errors.Add(new LineError(LineErrorType.LineTooLong, string.Format(l.DetailXGreaterThanY, line.Length, maxCharacters)));
                }
            }
        }

        if (prev != null)
        {
            AddGapError(errors, general, (StartTime - prev.EndTime).TotalMilliseconds, toPrevious: true);
        }

        if (next != null)
        {
            AddGapError(errors, general, (next.StartTime - EndTime).TotalMilliseconds, toPrevious: false);
        }

        AddTextQualityErrors(errors);

        if (GetMatchingCustomErrorRule() is { } customRule)
        {
            errors.Add(new LineError(LineErrorType.CustomRule, customRule.DisplayName));
        }

        return errors;
    }

    /// <summary>
    /// The gap rule for one side of the line, as GetErrorList reports it: overlap, else too short,
    /// else in the range to avoid. Adds nothing when the matching color option is off.
    /// </summary>
    private static void AddGapError(List<LineError> errors, SeGeneral general, double gapMs, bool toPrevious)
    {
        var l = Se.Language.ErrorList;
        if (gapMs < 0)
        {
            if (general.ColorTimeCodeOverlap)
            {
                errors.Add(MakeOverlapError(gapMs, toPrevious));
            }

            return;
        }

        var minGap = general.MinimumBetweenLines.GetMilliseconds();
        if (gapMs < minGap && general.ColorGapTooShort)
        {
            errors.Add(new LineError(LineErrorType.GapTooShort, string.Format(toPrevious ? l.DetailGapToPrevious : l.DetailGapToNext, Math.Round(gapMs, 3), minGap)));
        }
        else if (IsGapInColorRange(general, gapMs))
        {
            errors.Add(new LineError(LineErrorType.GapInRange, string.Format(toPrevious ? l.DetailGapInRangeToPrevious : l.DetailGapInRangeToNext, Math.Round(gapMs, 3), general.GapRangeMin.GetMilliseconds(), general.GapRangeMax.GetMilliseconds())));
        }
    }

    private static LineError MakeOverlapError(double gapMs, bool toPrevious)
    {
        var l = Se.Language.ErrorList;
        return new LineError(LineErrorType.Overlap, string.Format(toPrevious ? l.DetailOverlapFromPrevious : l.DetailOverlapToNext, Math.Round(-gapMs, 3)));
    }

    /// <summary>
    /// Why one grid cell is tinted, one "Label: detail" per line, or empty when it is not.
    /// Built on demand when the cell's tooltip opens (issue #17188), so it mirrors the
    /// matching *BackgroundBrush conditions exactly - keep the two in sync.
    /// </summary>
    public string GetCellErrorDetails(SubtitleGridErrorCell cell)
    {
        var general = Se.Settings.General;
        var l = Se.Language.ErrorList;
        var errors = new List<LineError>();
        var extra = new List<string>();

        switch (cell)
        {
            case SubtitleGridErrorCell.StartTime:
                if (HasTimeCodeGapError(general, PreviousGap))
                {
                    AddGapError(errors, general, PreviousGap, toPrevious: true);
                }

                break;
            case SubtitleGridErrorCell.EndTime:
                if (HasTimeCodeGapError(general, Gap))
                {
                    AddGapError(errors, general, Gap, toPrevious: false);
                }

                break;
            case SubtitleGridErrorCell.Gap:
                if (Gap < 0 && general.ColorGapTooShort)
                {
                    // The Gap cell tints an overlap as "too short" even with the overlap color off.
                    errors.Add(MakeOverlapError(Gap, toPrevious: false));
                }
                else if (Gap >= 0)
                {
                    AddGapError(errors, general, Gap, toPrevious: false);
                }

                break;
            case SubtitleGridErrorCell.Duration:
            {
                var cpsFallback = !general.ShowColumnCps || !IsCpsColumnVisible;
                foreach (var error in GetErrorList(null, null))
                {
                    if (error.Type is LineErrorType.ZeroDuration or LineErrorType.DurationTooShort or LineErrorType.DurationTooLong ||
                        (cpsFallback && error.Type == LineErrorType.CharactersPerSecond))
                    {
                        errors.Add(error);
                    }
                }

                break;
            }
            case SubtitleGridErrorCell.Text:
                if (!string.IsNullOrEmpty(Text))
                {
                    foreach (var error in GetErrorList(null, null))
                    {
                        if (error.Type is LineErrorType.TooManyLines or LineErrorType.LineTooLong or LineErrorType.LineTooWide or LineErrorType.CustomRule
                            or LineErrorType.DoublePunctuation or LineErrorType.DoubleSpace or LineErrorType.Asterisk)
                        {
                            errors.Add(error);
                        }
                    }
                }

                break;
            case SubtitleGridErrorCell.PixelWidth:
                if (IsPixelWidthExceeded(out var limit))
                {
                    errors.Add(new LineError(LineErrorType.LineTooWide, string.Format(l.DetailXGreaterThanY, PixelWidth, limit)));
                }

                break;
            case SubtitleGridErrorCell.Cps:
                foreach (var error in GetErrorList(null, null))
                {
                    if (error.Type == LineErrorType.CharactersPerSecond)
                    {
                        errors.Add(error);
                    }
                }

                break;
            case SubtitleGridErrorCell.Wpm:
                if (general.ColorWordsPerMinute && WordsPerMinute > general.SubtitleMaximumWordsPerMinute)
                {
                    extra.Add($"{l.WordsPerMinute}: {string.Format(l.DetailXGreaterThanY, Math.Round(WordsPerMinute), general.SubtitleMaximumWordsPerMinute)}");
                }

                break;
            case SubtitleGridErrorCell.ShotIn:
                if (_shotInWarning)
                {
                    extra.Add($"{l.StartTooCloseToShotChange}: {FormatShotChangeOffsetWithUnit(_shotInMs, _shotInFrames)}");
                }

                break;
            case SubtitleGridErrorCell.ShotOut:
                if (_shotOutWarning)
                {
                    extra.Add($"{l.EndTooCloseToShotChange}: {FormatShotChangeOffsetWithUnit(_shotOutMs, _shotOutFrames)}");
                }

                break;
        }

        if (errors.Count == 0 && extra.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        foreach (var error in errors)
        {
            if (sb.Length > 0)
            {
                sb.AppendLine();
            }

            sb.Append(error);
        }

        foreach (var line in extra)
        {
            if (sb.Length > 0)
            {
                sb.AppendLine();
            }

            sb.Append(line);
        }

        return sb.ToString();
    }

    private static string FormatShotChangeOffsetWithUnit(double ms, int frames)
    {
        var value = FormatShotChangeOffset(ms, frames);
        if (value.Length == 0)
        {
            return value;
        }

        var l = Se.Language.ErrorList;
        return string.Format(Se.Settings.General.UseFrameMode ? l.DetailXFrames : l.DetailXMs, value);
    }

    public void RefreshTimeCodes()
    {
        OnPropertyChanged(nameof(StartTime));
        OnPropertyChanged(nameof(EndTime));
        OnPropertyChanged(nameof(Duration));
        OnPropertyChanged(nameof(Gap));
        OnPropertyChanged(nameof(ShotInDisplay));
        OnPropertyChanged(nameof(ShotOutDisplay));
    }
}
