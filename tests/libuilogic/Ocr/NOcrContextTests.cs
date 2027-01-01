using Nikse.SubtitleEdit.UiLogic.Ocr;
using SkiaSharp;

namespace LibUiLogicTests.Ocr;

public class NOcrContextTests
{
    [Fact]
    public void FragmentedWordAfterJoinedGlyphKeepsLowercaseStroke()
    {
        var stroke = Letter('l', 10);
        NOcrCaseFixer.FixUppercaseWords([new NOcrChar("at"), new NOcrChar(" "), stroke, new NOcrChar(" "), Letter('e', 7), new NOcrChar("*")]);
        Assert.Equal("l", stroke.Text);
    }

    [Theory]
    [InlineData("ry", "I")]
    [InlineData("-", "I")]
    [InlineData("12", "l")]
    public void StandaloneStrokeChecksAdjacentGlyphEdges(string previous, string expected)
    {
        var stroke = Letter('l', 20);
        NOcrCaseFixer.FixUppercaseWords([new NOcrChar(previous), new NOcrChar(" "), stroke, new NOcrChar(" "), new NOcrChar("wa"), Letter('s', 15)]);
        Assert.Equal(expected, stroke.Text);
    }

    [Theory]
    [InlineData(2, false, "[Woman Narrating]")]
    [InlineData(6, false, "[woman Narrating]")]
    [InlineData(2, true, "[woman Narrating]")]
    public void SpeakerInitialUsesLocalHeight(int top, bool manual, string expected)
    {
        var letters = "[woman Narrating]".Select(c => Letter(c, 19)).ToList();
        for (var i = 1; i <= 3; i++)
        {
            var item = letters[i].ImageSplitterItem!;
            item.Baseline = 21;
            item.Top = i == 1 ? top : 6;
        }

        var initial = letters[1].ImageSplitterItem!;
        NOcrCaseFixer.FixUppercaseWords(letters, manual ? new HashSet<ImageSplitterItem2> { initial } : null);
        Assert.Equal(expected, string.Concat(letters.Select(c => c.Text)));
    }

    [Theory]
    [InlineData(5, 19, false, "y")]
    [InlineData(0, 19, false, "Y")]
    [InlineData(4, 15, false, "Y")]
    [InlineData(5, 19, true, "Y")]
    public void LowercaseYRequiresADescender(int top, int height, bool manual, string expected)
    {
        var glyph = Letter('Y', height);
        var item = glyph.ImageSplitterItem!;
        item.Baseline = 19;
        item.Top = top;
        NOcrCaseFixer.FixUppercaseWords([glyph], manual ? new HashSet<ImageSplitterItem2> { item } : null);
        Assert.Equal(expected, glyph.Text);
    }

    [Theory]
    [InlineData("theY", 3)]
    [InlineData("II mondo", 1)]
    [InlineData("lsak", 0)]
    [InlineData("lnspector", 0)]
    [InlineData("shouId", 4)]
    [InlineData("l’m", 0)]
    [InlineData("You’Il", 4)]
    public void ManualStrokeIsPreserved(string input, int index)
    {
        var letters = input.Select(c => Letter(c, 19)).ToList();
        var item = letters[index].ImageSplitterItem!;
        item.Baseline = 19;
        item.Top = input[index] == 'Y' ? 5 : 0;
        NOcrCaseFixer.FixUppercaseWords(letters, new HashSet<ImageSplitterItem2> { item });
        Assert.Equal(input, string.Concat(letters.Select(c => c.Text)));
    }

    [Theory]
    [InlineData("NeW", 23, false, "New")]
    [InlineData("iS that", 23, false, "is that")]
    [InlineData("iS\nthat", 23, false, "iS\nthat")]
    [InlineData("BesideS", 24, false, "Besides")]
    [InlineData("BeCauSe", 23, false, "Because")]
    [InlineData("NeW", 23, true, "NeW")]
    [InlineData("NeW", 32, false, "NeW")]
    [InlineData("NeW", 27, false, "NeW")]
    [InlineData("ABC", 23, false, "ABC")]
    public void ShortCaseTwinsUseLocalXHeight(string input, int height, bool manual, string expected)
    {
        var letters = input.Select(c => Letter(c, c is 'W' or 'S' or 'C' ? height : char.IsUpper(c) ? 32 : 23)).ToList();
        foreach (var glyph in letters)
        {
            var item = glyph.ImageSplitterItem!;
            item.Baseline = 32;
            item.Top = 32 - item.NikseBitmap!.Height;
        }

        var last = letters[^1].ImageSplitterItem!;
        NOcrCaseFixer.FixUppercaseWords(letters, manual ? new HashSet<ImageSplitterItem2> { last } : null);
        Assert.Equal(expected, string.Concat(letters.Select(c => c.Text)));
    }

