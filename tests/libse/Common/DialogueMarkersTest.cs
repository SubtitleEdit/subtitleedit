using Nikse.SubtitleEdit.Core.Common;

namespace LibSETests.Common;

/// <summary>
/// Speaker markers on a source cue, in any script, and the speaker names in a translated line.
/// The translate engines use them to tell a two-speaker cue whose translation lost a line.
/// </summary>
public class DialogueMarkersTest
{
    [Theory]
    [InlineData("探长：你昨晚在哪里？")]
    [InlineData("埃里克：我在办公室待到很晚。")]
    [InlineData("安娜·卡列尼娜：你好。")]
    [InlineData("【安娜】我整晚都在家。")]
    [InlineData("[Anna] I was at home.")]
    [InlineData("[door slams] What was that?")]
    [InlineData("Inspector: Where were you last night?")]
    [InlineData("Dr. Jones: The results came back.")]
    [InlineData("MAN: Is anybody in there?")]
    [InlineData("Inspector：Where were you last night?")]
    [InlineData("-这不是埃里克的车。")]
    [InlineData("- That's not Erik's car.")]
    public void StartsWithMarker(string line)
    {
        Assert.True(DialogueMarkers.StartsWithMarker(line));
    }

    [Theory]
    [InlineData("实验室的报告今天早上到了，")]
    [InlineData("The meeting is at 10:30.")]
    [InlineData("10：30 到了。")]
    [InlineData("Here is what the footage shows: the car arrived at ten.")]
    [InlineData("The truth is: I missed you.")]
    [InlineData("Ok. Inspector: Sit down.")]
    [InlineData("http://example.com/report")]
    [InlineData("")]
    public void DoesNotStartWithMarker(string line)
    {
        Assert.False(DialogueMarkers.StartsWithMarker(line));
    }

    [Theory]
    [InlineData("探长：你昨晚在哪里？\n埃里克：我在办公室待到很晚。", true)]
    [InlineData("【安娜】我整晚都在家。\n【探长】可是邻居听见你半夜出门了。", true)]
    [InlineData("-这不是埃里克的车。\n-那是谁的？", true)]
    [InlineData("Inspector: Where were you?\nErik: At the office.", true)]
    [InlineData("实验室的报告今天早上到了，\n结果跟我想的一样。", false)]
    [InlineData("探长：报告今天早上到了，\n结果跟我想的一样。", false)]
    [InlineData("探长：几点？", false)]
    public void IsDialogue(string text, bool expected)
    {
        Assert.Equal(expected, DialogueMarkers.IsDialogue(text.Replace("\n", Environment.NewLine)));
    }

    [Theory]
    [InlineData("Inspector: Where were you last night? Erik: At the office.", 2)]
    [InlineData("Dr. Jones: Fine. Mrs. Meier: Good.", 2)]
    [InlineData("【Anna】I was at home. 【Inspector】But the neighbours heard you.", 2)]
    [InlineData("探长：你昨晚在哪里？埃里克：我在办公室。", 2)]
    [InlineData("Inspector: Where were you last night? Can anyone prove it?", 1)]
    [InlineData("Ok. Erik: Fine.", 1)]
    [InlineData("Where were you last night? At the office.", 0)]
    [InlineData("", 0)]
    public void CountSpeakerNames(string text, int expected)
    {
        Assert.Equal(expected, DialogueMarkers.CountSpeakerNames(text));
    }

