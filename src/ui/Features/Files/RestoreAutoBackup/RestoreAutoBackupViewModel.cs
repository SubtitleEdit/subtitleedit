using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.Features.Shared;

namespace Nikse.SubtitleEdit.Features.Files.RestoreAutoBackup;

public partial class RestoreAutoBackupViewModel : ObservableObject, IClosingCleanup
{
    [ObservableProperty] private bool _isOkButtonEnabled;
    [ObservableProperty] private DisplayFile? _selectedFile;
    [ObservableProperty] private ObservableCollection<DisplayFile> _files;
    [ObservableProperty] private bool _isEmptyFilesVisible;

    [ObservableProperty] private string _fileFilter = string.Empty;
    [ObservableProperty] private string _previewSummary = string.Empty;
    [ObservableProperty] private string _previewText = string.Empty;
    [ObservableProperty] private string _differences = string.Empty;
    [ObservableProperty] private bool _hasCurrentSubtitle;
    private readonly List<DisplayFile> _allFiles = new();
    private Subtitle? _current;
    private CancellationTokenSource? _previewCancellation;
    private bool _previewEnabled;
    internal Task PreviewTask { get; private set; } = Task.CompletedTask;

    [ObservableProperty] private int _selectedTabIndex;
    [ObservableProperty] private DisplayFile? _selectedSettingsFile;
    [ObservableProperty] private ObservableCollection<DisplayFile> _settingsFiles;
    [ObservableProperty] private bool _isRestoreSettingsEnabled;
    [ObservableProperty] private bool _isSettingsFilesVisible;
    [ObservableProperty] private string _settingsBackupInfo = string.Empty;
    [ObservableProperty] private string _lastSettingsBackupText = string.Empty;

    public Window? Window { get; set; }
    public string? RestoreFileName { get; set; }

    public bool OkPressed { get; private set; }

    /// <summary>Set when a settings backup was restored into <see cref="Se.Settings"/> while the window was open.</summary>
    public bool SettingsRestored { get; private set; }

    private readonly IAutoBackupService _autoBackupService;
    private readonly IFolderHelper _folderHelper;

    public RestoreAutoBackupViewModel(IAutoBackupService autoBackupService, IFolderHelper folderHelper)
    {
        _autoBackupService = autoBackupService;
        _folderHelper = folderHelper;
        Files = new ObservableCollection<DisplayFile>();
        SettingsFiles = new ObservableCollection<DisplayFile>();
        Initialize();
    }

    private void Initialize()
    {
        var files = new List<DisplayFile>();
        foreach (var fileName in _autoBackupService.GetAutoBackupFiles())
        {
            var displayFile = MakeDisplayFile(fileName);
            if (displayFile != null)
            {
                files.Add(displayFile);
            }
        }

        _allFiles.AddRange(files.OrderByDescending(f => f.DateAndTime));
        FilterFiles();
        LoadSettingsBackups();
    }

    partial void OnFileFilterChanged(string value) => FilterFiles();

    private void FilterFiles()
    {
        var selected = SelectedFile;
        var filter = FileFilter?.Trim() ?? string.Empty;
        Files = new ObservableCollection<DisplayFile>(_allFiles.Where(file =>
            (file.FileName + file.Extension).Contains(filter, StringComparison.OrdinalIgnoreCase)));
        SelectedFile = selected != null && Files.Contains(selected) ? selected : Files.FirstOrDefault();
        IsEmptyFilesVisible = Files.Count > 0 && filter.Length == 0;
    }

    internal void InitializePreview(Subtitle? current)
    {
        _current = current;
        HasCurrentSubtitle = current != null;
        _previewEnabled = true;
        PreviewTask = RefreshPreviewAsync();
    }

    private async Task RefreshPreviewAsync()
    {
        _previewCancellation?.Cancel();
        PreviewSummary = PreviewText = Differences = string.Empty;
        if (!_previewEnabled || SelectedFile is not { } file)
        {
            return;
        }

        using var cancellation = new CancellationTokenSource();
        _previewCancellation = cancellation;
        var token = cancellation.Token;
        PreviewSummary = Se.Language.General.PleaseWait;
        try
        {
            // Moving through the grid with the keyboard should only parse the settled selection.
            await Task.Delay(120, token);
            var preview = await Task.Run(() => BackupPreview.Load(file.FullPath, _current, token), token);
            token.ThrowIfCancellationRequested();
            PreviewSummary = preview.Summary;
            PreviewText = preview.Text;
            Differences = preview.Differences;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            if (!token.IsCancellationRequested)
            {
                PreviewSummary = Se.Language.General.UnableToGeneratePreview;
            }
        }
        finally
        {
            if (_previewCancellation == cancellation)
            {
                _previewCancellation = null;
            }
        }
    }

