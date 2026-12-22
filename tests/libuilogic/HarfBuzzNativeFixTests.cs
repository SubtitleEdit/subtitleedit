using Nikse.SubtitleEdit.UiLogic;

namespace LibUiLogicTests;

public class HarfBuzzNativeFixTests
{
    [Theory]
    [InlineData("linux-x64")]
    [InlineData("linux-arm64")]
    [InlineData("linux-musl-arm64")]
    public void CandidatePathsIncludeMatchingNativeAsset(string rid)
    {
        var paths = HarfBuzzNativeFix.CandidatePaths(rid);
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "libHarfBuzzSharp.so"), paths[0]);
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "runtimes", rid, "native", "libHarfBuzzSharp.so"), paths[1]);
        Assert.Equal("libHarfBuzzSharp.so", paths[^1]);
    }
}
