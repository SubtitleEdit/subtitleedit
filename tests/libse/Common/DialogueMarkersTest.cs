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
