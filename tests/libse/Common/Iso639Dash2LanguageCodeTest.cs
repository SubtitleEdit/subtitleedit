using Nikse.SubtitleEdit.Core.Common;

namespace LibSETests.Common;

public class Iso639Dash2LanguageCodeTest
{
    [Theory]
    [InlineData("Spanish", "es")]
    [InlineData("Spanish; Castilian", "es")]
    [InlineData("Haitian", "ht")]
    [InlineData("Haitian Creole", "ht")]
    [InlineData("Pashto", "ps")]
    [InlineData("Pushto; Pashto", "ps")]
    [InlineData("Kyrgyz", "ky")]
    [InlineData("Bokmål, Norwegian", "nb")]
    [InlineData("Ndebele, South", "nr")]
    [InlineData("Ndebele, North", "nd")]
    [InlineData("Ndebele", "")]
    [InlineData("Greek, Modern (1453-)", "")]
    public void GetTwoLetterCodeFromEnglishName_MatchesAliasesWithoutSplittingCommas(string englishName, string expected)
    {
        Assert.Equal(expected, Iso639Dash2LanguageCode.GetTwoLetterCodeFromEnglishName(englishName));
    }

    [Fact]
    public void Spanish_gets_its_three_letter_code_from_the_plain_name()
    {
        var twoLetter = Iso639Dash2LanguageCode.GetTwoLetterCodeFromEnglishName("Spanish");

        Assert.Equal("spa", Iso639Dash2LanguageCode.GetThreeLetterCodeFromTwoLetterCode(twoLetter));
    }
}
