using Nikse.SubtitleEdit.Features.SpellCheck;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace UITests.Features.SpellCheck;

public class WordSpellCheckTests
{
    [Fact]
    public void ReusesBothVerdictsUntilLanguageChanges()
    {
        var app = new FakeWord();
        using var checker = new WordSpellCheck(app) { CurrentLanguage = new("English", 1033) };

        for (var i = 0; i < 10; i++)
        {
            Assert.True(checker.DoSpell("I"));
            Assert.False(checker.DoSpell("i"));
        }

        Assert.Equal(2, app.Checks);
        checker.CurrentLanguage = new("English", 1033);
        Assert.True(checker.DoSpell("I"));
        Assert.Equal(2, app.Checks);

        checker.CurrentLanguage = new("French", 1036);
        Assert.False(checker.DoSpell("I"));
        checker.CurrentLanguage = null;
        Assert.False(checker.DoSpell("I"));
        Assert.Equal(4, app.Checks);
    }

    [Fact]
    public void FailedCheckDoesNotCacheFallback()
    {
        var app = new FakeWord { Unavailable = true };
        using var checker = new WordSpellCheck(app);

        Assert.True(checker.DoSpell("typo"));
        app.Unavailable = false;
        Assert.False(checker.DoSpell("typo"));
    }

    [Fact]
    public void RetriesFailedLanguageLookupAndProtectsCachedList()
    {
        var app = new FakeWord { Unavailable = true };
        using var checker = new WordSpellCheck(app);

        Assert.Empty(checker.GetInstalledLanguages());
        app.Unavailable = false;
        checker.GetInstalledLanguages().Clear();
        Assert.Equal(new WordSpellCheckLanguage("English", 1033), Assert.Single(checker.GetInstalledLanguages()));
        Assert.Equal(2, app.LanguageLookups);
    }

    // Only the members accessed through Word's late-bound automation interface are needed.
    public class FakeWord
    {
        public bool Unavailable { get; set; }
        public int Checks { get; private set; }
        public int LanguageLookups { get; private set; }
        public FakeWord Documents => this;
        public FakeWord Add() => this;
        public FakeWord Content => this;
        public string Text { get; set; } = "";
        public bool NoProofing { get; set; }
        public int LanguageID { get; set; }
        public bool LanguageDetected { get; set; }
        public bool SpellingChecked { get; set; }
        public List<string> SpellingErrors
        {
            get
            {
                Checks++;
                if (Unavailable)
                {
                    throw new InvalidOperationException();
                }

                return LanguageID == 1033 && Text == "I" ? [] : [Text];
            }
        }

        public FakeWord[] Languages
        {
            get
            {
                LanguageLookups++;
                return Unavailable ? throw new InvalidOperationException() : [this];
            }
        }

        public object ActiveSpellingDictionary => this;
        public string NameLocal => "English";
        public int ID => 1033;
        public void Close(bool save) { }
        public void Quit() { }
    }
}
