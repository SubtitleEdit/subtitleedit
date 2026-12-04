using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace LibUiLogicTests.SpellCheck;

/// <summary>
/// The Italian dictionary builds elisions with the straight apostrophe ("PFX T 0 l'") and has no
/// "ICONV ’ '" line, so "dell’artista" written with U+2019 was flagged while "dell'artista" was
/// correct (#17405).
/// </summary>
public class TypographicApostropheTests
{
    private static void WithItalianChecker(Action<SpellChecker> test)
    {
        var folder = Path.Combine(Path.GetTempPath(), "se-hunspell-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var dic = Path.Combine(folder, "it_IT.dic");
            File.WriteAllText(dic, "2\nartista/T\naltra\n");
            File.WriteAllText(Path.Combine(folder, "it_IT.aff"),
                "SET UTF-8\n" +
                "TRY aioertnsclmdpgubzfvh'\n" +
                "PFX T Y 2\n" +
                "PFX T 0 l' [aeiouh]\n" +
                "PFX T 0 dell' [aeiouh]\n");

            var spellChecker = new SpellChecker();
            Assert.True(spellChecker.Initialize(dic, "it"));
            test(spellChecker);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData("l'artista")]
    [InlineData("l’artista")]
    [InlineData("dell'artista")]
    [InlineData("dell’artista")]
    public void ElisionWithEitherApostrophe_IsCorrect(string word)
    {
        WithItalianChecker(spellChecker => Assert.True(spellChecker.DoSpell(word)));
    }

    [Theory]
    [InlineData("dell’artsta")]
    [InlineData("xyz’artista")]
    public void MisspelledWordWithTypographicApostrophe_IsStillWrong(string word)
    {
        WithItalianChecker(spellChecker => Assert.False(spellChecker.DoSpell(word)));
    }

    [Fact]
    public void Suggestions_KeepTypographicApostrophe()
    {
        WithItalianChecker(spellChecker =>
        {
            var suggestions = spellChecker.GetSuggestions("dell’artsta");
            Assert.Contains("dell’artista", suggestions);
            Assert.DoesNotContain("dell'artista", suggestions);
        });
    }
}
