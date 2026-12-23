using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.PromptTextBox;
using Avalonia.Threading;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Translate;
using Nikse.SubtitleEdit.Features.Translate.LlamaCppAdvanced;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;

namespace UITests.Features.Translate;

/// <summary>
/// The OpenAI Compatible advanced engine, seconv's openai-compatible-advanced in the GUI: it takes
/// url, key and model like the regular OpenAI Compatible engine, from its own settings, and speaks
/// plain OpenAI chat-completions, without the llama.cpp request fields.
/// </summary>
public class AutoTranslateOpenAiCompatibleAdvancedTests : TestWithFreshSettings
{
    private sealed class NullServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    private sealed class Probe : OpenAiCompatibleAdvancedTranslate
    {
        public string ApiUrl => GetApiUrl();
        public string? Model => GetModel();
        public string? ApiKey => GetApiKey();
        public bool LlamaCppExtensions => UsesLlamaCppExtensions;
    }

    /// <summary>Restores the settings these tests write.</summary>
    private sealed class SettingsScope : IDisposable
    {
        private static SeAutoTranslate Gui => Se.Settings.AutoTranslate;

        private readonly (string, string, string, string) _saved =
            (Gui.OpenAiCompatibleAdvancedUrl, Gui.OpenAiCompatibleAdvancedModel, Gui.OpenAiCompatibleAdvancedApiKey, Gui.AutoTranslateLastName);

        public void Dispose()
        {
            (Gui.OpenAiCompatibleAdvancedUrl, Gui.OpenAiCompatibleAdvancedModel, Gui.OpenAiCompatibleAdvancedApiKey, Gui.AutoTranslateLastName) = _saved;
        }
    }

    [Fact]
    public void Engine_ReadsItsOwnSettings_AndLeavesOutTheLlamaCppFields()
    {
        // The regular engine's default url, not a provider's.
        Assert.Equal(OpenAiCompatibleTranslate.DefaultUrl, new SeAutoTranslate().OpenAiCompatibleAdvancedUrl);

        using var _ = new SettingsScope();
        var settings = Se.Settings.AutoTranslate;
        settings.OpenAiCompatibleAdvancedUrl = "http://hosted.example:8080";
        settings.OpenAiCompatibleAdvancedModel = " vendor/model ";
        settings.OpenAiCompatibleAdvancedApiKey = "advanced-key";

        var probe = new Probe();
        Assert.Equal("http://hosted.example:8080/v1/chat/completions", probe.ApiUrl); // a base url is completed, as for the regular engine
        Assert.Equal("vendor/model", probe.Model);
        Assert.Equal("advanced-key", probe.ApiKey);
        Assert.False(probe.LlamaCppExtensions);

        // "Generate with AI" asks the same server, model and key as a run.
        Assert.Equal(("http://hosted.example:8080/v1/chat/completions", "vendor/model", "advanced-key"), probe.GetEndpoint());

        // The model is optional: a one-model server needs none, and no "model" field is sent.
        settings.OpenAiCompatibleAdvancedModel = string.Empty;
        Assert.Null(new Probe().Model);
    }

