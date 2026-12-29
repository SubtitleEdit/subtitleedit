using Avalonia.Skia;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.VideoPlayers.LibMpvDynamic;
using System;
using System.IO;
using System.Threading.Tasks;

namespace Nikse.SubtitleEdit.Logic.Media;

public class MpvReloader : IMpvReloader
{
    public bool SmpteMode { get; set; }
    public bool SubtitlesVisible { get; set; } = true;
    public bool SubtitlesForceHidden { get; set; }
    public bool SubtitlesEffectivelyVisible => SubtitlesVisible && !SubtitlesForceHidden;
    public int VideoWidth { get; set; } = 1280;
    public int VideoHeight { get; set; } = 720;

    private readonly AdvancedSubStationAlpha _assFormat = new();
    private Subtitle? _subtitlePrev;
    private string _mpvTextOld = string.Empty;
    private int _mpvSubOldHash = -1;
    private string? _mpvTextFileName;
    private string? _mpvTextFileExtension;
    private int _retryCount = 3;
    private string? _mpvPreviewStyleHeader;

    private readonly Func<string, string, Task> _writePreview;

    // Bumped whenever newer state supersedes an in-flight refresh (a newer
    // refresh, a reset, or a subtitle removal), so the stale result is discarded instead
    // of pushing old text over new. Only touched on the UI thread.
    private int _refreshVersion;

    public MpvReloader() : this((path, text) => File.WriteAllTextAsync(path, text))
    {
    }

    internal MpvReloader(Func<string, string, Task> writePreview)
    {
        _writePreview = writePreview;
    }

