using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Features.Video.RemoveSwearWords;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;

namespace UITests.Features.Video.RemoveSwearWords;

public class RemoveSwearWordsViewModelTests
{
    private static readonly SwearWord Hell = new("hell", "heck", true);
    private static readonly SwearWord Bastard = new("bastard", "rascal", false);

    private static RemoveSwearWordsViewModel Make() => new(new StubWindowService(), new StubFileHelper());

    [Theory]
    [InlineData("", "fao", "fo")]
    [InlineData("", "FO", "fo")]
    [InlineData("", "isl", "is")]
    [InlineData("", "nor", "no")]
    [InlineData("", "eng", "")]
    [InlineData("", "und", "")]
    [InlineData("da", "fao", "da")]
    [InlineData("fo", "", "fo")]
    public void SpeechLanguage_UsesTrackTagsForLanguagesOutsideParakeetInAutoMode(string selected, string track, string expected)
    {
        Assert.Equal(expected, RemoveSwearWordsViewModel.SpeechLanguage(selected, track));
    }

    [AvaloniaTheory]
    [InlineData("fo", "omniasr", "fao_Latn")]
    [InlineData("is", "omniasr", "isl_Latn")]
    [InlineData("no", "omniasr", "nob_Latn")]
    [InlineData("da", "parakeet", "da")]
    [InlineData("", "parakeet", "auto")]
    public void PickTranscription_SelectsASupportedModelAndLanguage(string code, string backend, string expected)
    {
        using var vm = Make();
        var (engine, model, language) = vm.PickTranscription(code);
        Assert.Equal(backend, engine.BackendName);
        Assert.Equal(expected, language);
        Assert.Contains(engine.Languages, p => p.Code == language);
        Assert.Contains(engine.Models, p => p.Name == model.Name);
    }

    [AvaloniaFact]
    public void FoundItems_KeepWhatTheUserDidWhenTheListIsLookedUpAgain()
    {
        var words = SwearWordListTests.Words("What the hell. You bastard!");
        using var vm = Make();
        vm.SetFoundItems(words, new List<SwearWordHit> { new(4, 1, Bastard) });
        vm.Items[0].Action = SwearWordAction.Beep;
        vm.Items[0].IsSelected = false;

        vm.SetFoundItems(words, new List<SwearWordHit> { new(2, 1, Hell), new(4, 1, Bastard) });

        Assert.Equal(new[] { "hell", "bastard" }, vm.Items.Select(p => p.Word));
        Assert.Equal(SwearWordAction.Beep, vm.Items[1].Action);
        Assert.False(vm.Items[1].IsSelected);
        Assert.Same(vm.Items[1], vm.SelectedItem);
        Assert.Equal(("What the ", "."), (vm.Items[0].SentenceBefore, vm.Items[0].SentenceAfter));
        Assert.True(vm.HasSelection);
    }

    [AvaloniaFact]
    public void StartEarlier_LeavesWordsMovedByHandAlone()
    {
        using var vm = Make();
        vm.StartEarlierMilliseconds = 0;
        vm.SetFoundItems(SwearWordListTests.Words("What the hell. You bastard!"), new List<SwearWordHit> { new(2, 1, Hell), new(4, 1, Bastard) });
        vm.Items[1].IsMovedByHand = true;

        vm.StartEarlierMilliseconds = 100;

        Assert.Equal(1.9, vm.Items[0].StartSeconds, 3);
        Assert.Equal(4.0, vm.Items[1].StartSeconds, 3);
    }

    [AvaloniaFact]
    public void FoundItems_TakeAnEditedListReplacementUnlessTheUserWroteAnother()
    {
        var words = SwearWordListTests.Words("What the hell's that. You bastard!");
        using var vm = Make();
        vm.SetFoundItems(words, new List<SwearWordHit> { new(2, 1, Hell), new(5, 1, Bastard) });
        Assert.Equal("heck's", vm.Items[0].Replacement);
        vm.Items[1].Replacement = "scamp";

        vm.SetFoundItems(words, new List<SwearWordHit> { new(2, 1, Hell with { Replacement = "devil" }), new(5, 1, Bastard with { Replacement = "rogue" }) });

        Assert.Equal(new[] { "devil's", "scamp" }, vm.Items.Select(p => p.Replacement));
    }

    [AvaloniaFact]
    public void Dispose_BeforeTheEnginesAreLoaded_KeepsTheSavedOne()
    {
        var settings = Nikse.SubtitleEdit.Logic.Config.Se.Settings.Video.RemoveSwearWords;
        var saved = settings.VoiceEngine;
        try
        {
            settings.VoiceEngine = "Some engine";
            Make().Dispose();
            Assert.Equal("Some engine", settings.VoiceEngine);
        }
        finally
        {
            settings.VoiceEngine = saved;
        }
    }

    [AvaloniaFact]
    public void Window_OpensAndCloses()
    {
        var vm = Make();
        vm.Initialize(Path.Combine(Path.GetTempPath(), "no-such-video.mp4"), -1, null);
        var window = new RemoveSwearWordsWindow(vm);
        window.Show();
        vm.SetFoundItems(SwearWordListTests.Words("What the hell."), new List<SwearWordHit> { new(2, 1, Hell) });

        Assert.True(vm.HasSelectedItem);
        window.Close();
    }

    [Theory]
    [InlineData("en", "English")]
    [InlineData("de", "German")]
    public void FindLanguage_KnowsCodesAndEnglishNames(string code, string name)
    {
        var engine = new CosyVoice3CrispAsr();

        Assert.Equal(name, SwearWordVoiceCloner.FindLanguage(new[] { new TtsLanguage("x", "Other"), new TtsLanguage("y", name) }, code, engine)!.Code);
        Assert.Equal(code, SwearWordVoiceCloner.FindLanguage(new[] { new TtsLanguage("y", code) }, code, engine)!.Code);
        Assert.Null(SwearWordVoiceCloner.FindLanguage(Array.Empty<TtsLanguage>(), code, engine));
        Assert.Throws<InvalidOperationException>(() => SwearWordVoiceCloner.FindLanguage(new[] { new TtsLanguage("x", "Other") }, code, engine));
    }
}
