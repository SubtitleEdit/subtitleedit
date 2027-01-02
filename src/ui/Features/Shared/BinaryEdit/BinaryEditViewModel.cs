using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Controls.VideoPlayer;
using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.ContainerFormats;
using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;
using Nikse.SubtitleEdit.Core.ContainerFormats.Mp4;
using Nikse.SubtitleEdit.Core.ContainerFormats.Mp4.Boxes;
using Nikse.SubtitleEdit.Core.ContainerFormats.TransportStream;
using Nikse.SubtitleEdit.Core.Interfaces;
using Nikse.SubtitleEdit.Core.VobSub;
using Nikse.SubtitleEdit.Features.Ocr;
using Nikse.SubtitleEdit.Features.Ocr.OcrSubtitle;
using Nikse.SubtitleEdit.Features.Shared.BinaryEdit.BinaryAdjustAllTimes;
using Nikse.SubtitleEdit.Features.Shared.BinaryEdit.BinaryApplyDurationLimits;
using Nikse.SubtitleEdit.Features.Shared.PickMatroskaTrack;
using Nikse.SubtitleEdit.Features.Shared.PickMp4Track;
using Nikse.SubtitleEdit.Features.Shared.PickTsTrack;
using Nikse.SubtitleEdit.Features.Sync.ChangeFrameRate;
using Nikse.SubtitleEdit.Features.Sync.ChangeSpeed;
using Nikse.SubtitleEdit.Features.Video.BurnIn;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.VideoPlayers.Ffmpeg;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using Nikse.SubtitleEdit.UiLogic.Export;
using Nikse.SubtitleEdit.UiLogic.Ocr;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Shared.BinaryEdit;

public partial class BinaryEditViewModel : ObservableObject
{
    [ObservableProperty] private string _fileName;
    [ObservableProperty] private BinarySubtitleItem? _selectedSubtitle;
    [ObservableProperty] private BinarySubtitleItem? _displayedSubtitle;
    [ObservableProperty] private bool _selectCurrentSubtitleWhilePlaying;
    [ObservableProperty] private int _screenWidth;
    [ObservableProperty] private int _screenHeight;
    [ObservableProperty] private string _statusText;
    [ObservableProperty] private string _selectedFrameRate;
    [ObservableProperty] private string _frameRateHint;
    [ObservableProperty] private string _currentPosition;
    [ObservableProperty] private string _currentSize;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private bool _isInsertBeforeVisible;
    [ObservableProperty] private bool _isInsertAfterVisible;
    [ObservableProperty] private bool _isToggleForcedVisible;
    [ObservableProperty] private bool _isPositionMonitorActive;
    [ObservableProperty] private ObservableCollection<LetterboxRatioItem> _letterboxRatios;
    [ObservableProperty] private LetterboxRatioItem _selectedLetterboxRatio;
    [ObservableProperty] private int _letterboxBarHeight;
    [ObservableProperty] private bool _isLetterboxBarHeightEditable;
    [ObservableProperty] private bool _showTitleSafeArea;
    [ObservableProperty] private double _titleSafePercent;
    [ObservableProperty] private string _positionMonitorSummary;
    [ObservableProperty] private string _activePictureCountText;
    [ObservableProperty] private string _topBarCountText;
    [ObservableProperty] private string _bottomBarCountText;
    [ObservableProperty] private bool _hasTopBarSubtitles;
    [ObservableProperty] private bool _hasBottomBarSubtitles;

    public IOcrSubtitle? OcrSubtitle { get; set; }

    public Window? Window { get; set; }
    public Menu? Menu { get; set; }
    public TableView? SubtitleGrid { get; set; }
    public VideoPlayerControl? VideoPlayerControl { get; set; }
    public Image? SubtitleOverlayImage { get; set; }
    public Border? VideoContentBorder { get; set; }
    public PositionMonitorControl? PositionMonitor { get; set; }
    public bool OkPressed { get; private set; }
    public ObservableCollection<BinarySubtitleItem> Subtitles { get; set; }

    private ScrollViewer? _subtitleGridScrollViewer;
    private Control? _focusBeforeMenu;
    private bool _altClosesMenuOnKeyUp;
    private readonly AltMenuActivationGuard _altMenuActivationGuard = new();

    private readonly IFileHelper _fileHelper;
    private readonly IFolderHelper _folderHelper;
    private readonly IWindowService _windowService;

    /// <summary>For the shared image-preview background menu item (#14328).</summary>
    internal IWindowService WindowService => _windowService;
    private readonly IShortcutManager _shortcutManager;
    private readonly IBluRayHelper _bluRayHelper;

    private string _loadFileName = string.Empty;
    private string _sourceFileName = string.Empty;

    /// <summary>
    /// Frame rate choices for the bottom bar combo box (invariant strings, like the main toolbar's).
    /// </summary>
    public ObservableCollection<string> FrameRates { get; }

    /// <summary>
    /// Where <see cref="SelectedFrameRate"/> came from - shown as its tooltip, and a rate the user
    /// or the file chose is only replaced by a video's after asking (issue #15549).
    /// </summary>
    private BinaryEditFrameRateSource _frameRateSource;
    private bool _isSettingFrameRate;
    private int _lastPlaybackSubtitleIndex = -2;
    private bool _isDirty;
    private bool _dirtyTrackingActive;

    public BinaryEditViewModel(IFileHelper fileHelper, IWindowService windowService, IFolderHelper folderHelper, IShortcutManager shortcutManager, IBluRayHelper bluRayHelper)
    {
        _windowService = windowService;
        _fileHelper = fileHelper;
        _folderHelper = folderHelper;
        _shortcutManager = shortcutManager;
        _bluRayHelper = bluRayHelper;
        _fileName = string.Empty;
        _selectCurrentSubtitleWhilePlaying = Se.Settings.Tools.BinEditSelectCurrentSubtitleWhilePlaying;
        Subtitles = new ObservableCollection<BinarySubtitleItem>();
        StatusText = string.Empty;
        FrameRates = new ObservableCollection<string>
        {
            "23.976",
            "24",
            "25",
            "29.97",
            "30",
            "50",
            "59.94",
            "60",
        };
        _selectedFrameRate = string.Empty;
        _frameRateHint = string.Empty;
        SetFrameRate(Se.Settings.General.CurrentFrameRate, BinaryEditFrameRateSource.Current);
        CurrentPosition = string.Empty;
        CurrentSize = string.Empty;

        var lang = Se.Language.Tools.ImageBasedEdit;
        _letterboxRatios = new ObservableCollection<LetterboxRatioItem>
        {
            new(lang.LetterboxOff, null, false, "off"),
            new("1.66:1", 1.66, false, "1.66"),
            new("1.85:1", 1.85, false, "1.85"),
            new("2.00:1", 2.00, false, "2.00"),
            new("2.20:1", 2.20, false, "2.20"),
            new("2.35:1", 2.35, false, "2.35"),
            new("2.39:1", 2.39, false, "2.39"),
            new("2.40:1", 2.40, false, "2.40"),
            new(lang.LetterboxCustom, null, true, "custom"),
        };
        _selectedLetterboxRatio = _letterboxRatios.FirstOrDefault(p => p.SettingsKey == Se.Settings.Tools.BinEditPositionMonitorRatio) ?? _letterboxRatios[0];
        _letterboxBarHeight = Se.Settings.Tools.BinEditPositionMonitorBarHeight;
        _isLetterboxBarHeightEditable = _selectedLetterboxRatio.IsCustom;
        _showTitleSafeArea = Se.Settings.Tools.BinEditPositionMonitorTitleSafeOn;
        _titleSafePercent = Se.Settings.Tools.BinEditPositionMonitorTitleSafePercent;
        _isPositionMonitorActive = Se.Settings.Tools.BinEditPositionMonitorActive;
        _positionMonitorSummary = string.Empty;
        _activePictureCountText = string.Empty;
        _topBarCountText = string.Empty;
        _bottomBarCountText = string.Empty;
    }

    public void Initialize(string fileName, IOcrSubtitle? subtitle)
    {
        _loadFileName = fileName;
        _sourceFileName = fileName;
        SetFrameRateFromLoadedSubtitle(subtitle);

        if (subtitle != null && string.IsNullOrEmpty(fileName) && subtitle.Count > 0)
        {
            ScreenWidth = subtitle.GetScreenSize(0).Width;
            ScreenHeight = subtitle.GetScreenSize(0).Height;
            var items = subtitle.MakeOcrSubtitleItems();
            foreach (var ocrItem in items)
            {
                var newItem = new BinarySubtitleItem(ocrItem, -1);
                newItem.StartTime = TimeSpan.FromMilliseconds(ocrItem.StartTime.TotalMilliseconds);
                newItem.EndTime = TimeSpan.FromMilliseconds(ocrItem.EndTime.TotalMilliseconds);
                Subtitles.Add(newItem);
            }
            Renumber();
        }

        RefreshPositionMonitor();
    }

    public void Initialize(IList<OcrSubtitleItem> ocrSubtitleItems, string sourceFileName = "")
    {
        if (ocrSubtitleItems == null || ocrSubtitleItems.Count == 0)
        {
            return;
        }

        _sourceFileName = sourceFileName;

        var screenSize = ocrSubtitleItems[0].GetScreenSize();
        ScreenWidth = screenSize.Width;
        ScreenHeight = screenSize.Height;

        foreach (var ocrItem in ocrSubtitleItems)
        {
            var newItem = new BinarySubtitleItem(ocrItem, -1);
            newItem.StartTime = TimeSpan.FromMilliseconds(ocrItem.StartTime.TotalMilliseconds);
            newItem.EndTime = TimeSpan.FromMilliseconds(ocrItem.EndTime.TotalMilliseconds);
            Subtitles.Add(newItem);
        }

        Renumber();
        RefreshPositionMonitor();
    }

    public void RegisterVideoShortcuts()
    {
        var shortcuts = BinaryEditShortcuts.GetVideoShortcuts(this);

        foreach (var shortcut in shortcuts)
        {
            _shortcutManager.RegisterShortcut(shortcut);
        }
    }

    partial void OnSelectedSubtitleChanged(BinarySubtitleItem? value)
    {
        if (!IsVideoPlaying())
        {
            DisplayedSubtitle = value;
        }

        UpdateOverlayPosition();

        var monitor = PositionMonitor;
        if (monitor != null)
        {
            monitor.SelectedItem = value;
            monitor.InvalidateVisual();
        }
    }

    private bool IsVideoPlaying()
    {
        var vp = VideoPlayerControl;
        if (vp == null || string.IsNullOrEmpty(vp.VideoPlayer.FileName))
        {
            return false;
        }

        return vp.IsPlaying;
    }

    partial void OnDisplayedSubtitleChanged(BinarySubtitleItem? value)
    {
        UpdateOverlayPosition();
    }

    partial void OnSelectCurrentSubtitleWhilePlayingChanged(bool value)
    {
        Se.Settings.Tools.BinEditSelectCurrentSubtitleWhilePlaying = value;
    }

    private bool _updatingPositionMonitor;
    private int _currentLetterboxBarHeight;

    partial void OnIsPositionMonitorActiveChanged(bool value)
    {
        Se.Settings.Tools.BinEditPositionMonitorActive = value;
        RefreshPositionMonitor();
    }

    partial void OnSelectedLetterboxRatioChanged(LetterboxRatioItem value)
    {
        if (value == null)
        {
            return;
        }

        IsLetterboxBarHeightEditable = value.IsCustom;
        Se.Settings.Tools.BinEditPositionMonitorRatio = value.SettingsKey;
        RefreshPositionMonitor();
    }

    partial void OnLetterboxBarHeightChanged(int value)
    {
        if (_updatingPositionMonitor)
        {
            return;
        }

        if (SelectedLetterboxRatio is { IsCustom: true })
        {
            Se.Settings.Tools.BinEditPositionMonitorBarHeight = value;
        }

        RefreshPositionMonitor();
    }

    partial void OnShowTitleSafeAreaChanged(bool value)
    {
        Se.Settings.Tools.BinEditPositionMonitorTitleSafeOn = value;
        RefreshPositionMonitor();
    }

    partial void OnTitleSafePercentChanged(double value)
    {
        Se.Settings.Tools.BinEditPositionMonitorTitleSafePercent = value;
        RefreshPositionMonitor();
    }

    public void SelectSubtitleFromPositionMonitor(BinarySubtitleItem item)
    {
        var index = Subtitles.IndexOf(item);
        if (index >= 0)
        {
            SelectAndScrollToRow(index);
        }
    }

    /// <summary>
    /// Cycles to the next subtitle in the given zone, starting after the current
    /// selection - lets the summary chips act as "go to next offender" buttons.
    /// </summary>
    public void SelectNextInZone(PositionMonitorZone zone)
    {
        if (Subtitles.Count == 0)
        {
            return;
        }

        var startIndex = SelectedSubtitle != null ? Subtitles.IndexOf(SelectedSubtitle) : -1;
        for (var offset = 1; offset <= Subtitles.Count; offset++)
        {
            var index = (startIndex + offset) % Subtitles.Count;
            var item = Subtitles[index];
            var h = item.Bitmap?.PixelSize.Height ?? 0;
            if (PositionMonitorLogic.Classify(item.Y, h, ScreenHeight, _currentLetterboxBarHeight) == zone)
            {
                SelectAndScrollToRow(index);
                return;
            }
        }
    }