    /// <returns>
    /// False when the subtitle could not be handed to mpv and the caller should try again - the
    /// core of a freshly created player (fullscreen, undock, layout rebuild) is initialized
    /// lazily and rejects sub-add until the file is actually playing. The push used to be
    /// counted as done either way, so a single mistimed refresh left the video without
    /// subtitles until the next edit (issue #13407).
    /// </returns>
    public async Task<bool> RefreshMpv(LibMpvDynamicPlayer mpvContext, Subtitle subtitle, Subtitle? subtitleSecondary, SubtitleFormat uiFormat, bool subtitleIsOwned = false)
    {
        if (subtitle.Paragraphs.Count == 0 && subtitleSecondary == null)
        {
            _refreshVersion++; // an in-flight serialize would re-add the removed subtitle

            // All subtitles were deleted - remove any previously loaded subtitle from mpv,
            // otherwise the last shown lines stay visible on the video.
            if (!string.IsNullOrEmpty(_mpvTextFileName) || !string.IsNullOrEmpty(_mpvTextOld))
            {
                try
                {
                    mpvContext.SubRemove();
                }
                catch (Exception exception)
                {
                    Se.LogError(exception);
                }

                DeleteTempMpvFile(_mpvTextFileName);
                _mpvTextFileName = null;
                _mpvTextOld = string.Empty;
                _mpvSubOldHash = -1;
                _subtitlePrev = null;
            }

            return true;
        }

        try
        {
            // Applied on every refresh, not only on load: toggling "margin is part of the
            // subtitle area" in settings has to take effect on the video already open (#13934).
            mpvContext.ApplySubtitleMarginArea();
            mpvContext.ApplySubtitleJustify();

            var uiFormatType = uiFormat.GetType();

            // Read here, on the UI thread, so the background serialize below only sees a bool.
            var uiFormatHasPositions = uiFormat.HasPositionSupport;

            // Deep copy on the calling (UI) thread: the caller usually passes the live
            // GetUpdateSubtitle() instance, which other UI code clears and repopulates at
            // will, so it must not be touched from the background serialize below. A caller
            // that built a throw-away subtitle just for the preview hands it over instead.
            if (!subtitleIsOwned)
            {
                subtitle = new Subtitle(subtitle, false);
            }

            // Prime the lazy style-header memo while still on the UI thread, so the
            // background thread only ever reads the field (UpdateMpvStyle writes it
            // from the settings dialog on the UI thread).
            _ = MpvPreviewStyleHeader;

            var version = ++_refreshVersion;
            var oldHash = _mpvSubOldHash;
            var oldText = _mpvTextOld;

            // Serialize off the UI thread: the SMPTE/RTL/header transforms + hash + ToText
            // are the expensive part of a preview refresh, and running them on the UI thread
            // is why the preview used to wait out a long typing pause (issue #13234).
            // "subtitle" is a thread-confined copy from here on; the secondary subtitle is
            // only read (its paragraphs are never mutated by the transforms).
            var built = await Task.Run(() => BuildPreviewText(subtitle, subtitleSecondary, uiFormatType, uiFormatHasPositions, oldHash, oldText));

            if (version != _refreshVersion)
            {
                // Superseded while serializing (newer refresh, reset, or removal) -
                // applying this result would push stale text over newer state. Not a
                // failure: whatever superseded this refresh does the pushing now.
                return true;
            }

            subtitle = built.Subtitle;
            var text = built.Text;
            var format = _assFormat;
            if (text != _mpvTextOld || _mpvTextFileName == null || _retryCount > 0)
            {
                var reAdd = _retryCount >= 0 || string.IsNullOrEmpty(_mpvTextFileName) || _subtitlePrev == null || _subtitlePrev.FileName != subtitle.FileName || _mpvTextFileExtension != format.Extension;
                if (reAdd)
                {
                    DeleteTempMpvFile(_mpvTextFileName);
                    _mpvTextFileName = FileUtil.GetTempFileName(format.Extension);
                    _mpvTextFileExtension = format.Extension;
                }

                // Reset or removal can clear the path while the write is pending (#17706).
                // A superseded refresh must leave the current player and its memo alone.
                var path = _mpvTextFileName!;
                await _writePreview(path, text);
                if (version != _refreshVersion)
                {
                    // Windows may have denied deletion while the file was open for writing.
                    // A newer refresh can still be using the same path for sub-reload.
                    if (path != _mpvTextFileName)
                    {
                        DeleteTempMpvFile(path);
                    }

                    return true;
                }

                int mpvResult;
                if (reAdd)
                {
                    mpvContext.SubRemove(); // nothing to remove yet on a new player - its result says nothing
                    mpvResult = mpvContext.SubAdd(path);
                }
                else
                {
                    mpvResult = mpvContext.SubReload();
                }

                if (mpvResult < 0)
                {
                    // mpv did not take it (core not up yet, or no file playing). Leave the memo
                    // fields alone - remembering this text as the one mpv is showing is what used
                    // to make the miss permanent - and let the caller retry. The retry budget is
                    // not spent either: nothing was loaded to retry against yet.
                    if (!reAdd)
                    {
                        // A failed sub-reload cannot fix itself: it means the player has no
                        // loadable file behind its subtitle track (leaving fullscreen goes back
                        // to a player whose temp file was deleted when fullscreen opened).
                        // Forget the file so the retry takes the sub-remove + sub-add path
                        // instead of reloading into the void every 400 ms.
                        _mpvTextFileName = null;
                    }

                    return false;
                }

                if (reAdd)
                {
                    _retryCount--;
                }

                _mpvTextOld = text;
            }

            if (built.HashValid)
            {
                _mpvSubOldHash = built.Hash;
            }

            // Re-assert visibility so a hidden preview stays hidden on a freshly
            // created player (fullscreen/undock create a new mpv instance).
            mpvContext.SetSubtitleVisibility(SubtitlesEffectivelyVisible);
            _subtitlePrev = subtitle;
            return true;
        }
        catch (Exception exception)
        {
            Se.LogError(exception);
            return false;
        }
    }

