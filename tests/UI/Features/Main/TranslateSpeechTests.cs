using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Translate;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.Engines;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.ReviewSpeech;
using Nikse.SubtitleEdit.Features.Video.TextToSpeech.VoiceCloneConsent;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.Translate;
using System.Reflection;

namespace UITests.Features.Main;

/// <summary>
/// "Translate speech" is three existing windows in a row. The windows are played by a stub that
/// answers the way the user would; what is tested is what the command hands from one to the next.
/// </summary>
public class TranslateSpeechTests : IDisposable
{
    private readonly SeVideoTextToSpeech _savedSettings = Se.Settings.Video.TextToSpeech;
    private readonly string _savedFfmpegPath = Se.Settings.General.FfmpegPath;
    private readonly string _videoFileName = Path.GetTempFileName();
    private readonly Dialogs _dialogs = new();
    private Window? _window;

    public TranslateSpeechTests()
    {
        Se.Settings.Video.TextToSpeech = new SeVideoTextToSpeech { Engine = "Piper", Voice = "My voice", GenerateVideoFile = false, RemoveOriginalSpeech = false, CosyVoice3CrispAsrLanguage = "French" };
        Se.Settings.General.FfmpegPath = _videoFileName; // only checked for being there
    }

    public void Dispose()
    {
        _window?.Close();
        Se.Settings.Video.TextToSpeech = _savedSettings;
        Se.Settings.General.FfmpegPath = _savedFfmpegPath;
        File.Delete(_videoFileName);
    }

    private sealed class Dialogs : StubWindowService
    {
        public List<string> Opened { get; } = new();
        public bool CancelTranslation { get; set; }
        public TextToSpeechViewModel? TextToSpeech { get; private set; }

        public override Task<TViewModel> ShowDialogAsync<TWindow, TViewModel>(Window owner, Action<TViewModel>? configureViewModel = null, Action<TWindow>? configureWindow = null)
        {
            var viewModel = Locator.Services.GetRequiredService<TViewModel>();
            configureViewModel?.Invoke(viewModel);
            Opened.Add(typeof(TWindow).Name);
            switch (viewModel)
            {
                case VoiceCloneConsentViewModel consent:
                    VoiceCloningConsent.Accept();
                    Set(consent, nameof(consent.OkPressed), true);
                    break;
                case SpeechToTextViewModel speechToText:
                    var heard = new Subtitle();
                    heard.Paragraphs.Add(new Paragraph("Good morning.", 1000, 3000));
                    heard.Paragraphs.Add(new Paragraph("I am sorry.", 4000, 6000));
                    Set(speechToText, nameof(speechToText.TranscribedSubtitle), heard);
                    Set(speechToText, nameof(speechToText.OkPressed), true);
                    break;
                case AutoTranslateViewModel translate when !CancelTranslation:
                    Assert.True(translate.ForDubbing);
                    translate.Rows.Clear(); // the window fills them when it is shown
                    translate.Rows.Add(new TranslateRow { Text = "Good morning.", TranslatedText = "Guten Morgen." });
                    translate.Rows.Add(new TranslateRow { Text = "I am sorry.", TranslatedText = "Es tut mir leid." });
                    translate.SelectedTargetLanguage = new TranslationPair("German", "de");
                    translate.OkPressed = true;
                    break;
                case TextToSpeechViewModel textToSpeech:
                    TextToSpeech = textToSpeech;
                    break;
            }

            return Task.FromResult(viewModel);
        }

        private static void Set(object target, string property, object value) =>
            target.GetType().GetProperty(property)!.GetSetMethod(true)!.Invoke(target, new[] { value });
    }