    /// <summary>
    /// Recomputes the letterbox bar height and per-zone counts, updates the summary
    /// header, and repaints the position map (discussion #12318).
    /// </summary>
    public void RefreshPositionMonitor()
    {
        if (_updatingPositionMonitor)
        {
            return;
        }

        _updatingPositionMonitor = true;
        try
        {
            var ratio = SelectedLetterboxRatio;
            int barHeight;
            if (ratio == null || (!ratio.IsCustom && ratio.Ratio == null))
            {
                barHeight = 0; // letterbox off
            }
            else if (ratio.IsCustom)
            {
                barHeight = Math.Max(0, LetterboxBarHeight);
            }
            else
            {
                barHeight = PositionMonitorLogic.CalculateBarHeight(ScreenWidth, ScreenHeight, ratio.Ratio!.Value);
                LetterboxBarHeight = barHeight; // display the computed value in the (read-only) up/down
            }

            _currentLetterboxBarHeight = barHeight;

            var active = 0;
            var top = 0;
            var bottom = 0;
            foreach (var item in Subtitles)
            {
                var h = item.Bitmap?.PixelSize.Height ?? 0;
                switch (PositionMonitorLogic.Classify(item.Y, h, ScreenHeight, barHeight))
                {
                    case PositionMonitorZone.TopBar:
                        top++;
                        item.ZoneBrush = PositionMonitorControl.ZoneRedBrush;
                        break;
                    case PositionMonitorZone.BottomBar:
                        bottom++;
                        item.ZoneBrush = PositionMonitorControl.ZoneAmberBrush;
                        break;
                    default:
                        active++;
                        item.ZoneBrush = PositionMonitorControl.ZoneGreenBrush;
                        break;
                }
            }

            var lang = Se.Language.Tools.ImageBasedEdit;
            PositionMonitorSummary = string.Format(lang.PositionSummary, ScreenWidth, ScreenHeight, Subtitles.Count, barHeight);
            ActivePictureCountText = string.Format(lang.XInActivePicture, active);
            TopBarCountText = string.Format(lang.XInTopBar, top);
            BottomBarCountText = string.Format(lang.XInBottomBar, bottom);
            HasTopBarSubtitles = top > 0;
            HasBottomBarSubtitles = bottom > 0;

            var monitor = PositionMonitor;
            if (monitor != null)
            {
                monitor.Items = Subtitles;
                monitor.SelectedItem = SelectedSubtitle;
                monitor.ScreenWidth = ScreenWidth;
                monitor.ScreenHeight = ScreenHeight;
                monitor.BarHeight = barHeight;
                monitor.ShowTitleSafe = ShowTitleSafeArea;
                monitor.TitleSafePercent = TitleSafePercent;
                monitor.InvalidateVisual();
            }
        }
        finally
        {
            _updatingPositionMonitor = false;
        }
    }

