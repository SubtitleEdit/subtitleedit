using Nikse.SubtitleEdit.Features.Video.SpeechToText.Engines;

namespace UITests.Features.Video.SpeechToText.Engines;

/// <summary>
/// ARK translates non-English speech to English when told "Transcribe the audio in German." (what
/// crispasr builds from -l), so SE passes the instruction in the spoken language via --ask.
/// </summary>
public class CrispAsrArkTests
{
    [Theory]
    [InlineData("de", "--ask \"Bitte transkribiere dieses Audio auf Deutsch.\" ")]
    [InlineData("fr", "--ask \"Transcris cet audio en français.\" ")]
    [InlineData("nl", "--ask \"Transkribeer deze audio in het Nederlands.\" ")]
    [InlineData("pl", "--ask \"Przepisz to nagranie po polsku.\" ")]
    [InlineData("DE", "--ask \"Bitte transkribiere dieses Audio auf Deutsch.\" ")]
    public void GetAskArgument_MeasuredLanguages_GetNativeInstruction(string language, string expected)
    {
        Assert.Equal(expected, CrispAsrArk.GetAskArgument(language, null));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("auto")]
    [InlineData("ja")]
    [InlineData(null)]
    public void GetAskArgument_OtherLanguages_KeepCrispAsrInstruction(string? language)
    {
        Assert.Equal(string.Empty, CrispAsrArk.GetAskArgument(language, null));
    }

    [Theory]
    [InlineData("--ask \"Transkribiere.\"")]
    [InlineData("-bs 4 --ask x")]
    public void GetAskArgument_UserAsk_Wins(string userArgs)
    {
        Assert.Equal(string.Empty, CrispAsrArk.GetAskArgument("de", userArgs));
    }

    [Fact]
    public void GetAskArgument_UnrelatedUserArgs_StillAddsInstruction()
    {
        Assert.StartsWith("--ask ", CrispAsrArk.GetAskArgument("de", "-bs 4 --asked-not"));
    }
}
