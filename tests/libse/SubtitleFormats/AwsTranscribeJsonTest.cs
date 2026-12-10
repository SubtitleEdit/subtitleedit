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
}
