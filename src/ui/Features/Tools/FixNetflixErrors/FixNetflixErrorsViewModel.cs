using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Files.RestoreAutoBackup;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.PromptFileSaved;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.NetflixQualityCheck;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Timers;

namespace Nikse.SubtitleEdit.Features.Tools.FixNetflixErrors;

public partial class FixNetflixErrorsViewModel : ObservableObject, IClosingCleanup
{
    public class LanguageItem
    {
        public string Code { get; }
        public string Name { get; }

        public LanguageItem(string code, string name)
        {
            Code = code;
            Name = name;
        }

        public override string ToString()
        {
            return Name;
        }

        public static List<LanguageItem> GetAll()
        {
            return Iso639Dash2LanguageCode.List
                .Select(p => new LanguageItem(p.TwoLetterCode, p.EnglishName))
                .OrderBy(p => p.Name)
                .ToList();
        }
    }

    [ObservableProperty] private DisplayFile? _selectedFile;
    [ObservableProperty] private ObservableCollection<LanguageItem> _languages;
    [ObservableProperty] private LanguageItem? _selectedLanguage;
    [ObservableProperty] private ObservableCollection<FixNetflixErrorsItem> _fixes;
    [ObservableProperty] private string _fixesSummaryText = string.Empty;
    [ObservableProperty] private FixNetflixErrorsItem? _selectedFix;
    [ObservableProperty] private string _fixText;
    [ObservableProperty] private bool _fixTextEnabled;
    [ObservableProperty] private bool _isChildrenProgram;
    [ObservableProperty] private bool _isSdh;

    // New: selectable list of Netflix checks
    [ObservableProperty] private ObservableCollection<NetflixCheckDisplayItem> _checks = new();

    public Window? Window { get; set; }

    public bool OkPressed { get; private set; }
    public Subtitle FixedSubtitle { get; private set; }

    private Subtitle _subtitle;
    private string _videoFileName;
    private readonly Timer _timer;
    private volatile bool _isClosing;
    private bool _dirty;
    private NetflixQualityController? _previewController;

    private readonly IWindowService _windowService;
    private readonly IFileHelper _fileHelper;
    private FfmpegMediaInfo2? _mediaInfo;

    public FixNetflixErrorsViewModel(IWindowService windowService, IFileHelper fileHelper)
    {
        _windowService = windowService;
        _fileHelper = fileHelper;

        Languages = new ObservableCollection<LanguageItem>(LanguageItem.GetAll());
        Fixes = new ObservableCollection<FixNetflixErrorsItem>();
        FixText = string.Empty;
        _timer = new Timer(500);
        _timer.Elapsed += TimerElapsed;
        FixedSubtitle = new Subtitle();
        _subtitle = new Subtitle();
        _videoFileName = string.Empty;
    }

    public void Initialize(Subtitle subtitle, string videoFileName)
    {
        // Snapshot with the ids kept: the caller hands over the live working subtitle, which the
        // auto-backup timer rebuilds (fresh paragraph ids) on any tick while this dialog is open.
        // Reading it again at OK time would then hand back ids the caller's row map has never
        // seen, and the id-based apply (#14053) degrades to a full row rebuild that empties the
        // original column. Fix common errors snapshots the same way.
        _subtitle = new Subtitle(subtitle, false);
        _videoFileName = videoFileName;

        _ = Task.Run(() =>
        {
            _mediaInfo = FfmpegMediaInfo2.Parse(videoFileName);
        });

        LoadSettings();
        LoadChecks();
        SetDirty();
    }

    private void LoadChecks()
    {
        Checks.Clear();
        var saved = Se.Settings.Tools.FixNetflixErrors.SelectedRules;
        var hasSaved = saved.Count > 0;
        foreach (var checker in NetflixQualityController.GetAllCheckers())
        {
            var isSelected = !hasSaved || saved.Contains(checker.GetType().Name);
            Checks.Add(new NetflixCheckDisplayItem(checker, checker.Name, isSelected));
        }
    }

    private void LoadSettings()
    {
        IsChildrenProgram = Se.Settings.Tools.FixNetflixErrors.IsChildrenProgram;
        IsSdh = Se.Settings.Tools.FixNetflixErrors.IsSdh;
    }

    private void SaveSettings()
    {
        Se.Settings.Tools.FixNetflixErrors.SelectedRules = Checks
            .Where(c => c.IsSelected)
            .Select(c => c.Checker.GetType().Name)
            .ToList();
        Se.Settings.Tools.FixNetflixErrors.IsChildrenProgram = IsChildrenProgram;
        Se.Settings.Tools.FixNetflixErrors.IsSdh = IsSdh;
        Se.SaveSettings();
    }

    [RelayCommand]
    private async Task GenerateReport()
    {
        if (Window == null || SelectedLanguage == null)
        {
            return;
        }

        if (Fixes.Count == 0)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, Se.Language.Tools.NetflixCheckAndFix.NothingToReport, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var csv = BuildCsvReport(Fixes);
        var fileName = await _fileHelper.PickSaveFile(Window, ".csv", "netflix_report.csv", Se.Language.Tools.NetflixCheckAndFix.SaveNetflixQualityReport);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return;
        }

