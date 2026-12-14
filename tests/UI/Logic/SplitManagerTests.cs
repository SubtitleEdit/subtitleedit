using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Enums;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System.Collections.ObjectModel;

namespace UITests.Logic;

public class SplitManagerTests : IDisposable
{
    // Nearly every test below zeroes the minimum gap and none of them put it back, so the whole
    // rest of the run inherited gap 0 - and the next MainView host mirrored it into libse's
    // Configuration.Settings, where FixShortDisplayTimes (Fix common errors, speech-to-text post
    // processing) then extended lines it must not touch (CI flake, order-dependent).
    private readonly int _minimumBetweenLinesMs = Se.Settings.General.MinimumBetweenLines.Milliseconds;
    private readonly int _minimumBetweenLinesFrames = Se.Settings.General.MinimumBetweenLines.Frames;
    private readonly string _splitBehavior = Se.Settings.Tools.SplitBehavior;

    public void Dispose()
    {
        Se.Settings.Tools.SplitBehavior = _splitBehavior;
        Se.Settings.General.MinimumBetweenLines.Milliseconds = _minimumBetweenLinesMs;
        Se.Settings.General.MinimumBetweenLines.Frames = _minimumBetweenLinesFrames;
    }

    private static SubtitleLineViewModel MakeSubtitle(string text, double startSec, double endSec) =>
        new()
        {
            Text = text,
            StartTime = TimeSpan.FromSeconds(startSec),
            EndTime = TimeSpan.FromSeconds(endSec),
        };

