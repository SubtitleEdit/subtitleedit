using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.PromptTextBox;
using Nikse.SubtitleEdit.Features.Video.SpeechToText;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Azure;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.AudioToText;
using System.Text;

namespace UITests.Features.Video.SpeechToText.Azure;

public class AzurePhraseListTests : TestWithFreshSettings
{
    private readonly Picker _picker = new();
    private readonly Prompt _prompt = new();
    private readonly List<Window> _windows = new();

    private SpeechToTextViewModel Open()
    {
        Se.Settings.Tools.AudioToText.WhisperChoice = WhisperChoice.AzureSpeech;
        var vm = new SpeechToTextViewModel(_prompt, _picker, new FolderHelper());
        var window = new SpeechToTextWindow(vm);
        _windows.Add(window);
        window.Show();
        return vm;
    }

    protected override void CleanUp()
    {
        foreach (var window in _windows)
        {
            window.Close();
        }
    }

    private static TextBox Editor(SpeechToTextViewModel vm) =>
        vm.Window!.GetLogicalDescendants().OfType<TextBox>().Single(t =>
            (AutomationProperties.GetLabeledBy(t) as TextBlock)?.Text == Se.Language.General.AzureSttPhraseList);

    [AvaloniaFact]
    public void CloseWithoutTranscribing_PersistsEditsAndClearing_ButNotCredentials()
    {
        var vm = Open();
        vm.AzureSttApiKey = "uncommitted";
        Editor(vm).Text = "Ålesund\n東京";
        vm.Window!.Close();

        Se.LoadSettings();
        var reopened = Open();
        Assert.Equal("Ålesund\n東京", Editor(reopened).Text);
        Assert.Empty(reopened.AzureSttApiKey!);
        Editor(reopened).Text = string.Empty;
        reopened.Window!.Close();
        Se.LoadSettings();
        Assert.Empty(Se.Settings.Tools.AzureSttPhraseList);
    }

    [AvaloniaFact]
    public async Task ImportExport_RoundTrips245Utf8PhrasesAsSentToAzure()
    {
        var vm = Open();
        var phrases = Enumerable.Range(1, 245).Select(i => $"München 東京 {i}").ToArray();
        _picker.Path = Path.Combine(SettingsIsolationFixture.SettingsDirectory, "input.txt");
        await File.WriteAllTextAsync(_picker.Path, "  " + string.Join("  \r\n", phrases) + "\r\n\n" + phrases[0], Encoding.UTF8);
        await vm.ImportAzurePhrasesCommand.ExecuteAsync(null);
        Assert.Equal(phrases, AzureSttService.GetPhrases(vm.AzureSttPhraseList));
        Assert.Contains("245", vm.AzurePhraseCountText);

        _picker.Path = Path.Combine(SettingsIsolationFixture.SettingsDirectory, "output.txt");
        await vm.ExportAzurePhrasesCommand.ExecuteAsync(null);
        Assert.Equal(phrases, await File.ReadAllLinesAsync(_picker.Path, new UTF8Encoding(false, true)));
        vm.AzureSttPhraseList = null;
        await vm.ImportAzurePhrasesCommand.ExecuteAsync(null);
        Assert.Equal(string.Join(Environment.NewLine, phrases), vm.AzureSttPhraseList);
    }

    [AvaloniaFact]
    public async Task Presets_SurviveReloadAndRemainIndependentOfEditsAndDeletion()
    {
        var vm = Open();
        vm.AzureSttPhraseList = "EBITDA";
        _prompt.Name = " Finance ";
        await vm.SaveAzurePhrasePresetCommand.ExecuteAsync(null);
        vm.AzureSttPhraseList = "CPU";
        Assert.Null(vm.SelectedAzurePhrasePreset);
        _prompt.Name = "Technology";
        await vm.SaveAzurePhrasePresetCommand.ExecuteAsync(null);
        vm.AzureSttPhraseList = "draft";
        vm.Window!.Close();

        Se.LoadSettings();
        vm = Open();
        Assert.Equal("draft", vm.AzureSttPhraseList);
        Assert.Equal(new[] { "Finance", "Technology" }, vm.AzurePhrasePresetNames);
        vm.SelectedAzurePhrasePreset = "Technology";
        Assert.Equal("CPU", vm.AzureSttPhraseList);
        vm.SelectedAzurePhrasePreset = "Finance";
        Assert.Equal("EBITDA", vm.AzureSttPhraseList);
        var delete = vm.DeleteAzurePhrasePresetCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(vm.Window!.OwnedWindows.OfType<MessageBox>()).Close(MessageBoxResult.Yes);
        await delete;
        Assert.Equal("EBITDA", vm.AzureSttPhraseList);
        Assert.False(vm.DeleteAzurePhrasePresetCommand.CanExecute(null));
        Se.LoadSettings();
        Assert.Equal("Technology", Assert.Single(Se.Settings.Tools.AzureSttPhrasePresets).Key);
    }