    private MainViewModel ShowMainWindow()
    {
        var services = new ServiceCollection();
        services.AddSubtitleEditServices();
        services.AddSingleton<IWindowService>(_dialogs);
        Locator.Services = services.BuildServiceProvider();

        _window = new Window { Width = 1400, Height = 900 };
        MainView.NextHostWindow = _window;
        var view = new MainView();
        _window.Content = view;
        _window.Show();
        Dispatcher.UIThread.RunJobs();
        var vm = (MainViewModel)view.DataContext!;
        _window.SuppressSaveChangesPromptOnClose(vm);
        typeof(MainViewModel).GetField("_videoFileName", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(vm, _videoFileName);
        return vm;
    }

    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;

    [AvaloniaFact]
    public async Task GoesFromVideoToTextToSpeechReadyToDub()
    {
        var vm = ShowMainWindow();

        await vm.ShowVideoTranslateSpeechCommand.ExecuteAsync(null);

        Assert.Equal(new[] { nameof(VoiceCloneConsentWindow), nameof(SpeechToTextWindow), nameof(AutoTranslateWindow), nameof(TextToSpeechWindow) }, _dialogs.Opened);
        Assert.Equal(new[] { "Guten Morgen.", "Es tut mir leid." }, vm.Subtitles.Select(p => p.Text));
        Assert.Equal(new[] { "Good morning.", "I am sorry." }, vm.Subtitles.Select(p => p.OriginalText));

        // The translation is what is spoken, and the original is what the cloned voice says in the video.
        var textToSpeech = _dialogs.TextToSpeech!;
        Assert.Equal("Guten Morgen.", Field<Subtitle>(textToSpeech, "_subtitle").Paragraphs[0].Text);
        Assert.Equal("Good morning.", Field<Subtitle>(textToSpeech, "_originalSubtitle").Paragraphs[0].Text);
        Assert.Equal("de", Field<string>(textToSpeech, "_translateSpeechLanguage"));
    }

    [AvaloniaFact]
    public async Task MergedLine_IsClonedWithAllThatIsSaidInIt()
    {
        var vm = ShowMainWindow();
        await vm.ShowVideoTranslateSpeechCommand.ExecuteAsync(null);
        var textToSpeech = _dialogs.TextToSpeech!;

        Assert.Equal("Good morning.", textToSpeech.GetSpokenTextInVideo(new Paragraph("Guten Morgen.", 1000, 3000)));
        Assert.Equal("I am sorry.", textToSpeech.GetSpokenTextInVideo(new Paragraph("Es tut mir leid.", 4000, 6000)));
        Assert.Equal("Good morning. I am sorry.", textToSpeech.GetSpokenTextInVideo(new Paragraph("Guten Morgen, es tut mir leid.", 1000, 6000)));
    }

    [AvaloniaFact]
    public async Task CancelledTranslation_StopsButKeepsWhatWasHeard()
    {
        _dialogs.CancelTranslation = true;
        var vm = ShowMainWindow();

        await vm.ShowVideoTranslateSpeechCommand.ExecuteAsync(null);

        Assert.DoesNotContain(nameof(TextToSpeechWindow), _dialogs.Opened);
        Assert.Equal(new[] { "Good morning.", "I am sorry." }, vm.Subtitles.Select(p => p.Text));
    }

    [AvaloniaTheory]
    [InlineData(false, new[] { nameof(AutoTranslateWindow), nameof(TextToSpeechWindow) })]
    [InlineData(true, new[] { nameof(TextToSpeechWindow) })]
    public async Task OpenSubtitle_SkipsTheStepsThatAreDone(bool isTranslated, string[] expected)
    {
        var vm = ShowMainWindow();
        VoiceCloningConsent.Accept();
        _dialogs.CancelTranslation = !isTranslated;
        await vm.ShowVideoTranslateSpeechCommand.ExecuteAsync(null); // leaves the subtitle open, translated or not
        _dialogs.CancelTranslation = false;
        _dialogs.Opened.Clear();

        var run = vm.ShowVideoTranslateSpeechCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        var question = Assert.Single(_window!.OwnedWindows);
        var button = question.GetLogicalDescendants().OfType<Button>()
            .Single(p => Equals(p.Content, Se.Language.Video.TranslateSpeech.UseOpenSubtitle));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        button.Command?.Execute(button.CommandParameter);
        await run;

        Assert.Equal(expected, _dialogs.Opened);
        Assert.Equal("de", Field<string>(_dialogs.TextToSpeech!, "_translateSpeechLanguage"));
        Assert.Equal("Good morning.", vm.Subtitles[0].OriginalText);
    }

    [AvaloniaFact]
    public async Task TextToSpeechWindow_StartsOnTheDubbingChoicesAndLeavesTheUsersOwn()
    {
        var vm = ShowMainWindow();
        await vm.ShowVideoTranslateSpeechCommand.ExecuteAsync(null);
        var textToSpeech = _dialogs.TextToSpeech!;
        var window = new TextToSpeechWindow(textToSpeech);
        window.Show();
        for (var i = 0; i < 200 && textToSpeech.SelectedLanguage?.Code != "de"; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }

        Assert.IsType<CosyVoice3CrispAsr>(textToSpeech.SelectedEngine);
        Assert.True(PerLineVoiceClone.IsSelected(textToSpeech.SelectedVoice));
        Assert.Equal("de", textToSpeech.SelectedLanguage?.Code);
        Assert.True(textToSpeech.DoGenerateVideoFile);
        Assert.True(Se.Settings.Video.TextToSpeech.RemoveOriginalSpeech);
        Assert.True(Se.Settings.Video.TextToSpeech.VadSilenceCompressionEnabled);
        Assert.True(Se.Settings.Video.TextToSpeech.HighQualityTimeStretchEnabled);

        typeof(TextToSpeechViewModel).GetMethod("SaveSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(textToSpeech, null);
        window.Close();

        var settings = Se.Settings.Video.TextToSpeech;
        Assert.Equal(("Piper", "My voice", false, false), (settings.Engine, settings.Voice, settings.GenerateVideoFile, settings.RemoveOriginalSpeech));
        Assert.Equal((false, false), (settings.VadSilenceCompressionEnabled, settings.HighQualityTimeStretchEnabled));
        Assert.Equal("French", settings.CosyVoice3CrispAsrLanguage);
        Assert.Equal((new CosyVoice3CrispAsr().Name, "de"), (settings.TranslateSpeechEngine, settings.TranslateSpeechLanguage));
    }

    [AvaloniaTheory]
    [InlineData(0, 4000.0)]
    [InlineData(1, null)] // nothing after it
    public async Task SpeakingSelectedLines_StopsBeforeTheLineAfterThem(int selectedRow, double? expected)
    {
        var vm = ShowMainWindow();
        await vm.ShowVideoTranslateSpeechCommand.ExecuteAsync(null); // opens lines at 1 and 4 seconds
        Dispatcher.UIThread.RunJobs();
        vm.SubtitleGrid.SelectedItems!.Clear();
        vm.SubtitleGrid.SelectedItems.Add(vm.Subtitles[selectedRow]);
        Dispatcher.UIThread.RunJobs();

        await vm.ShowVideoTextToSpeechSelectedLinesCommand.ExecuteAsync(null);

        Assert.Equal(expected, _dialogs.TextToSpeech!.FollowingLineStartMs);
    }

    [AvaloniaFact]
    public async Task ReviewKeepsDubbingLanguageWhenFirstRowLoadsModels()
    {
        var vm = new ReviewSpeechViewModel(new FolderHelper(), new StubWindowService());
        var window = new ReviewSpeechWindow(vm);
        try
        {
            var engine = new CosyVoice3CrispAsr();
            var voice = PerLineVoiceClone.CreateVoice();
            var languages = CosyVoice3Languages.All.ToArray();
            var german = languages.Single(l => l.Code == "de");
            var step = new TtsStepResult
            {
                Paragraph = new Paragraph("Hallo", 1000, 3000),
                Text = "Hallo",
                Voice = voice,
                EngineName = engine.Name,
            };

            var otherEngine = new SupertonicCrispAsr();
            vm.Initialize([step], [engine, otherEngine], engine, [voice], voice, languages, german, _videoFileName, Path.GetTempPath(), null);
            for (var i = 0; i < 200 && vm.Models.Count == 0; i++)
            {
                await Task.Delay(10);
                Dispatcher.UIThread.RunJobs();
            }

            Assert.NotEmpty(vm.Models);
            Assert.Equal("de", vm.SelectedLanguage?.Code);

            vm.SelectedLanguage = vm.Languages.Single(l => l.Code == "es");
            await vm.SelectedEngineChangedAsync();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("es", vm.SelectedLanguage?.Code);
            // A cast can switch engines between rows. Returning to the first speaker
            // should keep the language chosen in this review.
            vm.SelectedEngine = otherEngine;
            await vm.SelectedEngineChangedAsync();
            Assert.NotEmpty(vm.Languages);
            vm.SelectedEngine = engine;
            await vm.SelectedEngineChangedAsync();
            Assert.Equal("es", vm.SelectedLanguage?.Code);
            Assert.Equal("French", Se.Settings.Video.TextToSpeech.CosyVoice3CrispAsrLanguage);
        }
        finally
        {
            window.Close();
        }
    }
}
