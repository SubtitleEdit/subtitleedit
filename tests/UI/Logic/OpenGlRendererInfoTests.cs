using Nikse.SubtitleEdit.Logic.VideoPlayers;

namespace Tests.Logic;

public class OpenGlRendererInfoTests
{
    [Theory]
    [InlineData("wayland", ", XDG_SESSION_TYPE=wayland")]
    [InlineData("unknown", ", XDG_SESSION_TYPE=unknown")]
    [InlineData(null, "")]
    public void Describe_ReportsActiveRendererAndOptionalSession(string? session, string suffix)
    {
        var details = OpenGlRendererInfo.Describe("AMD", "Radeon 780M", "4.6 Mesa", session);
        Assert.Equal("GL_VENDOR=AMD, GL_RENDERER=Radeon 780M, GL_VERSION=4.6 Mesa" + suffix, details);
    }

    [Theory]
    [InlineData("llvmpipe (LLVM 21.1.8, 256 bits)", true)]
    [InlineData("softpipe", true)]
    [InlineData("Mesa Software Rasterizer", true)]
    [InlineData("Google SwiftShader", true)]
    [InlineData("NVIDIA GeForce RTX 4070/PCIe/SSE2", false)]
    [InlineData("Apple M2", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsSoftwareRenderer_DetectsKnownRasterizers(string? renderer, bool expected)
    {
        Assert.Equal(expected, OpenGlRendererInfo.IsSoftwareRenderer(renderer));
    }

    [Theory]
    [InlineData("llvmpipe (LLVM 19.1.7, 256 bits)", true, true)]
    [InlineData("LLVMpipe", true, true)]
    [InlineData("llvmpipe", false, false)]
    [InlineData("softpipe", true, false)]
    [InlineData("AMD Radeon 780M Graphics", true, false)]
    [InlineData(null, true, false)]
    public void UseMpvSinglePass_OnlyForLinuxLlvmpipe(string? renderer, bool isLinux, bool expected)
    {
        Assert.Equal(expected, OpenGlRendererInfo.UseMpvSinglePass(renderer, isLinux));
    }

    [Fact]
    public void GetPlayerSubName_HardwareRendererStaysPlainOpenGl()
    {
        Assert.Equal("OpenGL", OpenGlRendererInfo.GetPlayerSubName("NVIDIA GeForce RTX 4070/PCIe/SSE2"));
        Assert.Equal("OpenGL", OpenGlRendererInfo.GetPlayerSubName(null));
    }

    [Fact]
    public void GetPlayerSubName_SoftwareRendererShowsShortName()
    {
        Assert.Equal("OpenGL (llvmpipe)", OpenGlRendererInfo.GetPlayerSubName("llvmpipe (LLVM 21.1.8, 256 bits)"));
        Assert.Equal("OpenGL (softpipe)", OpenGlRendererInfo.GetPlayerSubName("softpipe"));
    }
}
