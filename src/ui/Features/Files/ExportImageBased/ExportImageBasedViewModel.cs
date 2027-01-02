using Nikse.SubtitleEdit.UiLogic.Export;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Skia;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Files.FormatProperties.DCinemaSmpteProperties;
using Nikse.SubtitleEdit.Core.ContainerFormats.MaterialExchangeFormat;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Features.Shared.PromptFileSaved;
using Nikse.SubtitleEdit.Features.Video.BurnIn;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Timers;

namespace Nikse.SubtitleEdit.Features.Files.ExportImageBased;

public partial class ExportImageBasedViewModel : ObservableObject, IClosingCleanup
{
    [ObservableProperty] private string _title;
    [ObservableProperty] private ObservableCollection<SubtitleLineViewModel> _subtitles;
    [ObservableProperty] SubtitleLineViewModel? _selectedSubtitle;
    [ObservableProperty] private ObservableCollection<string> _fontFamilies;
    [ObservableProperty] string? _selectedFontFamily;
    [ObservableProperty] private ObservableCollection<int> _fontSizes;
    [ObservableProperty] int _selectedFontSize;
    [ObservableProperty] private ObservableCollection<ResolutionItem> _resolutions;
    [ObservableProperty] ResolutionItem? _selectedResolution;
    [ObservableProperty] private ObservableCollection<int> _topBottomMargins;
    [ObservableProperty] int _selectedTopBottomMargin;
    [ObservableProperty] private ObservableCollection<int> _leftRightMargins;
    [ObservableProperty] int _selectedLeftRightMargin;
    [ObservableProperty] private ObservableCollection<double> _outlineWidths;
    [ObservableProperty] double _selectedOutlineWidth;
    [ObservableProperty] private ObservableCollection<double> _shadowWidths;
    [ObservableProperty] double _selectedShadowWidth;
    [ObservableProperty] private bool _isBold;
    [ObservableProperty] private bool _isRightToLeft;
    [ObservableProperty] private bool _useAssaStyles;
    [ObservableProperty] private bool _isUseAssaStylesVisible;
    [ObservableProperty] private Color _fontColor;
    [ObservableProperty] private Color _shadowColor;
    [ObservableProperty] private Bitmap _bitmapPreview;
    [ObservableProperty] private Color _outlineColor;
    [ObservableProperty] private double _lineGapPercentage;
    [ObservableProperty] private Color _boxColor;
    [ObservableProperty] private ObservableCollection<double> _boxCornerRadiusList;
    [ObservableProperty] private double _selectedBoxCornerRadius;
    [ObservableProperty] private string _progressText;
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private bool _isGenerating;
    [ObservableProperty] private bool _showSmpteProperties;
    [ObservableProperty] private bool _isExportButtonVisible;
    [ObservableProperty] private ObservableCollection<ExportAlignmentDisplay> _alignments;
    [ObservableProperty] ExportAlignmentDisplay _selectedAlignment;
    [ObservableProperty] private ObservableCollection<ExportContentAlignmentDisplay> _contentAlignments;
    [ObservableProperty] ExportContentAlignmentDisplay _selectedContentAlignment;
    [ObservableProperty] private ObservableCollection<int> _lineSpacings;
    [ObservableProperty] int _selectedLineSpacing;
    [ObservableProperty] private ObservableCollection<double> _frameRates;
    [ObservableProperty] private double _selectedFrameRate;
    [ObservableProperty] private ObservableCollection<SeExportImagesProfile> _profiles;
    [ObservableProperty] private SeExportImagesProfile? _selectedProfile;
    [ObservableProperty] private string _imageInfo;
    [ObservableProperty] private ObservableCollection<int> _paddingsLeftRight;
    [ObservableProperty] private int _selectedPaddingLeftRight;
    [ObservableProperty] private ObservableCollection<int> _paddingsTopBottom;
    [ObservableProperty] private int _selectedPaddingTopBottom;
    [ObservableProperty] private ObservableCollection<FontBoxItem> _boxTypes = null!;
    [ObservableProperty] private FontBoxItem _selectedBoxType = null!;
    [ObservableProperty] private int _boxPaddingLeft;
    [ObservableProperty] private int _boxPaddingRight;
    [ObservableProperty] private int _boxPaddingTop;
    [ObservableProperty] private int _boxPaddingBottom;
    [ObservableProperty] private bool _isFullFrame;
    [ObservableProperty] private Color _fullFrameBackgroundColor;
    [ObservableProperty] private bool _isFullFrameVisible;
    [ObservableProperty] private bool _isHdrPalette;
    [ObservableProperty] private bool _isHdrPaletteVisible;
    [ObservableProperty] private ObservableCollection<int> _hdrWhiteNits = [100, 150, 203, 250, 300, 400, 500];
    [ObservableProperty] private int _selectedHdrWhiteNits = 203;
    [ObservableProperty] private ObservableCollection<Export3DModeDisplay> _modes3D = null!;
    [ObservableProperty] private Export3DModeDisplay _selectedMode3D = null!;
    [ObservableProperty] private ObservableCollection<int> _depths3D = null!;
    [ObservableProperty] private int _selectedDepth3D;
    [ObservableProperty] private bool _isMode3DVisible = true;
    [ObservableProperty] private bool _isDepth3DEnabled;
    [ObservableProperty] private string _depth3DText = string.Empty;
    [ObservableProperty] private string _plane3DText = string.Empty;
    [ObservableProperty] private bool _isPlane3DLoaded;
    [ObservableProperty] private ObservableCollection<TextEffectDisplayItem> _textEffectItems = null!;
    [ObservableProperty] private TextEffectDisplayItem? _selectedTextEffect;
    [ObservableProperty] private bool _isTextEffectEnabled;
    [ObservableProperty] private int _textEffectStrength = 100;
    [ObservableProperty] private int _textEffectLetterSpacing;
    [ObservableProperty] private int _textEffectArcBend;
    [ObservableProperty] private int _textEffectWave;
    public ObservableCollection<int> BoxPaddingValues { get; } = new ObservableCollection<int>(Enumerable.Range(0, 100));

    private string _outlineColorText = string.Empty;
    public string OutlineColorText
    {
        get => _outlineColorText;
        set => SetProperty(ref _outlineColorText, value);
    }

    private string _shadowColorText = string.Empty;
    public string ShadowColorText
    {
        get => _shadowColorText;
        set => SetProperty(ref _shadowColorText, value);
    }

    private string _boxColorText = string.Empty;
    public string BoxColorText
    {
        get => _boxColorText;
        set => SetProperty(ref _boxColorText, value);
    }

    public Window? Window { get; set; }
    public bool OkPressed { get; private set; }
    public TableView SubtitleGrid { get; set; }

    private List<SubtitleLineViewModel>? _selectedSubtitles;