    [AvaloniaFact]
    public async Task ProfileCommands_SaveAsRenameCancelSwitchAndDelete()
    {
        using var services = new ServiceCollection().AddTransient<PromptTextBoxViewModel>().BuildServiceProvider();
        using var windows = new TestWindows();
        var owner = windows.Track(new Window());
        owner.Show();
        var fields = ("https://example.com/v1", "key", "movie-model");
        var profiles = new OpenAiAdvancedProfilesViewModel(new WindowService(services), () => owner,
            () => fields, p => fields = (p.Url, p.ApiKey, p.Model));
        profiles.Load();

        void SubmitName(string name)
        {
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(owner.OwnedWindows.OfType<PromptTextBoxWindow>());
            var prompt = Assert.IsType<PromptTextBoxViewModel>(dialog.DataContext);
            prompt.Text = name;
            prompt.OkCommand.Execute(null);
        }

        var save = profiles.SaveAsCommand.ExecuteAsync(null);
        if (save.IsFaulted) await save;
        SubmitName(" Movies ");
        await save;
        Assert.Equal("Movies", profiles.SelectedName);
        Assert.Equal("key", Se.Settings.AutoTranslate.OpenAiAdvancedProfiles[1].ApiKey);
        Assert.Empty(Se.Settings.AutoTranslate.OpenAiAdvancedProfiles[0].ApiKey);

        var rename = profiles.RenameCommand.ExecuteAsync(null);
        SubmitName("Cinema");
        await rename;
        Assert.Equal("Cinema", profiles.SelectedName);
        fields.Item3 = "edited";
        profiles.SelectedName = "Default";
        Dispatcher.UIThread.RunJobs();
        Assert.Single(owner.OwnedWindows.OfType<MessageBox>()).Close(MessageBoxResult.Cancel);
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Cinema", profiles.SelectedName);
        Assert.Equal("edited", fields.Item3);

        var delete = profiles.DeleteCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(owner.OwnedWindows.OfType<MessageBox>()).Close(MessageBoxResult.Yes);
        await delete;
        Assert.Equal("Default", Assert.Single(profiles.Names));
        Assert.Empty(fields.Item2);
        Assert.False(profiles.DeleteCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void Window_ShowsItsOwnUrlKeyAndModel_AndSavesThem()
    {
        using var _ = new SettingsScope();
        var settings = Se.Settings.AutoTranslate;
        settings.OpenAiCompatibleAdvancedUrl = "https://hosted.example/api/v1/chat/completions";
        settings.OpenAiCompatibleAdvancedModel = "vendor/model";
        settings.OpenAiCompatibleAdvancedApiKey = "advanced-key";

        var vm = new AutoTranslateViewModel(new WindowService(new NullServiceProvider()), new FolderHelper());
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Hello.", 0, 1000));
        vm.Initialize(subtitle);
        var window = new AutoTranslateWindow(vm) { Width = 1000, Height = 700 };
        window.Show();
        vm.OnLoaded();
        Dispatcher.UIThread.RunJobs();
        try
        {
            vm.SelectedAutoTranslator = vm.AutoTranslators.First(t => t is OpenAiCompatibleAdvancedTranslate);
            Dispatcher.UIThread.RunJobs();

            Assert.True(vm.AdvancedProfilesVisible);
            Assert.Equal("Default", vm.AdvancedProfiles.SelectedName);
            Assert.False(vm.AdvancedProfiles.DeleteCommand.CanExecute(null));
            Assert.True(vm.ApiUrlIsVisible);
            Assert.Equal("https://hosted.example/api/v1/chat/completions", vm.ApiUrlText);
            Assert.True(vm.ApiKeyIsVisible);
            Assert.Equal("advanced-key", vm.ApiKeyText);
            Assert.True(vm.ModelIsVisible);
            Assert.True(vm.ModelBrowseIsVisible);
            Assert.Equal("vendor/model", vm.ModelText);
            Assert.True(vm.LlamaCppAdvancedButtonIsVisible);

            vm.ApiUrlText = " http://typed.example/v1/chat/completions ";
            vm.ApiKeyText = " typed-key ";
            vm.ModelText = " typed/model ";
            vm.SaveSettings();
            Assert.Equal("http://typed.example/v1/chat/completions", settings.OpenAiCompatibleAdvancedUrl);
            Assert.Equal("typed-key", settings.OpenAiCompatibleAdvancedApiKey);
            Assert.Equal("typed/model", settings.OpenAiCompatibleAdvancedModel);

            // Saving the window's working copy leaves the named snapshot intact until Save profile.
            Assert.Equal("advanced-key", Assert.Single(settings.OpenAiAdvancedProfiles).ApiKey);
            var engine = (OpenAiCompatibleAdvancedTranslate)vm.SelectedAutoTranslator;
            engine.Settings.Temperature = 0.3;
            engine.Settings.HistoryPairs = 5;
            vm.AdvancedProfiles.SaveCommand.Execute(null);
            var saved = Assert.Single(settings.OpenAiAdvancedProfiles);
            Assert.Equal("typed-key", saved.ApiKey);
            Assert.Equal("typed/model", saved.Model);
            Assert.Equal(0.3, saved.Settings.Temperature);
            Assert.Equal(5, saved.Settings.HistoryPairs);
            Assert.NotSame(engine.Settings, saved.Settings);

            settings.OpenAiAdvancedProfiles.Add(new SeOpenAiAdvancedProfile { Name = "Local", Url = "http://localhost:9000" });
            vm.AdvancedProfiles.Load();
            vm.AdvancedProfiles.SelectedName = "Local";
            Assert.Equal("http://localhost:9000", vm.ApiUrlText);
            Assert.Empty(vm.ApiKeyText);
            Assert.Empty(vm.ModelText);
            Assert.True(vm.AdvancedProfiles.DeleteCommand.CanExecute(null));
            var restored = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllText(Se.SettingsFilePathOverride!), SeJsonContext.Default.Se)!;
            Assert.Equal("Local", restored.AutoTranslate.OpenAiAdvancedProfileName);
            Assert.Equal("typed-key", restored.AutoTranslate.OpenAiAdvancedProfiles[0].ApiKey);
            Assert.Equal(5, restored.AutoTranslate.OpenAiAdvancedProfiles[0].Settings.HistoryPairs);
        }
        finally
        {
            window.Close();
        }
    }
}