        if (!await ExportFileWriter.TryWriteAsync(Window, fileName, () => System.IO.File.WriteAllTextAsync(fileName, csv)))
        {
            return;
        }

        _ = await _windowService.ShowDialogAsync<PromptFileSavedWindow, PromptFileSavedViewModel>(Window, vm =>
        {
            vm.Initialize(Se.Language.Tools.NetflixCheckAndFix.NetflixReportSaved, string.Format(Se.Language.Tools.NetflixCheckAndFix.NetFlixQualityReportSavedToX,  fileName), fileName, true, true);
        });
    }

    internal static string BuildCsvReport(IEnumerable<FixNetflixErrorsItem> fixes)
    {
        var csvBuilder = new StringBuilder();
        csvBuilder.AppendLine("LineNumber,TimeCode,Context,Comment");
        foreach (var fix in fixes)
        {
            csvBuilder.AppendLine(fix.Record.ToCsvRow());
        }

        return csvBuilder.ToString();
    }

    [RelayCommand]
    private void Ok()
    {
        SaveSettings();
        OkPressed = true;
        FixedSubtitle = ApplySelectedFixes(_subtitle, Fixes, _previewController);
        Window?.Close();
    }

    internal static Subtitle ApplySelectedFixes(Subtitle subtitle, IEnumerable<FixNetflixErrorsItem> fixes, NetflixQualityController? controller = null)
    {
        var result = new Subtitle(subtitle, false);
        var selected = fixes
            .Where(fix => fix.Apply && fix.CanBeFixed && fix.Record.FixedParagraph != null &&
                          fix.Index >= 0 && fix.Index < subtitle.Paragraphs.Count)
            .ToList();

        // Text first. Every checker proposes its text against the original cue, so a second text
        // fix on the same cue would overwrite the first one. Re-run that checker on the text as
        // it is now and take its proposal for the cue instead (none means it is already satisfied).
        foreach (var fix in selected)
        {
            var original = subtitle.Paragraphs[fix.Index];
            var proposed = fix.Record.FixedParagraph!;
            if (string.Equals(proposed.Text, original.Text, StringComparison.Ordinal))
            {
                continue;
            }

            var target = result.Paragraphs[fix.Index];
            if (string.Equals(target.Text, original.Text, StringComparison.Ordinal) || fix.Checker == null)
            {
                target.Text = proposed.Text;
                continue;
            }

            var rerunText = RerunTextFix(result, target, fix.Checker, controller);
            if (rerunText != null)
            {
                target.Text = rerunText;
            }
        }

        // Then timing: copy only the times a checker changed, so a timing fix keeps the text.
        foreach (var fix in selected)
        {
            var original = subtitle.Paragraphs[fix.Index];
            var proposed = fix.Record.FixedParagraph!;
            var target = result.Paragraphs[fix.Index];
            var start = proposed.StartTime.TotalMilliseconds != original.StartTime.TotalMilliseconds
                ? proposed.StartTime.TotalMilliseconds
                : target.StartTime.TotalMilliseconds;
            var end = proposed.EndTime.TotalMilliseconds != original.EndTime.TotalMilliseconds
                ? proposed.EndTime.TotalMilliseconds
                : target.EndTime.TotalMilliseconds;
            if (end > start)
            {
                target.StartTime.TotalMilliseconds = start;
                target.EndTime.TotalMilliseconds = end;
            }
        }

        result.RemoveEmptyLines();
        return result;
    }

    private static string? RerunTextFix(Subtitle current, Paragraph target, INetflixQualityChecker checker, NetflixQualityController? template)
    {
        var controller = new NetflixQualityController
        {
            Language = template?.Language ?? "en",
            FrameRate = template?.FrameRate ?? Configuration.Settings.General.CurrentFrameRate,
            VideoFileName = template?.VideoFileName ?? string.Empty,
            IsChildrenProgram = template?.IsChildrenProgram ?? false,
            IsSDH = template?.IsSDH ?? false,
        };
        checker.Check(current, controller);

        return controller.Records
            .Where(record => record.CanBeFixed && ReferenceEquals(record.OriginalParagraph, target) && record.FixedParagraph != null)
            .Select(record => record.FixedParagraph!.Text)
            .FirstOrDefault(text => !string.Equals(text, target.Text, StringComparison.Ordinal));
    }

    [RelayCommand]
    private void Cancel()
    {
        Window?.Close();
    }

    [RelayCommand]
    private void ChecksSelectAll()
    {
        foreach (var c in Checks)
        {
            c.IsSelected = true;
        }
        SetDirty();
    }

    [RelayCommand]
    private void ChecksInverseSelection()
    {
        foreach (var c in Checks)
        {
            c.IsSelected = !c.IsSelected;
        }
        SetDirty();
    }

    private void TimerElapsed(object? sender, ElapsedEventArgs e)
    {
        if (_isClosing)
        {
            return;
        }

        _timer.Stop();

        try
        {
            if (_dirty)
            {
                _dirty = false;
                Dispatcher.UIThread.Invoke(GeneratePreview);
            }
        }
        catch
        {
            return;
        }

        // Guard the restart: OnClosingCleanup may have disposed the timer while this handler ran,
        // and Start() on a disposed timer throws ObjectDisposedException (no longer swallowed on
        // modern .NET), crashing the app from a thread-pool thread. (#12739)
        if (!_isClosing)
        {
            _timer.Start();
        }
    }

    /// <summary>
    /// Runs on every close path via the central hook in <see cref="UiUtil.InitializeWindow"/>.
    /// Without it the preview timer kept ticking - and the view model, its subtitle and the closed
    /// window's fix list stayed alive with it - for the rest of the session, once per dialog open.
    /// </summary>
    public void OnClosingCleanup()
    {
        _isClosing = true;
        _timer.StopAndDispose(TimerElapsed);
    }

    private void GeneratePreview()
    {
        // Build selected checks list
        var selectedChecks = Checks.Where(c => c.IsSelected).Select(c => c.Checker).ToList();
        Fixes.Clear();
        FixesSummaryText = string.Empty;

        if (_subtitle.Paragraphs.Count == 0 || selectedChecks.Count == 0)
        {
            return;
        }

        var controller = new NetflixQualityController
        {
            Language = SelectedLanguage?.Code ?? "en",
            FrameRate = (double)(_mediaInfo?.FramesRate ?? (decimal)Configuration.Settings.General.CurrentFrameRate),
            VideoFileName = _videoFileName,
            IsChildrenProgram = IsChildrenProgram,
            IsSDH = IsSdh,
        };

        // Run the checks one at a time so every row knows which checker produced it: applying
        // several text fixes to one cue re-runs the later checkers on the already fixed text.
        var records = new List<(NetflixQualityController.Record Record, INetflixQualityChecker Checker)>();
        foreach (var checker in selectedChecks)
        {
            controller.RunChecks(_subtitle, new List<INetflixQualityChecker> { checker });
            records.AddRange(controller.Records.Select(record => (record, checker)));
        }

        _previewController = controller;

        var paragraphIndexes = new Dictionary<Paragraph, int>(_subtitle.Paragraphs.Count);
        for (var index = 0; index < _subtitle.Paragraphs.Count; index++)
        {
            paragraphIndexes.TryAdd(_subtitle.Paragraphs[index], index);
        }

        foreach (var (record, checker) in records.OrderBy(r => r.Record.OriginalParagraph?.Number ?? 0))
        {
            var original = record.OriginalParagraph;
            var index = original != null && paragraphIndexes.TryGetValue(original, out var cueIndex) ? cueIndex : -1;
            var proposed = record.FixedParagraph;
            var before = original?.Text ?? record.Context;
            var after = string.Empty;
            var canBeFixed = false;

            if (index >= 0 && proposed != null)
            {
                var textChanged = !string.Equals(before, proposed.Text, StringComparison.Ordinal);
                var timesChanged = original!.StartTime.TotalMilliseconds != proposed.StartTime.TotalMilliseconds ||
                                   original.EndTime.TotalMilliseconds != proposed.EndTime.TotalMilliseconds;
                canBeFixed = record.CanBeFixed && (textChanged || timesChanged);

                if (textChanged)
                {
                    after = proposed.Text;
                }
                else if (timesChanged)
                {
                    before = original.StartTime.ToDisplayString() + " --> " + original.EndTime.ToDisplayString();
                    after = proposed.StartTime.ToDisplayString() + " --> " + proposed.EndTime.ToDisplayString();
                }
            }

            var item = new FixNetflixErrorsItem(canBeFixed, index, before, after, record, checker);
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(FixNetflixErrorsItem.Apply))
                {
                    UpdateFixesSummary();
                }
            };
            Fixes.Add(item);
        }

        UpdateFixesSummary();
    }

    private void UpdateFixesSummary()
    {
        FixesSummaryText = Fixes.Count == 0
            ? string.Empty
            : string.Format(Se.Language.Tools.FixCommonErrors.XFixesYSelected, Fixes.Count, Fixes.Count(f => f.Apply));
    }

    partial void OnSelectedLanguageChanged(LanguageItem? value)
    {
        SetDirty();
    }

    partial void OnIsChildrenProgramChanged(bool value)
    {
        SetDirty();
    }

    partial void OnIsSdhChanged(bool value)
    {
        SetDirty();
    }

    internal void OnKeyDown(KeyEventArgs e) => UiUtil.CloseOnEscapeOrShowHelp(e, Window, "features/netflix-errors");

    public void OnLoaded(RoutedEventArgs routedEventArgs)
    {
        var languageCode = LanguageAutoDetect.AutoDetectGoogleLanguageOrNull(_subtitle) ?? "en";
        SelectedLanguage = Languages.FirstOrDefault(l => l.Code == languageCode) ??
            Languages.FirstOrDefault(l => l.Code == "en");

        _timer.Start();

        if (Checks.Count == 0)
        {
            LoadChecks();
        }

        SetDirty();
    }

    public void SetDirty()
    {
        _dirty = true;
    }
}