    // The profile whose frame rate UseVideoFrameRate replaced for this export, its own frame
    // rate, and the video's - so closing the dialog doesn't write the video's rate into it.
    private SeExportImagesProfile? _videoFrameRateProfile;
    private double _videoFrameRateProfileValue;
    private double _videoFrameRate;
    // PlayResX/PlayResY from the subtitle's own header - "\pos" coordinates and
    // "\bord"/"\shad" widths are relative to those, not to the export canvas. (0,0) when
    // there is no header, which keeps everything at scale 1.0.
    private int _scriptWidth;
    private int _scriptHeight;
    private bool _dirty;
    private bool _removeAssaCommentBlocks;
    private ExportAssaStyles? _assaStyles;
    private Stereo3DPlane? _plane3D;
    private readonly Lock _generateLock;
    private bool _isCtrlDown;
    private IExportHandler? _exportImageHandler;
    private bool _useMediaTime;
    private string? _dialogLanguage;
    private string? _subtitleFileName;
    private CancellationTokenSource _cancellationTokenSource;
    private readonly System.Timers.Timer _timerUpdatePreview;
    private readonly IFileHelper _fileHelper;
    private readonly IFolderHelper _folderHelper;
    private readonly IWindowService _windowService;

    /// <summary>For the preview's "Image background color..." menu entry.</summary>
    internal IWindowService WindowService => _windowService;

    public ExportImageBasedViewModel(IFileHelper fileHelper, IFolderHelper folderHelper, IWindowService windowService)
    {
        _fileHelper = fileHelper;
        _folderHelper = folderHelper;
        _windowService = windowService;

        Subtitles = new ObservableCollection<SubtitleLineViewModel>();
        // Individual face names ("Segoe UI Semibold", "Arial Black", ...) like the ASSA style
        // editor and SE4's GDI list - Avalonia's font list only has typographic family names,
        // which hid every named face from this dialog (issue #12537). ImageRenderer resolves
        // these via FontFaces, so a face renders with its own weight.
        FontFamilies = new ObservableCollection<string>(FontHelper.GetLibAssaFonts());
        SelectedFontFamily = FontFamilies.FirstOrDefault();
        FontSizes = new ObservableCollection<int>(Enumerable.Range(15, 486));
        SelectedFontSize = 26;
        Resolutions = new ObservableCollection<ResolutionItem>(ResolutionItem.GetResolutions());
        SelectedResolution = Resolutions.FirstOrDefault(r => r.Width == 1920);
        TopBottomMargins = new ObservableCollection<int>(Enumerable.Range(0, 501));
        SelectedTopBottomMargin = 10;
        LeftRightMargins = new ObservableCollection<int>(Enumerable.Range(0, 501));
        SelectedLeftRightMargin = 10;
        OutlineWidths = new ObservableCollection<double>(Enumerable.Range(0, 16).Select(i => (double)i));
        SelectedOutlineWidth = OutlineWidths.First();
        ShadowWidths = new ObservableCollection<double>(Enumerable.Range(0, 16).Select(i => (double)i));
        BoxCornerRadiusList = new ObservableCollection<double>(Enumerable.Range(0, 101).Select(i => (double)i));
        SelectedBoxCornerRadius = 0;
        BoxPaddingLeft = 5;
        BoxPaddingRight = 5;
        BoxPaddingTop = 3;
        BoxPaddingBottom = 3;
        SelectedShadowWidth = 3;
        FontColor = Colors.White;
        ShadowColor = Colors.Black;
        BoxColor = Color.FromArgb(180, 0, 0, 0);
        FullFrameBackgroundColor = Colors.Transparent;
        Alignments = new ObservableCollection<ExportAlignmentDisplay>(ExportAlignmentDisplay.GetAlignments());
        SelectedAlignment = Alignments[0];
        ContentAlignments =
            new ObservableCollection<ExportContentAlignmentDisplay>(ExportContentAlignmentDisplay.GetAlignments());
        SelectedContentAlignment = ContentAlignments[0];
        LineSpacings = new ObservableCollection<int>(Enumerable.Range(-50, 501));
        SelectedLineSpacing = 0;
        FrameRates = new ObservableCollection<double> { 23.976, 24, 25, 29.97, 30, 50, 59.94, 60 };
        SelectedFrameRate = 25;
        SubtitleGrid = new TableView();
        Title = string.Empty;
        BitmapPreview = new SKBitmap(1, 1, false).ToAvaloniaBitmap();
        OutlineColor = Colors.Black;
        ProgressText = string.Empty;
        ProgressValue = 0;
        Profiles = new ObservableCollection<SeExportImagesProfile>();
        ImageInfo = string.Empty;
        PaddingsLeftRight = new ObservableCollection<int>(Enumerable.Range(0, 501));
        SelectedPaddingLeftRight = 10;
        PaddingsTopBottom = new ObservableCollection<int>(Enumerable.Range(0, 501));
        SelectedPaddingTopBottom = 10;
        BoxTypes = new ObservableCollection<FontBoxItem>
        {
            new FontBoxItem(FontBoxType.None, Se.Language.General.None),
            new FontBoxItem(FontBoxType.OneBox, Se.Language.Video.BurnIn.OneBox),
            new FontBoxItem(FontBoxType.BoxPerLine, Se.Language.General.BoxPerLine),
        };
        SelectedBoxType = BoxTypes[0];
        UpdateBoxTypeLabels();
        TextEffectItems = new ObservableCollection<TextEffectDisplayItem>(TextEffectDisplayItem.GetItems());
        SelectedTextEffect = TextEffectItems[0];
        Modes3D = new ObservableCollection<Export3DModeDisplay>(Export3DModeDisplay.GetItems());
        SelectedMode3D = Modes3D[0];
        Depths3D = new ObservableCollection<int>(Enumerable.Range(Stereo3DImage.MinDepth, Stereo3DImage.MaxDepth - Stereo3DImage.MinDepth + 1));
        SelectedDepth3D = 0;
        Depth3DText = Se.Language.File.Export.Depth3D;

        _generateLock = new Lock();
        _cancellationTokenSource = new CancellationTokenSource();

        _timerUpdatePreview = new System.Timers.Timer();
        _timerUpdatePreview.Interval = 250;
        _timerUpdatePreview.Elapsed += TimerUpdatePreviewElapsed;
        LoadSettings();
    }

    private void LoadSettings()
    {
        var settings = Se.Settings.File.ExportImages;
        if (settings.Profiles.Count == 0)
        {
            settings.Profiles.Add(new SeExportImagesProfile());
        }

        var profile = settings.Profiles.FirstOrDefault() ?? new SeExportImagesProfile();
        if (!string.IsNullOrEmpty(Se.Settings.File.ExportImages.LastProfileName))
        {
            var lastProfile = settings.Profiles.FirstOrDefault(p => p.ProfileName == settings.LastProfileName);
            if (lastProfile != null)
            {
                profile = lastProfile;
            }
        }

        SelectedProfile = profile;
        UseAssaStyles = settings.UseAssaStyles;

        Profiles.Clear();
        Profiles.AddRange(settings.Profiles);

        LoadProfile(profile);
    }

    private void SaveSettings()
    {
        SaveProfile(SelectedProfile);
        Se.Settings.File.ExportImages.UseAssaStyles = UseAssaStyles;
        Se.SaveSettings();
    }

