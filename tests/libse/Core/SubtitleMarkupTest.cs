using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.Core;

public class SubtitleMarkupTest
{
    private static Subtitle MakeSubtitle(params string[] texts)
    {
        var subtitle = new Subtitle();
        foreach (var text in texts)
        {
            var start = subtitle.Paragraphs.Count * 1000;
            subtitle.Paragraphs.Add(new Paragraph(text, start, start + 900));
        }

        return subtitle;
    }

    [Theory]
    [InlineData(MarkupFixes.FixNesting, "<b><i>text</b></i>", "<b><i>text</i></b>")]
    [InlineData(MarkupFixes.RemoveDuplicateTags, "<i>one<i>two</i></i>", "<i>onetwo</i>")]
    [InlineData(MarkupFixes.RemoveEmptyTags, "<i><b></b></i>text", "text")]
    [InlineData(MarkupFixes.QuoteAttributes, "<font\ncolor=red>", "<font\ncolor=\"red\">")]
    [InlineData(MarkupFixes.JoinSplitTags, "<font\ncolor=red>", "<font color=red>")]
    public void OptionsRunIndependently(MarkupFixes fixes, string input, string expected)
    {
        var subtitle = MakeSubtitle(input);
        Assert.Equal(expected, Assert.Single(SubtitleMarkup.GetCorrections(subtitle, fixes)).Text);
        Assert.Empty(SubtitleMarkup.GetCorrections(MakeSubtitle(expected), fixes));
    }

    [Fact]
    public void CleanupPreservesDifferentStylesAndAmbiguousNesting()
    {
        var subtitle = MakeSubtitle("<font color=red><font color=blue>test</font></font>", "<b><i>A</b>B</i>", "<i>one<i>two</i>");
        Assert.Empty(SubtitleMarkup.GetCorrections(subtitle, MarkupFixes.RemoveDuplicateTags | MarkupFixes.FixNesting));
    }

    [Fact]
    public void SplitNestedTagsAreClosedAndReopenedInOrder()
    {
        var subtitle = MakeSubtitle("A <font color=red><i>first", "second", "third</i></font>.", "<font size=3>fourth</font>");

        var fixes = SubtitleMarkup.GetCorrections(subtitle);

        Assert.Equal("A <font color=red><i>first", subtitle.Paragraphs[0].Text);
        Assert.Equal(4, fixes.Count);
        Assert.Equal("A <font color=\"red\"><i>first</i></font>", fixes[0].Text);
        Assert.Equal("<font color=\"red\"><i>second</i></font>", fixes[1].Text);
        Assert.Equal("<font color=\"red\"><i>third</i></font>.", fixes[2].Text);
        Assert.Equal(fixes[0].Group, fixes[2].Group);
        Assert.NotEqual(fixes[2].Group, fixes[3].Group);

        foreach (var fix in fixes)
        {
            subtitle.Paragraphs[fix.Index].Text = fix.Text;
        }

        Assert.Empty(SubtitleMarkup.GetCorrections(subtitle));
    }

    [Fact]
    public void ReopenedFontKeepsTopAlignmentOnWebVttExport()
    {
        var subtitle = MakeSubtitle("<font color=\"red\">first", @"{\an8}second</font>");
        foreach (var fix in SubtitleMarkup.GetCorrections(subtitle))
        {
            subtitle.Paragraphs[fix.Index].Text = fix.Text;
        }

        var output = new WebVTT().ToText(subtitle, string.Empty);

        Assert.Contains("00:00:01.000 --> 00:00:01.900 " + Configuration.Settings.SubtitleSettings.WebVttCueAn8, output);
        Assert.Equal("{\\an8}<font color=\"red\">second</font>", subtitle.Paragraphs[1].Text);
        Assert.Empty(SubtitleMarkup.GetCorrections(subtitle));
    }

    [Fact]
    public void DoNotWrapAnOverrideOnlyCueInEmptyTags()
    {
        var fixes = SubtitleMarkup.GetCorrections(MakeSubtitle("<i>first", @"{\an8}", "last</i>"));

        Assert.Equal(new[] { 0, 2 }, fixes.Select(f => f.Index));
        Assert.Equal(fixes[0].Group, fixes[1].Group);
    }

    [Theory]
    [InlineData(@"{\an8}{\pos(120,80)}second</i>", @"{\an8}{\pos(120,80)}<i>second</i>")]
    [InlineData(@"{\an8}</i>second", @"{\an8}second")]
    [InlineData(@"second{\an8}</i>", @"<i>second{\an8}</i>")]
    public void OnlyLeadingOverridesStayAheadOfReopenedStyles(string input, string expected)
    {
        var fixes = SubtitleMarkup.GetCorrections(MakeSubtitle("<i>first", input));

        Assert.Equal(expected, fixes[1].Text);
    }

    [Theory]
    [InlineData("<i\r\n>Hi</i\n>", "<i>Hi</i>")]
    [InlineData("<font color=red\n>word</font\r\n>", "<font color=\"red\">word</font>")]
    [InlineData("a<font\r\n  color=red>word</font>\nend", "a<font color=\"red\">word</font>\nend")]
    [InlineData("<font face=\"Times New Roman\" size=14 color=#ff0000>", "<font face=\"Times New Roman\" size=\"14\" color=\"#ff0000\">")]
    [InlineData("<FONT\ncolor='red'>A</FONT>", "<FONT color='red'>A</FONT>")]
    public void OnlyChangeWhitespaceInsideTheTagAndQuoteBareValues(string input, string expected)
    {
        var change = Assert.Single(SubtitleMarkup.GetCorrections(MakeSubtitle(input)));

        Assert.Equal(expected, change.Text);
    }

    [Theory]
    [InlineData("Hello <i>", "world</i>", "Hello ", "<i>world</i>")]
    [InlineData("<i>Hello", "</i> world", "<i>Hello</i>", " world")]
    public void AvoidEmptyTagsAtTheBoundary(string first, string second, string left, string right)
    {
        var fixes = SubtitleMarkup.GetCorrections(MakeSubtitle(first, second));

        Assert.Equal(left, fixes[0].Text);
        Assert.Equal(right, fixes[1].Text);
        Assert.Equal(fixes[0].Group, fixes[1].Group);
    }

    [Theory]
    [InlineData("<i>orphan", "later text")]
    [InlineData("<i><b>wrong", "order</i></b>")]
    [InlineData("<font color=\"red>unclosed", "quote</font>")]
    [InlineData("a < b and x > y", "<unknown data=hello>text</unknown>")]
    [InlineData(@"{\i1}hello{\i0}", "{<font color=red>}")]
    [InlineData("<font color=\"red\">one</font>", "<font color=\"blue\">two</font>")]
    public void LeaveUncertainOrAlreadyValidTextAlone(string first, string second)
    {
        Assert.Empty(SubtitleMarkup.GetCorrections(MakeSubtitle(first, second)));
    }
}
