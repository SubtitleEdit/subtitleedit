using Nikse.SubtitleEdit.Features.Video.SpeechToText;

namespace UITests.Features.Video.SpeechToText;

public class SpeechToTextConsoleOutputTests
{
    private const string Transcript = "[20:20.070 --> 20:20.470]  こんにちは。";

    [Theory]
    [InlineData("\u001b]0; 12% | 1219/9886 | 34:13<4:03:20 | 0.59 audio seconds/s\a")]
    [InlineData("\u001b]2;12%| 1219/9886\u001b\\")]
    public void TitleImmediatelyBeforeTimestamp_SeparatesProgressFromTranscript(string title)
    {
        var (text, progress) = SpeechToTextViewModel.ParseConsoleOutput(title + Transcript);

        Assert.Equal(Transcript, text);
        Assert.Equal(12, progress);
    }

    [Fact]
    public void TitleBetweenSegments_PreservesLineBoundary()
    {
        const string next = "[20:21.000 --> 20:22.000]  はい。";
        var (text, progress) = SpeechToTextViewModel.ParseConsoleOutput(Transcript + "\u001b]0; 13% | x\a" + next);

        Assert.Equal(Transcript + "\n" + next, text);
        Assert.Equal(13, progress);
    }

    [Fact]
    public void TitleOnly_ReportsLatestProgressWithoutLogText()
    {
        var (text, progress) = SpeechToTextViewModel.ParseConsoleOutput("\u001b]0; 12% | x\a\u001b]0; 13% | y\a");

        Assert.Empty(text);
        Assert.Equal(13, progress);
    }

    [Fact]
    public void UnrelatedTitleAndColors_KeepVisibleText()
    {
        var (text, progress) = SpeechToTextViewModel.ParseConsoleOutput("\u001b]0;Engine\a\u001b[32m" + Transcript + "\u001b[0m");

        Assert.Equal(Transcript, text);
        Assert.Null(progress);
    }

    [Theory]
    [InlineData("\a", "")]
    [InlineData("Operation finished in:  0:00:56.698 \a", "Operation finished in:  0:00:56.698 ")]
    [InlineData("\u001b[32m" + Transcript + "\u001b[0m\a", Transcript)]
    public void CompletionBell_IsRemovedWithoutChangingVisibleText(string input, string expected)
    {
        var (text, progress) = SpeechToTextViewModel.ParseConsoleOutput(input);

        Assert.Equal(expected, text);
        Assert.Null(progress);
    }

    [Theory]
    [InlineData(Transcript)]
    [InlineData(" 12% | 1219/9886")]
    [InlineData("[00:20:20.070 --> 00:20:20.470]  □ 100% 日本語")]
    public void PlainOutput_IsUnchanged(string input)
    {
        var (text, progress) = SpeechToTextViewModel.ParseConsoleOutput(input);

        Assert.Equal(input, text);
        Assert.Null(progress);
    }
}
