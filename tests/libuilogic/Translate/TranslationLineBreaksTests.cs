using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.Translate;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;

namespace LibUiLogicTests.Translate;

public class TranslationLineBreaksTests
{
    [Theory]
    [InlineData("Can you hold the door?\nMy hands are full.", "Kan du holde døren? Mine hænder er fulde.", "Kan du holde døren?\nMine hænder er fulde.")]
    [InlineData("- Is Nora driving?\n- No.", "- Kører Nora? - Nej.", "- Kører Nora?\n- Nej.")]
    [InlineData("– Is Nora driving?\n– No.", "— Kører Nora? — Nej.", "— Kører Nora?\n— Nej.")]
    [InlineData("- Wait.\n- Why?\n- Go.", "- Vent. - Hvorfor? - Gå.", "- Vent.\n- Hvorfor?\n- Gå.")]
    [InlineData("I have to go.", "Jeg skal\r\ngå.", "Jeg skal gå.")]
    [InlineData("I have to go now.", "もう行かなきゃ\nいけない。", "もう行かなきゃいけない。")]
    [InlineData("I have to go now.", "我现在\n必须走了。", "我现在必须走了。")]
    [InlineData("I have to go now.", "ฉันต้อง\nไปแล้ว", "ฉันต้องไปแล้ว")]
    [InlineData("I have to go now.", "나 이제\n가야 해.", "나 이제 가야 해.")]
    public void RepairsLayoutWithoutRewritingText(string source, string translation, string expected)
    {
        Assert.Equal(expected.ReplaceLineEndings(), TranslationLineBreaks.Repair(source, translation, 43));
    }

    [Theory]
    [InlineData("Can you hold the door?\nMy hands are full.", "ドアを押さえてくれる？手がふさがってるの。", "ja", "ドアを押さえてくれる？\n手がふさがってるの。")]
    [InlineData("Can you hold the door?\nMy hands are full.", "你能帮我扶一下门吗？我手里拿满了东西。", "zh", "你能帮我扶一下门吗？\n我手里拿满了东西。")]
    [InlineData("Can you hold the door?\nMy hands are full.", "ドアを押さえてくれる？手がふさがってるの。", "", "ドアを押さえてくれる？手がふさがってるの。")]
    [InlineData("I have to go\nbecause it is dark.", "我现在必须走了因为天已经黑了", "zh", "我现在必须走了因为天已经黑了")]
    public void BreaksWithTheTargetLanguageRules(string source, string translation, string language, string expected)
    {
        Assert.Equal(expected.ReplaceLineEndings(), TranslationLineBreaks.Repair(source, translation, 43, language));
    }

    [Theory]
    [InlineData("Danish", "da")]
    [InlineData("chinese (simplified)", "zh")]
    [InlineData("Chinese (Traditional)", "zh")]
    [InlineData("Norwegian", "nb")]
    [InlineData("Portuguese", "pt")]
    [InlineData("Klingon", "")]
    [InlineData("", "")]
    public void MapsTheEngineLanguageNameToALineBreakCode(string name, string expected)
    {
        Assert.Equal(expected, AdvancedTranslatorBase.LineBreakLanguage(name));
    }

    [Theory]
    [InlineData("- You all right?\n- Never better.", "- Er du okay? Aldrig bedre.", 43)]
    [InlineData("- Wait.\n- Go.", "- Vent. - Nej. - Gå.", 43)]
    [InlineData("– Wait.\n– Go.", "– Vent – bare lidt. – Gå.", 43)]
    [InlineData("– Wait\nhere.\n– Go.", "– Vent her. – Gå.", 43)]
    [InlineData("I have\nto go.", "Nej.", 43)]
    [InlineData("I have to go.", "Jeg skal\ngå.", 8)]
    [InlineData("Look at it\nnow.", "Se på <i>det</i> nu.", 43)]
    [InlineData("Go\nright away.", "Gå\nstraks.", 43)]
    [InlineData("A\nB\nC", "A B C", 43)]
    public void RetainsOriginalWhenRepairIsUnnecessaryOrAmbiguous(string source, string translation, int maximumLength)
    {
        Assert.Equal(translation, TranslationLineBreaks.Repair(source, translation, maximumLength));
    }

