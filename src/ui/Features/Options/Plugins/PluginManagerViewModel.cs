using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.Plugins;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Options.Plugins;

public partial class PluginManagerViewModel : ObservableObject
{
    [ObservableProperty] private ObservableCollection<PluginDisplayItem> _plugins;
    [ObservableProperty] private PluginDisplayItem? _selectedPlugin;
    [ObservableProperty] private int _updateAvailableCount;
    [ObservableProperty] private bool _isUpdating;
    [ObservableProperty] private string _updateAllButtonText = string.Empty;
    [ObservableProperty] private double _updateAllProgress;
    [ObservableProperty] private string _updateAllProgressText = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private ObservableCollection<ApplyToLinesItem> _applyToLinesOptions;
    [ObservableProperty] private ApplyToLinesItem _selectedApplyToLines;

    /// <summary>A choice for which lines plugins run on; the value is stored in <see cref="SePlugins.ApplyToLines"/>.</summary>
    public sealed record ApplyToLinesItem(string Value, string Text)
    {
        public override string ToString() => Text;
    }

    public bool HasUpdates => UpdateAvailableCount > 0;
    public bool CanUpdateAll => HasUpdates && !IsUpdating;

    public Window? Window { get; set; }

    private readonly IPluginCatalog _pluginCatalog;
    private readonly IPluginDownloadService _downloadService;
    private readonly IFolderHelper _folderHelper;
    private readonly IWindowService _windowService;
    private CancellationTokenSource? _checkCts;
    private CancellationTokenSource? _updateAllCts;

    public PluginManagerViewModel(IPluginCatalog pluginCatalog, IPluginDownloadService downloadService, IFolderHelper folderHelper, IWindowService windowService)
    {
        _pluginCatalog = pluginCatalog;
        _downloadService = downloadService;
        _folderHelper = folderHelper;
        _windowService = windowService;
        _plugins = new ObservableCollection<PluginDisplayItem>();
        _applyToLinesOptions = new ObservableCollection<ApplyToLinesItem>
        {
            new(SePlugins.ApplyToLinesAsk, Se.Language.Plugins.AskEachTime),
            new(SePlugins.ApplyToLinesSelected, Se.Language.General.SelectedLines),
            new(SePlugins.ApplyToLinesAll, Se.Language.Plugins.AllLines),
        };
        _selectedApplyToLines = _applyToLinesOptions.FirstOrDefault(p => p.Value == Se.Settings.Plugins.ApplyToLines) ?? _applyToLinesOptions[0];
        RefreshUpdateAllButtonText();
    }

    partial void OnSelectedApplyToLinesChanged(ApplyToLinesItem value)
    {
        if (value == null || Se.Settings.Plugins.ApplyToLines == value.Value)
        {
            return;
        }

        Se.Settings.Plugins.ApplyToLines = value.Value;
        Se.SaveSettings();
    }

    public void Initialize()
    {
        LoadPlugins();
        _ = CheckForUpdatesAsync();
    }

    private void LoadPlugins()
    {
        Plugins.Clear();
        foreach (var plugin in _pluginCatalog.GetPlugins().OrderBy(p => p.Manifest.Name))
        {
            var enabled = !Se.Settings.Plugins.DisabledPluginNames.Contains(plugin.Manifest.Name);
            var item = new PluginDisplayItem(plugin, enabled)
            {
                EnabledChanged = OnPluginEnabledChanged,
            };
            Plugins.Add(item);
        }

        SelectedPlugin = Plugins.FirstOrDefault();
        UpdateAvailableCount = 0;
        RefreshUpdateAllButtonText();
    }

