using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using SkiaSharp;
using System.Globalization;

namespace LibSETests.SubtitleFormats;

public class SubStationAlphaTest
{
    private const string SsaWithMarkedDefault = @"[Script Info]
ScriptType: v4.00

[V4 Styles]
Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, TertiaryColour, BackColour, Bold, Italic, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, AlphaLevel, Encoding
Style: Default,Arial,20,16777215,65535,0,0,0,0,1,1,1,2,10,10,10,0,1

[Events]
Format: Marked, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
Dialogue: Marked=0,0:20:19.02,0:20:23.82,*Default,NTP,0000,0000,0000,,Wir freuen uns sehr,
Dialogue: Marked=0,0:20:24.01,0:20:26.44,*Default,NTP,0000,0000,0000,,Du wirst sehr reich werden.";

    [Fact]
    public void LeadingAsteriskOnStyleNameIsStripped()
    {
        // Issue #11342: "*Default" (old SSA "marked" convention) must resolve to the "Default"
        // style defined in [V4 Styles], otherwise the style column shows up empty.
        var subtitle = new Subtitle();
        new SubStationAlpha().LoadSubtitle(subtitle, new List<string>(SsaWithMarkedDefault.SplitToLines()), "test.ssa");

        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.All(subtitle.Paragraphs, p => Assert.Equal("Default", p.Extra));
    }

