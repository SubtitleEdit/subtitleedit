using Nikse.SubtitleEdit.Core.Common;

namespace LibSETests.Common;

/// <summary>
/// Translation models often hand a two-speaker cue back on one line with both speaker names kept,
/// and the break by length then put the second name mid-line. When both lines of a break start with
/// a speaker name, the break now counts as a dialog break, like one before a dash: it wins over the
/// balanced break and may leave a line over the maximum. A name on the second line alone does not
/// count, so ordinary text breaks as before.
/// </summary>
// Reads but never changes the global auto-break settings: tests in other classes run in parallel
// and would see a changed value. AutoBreakDashEarly is on by default, and the dialog break needs it.
public class AutoBreakSpeakerTagTest
{
    private const int MaximumLength = 43;

    private static string Break(string text)
    {
        return Utilities.AutoBreakLine(text, MaximumLength, 33, "en").Replace(Environment.NewLine, "|");
    }

    /// <summary>
    /// The split with and without the dialog preference, other preferences fixed, so the result does
    /// not depend on global settings another test may be changing.
    /// </summary>
    private static string Split(string text, bool breakEarlyDialog)
    {
        return new TextSplit(text, MaximumLength, "en")
            .AutoBreak(breakEarlyDialog, breakEarlyLineEnding: true, breakEarlyComma: false, usePixelWidth: false)
            .Replace(Environment.NewLine, "|");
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
    // a colon mid-sentence, a URL and a wrapped sentence. "Ok." is a sentence, not the first word of a
    // name, so a line starting "Ok. Inspector:" does not start with a speaker name.
    [Theory]
    [InlineData("I have not seen you for a long time now, my friend. The truth is: I missed you.")]
    [InlineData("Thank you all for coming here tonight to support us. Note: the bar closes at eleven.")]
    [InlineData("Ok. Inspector: I can hear it quite clearly, the wall is thin and the door is open.")]
    [InlineData("Ok. Inspector: I can hear it quite clearly now. Erik: Don't.")]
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
        Assert.Equal(Split(text, breakEarlyDialog: false), Split(text, breakEarlyDialog: true));

        var lines = Break(text).Split('|');
        Assert.Equal(2, lines.Length);
        Assert.All(lines, line => Assert.True(line.Length <= MaximumLength, $"{line.Length} characters: {line}"));
    }
}
