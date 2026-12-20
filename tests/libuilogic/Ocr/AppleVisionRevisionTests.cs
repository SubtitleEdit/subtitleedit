using System.Runtime.InteropServices;
using Nikse.SubtitleEdit.UiLogic.Ocr.AppleVision;

namespace LibUiLogicTests.Ocr;

public class AppleVisionRevisionTests
{
    [Theory]
    [InlineData("27.0.1", Architecture.Arm64, false, "en-US", true)]
    [InlineData("27.0.1", Architecture.Arm64, false, "fr-fr", true)]
    [InlineData("27.0.1", Architecture.Arm64, false, "ja-JP", false)]
    [InlineData("27.0.1", Architecture.Arm64, false, null, false)]
    [InlineData("27.0.1", Architecture.Arm64, true, "en-US", false)]
    [InlineData("27.0.1", Architecture.X64, false, "en-US", false)]
    [InlineData("26.6", Architecture.Arm64, false, "en-US", false)]
    [InlineData("27.1", Architecture.Arm64, false, "en-US", false)]
    public void AccurateWorkaround_OnlyForSupportedLanguagesOnAffectedMacs(
        string version, Architecture architecture, bool fast, string? language, bool expected)
    {
        var languages = new Lazy<List<string>>(() => ["en-US", "fr-FR"]);
        Assert.Equal(expected, AppleVisionRecognizer.UseRevision2(
            Version.Parse(version), architecture, fast, language, languages));
    }
}
