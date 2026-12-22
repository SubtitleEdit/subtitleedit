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

    private static RemoveTextForHISettings NewSettings(bool onlySeparateLine = false)
    {
        return new RemoveTextForHISettings(new Subtitle())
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
    }

    private static string Run(string text, bool onlySeparateLine = false, List<string>? skipList = null)
    {
        text = text.Replace("\n", Environment.NewLine);
        var settings = NewSettings(onlySeparateLine);
        var remover = new RemoveTextForHI(settings);
        remover.ReloadInterjection(Interjections, skipList ?? []);
        return remover.RemoveTextFromHearImpaired(text, "fr").Replace(Environment.NewLine, "\n");
    }

    [Theory]
    [InlineData("Hein ?", "")]
    [InlineData("Hein?", "")]
    [InlineData("Hein ?!", "")]
    [InlineData("<i>Hein</i> ?", "")]
    [InlineData("Hein ? Tu as dit quoi ?", "Tu as dit quoi ?")]
    [InlineData("Bah !", "")]
    [InlineData("Ben...", "")]
    [InlineData("Ben… oui.", "Oui.")]
    [InlineData("Pff…", "")]
    [InlineData("¡Ay!", "")]
    [InlineData("¡Ay! Me duele.", "Me duele.")]
    [InlineData("Ben…", "")]
    [InlineData("Pff...", "")]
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
    [InlineData("Ah bon ? Ah, oui.", "Ah bon ?", "Ah bon ? Oui.")]
    [InlineData("Ah bon ? Ah bon ? D'accord.", "Ah bon ?", "Ah bon ? Ah bon ? D'accord.")]
    [InlineData("Ah Ah ! Ah, oui.", "Ah Ah", "Ah Ah ! Oui.")]
    [InlineData("Ahem Ah, oui.", "Ahem Ah", "Ahem oui.")]
    [InlineData("Hein, Hein ? Quoi ?", "Hein, Hein", "Hein, Quoi ?")]
    [InlineData("Hein ? Non. Hein, tu viens. Hein ? Quoi ?", "Hein ? Non", "Hein ? Non. Hein, tu viens. Quoi ?")]
    [InlineData("Hein ? Non. Hein, tu viens.", "Hein ? Non", "Hein ? Non. Hein, tu viens.")]
    public void SkipEntry_StillChecksLaterOccurrences(string input, string skip, string expected)
    {
        Assert.Equal(expected, Run(input, skipList: [skip]));
    }

    [Theory]
    [InlineData("Ah Ah bon Ah ! Ah, oui.", "Ah Ah bon Ah ! Oui.")]
    [InlineData("Ah bon ? ah Ah ! Ah, oui.", "Ah bon ? ah Ah ! Oui.")]
    [InlineData("Ah bon ? ah Ah !", "Ah bon ? ah Ah !")]
    public void SkipEntries_ProtectRepeatedWordsInsidePhrases(string input, string expected)
    {
        Assert.Equal(expected, Run(input, skipList: ["Ah bon", "Ah Ah", "Ah bon Ah"]));
    }

    [Theory]
    [InlineData("Ah bon ? Oh Ah !", "Ah bon ? Oh Ah !")]
    [InlineData("Ah bon ? Oh Ah ! Ah, oui.", "Ah bon ? Oh Ah ! Oui.")]
    [InlineData("Ah, oui. Oh Ah ! Ah bon ?", "Oui. Oh Ah ! Ah bon ?")]
    [InlineData("Oh Ah ! Oh, oui.", "Oh Ah ! Oui.")]
    public void SkipEntries_ProtectWordsInsideOtherSkipPhrases(string input, string expected)
    {
        Assert.Equal(expected, Run(input, skipList: ["Ah bon", "Oh Ah"]));
    }

    [Fact]
    public void SkipEntry_UsesTheSameCaseComparisonForTheWholePhrase()
    {
        var remover = new RemoveTextForHI(NewSettings());
        remover.ReloadInterjection(["ΩΣ", "Αχ"], ["ΩΣ Αχ"]);
        Assert.Equal("Ως Αχ ! Ναι.", remover.RemoveTextFromHearImpaired("Ως Αχ ! Αχ, ναι.", "el"));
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

    // The entry's punctuation is a condition: "Hein ?" is an interjection, "Hein" or "Hein !"
    // is not, and "¡Ay!" needs both marks.
    [Theory]
    [InlineData("Hein")]
    [InlineData("Hein !")]
    [InlineData("Hein, tu viens.")]
    [InlineData("Bah ?")]
    [InlineData("Bah")]
    [InlineData("Ben.")]
    [InlineData("Pff")]
    [InlineData("Ay!")]
    [InlineData("¡Ay")]
    public void EntryWithPunctuation_OtherPunctuation_NotMatched(string input)
    {
        Assert.Equal(input, Run(input));
    }

    [Fact]
    public void EntryWithPunctuation_LaterOccurrenceMatches()
    {
        Assert.Equal("Hein, tu viens. Quoi ?", Run("Hein, tu viens. Hein ? Quoi ?"));
    }

    [Fact]
    public void SameWordWithAndWithoutPunctuation_BareEntryWins()
    {
        var settings = NewSettings();
        var remover = new RemoveTextForHI(settings);
        remover.ReloadInterjection(["hein ?", "hein"], []);
        Assert.Equal("", remover.RemoveTextFromHearImpaired("Hein !", "fr"));
    }

    [Fact]
    public void SameWordWithTwoPunctuations_EitherMatches()
    {
        var remover = new RemoveTextForHI(NewSettings());
        remover.ReloadInterjection(["tiens !", "tiens ?"], []);
        Assert.Equal("", remover.RemoveTextFromHearImpaired("Tiens !", "fr"));
        Assert.Equal("", remover.RemoveTextFromHearImpaired("Tiens ?", "fr"));
        Assert.Equal("Tiens.", remover.RemoveTextFromHearImpaired("Tiens.", "fr"));
    }

    // From the reporter's French dictionary and test file on #12065.
    private static readonly List<string> ReporterFrench =
    [
        "oh là là", "ah bon ?", "tiens !", "dis donc !", "ouah !", "sérieux ?", "d’accord !", "allez !",
        "bien sûr !", "Évidemment", "mais oui !", "exactement !", "voilà !", "parfait !", "euh", "ben",
        "voyons", "alors", "hmm", "zut !", "mince !", "flûte !", "pff…", "tant pis", "dommage !",
        "Espèce de", "ça y est !", "chouette !", "tant mieux !", "super !", "génial !", "bof",
        "mais non !", "bah", "hein ?", "hé !",
    ];

    [Theory]
    [InlineData("ah bon ?")]
    [InlineData("tiens !")]
    [InlineData("sérieux ?")]
    [InlineData("d’accord !")]
    [InlineData("pff…")]
    [InlineData("hé !")]
    [InlineData("WordBefore génial !")]
    [InlineData("WordBefore hein ?")]
    [InlineData("WordBefore bof")]
    public void ReporterFrench_WithPunctuation_Found(string input)
    {
        var remover = new RemoveTextForHI(NewSettings());
        remover.ReloadInterjection(ReporterFrench, []);
        Assert.NotEqual(input, remover.RemoveTextFromHearImpaired(input, "fr"));
    }

    [Theory]
    [InlineData("ah bon")]
    [InlineData("dis donc")]
    [InlineData("ouah")]
    [InlineData("sérieux")]
    [InlineData("d’accord")]
    [InlineData("allez")]
    [InlineData("bien sûr")]
    [InlineData("mais oui")]
    [InlineData("exactement")]
    [InlineData("voilà")]
    [InlineData("parfait")]
    [InlineData("zut")]
    [InlineData("mince")]
    [InlineData("flûte")]
    [InlineData("dommage")]
    [InlineData("ça y est")]
    [InlineData("chouette")]
    [InlineData("tant mieux")]
    [InlineData("super")]
    [InlineData("génial")]
    [InlineData("mais non")]
    [InlineData("hein")]
    public void ReporterFrench_WithoutRequiredPunctuation_NotFound(string input)
    {
        var remover = new RemoveTextForHI(NewSettings());
        remover.ReloadInterjection(ReporterFrench, []);
        Assert.Equal(input, remover.RemoveTextFromHearImpaired(input, "fr"));
    }
}