    // [Fonts]/[Graphics] after [Events] must land in Footer (where the attachments dialog and
    // the writer look), not be appended to Header under [Events].
    [Fact]
    public void FontsSectionAfterEventsGoesToFooter()
    {
        var text = SsaWithMarkedDefault + @"

[Fonts]
fontname: a_0.ttf
M+>%!LL(G,J-K\=O\\E/.$S,+F%U$\L
";
        var subtitle = new Subtitle();
        var format = new SubStationAlpha();
        format.LoadSubtitle(subtitle, new List<string>(text.SplitToLines()), "test.ssa");

        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.DoesNotContain("fontname", subtitle.Header);
        Assert.Contains("[Fonts]", subtitle.Footer);
        Assert.Contains("fontname: a_0.ttf", subtitle.Footer);

        var reloaded = new Subtitle();
        format.LoadSubtitle(reloaded, new List<string>(format.ToText(subtitle, "test").SplitToLines()), "test.ssa");
        Assert.Equal(2, reloaded.Paragraphs.Count);
        Assert.Contains("fontname: a_0.ttf", reloaded.Footer);
        Assert.DoesNotContain("fontname", reloaded.Header);
    }

    // Aegisub writes [Fonts]/[Graphics] before [Events]; the [Events] line must still reach Header
    // (once) so the saved file keeps it, and the payload must stay in Footer.
    [Theory]
    [InlineData("[Fonts]", "fontname: a_0.ttf")]
    [InlineData("[Graphics]", "filename: logo.png")]
    public void AttachmentSectionBeforeEventsKeepsEventsHeader(string section, string entry)
    {
        var text = @"[Script Info]
ScriptType: v4.00

[V4 Styles]
Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, TertiaryColour, BackColour, Bold, Italic, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, AlphaLevel, Encoding
Style: Default,Arial,20,16777215,65535,0,0,0,0,1,1,1,2,10,10,10,0,1

" + section + @"
" + entry + @"
M+>%!LL(G,J-K\=O\\E/.$S,+F%U$\L

[Events]
Format: Marked, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
Dialogue: Marked=0,0:20:19.02,0:20:23.82,*Default,NTP,0000,0000,0000,,Wir freuen uns sehr,
Dialogue: Marked=0,0:20:24.01,0:20:26.44,*Default,NTP,0000,0000,0000,,Du wirst sehr reich werden.";
        var subtitle = new Subtitle();
        var format = new SubStationAlpha();
        format.LoadSubtitle(subtitle, new List<string>(text.SplitToLines()), "test.ssa");

        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.Contains("[Events]", subtitle.Header);
        Assert.DoesNotContain(entry, subtitle.Header);
        Assert.Contains(section, subtitle.Footer);
        Assert.Contains(entry, subtitle.Footer);

        var output = format.ToText(subtitle, "test");
        Assert.Equal(1, CountOccurrences(output, "[Events]"));
        Assert.Equal(1, CountOccurrences(output, section));
        Assert.Equal(1, CountOccurrences(output, entry));
        Assert.True(output.IndexOf("[Events]", StringComparison.Ordinal) < output.IndexOf("Dialogue:", StringComparison.Ordinal));

        var reloaded = new Subtitle();
        format.LoadSubtitle(reloaded, new List<string>(output.SplitToLines()), "test.ssa");
        Assert.Equal(2, reloaded.Paragraphs.Count);
        Assert.Equal("Du wirst sehr reich werden.", reloaded.Paragraphs[1].Text);
        Assert.Contains(entry, reloaded.Footer);
        Assert.DoesNotContain(entry, reloaded.Header);
        Assert.Equal(output, format.ToText(reloaded, "test"));
    }

    // The attachment alphabet is ASCII 33..96, so a valid encoded line can start with ';'.
    // It is payload, not a script comment, whether attachments occur before or after Events.
    [Theory]
    [InlineData("[Fonts]", "fontname: synthetic.ttf", true)]
    [InlineData("[Fonts]", "fontname: synthetic.ttf", false)]
    [InlineData("[Graphics]", "filename: synthetic.png", true)]
    [InlineData("[Graphics]", "filename: synthetic.png", false)]
    public void SemicolonAttachmentLinesSurviveRoundTrip(string section, string entry, bool beforeEvents)
    {
        var bytes = Enumerable.Range(0, 120).Select(i => (byte)i).ToArray();
        bytes[0] = 104;
        bytes[60] = 104;
        var payload = UUEncoding.UUEncode(bytes);
        var payloadLines = payload.SplitToLines().Where(line => line.Length > 0).ToArray();
        Assert.Equal(2, payloadLines.Length);
        Assert.All(payloadLines, line => Assert.StartsWith(";", line));

        var attachment = $"{Environment.NewLine}{section}{Environment.NewLine}{entry}{Environment.NewLine}{payload}{Environment.NewLine}";
        const string eventComment = "; ordinary event comment";
        var script = SsaWithMarkedDefault.Replace("ScriptType: v4.00", "; ordinary header comment\r\nScriptType: v4.00");
        if (beforeEvents)
        {
            script = script.Replace("[Events]", attachment + "[Events]" + Environment.NewLine + eventComment);
        }
        else
        {
            script = script.Replace("[Events]", "[Events]" + Environment.NewLine + eventComment) + attachment;
        }

        var format = new SubStationAlpha();
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, new List<string>(script.SplitToLines()), "test.ssa");
        Assert.Equal(2, subtitle.Paragraphs.Count);
        Assert.Contains("; ordinary header comment", subtitle.Header);
        Assert.DoesNotContain(eventComment, subtitle.Header);
        Assert.DoesNotContain(eventComment, subtitle.Footer);
        Assert.DoesNotContain(entry, subtitle.Header);
        Assert.Contains(section, subtitle.Footer);
        Assert.Contains(entry, subtitle.Footer);
        Assert.Equal(bytes, UUEncoding.UUDecode(string.Concat(subtitle.Footer.SplitToLines().Where(line => line.StartsWith(';')))));

        var reloaded = new Subtitle();
        format.LoadSubtitle(reloaded, new List<string>(format.ToText(subtitle, "test").SplitToLines()), "test.ssa");
        Assert.Equal(2, reloaded.Paragraphs.Count);
        Assert.DoesNotContain(eventComment, reloaded.Footer);
        Assert.Equal(bytes, UUEncoding.UUDecode(string.Concat(reloaded.Footer.SplitToLines().Where(line => line.StartsWith(';')))));
    }

    [Theory]
    [InlineData("[Fonts]", "fontname: sample.ttf", ";OK", 63)]
    [InlineData("[Graphics]", "filename: sample.png", ";OK", 61)]
    [InlineData("[Graphics]", "filename: sample.png", ";COMMENT", 63)]
    [InlineData("[Fonts]", "fontname: sample.ttf", ";COMMENT\n; another comment", 123)]
    public void ShortCommentsBetweenAttachmentRowsAreSkipped(string section, string entry, string comment, int size)
    {
        var bytes = new byte[size];
        if (size == 61 || size > 120)
        {
            bytes[60] = 104; // The next row also starts with a semicolon.
        }

        var payload = UUEncoding.UUEncode(bytes);
        var script = SsaWithMarkedDefault + $"\n{section}\n{entry}\n" + payload.Insert(80, "\n" + comment);
        var format = new SubStationAlpha();
        for (var pass = 0; pass < 2; pass++)
        {
            var subtitle = new Subtitle();
            format.LoadSubtitle(subtitle, new List<string>(script.SplitToLines()), "test.ssa");
            var data = string.Concat(subtitle.Footer.SplitToLines().Skip(2));
            Assert.Equal(bytes, UUEncoding.UUDecode(data));
            script = format.ToText(subtitle, "test");
        }
    }

    [Theory]
    [InlineData("[EVENTS]")]
    [InlineData("[FONTS]")]
    [InlineData("[GRAPHICS]")]
    [InlineData("FONTNAME:A.TTF")]
    public void ShortAttachmentRowBeforeUppercaseBoundaryIsKept(string boundary)
    {
        var payload = UUEncoding.UUEncode(new byte[] { 104 });
        var script = SsaWithMarkedDefault + $"\n[Fonts]\nfontname: first.ttf\n{payload}\n{boundary}";
        var subtitle = new Subtitle();
        new SubStationAlpha().LoadSubtitle(subtitle, new List<string>(script.SplitToLines()), "test.ssa");
        Assert.Contains(payload, subtitle.Footer.SplitToLines());
    }

    [Fact]
    public void SemicolonCommentsAndAttachmentBoundariesAreKeptDistinct()
    {
        var first = Enumerable.Repeat((byte)104, 60).ToArray();
        var second = new byte[] { 104, 1 }; // A final 3-character line beginning with ';'.
        var picture = new byte[] { 104 }; // A final 2-character line beginning with ';'.
        var firstText = UUEncoding.UUEncode(first).Trim();
        var secondText = UUEncoding.UUEncode(second);
        var pictureText = UUEncoding.UUEncode(picture);
        Assert.StartsWith(";", firstText);
        Assert.StartsWith(";", secondText);
        Assert.StartsWith(";", pictureText);
        const string comment = "; ordinary comment between attachments";
        var overlong = ";" + new string('!', 80);
        const string malformed = ";!!!!"; // A one-character final group is not valid data.
        var text = SsaWithMarkedDefault + $"\n[Fonts]\n{comment}\nfontname: first.ttf\n{firstText}\n\n" +
            $"{comment}\nfontname: second.ttf\n{malformed}\n{secondText}\n{overlong}\n\n" +
            $"[Graphics]\nfilename: picture.png\n{pictureText}\n{comment}\n";
        var format = new SubStationAlpha();
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, new List<string>(text.SplitToLines()), "test.ssa");
        var output = format.ToText(subtitle, "test");
        var reloaded = new Subtitle();
        format.LoadSubtitle(reloaded, new List<string>(output.SplitToLines()), "test.ssa");

        foreach (var parsed in new[] { subtitle, reloaded })
        {
            Assert.Equal(2, parsed.Paragraphs.Count);
            Assert.DoesNotContain("fontname:", parsed.Header);
            Assert.DoesNotContain("filename:", parsed.Header);
            Assert.DoesNotContain(comment, parsed.Footer);
            Assert.DoesNotContain(overlong, parsed.Footer);
            Assert.DoesNotContain(malformed, parsed.Footer.SplitToLines());
            var lines = parsed.Footer.SplitToLines().Where(line => line.Length > 0).ToArray();
            Assert.Equal(new[] { "[Fonts]", "fontname: first.ttf", firstText, "fontname: second.ttf", secondText,
                "[Graphics]", "filename: picture.png", pictureText }, lines);
            Assert.Contains(Environment.NewLine + Environment.NewLine + "fontname: second.ttf", parsed.Footer);
            Assert.Equal(first, UUEncoding.UUDecode(lines[2]));
            Assert.Equal(second, UUEncoding.UUDecode(lines[4]));
            Assert.Equal(picture, UUEncoding.UUDecode(lines[7]));
        }
    }

