using Nikse.SubtitleEdit.Features.Tools.AiReview;

namespace UITests.Features.Tools.AiReview;

public class AiReviewProtocolTests
{
    [Theory]
    [InlineData("<i>helo</i>", "hello", "<i>hello</i>")]
    [InlineData("<s>helo</s>", "<s>hello", "<s>hello</s>")]
    [InlineData("<font color=red>helo</font>", "<font color=blue>hello</font>", "<font color=red>hello</font>")]
    [InlineData(@"{\an8}<font color='red'><b>helo</b></font>", "<b><b>hello</b></b>", @"{\an8}<font color='red'><b>hello</b></font>")]
    [InlineData("helo", "<u>hello</u>", "hello")]
    public void ProtectWholeCueFormatting(string original, string answer, string expected)
    {
        var line = AiReviewProtocol.PrepareLine(original);
        Assert.Equal("helo", line.Text);
        var result = AiReviewProtocol.RestoreLine(line, answer);
        Assert.Equal(expected, result);
        Assert.True(AiReviewProtocol.TagsMatch(original, result));
    }

    [Theory]
    [InlineData("<i>Hello</i> and <i>bye</i>")]
    [InlineData("<font color=red>Hello</font> <font color=blue>bye</font>")]
    [InlineData("Hello <b>there</b>")]
    public void LostInlineFormattingStillFailsValidation(string original)
    {
        var line = AiReviewProtocol.PrepareLine(original);
        Assert.Equal(original, line.Text);
        Assert.False(AiReviewProtocol.TagsMatch(original, AiReviewProtocol.RestoreLine(line, "Hello!")));
    }

    [Theory]
    [InlineData("I really love you.")]
    [InlineData("I really <i>love</i> you.")]
    [InlineData("I <b>really</b> love you.")]
    public void RecoverInlineStyleAroundSingleCorrectedWord(string answer)
    {
        var line = AiReviewProtocol.PrepareLine("I <i>realy</i> love you.");
        Assert.Equal("I <i>really</i> love you.", AiReviewProtocol.RestoreLine(line, answer));
    }

    [Fact]
    public void PunctuationEditCannotMoveEmphasisToAnotherWord()
    {
        const string before = "I <i>really</i> love you.";
        Assert.False(AiReviewProtocol.TagsMatch(before, "I really <i>love</i> you!"));
        Assert.True(AiReviewProtocol.TagsMatch(before, "I <i>really</i> love you!"));
    }

    [Fact]
    public void BuildUserContent_WritesActorAndStyleOnlyWhenPresent()
    {
        var chunk = new ReviewChunk();
        chunk.Lines.Add(new ReviewLine(1, "Overboard", "Narrator", "Sign"));
        chunk.Lines.Add(new ReviewLine(2, "Hello", null, "  "));

        var json = AiReviewProtocol.BuildUserContent(chunk);

        Assert.Contains("\"n\":1,\"text\":\"Overboard\",\"actor\":\"Narrator\",\"style\":\"Sign\"", json);
        Assert.Contains("\"n\":2,\"text\":\"Hello\"}", json);
        Assert.DoesNotContain("\"actor\":\"\"", json);
    }

    // The chunk JSON is what the model reads (the server decodes only the request's outer layer),
    // so non-ASCII text must stay readable instead of becoming \uXXXX escapes.
    [Fact]
    public void BuildUserContent_KeepsNonAsciiTextReadable()
    {
        var chunk = new ReviewChunk();
        chunk.Lines.Add(new ReviewLine(1, "Åse sagde: \"nej\" – 你好", "Günther"));

        var json = AiReviewProtocol.BuildUserContent(chunk);

        Assert.Contains("Åse sagde: \\\"nej\\\" – 你好", json);
        Assert.Contains("\"actor\":\"Günther\"", json);
        Assert.DoesNotContain("\\u", json);
    }

    [Fact]
    public void ParseChanges_StrippedText_EchoMatchesStrippedLine()
    {
        var editable = new Dictionary<int, string> { { 1, "Overbored" } };

        var changes = AiReviewProtocol.ParseChanges(
            "{\"changes\":[{\"n\":1,\"orig\":\"Overbored\",\"text\":\"Overboard\",\"reason\":\"typo\",\"category\":\"spelling\"}]}",
            editable);

        Assert.Single(changes);
        Assert.Equal("Overboard", changes[0].NewText);
    }
}