    [Fact]
    public void Split_SingleLineSingleWord_SplitsIntoTwoSubtitles()
    {
        // Arrange
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("Hello world", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        // Act
        manager.Split(subtitles, subtitle, "en");

        // Assert
        Assert.Equal(2, subtitles.Count);
        Assert.False(string.IsNullOrWhiteSpace(subtitles[0].Text));
        Assert.False(string.IsNullOrWhiteSpace(subtitles[1].Text));
    }

    [Fact]
    public void Split_TwoLineText_SplitsOnLineBreak()
    {
        // Arrange
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"First line{Environment.NewLine}Second line", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        // Act
        manager.Split(subtitles, subtitle, languageCode: "en");

        // Assert
        Assert.Equal(2, subtitles.Count);
        Assert.Equal("First line", subtitles[0].Text);
        Assert.Equal("Second line", subtitles[1].Text);
    }

    [Fact]
    public void Split_WithTextIndex_SplitsAtIndex()
    {
        // Arrange
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("Hello world", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        // Act
        manager.Split(subtitles, subtitle, textIndex: 5, languageCode: "en");

        // Assert
        Assert.Equal(2, subtitles.Count);
        Assert.Equal("Hello", subtitles[0].Text);
        Assert.Equal("world", subtitles[1].Text);
    }

    [Fact]
    public void Split_WithTextIndex_AppliesConfiguredContinuationStyle()
    {
        var originalContinuationStyle = Se.Settings.General.ContinuationStyle;
        try
        {
            Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
            Se.Settings.General.ContinuationStyle = nameof(ContinuationStyle.OnlyTrailingEllipsis);
            var manager = new SplitManager();
            var subtitle = MakeSubtitle("Hello world foo bar", 1, 3);
            var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

            manager.Split(subtitles, subtitle, textIndex: 15, languageCode: "en");

            Assert.Equal("Hello world foo…", subtitles[0].Text);
            Assert.Equal("bar", subtitles[1].Text);
        }
        finally
        {
            Se.Settings.General.ContinuationStyle = originalContinuationStyle;
        }
    }

    [Fact]
    public void Split_WithoutSecondHalf_DoesNotAddContinuationMarker()
    {
        var originalContinuationStyle = Se.Settings.General.ContinuationStyle;
        try
        {
            Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
            Se.Settings.General.ContinuationStyle = nameof(ContinuationStyle.OnlyTrailingEllipsis);
            var manager = new SplitManager();
            var subtitle = MakeSubtitle("Hello", 1, 3);
            var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

            manager.Split(subtitles, subtitle, textIndex: subtitle.Text.Length, languageCode: "en");

            Assert.Equal("Hello", subtitles[0].Text);
            Assert.Equal(string.Empty, subtitles[1].Text);
        }
        finally
        {
            Se.Settings.General.ContinuationStyle = originalContinuationStyle;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)] // at the end of the text
    [InlineData(-2)] // before trailing whitespace
    public void Split_WithTextIndexAtEitherEnd_SplitsAtLineBreak(int textIndex)
    {
        // #14962: "split at video and text box position" with the caret still at the end put
        // both lines in the first half. Either end now falls back to the line break.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("My assistant and\nmy effects supervisor. ", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var index = textIndex >= 0 ? textIndex : subtitle.Text.Length + textIndex + 1;

        manager.Split(subtitles, subtitle, videoPositionSeconds: 2.5, textIndex: index, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal("My assistant and", subtitles[0].Text);
        Assert.Equal("my effects supervisor.", subtitles[1].Text);
        Assert.Equal(2.5, subtitles[1].StartTime.TotalSeconds, 3);
    }

    [Theory]
    [InlineData(-1)] // at the end of the text
    [InlineData(-2)] // before trailing whitespace
    public void Split_AllowEmptySecond_CaretAtEnd_KeepsAllTextInFirst(int fromEnd)
    {
        // #16095: SE 4's split at video and text box position with the caret at the end.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("My assistant and\nmy effects supervisor. ", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, 2.5, subtitle.Text.Length + fromEnd + 1, "en", null, allowEmptySecond: true);

        Assert.Equal(2, subtitles.Count);
        Assert.Equal("My assistant and\nmy effects supervisor.", subtitles[0].Text);
        Assert.Equal(string.Empty, subtitles[1].Text);
        Assert.Equal(2.5, subtitles[1].StartTime.TotalSeconds, 3);
    }

    [Theory]
    [InlineData(0)] // caret at the start still falls back to the line break
    [InlineData(5)] // caret inside the text splits there as usual
    public void Split_AllowEmptySecond_CaretNotAtEnd_Unchanged(int textIndex)
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("Hello there\nmy friend.", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, 2.5, textIndex, "en", null, allowEmptySecond: true);

        Assert.Equal(2, subtitles.Count);
        Assert.False(string.IsNullOrWhiteSpace(subtitles[0].Text));
        Assert.False(string.IsNullOrWhiteSpace(subtitles[1].Text));
        if (textIndex == 0)
        {
            Assert.Equal("Hello there", subtitles[0].Text);
            Assert.Equal("my friend.", subtitles[1].Text);
        }
    }

    [Fact]
    public void Split_WithVideoPosition_UsesVideoPositionAsTimeSplitPoint()
    {
        // Arrange
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("Hello world", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        // Act – split at 2.0 seconds, which is inside the subtitle
        manager.Split(subtitles, subtitle, videoPositionSeconds: 2.0, languageCode: "en");

        // Assert
        Assert.Equal(2, subtitles.Count);
        Assert.Equal(2000.0, subtitles[1].StartTime.TotalMilliseconds, 1);
    }

    [Fact]
    public void Split_SubtitleNotInCollection_DoesNotModifyCollection()
    {
        // Arrange
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("Hello world", 1, 3);
        var other = MakeSubtitle("Other", 4, 5);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { other };

        // Act
        manager.Split(subtitles, subtitle, languageCode: "en");

        // Assert
        Assert.Single(subtitles);
    }

    [Fact]
    public void Split_InsertsNewSubtitleDirectlyAfterOriginal()
    {
        // Arrange
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var first = MakeSubtitle("First subtitle", 0, 2);
        var second = MakeSubtitle("Third subtitle", 5, 7);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { first, second };

        // Act
        manager.Split(subtitles, first, languageCode: "en");

        // Assert
        Assert.Equal(3, subtitles.Count);
        Assert.Equal(second, subtitles[2]);
    }

    [Fact]
    public void Split_TimingsAreConsistent_NewSubtitleStartsAfterOriginalEnd()
    {
        // Arrange
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("Hello world", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        // Act
        manager.Split(subtitles, subtitle, languageCode: "en");

        // Assert
        Assert.True(subtitles[1].StartTime >= subtitles[0].EndTime);
    }

    [Fact]
    public void Split_TwoLineDialogText_StripsLeadingDashesFromBothParts()
    {
        // Arrange – two lines where the second starts with a dash and the first ends
        // with a sentence-ending period, so IsDialog returns true.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        Configuration.Settings.General.DialogStyle = DialogType.DashBothLinesWithSpace;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"- Hello there.{Environment.NewLine}- Hi back.", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        // Act
        manager.Split(subtitles, subtitle, languageCode: "en");

        // Assert – dashes and leading spaces are stripped from both parts
        Assert.Equal(2, subtitles.Count);
        Assert.Equal("Hello there.", subtitles[0].Text);
        Assert.Equal("Hi back.", subtitles[1].Text);
    }

    [Fact]
    public void Split_TwoLineDialogText_WithTextIndex_StripsLeadingDashesFromBothParts()
    {
        // Arrange – two-line dialog, split at the text-box cursor position
        // (textIndex points between the two dialog lines).
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        Configuration.Settings.General.DialogStyle = DialogType.DashBothLinesWithSpace;
        var manager = new SplitManager();
        var text = $"- Hello there.{Environment.NewLine}- Hi back.";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(Environment.NewLine, StringComparison.Ordinal) + Environment.NewLine.Length;

        // Act – split at video position + text-box cursor position
        manager.Split(subtitles, subtitle, videoPositionSeconds: 2.0, textIndex: cursor, languageCode: "en");

        // Assert – leading dialog dashes are stripped from both parts
        Assert.Equal(2, subtitles.Count);
        Assert.Equal("Hello there.", subtitles[0].Text);
        Assert.Equal("Hi back.", subtitles[1].Text);
    }

    [Theory]
    [InlineData("- with the pickleball.", "\r\n\r\n", "- Yeah, no, I love this.", "with the pickleball.", "Yeah, no, I love this.")]
    [InlineData("<i>- Hello.</i>", "\n  \n\n", "- Hi!", "<i>Hello.</i>", "Hi!")]
    [InlineData("- First.", "\n\n", "Second.", "- First.", "Second.")]
    public void Split_BlankLinesBetweenSpeakers_UsesDialogRules(string first, string gap, string second, string expectedFirst, string expectedSecond)
    {
        foreach (var cursor in new[] { -1, first.Length + gap.IndexOf('\n') + 1 })
        {
            var subtitle = MakeSubtitle(first + gap + second, 1, 3);
            var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

            new SplitManager().Split(subtitles, subtitle, videoPositionSeconds: 2, textIndex: cursor, languageCode: "en");

            Assert.Equal(expectedFirst, subtitles[0].Text);
            Assert.Equal(expectedSecond, subtitles[1].Text);
        }
    }

    [Fact]
    public void Split_InsideSpeakerBeforeBlankLine_KeepsDialogDashes()
    {
        var text = "- Wait! Come back.\n\n- Why?";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        new SplitManager().Split(subtitles, subtitle, videoPositionSeconds: 2, textIndex: "- Wait!".Length, languageCode: "en");

        Assert.Equal("- Wait!", subtitles[0].Text);
        Assert.Equal("Come back.\n\n- Why?", subtitles[1].Text.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Split_TwoLineNonDialogText_KeepsBothLinesAsIs()
    {
        // Arrange – two plain lines with no leading dashes, so IsDialog returns false.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        Configuration.Settings.General.DialogStyle = DialogType.DashBothLinesWithSpace;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"First line{Environment.NewLine}Second line", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        // Act
        manager.Split(subtitles, subtitle, languageCode: "en");

        // Assert – lines are kept verbatim (only trimmed)
        Assert.Equal(2, subtitles.Count);
        Assert.Equal("First line", subtitles[0].Text);
        Assert.Equal("Second line", subtitles[1].Text);
    }

    // FixTags tests

    [Fact]
    public void Split_BoldTagOpenInFirstPart_IsClosedAndReopenedInSecond()
    {
        // Arrange – the split happens at the word boundary; <b> in text1 must be closed and re-opened in text2
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"<b>Hello world</b>", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        // Act – split at textIndex so <b> stays in text1
        manager.Split(subtitles, subtitle, textIndex: 9, languageCode: "en");

        // Assert – text1 should be closed with </b> and text2 should start with <b>
        Assert.Contains("</b>", subtitles[0].Text, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("<b>", subtitles[1].Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Split_ItalicTagOpenInFirstLine_ClosedAndReopenedInSecondLine()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"<i>First line{Environment.NewLine}Second line</i>", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Contains("</i>", subtitles[0].Text, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("<i>", subtitles[1].Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Split_EbuBoxTagOpenInFirstLine_ClosedAndReopenedInSecondLine()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"<box>First line{Environment.NewLine}Second line</box>", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Contains("</box>", subtitles[0].Text, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("<box>", subtitles[1].Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Split_UnderlineTagOpenInFirstLine_ClosedAndReopenedInSecondLine()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"<u>First line{Environment.NewLine}Second line</u>", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Contains("</u>", subtitles[0].Text, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("<u>", subtitles[1].Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Split_AlreadyClosedTagInFirstLine_NotDuplicated()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"<b>First</b> line{Environment.NewLine}Second line", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        // text1 already has matching </b>, so no extra closing tag should be added
        var countClose = subtitles[0].Text.Split(["</b>", "</B>"], StringSplitOptions.None).Length - 1;
        Assert.Equal(1, countClose);
        // text2 should NOT start with <b> since the tag was properly closed in text1
        Assert.DoesNotContain("<b>", subtitles[1].Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Split_FontTagOpenInFirstLine_ClosedAndReopenedInSecondLine()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"<font color=\"red\">First line{Environment.NewLine}Second line</font>", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Contains("</font>", subtitles[0].Text, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("<font", subtitles[1].Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Split_NoTagsInText_TextUnchanged()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"Hello world{Environment.NewLine}How are you", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Equal("Hello world", subtitles[0].Text);
        Assert.Equal("How are you", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaBoldTagActiveInFirstLine_PropagatedToSecondLine()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($@"{{\b1}}First line{Environment.NewLine}Second line", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Contains(@"\b1}", subtitles[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Split_AssaMergedItalicAndColorBlock_BothPropagatedToSecondLine()
    {
        // #14800: the ASSA reader merges "{\i1}{\c&H00ff00&}" into one block, and the
        // italic toggle (no longer last in the block) was dropped from the second half.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\i1\c&H00ff00&}Take out the camera. We can do it here.{\c}{\i0}";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf("We", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\i1\c&H00ff00&}Take out the camera.", subtitles[0].Text);
        Assert.Equal(@"{\i1}{\c&H00ff00&}We can do it here.{\c}{\i0}", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaColorResetInFirstLine_NotPropagatedToSecondLine()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($@"{{\c&H00ff00&}}First{{\c}} line{Environment.NewLine}Second line", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Equal("Second line", subtitles[1].Text);
    }

    [Fact]
    public void Split_TwoLineDialogText_WithAssaTags_StripsLeadingDashesFromBothParts()
    {
        // #14800: "{\i1}- Hi!{\i0}" kept its dash because the dash trim did not skip the tag.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        Configuration.Settings.General.DialogStyle = DialogType.DashBothLinesWithSpace;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($@"- Hello you.{Environment.NewLine}{{\i1}}- Hi!{{\i0}}", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal("Hello you.", subtitles[0].Text);
        Assert.Equal(@"{\i1}Hi!{\i0}", subtitles[1].Text);
    }

    [Fact]
    public void Split_TwoLineDialogText_WithHtmlTagsOnFirstLine_StripsLeadingDashesFromBothParts()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        Configuration.Settings.General.DialogStyle = DialogType.DashBothLinesWithSpace;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"<i>- Hello you.</i>{Environment.NewLine}- Hi!", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Equal("<i>Hello you.</i>", subtitles[0].Text);
        Assert.Equal("Hi!", subtitles[1].Text);
    }

    [Fact]
    public void Split_TwoLineDialogText_WithTwoAssaBlocks_StripsLeadingDash()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        Configuration.Settings.General.DialogStyle = DialogType.DashBothLinesWithSpace;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($@"- Hello you.{Environment.NewLine}{{\i1}}{{\c&H00ff00&}}- Hi!{{\c}}{{\i0}}", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Equal(@"{\i1}{\c&H00ff00&}Hi!{\c}{\i0}", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaBoldTagClosedInFirstLine_NotPropagatedToSecondLine()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($@"{{\b1}}First{{\b0}} line{Environment.NewLine}Second line", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.DoesNotContain(@"\b1}", subtitles[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Split_AssaAlignmentTagActiveInFirstHalf_PropagatedToSecondHalf()
    {
        // #14204: an active \an alignment was dropped from the second half of a caret split.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\an8}Line one part";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(" part", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\an8}Line one", subtitles[0].Text);
        Assert.Equal(@"{\an8}part", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaPosTagActiveInFirstHalf_PropagatedToSecondHalf()
    {
        // #14204: an active \pos was dropped from the second half of a caret split.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\pos(100,200)}Line one part";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(" part", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\pos(100,200)}Line one", subtitles[0].Text);
        Assert.Equal(@"{\pos(100,200)}part", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaMoveTagActiveInFirstHalf_PropagatedToSecondHalf()
    {
        // #14204: an active \move was dropped from the second half of a caret split.
        // The tag (commas and times included) is propagated verbatim, like \b/\i.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\move(10,20,300,400,0,1000)}Line one part";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(" part", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\move(10,20,300,400,0,1000)}Line one", subtitles[0].Text);
        Assert.Equal(@"{\move(10,20,300,400,0,1000)}part", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaCombinedAlignmentAndPosBlock_BothPropagatedToSecondHalf()
    {
        // #14204: \an and \pos in a single block both reach the second half, as
        // separate complete blocks (the existing PropagateAssaTags convention).
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\an8\pos(100,200)}Line one part";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(" part", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\an8\pos(100,200)}Line one", subtitles[0].Text);
        Assert.Equal(@"{\an8}{\pos(100,200)}part", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaResetInFirstHalf_NothingPropagatedToSecondHalf()
    {
        // #14204: {\r} resets every override, so neither \an nor \pos may be
        // propagated past it.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\an8\pos(100,200)}Line one {\r}part two";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(" two", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\an8\pos(100,200)}Line one {\r}part", subtitles[0].Text);
        Assert.Equal("two", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaLaterAlignmentOverridesEarlier_OnlyLaterPropagatedToSecondHalf()
    {
        // #14204: the last \an before the caret wins; the earlier one must not leak through.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\an8}Line {\an2}one part";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(" part", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\an8}Line {\an2}one", subtitles[0].Text);
        Assert.Equal(@"{\an2}part", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaLaterMoveOverridesEarlierPos_OnlyMovePropagatedToSecondHalf()
    {
        // #14204: \pos and \move are mutually exclusive; the later tag wins.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\pos(100,200)}Line {\move(10,20,300,400)}one part";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(" part", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\pos(100,200)}Line {\move(10,20,300,400)}one", subtitles[0].Text);
        Assert.Equal(@"{\move(10,20,300,400)}part", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaPosInsideTransform_NotPropagatedToSecondHalf()
    {
        // #14204: \pos inside a multi-tag \t(...) is an animation target, not the
        // line's static position, so it must not be re-opened on the second half.
        // SplitAssaBlock splits naively on '\', giving a clean "pos(100,200)"
        // segment here, which the old same-segment ')' guard let through.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\t(0,1000,\pos(100,200)\fs20)}Line one part";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(" part", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\t(0,1000,\pos(100,200)\fs20)}Line one", subtitles[0].Text);
        Assert.Equal("part", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaAlignmentInsideTransform_NotPropagatedToSecondHalf()
    {
        // #14204: same leak for \an inside a multi-tag \t(...): only the
        // animation target, not an active alignment of the first half.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\t(0,1000,\an8\fs20)}Line one part";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(" part", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\t(0,1000,\an8\fs20)}Line one", subtitles[0].Text);
        Assert.Equal("part", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaPosInsideCanonicalTransform_NotPropagatedToSecondHalf()
    {
        // #14204: the canonical {\t(200,\pos(...))} form, where the transform's
        // closing paren is glued to the \pos segment. Already rejected by the
        // same-segment ')' guard before the depth fix; must keep passing.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\t(200,\pos(100,200))}Line one part";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(" part", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\t(200,\pos(100,200))}Line one", subtitles[0].Text);
        Assert.Equal("part", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaTopLevelPosAfterTransform_PropagatedToSecondHalf()
    {
        // #14204: depth must return to zero at the transform's closing paren, so a
        // real top-level \pos after the \t block still propagates - and only it.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\t(0,1000,\pos(100,200)\fs20)\pos(50,60)}Line one part";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(" part", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\t(0,1000,\pos(100,200)\fs20)\pos(50,60)}Line one", subtitles[0].Text);
        Assert.Equal(@"{\pos(50,60)}part", subtitles[1].Text);
    }

    [Fact]
    public void Split_AssaBoldAndColorInsideTransform_NotPropagatedToSecondHalf()
    {
        // #14204: the naive split also leaked \b1/\c from inside a multi-tag
        // \t(...). Tags inside \t animate towards a value and are not the
        // first half's static state, whatever the tracked tag.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var text = @"{\t(0,1000,\b1\c&H00ff00&\fs20)}Line one part";
        var subtitle = MakeSubtitle(text, 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };
        var cursor = text.IndexOf(" part", StringComparison.Ordinal);

        manager.Split(subtitles, subtitle, textIndex: cursor, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(@"{\t(0,1000,\b1\c&H00ff00&\fs20)}Line one", subtitles[0].Text);
        Assert.Equal("part", subtitles[1].Text);
    }

    [Fact]
    public void Split_MultipleMixedTagsOpenInFirstLine_AllClosedAndReopened()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"<b><i>First line{Environment.NewLine}Second line</i></b>", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Contains("</b>", subtitles[0].Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("</i>", subtitles[0].Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<b>", subtitles[1].Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<i>", subtitles[1].Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Split_AutoSplit_LeavesFullMinimumBetweenLinesGap()
    {
        // Bug repro for #11245: with MinimumBetweenLines > 0, the gap between the two
        // halves was previously MinimumBetweenLines / 2. Auto-split (no video position)
        // must leave the full configured gap.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 100;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"First line{Environment.NewLine}Second line", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        var gapMs = subtitles[1].StartTime.TotalMilliseconds - subtitles[0].EndTime.TotalMilliseconds;
        Assert.Equal(100.0, gapMs, 1);
    }

    [Fact]
    public void Split_AutoSplit_EqualLengthHalves_DivideAtMidpoint()
    {
        // Balanced halves should still split at the literal midpoint, with the gap
        // straddling it (halfGap before, halfGap after).
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 80;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"Same len.{Environment.NewLine}Same len.", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        // Midpoint = 2000 ms; with 80 ms gap symmetric around it:
        //   first.End  = 1960 ms
        //   second.Start = 2040 ms
        Assert.Equal(2, subtitles.Count);
        Assert.Equal(1960.0, subtitles[0].EndTime.TotalMilliseconds, 1);
        Assert.Equal(2040.0, subtitles[1].StartTime.TotalMilliseconds, 1);
    }

    [Fact]
    public void Split_AutoSplit_LongerFirstHalf_GetsProportionallyMoreDuration()
    {
        // SE 4 parity (#11245): when one half has materially more text, it should
        // get a proportionally larger share of the original duration, clamped to
        // [0.25, 0.75] so the smaller half never drops below a quarter.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        // ~70 chars vs ~10 chars — startFactor before clamp would be ~0.875, clamped
        // to 0.75. Original duration is 4 s, so middle ≈ start + 3.0 s.
        var first = "This is the much longer first half of the subtitle text content.";
        var second = "Tiny end.";
        var subtitle = MakeSubtitle($"{first}{Environment.NewLine}{second}", 1, 5);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        var firstDurationMs = subtitles[0].Duration.TotalMilliseconds;
        var secondDurationMs = subtitles[1].Duration.TotalMilliseconds;
        Assert.True(firstDurationMs > secondDurationMs,
            $"Expected first half > second half; got {firstDurationMs}ms vs {secondDurationMs}ms");
        // Clamped startFactor of 0.75 means first half is ~3 s out of 4 s.
        Assert.InRange(firstDurationMs, 2900, 3100);
    }

    [Fact]
    public void Split_AutoSplit_LongerSecondHalf_GetsProportionallyMoreDuration()
    {
        // Mirror of the previous test: longer text on the second half gets the
        // proportionally larger duration.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var first = "Tiny start.";
        var second = "This is the much longer second half of the subtitle text content.";
        var subtitle = MakeSubtitle($"{first}{Environment.NewLine}{second}", 1, 5);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        var firstDurationMs = subtitles[0].Duration.TotalMilliseconds;
        var secondDurationMs = subtitles[1].Duration.TotalMilliseconds;
        Assert.True(secondDurationMs > firstDurationMs,
            $"Expected second half > first half; got {secondDurationMs}ms vs {firstDurationMs}ms");
        // Clamped startFactor of 0.25 means first half is ~1 s out of 4 s.
        Assert.InRange(firstDurationMs, 900, 1100);
    }

    [Fact]
    public void Split_WithTextIndex_AutoBreaksHalvesThatExceedMaxLineLength()
    {
        // SE 4 parity (#11245 follow-up): cursor-splitting a long single-line
        // subtitle should auto-break either half if it's still over the configured
        // single-line max. Each half here is 39 chars (above MergeLinesShorterThan=33,
        // so AutoBreakLine will actually fold them) and over the configured max of 20.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        Configuration.Settings.General.SubtitleLineMaximumLength = 20;
        Configuration.Settings.General.MergeLinesShorterThan = 33;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle(
            "AAAAAAAAA BBBBBBBBB CCCCCCCCC DDDDDDDDD EEEEEEEEE FFFFFFFFF GGGGGGGGG HHHHHHHHH",
            1, 5);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        // Cursor at the space between DDDDDDDDD and EEEEEEEEE (index 40).
        manager.Split(subtitles, subtitle, textIndex: 40, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Contains(Environment.NewLine, subtitles[0].Text);
        Assert.Contains(Environment.NewLine, subtitles[1].Text);
        // No individual line on either side exceeds the configured max.
        Assert.All(subtitles[0].Text.Split(Environment.NewLine),
            line => Assert.True(line.Length <= 20, $"'{line}' exceeds 20 chars"));
        Assert.All(subtitles[1].Text.Split(Environment.NewLine),
            line => Assert.True(line.Length <= 20, $"'{line}' exceeds 20 chars"));
    }

    [Fact]
    public void Split_WithTextIndex_ShortHalves_NoAutoBreak()
    {
        // Counter-test: when both halves fit on a single line, the existing line
        // breaks (here: none) are preserved.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        Configuration.Settings.General.SubtitleLineMaximumLength = 40;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("Hello world", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, textIndex: 5, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal("Hello", subtitles[0].Text);
        Assert.Equal("world", subtitles[1].Text);
    }

    [Fact]
    public void Split_MinGapLargerThanLineDuration_GivesBothHalvesPositiveDuration()
    {
        // Edge case (Copilot review on #11248): when MinimumBetweenLines is larger than
        // the subtitle's own duration, the clamp must still produce two halves with
        // strictly positive duration. We give up the configured gap before we collapse
        // either half to zero.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 500;
        var manager = new SplitManager();
        // 100 ms line — far shorter than the 500 ms configured gap.
        var subtitle = MakeSubtitle("Hi there", 1.000, 1.100);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.True(subtitles[0].Duration.TotalMilliseconds > 0,
            $"first half duration must be positive, was {subtitles[0].Duration.TotalMilliseconds}");
        Assert.True(subtitles[1].Duration.TotalMilliseconds > 0,
            $"second half duration must be positive, was {subtitles[1].Duration.TotalMilliseconds}");
        Assert.True(subtitles[1].StartTime >= subtitles[0].EndTime);
        Assert.True(subtitles[0].StartTime.TotalMilliseconds >= 1000);
        Assert.True(subtitles[1].EndTime.TotalMilliseconds <= 1100);
    }

    [Fact]
    public void Split_NonNewLineLineBreaks_StillProportionalByVisibleText()
    {
        // Copilot review on #11248: StripForLengthMeasure must collapse all line-break
        // variants (\n, \r, U+2028, etc.), not just Environment.NewLine, so that the
        // proportional-duration weighting reflects the visible text length consistently
        // regardless of which line-break characters happened to be in the input.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        // First half embeds a bare LF (no CR); makes it ~47 visible chars regardless of
        // host OS. Without the broader strip these embedded line-break chars would
        // either be counted or not depending on the platform, skewing the ratio.
        var first = "AAAAAA\nBBBBBB CCCCCC DDDDDD EEEEEE FFFFFF GGGGGG";
        var second = "Tiny. end.";
        var subtitle = MakeSubtitle($"{first}{Environment.NewLine}{second}", 1, 5);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        var firstDurationMs = subtitles[0].Duration.TotalMilliseconds;
        var secondDurationMs = subtitles[1].Duration.TotalMilliseconds;
        // Same expectation as the proportional test: the longer (visible) first half
        // gets the clamped maximum 75% share of the 4 s window, ~3 s.
        Assert.True(firstDurationMs > secondDurationMs,
            $"expected first > second; got {firstDurationMs}ms vs {secondDurationMs}ms");
        Assert.InRange(firstDurationMs, 2900, 3100);
    }

    [Fact]
    public void Split_WithVideoPosition_LeavesFullMinimumBetweenLinesGap()
    {
        // User-chosen video frame becomes the new line's start; the old line ends
        // one full MinGap earlier (mirrors SE 4 SplitBehavior == 0).
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 100;
        Se.Settings.Tools.SplitBehavior = nameof(SplitBehaviorType.GapLeft);
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("Hello world", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, videoPositionSeconds: 2.0, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(2000.0, subtitles[1].StartTime.TotalMilliseconds, 1);
        Assert.Equal(1900.0, subtitles[0].EndTime.TotalMilliseconds, 1);
        var gapMs = subtitles[1].StartTime.TotalMilliseconds - subtitles[0].EndTime.TotalMilliseconds;
        Assert.Equal(100.0, gapMs, 1);
    }

    // #17266: SE 4's "Split behavior" - which side of the video position gets the gap.
    [Theory]
    [InlineData(nameof(SplitBehaviorType.GapLeft), 1900.0, 2000.0)]
    [InlineData(nameof(SplitBehaviorType.GapCenter), 1950.0, 2050.0)]
    [InlineData(nameof(SplitBehaviorType.GapRight), 2000.0, 2100.0)]
    [InlineData(null, 1900.0, 2000.0)]
    [InlineData("garbage", 1900.0, 2000.0)]
    [InlineData("7", 1900.0, 2000.0)]
    public void Split_WithVideoPosition_HonorsSplitBehavior(string? behavior, double expectedFirstEndMs, double expectedSecondStartMs)
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 100;
        Se.Settings.Tools.SplitBehavior = behavior!;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("Hello world", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, videoPositionSeconds: 2.0, languageCode: "en");

        Assert.Equal(2, subtitles.Count);
        Assert.Equal(1000.0, subtitles[0].StartTime.TotalMilliseconds, 1);
        Assert.Equal(expectedFirstEndMs, subtitles[0].EndTime.TotalMilliseconds, 1);
        Assert.Equal(expectedSecondStartMs, subtitles[1].StartTime.TotalMilliseconds, 1);
        Assert.Equal(3000.0, subtitles[1].EndTime.TotalMilliseconds, 1);
    }

    [Fact]
    public void Split_WithoutVideoPosition_IgnoresSplitBehavior()
    {
        // An automatic split always centers the gap, whatever the setting (SE 4 too).
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 100;
        Se.Settings.Tools.SplitBehavior = nameof(SplitBehaviorType.GapRight);
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"Hello{Environment.NewLine}World", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, "en");

        Assert.Equal(1950.0, subtitles[0].EndTime.TotalMilliseconds, 1);
        Assert.Equal(2050.0, subtitles[1].StartTime.TotalMilliseconds, 1);
    }

    [Theory]
    [InlineData(nameof(SplitBehaviorType.GapLeft))]
    [InlineData(nameof(SplitBehaviorType.GapCenter))]
    [InlineData(nameof(SplitBehaviorType.GapRight))]
    public void Split_WithVideoPositionNearEdge_KeepsBothHalvesPositive(string behavior)
    {
        // A gap larger than the room left at the edge must not produce a zero/negative duration.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 500;
        Se.Settings.Tools.SplitBehavior = behavior;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("Hello world", 1, 3);
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, videoPositionSeconds: 2.9, languageCode: "en");

        Assert.True(subtitles[0].EndTime > subtitles[0].StartTime);
        Assert.True(subtitles[1].EndTime > subtitles[1].StartTime);
        Assert.True(subtitles[1].StartTime >= subtitles[0].EndTime);
    }

    // #14434: with an editable original loaded, a split used to copy the complete original
    // onto both halves. The original is now split by the same rules as the translation.

    [Fact]
    public void Split_WithOriginal_AutoSplitsOriginalOnItsOwnLineBreak()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"First line{Environment.NewLine}Second line", 1, 3);
        subtitle.OriginalText = $"Første linje{Environment.NewLine}Anden linje";
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, -1, -1, "en", new OriginalSplit(-1, "da"));

        Assert.Equal(2, subtitles.Count);
        Assert.Equal("First line", subtitles[0].Text);
        Assert.Equal("Second line", subtitles[1].Text);
        Assert.Equal("Første linje", subtitles[0].OriginalText);
        Assert.Equal("Anden linje", subtitles[1].OriginalText);
    }

    [Fact]
    public void Split_WithOriginalTextIndex_SplitsOriginalAtItsOwnCaret()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"First line{Environment.NewLine}Second line", 1, 3);
        subtitle.OriginalText = "Første del og anden del";
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        // The original box has focus: its caret splits the original, the translation auto-splits.
        manager.Split(subtitles, subtitle, -1, -1, "en", new OriginalSplit("Første del".Length, "da"));

        Assert.Equal(2, subtitles.Count);
        Assert.Equal("First line", subtitles[0].Text);
        Assert.Equal("Second line", subtitles[1].Text);
        Assert.Equal("Første del", subtitles[0].OriginalText);
        Assert.Equal("og anden del", subtitles[1].OriginalText);
    }

    [Fact]
    public void Split_WithTranslationTextIndexAndOriginal_OriginalDoesNotShareTheCaret()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle("Hello there my friend", 1, 3);
        subtitle.OriginalText = $"Hej der{Environment.NewLine}min ven";
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, -1, "Hello there".Length, "en", new OriginalSplit(-1, "da"));

        Assert.Equal("Hello there", subtitles[0].Text);
        Assert.Equal("my friend", subtitles[1].Text);
        Assert.Equal("Hej der", subtitles[0].OriginalText);
        Assert.Equal("min ven", subtitles[1].OriginalText);
    }

    [Fact]
    public void Split_WithOriginal_UnbreakableOriginalStaysOnFirstHalf()
    {
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"First line{Environment.NewLine}Second line", 1, 3);
        subtitle.OriginalText = "Hej";
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, -1, -1, "en", new OriginalSplit(-1, "da"));

        Assert.Equal("Hej", subtitles[0].OriginalText);
        Assert.Equal(string.Empty, subtitles[1].OriginalText);
    }

    [Fact]
    public void Split_WithoutOriginalSplit_LeavesOriginalOnBothHalves()
    {
        // A read-only reference is not split: the file is authoritative and both halves keep
        // displaying the original line they overlap.
        Se.Settings.General.MinimumBetweenLines.Milliseconds = 0;
        var manager = new SplitManager();
        var subtitle = MakeSubtitle($"First line{Environment.NewLine}Second line", 1, 3);
        subtitle.OriginalText = $"Første linje{Environment.NewLine}Anden linje";
        var subtitles = new ObservableCollection<SubtitleLineViewModel> { subtitle };

        manager.Split(subtitles, subtitle, "en");

        Assert.Equal($"Første linje{Environment.NewLine}Anden linje", subtitles[0].OriginalText);
        Assert.Equal($"Første linje{Environment.NewLine}Anden linje", subtitles[1].OriginalText);
    }
}
