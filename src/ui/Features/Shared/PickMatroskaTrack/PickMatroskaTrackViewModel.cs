using Nikse.SubtitleEdit.UiLogic.Export;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Core.VobSub;
using Nikse.SubtitleEdit.Features.Shared.PromptFileSaved;
using Nikse.SubtitleEdit.Features.Shared.PromptFilesSaved;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.Media;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Shared.PickMatroskaTrack;

public partial class PickMatroskaTrackViewModel : ObservableObject
{
    [ObservableProperty] private ObservableCollection<MatroskaTrackInfoDisplay> _tracks;
    [ObservableProperty] private MatroskaTrackInfoDisplay? _selectedTrack;
    [ObservableProperty] private ObservableCollection<MatroskaSubtitleCueDisplay> _rows;
    [ObservableProperty] private string _subtitleCountText;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsProgressVisible))] private bool _isExporting;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsProgressVisible), nameof(IsProgressIndeterminate))] private bool _isParsing;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsProgressIndeterminate))] private int _progressValue;
    [ObservableProperty] private string _progressText = string.Empty;

    public bool IsProgressVisible => IsParsing || IsExporting;
    public bool IsProgressIndeterminate => IsParsing && ProgressValue == 0;

    public Window? Window { get; set; }
    public TableView TracksGrid { get; set; }
    public MatroskaTrackInfo? SelectedMatroskaTrack { get; set; }
    public bool OkPressed { get; private set; }
    public string WindowTitle { get; private set; }

    private readonly IFileHelper _fileHelper;
    private readonly IWindowService _windowService;
    private readonly IFolderHelper _folderHelper;

    private List<MatroskaTrackInfo> _matroskaTracks;
    private MatroskaFile? _matroskaFile;
    private string _fileName;

    // MatroskaFile shares one stream. Serialize previews and exports, including a selection
    // change queued by a header sort while the save dialog was open.
    private readonly SemaphoreSlim _fileLock = new(1, 1);
    private int _trackChangeToken;

    // OK and Export are disabled while a preview is parsing: the caller (and Export) read the
    // same MatroskaFile, and the caller disposes it once the dialog closes.
    private int _previewsRunning;
    private volatile bool _closing;

    // Building the preview of a PGS track parses every cue - the exact same work the caller would
    // otherwise redo right after OK, for a second (and unprogressed) "parsing Matroska file" wait
    // on the very same data. Keep the parsed list so the caller can pick it up instead. (#14161)
    private List<BluRaySupParser.PcsData>? _previewBluRaySubtitles;
    private int _previewBluRayTrackNumber = -1;

    // Only show parsing progress for files large enough that the initial read is noticeable.
    private const long MatroskaProgressMinFileSize = 25 * 1024 * 1024; // 25 MB

    public PickMatroskaTrackViewModel(IFileHelper fileHelper, IWindowService windowService, IFolderHelper folderHelper)
    {
        _fileHelper = fileHelper;
        _windowService = windowService;
        _folderHelper = folderHelper;
        Tracks = new ObservableCollection<MatroskaTrackInfoDisplay>();
        TracksGrid = new TableView();
        WindowTitle = string.Empty;
        SubtitleCountText = string.Empty;
        Rows = new ObservableCollection<MatroskaSubtitleCueDisplay>();
        _matroskaTracks = new List<MatroskaTrackInfo>();
        _fileName = string.Empty;
    }

    public void Initialize(MatroskaFile matroskaFile, List<MatroskaTrackInfo> matroskaTracks, string fileName)
    {
        _matroskaFile = matroskaFile;
        _matroskaTracks = matroskaTracks;
        _fileName = fileName;
        WindowTitle = UiUtil.FormatTitleWithFileName(Se.Language.File.PickMatroskaTrackX, fileName);
        foreach (var track in _matroskaTracks)
        {
            var display = new MatroskaTrackInfoDisplay
            {
                TrackNumber = track.TrackNumber,
                IsDefault = track.IsDefault,
                IsForced = track.IsForced,
                Codec = track.CodecId,
                Language = track.Language,
                Name = track.Name,
                MatroskaTrackInfo = track,
            };
            Tracks.Add(display);
        }
    }

    private void Close()
    {
        Dispatcher.UIThread.Post(() => { Window?.Close(); });
    }

    /// <summary>
    /// The PGS cues already parsed for the preview of <paramref name="trackNumber"/>, or null when
    /// that track was not previewed (or is not PGS) and the caller has to parse them itself.
    /// </summary>
    public List<BluRaySupParser.PcsData>? GetPreParsedBluRaySubtitles(int trackNumber)
    {
        return _previewBluRayTrackNumber == trackNumber ? _previewBluRaySubtitles : null;
    }

    internal bool DeferCloseForPreview()
    {
        _closing = true;
        return _previewsRunning > 0;
    }

    private bool IsFileFree() => !_closing && _previewsRunning == 0 && !IsExporting;
    private bool CanOpen() => IsFileFree() && TracksGrid.SelectedItems is { Count: 1 };
    private bool CanExport() => IsFileFree() && TracksGrid.SelectedItems is { Count: > 0 };

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task Export(CancellationToken cancellationToken)
    {
        if (Window == null || _matroskaFile == null || !CanExport())
        {
            return;
        }

        var tracks = TracksGrid.SelectedItems!.Cast<MatroskaTrackInfoDisplay>().Select(t => t.MatroskaTrackInfo).ToList();
        var batch = tracks.Count > 1;
        string destination;
        if (batch)
        {
            destination = await _folderHelper.PickFolderAsync(Window, Se.Language.General.PickOutputFolder, Path.GetDirectoryName(_fileName));
        }
        else
        {
            var extension = GetExportExtension(tracks[0]);
            if (extension == null)
            {
                await MessageBox.Show(Window, Se.Language.General.Error, Se.Language.General.UnknownSubtitleFormat + ": " + tracks[0].CodecId, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            var suggestedFileName = Utilities.GetPathAndFileNameWithoutExtension(_fileName);
            destination = await _fileHelper.PickSaveSubtitleFile(Window, extension, suggestedFileName, Se.Language.General.SaveFileAsTitle);
        }

        if (string.IsNullOrEmpty(destination))
        {
            return;
        }

        List<SavedFileItem> files;
        IsExporting = true;
        NotifyFileFreeChanged();
        await _fileLock.WaitAsync();
        try
        {
            ProgressValue = 0;
            ProgressText = Se.Language.General.SavingDotDotDot;
            files = await Task.Run(() => ExportTracks(tracks, destination, cancellationToken), cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            _fileLock.Release();
            IsExporting = false;
            NotifyFileFreeChanged();
        }

        if (batch)
        {
            var language = Se.Language.Video.AudioToText;
            var saved = files.Count(f => f.IsSuccess);
            var headline = saved == files.Count
                ? string.Format(language.SubtitleFilesGeneratedX, saved)
                : string.Format(language.SubtitleFilesGeneratedXOfY, saved, files.Count);
            await _windowService.ShowDialogAsync<PromptFilesSavedWindow, PromptFilesSavedViewModel>(Window,
                vm => vm.Initialize(language.SubtitleFilesGenerated, headline, files));
        }
        else if (files[0].IsSuccess)
        {
            await _windowService.ShowDialogAsync<PromptFileSavedWindow, PromptFileSavedViewModel>(Window,
                vm => vm.Initialize(Se.Language.General.SubtitleFileSaved, string.Format(Se.Language.General.SubtitleFileSavedToX, destination), destination, true, true));
        }
        else
        {
            await MessageBox.Show(Window, Se.Language.General.Error, files[0].StatusText, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // Both workers hold _fileLock. Publish whole percentages in order so a late update
    // from parsing cannot overwrite progress for the next export.
    private void UpdateProgress(double percent)
    {
        var value = (int)Math.Clamp(percent, 0, 100);
        if (value > ProgressValue)
        {
            Dispatcher.UIThread.Invoke(() => ProgressValue = value);
        }
    }

    private List<SavedFileItem> ExportTracks(List<MatroskaTrackInfo> tracks, string destination, CancellationToken cancellationToken)
    {
        var files = new List<SavedFileItem>();
        var batch = tracks.Count > 1;
        for (var i = 0; i < tracks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var track = tracks[i];
            var fileName = destination;

            void ReportProgress(int done, int total)
            {
                // Give each track one share of the bar.
                UpdateProgress((i + (double)done / total) * 100 / tracks.Count);
            }

            try
            {
                var extension = GetExportExtension(track);
                if (batch)
                {
                    fileName = GetBatchFileName(destination, _fileName, track, extension);
                }

                if (extension == null)
                {
                    throw new NotSupportedException(Se.Language.General.UnknownSubtitleFormat + ": " + track.CodecId);
                }

                var status = batch ? string.Format(Se.Language.General.FileXOfY, i + 1, tracks.Count) : Se.Language.General.SavingDotDotDot;
                Dispatcher.UIThread.Invoke(() => ProgressText = status + "  " + Path.GetFileName(fileName));
                ExportTrack(track, fileName, extension, batch, ReportProgress, cancellationToken);
                files.Add(new SavedFileItem(fileName, true, string.Empty));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                files.Add(new SavedFileItem(fileName, false, ex.Message));
            }

            // Count the last cue only once the writer has flushed and the file is in place.
            ReportProgress(1, 1);
        }

        return files;
    }

    private static SubtitleFormat? GetTextFormat(MatroskaTrackInfo track) => track.CodecId switch
    {
        MatroskaTrackType.SubRip or MatroskaTrackType.TextSt => new SubRip(),
        MatroskaTrackType.SubStationAlpha or MatroskaTrackType.SubStationAlpha2 => new SubStationAlpha(),
        MatroskaTrackType.AdvancedSubStationAlpha or MatroskaTrackType.AdvancedSubStationAlpha2 => new AdvancedSubStationAlpha(),
        _ => null,
    };

    private static string? GetExportExtension(MatroskaTrackInfo track) => track.CodecId switch
    {
        MatroskaTrackType.BluRay => ".sup",
        _ when track.CodecId.Equals(MatroskaTrackType.VobSub, StringComparison.OrdinalIgnoreCase) => ".sub",
        _ => GetTextFormat(track)?.Extension,
    };

    internal static string GetBatchFileName(string folder, string source, MatroskaTrackInfo track, string? extension)
    {
        var stem = Path.GetFileNameWithoutExtension(source);
        var number = ".#" + track.TrackNumber;
        // Language is untrusted container metadata. Keep it a single filename component.
        var language = !string.IsNullOrEmpty(track.Language) && track.Language.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            ? "." + track.Language : string.Empty;
        var path = FileNameLengthHelper.Combine(folder, stem, number + language + extension);
        for (var suffix = 2; Path.Exists(path) || (extension == ".sub" && Path.Exists(Path.ChangeExtension(path, ".idx"))); suffix++)
        {
            path = FileNameLengthHelper.Combine(folder, stem, number + "_" + suffix + language + extension);
        }

        return path;
    }

    private void ExportTrack(MatroskaTrackInfo track, string fileName, string extension, bool batch, Action<int, int> reportProgress, CancellationToken cancellationToken)
    {
        // Finish the file before replacing a Save As destination. Batch output must never overwrite.
        // A sandboxed Save As dialog can grant access to only the final file name.
        var tempFolder = DocumentPortal.IsPortalPath(fileName) ? Path.GetTempPath() : Path.GetDirectoryName(fileName)!;
        var tempFile = Path.Combine(tempFolder, Guid.NewGuid() + extension);
        try
        {
            WriteTrack(track, tempFile, reportProgress, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (extension == ".sub")
            {
                CommitVobSub(tempFile, fileName, batch);
            }
            else
            {
                File.Move(tempFile, fileName, overwrite: !batch);
            }
        }
        finally
        {
            File.Delete(tempFile);
            if (extension == ".sub")
            {
                File.Delete(Path.ChangeExtension(tempFile, ".idx"));
            }
        }
    }

    internal static void CommitVobSub(string tempFile, string fileName, bool batch)
    {
        // Keep the old .sub until the matching index has also been committed.
        // Leave the backup available for recovery if restoring it fails.
        var backup = !batch && File.Exists(fileName) ? tempFile + ".bak" : null;
        if (backup != null)
        {
            File.Replace(tempFile, fileName, backup);
        }
        else
        {
            File.Move(tempFile, fileName);
        }

        try
        {
            // Save As only confirms replacing the .sub. Don't replace an unrelated, lone index.
            File.Move(Path.ChangeExtension(tempFile, ".idx"), Path.ChangeExtension(fileName, ".idx"), overwrite: backup != null);
        }
        catch
        {
            if (backup != null)
            {
                File.Move(backup, fileName, overwrite: true);
            }
            else
            {
                File.Delete(fileName);
            }

            throw;
        }

        if (backup != null)
        {
            File.Delete(backup);
        }
    }

    internal static DvdSubtitleLanguage GetVobSubLanguage(string? language)
    {
        var code = language?.Split('-')[0] ?? string.Empty;
        if (code.Length == 3)
        {
            code = Iso639Dash2LanguageCode.GetTwoLetterCodeFromThreeLetterCode(code);
        }

        return DvdSubtitleLanguage.GetLanguageOrNull(code) ?? DvdSubtitleLanguage.GetLanguageOrNull("  ")!;
    }

    private void WriteTrack(MatroskaTrackInfo trackInfo, string fileName, Action<int, int> reportProgress, CancellationToken cancellationToken)
    {
        var subtitles = _matroskaFile!.GetSubtitle(trackInfo.TrackNumber, null);
        if (trackInfo.CodecId == MatroskaTrackType.BluRay)
        {
            var pcsData = GetPreParsedBluRaySubtitles(trackInfo.TrackNumber) ?? BluRaySupParser.ParseBluRaySupFromMatroska(subtitles, trackInfo);
            if (pcsData.Count == 0)
            {
                throw new InvalidDataException(Se.Language.General.NoSubtitlesFound);
            }

            using var exportHandler = new ExportHandlerBluRaySup();
            exportHandler.WriteHeader(fileName, new ImageParameter
            {
                ScreenWidth = (int)Math.Round(pcsData[0].GetScreenSize().Width, MidpointRounding.AwayFromZero),
                ScreenHeight = (int)Math.Round(pcsData[0].GetScreenSize().Height, MidpointRounding.AwayFromZero),
            });
            var screenSize = pcsData[0].GetScreenSize();
            for (var i = 0; i < pcsData.Count; i++)
            {
                reportProgress(i, pcsData.Count);
                cancellationToken.ThrowIfCancellationRequested();
                var item = pcsData[i];
                using var bitmap = item.GetBitmap();
                var ip = new ImageParameter
                {
                    Bitmap = bitmap,
                    IsForced = item.IsForced,
                    FramesPerSecond = BluRaySupPicture.GetFrameRate(item.FramesPerSecondType),
                    StartTime = TimeSpan.FromMilliseconds(item.StartTimeCode.TotalMilliseconds),
                    EndTime = TimeSpan.FromMilliseconds(item.EndTimeCode.TotalMilliseconds),
                    ScreenWidth = (int)Math.Round(screenSize.Width, MidpointRounding.AwayFromZero),
                    ScreenHeight = (int)Math.Round(screenSize.Height, MidpointRounding.AwayFromZero),
                    Index = i + 1,
                    OverridePosition = new SKPointI(item.GetPosition().Left, item.GetPosition().Top),
                };

                // WriteParagraph only writes ImageParameter.Buffer, and CreateParagraph is what
                // fills it - without this every cue wrote zero bytes and the .sup came out empty.
                exportHandler.CreateParagraph(ip);
                exportHandler.WriteParagraph(ip);
            }

            exportHandler.WriteFooter();
        }
        else if (trackInfo.CodecId.Equals(MatroskaTrackType.VobSub, StringComparison.OrdinalIgnoreCase))
        {
            var packs = MatroskaImageSubtitleExtractor.ExtractVobSub(trackInfo, subtitles, out var idx);
            if (packs.Count == 0)
            {
                throw new InvalidDataException(Se.Language.General.NoSubtitlesFound);
            }

            // FFmpeg can leave BlockDuration unknown. Preserve explicit container
            // timings and recover missing ones before encoding the stop commands.
            VobSubParser.FixPackTimes(packs, onlyMissing: true);
            var screenSize = packs[0].GetScreenSize();
            var screenWidth = (int)Math.Round(screenSize.Width, MidpointRounding.AwayFromZero);
            var screenHeight = (int)Math.Round(screenSize.Height, MidpointRounding.AwayFromZero);
            if (idx is { ScreenWidth: > 0, ScreenHeight: > 0 })
            {
                // The pack default is NTSC 720x480; a PAL track declares 720x576 on the idx
                // "size:" line, and positions past y=480 would otherwise be discarded.
                screenWidth = idx.ScreenWidth;
                screenHeight = idx.ScreenHeight;
            }

            using var exportHandler = new ExportHandlerVobSub { Language = GetVobSubLanguage(trackInfo.Language) };
            exportHandler.WriteHeader(fileName, new ImageParameter
            {
                ScreenWidth = screenWidth,
                ScreenHeight = screenHeight,
                // Pattern/emphasis of the written DVD palette. Left at the default (transparent
                // black) the four-color flatten maps every visible pixel to an invisible color.
                FontColor = SKColors.White,
                OutlineColor = SKColors.Black,
            });

            for (var i = 0; i < packs.Count; i++)
            {
                reportProgress(i, packs.Count);
                cancellationToken.ThrowIfCancellationRequested();
                var pack = packs[i];
                if (idx != null)
                {
                    pack.Palette = idx.Palette;
                }

                using var packBitmap = pack.GetBitmap();
                exportHandler.WriteParagraph(new ImageParameter
                {
                    Bitmap = packBitmap,
                    IsForced = pack.IsForced,
                    StartTime = pack.StartTime,
                    EndTime = pack.EndTime,
                    ScreenWidth = screenWidth,
                    ScreenHeight = screenHeight,
                    Index = i + 1,
                    OverridePosition = GetCroppedPosition(pack),
                });
            }

            exportHandler.WriteFooter();
        }
        else
        {
            var subtitle = new Subtitle();
            Utilities.LoadMatroskaTextSubtitle(trackInfo, _matroskaFile, subtitles, subtitle);
            if (trackInfo.CodecId == MatroskaTrackType.TextSt)
            {
                // LoadMatroskaTextSubtitle has no TextST branch and leaves the raw payload as text.
                Utilities.ParseMatroskaTextSt(trackInfo, subtitles, subtitle);
            }

            if (subtitle.Paragraphs.Count == 0)
            {
                throw new InvalidDataException(Se.Language.General.NoSubtitlesFound);
            }

            File.WriteAllText(fileName, GetTextFormat(trackInfo)!.ToText(subtitle, string.Empty), Encoding.UTF8);
        }
    }

    /// <summary>
    /// GetBitmap() crops the transparent borders away, so the display-area origin must be
    /// shifted by the cropped top/left margins - otherwise the text drifts up/left (a
    /// full-frame subpicture would jump to the top of the screen).
    /// </summary>
    private static SKPointI GetCroppedPosition(VobSubMergedPack pack)
    {
        var left = pack.SubPicture.ImageDisplayArea.Left;
        var top = pack.SubPicture.ImageDisplayArea.Top;
        using var uncropped = pack.SubPicture.GetBitmap(pack.Palette, SKColors.Transparent, SKColors.Black, SKColors.White, SKColors.Black, false, false);
        var nikseBitmap = new NikseBitmap(uncropped);
        top += nikseBitmap.CropTopTransparent(0);
        left += nikseBitmap.CalcLeftCroppingTransparent();
        return new SKPointI(left, top);
    }

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private void Ok()
    {
        if (!CanOpen())
        {
            return;
        }

        SelectedMatroskaTrack = SelectedTrack?.MatroskaTrackInfo;
        OkPressed = true;
        Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        if (IsExporting)
        {
            ExportCommand.Cancel();
            return;
        }

        Close();
    }

    internal void OnKeyDownHandler(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Cancel();
            e.Handled = true;
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/file", "choose-a-subtitle-track");
        }
    }

    internal void TracksGridSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        NotifyFileFreeChanged();
    }

    // Adding another row to the export selection need not re-parse the same preview.
    partial void OnSelectedTrackChanged(MatroskaTrackInfoDisplay? value) => _ = TrackChangedAsync();

    /// <summary>
    /// Builds the preview for the selected track. The actual parsing (which, on the first call,
    /// reads the whole file's cluster data) runs off the UI thread with inline progress so the
    /// dialog no longer freezes when picking a track in a large multi-subtitle file (#12193).
    /// </summary>
    private async Task TrackChangedAsync()
    {
        var trackInfo = SelectedTrack?.MatroskaTrackInfo;
        var matroskaFile = _matroskaFile;
        var token = ++_trackChangeToken;

        Rows.Clear();
        if (_closing || trackInfo == null || matroskaFile == null)
        {
            SubtitleCountText = string.Empty;
            return;
        }

        _previewsRunning++;
        NotifyFileFreeChanged();
        try
        {
            await BuildPreviewAsync(trackInfo, matroskaFile, token);
        }
        finally
        {
            _previewsRunning--;
            NotifyFileFreeChanged();
            if (_closing && _previewsRunning == 0)
            {
                Close();
            }
        }
    }

    private void NotifyFileFreeChanged()
    {
        OkCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
    }

    private async Task BuildPreviewAsync(MatroskaTrackInfo trackInfo, MatroskaFile matroskaFile, int token)
    {
        await _fileLock.WaitAsync();
        try
        {
            // A newer selection arrived while we were waiting for the previous preview to finish;
            // let that newer call build the preview instead.
            if (_closing || token != _trackChangeToken)
            {
                return;
            }

            MatroskaFile.LoadMatroskaCallback? progress = null;
            if (!matroskaFile.IsSubtitleDataLoaded)
            {
                long fileSize = 0;
                try
                {
                    fileSize = new FileInfo(matroskaFile.Path).Length;
                }
                catch
                {
                    // ignore - just means no size-based gating
                }

                if (fileSize >= MatroskaProgressMinFileSize)
                {
                    ProgressValue = 0;
                    ProgressText = Se.Language.Main.ParsingMatroskaFile;
                    IsParsing = true;
                }

                var showProgress = IsParsing;
                progress = (position, total) =>
                {
                    if (_closing)
                    {
                        throw new OperationCanceledException();
                    }

                    if (showProgress && total > 0)
                    {
                        UpdateProgress(position * 100.0 / total);
                    }
                };
            }

            try
            {
                var preview = await Task.Run(() => BuildPreview(trackInfo, matroskaFile, progress));

                // Discard the result if the user moved on to another track meanwhile.
                if (_closing || token != _trackChangeToken)
                {
                    return;
                }

                _previewBluRaySubtitles = preview.BluRaySubtitles;
                _previewBluRayTrackNumber = preview.BluRaySubtitles != null ? trackInfo.TrackNumber : -1;

                foreach (var cue in preview.Cues)
                {
                    Rows.Add(new MatroskaSubtitleCueDisplay
                    {
                        Number = cue.Number,
                        Show = cue.Show,
                        Duration = cue.Duration,
                        Text = cue.Text ?? string.Empty,
                        Image = cue.Image != null ? new Image { Source = cue.Image } : null,
                    });
                }

                SubtitleCountText = FormatSubtitleCount(preview.Count, preview.ForcedCount);
            }
            catch (OperationCanceledException) when (_closing)
            {
                // The caller can dispose the stream once the last preview has returned.
            }
            catch (Exception exception)
            {
                Se.LogError(exception, "Error building Matroska track preview");
                SubtitleCountText = string.Empty;
            }
            finally
            {
                IsParsing = false;
            }
        }
        finally
        {
            _fileLock.Release();
        }
    }

    /// <summary>
    /// Parses the selected track into plain preview data. Runs on a background thread, so it must
    /// not touch any UI controls - the Avalonia <see cref="Bitmap"/> objects it creates are decoded
    /// here, but the <see cref="Image"/> controls that host them are built on the UI thread.
    /// </summary>
    private static PreviewResult BuildPreview(MatroskaTrackInfo trackInfo, MatroskaFile matroskaFile, MatroskaFile.LoadMatroskaCallback? progress)
    {
        var cues = new List<PreviewCueData>();
        var count = 0;
        int? forcedCount = null;
        List<BluRaySupParser.PcsData>? bluRaySubtitles = null;

        var subtitles = matroskaFile.GetSubtitle(trackInfo.TrackNumber, progress);
        if (subtitles == null)
        {
            return new PreviewResult(0, null, cues, null);
        }

        if (trackInfo.CodecId is MatroskaTrackType.SubRip
            or MatroskaTrackType.SubStationAlpha or MatroskaTrackType.SubStationAlpha2
            or MatroskaTrackType.AdvancedSubStationAlpha or MatroskaTrackType.AdvancedSubStationAlpha2
            or MatroskaTrackType.WebVTT or MatroskaTrackType.WebVTT2)
        {
            var sub = new Subtitle();
            Utilities.LoadMatroskaTextSubtitle(trackInfo, matroskaFile, subtitles, sub);
            count = sub.Paragraphs.Count;
            foreach (var p in sub.Paragraphs)
            {
                cues.Add(new PreviewCueData
                {
                    Number = p.Number,
                    Text = p.Text,
                    Show = TimeSpan.FromMilliseconds(p.StartTime.TotalMilliseconds),
                    Duration = TimeSpan.FromMilliseconds(p.EndTime.TotalMilliseconds - p.StartTime.TotalMilliseconds),
                });
            }
        }
        else if (trackInfo.CodecId == MatroskaTrackType.BluRay)
        {
            var pcsData = BluRaySupParser.ParseBluRaySupFromMatroska(trackInfo, matroskaFile);
            bluRaySubtitles = pcsData;
            count = pcsData.Count;
            forcedCount = pcsData.Count(p => p.IsForced);
            for (var i = 0; i < 20 && i < pcsData.Count; i++)
            {
                var item = pcsData[i];

                // GetBitmap allocates a new native bitmap each call; ToAvaloniaBitmap copies out
                // of it, so it has to be released like the VobSub branch below does.
                using var previewBitmap = item.GetBitmap();
                cues.Add(new PreviewCueData
                {
                    Number = i + 1,
                    Show = TimeSpan.FromMilliseconds(item.StartTimeCode.TotalMilliseconds),
                    Duration = TimeSpan.FromMilliseconds(item.EndTimeCode.TotalMilliseconds - item.StartTimeCode.TotalMilliseconds),
                    Image = previewBitmap.ToAvaloniaBitmap(),
                });
            }
        }
        else if (trackInfo.CodecId == MatroskaTrackType.TextSt)
        {
            var subtitle = new Subtitle();
            Utilities.LoadMatroskaTextSubtitle(trackInfo, matroskaFile, subtitles, subtitle);
            Utilities.ParseMatroskaTextSt(trackInfo, subtitles, subtitle);
            count = subtitle.Paragraphs.Count;
            for (var i = 0; i < 20 && i < subtitle.Paragraphs.Count; i++)
            {
                var item = subtitle.Paragraphs[i];
                cues.Add(new PreviewCueData
                {
                    Number = i + 1,
                    Show = item.StartTime.TimeSpan,
                    Duration = TimeSpan.FromMilliseconds(item.EndTime.TotalMilliseconds - item.StartTime.TotalMilliseconds),
                    Text = item.Text,
                });
            }
        }
        else if (trackInfo.CodecId.Equals(MatroskaTrackType.VobSub, StringComparison.OrdinalIgnoreCase))
        {
            var packs = MatroskaImageSubtitleExtractor.ExtractVobSub(trackInfo, subtitles, out var idx);
            count = packs.Count;
            forcedCount = packs.Count(p => p.IsForced);
            for (var i = 0; i < 20 && i < packs.Count; i++)
            {
                var pack = packs[i];
                if (idx != null)
                {
                    pack.Palette = idx.Palette;
                }

                using var packBitmap = pack.GetBitmap();
                cues.Add(new PreviewCueData
                {
                    Number = i + 1,
                    Show = pack.StartTime,
                    Duration = pack.EndTime - pack.StartTime,
                    Image = packBitmap.ToAvaloniaBitmap(),
                });
            }
        }
        else if (trackInfo.CodecId.Equals(MatroskaTrackType.Dvb, StringComparison.OrdinalIgnoreCase))
        {
            var (dvbSubtitle, dvbImages) = MatroskaImageSubtitleExtractor.ExtractDvb(trackInfo, subtitles);
            count = dvbImages.Count;
            for (var i = 0; i < 20 && i < dvbImages.Count; i++)
            {
                var item = dvbSubtitle.Paragraphs[i];
                using var pesBitmap = dvbImages[i].GetImageFull();
                cues.Add(new PreviewCueData
                {
                    Number = i + 1,
                    Show = item.StartTime.TimeSpan,
                    Duration = TimeSpan.FromMilliseconds(item.EndTime.TotalMilliseconds - item.StartTime.TotalMilliseconds),
                    Image = pesBitmap.ToAvaloniaBitmap(),
                });
            }
        }

        return new PreviewResult(count, forcedCount, cues, bluRaySubtitles);
    }

    /// <summary>
    /// The count line below the preview. Image-based tracks carry a per-cue forced flag, so the
    /// number of forced cues is shown too - a movie can hold several tracks in the same language
    /// where only one is the forced/signs track, and until now the only way to tell them apart was
    /// to open each one (#13453). Text tracks have no such flag, so they get the plain count.
    /// </summary>
    internal static string FormatSubtitleCount(int count, int? forcedCount)
    {
        return forcedCount.HasValue
            ? string.Format(Se.Language.File.Import.NumberOfSubtitlesXForcedY, count.ToString("N0"), forcedCount.Value.ToString("N0"))
            : string.Format(Se.Language.File.Import.NumberOfSubtitlesX, count.ToString("N0"));
    }

    /// <summary><see cref="ForcedCount"/> is null for formats without a forced flag.</summary>
    private sealed record PreviewResult(int Count, int? ForcedCount, List<PreviewCueData> Cues, List<BluRaySupParser.PcsData>? BluRaySubtitles);

    private sealed class PreviewCueData
    {
        public int Number { get; init; }
        public TimeSpan Show { get; init; }
        public TimeSpan Duration { get; init; }
        public string? Text { get; init; }
        public Bitmap? Image { get; init; }
    }

    internal void SelectAndScrollToRow(int index)
    {
        if (index < 0 || index >= Tracks.Count)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            // Select via the view model, not just the grid index: the tracks TableView is created
            // with SelectionMode.AlwaysSelected, so it auto-selects row 0 while its SelectedItem
            // binding is still being set up. Assigning the same index back is then a no-op that
            // raises no SelectionChanged, so SelectedTrack stayed null - the preview pane opened
            // empty (and OK picked nothing) until another track was clicked and back again.
            SelectedTrack = Tracks[index];
            TracksGrid.SelectedIndex = index;
            if (TracksGrid.SelectedItem is { } selectedItem)
            {
                TracksGrid.ScrollIntoView(selectedItem);
            }
        }, DispatcherPriority.Background);
    }
}