    // An ordinary comment can consist entirely of the attachment alphabet. It is not data
    // before a filename, after a short final row, or after a blank separator.
    [Theory]
    [InlineData("[Fonts]", "fontname:", true, false)]
    [InlineData("[Fonts]", "fontname:", false, false)]
    [InlineData("[Graphics]", "filename:", true, false)]
    [InlineData("[Graphics]", "filename:", false, false)]
    [InlineData("[Fonts]", "fontname:", true, true)]
    [InlineData("[Fonts]", "fontname:", false, true)]
    [InlineData("[Graphics]", "filename:", true, true)]
    [InlineData("[Graphics]", "filename:", false, true)]
    public void SemicolonCommentsOutsideActiveAttachmentAreNotDecoded(string section, string namePrefix,
        bool beforeEvents, bool fullWidth)
    {
        var first = Enumerable.Repeat((byte)104, fullWidth ? 60 : 3).ToArray();
        var second = new byte[] { 104, 7 };
        var firstText = UUEncoding.UUEncode(first).Trim();
        var secondText = UUEncoding.UUEncode(second);
        var separator = fullWidth ? "\n\n" : "\n";
        const string comment = ";COMMENT";
        var attachment = $"\n{section}\n{comment}\n{namePrefix} first.bin\n{firstText}{separator}" +
            $"{comment}\n{namePrefix} second.bin\n{secondText}\n{comment}\n";
        var script = beforeEvents ? SsaWithMarkedDefault.Replace("[Events]", attachment + "[Events]") :
            SsaWithMarkedDefault + attachment;

        var format = new SubStationAlpha();
        var subtitle = new Subtitle();
        format.LoadSubtitle(subtitle, new List<string>(script.SplitToLines()), "test.ssa");
        var reloaded = new Subtitle();
        format.LoadSubtitle(reloaded, new List<string>(format.ToText(subtitle, "test").SplitToLines()), "test.ssa");

        foreach (var parsed in new[] { subtitle, reloaded })
        {
            Assert.Equal(2, parsed.Paragraphs.Count);
            Assert.DoesNotContain(comment, parsed.Footer);
            var lines = parsed.Footer.SplitToLines().Where(line => line.Length > 0).ToArray();
            Assert.Equal(new[] { section, $"{namePrefix} first.bin", firstText, $"{namePrefix} second.bin", secondText }, lines);
            Assert.Equal(first, UUEncoding.UUDecode(lines[2]));
            Assert.Equal(second, UUEncoding.UUDecode(lines[4]));
        }
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var idx = text.IndexOf(value, StringComparison.Ordinal);
        while (idx >= 0)
        {
            count++;
            idx = text.IndexOf(value, idx + value.Length, StringComparison.Ordinal);
        }

        return count;
    }

