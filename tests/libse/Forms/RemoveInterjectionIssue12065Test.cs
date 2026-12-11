using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms;

namespace LibSETests.Forms;

/// <summary>
/// Issue #12065: interjection entries written with their punctuation ("Hein ?", "¡Ay!",
/// "Ben...") never matched, and the single-character ellipsis "…" was left behind or
/// made the next word uppercase where "..." was handled.
/// </summary>
public class RemoveInterjectionIssue12065Test
{
    private static readonly List<string> Interjections =
    [
        "Ah", "Euh", "Eh", "Oh", "Ouf", "Hé",
        "Hein ?", "Bah !", "Ben...", "Pff…", "¡Ay!", "¿Qué?",
    ];

    private static string Run(string text, bool onlySeparateLine = false, List<string>? skipList = null)
    {
        text = text.Replace("\n", Environment.NewLine);
        var settings = new RemoveTextForHISettings(new Subtitle())
        {
            OnlyIfInSeparateLine = false,
            RemoveTextBetweenSquares = false,
            RemoveTextBetweenBrackets = false,
            RemoveTextBetweenParentheses = false,
            RemoveTextBetweenQuestionMarks = false,
            RemoveTextBetweenCustomTags = false,
            RemoveInterjections = true,
            RemoveInterjectionsOnlySeparateLine = onlySeparateLine,
            RemoveIfAllUppercase = false,
            RemoveTextBeforeColon = false,
            RemoveWhereContains = false,
            RemoveIfOnlyMusicSymbols = false,
        };
        var remover = new RemoveTextForHI(settings);
        remover.ReloadInterjection(Interjections, skipList ?? []);
        return remover.RemoveTextFromHearImpaired(text, "fr").Replace(Environment.NewLine, "\n");
    }

    [Theory]
    [InlineData("Hein ?", "")]
    [InlineData("Hein", "")]
    [InlineData("Hein ? Tu as dit quoi ?", "Tu as dit quoi ?")]
    [InlineData("Bah !", "")]
    [InlineData("Ben...", "")]
    [InlineData("Ben… oui.", "Oui.")]
    [InlineData("Pff…", "")]
    [InlineData("¡Ay!", "")]
    [InlineData("¡Ay! Me duele.", "Me duele.")]
    [InlineData("¿Qué?", "")]
    public void EntryWithPunctuation_Matches(string input, string expected)
    {
        Assert.Equal(expected, Run(input));
    }

    [Theory]
    [InlineData("Hein ?")]
    [InlineData("¡Ay!")]
    [InlineData("-Ben...\n-Quoi ?")]
    public void EntryWithPunctuation_SeparateLine_Matches(string input)
    {
        Assert.NotEqual(input, Run(input, onlySeparateLine: true));
    }

    [Fact]
    public void SkipEntryWithPunctuation_StillSkips()
    {
        Assert.Equal("Ah bon ? D'accord.", Run("Ah bon ? D'accord.", skipList: ["Ah bon ?"]));
    }

    [Theory]
    [InlineData("Euh… je sais pas.", "Je sais pas.")]
    [InlineData("Oh… mon Dieu.", "Mon Dieu.")]
    [InlineData("<i>Euh… je sais pas.</i>", "<i>Je sais pas.</i>")]
    [InlineData("Je sais… euh… pas.", "Je sais… pas.")]
    [InlineData("Je… euh… je sais pas.", "Je… je sais pas.")]
    [InlineData("Il est, euh… parti.", "Il est… parti.")]
    [InlineData("Il est… euh, parti.", "Il est… parti.")]
    [InlineData("Je sais pas, euh…", "Je sais pas…")]
    public void SingleCharEllipsis_CleanedUp(string input, string expected)
    {
        Assert.Equal(expected, Run(input));
    }

    [Theory]
    [InlineData("Euh... je sais pas.", "Je sais pas.")]
    [InlineData("Je sais... euh... pas.", "Je sais... pas.")]
    [InlineData("... euh, je sais pas.", "... je sais pas.")]
    [InlineData("Il est, euh... parti.", "Il est... parti.")]
    [InlineData("Je sais pas, euh...", "Je sais pas...")]
    public void ThreeDotEllipsis_KeepsCase(string input, string expected)
    {
        Assert.Equal(expected, Run(input));
    }

    [Theory]
    [InlineData("Oh, mon Dieu !", "Mon Dieu !")]
    [InlineData("Ah ! Tu es là.", "Tu es là.")]
    [InlineData("Je suis là. Euh, tu viens ?", "Je suis là. Tu viens ?")]
    public void SentenceStart_StillCapitalized(string input, string expected)
    {
        Assert.Equal(expected, Run(input));
    }
}
