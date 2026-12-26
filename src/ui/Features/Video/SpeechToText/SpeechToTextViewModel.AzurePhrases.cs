using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.PromptTextBox;
using Nikse.SubtitleEdit.Features.Video.SpeechToText.Azure;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText;

public partial class SpeechToTextViewModel
{
    public ObservableCollection<string> AzurePhrasePresetNames { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteAzurePhrasePresetCommand))]
    private string? _selectedAzurePhrasePreset;

    public string AzurePhraseCountText =>
        string.Format(Se.Language.General.AzureSttPhraseCountX, AzureSttService.GetPhrases(AzureSttPhraseList).Count);

    partial void OnAzureSttPhraseListChanged(string? value)
    {
        OnPropertyChanged(nameof(AzurePhraseCountText));
        // Editing a preset makes a separate working copy. Selecting it again restores the snapshot.
        if (SelectedAzurePhrasePreset is { } name && Se.Settings.Tools.AzureSttPhrasePresets.GetValueOrDefault(name) != value)
        {
            SelectedAzurePhrasePreset = null;
        }
    }

    partial void OnSelectedAzurePhrasePresetChanged(string? value)
    {
        if (value != null && Se.Settings.Tools.AzureSttPhrasePresets.TryGetValue(value, out var text))
        {
            AzureSttPhraseList = text;
        }
    }

    private void RefreshAzurePhrasePresets()
    {
        AzurePhrasePresetNames.Clear();
        foreach (var name in Se.Settings.Tools.AzureSttPhrasePresets.Keys.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase))
        {
            AzurePhrasePresetNames.Add(name);
        }
    }

    [RelayCommand]
    private async Task SaveAzurePhrasePreset()
    {
        var result = await _windowService.ShowDialogAsync<PromptTextBoxWindow, PromptTextBoxViewModel>(Window!, vm =>
            vm.Initialize(Se.Language.Tools.BatchConvert.PresetName, SelectedAzurePhrasePreset ?? string.Empty, 300, 20, returnSubmits: true));
        var name = result.Text?.Trim();
        if (!result.OkPressed || string.IsNullOrEmpty(name))
        {
            return;
        }

        var existing = AzurePhrasePresetNames.FirstOrDefault(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing != null && await MessageBox.Show(Window!, existing, Se.Language.General.OverwriteQuestion,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        var presets = new Dictionary<string, string>(Se.Settings.Tools.AzureSttPhrasePresets)
        {
            [existing ?? name] = AzureSttPhraseList ?? string.Empty,
        };
        if (!await SaveAzurePhrasePresets(presets))
        {
            return;
        }

        RefreshAzurePhrasePresets();
        SelectedAzurePhrasePreset = existing ?? name;
    }

    private bool CanDeleteAzurePhrasePreset() => SelectedAzurePhrasePreset != null;

    [RelayCommand(CanExecute = nameof(CanDeleteAzurePhrasePreset))]
    private async Task DeleteAzurePhrasePreset()
    {
        var name = SelectedAzurePhrasePreset;
        if (name == null || await MessageBox.Show(Window!, Se.Language.Tools.BatchConvert.DeletePreset,
                string.Format(Se.Language.Tools.BatchConvert.DeletePresetX, name),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        var presets = new Dictionary<string, string>(Se.Settings.Tools.AzureSttPhrasePresets);
        presets.Remove(name);
        if (!await SaveAzurePhrasePresets(presets))
        {
            return;
        }

        SelectedAzurePhrasePreset = null;
        AzurePhrasePresetNames.Remove(name);
    }

    private async Task<bool> SaveAzurePhrasePresets(Dictionary<string, string> presets)
    {
        var tools = Se.Settings.Tools;
        var previous = tools.AzureSttPhrasePresets;
        tools.AzureSttPhrasePresets = presets;
        try
        {
            Se.SaveSettings();
            return true;
        }
        catch (Exception ex)
        {
            tools.AzureSttPhrasePresets = previous;
            await MessageBox.Show(Window!, Se.Language.General.Error,
                string.Format(Se.Language.General.CouldNotSaveFileXErrorY, Se.GetSettingsFilePath(), ex.Message),
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private static string FormatAzurePhrases(string? text) =>
        string.Join(Environment.NewLine, AzureSttService.GetPhrases(text));

    [RelayCommand]
    private async Task ImportAzurePhrases()
    {
        var path = await _fileHelper.PickOpenFile(Window!, Se.Language.General.Import, Se.Language.General.TextFiles,
            ".txt", folderKey: "azure-phrases");
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            AzureSttPhraseList = FormatAzurePhrases(await File.ReadAllTextAsync(path, new UTF8Encoding(false, true)));
        }
        catch (Exception ex)
        {
            await MessageBox.Show(Window!, Se.Language.General.Error,
                string.Format(Se.Language.General.CouldNotOpenFileXErrorY, path, ex.Message),
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    [RelayCommand]
    private async Task ExportAzurePhrases()
    {
        var path = await _fileHelper.PickSaveFile(Window!, new[] { (Se.Language.General.TextFiles, ".txt") },
            "azure-phrases", Se.Language.General.Export);
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            await File.WriteAllTextAsync(path, FormatAzurePhrases(AzureSttPhraseList));
        }
        catch (Exception ex)
        {
            await MessageBox.Show(Window!, Se.Language.General.Error,
                string.Format(Se.Language.General.CouldNotSaveFileXErrorY, path, ex.Message),
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