    // A header-less payload (bare event lines, as the clipboard carries) must parse its events
    // without any of them ending up in Header, which consumers treat as pre-[Events] content.
    [Theory]
    [InlineData("ssa", "Dialogue: Marked=0,0:00:01.00,0:00:02.00,*Default,NTP,0000,0000,0000,,Hello")]
    [InlineData("ssa", "Comment: Marked=0,0:00:01.00,0:00:02.00,*Default,NTP,0000,0000,0000,,Hello")]
    [InlineData("ass", "Dialogue: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,Hello")]
    [InlineData("ass", "Comment: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,Hello")]
    public void HeaderLessEventPayload_DoesNotPutEventLinesInHeader(string extension, string eventLine)
    {
        var subtitle = new Subtitle();
        SubtitleFormat format = extension == "ass" ? new AdvancedSubStationAlpha() : new SubStationAlpha();

        format.LoadSubtitle(subtitle, new List<string> { eventLine }, "test." + extension);

        Assert.Single(subtitle.Paragraphs);
        Assert.Equal("Hello", subtitle.Paragraphs[0].Text);

        var header = subtitle.Header ?? string.Empty;
        Assert.DoesNotContain("Dialogue:", header, System.StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Comment:", header, System.StringComparison.OrdinalIgnoreCase);
    }

    // The normal case must be untouched: a full file still captures every pre-[Events] section.
    [Fact]
    public void FullFile_StillCapturesHeaderSections()
    {
        var subtitle = new Subtitle();

        new SubStationAlpha().LoadSubtitle(subtitle, new List<string>(SsaWithMarkedDefault.SplitToLines()), "test.ssa");

        Assert.Contains("[Script Info]", subtitle.Header);
        Assert.Contains("[V4 Styles]", subtitle.Header);
        Assert.DoesNotContain("Dialogue:", subtitle.Header, System.StringComparison.OrdinalIgnoreCase);
    }

    private static string SsaWithStyle(string styleLine) => @"[Script Info]
; This is a Sub Station Alpha v4 script.
Title: t
ScriptType: v4.00
Collisions: Normal
PlayDepth: 0

[V4 Styles]
Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, TertiaryColour, BackColour, Bold, Italic, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, AlphaLevel, Encoding
" + styleLine + @"

[Events]
Format: Marked, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
Dialogue: Marked=0,0:00:01.00,0:00:02.00,*Default,NTP,0000,0000,0000,,Hello";

    /// <summary>
    /// What the styles dialog does on OK: read the styles out of the .ssa header and write them
    /// straight back. Nothing was edited, so the style line must come back unchanged.
    /// </summary>
    private static string StylesDialogRoundTrip(string styleLine)
    {
        var subtitle = new Subtitle();
        new SubStationAlpha().LoadSubtitle(subtitle, new List<string>(SsaWithStyle(styleLine).SplitToLines()), "test.ssa");

        var styles = AdvancedSubStationAlpha.GetSsaStylesFromHeader(subtitle.Header);
        var assaHeader = AdvancedSubStationAlpha.GetHeaderAndStylesFromAdvancedSubStationAlpha(subtitle.Header, styles);
        var ssaHeader = SubStationAlpha.GetHeaderAndStylesFromAdvancedSubStationAlpha(assaHeader, string.Empty);

        foreach (var line in ssaHeader.SplitToLines())
        {
            if (line.StartsWith("Style:", System.StringComparison.Ordinal))
            {
                return line;
            }
        }

        return string.Empty;
    }

    // Issue #13734: colors were written as 32-bit ARGB ("4294967040" for yellow) instead of the
    // "&H00BBGGRR" decimal SSA v4 uses, so every color was rejected by players and lost on reopen.
    [Fact]
    public void StyleColorsSurviveTheStylesDialog()
    {
        // yellow primary/secondary, red tertiary (= outline), blue back
        const string styleLine = "Style: Default,Arial,20,65535,65535,255,16711680,0,0,1,2,3,2,11,12,13,0,1";

        Assert.Equal(styleLine, StylesDialogRoundTrip(styleLine));
    }

    // Issue #13734: outline width, shadow width and the three margins came back as the defaults.
    [Fact]
    public void StyleNumbersSurviveTheStylesDialog()
    {
        const string styleLine = "Style: Default,Arial,22,16777215,65535,0,0,-1,-1,3,2,3,2,11,12,13,0,1";

        Assert.Equal(styleLine, StylesDialogRoundTrip(styleLine));
    }

    // Issue #13734: SSA v4 numbers alignment 5-7 top and 9-11 middle, which was read as if it were
    // the "an1"-"an9" of [V4+ Styles] - top left came back as middle center, and 10/11 as bottom.
    [Theory]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("3")]
    [InlineData("5")]
    [InlineData("6")]
    [InlineData("7")]
    [InlineData("9")]
    [InlineData("10")]
    [InlineData("11")]
    public void StyleAlignmentSurvivesTheStylesDialog(string alignment)
    {
        var styleLine = $"Style: Default,Arial,20,16777215,65535,0,0,0,0,1,1,1,{alignment},10,10,10,0,1";

        Assert.Equal(styleLine, StylesDialogRoundTrip(styleLine));
    }

