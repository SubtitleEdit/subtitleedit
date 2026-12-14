using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Enums;

namespace LibSETests.Core;

public class DialogTypeTest
{
    [Fact]
    public void FixSpacesDashBothLinesWithSpace1()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithSpace };
        var result = splitMerge.FixSpaces($"-How are you?{Environment.NewLine}-I'm fine.");
        Assert.Equal($"- How are you?{Environment.NewLine}- I'm fine.", result);
    }

    [Fact]
    public void FixSpacesDashBothLinesWithSpace2()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithSpace };
        var result = splitMerge.FixSpaces($"- How are you?{Environment.NewLine}- I'm fine.");
        Assert.Equal($"- How are you?{Environment.NewLine}- I'm fine.", result);
    }

    [Fact]
    public void FixSpacesDashBothLinesWithSpace3()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithSpace };
        var result = splitMerge.FixSpaces($"{{\\an8}}-How are you?{Environment.NewLine}{{\\an8}}-I'm fine.");
        Assert.Equal($"{{\\an8}}- How are you?{Environment.NewLine}{{\\an8}}- I'm fine.", result);
    }

    [Fact]
    public void FixSpacesDashBothLinesWithSpace4()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithSpace };
        var result = splitMerge.FixSpaces($"<i>-How are you?</i>{Environment.NewLine}<i>-I'm fine.</i>");
        Assert.Equal($"<i>- How are you?</i>{Environment.NewLine}<i>- I'm fine.</i>", result);
    }



    [Fact]
    public void FixSpacesDashBothLinesWithoutSpace1()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithoutSpace };
        var result = splitMerge.FixSpaces($"- How are you?{Environment.NewLine}- I'm fine.'");
        Assert.Equal($"-How are you?{Environment.NewLine}-I'm fine.'", result);
    }

    [Fact]
    public void FixSpacesDashBothLinesWithoutSpace2()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithoutSpace };
        var result = splitMerge.FixSpaces($"-How are you?{Environment.NewLine}-I'm fine.'");
        Assert.Equal($"-How are you?{Environment.NewLine}-I'm fine.'", result);
    }



    [Fact]
    public void FixSpacesDashSecondLineWithSpace1()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithSpace };
        var result = splitMerge.FixSpaces($"How are you?{Environment.NewLine}-I'm fine.'");
        Assert.Equal($"How are you?{Environment.NewLine}- I'm fine.'", result);
    }

    [Fact]
    public void FixSpacesDashSecondLineWithSpace2()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithSpace };
        var result = splitMerge.FixSpaces($"How are you?{Environment.NewLine}- I'm fine.'");
        Assert.Equal($"How are you?{Environment.NewLine}- I'm fine.'", result);
    }


    [Fact]
    public void FixSpacesDashSecondLineWithoutSpace1()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var result = splitMerge.FixSpaces($"How are you?{Environment.NewLine}- I'm fine.'");
        Assert.Equal($"How are you?{Environment.NewLine}-I'm fine.'", result);
    }

    [Fact]
    public void FixSpacesDashSecondLineWithoutSpace2()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var result = splitMerge.FixSpaces($"How are you?{Environment.NewLine}-I'm fine.'");
        Assert.Equal($"How are you?{Environment.NewLine}-I'm fine.'", result);
    }



    [Fact]
    public void FixDashesDashBothLinesWithSpace1()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithSpace };
        var result = splitMerge.FixDashes($"How are you?{Environment.NewLine}- I'm fine.");
        Assert.Equal($"- How are you?{Environment.NewLine}- I'm fine.", result);
    }


    [Fact]
    public void FixDashesDashBothLinesWithoutSpace1()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithoutSpace };
        var result = splitMerge.FixDashes($"How are you?{Environment.NewLine}-I'm fine.");
        Assert.Equal($"-How are you?{Environment.NewLine}-I'm fine.", result);
    }

    [Fact]
    public void FixDashesDashSecondLineWithSpace1()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithSpace };
        var result = splitMerge.FixDashes($"- How are you?{Environment.NewLine}- I'm fine.");
        Assert.Equal($"How are you?{Environment.NewLine}- I'm fine.", result);
    }

    [Fact]
    public void FixDashesDashSecondLineWithoutSpace1()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var result = splitMerge.FixDashes($"-How are you?{Environment.NewLine}-I'm fine.");
        Assert.Equal($"How are you?{Environment.NewLine}-I'm fine.", result);
    }



    [Fact]
    public void FixHyphensAddDash1()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithSpace };
        var result = splitMerge.FixDashes($"Hi Joe!{Environment.NewLine}- Hi Pete!");
        Assert.Equal($"- Hi Joe!{Environment.NewLine}- Hi Pete!", result);
    }

    [Fact]
    public void FixHyphensWithQuotes()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithSpace };
        var result = splitMerge.FixDashes($"\"Into The Woods.\"{Environment.NewLine}- \"Sweeney Todd.\"");
        Assert.Equal($"- \"Into The Woods.\"{Environment.NewLine}- \"Sweeney Todd.\"", result);
    }

    [Fact]
    public void FixHyphensFirstLineParentheses()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithSpace };
        var result = splitMerge.FixSpaces($"-(howling){Environment.NewLine}-I see what's on the other side.");
        Assert.Equal($"- (howling){Environment.NewLine}- I see what's on the other side.", result);
    }

    [Fact]
    public void FixHyphensThreeLinesTwoOne()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithSpace };
        var result = splitMerge.FixDashesAndSpaces($"-I'm a'{Environment.NewLine}one-in-a-generation artist.{Environment.NewLine}-Oh.");
        Assert.Equal($"- I'm a'{Environment.NewLine}one-in-a-generation artist.{Environment.NewLine}- Oh.", result);
    }

    [Fact]
    public void FixHyphensThreeLinesTwoOneNoSpace()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithoutSpace };
        var result = splitMerge.FixDashesAndSpaces($"- I'm a'{Environment.NewLine}one-in-a-generation artist.{Environment.NewLine}- Oh.");
        Assert.Equal($"-I'm a'{Environment.NewLine}one-in-a-generation artist.{Environment.NewLine}-Oh.", result);
    }

    [Fact]
    public void FixHyphensThreeLinesOneTwo()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithSpace };
        var result = splitMerge.FixDashesAndSpaces($"-What are you?{Environment.NewLine}-I'm a{Environment.NewLine}one-in-a-generation artist.");
        Assert.Equal($"- What are you?{Environment.NewLine}- I'm a{Environment.NewLine}one-in-a-generation artist.", result);
    }

    [Fact]
    public void FixHyphensThreeLinesOneTwoNoSpace()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithoutSpace };
        var result = splitMerge.FixDashesAndSpaces($"- What are you?{Environment.NewLine}- I'm a{Environment.NewLine}one-in-a-generation artist.");
        Assert.Equal($"-What are you?{Environment.NewLine}-I'm a{Environment.NewLine}one-in-a-generation artist.", result);
    }

    [Fact]
    public void FixHyphensThreeLinesOneTwoDashSecondLineWithSpace()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithSpace };
        var result = splitMerge.FixDashesAndSpaces($"-What are you?{Environment.NewLine}-I'm a{Environment.NewLine}one-in-a-generation artist.");
        Assert.Equal($"What are you?{Environment.NewLine}- I'm a{Environment.NewLine}one-in-a-generation artist.", result);
    }

    [Fact]
    public void FixHyphensTwoLinesWithSpaceMissingSecondLine()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithSpace };
        var p = new Paragraph($"- You can't talk either.{Environment.NewLine}That's what I said.", 4000, 7000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal($"- You can't talk either.{Environment.NewLine}- That's what I said.", result);
    }

    [Fact]
    public void FixHyphensTwoLinesWithSpaceMissingSecondLine3()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithSpace };
        var prev = new Paragraph($"But I really think that -", 0, 3900);
        var p = new Paragraph($"- you can't talk either.{Environment.NewLine}That's what I said.", 4000, 7000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, prev);
        Assert.Equal($"- you can't talk either.{Environment.NewLine}That's what I said.", result);
    }

    [Fact]
    public void FixDashesAndSpacesDashSecondLineWithoutSpaceNoTerminalPunctuation14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var p = new Paragraph($"- Bla, bla, bla{Environment.NewLine}- Yes, bla, bla", 0, 3000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal($"Bla, bla, bla{Environment.NewLine}-Yes, bla, bla", result);
    }

    [Fact]
    public void FixDashesAndSpacesDashSecondLineWithoutSpaceNoTerminalPunctuationString14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var result = splitMerge.FixDashesAndSpaces($"- Bla, bla, bla{Environment.NewLine}- Yes, bla, bla");
        Assert.Equal($"Bla, bla, bla{Environment.NewLine}-Yes, bla, bla", result);
    }

    [Fact]
    public void FixDashesAndSpacesDashSecondLineWithSpaceNoTerminalPunctuation14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithSpace };
        var result = splitMerge.FixDashesAndSpaces($"- Bla, bla, bla{Environment.NewLine}-Yes, bla, bla");
        Assert.Equal($"Bla, bla, bla{Environment.NewLine}- Yes, bla, bla", result);
    }

    [Fact]
    public void FixSpacesDashBothLinesWithoutSpaceNoTerminalPunctuation14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithoutSpace };
        var result = splitMerge.FixSpaces($"- Bla, bla{Environment.NewLine}- Yes, bla");
        Assert.Equal($"-Bla, bla{Environment.NewLine}-Yes, bla", result);
    }

    [Fact]
    public void FixDashesAndSpacesDashSecondLineWithoutSpaceWithQuestionMark14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var p = new Paragraph($"- Bla, bla, bla?{Environment.NewLine}- Yes, bla, bla", 0, 3000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal($"Bla, bla, bla?{Environment.NewLine}-Yes, bla, bla", result);
    }

    [Fact]
    public void FixDashesAndSpacesInterruptedContinuationUnchanged14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var p = new Paragraph($"-I was going-{Environment.NewLine}to the store", 0, 3000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal(p.Text, result);
    }

    [Fact]
    public void FixDashesAndSpacesHyphenContinuationUnchanged14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var p = new Paragraph($"-I was going-{Environment.NewLine}-to the store", 0, 3000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal(p.Text, result);
    }

    [Fact]
    public void AddSpacesDashSecondLineWithSpaceNoTerminalPunctuation14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithSpace };
        var result = splitMerge.AddSpaces($"Bla, bla, bla{Environment.NewLine}-Yes, bla, bla");
        Assert.Equal($"Bla, bla, bla{Environment.NewLine}- Yes, bla, bla", result);
    }

    [Fact]
    public void RemoveSpacesDashSecondLineWithoutSpaceNoTerminalPunctuation14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var result = splitMerge.RemoveSpaces($"Bla, bla, bla{Environment.NewLine}- Yes, bla, bla");
        Assert.Equal($"Bla, bla, bla{Environment.NewLine}-Yes, bla, bla", result);
    }

    [Fact]
    public void FixDashesAndSpacesNegativeNumbersUnchanged14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var p = new Paragraph($"-5 degrees{Environment.NewLine}-3 degrees", 0, 3000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal(p.Text, result);
    }

    [Fact]
    public void FixDashesAndSpacesSpacedNegativeNumbersUnchanged14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var p = new Paragraph($"- 5 degrees{Environment.NewLine}- 3 degrees", 0, 3000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal(p.Text, result);
    }

    [Fact]
    public void FixDashesAndSpacesNarrationSpacedNegativeNumberUnchanged14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var p = new Paragraph($"It dropped to{Environment.NewLine}- 5 degrees", 0, 3000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal(p.Text, result);
    }

    [Fact]
    public void FixSpacesAssTagsBothLinesNoTerminalPunctuation14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithoutSpace };
        var result = splitMerge.FixSpaces($"{{\\an8}}- Bla{Environment.NewLine}{{\\an8}}- Yes");
        Assert.Equal($"{{\\an8}}-Bla{Environment.NewLine}{{\\an8}}-Yes", result);
    }

    [Fact]
    public void FixDashesAndSpacesHyphenContinuationWithTrailingAssTagUnchanged14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var p = new Paragraph($"{{\\an8}}-I was going-{{\\i0}}{Environment.NewLine}-to the store", 0, 3000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal(p.Text, result);
    }

    [Fact]
    public void FixSpacesDashSecondLineWithSpaceCommaContinuationLowercaseUnchanged14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithSpace };
        var result = splitMerge.FixSpaces($"I was going,{Environment.NewLine}-to the store");
        Assert.Equal($"I was going,{Environment.NewLine}-to the store", result);
    }

    [Fact]
    public void FixSpacesDashSecondLineWithSpaceCommaContinuationUppercaseStillDialog14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithSpace };
        var result = splitMerge.FixSpaces($"I was going,{Environment.NewLine}-To the store");
        Assert.Equal($"I was going,{Environment.NewLine}- To the store", result);
    }

    // Maintainer follow-up (#14222): a dash bullet list must keep both bullets.
    // The both-dashed rule now requires a capitalized first word on line 0
    // ("- Bla, ..."), so lowercase bullet items stay untouched.
    [Fact]
    public void FixDashesAndSpacesBulletListUnchanged14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var p = new Paragraph($"- apples{Environment.NewLine}- oranges", 0, 3000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal(p.Text, result);
    }

    [Fact]
    public void FixDashesAndSpacesWaitCommaDashSecondLineWithoutSpace14222()
    {
        // Maintainer follow-up: FixDashes strips the first dash, so FixSpaces then
        // sees undashed+dashed - the comma/lowercase guard must not leave the
        // detached dash's space in place ("- what" is dialog, "-to" is not).
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var result = splitMerge.FixDashesAndSpaces($"- Wait,{Environment.NewLine}- what");
        Assert.Equal($"Wait,{Environment.NewLine}-what", result);
    }

    [Fact]
    public void FixDashesAndSpacesWaitCommaDashSecondLineWithoutSpaceParagraph14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var p = new Paragraph($"- Wait,{Environment.NewLine}- what", 0, 3000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal($"Wait,{Environment.NewLine}-what", result);
    }

    [Fact]
    public void FixSpacesWaitCommaDetachedDashDashSecondLineWithoutSpace14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var result = splitMerge.FixSpaces($"Wait,{Environment.NewLine}- what");
        Assert.Equal($"Wait,{Environment.NewLine}-what", result);
    }

    [Fact]
    public void FixDashesAndSpacesCommaContinuationAttachedLowercaseUnchanged14222()
    {
        // Genuine same-speaker continuation: undashed line 0, comma, and a
        // dash attached directly to the lowercase continuation word.
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var p = new Paragraph($"I was going,{Environment.NewLine}-to the store", 0, 3000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal(p.Text, result);
    }

    [Fact]
    public void FixSpacesAlternateDashBothLinesWithoutSpace14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashBothLinesWithoutSpace };
        var result = splitMerge.FixSpaces($"\u2010Bla{Environment.NewLine}- Yes");
        Assert.Equal($"-Bla{Environment.NewLine}-Yes", result);
    }

    [Fact]
    public void FixDashesAndSpacesAlternateDashSecondLineWithoutSpace14222()
    {
        var splitMerge = new DialogSplitMerge { DialogStyle = DialogType.DashSecondLineWithoutSpace };
        var p = new Paragraph($"\u2010Bla{Environment.NewLine}- Yes", 0, 3000);
        var result = splitMerge.FixDashesAndSpaces(p.Text, p, null);
        Assert.Equal($"Bla{Environment.NewLine}-Yes", result);
    }
}
