using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Ocr.Engines;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.UiLogic.Ocr;
using System;

namespace Nikse.SubtitleEdit.Features.Ocr;

public partial class OpenAiCompatibleOcrSettingsViewModel : ObservableObject
{
    public Window? Window { get; set; }
    public bool OkPressed { get; private set; }

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(OkCommand))]
    private string _url = Se.Settings.Ocr.OpenAiCompatible.Url;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(OkCommand))]
    private string _model = Se.Settings.Ocr.OpenAiCompatible.Model;
    [ObservableProperty] private string _apiKey = Se.Settings.Ocr.OpenAiCompatible.ApiKey;
    [ObservableProperty] private string _prompt = Se.Settings.Ocr.OpenAiCompatible.Prompt;
    [ObservableProperty] private int _timeoutMinutes = Se.Settings.Ocr.OpenAiCompatible.TimeoutMinutes;

    private bool CanSave() => LlamaCppOcr.IsValidEndpoint(Url, Model);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Ok()
    {
        Se.Settings.Ocr.OpenAiCompatible = new SeOpenAiCompatibleOcr
        {
            Url = Url.Trim(),
            Model = Model.Trim(),
            ApiKey = ApiKey?.Trim() ?? string.Empty,
            Prompt = string.IsNullOrWhiteSpace(Prompt) ? SeOcrDefaults.LlamaCppOcrPrompt : Prompt,
            TimeoutMinutes = Math.Clamp(TimeoutMinutes, 1, 120),
        };
        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel() => Window?.Close();
}