    // A cue of named speakers whose reply names fewer of them may have lost one. A break by length
    // would make the reply look complete, so it stays as the model sent it, short or long.
    [Theory]
    [InlineData("探长：你昨晚在哪里？有人能证明你在办公室吗？\n埃里克：保安看见我离开的。", "Inspector: Where were you last night? Can anyone prove you were at the office?")]
    [InlineData("探长：你昨晚在哪里？\n埃里克：我在办公室待到很晚。", "Inspector: Where were you last night?")]
    [InlineData("【安娜】我整晚都在家，我发誓我没有出门。\n【探长】可是邻居听见你半夜出门了。", "【Anna】I was at home the whole night, I swear I never went out.")]
    public void LeavesADialogueReplyThatNamesFewerSpeakersAsSent(string source, string translation)
    {
        Assert.Equal(translation, TranslationLineBreaks.Repair(source, translation, 43, "en"));
    }

    [Fact]
    public void StillBreaksADialogueReplyThatNamesEverySpeaker()
    {
        Assert.Equal("Inspector: Where were you last night?\nErik: At the office.".ReplaceLineEndings(),
            TranslationLineBreaks.Repair("探长：你昨晚在哪里？\n埃里克：在办公室。", "Inspector: Where were you last night? Erik: At the office.", 43, "en"));
    }

    // Names without capitals cannot be counted, so a reply in such a script is broken by length as
    // before, not left on one line as if a speaker were missing.
    [Theory]
    [InlineData("المحقق: أين كنت الليلة الماضية؟ إريك: بقيت في المكتب حتى وقت متأخر.", "ar")]
    [InlineData("המפקח: איפה היית אתמול בלילה? אריק: נשארתי במשרד עד מאוחר.", "he")]
    public void BreaksADialogueReplyInAScriptWithoutCapitalsAsBefore(string translation, string language)
    {
        var repaired = TranslationLineBreaks.Repair("探长：你昨晚在哪里？\n埃里克：我在办公室待到很晚。", translation, 43, language);

        Assert.Equal(2, repaired.CountLines());
    }

    // A model can write a line break as a literal backslash-n.
    [Theory]
    [InlineData("探长：你昨晚在哪里？\n埃里克：在办公室。", "Inspector: Where were you last night?\\nErik: At the office.", "Inspector: Where were you last night?\nErik: At the office.")]
    [InlineData("I have to go\nbecause it is dark.", "Jeg må gå\\nfordi det er mørkt.", "Jeg må gå\nfordi det er mørkt.")]
    public void TurnsALiteralBackslashNIntoALineBreak(string source, string translation, string expected)
    {
        Assert.Equal(expected.ReplaceLineEndings(), TranslationLineBreaks.Repair(source, translation, 43));
    }

    [Fact]
    public void LeavesEscapedBreaksWhenTheyWouldAddAnExtraLine()
    {
        const string translation = "Inspector: Where were you last night?\\nErik: At the office.\\nInspector: Are you sure?";

        Assert.Equal(translation, TranslationLineBreaks.Repair("探长：你昨晚在哪里？\n埃里克：在办公室。", translation, 43));
    }

    [Theory]
    [InlineData("<i>Is Nora driving?\nI hope so.</i>", "Kører Nora? Det håber jeg.", "<i>Kører Nora?\nDet håber jeg.</i>")]
    [InlineData("<b><i>Is Nora driving?\nI hope so.</i></b>", "<i>Kører Nora? Det håber jeg.</i>", "<b><i>Kører Nora?\nDet håber jeg.</i></b>")]
    [InlineData("<i>Is Nora</i> driving?\nI hope so.", "<i>Kører Nora?</i> Det håber jeg.", "<i>Kører Nora?</i> Det håber jeg.")]
    [InlineData("♪ Is Nora driving?\nI hope so. ♪", "Kører Nora? Det håber jeg.", "♪ Kører Nora? Det håber jeg. ♪")]
    [InlineData("<i>Is Nora driving?\nI hope so.</i>", "Kører <b>Nora</b>? Det håber jeg.", "<i>Kører <b>Nora</b>? Det håber jeg.</i>")]
    public void RepairsWholeCueStylingWithTheOriginalTags(string source, string translation, string expected)
    {
        var stripped = StrippedLine.StripForTranslation(source);
        Assert.Equal(expected.ReplaceLineEndings(), TranslationLineBreaks.Restore(stripped, translation, 43));
    }
}
