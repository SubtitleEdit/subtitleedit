using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.SpellCheck;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Ocr;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace UITests.Features.SpellCheck;

public class SpellCheckUserListsTests : TestWithFreshSettings
{
    private readonly string _originalDataDirectory = Configuration.DataDirectory;
    private readonly Func<string> _originalFolder = SpellCheckConfig.DictionariesFolder;
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory();

    public SpellCheckUserListsTests()
    {
        Configuration.DataDirectory = _temp.FullName;
        Directory.CreateDirectory(Configuration.DictionariesDirectory);
        SpellCheckConfig.DictionariesFolder = () => Configuration.DictionariesDirectory;
    }

    protected override void CleanUp()
    {
        Configuration.DataDirectory = _originalDataDirectory;
        SpellCheckConfig.DictionariesFolder = _originalFolder;
        _temp.Delete(true);
    }

    private sealed class FakeWord : IWordSpellChecker
    {
        public WordSpellCheckLanguage? CurrentLanguage { get; set; }
        public List<WordSpellCheckLanguage> GetInstalledLanguages() =>
            [new("Engels (Verenigde Staten)", 1033), new("Nederlands (Nederland)", 1043)];
        public bool Initialize() => true;
        public bool DoSpell(string word) => false;
        public List<string> GetSuggestions(string word) => [];
    }

    private static async Task<SpellCheckViewModel> MakeDialog(SpellCheckManager manager)
    {
        var dialog = new SpellCheckViewModel(manager, new StubWindowService(), new StubFileHelper(), new BluRayHelper(), new OcrImageSourceHolder());
        await dialog.InitializeWordAsync(null);
        return dialog;
    }

    private static bool Accepted(SpellCheckManager manager, string word) =>
        manager.IsWordCorrect(new SpellCheckWord { Text = word }, word);

    [AvaloniaFact]
    public async Task Word_AdditionsFollowLanguageAndSurviveReopening()
    {
        var manager = new SpellCheckManager { WordSpellChecker = new FakeWord() };
        var dialog = await MakeDialog(manager);
        Assert.False(Accepted(manager, "Zorblax"));
        Assert.False(Accepted(manager, "quibblox"));
        dialog.CurrentWord = "Zorblax";
        dialog.AddToNamesListCommand.Execute(null);
        dialog.CurrentWord = "quibblox";
        dialog.AddToUserDictionaryCommand.Execute(null);
        dialog.OnClosingCleanup();

        Assert.True(dialog.WordListsChanged);
        Assert.True(Accepted(manager, "Zorblax"));
        Assert.True(Accepted(manager, "quibblox"));
        Assert.True(File.Exists(Path.Combine(Configuration.DictionariesDirectory, "en_names_user.xml")));
        Assert.True(File.Exists(Path.Combine(Configuration.DictionariesDirectory, "en_US_user.xml")));

        var reopened = new SpellCheckManager { WordSpellChecker = new FakeWord() };
        var next = await MakeDialog(reopened);
        Assert.True(Accepted(reopened, "Zorblax"));
        Assert.True(Accepted(reopened, "quibblox"));
        next.SelectedDictionary = next.Dictionaries[1];
        next.OnDictionaryChanged();
        Assert.False(Accepted(reopened, "Zorblax"));
        Assert.False(Accepted(reopened, "quibblox"));
        next.SelectedDictionary = next.Dictionaries[0];
        next.OnDictionaryChanged();
        Assert.True(Accepted(reopened, "Zorblax"));
        Assert.True(Accepted(reopened, "quibblox"));
        next.OnClosingCleanup();
    }

    [AvaloniaFact]
    public async Task RejectedName_DoesNotRecordAnAdditionOrUndo()
    {
        var manager = new SpellCheckManager { WordSpellChecker = new FakeWord() };
        var dialog = await MakeDialog(manager);
        dialog.CurrentWord = "123";
        dialog.AddToNamesListCommand.Execute(null);
        dialog.OnClosingCleanup();
        Assert.False(dialog.WordListsChanged);
        Assert.False(dialog.UndoCommand.CanExecute(null));
        Assert.Equal(0, manager.NoOfNames);
    }

    [AvaloniaFact]
    public async Task FailedSave_DoesNotAcceptWordOrRecordUndo()
    {
        var manager = new SpellCheckManager { WordSpellChecker = new FakeWord() };
        var dialog = await MakeDialog(manager);
        // A directory in place of the file prevents a write even when running as root.
        Directory.CreateDirectory(Path.Combine(Configuration.DictionariesDirectory, "en_US_user.xml"));
        dialog.CurrentWord = "quibblox";
        dialog.AddToUserDictionaryCommand.Execute(null);
        dialog.OnClosingCleanup();
        Assert.False(Accepted(manager, "quibblox"));
        Assert.False(dialog.WordListsChanged);
        Assert.False(dialog.UndoCommand.CanExecute(null));
        Assert.Equal(0, manager.NoOfAddedWords);
    }

    [Fact]
    public void Undo_UsesExistingNeutralDictionaryAndKeepsPreviousPhrase()
    {
        var folder = Configuration.DictionariesDirectory;
        File.WriteAllText(Path.Combine(folder, "en_user.xml"), "<words><word>old phrase</word></words>");
        var manager = new SpellCheckManager { WordSpellChecker = new FakeWord() };
        manager.SetWordLanguage(new WordSpellCheckLanguage("English", 1033));
        Assert.False(manager.AdToUserDictionary("old phrase"));
        Assert.True(manager.AdToUserDictionary("quibblox"));
        manager.RemoveFromUserDictionary("quibblox");
        manager.ReloadWordLists();

        Assert.False(Accepted(manager, "quibblox"));
        Assert.False(File.Exists(Path.Combine(folder, "en_US_user.xml")));
        Assert.Contains("old phrase", File.ReadAllText(Path.Combine(folder, "en_user.xml")));
    }

    [Fact]
    public void LiveCheck_ReloadsDialogAdditionsAndPreservesIgnoreAll()
    {
        var file = Path.Combine(Configuration.DictionariesDirectory, "en_US.dic");
        File.WriteAllText(file, "1\nhello\n");
        File.WriteAllText(Path.ChangeExtension(file, ".aff"), "SET UTF-8\n");
        var live = new SpellCheckManager();
        var dialog = new SpellCheckManager();
        Assert.True(live.Initialize(file, "en"));
        Assert.True(dialog.Initialize(file, "en"));
        live.AddIgnoreWord("blorfle");
        Assert.False(Accepted(live, "Zorblax"));
        Assert.False(Accepted(live, "quibblox"));
        Assert.True(dialog.AddToNames("Zorblax"));
        Assert.True(dialog.AdToUserDictionary("quibblox"));

        live.ReloadWordLists();

        Assert.True(Accepted(live, "Zorblax"));
        Assert.True(Accepted(live, "quibblox"));
        Assert.True(Accepted(live, "blorfle"));
        Assert.False(Accepted(dialog, "blorfle"));
    }
}