    [AvaloniaFact]
    public async Task ReusingName_IgnoresCaseAndRequiresConfirmation()
    {
        Se.Settings.Tools.AzureSttPhrasePresets["Finance"] = "old";
        var vm = Open();
        vm.AzureSttPhraseList = "new";
        _prompt.Name = "finance";
        foreach (var answer in new[] { MessageBoxResult.No, MessageBoxResult.Yes })
        {
            var save = vm.SaveAzurePhrasePresetCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Single(vm.Window!.OwnedWindows.OfType<MessageBox>()).Close(answer);
            await save;
            Assert.Equal("Finance", Assert.Single(vm.AzurePhrasePresetNames));
            Assert.Equal(answer == MessageBoxResult.Yes ? "new" : "old", Se.Settings.Tools.AzureSttPhrasePresets["Finance"]);
        }
    }

    [AvaloniaFact]
    public async Task CancelledPickers_LeaveWorkingListUntouched()
    {
        var vm = Open();
        vm.AzureSttPhraseList = "draft";
        await vm.ImportAzurePhrasesCommand.ExecuteAsync(null);
        await vm.ExportAzurePhrasesCommand.ExecuteAsync(null);
        Assert.Equal("draft", vm.AzureSttPhraseList);
    }

    [AvaloniaFact]
    public async Task FailedSettingsWrite_RollsBackPresetAndKeepsWorkingTextOnClose()
    {
        var vm = Open();
        vm.AzureSttPhraseList = "draft";
        _prompt.Name = "Finance";
        var original = Se.SettingsFilePathOverride;
        try
        {
            // A regular file cannot act as the parent directory of a settings file.
            Se.SettingsFilePathOverride = Path.Combine(Se.GetSettingsFilePath(), "invalid.json");
            var save = vm.SaveAzurePhrasePresetCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Single(vm.Window!.OwnedWindows.OfType<MessageBox>()).Close(MessageBoxResult.OK);
            await save;
            Assert.Empty(vm.AzurePhrasePresetNames);
            Assert.Empty(Se.Settings.Tools.AzureSttPhrasePresets);
            vm.Window.Close();
            Assert.Equal("draft", Se.Settings.Tools.AzureSttPhraseList);
        }
        finally
        {
            Se.SettingsFilePathOverride = original;
        }
    }

    private sealed class Picker : StubFileHelper
    {
        public string Path { get; set; } = string.Empty;

        public override Task<string> PickOpenFile(Visual sender, string title, string extensionTitle, string extension,
            string extensionTitle2 = "", string extension2 = "", string? suggestedStartFolder = null, string? folderKey = null)
            => Task.FromResult(Path);

        public override Task<string> PickSaveFile(Visual sender, IReadOnlyList<(string Name, string Extension)> fileTypes,
            string suggestedFileName, string title) => Task.FromResult(Path);
    }

    private sealed class Prompt : StubWindowService
    {
        public string Name { get; set; } = string.Empty;

        public override Task<TViewModel> ShowDialogAsync<TWindow, TViewModel>(Window owner,
            Action<TViewModel>? configureViewModel = null, Action<TWindow>? configureWindow = null)
        {
            var vm = new PromptTextBoxViewModel { Text = Name };
            vm.OkCommand.Execute(null);
            return Task.FromResult((TViewModel)(object)vm);
        }
    }
}
