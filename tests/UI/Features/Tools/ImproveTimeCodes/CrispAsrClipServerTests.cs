using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;

namespace UITests.Features.Tools.ImproveTimeCodes;

public class CrispAsrClipServerTests
{
    [Fact]
    public void ClipServer_ParseWords_ReadsTheWordTimesOfAllSegments()
    {
        const string json = """
            {"task":"transcribe","text":"fellow Americans ask","segments":[
              {"id":0,"text":"fellow Americans","words":[{"word":"fellow","start":0.56,"end":0.96},{"word":" Americans","start":0.96,"end":1.84}]},
              {"id":1,"text":"ask","words":[{"word":"ask","start":2.0,"end":2.25}]}]}
            """;

        var words = CrispAsrClipServer.ParseWords(json);

        Assert.Equal(new[] { "fellow", "Americans", "ask" }, words.Select(w => w.Word));
        Assert.Equal(0.96, words[1].StartSeconds, 3);
        Assert.Equal(2.25, words[2].EndSeconds, 3);
    }

    [Fact]
    public void ParseWords_SilenceIsNoWords()
    {
        Assert.Empty(CrispAsrClipServer.ParseWords("""{"text":"","segments":[]}"""));
    }

    [Theory]
    [InlineData("""{"text":"Hi","segments":[]}""")]
    [InlineData("""{"text":"Hi","segments":[{"text":"Hi"}]}""")]
    [InlineData("""{"segments":[{"text":"Hi","words":[]}]}""")]
    [InlineData("""{"segments":[{"text":"Hi","words":[{"word":" "}]}]}""")]
    public void RejectTextWithoutWordTimes(string json)
    {
        Assert.Throws<InvalidDataException>(() => CrispAsrClipServer.ParseWords(json));
    }
}
