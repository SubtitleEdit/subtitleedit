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
}