    private void TimerUpdatePreviewElapsed(object? sender, ElapsedEventArgs e)
    {
        if (_dirty)
        {
            _dirty = false;
            Dispatcher.UIThread.Post(SubtitleLineChanged);
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        if (IsGenerating)
        {
            _cancellationTokenSource.Cancel();
            IsGenerating = false;
            return;
        }

        Close();
    }

    private void SaveProfiles()
    {
        Se.Settings.File.ExportImages.Profiles.Clear();
        foreach (var profile in Profiles)
        {
            Se.Settings.File.ExportImages.Profiles.Add(profile);
        }

        Se.Settings.File.ExportImages.LastProfileName = SelectedProfile?.ProfileName ?? "Default";
    }

    private void LoadProfiles()
    {
        Profiles.Clear();
        var profiles = Se.Settings.File.ExportImages.Profiles;
        if (profiles.Count == 0)
        {
            profiles.Add(new SeExportImagesProfile());
        }

        foreach (var profile in profiles)
        {
            Profiles.Add(profile);
        }
    }

    [RelayCommand]
    private async Task ShowProfile()
    {
        SaveProfiles();

        var result =
            await _windowService.ShowDialogAsync<ImageBasedProfileWindow, ImageBasedProfileViewModel>(Window!,
                vm => { vm.Initialize(Profiles, SelectedProfile); });

        if (result.OkPressed)
        {
            LoadProfiles();
            var profile = Profiles.FirstOrDefault(p => p.ProfileName == result.SelectedProfile?.Name);
            SelectedProfile = profile ?? Profiles.FirstOrDefault();
        }
    }

    [RelayCommand]
    private void ToggleLinesItalic()
    {
        var selectedItems = _selectedSubtitles?.ToList() ?? new List<SubtitleLineViewModel>();
        if (selectedItems.Any())
        {
            foreach (var item in selectedItems)
            {
                item.Text = item.Text.Contains("<i>")
                    ? item.Text.Replace("<i>", "").Replace("</i>", "")
                    : $"<i>{item.Text}</i>";
            }
        }

        _dirty = true;
    }

    [RelayCommand]
    private void ToggleLinesBold()
    {
        var selectedItems = _selectedSubtitles?.ToList() ?? new List<SubtitleLineViewModel>();
        if (selectedItems.Any())
        {
            foreach (var item in selectedItems)
            {
                item.Text = item.Text.Contains("<b>")
                    ? item.Text.Replace("<b>", "").Replace("</b>", "")
                    : $"<b>{item.Text}</b>";
            }
        }

        _dirty = true;
    }

    [RelayCommand]
    private async Task DeleteSelectedLines()
    {
        var selectedItems = _selectedSubtitles?.ToList() ?? new List<SubtitleLineViewModel>();
        if (Window == null || selectedItems.Count == 0)
        {
            return;
        }

        if (Se.Settings.General.PromptBeforeDelete)
        {
            var answer = await MessageBox.Show(
                Window,
                Se.Language.General.DeleteLines,
                string.Format(Se.Language.General.DeleteXLinesQuestion, selectedItems.Count),
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }
        }

        foreach (var item in selectedItems)
        {
            Subtitles.Remove(item);
        }

        Renumber();

        _dirty = true;
    }

    private void Renumber()
    {
        for (var index = 0; index < Subtitles.Count; index++)
        {
            Subtitles[index].Number = index + 1;
        }
    }

    [RelayCommand]
    private async Task EditSmpteProperties()
    {
        if (_exportImageHandler is ExportHandlerDCinemaSmpte2014Png png)
        {
            var result = await _windowService.ShowDialogAsync<DCinemaSmptePropertiesWindow, DCinemaSmptePropertiesViewModel>(
                Window!, vm => vm.InitializePngExport(png.Properties, png is ExportHandlerDCinemaSmpte2014Mxf, SelectedFrameRate));
            if (result.OkPressed && result.PngProperties != null)
            {
                png.Properties = result.PngProperties;
            }
        }
    }

    [RelayCommand]
    private async Task Export()
    {
        if (_exportImageHandler == null)
        {
            return;
        }

        if (_exportImageHandler is ExportHandlerDCinemaSmpte2014Png png &&
            !TimedTextMxfWriter.TryParseTimeCode(png.Properties.StartTime, (int)Math.Round(SelectedFrameRate, MidpointRounding.AwayFromZero), out _))
        {
            await MessageBox.Show(Window!, Se.Language.General.Error, Se.Language.File.PropertiesDCinema.InvalidStartTime, MessageBoxButtons.OK, MessageBoxIcon.Error);
            await EditSmpteProperties();
            return;
        }

        string fileOrFolderName;
        if (_exportImageHandler.UseFileName)
        {
            var suggestedFileName = string.Empty;
            if (!string.IsNullOrWhiteSpace(_subtitleFileName))
            {
                // Keep the folder: the picker uses it as the start location and shows only the
                // file name, so the export defaults next to the subtitle being exported.
                suggestedFileName = Utilities.GetPathAndFileNameWithoutExtension(_subtitleFileName);
            }
                
            fileOrFolderName = await _fileHelper.PickSaveSubtitleFile(Window!, _exportImageHandler.Extension,
                suggestedFileName, _exportImageHandler.Title);
        }
        else
        {
            fileOrFolderName = await _folderHelper.PickFolderAsync(Window!, _exportImageHandler.Title);
        }

        if (string.IsNullOrEmpty(fileOrFolderName))
        {
            return;
        }

        // A fresh token per run: Cancel() trips the previous one for good, so reusing it
        // would make every later export return at once with the window stuck "generating".
        var oldCancellationTokenSource = _cancellationTokenSource;
        oldCancellationTokenSource.Cancel();
        var cancellationTokenSource = new CancellationTokenSource();
        _cancellationTokenSource = cancellationTokenSource;
        oldCancellationTokenSource.Dispose();
        var cancellationToken = cancellationTokenSource.Token;

        IsGenerating = true;
        try
        {
            await ExportRun(fileOrFolderName, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // cancelled by the user or a new run
        }
        catch (Exception exception)
        {
            Se.LogError(exception);
            if (Window != null)
            {
                // e.g. a D-Cinema MXF with more images than one track file can hold
                await MessageBox.Show(Window, Se.Language.General.Error,
                    string.Format(Se.Language.General.CouldNotSaveFileXErrorY, fileOrFolderName, exception.Message),
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            // A cancelled run that finishes after a new export started must not clear the new run's state.
            if (ReferenceEquals(_cancellationTokenSource, cancellationTokenSource))
            {
                IsGenerating = false;
            }
        }
    }

    internal async Task ExportRun(string fileOrFolderName, CancellationToken cancellationToken)
    {
        var exportImageHandler = _exportImageHandler!;

        // Written in time order, not in the order of the lines: an ASSA script is often grouped
        // by what the author worked on, and a Blu-ray sup written in that order jumps back in
        // time - a decoder drops what comes after the timeline has passed it (issue #16714).
        // OrderBy is stable, so lines starting together keep their order. Only the export is
        // sorted; the lines themselves stay as they are.
        var order = Enumerable.Range(0, Subtitles.Count)
            .OrderBy(i => Subtitles[i].StartTime)
            .ToList();
        var imageParameters = new List<ImageParameter>(order.Count);
        for (var k = 0; k < order.Count; k++)
        {
            var imageParameter = GetImageParameter(order[k]);

            // The position in the file: the Blu-ray composition numbers count up with it.
            imageParameter.Index = k;
            imageParameters.Add(imageParameter);
        }

        var total = Subtitles.Count;
        var completed = 0;
        await Task.Run(() =>
        {
            Parallel.For(0, total, i =>
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                var ip = imageParameters[i];
                ip.Bitmap = GenerateBitmap(ip);
                // "{\pos(x,y)}" anchors the rendered text, so it needs the bitmap size - and
                // the coordinates are in the script's own resolution, not the export canvas.
                ExportTextTags.ApplyPositionTag(ip, Subtitles[order[i]].Text, _scriptWidth, _scriptHeight);
                // 3D goes last: each eye's copy is placed where the flat subtitle ended up.
                Stereo3DImage.Apply(ip);
                exportImageHandler.CreateParagraph(ip);

                lock (_generateLock)
                {
                    completed++;
                    var percent = completed * 100.0 / total;

                    Dispatcher.UIThread.Post(() =>
                    {
                        ProgressValue = percent;
                        ProgressText = string.Format(Se.Language.General.GeneratingImageXofY, completed, total);
                    });
                }
            });

            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            Dispatcher.UIThread.Post(() =>
            {
                ProgressValue = 100;
                ProgressText = Se.Language.General.SavingDotDotDot;
            });

            exportImageHandler.WriteHeader(fileOrFolderName, GetImageParameter(0));
            for (var i = 0; i < imageParameters.Count; i++)
            {
                var ip = imageParameters[i];
                exportImageHandler.WriteParagraph(ip);
            }

            exportImageHandler.WriteFooter();

            if (!cancellationToken.IsCancellationRequested && Window != null)
            {
                Dispatcher.UIThread.Post(async void () =>
                {
                    try
                    {
                        _ = await _windowService.ShowDialogAsync<PromptFileSavedWindow, PromptFileSavedViewModel>(Window,
                            vm =>
                            {
                                vm.Initialize(Se.Language.File.Export.ImageBasedSubtitleSaved,
                                    string.Format(Se.Language.General.SubtitleFileSavedToX, fileOrFolderName), fileOrFolderName, true,
                                    exportImageHandler.UseFileName);
                            });
                    }
                    catch (Exception e)
                    {
                        Se.LogError(e);
                    }
                });
            }
        });
    }

    public void SubtitleGrid_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        SubtitleGridSelectionChanged();
        SubtitleLineChanged();
    }

    private void SubtitleGridSelectionChanged()
    {
        var selectedItems = SubtitleGrid.SelectedItems;

        if (selectedItems == null)
        {
            SelectedSubtitle = null;
            _selectedSubtitles = null;
            return;
        }

        _selectedSubtitles = selectedItems.Cast<SubtitleLineViewModel>().ToList();
        if (selectedItems.Count > 1)
        {
            return;
        }

        var item = _selectedSubtitles.FirstOrDefault();
        if (item == null)
        {
            SelectedSubtitle = null;
            return;
        }

        SelectedSubtitle = item;
    }

    internal ImageParameter GetImageParameter(int i)
    {
        var subtitle = Subtitles[i];
        TimeSpan OutputTime(TimeSpan time) => _useMediaTime
            ? TimeSpan.FromMilliseconds(SmpteTiming.ToMediaMilliseconds(time.TotalMilliseconds))
            : time;

        var imageParameter = new ImageParameter
        {
            Alignment = ExportTextTags.GetAlignment(subtitle.Text, SelectedAlignment.Alignment),
            ContentAlignment = SelectedContentAlignment.ContentAlignment,
            TwoLetterLanguageCode = SelectedContentAlignment.ContentAlignment == ExportContentAlignment.LeftDialogOnly
                ? (_dialogLanguage ??= Subtitles.AutoDetectGoogleLanguageOrNull() ?? string.Empty)
                : string.Empty,
            PaddingLeftRight = SelectedPaddingLeftRight,
            PaddingTopBottom = SelectedPaddingTopBottom,
            Index = i,
            // ASSA renderers never draw a {comment} block, so neither does the image (#15584).
            // With the styles, "{\rSign}" switches to the Sign style's font and colours.
            Text = ExportTextTags.ToRenderableText(_removeAssaCommentBlocks
                ? AdvancedSubStationAlpha.RemoveCommentBlocks(subtitle.Text)
                : subtitle.Text, UseAssaStyles ? _assaStyles : null, subtitle.Style),
            StartTime = OutputTime(subtitle.StartTime),
            EndTime = OutputTime(subtitle.EndTime),
            // Carry the forced flag through: BDN XML writes it as Forced="..." and the
            // Blu-ray sup writer puts it in the display set, so dropping it here silently
            // un-forces every cue of a forced-caption track on export.
            IsForced = subtitle.Forced,
            FontColor = FontColor.ToSKColor(),
            FontName = SelectedFontFamily ?? FontFamilies.First(),
            FontSize = SelectedFontSize,
            IsBold = IsBold,
            LineSpacingPercent = SelectedLineSpacing,
            OutlineColor = OutlineColor.ToSKColor(),
            OutlineWidth = SelectedOutlineWidth,
            ShadowColor = ShadowColor.ToSKColor(),
            ShadowWidth = SelectedShadowWidth,
            BackgroundColor = BoxColor.ToSKColor(),
            BackgroundCornerRadius = SelectedBoxCornerRadius,
            BoxType = SelectedBoxType.BoxType switch
            {
                FontBoxType.OneBox => ExportBoxType.OneBox,
                FontBoxType.BoxPerLine => ExportBoxType.BoxPerLine,
                _ => ExportBoxType.None,
            },
            BoxPaddingLeft = BoxPaddingLeft,
            BoxPaddingRight = BoxPaddingRight,
            BoxPaddingTop = BoxPaddingTop,
            BoxPaddingBottom = BoxPaddingBottom,
            ScreenWidth = SelectedResolution?.Width ?? 1920,
            ScreenHeight = SelectedResolution?.Height ?? 1080,
            PixelAspectRatio = SelectedResolution?.PixelAspectRatio ?? 1,
            BottomTopMargin = SelectedTopBottomMargin,
            LeftRightMargin = SelectedLeftRightMargin,
            IsRightToLeft = IsRightToLeft,
            FramesPerSecond = SelectedFrameRate,
            IsFullFrame = IsFullFrameVisible && IsFullFrame,
            FullFrameBackgroundColor = FullFrameBackgroundColor.ToSKColor(),
            HdrWhiteNits = IsHdrPaletteVisible && IsHdrPalette ? SelectedHdrWhiteNits : 0,
            // D-Cinema has no 3D mode (see IsMode3DVisible), only the depth - its Z-position.
            Mode3D = IsMode3DVisible ? SelectedMode3D?.Mode ?? Export3DMode.None : Export3DMode.None,
            Depth3D = IsDepth3DEnabled ? SelectedDepth3D : 0,
            Plane3D = IsMode3DVisible ? _plane3D : null,
            TextEffects = TextEffectPresetFactory.Create(
                IsTextEffectEnabled,
                SelectedTextEffect?.Preset ?? TextEffectPreset.SoftShadow,
                SelectedFontSize,
                FontColor.ToSKColor(),
                OutlineColor.ToSKColor(),
                ShadowColor.ToSKColor(),
                TextEffectStrength,
                TextEffectLetterSpacing,
                TextEffectArcBend,
                TextEffectWave),
        };

        // The line's own ASSA style replaces the window's font, colours, outline, box, alignment
        // and margins; the override tags below still win over it.
        if (UseAssaStyles && _assaStyles != null)
        {
            _assaStyles.Apply(imageParameter, subtitle.Style, subtitle.Text, subtitle.MarginL, subtitle.MarginR, subtitle.MarginV);
        }

        // "{\3c..}"/"{\4c..}"/"{\bord..}"/"{\shad..}", "{\fad(..)}" and "{\alpha&H..&}"
        // change what is drawn, so unlike the position tag they have to be read before the
        // bitmap is rendered - overrides first, the transparencies fade whatever colours are
        // on the parameter. The widths are in the script's own resolution, like "\pos".
        ExportTextTags.ApplyStyleOverrideTags(imageParameter, subtitle.Text, _scriptHeight);
        ExportTextTags.ApplyTransparencyTags(imageParameter, subtitle.Text);

        return imageParameter;
    }

    [RelayCommand]
    private async Task SavePreview()
    {
        if (SelectedSubtitle == null || Window == null)
        {
            return;
        }

        var imageIndex = Subtitles.IndexOf(SelectedSubtitle!);
        var fileName =
            await _fileHelper.PickSaveSubtitleFile(Window!, ".png", $"image{imageIndex}",
                Se.Language.General.SaveImageAs);
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        BitmapPreview.Save(fileName, PngBitmapEncoderOptions.Default);

        Dispatcher.UIThread.Post(async void () =>
        {
            try
            {
                _ = await _windowService.ShowDialogAsync<PromptFileSavedWindow, PromptFileSavedViewModel>(Window,
                    vm =>
                    {
                        vm.Initialize(Se.Language.General.ImageSaved,
                            string.Format(Se.Language.General.FileSavedToX, fileName), fileName, true, true);
                    });
            }
            catch (Exception e)
            {
                Se.LogError(e);
            }
        });

    }

    [RelayCommand]
    private async Task ShowPreview()
    {
        if (SelectedSubtitle == null)
        {
            return;
        }

        var result = await _windowService.ShowDialogAsync<ImageBasedPreviewWindow, ImageBasedPreviewViewModel>(Window!,
            vm =>
            {
                var ip = GetImageParameter(Subtitles.IndexOf(SelectedSubtitle));
                ip.Bitmap = GenerateBitmap(ip);
                ExportTextTags.ApplyPositionTag(ip, SelectedSubtitle.Text, _scriptWidth, _scriptHeight);
                Stereo3DImage.Apply(ip);
                var position = CalculatePosition(ip, ip.Bitmap.Width, ip.Bitmap.Height);
                vm.Initialize(ip.Bitmap, ip.ScreenWidth, ip.ScreenHeight, position.X, position.Y);
            });
    }

    private void Close()
    {
        Dispatcher.UIThread.Post(() => { Window?.Close(); });
    }

    public void OnClosingCleanup()
    {
        // Closing the window mid-export stops the run instead of letting it write in the background.
        _cancellationTokenSource.Cancel();
        _timerUpdatePreview.StopAndDispose(TimerUpdatePreviewElapsed);
    }

    public void Initialize(
        IExportHandler exportHandler,
        ObservableCollection<SubtitleLineViewModel> subtitles,
        string? subtitleFileName,
        string? videoFileName,
        string? subtitleHeader = null,
        bool hideExportButton = false,
        bool removeAssaCommentBlocks = false)
    {
        Subtitles.Clear();
        // A comment-only ASSA line ("{TL note}") renders as nothing - no empty image for it.
        Subtitles.AddRange(removeAssaCommentBlocks
            ? subtitles.Where(s => !AdvancedSubStationAlpha.IsCommentOnly(s.Text))
            : subtitles);
        _removeAssaCommentBlocks = removeAssaCommentBlocks;
        IsExportButtonVisible = !hideExportButton;
        _exportImageHandler = exportHandler;
        // Frame-based handlers (BDN, FCP, DOST and SMPTE D-Cinema) do their own frame math.
        _useMediaTime = !hideExportButton && SmpteTiming.IsActive &&
            (exportHandler is ExportHandlerDCinemaInteropPng || exportHandler.ExportImageType is
                ExportImageType.BluRaySup or ExportImageType.DvdSup or ExportImageType.VobSub or ExportImageType.ImscImage
                or ExportImageType.WebVttThumbnail or ExportImageType.ImagesWithTimeCode or ExportImageType.HtmlIndex);

        ShowSmpteProperties = !hideExportButton && exportHandler is ExportHandlerDCinemaSmpte2014Png;
        if (ShowSmpteProperties && exportHandler is ExportHandlerDCinemaSmpte2014Png png)
        {
            var ss = Configuration.Settings.SubtitleSettings;
            png.Properties = new DCinemaPngProperties
            {
                MovieTitle = string.IsNullOrWhiteSpace(ss.CurrentDCinemaMovieTitle) ? Path.GetFileNameWithoutExtension(subtitleFileName) ?? "Movie Title" : ss.CurrentDCinemaMovieTitle,
                Annotation = ss.CurrentDCinemaAnnotation,
                Language = string.IsNullOrWhiteSpace(ss.CurrentDCinemaLanguage) ? "en" : ss.CurrentDCinemaLanguage,
                ReelNumber = int.TryParse(ss.CurrentDCinemaReelNumber, out var reel) && reel > 0 ? reel : 1,
                StartTime = string.IsNullOrWhiteSpace(ss.CurrentDCinemaStartTime) ? "00:00:00:00" : ss.CurrentDCinemaStartTime,
                FadeUpFrames = ss.DCinemaFadeUpTime,
                FadeDownFrames = ss.DCinemaFadeDownTime,
            };
        }
        _dialogLanguage = null;
        _subtitleFileName = subtitleFileName;
        (_scriptWidth, _scriptHeight) = ExportTextTags.GetScriptResolution(subtitleHeader);

        // Only an ASSA/SSA subtitle has styles to draw with - a header left over from a file
        // since converted to another format does not count.
        _assaStyles = removeAssaCommentBlocks ? ExportAssaStyles.FromHeader(subtitleHeader) : null;
        IsUseAssaStylesVisible = _assaStyles != null;
        if (_assaStyles != null)
        {
            // A script without PlayResX/PlayResY is 384x288 in libass, for "\pos" and the tag
            // widths as much as for the styles.
            (_scriptWidth, _scriptHeight) = _assaStyles.ScriptResolution;
        }
        Title = exportHandler.Title;

        // Only the formats that can carry a frame-sized image: the editing timelines the images
        // are dropped on (Final Cut Pro & co), and Blu-ray sup, which SE4 offered it for too. The
        // other formats position the subtitle themselves from its own bitmap size.
        IsFullFrameVisible = exportHandler.ExportImageType is ExportImageType.Fcp or ExportImageType.BluRaySup;
        IsHdrPaletteVisible = exportHandler.ExportImageType == ExportImageType.BluRaySup;

        // D-Cinema has no packed 3D frame to draw into; like SE4 it keeps only the depth, which it
        // writes as the Z-position of each image.
        IsMode3DVisible = Stereo3DImage.IsModeSupported(exportHandler.ExportImageType);
        Depth3DText = IsMode3DVisible ? Se.Language.File.Export.Depth3D : Se.Language.File.PropertiesDCinema.ZPosition;
        UpdateDepth3DEnabled();

        SelectedSubtitle = Subtitles.FirstOrDefault();

        // A Blu-ray sup's cue times are snapped to the frame grid of the frame rate, so the
        // profile's rate (25 by default) would move 23.976 cues up to half a frame. With a video
        // open, the main window's frame rate is the video's - use it for this export.
        if (exportHandler.ExportImageType == ExportImageType.BluRaySup && !string.IsNullOrEmpty(videoFileName))
        {
            UseVideoFrameRate(Se.Settings.General.CurrentFrameRate);
        }

        if (!string.IsNullOrEmpty(videoFileName))
        {
            _ = Task.Run(() =>
            {
                var mediaInfo = FfmpegMediaInfo2.Parse(videoFileName);
                if (exportHandler is ExportHandlerDCinemaSmpte2014Mxf mxfHandler && mediaInfo?.Duration is { TotalMilliseconds: > 0 } videoDuration)
                {
                    mxfHandler.ReelDuration = TimeSpan.FromMilliseconds(videoDuration.TotalMilliseconds);
                }

                if (mediaInfo?.Dimension is { Width: > 0, Height: > 0 } dimension)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        // Make the source video's resolution available in the combo, but do NOT
                        // override a resolution the active profile already set - otherwise a loaded
                        // video silently replaces the profile's resolution and, on close, overwrites
                        // it (#12244). Only fall back to the video size when the profile left no
                        // valid resolution selected.
                        var item = EnsureResolutionItem(dimension.Width, dimension.Height);
                        SelectedResolution ??= item;
                        _dirty = true;
                    });
                }
            });
        }
    }

    /// <summary>
    /// Selects the video's frame rate when it is one of <see cref="FrameRates"/>, for this export
    /// only: the active profile keeps its own frame rate unless the user changes the combo box,
    /// and picking another profile selects that profile's frame rate.
    /// </summary>
    internal void UseVideoFrameRate(double videoFrameRate)
    {
        var match = FrameRates.Where(fr => Math.Abs(fr - videoFrameRate) < 0.01).ToList();
        if (match.Count == 0)
        {
            return;
        }

        _videoFrameRateProfile = SelectedProfile;
        _videoFrameRateProfileValue = SelectedFrameRate;
        _videoFrameRate = match[0];
        SelectedFrameRate = match[0];
    }

    private void SubtitleLineChanged()
    {
        var selected = SelectedSubtitle;
        if (selected == null)
        {
            return;
        }

        var text = selected.Text;
        if (string.IsNullOrEmpty(text))
        {
            BitmapPreview = new SKBitmap(1, 1, false).ToAvaloniaBitmap();
            return;
        }

        var idx = Subtitles.IndexOf(selected);
        var ip = GetImageParameter(idx);
        ip.Bitmap = GenerateBitmap(ip);
        ExportTextTags.ApplyPositionTag(ip, text, _scriptWidth, _scriptHeight);
        // Preview what gets exported - with 3D on, both eyes' copies.
        Stereo3DImage.Apply(ip);
        BitmapPreview = ip.Bitmap.ToAvaloniaBitmap();
        var position = CalculatePosition(ip, BitmapPreview.Size.Width, BitmapPreview.Size.Height);

        // With "full frame image" the exported png is the size of the video frame, not of the
        // text bitmap shown here - report the size that actually gets written.
        ImageInfo = ip.IsFullFrame
            ? $"{ip.ScreenWidth}x{ip.ScreenHeight} @ {position.X},{position.Y}"
            : $"{BitmapPreview.Size.Width}x{BitmapPreview.Size.Height} @ {position.X},{position.Y}";
    }

    /// <summary>
    /// Where the subtitle bitmap lands inside the frame. Shares
    /// <see cref="FullFrameImage.GetPosition"/> with the export handlers - including the
    /// "{\pos(x,y)}" override that ExportTextTags.ApplyPositionTag put on the parameter - so the
    /// preview cannot drift from what is exported.
    /// </summary>
    private static SKPointI CalculatePosition(ImageParameter ip, double width, double height)
    {
        return FullFrameImage.GetPosition(ip, (int)width, (int)height);
    }

    public static SKBitmap GenerateBitmap(ImageParameter ip)
    {
        return ImageRenderer.GenerateBitmap(ip);
    }


    internal void ComboChanged(object? sender, SelectionChangedEventArgs e)
    {
        _dirty = true;
    }

    partial void OnSelectedBoxTypeChanged(FontBoxItem value)
    {
        UpdateBoxTypeLabels();
        _dirty = true;
    }

    private void UpdateBoxTypeLabels()
    {
        if (SelectedBoxType?.BoxType == FontBoxType.BoxPerLine)
        {
            OutlineColorText = Se.Language.General.BoxColor;
            ShadowColorText = Se.Language.General.ShadowColor;
            BoxColorText = Se.Language.General.BoxColor;
        }
        else if (SelectedBoxType?.BoxType == FontBoxType.OneBox)
        {
            OutlineColorText = Se.Language.General.OutlineColor;
            ShadowColorText = Se.Language.General.ShadowColor;
            BoxColorText = Se.Language.General.BoxColor;
        }
        else
        {
            OutlineColorText = Se.Language.General.OutlineColor;
            ShadowColorText = Se.Language.General.ShadowColor;
            BoxColorText = Se.Language.General.BoxColor;
        }
    }

    internal void CheckBoxChanged(object? sender, RoutedEventArgs e)
    {
        _dirty = true;
    }

    public void OnLoaded()
    {
        _dirty = true;
        _timerUpdatePreview.Start();
    }

    partial void OnFontColorChanged(Color value) => _dirty = true;
    partial void OnSelectedTextEffectChanged(TextEffectDisplayItem? value) => _dirty = true;
    partial void OnIsTextEffectEnabledChanged(bool value) => _dirty = true;
    partial void OnTextEffectStrengthChanged(int value) => _dirty = true;
    partial void OnTextEffectLetterSpacingChanged(int value) => _dirty = true;
    partial void OnTextEffectArcBendChanged(int value) => _dirty = true;
    partial void OnTextEffectWaveChanged(int value) => _dirty = true;
    partial void OnSelectedDepth3DChanged(int value) => _dirty = true;

    partial void OnSelectedMode3DChanged(Export3DModeDisplay value)
    {
        UpdateDepth3DEnabled();
        _dirty = true;
    }

    /// <summary>
    /// The depth moves the two eyes' copies apart, so it needs a 3D mode - except in D-Cinema,
    /// which has no mode and writes the depth as the Z-position.
    /// </summary>
    private void UpdateDepth3DEnabled()
    {
        IsDepth3DEnabled = !IsMode3DVisible || SelectedMode3D?.Mode is not (null or Export3DMode.None);
    }

    /// <summary>
    /// A 3D Blu-ray's depth for every frame (an OFS file), so each subtitle stands where the disc
    /// put it instead of all at one depth. Belongs to one movie, so it is not kept in the profile.
    /// </summary>
    [RelayCommand]
    private async Task BrowsePlane3D()
    {
        if (Window == null)
        {
            return;
        }

        var fileName = await _fileHelper.PickOpenFile(Window, Se.Language.File.Export.OpenPlane3DTitle, "3D-Plane", ".ofs");
        if (string.IsNullOrEmpty(fileName))
        {
            return;
        }

        try
        {
            _plane3D = Stereo3DPlane.Load(fileName);
        }
        catch (Exception exception)
        {
            await MessageBox.Show(
                Window,
                Se.Language.General.Error,
                string.Format(Se.Language.File.Export.UnableToLoadPlane3DX, exception.Message),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        var range = _plane3D.GetDepthRange();
        Plane3DText = range.HasValue
            ? string.Format(Se.Language.File.Export.Plane3DXDepthYToZ, Path.GetFileName(fileName), range.Value.Min, range.Value.Max)
            : string.Format(Se.Language.File.Export.Plane3DXNoDepth, Path.GetFileName(fileName));
        IsPlane3DLoaded = true;
        _dirty = true;
    }

    [RelayCommand]
    private void ClearPlane3D()
    {
        _plane3D = null;
        Plane3DText = string.Empty;
        IsPlane3DLoaded = false;
        _dirty = true;
    }

    [RelayCommand]
    private async Task ShowTextEffectSettings()
    {
        if (Window == null)
        {
            return;
        }

        // Turn the effect on while tuning so the preview shows what the sliders do; put it
        // back on cancel. The settings window writes straight into this view model, so the
        // preview underneath follows every change live.
        var wasEnabled = IsTextEffectEnabled;
        IsTextEffectEnabled = true;

        var result = await _windowService.ShowDialogAsync<TextEffectWindow, TextEffectViewModel>(Window,
            vm => vm.Initialize(this));

        if (!result.OkPressed)
        {
            IsTextEffectEnabled = wasEnabled;
        }
    }
    partial void OnOutlineColorChanged(Color value) => _dirty = true;
    partial void OnShadowColorChanged(Color value) => _dirty = true;
    partial void OnBoxColorChanged(Color value) => _dirty = true;
    partial void OnFullFrameBackgroundColorChanged(Color value) => _dirty = true;
    partial void OnBoxPaddingLeftChanged(int value) => _dirty = true;
    partial void OnBoxPaddingRightChanged(int value) => _dirty = true;
    partial void OnBoxPaddingTopChanged(int value) => _dirty = true;
    partial void OnBoxPaddingBottomChanged(int value) => _dirty = true;

    /// <summary>
    /// Index of the first real size in <see cref="Resolutions"/>, after the "Pick resolution
    /// from video..." and "Custom resolution..." entries.
    /// </summary>
    private int FirstSizeIndex => Resolutions.TakeWhile(r => r.Width <= 0 || r.Height <= 0).Count();

    public void ComboResolutionChanged(object? sender, SelectionChangedEventArgs e)
    {
        _dirty = true;
        var res = SelectedResolution;
        if (res == null)
        {
            return;
        }

        _dirty = true;
        if (res is { Width: > 0, Height: > 0 })
        {
            return;
        }

        if (res.IsCustom)
        {
            var previous = e.RemovedItems.Count > 0 ? e.RemovedItems[0] as ResolutionItem : null;
            Dispatcher.UIThread.Post(async void () =>
            {
                try
                {
                    await PickCustomResolution(previous);
                }
                catch (Exception exception)
                {
                    Se.LogError(exception);
                }
            });
            return;
        }

        Dispatcher.UIThread.Post(async void () =>
        {
            try
            {
                var videoFileName =
                    await _fileHelper.PickOpenVideoFile(Window!, Se.Language.General.OpenVideoFileTitle, lastOpenedFilePath: _subtitleFileName);
                if (string.IsNullOrWhiteSpace(videoFileName))
                {
                    if (e.RemovedItems.Count > 0 && e.RemovedItems[0] is ResolutionItem item)
                    {
                        SelectedResolution = item;
                    }
                    else
                    {
                        SelectedResolution = Resolutions.FirstOrDefault(p => p.Width == 1920);
                    }

                    return;
                }

                _ = Task.Run(() =>
                {
                    var mediaInfo = FfmpegMediaInfo2.Parse(videoFileName);
                    if (mediaInfo?.Dimension is { Width: > 0, Height: > 0 })
                    {
                        var resolutionItem = new ResolutionItem(string.Empty, mediaInfo.Dimension.Width,
                            mediaInfo.Dimension.Height);

                        Dispatcher.UIThread.Post(() =>
                        {
                            Resolutions.Insert(FirstSizeIndex, resolutionItem);
                            SelectedResolution = resolutionItem;
                            _dirty = true;
                        });
                    }
                });
            }
            catch (Exception exception)
            {
                Se.LogError(exception);
            }
        });
    }

    /// <summary>
    /// Prompts for a free width x height, e.g. 1920x800 for a video with the black bars cropped
    /// (#17132). Cancel goes back to the previous resolution.
    /// </summary>
    private async Task PickCustomResolution(ResolutionItem? previous)
    {
        var fallback = previous is { Width: > 0, Height: > 0 }
            ? previous
            : Resolutions.FirstOrDefault(p => p.Width == 1920);

        var result = await _windowService.ShowDialogAsync<CustomResolutionWindow, CustomResolutionViewModel>(Window!,
            vm => vm.Initialize(fallback?.Width ?? 1920, fallback?.Height ?? 1080));

        SelectedResolution = result.OkPressed
            ? EnsureResolutionItem(result.Width, result.Height) ?? fallback
            : fallback;
        _dirty = true;
    }

    internal void OnClosing()
    {
        SaveSettings();
    }

    internal void ProfileChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.RemovedItems.Count == 1)
        {
            SaveProfile(e.RemovedItems[0]);
        }

        if (e.AddedItems.Count == 1)
        {
            LoadProfile(e.AddedItems[0]);
        }
    }

    /// <summary>
    /// Returns the resolution item matching <paramref name="width"/> x <paramref name="height"/>,
    /// inserting a custom item (just below the "pick from video" entry) when that exact size is not
    /// already in the list. Matching on BOTH dimensions - not width alone - and materialising
    /// non-preset sizes is what lets a profile's custom resolution (e.g. 1920x960) round-trip on
    /// reopen instead of snapping to a same-width preset or the 1920x1080 default (#12244). Returns
    /// null for non-positive sizes.
    /// </summary>
    private ResolutionItem? EnsureResolutionItem(int width, int height, string? pixelAspect = null)
    {
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        // The pixel aspect has to match too: PAL 16:9, PAL 4:3 and square-pixel PAL are all
        // 720x576. A size from a video (no pixel aspect) gets the square-pixel item.
        var existing = Resolutions.FirstOrDefault(r => r.Matches(width, height, pixelAspect));
        if (existing != null)
        {
            return existing;
        }

        var item = new ResolutionItem(string.Empty, width, height, pixelAspect ?? string.Empty);
        // The first entries are "Pick resolution from video..." and "Custom resolution...";
        // keep custom sizes right below them.
        Resolutions.Insert(FirstSizeIndex, item);
        return item;
    }

    private void LoadProfile(object? v)
    {
        if (v is SeExportImagesProfile profile)
        {
            _videoFrameRateProfile = null;
            SelectedFontSize = (int)profile.FontSize;
            SelectedResolution = EnsureResolutionItem(profile.ScreenWidth, profile.ScreenHeight, profile.PixelAspect)
                                 ?? Resolutions.FirstOrDefault(r => r.Width == 1920);
            SelectedTopBottomMargin = profile.BottomTopMargin;
            SelectedLeftRightMargin = profile.LeftRightMargin;
            SelectedOutlineWidth = profile.OutlineWidth;
            SelectedShadowWidth = profile.ShadowWidth;
            SelectedAlignment = Alignments.FirstOrDefault(p => p.Alignment == profile.Alignment) ?? Alignments[0];
            SelectedContentAlignment =
                ContentAlignments.FirstOrDefault(p => p.ContentAlignment == profile.ContentAlignment) ??
                ContentAlignments[0];
            IsBold = profile.IsBold;
            IsRightToLeft = profile.IsRightToLeft;
            SelectedFontFamily = profile.FontName;

            if (string.IsNullOrEmpty(SelectedFontFamily))
            {
                var preferredFonts = new[]
                {
                    "Sarabun",
                    "DejaVu Sans",
                    "Tahoma",
                    "Segoe UI",
                    "Helvetica Neue",
                    "Arial Unicode MS",
                };

                SelectedFontFamily = preferredFonts.FirstOrDefault(font => FontFamilies.Contains(font));
            }

            FontColor = profile.FontColor.FromHex().ToAvaloniaColor();
            OutlineColor = profile.OutlineColor.FromHex().ToAvaloniaColor();
            ShadowColor = profile.ShadowColor.FromHex().ToAvaloniaColor();
            BoxColor = profile.BackgroundColor.FromHex().ToAvaloniaColor();
            SelectedBoxCornerRadius = profile.BackgroundCornerRadius;
            SelectedBoxType = BoxTypes.FirstOrDefault(b => b.BoxType == profile.BoxType) ?? BoxTypes[0];
            BoxPaddingLeft = profile.BoxPaddingLeft;
            BoxPaddingRight = profile.BoxPaddingRight;
            BoxPaddingTop = profile.BoxPaddingTop;
            BoxPaddingBottom = profile.BoxPaddingBottom;
            SelectedPaddingLeftRight = profile.PaddingLeftRight;
            SelectedPaddingTopBottom = profile.PaddingTopBottom;
            SelectedLineSpacing = profile.LineSpacingPercent;
            SelectedFrameRate = FrameRates.Contains(profile.FramesPerSecond) ? profile.FramesPerSecond : 25;
            IsFullFrame = profile.IsFullFrame;
            FullFrameBackgroundColor = profile.FullFrameBackgroundColor.FromHex().ToAvaloniaColor();
            IsHdrPalette = profile.IsHdrPalette;
            SelectedHdrWhiteNits = HdrWhiteNits.Contains(profile.HdrWhiteNits) ? profile.HdrWhiteNits : 203;
            SelectedMode3D = Modes3D.FirstOrDefault(m => m.Mode == profile.Mode3D) ?? Modes3D[0];
            SelectedDepth3D = Math.Clamp(profile.Depth3D, Stereo3DImage.MinDepth, Stereo3DImage.MaxDepth);
            SelectedTextEffect = TextEffectItems.FirstOrDefault(t => t.Preset.ToString() == profile.TextEffect)
                                 ?? TextEffectItems[0];
            IsTextEffectEnabled = profile.TextEffectEnabled;
            TextEffectStrength = profile.TextEffectStrength <= 0 ? 100 : profile.TextEffectStrength;
            TextEffectLetterSpacing = profile.TextEffectLetterSpacing;
            TextEffectArcBend = profile.TextEffectArcBend;
            TextEffectWave = profile.TextEffectWave;
        }
    }

    private void SaveProfile(object? v)
    {
        if (v is SeExportImagesProfile profile)
        {
            profile.FontSize = SelectedFontSize;
            profile.ScreenWidth = SelectedResolution?.Width ?? 1920;
            profile.ScreenHeight = SelectedResolution?.Height ?? 1080;
            profile.PixelAspect = SelectedResolution?.PixelAspect ?? string.Empty;
            profile.BottomTopMargin = SelectedTopBottomMargin;
            profile.LeftRightMargin = SelectedLeftRightMargin;
            profile.OutlineWidth = SelectedOutlineWidth;
            profile.ShadowWidth = SelectedShadowWidth;
            profile.Alignment = SelectedAlignment.Alignment;
            profile.ContentAlignment = SelectedContentAlignment.ContentAlignment;
            profile.IsBold = IsBold;
            profile.IsRightToLeft = IsRightToLeft;
            profile.FontName = SelectedFontFamily ?? string.Empty;
            profile.FontColor = FontColor.FromColorToHex(true);
            profile.OutlineColor = OutlineColor.FromColorToHex(true);
            profile.ShadowColor = ShadowColor.FromColorToHex(true);
            profile.BackgroundColor = BoxColor.FromColorToHex(true);
            profile.BackgroundCornerRadius = SelectedBoxCornerRadius;
            profile.BoxType = SelectedBoxType?.BoxType ?? FontBoxType.None;
            profile.BoxPaddingLeft = BoxPaddingLeft;
            profile.BoxPaddingRight = BoxPaddingRight;
            profile.BoxPaddingTop = BoxPaddingTop;
            profile.BoxPaddingBottom = BoxPaddingBottom;
            profile.PaddingLeftRight = SelectedPaddingLeftRight;
            profile.PaddingTopBottom = SelectedPaddingTopBottom;
            profile.LineSpacingPercent = SelectedLineSpacing;
            profile.FramesPerSecond = ReferenceEquals(profile, _videoFrameRateProfile) && SelectedFrameRate == _videoFrameRate
                ? _videoFrameRateProfileValue
                : SelectedFrameRate;
            profile.IsFullFrame = IsFullFrame;
            profile.FullFrameBackgroundColor = FullFrameBackgroundColor.FromColorToHex(true);
            profile.IsHdrPalette = IsHdrPalette;
            profile.HdrWhiteNits = SelectedHdrWhiteNits;
            profile.Mode3D = SelectedMode3D?.Mode ?? Export3DMode.None;
            profile.Depth3D = SelectedDepth3D;
            profile.TextEffect = SelectedTextEffect?.Preset.ToString() ?? string.Empty;
            profile.TextEffectEnabled = IsTextEffectEnabled;
            profile.TextEffectStrength = TextEffectStrength;
            profile.TextEffectLetterSpacing = TextEffectLetterSpacing;
            profile.TextEffectArcBend = TextEffectArcBend;
            profile.TextEffectWave = TextEffectWave;
        }
    }

    internal void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/file", "export-image-based");
        }
        else if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl)
        {
            _isCtrlDown = true;
        }
        else if (e.Key == Key.I && _isCtrlDown)
        {
            ToggleLinesItalic();
        }
        else if (e.Key == Key.B && _isCtrlDown)
        {
            ToggleLinesBold();
        }
        else if (e.Key == Key.P && _isCtrlDown)
        {
            Dispatcher.UIThread.Post(async void () =>
            {
                try
                {
                    await ShowPreview();
                }
                catch (Exception exception)
                {
                    Se.LogError(exception);
                }
            });
        }
    }

    internal void OnKeyUp(KeyEventArgs e)
    {
        if (e.Key == Key.LeftCtrl || e.Key == Key.RightCtrl)
        {
            _isCtrlDown = false;
            e.Handled = true;
        }
    }
}
