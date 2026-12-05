using Nikse.SubtitleEdit.UiLogic.Translate;

namespace LibUiLogicTests.Translate;

/// <summary>
/// English idioms are rephrased before translation, because engines render them word for word
/// ("you also give me lip" became Danish "du giver mig også læber").
/// </summary>
public class TranslationHelperIdiomTests
{
    [Theory]
    // give someone lip
    [InlineData("You also give me lip.", "You also talk back to me.")]
    [InlineData("Don't give me any lip!", "Do not talk back to me!")]
    [InlineData("Give me lip again and you're out.", "Talk back to me again and you are out.")]
    [InlineData("She gives him lip all the time.", "She talks back to him all the time.")]
    [InlineData("Stop giving me lip, young man.", "Stop talking back to me, young man.")]
    [InlineData("He gave us some lip.", "He talked back to us.")]
    [InlineData("You've given me lip for years.", "You have talked back to me for years.")]
    // pull someone's leg
    [InlineData("Are you pulling my leg?", "Are you joking with me?")]
    [InlineData("He pulled her leg about it.", "He joked with her about it.")]
    [InlineData("Pull his leg a little.", "Joke with him a little.")]
    // break a leg
    [InlineData("Break a leg!", "Good luck!")]
    [InlineData("You'll be great. Break a leg.", "You will be great. Good luck.")]
    [InlineData("- <i>Break a leg, kid.</i>", "- <i>Good luck, kid.</i>")]
    // hit the sack / hay
    [InlineData("Let's hit the sack.", "Let's go to bed.")]
    [InlineData("I'm hitting the hay.", "I am going to bed.")]
    [InlineData("He hits the sack early.", "He goes to bed early.")]
    // call it a day / night
    [InlineData("Let's call it a day.", "Let's stop for today.")]
    [InlineData("They called it a night.", "They stopped for tonight.")]
    // spill the beans
    [InlineData("Spill the beans!", "Reveal the secret!")]
    [InlineData("Who spilled the beans?", "Who revealed the secret?")]
    // kick the bucket
    [InlineData("The old man kicked the bucket.", "The old man died.")]
    [InlineData("I'm not kicking the bucket yet.", "I am not dying yet.")]
    // under the weather
    [InlineData("I'm feeling under the weather.", "I am feeling sick.")]
    [InlineData("She was a bit under the weather.", "She was a bit sick.")]
    // an arm and a leg
    [InlineData("That car cost an arm and a leg.", "That car cost a fortune.")]
    // a piece of cake
    [InlineData("It's a piece of cake.", "It is very easy.")]
    [InlineData("That was a piece of cake!", "That was very easy!")]
    // hang in there / hold your horses
    [InlineData("Hang in there, buddy.", "Do not give up, buddy.")]
    [InlineData("Whoa, hold your horses!", "Whoa, wait a moment!")]
    // cut it out / knock it off
    [InlineData("Cut it out!", "Stop it!")]
    [InlineData("Hey, knock it off.", "Hey, stop it.")]
    // beats me / my bad
    [InlineData("Beats me.", "I have no idea.")]
    [InlineData("Oops, my bad.", "Oops, my mistake.")]
    public void PreTranslate_English_RephrasesIdiom(string input, string expected)
    {
        Assert.Equal(expected, TranslationHelper.PreTranslate(input, "en"));
    }

    [Theory]
    [InlineData("Give me lip balm.")]
    [InlineData("Give me lipstick.")]
    [InlineData("He bit his lip.")]
    [InlineData("Give me your lips.")]
    [InlineData("He pulled his leg out of the mud.")]
    [InlineData("Careful, you might break a leg on those stairs.")]
    [InlineData("He hit the ball hard.")]
    [InlineData("Call it a dog if you like.")]
    [InlineData("He kicked the bucket over.")]
    [InlineData("Do you want a piece of cake?")]
    [InlineData("This is a piece of cake from Grandma.")]
    [InlineData("Cut it out of the newspaper.")]
    [InlineData("Knock it off the table.")]
    [InlineData("When he drinks, he beats me.")]
    [InlineData("My bad knee hurts.")]
    [InlineData("Hang the picture in there.")]
    public void PreTranslate_English_LeavesLiteralUsesAlone(string input)
    {
        Assert.Equal(input, TranslationHelper.PreTranslate(input, "en"));
    }

    [Fact]
    public void PreTranslate_NonEnglishSource_Unchanged()
    {
        Assert.Equal("give me lip", TranslationHelper.PreTranslate("give me lip", "da"));
    }
}