    internal void SubtitleGridSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        RefreshStatusText();
    }

    private void RefreshStatusText()
    {
        var selectedCount = SubtitleGrid?.SelectedItems?.Count ?? 0;
        if (selectedCount == 0)
        {
            StatusText = $"0/{Subtitles.Count}";
            CurrentPosition = string.Empty;
            CurrentSize = string.Empty;
        }
        else if (selectedCount == 1)
        {
            var index = SubtitleGrid?.SelectedIndex ?? -1;
            var item = SubtitleGrid?.SelectedItem as BinarySubtitleItem;
            StatusText = index >= 0 ? $"{index + 1}/{Subtitles.Count}" : $"1/{Subtitles.Count}";
            CurrentPosition = item != null
                ? string.Format(Se.Language.General.PositionX, $"{item.X},{item.Y}")
                : string.Empty;
            CurrentSize = item != null
                ? string.Format(Se.Language.General.SizeX, $"{item.Bitmap?.Size.Width}x{item.Bitmap?.Size.Height}")
                : string.Empty;
        }
        else
        {
            StatusText = string.Format(Se.Language.Main.XLinesSelectedOfY, selectedCount, Subtitles.Count);
            CurrentPosition = string.Empty;
            CurrentSize = string.Empty;
        }
    }

    partial void OnScreenWidthChanged(int value)
    {
        if (value <= 0)
        {
            return;
        }

        foreach (var subtitle in Subtitles)
        {
            subtitle.ScreenWidth = value;
        }

        UpdateOverlayPosition();
        RefreshPositionMonitor();
    }

    partial void OnScreenHeightChanged(int value)
    {
        if (value <= 0)
        {
            return;
        }

        foreach (var subtitle in Subtitles)
        {
            subtitle.ScreenHeight = value;
        }

        UpdateOverlayPosition();
        RefreshPositionMonitor();
    }

    public void UpdateOverlayPosition()
    {
        if (VideoContentBorder == null || VideoPlayerControl == null || ScreenWidth <= 0 || ScreenHeight <= 0)
        {
            return;
        }

        // The video surface, not the whole control: the player's controls row is Auto-sized, so
        // its height moves with the UI scale and the platform. This used to subtract a
        // hard-coded 55 px for it and scale the overlay against the rectangle that came out
        // (#14328); ContentWidth/ContentHeight are the measured surface.
        var contentRect = VideoContentRect.Calculate(
            VideoPlayerControl.ContentWidth, VideoPlayerControl.ContentHeight, ScreenWidth, ScreenHeight);
        if (contentRect == null)
        {
            return;
        }

        var (rectX, rectY, rectWidth, rectHeight) = contentRect.Value;

        VideoContentBorder.Width = rectWidth;
        VideoContentBorder.Height = rectHeight;
        VideoContentBorder.Margin = new Avalonia.Thickness(rectX, rectY, 0, 0);

        // Update subtitle overlay
        if (SubtitleOverlayImage == null || DisplayedSubtitle == null || DisplayedSubtitle.Bitmap == null)
        {
            if (SubtitleOverlayImage != null)
            {
                SubtitleOverlayImage.IsVisible = false;
            }
            return;
        }

        var subtitleScreenWidth = DisplayedSubtitle.ScreenSize.Width;
        var subtitleScreenHeight = DisplayedSubtitle.ScreenSize.Height;

        if (subtitleScreenWidth <= 0 || subtitleScreenHeight <= 0)
        {
            SubtitleOverlayImage.IsVisible = false;
            return;
        }

        SubtitleOverlayImage.IsVisible = true;
        SubtitleOverlayImage.Source = DisplayedSubtitle.Bitmap;

        // Calculate scale based on rectangle
        var scaleX = rectWidth / subtitleScreenWidth;
        var scaleY = rectHeight / subtitleScreenHeight;

        // Get original bitmap dimensions and set scaled size on image
        var bitmapWidth = DisplayedSubtitle.Bitmap.Size.Width;
        var bitmapHeight = DisplayedSubtitle.Bitmap.Size.Height;
        SubtitleOverlayImage.Width = bitmapWidth * scaleX;
        SubtitleOverlayImage.Height = bitmapHeight * scaleY;

        // Position: rectangle position + scaled subtitle position
        var overlayX = rectX + (DisplayedSubtitle.X * scaleX);
        var overlayY = rectY + (DisplayedSubtitle.Y * scaleY);
        SubtitleOverlayImage.Margin = new Avalonia.Thickness(overlayX, overlayY, 0, 0);
    }

    [RelayCommand]
    private async Task FileOpen()
    {
        if (Window == null)
        {
            return;
        }

        var fileName = await _fileHelper.PickOpenFile(Window, Se.Language.General.OpenSubtitleFileTitle, Se.Language.General.ImageBasedSubtitles, "*.sup;*.sub;*.ts;*.m2ts;*.mts;*.rec;*.mkv;*.mks;*.mp4;*.m4v;*.mov;*.3gp;*.avi;*.divx;*.xml;*.ttml;*.dfxp;*.vtt;*.webvtt", Se.Language.General.AllFiles, "*.*", folderKey: LastOpenFolders.Subtitles);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        await DoFileOpen(fileName);
        _isDirty = false;
    }

    [RelayCommand]
    private void VideoOneSecondBack()
    {
        MoveVideoPositionMs(-1000);
    }

    [RelayCommand]
    private void VideoOneSecondForward()
    {
        MoveVideoPositionMs(1000);
    }

    [RelayCommand]
    private void Video500MsBack()
    {
        MoveVideoPositionMs(-500);
    }

    [RelayCommand]
    private void Video500MsForward()
    {
        MoveVideoPositionMs(500);
    }

    [RelayCommand]
    private void Video100MsBack()
    {
        MoveVideoPositionMs(-100);
    }

    [RelayCommand]
    private void Video100MsForward()
    {
        MoveVideoPositionMs(100);
    }

    internal VariableFrameGrid? ExactFrameGrid { get; private set; }
    internal event Action? FrameGridChanged;

    private void SetFrameGrid(VariableFrameGrid? grid)
    {
        if (grid == ExactFrameGrid)
        {
            return;
        }

        ExactFrameGrid = grid;
        if (Se.Settings.General.UseFrameNumbers)
        {
            foreach (var row in Subtitles)
            {
                row.RefreshTimeCodes();
            }

            FrameGridChanged?.Invoke();
        }
    }

    private int _videoVersion;

    [RelayCommand]
    private void VideoOneFrameBack() => StepVideoFrame(-1);

    [RelayCommand]
    private void VideoOneFrameForward() => StepVideoFrame(1);

    private void StepVideoFrame(int direction)
    {
        var vp = GetVideoPlayerControl();
        if (vp?.VideoPlayer is LibMpvDynamicPlayer mpv)
        {
            if (direction > 0)
            {
                mpv.StepOneFrameForward();
            }
            else
            {
                mpv.StepOneFrameBack();
            }

            return;
        }

        if (vp?.VideoPlayer is FfmpegPlayer { HasVideo: true } ffmpeg)
        {
            if (direction > 0)
            {
                ffmpeg.StepOneFrameForward();
            }
            else
            {
                ffmpeg.StepOneFrameBack();
            }

            return;
        }

        if (vp != null && ExactFrameGrid != null)
        {
            MoveVideoPositionMs((ExactFrameGrid.Step(vp.Position, direction) - vp.Position) * 1000);
            return;
        }

        var fps = Se.Settings.General.CurrentFrameRate;
        MoveVideoPositionMs(direction * 1000.0 * FrameGrid.DurationSeconds(fps >= 1 ? fps : 25));
    }

    private VideoPlayerControl? GetVideoPlayerControl()
    {
        return VideoPlayerControl;
    }

    [RelayCommand]
    private void VideoMoveCustom1Back()
    {
        MoveVideoPositionMs(-Se.Settings.Video.MoveVideoPositionCustom1Back);
    }

    [RelayCommand]
    private void VideoMoveCustom1Forward()
    {
        MoveVideoPositionMs(Se.Settings.Video.MoveVideoPositionCustom1Forward);
    }

    [RelayCommand]
    private void VideoMoveCustom2Back()
    {
        MoveVideoPositionMs(-Se.Settings.Video.MoveVideoPositionCustom2Back);
    }

    [RelayCommand]
    private void VideoMoveCustom2Forward()
    {
        MoveVideoPositionMs(Se.Settings.Video.MoveVideoPositionCustom2Forward);
    }

    [RelayCommand]
    private void VideoMoveCustom3Back()
    {
        MoveVideoPositionMs(-Se.Settings.Video.MoveVideoPositionCustom3Back);
    }

    [RelayCommand]
    private void VideoMoveCustom3Forward()
    {
        MoveVideoPositionMs(Se.Settings.Video.MoveVideoPositionCustom3Forward);
    }

    [RelayCommand]
    private void VideoMoveCustom4Back()
    {
        MoveVideoPositionMs(-Se.Settings.Video.MoveVideoPositionCustom4Back);
    }

    [RelayCommand]
    private void VideoMoveCustom4Forward()
    {
        MoveVideoPositionMs(Se.Settings.Video.MoveVideoPositionCustom4Forward);
    }


    private void MoveVideoPositionMs(double ms)
    {
        var vp = GetVideoPlayerControl();
        if (vp == null || string.IsNullOrEmpty(vp.VideoPlayer.FileName))
        {
            return;
        }

        var newPosition = vp.Position + (ms / 1000.0);
        if (newPosition < 0)
        {
            newPosition = 0;
        }

        if (newPosition > vp.Duration)
        {
            newPosition = vp.Duration;
        }

        vp.Position = newPosition;

        if (vp.IsPlaying)
        {
            return;
        }
    }

    private async Task DoFileOpen(string fileName)
    {
        if (Window == null)
        {
            return;
        }

        IOcrSubtitle? imageSubtitle = await LoadImageSubtitle(fileName);

        if (imageSubtitle == null)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, Se.Language.Tools.ImageBasedEdit.ImageBasedFormatNotSupported,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        FileName = fileName;
        OcrSubtitle = imageSubtitle;
        SetFrameRateFromLoadedSubtitle(imageSubtitle);

        Subtitles.Clear();
        List<Ocr.OcrSubtitleItem> list = imageSubtitle.MakeOcrSubtitleItems();
        for (int i = 0; i < list.Count; i++)
        {
            Ocr.OcrSubtitleItem? s = list[i];
            Subtitles.Add(new BinarySubtitleItem(s, i));
        }

        if (Subtitles.Count > 0)
        {
            SelectAndScrollToRow(0);
            ScreenWidth = Subtitles[0].ScreenSize.Width;
            ScreenHeight = Subtitles[0].ScreenSize.Height;
            RefreshStatusText();
            Window.Title = UiUtil.FormatTitleWithFileName(Se.Language.Tools.ImageBasedEdit.EditImagedBaseSubtitleX, fileName);
        }

        RefreshPositionMonitor();

        var videoFileName = TryGetVideoFileName(fileName);
        if (ShouldAutoOpenMatchingVideo(Se.Settings.Video.AutoOpen, videoFileName) && VideoPlayerControl != null)
        {
            await OpenVideoAndReadFrameRate(videoFileName!);
        }
    }

    private async Task<IOcrSubtitle?> LoadImageSubtitle(string fileName)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();

        // Blu-ray SUP
        if (FileUtil.IsBluRaySup(fileName))
        {
            var subtitles = BluRaySupParser.ParseBluRaySup(fileName, new StringBuilder());
            if (subtitles.Count > 0)
            {
                return new OcrSubtitleBluRay(subtitles);
            }

            return null;
        }

        // DVD SUP (SP packets, e.g. demuxed with SubRip/Subtitle Processor)
        if (FileUtil.IsSpDvdSup(fileName))
        {
            var spDvdSup = new OcrSubtitleSpDvdSupImages(fileName);
            return spDvdSup.Count > 0 ? spDvdSup : null;
        }

        // HD-DVD SUP ("SP" packets with 32-bit sizes, e.g. demuxed with EVODemux)
        if (HdDvdSupParser.IsHdDvdSup(fileName))
        {
            var hdDvdSup = new OcrSubtitleHdDvdSup(fileName);
            return hdDvdSup.Count > 0 ? hdDvdSup : null;
        }

        // VobSub (.sub + .idx)
        if (FileUtil.IsVobSub(fileName))
        {
            var vobSubParser = new VobSubParser(true);
            var idxFileName = Path.ChangeExtension(fileName, ".idx");
            vobSubParser.OpenSubIdx(fileName, idxFileName);
            var mergedPacks = vobSubParser.MergeVobSubPacks();
            var palette = vobSubParser.IdxPalette;
            if (mergedPacks.Count > 0)
            {
                return new OcrSubtitleVobSub(mergedPacks, palette);
            }

            return null;
        }

        // Transport Stream (.ts / .m2ts / .mts / .rec)
        if (FileUtil.IsTransportStream(fileName) ||
            (ext is ".m2ts" or ".mts" or ".ts" && FileUtil.IsM2TransportStream(fileName)))
        {
            return await LoadTransportStreamImageSubtitle(fileName);
        }

        // Matroska (.mkv / .mks) - PGS / VobSub / DVB tracks
        if (FileUtil.IsMatroskaFileFast(fileName) && FileUtil.IsMatroskaFile(fileName))
        {
            return await LoadMatroskaImageSubtitle(fileName);
        }

        // DivX/XSUB image subtitles muxed into .avi/.divx
        if (ext is ".avi" or ".divx")
        {
            var xSubList = XSubParser.ParseAviSubtitles(fileName);
            return xSubList.Count > 0 ? new OcrSubtitleDivX(xSubList, fileName) : null;
        }

        // MP4 with VobSub image track(s)
        if (ext is ".mp4" or ".m4v" or ".mov" or ".3gp")
        {
            return await LoadMp4ImageSubtitle(fileName);
        }

        // WebVTT with embedded base64 thumbnail images
        if (ext is ".vtt" or ".webvtt")
        {
            var lines = (await File.ReadAllLinesAsync(fileName)).ToList();
            var webVttThumbnail = new Nikse.SubtitleEdit.Core.SubtitleFormats.WebVttThumbnail();
            if (webVttThumbnail.IsMine(lines, fileName))
            {
                var subtitle = new Subtitle();
                webVttThumbnail.LoadSubtitle(subtitle, lines, fileName);
                if (subtitle.Paragraphs.Count > 0)
                {
                    return new OcrSubtitleWebVttImages(subtitle, fileName);
                }
            }

            return null;
        }

        // BDN XML, FCP image xmeml, SMPTE-TT/IMSC with base64 images
        if (ext is ".xml" or ".ttml" or ".dfxp")
        {
            return LoadXmlImageSubtitle(fileName);
        }

        return null;
    }

    private async Task<IOcrSubtitle?> LoadTransportStreamImageSubtitle(string fileName)
    {
        if (Window == null)
        {
            return null;
        }

        var tsParser = new TransportStreamParser();
        await Task.Run(() => tsParser.Parse(fileName, null));
        if (tsParser.SubtitlePacketIds.Count == 0)
        {
            return null;
        }

        // The DVB subtitles live under their real packet ids - a fixed id 0 (the PAT) never
        // matches, so the first/picked id must be used.
        var packetId = tsParser.SubtitlePacketIds[0];
        if (tsParser.SubtitlePacketIds.Count > 1)
        {
            var pickResult = await _windowService.ShowDialogAsync<PickTsTrackWindow, PickTsTrackViewModel>(
                Window, vm => vm.Initialize(tsParser, fileName));
            if (!pickResult.OkPressed || pickResult.SelectedTrack == null || pickResult.SelectedTrack.IsTeletext)
            {
                return null;
            }

            packetId = pickResult.SelectedTrack.TrackNumber;
        }

        var subtitles = tsParser.GetDvbSubtitles(packetId);
        return subtitles is { Count: > 0 } ? new OcrSubtitleTransportStream(subtitles) : null;
    }

    private async Task<IOcrSubtitle?> LoadMp4ImageSubtitle(string fileName)
    {
        if (Window == null)
        {
            return null;
        }

        var mp4Parser = new MP4Parser(fileName, readClosedCaptions: false);
        var vobSubTracks = mp4Parser.GetSubtitleTracks().Where(t => t.Mdia.IsVobSubSubtitle).ToList();
        if (vobSubTracks.Count == 0)
        {
            return null;
        }

        Trak selectedTrack;
        if (vobSubTracks.Count == 1)
        {
            selectedTrack = vobSubTracks[0];
        }
        else
        {
            var pickResult = await _windowService.ShowDialogAsync<PickMp4TrackWindow, PickMp4TrackViewModel>(
                Window, vm => vm.Initialize(vobSubTracks, fileName));
            if (!pickResult.OkPressed || pickResult.SelectedMatroskaTrack?.Track == null)
            {
                return null;
            }

            selectedTrack = pickResult.SelectedMatroskaTrack.Track;
        }

        var paragraphs = selectedTrack.Mdia.Minf.Stbl.GetParagraphs();
        return paragraphs.Count > 0 ? new OcrSubtitleMp4VobSub(selectedTrack, paragraphs) : null;
    }

    internal static IOcrSubtitle? LoadXmlImageSubtitle(string fileName)
    {
        var lines = File.ReadAllLines(fileName).ToList();

        // BDN XML - references png files next to the xml
        var bdnXml = new Nikse.SubtitleEdit.Core.SubtitleFormats.BdnXml();
        var bdnSubtitle = new Subtitle();
        bdnXml.LoadSubtitle(bdnSubtitle, lines, fileName);
        if (bdnSubtitle.Paragraphs.Count > 0)
        {
            return new OcrSubtitleBdn(bdnSubtitle, fileName);
        }

        // Final Cut Pro image xmeml (SE's own "export image based" FCP output) - cheap content
        // gate first, FinalCutProImage has no fast IsMine of its own.
        if (lines.Any(l => l.Contains("<xmeml", StringComparison.Ordinal)) &&
            lines.Any(l => l.Contains("<pathurl>", StringComparison.Ordinal)))
        {
            var fcpImage = new Nikse.SubtitleEdit.Core.SubtitleFormats.FinalCutProImage();
            var fcpSubtitle = new Subtitle();
            fcpImage.LoadSubtitle(fcpSubtitle, lines, fileName);
            if (fcpSubtitle.Paragraphs.Count > 0)
            {
                return new OcrSubtitleBdn(fcpSubtitle, fileName, false);
            }
        }

        // IMSC image profile - png files next to the document, as this window's IMSC image export writes
        var timedTextImage = new Nikse.SubtitleEdit.Core.SubtitleFormats.TimedTextImage();
        if (timedTextImage.IsMine(lines, fileName))
        {
            var timedTextImageSubtitle = new Subtitle();
            timedTextImage.LoadSubtitle(timedTextImageSubtitle, lines, fileName);
            if (timedTextImageSubtitle.Paragraphs.Count > 0)
            {
                return new OcrSubtitleBdn(timedTextImageSubtitle, fileName, false);
            }
        }

        // SMPTE-TT with base64 png images (<smpte:image>)
        var base64Format = new Nikse.SubtitleEdit.Core.SubtitleFormats.TimedTextBase64Image();
        if (base64Format.IsMine(lines, fileName))
        {
            var base64Subtitle = new Subtitle();
            base64Format.LoadSubtitle(base64Subtitle, lines, fileName);
            IList<IBinaryParagraphWithPosition> list = new List<IBinaryParagraphWithPosition>();
            foreach (var p in base64Subtitle.Paragraphs)
            {
                var image = new Nikse.SubtitleEdit.Core.SubtitleFormats.TimedTextBase64Image.Base64PngImage
                {
                    Text = p.Text,
                    StartTimeCode = p.StartTime,
                    EndTimeCode = p.EndTime,
                };

                using var bitmap = image.GetBitmap();
                var nikseBitmap = new NikseBitmap(bitmap);
                if (nikseBitmap.GetNonTransparentHeight() > 1)
                {
                    list.Add(image);
                }
            }

            if (list.Count > 0)
            {
                return new OcrSubtitleIBinaryParagraph(list);
            }
        }

        return null;
    }

    private async Task<IOcrSubtitle?> LoadMatroskaImageSubtitle(string fileName)
    {
        if (Window == null)
        {
            return null;
        }

        var matroska = new MatroskaFile(fileName);
        try
        {
            var allTracks = matroska.GetTracks(true);
            var imageTracks = allTracks.Where(IsImageBasedMatroskaTrack).ToList();
            if (imageTracks.Count == 0)
            {
                return null;
            }

            MatroskaTrackInfo? selectedTrack;
            if (imageTracks.Count == 1)
            {
                selectedTrack = imageTracks[0];
            }
            else
            {
                var pickResult = await _windowService.ShowDialogAsync<PickMatroskaTrackWindow, PickMatroskaTrackViewModel>(
                    Window, vm => vm.Initialize(matroska, imageTracks, fileName));
                if (!pickResult.OkPressed || pickResult.SelectedMatroskaTrack == null)
                {
                    return null;
                }

                selectedTrack = pickResult.SelectedMatroskaTrack;
            }

            if (selectedTrack.CodecId.Equals(MatroskaTrackType.BluRay, StringComparison.OrdinalIgnoreCase))
            {
                var pcsData = _bluRayHelper.LoadBluRaySubFromMatroska(selectedTrack, matroska, out _);
                return pcsData.Count == 0 ? null : new OcrSubtitleMkvBluRay(selectedTrack, pcsData);
            }

            if (selectedTrack.CodecId.Equals(MatroskaTrackType.VobSub, StringComparison.OrdinalIgnoreCase))
            {
                if (selectedTrack.ContentEncodingType == 1)
                {
                    await MessageBox.Show(Window, Se.Language.General.Error,
                        "Encrypted VobSub subtitles are not supported.",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return null;
                }

                var mergedPacks = MatroskaImageSubtitleExtractor.ExtractVobSub(selectedTrack, matroska, out var idx);
                return mergedPacks.Count == 0 ? null : new OcrSubtitleVobSub(mergedPacks, idx?.Palette);
            }

            if (selectedTrack.CodecId.Equals(MatroskaTrackType.Dvb, StringComparison.OrdinalIgnoreCase))
            {
                var (subtitle, subtitleImages) = MatroskaImageSubtitleExtractor.ExtractDvb(selectedTrack, matroska);
                return subtitleImages.Count == 0 ? null : new OcrSubtitleMkvDvb(selectedTrack, subtitle, subtitleImages);
            }

            return null;
        }
        finally
        {
            matroska.Dispose();
        }
    }

    private static bool IsImageBasedMatroskaTrack(MatroskaTrackInfo track)
    {
        return track.CodecId.Equals(MatroskaTrackType.BluRay, StringComparison.OrdinalIgnoreCase)
            || track.CodecId.Equals(MatroskaTrackType.VobSub, StringComparison.OrdinalIgnoreCase)
            || track.CodecId.Equals(MatroskaTrackType.Dvb, StringComparison.OrdinalIgnoreCase);
    }

    private string? TryGetVideoFileName(string fileName)
    {
        var videoExtensions = new[] { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".ts", ".mpg", ".mpeg" };
        var baseName = Path.Combine(Path.GetDirectoryName(fileName) ?? string.Empty, Path.GetFileNameWithoutExtension(fileName));
        var baseName2 = Path.Combine(Path.GetDirectoryName(fileName) ?? string.Empty, Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(fileName)));

        var baseNamesToTry = new[] { baseName, baseName2 };
        foreach (var ext in videoExtensions)
        {
            foreach (var bName in baseNamesToTry)
            {
                var testFileName = bName + ext;
                if (File.Exists(testFileName))
                {
                    return testFileName;
                }
            }
        }

        return null;
    }

    [RelayCommand]
    private async Task ExportBluRaySup()
    {
        await DoExport(new ExportHandlerBluRaySup(), ".sup");
    }

    /// <summary>
    /// Burns the loaded images into a video. They are written to a temporary Blu-ray sup that the
    /// burn-in dialog overlays through ffmpeg, so the video gets the exported look - overlapping
    /// lines included (issue #14456). The text settings mean nothing for bitmaps, so the dialog
    /// hides them. The video is the one in the player, else the one next to the subtitle, else
    /// asked for.
    /// </summary>
    [RelayCommand]
    private async Task GenerateBurnIn()
    {
        if (Window == null || Subtitles.Count == 0)
        {
            return;
        }

        var ffmpegOk = await FfmpegRequirement.EnsureAsync(
            Window,
            async () => (await _windowService.ShowDialogAsync<DownloadFfmpegWindow, DownloadFfmpegViewModel>(Window)).FfmpegFileName);
        if (!ffmpegOk)
        {
            return;
        }

        var videoFileName = VideoPlayerControl?.VideoPlayer.FileName ?? string.Empty;
        if (string.IsNullOrEmpty(videoFileName) || !File.Exists(videoFileName))
        {
            videoFileName = string.IsNullOrEmpty(_sourceFileName) ? null : TryGetVideoFileName(_sourceFileName);
        }

        if (string.IsNullOrEmpty(videoFileName))
        {
            videoFileName = await _fileHelper.PickOpenVideoFile(Window, Se.Language.General.OpenVideoFileTitle, lastOpenedFilePath: _sourceFileName);
            if (string.IsNullOrEmpty(videoFileName))
            {
                return;
            }
        }

        var supFileName = Path.Combine(Path.GetTempPath(), "se-sub-" + Guid.NewGuid().ToString("N") + ".sup");
        try
        {
            WriteExport(new ExportHandlerBluRaySup(), supFileName);
            await _windowService.ShowDialogAsync<BurnInWindow, BurnInViewModel>(Window, vm =>
            {
                vm.InitializeImageSubtitle(videoFileName, supFileName);
            });
        }
        finally
        {
            try
            {
                if (File.Exists(supFileName))
                {
                    File.Delete(supFileName);
                }
            }
            catch (Exception e)
            {
                Se.LogError(e, $"Could not delete the temporary subtitle file \"{supFileName}\"");
            }
        }
    }

    [RelayCommand]
    private async Task ExportBdnXml()
    {
        await DoExport(new ExportHandlerBdnXml(), string.Empty, false);
    }

    [RelayCommand]
    private async Task ExportBdnXml8Bit()
    {
        await DoExport(new ExportHandlerBdnXml(true), string.Empty, false);
    }

    [RelayCommand]
    private async Task ExportVobSub()
    {
        await DoExport(new ExportHandlerVobSub(), ".sub");
    }

    [RelayCommand]
    private async Task ExportDvdSup()
    {
        await DoExport(new ExportHandlerDvdSup(), ".sup");
    }

    [RelayCommand]
    private async Task ExportDCinemaInteropPng()
    {
        await DoExport(new ExportHandlerDCinemaInteropPng(), string.Empty, false);
    }

    [RelayCommand]
    private async Task ExportDCinemaSmpte2014Png()
    {
        await DoExport(new ExportHandlerDCinemaSmpte2014Png(), string.Empty, false);
    }

    [RelayCommand]
    private async Task ExportDCinemaSmpte2014PngMxf()
    {
        // A DCP reel's assets share one duration - with a video open, run the track to its end
        var videoSeconds = VideoPlayerControl?.VideoPlayer?.Duration ?? 0;
        var handler = new ExportHandlerDCinemaSmpte2014Mxf
        {
            ReelDuration = videoSeconds > 0 ? TimeSpan.FromSeconds(videoSeconds) : null,
        };
        await DoExport(handler, ".mxf");
    }

    [RelayCommand]
    private async Task ExportImscImage()
    {
        // Single self-contained TTML file; the binary sub's own bitmaps and X/Y placement carry
        // straight through (DoExport sets OverridePosition), so no re-rendering is needed.
        await DoExport(new ExportHandlerImscImage(), ".ttml");
    }

    [RelayCommand]
    private async Task ExportHtmlIndex()
    {
        await DoExport(new ExportHandlerHtmlIndex(), string.Empty, false);
    }

    [RelayCommand]
    private async Task ExportImagesWithTimeCode()
    {
        await DoExport(new ExportHandlerImagesWithTimeCode(), string.Empty, false);
    }

    [RelayCommand]
    private async Task ExportWebVttThumbnail()
    {
        await DoExport(new ExportHandlerWebVttThumbnail(), string.Empty, false);
    }

    [RelayCommand]
    private async Task ExportDostPng()
    {
        await DoExport(new ExportHandlerDost(), string.Empty, false);
    }

    [RelayCommand]
    private async Task ExportFcpPng()
    {
        await DoExport(new ExportHandlerFcp(), string.Empty, false);
    }

    private string GetSuggestedExportFileName(string extension)
    {
        if (string.IsNullOrEmpty(_sourceFileName))
        {
            return "export";
        }

        var dir = Path.GetDirectoryName(_sourceFileName) ?? string.Empty;
        var stem = Path.GetFileNameWithoutExtension(_sourceFileName);
        var suggested = Path.Combine(dir, stem);

        // collision: stem+extension would overwrite the source file
        if (string.Equals(suggested + extension, _sourceFileName, StringComparison.OrdinalIgnoreCase))
        {
            suggested = Path.Combine(dir, stem + "_export");
        }

        return suggested;
    }

    private async Task<bool> DoExport(IExportHandler exportHandler, string extension, bool isTargetFile = true)
    {
        if (Window == null)
        {
            return false;
        }

        if (Subtitles.Count == 0)
        {
            return false;
        }

        var fileOrFolderName = string.Empty;
        if (isTargetFile)
        {
            fileOrFolderName = await _fileHelper.PickSaveFile(Window, extension, GetSuggestedExportFileName(extension), Se.Language.General.SaveFileAsTitle);
        }
        else
        {
            fileOrFolderName = await _folderHelper.PickFolderAsync(Window, Se.Language.General.SelectedAFolderToSaveTo);
        }

        if (string.IsNullOrEmpty(fileOrFolderName))
        {
            return false;
        }

        try
        {
            WriteExport(exportHandler, fileOrFolderName);
        }
        catch (Exception exception)
        {
            // e.g. a D-Cinema MXF with more images than one track file can hold
            Se.LogError(exception);
            await MessageBox.Show(Window, Se.Language.General.Error,
                string.Format(Se.Language.General.CouldNotSaveFileXErrorY, fileOrFolderName, exception.Message),
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        _isDirty = false;
        return true;
    }

    private void WriteExport(IExportHandler exportHandler, string fileOrFolderName)
    {
        // One parameter object per line, like every other export caller: the Blu-ray sup
        // handler holds a line back while the next may still overlap it, so a shared object
        // mutated per line lost the first line and wrote the last twice (issue #14666).
        ImageParameter MakeImageParameter() => new()
        {
            ScreenWidth = ScreenWidth,
            ScreenHeight = ScreenHeight,
            // The VobSub and DVD sup writers build their four color CLUT from these two; left at
            // default(SKColor) every visible pixel quantizes onto the anti-alias index as opaque
            // black. White text/black outline matches both the export dialog's defaults and what
            // the loaded bitmaps in practice contain.
            FontColor = SKColors.White,
            OutlineColor = SKColors.Black,
            // The D-Cinema SMPTE handler declares EditRate/TimeCodeRate from this, while the cue
            // timecodes are converted with Configuration...CurrentFrameRate - read the same value
            // so header and cues agree. The Dost and FCP handlers take their rate from it too.
            // The others (a Blu-ray sup goes on its frame grid) use the bottom bar frame rate:
            // the loaded sup's own, the video's or the user's pick (issues #15478, #15549).
            FramesPerSecond = GetExportFrameRate(exportHandler, GetFrameRate(), Configuration.Settings.General.CurrentFrameRate),
        };

        exportHandler.WriteHeader(fileOrFolderName, MakeImageParameter());
        for (var i = 0; i < Subtitles.Count; i++)
        {
            // ToSkBitmap allocates a new SKBitmap each call; dispose it per iteration so the
            // export of a large file doesn't accumulate one undisposed native bitmap per line.
            using var skBitmap = Subtitles[i].Bitmap!.ToSkBitmap();
            var imageParameter = MakeImageParameter();
            imageParameter.Bitmap = skBitmap;
            imageParameter.Text = Subtitles[i].Text;
            imageParameter.StartTime = Subtitles[i].StartTime;
            imageParameter.EndTime = Subtitles[i].EndTime;
            imageParameter.Index = i;
            imageParameter.IsForced = Subtitles[i].IsForced;
            imageParameter.OverridePosition = new SKPointI(Subtitles[i].X, Subtitles[i].Y);

            exportHandler.CreateParagraph(imageParameter);
            exportHandler.WriteParagraph(imageParameter);
        }

        exportHandler.WriteFooter();
    }

    [RelayCommand]
    private async Task ImportTimeCodes()
    {
        if (Window == null)
        {
            return;
        }

        if (Subtitles.Count == 0)
        {
            return;
        }

        var fileName = await _fileHelper.PickOpenSubtitleFile(Window, Se.Language.General.OpenSubtitleFileTitle, false);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        var subtitle = Subtitle.Parse(fileName);
        if (subtitle == null)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, Se.Language.General.UnknownSubtitleFormat,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        if (subtitle.Paragraphs.Count != Subtitles.Count)
        {
            var message = "The time code import subtitle does not have the same number of lines as the current subtitle." + Environment.NewLine
                + "Imported lines: " + subtitle.Paragraphs.Count + Environment.NewLine
                + "Current lines: " + Subtitles.Count + Environment.NewLine
                + Environment.NewLine +
                "Do you want to continue anyway?";

            var answer = await MessageBox.Show(Window, Se.Language.General.Import, message, MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Error);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        for (var i = 0; i < Subtitles.Count && i < subtitle.Paragraphs.Count; i++)
        {
            Subtitles[i].StartTime = subtitle.Paragraphs[i].StartTime.TimeSpan;
            Subtitles[i].EndTime = subtitle.Paragraphs[i].EndTime.TimeSpan;
            Subtitles[i].Duration = Subtitles[i].EndTime - Subtitles[i].StartTime;
        }
    }

    [RelayCommand]
    private async Task AdjustDurations()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<BinaryAdjustDuration.BinaryAdjustDurationWindow, BinaryAdjustDuration.BinaryAdjustDurationViewModel>(Window, vm => vm.Initialize(Subtitles));

        if (!result.OkPressed)
        {
            return;
        }

        result.AdjustDuration(Subtitles.ToList(), null);
    }

    [RelayCommand]
    private async Task AdjustDurationsSelectedLines()
    {
        if (Window == null)
        {
            return;
        }

        var selectedIndices = GetSelectedIndices();

        if (selectedIndices.Count == 0)
        {
            return;
        }

        var itemsInScope = selectedIndices.Select(i => Subtitles[i]);

        var result = await _windowService.ShowDialogAsync<BinaryAdjustDuration.BinaryAdjustDurationWindow, BinaryAdjustDuration.BinaryAdjustDurationViewModel>(Window, vm => vm.Initialize(itemsInScope));

        if (!result.OkPressed)
        {
            return;
        }

        result.AdjustDuration(Subtitles.ToList(), selectedIndices);
    }

    [RelayCommand]
    private async Task ApplyDurationLimits()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<BinaryApplyDurationLimitsWindow, BinaryApplyDurationLimitsViewModel>(Window, vm => { });

        if (!result.OkPressed)
        {
            return;
        }

        result.ApplyLimits(Subtitles.ToList(), null);
    }

    [RelayCommand]
    private async Task ApplyDurationLimitsSelectedLines()
    {
        if (Window == null)
        {
            return;
        }

        var selectedIndices = GetSelectedIndices();

        if (selectedIndices.Count == 0)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<BinaryApplyDurationLimitsWindow, BinaryApplyDurationLimitsViewModel>(Window, vm => { });

        if (!result.OkPressed)
        {
            return;
        }

        result.ApplyLimits(Subtitles.ToList(), selectedIndices);
    }

    [RelayCommand]
    private async Task Alignment()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<PickAlignment.PickAlignmentWindow, PickAlignment.PickAlignmentViewModel>(
            Window, vm => vm.Initialize(null, Subtitles.Count));

        if (!result.OkPressed || string.IsNullOrEmpty(result.Alignment))
        {
            return;
        }

        ApplyAlignmentToSubtitles(Subtitles.ToList(), result.Alignment);
    }

    [RelayCommand]
    private async Task AlignmentSelectedLines()
    {
        if (Window == null)
        {
            return;
        }

        var selectedItems = GetSelectedItems();

        if (selectedItems.Count == 0)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<PickAlignment.PickAlignmentWindow, PickAlignment.PickAlignmentViewModel>(
            Window, vm => vm.Initialize(null, selectedItems.Count));

        if (!result.OkPressed || string.IsNullOrEmpty(result.Alignment))
        {
            return;
        }

        ApplyAlignmentToSubtitles(selectedItems, result.Alignment);
    }

    private void ApplyAlignmentToSubtitles(List<BinarySubtitleItem> subtitles, string alignment)
    {
        var marginLeft = Se.Settings.Tools.BinEditLeftMargin;
        var marginTop = Se.Settings.Tools.BinEditTopMargin;
        var marginRight = Se.Settings.Tools.BinEditRightMargin;
        var marginBottom = Se.Settings.Tools.BinEditBottomMargin;

        foreach (var subtitle in subtitles)
        {
            if (subtitle.Bitmap == null)
            {
                continue;
            }

            var screenWidth = subtitle.ScreenSize.Width;
            var screenHeight = subtitle.ScreenSize.Height;
            var imageWidth = (int)subtitle.Bitmap.Size.Width;
            var imageHeight = (int)subtitle.Bitmap.Size.Height;

            // Calculate new position based on alignment with margins
            switch (alignment)
            {
                case "an1": // Bottom Left
                    subtitle.X = marginLeft;
                    subtitle.Y = screenHeight - imageHeight - marginBottom;
                    break;
                case "an2": // Bottom Center
                    subtitle.X = (screenWidth - imageWidth) / 2;
                    subtitle.Y = screenHeight - imageHeight - marginBottom;
                    break;
                case "an3": // Bottom Right
                    subtitle.X = screenWidth - imageWidth - marginRight;
                    subtitle.Y = screenHeight - imageHeight - marginBottom;
                    break;
                case "an4": // Middle Left
                    subtitle.X = marginLeft;
                    subtitle.Y = (screenHeight - imageHeight) / 2;
                    break;
                case "an5": // Middle Center
                    subtitle.X = (screenWidth - imageWidth) / 2;
                    subtitle.Y = (screenHeight - imageHeight) / 2;
                    break;
                case "an6": // Middle Right
                    subtitle.X = screenWidth - imageWidth - marginRight;
                    subtitle.Y = (screenHeight - imageHeight) / 2;
                    break;
                case "an7": // Top Left
                    subtitle.X = marginLeft;
                    subtitle.Y = marginTop;
                    break;
                case "an8": // Top Center
                    subtitle.X = (screenWidth - imageWidth) / 2;
                    subtitle.Y = marginTop;
                    break;
                case "an9": // Top Right
                    subtitle.X = screenWidth - imageWidth - marginRight;
                    subtitle.Y = marginTop;
                    break;
            }
        }

        // Update overlay position if the selected subtitle was adjusted
        UpdateOverlayPosition();
    }

    [RelayCommand]
    private async Task ResizeImages()
    {
        if (Window == null)
        {
            return;
        }

        var itemsToResize = Subtitles.ToList();

        if (itemsToResize.Count == 0)
        {
            await MessageBox.Show(Window, Se.Language.General.Information,
                "No subtitles to resize.",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var result = await _windowService.ShowDialogAsync<BinaryResizeImages.BinaryResizeImagesWindow, BinaryResizeImages.BinaryResizeImagesViewModel>(
            Window, vm => vm.Initialize(itemsToResize));

        if (!result.OkPressed)
        {
            return;
        }

        if (SubtitleGrid != null)
        {
            var currentIndex = SubtitleGrid.SelectedIndex;
            SubtitleGrid.ItemsSource = null;
            SubtitleGrid.ItemsSource = Subtitles;
            SubtitleGrid.SelectedIndex = currentIndex;
        }

        UpdateOverlayPosition();
    }

    [RelayCommand]
    private async Task ChangeResolution()
    {
        if (Window == null)
        {
            return;
        }

        if (Subtitles.Count == 0)
        {
            await MessageBox.Show(Window, Se.Language.General.Information,
                Se.Language.Tools.ImageBasedEdit.NoImageSubtitlesLoaded,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var items = Subtitles.ToList();
        var fromWidth = ScreenWidth;
        var fromHeight = ScreenHeight;
        using var result = await _windowService.ShowDialogAsync<BinaryChangeResolution.BinaryChangeResolutionWindow, BinaryChangeResolution.BinaryChangeResolutionViewModel>(
            Window, vm => vm.Initialize(items, fromWidth, fromHeight));

        if (!result.OkPressed)
        {
            return;
        }

        // The dialog scaled bitmaps and positions; the canvas size is ours (the setters push
        // it to every item and refresh the overlay and position monitor).
        ScreenWidth = result.NewWidth;
        ScreenHeight = result.NewHeight;

        if (SubtitleGrid != null)
        {
            var currentIndex = SubtitleGrid.SelectedIndex;
            SubtitleGrid.ItemsSource = null;
            SubtitleGrid.ItemsSource = Subtitles;
            SubtitleGrid.SelectedIndex = currentIndex;
        }

        UpdateOverlayPosition();
        RefreshStatusText();
    }

    [RelayCommand]
    private async Task MoveCaptions()
    {
        if (Window == null)
        {
            return;
        }

        if (Subtitles.Count == 0)
        {
            await MessageBox.Show(Window, Se.Language.General.Information,
                Se.Language.Tools.ImageBasedEdit.NoImageSubtitlesLoaded,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        await ShowMoveCaptions(Subtitles.ToList());
    }

    [RelayCommand]
    private async Task MoveCaptionsSelectedLines()
    {
        if (Window == null)
        {
            return;
        }

        var selectedItems = GetSelectedItems();
        if (selectedItems.Count == 0)
        {
            return;
        }

        await ShowMoveCaptions(selectedItems);
        ApplyGridSelection(selectedItems);
    }

    private async Task ShowMoveCaptions(List<BinarySubtitleItem> items)
    {
        // Open on the letterbox the position monitor already shows.
        var ratioKey = SelectedLetterboxRatio.SettingsKey;
        var barHeight = _currentLetterboxBarHeight;
        var result = await _windowService.ShowDialogAsync<BinaryMoveCaptions.BinaryMoveCaptionsWindow, BinaryMoveCaptions.BinaryMoveCaptionsViewModel>(
            Window!, vm => vm.Initialize(items, ScreenWidth, ScreenHeight, ratioKey, barHeight));

        if (!result.OkPressed)
        {
            return;
        }

        UpdateOverlayPosition();
        RefreshPositionMonitor();
    }

    [RelayCommand]
    private async Task ResizeImagesSelectedLines()
    {
        if (Window == null)
        {
            return;
        }

        var selectedItems = GetSelectedItems();

        if (selectedItems.Count == 0)
        {
            return;
        }

        using var result = await _windowService.ShowDialogAsync<BinaryResizeImages.BinaryResizeImagesWindow, BinaryResizeImages.BinaryResizeImagesViewModel>(
            Window, vm => vm.Initialize(selectedItems));

        if (!result.OkPressed)
        {
            return;
        }

        ApplyGridSelection(selectedItems);
        UpdateOverlayPosition();
    }

    [RelayCommand]
    private async Task AdjustBrightness()
    {
        if (Window == null)
        {
            return;
        }

        var itemsToAdjust = Subtitles.ToList();

        if (itemsToAdjust.Count == 0)
        {
            await MessageBox.Show(Window, Se.Language.General.Information,
                "No subtitles to adjust.",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var result = await _windowService.ShowDialogAsync<BinaryAdjustBrightness.BinaryAdjustBrightnessWindow, BinaryAdjustBrightness.BinaryAdjustBrightnessViewModel>(
            Window, vm => vm.Initialize(itemsToAdjust));

        if (!result.OkPressed)
        {
            return;
        }

        if (SubtitleGrid != null)
        {
            var currentIndex = SubtitleGrid.SelectedIndex;
            SubtitleGrid.ItemsSource = null;
            SubtitleGrid.ItemsSource = Subtitles;
            SubtitleGrid.SelectedIndex = currentIndex;
        }

        UpdateOverlayPosition();
    }

    [RelayCommand]
    private async Task AdjustBrightnessSelectedLines()
    {
        if (Window == null)
        {
            return;
        }

        var selectedItems = GetSelectedItems();

        if (selectedItems.Count == 0)
        {
            return;
        }

        using var result = await _windowService.ShowDialogAsync<BinaryAdjustBrightness.BinaryAdjustBrightnessWindow, BinaryAdjustBrightness.BinaryAdjustBrightnessViewModel>(
            Window, vm => vm.Initialize(selectedItems));

        if (!result.OkPressed)
        {
            return;
        }

        ApplyGridSelection(selectedItems);
        UpdateOverlayPosition();
    }

    [RelayCommand]
    private async Task AdjustAlpha()
    {
        if (Window == null)
        {
            return;
        }

        var itemsToAdjust = Subtitles.ToList();

        if (itemsToAdjust.Count == 0)
        {
            await MessageBox.Show(Window, Se.Language.General.Information,
                "No subtitles to adjust.",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var result = await _windowService.ShowDialogAsync<BinaryAdjustAlpha.BinaryAdjustAlphaWindow, BinaryAdjustAlpha.BinaryAdjustAlphaViewModel>(
            Window, vm => vm.Initialize(itemsToAdjust));

        if (!result.OkPressed)
        {
            return;
        }

        if (SubtitleGrid != null)
        {
            var currentIndex = SubtitleGrid.SelectedIndex;
            SubtitleGrid.ItemsSource = null;
            SubtitleGrid.ItemsSource = Subtitles;
            SubtitleGrid.SelectedIndex = currentIndex;
        }

        UpdateOverlayPosition();
    }

    [RelayCommand]
    private async Task AdjustAlphaSelectedLines()
    {
        if (Window == null)
        {
            return;
        }

        var selectedItems = GetSelectedItems();

        if (selectedItems.Count == 0)
        {
            return;
        }

        using var result = await _windowService.ShowDialogAsync<BinaryAdjustAlpha.BinaryAdjustAlphaWindow, BinaryAdjustAlpha.BinaryAdjustAlphaViewModel>(
            Window, vm => vm.Initialize(selectedItems));

        if (!result.OkPressed)
        {
            return;
        }

        ApplyGridSelection(selectedItems);
        UpdateOverlayPosition();
    }

    [RelayCommand]
    private async Task AdjustColor()
    {
        if (Window == null)
        {
            return;
        }

        var itemsToAdjust = Subtitles.ToList();

        if (itemsToAdjust.Count == 0)
        {
            await MessageBox.Show(Window, Se.Language.General.Information,
                "No subtitles to adjust.",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var result = await _windowService.ShowDialogAsync<BinaryAdjustColor.BinaryAdjustColorWindow, BinaryAdjustColor.BinaryAdjustColorViewModel>(
            Window, vm => vm.Initialize(itemsToAdjust));

        if (!result.OkPressed)
        {
            return;
        }

        if (SubtitleGrid != null)
        {
            var currentIndex = SubtitleGrid.SelectedIndex;
            SubtitleGrid.ItemsSource = null;
            SubtitleGrid.ItemsSource = Subtitles;
            SubtitleGrid.SelectedIndex = currentIndex;
        }

        UpdateOverlayPosition();
    }

    [RelayCommand]
    private async Task AdjustColorSelectedLines()
    {
        if (Window == null)
        {
            return;
        }

        var selectedItems = GetSelectedItems();

        if (selectedItems.Count == 0)
        {
            return;
        }

        using var result = await _windowService.ShowDialogAsync<BinaryAdjustColor.BinaryAdjustColorWindow, BinaryAdjustColor.BinaryAdjustColorViewModel>(
            Window, vm => vm.Initialize(selectedItems));

        if (!result.OkPressed)
        {
            return;
        }

        ApplyGridSelection(selectedItems);
        UpdateOverlayPosition();
    }

    [RelayCommand]
    private void CenterHorizontally()
    {
        foreach (var subtitle in Subtitles)
        {
            if (subtitle.Bitmap == null) continue;
            subtitle.X = (subtitle.ScreenSize.Width - (int)subtitle.Bitmap.Size.Width) / 2;
        }

        UpdateOverlayPosition();
    }

    [RelayCommand]
    private void CenterHorizontallySelectedLines()
    {
        if (SubtitleGrid?.SelectedItems == null) return;
        foreach (var item in SubtitleGrid.SelectedItems)
        {
            if (item is BinarySubtitleItem subtitle && subtitle.Bitmap != null)
                subtitle.X = (subtitle.ScreenSize.Width - (int)subtitle.Bitmap.Size.Width) / 2;
        }

        UpdateOverlayPosition();
    }

    [RelayCommand]
    private void TopAlign()
    {
        var marginTop = Se.Settings.Tools.BinEditTopMargin;
        foreach (var subtitle in Subtitles)
            subtitle.Y = marginTop;

        UpdateOverlayPosition();
    }

    [RelayCommand]
    private void TopAlignSelectedLines()
    {
        var marginTop = Se.Settings.Tools.BinEditTopMargin;
        if (SubtitleGrid?.SelectedItems == null) return;
        foreach (var item in SubtitleGrid.SelectedItems)
            if (item is BinarySubtitleItem subtitle)
                subtitle.Y = marginTop;

        UpdateOverlayPosition();
    }

    [RelayCommand]
    private void BottomAlign()
    {
        var marginBottom = Se.Settings.Tools.BinEditBottomMargin;
        foreach (var subtitle in Subtitles)
        {
            if (subtitle.Bitmap == null) continue;
            subtitle.Y = subtitle.ScreenSize.Height - (int)subtitle.Bitmap.Size.Height - marginBottom;
        }

        UpdateOverlayPosition();
    }

    [RelayCommand]
    private void BottomAlignSelectedLines()
    {
        var marginBottom = Se.Settings.Tools.BinEditBottomMargin;
        if (SubtitleGrid?.SelectedItems == null) return;
        foreach (var item in SubtitleGrid.SelectedItems)
        {
            if (item is BinarySubtitleItem subtitle && subtitle.Bitmap != null)
                subtitle.Y = subtitle.ScreenSize.Height - (int)subtitle.Bitmap.Size.Height - marginBottom;
        }

        UpdateOverlayPosition();
    }

    [RelayCommand]
    private void BottomAlignBaseline()
    {
        BottomAlignOnBaseline(Subtitles.ToList());
    }

    [RelayCommand]
    private void BottomAlignBaselineSelectedLines()
    {
        if (SubtitleGrid?.SelectedItems == null) return;
        BottomAlignOnBaseline(SubtitleGrid.SelectedItems.OfType<BinarySubtitleItem>().ToList());
    }

    /// <summary>
    /// Bottom aligns on the last text line's baseline instead of the image edge, so a line with
    /// descenders ("jabc") sits on the same line as one without ("abc").
    /// </summary>
    private void BottomAlignOnBaseline(List<BinarySubtitleItem> subtitles)
    {
        var marginBottom = Se.Settings.Tools.BinEditBottomMargin;
        foreach (var subtitle in subtitles)
        {
            if (subtitle.Bitmap == null) continue;
            using var skBitmap = subtitle.Bitmap.ToSkBitmap();
            var minLineHeight = subtitle.ScreenSize.Height >= 1080 ? 25 : 12;
            var descent = ImageBaselineFinder.GetDescent(skBitmap, minLineHeight);
            subtitle.Y = subtitle.ScreenSize.Height - skBitmap.Height - marginBottom + descent;
        }

        UpdateOverlayPosition();
    }

    [RelayCommand]
    private void Crop()
    {
        var itemsToCrop = Subtitles.ToList();
        if (itemsToCrop.Count == 0) return;

        foreach (var subtitle in itemsToCrop)
        {
            if (subtitle.Bitmap == null) continue;
            using var skBitmap = subtitle.Bitmap.ToSkBitmap();
            using var cropped = skBitmap.CropTransparentColors(out var offsetX, out var offsetY);
            var old = subtitle.Bitmap;
            subtitle.Bitmap = cropped.ToAvaloniaBitmap();
            old?.Dispose();
            subtitle.X += offsetX;
            subtitle.Y += offsetY;
        }

        if (SubtitleGrid != null)
        {
            var currentIndex = SubtitleGrid.SelectedIndex;
            SubtitleGrid.ItemsSource = null;
            SubtitleGrid.ItemsSource = Subtitles;
            SubtitleGrid.SelectedIndex = currentIndex;
        }

        UpdateOverlayPosition();
        RefreshStatusText();
    }

    [RelayCommand]
    private void CropSelectedLines()
    {
        var selectedItems = new List<BinarySubtitleItem>();
        if (SubtitleGrid?.SelectedItems != null)
        {
            foreach (var item in SubtitleGrid.SelectedItems)
                if (item is BinarySubtitleItem binaryItem)
                    selectedItems.Add(binaryItem);
        }

        if (selectedItems.Count == 0) return;

        foreach (var subtitle in selectedItems)
        {
            if (subtitle.Bitmap == null) continue;
            using var skBitmap = subtitle.Bitmap.ToSkBitmap();
            using var cropped = skBitmap.CropTransparentColors(out var offsetX, out var offsetY);
            var old = subtitle.Bitmap;
            subtitle.Bitmap = cropped.ToAvaloniaBitmap();
            old?.Dispose();
            subtitle.X += offsetX;
            subtitle.Y += offsetY;
        }

        ApplyGridSelection(selectedItems);
        UpdateOverlayPosition();
        RefreshStatusText();
    }

    [RelayCommand]
    private async Task AdjustAllTimes() => await DoAdjustAllTimes();

    [RelayCommand]
    private async Task AdjustAllTimesSelectedLines()
    {
        if (SubtitleGrid?.SelectedItems?.Count == 0)
        {
            return;
        }

        await DoAdjustAllTimes(forceSelectedLines: true);
    }

    private async Task DoAdjustAllTimes(bool forceSelectedLines = false)
    {
        if (Window == null)
        {
            return;
        }

        var selectedIndices = GetSelectedIndices(); // already in row order

        var selectedItems = selectedIndices.Count > 0
            ? selectedIndices.Select(i => Subtitles[i]).ToList()
            : null;

        void RefreshGrid()
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (SubtitleGrid?.SelectedItems is not { } gridSelection || selectedItems == null) return;
                gridSelection.Clear();
                foreach (var item in selectedItems)
                    gridSelection.Add(item);
            });
        }

        await _windowService.ShowDialogAsync<BinaryAdjustAllTimesWindow, BinaryAdjustAllTimesViewModel>(
            Window, vm =>
            {
                vm.Initialize(Subtitles, selectedIndices, RefreshGrid);
                if (forceSelectedLines)
                {
                    vm.AdjustAll = false;
                    vm.AdjustSelectedLinesAndForward = false;
                    vm.AdjustSelectedLines = true;
                }
            });
    }

    [RelayCommand]
    private async Task ChangeFrameRate()
    {
        if (Window == null)
        {
            return;
        }

        // SE 4 parity: the current frame rate is the "from" rate, and the loaded video (if any)
        // is shown with its detected rate so the user can see where that number came from.
        var videoFileName = VideoPlayerControl?.VideoPlayer.FileName;
        var videoFrameRate = 0.0;
        if (!string.IsNullOrEmpty(videoFileName) && File.Exists(videoFileName))
        {
            videoFrameRate = await Task.Run(() => (double)FfmpegMediaInfo2.Parse(videoFileName).FramesRate);
        }

        // The "from" rate is the one the subtitle is timed at - the bottom bar frame rate, which
        // for a loaded Blu-ray sup is its own, not the main window's (issue #15549).
        var currentFrameRate = GetFrameRate();
        var result = await _windowService.ShowDialogAsync<ChangeFrameRateWindow, ChangeFrameRateViewModel>(Window,
            vm => { vm.Initialize(videoFileName, videoFrameRate, currentFrameRate); });

        if (!result.OkPressed)
        {
            return;
        }

        var ratio = ChangeFrameRateViewModel.GetFrameRateRatio(result.SelectedFromFrameRate, result.SelectedToFrameRate);
        ScaleBinarySubtitleTimes(Subtitles, ratio);
        SetFrameRate(result.SelectedToFrameRate, BinaryEditFrameRateSource.Manual);
    }

    /// <summary>
    /// The frame rate in the bottom bar combo box, falling back to the current frame rate.
    /// </summary>
    internal double GetFrameRate()
    {
        return double.TryParse(SelectedFrameRate, NumberStyles.Float, CultureInfo.InvariantCulture, out var frameRate) && frameRate > 0
            ? frameRate
            : Se.Settings.General.CurrentFrameRate;
    }

    private void SetFrameRate(double frameRate, BinaryEditFrameRateSource source, double declaredFrameRate = 0)
    {
        _isSettingFrameRate = true;
        try
        {
            SelectedFrameRate = FrameRateHelper.SelectInList(FrameRates, NormalizeFrameRate(frameRate));
        }
        finally
        {
            _isSettingFrameRate = false;
        }

        _frameRateSource = source;
        FrameRateHint = GetFrameRateHint(source, declaredFrameRate);
    }

    partial void OnSelectedFrameRateChanged(string value)
    {
        if (_isSettingFrameRate || string.IsNullOrEmpty(value))
        {
            return;
        }

        _frameRateSource = BinaryEditFrameRateSource.Manual;
        FrameRateHint = GetFrameRateHint(BinaryEditFrameRateSource.Manual, 0);
        if (_dirtyTrackingActive)
        {
            _isDirty = true;
        }
    }

    /// <summary>
    /// A Blu-ray sup sets the frame rate its time codes are on (the declared one when they fit
    /// it); anything else keeps the frame rate there is.
    /// </summary>
    private void SetFrameRateFromLoadedSubtitle(IOcrSubtitle? subtitle)
    {
        if (subtitle is not OcrSubtitleBluRay bluRay || bluRay.Count == 0)
        {
            return;
        }

        var (frameRate, source) = GetLoadedSupFrameRate(bluRay.FrameRate, bluRay.DeclaredFrameRate, Se.Settings.General.CurrentFrameRate);
        SetFrameRate(frameRate, source, bluRay.DeclaredFrameRate);
    }

    /// <summary>
    /// After a video is opened: use its frame rate, asking first when the current one came from
    /// the subtitle file or the user and differs (issue #15549).
    /// </summary>
    private async Task OpenVideoAndReadFrameRate(string videoFileName)
    {
        if (VideoPlayerControl == null || string.IsNullOrEmpty(videoFileName))
        {
            return;
        }

        var version = ++_videoVersion;
        SetFrameGrid(null);
        await VideoPlayerControl.Open(videoFileName);
        if (Window == null || version != _videoVersion)
        {
            return;
        }

        double videoFrameRate;
        try
        {
            var result = await Task.Run(() =>
            {
                var info = FfmpegMediaInfo2.Parse(videoFileName);
                return (Rate: (double)info.FramesRate, Grid: TimeCodesHelper.LoadGrid(videoFileName, info.Duration?.TotalSeconds ?? 0));
            });
            if (version != _videoVersion)
            {
                return;
            }

            SetFrameGrid(result.Grid);
            videoFrameRate = result.Rate;
        }
        catch
        {
            return;
        }

        var currentFrameRate = GetFrameRate();
        var action = GetVideoFrameRateAction(_frameRateSource, currentFrameRate, videoFrameRate);
        if (action == VideoFrameRateAction.Ask)
        {
            var message = string.Format(Se.Language.Tools.ImageBasedEdit.UseVideoFrameRateXInsteadOfY,
                FormatFrameRate(videoFrameRate), FormatFrameRate(currentFrameRate));
            var answer = await MessageBox.Show(Window, Se.Language.General.FrameRate, message, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            action = answer == MessageBoxResult.Yes ? VideoFrameRateAction.Use : VideoFrameRateAction.Keep;
        }

        if (version == _videoVersion && action == VideoFrameRateAction.Use)
        {
            SetFrameRate(videoFrameRate, BinaryEditFrameRateSource.Video);
        }
    }

    public enum VideoFrameRateAction
    {
        Keep,
        Use,
        Ask,
    }

    /// <summary>
    /// What to do with an opened video's frame rate: nothing when unknown or the same, take it
    /// when the current one is just the default, ask when the file or the user chose it.
    /// </summary>
    internal static VideoFrameRateAction GetVideoFrameRateAction(BinaryEditFrameRateSource source, double currentFrameRate, double videoFrameRate)
    {
        if (videoFrameRate <= 0 || Math.Abs(NormalizeFrameRate(videoFrameRate) - NormalizeFrameRate(currentFrameRate)) < 0.01)
        {
            return VideoFrameRateAction.Keep;
        }

        return source == BinaryEditFrameRateSource.Current ? VideoFrameRateAction.Use : VideoFrameRateAction.Ask;
    }

    /// <summary>
    /// The frame rate of a loaded Blu-ray sup: the detected one (the declared one when its times
    /// fit it), else the current frame rate when no rate fits.
    /// </summary>
    internal static (double FrameRate, BinaryEditFrameRateSource Source) GetLoadedSupFrameRate(double detectedFrameRate, double declaredFrameRate, double currentFrameRate)
    {
        if (detectedFrameRate <= 0)
        {
            return (currentFrameRate, BinaryEditFrameRateSource.Current);
        }

        return Math.Abs(detectedFrameRate - declaredFrameRate) < 0.001
            ? (detectedFrameRate, BinaryEditFrameRateSource.Declared)
            : (detectedFrameRate, BinaryEditFrameRateSource.Detected);
    }

    /// <summary>
    /// Binary Edit uses the project rate for D-Cinema SMPTE and the bitmap source rate
    /// for the other formats when available.
    /// </summary>
    internal static double GetExportFrameRate(IExportHandler exportHandler, double binaryEditFrameRate, double currentFrameRate)
    {
        return exportHandler is ExportHandlerDCinemaSmpte2014Png || binaryEditFrameRate <= 0
            ? currentFrameRate
            : binaryEditFrameRate;
    }

    /// <summary>
    /// 24000/1001 etc. as the "23.976" the combo box lists - the sup writer maps those back to
    /// the exact NTSC fractions.
    /// </summary>
    internal static double NormalizeFrameRate(double frameRate)
    {
        return Math.Round(frameRate, 3);
    }

    private static string FormatFrameRate(double frameRate)
    {
        return NormalizeFrameRate(frameRate).ToString(CultureInfo.InvariantCulture);
    }

    private static string GetFrameRateHint(BinaryEditFrameRateSource source, double declaredFrameRate)
    {
        var l = Se.Language.Tools.ImageBasedEdit;
        var sourceText = source switch
        {
            BinaryEditFrameRateSource.Declared => l.FrameRateDeclaredInFile,
            BinaryEditFrameRateSource.Detected => string.Format(l.FrameRateDetectedFromTimeCodesX,
                declaredFrameRate > 0 ? FormatFrameRate(declaredFrameRate) : "?"),
            BinaryEditFrameRateSource.Video => l.FrameRateFromVideo,
            BinaryEditFrameRateSource.Manual => l.FrameRateSetManually,
            _ => l.FrameRateCurrent,
        };

        return sourceText + Environment.NewLine + Environment.NewLine + l.FrameRateUsageInfo;
    }

    [RelayCommand]
    private async Task ChangeSpeed()
    {
        if (Window == null)
        {
            return;
        }

        var selectedIndices = new List<int>();
        if (SubtitleGrid?.SelectedItems != null)
        {
            foreach (var item in SubtitleGrid.SelectedItems)
            {
                if (item is BinarySubtitleItem binaryItem)
                {
                    var index = Subtitles.IndexOf(binaryItem);
                    if (index >= 0)
                    {
                        selectedIndices.Add(index);
                    }
                }
            }
        }

        selectedIndices.Sort();

        var selectedItems = selectedIndices.Count > 0
            ? selectedIndices.Select(i => Subtitles[i]).ToList()
            : null;

        void RefreshGrid()
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (SubtitleGrid?.SelectedItems is not { } gridSelection || selectedItems == null) return;
                gridSelection.Clear();
                foreach (var item in selectedItems)
                    gridSelection.Add(item);
            });
        }

        // Recompute from the original times so repeated clicks on Apply never compound the factor.
        var originalTimes = Subtitles.ToDictionary(
            s => s,
            s => (s.StartTime.TotalMilliseconds, s.EndTime.TotalMilliseconds));

        void ApplyScaled(IEnumerable<BinarySubtitleItem> items, double factor)
        {
            foreach (var s in items)
            {
                if (!originalTimes.TryGetValue(s, out var o))
                {
                    continue;
                }

                s.StartTime = TimeSpanExtensions.FromMillisecondsWholeMilliseconds(o.Item1 * factor);
                s.EndTime = TimeSpanExtensions.FromMillisecondsWholeMilliseconds(o.Item2 * factor);
            }
        }

        void ApplySpeed(double speed, bool all, bool selected, bool selectedAndForward)
        {
            if (speed <= 0)
            {
                return;
            }

            var factor = 100.0 / speed;
            if (selectedAndForward && selectedIndices.Count > 0)
                ApplyScaled(Subtitles.Skip(selectedIndices[0]), factor);
            else if (selected && selectedIndices.Count > 0)
                ApplyScaled(selectedIndices.Select(i => Subtitles[i]), factor);
            else
                ApplyScaled(Subtitles, factor);
            RefreshGrid();
        }

        // The dialog applies via this callback (Apply), so there is nothing to re-apply here
        // when it closes - re-applying compounded the factor.
        await _windowService.ShowDialogAsync<ChangeSpeedWindow, ChangeSpeedViewModel>(Window, vm => { vm.Initialize(selectedIndices.Count > 0, ApplySpeed); });
    }

    [RelayCommand]
    private async Task OpenVideo()
    {
        if (Window == null)
        {
            return;
        }

        if (VideoPlayerControl == null)
        {
            return;
        }

        var currentVideoFileName = VideoPlayerControl.VideoPlayer.FileName;
        if (!string.IsNullOrEmpty(currentVideoFileName))
        {
            _videoVersion++;
            SetFrameGrid(null);
            VideoPlayerControl.VideoPlayer.CloseFile();
        }

        var videoFileName = await _fileHelper.PickOpenVideoFile(Window, Se.Language.General.OpenVideoFileTitle,
            lastOpenedFilePath: string.IsNullOrEmpty(currentVideoFileName) ? _sourceFileName : currentVideoFileName);
        if (string.IsNullOrEmpty(videoFileName))
        {
            return;
        }

        await OpenVideoAndReadFrameRate(videoFileName);
    }

    internal void VideoPlayerAreaPointerPressed()
    {
        if (VideoPlayerControl == null || !ShouldOpenVideoPickerOnSurfaceClick(VideoPlayerControl.VideoPlayer.FileName))
        {
            return;
        }

        Dispatcher.UIThread.Post(() => OpenVideoCommand.Execute(null));
    }

    [RelayCommand]
    private void CloseVideo()
    {
        SetFrameGrid(null);
        _videoVersion++;
        VideoPlayerControl?.Close();
    }

    [RelayCommand]
    private void ToggleCurrentSubtitleWhilePlaying()
    {
        SelectCurrentSubtitleWhilePlaying = !SelectCurrentSubtitleWhilePlaying;
    }

    [RelayCommand]
    private async Task Settings()
    {
        if (Window == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<BinarySettings.BinarySettingsWindow, BinarySettings.BinarySettingsViewModel>(Window, vm => { });

        if (!result.OkPressed)
        {
            return;
        }
    }

    [RelayCommand]
    private async Task ExportImage()
    {
        if (Window == null)
        {
            return;
        }

        var selectedItem = SelectedSubtitle;
        if (selectedItem == null || selectedItem.Bitmap == null)
        {
            return;
        }

        var fileName = await _fileHelper.PickSaveFile(Window, ".png", "export.png", Se.Language.General.SaveImageAs);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        using var skBitmap = selectedItem.Bitmap.ToSkBitmap();
        var pngBytes = skBitmap.ToPngArray();
        if (!await ExportFileWriter.TryWriteAsync(Window, fileName, () => System.IO.File.WriteAllBytesAsync(fileName, pngBytes)))
        {
            return;
        }
    }

    [RelayCommand]
    private void InsertBefore()
    {
        if (Window == null || SubtitleGrid?.SelectedItems?.Count != 1)
        {
            return;
        }

        var selectedItem = SelectedSubtitle;
        if (selectedItem == null || selectedItem.Bitmap == null)
        {
            return;
        }

        // The new line ends one gap BEFORE the selected line starts (this used to ADD the gap,
        // overlapping the selected line - and setting EndTime before StartTime let the
        // duration-preserving property cascade shrink the new line to gap length). StartTime
        // must be set first, like InsertAfter does.
        var newItem = new BinarySubtitleItem(selectedItem);
        var newEndMs = Math.Max(selectedItem.StartTime.TotalMilliseconds - Se.Settings.General.MinimumBetweenLines.GetMilliseconds(), 0);
        var newStartMs = Math.Max(newEndMs - Se.Settings.General.NewEmptyDefaultMs, 0);
        newItem.StartTime = TimeSpan.FromMilliseconds(newStartMs);
        newItem.EndTime = TimeSpan.FromMilliseconds(newEndMs);
        var selectedIndex = SubtitleGrid.SelectedIndex;
        Subtitles.Insert(selectedIndex, newItem);
        Renumber();
        SelectAndScrollToRow(selectedIndex);
    }

    [RelayCommand]
    private void InsertAfter()
    {
        if (Window == null || SubtitleGrid?.SelectedItems?.Count != 1)
        {
            return;
        }

        var selectedItem = SelectedSubtitle;
        if (selectedItem == null || selectedItem.Bitmap == null)
        {
            return;
        }

        var newItem = new BinarySubtitleItem(selectedItem);
        newItem.StartTime = TimeSpan.FromMilliseconds(selectedItem.EndTime.TotalMilliseconds + Se.Settings.General.MinimumBetweenLines.GetMilliseconds());
        newItem.EndTime = TimeSpan.FromMilliseconds(newItem.StartTime.TotalMilliseconds + Se.Settings.General.NewEmptyDefaultMs);
        var selectedIndex = SubtitleGrid.SelectedIndex;
        Subtitles.Insert(selectedIndex + 1, newItem);
        Renumber();
        SelectAndScrollToRow(selectedIndex + 1);
    }

    [RelayCommand]
    private void ToggleForced()
    {
        if (Window == null || SubtitleGrid?.SelectedItems is not { Count: > 0 })
        {
            return;
        }

        var selectedItems = GetSelectedItems();
        foreach (var item in selectedItems)
        {
            item.IsForced = !item.IsForced;
        }
    }

    [RelayCommand]
    private void SelectForcedLines()
    {
        ApplyGridSelection(Subtitles.Where(s => s.IsForced).ToList(), preserveScroll: true);
    }

    [RelayCommand]
    private void SelectNonForcedLines()
    {
        ApplyGridSelection(Subtitles.Where(s => !s.IsForced).ToList(), preserveScroll: true);
    }

    // Captured before any await so focus shift cannot clear the grid selection.
    private List<BinarySubtitleItem> GetSelectedItems() =>
        SubtitleGrid?.SelectedItems?.Cast<BinarySubtitleItem>().ToList() ?? [];

    // One pass over the rows with a set, in row order: IndexOf per selected item was O(n * k),
    // millions of comparisons for "select all" on a large image subtitle.
    private List<int> GetSelectedIndices()
    {
        var selectedItems = SubtitleGrid?.SelectedItems;
        if (selectedItems == null || selectedItems.Count == 0)
        {
            return [];
        }

        var selected = new HashSet<BinarySubtitleItem>(selectedItems.Count, ReferenceEqualityComparer.Instance);
        foreach (var item in selectedItems)
        {
            if (item is BinarySubtitleItem binaryItem)
            {
                selected.Add(binaryItem);
            }
        }

        var indices = new List<int>(selected.Count);
        for (var i = 0; i < Subtitles.Count && indices.Count < selected.Count; i++)
        {
            if (selected.Contains(Subtitles[i]))
            {
                indices.Add(i);
            }
        }

        return indices;
    }

    // Adding many rows to a realized grid's SelectedItems is O(n) visual work per
    // row, so selecting all forced/non-forced lines on a large file hangs (#11529).
    // Detaching ItemsSource de-realizes the rows so the adds only touch the grid's
    // internal selection table; a single layout pass repaints after we reattach.
    private void ApplyGridSelection(IReadOnlyList<BinarySubtitleItem> items, bool preserveScroll = false)
    {
        if (SubtitleGrid == null)
        {
            return;
        }

        ScrollViewer? scrollViewer = null;
        Vector savedOffset = default;
        if (preserveScroll)
        {
            _subtitleGridScrollViewer ??= SubtitleGrid.GetRowsScrollViewer();
            scrollViewer = _subtitleGridScrollViewer;
            savedOffset = scrollViewer?.Offset ?? default;
        }

        var itemsSource = SubtitleGrid.ItemsSource;
        SubtitleGrid.ItemsSource = null;
        SubtitleGrid.ItemsSource = itemsSource;

        SubtitleGrid.SelectedItems?.Clear();
        foreach (var item in items)
        {
            SubtitleGrid.SelectedItems?.Add(item);
        }

        if (preserveScroll && scrollViewer != null)
        {
            var offset = savedOffset;
            var sv = scrollViewer;
            Dispatcher.UIThread.Post(() => sv.Offset = offset, DispatcherPriority.Background);
        }
    }

    private void Renumber()
    {
        for (int i = 0; i < Subtitles.Count; i++)
        {
            Subtitles[i].Number = i + 1;
        }
    }

    [RelayCommand]
    private async Task ImportImage()
    {
        if (Window == null)
        {
            return;
        }

        var selectedItem = SelectedSubtitle;
        if (selectedItem == null)
        {
            return;
        }

        var fileName = await _fileHelper.PickOpenImageFile(Window, Se.Language.General.OpenImageFile);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        try
        {
            using var stream = File.OpenRead(fileName);
            using var skBitmap = SkiaSharp.SKBitmap.Decode(stream);
            if (skBitmap == null)
            {
                await MessageBox.Show(Window, Se.Language.General.Error, "Unable to load image file.",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            var old = selectedItem.Bitmap;
            selectedItem.Bitmap = skBitmap.ToAvaloniaBitmap();
            old?.Dispose();

            UpdateOverlayPosition();
            RefreshStatusText();
        }
        catch (Exception ex)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, $"Failed to import image: {ex.Message}",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    [RelayCommand]
    private async Task SetText()
    {
        if (Window == null)
        {
            return;
        }

        // Only allow if exactly one subtitle is selected
        if (SelectedSubtitle == null)
        {
            await MessageBox.Show(Window, Se.Language.Edit.NoSubtitleSelected, Se.Language.Edit.PleaseSelectExactlyOneSubtitle,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // Show the SetText dialog
        var result = await _windowService.ShowDialogAsync<SetText.SetTextWindow, SetText.SetTextViewModel>(Window!);

        if (result.OkPressed && result.ResultBitmap != null)
        {
            // Replace the selected subtitle's bitmap
            SelectedSubtitle.Bitmap?.Dispose();
            SelectedSubtitle.Bitmap = result.ResultBitmap.ToAvaloniaBitmap();

            // Update the overlay
            UpdateOverlayPosition();
            RefreshStatusText();

            // Clean up
            result.ResultBitmap.Dispose();
        }
    }

    [RelayCommand]
    private void Ok()
    {
        OkPressed = true;
        Window?.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        Window?.Close();
    }

    [RelayCommand]
    private async Task RemoveFades()
    {
        if (Window == null)
        {
            return;
        }

        if (Subtitles.Count == 0)
        {
            await MessageBox.Show(Window, Se.Language.General.Information,
                Se.Language.Tools.ImageBasedEdit.NoImageSubtitlesLoaded,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var selectedItem = SelectedSubtitle;
        var items = Subtitles.ToList();
        var removed = FadeRemover.RemoveFades(items);
        if (removed == 0)
        {
            await MessageBox.Show(Window, Se.Language.General.Information,
                Se.Language.Tools.ImageBasedEdit.RemoveFadeInOutNothingFound,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        foreach (var item in Subtitles)
        {
            item.PropertyChanged -= OnSubtitleItemPropertyChanged;
        }

        Subtitles.Clear();
        foreach (var item in items)
        {
            Subtitles.Add(item);
            item.PropertyChanged += OnSubtitleItemPropertyChanged;
        }

        Renumber();
        _isDirty = true;
        if (SubtitleGrid != null)
        {
            var newIndex = selectedItem != null ? Subtitles.IndexOf(selectedItem) : -1;
            SubtitleGrid.ItemsSource = null;
            SubtitleGrid.ItemsSource = Subtitles;
            SelectAndScrollToRow(Math.Max(0, newIndex));
        }

        UpdateOverlayPosition();
        RefreshPositionMonitor();
        RefreshStatusText();

        await MessageBox.Show(Window, Se.Language.General.Information,
            string.Format(Se.Language.Tools.ImageBasedEdit.RemoveFadeInOutXLinesRemoved, removed),
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    [RelayCommand]
    private void SortByStartTime()
    {
        var selectedItem = SelectedSubtitle;
        var sorted = Subtitles.OrderBy(s => s.StartTime).ToList();
        foreach (var item in sorted)
            item.PropertyChanged -= OnSubtitleItemPropertyChanged;
        Subtitles.Clear();
        foreach (var item in sorted)
        {
            Subtitles.Add(item);
        }
        Renumber();
        if (SubtitleGrid != null)
        {
            var newIndex = selectedItem != null ? Subtitles.IndexOf(selectedItem) : -1;
            SubtitleGrid.ItemsSource = null;
            SubtitleGrid.ItemsSource = Subtitles;
            SelectAndScrollToRow(newIndex);
        }
        RefreshStatusText();
    }

    [RelayCommand]
    private async Task AppendSubtitle()
    {
        if (Window == null)
        {
            return;
        }

        var fileName = await _fileHelper.PickOpenFile(Window, Se.Language.General.OpenSubtitleFileTitle, Se.Language.General.ImageBasedSubtitles, "*.sup;*.sub;*.ts;*.m2ts;*.mts;*.rec;*.mkv;*.mks;*.mp4;*.m4v;*.mov;*.3gp;*.avi;*.divx;*.xml;*.ttml;*.dfxp;*.vtt;*.webvtt", Se.Language.General.AllFiles, "*.*", folderKey: LastOpenFolders.Subtitles);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        var suggestedOffset = Subtitles.Count > 0
            ? Subtitles[^1].EndTime
            : TimeSpan.Zero;

        var settings = await _windowService.ShowDialogAsync<BinaryAppendSubtitle.BinaryAppendSubtitleWindow, BinaryAppendSubtitle.BinaryAppendSubtitleViewModel>(
            Window, vm => vm.Initialize(suggestedOffset));

        if (!settings.OkPressed)
        {
            return;
        }

        var imageSubtitle = await LoadImageSubtitle(fileName);
        if (imageSubtitle == null)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, Se.Language.Tools.ImageBasedEdit.ImageBasedFormatNotSupported, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var ocrItems = imageSubtitle.MakeOcrSubtitleItems();
        if (ocrItems.Count == 0)
        {
            await MessageBox.Show(Window, Se.Language.General.Error, Se.Language.General.NoSubtitlesFound, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var firstAppendedIndex = Subtitles.Count;
        foreach (var ocrItem in ocrItems)
        {
            var newItem = new BinarySubtitleItem(ocrItem, -1);
            if (settings.AppendTimeCodes)
            {
                newItem.StartTime = ocrItem.StartTime + settings.TimeOffset;
                newItem.EndTime = ocrItem.EndTime + settings.TimeOffset;
            }
            else
            {
                newItem.StartTime = ocrItem.StartTime;
                newItem.EndTime = ocrItem.EndTime;
            }
            Subtitles.Add(newItem);
        }

        Renumber();
        SelectAndScrollToRow(firstAppendedIndex);
        RefreshStatusText();
    }

    public void OnKeyDown(KeyEventArgs e)
    {
        // F10 toggles menu-bar activation (Windows standard): the first press moves keyboard focus
        // into the menu bar, a second press deactivates it and restores the previous focus, so it can
        // be reached and read without a mouse (#11745). A user-assigned F10 shortcut wins over the
        // menu toggle (#12504) - the menu stays reachable via Alt.
        if (e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.None && !_shortcutManager.HasSingleKeyShortcut("F10"))
        {
            if (IsMenuFocused() || Menu is { IsOpen: true })
            {
                DeactivateMenu();
                e.Handled = true;
                return;
            }

            if (ActivateMenu())
            {
                e.Handled = true;
                return;
            }
        }

        // Bare Alt activating/deactivating the menu bar is owned by Avalonia's built-in
        // AccessKeyHandler; running a second toggle here made the two cancel each other out whenever
        // a control inside the window had keyboard focus (#12087). Only remember the focused control,
        // so an Escape deactivation after a built-in Alt activation can restore it.
        if (e.Key is Key.LeftAlt or Key.RightAlt && e.KeyModifiers == KeyModifiers.Alt &&
            Menu is not { IsOpen: true } && !IsMenuFocused())
        {
            _focusBeforeMenu = Window?.FocusManager?.GetFocusedElement() as Control;
        }

        // Alt while keyboard focus is inside an open drop-down must close the whole menu (Windows
        // standard). The built-in AccessKeyHandler owns that toggle, but its key-down handler
        // ignores any key whose focused element is not a visual descendant of the window - and
        // drop-down items live in their own popup top-level, so a second Alt while navigating a
        // drop-down did nothing (#12087). Close on the *release*, not here: the built-in tunnel
        // key-up handler still holds "showing access keys" state from the activation, and its
        // MainMenu.Open() call would instantly undo a close done on the press (it no-ops while
        // the menu is still open). Mirrors MainViewModel.OnKeyDownHandler.
        if (e.Key is Key.LeftAlt or Key.RightAlt)
        {
            if (e.KeyModifiers == KeyModifiers.Alt &&
                Menu is { IsOpen: true } && IsMenuFocused() &&
                Window?.FocusManager?.GetFocusedElement() is Visual focusedVisual &&
                TopLevel.GetTopLevel(focusedVisual) is { } focusedTopLevel &&
                !ReferenceEquals(focusedTopLevel, Window))
            {
                _altClosesMenuOnKeyUp = true;
            }
        }
        else
        {
            // Alt+<key> is a shortcut or access key, not a toggle - releasing Alt afterwards
            // must leave the menu alone (mirrors the built-in "ignore Alt up" bookkeeping).
            _altClosesMenuOnKeyUp = false;
        }

        // While the menu has keyboard focus, let it own its own navigation keys. The window key
        // handler runs even on keys the menu already handled (handledEventsToo: true), so without
        // this arrow/Enter would be consumed as shortcuts, breaking menu navigation. Escape is
        // handled here so that, once no drop-down is open, it fully deactivates the bar and restores
        // focus instead of leaving it half-focused (and without closing the whole window) (#11745).
        if (IsMenuFocused())
        {
            // Only deactivate when this Escape did not just close an open drop-down. The handler runs
            // (handledEventsToo) after the menu's own Escape handling, which closes a drop-down while
            // keeping the bar open (Menu.IsOpen stays true), but leaves focus stranded on the menu
            // when it closes the bar itself (IsOpen false) - so IsOpen distinguishes "close the
            // submenu" from "leave the bar", giving the two-stage Escape behavior (#11745, #12087).
            if (e.Key == Key.Escape && Menu is { IsOpen: false })
            {
                DeactivateMenu();
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.Escape)
        {
            if (!e.Handled && Window?.OwnedWindows.Count == 0)
            {
                e.Handled = true;
                Cancel();
            }
            return;
        }

        if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = true;
            Ok();
            return;
        }

        if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/binary-edit");
            return;
        }

        // Handle shortcuts
        _shortcutManager.OnKeyPressed(this, e);
        if (_shortcutManager.GetActiveKeys().Count == 0)
        {
            return;
        }

        var relayCommand = _shortcutManager.CheckShortcuts(e, "General");
        if (relayCommand != null)
        {
            e.Handled = true;
            relayCommand.Execute(null);
        }
    }

    /// <summary>
    /// Tunnelling pointer handler that tells <see cref="_altMenuActivationGuard"/> when Alt was used as
    /// a mouse modifier, so the menu-bar activation Avalonia performs on the following Alt release can
    /// be undone again (discussion #11744).
    /// </summary>
    internal void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            return; // plain clicks arm nothing, and this runs on every press in the window
        }

        var isMenuPress = Menu is { IsOpen: true } || IsWithinMenu(e.Source as Visual);
        _altMenuActivationGuard.NotifyPointerPressed(true, isMenuPress);

        // The clicked control takes focus while the press is being handled, so read the resulting focus
        // afterwards - that is where focus must return when the activation is undone.
        Dispatcher.UIThread.Post(() =>
            _altMenuActivationGuard.NotifyFocusAfterPointerPress(Window?.FocusManager?.GetFocusedElement() as Control));
    }

    private bool IsWithinMenu(Visual? visual)
    {
        if (Menu == null)
        {
            return false;
        }

        while (visual != null)
        {
            if (ReferenceEquals(visual, Menu))
            {
                return true;
            }

            visual = visual.GetVisualParent();
        }

        return false;
    }

    public void OnKeyUp(KeyEventArgs e)
    {
        // Undo the menu-bar activation Avalonia performs when Alt is released after an Alt+click/drag -
        // otherwise the IsMenuFocused() guard in OnKeyDown swallows every shortcut until the user clicks
        // something (discussion #11744).
        if (_altMenuActivationGuard.TryConsumeAltRelease(e.Key, out var focusToRestore) &&
            (Menu is { IsOpen: true } || IsMenuFocused()))
        {
            if (focusToRestore is { IsEffectivelyVisible: true })
            {
                _focusBeforeMenu = focusToRestore;
            }

            DeactivateMenu();
        }
        else if (e.Key is Key.LeftAlt or Key.RightAlt && Menu is { IsOpen: false, IsVisible: true } && IsMenuFocused())
        {
            // Alt on an open menu bar: Avalonia's AccessKeyHandler closes the bar on the Alt press,
            // but it only restores focus for bars it opened itself via bare Alt - after an F10
            // activation (Menu.Open) it has no saved focus element, so the close leaves keyboard
            // focus stranded on the menu item, where the bar keeps swallowing every key (#13111).
            // By the time the release arrives the press has settled, so "focused but not open" is
            // exactly that stranded state - deactivate fully, restoring the focus saved at
            // activation. (When Avalonia opens the bar on this very release, IsOpen is already
            // true here and this branch stays out of the way.)
            DeactivateMenu();
        }
        else if (e.Key is Key.LeftAlt or Key.RightAlt && _altClosesMenuOnKeyUp)
        {
            // Alt pressed while focus was inside an open drop-down (armed in OnKeyDown, where the
            // built-in AccessKeyHandler ignores popup-focused keys): close the whole menu now that
            // the built-in tunnel key-up handling has run out of ways to reopen it.
            _altClosesMenuOnKeyUp = false;
            if (Menu is { IsOpen: true } || IsMenuFocused())
            {
                DeactivateMenu();
            }
        }

        _shortcutManager.OnKeyReleased(this, e);
    }

    /// <summary>
    /// Activates the menu bar for keyboard navigation (Windows standard F10; bare Alt is handled by
    /// Avalonia's built-in AccessKeyHandler), remembering the control that had focus so it can be
    /// restored on deactivation. Returns false when the menu is hidden (macOS uses the native menu)
    /// (#11745).
    /// </summary>
    private bool ActivateMenu()
    {
        if (Menu == null || !Menu.IsVisible || Menu.Items.Count == 0)
        {
            return false;
        }

        _focusBeforeMenu = Window?.FocusManager?.GetFocusedElement() as Control;

        // Defer the activation: opening the menu from inside the key handler is racy, so let the
        // current event finish first. Menu.Open is the same call Avalonia's bare-Alt handling
        // makes: it selects and focuses the first top-level item, so the activation is visible
        // ("File" highlights). Merely focusing the item, as this did before, gave no visual
        // feedback at all - a top-level MenuItem has no keyboard-focus visual (#13111).
        Dispatcher.UIThread.Post(() =>
        {
            if (Menu is { IsOpen: false })
            {
                Menu.Open();

                // Alt activation also underlines the access keys (Avalonia's AccessKeyHandler sets
                // this inherited property on the window); Menu.Open alone does not, which made F10
                // open a menu whose access keys work but are invisible (#13111 beta-4 feedback).
                // The built-in handler clears the property again on every close path.
                Window?.SetValue(AccessText.ShowAccessKeyProperty, true);
            }
        });
        return true;
    }

    /// <summary>
    /// Closes any open drop-down and fully deactivates the menu bar, restoring keyboard focus to the
    /// control that was focused before activation (falling back to the subtitle grid). Mirrors the
    /// Windows behavior where Alt/F10/Escape leave the menu and return to editing (#11745).
    /// </summary>
    private void DeactivateMenu()
    {
        Menu?.Close();

        // Menu.Close() early-returns when the bar is already closed - but a top-level item can
        // still be selected in that state, and skipping the reset would leave its highlight
        // behind after deactivation (#13111 beta-4 feedback).
        if (Menu != null)
        {
            Menu.SelectedIndex = -1;
        }

        var restore = _focusBeforeMenu;
        _focusBeforeMenu = null;

        // Defer the focus change: closing the menu and moving focus from inside the key handler is
        // racy, so let the current event finish first.
        Dispatcher.UIThread.Post(() =>
        {
            if (restore is { IsEffectivelyVisible: true } && restore.Focus())
            {
                return;
            }

            // Only pull focus somewhere else when it is actually still stuck in the menu:
            // overlapping deactivations (e.g. a task switch plus the synthetic Alt release, both
            // running through here) would otherwise stomp the focus the first one just restored.
            // Deactivation must never leave focus inside the menu - the bar would stay armed and
            // every arrow key would keep navigating it even though it looks closed (#13111).
            if (IsMenuFocused() && SubtitleGrid != null)
            {
                TableViewExtras.FocusRow(SubtitleGrid);
            }
        });
    }

    /// <summary>
    /// Cleans up menu-bar state that a task switch (e.g. Alt+Tab) would otherwise leave behind (#11745).
    /// </summary>
    internal void OnWindowDeactivated(object? sender, EventArgs e)
    {
        // Complete Avalonia's bare-Alt cycle when a modal steals focus while Alt is held, so the
        // stranded AccessKeyHandler state cannot leave the next bare Alt press unable to open the
        // menu bar (#13083). If the synthetic release opens the menu, the cleanup below closes it.
        UiUtil.RaiseSyntheticAltKeyUp(Window);

        // A task switch (Alt+Tab) must drop any active menu-bar state, otherwise Avalonia leaves
        // the access-key underlines / selection armed and they reappear when the window is re-activated
        // (#11745 beta-2 feedback).
        _altMenuActivationGuard.Reset();
        _altClosesMenuOnKeyUp = false; // the matching Alt release will never arrive
        if (Menu is { IsOpen: true } || IsMenuFocused())
        {
            DeactivateMenu();
        }
    }

    /// <summary>
    /// True when keyboard focus is on the menu or one of its items (top-level or an open drop-down),
    /// so the menu can own arrow/Enter/Escape keys instead of the shortcut manager (#11745).
    /// </summary>
    private bool IsMenuFocused()
    {
        var focusedElement = Window?.FocusManager?.GetFocusedElement();
        return focusedElement is MenuItem || (Menu != null && ReferenceEquals(focusedElement, Menu));
    }

    internal async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_isDirty && Window != null)
        {
            e.Cancel = true;
            try
            {
                var result = await MessageBox.Show(
                    Window,
                    Se.Language.Tools.ImageBasedEdit.UnexportedChanges,
                    Se.Language.Tools.ImageBasedEdit.DiscardUnexportedChanges,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (result != MessageBoxResult.Yes)
                    return;

                Window.Closing -= OnClosing;
                PerformCleanup();
                Window.Close();
            }
            catch (Exception ex)
            {
                Se.LogError(ex, "BinaryEditViewModel.OnClosing");
                Window.Closing -= OnClosing;
                PerformCleanup();
                Window.Close();
            }
            return;
        }

        PerformCleanup();
    }

    private void PerformCleanup()
    {
        // Always save the window position - it used to sit behind the video checks below,
        // so closing without ever opening a video forgot the window placement.
        UiUtil.SaveWindowPosition(Window);

        // Dispose the player core even when no video was ever opened - MakeVideoPlayer already
        // created the mpv core and the position pump, and only CloseAndDisposePlayer frees them.
        VideoPlayerControl?.CloseAndDisposePlayer();
    }

    public void Loaded()
    {
        UiUtil.RestoreWindowPosition(Window);

        RegisterVideoShortcuts();

        if (string.IsNullOrEmpty(_loadFileName))
        {
            if (Subtitles.Count > 0)
            {
                SelectAndScrollToRow(0);
            }
            EnableDirtyTracking();
            return;
        }

        Dispatcher.UIThread.InvokeAsync(async () =>
        {
            await DoFileOpen(_loadFileName);
            EnableDirtyTracking();
            _isDirty = false;
        });
    }

    private void EnableDirtyTracking()
    {
        if (_dirtyTrackingActive) return;
        _dirtyTrackingActive = true;
        Subtitles.CollectionChanged += OnSubtitlesCollectionChanged;
        foreach (var item in Subtitles)
            item.PropertyChanged += OnSubtitleItemPropertyChanged;
    }

    private void OnSubtitlesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems != null)
            foreach (BinarySubtitleItem item in e.OldItems)
                item.PropertyChanged -= OnSubtitleItemPropertyChanged;
        if (e.NewItems != null)
            foreach (BinarySubtitleItem item in e.NewItems)
                item.PropertyChanged += OnSubtitleItemPropertyChanged;
        _isDirty = true;
        RefreshPositionMonitor();
    }

    private void OnSubtitleItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Display-only zone indicator - must not mark the subtitle as modified.
        if (e.PropertyName == nameof(BinarySubtitleItem.ZoneBrush))
        {
            return;
        }

        _isDirty = true;

        // Keep the position map in sync when a subtitle is moved or its image changes.
        if (e.PropertyName is nameof(BinarySubtitleItem.X) or nameof(BinarySubtitleItem.Y) or nameof(BinarySubtitleItem.Bitmap))
        {
            RefreshPositionMonitor();
        }
    }

    internal void OnVideoPositionChanged(double positionSeconds)
    {
        var subtitleIndex = FindActiveSubtitleIndex(Subtitles, TimeSpan.FromSeconds(positionSeconds));
        if (subtitleIndex < 0)
        {
            if (_lastPlaybackSubtitleIndex == -1 && DisplayedSubtitle == null)
            {
                return;
            }

            _lastPlaybackSubtitleIndex = -1;
            DisplayedSubtitle = null;
            return;
        }

        var subtitle = Subtitles[subtitleIndex];
        if (_lastPlaybackSubtitleIndex != subtitleIndex || !ReferenceEquals(DisplayedSubtitle, subtitle))
        {
            _lastPlaybackSubtitleIndex = subtitleIndex;
            DisplayedSubtitle = subtitle;
        }

        if (SelectCurrentSubtitleWhilePlaying &&
            VideoPlayerControl?.IsPlaying == true &&
            SubtitleGrid?.SelectedIndex != subtitleIndex)
        {
            SelectAndScrollToRow(subtitleIndex);
        }
    }

    internal static int FindActiveSubtitleIndex(IReadOnlyList<BinarySubtitleItem> subtitles, TimeSpan position)
    {
        for (var i = 0; i < subtitles.Count; i++)
        {
            var subtitle = subtitles[i];
            if (subtitle.StartTime <= position && position < subtitle.EndTime)
            {
                return i;
            }
        }

        return -1;
    }

    internal static bool ShouldAutoOpenMatchingVideo(bool autoOpenVideo, string? videoFileName)
    {
        return autoOpenVideo && !string.IsNullOrEmpty(videoFileName);
    }

    internal static bool ShouldOpenVideoPickerOnSurfaceClick(string? videoFileName)
    {
        return string.IsNullOrEmpty(videoFileName);
    }

    internal static void ScaleBinarySubtitleTimes(IEnumerable<BinarySubtitleItem> subtitles, double factor)
    {
        foreach (var s in subtitles)
        {
            var newStart = TimeSpanExtensions.FromMillisecondsWholeMilliseconds(s.StartTime.TotalMilliseconds * factor);
            var newEnd = TimeSpanExtensions.FromMillisecondsWholeMilliseconds(s.EndTime.TotalMilliseconds * factor);
            s.StartTime = newStart;
            s.EndTime = newEnd;
        }
    }

    private void SelectAndScrollToRow(int index)
    {
        if (index < 0 || SubtitleGrid == null)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (SubtitleGrid.SelectedIndex != index)
            {
                SubtitleGrid.SelectedIndex = index;
            }

            if (SubtitleGrid.SelectedItem is { } selectedItem)
            {
                SubtitleGrid.ScrollIntoView(selectedItem);
            }
        });
    }

    internal void OnSubtitleGridKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Delete)
        {
            e.Handled = true;
            DeleteSectedLines();
        }
    }

    [RelayCommand]
    private void DeleteSectedLines()
    {
        Dispatcher.UIThread.Post(async void () =>
        {
            var selectedItems = SubtitleGrid?.SelectedItems?.Cast<BinarySubtitleItem>().ToList();
            if (selectedItems == null || selectedItems.Count == 0)
            {
                return;
            }

            var answer = MessageBoxResult.Yes;

            if (Se.Settings.General.PromptBeforeDelete)
            {
                if (selectedItems.Count == 1)
                {
                    answer = await MessageBox.Show(
                        Window!,
                        Se.Language.General.DeleteLines,
                        Se.Language.General.DeleteOneLineQuestion,
                        MessageBoxButtons.YesNoCancel,
                        MessageBoxIcon.Question);
                }
                else
                {
                    answer = await MessageBox.Show(
                        Window!,
                        Se.Language.General.DeleteLines,
                        string.Format(Se.Language.General.DeleteXLinesQuestion, selectedItems.Count),
                        MessageBoxButtons.YesNoCancel,
                        MessageBoxIcon.Question);
                }
            }

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            var itemsToRemove = new List<BinarySubtitleItem>();
            foreach (var item in selectedItems)
            {
                if (item is BinarySubtitleItem binaryItem)
                {
                    itemsToRemove.Add(binaryItem);
                }
            }

            // One pass, bottom up: IndexOf + Remove per selected row is a scan of the collection
            // each, which made select all + delete O(rows * rows) on a full Blu-ray sup.
            var firstRemovedIndex = -1;
            var removeSet = new HashSet<BinarySubtitleItem>(itemsToRemove);
            for (var i = Subtitles.Count - 1; i >= 0 && removeSet.Count > 0; i--)
            {
                if (removeSet.Remove(Subtitles[i]))
                {
                    Subtitles.RemoveAt(i);
                    firstRemovedIndex = i;
                }
            }

            if (removeSet.Count > 0)
            {
                firstRemovedIndex = -1; // a row that was not in the list: IndexOf gave -1, and Min picked it
            }

            foreach (var item in itemsToRemove)
            {
                item.Bitmap?.Dispose();
            }

            Renumber();

            // Keep a row selected after the delete (grid-removal invariant): the line that
            // moved up into the gap, or the new last line when the tail was deleted.
            if (Subtitles.Count > 0 && firstRemovedIndex >= 0)
            {
                SelectAndScrollToRow(Math.Min(firstRemovedIndex, Subtitles.Count - 1));
            }

            RefreshStatusText();

            return;
        });
    }

    internal void OnContextMenuOpening()
    {
        var selectedCount = SubtitleGrid?.SelectedItems?.Count ?? 0;
        HasSelection = selectedCount > 0;
        IsToggleForcedVisible = selectedCount > 0;
        IsInsertAfterVisible = selectedCount == 1;
        IsInsertBeforeVisible = selectedCount == 1;
    }

    internal void OnSubtitleGridDoubleTapped()
    {
        var vp = VideoPlayerControl;
        var item = SubtitleGrid?.SelectedItem as BinarySubtitleItem;
        if (vp == null || item == null)
        {
            return;
        }

        vp.Position = item.StartTime.TotalSeconds;
    }
}
