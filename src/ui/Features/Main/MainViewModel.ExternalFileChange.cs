using Avalonia.Controls;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Video.OpenFromUrl;
using Nikse.SubtitleEdit.Features.Shared;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Features.Main;

// Picks up edits made to the open subtitle file by another program (#15828). No live file
// watcher: both subtitle files are checked when the main window is activated again,
// which is when the user comes back from the other editor. The content is compared (not just the
// time stamp, which cloud sync such as OneDrive touches after SE saves). By default unchanged work is reloaded
// right away and unsaved work is only replaced after asking; the "file changed by another
// program" setting can make it always ask, or leave the subtitle alone (#16216). Saving over a
// file another program wrote in the meantime asks as well, like SE 4 did.
public partial class MainViewModel
{
    /// <summary>The file as SE last read or wrote it - what the subtitle in memory came from.</summary>
    private SubtitleFileStamp? _subtitleFileStamp;

    /// <summary>
    /// The outside change the user chose not to reload, so it is not asked about again until
    /// the file changes once more. <see cref="_subtitleFileStamp"/> stays at SE's own version,
    /// which is what a later save is checked against.
    /// </summary>
    private SubtitleFileStamp? _declinedReloadStamp;
    private SubtitleFileStamp? _secondaryStamp;
    private SubtitleFileStamp? _declinedSecondaryStamp;
    private string _secondaryJustify = "auto";
    private bool _checkingSubtitleFileChangedOutside;

    private sealed record SubtitleFileStamp(string FileName, long Length, string ContentHash)
    {
        public static SubtitleFileStamp? Read(string fileName)
        {
            try
            {
                var fileInfo = new FileInfo(fileName);
                if (!fileInfo.Exists)
                {
                    return null;
                }

                var bytes = File.ReadAllBytes(fileName);
                return new SubtitleFileStamp(fileName, bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
            }
            catch
            {
                return null;
            }
        }

        public bool IsSameContentAs(SubtitleFileStamp other) =>
            Length == other.Length && ContentHash == other.ContentHash;
    }

    /// <summary>
    /// The file currently being edited, when it is a real file on disk that SE writes back to -
    /// not a converted import, whose name is only a "Save as" suggestion and may well point at an
    /// unrelated file next to the source.
    /// </summary>
    private string? GetWatchedSubtitleFileName()
    {
        if (_converted || string.IsNullOrEmpty(_subtitleFileName))
        {
            return null;
        }

        return _subtitleFileName;
    }

    /// <summary>
    /// Takes the time stamp of the file as it is now - call after opening or saving it, so SE's
    /// own writes never count as changes made outside.
    /// </summary>
    private void RememberSubtitleFileStamp()
    {
        var fileName = GetWatchedSubtitleFileName();
        _subtitleFileStamp = fileName == null ? null : SubtitleFileStamp.Read(fileName);
        _declinedReloadStamp = null;
    }

    /// <summary>
    /// Run when the main window loses activation: the many import paths that end up with a file
    /// name (and the ones still to come) are covered here instead of each taking a stamp itself.
    /// </summary>
    private void EnsureSubtitleFileStamp()
    {
        var fileName = GetWatchedSubtitleFileName();
        if (fileName == null)
        {
            _subtitleFileStamp = null;
            _declinedReloadStamp = null;
            return;
        }

        if (_subtitleFileStamp == null || !IsSameFile(_subtitleFileStamp.FileName, fileName))
        {
            _subtitleFileStamp = SubtitleFileStamp.Read(fileName);
            _declinedReloadStamp = null;
        }
    }

    internal async Task CheckSubtitleFileChangedOutside()
    {
        if (!Se.Settings.General.CheckSubtitleFileChangedOutside || _checkingSubtitleFileChangedOutside || _opening || _loading || Window is not { IsActive: true } || WindowService.IsModalDialogOpen)
        {
            return;
        }

        var action = Se.Settings.General.FileChangedOutsideAction;
        if (action == nameof(FileChangedOutsideActionType.Never))
        {
            return;
        }

        _checkingSubtitleFileChangedOutside = true;
        try
        {
            await CheckPrimaryFileChangedOutside(Window, action);
            if (Window is { IsActive: true })
            {
                await CheckSecondaryFileChangedOutside(Window, action);
            }
        }
        finally
        {
            _checkingSubtitleFileChangedOutside = false;
        }
    }

