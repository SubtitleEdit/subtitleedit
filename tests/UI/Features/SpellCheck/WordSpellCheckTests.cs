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

    [Fact]
    public void PartialLanguageListIsNotCached()
    {
        var french = new FakeWord { Unavailable = true, NameLocal = "French", ID = 1036 };
        var app = new FakeWord { ExtraLanguage = french };
        using var checker = new WordSpellCheck(app);

        Assert.Single(checker.GetInstalledLanguages());
        french.Unavailable = false;
        Assert.Equal(2, checker.GetInstalledLanguages().Count);
        Assert.Equal(2, checker.LanguageLookups);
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

        public FakeWord? ExtraLanguage { get; init; }
        public FakeWord[] Languages
        {
            get
            {
                LanguageLookups++;
                if (Unavailable)
                {
                    throw new InvalidOperationException();
                }

                return ExtraLanguage == null ? [this] : [this, ExtraLanguage];
            }
        }

        public object ActiveSpellingDictionary => Unavailable ? throw new InvalidOperationException() : this;
        public string NameLocal { get; init; } = "English";
        public int ID { get; init; } = 1033;
        public void Close(bool save) { }
        public void Quit() { }
    }
}
