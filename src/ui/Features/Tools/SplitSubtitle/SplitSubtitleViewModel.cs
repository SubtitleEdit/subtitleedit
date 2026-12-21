using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Interfaces;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.Media;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.IO;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Tools.SplitSubtitle;

public partial class SplitSubtitleViewModel : ObservableObject, IClosingCleanup
{
    [ObservableProperty] private ObservableCollection<SplitDisplayItem> _splitItems;
    [ObservableProperty] private SplitDisplayItem? _selectedSpiltItem;
    [ObservableProperty] private bool _splitByLines;
    [ObservableProperty] private bool _splitByCharacters;
    [ObservableProperty] private bool _splitByTime;
    [ObservableProperty] private int _numberOfEqualParts;
    [ObservableProperty] private string _subtitleInfo;
    [ObservableProperty] private string _outputFolder;
    [ObservableProperty] private ObservableCollection<SubtitleFormat> _formats;
    [ObservableProperty] private SubtitleFormat? _selectedSubtitleFormat;
    [ObservableProperty] private ObservableCollection<TextEncoding> _encodings;
    [ObservableProperty] private TextEncoding? _selectedEncoding;
    [ObservableProperty] private int _partsMax;

    public Window? Window { get; set; }

    public bool OkPressed { get; private set; }

    private readonly IFolderHelper _folderHelper;
    private readonly IWindowService _windowService;

    private Subtitle _subtitle;
    private string _subtitleFileName;
    private readonly SubtitleFileWriter _writer = new();
    private readonly DispatcherTimer _timerUpdatePreview = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool _dirty;
    private bool _loading;

    public SplitSubtitleViewModel(IFolderHelper folderHelper, IWindowService windowService)
    {
        _folderHelper = folderHelper;
        _windowService = windowService;

        SplitItems = new ObservableCollection<SplitDisplayItem>();
        Formats = new ObservableCollection<SubtitleFormat>(SubtitleFormatHelper.GetSubtitleFormatsWithFavoritesAtTop());

        // Both are written on OK but were never read back, so the dialog always reopened on the
        // first entry in the list instead of what the user last split with.
        SelectedSubtitleFormat = Formats.FirstOrDefault(p => p.Name == Se.Settings.Tools.SplitSubtitleFormat)
                                 ?? Formats[0];
        Encodings = new ObservableCollection<TextEncoding>(EncodingHelper.GetEncodings());
        SelectedEncoding = Encodings.FirstOrDefault(p => p.DisplayName == Se.Settings.Tools.SplitSubtitleEncoding)
                           ?? Encodings[0];
        OutputFolder = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        SubtitleInfo = string.Empty;
        SplitByLines = true;
        NumberOfEqualParts = 1;
        PartsMax = 1;

        _subtitle = new Subtitle();
        _loading = true;
        _subtitleFileName = string.Empty;

        LoadSettings();

        _timerUpdatePreview.Tick += TimerUpdatePreviewElapsed;
    }

    partial void OnSelectedSubtitleFormatChanged(SubtitleFormat? value) => SetDirty();

    private void TimerUpdatePreviewElapsed(object? sender, EventArgs e)
    {
        if (_dirty)
        {
            UpdateSplit();
        }
    }

    public void OnClosingCleanup()
    {
        _timerUpdatePreview.Stop();
        _timerUpdatePreview.Tick -= TimerUpdatePreviewElapsed;
    }

    public void Initialize(string fileName, Subtitle subtitle)
    {
        PartsMax = subtitle.Paragraphs.Count;
        _subtitleFileName = fileName;
        _subtitle = subtitle;

        // Default the output to the source subtitle's own folder - that's where users splitting a
        // file for translation expect the parts to land. Falls back to the loaded/Desktop folder
        // for untitled subtitles.
        if (!string.IsNullOrEmpty(fileName))
        {
            var folder = Path.GetDirectoryName(fileName);
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
            {
                OutputFolder = folder;
            }
        }

        _timerUpdatePreview.Start();
        SetDirty();
    }

    private void LoadSettings()
    {
        NumberOfEqualParts = Math.Min(PartsMax, Se.Settings.Tools.SplitNumberOfEqualParts);

        OutputFolder = Se.Settings.Tools.SplitOutputFolder;
        if (string.IsNullOrEmpty(OutputFolder) || !Directory.Exists(OutputFolder))
        {
            OutputFolder = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        }

        SplitByLines = Se.Settings.Tools.SplitByLines;
        SplitByCharacters = Se.Settings.Tools.SplitByCharacters;
        SplitByTime = Se.Settings.Tools.SplitByTime;

        if (SplitByLines)
        {
            SplitByLines = true;
        }
        else if (SplitByCharacters)
        {
            SplitByCharacters = true;
        }
        else if (SplitByTime)
        {
            SplitByTime = true;
        }
        else
        {
            SplitByLines = true;
        }
    }

    private void SaveSettings()
    {
        Se.Settings.Tools.SplitNumberOfEqualParts = NumberOfEqualParts;
        Se.Settings.Tools.SplitOutputFolder = OutputFolder;
        Se.Settings.Tools.SplitByLines = SplitByLines;
        Se.Settings.Tools.SplitByCharacters = SplitByCharacters;
        Se.Settings.Tools.SplitByTime = SplitByTime;
        Se.Settings.Tools.SplitSubtitleFormat = SelectedSubtitleFormat?.Name ?? string.Empty;
        Se.Settings.Tools.SplitSubtitleEncoding = SelectedEncoding?.DisplayName ?? string.Empty;

        Se.SaveSettings();
    }

