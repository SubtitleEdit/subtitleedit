using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Plugins;

namespace Nikse.SubtitleEdit.Features.Options.Plugins;

public partial class GetPluginsDisplayItem : ObservableObject
{
    private static readonly IBrush AccentBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4));

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = string.Empty;
    [ObservableProperty] private string _actionText = string.Empty;
    [ObservableProperty] private double _downloadProgress;

    public PluginIndexEntry Entry { get; }

    public string Name => Entry.GetDisplayName(Se.LoadedLanguageName);
    public string Version => Entry.Version;
    public string Author => Entry.Author;
    public string Description => Entry.GetDisplayDescription(Se.LoadedLanguageName, Entry.Description);
    public string Date => Entry.Date;

    public bool IsInstalled { get; private set; }
    public bool UpdateAvailable { get; private set; }
    public bool IsSupportedOnCurrentPlatform { get; }
    public bool NotBusy => !IsBusy;
    public bool CanInstall => NotBusy && IsSupportedOnCurrentPlatform;

    // Never null: a binding that yields null clears the foreground, and the status line went invisible.
    public IBrush StatusBrush => UpdateAvailable ? AccentBrush : EditorChrome.FaintTextBrush;
    public FontWeight StatusFontWeight => UpdateAvailable ? FontWeight.SemiBold : FontWeight.Normal;
    public double StatusOpacity => 1.0;

    public string DownloadProgressText => $"{(int)System.Math.Round(DownloadProgress)}%";

    public GetPluginsDisplayItem(PluginIndexEntry entry, string? installedVersion)
    {
        Entry = entry;
        IsSupportedOnCurrentPlatform = PluginPlatform.IsSupportedByEntry(entry);
        Refresh(installedVersion);
    }

    public void Refresh(string? installedVersion)
    {
        if (!IsSupportedOnCurrentPlatform)
        {
            IsInstalled = false;
            UpdateAvailable = false;
            StatusText = Se.Language.Plugins.NotSupportedOnThisOs;
            ActionText = Se.Language.Plugins.Install;
            NotifyStatusVisualsChanged();
            return;
        }

        if (string.IsNullOrEmpty(installedVersion))
        {
            IsInstalled = false;
            UpdateAvailable = false;
            StatusText = Se.Language.General.NotInstalled;
            ActionText = Se.Language.Plugins.Install;
            NotifyStatusVisualsChanged();
            return;
        }

        IsInstalled = true;
        UpdateAvailable = IsNewer(Entry.Version, installedVersion);
        if (UpdateAvailable)
        {
            StatusText = string.Format(Se.Language.Plugins.UpdateAvailableXToY, installedVersion, Entry.Version);
            ActionText = Se.Language.General.Update;
        }
        else
        {
            StatusText = string.Format(Se.Language.Plugins.InstalledX, installedVersion);
            ActionText = Se.Language.Plugins.Reinstall;
        }
        NotifyStatusVisualsChanged();
    }

    private void NotifyStatusVisualsChanged()
    {
        OnPropertyChanged(nameof(UpdateAvailable));
        OnPropertyChanged(nameof(IsInstalled));
        OnPropertyChanged(nameof(StatusBrush));
        OnPropertyChanged(nameof(StatusFontWeight));
        OnPropertyChanged(nameof(StatusOpacity));
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(NotBusy));
        OnPropertyChanged(nameof(CanInstall));
    }

    partial void OnDownloadProgressChanged(double value)
    {
        OnPropertyChanged(nameof(DownloadProgressText));
    }

    private static bool IsNewer(string candidate, string current)
    {
        return System.Version.TryParse(candidate, out var c) &&
               System.Version.TryParse(current, out var cur) &&
               c > cur;
    }

    // A list row or combo box value is announced by ToString() unless its template is a bare
    // text block - without this a screen reader reads the class name (#12087).
    public override string ToString() => Name;
}
