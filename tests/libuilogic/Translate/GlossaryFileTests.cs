using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;

namespace LibUiLogicTests.Translate;

/// <summary>Glossary import/export for the advanced translate engines (#17282).</summary>
public class GlossaryFileTests
{
    private static readonly List<KeyValuePair<string, string>> Terms = new()
    {
        new("Winterfell", "Vinterfell"),
        new("Night's Watch", "Nattevagten"),
        new("Hand of the King, the", "Kongens Hånd, den"),
        new("say \"hi\"", "sig \"hej\""),
    };

    [Fact]
    public void Tsv_SkipsHeaderRow()
    {
        var pairs = GlossaryFile.Parse("Source\tTarget\nWinterfell\tVinterfell\r\nNight's Watch\tNattevagten\n\n", GlossaryFile.Format.Tsv);

        Assert.Equal(2, pairs.Count);
        Assert.Equal("Winterfell", pairs[0].Key);
        Assert.Equal("Nattevagten", pairs[1].Value);
    }

    [Fact]
    public void Tsv_LanguageHeader_PicksColumns()
    {
        var text = "en\tde\tda\nhouse\tHaus\thus\ncar\tAuto\tbil\n";

        var pairs = GlossaryFile.Parse(text, GlossaryFile.Format.Tsv, "en", "da");

        Assert.Equal(new KeyValuePair<string, string>("house", "hus"), pairs[0]);
        Assert.Equal(new KeyValuePair<string, string>("car", "bil"), pairs[1]);
    }

    [Fact]
    public void Tsv_ShortWordsInFirstRow_AreTermsWhenLanguagesDoNotMatch()
    {
        var pairs = GlossaryFile.Parse("no\tnej\nyes\tja\n", GlossaryFile.Format.Tsv, "en", "da");

        Assert.Equal(2, pairs.Count);
        Assert.Equal("no", pairs[0].Key);
    }

    [Fact]
    public void Csv_QuotedFieldsAndSemicolons()
    {
        var comma = GlossaryFile.Parse("\"Hand of the King, the\",\"Kongens Hånd, den\"\n\"say \"\"hi\"\"\",sig hej\n", GlossaryFile.Format.Csv);
        Assert.Equal("Hand of the King, the", comma[0].Key);
        Assert.Equal("Kongens Hånd, den", comma[0].Value);
        Assert.Equal("say \"hi\"", comma[1].Key);

        var semicolon = GlossaryFile.Parse("Term;Translation\nWinterfell;Vinterfell\n", GlossaryFile.Format.Csv);
        Assert.Single(semicolon);
        Assert.Equal("Vinterfell", semicolon[0].Value);
    }

    [Fact]
    public void Tbx2_ReadsChosenLanguages()
    {
        const string tbx = """
            <?xml version="1.0" encoding="UTF-8"?>
            <martif type="TBX" xml:lang="en">
              <text><body>
                <termEntry id="1">
                  <langSet xml:lang="en-US"><tig><term>house</term></tig></langSet>
                  <langSet xml:lang="de-DE"><tig><term>Haus</term></tig></langSet>
                  <langSet xml:lang="da-DK"><ntig><termGrp><term>hus</term></termGrp></ntig></langSet>
                </termEntry>
                <termEntry id="2">
                  <langSet xml:lang="en-US"><tig><term>car</term></tig></langSet>
                  <langSet xml:lang="de-DE"><tig><term>Auto</term></tig></langSet>
                </termEntry>
              </body></text>
            </martif>
            """;

        var danish = GlossaryFile.Parse(tbx, GlossaryFile.Format.Tbx, "en", "da");
        Assert.Single(danish);
        Assert.Equal(new KeyValuePair<string, string>("house", "hus"), danish[0]);

        var firstTwo = GlossaryFile.Parse(tbx, GlossaryFile.Format.Tbx);
        Assert.Equal(2, firstTwo.Count);
        Assert.Equal("Auto", firstTwo[1].Value);
    }

    [Fact]
    public void Tbx3_ConceptEntries()
    {
        const string tbx = """
            <tbx type="TBX-Core" style="dca" xml:lang="en" xmlns="urn:iso:std:iso:30042:ed-2">
              <text><body>
                <conceptEntry id="c1">
                  <langSec xml:lang="en"><termSec><term>sword</term></termSec></langSec>
                  <langSec xml:lang="fr"><termSec><term>épée</term></termSec></langSec>
                </conceptEntry>
              </body></text>
            </tbx>
            """;

        var pairs = GlossaryFile.Parse(tbx, GlossaryFile.Format.Tbx, "auto", "fr");

        Assert.Equal(new KeyValuePair<string, string>("sword", "épée"), Assert.Single(pairs));
    }

