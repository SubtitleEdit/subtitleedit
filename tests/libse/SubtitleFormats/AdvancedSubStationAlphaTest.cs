using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class AdvancedSubStationAlphaTest
{
    private const string StandardEventsFormatLine = "Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text";

    private static Subtitle MakeSubtitle(string header)
    {
        var subtitle = new Subtitle { Header = header };
        subtitle.Paragraphs.Add(new Paragraph("Hello", 1000, 2000));
        return subtitle;
    }

    private static string HeaderWithEventsFormat(string formatLine)
    {
        return @"[Script Info]
ScriptType: v4.00+

[V4+ Styles]
Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding
Style: Default,Arial,20,&H00FFFFFF,&H0300FFFF,&H00000000,&H02000000,0,0,0,0,100,100,0,0,1,2,2,2,10,10,10,1

[Events]
" + formatLine;
    }

    [Theory]
    [InlineData("One\ntwo\r\nthree\rfour\u2028five", @"One\Ntwo\Nthree\Nfour\Nfive")]
    [InlineData("<i>One\ntwo\r\nthree\rfour\u2028five</i>", @"{\i1}One\Ntwo\Nthree\Nfour\Nfive{\i0}")]
    [InlineData("One\r\r\ntwo\\Nthree", @"One\N\Ntwo\Nthree")]
    public void ToText_EncodesAllCueBreaksOnOneDialogueLine(string input, string expected)
    {
        var subtitle = MakeSubtitle(HeaderWithEventsFormat(StandardEventsFormatLine));
        subtitle.Paragraphs[0].Text = input;
        subtitle.Paragraphs.Add(new Paragraph("Next", 2000, 3000));

        var lines = new AdvancedSubStationAlpha().ToText(subtitle, string.Empty).SplitToLines();

        var first = lines.FindIndex(line => line.StartsWith("Dialogue:", StringComparison.Ordinal));
        Assert.True(first >= 0);
        Assert.EndsWith("," + expected, lines[first]);
        Assert.StartsWith("Dialogue:", lines[first + 1]);
        Assert.EndsWith(",Next", lines[first + 1]);
    }

    [Fact]
    public void ToText_HeaderWithStandardEventsFormatLine_DoesNotDuplicateIt()
    {
        var subtitle = MakeSubtitle(HeaderWithEventsFormat(StandardEventsFormatLine));

        var text = new AdvancedSubStationAlpha().ToText(subtitle, string.Empty);

        var formatCount = text.SplitToLines().Count(l => l.StartsWith("Format: Layer", System.StringComparison.Ordinal));
        Assert.Equal(1, formatCount);
    }

    [Fact]
    public void ToText_HeaderWithNonStandardEventsFormatLine_AppendsStandardLineAfterIt()
    {
        // An MKV CodecPrivate header is kept verbatim, so its events Format line can use a
        // nonstandard field order. Dialogue lines are always written in the standard order, so
        // the standard Format line must still be appended (last Format line wins when parsing) -
        // otherwise every parser maps the fields to the wrong comma slots.
        var subtitle = MakeSubtitle(HeaderWithEventsFormat("Format: Start, End, Style, Text"));

        var text = new AdvancedSubStationAlpha().ToText(subtitle, string.Empty);

        var lines = text.SplitToLines();
        var nonStandardIndex = lines.IndexOf("Format: Start, End, Style, Text");
        var standardIndex = lines.IndexOf(StandardEventsFormatLine);
        Assert.True(nonStandardIndex >= 0);
        Assert.True(standardIndex > nonStandardIndex);

        // And the output must round-trip: SE's own parser reads the text back correctly.
        var reloaded = new Subtitle();
        new AdvancedSubStationAlpha().LoadSubtitle(reloaded, lines, "test.ass");
        Assert.Single(reloaded.Paragraphs);
        Assert.Equal("Hello", reloaded.Paragraphs[0].Text);
    }

    /// <summary>
    /// An Aegisub script with styles but no lines yet (a style template, an episode not
    /// subtitled yet) is an ASSA file - it was "unknown format", and the styles were lost.
    /// </summary>
    [Fact]
    public void StylesOnlyScript_IsAssaWithNoLines()
    {
        var lines = HeaderWithEventsFormat(StandardEventsFormatLine).SplitToLines();
        var format = new AdvancedSubStationAlpha();

        Assert.True(format.IsMine(lines, "episode.ass"));
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, lines, "episode.ass");
        Assert.Empty(subtitle.Paragraphs);
        Assert.Contains("Style: Default,Arial,20", subtitle.Header);
    }

    [Theory]
    [InlineData("[V4 Styles]")] // SSA v4, not ASSA
    [InlineData("[Styles]")]
    public void ScriptWithoutLinesOrV4PlusStyles_IsNotAssa(string stylesSection)
    {
        var lines = HeaderWithEventsFormat(StandardEventsFormatLine).Replace("[V4+ Styles]", stylesSection).SplitToLines();

        Assert.False(new AdvancedSubStationAlpha().IsMine(lines, "episode.ssa"));
    }

    [Fact]
    public void EffectWithCommaDoesNotSpillIntoText()
    {
        // an effect carried over from TTML, e.g. tts:backgroundColor=rgb(0,0,0) (#16989)
        var sub = new Subtitle();
        sub.Paragraphs.Add(new Paragraph("Hello", 1000, 2000) { Effect = "a=rgb(1,2,3)" });
        var raw = sub.ToText(new AdvancedSubStationAlpha());

        var loaded = new Subtitle();
        new AdvancedSubStationAlpha().LoadSubtitle(loaded, raw.SplitToLines(), null);

        Assert.Single(loaded.Paragraphs);
        Assert.Equal("Hello", loaded.Paragraphs[0].Text);
        Assert.Equal("a=rgb(1;2;3)", loaded.Paragraphs[0].Effect);
    }
}
