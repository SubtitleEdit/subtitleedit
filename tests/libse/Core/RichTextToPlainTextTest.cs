using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.Core;

public class RichTextToPlainTextTest
{
    [Fact]
    public void TestConvertToRtfSlash()
    {
        var result = RichTextToPlainText.ConvertToRtf(@"Brian\Benny!");
        Assert.Contains(@"Brian\\Benny!", result);
        result = RichTextToPlainText.ConvertToText(result);
        Assert.True(result.Trim() == @"Brian\Benny!");
    }

    [Fact]
    public void TestConvertToRtfCurlyBracketStart()
    {
        var result = RichTextToPlainText.ConvertToRtf(@"Brian{Benny!");
        Assert.Contains(@"Brian\{Benny!", result);
        result = RichTextToPlainText.ConvertToText(result);
        Assert.True(result.Trim() == @"Brian{Benny!");
    }

    [Fact]
    public void TestConvertToRtfCurlyBracketEnd()
    {
        var result = RichTextToPlainText.ConvertToRtf(@"Brian}Benny!");
        Assert.Contains(@"Brian\}Benny!", result);
        result = RichTextToPlainText.ConvertToText(result);
        Assert.True(result.Trim() == @"Brian}Benny!");
    }

    /// <summary>
    /// The last conversion is reused (every RTF based format converts the same document when a
    /// file is opened), so switching documents must never hand back the previous result.
    /// </summary>
    [Fact]
    public void RepeatedConversionsFollowTheInput()
    {
        var first = RichTextToPlainText.ConvertToRtf("First document");
        var second = RichTextToPlainText.ConvertToRtf("Second document");

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal("First document", RichTextToPlainText.ConvertToText(first).Trim());
            Assert.Equal("First document", RichTextToPlainText.ConvertToText(new string(first.ToCharArray())).Trim());
            Assert.Equal("Second document", RichTextToPlainText.ConvertToText(second).Trim());
        }
    }

    [Fact]
    public void EmojiSurvivesRtfRoundTrip()
    {
        var rtf = RichTextToPlainText.ConvertToRtf("Smile \U0001F600 now");
        Assert.Equal("Smile \U0001F600 now", RichTextToPlainText.ConvertToText(rtf).Trim());
    }

    /// <summary>
    /// Word and WordPad write \u as a signed 16-bit number, with a fallback character after each half.
    /// </summary>
    [Theory]
    [InlineData(@"{\rtf1\ansi\uc1 Smile \u-10179?\u-8704? now\par}")]
    [InlineData(@"{\rtf1\ansi\uc1 Smile \u-10179\'5f\u-8704\'5f now\par}")]
    [InlineData(@"{\rtf1\ansi\uc1 Smile \u-10179\{\u-8704\} now\par}")]
    [InlineData(@"{\rtf1\ansi\uc1 Smile \u-10179\~\u-8704\\ now\par}")]
    [InlineData(@"{\rtf1\ansi\uc0 Smile \u55357 \u56832  now\par}")]
    public void EmojiInSignedAndUnsignedNotation(string rtf)
    {
        Assert.Equal("Smile \U0001F600 now", RichTextToPlainText.ConvertToText(rtf).Trim());
    }

    [Fact]
    public void EscapedFallbackSymbolsCountOnceEach()
    {
        Assert.Equal("Å!", RichTextToPlainText.ConvertToText(@"{\rtf1\ansi\uc2\u197\\\~!}"));
    }

    [Fact]
    public void RtfSubtitleWithEmojiCanBeOpened()
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Smile \U0001F600 now", 1000, 3000));
        subtitle.Paragraphs.Add(new Paragraph("Second line", 4000, 6000));
        var lines = new Rtf1().ToText(subtitle, "title").SplitToLines();

        var loaded = Subtitle.Parse(lines, ".rtf");

        Assert.NotNull(loaded);
        Assert.Equal(2, loaded.Paragraphs.Count);
        Assert.Equal("Smile \U0001F600 now", loaded.Paragraphs[0].Text);
    }
}