    /// <summary>Fetch the online catalog and mark installed plugins that have a newer version.</summary>
    private async Task CheckForUpdatesAsync()
    {
        _checkCts?.Cancel();
        _checkCts = new CancellationTokenSource();
        var token = _checkCts.Token;

        try
        {
            var index = await _downloadService.GetIndexAsync(token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            await Dispatcher.UIThread.InvokeAsync(() => ApplyCatalog(index));
        }
        catch
        {
            // Opportunistic check; if the network/index is unavailable we simply
            // don't show the update affordance. No popup, no log spam.
        }
    }

    private void ApplyCatalog(PluginIndex index)
    {
        var entriesByName = index.Plugins
            .Where(p => !string.IsNullOrEmpty(p.Name))
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var count = 0;
        foreach (var item in Plugins)
        {
            entriesByName.TryGetValue(item.Plugin.Manifest.Name, out var entry);
            item.UpdateCatalogEntry(entry);
            if (entry != null &&
                PluginPlatform.IsSupportedByEntry(entry) &&
                IsNewer(entry.Version, item.Version))
            {
                item.SetAvailableUpdate(entry);
                count++;
            }
            else
            {
                item.SetAvailableUpdate(null);
            }
        }

        UpdateAvailableCount = count;
        RefreshUpdateAllButtonText();
    }

    private static bool IsNewer(string candidate, string current)
    {
        return System.Version.TryParse(candidate, out var c) &&
               System.Version.TryParse(current, out var cur) &&
               c > cur;
    }

    [RelayCommand]
    private async Task UpdateAll()
    {
        if (IsUpdating)
        {
            return;
        }

        var toUpdate = Plugins.Where(p => p.UpdateAvailable && p.AvailableUpdate != null)
            .Select(p => (Item: p, Entry: p.AvailableUpdate!))
            .ToList();
        if (toUpdate.Count == 0)
        {
            return;
        }

        StatusMessage = string.Empty;
        UpdateAllProgress = 0;
        foreach (var (item, _) in toUpdate)
        {
            item.UpdateProgress = 0;
            item.UpdateStatusText = Se.Language.Plugins.WaitingToUpdate;
        }

        IsUpdating = true;
        var cts = new CancellationTokenSource();
        _updateAllCts = cts;
        var updated = 0;
        var failed = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var cancelled = false;
        try
        {
            for (var i = 0; i < toUpdate.Count; i++)
            {
                var (item, entry) = toUpdate[i];
                if (cts.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                var index = i;
                UpdateAllButtonText = string.Format(Se.Language.Plugins.UpdatingXOfY, index + 1, toUpdate.Count);
                SetUpdateProgress(item, index, toUpdate.Count, 0);
                item.IsUpdating = true;
                var progress = new Progress<float>(p => SetUpdateProgress(item, index, toUpdate.Count, p));
                try
                {
                    await _downloadService.InstallAsync(entry, progress, cts.Token);
                    updated++;
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                    break;
                }
                catch (Exception exception)
                {
                    Se.LogError(exception, "Failed to update plugin: " + item.Name);
                    failed[item.Plugin.Manifest.Name] = exception.Message;
                }
                finally
                {
                    item.IsUpdating = false;
                }
            }

            var selectedName = SelectedPlugin?.Plugin.Manifest.Name;
            LoadPlugins();
            SelectedPlugin = Plugins.FirstOrDefault(p => p.Plugin.Manifest.Name == selectedName) ?? Plugins.FirstOrDefault();

            // Rows are rebuilt from disk, so put each failure back on its new row.
            foreach (var plugin in Plugins)
            {
                if (failed.TryGetValue(plugin.Plugin.Manifest.Name, out var message))
                {
                    plugin.UpdateStatusText = string.Format(Se.Language.Plugins.UpdateFailedX, message);
                }
            }

            StatusMessage = cancelled
                ? Se.Language.General.Cancelled
                : failed.Count > 0
                    ? string.Format(Se.Language.Plugins.XPluginsUpdatedYFailed, updated, failed.Count)
                    : string.Format(Se.Language.Plugins.XPluginsUpdated, updated);

            await CheckForUpdatesAsync();
        }
        finally
        {
            IsUpdating = false;
            _updateAllCts = null;
            cts.Dispose();
            RefreshUpdateAllButtonText();
        }
    }

    /// <summary>Row and overall progress for plugin <paramref name="index"/> of <paramref name="count"/> at <paramref name="fraction"/> (0-1).</summary>
    private void SetUpdateProgress(PluginDisplayItem item, int index, int count, float fraction)
    {
        var percent = (int)Math.Round(fraction * 100);
        item.UpdateProgress = fraction * 100;
        item.UpdateStatusText = string.Format(Se.Language.Plugins.DownloadingXPercent, percent);
        UpdateAllProgress = (index + fraction) * 100.0 / count;
        UpdateAllProgressText = string.Format(Se.Language.Plugins.UpdatingXOfYNameZ, index + 1, count, item.Name) + $"  {percent}%";
    }

    [RelayCommand]
    private void CancelUpdateAll()
    {
        try
        {
            _updateAllCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void RefreshUpdateAllButtonText()
    {
        UpdateAllButtonText = UpdateAvailableCount > 0
            ? string.Format(Se.Language.Plugins.UpdateAllXAvailable, UpdateAvailableCount)
            : string.Empty;
    }

    partial void OnUpdateAvailableCountChanged(int value)
    {
        OnPropertyChanged(nameof(HasUpdates));
        OnPropertyChanged(nameof(CanUpdateAll));
    }

    partial void OnIsUpdatingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanUpdateAll));
    }

    private static void OnPluginEnabledChanged(PluginDisplayItem item)
    {
        var disabled = Se.Settings.Plugins.DisabledPluginNames;
        if (item.IsEnabled)
        {
            disabled.Remove(item.Plugin.Manifest.Name);
        }
        else if (!disabled.Contains(item.Plugin.Manifest.Name))
        {
            disabled.Add(item.Plugin.Manifest.Name);
        }

        Se.SaveSettings();
    }

    [RelayCommand]
    private async Task OpenPluginsFolder()
    {
        if (Window == null)
        {
            return;
        }

        Directory.CreateDirectory(Se.PluginsFolder);
        await _folderHelper.OpenFolder(Window, Se.PluginsFolder);
    }

    [RelayCommand]
    private async Task RemovePlugin()
    {
        if (Window == null || SelectedPlugin == null)
        {
            return;
        }

        var item = SelectedPlugin;
        var answer = await MessageBox.Show(
            Window,
            Se.Language.General.Remove,
            string.Format(Se.Language.Plugins.RemovePluginXConfirm, item.Name, Environment.NewLine + item.FolderPath),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            if (!PluginPaths.IsStrictlyInside(Se.PluginsFolder, item.FolderPath))
            {
                throw new InvalidOperationException("Plugin folder is outside the plugins folder: " + item.FolderPath);
            }

            Directory.Delete(item.FolderPath, recursive: true);
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Failed to remove plugin: " + item.Name);
            await MessageBox.Show(
                Window,
                Se.Language.General.Error,
                string.Format(Se.Language.Plugins.CouldNotRemovePluginX, item.Name, exception.Message),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        Se.Settings.Plugins.DisabledPluginNames.Remove(item.Plugin.Manifest.Name);
        Se.Settings.Plugins.Settings.Remove(item.Plugin.Manifest.Name);
        Se.Settings.Plugins.SettingsVersions.Remove(item.Plugin.Manifest.Name);
        Se.SaveSettings();

        Plugins.Remove(item);
        SelectedPlugin = Plugins.FirstOrDefault();
    }

    [RelayCommand]
    private async Task GetPluginsOnline()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<GetPluginsWindow, GetPluginsViewModel>(
            Window, vm => vm.Initialize());

        if (result.InstalledAnything)
        {
            LoadPlugins();
        }
    }

    [RelayCommand]
    private void Close()
    {
        Window?.Close();
    }

    internal void OnKeyDown(KeyEventArgs e) => UiUtil.CloseOnEscapeOrShowHelp(e, Window, "plugin");

    // Cancel an in-flight Update-All loop when the manager window closes — without
    // this, _updateAllCts is never signalled and the per-iteration cancellation
    // guard in UpdateAll is dead code.
    internal void OnClosing()
    {
        try
        {
            _updateAllCts?.Cancel();
            _checkCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