    [RelayCommand]
    private async Task Browse()
    {
        if (Window == null)
        {
            return;
        }

        var folder = await _folderHelper.PickFolderAsync(Window, Se.Language.General.PickOutputFolder);
        if (!string.IsNullOrEmpty(folder))
        {
            OutputFolder = folder;
        }
    }

    [RelayCommand]
    private void OpenFolder()
    {
        if (Window == null)
        {
            return;
        }

        _folderHelper.OpenFolder(Window, OutputFolder);
    }

    [RelayCommand]
    private async Task Ok()
    {
        if (Window == null || SelectedSubtitleFormat == null || SelectedEncoding == null)
        {
            return;
        }

        // A format or part-count change can still be waiting for the preview timer. Use one
        // snapshot for the overwrite prompt, the actual writes and the completion dialog.
        var parts = UpdateSplit();
        if (parts.Count == 0)
        {
            return;
        }

        var folder = OutputFolder;
        var format = SelectedSubtitleFormat;
        var encoding = SelectedEncoding;
        var paths = SplitItems.Select(item => Path.Combine(folder, item.FileName)).ToList();
        var existingFiles = paths.Where(File.Exists).ToList();
        if (existingFiles.Count > 0)
        {
            var message = existingFiles.Count == 1
                ? string.Format(Se.Language.General.FileXAlreadyExists, existingFiles[0])
                : string.Format(Se.Language.General.OverwriteFilesInFolderX, folder) + Environment.NewLine + Environment.NewLine +
                  string.Join(Environment.NewLine, existingFiles.Select(Path.GetFileName));
            var answer = await MessageBox.Show(
                Window,
                Se.Language.General.OverwriteQuestion,
                message,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        SaveSettings();

        for (var i = 0; i < parts.Count; i++)
        {
            var error = Se.Language.General.UnknownError;
            try
            {
                if (await SavePartAsync(paths[i], parts[i], format, encoding))
                {
                    continue;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            await MessageBox.Show(Window, Se.Language.General.Error,
                string.Format(Se.Language.General.CouldNotSaveFileXErrorY, paths[i], error), MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        await _windowService.ShowDialogAsync<PartsSavedWindow, PartsSavedViewModel>(Window, vm =>
        {
            vm.Initialize(folder, parts.Count, format);
        });

        OkPressed = true;
        Window?.Close();
    }

    internal async Task<bool> SavePartAsync(string path, Subtitle part, SubtitleFormat format, TextEncoding encoding)
    {
        if (format is IBinaryPersistableSubtitle binary)
        {
            return await _writer.WriteBinaryAsync(path, part, binary, _subtitle.OriginalFormat);
        }

        await _writer.WriteTextAsync(path, part.ToText(format), encoding);
        return true;
    }

    [RelayCommand]
    private void Cancel()
    {
        Window?.Close();
    }

    internal List<Subtitle> UpdateSplit()
    {
        _dirty = false;
        if (string.IsNullOrEmpty(OutputFolder) || !Directory.Exists(OutputFolder))
        {
            OutputFolder = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        }

        var format = SelectedSubtitleFormat ?? new SubRip();
        var fileNameNoExt = Path.GetFileNameWithoutExtension(_subtitleFileName);
        if (string.IsNullOrWhiteSpace(fileNameNoExt))
        {
            fileNameNoExt = Se.Language.General.Untitled;
        }

        // calculate max parts
        if (SplitByLines)
        {
            PartsMax = Math.Max(1, _subtitle.Paragraphs.Count);
        }
        else if (SplitByCharacters)
        {
            var total = 0;
            foreach (var p in _subtitle.Paragraphs)
            {
                total += HtmlUtil.RemoveHtmlTags(p.Text, true).Length;
            }
            PartsMax = Math.Max(1, Math.Min(total, _subtitle.Paragraphs.Count));
        }
        else if (SplitByTime)
        {
            var totalSeconds = 0.0;
            if (_subtitle.Paragraphs.Count > 0)
            {
                totalSeconds = _subtitle.Paragraphs[_subtitle.Paragraphs.Count - 1].EndTime.TotalSeconds - _subtitle.Paragraphs[0].StartTime.TotalSeconds;
            }
            PartsMax = Math.Max(1, Math.Min((int)(totalSeconds / 5), _subtitle.Paragraphs.Count));
        }

        if (_loading)
        {
            NumberOfEqualParts = Math.Min(PartsMax, Se.Settings.Tools.SplitNumberOfEqualParts);
            _loading = false;
        }

        if (NumberOfEqualParts <= 1)
        {
            NumberOfEqualParts = 1;
        }

        var mode = SplitByCharacters
            ? SubtitleSplitter.SplitMode.Characters
            : SplitByTime
                ? SubtitleSplitter.SplitMode.Time
                : SubtitleSplitter.SplitMode.Lines;

        // Build the parts and the preview rows from the same source, so the displayed part count
        // always matches the number of files written on OK.
        var parts = SubtitleSplitter.Split(_subtitle, NumberOfEqualParts, mode);

        SplitItems.Clear();
        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            var size = 0;
            foreach (var p in part.Paragraphs)
            {
                size += HtmlUtil.RemoveHtmlTags(p.Text, true).Length;
            }

            SplitItems.Add(new SplitDisplayItem()
            {
                Lines = part.Paragraphs.Count,
                Characters = size,
                FileName = PartName(fileNameNoExt, i + 1, format.Extension)
            });
        }

        return parts;
    }

    public void SetDirty()
    {
        _dirty = true;
    }

    internal void KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Window?.Close();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/split-subtitle");
        }
    }

    internal static string PartName(string stem, int number, string extension)
    {
        var title = SubtitleFileNameLanguage.Parse(stem, includeEnglishNames: true).BaseName;
        return FileNameLengthHelper.Fit(title, stem[title.Length..] + ".Part" + number + extension);
    }
}