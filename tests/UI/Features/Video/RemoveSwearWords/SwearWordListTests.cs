using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;

namespace UITests.Features.Video.RemoveSwearWords;

public class SwearWordListTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "se-swear-list-" + Guid.NewGuid());

    public SwearWordListTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, true);

    private static string GetShippedFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "Dictionaries", "en_SwearWords.xml")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder.FullName, "Dictionaries");
    }

    internal static List<SpeechToTextCheck.HeardWord> Words(string text) => text.Split(' ')
        .Select((word, i) => new SpeechToTextCheck.HeardWord(word, i, i + 0.8)).ToList();

    private static List<string> Find(string text, IEnumerable<SwearWord> list, bool includeMild = false) =>
        new SwearWordMatcher(list, includeMild).Find(Words(text)).Select(p => $"{p.FirstIndex}+{p.Count}:{p.Word.Replacement}").ToList();

    [Fact]
    public void Find_PrefersPhrasesThenExactWordsThenWildcards()
    {
        SwearWord[] list = { new("fuck*", "a", false), new("fucking", "b", false), new("what the fuck", "c", false) };

        Assert.Equal(new[] { "0+3:c", "4+1:b", "5+1:a" }, Find("What the fuck, you FUCKING fucker!", list));
    }

    [Fact]
    public void Find_MildWordsOnlyWhenAskedFor()
    {
        SwearWord[] list = { new("damn", "darn", true) };

        Assert.Empty(Find("Damn it", list));
        Assert.Single(Find("Damn it", list, includeMild: true));
    }

    [Fact]
    public void Find_SeesTheWordAfterAnElision()
    {
        Assert.Single(Find("Espèce d\u2019enculé !", new SwearWord[] { new("enculé", "crétin", false) }));
    }

    [Theory]
    [InlineData("The shit's broken", 1)]
    [InlineData("He'll say we'll", 0)] // not "hell"
    public void Find_SeesAPossessive(string text, int expected)
    {
        Assert.Equal(expected, Find(text, new SwearWord[] { new("shit", "crap", false), new("hell", "heck", false) }).Count);
    }

    [Fact]
    public void Load_BrokenUserFile_StillGivesTheShippedList()
    {
        File.WriteAllText(Path.Combine(_folder, "en_SwearWords.xml"), "<SwearWords><Word Text=\"one\" Replacement=\"1\" /></SwearWords>");
        File.WriteAllText(Path.Combine(_folder, "en_SwearWords_User.xml"), "<SwearWords><Word");

        Assert.Equal("one", Assert.Single(SwearWordListFile.Load(_folder, "en")).Text);
    }

    // Ordinary words that hold, or start like, a swear word.
    [Theory]
    [InlineData("en", "The class will assess the bass in Scunthorpe, a cockpit and a shitake with Dickens and Hancock passing")]
    [InlineData("de", "Der Bastardschrift Test in der Hurrikan Schlange mit Kakerlake und Fichte")]
    [InlineData("es", "La computadora y el diputado disputan una reputación con el pollo y el joven")]
    [InlineData("fr", "Je veux connecter la salopette avec la connexion et la dispute du concert en Connecticut")]
    [InlineData("it", "Il cazzuola e la figata con lo scopo di Minchiate")]
    [InlineData("nl", "De kleren en de stikstof van de kloosters met een kantoor en het stiksel")]
    [InlineData("da", "En røver begik røveri mod den mongolske konge med skidtet og skibet")]
    [InlineData("pl", "Kurtka i jesień z chustą oraz pizza i dupleks")]
    [InlineData("ru", "Хулиган и себе хлеб с сукном и бляшка")]
    [InlineData("pt", "O computador e a disputa com cuidado sobre o cupom e a fofoca")]
    public void ShippedList_LeavesOrdinaryWordsAlone(string language, string text)
    {
        var list = SwearWordListFile.LoadShipped(GetShippedFolder(), language);

        Assert.Empty(new SwearWordMatcher(list, includeMild: true).Find(Words(text)).Select(p => p.Word.Text));
    }

    [Theory]
    [InlineData("en", "Oh shit, what the fuck you asshole", 3)]
    [InlineData("de", "Scheiße, du Arschloch", 2)]
    [InlineData("es", "¡Joder, qué cabrón!", 2)]
    [InlineData("fr", "Putain, quel connard", 2)]
    [InlineData("it", "Che cazzo, stronzo", 2)]
    [InlineData("nl", "Godverdomme klootzak", 2)]
    [InlineData("da", "Luk røven, din idiot", 1)]
    [InlineData("pl", "Kurwa, spierdalaj", 2)]
    [InlineData("ru", "Блядь, пошёл нахуй", 2)]
    [InlineData("pt", "Porra, que merda", 2)]
    [InlineData("bg", "Мамка му!", 1)]
    [InlineData("cs", "Jdi do prdele!", 1)]
    [InlineData("el", "Άντε γαμήσου!", 1)]
    [InlineData("et", "Mine persse!", 1)]
    [InlineData("fi", "Mitä vittua?", 1)]
    [InlineData("fo", "Hvat fanin er hetta?", 1)]
    [InlineData("hr", "Jebi se!", 1)]
    [InlineData("hu", "Mi a fasz?", 1)]
    [InlineData("is", "Farðu til helvítis!", 1)]
    [InlineData("lt", "Eik šikt!", 1)]
    [InlineData("lv", "Ej dirst!", 1)]
    [InlineData("mt", "F’għoxx ommok!", 1)]
    [InlineData("no", "Hva faen, din drittsekk!", 2)]
    [InlineData("ro", "Du-te dracului!", 1)]
    [InlineData("sk", "Choď do riti!", 1)]
    [InlineData("sl", "Pojdi v rit!", 1)]
    [InlineData("sv", "Vad fan, din skitstövel!", 2)]
    [InlineData("uk", "Якого хуя?", 1)]
    public void ShippedList_FindsSwearWords(string language, string text, int expected)
    {
        var list = SwearWordListFile.LoadShipped(GetShippedFolder(), language);

        Assert.Equal(expected, new SwearWordMatcher(list, includeMild: false).Find(Words(text)).Count);
    }

    [Fact]
    public void ShippedLists_AllWordsHaveAReplacementThatIsNoSwearWord()
    {
        var folder = GetShippedFolder();
        var languages = SwearWordListFile.GetLanguages(folder);

        Assert.Equal(new[]
        {
            "bg", "cs", "da", "de", "el", "en", "es", "et", "fi", "fo", "fr", "hr", "hu", "is",
            "it", "lt", "lv", "mt", "nl", "no", "pl", "pt", "ro", "ru", "sk", "sl", "sv", "uk",
        }, languages);
        foreach (var language in languages)
        {
            var list = SwearWordListFile.LoadShipped(folder, language);
            var matcher = new SwearWordMatcher(list, includeMild: true);
            Assert.True(list.Count > 40);
            Assert.All(list, p => Assert.NotEmpty(p.Replacement));
            Assert.All(list, p => Assert.Empty(matcher.Find(Words(p.Replacement))));
        }
    }

    [Fact]
    public void Save_KeepsOnlyTheUsersChanges()
    {
        var shipped = Path.Combine(_folder, "en_SwearWords.xml");
        File.WriteAllText(shipped, "<SwearWords><Word Text=\"one\" Replacement=\"1\" /><Word Text=\"two\" Replacement=\"2\" Mild=\"true\" /><Word Text=\"three\" Replacement=\"3\" /></SwearWords>");
        var list = SwearWordListFile.Load(_folder, "en");

        list.RemoveAll(p => p.Text == "one");
        list[0] = list[0] with { Replacement = "II" };
        list.Add(new SwearWord(" Four ", "4", false));
        SwearWordListFile.Save(_folder, "en", list);

        // An upgrade adds a word to the shipped list.
        File.WriteAllText(shipped, File.ReadAllText(shipped).Replace("</SwearWords>", "<Word Text=\"five\" Replacement=\"5\" /></SwearWords>"));
        Assert.Equal(
            new SwearWord[] { new("two", "II", true), new("three", "3", false), new("five", "5", false), new("four", "4", false) },
            SwearWordListFile.Load(_folder, "en"));

        SwearWordListFile.Save(_folder, "en", SwearWordListFile.LoadShipped(_folder, "en"));
        Assert.Equal(new[] { shipped }, Directory.GetFiles(_folder));
    }

    [Fact]
    public void ListWindow_KeepsTheEditsOfEveryLanguageUntilOk()
    {
        var vm = new SwearWordListViewModel(_folder);
        vm.Initialize("sv");
        vm.AddCommand.Execute(null);
        vm.SelectedWord!.Text = "jävla";
        vm.SelectedWord.Replacement = "väldigt";
        vm.SelectedLanguage = vm.Languages.First(p => p.Code == "fi");
        Assert.Empty(vm.Words);
        Assert.Empty(Directory.GetFiles(_folder));

        vm.OkCommand.Execute(null);

        Assert.True(vm.OkPressed);
        Assert.Equal(new[] { "sv" }, SwearWordListFile.GetLanguages(_folder));
        Assert.Equal(new SwearWord("jävla", "väldigt", false), Assert.Single(SwearWordListFile.Load(_folder, "sv")));
    }
}