    public void OnClosingCleanup()
    {
        _previewEnabled = false;
        _previewCancellation?.Cancel();
    }

    private static DisplayFile? MakeDisplayFile(string fileName)
    {
        var path = Path.GetFileName(fileName);
        if (string.IsNullOrEmpty(path) || path.Length < 19)
        {
            return null;
        }

        var fileInfo = new FileInfo(fileName);
        var displayDate = path[..19].Replace('_', ' ');
        displayDate = displayDate.Remove(13, 1).Insert(13, ":");
        displayDate = displayDate.Remove(16, 1).Insert(16, ":");

        return new DisplayFile(fileName, displayDate, Utilities.FormatBytesToDisplayFileSize(fileInfo.Length));
    }

    private void LoadSettingsBackups()
    {
        var files = new List<DisplayFile>();
        foreach (var fileName in _autoBackupService.GetSettingsBackupFiles())
        {
            var displayFile = MakeDisplayFile(fileName);
            if (displayFile != null)
            {
                files.Add(displayFile);
            }
        }

        SettingsFiles.Clear();
        foreach (var file in files.OrderByDescending(f => f.DateAndTime))
        {
            SettingsFiles.Add(file);
        }

        IsSettingsFilesVisible = SettingsFiles.Count > 0;
        SelectedSettingsFile = SettingsFiles.FirstOrDefault();
        IsRestoreSettingsEnabled = SelectedSettingsFile != null;

        var l = Se.Language.File.RestoreAutoBackup;
        var general = Se.Settings.General;
        var maxCount = Math.Max(1, general.SettingsBackupMaxCount);
        SettingsBackupInfo = !general.SettingsBackupOn
            ? l.SettingsBackupOff
            : general.SettingsBackupIntervalDays <= 0
                ? string.Format(l.SettingsBackupInfoEveryStart, maxCount)
                : string.Format(l.SettingsBackupInfo, general.SettingsBackupIntervalDays, maxCount);
        LastSettingsBackupText = SelectedSettingsFile != null
            ? string.Format(l.LastSettingsBackupX, SettingsFiles[0].DateAndTime)
            : l.NoSettingsBackupsYet;
    }

    [RelayCommand]
    private async Task DeleteAllFiles()
    {
        if (Window == null || !string.IsNullOrWhiteSpace(FileFilter))
        {
            return;
        }

        var answer = MessageBoxResult.Yes;
        if (Se.Settings.General.PromptBeforeDelete)
        {
            answer = await MessageBox.Show(
                Window,
                Se.Language.General.Delete,
                 Se.Language.File.RestoreAutoBackup.DeleteAllSubtitleBackups,
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);
        }
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        // A single locked/read-only file must not abort the sweep and leave the list
        // claiming everything was deleted - keep what could not be removed.
        var remaining = DeleteFiles(_allFiles);
        _allFiles.Clear();
        _allFiles.AddRange(remaining);
        FilterFiles();
    }

    private static List<DisplayFile> DeleteFiles(IEnumerable<DisplayFile> files)
    {
        var remaining = new List<DisplayFile>();
        foreach (var file in files)
        {
            try
            {
                File.Delete(file.FullPath);
            }
            catch (Exception exception)
            {
                Se.LogError(exception, "Could not delete auto-backup file " + file.FullPath);
                remaining.Add(file);
            }
        }

        return remaining;
    }

