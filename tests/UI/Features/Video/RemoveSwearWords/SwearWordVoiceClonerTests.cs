using Nikse.SubtitleEdit.Features.Files.ImportPlainText;
using Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;
using Nikse.SubtitleEdit.Logic.Config;
using ClipCheck = Nikse.SubtitleEdit.Features.Video.RemoveSwearWords.SwearWordVoiceCloner.ClipCheck;

namespace UITests.Features.Video.RemoveSwearWords;

public class SwearWordVoiceClonerTests
{
    private const string NoSpeech = "crispasr: warning: no speech detected in 'take.wav.16.wav'";

    [Fact]
    public async Task MissingTranscriptAfterNoSpeech_RetriesAndChecksEachNewTake()
    {
        var takes = 0;
        var clip = await SwearWordVoiceCloner.GenerateCheckedClipAsync("heck",
            () => Task.FromResult($"take{++takes}"),
            file => file switch
            {
                "take1" => throw ForcedAlignerException.FromProcessExit("Speech-to-text failed", 0, NoSpeech),
                "take2" => Task.FromResult(ClipCheck.SwearWord),
                _ => Task.FromResult(ClipCheck.Accepted),
            }, TestContext.Current.CancellationToken);

        Assert.Equal("take3", clip);
    }

    [Fact]
    public async Task EmptyTranscripts_StopAfterThreeTakesAndIdentifyReplacement()
    {
        var takes = 0;
        var error = await Assert.ThrowsAsync<SwearWordVoiceCloner.RejectedClipException>(() =>
            SwearWordVoiceCloner.GenerateCheckedClipAsync("heck",
                () => Task.FromResult($"take{++takes}"), _ => Task.FromResult(ClipCheck.NoSpeech),
                TestContext.Current.CancellationToken));

        Assert.Equal(3, takes);
        Assert.Equal(string.Format(Se.Language.Video.RemoveSwearWords.ClonedVoiceNoSpeechX, "heck"), error.Message);
        Assert.Contains("heck", error.Message);
    }

    [Theory]
    [InlineData(1, NoSpeech)]
    [InlineData(0, "could not write output")]
    public async Task OtherTranscriptionFailures_PropagateImmediately(int exitCode, string detail)
    {
        var takes = 0;
        var failure = ForcedAlignerException.FromProcessExit("Speech-to-text failed", exitCode, detail);
        var error = await Assert.ThrowsAsync<ForcedAlignerException>(() =>
            SwearWordVoiceCloner.GenerateCheckedClipAsync("heck",
                () => Task.FromResult($"take{++takes}"), _ => throw failure, TestContext.Current.CancellationToken));

        Assert.Same(failure, error);
        Assert.Equal(1, takes);
    }
}