    private async Task CheckSecondaryFileChangedOutside(Window owner, string action)
    {
        if (_subtitleSecondaryFileName is not { } fileName || _subtitleSecondary is not { } preview)
        {
            return;
        }

        var current = SubtitleFileStamp.Read(fileName);
        if (current == null || current.Length == 0 || current == _secondaryStamp || current == _declinedSecondaryStamp)
        {
            return;
        }

        // The overlay is read-only. Unsaved edits in the primary grid are independent.
        if (action == nameof(FileChangedOutsideActionType.AlwaysAsk))
        {
            var answer = await MessageBox.Show(owner, Se.Language.General.Warning,
                string.Format(Se.Language.General.SubtitleFileChangedOutsideReloadX, fileName),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            _shortcutManager.ClearKeys();
            if (preview != _subtitleSecondary)
            {
                return;
            }

            if (answer != MessageBoxResult.Yes)
            {
                _declinedSecondaryStamp = current;
                return;
            }
        }

        var source = Subtitle.Parse(fileName);
        // The editor may have written a new version while the prompt was open or during parsing.
        if (source == null || source.Paragraphs.Count == 0 || current != SubtitleFileStamp.Read(fileName))
        {
            return;
        }

        // Reuse the active style even when the user chose not to save it as a default.
        var style = AdvancedSubStationAlpha.GetSsaStylesFromHeader(preview.Header)[0];
        var (width, height) = AdvancedSubStationAlpha.GetPlayResolution(preview.Header);
        _subtitleSecondary = SecondarySubtitleStyler.Build(source, style, width, height, _secondaryJustify);
        _subtitleSecondarySource = source;
        _secondaryStamp = current;
        _declinedSecondaryStamp = null;
        PushSecondarySubtitle();
    }

    private async Task CheckPrimaryFileChangedOutside(Window owner, string action)
    {
        var fileName = GetWatchedSubtitleFileName();
        if (fileName == null || _subtitleFileStamp is not { } stamp || !IsSameFile(stamp.FileName, fileName))
        {
            return;
        }

        // A missing file has nothing to reload, and an empty one is most likely another editor
        // half way through writing it - keep the old stamp so the next activation looks again.
        var current = SubtitleFileStamp.Read(fileName);
        if (current == null || current.Length == 0 || current.IsSameContentAs(stamp))
        {
            return;
        }

        // Ask once per change: answering "No" keeps the edits and does not ask again until the
        // file is changed outside once more.
        if (_declinedReloadStamp != null && current.IsSameContentAs(_declinedReloadStamp))
        {
            return;
        }

        try
        {
            var hasChanges = HasChanges();
            if (hasChanges || action == nameof(FileChangedOutsideActionType.AlwaysAsk))
            {
                var answer = await MessageBox.Show(owner, Se.Language.General.Warning,
                    string.Format(hasChanges ? Se.Language.General.SubtitleFileChangedOutsideX : Se.Language.General.SubtitleFileChangedOutsideReloadX, fileName),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != MessageBoxResult.Yes)
                {
                    _declinedReloadStamp = current;
                    return;
                }
            }

            await ReloadSubtitleChangedOutside(fileName);
        }
        finally
        {
            _shortcutManager.ClearKeys();
        }
    }

    /// <summary>
    /// Run before the subtitle is written back to its file: when another program wrote the file
    /// since SE last read or wrote it, saving would silently throw those edits away. A manual save
    /// asks first; the auto-save timer must not pop a dialog, so it skips this round and says so
    /// in the status bar (the next manual save asks).
    /// </summary>
    private async Task<bool> ConfirmOverwriteFileChangedOutside(bool isAutoSave)
    {
        var fileName = GetWatchedSubtitleFileName();
        if (!Se.Settings.General.ConfirmOverwriteSubtitleFileChangedOutside || fileName == null || _subtitleFileStamp is not { } stamp || !IsSameFile(stamp.FileName, fileName))
        {
            return true;
        }

        // A missing file is simply written again.
        var current = SubtitleFileStamp.Read(fileName);
        if (current == null || current.IsSameContentAs(stamp))
        {
            return true;
        }

        if (isAutoSave)
        {
            ShowStatus(string.Format(Se.Language.General.SubtitleFileChangedOutsideAutoSaveSkippedX, fileName));
            return false;
        }

        if (Window == null)
        {
            return false;
        }

        var answer = await MessageBox.Show(Window, Se.Language.General.Warning,
            string.Format(Se.Language.General.SubtitleFileChangedOutsideOverwriteX, fileName),
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        return answer == MessageBoxResult.Yes;
    }

    /// <summary>
    /// Reopens the file the way File > Reopen does, keeping the video, the selected line, the
    /// encoding, the original next to it, the video offset and SMPTE timing.
    /// </summary>
    private async Task ReloadSubtitleChangedOutside(string fileName)
    {
        var selectedLine = SelectedSubtitleIndex ?? 0;

        // Reload the original the way it is shown now, without asking the mismatch question again.
        var mismatchChoice = string.Equals(_originalMismatchChoiceFileName, _subtitleFileNameOriginal, StringComparison.Ordinal)
            ? _originalMismatchChoice
            : null;
        var state = new RecentFile
        {
            SubtitleFileName = fileName,
            SubtitleFileNameOriginal = ShowColumnOriginalText ? _subtitleFileNameOriginal ?? string.Empty : string.Empty,
            VideoFileName = _videoFileName ?? string.Empty,
            SelectedLine = selectedLine,
            Encoding = SelectedEncoding.DisplayName,
            VideoOffsetInMs = Se.Settings.General.CurrentVideoOffsetInMs,
            VideoIsSmpte = IsSmpteTimingEnabled,
            AudioTrack = _audioTrack?.Id ?? -1,
            OriginalShowAllLines = mismatchChoice?.ShowAllLines,
            OriginalAllowEdit = mismatchChoice?.AllowEdit,
        };

        // A successful open takes a new stamp; none means the new content could not be read and
        // the open left the current work alone (it already told the user why).
        var previousStamp = _subtitleFileStamp;
        _subtitleFileStamp = null;
        await SubtitleOpen(fileName, selectedSubtitleIndex: selectedLine, textEncoding: SelectedEncoding, skipLoadVideo: true, keepSecondary: true);
        if (_subtitleFileStamp == null)
        {
            // The subtitle in memory is still SE's version: keep checking saves against it, or the
            // next activation would take the outside version as SE's own and a save would
            // overwrite it without asking. Do not offer the same unreadable change again.
            _subtitleFileStamp = previousStamp;
            _declinedReloadStamp = SubtitleFileStamp.Read(fileName);
            return;
        }

        if (!IsSameFile(_subtitleFileName, fileName))
        {
            return;
        }

        await RestoreRememberedOriginal(selectedLine, state);
        SetRecentFileProperties(state);
        ShowStatus(string.Format(Se.Language.General.SubtitleReloadedChangedOutsideX, fileName));
    }
}
