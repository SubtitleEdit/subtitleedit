using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.ContainerFormats.Mp4;
using Nikse.SubtitleEdit.Core.ContainerFormats.Mp4.Boxes;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Shared.PromptFileSaved;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.UiLogic.Export;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Shared.PickMp4Track;

public partial class PickMp4TrackViewModel : ObservableObject
{
    [ObservableProperty] private ObservableCollection<Mp4TrackInfoDisplay> _tracks;
    [ObservableProperty] private Mp4TrackInfoDisplay? _selectedTrack;
    [ObservableProperty] private ObservableCollection<Mp4SubtitleCueDisplay> _rows;

    public Window? Window { get; set; }
    public TableView TracksGrid { get; set; }
    public Mp4TrackInfoDisplay? SelectedMatroskaTrack { get; set; }
    public bool OkPressed { get; private set; }
    public string WindowTitle { get; private set; }

    private readonly IFileHelper _fileHelper;
    private readonly IWindowService _windowService;

    private List<Trak> _mp4Tracks;
    private string _fileName;

    public PickMp4TrackViewModel(IFileHelper fileHelper, IWindowService windowService)
    {
        _fileHelper = fileHelper;
        _windowService = windowService;
        Tracks = new ObservableCollection<Mp4TrackInfoDisplay>();
        TracksGrid = new TableView();
        WindowTitle = string.Empty;
        Rows = new ObservableCollection<Mp4SubtitleCueDisplay>();
        _mp4Tracks = new List<Trak>();
        _fileName = string.Empty;
    }

    public void Initialize(List<Trak> mp4Tracks, string fileName)
    {
        _mp4Tracks = mp4Tracks;
        _fileName = fileName;
        WindowTitle = UiUtil.FormatTitleWithFileName(Se.Language.File.PickMp4TrackX, fileName);
        foreach (var track in _mp4Tracks)
        {
            // A trak box without an mdia child carries no media information at all;
            // Mp4Parser.GetSubtitleTracks() already drops those, but the callers are
            // free to hand us any track list.
            var mdia = track.Mdia;
            if (mdia == null)
            {
                continue;
            }

            // mdia.Name is the Box.Name of the last parsed child box (typically "minf"),
            // so it must not be shown as the track name. The title from the track's user
            // data (udta/name - "English", "Simplified Chinese") is the real name; streaming
            // services often only label tracks that way and leave the mdhd language at
            // "und" (#16730). The hdlr name is only used when it is not a muxer's generic
            // "SubtitleHandler" style label - that told the user nothing (#16730, #13225).
            var name = track.TrackName;
            if (string.IsNullOrEmpty(name) && !IsGenericHandlerName(mdia.HandlerName))
            {
                name = mdia.HandlerName.Trim();
            }

            if (mdia.Minf?.Stbl?.Stsd?.IsForcedSubtitle == true)
            {
                name = string.IsNullOrEmpty(name)
                    ? Se.Language.General.Forced
                    : $"{name} ({Se.Language.General.Forced})";
            }

            var paragraphs = mdia.Minf?.Stbl?.GetParagraphs();
            var display = new Mp4TrackInfoDisplay
            {
                HandlerType = mdia.HandlerType,
                Format = FormatDisplayName(mdia.Minf?.Stbl?.Stsd?.Name, mdia.HandlerType),
                Name = name,
                Language = LanguageOrDetected(track.LanguageDisplayName, paragraphs),
                IsVobSubSubtitle = mdia.IsVobSubSubtitle,
                Duration = LastCueEnd(paragraphs),
                LineCount = paragraphs?.Count ?? 0,
                Track = track,
            };
            Tracks.Add(display);
        }
    }

