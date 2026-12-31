using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class AwsTranscribeJsonTest
{
    [Fact]
    public void LoadUsesPrimaryItemsWhenAlternativeTranscriptsArePresent()
    {
        const string json = """
            {"results":{
                "segments":[{"alternatives":[{"items":[
                    {"start_time":"0.1","end_time":"0.6","content":"right"}
                ]}]}],
                "items":[
                    {"start_time":"0.1","end_time":"0.5","type":"pronunciation",
                     "alternatives":[{"content":"write"}]}
                ]
            }}
            """;
        var subtitle = new Subtitle();
        new AwsTranscribeJson().LoadSubtitle(subtitle, new List<string> { json }, "speech.json");

        var cue = Assert.Single(subtitle.Paragraphs);
        Assert.Equal("write", cue.Text);
        Assert.Equal(100, cue.StartTime.TotalMilliseconds);
        Assert.Equal(500, cue.EndTime.TotalMilliseconds);
    }

    [Fact]
    public void LoadFallsBackToNestedItemsWhenResultsHasNoRootItems()
    {
        const string json = """
            {"results":{
                "channel_labels":{"channels":[{"channel_label":"ch_0","items":[
                    {"start_time":"1.0","end_time":"1.5","type":"pronunciation",
                     "alternatives":[{"content":"hello"}]}
                ]}]}
            }}
            """;
        var subtitle = new Subtitle();
        new AwsTranscribeJson().LoadSubtitle(subtitle, new List<string> { json }, "speech.json");

        var cue = Assert.Single(subtitle.Paragraphs);
        Assert.Equal("hello", cue.Text);
        Assert.Equal(1000, cue.StartTime.TotalMilliseconds);
    }

    [Fact]
    public void LoadKeepsUntimedPunctuationWithTheWordAndItsTiming()
    {
        const string json = """
            {"results":{"items":[
                {"start_time":"0.3","end_time":"0.8","alternatives":[{"content":"Wait"}],"type":"pronunciation"},
                {"alternatives":[{"content":","}],"type":"punctuation"},
                {"start_time":"1.2","end_time":"1.6","alternatives":[{"content":"what"}],"type":"pronunciation"},
                {"type":"punctuation","alternatives":[{"content":"?"}]},
                {"type":"punctuation","alternatives":[{"content":"!"}]}
            ]}}
            """;
        var subtitle = new Subtitle();
        new AwsTranscribeJson().LoadSubtitle(subtitle, new List<string> { json }, "speech.json");

        Assert.Equal(2, subtitle.Paragraphs.Count);
        var first = subtitle.Paragraphs[0];
        Assert.Equal("Wait,", first.Text);
        Assert.Equal(300, first.StartTime.TotalMilliseconds);
        Assert.Equal(800, first.EndTime.TotalMilliseconds);
        var second = subtitle.Paragraphs[1];
        Assert.Equal("what?!", second.Text);
        Assert.Equal(1200, second.StartTime.TotalMilliseconds);
        Assert.Equal(1600, second.EndTime.TotalMilliseconds);
    }

    [Fact]
    public void TrailingStraightQuoteWithoutAnOpeningQuoteStaysOnTheLastWord()
    {
        const string json = """
            {"results":{"items":[
                {"start_time":"0","end_time":"1","alternatives":[{"content":"12"}]},
                {"type":"punctuation","alternatives":[{"content":"\""}]}
            ]}}
            """;
        var subtitle = new Subtitle();
        new AwsTranscribeJson().LoadSubtitle(subtitle, new List<string> { json }, "speech.json");
        Assert.Equal("12\"", Assert.Single(subtitle.Paragraphs).Text);
    }

    [Theory]
    [InlineData(@"\u00bf", "?", "¿Vienes?")]
    [InlineData("¡", "!", "¡Vienes!")]
    [InlineData("(", ")", "(Vienes)")]
    [InlineData("“", "”", "“Vienes”")]
    [InlineData(@"\u0022", @"\u0022", "\"Vienes\"")]
    [InlineData("\\\"", "\\\"", "\"Vienes\"")]
    [InlineData("„", "“", "„Vienes“")]
    [InlineData("‚", "‘", "‚Vienes‘")]
    public void LoadKeepsOpeningPunctuationWithTheFollowingWord(string opening, string closing, string expected)
    {
        var json = $$$"""
            {"results":{"items":[
                {"start_time":"0","end_time":"1","alternatives":[{"content":"Hola"}]},
                {"type":"punctuation","alternatives":[{"content":"."}]},
                {"type":"punctuation","alternatives":[{"content":"{{{opening}}}"}]},
                {"start_time":"2","end_time":"3","alternatives":[{"content":"Vienes"}]},
                {"type":"punctuation","alternatives":[{"content":"{{{closing}}}"}]}
            ]}}
            """;
        var subtitle = new Subtitle();
        new AwsTranscribeJson().LoadSubtitle(subtitle, new List<string> { json }, "speech.json");

        Assert.Equal("Hola.", subtitle.Paragraphs[0].Text);
        Assert.Equal(expected, subtitle.Paragraphs[1].Text);
    }

    [Theory]
    [InlineData("“")]
    [InlineData("”")]
    public void LoadClosesLowQuotesBeforeTheNextQuotedPhrase(string closing)
    {
        var json = $$$"""
            {"results":{"items":[
                {"type":"punctuation","alternatives":[{"content":"„"}]},
                {"start_time":"0","end_time":"1","alternatives":[{"content":"Guten"}]},
                {"start_time":"1","end_time":"2","alternatives":[{"content":"Tag"}]},
                {"type":"punctuation","alternatives":[{"content":"{{{closing}}}"}]},
                {"type":"punctuation","alternatives":[{"content":"“"}]},
                {"start_time":"2","end_time":"3","alternatives":[{"content":"Hello"}]},
                {"type":"punctuation","alternatives":[{"content":"”"}]}
            ]}}
            """;
        var subtitle = new Subtitle();
        new AwsTranscribeJson().LoadSubtitle(subtitle, new List<string> { json }, "speech.json");

        Assert.Equal("„Guten", subtitle.Paragraphs[0].Text);
        Assert.Equal("Tag" + closing, subtitle.Paragraphs[1].Text);
        Assert.Equal("“Hello”", subtitle.Paragraphs[2].Text);
    }

    [Fact]
    public void LoadKeepsNestedQuotesAndDiscardsAnOpeningQuoteBeforeAMissingWord()
    {
        const string json = """
            {"results":{"items":[
                {"type":"punctuation","alternatives":[{"content":"„"}]},
                {"type":"punctuation","alternatives":[{"content":"‚"}]},
                {"start_time":"0","end_time":"1","alternatives":[{"content":"Hallo"}]},
                {"type":"punctuation","alternatives":[{"content":"‘"}]},
                {"type":"punctuation","alternatives":[{"content":"!"}]},
                {"type":"punctuation","alternatives":[{"content":"“"}]},
                {"type":"punctuation","alternatives":[{"content":"„"}]},
                {"type":"pronunciation","alternatives":[{"content":"missing"}]},
                {"start_time":"2","end_time":"3","alternatives":[{"content":"Then"}]},
                {"type":"punctuation","alternatives":[{"content":"“"}]},
                {"start_time":"3","end_time":"4","alternatives":[{"content":"Hello"}]},
                {"type":"punctuation","alternatives":[{"content":"”"}]}
            ]}}
            """;
        var subtitle = new Subtitle();
        new AwsTranscribeJson().LoadSubtitle(subtitle, new List<string> { json }, "speech.json");

        Assert.Equal("„‚Hallo‘!“", subtitle.Paragraphs[0].Text);
        Assert.Equal("Then", subtitle.Paragraphs[1].Text);
        Assert.Equal("“Hello”", subtitle.Paragraphs[2].Text);
    }

    [Fact]
    public void LoadDoesNotMovePunctuationAcrossMissingWordsOrRetimestampTimedItems()
    {
        const string json = """
            {"results":{"items":[
                {"start_time":"0","end_time":"1","alternatives":[{"content":"One"}]},
                {"type":"pronunciation","alternatives":[{"content":"missing"}]},
                {"type":"punctuation","alternatives":[{"content":"."}]},
                {"type":"punctuation","alternatives":[{"content":"("}]},
                {"type":"pronunciation","alternatives":[{"content":"also missing"}]},
                {"start_time":"2","end_time":"3","alternatives":[{"content":"Two"}]},
                {"start_time":"3","end_time":"4","type":"punctuation","alternatives":[{"content":"!"}]},
                {"type":"punctuation","alternatives":[{"content":"¿"}]}
            ]}}
            """;
        var subtitle = new Subtitle();
        new AwsTranscribeJson().LoadSubtitle(subtitle, new List<string> { json }, "speech.json");

        Assert.Equal(3, subtitle.Paragraphs.Count);
        Assert.Equal("One", subtitle.Paragraphs[0].Text);
        Assert.Equal("Two", subtitle.Paragraphs[1].Text);
        Assert.Equal("!", subtitle.Paragraphs[2].Text);
        Assert.Equal(3000, subtitle.Paragraphs[2].StartTime.TotalMilliseconds);
    }
}