    // Runs on a background thread (see RefreshMpv). Must only touch the thread-confined
    // subtitle copy, read-only state and libse statics - never the memo fields.
    private (Subtitle Subtitle, string Text, int Hash, bool HashValid) BuildPreviewText(Subtitle subtitle, Subtitle? subtitleSecondary, Type uiFormatType, bool uiFormatHasPositions, int oldHash, string oldText)
    {
        if (SmpteMode)
        {
            SmptePreviewStretch.Apply(subtitle);
        }

        if (uiFormatType == typeof(NetflixImsc11Japanese) || NetflixImsc11JapaneseToAss.HasJapaneseMarkup(subtitle))
        {
            // Furigana, bouten and vertical writing have no libass equivalent - they have to be
            // exploded into separately positioned render lines, or the tags show up as literal
            // text on the video (issue #13861). Lambda Cap decodes to the same markup (issue #14165).
            subtitle = NetflixImsc11JapaneseToAss.ConvertToSubtitle(subtitle, VideoWidth, VideoHeight);
            SecondarySubtitleMerger.AddSecondarySubtitle(subtitle, subtitleSecondary, SmpteMode);
            AssaCentisecondTiming.FloorToCentiseconds(subtitle);
            return (subtitle, subtitle.ToText(_assFormat), 0, false);
        }

        if (uiFormatType == typeof(YouTubeTimedText))
        {
            // Pens, window positions and karaoke timing, sized and placed like YouTube's player.
            subtitle = YttToAssa.Convert(subtitle, VideoWidth, VideoHeight);
            ActorPreview.Apply(subtitle, Se.Settings.Video);
            SecondarySubtitleMerger.AddSecondarySubtitle(subtitle, subtitleSecondary, SmpteMode);
            AssaCentisecondTiming.FloorToCentiseconds(subtitle);
            return (subtitle, subtitle.ToText(_assFormat), 0, false);
        }

        if (uiFormatType == typeof(WebVTT) || uiFormatType == typeof(WebVTTFileWithLineNumber))
        {
            var defaultStyle = GetMpvPreviewStyle(Se.Settings.Video);
            // No extra copy here: "subtitle" is already RefreshMpv's private copy, and
            // Convert deep-copies its input again internally without mutating it.
            subtitle = WebVttToAssa.Convert(subtitle, defaultStyle, VideoWidth, VideoHeight);
            ActorPreview.Apply(subtitle, Se.Settings.Video);
            SecondarySubtitleMerger.AddSecondarySubtitle(subtitle, subtitleSecondary, SmpteMode);
            AssaCentisecondTiming.FloorToCentiseconds(subtitle);
            // The WebVTT path never used the hash memo, so keep it untouched (HashValid false).
            return (subtitle, subtitle.ToText(_assFormat), 0, false);
        }

        if (subtitle.Header == null || !subtitle.Header.Contains("[V4+ Styles]") || uiFormatType != typeof(AdvancedSubStationAlpha))
        {
            if (string.IsNullOrEmpty(subtitle.Header) && uiFormatType == typeof(SubStationAlpha))
            {
                subtitle.Header = SubStationAlpha.DefaultHeader;
            }

            if (subtitle.Header != null && subtitle.Header.Contains("[V4 Styles]", StringComparison.Ordinal))
            {
                subtitle.Header = AdvancedSubStationAlpha.GetHeaderAndStylesFromSubStationAlpha(subtitle.Header);
            }

            // "subtitle" is RefreshMpv's private copy, so mutating it in place is safe -
            // the second full deep copy that used to live here cost one Paragraph + two
            // TimeCode allocations per line on the UI thread for every preview refresh.
            // Only the pre-preview-style header is needed for the STL checks below.
            var oldHeader = subtitle.Header;
            if (Se.Settings.Appearance.RightToLeft)
            {
                for (var index = 0; index < subtitle.Paragraphs.Count; index++)
                {
                    var paragraph = subtitle.Paragraphs[index];
                    if (LanguageAutoDetect.ContainsRightToLeftLetter(paragraph.Text))
                    {
                        paragraph.Text = Utilities.FixRtlViaUnicodeChars(paragraph.Text);
                    }
                }
            }

            if (subtitle.Header == null || !(subtitle.Header.Contains("[V4+ Styles]") && uiFormatType == typeof(SubStationAlpha)))
            {
                subtitle.Header = MpvPreviewStyleHeader;
            }

            // The GSI block survives a format change in the toolbar, so an STL header alone does
            // not mean the subtitle is still EBU STL - shown as SubRip it must lose the teletext
            // box, the double height and the rows.
            if (EbuStlPreviewStyler.IsTeletextPreview(oldHeader, uiFormatType))
            {
                EbuStlPreviewStyler.Apply(subtitle, oldHeader, GetMpvPreviewStyle(Se.Settings.Video), MpvPreviewTitle);
            }

            // TTML regions, PAC vertical alignment and EBU STL teletext rows say where the line
            // belongs on the video - without this every line lands at the one fixed preview
            // alignment from the settings (discussion #13857). Only for a format that still carries
            // them: the header and the paragraph fields of the file the subtitle was read from
            // survive a format change in the toolbar. The call is made either way - with the
            // positioning off it strips the leftovers, and a teletext row or a percentage left in
            // MarginV would otherwise count as an ASSA pixel margin.
            var usePositions = Se.Settings.Video.MpvPreviewUsePositionFromFile && uiFormatHasPositions;
            SubtitlePositionToAssa.ApplyPositions(subtitle, oldHeader, uiFormatType, usePositions);
        }

        ActorPreview.Apply(subtitle, Se.Settings.Video);
        SecondarySubtitleMerger.AddSecondarySubtitle(subtitle, subtitleSecondary, SmpteMode);
        // ASSA centiseconds rounded up past the frame lost the first frame (issue #15520).
        AssaCentisecondTiming.FloorToCentiseconds(subtitle);
        var hash = subtitle.GetFastHashCode(null);
        if (hash != oldHash || string.IsNullOrEmpty(oldText))
        {
            return (subtitle, subtitle.ToText(_assFormat), hash, true);
        }

        return (subtitle, oldText, hash, true);
    }

