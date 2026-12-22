using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.Core;

public class JsonTest
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ObjectSeparatorsInTextRoundTrip(bool subUrbia)
    {
        SubtitleFormat format = subUrbia ? new SubUrbia() : new Json();
        var original = new Subtitle();
        original.Paragraphs.Add(new Paragraph("quote \"},{ and \\", 1000, 2000) { Extra = @"C:\new" });
        original.Paragraphs.Add(new Paragraph("second", 3000, 4000));

        var loaded = new Subtitle();
        format.LoadSubtitle(loaded, [format.ToText(original, string.Empty)], string.Empty);

        Assert.Equal(original.Paragraphs.Select(p => p.Text), loaded.Paragraphs.Select(p => p.Text));
        if (subUrbia)
        {
            Assert.Equal(original.Paragraphs[0].Extra, loaded.Paragraphs[0].Extra);
        }
    }

    [Theory]
    [InlineData("""a\u005c\", suffix""", "a\\\", suffix")]
    [InlineData("""a\u0022}, suffix""", "a\"}, suffix")]
    [InlineData("""\u005cn""", @"\n")]
    [InlineData("""\\u0041""", @"\u0041")]
    [InlineData("@__1", "@__1")]
    public void ReadTagDecodesEscapesOnce(string encoded, string expected)
    {
        var json = "{\"txt\":\"" + encoded + "\",\"clr\":1}";
        Assert.Equal(expected, Json.DecodeJsonText(Json.ReadTag(json, "txt")));
    }

    [Theory]
    [InlineData(@"a\nb")]
    [InlineData(@"a\r\nb")]
    public void DecodeNormalizesEscapedLineBreaks(string encoded)
    {
        Assert.Equal("a" + Environment.NewLine + "b", Json.DecodeJsonText(encoded));
    }

    [Fact]
    public void TestUnicodeFirst()
    {
        var result = Json.DecodeJsonText("ב ");
        Assert.Equal("ב ", result);
    }

    [Fact]
    public void TestUnicodeLast()
    {
        var result = Json.DecodeJsonText(" ב");
        Assert.Equal(" ב", result);
    }

    [Fact]
    public void TestConsecutiveUnicodeEscapes()
    {
        // Raw JSON unicode escapes (as they appear in API responses like Baidu)
        // 对 = 对, 不 = 不, 起 = 起 → "对不起" (I'm sorry in Chinese)
        var input = "\\u5bf9\\u4e0d\\u8d77";
        var result = Json.DecodeJsonText(input);
        Assert.Equal("对不起", result);
    }

    [Fact]
    public void TestMixedUnicodeAndLiteralChars()
    {
        // Mixed: literal 对, escaped 不, literal 起 (as Baidu API may return)
        var input = "对\\u4e0d起";
        var result = Json.DecodeJsonText(input);
        Assert.Equal("对不起", result);
    }

    [Fact]
    public void TestEncodeTabIsEscaped()
    {
        // A literal tab is a JSON control character and must be escaped, otherwise the
        // request body is invalid JSON (see issue #11965).
        var result = Json.EncodeJsonText("a\tb");
        Assert.Equal("a\\tb", result);
    }

    [Fact]
    public void TestEncodeStrayNewLineIsNotRawControlChar()
    {
        // A bare \n (non-platform line ending) must become the placeholder, not a raw
        // control character that breaks the JSON body.
        var result = Json.EncodeJsonText("a\nb");
        Assert.Equal("a<br />b", result);
        Assert.DoesNotContain('\n', result);
    }

    [Fact]
    public void TestEncodeOtherControlCharIsUnicodeEscaped()
    {
        var result = Json.EncodeJsonText("ab");
        Assert.Equal("a\\u0001b", result);
    }

    [Fact]
    public void TestEncodeDecodeTabRoundTrip()
    {
        var result = Json.DecodeJsonText(Json.EncodeJsonText("a\tb"));
        Assert.Equal("a\tb", result);
    }
}