    /// <summary>
    /// Initializes with fragmented (DASH/CMAF) text tracks, where cues come from
    /// moof/traf/trun samples instead of moov sample tables.
    /// </summary>
    public void Initialize(List<Mp4FragmentedSubtitleTrack> fragmentedTracks, string fileName)
    {
        _fileName = fileName;
        WindowTitle = UiUtil.FormatTitleWithFileName(Se.Language.File.PickMp4TrackX, fileName);
        foreach (var track in fragmentedTracks)
        {
            Tracks.Add(new Mp4TrackInfoDisplay
            {
                HandlerType = track.Codec ?? string.Empty,
                Format = FormatDisplayName(track.Codec, string.Empty),
                Name = track.TrackId != null ? $"Track {track.TrackId}" : string.Empty,
                Language = LanguageOrDetected(LanguageNameFromCode(track.Language), track.Subtitle.Paragraphs),
                IsVobSubSubtitle = false,
                Duration = LastCueEnd(track.Subtitle.Paragraphs),
                LineCount = track.Subtitle.Paragraphs.Count,
                FragmentedTrack = track,
            });
        }
    }

    private static bool IsGenericHandlerName(string? handlerName)
    {
        if (string.IsNullOrWhiteSpace(handlerName))
        {
            return true;
        }

        // ffmpeg "SubtitleHandler", Apple "Core Media Text", "Apple Text Media Handler",
        // MP4Box "GPAC ISO Subtitle Handler", "ClosedCaptionHandler", ...
        return handlerName.Contains("handler", StringComparison.OrdinalIgnoreCase) ||
               handlerName.Contains("Core Media", StringComparison.OrdinalIgnoreCase) ||
               handlerName.StartsWith("GPAC", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Sample entry code (stsd) as a readable format, e.g. "tx3g" -> "Timed Text"; an
    /// unknown code is shown as is.
    /// Falls back to the handler type when the sample description is missing.
    /// </summary>
    private static string FormatDisplayName(string? sampleEntry, string handlerType)
    {
        var code = string.IsNullOrWhiteSpace(sampleEntry) ? handlerType : sampleEntry.Trim();
        var name = code switch
        {
            "tx3g" => "Timed Text",
            "text" => "QuickTime Text",
            "wvtt" => "WebVTT",
            "stpp" => "TTML",
            "sbtt" => "Text",
            "c608" => "CEA-608",
            "c708" => "CEA-708",
            "mp4s" => "VobSub",
            "subp" => "VobSub",
            _ => null,
        };

        return name ?? code;
    }

    /// <summary>
    /// The metadata/track-name language, else one detected from the cue text and marked
    /// "(Auto)" - streaming MP4s often carry "und" and no usable track name (#16730).
    /// </summary>
    private static string LanguageOrDetected(string? language, List<Paragraph>? paragraphs)
    {
        if (!string.IsNullOrEmpty(language))
        {
            return language;
        }

        var detected = DetectLanguageName(paragraphs);
        return string.IsNullOrEmpty(detected)
            ? Se.Language.General.Unknown
            : $"{detected} ({Se.Language.General.Auto})";
    }

    private static string DetectLanguageName(List<Paragraph>? paragraphs)
    {
        if (paragraphs == null || paragraphs.Count == 0)
        {
            return string.Empty;
        }

        try
        {
            var code = LanguageAutoDetect.AutoDetectGoogleLanguageOrNull(new Subtitle(paragraphs));
            if (string.IsNullOrEmpty(code))
            {
                return string.Empty;
            }

            // "zh-Hans" -> "zh"
            var dash = code.IndexOf('-');
            return LanguageNameFromCode(dash > 0 ? code.Substring(0, dash) : code);
        }
        catch
        {
            return string.Empty; // detection is a display nicety, never a reason to fail the picker
        }
    }

    private static string LanguageNameFromCode(string? code)
    {
        if (string.IsNullOrEmpty(code) || code == "und")
        {
            return string.Empty;
        }

        var language = Iso639Dash2LanguageCode.List.FirstOrDefault(p =>
            p.ThreeLetterCode == code || p.BibliographicCode == code || p.TwoLetterCode == code);
        if (language == null)
        {
            return code;
        }

        var index = language.EnglishName.IndexOf(';');
        return index > 0 ? language.EnglishName.Substring(0, index) : language.EnglishName;
    }

    private static TimeSpan LastCueEnd(List<Paragraph>? paragraphs)
    {
        return paragraphs == null || paragraphs.Count == 0
            ? TimeSpan.Zero
            : paragraphs[paragraphs.Count - 1].EndTime.TimeSpan;
    }

    private static List<Paragraph> GetTrackParagraphs(Mp4TrackInfoDisplay display)
    {
        if (display.FragmentedTrack != null)
        {
            return display.FragmentedTrack.Subtitle.Paragraphs;
        }

        return display.Track?.Mdia?.Minf?.Stbl?.GetParagraphs() ?? new List<Paragraph>();
    }

    private void Close()
    {
        Dispatcher.UIThread.Post(() =>
        {
            Window?.Close();
        });
    }

    /// <summary>
    /// Saves the selected track to a file: text tracks as SubRip, VobSub image
    /// tracks as Blu-ray .sup (same approach as the Matroska track picker).
    /// </summary>
    [RelayCommand]
    private async Task Export()
    {
        var selectedTrack = SelectedTrack;
        if (Window == null || selectedTrack == null || (selectedTrack.Track == null && selectedTrack.FragmentedTrack == null))
        {
            return;
        }

        var suggestedFileName = Utilities.GetPathAndFileNameWithoutExtension(_fileName);

        if (selectedTrack.Track is { } track && track.Mdia.IsVobSubSubtitle)
        {
            var fileName = await _fileHelper.PickSaveSubtitleFile(Window, ".sup", suggestedFileName, Se.Language.General.SaveFileAsTitle);
            if (string.IsNullOrEmpty(fileName))
            {
                return;
            }

            var paragraphs = track.Mdia.Minf.Stbl.GetParagraphs();
            var subPictures = track.Mdia.Minf.Stbl.SubPictures;
            var palette = track.Mdia.Minf.Stbl.VobSubPalette;
            var count = Math.Min(paragraphs.Count, subPictures.Count);
            if (count == 0)
            {
                return;
            }

            // VobSub is DVD-resolution; the track header carries the real canvas
            // size, with NTSC DVD as the fallback when it's missing.
            var screenWidth = (int)track.Tkhd.Width;
            var screenHeight = (int)track.Tkhd.Height;
            if (screenWidth <= 0 || screenHeight <= 0)
            {
                screenWidth = 720;
                screenHeight = 480;
            }

            var saved = await ExportFileWriter.TryWriteAsync(Window, fileName, () =>
            {
                using var exportHandler = new ExportHandlerBluRaySup(); // lets go of the file when a write fails
                exportHandler.WriteHeader(fileName, new ImageParameter
                {
                    ScreenWidth = screenWidth,
                    ScreenHeight = screenHeight,
                });
                for (var i = 0; i < count; i++)
                {
                    var subPicture = subPictures[i];
                    var paragraph = paragraphs[i];
                    using var bitmap = subPicture.GetBitmap(palette, SKColors.Transparent, SKColors.Black, SKColors.White, SKColors.Black, false);
                    var ip = new ImageParameter
                    {
                        Bitmap = bitmap,
                        StartTime = TimeSpan.FromMilliseconds(paragraph.StartTime.TotalMilliseconds),
                        EndTime = TimeSpan.FromMilliseconds(paragraph.EndTime.TotalMilliseconds),
                        ScreenWidth = screenWidth,
                        ScreenHeight = screenHeight,
                        Index = i + 1,
                        // The bitmap above is cropped to the ink; ImagePosition is where that crop sits.
                        OverridePosition = subPicture.ImagePosition,
                    };

                    // WriteParagraph only writes ImageParameter.Buffer, and CreateParagraph is what
                    // fills it - without this every cue wrote zero bytes and the .sup came out empty.
                    exportHandler.CreateParagraph(ip);
                    exportHandler.WriteParagraph(ip);
                }

                exportHandler.WriteFooter();
                return Task.CompletedTask;
            });
            if (!saved)
            {
                return;
            }

            _ = await _windowService.ShowDialogAsync<PromptFileSavedWindow, PromptFileSavedViewModel>(Window,
                vm => { vm.Initialize(Se.Language.General.SubtitleFileSaved, string.Format(Se.Language.General.SubtitleFileSavedToX, fileName), fileName, true, true); });
        }
        else
        {
            var subtitle = new Subtitle();
            subtitle.Paragraphs.AddRange(GetTrackParagraphs(selectedTrack));
            subtitle.Renumber();
            var format = new SubRip();
            var rawText = format.ToText(subtitle, string.Empty);

            var fileName = await _fileHelper.PickSaveSubtitleFile(Window, format.Extension, suggestedFileName, Se.Language.General.SaveFileAsTitle);
            if (string.IsNullOrEmpty(fileName))
            {
                return;
            }

            if (!await ExportFileWriter.TryWriteAsync(Window, fileName, () => File.WriteAllTextAsync(fileName, rawText, Encoding.UTF8)))
            {
                return;
            }
            _ = await _windowService.ShowDialogAsync<PromptFileSavedWindow, PromptFileSavedViewModel>(Window,
                vm => { vm.Initialize(Se.Language.General.SubtitleFileSaved, string.Format(Se.Language.General.SubtitleFileSavedToX, fileName), fileName, true, true); });
        }
    }

    [RelayCommand]
    private void Ok()
    {
        SelectedMatroskaTrack = SelectedTrack;
        OkPressed = true;
        Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        Close();
    }

    internal void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Cancel();
        }
        else if (UiUtil.IsHelp(e))
        {
            e.Handled = true;
            UiUtil.ShowHelp("features/file", "choose-a-subtitle-track");
        }
    }

