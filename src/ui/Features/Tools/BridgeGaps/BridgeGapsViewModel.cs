using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Options.Settings.MinGapCalculate;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Tools.BridgeGaps;

public partial class BridgeGapsViewModel : ObservableObject, IClosingCleanup
{
    [ObservableProperty] private ObservableCollection<BridgeGapDisplayItem> _subtitles;
    [ObservableProperty] private BridgeGapDisplayItem? _selectedSubtitle;
    [ObservableProperty] private int _bridgeGapsSmallerThanMsOrFrames;
    [ObservableProperty] private int _minGapMsOrFrames;
    [ObservableProperty] private int _percentForLeft;
    [ObservableProperty] private string _statusText;
    [ObservableProperty] private ObservableCollection<SubtitleLineViewModel> _allSubtitles;

    /// <summary>Frame mode: both boxes hold frames, like Subtitle Edit 4 (#14959).</summary>
    public bool IsFrameMode { get; }

    /// <summary>The calculator gives milliseconds, so it is only offered when the boxes hold milliseconds.</summary>
    public bool IsMsMode => !IsFrameMode;

    public string BridgeGapsSmallerThanLabel { get; }
    public string MinGapLabel { get; }

    public Window? Window { get; set; }

    public bool OkPressed { get; private set; }

    private readonly DispatcherTimer _timerUpdatePreview = new() { Interval = System.TimeSpan.FromMilliseconds(500) };
    private bool _dirty;
    private readonly List<SubtitleLineViewModel> _selectedRows = new();
    private readonly HashSet<int> _skipGapAfter = new();
    private readonly IWindowService _windowService;

    public BridgeGapsViewModel(IWindowService windowService)
    {
        _windowService = windowService;
        IsFrameMode = Se.Settings.General.UseFrameMode;
        BridgeGapsSmallerThanLabel = IsFrameMode
            ? Se.Language.Tools.BridgeGaps.BridgeGapsSmallerThanFrames
            : Se.Language.Tools.BridgeGaps.BridgeGapsSmallerThan;
        MinGapLabel = IsFrameMode
            ? Se.Language.Tools.BridgeGaps.MinGapFrames
            : Se.Language.Tools.BridgeGaps.MinGap;
        Subtitles = new ObservableCollection<BridgeGapDisplayItem>();
        AllSubtitles = new ObservableCollection<SubtitleLineViewModel>();
        BridgeGapsSmallerThanMsOrFrames = 500;
        MinGapMsOrFrames = 10;
        StatusText = string.Empty;

        LoadSettings();

        _timerUpdatePreview.Tick += TimerUpdatePreviewElapsed;
    }

    private void TimerUpdatePreviewElapsed(object? sender, System.EventArgs e)
    {
        if (_dirty)
        {
            UpdatePreview();
        }
    }

    public void OnClosingCleanup()
    {
        _timerUpdatePreview.Stop();
        _timerUpdatePreview.Tick -= TimerUpdatePreviewElapsed;
    }

    private void UpdatePreview()
    {
        _dirty = false;
        var infoById = new Dictionary<string, string>();
        var fixedIndexes = new List<int>(Subtitles.Count);
        // The boxes hold frames only in frame mode, where the labels say so and the values load
        // from their own frame keys. Converting the millisecond keys as if they were frames
        // turned the 2000 ms default into 80 000 ms at 25 fps.
        var minMsBetweenLines = IsFrameMode ? SubtitleFormat.FramesToMilliseconds(MinGapMsOrFrames) : MinGapMsOrFrames;
        var maxMs = IsFrameMode ? SubtitleFormat.FramesToMilliseconds(BridgeGapsSmallerThanMsOrFrames) : BridgeGapsSmallerThanMsOrFrames;

        var allSubtitles = new ObservableCollection<SubtitleLineViewModel>(AllSubtitles.Select(p => new SubtitleLineViewModel(p)));
        var fixedCount = DurationsBridgeGaps2.BridgeGaps(allSubtitles, minMsBetweenLines, PercentForLeft, maxMs, fixedIndexes, infoById, Configuration.Settings.General.UseTimeFormatHHMMSSFF, _skipGapAfter);

        Subtitles.Clear();
        foreach (var line in allSubtitles)
        {
            Subtitles.Add(new BridgeGapDisplayItem(line));
        }

        for (var i = 0; i < Subtitles.Count - 1; i++)
        {
            if (_skipGapAfter.Contains(i))
            {
                continue;
            }

            var cur = Subtitles[i];
            if (!infoById.TryGetValue(cur.SubtitleLineViewModel.Id.ToString(), out var info))
            {
                var gap = Subtitles[i + 1].StartTime.TotalMilliseconds - cur.EndTime.TotalMilliseconds;
                info = Configuration.Settings.General.UseTimeFormatHHMMSSFF
                    ? $"{SubtitleFormat.MillisecondsToFrames(gap)}"
                    : $"{gap / TimeCode.BaseUnit:0.000}";
            }

            cur.InfoText = info;
        }

        StatusText = string.Format(Se.Language.Tools.BridgeGaps.NumberOfSmallGapsBridgedX, fixedCount);
    }