    [Theory]
    // A merged reply without a sentence end before the second speaker, in each marker style.
    [InlineData("探长：我听得很清楚，墙很薄\n埃里克：别开那扇门", "Inspector: I can hear it quite clearly, the wall is thin Erik: Don't open that door", "Inspector: I can hear it quite clearly, the wall is thin\nErik: Don't open that door")]
    [InlineData("探长：我听得很清楚，墙很薄\n埃里克：别开那扇门", "Inspector：I heard it very clearly，the wall is very thin Eric：Don't open that door", "Inspector：I heard it very clearly，the wall is very thin\nEric：Don't open that door")]
    [InlineData("【安娜】我整晚都在家\n【探长】可是邻居听见你出门了", "[Anna] I was at home all night [Inspector] But the neighbours heard you go out", "[Anna] I was at home all night\n[Inspector] But the neighbours heard you go out")]
    [InlineData("【安娜】我整晚都在家\n【探长】可是邻居听见你出门了", "【Anna】I was at home all night 【Inspector】But the neighbours heard you go out", "【Anna】I was at home all night\n【Inspector】But the neighbours heard you go out")]
    [InlineData("-这不是埃里克的车\n-那是谁的", "-That's not Erik's car -Then whose is it", "-That's not Erik's car\n-Then whose is it")]
    [InlineData("-这不是埃里克的车\n-那是谁的", "- That's not Erik's car. – Then whose is it?", "- That's not Erik's car.\n– Then whose is it?")]
    [InlineData("-这不是埃里克的车\n-那是谁的", "-That's not Erik's car? -Then whose is it", "-That's not Erik's car?\n-Then whose is it")]
    [InlineData("探长：钥匙在谁手里\n安娜：在我这儿～", "Inspector: Who has the key~ Anna: I have it~", "Inspector: Who has the key~\nAnna: I have it~")]
    [InlineData("探长：你去过那里\n埃里克：没有\n安娜：他在撒谎", "Inspector: You were there Erik: No Anna: He's lying", "Inspector: You were there\nErik: No\nAnna: He's lying")]
    // A one-word answer before the next name ("Yes Inspector:" could be a two-word name), and a title.
    [InlineData("埃里克：是\n探长：坐下", "Erik: Yes Inspector: Sit down", "Erik: Yes\nInspector: Sit down")]
    [InlineData("探长：你在哪里\n医生：在医院", "Inspector: Where were you Dr. Jones: At the hospital", "Inspector: Where were you\nDr. Jones: At the hospital")]
    [InlineData("探长：你在哪\n王警官：在局里", "Inspector: Where were you? Officer Wang: At the station", "Inspector: Where were you?\nOfficer Wang: At the station")]
    // Chinese text: the break goes after the sentence end, and no space is added.
    [InlineData("Inspector: Where were you?\nErik: At the office.", "探长：你昨晚在哪里？埃里克：在办公室。", "探长：你昨晚在哪里？\n埃里克：在办公室。")]
    // Broken by length with the second name inside a line: joined and broken again.
    [InlineData("探长：我听得很清楚，墙很薄\n埃里克：别开那扇门", "Inspector: I can hear it quite clearly, the\nwall is thin Erik: Don't open that door", "Inspector: I can hear it quite clearly, the wall is thin\nErik: Don't open that door")]
    [InlineData("【安娜】我整晚都在家\n【探长】可是邻居听见你半夜出门了", "【Anna】I was at home the whole night 【Inspector】But\nthe neighbours heard you go out in the middle of the night", "【Anna】I was at home the whole night\n【Inspector】But the neighbours heard you go out in the middle of the night")]
    [InlineData("<i>探长：你去哪儿了</i>\n<i>埃里克：办公室</i>", "<i>Inspector: Where did you go Erik: The office</i>", "<i>Inspector: Where did you go\nErik: The office</i>")]
    // Already one speaker per line: kept as it is, a line over the maximum and italics on each line included.
    [InlineData("【安娜】我整晚都在家。\n【探长】可是邻居听见你半夜出门了。", "[Anna] I was at home all night.\n[Inspector] But the neighbours heard you go out in the middle of the night.", "[Anna] I was at home all night.\n[Inspector] But the neighbours heard you go out in the middle of the night.")]
    [InlineData("<i>探长：你去哪儿了</i>\n<i>埃里克：办公室</i>", "<i>Inspector: Where did you go</i>\n<i>Erik: The office</i>", "<i>Inspector: Where did you go</i>\n<i>Erik: The office</i>")]
    public void SpeakerPerLine(string source, string translation, string expected)
    {
        Assert.Equal(expected.Replace("\n", Environment.NewLine),
            DialogueMarkers.SpeakerPerLine(translation.Replace("\n", Environment.NewLine), source.Replace("\n", Environment.NewLine)));
    }

