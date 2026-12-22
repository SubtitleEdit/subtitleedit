using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.AudioToText;

namespace UITests.Features.Video.SpeechToText;

/// <summary>
/// #17613: the remembered input language must survive reopening the window even when the first
/// engine in the list (CrispASR, default backend Cohere) does not offer it - it used to fall to
/// English and the English pick was then saved over the remembered language.
/// </summary>
public class SpeechToTextRememberedLanguageTests : TestWithFreshSettings
{
    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private static SpeechToTextViewModel MakeViewModel() =>
        new(new WindowService(new NullServiceProvider()), new FileHelper(), new FolderHelper());

    [AvaloniaTheory]
    [InlineData(WhisperChoice.Cpp)]
    [InlineData(WhisperChoice.CrispAsrParakeet)]
    public void RememberedLanguageNotOfferedByFirstEngine_IsRestoredAndKept(string engineChoice)
    {
        var settings = Se.Settings.Tools.AudioToText;
        var oldChoice = settings.WhisperChoice;
        var oldLanguage = settings.WhisperLanguageCode;
        try
        {
            settings.WhisperChoice = engineChoice;
            settings.WhisperLanguageCode = "lv";

            var vm = MakeViewModel();

            Assert.Equal("lv", vm.SelectedLanguage?.Code);
            Assert.Equal("lv", settings.WhisperLanguageCode);

            // Reopening (e.g. Speech to text selected lines, which auto-starts the second time).
            var vm2 = MakeViewModel();
            Assert.Equal("lv", vm2.SelectedLanguage?.Code);
        }
        finally
        {
            settings.WhisperChoice = oldChoice;
            settings.WhisperLanguageCode = oldLanguage;
        }
    }
}
