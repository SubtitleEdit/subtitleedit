using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;

namespace LibSETests.SubtitleFormats;

public class JsonCueTextTest
{
    [Theory]
    [InlineData(typeof(JsonType8))]
    [InlineData(typeof(JsonType8b))]
    [InlineData(typeof(JsonType10))]
    [InlineData(typeof(JsonType11))]
    public void BracketsInDialogueSurviveSaveAndReopen(Type formatType)
    {
        var format = (SubtitleFormat)Activator.CreateInstance(formatType)!;
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("Are you there?", 1000, 2000));
        source.Paragraphs.Add(new Paragraph("[door closes]", 3000, 4500));
        source.Paragraphs.Add(new Paragraph("She said \"{wait}\".", 5000, 7000));
        source.Paragraphs.Add(new Paragraph(@"Code: [x] } \", 8200, 9500));
        source.Paragraphs.Add(new Paragraph("Next.", 11000, 12500));

        var result = Subtitle.Parse(format.ToText(source, "test").SplitToLines(), ".json");

        Assert.NotNull(result);
        Assert.IsType(formatType, result.OriginalFormat);
        Assert.Equal(source.Paragraphs.Select(p => p.Text), result.Paragraphs.Select(p => p.Text));
        Assert.Equal(source.Paragraphs.Select(p => p.StartTime.TotalMilliseconds),
            result.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
        if (format is not JsonType11) // Type 11 stores only start times.
        {
            Assert.Equal(source.Paragraphs.Select(p => p.EndTime.TotalMilliseconds),
                result.Paragraphs.Select(p => p.EndTime.TotalMilliseconds));
        }
    }

    [Theory]
    [InlineData(typeof(JsonType8), """{"cues":[{"text" : "A } and [", "start_time":1.25,"end_time":2.5}]}""", "A } and [", 1250)]
    [InlineData(typeof(JsonType8b), """[{"start_time":1000,"speaker":"[A]","end_time":3000,"text":"[door]"}]""", "[door]", 1000)]
    [InlineData(typeof(JsonType10), """{"vostf":[{"text":"[door]","startTime":1,"endTime":2}]}""", "[door]", 1000)]
    [InlineData(typeof(JsonType11), """[{"type":"line","line":"[door]","milliseconds":1200}]""", "[door]", 1200)]
    public void CaptionAndMetadataAreReadFromTheirOwnFields(Type type, string json, string expected, int start)
    {
        var result = Subtitle.Parse(new List<string> { json }, ".json");

        Assert.NotNull(result);
        Assert.IsType(type, result.OriginalFormat);
        var cue = Assert.Single(result.Paragraphs);
        Assert.Equal(expected, cue.Text);
        Assert.Equal(start, cue.StartTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData("""{"id":"[a]","cues":[{"start_time":1,"end_time":2,"text":"Hi"}]}""")]
    [InlineData("""{"cues":[{"start_time":1,"end_time":2,"text":"Hi"}],"text":"[a]"}""")]
    public void BracketsInWrapperDoNotPreventDetection(string json)
    {
        var result = Subtitle.Parse(new List<string> { json }, ".json");

        Assert.NotNull(result);
        Assert.IsType<JsonType8>(result.OriginalFormat);
        Assert.Equal("Hi", Assert.Single(result.Paragraphs).Text);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""[{"startTime":1,"endTime":2,"text":"Word"}]""")]
    public void TimedWrapperDoesNotReplaceItsCueList(string words)
    {
        var json = $$"""
            {"startTime":0,"endTime":10,"words":{{words}},"vostf":[
              {"startTime":1,"endTime":2,"text":"A"},
              {"startTime":3,"endTime":4,"text":"[door]"},
              {"startTime":5,"endTime":6,"text":"C"}
            ],"text":"Summary"}
            """;
        var result = Subtitle.Parse(json.SplitToLines(), ".json");

        Assert.NotNull(result);
        Assert.IsType<JsonType10>(result.OriginalFormat);
        Assert.Equal(new[] { "A", "[door]", "C" }, result.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void WordTimingsDoNotOverrideADifferentCaptionFormat()
    {
        var json = """
            [{"milliseconds":1000,"line":"A","words":[{"start_time":1,"end_time":2,"text":"Word"}]},
             {"milliseconds":3000,"line":"B"},{"milliseconds":5000,"line":"C"}]
            """;
        var result = Subtitle.Parse(json.SplitToLines(), ".json");

        Assert.NotNull(result);
        Assert.IsType<JsonType11>(result.OriginalFormat);
        Assert.Equal(new[] { "A", "B", "C" }, result.Paragraphs.Select(p => p.Text));
    }

    [Theory]
    [InlineData("""{"start_time":"","end_time":"","text":""}""")]
    [InlineData("""{"start_time":1,"end_time":"unknown","text":"Translation"}""")]
    [InlineData("""{"start_time":1,"end_time":3,"text":"Translation"}""")]
    [InlineData("""[{"start_time":1,"end_time":"unknown","text":"Translation"}]""")]
    [InlineData("""[{"start_time":1,"end_time":3,"text":"Bonjour"}]""")]
    public void NestedTranslationDoesNotReplaceCaption(string translation)
    {
        var json = $$"""
            [{"start_time":1,"end_time":3,"text":"Hello","translation":{{translation}}},
             {"start_time":4,"end_time":6,"text":"Goodbye"},
             {"start_time":7,"end_time":9,"text":"Next"}]
            """;

        var result = Subtitle.Parse(json.SplitToLines(), ".json");

        Assert.NotNull(result);
        Assert.Equal(new[] { "Hello", "Goodbye", "Next" }, result.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void TimedWordsAreNotExtraCaptions()
    {
        var json = """
            [{"start_time":1,"end_time":3,"text":"Door closes.","words":[{"start_time":1,"end_time":2,"text":"[door]"}]},
             {"start_time":4,"end_time":5,"text":"Next."}]
            """;
        var result = Subtitle.Parse(json.SplitToLines(), ".json");

        Assert.NotNull(result);
        Assert.IsType<JsonType8>(result.OriginalFormat);
        Assert.Equal(new[] { "Door closes.", "Next." }, result.Paragraphs.Select(p => p.Text));
    }

    [Theory]
    [InlineData("""[{"start_time":1000,"end_time":3000,"subtitle_content":"Door closes.","words":[{"start_time":1000,"end_time":2000,"text":"[door]"},{"start_time":2000,"end_time":3000,"text":"[closes]"}]}]""", "Door closes.")]
    [InlineData("""[{"start_time":1000,"end_time":3000,"subtitle_content":"[music]","type":"text","id":5}]""", "[music]")]
    [InlineData("""[{"start_time":1000,"end_time":3000,"subtitle_content":"Say 'text': hello","type":"text"}]""", "Say 'text': hello")]
    public void MetadataDoesNotStealAType24Caption(string json, string expected)
    {
        var result = Subtitle.Parse(new List<string> { json }, ".json");

        Assert.NotNull(result);
        Assert.IsType<JsonType24>(result.OriginalFormat);
        Assert.Equal(expected, Assert.Single(result.Paragraphs).Text);
    }

    [Fact]
    public void Type24WithAnExtraTextFieldKeepsAllCaptions()
    {
        var json = """
            [{"start_time":1000,"end_time":3000,"subtitle_content":"First","text":"Source"},
             {"start_time":4000,"end_time":6000,"subtitle_content":"Second"}]
            """;
        var result = Subtitle.Parse(json.SplitToLines(), ".json");

        Assert.NotNull(result);
        Assert.IsType<JsonType24>(result.OriginalFormat);
        Assert.Equal(new[] { "First", "Second" }, result.Paragraphs.Select(p => p.Text));
    }

    [Fact]
    public void MultipleShortTokensDoNotReplaceOneBracketedCaption()
    {
        var json = """
            [{"tokens":[{"start_time":1,"end_time":2,"text":"A"},{"start_time":2,"end_time":3,"text":"B"}],
              "milliseconds":1000,"line":"[A B]"}]
            """;
        var result = Subtitle.Parse(json.SplitToLines(), ".json");

        Assert.NotNull(result);
        Assert.IsType<JsonType11>(result.OriginalFormat);
        Assert.Equal("[A B]", Assert.Single(result.Paragraphs).Text);
    }

    [Fact]
    public void TimeUnitInMetadataIsNotTheTimestamp()
    {
        var json = """
            [{"unit":"milliseconds","speaker":"[A]","milliseconds":1234,"line":"OK"},
             {"milliseconds":2000,"line":"Next"}]
            """;
        var result = Subtitle.Parse(json.SplitToLines(), ".json");

        Assert.NotNull(result);
        Assert.IsType<JsonType11>(result.OriginalFormat);
        Assert.Equal(new[] { 1234.0, 2000.0 }, result.Paragraphs.Select(p => p.StartTime.TotalMilliseconds));
    }

    [Theory]
    [InlineData("""[{"start_time":1,"end_time":2,"speaker":"[A]","text":["Hi"]}]""")]
    [InlineData("""[{"sort":"start_time","start_time":1,"end_time":2,"text":["Hi"]}]""")]
    [InlineData("""[{"start_time":1,"end_time":2,"text":["Hi"]}]""")]
    public void ArrayValueIsNotAStringCaption(string json)
    {
        var lines = new List<string> { json };

        Assert.False(new JsonType8().IsMine(lines, "test.json"));
        Assert.False(new JsonType8b().IsMine(lines, "test.json"));
    }

    [Theory]
    [InlineData("""[{"milliseconds":1200,"line":123,"id":7}]""")]
    [InlineData("""{"vostf":[{"startTime":1,"endTime":2,"text":123,"id":7}]}""")]
    public void UnquotedNumericCaptionsStillLoad(string json)
    {
        var result = Subtitle.Parse(new List<string> { json }, ".json");

        Assert.NotNull(result);
        Assert.Equal("123", Assert.Single(result.Paragraphs).Text);
    }

    [Fact]
    public void BrokenStringsDoNotHideTheNextCompleteCue()
    {
        var json = """[{"start_time":1,"end_time":2,"text":"oops},{"start_time":3,"end_time":4,"text":"OK"},{"start_time":5,"end_time":6,"text":"oops}]""";
        var result = new Subtitle();
        new JsonType8().LoadSubtitle(result, new List<string> { json }, "test.json");

        Assert.Equal("OK", Assert.Single(result.Paragraphs).Text);
    }
}