    private string MpvPreviewStyleHeader
    {
        get
        {
            if (string.IsNullOrEmpty(_mpvPreviewStyleHeader))
            {
                UpdateMpvStyle();
            }

            return _mpvPreviewStyleHeader ?? string.Empty;
        }
        set => _mpvPreviewStyleHeader = value;
    }

    private const string MpvPreviewTitle = "MPV preview file";

    public void UpdateMpvStyle()
    {
        var mpvStyle = GetMpvPreviewStyle(Se.Settings.Video);
        MpvPreviewStyleHeader = string.Format(AdvancedSubStationAlpha.HeaderNoStyles, MpvPreviewTitle, mpvStyle.ToRawAss(SsaStyle.DefaultAssStyleFormat));
    }

    internal static SsaStyle GetMpvPreviewStyle(SeVideo gs)
    {
        return new SsaStyle
        {
            Name = "Default",
            FontName = gs.MpvPreviewFontName,
            FontSize = gs.MpvPreviewFontSize,
            Bold = gs.MpvPreviewFontBold,
            Primary = gs.MpvPreviewColorPrimary.FromHexToColor().ToSKColor(),
            Outline = gs.MpvPreviewColorOutline.FromHexToColor().ToSKColor(),
            Background = gs.MpvPreviewColorShadow.FromHexToColor().ToSKColor(),
            OutlineWidth = gs.MpvPreviewOutlineWidth,
            ShadowWidth = gs.MpvPreviewShadowWidth,
            BorderStyle = gs.MpvPreviewBorderType.ToString(),
            Alignment = gs.MpvPreviewAlignment,
            MarginVertical = gs.MpvPreviewMarginVertical,
            MarginLeft = gs.MpvPreviewMarginHorizontal,
            MarginRight = gs.MpvPreviewMarginHorizontal,
        };
    }

    private static void DeleteTempMpvFile(string? path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // ignored
        }
    }

    public void Reset()
    {
        _refreshVersion++; // discard any in-flight background serialize
        DeleteTempMpvFile(_mpvTextFileName);
        _mpvTextFileName = null;
        _mpvTextFileExtension = null;
        _mpvTextOld = string.Empty;
        _mpvPreviewStyleHeader = null;
        _retryCount = 3;
        _mpvSubOldHash = -1;
    }
}