    public void Initialize(IEnumerable<SubtitleLineViewModel> subtitles, IReadOnlySet<SubtitleLineViewModel>? selected = null)
    {
        _selectedRows.Clear();
        _skipGapAfter.Clear();
        if (selected != null)
        {
            // Keep grid order and mark breaks so separate selections never become neighbours.
            foreach (var row in subtitles)
            {
                if (selected.Contains(row))
                {
                    _selectedRows.Add(row);
                }
                else if (_selectedRows.Count > 0)
                {
                    _skipGapAfter.Add(_selectedRows.Count - 1);
                }
            }

            subtitles = _selectedRows;
        }

        AllSubtitles.Clear();
        AllSubtitles.AddRange(subtitles.Select(p => new SubtitleLineViewModel(p)));
        _dirty = true;
        _timerUpdatePreview.Start();
    }

    public void ApplySelectedTimes()
    {
        for (var i = 0; i < _selectedRows.Count; i++)
        {
            var preview = Subtitles[i].SubtitleLineViewModel;
            _selectedRows[i].SetTimes(preview.StartTime, preview.EndTime);
        }
    }

    private void LoadSettings()
    {
        BridgeGapsSmallerThanMsOrFrames = Se.Settings.Tools.BridgeGaps.GetBridgeGapsSmallerThan(IsFrameMode);
        MinGapMsOrFrames = Se.Settings.Tools.BridgeGaps.GetMinGap(IsFrameMode);
        PercentForLeft = Se.Settings.Tools.BridgeGaps.PercentForLeft;
    }

    private void SaveSettings()
    {
        Se.Settings.Tools.BridgeGaps.SetBridgeGapsSmallerThan(BridgeGapsSmallerThanMsOrFrames, IsFrameMode);
        Se.Settings.Tools.BridgeGaps.SetMinGap(MinGapMsOrFrames, IsFrameMode);
        Se.Settings.Tools.BridgeGaps.PercentForLeft = PercentForLeft;

        Se.SaveSettings();
    }

    [RelayCommand]
    private void Ok()
    {
        // The caller reads Subtitles as soon as the dialog closes. Never queue the final result.
        _timerUpdatePreview.Stop();
        UpdatePreview();
        SaveSettings();
        OkPressed = true;
        Window?.Close();
    }

    /// <summary>
    /// Style guides give these gaps in frames. In millisecond mode, offer the settings' frame rate
    /// calculator (as Apply min gap does) instead of making the user do the sum.
    /// </summary>
    [RelayCommand]
    private async Task CalculateBridgeGapsSmallerThanMs()
    {
        if (Window == null)
        {
            return;
        }

        var viewModel = await _windowService.ShowDialogAsync<MinGapCalculateWindow, MinGapCalculateViewModel>(
            Window,
            vm => vm.Initialize(
                SubtitleFormat.MillisecondsToFrames(BridgeGapsSmallerThanMsOrFrames),
                Se.Language.Tools.BridgeGaps.BridgeGapsSmallerThan,
                Se.Language.Tools.BridgeGaps.BridgeGapsSmallerThanFrames,
                Se.Language.Tools.BridgeGaps.UseXMsAsBridgeGapsSmallerThan));

        if (viewModel.OkPressed)
        {
            BridgeGapsSmallerThanMsOrFrames = viewModel.MinGapMs;
            _dirty = true;
        }
    }

    [RelayCommand]
    private async Task CalculateMinGapMs()
    {
        if (Window == null)
        {
            return;
        }

        var viewModel = await _windowService.ShowDialogAsync<MinGapCalculateWindow, MinGapCalculateViewModel>(
            Window,
            vm => vm.Initialize(SubtitleFormat.MillisecondsToFrames(MinGapMsOrFrames)));

        if (viewModel.OkPressed)
        {
            MinGapMsOrFrames = viewModel.MinGapMs;
            _dirty = true;
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        Window?.Close();
    }

    internal void OnKeyDown(KeyEventArgs e) => UiUtil.CloseOnEscapeOrShowHelp(e, Window, "features/bridge-gaps");

    internal void ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        _dirty = true;
    }
}