    // A comma-decimal locale must not split a fractional font size into two fields.
    [Fact]
    public void StyleWithFractionalFontSizeIsWrittenInvariantly()
    {
        var oldCulture = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("da-DK");
            const string styleLine = "Style: Default,Arial,20.5,16777215,65535,0,0,0,0,1,1.5,1,2,10,10,10,0,1";

            Assert.Equal(styleLine, StylesDialogRoundTrip(styleLine));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = oldCulture;
        }
    }

    // Converting .ssa to .ass must carry the outline colour (SSA's TertiaryColour) and the
    // widths/margins over - all of them used to be reset to defaults.
    [Fact]
    public void ConvertingToAdvancedSubStationAlphaKeepsStyleValues()
    {
        var subtitle = new Subtitle();
        new SubStationAlpha().LoadSubtitle(
            subtitle,
            new List<string>(SsaWithStyle("Style: Default,Arial,20,65535,65535,255,16711680,0,0,1,2,3,6,11,12,13,0,1").SplitToLines()),
            "test.ssa");

        var assaHeader = AdvancedSubStationAlpha.GetHeaderAndStylesFromSubStationAlpha(subtitle.Header);
        var style = AdvancedSubStationAlpha.GetSsaStyle("Default", assaHeader);

        Assert.Equal(SKColors.Yellow, style.Primary);
        Assert.Equal(SKColors.Red, style.Outline);
        Assert.Equal(SKColors.Blue, style.Background);
        Assert.Equal(2m, style.OutlineWidth);
        Assert.Equal(3m, style.ShadowWidth);
        Assert.Equal(11, style.MarginLeft);
        Assert.Equal(12, style.MarginRight);
        Assert.Equal(13, style.MarginVertical);
        Assert.Equal("8", style.Alignment); // SSA 6 (top center) is "an8"
    }

    // Files SE already wrote with the too-wide value must not read back as the default color.
    [Fact]
    public void OverlyWideColorValueIsStillParsed()
    {
        // 4294967040 == 0xFFFFFF00, the 32-bit "&HAABBGGRR" word written unsigned
        var color = AdvancedSubStationAlpha.GetSsaColor("4294967040", SKColors.White);

        Assert.Equal(SKColors.Cyan, color);
    }
}
