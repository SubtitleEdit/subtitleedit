using Nikse.SubtitleEdit.UiLogic.Translate;

namespace LibUiLogicTests.Translate;

public class TranslationHelperIdiomTests
{
    [Theory]
    [InlineData("You also give me lip.", "You also talk back to me.")]
    [InlineData("Don't give me any lip!", "Do not talk back to me!")]
    [InlineData("Give me lip again and you're out.", "Talk back to me again and you are out.")]
    [InlineData("She gives him lip all the time.", "She talks back to him all the time.")]
    [InlineData("Stop giving me lip, young man.", "Stop talking back to me, young man.")]
    [InlineData("He gave us some lip.", "He talked back to us.")]
    [InlineData("You've given me lip for years.", "You have talked back to me for years.")]
    public void PreTranslate_English_RephrasesGiveLip(string input, string expected)
    {
        Assert.Equal(expected, TranslationHelper.PreTranslate(input, "en"));
    }

    [Theory]
    [InlineData("Give me lip balm.")]
    [InlineData("Give me lipstick.")]
    [InlineData("He bit his lip.")]
    [InlineData("Give me your lips.")]
    public void PreTranslate_English_LeavesLiteralLipAlone(string input)
    {
        Assert.Equal(input, TranslationHelper.PreTranslate(input, "en"));
    }

    [Fact]
    public void PreTranslate_NonEnglishSource_Unchanged()
    {
        Assert.Equal("give me lip", TranslationHelper.PreTranslate("give me lip", "da"));
    }
}
