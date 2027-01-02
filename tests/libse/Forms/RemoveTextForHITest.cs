using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms;

namespace LibSETests.Forms;

public class RemoveTextForHITest
{
    [Theory]
    [InlineData("（足音）", "")]
    [InlineData("（太郎）行こう", "行こう")]
    [InlineData("（足音）|（太郎）行こう", "行こう")]
    [InlineData("（太郎(たろう)）行こう（拍手）", "行こう")]
    [InlineData("（太郎）: 行こう", "行こう")]
    [InlineData("（足音)行こう", "（足音)行こう")]
    [InlineData("(足音）行こう", "(足音）行こう")]
    public void Parentheses_RecognizesMatchingFullwidthPairs(string input, string expected)
    {
        var remover = MakeRemover();
        remover.Settings.RemoveTextBetweenParentheses = true;

        Assert.Equal(expected, remover.RemoveTextFromHearImpaired(input.Replace("|", Environment.NewLine), "ja"));
    }

    [Theory]
    [InlineData("（太郎）：行こう", "行こう")]
    [InlineData("（太郎: 大声）行こう", "行こう")]
    [InlineData("行こう（次郎（小声））: おい", "行こう おい")]
    [InlineData("行こう（次郎）:", "行こう")]
    [InlineData("行こう（次郎）: おい", "行こう おい")]
    public void FullwidthParentheses_PreservesDialogueWithColonRemoval(string input, string expected)
    {
        var remover = MakeRemover();
        remover.Settings.RemoveTextBetweenParentheses = true;
        remover.Settings.RemoveTextBeforeColon = true;
        remover.Settings.RemoveTextBeforeColonOnlyUppercase = false;

        Assert.Equal(expected, remover.RemoveTextFromHearImpaired(input, "ja"));
    }

    [Fact]
    public void FullwidthParentheses_RespectsRemovalOptions()
    {
        var remover = MakeRemover();
        var input = "（足音）" + Environment.NewLine + "（太郎）行こう";
        Assert.Equal(input, remover.RemoveTextFromHearImpaired(input, "ja"));

        remover.Settings.RemoveTextBetweenParentheses = true;
        remover.Settings.OnlyIfInSeparateLine = true;
        Assert.Equal("（太郎）行こう", remover.RemoveTextFromHearImpaired(input, "ja"));
    }

    [Theory]
    [InlineData("?:")]
    [InlineData("<i>?:</i>")]
    [InlineData("Who?:")]
    public void QuestionMarkBeforeColon_RequiresAPair(string input)
    {
        var remover = MakeRemover();
        var ordinaryCleanup = remover.RemoveTextFromHearImpaired(input, "en");
        remover.Settings.RemoveTextBetweenQuestionMarks = true;

        Assert.Equal(ordinaryCleanup, remover.RemoveTextFromHearImpaired(input, "en"));
        Assert.Equal(string.Empty, remover.RemoveTextFromHearImpaired("?music?:", "en"));
    }

    private static RemoveTextForHI MakeRemover(string customStart = "", string customEnd = "")
    {
        var settings = new RemoveTextForHISettings(new Subtitle())
        {
            OnlyIfInSeparateLine = false,
            RemoveTextBetweenSquares = false,
            RemoveTextBetweenBrackets = false,
            RemoveTextBetweenParentheses = false,
            RemoveTextBetweenQuestionMarks = false,
            RemoveTextBetweenCustomTags = false,
            RemoveInterjections = false,
            RemoveIfAllUppercase = false,
            RemoveTextBeforeColon = false,
            RemoveWhereContains = false,
            RemoveIfOnlyMusicSymbols = false,
            CustomStart = customStart,
            CustomEnd = customEnd,
        };

        return new RemoveTextForHI(settings);
    }