    [RelayCommand]
    private async Task RestoreFile()
    {
        if (SelectedFile is not { } file || Window == null || !File.Exists(file.FullPath))
        {
            return;
        }
        var answer = await MessageBox.Show(
            Window,
            Se.Language.File.RestoreAutoBackup.RestoreAutoBackupFile,
            string.Format(Se.Language.File.RestoreAutoBackup.RestoreXFromY, file.FileName, file.DateAndTime),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        OkPressed = true;
        RestoreFileName = file.FullPath;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        Window?.Close();
    }

    [RelayCommand]
    private async Task OpenFolder()
    {
        await OpenFolder(Se.AutoBackupFolder);
    }

    [RelayCommand]
    private async Task OpenSettingsFolder()
    {
        await OpenFolder(Se.SettingsBackupFolder);
    }

    private async Task OpenFolder(string folder)
    {
        if (Window == null)
        {
            return;
        }

        if (!Directory.Exists(folder))
        {
            try
            {
                Directory.CreateDirectory(folder);
            }
            catch
            {
                return;
            }
        }

        await _folderHelper.OpenFolder(Window, folder);
    }

    [RelayCommand]
    private async Task BackupSettingsNow()
    {
        if (Window == null)
        {
            return;
        }

        // Persist first so the snapshot holds what the user sees, not the last written file.
        string? backupFileName = null;
        try
        {
            Se.SaveSettings();
            backupFileName = await Task.Run(() => _autoBackupService.BackupSettingsNow());
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Could not back up settings");
        }

        LoadSettingsBackups();
        if (backupFileName != null)
        {
            SelectedSettingsFile = SettingsFiles.FirstOrDefault(f => f.FullPath == backupFileName) ?? SelectedSettingsFile;
        }
    }

    [RelayCommand]
    private async Task RestoreSettings()
    {
        if (SelectedSettingsFile is not { } file || Window == null || !File.Exists(file.FullPath))
        {
            return;
        }

        var l = Se.Language.File.RestoreAutoBackup;
        var answer = await MessageBox.Show(
            Window,
            l.RestoreSettings,
            string.Format(l.RestoreSettingsFromX, file.DateAndTime),
            MessageBoxButtons.YesNoCancel,
            MessageBoxIcon.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        string? restoreFileName = null;
        try
        {
            // Restore from a temp copy: the safety backup below prunes the folder to the
            // configured count, which deletes the oldest backup - possibly the picked one.
            restoreFileName = Path.GetTempFileName();
            File.Copy(file.FullPath, restoreFileName, overwrite: true);

            // Safety net: the settings being replaced get their own backup, so a wrong pick
            // is itself undoable from this list.
            Se.SaveSettings();
            _autoBackupService.BackupSettingsNow();

            // Load into the live Se.Settings and write it back: the main window saves
            // settings on exit, so a plain file copy would be overwritten by the old
            // in-memory state a moment later. TryLoadSettings, not LoadSettings: the latter
            // swaps in defaults when the file does not parse, which would wipe every setting
            // and then persist the wipe below.
            if (!Se.TryLoadSettings(restoreFileName))
            {
                LoadSettingsBackups();
                await MessageBox.Show(Window, l.RestoreSettings, string.Format(l.SettingsRestoreFailed, l.SettingsBackupNotValid), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            Se.SaveSettings();
            SettingsRestored = true;
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Could not restore settings from " + file.FullPath);
            LoadSettingsBackups();
            await MessageBox.Show(Window, l.RestoreSettings, string.Format(l.SettingsRestoreFailed, exception.Message), MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        finally
        {
            if (restoreFileName != null)
            {
                try
                {
                    File.Delete(restoreFileName);
                }
                catch
                {
                    // ignore
                }
            }
        }

        LoadSettingsBackups();
        await MessageBox.Show(Window, l.RestoreSettings, l.SettingsRestored, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    [RelayCommand]
    private async Task DeleteAllSettingsFiles()
    {
        if (Window == null)
        {
            return;
        }

        var answer = MessageBoxResult.Yes;
        if (Se.Settings.General.PromptBeforeDelete)
        {
            answer = await MessageBox.Show(
                Window,
                Se.Language.General.Delete,
                Se.Language.File.RestoreAutoBackup.DeleteAllSettingsBackups,
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);
        }
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        DeleteFiles(SettingsFiles);
        LoadSettingsBackups();
    }

    internal void OnKeyDown(KeyEventArgs e) => UiUtil.CloseOnEscapeOrShowHelp(e, Window, "features/file", "restore-auto-backup");

    /// <summary>
    /// Follows the selection itself instead of only the grid's SelectionChanged event: the
    /// row the grid picks on its own (AlwaysSelected) raises no event, which left Restore
    /// disabled while row 0 looked selected.
    /// </summary>
    partial void OnSelectedFileChanged(DisplayFile? value)
    {
        IsOkButtonEnabled = value != null;
        PreviewTask = RefreshPreviewAsync();
    }

    partial void OnSelectedSettingsFileChanged(DisplayFile? value)
    {
        IsRestoreSettingsEnabled = value != null;
    }

    public void GridSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        IsOkButtonEnabled = SelectedFile != null;
    }

    public void SettingsGridSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        IsRestoreSettingsEnabled = SelectedSettingsFile != null;
    }
}
