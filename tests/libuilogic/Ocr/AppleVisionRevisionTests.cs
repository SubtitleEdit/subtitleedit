using System.Runtime.InteropServices;
using Nikse.SubtitleEdit.UiLogic.Ocr.AppleVision;

namespace LibUiLogicTests.Ocr;

public class AppleVisionRevisionTests
{
    [Theory]
    [InlineData(true, "en-US", true)]
    [InlineData(false, "en-US", false)]
    [InlineData(true, "zh-Hans", false)]
    public void FastRetry_RequiresFailedRequestAndSupportedLanguage(bool failed, string language, bool retry)
    {
        var calls = new List<bool>();
        var languages = new Lazy<List<string>>(() => ["en-US"]);
        var result = AppleVisionRecognizer.RecognizeWithFallback(language, languages, CancellationToken.None, fast =>
        {
            calls.Add(fast);
            if (fast)
            {
                return [new AppleVisionObservation("Hello", 0, 1, 1, 0)];
            }

            return failed ? null : [];
        });

        Assert.Equal(retry ? new[] { false, true } : new[] { false }, calls);
        Assert.Equal(retry ? "Hello" : "", AppleVisionTextLayout.Compose(result));
        Assert.Equal(failed, languages.IsValueCreated);
    }

    [Fact]
    public void FastRetry_HonorsCancellationAfterAccurateRequest()
    {
        using var cts = new CancellationTokenSource();
        var languages = new Lazy<List<string>>(() => ["en-US"]);
        Assert.Throws<OperationCanceledException>(() =>
            AppleVisionRecognizer.RecognizeWithFallback("en-US", languages, cts.Token, fast =>
            {
                Assert.False(fast);
                cts.Cancel();
                return null;
            }));
    }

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
