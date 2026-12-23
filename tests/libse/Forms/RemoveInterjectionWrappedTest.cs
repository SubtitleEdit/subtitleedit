using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms;

namespace LibSETests.Forms;

public class RemoveInterjectionWrappedTest
{
    private static RemoveTextForHI Remover(List<string> entries, bool separateLines = true, List<string>? skip = null)
    {
        var settings = new RemoveTextForHISettings(new Subtitle())
        {
            RemoveInterjections = true,
            RemoveInterjectionsOnlySeparateLine = separateLines,
            RemoveTextBeforeColon = false,
            RemoveIfAllUppercase = false,
            RemoveWhereContains = false,
        };
        var remover = new RemoveTextForHI(settings);
        remover.ReloadInterjection(entries, skip ?? []);
        return remover;
    }

    [Theory]
    [InlineData("Llaman a la\npuerta.", true)]
    [InlineData("Llaman a la\npuerta.", false)]
    [InlineData("Llaman a\nla puerta.", true)]
    [InlineData("Llaman\na la\npuerta.", false)]
    [InlineData("<i>Llaman a la</i>\n<i>puerta.</i>", true)]
    [InlineData("{\\an8}Llaman a la\npuerta.", true)]
    [InlineData("{\\i1}Llaman a la\npuerta.{\\i0}", false)]
    [InlineData("<i>Llaman a la</i>\n{\\b1}puerta.{\\b0}", true)]
    public void WrappedPhraseTakesPrecedenceOverItsLastWord(string input, bool separateLines)
    {
        var remover = Remover(["Puerta.", "Llaman a la puerta."], separateLines);
        Assert.Empty(remover.RemoveTextFromHearImpaired(input.Replace("\n", Environment.NewLine), "es"));
    }

    [Fact]
    public void WrappedPhraseDoesNotChangeHowTheNextCueIsProcessed()
    {
        var remover = Remover(["Música y bullicio.", "Puerta."]);
        Assert.Empty(remover.RemoveTextFromHearImpaired("Música y" + Environment.NewLine + "bullicio.", "es"));
        Assert.Equal("Hola.", remover.RemoveTextFromHearImpaired("Hola." + Environment.NewLine + "Puerta.", "es"));
    }

    [Theory]
    [InlineData("Llaman a la\npuerta?")]
    [InlineData("Llaman a la\npuerta")]
    [InlineData("No llaman a la\npuerta.")]
    [InlineData("- Llaman a la\n- Puerta.")]
    [InlineData("<v Ana>Llaman a la</v>\n<v.loud Luis>puerta.</v>")]
    [InlineData("Llaman a la\n<I know!> puerta.")]
    [InlineData("Llaman a la\npuerta. ¿Quién es?")]
    public void OtherTextKeepsItsLineBreaks(string input)
    {
        var text = input.Replace("\n", Environment.NewLine);
        Assert.Equal(text, Remover(["Llaman a la puerta."]).RemoveTextFromHearImpaired(text, "es"));
    }

    [Theory]
    [InlineData("Llaman a la puerta")]
    [InlineData("Puerta")]
    public void SkippedPhraseOrWordInsideItKeepsBothLines(string skip)
    {
        var text = "Llaman a la" + Environment.NewLine + "puerta.";
        var remover = Remover(["Llaman a la puerta.", "Puerta."], skip: [skip]);
        Assert.Equal(text, remover.RemoveTextFromHearImpaired(text, "es"));
    }

    [Fact]
    public void MissingOpeningPunctuationDoesNotLeaveAPartialPhrase()
    {
        var remover = Remover(["¡Llaman a la puerta!", "Puerta!"]);
        var text = "Llaman a la" + Environment.NewLine + "puerta!";
        Assert.Equal(text, remover.RemoveTextFromHearImpaired(text, "es"));
        Assert.Empty(remover.RemoveTextFromHearImpaired("¡" + text, "es"));
    }

    [Theory]
    [InlineData("puerta.</i>")]
    [InlineData("Llaman a la <i>puerta.</i>")]
    public void AStyledSkipEntryStillProtectsTheLastWord(string skip)
    {
        var text = "Llaman a la" + Environment.NewLine + "<i>puerta.</i>";
        var remover = Remover(["Puerta.", "Llaman a la puerta."], skip: [skip]);
        Assert.Equal(text, remover.RemoveTextFromHearImpaired(text, "es"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AssOverrideInSkipEntryStillProtectsThePhrase(bool removeBrackets)
    {
        var text = "Llaman a la" + Environment.NewLine + @"{\i1}puerta.{\i0}";
        var remover = Remover(["Puerta.", "Llaman a la puerta."], skip: [@"{\i1}puerta.{\i0}"]);
        remover.Settings.RemoveTextBetweenBrackets = removeBrackets;
        var expected = removeBrackets ? Utilities.RemoveSsaTags(text) : text;
        Assert.Equal(expected, remover.RemoveTextFromHearImpaired(text, "es"));
    }

    [Fact]
    public void RemovingSpeakerLabelsDoesNotCreateAnInterjection()
    {
        var remover = Remover(["Oh dear!"]);
        remover.Settings.OnlyIfInSeparateLine = false;
        remover.Settings.RemoveTextBetweenSquares = true;
        var text = "[ANA] Oh" + Environment.NewLine + "[LUIS] dear!";
        Assert.Equal("Oh" + Environment.NewLine + "dear!", remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Fact]
    public void ALeadingDialogueDashIsNotPartOfAWrappedPhrase()
    {
        var text = "Toc" + Environment.NewLine + "- toc.";
        Assert.Equal(text, Remover(["Toc - toc."]).RemoveTextFromHearImpaired(text, "es"));
    }
}
