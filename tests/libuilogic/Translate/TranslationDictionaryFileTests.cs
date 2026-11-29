using Nikse.SubtitleEdit.UiLogic.Translate;
using Entry = Nikse.SubtitleEdit.UiLogic.Translate.TranslationPostProcessDictionary.Entry;
using Rule = Nikse.SubtitleEdit.UiLogic.Translate.TranslationPostProcessDictionary.Rule;

namespace LibUiLogicTests.Translate;

/// <summary>Import/export of the post-processing dictionary (#17282).</summary>
public class TranslationDictionaryFileTests
{
    private static readonly Entry[] Rules =
    {
        new("en", "Break a leg!", "Brødet på benet!", new Rule("Held og lykke!", Array.Empty<string>(), null)),
        new("en", "I'm sorry.", "Det gør mig ondt.", new Rule(null, new[] { "Undskyld.", "Undskyld?" }, "Sympathy or apology, \"check\".")),
        new("de", "Hals- und Beinbruch!", "Hals og benbrud!", new Rule("Held og lykke!", Array.Empty<string>(), "Idiom; keep it short")),
    };

    [Theory]
    [InlineData(TranslationDictionaryFile.Format.Json)]
    [InlineData(TranslationDictionaryFile.Format.Tsv)]
    [InlineData(TranslationDictionaryFile.Format.Csv)]
    public void RoundTrip_ThroughFile(TranslationDictionaryFile.Format format)
    {
        var folder = Directory.CreateTempSubdirectory("se-dictionary-").FullName;
        try
        {
            var fileName = Path.Combine(folder, "rules." + format.ToString().ToLowerInvariant());
            TranslationDictionaryFile.Write(fileName, "da", Rules, format);

            var result = TranslationDictionaryFile.Read(fileName, "fr");

            Assert.Equal(format == TranslationDictionaryFile.Format.Json ? "da" : null, result.Target);
            Assert.Equal(Rules.Length, result.Entries.Count);
            for (var i = 0; i < Rules.Length; i++)
            {
                AssertSame(Rules[i], result.Entries[i]);
            }
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Tsv_WithoutHeader_UsesDefaultLanguageAndColumnOrder()
    {
        var result = TranslationDictionaryFile.Parse("Good night.\tGod nat.\tGodnat.\nSee you.\tSe dig.\tVi ses.\tCasual\n",
            TranslationDictionaryFile.Format.Tsv, "en");

        Assert.Equal(2, result.Entries.Count);
        Assert.All(result.Entries, e => Assert.Equal("en", e.SourceLanguage));
        Assert.Equal("Godnat.", result.Entries[0].Rule.Replacement);
        Assert.Equal("Casual", result.Entries[1].Rule.Note);
    }

    [Fact]
    public void Csv_HeaderInAnyOrder_WithSemicolons()
    {
        var text = "Replacement;Engine translation;Source;Source language\nGodnat.;God nat.;Good night.;en_GB\n";

        var entry = Assert.Single(TranslationDictionaryFile.Parse(text, TranslationDictionaryFile.Format.Csv, "de").Entries);

        Assert.Equal("en-GB", entry.SourceLanguage);
        Assert.Equal("Good night.", entry.Source);
        Assert.Equal("God nat.", entry.Draft);
        Assert.Equal("Godnat.", entry.Rule.Replacement);
    }

    [Fact]
    public void ImportedRules_AreValidatedOneByOne()
    {
        var ok = new Entry("en", "Good night.", "God nat.", new Rule("Godnat.", Array.Empty<string>(), null));
        var sameLanguage = ok with { SourceLanguage = "da" };
        var markup = ok with { Rule = new Rule("<i>Godnat.</i>", Array.Empty<string>(), null) };

        Assert.Null(TranslationPostProcessDictionary.GetError("da", ok));
        Assert.NotNull(TranslationPostProcessDictionary.GetError("da", sameLanguage));
        Assert.NotNull(TranslationPostProcessDictionary.GetError("da", markup));
    }

    [Fact]
    public void Merge_ReplacesSameKey()
    {
        var updated = Rules[0] with { Rule = new Rule("Knæk og bræk!", Array.Empty<string>(), null) };

        var merged = TranslationDictionaryFile.Merge(Rules, new[] { updated });

        Assert.Equal(Rules.Length, merged.Count);
        Assert.Equal("Knæk og bræk!", merged[0].Rule.Replacement);
    }

    [Fact]
    public void BundledDictionary_ExportsAndReimports()
    {
        var rules = TranslationPostProcessDictionary.Read("da");
        using var stream = new MemoryStream();
        TranslationPostProcessDictionary.WriteJson(stream, "da", rules);
        stream.Position = 0;

        var (target, entries) = TranslationPostProcessDictionary.ReadJson(stream);

        Assert.Equal("da", target);
        Assert.Equal(rules.Count, entries.Count);
        Assert.All(entries, e => Assert.Null(TranslationPostProcessDictionary.GetError("da", e)));
    }

    private static void AssertSame(Entry expected, Entry actual)
    {
        Assert.Equal(expected.SourceLanguage, actual.SourceLanguage);
        Assert.Equal(expected.Source, actual.Source);
        Assert.Equal(expected.Draft, actual.Draft);
        Assert.Equal(expected.Rule.Replacement, actual.Rule.Replacement);
        Assert.Equal(expected.Rule.Suggestions, actual.Rule.Suggestions);
        Assert.Equal(expected.Rule.Note, actual.Rule.Note);
    }
}