    [Theory]
    [InlineData("<font color=\"red\">* bell *</font>|<font color=\"blue\">Hello!</font>", "<font color=\"blue\">Hello!</font>")]
    [InlineData("<font color=\"blue\">Hello!</font>|<font color=\"red\">* bell *</font>", "<font color=\"blue\">Hello!</font>")]
    [InlineData("<font color=\"blue\">* bell *|Hello!</font>", "<font color=\"blue\">Hello!</font>")]
    [InlineData("<font color=\"blue\">Hello!|* bell *</font>", "<font color=\"blue\">Hello!</font>")]
    [InlineData("<font color=\"blue\">Hello!|<font color=\"red\">* bell *</font>|Listen.</font>", "<font color=\"blue\">Hello!|Listen.</font>")]
    [InlineData("<font color=\"blue\">* bell * <font color=\"red\">* chime *</font>|Hello!</font>", "<font color=\"blue\">Hello!</font>")]
    [InlineData("<font color=\"blue\">Hello!|<font color=\"red\">* bell *</font> * chime *</font>", "<font color=\"blue\">Hello!</font>")]
    [InlineData("<font color=\"blue\">\t<font color=\"red\">* bell *</font>|Hello!</font>", "<font color=\"blue\">Hello!</font>")]
    [InlineData("<font color=\"blue\">Hello!|<font color=\"red\">* bell *</font>\t</font>", "<font color=\"blue\">Hello!</font>")]
    [InlineData("<FONT color=\"red\">* bell *</FONT>|<font color=\"blue\">Hello!</font>", "<font color=\"blue\">Hello!</font>")]
    [InlineData("<font color=\"blue\"><font color=\"red\">* bell *</font>|Hello!</font>", "<font color=\"blue\">Hello!</font>")]
    [InlineData("<font color=\"red\">* bell *</font>|Hello!|<font color=\"blue\">* wind *</font>", "Hello!")]
    [InlineData("<font color=\"blue\">Hello!|<font color=\"red\">* bell *</font></font>", "<font color=\"blue\">Hello!</font>")]
    [InlineData("<font color=\"red\">* wind|blowing *</font>", "")]
    [InlineData("<font color='red'><b>*bell*</b></font>|Hello!", "Hello!")]
    [InlineData("Hello!|<u><font color='red'>*bell*</font></u>", "Hello!")]
    [InlineData("<b><font color='red'>*bell*</font>|Hello!</b>", "<b>Hello!</b>")]
    [InlineData("<i>Hello!|<font color='red'>*bell*</font></i>|Listen.", "<i>Hello!</i>|Listen.")]
    [InlineData("Hello!|<u><font color='red'>*bell*</font>|Listen.</u>", "Hello!|<u>Listen.</u>")]
    [InlineData("<font color='red'>*bell*|*wind*</font>|Hello!", "Hello!")]
    [InlineData("*wind|blowing*|Hello!|*bell*", "Hello!")]
    public void RemoveSoundLine_PreservesDialogueFont(string input, string expected)
    {
        var remover = MakeRemover("*", "*");
        remover.Settings.RemoveTextBetweenCustomTags = true;

        var text = input.Replace("|", Environment.NewLine);
        Assert.Equal(expected.Replace("|", Environment.NewLine), remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("<font color=\"red\">Hello!|[bell]</font>|<font color=\"red\">[wind]</font>", "<font color=\"red\">Hello!</font>")]
    [InlineData("<font color=\"red\">[wind]</font>|<font color=\"blue\">[bell]|Hello!</font>", "<font color=\"blue\">Hello!</font>")]
    [InlineData("<font color=\"red\">Hello!|[bell]</font>|Listen.", "<font color=\"red\">Hello!</font>|Listen.")]
    [InlineData("Hello!|<font color=\"blue\">[bell]|Listen.</font>", "Hello!|<font color=\"blue\">Listen.</font>")]
    public void RemoveMiddleSoundLine_PreservesFontBoundaries(string input, string expected)
    {
        var remover = MakeRemover();
        remover.Settings.RemoveTextBetweenSquares = true;

        var text = input.Replace("|", Environment.NewLine);
        Assert.Equal(expected.Replace("|", Environment.NewLine), remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("[[sound [[echo]]|continues]]", "")]
    [InlineData("[[sound [[echo]]]]|Hello!|[[wind]]", "Hello!")]
    [InlineData("[[sound|continues]]|Hello!|[[wind]]", "Hello!")]
    public void Custom_MultilineCue_RespectsNestedMarkers(string input, string expected)
    {
        var remover = MakeRemover("[[", "]]");
        remover.Settings.RemoveTextBetweenCustomTags = true;

        var text = input.Replace("|", Environment.NewLine);
        Assert.Equal(expected, remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("*", "*", "Wait here. *music|playing* Hello. *door|shuts*", "Wait here. Hello.")]
    [InlineData("♪", "♪", "♪music|playing♪ Hello.|♪door|shuts♪ Bye.", "Hello.|Bye.")]
    [InlineData("¶", "¶", "¶music¶ Hello. ¶door¶", "Hello.")]
    [InlineData("*", "*", "Wait here. *music|playing* Hello. *door|shuts*|*unfinished", "Wait here. Hello.|*unfinished")]
    [InlineData("<<", ">>", "Wait here! <<music|playing>> Are you okay? <<door|shuts>>", "Wait here! Are you okay?")]
    [InlineData("[[", "]]", "Wait here. [[music [[soft]]|playing]] Hello. [[door|shuts]]", "Wait here. Hello.")]
    [InlineData("♪", "♪", "♪ We should go|♪door♪ Come on.", "♪ We should go|Come on.")]
    [InlineData("*", "*", "I said *wait.|*door opens* Come on.", "I said *wait.|Come on.")]
    [InlineData("*", "*", "I said *wait.|*door opens* Come on.|*phone* Answer it.", "I said *wait.|Come on.|Answer it.")]
    [InlineData("*", "*", "Hello.|*wind* - *rain*", "Hello.")]
    [InlineData("*", "*", "*wind*, *rain*|Hello.", "Hello.")]
    [InlineData("*", "*", "*wind* / *rain*|Hello.", "Hello.")]
    [InlineData("*", "*", "*wind*. *rain*|Hello.", "Hello.")]
    [InlineData("*", "*", "*music|playing* <i>Hello. *door</i>|shuts* Bye.", "<i>Hello.</i> Bye.")]
    [InlineData("*", "*", "*music|playing*, *door*", "")]
    [InlineData("*", "*", "Hello.|*music|playing* / *door|shuts*|Goodbye.", "Hello.|Goodbye.")]
    [InlineData("♪", "♪", "♪ We should go|♪door♪ Come on. ♪phone|rings♪", "♪ We should go|Come on.")]
    [InlineData("♪", "♪", "- ♪ We should go|- ♪door♪ Come on. ♪phone|rings♪", "- ♪ We should go|- Come on.")]
    [InlineData("♪", "♪", "♪ We should go|<i>♪door♪ Come on. ♪phone|rings♪</i>", "♪ We should go|<i>Come on.</i>")]
    [InlineData("*", "*", "*music|playing*, *door* Stay.", "Stay.")]
    [InlineData("*", "*", "Wait. *music|playing* / *door|shuts*", "Wait.")]
    [InlineData("*", "*", "* We should go|Well, *door* Come on. *phone|rings*", "* We should go|Well, Come on.")]
    [InlineData("*", "*", "* We should go|Well, * door * Come on. * phone|rings *", "* We should go|Well, Come on.")]
    [InlineData("*", "*", "*wind* + *rain*|Hello.", "Hello.")]
    [InlineData("*", "*", "*wind* ♪ *rain*|Hello.", "Hello.")]
    [InlineData("#", "#", "Hi. <font color=\"#ff0000\">Bravo.</font>|<font color=\"#ff0000\">#rain#</font> Charlie.", "Hi. <font color=\"#ff0000\">Bravo.</font>|Charlie.")]
    [InlineData("#", "#", "#wind# <font color=\"#ff0000\">Hello.</font> #rain#", "<font color=\"#ff0000\">Hello.</font>")]
    [InlineData("#", "#", "Wait. #music|playing# Hello. #door|shuts#|<font color=\"#ff0000\">Bye.</font>", "Wait. Hello.|<font color=\"#ff0000\">Bye.</font>")]
    [InlineData("*", "*", "*wind* ♬ *rain*|Hello.", "Hello.")]
    [InlineData("*", "*", "*wind* ♩ *rain*|Hello.", "Hello.")]
    [InlineData("*", "*", "*music|playing* Hello. *door|shuts*|<i>*unfinished</i>", "Hello.|<i>*unfinished</i>")]
    [InlineData("*", "*", "*music|playing *<i>Hello.</i> *door|shuts*", "<i>Hello.</i>")]
    [InlineData("♪♫", "♪♫", "♪♫music|playing♪♫ Hello. ♪♫door|shuts♪♫", "Hello.")]
    [InlineData("♪♪", "♪♪", "♪♪music|playing♪♪ Hello. ♪♪door|shuts♪♪", "Hello.")]
    [InlineData("*", "*", "*music|playing *Hello. *door|shuts*", "Hello.")]
    [InlineData("#", "#", "#wind <font color=\"#123456\">softly</font># Hello. #rain#", "Hello.")]
    [InlineData("#", "#", "Wait. #music|playing# <font color=\"#ff0000\">Hello.</font> #door|shuts#", "Wait. <font color=\"#ff0000\">Hello.</font>")]
    [InlineData("#", "#", "<font face=\"A>B\" color=\"#ff0000\">#wind# Hello.</font>", "<font face=\"A>B\" color=\"#ff0000\">Hello.</font>")]
    [InlineData("*", "*", "♩", "♩")]
    [InlineData("*", "*", "<i>*music|playing *</i> Hello. <i>*door|shuts*</i>", "Hello.")]
    [InlineData("♪", "♪", "♪|Well, ♪<i>door</i>♪ Come on.|♪", "Well, Come on.")]
    [InlineData("*", "*", "*|Well, *door * Come on.|*", "Well, Come on.")]
    [InlineData("*", "*", "*|Well, *door *Come on.|*", "Well, Come on.")]
    [InlineData("♪♫", "♪♫", "♪♫ Listen.|Well, ♪♫door♪♫ Come on.|♪♫ Bye.", "♪♫ Listen.|Well, Come on.|♪♫ Bye.")]
    [InlineData("♪", "♪", "♪|Well, ♪ door ♪ Come on.|♪", "Well, Come on.")]
    [InlineData("*", "*", "*music|playing *<i>“Hello.”</i> *door|shuts*", "<i>“Hello.”</i>")]
    [InlineData("*", "*", "*music|playing *<i>Hello.</i> * door|shuts*", "<i>Hello.</i>")]
    [InlineData("*", "*", "*|wind* Hello. *rain|*", "Hello.")]
    [InlineData("*", "*", "* Listen.|Well, *door* Come on.|* Bye.|Wait. *rain|ends*", "* Listen.|Well, Come on.|* Bye.|Wait.")]
    [InlineData("*", "*", "*|wind* Hello. * rain|*", "Hello.")]
    [InlineData("*", "*", "*|wind * Hello. * rain|*", "Hello.")]
    [InlineData("*", "*", "<i>*|wind*</i> Hello. <i>* rain|falls*</i>", "Hello.")]
    [InlineData("♪", "♪", "♪|Well, <i>♪door♪</i> Come on.|♪", "Well, Come on.")]
    [InlineData("#", "#", "#|<font color=\"#ff0000\">Well,</font> <i>#door#</i> Come on.|#", "<font color=\"#ff0000\">Well,</font> Come on.")]
    [InlineData("#", "#", "#|Well, <font color=\"#ff0000\">#door#</font> Come on.|#", "Well, Come on.")]
    [InlineData("♪", "♪", "♪|Well,<i>♪door♪</i> Come on.|♪", "Well, Come on.")]
    [InlineData("♪", "♪", "♪|Well, ♪ door ♪, come on|♪", "Well, come on")]
    [InlineData("*", "*", "<i>*|wind!*</i> Hello. <i>* rain|falls*</i>", "Hello.")]
    [InlineData("*", "*", "*|wind!* Hello. * rain|*", "Hello.")]
    [InlineData("#", "#", "# Listen.|Well, <font color=\"#ff0000\"># door #</font> come on.|# Bye.", "# Listen.|Well, come on.|# Bye.")]
    [InlineData("♪", "♪", "♪ Listen.|Well, ♪ door ♪ come on|♪ Bye.", "♪ Listen.|Well, come on|♪ Bye.")]
    [InlineData("♪", "♪", "♪|Well, ♪ door! ♪ come on|♪", "Well, come on")]
    [InlineData("♪", "♪", "♪|Hello ♪ door! ♪ come on.|♪", "Hello come on.")]
    [InlineData("*", "*", "*|wind * Hello！ * rain|*", "Hello！")]
    [InlineData("*", "*", "Wait. *music|playing,* Hello *door|shuts*", "Wait. Hello")]
    [InlineData("*", "*", "Wait. *music|playing *Hello*door|shuts*", "Wait. Hello")]
    [InlineData("&", "&", @"&wind& {\1c&HFF0000&}Hello.{\r} &rain&", @"{\1c&HFF0000&}Hello.{\r}")]
    [InlineData("&", "&", @"Wait. &music|playing& {\1c&HFF0000&}Hello.{\r} &door|shuts&", @"Wait. {\1c&HFF0000&}Hello.{\r}")]
    [InlineData("♪", "♪", "♪music|playing ♪ Hello. ♪ door|♪", "Hello.")]
    [InlineData("*", "*", "Wait. *music|playing, * Hello. * door|shuts*", "Wait. Hello.")]
    public void Custom_SeparateCues_KeepDialogueBetweenThem(string start, string end, string input, string expected)
    {
        var remover = MakeRemover(start, end);
        remover.Settings.RemoveTextBetweenCustomTags = true;

        var text = input.Replace("|", Environment.NewLine);
        Assert.Equal(expected.Replace("|", Environment.NewLine), remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(",")]
    [InlineData("！")]
    [InlineData("？")]
    [InlineData(".")]
    [InlineData("…")]
    [InlineData("。")]
    [InlineData("؟")]
    [InlineData("!”")]
    public void Custom_InlineCueBetweenLoneNotes_PreservesDialogue(string ending)
    {
        var remover = MakeRemover("♪", "♪");
        remover.Settings.RemoveTextBetweenCustomTags = true;
        var input = string.Join(Environment.NewLine, "♪", $"Well, ♪ door ♪ come on{ending}", "♪");

        Assert.Equal($"Well, come on{ending}", remover.RemoveTextFromHearImpaired(input, "en"));
    }

    [Theory]
    [InlineData(@"{\i1}♪ door ♪{\i0}", @"{\i1}{\i0} ")]
    [InlineData(@"{\an8}♪ door ♪", @"{\an8} ")]
    [InlineData(@"{\1c&HFF0000&}♪ door ♪{\r}", @"{\1c&HFF0000&}{\r} ")]
    [InlineData(@"{\pos(123,456)\b1}♪ door ♪{\b0}", @"{\pos(123,456)\b1}{\b0} ")]
    [InlineData("<b><u>♪ door ♪</u></b>", "")]
    [InlineData("<font color=\"#ff0000\"><i>♪ door ♪</i></font>", "")]
    public void Custom_InlineCueBetweenLoneNotes_PreservesOverrides(string cue, string remaining)
    {
        var remover = MakeRemover("♪", "♪");
        remover.Settings.RemoveTextBetweenCustomTags = true;
        var input = string.Join(Environment.NewLine, "♪", $"Well, {cue} come on", "♪");

        Assert.Equal($"Well, {remaining}come on", remover.RemoveTextFromHearImpaired(input, "en"));
    }

    [Theory]
    [InlineData("Hello.", "...")]
    [InlineData("<i>Hello.</i>", "...")]
    [InlineData("<b><u>Hello!</u></b>", "…")]
    [InlineData("<font color=\"#ff0000\">Hello?</font>", "!")]
    [InlineData(@"{\i1}Hello.{\i0}", "?")]
    [InlineData(@"{\an8}Hello{\r}", "。")]
    [InlineData(@"{\1c&HFF0000&}Hello{\r}", ".")]
    public void Custom_PunctuationInsideNextWrappedCue_DoesNotRemoveDialogue(string dialogue, string ending)
    {
        var remover = MakeRemover("*", "*");
        remover.Settings.RemoveTextBetweenCustomTags = true;
        var input = string.Join(Environment.NewLine, "Wait. *music", $"playing *{dialogue} *knock{ending}", "knock*");

        Assert.Equal($"Wait. {dialogue}", remover.RemoveTextFromHearImpaired(input, "en"));
    }

    [Theory]
    [InlineData("*wind* ♪♫♬ *rain*")]
    [InlineData("♪♫♬♩")]
    public void Custom_RemoveIfOnlyMusicSymbols_RecognizesAllNotes(string text)
    {
        var remover = MakeRemover("*", "*");
        remover.Settings.RemoveTextBetweenCustomTags = true;
        remover.Settings.RemoveIfOnlyMusicSymbols = true;

        Assert.Equal(string.Empty, remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("\n", "\n")]
    [InlineData("\r\n", "\r\n")]
    [InlineData("\r", "\r")]
    [InlineData("\r\n", "\n")]
    [InlineData("\u2028", "\u2028")]
    public void Custom_WrappedCues_RespectInputLineBreaks(string first, string second)
    {
        var remover = MakeRemover("*", "*");
        remover.Settings.RemoveTextBetweenCustomTags = true;

        remover.Settings.RemoveTextBetweenSquares = true;
        var text = $"Wait here. [* wind{first}blows] *music{second}playing* Hello. *door{first}shuts*{second}Bye.";
        Assert.Equal("Wait here. Hello." + Environment.NewLine + "Bye.", remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("Hello. [♪ singing]|Goodbye. ♪ thunder ♪ [♪ singing]", "Hello.|Goodbye.")]
    [InlineData("- Hello. [♪ singing]|- Goodbye. ♪ thunder ♪ [♪ singing]", "- Hello.|- Goodbye.")]
    [InlineData("Hello. (♪ singing)|Goodbye. ♪ thunder ♪ {♪ singing}", "Hello.|Goodbye.")]
    [InlineData("Hello. [♪ singing]|Goodbye. [♪ singing] ♪ thunder ♪", "Hello.|Goodbye.")]
    [InlineData("Wait here. [♪ hum] ♪music|playing♪ Hello. ♪door|shuts♪", "Wait here. Hello.")]
    [InlineData("- Hello. [music|♪ singing]|- Goodbye. ♪ thunder ♪ [♪ singing|softly]", "- Hello.|- Goodbye.")]
    [InlineData("Hello. (♪ singing|softly)|Goodbye. ♪ thunder ♪ {♪ singing|softly}", "Hello.|Goodbye.")]
    [InlineData("Hello. ♪music|playing♪ Goodbye. ♪door|shuts♪ [music|♪]", "Hello. Goodbye.")]
    [InlineData("♪music|playing♪ [JOHN] Hello. ♪door|shuts♪|[JILL] Bye. [music|playing]", "- Hello.|- Bye.")]
    [InlineData("[JOHN] Hello. ♪rain|falling♪ Still there? ♪wind|blows♪|[JILL] Bye. [music|♪ singing]", "- Hello. Still there?|- Bye.")]
    public void Custom_WrappedCues_IgnoreMarkersInOtherEnabledCues(string input, string expected)
    {
        var remover = MakeRemover("♪", "♪");
        remover.Settings.RemoveTextBetweenCustomTags = true;
        remover.Settings.RemoveTextBetweenSquares = true;
        remover.Settings.RemoveTextBetweenParentheses = true;
        remover.Settings.RemoveTextBetweenBrackets = true;

        var text = input.Replace("|", Environment.NewLine);
        Assert.Equal(expected.Replace("|", Environment.NewLine), remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("Hello. ?♪ singing?|Goodbye. ♪ thunder ♪ ?♪ singing?")]
    [InlineData("Hello? ?♪ singing?|Goodbye. ♪ thunder ♪ ?♪ singing?")]
    [InlineData("Hello. ?♪ singing|softly?|Goodbye. ?music|♪? ♪thunder♪")]
    [InlineData("- Hello. <i>?♪ singing?</i>|- Goodbye. ♪ thunder ♪ <i>?♪ singing?</i>")]
    public void Custom_MarkerInsideQuestionMarks_DoesNotJoinSpeakers(string input)
    {
        var remover = MakeRemover("♪", "♪");
        remover.Settings.RemoveTextBetweenCustomTags = true;
        remover.Settings.RemoveTextBetweenQuestionMarks = true;

        var lines = remover.RemoveTextFromHearImpaired(input.Replace("|", Environment.NewLine), "en").SplitToLines();
        Assert.Contains("Hello", lines[0]);
        Assert.Contains("Goodbye.", lines.Last());
        Assert.DoesNotContain("Goodbye.", lines[0]);
    }

    [Theory]
    [InlineData("♪", "- Hello.<i>?♪ singing?</i>|- Goodbye. ♪ thunder ♪<i>?♪ singing?</i> Did you hear that?", "- Hello.|- Goodbye. Did you hear that?")]
    [InlineData("¶", "- Ça va ? ?¶ chant?|- Tu pars ? ¶ tonnerre ¶ ?¶ chant?", "- Ça va ?|- Tu pars ?")]
    public void Custom_AdjacentQuestionCues_KeepSpeakerTurns(string marker, string input, string expected)
    {
        var remover = MakeRemover(marker, marker);
        remover.Settings.RemoveTextBetweenCustomTags = true;
        remover.Settings.RemoveTextBetweenQuestionMarks = true;

        var text = input.Replace("|", Environment.NewLine);
        Assert.Equal(expected.Replace("|", Environment.NewLine), remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("Hello. ?♪ rain ♪? ♪music|playing♪ Goodbye. ♪door|shuts♪")]
    [InlineData("Hello? ♪music?|playing♪ Goodbye. ♪door|shuts♪")]
    public void Custom_WrappedCues_WithQuestionMarks_KeepDialogue(string input)
    {
        var remover = MakeRemover("♪", "♪");
        remover.Settings.RemoveTextBetweenCustomTags = true;
        remover.Settings.RemoveTextBetweenQuestionMarks = true;

        var text = input.Replace("|", Environment.NewLine);
        Assert.Contains("Goodbye.", remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Fact]
    public void Custom_WrappedCues_KeepBothSpeakerDashes()
    {
        var remover = MakeRemover("*", "*");
        remover.Settings.RemoveTextBetweenCustomTags = true;
        remover.Settings.RemoveTextBetweenSquares = true;

        var text = "*music|playing* [JOHN] Hello.|[JILL] Bye. *door|shuts*".Replace("|", Environment.NewLine);
        Assert.Equal("- Hello." + Environment.NewLine + "- Bye.", remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Fact]
    public void Custom_CueOnlyLine_CanIncludeOtherEnabledMarkers()
    {
        var remover = MakeRemover("*", "*");
        remover.Settings.RemoveTextBetweenCustomTags = true;
        remover.Settings.RemoveTextBetweenSquares = true;
        remover.Settings.OnlyIfInSeparateLine = true;

        var text = "*music* [applause] *door*" + Environment.NewLine + "Goodbye.";
        Assert.Equal("Goodbye.", remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Fact]
    public void Custom_OnlySeparateLines_LeavesInlineCuesAlone()
    {
        var remover = MakeRemover("*", "*");
        remover.Settings.RemoveTextBetweenCustomTags = true;
        remover.Settings.OnlyIfInSeparateLine = true;

        var text = "Wait here. *music|playing* Hello. *door|shuts*".Replace("|", Environment.NewLine);
        Assert.Equal(text, remover.RemoveTextFromHearImpaired(text, "en"));
    }

    // --- Custom tags: the bug from issue #11850 ---

    [Fact]
    public void Custom_SingleChar_RemovesBetween()
    {
        var remover = MakeRemover("(", ")");
        remover.Settings.RemoveTextBetweenCustomTags = true;

        Assert.Equal("Hello", remover.RemoveHearImpairedTags("(noise) Hello"));
    }

    [Fact]
    public void Custom_MultiChar_RemovesWholeEndTag()
    {
        // Before the fix only the first char of the end tag (">") was removed,
        // leaving "> Hello".
        var remover = MakeRemover("<<", ">>");
        remover.Settings.RemoveTextBetweenCustomTags = true;

        Assert.Equal("Hello", remover.RemoveHearImpairedTags("<<noise>> Hello"));
    }

    [Fact]
    public void Custom_MultiChar_HtmlLikeTags()
    {
        var remover = MakeRemover("<i>", "</i>");
        remover.Settings.RemoveTextBetweenCustomTags = true;

        Assert.Equal("Hello", remover.RemoveHearImpairedTags("<i>noise</i> Hello"));
    }

    [Fact]
    public void Custom_MultiChar_InMiddle()
    {
        var remover = MakeRemover("[[", "]]");
        remover.Settings.RemoveTextBetweenCustomTags = true;

        Assert.Equal("Hello there", remover.RemoveHearImpairedTags("Hello [[noise]] there"));
    }

    // --- Predefined tags: regression guards (must keep working after the fix) ---

    [Fact]
    public void Squares_RemovesBetween()
    {
        var remover = MakeRemover();
        remover.Settings.RemoveTextBetweenSquares = true;

        Assert.Equal("Hello", remover.RemoveHearImpairedTags("[noise] Hello"));
    }

    [Fact]
    public void Squares_WithColon_RemovesNameAndColon()
    {
        var remover = MakeRemover();
        remover.Settings.RemoveTextBetweenSquares = true;

        Assert.Equal("Hello", remover.RemoveHearImpairedTags("[MAN]: Hello"));
    }

    [Fact]
    public void Parentheses_RemovesBetween()
    {
        var remover = MakeRemover();
        remover.Settings.RemoveTextBetweenParentheses = true;

        Assert.Equal("Bye", remover.RemoveHearImpairedTags("(SIGH) Bye"));
    }

    [Fact]
    public void Parentheses_WithColon_RemovesNameAndColon()
    {
        var remover = MakeRemover();
        remover.Settings.RemoveTextBetweenParentheses = true;

        Assert.Equal("Hello", remover.RemoveHearImpairedTags("(MAN): Hello"));
    }

    [Fact]
    public void CurlyBrackets_RemovesBetween()
    {
        var remover = MakeRemover();
        remover.Settings.RemoveTextBetweenBrackets = true;

        Assert.Equal("Hello", remover.RemoveHearImpairedTags("{noise} Hello"));
    }

    // --- Colon: the bug from issue #13681 ---

    [Theory]
    [InlineData("-UNA: I have it.|-M'BENGA: Good.|Get out of there.")]
    [InlineData("- UNA: I have it.|- M'BENGA: Good.|Get out of there.")]
    [InlineData("UNA: I have it.|M'BENGA: Good.|Get out of there.")]
    public void Colon_ThreeLinesTwoSpeakers_KeepsDialogDashes(string input)
    {
        // The second speaker continues on the third line, so the text is not
        // recognized as a dialog - but two names were removed from the first
        // two lines, so both lines need a dialog dash.
        var remover = MakeRemover();
        remover.Settings.RemoveTextBeforeColon = true;

        var text = input.Replace("|", Environment.NewLine);
        var expected = "- I have it." + Environment.NewLine + "- Good." + Environment.NewLine + "Get out of there.";

        Assert.Equal(expected, remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("UNA:|First officer's log.|Stardate 2122.4.", "First officer's log.|Stardate 2122.4.")]
    [InlineData("MAN ON RADIO:|Come in.|Do you read me?", "Come in.|Do you read me?")]
    [InlineData("<i>UNA:|First officer's log.|Stardate 2122.4.</i>", "<i>First officer's log.|Stardate 2122.4.</i>")]
    public void Colon_ThreeLinesNameOnOwnLine_KeepsSingleSpeaker(string input, string expected)
    {
        // The name takes up the whole first line, so removing it leaves two lines
        // from one and the same speaker - no dialog dashes wanted.
        var remover = MakeRemover();
        remover.Settings.RemoveTextBeforeColon = true;

        var text = input.Replace("|", Environment.NewLine);

        Assert.Equal(expected.Replace("|", Environment.NewLine), remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("First officer's log.|Stardate 2122.4.|UNA:", "First officer's log.|Stardate 2122.4.")]
    [InlineData("First officer's log.|Stardate 2122.4.|<i>UNA:</i>", "First officer's log.|Stardate 2122.4.")]
    [InlineData("First officer's log.|Stardate 2122.4.|- UNA:", "First officer's log.|Stardate 2122.4.")]
    [InlineData("First officer's log.|Stardate 2122.4.|OLD MAN:", "First officer's log.|Stardate 2122.4.")]
    [InlineData("First officer's log.|UNA:", "First officer's log.")]
    public void Colon_TrailingNameOnOwnLine_IsRemoved(string input, string expected)
    {
        // The name of the next speaker on a line of its own after the text - the
        // whole text was left alone before, as its only colon is the last character.
        var remover = MakeRemover();
        remover.Settings.RemoveTextBeforeColon = true;

        var text = input.Replace("|", Environment.NewLine);

        Assert.Equal(expected.Replace("|", Environment.NewLine), remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("First officer's log.|Stardate 2122.4.|MAN ON RADIO:", "First officer's log.|Stardate 2122.4.")]
    [InlineData("First officer's log.|Stardate 2122.4.|<i>MAN ON RADIO:</i>", "First officer's log.|Stardate 2122.4.")]
    [InlineData("Come in.|Do you read me?|WOMAN ON TV:", "Come in.|Do you read me?")]
    [InlineData("Come in.|MAN ON RADIO:", "Come in.")]
    public void Colon_TrailingMultiWordLabel_IsRemoved(string input, string expected)
    {
        // A label of more than two words is only taken when the line before it is a
        // finished sentence - see Colon_TrailingMultiWordLabel_KeptWhenLineContinues.
        var remover = MakeRemover();
        remover.Settings.RemoveTextBeforeColon = true;

        var text = input.Replace("|", Environment.NewLine);

        Assert.Equal(expected.Replace("|", Environment.NewLine), remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("And she would like you to do|three things:")]
    [InlineData("It was quite a long day|and then he said|something:")]
    [InlineData("Here is the thing|I wanted to say:")]
    // the last line continues the line before it, so it is a sentence, not a label
    [InlineData("I could hear the|MAN ON RADIO:")]
    [InlineData("I HAVE A LIST OF|THINGS TO DO:")]
    // uppercase sentences after a finished sentence - kept by the narrator check
    [InlineData("HE SAID THIS TO ME.|HERE IS THE LIST:")]
    [InlineData("IT WAS A LONG DAY.|AND THEN HE SAID THIS:")]
    public void Colon_SentenceEndingInColon_IsKept(string input)
    {
        // A sentence that just happens to end in a colon is not a speaker name.
        var remover = MakeRemover();
        remover.Settings.RemoveTextBeforeColon = true;

        var text = input.Replace("|", Environment.NewLine);

        Assert.Equal(text, remover.RemoveTextFromHearImpaired(text, "en"));
    }

    [Theory]
    [InlineData("UNA:|I have it.|M'BENGA: Good.", "- I have it.|- Good.")]
    [InlineData("I have it.|M'BENGA: Good.", "- I have it.|- Good.")]
    public void Colon_NameOnOwnLine_StillDashesRealDialog(string input, string expected)
    {
        // A second name was removed from a line that survived, so there really
        // are two speakers left.
        var remover = MakeRemover();
        remover.Settings.RemoveTextBeforeColon = true;

        var text = input.Replace("|", Environment.NewLine);

        Assert.Equal(expected.Replace("|", Environment.NewLine), remover.RemoveTextFromHearImpaired(text, "en"));
    }
}