    internal void TracksGridSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        bool flowControl = TrackChanged();
        if (!flowControl)
        {
            return;
        }
    }

    private bool TrackChanged()
    {
        var selectedTrack = SelectedTrack;
        if (selectedTrack == null || (selectedTrack.Track == null && selectedTrack.FragmentedTrack == null))
        {
            return false;
        }

        Rows.Clear();
        var subtitles = GetTrackParagraphs(selectedTrack);
        var i = 0;
        foreach (var item in subtitles)
        {
            i++;
            var cue = new Mp4SubtitleCueDisplay()
            {
                // i is already 1-based here (the Matroska picker's i is 0-based), so "+ 1" made
                // the "#" column start at 2.
                Number = i,
                Show = item.StartTime.TimeSpan,
                Hide = item.EndTime.TimeSpan,
                Duration = TimeSpan.FromMilliseconds(item.EndTime.TotalMilliseconds - item.StartTime.TotalMilliseconds),
            };

            // Export guards the same pairing with Math.Min, so the two lists demonstrably can
            // differ in length - indexing blindly threw out of the selection-changed handler.
            if (selectedTrack.IsVobSubSubtitle && selectedTrack.Track is { } trackinfo &&
                i - 1 < trackinfo.Mdia.Minf.Stbl.SubPictures.Count)
            {
                using var subPictureBitmap = trackinfo.Mdia.Minf.Stbl.SubPictures[i - 1]
                    .GetBitmap(trackinfo.Mdia.Minf.Stbl.VobSubPalette, SKColors.Transparent, SKColors.Black, SKColors.White, SKColors.Black, false);
                cue.Image = new Image { Source = subPictureBitmap.ToAvaloniaBitmap() };
            }
            else
            {
                cue.Text = item.Text;
            }

            Rows.Add(cue);
        }

        return true;
    }

    internal void SelectAndScrollToRow(int index)
    {
        if (index < 0 || index >= Tracks.Count)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            // Select via the view model, not just the grid index - see the same fix in
            // PickMatroskaTrackViewModel: AlwaysSelected has already put the grid on row 0, so
            // re-assigning the index raises no SelectionChanged and SelectedTrack stayed null.
            SelectedTrack = Tracks[index];
            TracksGrid.SelectedIndex = index;
            if (TracksGrid.SelectedItem is { } selectedItem)
            {
                TracksGrid.ScrollIntoView(selectedItem);
            }

            TrackChanged();
        }, DispatcherPriority.Background);
    }
}