    [Theory]
    [InlineData("W", 25, 20)]
    [InlineData("č", 53, 38)]
    [InlineData("š", 53, 38)]
    public void InitialCase_UsesTemplateBeforeCapitalHeightIsKnown(string text, int height, int xHeight)
    {
        var fixer = new NOcrCaseFixer();
        var reference = new ImageSplitterItem2(0, 0, new NikseBitmap2(12, xHeight));
        foreach (var letter in new[] { "a", "e", "n" })
        {
            fixer.FixUppercaseLowercaseIssues(reference, new NOcrChar(letter));
        }

        var item = new ImageSplitterItem2(0, 0, new NikseBitmap2(20, height)) { Top = 1 };
        var match = new NOcrChar(text) { Width = 20, Height = height, MarginTop = 1 };
        Assert.Equal(text, fixer.FixUppercaseLowercaseIssues(item, match));
    }

    [Theory]
    [InlineData("lch weiß", "Ich weiß")]
    [InlineData("lk wil", "Ik wil")]
    [InlineData("lls savent", "Ils savent")]
    [InlineData("ll sait", "Il sait")]
    [InlineData("lst das", "Ist das")]
    [InlineData("Von lhnen", "Von Ihnen")]
    [InlineData("lkke", "Ikke")]
    [InlineData("500 lm bulb", "500 lm bulb")]
    [InlineData("II mondo", "Il mondo")]
    [InlineData("- II fait", "- Il fait")]
    [InlineData("Oui. II sait", "Oui. Il sait")]
    [InlineData("World War\nII was", "World War\nII was")]
    [InlineData("Henry\nII was", "Henry\nII was")]
    [InlineData("Oui.\nII sait", "Oui.\nIl sait")]
    [InlineData("Fin\n- II mondo", "Fin\n- Il mondo")]
    [InlineData("Henry II was", "Henry II was")]
    [InlineData("Part II begins", "Part II begins")]
    [InlineData("II MONDO", "II MONDO")]
    [InlineData("III parte", "III parte")]
    [InlineData("II", "II")]
    [InlineData("llegar", "llegar")]
    [InlineData("Atiras-lhe", "Atiras-lhe")]
    [InlineData("shouId taIk", "should talk")]
    [InlineData("TeIl", "Tell")]
    [InlineData("lM", "IM")]
    [InlineData("lsak", "Isak")]
    [InlineData("The lsland", "The Island")]
    [InlineData("lsabelle", "Isabelle")]
    [InlineData("also", "also")]
    [InlineData("lsA", "lsA")]
    [InlineData("lnspector", "Inspector")]
    [InlineData("lmpossible", "Impossible")]
    [InlineData("l'm", "I'm")]
    [InlineData("l’ve", "I’ve")]
    [InlineData("You’Il", "You’ll")]
    [InlineData("l'lI", "I'll")]
    [InlineData("WE'LL", "WE'LL")]
    [InlineData("Part 'II'", "Part 'II'")]
    [InlineData("lt's", "It's")]
    [InlineData("lf", "If")]
    [InlineData("l’esprit", "l’esprit")]
    [InlineData("l'homme", "l'homme")]
    [InlineData("l’idée", "l’idée")]
    [InlineData("l'una", "l'una")]
    [InlineData("l’eau", "l’eau")]
    [InlineData("l'Italia", "l'Italia")]
    [InlineData("Milne", "Milne")]
    [InlineData("Al", "Al")]
    [InlineData("l am", "I am")]
    [InlineData("and l feel", "and I feel")]
    [InlineData("2 l milk", "2 l milk")]
    [InlineData("l'amour", "l'amour")]
    [InlineData("YOSHlKAZU", "YOSHIKAZU")]
    [InlineData("KOyAMA", "KOYAMA")]
    [InlineData("#YczY", "#YczY")]
    [InlineData("Jól", "Jól")]
    [InlineData("AlI", "AlI")]
    [InlineData("ABcde", "ABcde")]
    [InlineData("École", "École")]
    [InlineData("ABCos XYZl", "ABCOS XYZI")]
    public void CapitalsRequireEvidenceWithinTheWord(string input, string expected)
    {
        var letters = input.Select(c => Letter(c, 32)).ToList();
        NOcrCaseFixer.FixUppercaseWords(letters);
        Assert.Equal(expected, string.Concat(letters.Select(c => c.Text)));
    }