    [Theory]
    [InlineData(GlossaryFile.Format.Tsv)]
    [InlineData(GlossaryFile.Format.Csv)]
    [InlineData(GlossaryFile.Format.Tbx)]
    public void RoundTrip(GlossaryFile.Format format)
    {
        var text = GlossaryFile.ToText(Terms, format, "en", "da");

        Assert.Equal(Terms, GlossaryFile.Parse(text, format, "en", "da"));
    }

    public static TheoryData<GlossaryFile.Format, string, string> AwkwardFirstTerms()
    {
        var data = new TheoryData<GlossaryFile.Format, string, string>();
        foreach (var format in Enum.GetValues<GlossaryFile.Format>())
        {
            data.Add(format, "salt; pepper; oil", "salt; peber; olie"); // more ";" than "," in the first row
            data.Add(format, "\"a;b;c\"; d", "x");
            data.Add(format, "#MeToo", "#MeToo");
            data.Add(format, "original", "original"); // looks like a header row
            data.Add(format, "no", "is"); // looks like a row of language codes
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AwkwardFirstTerms))]
    public void RoundTrip_AwkwardFirstTerm(GlossaryFile.Format format, string source, string target)
    {
        var terms = new List<KeyValuePair<string, string>> { new(source, target), new("Ned", "Ned") };

        var text = GlossaryFile.ToText(terms, format, "en", "da");

        Assert.Equal(terms, GlossaryFile.Parse(text, format, "en", "da"));
        if (format != GlossaryFile.Format.Tbx)
        {
            Assert.Equal(terms, GlossaryFile.Parse(text, format));
        }
    }

    [Theory]
    [InlineData("a;b,c;d", ';')]
    [InlineData("a,b\nc;d;e", ',')]
    [InlineData("\"a;b;c\",d", ',')]
    [InlineData("\"a,b,c\";d", ';')]
    [InlineData("\"a \"\"b;c;d\"\"\",e", ',')]
    [InlineData("\"a\r\nb;c\",d", ',')]
    [InlineData("5\" pipe;5\" tube", ';')]
    public void DetectCsvSeparator_IgnoresQuotedText(string text, char expected)
    {
        Assert.Equal(expected, GlossaryFile.DetectCsvSeparator(text));
    }

    [Fact]
    public void Table_SkipsCommentRowsButKeepsHashtags()
    {
        var pairs = GlossaryFile.Parse("# Characters, main cast\nNed,Ned\n#MeToo,#MeToo\n#,x\n", GlossaryFile.Format.Csv);

        Assert.Equal(new[] { "Ned", "#MeToo" }, pairs.Select(p => p.Key));
    }

    [Fact]
    public void Text_RoundTrip()
    {
        var text = GlossaryFile.ToText(Terms, GlossaryFile.Format.Text);

        Assert.Equal(Terms, GlossaryFile.Parse(text, GlossaryFile.Format.Text));
    }

    [Fact]
    public void ReadFile_DetectsFormatFromExtension()
    {
        var folder = Directory.CreateTempSubdirectory("se-glossary-").FullName;
        try
        {
            foreach (var (format, extension) in GlossaryFile.Extensions)
            {
                var fileName = Path.Combine(folder, "glossary" + extension);
                GlossaryFile.Write(fileName, Terms, format, "en", "da");

                Assert.Equal(Terms, GlossaryFile.Read(fileName, "en", "da"));
            }
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void Merge_ImportedTermReplacesSameTerm()
    {
        var merged = GlossaryFile.Merge(
            new[] { new KeyValuePair<string, string>("Winterfell", "Vinterborg"), new KeyValuePair<string, string>("Ned", "Ned") },
            new[] { new KeyValuePair<string, string>("winterfell", "Vinterfell") });

        Assert.Equal(2, merged.Count);
        Assert.Equal("Vinterfell", merged[0].Value);
    }

    [Fact]
    public void GlossaryBox_AcceptsTabs()
    {
        var pairs = LlamaCppAdvancedProtocol.ParseGlossary("Winterfell\tVinterfell\nNed = Ned");

        Assert.Equal(2, pairs.Count);
        Assert.Equal("Vinterfell", pairs[0].Value);
    }
}