    [Theory]
    [InlineData("实验室的报告今天早上到了\n结果跟我想的一样", "The lab report came this morning Anna: as I expected")] // the source is not a dialogue
    [InlineData("探长：几点", "Inspector: What time Erik: Eleven")] // one line in the source
    [InlineData("探长：我听得很清楚，墙很薄\n埃里克：别开那扇门", "Inspector: I can hear it quite clearly, the wall is thin")] // the second speaker was dropped
    [InlineData("探长：我听得很清楚，墙很薄\n埃里克：别开那扇门", "I can hear it quite clearly, the wall is thin Erik: Don't open that door")] // the first name was dropped
    [InlineData("探长：叫埃里克开门\n埃里克：不", "Inspector: Tell him, Erik: Open the door Erik: No")] // a name inside a speaker's line
    [InlineData("探长：你看见埃里克了吗\n安娜：没有", "Inspector: Did you see Erik Anna: No")] // "Erik Anna:" may be a name, or "Anna:" may be
    [InlineData("探长：你在哪\n王警官：在局里", "Inspector: Where were you Officer Wang: At the station")] // the same: a two-word name is not split off
    [InlineData("-你去哪\n-去商店", "-Where are you going - to the store")] // a dash before a lowercase word
    [InlineData("探长：我叫埃里克回家\n埃里克：好", "Inspector: I told Erik: go home")] // a name before a lowercase word
    [InlineData("-你去哪\n-去商店", "-Is it a well-known shop")] // a hyphen inside a word
    [InlineData("-这不是埃里克的车\n-那是谁的", "- That's not Erik's car – Then whose is it")] // a spaced dash without a sentence end may be punctuation
    [InlineData("-我本来想\n-什么", "-I was going to – Never mind. What?")] // the second dash was dropped: a spaced dash is punctuation
    [InlineData("-你\n-我", "-I said – Hey – stop")] // the same
    [InlineData("-多少钱\n-五到十块", "-It costs 5 - 10 dollars")] // a range
    [InlineData("-多少钱\n-五到十块", "-It costs 5. - 10 dollars")] // a dash before a digit, even after a sentence end
    [InlineData("-Hvor var du?\n-Hjemme.", "-Ich wollte – Egal, wo warst du")] // a German dash
    [InlineData("-你听见了吗\n-那是什么", "-Did you hear that [door slams] -What was that")] // a sound tag mid-line
    [InlineData("探长：几点了\n埃里克：十点半", "Inspector: It was 10:30 at night")] // a time
    [InlineData("Inspector: Where were you?\nErik: At the office.", "探长：你昨晚在\n哪里？埃里克：在办公室。")] // Chinese on two lines: joining would add a space
    [InlineData("Inspector: Were you at the coffee shop?\nErik: No.", "警部：コーヒー\nショップにいた？エリック：いいえ")] // Katakana on two lines: the same
    public void NoSpeakerPerLine(string source, string translation)
    {
        Assert.Null(DialogueMarkers.SpeakerPerLine(translation.Replace("\n", Environment.NewLine), source.Replace("\n", Environment.NewLine)));
    }

    [Theory]
    [InlineData("Inspector: Where were you last night?", true)]
    [InlineData("- Where were you last night?", true)]
    [InlineData("Инспектор: Где вы были вчера вечером?", true)]
    [InlineData("探长：你昨晚在哪里？", true)]
    [InlineData("刑事：昨夜はどこにいた？", true)]
    [InlineData("형사: 어젯밤에 어디 있었어요?", true)]
    [InlineData("المحقق: أين كنت الليلة الماضية؟", false)]
    [InlineData("המפקח: איפה היית אתמול בלילה?", false)]
    [InlineData("ผู้ตรวจ: เมื่อคืนคุณอยู่ที่ไหน?", false)]
    [InlineData("इंस्पेक्टर: तुम कल रात कहाँ थे?", false)]
    [InlineData("ინსპექტორი: სად იყავით წუხელ?", false)]
    [InlineData("", false)]
    public void CanCountSpeakerNames(string text, bool expected)
    {
        Assert.Equal(expected, DialogueMarkers.CanCountSpeakerNames(text));
    }
}
