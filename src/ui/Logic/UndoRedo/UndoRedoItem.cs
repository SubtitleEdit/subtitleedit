using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;
using System;
using System.Linq;

namespace Nikse.SubtitleEdit.Logic.UndoRedo;

public class UndoRedoItem
{
    public string Description { get; set; }
    public SubtitleLineViewModel[] Subtitles { get; set; }
    public string SubtitleFileName { get; set; }
    public string? SelectedEncodingDisplayName { get; set; }
    public string? SubtitleHeader { get; set; }
    public double? EbuFrameRateOverride { get; set; }
    public string? SubtitleFooter { get; set; }

    // The original-subtitle file-level state must be part of the snapshot: the undo
    // hash covers it (GetFastHashOriginal), so if restore leaves it untouched the
    // restored state can never hash-match its own entry, and the next Undo() treats
    // the mismatch as unrecorded changes and clears the redo timeline (#12952).
    public string? SubtitleFileNameOriginal { get; set; }
    public string? SubtitleHeaderOriginal { get; set; }
    public string? SubtitleFooterOriginal { get; set; }

    // The rest of the original's state. The rows carry the original text, but not whether an
    // original is loaded at all, how it is shown, or whether it may be edited - so undoing past
    // "open original" left an original column and edit box with nothing behind them (#14634).
    public bool IsOriginalLoaded { get; set; }
    public bool ShowColumnOriginalText { get; set; }
    public bool IsOriginalReadOnly { get; set; }
    public bool IsShowingOriginalNonMatchingLines { get; set; }
    public bool IsEditOriginalMode { get; set; }
    public SubtitleFormat? SubtitleOriginalFormat { get; set; }

    // The rows hold video-relative time codes and the grid shows them plus this offset, so a
    // snapshot without it restores the wrong picture after "Set video offset" (which moves the
    // rows and the offset together when the file's time codes are kept).
    public long VideoOffsetInMs { get; set; }
    internal ShotChangeEdit? ShotChanges { get; set; }
    public int[] SelectedLines { get; set; }
    public int CaretIndex { get; set; }
    public int SelectionLength { get; set; }
    public DateTime Created { get; set; }
    public int Hash { get; set; }

    public UndoRedoItem(
        string description,
        SubtitleLineViewModel[] subtitles,
        int hash,
        string? subtitleFileName,
        int[] selectedLines,
        int caretIndex,
        int selectionLength)
    {
        Description = description;
        Subtitles = subtitles;
        SubtitleFileName = subtitleFileName ?? string.Empty;
        SelectedLines = selectedLines;
        CaretIndex = caretIndex;
        SelectionLength = selectionLength;
        Created = DateTime.Now;
        Hash = hash;
    }

    public static UndoRedoItem? Clone(UndoRedoItem? item)
    {
        if (item == null)
        {
            return null;
        }

        return new UndoRedoItem(
            item.Description,
            item.Subtitles.Select(p => new SubtitleLineViewModel(p, false)).ToArray(),
            item.Hash,
            item.SubtitleFileName,
            item.SelectedLines,
            item.CaretIndex,
            item.SelectionLength)
        {
            SelectedEncodingDisplayName = item.SelectedEncodingDisplayName,
            SubtitleHeader = item.SubtitleHeader,
            EbuFrameRateOverride = item.EbuFrameRateOverride,
            SubtitleFooter = item.SubtitleFooter,
            SubtitleFileNameOriginal = item.SubtitleFileNameOriginal,
            SubtitleHeaderOriginal = item.SubtitleHeaderOriginal,
            SubtitleFooterOriginal = item.SubtitleFooterOriginal,
            IsOriginalLoaded = item.IsOriginalLoaded,
            ShowColumnOriginalText = item.ShowColumnOriginalText,
            IsOriginalReadOnly = item.IsOriginalReadOnly,
            IsShowingOriginalNonMatchingLines = item.IsShowingOriginalNonMatchingLines,
            IsEditOriginalMode = item.IsEditOriginalMode,
            SubtitleOriginalFormat = item.SubtitleOriginalFormat,
            VideoOffsetInMs = item.VideoOffsetInMs,
            ShotChanges = item.ShotChanges,
            // Preserve the original timestamp — every Clone() used to overwrite
            // Created with DateTime.Now via the constructor, so any UI that
            // displays Created (or any logic that relies on the chronological
            // order) would see undo history dates marching forward on each
            // Undo/Redo round-trip.
            Created = item.Created,
        };
    }
}

// Shared by subsequent text snapshots. Only a cut removal allocates new arrays.
internal sealed record ShotChangeEdit(MainViewModel.WaveformRequest Source, double[] Before, double[] After);
