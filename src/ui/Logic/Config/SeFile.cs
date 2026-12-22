using Nikse.SubtitleEdit.Features.Files.ExportCustomTextFormat;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Nikse.SubtitleEdit.Logic.Config;

public class SeFile
{
    public bool ShowRecentFiles { get; set; } = true;
    public bool OpenLastFileOnStart { get; set; } = true;
    public int RecentFilesMaximum { get; set; } = 25;
    public List<RecentFile> RecentFiles { get; set; } = new();

    /// <summary>Folder each kind of file was last opened from, see LastOpenFolders.</summary>
    public Dictionary<string, string> LastOpenFolders { get; set; } = new();

    public List<SeExportCustomFormatItem> ExportCustomFormats { get; set; } = new();
    public SeExportImages ExportImages { get; set; } = new();
    public SeExportPlainText ExportPlainText { get; set; } = new();
    public SeExportDialogueList ExportDialogueList { get; set; } = new();
    public SeDCinemaSmpte DCinemaSmpte { get; set; } = new();
    public SeEbuSaveOptions EbuSaveOptions { get; set; } = new();
    public SeCompare Compare { get; set; } = new();
    public int ExportDvbTeletextPageNumber { get; set; } = 888;
    public string ExportDvbTeletextLanguageCode { get; set; } = "eng";
    public bool ExportDvbTeletextHearingImpaired { get; set; }

    // Last used Export Cavena 890 values (the titles and comment are per file and not kept).
    public string ExportCavena890Translator { get; set; } = string.Empty;
    public string ExportCavena890Language { get; set; } = string.Empty;
    public double ExportCavena890StartOfProgrammeMs { get; set; }

    /// <summary>
    /// Last PAC code page chosen in Export PAC - shared with Batch convert's PAC settings so both
    /// write the same code page. 0 = Latin (see the Pac.CodePage* constants).
    /// </summary>
    public int ExportPacCodePage { get; set; }

    /// <summary>Last PAC secondary code page (lines in another script), -1 = none.</summary>
    public int ExportPacSecondaryCodePage { get; set; } = -1;

    public SeFile()
    {
        ExportCustomFormats.Add(new SeExportCustomFormatItem
        {
            Name = "SubRip",
            Extension = "srt",
            FormatHeader = string.Empty,
            FormatParagraph = "{number}" + Environment.NewLine + "{start} --> {end}" + Environment.NewLine + "{text}" + Environment.NewLine + Environment.NewLine,
            FormatFooter = string.Empty,
            FormatTimeCode = "hh:mm:ss,zzz",
            FormatNewLine = null,
        });
        ExportCustomFormats.Add(new SeExportCustomFormatItem
        {
            Name = "MicroDVD",
            Extension = "sub",
            FormatHeader = string.Empty,
            FormatParagraph = "{{start}}{{end}}{text}" + Environment.NewLine,
            FormatFooter = string.Empty,
            FormatTimeCode = "ff",
            FormatNewLine = "||",
        });
    }

    public void AddToRecentFiles(string subtitleFileName, string subtitleFileNameOriginal, string videoFileName, int selectedLine, string encoding, long VideoOffsetInMs, bool videoIsSmpte, int audioTrack, string subtitleFileNameSecondary = "", bool? useEmptyWaveform = null, bool? originalShowAllLines = null, bool? originalAllowEdit = null)
    {
        var existing = RecentFiles.FirstOrDefault(rf =>
            rf.SubtitleFileName == subtitleFileName && rf.SubtitleFileNameOriginal == subtitleFileNameOriginal);

        // Don't erase the media this subtitle was last opened with: if no video/audio is
        // currently loaded, inherit the remembered one (and its track/offset) so reopening the
        // subtitle reloads the same media, like SE4. A real media path always overwrites.
        if (string.IsNullOrEmpty(videoFileName) && existing != null && !string.IsNullOrEmpty(existing.VideoFileName))
        {
            videoFileName = existing.VideoFileName;
            VideoOffsetInMs = existing.VideoOffsetInMs;
            videoIsSmpte = existing.VideoIsSmpte;
            if (audioTrack < 0)
            {
                audioTrack = existing.AudioTrack;
            }
        }

        // null: keep the "Use empty waveform" choice remembered for this subtitle and video.
        useEmptyWaveform ??= existing != null && existing.UseEmptyWaveform &&
                             string.Equals(existing.VideoFileName, videoFileName, StringComparison.Ordinal);

        RecentFiles.RemoveAll(rf => rf.SubtitleFileName == subtitleFileName && rf.SubtitleFileNameOriginal == subtitleFileNameOriginal);

        RecentFiles.Insert(0, new RecentFile
        {
            SubtitleFileName = subtitleFileName,
            SubtitleFileNameOriginal = subtitleFileNameOriginal,
            SubtitleFileNameSecondary = subtitleFileNameSecondary,
            VideoFileName = videoFileName,
            SelectedLine = selectedLine,
            Encoding = encoding,
            VideoOffsetInMs = VideoOffsetInMs,
            VideoIsSmpte = videoIsSmpte,
            AudioTrack = audioTrack,
            UseEmptyWaveform = useEmptyWaveform.Value,
            OriginalShowAllLines = originalShowAllLines,
            OriginalAllowEdit = originalAllowEdit,
        });

        if (RecentFiles.Count > RecentFilesMaximum)
        {
            RecentFiles.RemoveAt(RecentFiles.Count - 1);
        }
    }
}