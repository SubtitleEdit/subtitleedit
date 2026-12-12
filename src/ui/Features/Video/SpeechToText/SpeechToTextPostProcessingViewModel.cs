using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Video.SpeechToText;

public partial class SpeechToTextPostProcessingViewModel : ObservableObject
{
    [ObservableProperty] private bool _adjustTimings;
    [ObservableProperty] private bool _mergeShortLines;
    [ObservableProperty] private bool _breakSplitLongLines;
    [ObservableProperty] private bool _fixShortDuration;
    [ObservableProperty] private bool _fixCasing;
    [ObservableProperty] private bool _addPeriods;
    [ObservableProperty] private bool _removeNonSpeechLines;
    [ObservableProperty] private bool _removeRepeatedLines;
    [ObservableProperty] private bool _showQualityReport;
    [ObservableProperty] private bool _changeUnderlineToColor;
    [ObservableProperty] private Color _changeUnderlineToColorColor;
    [ObservableProperty] private bool _fixCommonErrors;
    [ObservableProperty] private ObservableCollection<string> _fixCommonErrorsProfiles;
    [ObservableProperty] private string? _selectedFixCommonErrorsProfile;
    [ObservableProperty] private bool _multipleReplace;

    private readonly IWindowService _windowService;

    public Window? Window { get; set; }

    public bool OkPressed { get; private set; }

    public SpeechToTextPostProcessingViewModel(IWindowService windowService)
    {
        _windowService = windowService;
        FixCommonErrorsProfiles = new ObservableCollection<string>(
            Se.Settings.Tools.FixCommonErrors.Profiles.Select(p => p.ProfileName));
    }

    /// <summary>
    /// Selects the stored profile, falling back to the last used Fix common errors profile
    /// (and then the first one) when the name is empty or the profile was deleted/renamed.
    /// </summary>
    public void SetFixCommonErrorsProfile(string? profileName)
    {
        SelectedFixCommonErrorsProfile =
            FixCommonErrorsProfiles.FirstOrDefault(p => p == profileName) ??
            FixCommonErrorsProfiles.FirstOrDefault(p => p == Se.Settings.Tools.FixCommonErrors.LastProfileName) ??
            FixCommonErrorsProfiles.FirstOrDefault();
    }

    /// <summary>
    /// Opens Multiple replace to view/edit the saved rules the post-processing option runs
    /// (same as the Batch convert settings button); the dialog saves the rules itself.
    /// </summary>
    [RelayCommand]
    private async Task ShowMultipleReplace()
    {
        if (Window == null)
        {
            return;
        }

        await _windowService.ShowDialogAsync<MultipleReplaceWindow, MultipleReplaceViewModel>(Window,
            vm => { vm.Initialize(new Subtitle()); });
    }

    [RelayCommand]
    private void OK()
    {
        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        Window?.Close();
    }

    internal void OnKeyDown(KeyEventArgs e) => UiUtil.CloseOnEscapeOrShowHelp(e, Window, "features/speech-to-text", "post-processing-settings");
}