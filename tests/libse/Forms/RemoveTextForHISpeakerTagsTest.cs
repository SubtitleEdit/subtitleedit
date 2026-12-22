using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms;

namespace LibSETests.Forms;

/// <summary>
/// Removing "JOHN:" dropped a style opened in front of the name, leaving its closing tag behind.
/// </summary>
public class RemoveTextForHISpeakerTagsTest
{
    [Theory]
    [InlineData("<font color=\"red\">JOHN: Hi.</font>|- Yes.", "<font color=\"red\">- Hi.</font>|- Yes.")]
    [InlineData("<font color=\"red\">JOHN: Hi.|(sighs)</font>|- Yes.", "<font color=\"red\">- Hi.</font>|- Yes.")]
    [InlineData("<font color=\"red\">JOHN: Hi.|(sighs)</font>", "<font color=\"red\">Hi.</font>")]
    [InlineData("<font color=\"red\">JOHN: Hi.|Yes.</font>|No.", "<font color=\"red\">Hi.|Yes.</font>|No.")]
    [InlineData("- <i>JOHN: Hi.|(sighs)</i>|- Yes.", "<i>- Hi.</i>|- Yes.")]
    [InlineData("<u>JOHN: Hi.|(sighs)|Yes.</u>|No.", "<u>Hi.|Yes.</u>|No.")]
    [InlineData("<b><i>JOHN: Hi.</i></b>", "<b><i>Hi.</i></b>")]
    [InlineData("<font color=\"red\">JOHN:</font> Hi.", "Hi.")]
    [InlineData("<u>JOHN:</u> Hi.", "Hi.")]
    [InlineData("<i><b>JOHN:</b> Hi.</i>", "<i>Hi.</i>")]
    [InlineData("<i>JOHN:</i> Hi.|<i>Yes.</i>", "Hi.|<i>Yes.</i>")]
    [InlineData("- No!|<font color=\"red\">JOHN: Hi. [slam]</font>", "- No!|<font color=\"red\">- Hi.</font>")]
    [InlineData("- No!|<u>JOHN: Hi. [slam]</u>", "- No!|<u>- Hi.</u>")]
    [InlineData("(sighs) JOHN: Hi.|<font color=\"red\">MARY: Yes.</font>", "- Hi.|<font color=\"red\">- Yes.</font>")]
    [InlineData("<font color=\"red\">JOHN: It's 10:30.</font>", "<font color=\"red\">It's 10:30.</font>")]
    [InlineData("<font color=\"red\">JOHN:|Hi.</font>", "<font color=\"red\">Hi.</font>")]
    [InlineData("<i>JOHN:|Hi.</i>", "<i>Hi.</i>")]
    [InlineData("<font color=\"red\"><i>JOHN:</i>|No! I know</font>", "<font color=\"red\">No! I know</font>")]
    [InlineData("<u>JOHN:</u>|JOHN: Hi.", "Hi.")] // threw IndexOutOfRangeException
    [InlineData("<b>JOHN: JOHN:|JOHN: Hi.</b>", "<b>Hi.</b>")] // same
    public void SpeakerNameKeepsStylesBalanced(string text, string expected)
    {
        Assert.Equal(expected.Replace("|", Environment.NewLine), Remove(text, false));
    }

    [Theory]
    [InlineData("<i>Hi. [music</i>|playing]", "<i>Hi.</i>")]
    [InlineData("<font color=\"red\">JOHN: Hi. [music</font>|playing] I know.", "<font color=\"red\">Hi.</font> I know.")]
    [InlineData("[music|<b>playing] I know.</b>", "<b>I know.</b>")]
    [InlineData("What? [music|<i>playing]</i>", "What?")]
    [InlineData("<i>[music</i>|playing] No!", "No!")]
    [InlineData("Hi. [<i>music</i>] Yes.", "Hi. Yes.")]
    [InlineData("Hello there. [music|<b>playing] I know.</b>", "Hello there. <b>I know.</b>")]
    [InlineData("Hello there. <i>[music</i>|playing] I know.", "Hello there. I know.")]
    [InlineData("- Yes.|[music|<u>[slam] playing]</u>", "- Yes.")]
    public void SoundCueCrossingStyleKeepsTagsBalanced(string text, string expected)
    {
        Assert.Equal(expected.Replace("|", Environment.NewLine), Remove(text.Replace("|", Environment.NewLine), false));
    }

    [Theory]
    [InlineData("<i>JOHN: It's 10:30.</i>", "<i>It's 10:30.</i>")]
    [InlineData("<i>John: It's 10:30.</i>", "<i>John: It's 10:30.</i>")]
    public void OnlyUppercaseNamesIgnoresTags(string text, string expected)
    {
        Assert.Equal(expected, Remove(text, true));
    }

    private static string Remove(string text, bool onlyUppercase)
    {
        var settings = new RemoveTextForHISettings(new Subtitle())
        {
            OnlyIfInSeparateLine = false,
            RemoveIfAllUppercase = false,
            RemoveInterjections = false,
            RemoveTextBeforeColon = true,
            RemoveTextBeforeColonOnlyUppercase = onlyUppercase,
            RemoveTextBetweenParentheses = true,
            RemoveTextBetweenSquares = true,
            RemoveWhereContains = false,
        };

        return new RemoveTextForHI(settings).RemoveTextFromHearImpaired(text.Replace("|", Environment.NewLine), "en");
    }
}