    [Theory]
    [InlineData("RoII", 23, false, "Roll")]
    [InlineData("RoII", 32, false, "RoII")]
    [InlineData("pro wI", 23, false, "pro wI")]
    [InlineData("prowI", 23, true, "prowI")]
    [InlineData("prowI", 23, false, "prowl")]
    [InlineData("prowIn", 23, false, "prowIn")]
    public void FinalStrokeRequiresAShortNeighborAndRespectsManualInput(string input, int height, bool manual, string expected)
    {
        var letters = input.Select(c => Letter(c, c is 'w' or 'o' ? height : 32)).ToList();
        var last = letters[^1].ImageSplitterItem!;
        NOcrCaseFixer.FixUppercaseWords(letters, manual ? new HashSet<ImageSplitterItem2> { last } : null);
        Assert.Equal(expected, string.Concat(letters.Select(c => c.Text)));
    }

    [Fact]
    public void CapitalAccentDoesNotDistortTheWordHeight()
    {
        var letters = "SPÉClMEN".Select(c => Letter(c, c == 'É' ? 54 : 43)).ToList();
        NOcrCaseFixer.FixUppercaseWords(letters);
        Assert.Equal("SPÉCIMEN", string.Concat(letters.Select(c => c.Text)));
    }

    [Fact]
    public void ManualEntryProtectsOnlyItsOwnWord()
    {
        var letters = "HCl HCl".Select(c => Letter(c, 32)).ToList();
        var manualEntries = new HashSet<ImageSplitterItem2> { letters[2].ImageSplitterItem! };

        NOcrCaseFixer.FixUppercaseWords(letters, manualEntries);

        Assert.Equal("HCl HCI", string.Concat(letters.Select(c => c.Text)));
    }

    [Fact]
    public void ShortLowercaseLettersStayLowercase()
    {
        var letters = new List<NOcrChar> { Letter('A', 32), Letter('B', 32), Letter('s', 23) };
        NOcrCaseFixer.FixUppercaseWords(letters);
        Assert.Equal("s", letters[2].Text);
    }

    [Theory]
    [InlineData(12, 45, false, "p")]
    [InlineData(12, 45, true, "P")]
    [InlineData(0, 45, false, "P")]
    [InlineData(12, 33, false, "P")]
    public void LowercasePRequiresADescenderAndRespectsManualInput(int top, int height, bool manual, string expected)
    {
        var letters = new List<NOcrChar> { Letter('P', height), Letter('e', 33) };
        var first = letters[0].ImageSplitterItem!;
        first.Top = top;
        letters[1].ImageSplitterItem!.Top = 12;

        NOcrCaseFixer.FixUppercaseWords(letters, manual ? new HashSet<ImageSplitterItem2> { first } : null);

        Assert.Equal(expected, letters[0].Text);
    }

    private static NOcrChar Letter(char c, int height) => new(c.ToString())
    {
        ImageSplitterItem = new ImageSplitterItem2(0, 0, new NikseBitmap2(10, height)),
    };

    [Theory]
    [InlineData("S", 10, 33, 43, "s")]
    [InlineData("U", 12, 30, 42, "u")]
    [InlineData("S", 1, 42, 43, "S")]
    [InlineData("U", 10, 42, 52, "U")]
    public void FirstLine_UsesBaselineBeforeReferenceHeightsAreKnown(string text, int top, int height, int baseline, string expected)
    {
        var item = new ImageSplitterItem2(0, top, new NikseBitmap2(22, height)) { Top = top, Baseline = baseline };
        Assert.Equal(expected, new NOcrCaseFixer().FixUppercaseLowercaseIssues(item, new NOcrChar(text)));
    }

