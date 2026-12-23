using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.PromptTextBox;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.AutoTranslate;

namespace Nikse.SubtitleEdit.Features.Translate;

public partial class OpenAiAdvancedProfilesViewModel(
    IWindowService windows,
    Func<Window?> owner,
    Func<(string Url, string ApiKey, string Model)> readFields,
    Action<SeOpenAiAdvancedProfile> refreshFields) : ObservableObject
{
    private static SeAutoTranslate Config => Se.Settings.AutoTranslate;
    public ObservableCollection<string> Names { get; } = new();
    [ObservableProperty] private string? _selectedName;

    public void Load()
    {
        Config.EnsureOpenAiAdvancedProfiles();
        var profiles = Config.OpenAiAdvancedProfiles;
        Config.OpenAiAdvancedProfileName = profiles.FirstOrDefault(p => p.Name == Config.OpenAiAdvancedProfileName)?.Name ?? profiles[0].Name;
        SelectedName = null;
        Names.Clear();
        foreach (var profile in profiles)
        {
            Names.Add(profile.Name);
        }

        SelectedName = Config.OpenAiAdvancedProfileName;
        DeleteCommand.NotifyCanExecuteChanged();
    }

    private static int CurrentIndex => Config.OpenAiAdvancedProfiles.FindIndex(p => p.Name == Config.OpenAiAdvancedProfileName);
    private static SeOpenAiAdvancedProfile Current => Config.OpenAiAdvancedProfiles[CurrentIndex];

    private SeOpenAiAdvancedProfile Capture(string name)
    {
        var (url, key, model) = readFields();
        return new SeOpenAiAdvancedProfile
        {
            Name = name,
            Url = string.IsNullOrWhiteSpace(url) ? OpenAiCompatibleTranslate.DefaultUrl : url.Trim(),
            ApiKey = key.Trim(),
            Model = model.Trim(),
            Settings = Config.OpenAiCompatibleAdvancedSettings! with { },
        };
    }

    private void Apply(SeOpenAiAdvancedProfile profile)
    {
        Config.OpenAiAdvancedProfileName = profile.Name;
        Config.OpenAiCompatibleAdvancedUrl = profile.Url;
        Config.OpenAiCompatibleAdvancedApiKey = profile.ApiKey;
        Config.OpenAiCompatibleAdvancedModel = profile.Model;
        Config.OpenAiCompatibleAdvancedSettings = profile.Settings with { };
        refreshFields(profile);
        Se.SaveSettings();
    }

    partial void OnSelectedNameChanged(string? value)
    {
        if (value != null && value != Config.OpenAiAdvancedProfileName)
        {
            _ = SwitchAsync(value);
        }
    }

    private async Task SwitchAsync(string name)
    {
        var current = Current;
        var draft = Capture(current.Name);
        if (owner() is { } window && (draft.Url != current.Url || draft.ApiKey != current.ApiKey ||
            draft.Model != current.Model || draft.Settings != current.Settings))
        {
            var general = Se.Language.General;
            var answer = await MessageBox.Show(window, general.SaveChangesTitle,
                string.Format(general.SaveChangesToX, current.Name), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == MessageBoxResult.Yes)
            {
                Config.OpenAiAdvancedProfiles[CurrentIndex] = draft;
            }
            else if (answer != MessageBoxResult.No)
            {
                SelectedName = current.Name;
                return;
            }
        }

        Apply(Config.OpenAiAdvancedProfiles.First(p => p.Name == name));
    }

    [RelayCommand]
    private void Save()
    {
        var snapshot = Capture(Current.Name);
        Config.OpenAiAdvancedProfiles[CurrentIndex] = snapshot;
        Apply(snapshot);
    }

    [RelayCommand]
    private Task SaveAs() => PromptName(false);

    [RelayCommand]
    private Task Rename() => PromptName(true);

    private async Task PromptName(bool rename)
    {
        if (owner() is not { } window)
        {
            return;
        }

        var title = rename ? Se.Language.Translate.RenameProfile : Se.Language.Translate.SaveProfileAs;
        var result = await windows.ShowDialogAsync<PromptTextBoxWindow, PromptTextBoxViewModel>(window,
            vm => vm.Initialize(title, Current.Name, 320, 20, returnSubmits: true));
        var name = result.Text?.Trim();
        if (!result.OkPressed || string.IsNullOrEmpty(name))
        {
            return;
        }

        if (Config.OpenAiAdvancedProfiles.Any(p => (!rename || p != Current) && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            await MessageBox.Show(window, title, string.Format(Se.Language.General.ProfileNameXCanOnlyBeUsedOnce, name),
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (rename)
        {
            Current.Name = name;
            Config.OpenAiAdvancedProfileName = name;
            Se.SaveSettings();
        }
        else
        {
            var snapshot = Capture(name);
            Config.OpenAiAdvancedProfiles.Add(snapshot);
            Apply(snapshot);
        }

        Load();
    }

    private bool CanDelete() => Names.Count > 1;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task Delete()
    {
        var lang = Se.Language.Tools.BeautifyTimeCodesProfile;
        if (owner() is not { } window || !CanDelete() ||
            await MessageBox.Show(window, lang.DeleteProfile, string.Format(lang.DeleteProfileX, Current.Name),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        Config.OpenAiAdvancedProfiles.Remove(Current);
        Apply(Config.OpenAiAdvancedProfiles[0]);
        Load();
    }
}
