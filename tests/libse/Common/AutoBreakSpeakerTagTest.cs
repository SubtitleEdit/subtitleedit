using Nikse.SubtitleEdit.Core.Common;

namespace LibSETests.Common;

/// <summary>
/// Translation models often hand a two-speaker cue back on one line with both speaker names kept,
/// and the break by length then put the second name mid-line. When both lines of a break start with
/// a speaker name, the break now counts as a dialog break, like one before a dash: it wins over the
/// balanced break and may leave a line over the maximum. A name on the second line alone does not
/// count, so ordinary text breaks as before.
/// </summary>
[Collection("NonParallelTests")] // changes the global AutoBreakDashEarly
public class AutoBreakSpeakerTagTest : IDisposable
{
    private const int MaximumLength = 43;
    private readonly bool _dashEarly = Configuration.Settings.Tools.AutoBreakDashEarly;

    public AutoBreakSpeakerTagTest()
    {
        Configuration.Settings.Tools.AutoBreakDashEarly = true; // the default; the dialog break depends on it
    }

    public void Dispose()
    {
        Configuration.Settings.Tools.AutoBreakDashEarly = _dashEarly;
    }

    private static string Break(string text)
    {
        return Utilities.AutoBreakLine(text, MaximumLength, 33, "en").Replace(Environment.NewLine, "|");
    }

    /// <summary>The same break with the dialog preference off: what the length rule alone gives.</summary>
    private static string BreakByLengthOnly(string text)
    {
        Configuration.Settings.Tools.AutoBreakDashEarly = false;
        try
        {
            return Break(text);
        }
        finally
        {
            Configuration.Settings.Tools.AutoBreakDashEarly = true;
        }
    }

    [Theory]
    [InlineData("Inspector: I can hear it quite clearly, the wall is thin. Erik: Don't open that door.",
                "Inspector: I can hear it quite clearly, the wall is thin.|Erik: Don't open that door.")]
    [InlineData("Inspector: Where were you last night? Erik: At the office.",
                "Inspector: Where were you last night?|Erik: At the office.")]
    [InlineData("Dr. Jones: The results came back this morning. Mrs. Meier: And what do they say?",
                "Dr. Jones: The results came back this morning.|Mrs. Meier: And what do they say?")]
    [InlineData("MAN: Is anybody in there? WOMAN: It was only the wind, go to bed.",
                "MAN: Is anybody in there?|WOMAN: It was only the wind, go to bed.")]
    [InlineData("-That's not Erik's car. -Then whose is it?",
                "-That's not Erik's car.|-Then whose is it?")]
    public void BreaksBetweenTwoSpeakers(string text, string expected)
    {
        Assert.Equal(expected, Break(text));
    }

    // A dialog may leave a line over the maximum, the same with names as with dashes: the lines belong
    // to different speakers.
    [Theory]
    [InlineData("Inspector: Fine. Dr. Jones: I think we need to talk about what happened at the lab.",
                "Inspector: Fine.|Dr. Jones: I think we need to talk about what happened at the lab.")]
    [InlineData("- Fine. - I think we need to talk about what happened at the lab.",
                "- Fine.|- I think we need to talk about what happened at the lab.")]
    public void ADialogMayExceedTheMaximumAsWithDashes(string text, string expected)
    {
        Assert.Equal(expected, Break(text));
    }

    // Ordinary text breaks as before, within the maximum: a capitalised phrase and a colon after a
    // sentence, a name after narration, bracketed sound tags and names, the full-width colon, a time,
    // a colon mid-sentence, a URL and a wrapped sentence.
    [Theory]
    [InlineData("I have not seen you for a long time now, my friend. The truth is: I missed you.")]
    [InlineData("Thank you all for coming here tonight to support us. Note: the bar closes at eleven.")]
    [InlineData("Ok. Inspector: I can hear it quite clearly, the wall is thin and the door is open.")]
    [InlineData("The door opened again. Inspector: Sit down, both of you, this will take a while.")]
    [InlineData("He sat down at the kitchen table without a single word. [door slams] What was that?")]
    [InlineData("[LAUGHS] That is the funniest thing I have heard all week. [music] Turn it up.")]
    [InlineData("[Anna] I was at home all night long, I swear. [Inspector] Liar.")]
    [InlineData("Inspector： Fine. Erik： I think we need to talk about what happened here.")]
    [InlineData("The meeting is at 10:30 and the lab report arrived this morning.")]
    [InlineData("Here is what the footage shows: the car arrived at ten and left at eleven.")]
    [InlineData("Open the link http://example.com/report now. It has the lab results.")]
    [InlineData("The lab report arrived this morning, and the results matched what I expected.")]
    public void OrdinaryTextBreaksAsBeforeWithinTheMaximum(string text)
    {
        var broken = Break(text);

        Assert.Equal(BreakByLengthOnly(text), broken);
        var lines = broken.Split('|');
        Assert.Equal(2, lines.Length);
        Assert.All(lines, line => Assert.True(line.Length <= MaximumLength, $"{line.Length} characters: {line}"));
    }
}
