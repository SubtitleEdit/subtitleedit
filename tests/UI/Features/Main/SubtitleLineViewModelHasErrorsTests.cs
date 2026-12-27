using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Main;

/// <summary>
/// The error scans (list errors, go to next/previous error, batch convert's error list) ask
/// <see cref="SubtitleLineViewModel.HasErrors"/> instead of building the message with
/// <see cref="SubtitleLineViewModel.GetErrors"/>, so the two must agree on every line.
/// </summary>
public class SubtitleLineViewModelHasErrorsTests
{
    private static SubtitleLineViewModel Line(string text, double startMs, double endMs)
        => new()
        {
            Text = text,
            StartTime = TimeSpan.FromMilliseconds(startMs),
            EndTime = TimeSpan.FromMilliseconds(endMs),
        };

    private static List<SubtitleLineViewModel> MakeLines()
        => new()
        {
            Line("Hello there.", 1000, 3000),                                   // clean
            Line("Hi.", 3100, 3200),                                            // duration too short
            Line("A very long single line that is well past forty-three characters.", 4000, 12000), // too long + too long duration
            Line("Way too much text to read in this little time, honestly.", 12100, 12900), // cps/wpm
            Line("Line one" + Environment.NewLine + "Line two" + Environment.NewLine + "Line three", 13000, 16000), // too many lines
            Line("<i>Overlapping.</i>", 15500, 17000),                          // overlaps the previous line
            Line("Barely a gap.", 17005, 19000),                                // gap too short
            Line(string.Empty, 20000, 22000),                                   // empty text
            Line("{\\an8}Somewhere in Denmark", 22100, 24000),                  // clean, ssa tag
        };

    /// <summary>Returns how many lines have errors, so a test can prove it is not vacuous.</summary>
    private static int AssertAgrees(List<SubtitleLineViewModel> lines)
    {
        var withErrors = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            var prev = i > 0 ? lines[i - 1] : null;
            var next = i < lines.Count - 1 ? lines[i + 1] : null;
            var expected = !string.IsNullOrEmpty(lines[i].GetErrors(prev, next));

            Assert.True(
                expected == lines[i].HasErrors(prev, next),
                $"line {i} ('{lines[i].Text}'): GetErrors says {expected}, HasErrors says {!expected}");

            if (expected)
            {
                withErrors++;
            }
        }

