using Nikse.SubtitleEdit.Logic.Media;

namespace UITests.Logic.Media;

public class FfmpegOutputEncodingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Category", "ExternalToolEncoding")]
    public void RedirectedDiagnostics_PreserveUnicodeFileNames(bool withHandler)
    {
        using var process = withHandler
            ? FfmpegGenerator.DecodeToRawPcm("音声.wav", "out.raw", 16000, 1, (_, _) => { })
            : FfmpegGenerator.GetProcess("-i 音声.wav", null);

        var encoding = process.StartInfo.StandardErrorEncoding;
        Assert.NotNull(encoding);
        Assert.Equal("音声.wav: No such file", encoding.GetString("音声.wav: No such file"u8));
    }
}