    [Theory]
    [InlineData(9, "c")]
    [InlineData(1, "C")]
    public void LargerFont_UsesExactLowercaseTemplatePositionAfterWarmup(int marginTop, string expected)
    {
        var fixer = new NOcrCaseFixer();
        foreach (var letter in "earHET")
        {
            var height = char.IsUpper(letter) ? 41 : 31;
            fixer.FixUppercaseLowercaseIssues(Letter(letter, height).ImageSplitterItem!, new NOcrChar(letter.ToString()));
        }

        var item = new ImageSplitterItem2(0, 9, new NikseBitmap2(34, 41)) { Top = 9, Baseline = 51 };
        var match = new NOcrChar("c") { Width = 34, Height = 41, MarginTop = marginTop };
        Assert.Equal(expected, fixer.FixUppercaseLowercaseIssues(item, match));
    }

    private static NOcrDb Database() => new(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".nocr"));

    private static NOcrChar Vertical(string text, int size)
    {
        var c = new NOcrChar(text) { Width = size, Height = size };
        c.LinesForeground.Add(new NOcrLine(new OcrPoint(size / 2, size / 2), new OcrPoint(size / 2, size - 1)));
        return c;
    }

    [Theory]
    [InlineData("a", "b", "b")]
    [InlineData("?", "ß", "?")]
    [InlineData("d", "d.", "d")]
    [InlineData("ó", "Ó", "ó")]
    [InlineData("G", "6", "G")]
    public void PreferLessScalingForEquallyGoodLetters(string first, string second, string expected)
    {
        var bitmap = new NikseBitmap2(48, 48);
        for (var y = 22; y < 48; y++)
        {
            bitmap.SetPixel(24, y, SKColors.White);
        }

        var db = Database();
        db.Add(Vertical(second, 36));
        db.Add(Vertical(first, 24));
        Assert.Equal(expected, db.GetMatchSingle(bitmap, 0, true, 25)?.Text);
    }

    [Theory]
    [InlineData(false, "o")]
    [InlineData(true, "ø")]
    public void SlashNeedsCentralInkEvenInMixedText(bool slash, string expected)
    {
        var bitmap = new NikseBitmap2(24, 24);
        for (var y = 0; y < 24; y++)
        {
            bitmap.SetPixel(0, y, SKColors.White);
            if (slash)
            {
                bitmap.SetPixel(23 - y, y, SKColors.White);
            }
        }

        var db = Database();
        foreach (var text in new[] { "o", "ø" })
        {
            var c = new NOcrChar(text) { Width = 22, Height = 22 };
            c.LinesForeground.Add(new NOcrLine(new OcrPoint(0, 0), new OcrPoint(0, 20)));
            db.Add(c);
        }

        foreach (var language in new[] { "en", "da", "fr" })
        {
            db.SetLanguageHint(language);
            Assert.Equal(expected, db.GetMatchSingle(bitmap, 0, true, 25)?.Text);
        }
    }

    [Theory]
    [InlineData("en", 0, "i")]
    [InlineData("it", 0, "i")]
    [InlineData("en", 4, "ì")]
    [InlineData("vi-VN", 4, "ì")]
    [InlineData("en", 1, "i")]
    [InlineData("ita", 1, "ì")]
    public void LanguageOnlyInfluencesAmbiguousGraves(string language, int shift, string expected)
    {
        var bitmap = new NikseBitmap2(24, 24);
        for (var y = 0; y < 5; y++)
        {
            bitmap.SetPixel(9 + shift * y / 4, y, SKColors.White);
        }

        for (var y = 8; y < 24; y++)
        {
            bitmap.SetPixel(12, y, SKColors.White);
        }

        var db = Database();
        var plain = Vertical("i", 22);
        for (var i = 0; i < 7; i++)
        {
            plain.LinesForeground.Add(plain.LinesForeground[0]);
        }

        plain.LinesForeground.Add(new NOcrLine(new OcrPoint(0, 0), new OcrPoint(0, 0)));
        db.Add(plain);
        db.Add(Vertical("ì", 22));
        db.SetLanguageHint(language);
        Assert.Equal(expected, db.GetMatchSingle(bitmap, 0, true, 25)?.Text);
    }
}