        return withErrors;
    }

    [AvaloniaFact]
    public void HasErrors_MatchesGetErrors_WithAllRulesOn()
    {
        var originalSettings = Se.Settings;
        try
        {
            Se.Settings = new Se();
            var general = Se.Settings.General;
            general.ColorDurationTooShort = true;
            general.ColorDurationTooLong = true;
            general.ColorTextTooLong = true;
            general.ColorTextTooManyLines = true;
            general.ColorCharactersPerSecond = true;
            general.ColorWordsPerMinute = true;
            general.ColorTimeCodeOverlap = true;
            general.ColorGapTooShort = true;
            general.ColorTextTooWide = false; // font dependent, covered separately below

            var withErrors = AssertAgrees(MakeLines());
            Assert.True(withErrors >= 5, $"expected the battery to trip several rules, got {withErrors}");
        }
        finally
        {
            Se.Settings = originalSettings;
        }
    }

    [AvaloniaFact]
    public void HasErrors_MatchesGetErrors_WithTextTooWideOn()
    {
        var originalSettings = Se.Settings;
        try
        {
            Se.Settings = new Se();
            var general = Se.Settings.General;
            general.ColorTextTooWide = true;
            general.ColorTextTooWidePixels = 200; // narrow enough that longer lines trip it
            general.ColorTextTooWideFontName = "Arial";
            general.ColorTextTooWideFontSize = 40;

            var withErrors = AssertAgrees(MakeLines());
            Assert.True(withErrors >= 1, "expected at least one line to be too wide");
        }
        finally
        {
            Se.Settings = originalSettings;
        }
    }

    [AvaloniaFact]
    public void HasErrors_MatchesGetErrors_WithAllRulesOff()
    {
        var originalSettings = Se.Settings;
        try
        {
            Se.Settings = new Se();
            var general = Se.Settings.General;
            general.ColorDurationTooShort = false;
            general.ColorDurationTooLong = false;
            general.ColorTextTooLong = false;
            general.ColorTextTooWide = false;
            general.ColorTextTooManyLines = false;
            general.ColorCharactersPerSecond = false;
            general.ColorWordsPerMinute = false;
            general.ColorTimeCodeOverlap = false;
            general.ColorGapTooShort = false;

            var lines = MakeLines();
            Assert.Equal(0, AssertAgrees(lines));

            for (var i = 0; i < lines.Count; i++)
            {
                Assert.False(lines[i].HasErrors(i > 0 ? lines[i - 1] : null, i < lines.Count - 1 ? lines[i + 1] : null));
            }
        }
        finally
        {
            Se.Settings = originalSettings;
        }
    }

    /// <summary>
    /// GetErrors, the pixel width column and the text error verdict share one memo of the
    /// html-stripped lines, so an edited line must not keep answering for the old text.
    /// </summary>
    [AvaloniaFact]
    public void HasErrors_FollowsTextChange()
    {
        var originalSettings = Se.Settings;
        try
        {
            Se.Settings = new Se();
            Se.Settings.General.ColorTextTooLong = true;
            Se.Settings.General.SubtitleLineMaximumLength = 10;
            Se.Settings.General.ColorCharactersPerSecond = false;
            Se.Settings.General.ColorWordsPerMinute = false;
            Se.Settings.General.ColorDurationTooShort = false;
            Se.Settings.General.ColorDurationTooLong = false;

            var line = Line("Short", 1000, 3000);
            Assert.False(line.HasErrors(null, null));

            line.Text = "A line that is clearly longer than ten characters.";
            Assert.True(line.HasErrors(null, null));

            line.Text = "Short";
            Assert.False(line.HasErrors(null, null));
        }
        finally
        {
            Se.Settings = originalSettings;
        }
    }

    /// <summary>
    /// The teletext page-width rule (EBU-sourced subtitles) reddens the grid via HasErrors
    /// regardless of the general "too long" setting - the error list must report the same
    /// lines, or they silently vanish from "List errors" and batch convert's error list.
    /// </summary>
    [AvaloniaFact]
    public void HasErrors_MatchesGetErrors_WithTeletextLineLengthOn()
    {
        var originalSettings = Se.Settings;
        var originalTeletext = SubtitleLineViewModel.UseTeletextLineLength;
        try
        {
            Se.Settings = new Se();
            var general = Se.Settings.General;
            general.ColorDurationTooShort = false;
            general.ColorDurationTooLong = false;
            general.ColorTextTooLong = false;
            general.ColorTextTooWide = false;
            general.ColorTextTooManyLines = false;
            general.ColorCharactersPerSecond = false;
            general.ColorWordsPerMinute = false;
            general.ColorTimeCodeOverlap = false;
            general.ColorGapTooShort = false;
            SubtitleLineViewModel.UseTeletextLineLength = true;

            var lines = new List<SubtitleLineViewModel>
            {
                Line("Fits on a teletext row.", 1000, 3000),                              // 23 chars, clean
                Line("This line is longer than the thirty-seven characters a teletext row holds.", 4000, 8000),
                Line("<font color=\"#ffff00\">Exactly thirty-seven characters here!</font>", 9000, 12000), // 37 > 36 with color
            };

            var withErrors = AssertAgrees(lines);
            Assert.Equal(2, withErrors);

            var errors = lines[1].GetErrorList(lines[0], lines[2]);
            Assert.Contains(errors, e => e.Type == Nikse.SubtitleEdit.Features.Shared.ErrorList.LineErrorType.LineTooLong);
        }
        finally
        {
            Se.Settings = originalSettings;
            SubtitleLineViewModel.UseTeletextLineLength = originalTeletext;
        }
    }

    /// <summary>The pixel width column reads the same memo, so it must follow the text too.</summary>
    [AvaloniaFact]
    public void PixelWidth_FollowsTextChange()
    {
        var originalSettings = Se.Settings;
        try
        {
            Se.Settings = new Se();
            Se.Settings.General.ShowColumnPixelWidth = true;
            Se.Settings.General.ColorTextTooWideFontName = "Arial";
            Se.Settings.General.ColorTextTooWideFontSize = 40;

            var line = Line("Hi", 1000, 3000);
            var narrow = line.PixelWidth;

            line.Text = "A considerably wider line of text than the first one.";
            var wide = line.PixelWidth;

            Assert.True(wide > narrow, $"expected the wider text to measure wider, got {wide} <= {narrow}");
        }
        finally
        {
            Se.Settings = originalSettings;
        }
    }

    private const string AssaHeaderWithStyles =
        "[Script Info]\r\nScriptType: v4.00+\r\nPlayResX: 1920\r\nPlayResY: 1080\r\n\r\n" +
        "[V4+ Styles]\r\n" +
        "Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding\r\n" +
        "Style: Default,Arial,60,&H00FFFFFF,&H0000FFFF,&H00000000,&H00000000,0,0,0,0,100,100,0,0,1,2,2,2,10,10,10,1\r\n" +
        "Style: Small,Arial,30,&H00FFFFFF,&H0000FFFF,&H00000000,&H00000000,0,0,0,0,100,100,0,0,1,2,2,2,10,10,10,1\r\n\r\n" +
        "[Events]\r\nFormat: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text\r\n";

    private const string WideText = "A rather long line of subtitle text here";

    /// <summary>
    /// {\fs30} on a size-60 style draws the text at half size, so the pixel width (column, red
    /// cell and error list) must shrink with it rather than measure the stripped text (#17444).
    /// </summary>
    [AvaloniaFact]
    public void PixelWidth_AssaFontSizeTag_ShrinksWidth()
    {
        var originalSettings = Se.Settings;
        try
        {
            Se.Settings = new Se();
            var general = Se.Settings.General;
            general.ShowColumnPixelWidth = true;
            general.ColorTextTooWide = true;
            general.ColorTextTooWideFontName = "Arial";
            general.ColorTextTooWideFontSize = 40;

            var plainWidth = Line(WideText, 1000, 6000).PixelWidth;
            var tagged = Line("{\\fs30}" + WideText, 1000, 6000);
            tagged.Style = "Default";

            // Not ASSA: tags are stripped and the line measures as before.
            Assert.Equal(plainWidth, tagged.PixelWidth);

            SubtitleLineViewModel.AssaHeaderProvider = () => AssaHeaderWithStyles;
            var halfWidth = tagged.PixelWidth;
            var plain = Line(WideText, 1000, 6000);
            Assert.True(halfWidth > 0);
            Assert.InRange(plain.PixelWidth, halfWidth * 2 - 1, halfWidth * 2);

            // Only the untagged line exceeds a limit between the two widths.
            general.ColorTextTooWidePixels = (plain.PixelWidth + halfWidth) / 2;
            Assert.True(plain.HasErrors(null, null));
            Assert.False(string.IsNullOrEmpty(plain.GetErrors(null, null)));
            Assert.False(tagged.HasErrors(null, null));
            Assert.True(string.IsNullOrEmpty(tagged.GetErrors(null, null)));
        }
        finally
        {
            Se.Settings = originalSettings;
            SubtitleLineViewModel.AssaHeaderProvider = null;
        }
    }

    [AvaloniaFact]
    public void PixelWidth_AssaUsesStyleUntilAnAbsoluteSizeOverridesIt()
    {
        var originalSettings = Se.Settings;
        var originalProvider = SubtitleLineViewModel.AssaHeaderProvider;
        try
        {
            Se.Settings = new Se();
            var general = Se.Settings.General;
            general.ColorTextTooWide = true;
            general.ColorTextTooWideFontSize = 40;
            SubtitleLineViewModel.AssaHeaderProvider = () => AssaHeaderWithStyles;

            var line = Line(WideText, 1000, 6000);
            line.Style = "Default";
            var large = line.PixelWidth;
            var tagged = Line(@"{\fs30}" + WideText, 1000, 6000);
            tagged.Style = "Default";
            var small = tagged.PixelWidth;
            Assert.True(small > 0 && small < large);
            general.ColorTextTooWidePixels = small;
            Assert.True(line.HasErrors(null, null));

            var changes = new List<string?>();
            line.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
            line.Style = "Small";
            Assert.Contains(nameof(line.PixelWidth), changes);
            Assert.Contains(nameof(line.TextBackgroundBrush), changes);
            Assert.Equal(small, line.PixelWidth);
            Assert.False(line.HasErrors(null, null));
            Assert.Empty(line.GetErrors(null, null));
            tagged.Style = "Small";
            Assert.Equal(small, tagged.PixelWidth);

            general.ColorTextTooWideFontSize = 90;
            Assert.Equal(small, line.PixelWidth);
            Assert.Equal(small, tagged.PixelWidth);

            SubtitleLineViewModel.AssaHeaderProvider = null;
            var plain = line.PixelWidth;
            general.ColorTextTooWideFontSize = 40;
            Assert.True(line.PixelWidth < plain);
        }
        finally
        {
            Se.Settings = originalSettings;
            SubtitleLineViewModel.AssaHeaderProvider = originalProvider;
        }
    }

    [AvaloniaFact]
    public void PixelWidth_UsesTheWritersFallbackForUnassignedAndMissingStyles()
    {
        var originalSettings = Se.Settings;
        var originalProvider = SubtitleLineViewModel.AssaHeaderProvider;
        try
        {
            Se.Settings = new Se();
            Se.Settings.General.ShowColumnPixelWidth = true;
            var header = AssaHeaderWithStyles.Replace("Style: Default,", "Style: Large,")
                .Replace("Style: Small,", "Style: Default,");
            SubtitleLineViewModel.AssaHeaderProvider = () => header;
            var line = Line(WideText, 1000, 6000);
            var first = line.PixelWidth;
            line.Style = "Missing";
            var fallback = line.PixelWidth;
            Assert.True(fallback > 0);
            Assert.InRange(first, fallback * 2 - 1, fallback * 2);
            line.Style = "Default";
            Assert.Equal(fallback, line.PixelWidth);

            header = "[V4 Styles]\r\n" +
                     "Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, TertiaryColour, BackColour, Bold, Italic, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, AlphaLevel, Encoding\r\n" +
                     "Style: Large,Arial,60,0,0,0,0,0,0,1,1,0,2,10,10,10,0,1\r\n" +
                     "Style: Default,Arial,30,0,0,0,0,0,0,1,1,0,2,10,10,10,0,1\r\n";
            line.Style = string.Empty;
            Assert.Equal(fallback, line.PixelWidth);
            line.Style = "Large";
            Assert.Equal(first, line.PixelWidth);
        }
        finally
        {
            Se.Settings = originalSettings;
            SubtitleLineViewModel.AssaHeaderProvider = originalProvider;
        }
    }

    [AvaloniaTheory]
    [InlineData("", 384)]
    [InlineData("PlayResX: 400", 400)]
    [InlineData("PlayResY: 300", 400)]
    public void AssaTooWide_UsesTheSmallerOfScriptWidthAndUserLimit(string resolution, int limit)
    {
        var originalSettings = Se.Settings;
        var originalProvider = SubtitleLineViewModel.AssaHeaderProvider;
        try
        {
            Se.Settings = new Se();
            var general = Se.Settings.General;
            general.ColorTextTooWide = true;
            var header = AssaHeaderWithStyles.Replace("PlayResX: 1920\r\nPlayResY: 1080", resolution);
            SubtitleLineViewModel.AssaHeaderProvider = () => header;
            var line = Line("WWWWWWWWWWWW", 1000, 6000);
            var width = line.PixelWidth;
            Assert.InRange(width, limit + 1, general.ColorTextTooWidePixels);
            Assert.True(line.HasErrors(null, null));
            Assert.Contains(limit.ToString(), line.GetErrors(null, null));

            // Only the resolution changes. Cached errors must follow the new canvas.
            header = AssaHeaderWithStyles;
            Assert.Equal(width, line.PixelWidth);
            Assert.False(line.HasErrors(null, null));
            Assert.Empty(line.GetErrors(null, null));

            general.ColorTextTooWidePixels = width - 1;
            Assert.True(line.HasErrors(null, null));
            Assert.Contains((width - 1).ToString(), line.GetErrors(null, null));
        }
        finally
        {
            Se.Settings = originalSettings;
            SubtitleLineViewModel.AssaHeaderProvider = originalProvider;
        }
    }

    [AvaloniaFact]
    public void PixelWidth_AssaFollowsStyleEditsAndHorizontalOverrides()
    {
        var originalSettings = Se.Settings;
        var originalProvider = SubtitleLineViewModel.AssaHeaderProvider;
        try
        {
            Se.Settings = new Se();
            var general = Se.Settings.General;
            general.ColorTextTooWide = true;
            var header = AssaHeaderWithStyles;
            SubtitleLineViewModel.AssaHeaderProvider = () => header;
            var line = Line(WideText, 1000, 6000);
            var width = line.PixelWidth;
            Assert.True(width > 0);
            general.ColorTextTooWidePixels = width - 1;
            Assert.True(line.HasErrors(null, null));

            header = header.Replace(",100,100,", ",50,100,");
            Assert.InRange(line.PixelWidth * 2, width, width + 1);
            Assert.False(line.HasErrors(null, null));
            line.Text = @"{\fscx100}" + WideText;
            Assert.Equal(width, line.PixelWidth);
        }
        finally
        {
            Se.Settings = originalSettings;
            SubtitleLineViewModel.AssaHeaderProvider = originalProvider;
        }
    }

    /// <summary>Repeated \N lifts a subtitle up the screen - empty \N lines are not text lines (#15531).</summary>
    [AvaloniaTheory]
    [InlineData("Hello\\N\\N\\N\\N", 1)]
    [InlineData("\\N\\N\\N{\\i1}\\N\\hHello", 1)]
    [InlineData("Line one\\NLine two\\N\\N", 2)]
    [InlineData("Line one\\NLine two\\NLine three", 3)]
    [InlineData("Line one\r\n\r\nLine two", 3)] // a real empty line still counts
    [InlineData("Line one\r\nLine two\\N\\N", 2)]
    public void TooManyLines_IgnoresEmptyAssaHardBreakLines(string text, int expectedLineCount)
    {
        var originalSettings = Se.Settings;
        var originalSkip = SubtitleLineViewModel.SkipEmptyLinesInLineCount;
        try
        {
            // No ASSA/SSA file open - otherwise every empty line is skipped, including the real one.
            SubtitleLineViewModel.SkipEmptyLinesInLineCount = false;
            Se.Settings = new Se();
            var general = Se.Settings.General;
            general.ColorDurationTooShort = false;
            general.ColorDurationTooLong = false;
            general.ColorTextTooLong = false;
            general.ColorTextTooWide = false;
            general.ColorTextTooManyLines = true;
            general.ColorCharactersPerSecond = false;
            general.ColorWordsPerMinute = false;
            general.ColorTimeCodeOverlap = false;
            general.ColorGapTooShort = false;
            general.MaxNumberOfLines = 2;

            var line = Line(text, 1000, 5000);
            Assert.Equal(expectedLineCount, line.GetLineCountForMaxLines());
            Assert.Equal(expectedLineCount > 2, line.HasErrors(null, null));
            Assert.Equal(expectedLineCount > 2, !string.IsNullOrEmpty(line.GetErrors(null, null)));
        }
        finally
        {
            SubtitleLineViewModel.SkipEmptyLinesInLineCount = originalSkip;
            Se.Settings = originalSettings;
        }
    }

    /// <summary>
    /// The ASSA loader turns \N into real line breaks, so after save + reopen the lift-up lines are
    /// real empty lines - with an ASSA/SSA file open they must not count either (#15531).
    /// </summary>
    [AvaloniaTheory]
    [InlineData("\\N\\N\\NHello", 1)]                 // as typed
    [InlineData("\n\n\nHello", 1)]                     // as loaded from the file
    [InlineData("Line one\n\nLine two", 2)]
    [InlineData("Line one\r\n{\\i1}\r\nLine two\\N\\N", 2)]
    [InlineData("Line one\nLine two\nLine three", 3)]
    public void TooManyLines_AssaFileOpen_IgnoresAllEmptyLines(string text, int expectedLineCount)
    {
        var originalSettings = Se.Settings;
        var originalSkip = SubtitleLineViewModel.SkipEmptyLinesInLineCount;
        try
        {
            Se.Settings = new Se();
            var general = Se.Settings.General;
            general.ColorDurationTooShort = false;
            general.ColorDurationTooLong = false;
            general.ColorTextTooLong = false;
            general.ColorTextTooWide = false;
            general.ColorTextTooManyLines = true;
            general.ColorCharactersPerSecond = false;
            general.ColorWordsPerMinute = false;
            general.ColorTimeCodeOverlap = false;
            general.ColorGapTooShort = false;
            general.MaxNumberOfLines = 2;

            SubtitleLineViewModel.SkipEmptyLinesInLineCount = true;
            var line = Line(text, 1000, 5000);
            Assert.Equal(expectedLineCount, line.GetLineCountForMaxLines());
            Assert.Equal(expectedLineCount > 2, line.HasErrors(null, null));
            Assert.Equal(expectedLineCount > 2, !string.IsNullOrEmpty(line.GetErrors(null, null)));
        }
        finally
        {
            SubtitleLineViewModel.SkipEmptyLinesInLineCount = originalSkip;
            Se.Settings = originalSettings;
        }
    }

    /// <summary>Round trip through the real ASSA writer/loader: the reopened line is still one line.</summary>
    [AvaloniaFact]
    public void TooManyLines_AssaSavedAndReopened_StillOneLine()
    {
        var originalSkip = SubtitleLineViewModel.SkipEmptyLinesInLineCount;
        try
        {
            var format = new Nikse.SubtitleEdit.Core.SubtitleFormats.AdvancedSubStationAlpha();
            var subtitle = new Nikse.SubtitleEdit.Core.Common.Subtitle();
            subtitle.Paragraphs.Add(new Nikse.SubtitleEdit.Core.Common.Paragraph("\\N\\N\\NHello", 1000, 3000));
            var raw = format.ToText(subtitle, "test");

            var reopened = new Nikse.SubtitleEdit.Core.Common.Subtitle();
            format.LoadSubtitle(reopened, new List<string>(raw.SplitToLines()), "test.ass");
            var loadedText = reopened.Paragraphs[0].Text;
            Assert.DoesNotContain("\\N", loadedText); // the loader really did convert them

            var line = new SubtitleLineViewModel(reopened.Paragraphs[0], format);
            SubtitleLineViewModel.SkipEmptyLinesInLineCount = false;
            Assert.Equal(4, line.GetLineCountForMaxLines()); // non-ASSA rule: real empty lines count
            SubtitleLineViewModel.SkipEmptyLinesInLineCount = true;
            Assert.Equal(1, line.GetLineCountForMaxLines());
        }
        finally
        {
            SubtitleLineViewModel.SkipEmptyLinesInLineCount = originalSkip;
        }
    }
    [AvaloniaTheory]
    [InlineData(false, 80, false)]  // 2 frames: closed gap, fine
    [InlineData(false, 120, true)]  // 3 frames: min, inclusive
    [InlineData(false, 300, true)]
    [InlineData(false, 480, true)]  // 12 frames: max, inclusive
    [InlineData(false, 520, false)] // 13 frames: open gap, fine
    [InlineData(true, 79, false)]
    [InlineData(true, 120, true)]
    [InlineData(true, 480, true)]
    [InlineData(true, 481, false)]
    public void GapInRange_InclusiveRange(bool msMode, double gapMs, bool expected)
    {
        var originalSettings = Se.Settings;
        var originalFrameRate = Configuration.Settings.General.CurrentFrameRate;
        try
        {
            Se.Settings = new Se();
            Configuration.Settings.General.CurrentFrameRate = 25;
            var general = Se.Settings.General;
            general.UseFrameMode = !msMode;
            general.ColorGapTooShort = false;
            general.ColorGapInRange = true;
            general.GapRangeMin = new MsOrFramesValue { Milliseconds = 80, Frames = 3 };
            general.GapRangeMax = new MsOrFramesValue { Milliseconds = 480, Frames = 12 };

            Assert.Equal(expected, SubtitleLineViewModel.IsGapInColorRange(general, gapMs));

            var lines = new List<SubtitleLineViewModel>
            {
                Line("First.", 1000, 2000),
                Line("Second.", 2000 + gapMs, 4000),
            };
            lines[0].Gap = gapMs;
            Assert.Equal(expected, lines[0].HasErrors(null, lines[1]));
            Assert.Equal(expected, lines[1].HasErrors(lines[0], null));
            Assert.Equal(expected, lines[0].GetErrors(null, lines[1]).Contains(Se.Language.ErrorList.GapInRange));
            Assert.Equal(expected, lines[0].AccessibleErrorText.Contains("gap in range"));
            AssertAgrees(lines);

            general.ColorGapInRange = false;
            Assert.False(SubtitleLineViewModel.IsGapInColorRange(general, gapMs));
        }
        finally
        {
            Configuration.Settings.General.CurrentFrameRate = originalFrameRate;
            Se.Settings = originalSettings;
        }
    }

    [AvaloniaFact]
    public void GapInRange_LastLineGapIsNotInRange()
    {
        var general = new SeGeneral { ColorGapInRange = true, UseFrameMode = true };
        Assert.False(SubtitleLineViewModel.IsGapInColorRange(general, double.MaxValue));
        Assert.False(SubtitleLineViewModel.IsGapInColorRange(general, -40));
    }

    /// <summary>
    /// #17140: the Gap column is hidden by default, so "gap too short"/"gap in range" must
    /// also tint the Hide cell of the line and the Show cell of the next line - but only while
    /// the Gap column is hidden (otherwise the Gap cell shows it).
    /// </summary>
    [AvaloniaTheory]
    [InlineData(0, false, false, true)]   // touching lines, too short (the issue)
    [InlineData(40, false, false, true)]
    [InlineData(200, false, false, false)] // fine gap
    [InlineData(200, false, true, true)]   // gap in range
    [InlineData(0, true, false, false)]    // Gap column visible: only the Gap cell is tinted
    public void GapError_TintsShowHideCells_WhenGapColumnHidden(double gapMs, bool showGapColumn, bool colorInRange, bool expectedTint)
    {
        var originalSettings = Se.Settings;
        try
        {
            Se.Settings = new Se();
            var general = Se.Settings.General;
            general.UseFrameMode = false;
            general.ShowColumnGap = showGapColumn;
            general.ColorGapTooShort = true;
            general.MinimumBetweenLines = new MsOrFramesValue { Milliseconds = 80, Frames = 2 };
            general.ColorGapInRange = colorInRange;
            general.GapRangeMin = new MsOrFramesValue { Milliseconds = 100, Frames = 3 };
            general.GapRangeMax = new MsOrFramesValue { Milliseconds = 300, Frames = 8 };

            var first = Line("First.", 1000, 2000);
            var second = Line("Second.", 2000 + gapMs, 4000);
            // First/last line: no neighbour (same as SubtitleTextInfoHelper sets them).
            first.PreviousGap = double.MaxValue;
            first.Gap = gapMs;
            second.PreviousGap = gapMs;
            second.Gap = double.MaxValue;

            var clean = Line("Clean.", 0, 500);
            clean.Gap = double.MaxValue;
            var transparent = clean.EndTimeBackgroundBrush;
            Assert.Equal(expectedTint, !ReferenceEquals(transparent, first.EndTimeBackgroundBrush));
            Assert.Equal(expectedTint, !ReferenceEquals(transparent, second.StartTimeBackgroundBrush));
            Assert.Same(transparent, first.StartTimeBackgroundBrush);
            Assert.Same(transparent, second.EndTimeBackgroundBrush);

            // The error list still reports it either way.
            Assert.Equal(expectedTint || showGapColumn, first.HasErrors(null, second));
        }
        finally
        {
            Se.Settings = originalSettings;
        }
    }
}
