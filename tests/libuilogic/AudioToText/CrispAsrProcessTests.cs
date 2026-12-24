using Nikse.SubtitleEdit.UiLogic.AudioToText;

namespace LibUiLogicTests.AudioToText;

public class CrispAsrProcessTests
{
    [Fact]
    [Trait("Category", "ExternalToolEncoding")]
    public void Diagnostics_PreserveUtf8PathsOnBothStreams()
    {
        var info = CrispAsrProcess.CreateStartInfo("crispasr");
        Assert.NotNull(info.StandardErrorEncoding);
        Assert.NotNull(info.StandardOutputEncoding);
        Assert.Equal("input file not found '音声.wav'", info.StandardErrorEncoding.GetString("input file not found '音声.wav'"u8));
        Assert.Equal("音声.wav", info.StandardOutputEncoding.GetString("音声.wav"u8));
    }
}
