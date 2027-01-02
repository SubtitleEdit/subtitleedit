using Avalonia.Skia;
using Nikse.SubtitleEdit.UiLogic.Export;
using Nikse.SubtitleEdit.Core.BluRaySup;
using Nikse.SubtitleEdit.Features.Assa.ResolutionResampler;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.ContainerFormats.Matroska;
using Nikse.SubtitleEdit.Core.ContainerFormats.Mp4;
using Nikse.SubtitleEdit.Core.ContainerFormats.ProgramStream;
using Nikse.SubtitleEdit.Core.ContainerFormats.TransportStream;
using Nikse.SubtitleEdit.Core.Dictionaries;
using Nikse.SubtitleEdit.Core.Enums;
using Nikse.SubtitleEdit.Core.Forms;
using Nikse.SubtitleEdit.Core.Interfaces;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Core.VobSub;
using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;
using Nikse.SubtitleEdit.Features.Files.ExportCustomTextFormat;
using Nikse.SubtitleEdit.Features.Files.ExportImageBased;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Features.Ocr;
using Nikse.SubtitleEdit.Features.Ocr.Engines;
using Nikse.SubtitleEdit.Features.Ocr.OcrSubtitle;
using Nikse.SubtitleEdit.UiLogic.AdjustDuration;
using Nikse.SubtitleEdit.UiLogic.BatchConvert;
using Nikse.SubtitleEdit.Features.Tools.ChangeCasing;
using Nikse.SubtitleEdit.Features.Tools.ConvertActors;
using Nikse.SubtitleEdit.Features.Tools.FixCommonErrors;
using Nikse.SubtitleEdit.Features.Tools.ImproveTimeCodes;
using Nikse.SubtitleEdit.Features.Tools.MergeContinuationLines;
using Nikse.SubtitleEdit.Features.Tools.MergeSubtitlesWithSameTimeCodes;
using Nikse.SubtitleEdit.Features.Tools.MergeTwoSubtitles;
using Nikse.SubtitleEdit.Features.Tools.SplitBreakLongLines;
using Nikse.SubtitleEdit.Features.Video.BurnIn;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;
using Nikse.SubtitleEdit.Logic.Dictionaries;
using Nikse.SubtitleEdit.Logic.Media;
using Nikse.SubtitleEdit.Logic.Plugins;
using Nikse.SubtitleEdit.UiLogic.Media;
using Nikse.SubtitleEdit.UiLogic.Ocr;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Nikse.SubtitleEdit.UiLogic.LlamaCpp;
using Nikse.SubtitleEdit.UiLogic.Http;
using Nikse.SubtitleEdit.UiLogic.Translate;

namespace Nikse.SubtitleEdit.Features.Tools.BatchConvert;

public class BatchConverter : IBatchConverter, IFixCallbacks
{
    public static readonly string FormatAyato = new Ayato().Name;
    public const string FormatBdnXml = "BDN-XML";
    public const string FormatBdnXml8Bit = "BDN-XML 8-bit";
    public const string FormatBluRaySup = "Blu-ray sup";
    public static readonly string FormatCavena890 = new Cavena890().Name;
    public const string FormatDCinemaInterop = "D-Cinema interop/png";
    public const string FormatDCinemaSmpte2014 = "D-Cinema SMPTE 2014/png";
    public const string FormatDvdSup = "DVD sup";
    public const string FormatCustomTextFormat = "Custom text format";
    public static readonly string FormatDostImage = "DOST/image";
    public static readonly string FormatEbuStl = new Ebu().Name;
    public const string FormatFcpImage = "FCP/image";
    public const string FormatHdDvdSup = "HD-DVD sup";
    public const string FormatUmdVideo = "PSP UMD Video";
    public const string FormatImagesWithTimeCodesInFileName = "Images with time codes in file name";
    public static readonly string FormatPac = new Pac().Name;
    public static readonly string FormatPacUnicode = new PacUnicode().Name;
    public const string FormatPlainText = "Plain text";
    public const string FormatVobSub = "VobSub";

    private BatchConvertConfig _config;
    private List<SubtitleFormat> _subtitleFormats;

    // Font-name -> found font files, shared across the items of one batch run so the
    // "Embed fonts" function does not rescan the font folders for every file.
    private readonly Dictionary<string, List<string>> _fontFilesCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _translationInputs = new(StringComparer.OrdinalIgnoreCase);

    // Output names handed out during the current batch run. A later item must never take
    // one of these - not even in overwrite mode - or two same-language tracks from one
    // file would silently clobber each other's output.
    private readonly HashSet<string> _handedOutOutputFileNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Output paths handed out while converting the current item - stamped with the source timestamp afterwards.</summary>
    private readonly List<string> _currentItemOutputFileNames = new();

    // The target language being produced right now - one file can be translated into several
    // languages in one run, each saved as its own output.
    private TranslationPair? _currentTargetLanguage;
    private int _currentTargetNumber;
    private int _targetLanguageCount = 1;

    // "Forced cues: both/only" (#17294): true while the forced-only copy of an OCR'd image
    // source is converted and saved - its output name gets ".forced" ("movie.en.forced.srt").
    private bool _currentForcedCuesVariant;

    public SubtitleFormat Format { get; set; } = new SubRip();

    public Encoding Encoding { get; set; } = Encoding.UTF8;

    public bool? OriginalDialogWithoutSpace { get; private set; }
    public string Language { get; set; } = "en";

    private readonly MultipleReplaceApplier _multipleReplaceApplier = new("Batch convert, multiple replace");

    private readonly INOcrCaseFixer _nOcrCaseFixer;
    private readonly IBinaryOcrMatcher _binaryOcrMatcher;
    private OcrLineHeightTracker _lineHeightTracker = new();
    private NOcrSpaceDetector _nOcrSpaceDetector = new();
    private readonly INamesList _namesList;
    private readonly IPluginRunner _pluginRunner;
    private string _namesListFolder = string.Empty;
    private string _namesListLanguage = string.Empty;

    public BatchConverter(INOcrCaseFixer nOcrCaseFixer, IBinaryOcrMatcher binaryOcrMatcher, INamesList namesList, IPluginRunner? pluginRunner = null)
    {
        _nOcrCaseFixer = nOcrCaseFixer;
        _binaryOcrMatcher = binaryOcrMatcher;
        _namesList = namesList;
        _pluginRunner = pluginRunner ?? new PluginRunner();
        _config = new BatchConvertConfig();
        _subtitleFormats = new List<SubtitleFormat>();
    }

    public void Initialize(BatchConvertConfig config, IEnumerable<string>? inputFiles = null)
    {
        _config = config;
        _subtitleFormats = SubtitleFormatHelper.GetSubtitleFormatsWithFavoritesAtTop();
        _fontFilesCache.Clear();
        _handedOutOutputFileNames.Clear();
        _translationInputs.Clear();
        if (config.AutoTranslate.IsActive && config.Overwrite && inputFiles != null)
        {
            _translationInputs.UnionWith(inputFiles.Select(Path.GetFullPath));
        }
    }

    /// <summary>
    /// True when the batch item's format string identifies an embedded MP4 subtitle track.
    /// The scanner stores the picked track in the format string (e.g. "MP4/WebVTT - eng" or
    /// "MP4/#0 text - eng"), so the converter must match on that prefix - not the bare "MP4".
    /// </summary>
    public static bool IsMp4SubtitleFormat(string? format)
    {
        return format != null && format.StartsWith("MP4/", StringComparison.Ordinal);
    }

    internal static bool IsMp4Extension(string extension) =>
        extension.ToLowerInvariant() is ".mp4" or ".m4v" or ".m4s" or ".mov" or ".3gp" or ".m4a" or ".m4b" or ".cmaf";

    public async Task Convert(BatchConvertItem item, CancellationToken cancellationToken)
    {
        if (_subtitleFormats.Count == 0)
        {
            throw new InvalidOperationException("Initialize not called?");
        }

        _currentItemOutputFileNames.Clear();
        // Captured before converting: with "save in source folder" + "overwrite" the output can
        // be the source file itself, and reading the timestamps afterwards would only give back
        // the time the output was written.
        var sourceTimestamps = _config.KeepSourceTimestamp ? FileTimestampHelper.Capture(item.FileName) : null;
        // Saving may switch libse's frame rate to the "change frame rate" target (see
        // SaveConverted) - a batch run must not leave the main window on another frame rate.
        var oldFrameRate = Configuration.Settings.General.CurrentFrameRate;
        try
        {
            await ConvertCore(item, cancellationToken);
        }
        finally
        {
            Configuration.Settings.General.CurrentFrameRate = oldFrameRate;

            if (sourceTimestamps != null)
            {
                ApplySourceTimestamp(sourceTimestamps.Value);
            }

            _currentItemOutputFileNames.Clear();
        }
    }

    /// <summary>
    /// "Keep source file date/time": stamp everything written for this item (file, or folder
    /// for image exports, plus a sibling .idx for VobSub) with the source file's timestamps.
    /// Runs after the output streams are closed; best-effort, never fails the conversion.
    /// </summary>
    private void ApplySourceTimestamp(FileTimestamps sourceTimestamps)
    {
        foreach (var path in _currentItemOutputFileNames)
        {
            if (Directory.Exists(path))
            {
                FileTimestampHelper.CopyTimestampsToDirectoryContents(sourceTimestamps, path);
                continue;
            }

            FileTimestampHelper.CopyTimestamps(sourceTimestamps, path);
            if (path.EndsWith(".sub", StringComparison.OrdinalIgnoreCase))
            {
                FileTimestampHelper.CopyTimestamps(sourceTimestamps, Path.ChangeExtension(path, ".idx"));
            }
        }
    }

    internal static string GetVobSubIndexPath(string path)
    {
        var index = Path.ChangeExtension(path, ".idx");
        return File.Exists(index) ? index : Path.ChangeExtension(path, ".IDX");
    }

    internal static bool IsVobSub(BatchConvertItem item) =>
        item.Format == FormatVobSub || item.Format.StartsWith(FormatVobSub + " - ", StringComparison.Ordinal);

    private async Task ConvertCore(BatchConvertItem item, CancellationToken cancellationToken)
    {

        IOcrSubtitle? imageSubtitle = null;
        List<string>? idxLanguageCodes = null;
        if (item.Format == FormatBluRaySup)
        {
            var log = new StringBuilder();
            var pcsData = BluRaySupParser.ParseBluRaySup(item.FileName, log);
            imageSubtitle = new OcrSubtitleBluRay(pcsData);
        }
        else if (item.Format == FormatUmdVideo)
        {
            // one item per subtitle stream - TrackNumber is its sub-stream id
            var tracks = UmdVideoSubtitleReader.Read(item.FileName);
            if (int.TryParse(item.TrackNumber, NumberStyles.Integer, CultureInfo.InvariantCulture, out var subStreamId) &&
                tracks.TryGetValue(subStreamId, out var pictures))
            {
                imageSubtitle = new OcrSubtitleUmdVideo(pictures);
            }
        }
        else if (item.Format == FormatHdDvdSup)
        {
            imageSubtitle = new OcrSubtitleHdDvdSup(item.FileName);
        }
        else if (item.Format == FormatDvdSup)
        {
            imageSubtitle = new OcrSubtitleSpDvdSupImages(item.FileName);
        }
        else if (item.Format == FormatBdnXml && item.Subtitle != null)
        {
            imageSubtitle = new OcrSubtitleBdn(item.Subtitle, item.FileName, false);
        }
        else if (IsVobSub(item))
        {
            var vobSubParser = new VobSubParser(true);
            var idxFileName = GetVobSubIndexPath(item.FileName);
            int? trackIndex = string.IsNullOrEmpty(item.TrackNumber) ? null : int.Parse(item.TrackNumber, CultureInfo.InvariantCulture);
            vobSubParser.OpenSubIdx(item.FileName, idxFileName, trackIndex);
            var vobSubMergedPackList = vobSubParser.MergeVobSubPacks();
            var palette = vobSubParser.IdxPalette;
            idxLanguageCodes = vobSubParser.IdxLanguageCodes;
            vobSubParser.VobSubPacks.Clear();
            imageSubtitle = new OcrSubtitleVobSub(vobSubMergedPackList, palette)
            {
                IsolateColors = IsolateVobSubColors(),
            };
        }
        else if ((item.FileName.EndsWith(".mkv", StringComparison.OrdinalIgnoreCase) || item.FileName.EndsWith(".mks", StringComparison.OrdinalIgnoreCase)) &&
                 item.Format.StartsWith("Matroska", StringComparison.Ordinal))
        {
            using (var matroska = new MatroskaFile(item.FileName))
            {
                if (matroska.IsValid)
                {
                    var trackId = item.Format;
                    if (trackId.Contains('#'))
                    {
                        trackId = trackId.Remove(0, trackId.IndexOf('#') + 1);
                    }

                    foreach (var track in matroska.GetTracks(true))
                    {
                        if (track.CodecId.Equals("S_VOBSUB", StringComparison.OrdinalIgnoreCase))
                        {
                            if (trackId == track.TrackNumber.ToString(CultureInfo.InvariantCulture))
                            {
                                var vobSubs = LoadVobSubFromMatroska(track, matroska, out var idx);
                                imageSubtitle = new OcrSubtitleVobSub(vobSubs, idx?.Palette)
                                {
                                    IsolateColors = IsolateVobSubColors(),
                                };
                                var fileName = Path.GetFileName(item.FileName);
                                item.OutputFileName = fileName.Substring(0, fileName.LastIndexOf('.')).TrimEnd('.') + ".mkv";
                                break;
                            }
                        }
                        else if (track.CodecId.Equals("S_HDMV/PGS", StringComparison.OrdinalIgnoreCase))
                        {
                            if (trackId == track.TrackNumber.ToString(CultureInfo.InvariantCulture))
                            {
                                var bluRaySubtitles = LoadBluRaySupFromMatroska(track, matroska);
                                imageSubtitle = new OcrSubtitleMkvBluRay(track, bluRaySubtitles);
                                var fileName = Path.GetFileName(item.FileName);
                                item.OutputFileName = fileName.Substring(0, fileName.LastIndexOf('.')).TrimEnd('.') + ".mkv";
                                break;
                            }
                        }
                        else if (track.CodecId.Equals("S_DVBSUB", StringComparison.OrdinalIgnoreCase))
                        {
                            if (trackId == track.TrackNumber.ToString(CultureInfo.InvariantCulture))
                            {
                                var sub = new Subtitle();
                                var binaryParagraphs = LoadDvbFromMatroska(track, matroska, ref sub);
                                imageSubtitle = new OcrSubtitleIBinaryParagraph(binaryParagraphs);
                                var fileName = Path.GetFileName(item.FileName);
                                item.OutputFileName = fileName.Substring(0, fileName.LastIndexOf('.')).TrimEnd('.') + ".mkv";
                                break;
                            }
                        }
                        else if (track.CodecId.Equals("S_TEXT/UTF8", StringComparison.OrdinalIgnoreCase) ||
                                 track.CodecId.Equals("S_TEXT/SSA", StringComparison.OrdinalIgnoreCase) || track.CodecId.Equals("S_TEXT/ASS", StringComparison.OrdinalIgnoreCase))
                        {
                            if (trackId == track.TrackNumber.ToString(CultureInfo.InvariantCulture))
                            {
                                var mkvSub = matroska.GetSubtitle(track.TrackNumber, null);
                                item.Subtitle = new Subtitle();
                                Utilities.LoadMatroskaTextSubtitle(track, matroska, mkvSub, item.Subtitle);
                                var fileName = Path.GetFileName(item.FileName);
                                item.OutputFileName = fileName.Substring(0, fileName.LastIndexOf('.')).TrimEnd('.') + ".mkv";

                                if (track.CodecId.Equals("S_TEXT/UTF8", StringComparison.OrdinalIgnoreCase))
                                {
                                    item.Subtitle.OriginalFormat = new SubRip();
                                }
                                else if (track.CodecId.Equals("S_TEXT/SSA", StringComparison.OrdinalIgnoreCase))
                                {
                                    item.Subtitle.OriginalFormat = new SubStationAlpha();
                                }
                                else if (track.CodecId.Equals("S_TEXT/ASS", StringComparison.OrdinalIgnoreCase))
                                {
                                    item.Subtitle.OriginalFormat = new AdvancedSubStationAlpha();
                                }

                                break;
                            }
                        }
                        else if (track.CodecId.Equals("S_HDMV/TEXTST", StringComparison.OrdinalIgnoreCase))
                        {
                            if (trackId == track.TrackNumber.ToString(CultureInfo.InvariantCulture))
                            {
                                var mkvSub = matroska.GetSubtitle(track.TrackNumber, null);
                                item.Subtitle = new Subtitle();
                                Utilities.LoadMatroskaTextSubtitle(track, matroska, mkvSub, item.Subtitle);
                                Utilities.ParseMatroskaTextSt(track, mkvSub, item.Subtitle);
                                item.Subtitle.OriginalFormat = new SubRip();
                                var fileName = Path.GetFileName(item.FileName);
                                item.OutputFileName = fileName.Substring(0, fileName.LastIndexOf('.')).TrimEnd('.') + ".mkv";
                                break;
                            }
                        }
                    }
                }
            }
        }
        // no extension check - a transport stream can be named .mp4 (see AddFile)
        else if (item.Format!.StartsWith("Transport Stream", StringComparison.Ordinal))
        {
            if (item.ImageSubtitle != null)
            {
                imageSubtitle = item.ImageSubtitle as IOcrSubtitle;
            }
        }
        else if (IsMp4SubtitleFormat(item.Format) && IsMp4Extension(Path.GetExtension(item.FileName)))
        {
            var mp4Files = new List<string>();
            var mp4Parser = new MP4Parser(item.FileName);
            var mp4SubtitleTracks = mp4Parser.GetSubtitleTracks();
            if (mp4Parser.VttcSubtitle?.Paragraphs.Count > 0)
            {
                mp4Files.Add("MP4/WebVTT - " + mp4Parser.VttcLanguage);
            }

            foreach (var track in mp4SubtitleTracks)
            {
                if (track.Mdia.IsTextSubtitle || track.Mdia.IsClosedCaption)
                {
                    mp4Files.Add($"MP4/#{mp4SubtitleTracks.IndexOf(track)} {track.Mdia.HandlerType} - {track.Mdia.Mdhd.Iso639ThreeLetterCode ?? track.Mdia.Mdhd.LanguageString}");
                }
            }

            if (mp4Files.Count <= 0)
            {
                item.Status = Se.Language.General.NoSubtitlesFound;
            }
            else
            {
                var trackId = item.Format;
                if (mp4Parser.VttcSubtitle?.Paragraphs.Count > 0 && trackId == "MP4/WebVTT - " + mp4Parser.VttcLanguage)
                {
                    item.Subtitle = mp4Parser.VttcSubtitle;
                    var fileName = Path.GetFileName(item.FileName);
                    item.OutputFileName = fileName.Substring(0, fileName.LastIndexOf('.')).TrimEnd('.') + ".mp4";
                }
                else
                {
                    foreach (var track in mp4SubtitleTracks)
                    {
                        if (track.Mdia.IsTextSubtitle || track.Mdia.IsClosedCaption)
                        {
                            var language = track.Mdia.Mdhd.Iso639ThreeLetterCode ?? track.Mdia.Mdhd.LanguageString;
                            if (trackId == $"MP4/#{mp4SubtitleTracks.IndexOf(track)} {track.Mdia.HandlerType} - {language}")
                            {
                                item.Subtitle = new Subtitle();
                                item.Subtitle.Paragraphs.AddRange(track.Mdia.Minf.Stbl.GetParagraphs());
                                item.Subtitle.Renumber(); // the sample table never numbers its paragraphs
                                var fileName = Path.GetFileName(item.FileName);
                                item.OutputFileName = fileName.Substring(0, fileName.LastIndexOf('.')).TrimEnd('.') + ".mp4";
                                break;
                            }
                        }
                    }
                }
            }
        }

        if (imageSubtitle != null && !_config.IsTargetFormatImageBased)
        {
            item.Status = Se.Language.General.OcrDotDotDot;
            var ocrSourceLanguage = BatchOcrLanguage.ResolveSourceLanguage(item, idxLanguageCodes);
            if (Se.Settings.Tools.BatchConvert.OcrEngine.Equals("nOcr", StringComparison.OrdinalIgnoreCase))
            {
                RunNOcr(imageSubtitle, item, ocrSourceLanguage, cancellationToken);
            }
            else if (Se.Settings.Tools.BatchConvert.OcrEngine.Equals("BinaryOcr", StringComparison.OrdinalIgnoreCase))
            {
                RunBinaryOcr(imageSubtitle, item, ocrSourceLanguage, cancellationToken);
            }
            else if (Se.Settings.Tools.BatchConvert.OcrEngine.Equals("PaddleOCR", StringComparison.OrdinalIgnoreCase))
            {
                if (!await RunPaddleOcr(imageSubtitle, item, ocrSourceLanguage, cancellationToken))
                {
                    return;
                }
            }
            else if (Se.Settings.Tools.BatchConvert.OcrEngine.Equals("Ollama", StringComparison.OrdinalIgnoreCase))
            {
                // A false return means the runner already set a terminal status (engine not
                // downloaded, startup failure, cancelled, every line blank) - stop here so the
                // save path below cannot overwrite it with "Converted" or a generic error.
                if (!await RunOllamaOcr(imageSubtitle, item, ocrSourceLanguage, cancellationToken))
                {
                    return;
                }
            }
            else if (Se.Settings.Tools.BatchConvert.OcrEngine.Equals("llama.cpp", StringComparison.OrdinalIgnoreCase))
            {
                if (!await RunLlamaCppOcr(imageSubtitle, item, ocrSourceLanguage, cancellationToken))
                {
                    return;
                }
            }
            else if (Se.Settings.Tools.BatchConvert.OcrEngine.Equals(CrispEmbedEngine.StaticName, StringComparison.OrdinalIgnoreCase))
            {
                if (!await RunCrispEmbedOcr(imageSubtitle, item, cancellationToken))
                {
                    return;
                }
            }
            else if (Se.Settings.Tools.BatchConvert.OcrEngine.Equals(AppleVisionOcr.StaticName, StringComparison.OrdinalIgnoreCase))
            {
                if (!RunAppleVisionOcr(imageSubtitle, item, ocrSourceLanguage, cancellationToken))
                {
                    return;
                }
            }
            else
            {
                await RunOcrTesseract(imageSubtitle, item, ocrSourceLanguage, cancellationToken);
            }

            // The OCR runners build paragraphs with "new Paragraph(text, start, end)", which leaves
            // Number at 0 - the SubRip writer emits that verbatim, so every cue would be numbered 0.
            item.Subtitle?.Renumber();

            // OCR is only one step of the run - the item still goes through the convert functions
            // and the save before it can say "Converted". Leaving the last progress value up would
            // show a finished-looking "OCR: 100%" for that whole stretch, so put the row back to
            // the plain working status it started this block with. A runner that deliberately left
            // a terminal status behind (cancelled, an error, "model likely wrong") keeps it - only
            // our own percentages are reset.
            if (IsOcrProgressStatus(item.Status))
            {
                item.Status = Se.Language.General.OcrDotDotDot;
            }
        }

        var forcedCuesVariants = GetForcedCuesVariants(item, imageSubtitle, out var forcedCount, out var cueCount);
        if (forcedCuesVariants == null)
        {
            await ConvertAndSaveAsync(item, imageSubtitle, cancellationToken);
            return;
        }

        if (forcedCuesVariants.Count == 0)
        {
            // "Forced only" and no cue is flagged forced - nothing to save.
            item.Status = Se.Language.Tools.BatchConvert.NoEmbeddedForcedCuesDetected;
            return;
        }

        try
        {
            foreach (var (subtitle, isForced) in forcedCuesVariants)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _currentForcedCuesVariant = isForced;
                item.Subtitle = subtitle;
                await ConvertAndSaveAsync(item, imageSubtitle, cancellationToken);
                if (TryGetErrorStatusMessage(item.Status, out _) || item.Status == Se.Language.General.Cancelled)
                {
                    return; // keep the error/cancel status - the count would hide it
                }
            }
        }
        finally
        {
            _currentForcedCuesVariant = false;
        }

        if (item.Status == Se.Language.General.Converted)
        {
            item.Status = string.Format(Se.Language.Tools.BatchConvert.ConvertedForcedCuesXOfY, forcedCount, cueCount);
        }
    }

    /// <summary>
    /// "Forced cues" (#17294) for an image source OCR'd to text: tags each OCR'd paragraph with
    /// its image's forced flag and returns what to save - the full subtitle and/or a forced-only
    /// copy (same text and times, no second OCR run). Null when the setting does not apply
    /// ("All", an image-to-image target, a text source); an empty list for "Only" with no
    /// forced cues.
    /// </summary>
    internal List<(Subtitle Subtitle, bool IsForced)>? GetForcedCuesVariants(
        BatchConvertItem item, IOcrSubtitle? imageSubtitle, out int forcedCount, out int cueCount)
    {
        forcedCount = 0;
        cueCount = 0;
        var mode = _config.ForcedCues;
        if (imageSubtitle == null || item.Subtitle == null || _config.IsTargetFormatImageBased ||
            (mode != SeBatchConvert.ForcedCuesOnly && mode != SeBatchConvert.ForcedCuesBoth))
        {
            return null;
        }

        TagForcedCues(item.Subtitle, imageSubtitle);
        var forced = item.Subtitle.Paragraphs.Where(p => p.Forced).ToList();
        forcedCount = forced.Count;
        cueCount = item.Subtitle.Paragraphs.Count;

        var variants = new List<(Subtitle, bool)>();
        if (mode == SeBatchConvert.ForcedCuesBoth)
        {
            variants.Add((item.Subtitle, false));
        }

        if (forced.Count > 0)
        {
            var forcedSubtitle = new Subtitle(item.Subtitle, false);
            forcedSubtitle.Paragraphs.Clear();
            forcedSubtitle.Paragraphs.AddRange(forced.Select(p => new Paragraph(p)));
            forcedSubtitle.Renumber();
            variants.Add((forcedSubtitle, true));
        }

        return variants;
    }

    /// <summary>
    /// The OCR runners make one paragraph per image ("new Paragraph(text, GetStartTime(i),
    /// GetEndTime(i))") but do not copy the image's forced flag. Match by index when every image
    /// got a paragraph, otherwise by start time (a runner that drops blank images).
    /// </summary>
    internal static void TagForcedCues(Subtitle subtitle, IOcrSubtitle imageSubtitle)
    {
        if (subtitle.Paragraphs.Count == imageSubtitle.Count)
        {
            for (var i = 0; i < imageSubtitle.Count; i++)
            {
                subtitle.Paragraphs[i].Forced = imageSubtitle.GetIsForced(i);
            }

            return;
        }

        var forcedStarts = new HashSet<long>();
        for (var i = 0; i < imageSubtitle.Count; i++)
        {
            if (imageSubtitle.GetIsForced(i))
            {
                forcedStarts.Add((long)Math.Round(imageSubtitle.GetStartTime(i).TotalMilliseconds));
            }
        }

        foreach (var p in subtitle.Paragraphs)
        {
            p.Forced = forcedStarts.Contains((long)Math.Round(p.StartTime.TotalMilliseconds));
        }
    }

    /// <summary>
    /// Runs the convert functions on <see cref="BatchConvertItem.Subtitle"/> and saves it - once,
    /// or once per target language when translating into several.
    /// </summary>
    private async Task ConvertAndSaveAsync(BatchConvertItem item, IOcrSubtitle? imageSubtitle, CancellationToken cancellationToken)
    {
        // Run convert functions (remove formatting, etc.)
        var imageToImage = _config.IsTargetFormatImageBased && imageSubtitle != null;
        var targetLanguages = imageToImage || item.Subtitle == null
            ? new List<TranslationPair>()
            : _config.AutoTranslate.GetTargetLanguages();
        // An empty translation list must not fall back to the configured first target.
        if (!imageToImage && item.Subtitle != null && _config.AutoTranslate.IsActive && targetLanguages.Count == 0)
        {
            return;
        }

        // Forced alignment needs the words spoken in the media. Align once before
        // translating and give each language its own copy of the timed source.
        // Bilingual output already runs all timing steps on the original.
        Subtitle? alignedSource = null;
        if (targetLanguages.Count > 0 && _config.ImproveTimeCodes.IsActive && !IsMergeTranslationWithOriginalActive)
        {
            Language = LanguageAutoDetect.AutoDetectGoogleLanguageOrNull(item.Subtitle) ?? "en";
            var sourceText = PrepareTextSource(new Subtitle(item.Subtitle, false));
            alignedSource = await ImproveTimeCodes(sourceText, item, cancellationToken);
        }

        if (targetLanguages.Count <= 1)
        {
            _currentTargetLanguage = targetLanguages.FirstOrDefault();
            _currentTargetNumber = 1;
            _targetLanguageCount = 1;
            if (item.Subtitle != null)
            {
                item.Subtitle = await RunConvertFunctions(item, imageToImage, cancellationToken, alignedSource);
            }

            await SaveConverted(item, imageSubtitle, cancellationToken);
            return;
        }

        // Several target languages: loading/OCR above ran once, now each language starts from
        // the untranslated text and is saved as its own file ("movie.da.srt", "movie.sv.srt").
        // A language that fails does not stop the others.
        var source = new Subtitle(item.Subtitle, false);
        var errors = new List<string>();
        _targetLanguageCount = targetLanguages.Count;
        try
        {
            for (var i = 0; i < targetLanguages.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _currentTargetLanguage = targetLanguages[i];
                _currentTargetNumber = i + 1;
                item.Subtitle = new Subtitle(source, false);
                try
                {
                    item.Subtitle = await RunConvertFunctions(item, imageToImage, cancellationToken, alignedSource);
                    var statusBeforeSave = item.Status;
                    await SaveConverted(item, imageSubtitle, cancellationToken);

                    // The save methods catch their own exceptions and only leave an error status
                    // behind - the next language's save would overwrite it with "Converted" and
                    // hide that this language's file was never written.
                    if (TryGetErrorStatusMessage(item.Status, out var saveError))
                    {
                        SeLogger.Error($"Batch convert save to {targetLanguages[i].Code} failed for: {item.FileName}: {saveError}");
                        errors.Add(targetLanguages[i].Code + ": " + saveError);
                        item.Status = statusBeforeSave;
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    SeLogger.Error(exception, $"Batch convert to {targetLanguages[i].Code} failed for: {item.FileName}");
                    errors.Add(targetLanguages[i].Code + ": " + exception.Message);
                }
            }
        }
        finally
        {
            _currentTargetLanguage = null;
            _targetLanguageCount = 1;
        }

        if (errors.Count == targetLanguages.Count)
        {
            throw new InvalidOperationException(string.Join("; ", errors));
        }

        if (errors.Count > 0)
        {
            item.Status = string.Format(Se.Language.General.ErrorX, string.Join("; ", errors));
        }
    }

    private TranslationPair CurrentTargetLanguage => _currentTargetLanguage ?? _config.AutoTranslate.TargetLanguage;
    private bool HasMultipleConfiguredTargets => _config.AutoTranslate.IsActive && _config.AutoTranslate.ExtraTargetLanguages.Count > 0;

    private async Task SaveConverted(BatchConvertItem item, IOcrSubtitle? imageSubtitle, CancellationToken cancellationToken)
    {
        // Frame-based writers (ITT, SMPTE TTML, EBU STL, SCC, D-Cinema, ...) write frames and their
        // frame rate from libse's current frame rate - after "change frame rate" that must be the
        // target rate, not the source's (#16257). Convert restores the previous value.
        if (_config.ChangeFrameRate.IsActive && _config.ChangeFrameRate.ToFrameRate > 0)
        {
            Configuration.Settings.General.CurrentFrameRate = _config.ChangeFrameRate.ToFrameRate;
        }

        // Save text based formats - binary ones like EBU STL are in the list too (for loading),
        // but their ToText is just "Not supported!", so they go through the binary save below
        foreach (var format in _subtitleFormats)
        {
            if (format.IsTextBased && format.Name == _config.TargetFormatName && item.Subtitle != null)
            {
                await SaveSubtitleFormat(item, format, cancellationToken);
                return;
            }
        }

        // Save binary formats
        var binaryFormats = new Dictionary<string, SubtitleFormat>
        {
            // The code page from the PAC settings (shared with the main window's Export PAC) -
            // without one Pac.Save falls back to Latin (Czech).
            { FormatPac, new Pac { CodePage = _config.PacCodePage, SecondaryCodePage = _config.PacSecondaryCodePage } },
            { FormatPacUnicode, new PacUnicode() },
            { FormatCavena890, new Cavena890() },
            { FormatEbuStl, new Ebu() },
            { FormatAyato, new Ayato() },
            { CheetahCaption.NameOfFormat, new CheetahCaption() },
            { CheetahCaptionOld.NameOfFormat, new CheetahCaptionOld() },
            { CapMakerPlus.NameOfFormat, new CapMakerPlus() },
            {
                DvbTeletext.NameOfFormat, new DvbTeletext
                {
                    PageNumber = _config.DvbTeletextPageNumber,
                    LanguageCode = _config.DvbTeletextLanguageCode,
                    HearingImpaired = _config.DvbTeletextHearingImpaired,
                }
            },
        };
        foreach (var kvp in binaryFormats)
        {
            if (kvp.Key == _config.TargetFormatName && item.Subtitle != null)
            {
                var format = kvp.Value;

                if (format is Ebu)
                {
                    // Ebu.Save writes nothing without a UI helper, so it is needed even when the
                    // EBU settings dialog was never opened
                    Ebu.EbuUiHelper ??= new UiEbuSaveHelper();
                    if (!string.IsNullOrEmpty(_config.EbuHeader))
                    {
                        item.Subtitle.Header = _config.EbuHeader;
                        Ebu.EbuUiHelper.JustificationCode = _config.EbuJustificationCode;
                    }
                }

                if (format is Cavena890 cavena)
                {
                    SaveCavena890(item, cavena, format, cancellationToken);
                    return;
                }

                if (format is IBinaryPersistableSubtitle binaryPersistableSubtitle)
                {
                    SaveSubtitleFormat(item, binaryPersistableSubtitle, format, cancellationToken);
                    return;
                }

                await SaveSubtitleFormat(item, format, cancellationToken);
                return;
            }
        }

        // Other binary formats in the list (DVB Teletext, ...) - the text loop above skips them
        // now, and the image-based writer below does not know them.
        foreach (var format in _subtitleFormats)
        {
            if (!format.IsTextBased && format.Name == _config.TargetFormatName && item.Subtitle != null &&
                format is IBinaryPersistableSubtitle binaryPersistableSubtitle)
            {
                SaveSubtitleFormat(item, binaryPersistableSubtitle, format, cancellationToken);
                return;
            }
        }

        if (_config.TargetFormatName == FormatPlainText && item.Subtitle != null)
        {
            var path = MakeOutputFileName(item, ".txt");

            // Same options as File -> Export -> Plain text (set via the target format settings button).
            var text = PlainTextFormatter.Generate(item.Subtitle.Paragraphs, Se.Settings.File.ExportPlainText.ToOptions());

            try
            {
                var encoding = EncodingHelper.ResolveEncoding(_config.TargetEncoding, item.FileName);
                await File.WriteAllTextAsync(path, text, encoding, cancellationToken);
                item.Status = Se.Language.General.Converted;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                item.Status = string.Format(Se.Language.General.ErrorX, exception.Message);
            }

            return;
        }

        if (_config.TargetFormatName == FormatCustomTextFormat && item.Subtitle != null)
        {
            await SaveCustomSubtitleFormat(item, cancellationToken);
            return;
        }

        if (_config.IsTargetFormatImageBased && imageSubtitle == null)
        {
            imageSubtitle = CreateImageSubtitles(item); // text to image (create bitmaps from text)
        }

        WriteToImageBasedFormat(item, imageSubtitle, cancellationToken);
    }

    public static List<IBinaryParagraphWithPosition> LoadDvbFromMatroska(MatroskaTrackInfo track, MatroskaFile matroska, ref Subtitle subtitle)
    {
        var sub = matroska.GetSubtitle(track.TrackNumber, null);
        var subtitleImages = new List<DvbSubPes>();
        var subtitles = new List<IBinaryParagraphWithPosition>();
        for (var index = 0; index < sub.Count; index++)
        {
            try
            {
                var msub = sub[index];
                DvbSubPes? pes = null;
                var data = msub.GetData(track);
                if (data != null && data.Length > 9 && data[0] == 15 && data[1] >= SubtitleSegment.PageCompositionSegment &&
                    data[1] <= SubtitleSegment.DisplayDefinitionSegment) // sync byte + segment id
                {
                    var buffer = new byte[data.Length + 3];
                    Buffer.BlockCopy(data, 0, buffer, 2, data.Length);
                    buffer[0] = 32;
                    buffer[1] = 0;
                    buffer[buffer.Length - 1] = 255;
                    pes = new DvbSubPes(0, buffer);
                }
                else if (VobSubParser.IsMpeg2PackHeader(data))
                {
                    pes = new DvbSubPes(data, Mpeg2Header.Length);
                }
                else if (VobSubParser.IsPrivateStream1(data, 0))
                {
                    pes = new DvbSubPes(data, 0);
                }
                else if (data != null && (data.Length > 9 && data[0] == 32 && data[1] == 0 && data[2] == 14 && data[3] == 16))
                {
                    pes = new DvbSubPes(0, data);
                }

                if (pes == null && subtitle.Paragraphs.Count > 0)
                {
                    var last = subtitle.Paragraphs[subtitle.Paragraphs.Count - 1];
                    if (last.DurationTotalMilliseconds < 100)
                    {
                        last.EndTime.TotalMilliseconds = msub.Start;
                        if (last.DurationTotalMilliseconds > Configuration.Settings.General.SubtitleMaximumDisplayMilliseconds)
                        {
                            last.EndTime.TotalMilliseconds = last.StartTime.TotalMilliseconds + 3000;
                        }
                    }
                }

                if (pes?.PageCompositions != null && pes.PageCompositions.Any(p => p.Regions.Count > 0))
                {
                    subtitleImages.Add(pes);
                    subtitle.Paragraphs.Add(new Paragraph(string.Empty, msub.Start, msub.End));
                    subtitles.Add(new TransportStreamSubtitle { Pes = pes, StartMilliseconds = (ulong)msub.Start, EndMilliseconds = (ulong)msub.End });
                }
            }
            catch
            {
                // continue
            }
        }

        if (subtitleImages.Count == 0)
        {
            return new List<IBinaryParagraphWithPosition>();
        }

        for (var index = 0; index < subtitle.Paragraphs.Count; index++)
        {
            var p = subtitle.Paragraphs[index];
            if (p.DurationTotalMilliseconds < 200)
            {
                p.EndTime.TotalMilliseconds = p.StartTime.TotalMilliseconds + 3000;
            }

            var next = subtitle.GetParagraphOrDefault(index + 1);
            if (next != null && next.StartTime.TotalMilliseconds < p.EndTime.TotalMilliseconds)
            {
                p.EndTime.TotalMilliseconds = next.StartTime.TotalMilliseconds - Configuration.Settings.General.MinimumMillisecondsBetweenLines;
            }
        }

        return subtitles;
    }

    internal static List<VobSubMergedPack> LoadVobSubFromMatroska(MatroskaTrackInfo matroskaSubtitleInfo, MatroskaFile matroska, out Core.VobSub.Idx? idx)
    {
        return MatroskaImageSubtitleExtractor.ExtractVobSub(matroskaSubtitleInfo, matroska, out idx);
    }


    private List<BluRaySupParser.PcsData> LoadBluRaySupFromMatroska(MatroskaTrackInfo track, MatroskaFile matroska)
    {
        if (track.ContentEncodingType == 1)
        {
            return new List<BluRaySupParser.PcsData>();
        }

        return BluRaySupParser.ParseBluRaySupFromMatroska(track, matroska);
    }

    private async Task SaveCustomSubtitleFormat(BatchConvertItem item, CancellationToken cancellationToken)
    {
        if (item.Subtitle == null)
        {
            item.Status = string.Format(Se.Language.General.ErrorX, Se.Language.General.Error);
            return;
        }

        var customFormats = new List<CustomFormatItem>();
        foreach (var customFormat in Se.Settings.File.ExportCustomFormats)
        {
            customFormats.Add(new CustomFormatItem(customFormat));
        }

        var customFormatName = Se.Settings.Tools.BatchConvert.CustomTextFormatName;
        var selectedCustomFormat =
            customFormats.FirstOrDefault(f => f.Name == customFormatName)
            ?? customFormats.FirstOrDefault();
        if (selectedCustomFormat == null)
        {
            item.Status = string.Format(Se.Language.General.ErrorX, Se.Language.General.Error);
            return;
        }

        var paragraphs = item.Subtitle.Paragraphs;
        if (IsAssaOrSsa(item.Subtitle))
        {
            paragraphs = AdvancedSubStationAlpha.RemoveCommentBlocks(paragraphs);
        }

        var text = Nikse.SubtitleEdit.UiLogic.Export.CustomTextFormatter.GenerateCustomText(selectedCustomFormat.ToTemplate(), paragraphs, item.FileName, string.Empty);
        try
        {
            var path = MakeOutputFileName(item, selectedCustomFormat.GetDottedExtension());
            var encoding = EncodingHelper.ResolveEncoding(_config.TargetEncoding, item.FileName);
            await File.WriteAllTextAsync(path, text, encoding, cancellationToken);
            item.Status = Se.Language.General.Converted;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            item.Status = string.Format(Se.Language.General.ErrorX, exception.Message);
        }
    }

    /// <summary>
    /// True when the status is an "Error; {0}" value the save methods leave behind when they
    /// fail (they catch their own exceptions), with the message in <paramref name="message"/>.
    /// </summary>
    internal static bool TryGetErrorStatusMessage(string? status, out string message)
    {
        message = string.Empty;
        if (string.IsNullOrEmpty(status))
        {
            return false;
        }

        var format = Se.Language.General.ErrorX;
        var placeholder = format.IndexOf("{0}", StringComparison.Ordinal);
        if (placeholder < 0)
        {
            return false;
        }

        var prefix = format.Substring(0, placeholder);
        var suffix = format.Substring(placeholder + "{0}".Length);
        if (status.Length < prefix.Length + suffix.Length ||
            !status.StartsWith(prefix, StringComparison.Ordinal) ||
            !status.EndsWith(suffix, StringComparison.Ordinal))
        {
            return false;
        }

        message = status.Substring(prefix.Length, status.Length - prefix.Length - suffix.Length);
        return true;
    }

    /// <summary>
    /// True when the status is one of the "OCR: {0}%" progress values the OCR runners write. Used
    /// to tell our own progress apart from a terminal status a runner deliberately left behind, so
    /// clearing progress cannot swallow a "Cancelled" or an error. The format string is matched
    /// rather than hard-coded, since translations move the percent sign and the label.
    /// </summary>
    internal static bool IsOcrProgressStatus(string? status)
    {
        if (string.IsNullOrEmpty(status))
        {
            return false;
        }

        var format = Se.Language.General.OcrPercentX;
        var placeholder = format.IndexOf("{0}", StringComparison.Ordinal);
        if (placeholder < 0)
        {
            return false;
        }

        var prefix = format.AsSpan(0, placeholder);
        var suffix = format.AsSpan(placeholder + "{0}".Length);
        if (status.Length <= prefix.Length + suffix.Length ||
            !status.AsSpan().StartsWith(prefix, StringComparison.Ordinal) ||
            !status.AsSpan().EndsWith(suffix, StringComparison.Ordinal))
        {
            return false;
        }

        for (var i = prefix.Length; i < status.Length - suffix.Length; i++)
        {
            if (!char.IsAsciiDigit(status[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static async Task RunOcrTesseract(IOcrSubtitle imageSubtitles, BatchConvertItem item, Iso639Dash2LanguageCode? sourceLanguage, CancellationToken cancellationToken)
    {
        var tesseractOcr = new TesseractOcr(imageSubtitles);
        var language = string.IsNullOrEmpty(Se.Settings.Tools.BatchConvert.TesseractLanguage) ? "eng" : Se.Settings.Tools.BatchConvert.TesseractLanguage;
        language = BatchOcrLanguage.ForTesseract(sourceLanguage, language, Se.TesseractModelFolder);
        var engineMode = Se.Settings.Tools.BatchConvert.TesseractEngineMode;
        item.Subtitle = new Subtitle();
        for (var i = 0; i < imageSubtitles.Count; i++)
        {
            var pct = (i + 1) * 100 / imageSubtitles.Count;
            item.Status = string.Format(Se.Language.General.OcrPercentX, pct);
            var bitmap = imageSubtitles.GetBitmap(i);
            var text = await tesseractOcr.Ocr(bitmap, language, Se.TesseractModelFolder, cancellationToken, engineMode);
            var p = new Paragraph(text, imageSubtitles.GetStartTime(i).TotalMilliseconds, imageSubtitles.GetEndTime(i).TotalMilliseconds);
            item.Subtitle.Paragraphs.Add(p);

            if (cancellationToken.IsCancellationRequested)
            {
                item.Status = Se.Language.General.Cancelled;
                break;
            }
        }
    }

    /// <summary>
    /// VobSub colour isolation hands the OCR engine an opaque black-on-white bitmap. nOCR and
    /// BinaryOCR split letters on the transparency of the original, so for them the whole
    /// subpicture became one blob read as "*" - isolate only for the other engines.
    /// </summary>
    private static bool IsolateVobSubColors()
    {
        var engine = Se.Settings.Tools.BatchConvert.OcrEngine;
        return Se.Settings.Tools.BatchConvert.VobSubIsolateColors &&
               !engine.Equals("nOcr", StringComparison.OrdinalIgnoreCase) &&
               !engine.Equals("BinaryOcr", StringComparison.OrdinalIgnoreCase);
    }

    private void RunNOcr(IOcrSubtitle imageSubtitles, BatchConvertItem item, Iso639Dash2LanguageCode? sourceLanguage, CancellationToken cancellationToken)
    {
        var abbreviations = ItalicTextMerger.LoadAbbreviations(Se.DictionariesFolder, sourceLanguage?.TwoLetterCode);
        _lineHeightTracker = new OcrLineHeightTracker { FallbackMinLineHeight = item.Format == FormatBluRaySup ? 25 : 12 };
        _nOcrSpaceDetector = new NOcrSpaceDetector();
        var fileName = Path.Combine(Se.OcrFolder, Se.Settings.Ocr.NOcrDatabase + ".nocr");
        var nOcrDb = new NOcrDb(fileName);
        nOcrDb.SetLanguageHint(sourceLanguage?.TwoLetterCode);
        var totalCount = imageSubtitles.Count;
        var maxWrongPixels = Se.Settings.Ocr.NOcrMaxWrongPixels > 0 ? Se.Settings.Ocr.NOcrMaxWrongPixels : 25;

        // Optional BinaryOCR fallback for characters nOCR can't recognise. Falling back to
        // a wrong-but-recognised character beats an asterisk because the OCR fix-up tools
        // can still chew on it. The user picks the fallback DB in batch-convert settings;
        // empty / missing = no fallback.
        BinaryOcrDb? binaryOcrFallbackDb = null;
        BinaryOcrMatcher? binaryOcrFallbackMatcher = null;
        var fallbackName = Se.Settings.Tools.BatchConvert.NOcrBinaryOcrFallbackDatabase;
        if (!string.IsNullOrEmpty(fallbackName))
        {
            var fallbackPath = Path.Combine(Se.OcrFolder, fallbackName + BinaryOcrDb.Extension);
            if (File.Exists(fallbackPath))
            {
                binaryOcrFallbackDb = new BinaryOcrDb(fallbackPath, true);
                binaryOcrFallbackMatcher = new BinaryOcrMatcher();
            }
        }

        // Pre-flight: detect pixels-is-space from a sample of images. With "pixels are space"
        // set to auto (0) every image is measured on its own instead (NOcrSpaceDetector).
        var sampleSize = Math.Min(OcrPreflightSampleSize, totalCount);
        var pixelsAreSpace = Se.Settings.Ocr.NOcrPixelsAreSpace;
        if (sampleSize > 0 && pixelsAreSpace > 0)
        {
            item.Status = Se.Language.General.OcrDotDotDot;
            var detected = DetectPixelsIsSpace(imageSubtitles, sampleSize, cancellationToken);
            if (detected.HasValue)
            {
                pixelsAreSpace = detected.Value;
            }
        }

        if (cancellationToken.IsCancellationRequested)
        {
            item.Status = Se.Language.General.Cancelled;
            return;
        }

        item.Subtitle = new Subtitle();
        var results = new Paragraph[totalCount];
        var processedCount = 0;
        var lockObj = new Lock();

        Parallel.For(0, totalCount, new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = Environment.ProcessorCount
        }, i =>
        {
            results[i] = OcrSingleNOcrImage(imageSubtitles, i, nOcrDb, pixelsAreSpace, maxWrongPixels, binaryOcrFallbackDb, binaryOcrFallbackMatcher, abbreviations);

            lock (lockObj)
            {
                processedCount++;
                var pct = processedCount * 100 / totalCount;
                item.Status = string.Format(Se.Language.General.OcrPercentX, pct);
            }
        });

        if (cancellationToken.IsCancellationRequested)
        {
            item.Status = Se.Language.General.Cancelled;
            return;
        }

        foreach (var paragraph in results)
        {
            item.Subtitle.Paragraphs.Add(paragraph);
        }

        // Detect language from the pre-flight sample so downstream functions get the right code.
        if (sampleSize > 0)
        {
            var sampleSubtitle = new Subtitle();
            for (var i = 0; i < sampleSize; i++)
            {
                sampleSubtitle.Paragraphs.Add(results[i]);
            }

            var detectedLanguage = LanguageAutoDetect.AutoDetectGoogleLanguageOrNull(sampleSubtitle);
            if (!string.IsNullOrEmpty(detectedLanguage))
            {
                Language = detectedLanguage;
            }
        }
    }

    private Paragraph OcrSingleNOcrImage(IOcrSubtitle imageSubtitles, int i, NOcrDb nOcrDb, int pixelsAreSpace, int maxWrongPixels, BinaryOcrDb? binaryOcrFallbackDb, BinaryOcrMatcher? binaryOcrFallbackMatcher, IReadOnlySet<string>? abbreviations)
    {
        var bitmap = imageSubtitles.GetBitmap(i);
        var parentBitmap = new NikseBitmap2(bitmap);
        parentBitmap.MakeTwoColor(OcrTwoColorThreshold.Get(parentBitmap));
        parentBitmap.CropTop(0, new SKColor(0, 0, 0, 0));
        var isAutoSpace = pixelsAreSpace <= 0;
        var letters = NikseBitmapImageSplitter2.SplitBitmapToLettersNew(parentBitmap,
            isAutoSpace ? NOcrSpaceDetector.SplitPixelsAreSpace : pixelsAreSpace,
            false, true, _lineHeightTracker.GetMinLineHeight(), true, _lineHeightTracker.GetAverageLineHeight());
        _lineHeightTracker.Update(letters);
        if (isAutoSpace)
        {
            letters = _nOcrSpaceDetector.RemoveFalseSpaces(letters, out pixelsAreSpace);
        }

        var index = 0;
        var matches = new List<NOcrChar>();
        var maxErrorPercent = Se.Settings.Ocr.BinaryOcrMaxErrorPercent > 0 ? Se.Settings.Ocr.BinaryOcrMaxErrorPercent : 7.5;
        while (index < letters.Count)
        {
            var splitterItem = letters[index];
            if (splitterItem.NikseBitmap == null)
            {
                if (splitterItem.SpecialCharacter != null)
                {
                    matches.Add(new NOcrChar { Text = splitterItem.SpecialCharacter, ImageSplitterItem = splitterItem });
                }
            }
            else
            {
                var match = nOcrDb.GetMatch(parentBitmap, letters, splitterItem, splitterItem.Top, true, maxWrongPixels, lastDitch: true);
                if (match is { ExpandCount: > 0 })
                {
                    index += match.ExpandCount - 1;
                }

                if (match == null && binaryOcrFallbackDb != null && binaryOcrFallbackMatcher != null)
                {
                    var compare = binaryOcrFallbackMatcher.GetCompareMatch(splitterItem, out _, letters, index, binaryOcrFallbackDb, maxErrorPercent);
                    if (compare != null && !string.IsNullOrEmpty(compare.Text))
                    {
                        if (compare.ExpandCount > 0)
                        {
                            index += compare.ExpandCount - 1;
                        }

                        matches.Add(new NOcrChar
                        {
                            Text = compare.Text,
                            Italic = compare.Italic,
                            ExpandCount = compare.ExpandCount,
                            ImageSplitterItem = splitterItem,
                        });
                        index++;
                        continue;
                    }
                }

                if (match == null)
                {
                    matches.Add(new NOcrChar { Text = "*", ImageSplitterItem = splitterItem });
                }
                else
                {
                    matches.Add(new NOcrChar
                    {
                        Text = _nOcrCaseFixer.FixUppercaseLowercaseIssues(splitterItem, match),
                        Italic = match.Italic,
                        ExpandCount = match.ExpandCount,
                        ImageSplitterItem = splitterItem,
                    });
                }
            }

            index++;
        }

        matches = NOcrSpaceDetector.FixSpacingAfterRecognition(matches, pixelsAreSpace, letters);
        NOcrCaseFixer.FixUppercaseWords(matches);

        var text = ItalicTextMerger.MergeWithItalicTags(matches, abbreviations).Trim();
        return new Paragraph(text, imageSubtitles.GetStartTime(i).TotalMilliseconds, imageSubtitles.GetEndTime(i).TotalMilliseconds);
    }


    private const int OcrPreflightSampleSize = 50;

    private void RunBinaryOcr(IOcrSubtitle imageSubtitles, BatchConvertItem item, Iso639Dash2LanguageCode? sourceLanguage, CancellationToken cancellationToken)
    {
        var abbreviations = ItalicTextMerger.LoadAbbreviations(Se.DictionariesFolder, sourceLanguage?.TwoLetterCode);
        _lineHeightTracker = new OcrLineHeightTracker { FallbackMinLineHeight = item.Format == FormatBluRaySup ? 25 : 12 };
        var dbName = string.IsNullOrEmpty(Se.Settings.Tools.BatchConvert.BinaryOcrDatabase)
            ? "Latin"
            : Se.Settings.Tools.BatchConvert.BinaryOcrDatabase;
        var fileName = Path.Combine(Se.OcrFolder, dbName + BinaryOcrDb.Extension);
        if (!File.Exists(fileName))
        {
            item.Status = "BinaryOcr database not found: " + dbName;
            return;
        }

        _binaryOcrMatcher.IsLatinDb = dbName.Contains("Latin", StringComparison.OrdinalIgnoreCase);
        var maxErrorPercent = Se.Settings.Ocr.BinaryOcrMaxErrorPercent;
        var totalCount = imageSubtitles.Count;

        // Pre-flight: detect pixels-is-space from a sample of images.
        var sampleSize = Math.Min(OcrPreflightSampleSize, totalCount);
        var pixelsAreSpace = Se.Settings.Ocr.BinaryOcrPixelsAreSpace;
        if (sampleSize > 0)
        {
            item.Status = Se.Language.General.OcrDotDotDot;
            var detected = DetectPixelsIsSpace(imageSubtitles, sampleSize, cancellationToken);
            if (detected.HasValue)
            {
                pixelsAreSpace = detected.Value;
            }
        }

        if (cancellationToken.IsCancellationRequested)
        {
            item.Status = Se.Language.General.Cancelled;
            return;
        }

        // Optional nOCR fallback for characters BinaryOCR can't recognise. Falling back to
        // a wrong-but-recognised character beats an asterisk because the OCR fix-up tools
        // can still chew on it. The user picks the fallback DB in batch-convert settings;
        // empty / missing = no fallback. The DB is shared across worker threads (read-only
        // after construction).
        NOcrDb? nOcrFallbackDb = null;
        var nOcrMaxWrongPixels = Se.Settings.Ocr.NOcrMaxWrongPixels > 0 ? Se.Settings.Ocr.NOcrMaxWrongPixels : 25;
        var nOcrFallbackName = Se.Settings.Tools.BatchConvert.BinaryOcrNOcrFallbackDatabase;
        if (!string.IsNullOrEmpty(nOcrFallbackName))
        {
            var nOcrFallbackPath = Path.Combine(Se.OcrFolder, nOcrFallbackName + ".nocr");
            if (File.Exists(nOcrFallbackPath))
            {
                nOcrFallbackDb = new NOcrDb(nOcrFallbackPath);
            }
        }

        item.Subtitle = new Subtitle();
        var sharedBinaryOcrDb = new BinaryOcrDb(fileName, true);
        var results = RunBinaryOcrParallel(
            imageSubtitles,
            sharedBinaryOcrDb,
            pixelsAreSpace,
            maxErrorPercent,
            processedCount =>
            {
                var pct = processedCount * 100 / totalCount;
                item.Status = string.Format(Se.Language.General.OcrPercentX, pct);
            },
            cancellationToken,
            nOcrFallbackDb,
            nOcrMaxWrongPixels,
            abbreviations);

        if (cancellationToken.IsCancellationRequested)
        {
            item.Status = Se.Language.General.Cancelled;
            return;
        }

        foreach (var paragraph in results)
        {
            item.Subtitle.Paragraphs.Add(paragraph);
        }

        // Detect language from the pre-flight sample so downstream functions get the right code.
        if (sampleSize > 0)
        {
            var sampleSubtitle = new Subtitle();
            for (var i = 0; i < sampleSize; i++)
            {
                sampleSubtitle.Paragraphs.Add(results[i]);
            }

            var detectedLanguage = LanguageAutoDetect.AutoDetectGoogleLanguageOrNull(sampleSubtitle);
            if (!string.IsNullOrEmpty(detectedLanguage))
            {
                Language = detectedLanguage;
            }
        }
    }

    internal Paragraph[] RunBinaryOcrParallel(
        IOcrSubtitle imageSubtitles,
        BinaryOcrDb sharedBinaryOcrDb,
        int pixelsAreSpace,
        double maxErrorPercent,
        Action<int>? onProgress,
        CancellationToken cancellationToken,
        NOcrDb? nOcrFallbackDb = null,
        int nOcrMaxWrongPixels = 25,
        IReadOnlySet<string>? abbreviations = null)
    {
        var totalCount = imageSubtitles.Count;
        var results = new Paragraph[totalCount];
        var processedCount = 0;
        var lockObj = new Lock();

        Parallel.For(
            0,
            totalCount,
            new ParallelOptions
            {
                CancellationToken = cancellationToken,
                MaxDegreeOfParallelism = Environment.ProcessorCount
            },
            () => new BinaryOcrDb(sharedBinaryOcrDb),
            (i, _, threadDb) =>
            {
                results[i] = OcrSingleBinaryImage(imageSubtitles, i, threadDb, pixelsAreSpace, maxErrorPercent, nOcrFallbackDb, nOcrMaxWrongPixels, abbreviations);

                lock (lockObj)
                {
                    processedCount++;
                    onProgress?.Invoke(processedCount);
                }

                return threadDb;
            },
            _ => { });

        return results;
    }

    private Paragraph OcrSingleBinaryImage(IOcrSubtitle imageSubtitles, int i, BinaryOcrDb binaryOcrDb, int pixelsAreSpace, double maxErrorPercent, NOcrDb? nOcrFallbackDb, int nOcrMaxWrongPixels, IReadOnlySet<string>? abbreviations)
    {
        var bitmap = imageSubtitles.GetBitmap(i);
        var parentBitmap = new NikseBitmap2(bitmap);
        parentBitmap.MakeTwoColor(200);
        parentBitmap.CropTop(0, new SKColor(0, 0, 0, 0));
        var letters = NikseBitmapImageSplitter2.SplitBitmapToLettersNew(parentBitmap, pixelsAreSpace, false, true, _lineHeightTracker.GetMinLineHeight(), true, _lineHeightTracker.GetAverageLineHeight());
        _lineHeightTracker.Update(letters);
        var index = 0;
        var matches = new List<BinaryOcrMatcher.CompareMatch>();
        while (index < letters.Count)
        {
            var splitterItem = letters[index];
            if (splitterItem.NikseBitmap == null)
            {
                if (splitterItem.SpecialCharacter != null)
                {
                    matches.Add(new BinaryOcrMatcher.CompareMatch(splitterItem.SpecialCharacter, false, 0, nameof(splitterItem.SpecialCharacter)));
                }
            }
            else
            {
                var match = _binaryOcrMatcher.GetCompareMatch(splitterItem, out _, letters, index, binaryOcrDb, maxErrorPercent);
                if (match is { ExpandCount: > 0 })
                {
                    index += match.ExpandCount - 1;
                }

                if (match == null && nOcrFallbackDb != null)
                {
                    var nMatch = nOcrFallbackDb.GetMatch(parentBitmap, letters, splitterItem, splitterItem.Top, true, nOcrMaxWrongPixels, lastDitch: true);
                    if (nMatch != null)
                    {
                        if (nMatch.ExpandCount > 0)
                        {
                            index += nMatch.ExpandCount - 1;
                        }

                        var text = _nOcrCaseFixer.FixUppercaseLowercaseIssues(splitterItem, nMatch);
                        matches.Add(new BinaryOcrMatcher.CompareMatch(text, nMatch.Italic, nMatch.ExpandCount, nMatch.Text ?? string.Empty));
                        index++;
                        continue;
                    }
                }

                if (match == null)
                {
                    matches.Add(new BinaryOcrMatcher.CompareMatch("*", false, 0, null));
                }
                else
                {
                    matches.Add(new BinaryOcrMatcher.CompareMatch(match.Text, match.Italic, match.ExpandCount, match.Name));
                }
            }

            index++;
        }

        var text2 = ItalicTextMerger.MergeWithItalicTags(matches, abbreviations).Trim();
        return new Paragraph(text2, imageSubtitles.GetStartTime(i).TotalMilliseconds, imageSubtitles.GetEndTime(i).TotalMilliseconds);
    }

    private static int? DetectPixelsIsSpace(IOcrSubtitle imageSubtitles, int sampleSize, CancellationToken cancellationToken)
    {
        var lineHeightTracker = new OcrLineHeightTracker(); // static sweep, so track locally
        var gaps = new List<int>(1024);
        for (var i = 0; i < sampleSize; i++)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            var bitmap = imageSubtitles.GetBitmap(i);
            var parentBitmap = new NikseBitmap2(bitmap);
            parentBitmap.MakeTwoColor(200);
            parentBitmap.CropTop(0, new SKColor(0, 0, 0, 0));
            var letters = NikseBitmapImageSplitter2.SplitBitmapToLettersNew(parentBitmap, 1, false, true, lineHeightTracker.GetMinLineHeight(), true, lineHeightTracker.GetAverageLineHeight());
            lineHeightTracker.Update(letters);
            foreach (var l in letters)
            {
                if (l.NikseBitmap == null && l.SpecialCharacter == " " && l.SpacePixels > 0)
                {
                    gaps.Add(l.SpacePixels);
                }
            }
        }

        return ComputeOtsuPixelsIsSpace(gaps);
    }

    private static int? ComputeOtsuPixelsIsSpace(List<int> values)
    {
        // Minimum samples and bimodal range to trust the result; otherwise fall back to the configured default.
        if (values.Count < 20)
        {
            return null;
        }

        var max = values.Max();
        if (max < 4)
        {
            return null;
        }

        var hist = new int[max + 1];
        foreach (var v in values)
        {
            hist[v]++;
        }

        var total = values.Count;
        long sum = 0;
        for (var t = 0; t <= max; t++)
        {
            sum += (long)t * hist[t];
        }

        long sumB = 0;
        var wB = 0;
        var maxVar = 0.0;
        var threshold = 0;
        for (var t = 0; t <= max; t++)
        {
            wB += hist[t];
            if (wB == 0)
            {
                continue;
            }

            var wF = total - wB;
            if (wF == 0)
            {
                break;
            }

            sumB += (long)t * hist[t];
            var mB = (double)sumB / wB;
            var mF = (double)(sum - sumB) / wF;
            var between = (double)wB * wF * (mB - mF) * (mB - mF);
            if (between > maxVar)
            {
                maxVar = between;
                threshold = t;
            }
        }

        // Otsu groups values 0..t into the inter-letter class; the smallest gap classified as
        // a word space is t + 1, which is the value the splitter expects in xOrMorePixelsMakesSpace.
        var result = threshold + 1;
        if (result < 4 || result > 30)
        {
            return null;
        }

        return result;
    }

    private readonly Lock _paddleLock = new Lock();

    /// <inheritdoc cref="RunOllamaOcr"/>
    private async Task<bool> RunPaddleOcr(IOcrSubtitle imageSubtitles, BatchConvertItem item, Iso639Dash2LanguageCode? sourceLanguage, CancellationToken cancellationToken)
    {
        var numberOfImages = imageSubtitles.Count;
        var ocrEngine = new PaddleOcr();
        var language = string.IsNullOrEmpty(Se.Settings.Tools.BatchConvert.PaddleLanguage) ? "en" : Se.Settings.Tools.BatchConvert.PaddleLanguage;
        language = BatchOcrLanguage.ForTwoLetterEngine(sourceLanguage, language, PaddleOcr.GetLanguages().Select(p => p.Code));
        var mode = Se.Settings.Ocr.PaddleOcrMode;
        var ocrCount = 0;
        item.Subtitle = new Subtitle();

        var batchImages = new List<PaddleOcrBatchInput>(numberOfImages);
        item.Status = Se.Language.Ocr.PreparingOcr;
        for (var i = 0; i < imageSubtitles.Count; i++)
        {
            batchImages.Add(new PaddleOcrBatchInput
            {
                Bitmap = imageSubtitles.GetBitmap(i),
                Index = i,
                Text = $"{i + 1} / {numberOfImages}: {imageSubtitles.GetStartTime(i)} - {imageSubtitles.GetEndTime(i)}"
            });

            if (cancellationToken.IsCancellationRequested)
            {
                return false;
            }
        }

        // Paddle OCR hands results back as they finish, and the engine's worker pool does not
        // finish them in order. Appending on arrival scrambled the subtitle (#14723), so the
        // cues are created up front and each result fills its own slot; whatever never comes
        // back is dropped below rather than left behind as a blank cue.
        var filled = new bool[numberOfImages];
        var trimmed = false;
        for (var i = 0; i < numberOfImages; i++)
        {
            item.Subtitle.Paragraphs.Add(new Paragraph(
                string.Empty,
                imageSubtitles.GetStartTime(i).TotalMilliseconds,
                imageSubtitles.GetEndTime(i).TotalMilliseconds));
        }

        var ocrProgress = new Progress<PaddleOcrBatchProgress>(p =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            lock (_paddleLock)
            {
                // Progress is posted, so a straggler can still be delivered after the unfilled
                // cues have been dropped - by then the indexes no longer line up.
                if (trimmed)
                {
                    return;
                }

                ocrCount++;
                var number = p.Index;
                var percentage = numberOfImages > 0 ? ocrCount * 100 / numberOfImages : 0;
                item.Status = string.Format(Se.Language.General.OcrPercentX, percentage);

                if (number >= 0 && number < numberOfImages)
                {
                    item.Subtitle.Paragraphs[number].Text = p.Text;
                    filled[number] = true;
                }
            }
        });

        item.Status = Se.Language.General.OcrDotDotDot;
        var cancelled = false;
        try
        {
            await ocrEngine.OcrBatch(OcrEngineType.PaddleOcrStandalone, batchImages, language, mode, ocrProgress, cancellationToken);

            var checkCount = 0;
            while (ocrCount < numberOfImages && checkCount < 100)
            {
                await Task.Delay(100);
                checkCount++;
            }
        }
        catch (OperationCanceledException)
        {
            // Still trim below, so a cancelled run leaves the lines it did OCR rather than a
            // subtitle padded out with empty cues.
            cancelled = true;
        }

        lock (_paddleLock)
        {
            trimmed = true;
            for (var i = numberOfImages - 1; i >= 0; i--)
            {
                if (!filled[i])
                {
                    item.Subtitle.Paragraphs.RemoveAt(i);
                }
            }
        }

        if (cancelled || cancellationToken.IsCancellationRequested)
        {
            item.Status = Se.Language.General.Cancelled;
            return false;
        }

        // Nothing came back at all - the engine failed to start, crashed, or produced no
        // result files. Saving now would write a file with zero cues and report "Converted",
        // so stop here and leave the reason on the row instead (#14723).
        if (item.Subtitle.Paragraphs.Count == 0 && numberOfImages > 0)
        {
            // Error is the captured stderr, which can be tens of kilobytes of Paddle chatter.
            // The last line is the one that carries the reason, and a status cell fits nothing more.
            var reason = ocrEngine.Error
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .LastOrDefault() ?? "PaddleOCR returned no results";
            item.Status = string.Format(Se.Language.General.ErrorX, reason);
            return false;
        }

        return true;
    }
    
    /// <returns>
    /// True when the item should continue through convert functions and save; false when the
    /// runner already set a terminal status (not downloaded, startup failure, cancelled, every
    /// line blank) that the save path must not overwrite.
    /// </returns>
    private async Task<bool> RunOllamaOcr(IOcrSubtitle imageSubtitles, BatchConvertItem item, Iso639Dash2LanguageCode? sourceLanguage, CancellationToken cancellationToken)
    {
        using var ollamaOcr = new OllamaOcr();
        var url = Se.Settings.Ocr.OllamaUrl;
        var model = Se.Settings.Ocr.OllamaModel;
        var language = BatchOcrLanguage.ForLanguageNameEngine(sourceLanguage, Se.Settings.Ocr.OllamaLanguage);
        item.Subtitle = new Subtitle();
        var cancelled = false;
        for (var i = 0; i < imageSubtitles.Count; i++)
        {
            var pct = (i + 1) * 100 / imageSubtitles.Count;
            item.Status = string.Format(Se.Language.General.OcrPercentX, pct);
            var bitmap = imageSubtitles.GetBitmap(i);
            var text = await ollamaOcr.Ocr(bitmap, url, model, language, cancellationToken);
            var p = new Paragraph(text, imageSubtitles.GetStartTime(i).TotalMilliseconds, imageSubtitles.GetEndTime(i).TotalMilliseconds);
            item.Subtitle.Paragraphs.Add(p);

            if (cancellationToken.IsCancellationRequested)
            {
                item.Status = Se.Language.General.Cancelled;
                cancelled = true;
                break;
            }
        }

        // If every line came back blank, the configured Ollama model probably doesn't
        // support vision/OCR (#10766). Flag the file so the user notices instead of
        // ending up with a silently-empty subtitle. We don't bail mid-run because Ollama
        // can be slow and the picker already filters to vision-capable models by default.
        if (!cancelled && item.Subtitle.Paragraphs.Count > 0 &&
            item.Subtitle.Paragraphs.All(p => string.IsNullOrWhiteSpace(p.Text)))
        {
            item.Status = Se.Language.Ocr.OllamaModelLikelyWrong;
            return false;
        }

        return !cancelled;
    }

    /// <inheritdoc cref="RunOllamaOcr"/>
    public bool UsedLocalLlamaCppOcr { get; private set; }

    private async Task<bool> RunLlamaCppOcr(IOcrSubtitle imageSubtitles, BatchConvertItem item, Iso639Dash2LanguageCode? sourceLanguage, CancellationToken cancellationToken)
    {
        // The user's own llama-server, set up in the OCR window's llama.cpp settings (#15854).
        if (Se.Settings.Ocr.LlamaCppUseRemoteServer)
        {
            var remoteUrl = (Se.Settings.Ocr.LlamaCppUrl ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(remoteUrl))
            {
                item.Status = string.Format(Se.Language.General.XRequiresAValidUrl, Se.Language.Ocr.LlamaCppOcr);
                return false;
            }

            return await RunLlamaCppOcrPages(imageSubtitles, item, sourceLanguage, LlamaCppOcr.CompleteRemoteUrl(remoteUrl), null, cancellationToken);
        }

        // Curated or self-supplied OCR model from settings (picked in batch convert settings /
        // the OCR window). The batch run never downloads - the settings dialog prompts for that on OK.
        var ocrModels = LlamaCppServerManager.GetAllOcrModels();
        var model = ocrModels.FirstOrDefault(m => m.FileName == Se.Settings.Ocr.LlamaCppOcrModel)
                    ?? ocrModels.FirstOrDefault(LlamaCppServerManager.IsModelInstalled);
        if (model == null || !LlamaCppServerManager.IsEngineInstalled() || !LlamaCppServerManager.IsModelInstalled(model))
        {
            item.Status = Se.Language.Ocr.LlamaCppNotDownloaded;
            return false;
        }

        try
        {
            // Set before the await: starting the server is itself the slow part a user cancels
            // out of, and the shutdown has to know this run owns it by then (#13865).
            UsedLocalLlamaCppOcr = true;

            // Reused across items/files in the same batch run; killed at app exit.
            await LlamaCppServerManager.EnsureServerRunningAsync(model, cancellationToken);
        }
        catch (Exception ex)
        {
            item.Status = string.Format(Se.Language.General.ErrorX, ex.Message);
            return false;
        }

        return await RunLlamaCppOcrPages(imageSubtitles, item, sourceLanguage, LlamaCppServerManager.ApiUrl, model, cancellationToken);
    }

    // A null model means a remote server: its model is unknown, so the generic prompt applies.
    private async Task<bool> RunLlamaCppOcrPages(IOcrSubtitle imageSubtitles, BatchConvertItem item, Iso639Dash2LanguageCode? sourceLanguage,
        string url, LlamaCppModel? model, CancellationToken cancellationToken)
    {
        using var engine = new LlamaCppOcr(Se.Settings.Ocr.LlamaCppOcrTimeoutMinutes);
        var modelName = model == null ? string.Empty : Path.GetFileNameWithoutExtension(model.FileName);
        var language = BatchOcrLanguage.ForLanguageNameEngine(sourceLanguage, Se.Settings.Ocr.OllamaLanguage);
        var prompt = LlamaCppServerManager.ResolveOcrPrompt(model, Se.Settings.Ocr.LlamaCppOcrPrompt);
        item.Subtitle = new Subtitle();
        var cancelled = false;
        for (var i = 0; i < imageSubtitles.Count; i++)
        {
            var pct = (i + 1) * 100 / imageSubtitles.Count;
            item.Status = string.Format(Se.Language.General.OcrPercentX, pct);
            var bitmap = imageSubtitles.GetBitmap(i);
            var text = await engine.Ocr(bitmap, url, modelName, language, prompt, cancellationToken);
            var p = new Paragraph(text, imageSubtitles.GetStartTime(i).TotalMilliseconds, imageSubtitles.GetEndTime(i).TotalMilliseconds);
            item.Subtitle.Paragraphs.Add(p);

            if (cancellationToken.IsCancellationRequested)
            {
                item.Status = Se.Language.General.Cancelled;
                cancelled = true;
                break;
            }
        }

        // Every line blank means the server/model setup is broken (e.g. served without its
        // vision projector) - flag the file so the user notices instead of ending up with a
        // silently-empty subtitle.
        if (!cancelled && item.Subtitle.Paragraphs.Count > 0 &&
            item.Subtitle.Paragraphs.All(p => string.IsNullOrWhiteSpace(p.Text)))
        {
            item.Status = Se.Language.Ocr.LlamaCppReturnedNoText;
            return false;
        }

        return !cancelled;
    }

    /// <inheritdoc cref="RunOllamaOcr"/>
    private async Task<bool> RunCrispEmbedOcr(IOcrSubtitle imageSubtitles, BatchConvertItem item, CancellationToken cancellationToken)
    {
        // Backend/model picked in batch convert settings (shared with the OCR window). The batch
        // run never downloads - the settings dialog prompts for that on OK.
        var backend = CrispEmbedEngine.GetBackends().FirstOrDefault(b => b.Name == Se.Settings.Ocr.CrispEmbedBackend);
        var model = backend?.Models.FirstOrDefault(m => m.Name == Se.Settings.Ocr.CrispEmbedModel)
                    ?? backend?.Models.FirstOrDefault(m => backend.IsModelInstalled(m));
        if (backend == null || model == null || !CrispEmbedEngine.IsEngineInstalled() || !backend.IsModelInstalled(model))
        {
            item.Status = Se.Language.Ocr.CrispEmbedNotDownloaded;
            return false;
        }

        using var engine = new CrispEmbedOcr(Se.Settings.Ocr.CrispEmbedOcrTimeoutMinutes);

        // PP-OCRv6 is a detector+recognizer pair driven through the CLI; the VLM backends load
        // once into crispembed-server per file - see CrispEmbedOcr.
        item.Status = Se.Language.General.OcrDotDotDot;
        bool started;
        try
        {
            started = backend.UsesTextDetector
                ? engine.StartCliPipeline(
                    CrispEmbedEngine.GetCliExecutable(),
                    backend.GetModelPath(model),
                    backend.GetDetectorPath(model))
                : await engine.StartServerAsync(
                    CrispEmbedEngine.GetServerExecutable(),
                    backend.GetModelPath(model),
                    cancellationToken);
        }
        catch (OperationCanceledException)
        {
            item.Status = Se.Language.General.Cancelled;
            return false;
        }

        if (!started)
        {
            item.Status = string.Format(Se.Language.General.ErrorX, engine.Error);
            return false;
        }

        item.Subtitle = new Subtitle();
        var cancelled = false;
        for (var i = 0; i < imageSubtitles.Count; i++)
        {
            var pct = (i + 1) * 100 / imageSubtitles.Count;
            item.Status = string.Format(Se.Language.General.OcrPercentX, pct);
            var bitmap = imageSubtitles.GetBitmap(i);

            string text;
            try
            {
                text = await engine.Ocr(bitmap, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                item.Status = Se.Language.General.Cancelled;
                return false;
            }

            var p = new Paragraph(text, imageSubtitles.GetStartTime(i).TotalMilliseconds, imageSubtitles.GetEndTime(i).TotalMilliseconds);
            item.Subtitle.Paragraphs.Add(p);

            if (cancellationToken.IsCancellationRequested)
            {
                item.Status = Se.Language.General.Cancelled;
                cancelled = true;
                break;
            }
        }

        // Every line blank means the engine/model setup is broken - flag the file so the user
        // notices instead of ending up with a silently-empty subtitle.
        if (!cancelled && item.Subtitle.Paragraphs.Count > 0 &&
            item.Subtitle.Paragraphs.All(p => string.IsNullOrWhiteSpace(p.Text)))
        {
            item.Status = Se.Language.Ocr.CrispEmbedReturnedNoText;
            return false;
        }

        return !cancelled;
    }

    /// <summary>
    /// Runs the file through macOS's Vision recognizer. The one OCR engine here with nothing to
    /// check first - no install, no model, no server, no API key - so unlike its siblings there
    /// is no "not downloaded" status it can end on, and no async at all: Vision is synchronous
    /// in-process work.
    /// </summary>
    /// <returns>False when the run was cancelled or every line came back blank, in which case a
    /// terminal status is already set on the item.</returns>
    private bool RunAppleVisionOcr(IOcrSubtitle imageSubtitles, BatchConvertItem item, Iso639Dash2LanguageCode? sourceLanguage, CancellationToken cancellationToken)
    {
        var languageCode = BatchOcrLanguage.ForBcp47Engine(sourceLanguage, Se.Settings.Tools.BatchConvert.AppleVisionLanguage, AppleVisionOcr.GetLanguages().Select(p => p.Code));

        item.Status = Se.Language.General.OcrDotDotDot;
        item.Subtitle = new Subtitle();
        var cancelled = false;
        for (var i = 0; i < imageSubtitles.Count; i++)
        {
            var pct = (i + 1) * 100 / imageSubtitles.Count;
            item.Status = string.Format(Se.Language.General.OcrPercentX, pct);

            string text;
            try
            {
                text = AppleVisionOcr.Ocr(imageSubtitles.GetBitmap(i), languageCode, fast: false, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                item.Status = Se.Language.General.Cancelled;
                return false;
            }

            item.Subtitle.Paragraphs.Add(new Paragraph(text,
                imageSubtitles.GetStartTime(i).TotalMilliseconds,
                imageSubtitles.GetEndTime(i).TotalMilliseconds));

            if (cancellationToken.IsCancellationRequested)
            {
                item.Status = Se.Language.General.Cancelled;
                cancelled = true;
                break;
            }
        }

        // Every line blank is worth flagging rather than saving an empty subtitle - with this
        // engine it usually means the chosen language does not match the file.
        if (!cancelled && item.Subtitle.Paragraphs.Count > 0 &&
            item.Subtitle.Paragraphs.All(p => string.IsNullOrWhiteSpace(p.Text)))
        {
            item.Status = Se.Language.Ocr.AppleVisionReturnedNoText;
            return false;
        }

        return !cancelled;
    }

    /// <summary>
    /// Applies the "Adjust image brightness/alpha/color" function to a source image
    /// before export. Returns the input untouched when the function is off.
    /// </summary>
    private SKBitmap ApplyImageAdjustments(SKBitmap bitmap)
    {
        var settings = _config.AdjustImageColors;
        if (!settings.IsActive)
        {
            return bitmap;
        }

        var result = bitmap;

        if (settings.AdjustBrightness)
        {
            var old = result;
            result = Logic.Media.SubtitleImageAdjuster.AdjustBrightness(old, (float)settings.Brightness, (float)settings.Contrast, (float)(settings.Gamma / 100.0));
            if (!ReferenceEquals(old, bitmap))
            {
                old.Dispose();
            }
        }

        if (settings.AdjustAlpha)
        {
            var old = result;
            result = Logic.Media.SubtitleImageAdjuster.AdjustAlpha(old, (float)settings.AlphaAdjustment, (byte)Math.Clamp(settings.TransparencyThreshold, 0, 255));
            if (!ReferenceEquals(old, bitmap))
            {
                old.Dispose();
            }
        }

        if (settings.AdjustColor)
        {
            var old = result;
            result = Logic.Media.SubtitleImageAdjuster.Colorize(old, settings.ColorValue.R, settings.ColorValue.G, settings.ColorValue.B);
            if (!ReferenceEquals(old, bitmap))
            {
                old.Dispose();
            }
        }

        return result;
    }

    private void WriteToImageBasedFormat(BatchConvertItem item, IOcrSubtitle? imageSubtitle, CancellationToken cancellationToken)
    {
        if (imageSubtitle == null)
        {
            item.Status = string.Format(Se.Language.General.ErrorX, Se.Language.General.Error);
            return;
        }

        var profile = GetExportImagesProfile();

        // D-Cinema has no packed 3D frame to draw into - its handlers write the depth as the Z-position.
        var mode3D = _config.TargetFormatName is FormatDCinemaInterop or FormatDCinemaSmpte2014
            ? Export3DMode.None
            : profile.Mode3D;
        var plane3D = mode3D == Export3DMode.None ? null : LoadPlane3D(item.FileName);

        var imageParameters = new List<ImageParameter>();
        for (var i = 0; i < imageSubtitle.Count; i++)
        {
            var param = new ImageParameter
            {
                Alignment = ExportAlignment.BottomCenter,
                ContentAlignment = ExportContentAlignment.Center,
                PaddingLeftRight = 0,
                PaddingTopBottom = 0,
                Index = i,
                Text = string.Empty,
                StartTime = imageSubtitle.GetStartTime(i),
                EndTime = imageSubtitle.GetEndTime(i),
                // The source knows which cues are forced - carry it through so a forced
                // Blu-ray/PGS track stays forced in the exported sup/BDN XML.
                IsForced = imageSubtitle.GetIsForced(i),
                FontColor = SKColors.White,
                FontName = "Arial",
                FontSize = 24,
                IsBold = false,
                OutlineColor = SKColors.Black,
                OutlineWidth = 2,
                ShadowColor = SKColors.Black,
                ShadowWidth = 2,
                BackgroundColor = SKColors.Transparent,
                BackgroundCornerRadius = 0,
                // Several IOcrSubtitle sources report "unknown" as -1 x -1 (DivX/XSUB, MP4
                // VobSub, WebVTT images, BDN...). Passing that straight through made every
                // exported event land at a large negative X/Y, so fall back to the profile's
                // resolution the way the text-rendering path does.
                ScreenWidth = imageSubtitle.GetScreenSize(i).Width > 0
                    ? imageSubtitle.GetScreenSize(i).Width
                    : profile.ScreenWidth,
                ScreenHeight = imageSubtitle.GetScreenSize(i).Height > 0
                    ? imageSubtitle.GetScreenSize(i).Height
                    : profile.ScreenHeight,
                BottomTopMargin = 0,
                LeftRightMargin = 0,
                Bitmap = ApplyImageAdjustments(imageSubtitle.GetBitmap(i)),
                // The export handlers read these off the parameters: FCP/BDN take their
                // timecode frame rate from here (falling back to a 25/23.976 default), and
                // FCP/Blu-ray render onto a frame-sized canvas when full frame is on.
                FramesPerSecond = profile.FramesPerSecond,
                IsFullFrame = profile.IsFullFrame,
                FullFrameBackgroundColor = profile.FullFrameBackgroundColor.FromHexToColor().ToSKColor(),
                HdrWhiteNits = profile.IsHdrPalette ? profile.HdrWhiteNits : 0,
                Mode3D = mode3D,
                Depth3D = profile.Depth3D,
                Plane3D = plane3D,
            };
            // Text rendered from the export-images profile: the colors it was drawn with, not
            // white/black. VobSub builds its 4-color palette from these, so with white/black a
            // red or blue text was quantized to the black outline color (#15942). "{\fad(..)}"
            // was parsed into fade keyframes when it was rendered - Blu-ray sup writes them as
            // palette updates, the same as the main window's export. Also the alignment from
            // "{\an8}" & co.: D-Cinema writes it as Valign/Halign and has no use for the override
            // position the other handlers place the image with, so top lines ended up at the bottom.
            if (imageSubtitle is OcrSubtitleImageParameter textImages &&
                textImages.GetImageParameter(i) is { } rendered)
            {
                param.FontColor = rendered.FontColor;
                param.OutlineColor = rendered.OutlineColor;
                param.FadeKeyframes = rendered.FadeKeyframes;
                param.Alignment = rendered.Alignment;
            }

            var position = imageSubtitle.GetPosition(i);
            if (imageSubtitle is OcrSubtitleTransportStream)
            {
                // DVB tracks honour the Transport Stream output settings: rescale to a chosen
                // video size and/or re-anchor X/Y (SE4's "TS settings...").
                TransportStreamExportOverride.Apply(param, position, Se.Settings.Tools.BatchConvert.GetTransportStreamExportSettings());
            }
            else if (position.X >= 0 && position.Y >= 0)
            {
                param.OverridePosition = position;
            }

            // Here rather than where text is rendered, so image → image converts get 3D too. The
            // flat bitmap may belong to the source subtitle, so it is left alone.
            Stereo3DImage.Apply(param, disposeSource: false);

            imageParameters.Add(param);

            if (cancellationToken.IsCancellationRequested)
            {
                item.Status = Se.Language.General.Cancelled;
                break;
            }
        }

        IExportHandler? exportHandler = null;
        string extension = string.Empty;
        if (_config.TargetFormatName == FormatBluRaySup)
        {
            exportHandler = new ExportHandlerBluRaySup();
            extension = ".sup";
        }

        if (_config.TargetFormatName == FormatBdnXml)
        {
            exportHandler = new ExportHandlerBdnXml();
            extension = string.Empty; // folder
        }

        if (_config.TargetFormatName == FormatBdnXml8Bit)
        {
            exportHandler = new ExportHandlerBdnXml(true);
            extension = string.Empty; // folder
        }

        if (_config.TargetFormatName == FormatVobSub)
        {
            exportHandler = new ExportHandlerVobSub
            {
                Language = DvdSubtitleLanguage.GetLanguageOrNull(item.LanguageCode) ?? DvdSubtitleLanguage.English,
            };
            extension = ".sub";
        }

        if (_config.TargetFormatName == FormatImagesWithTimeCodesInFileName)
        {
            exportHandler = new ExportHandlerImagesWithTimeCode();
            extension = string.Empty; // folder
        }

        if (_config.TargetFormatName == FormatDostImage)
        {
            exportHandler = new ExportHandlerDost();
            extension = string.Empty; // folder
        }

        if (_config.TargetFormatName == FormatFcpImage)
        {
            exportHandler = new ExportHandlerFcp();
            extension = string.Empty; // folder
        }

        if (_config.TargetFormatName == FormatDCinemaInterop)
        {
            exportHandler = new ExportHandlerDCinemaInteropPng();
            extension = string.Empty; // folder
        }

        if (_config.TargetFormatName == FormatDCinemaSmpte2014)
        {
            exportHandler = new ExportHandlerDCinemaSmpte2014Png();
            extension = string.Empty; // folder
        }

        if (exportHandler == null || imageParameters.Count == 0)
        {
            item.Status = string.Format(Se.Language.General.ErrorX, Se.Language.General.Error);
            return;
        }

        // Written in time order, not in the order of the lines: an ASSA script is often grouped
        // by what the author worked on, and a Blu-ray sup written in that order jumps back in
        // time - a decoder drops what comes after the timeline has passed it (issue #16714).
        // OrderBy is stable, so lines starting together keep their order. The index is the
        // position in the file: the Blu-ray composition numbers count up with it.
        imageParameters = imageParameters.OrderBy(p => p.StartTime).ToList();
        for (var i = 0; i < imageParameters.Count; i++)
        {
            imageParameters[i].Index = i;
        }

        var path = MakeOutputFileName(item, extension);
        exportHandler.WriteHeader(path, imageParameters[0]);
        for (var i = 0; i < imageParameters.Count; i++)
        {
            exportHandler.CreateParagraph(imageParameters[i]);
            exportHandler.WriteParagraph(imageParameters[i]);
        }

        exportHandler.WriteFooter();
        item.Status = Se.Language.General.Converted;
    }

    /// <summary>
    /// The footer (embedded fonts etc.) to write when the header template replaces the source's
    /// header. Replacing it outright used to strip a source .ass file's embedded fonts; with
    /// "keep source embedded fonts" the source footer is kept, and the template's fonts are added
    /// first so the template wins when both have a font file with the same name.
    /// </summary>
    internal static string MakeAssaFooter(string? templateFooter, string? sourceFooter, bool keepSourceEmbeddedFonts)
    {
        if (!keepSourceEmbeddedFonts || string.IsNullOrWhiteSpace(sourceFooter))
        {
            return templateFooter ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(templateFooter))
        {
            return sourceFooter;
        }

        var footer = templateFooter;
        foreach (var (fileName, bytes) in AssaFontEmbedder.GetEmbeddedFonts(sourceFooter))
        {
            footer = AssaFontEmbedder.AddFontToFooter(footer, fileName, bytes);
        }

        return footer;
    }

    private async Task SaveSubtitleFormat(BatchConvertItem item, SubtitleFormat targetFormat, CancellationToken cancellationToken)
    {
        try
        {
            var s = new Subtitle(item.Subtitle);

            if (s.OriginalFormat != null && s.OriginalFormat.Name != targetFormat.Name)
            {
                s.OriginalFormat.RemoveNativeFormatting(s, targetFormat);
            }

            if (targetFormat.Name == AdvancedSubStationAlpha.NameOfFormat)
            {
                // "Merge translation with original" made its own two styles - the template would drop them
                if (!IsMergeTranslationWithOriginalActive &&
                    (!_config.AssaUseSourceStylesIfPossible || s.OriginalFormat?.Name != AdvancedSubStationAlpha.NameOfFormat))
                {
                    if (!string.IsNullOrEmpty(_config.AssaHeader))
                    {
                        s.Header = _config.AssaHeader;
                        s.Footer = MakeAssaFooter(_config.AssaFooter, s.Footer, _config.AssaKeepSourceEmbeddedFonts);
                    }
                }

                // After the header/footer template above, so fonts are collected from the
                // styles that are actually written and the embedding is not overwritten.
                if (_config.AssaEmbedFonts.IsActive)
                {
                    AssaFontEmbedder.EmbedUsedFonts(s, cancellationToken, _fontFilesCache, _config.AssaEmbedFonts.TrimFonts);
                }
            }

            // Batch inputs are independent of the editor's SMPTE clock. The format list
            // shares instances with the editor, so only set BatchMode on fresh writers.
            targetFormat = targetFormat switch
            {
                WebVTT => new WebVTT { BatchMode = true },
                WebVTTFileWithLineNumber => new WebVTTFileWithLineNumber { BatchMode = true },
                _ => targetFormat,
            };

            var converted = ToTextWithFreshDCinemaIdentity(targetFormat, s, Path.GetFileNameWithoutExtension(item.FileName));
            if (_config.ForceCrLf)
            {
                converted = EncodingHelper.ForceCrLf(converted);
            }

            var path = MakeOutputFileName(item, targetFormat.Extension);
            var encoding = EncodingHelper.ResolveEncoding(_config.TargetEncoding, item.FileName);
            await File.WriteAllTextAsync(path, converted, encoding, cancellationToken);
            item.Status = Se.Language.General.Converted;
        }
        catch (Exception exception)
        {
            item.Status = string.Format(Se.Language.General.ErrorX, exception.Message);
        }
    }

    internal static bool IsDCinemaTextFormat(SubtitleFormat? format) =>
        format is DCinemaInterop or DCinemaSmpte2007 or DCinemaSmpte2010 or DCinemaSmpte2014;

    /// <summary>
    /// D-Cinema formats write the global current movie title/subtitle id and only fill them when
    /// empty, so every file in a batch got the first file's title and the same UUID. Each output
    /// gets a new id, and the title comes from the file name unless the source was D-Cinema (its
    /// loaded title is kept). The previous values are restored afterwards so the main window's
    /// D-Cinema properties are not changed by a batch run.
    /// </summary>
    internal static string ToTextWithFreshDCinemaIdentity(SubtitleFormat targetFormat, Subtitle subtitle, string title)
    {
        if (!IsDCinemaTextFormat(targetFormat))
        {
            return targetFormat.ToText(subtitle, title);
        }

        var ss = Configuration.Settings.SubtitleSettings;
        var oldId = ss.CurrentDCinemaSubtitleId;
        var oldTitle = ss.CurrentDCinemaMovieTitle;
        try
        {
            ss.CurrentDCinemaSubtitleId = "urn:uuid:" + Guid.NewGuid();
            if (!IsDCinemaTextFormat(subtitle.OriginalFormat))
            {
                ss.CurrentDCinemaMovieTitle = string.Empty;
            }

            return targetFormat.ToText(subtitle, title);
        }
        finally
        {
            ss.CurrentDCinemaSubtitleId = oldId;
            ss.CurrentDCinemaMovieTitle = oldTitle;
        }
    }

    /// <summary>
    /// Cavena890.Save reads its header fields from the global libse settings, which the main
    /// window's Export Cavena 890 fills for the file it exports - so batch convert used to write
    /// that file's title, translator and start time into every file. Apply batch convert's own
    /// Cavena settings for the save and restore the main window's afterwards.
    /// </summary>
    private void SaveCavena890(BatchConvertItem item, IBinaryPersistableSubtitle format, SubtitleFormat f, CancellationToken cancellationToken)
    {
        var ss = Configuration.Settings.SubtitleSettings;
        var oldTitle = ss.CurrentCavena89Title;
        var oldOriginalTitle = ss.CurrentCavena890riginalTitle;
        var oldTranslator = ss.CurrentCavena890Translator;
        var oldComment = ss.CurrentCavena89Comment;
        var oldStartOfMessage = ss.Cavena890StartOfMessage;
        try
        {
            ss.CurrentCavena89Title = _config.Cavena890TranslatedTitle ?? string.Empty; // empty = file name
            ss.CurrentCavena890riginalTitle = _config.Cavena890OriginalTitle ?? string.Empty;
            ss.CurrentCavena890Translator = _config.Cavena890Translator ?? string.Empty;
            ss.CurrentCavena89Comment = _config.Cavena890Comment ?? string.Empty;
            ss.Cavena890StartOfMessage = string.IsNullOrEmpty(_config.Cavena890StartOfMessage)
                ? "10:00:00:00"
                : _config.Cavena890StartOfMessage;
            SaveSubtitleFormat(item, format, f, cancellationToken);
        }
        finally
        {
            ss.CurrentCavena89Title = oldTitle;
            ss.CurrentCavena890riginalTitle = oldOriginalTitle;
            ss.CurrentCavena890Translator = oldTranslator;
            ss.CurrentCavena89Comment = oldComment;
            ss.Cavena890StartOfMessage = oldStartOfMessage;
        }
    }

    private void SaveSubtitleFormat(BatchConvertItem item, IBinaryPersistableSubtitle format, SubtitleFormat f, CancellationToken cancellationToken)
    {
        try
        {
            if (item.Subtitle != null && item.Subtitle.OriginalFormat != null && item.Subtitle.OriginalFormat.Name != f.Name)
            {
                item.Subtitle.OriginalFormat.RemoveNativeFormatting(item.Subtitle, f);
            }

            var path = MakeOutputFileName(item, f.Extension);
            using var fileStream = new FileStream(path, FileMode.Create, FileAccess.Write);
            format.Save(path, fileStream, item.Subtitle, true);
            item.Status = Se.Language.General.Converted;
        }
        catch (Exception exception)
        {
            item.Status = string.Format(Se.Language.General.ErrorX, exception.Message);
        }
    }

    /// <summary>
    /// A 3D-Plane belongs to one movie, so batch convert takes the one saved next to each file
    /// with the same name ("movie.sup" + "movie.ofs"), if any.
    /// </summary>
    private static Stereo3DPlane? LoadPlane3D(string fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return null;
        }

        var planeFileName = Path.ChangeExtension(fileName, ".ofs");
        if (!File.Exists(planeFileName))
        {
            return null;
        }

        try
        {
            return Stereo3DPlane.Load(planeFileName);
        }
        catch (Exception exception)
        {
            Se.LogError(exception, "Unable to load 3D-Plane " + planeFileName);
            return null;
        }
    }

    /// <summary>The export-images profile the target-format settings dialog edits and saves.</summary>
    private static SeExportImagesProfile GetExportImagesProfile()
    {
        return Se.Settings.File.ExportImages.Profiles.FirstOrDefault(p => p.ProfileName == Se.Settings.File.ExportImages.LastProfileName)
               ?? Se.Settings.File.ExportImages.Profiles.FirstOrDefault()
               ?? new SeExportImagesProfile();
    }

    /// <summary>
    /// ASSA/SSA renderers never draw a {comment} block, so the exports that write the text
    /// as-is (custom text format, images) must drop them for these sources (#15584).
    /// </summary>
    private static bool IsAssaOrSsa(Subtitle subtitle)
        => subtitle.OriginalFormat is AdvancedSubStationAlpha or SubStationAlpha;

    private IOcrSubtitle? CreateImageSubtitles(BatchConvertItem item)
    {
        var profile = GetExportImagesProfile();

        if (item.Subtitle == null)
        {
            return null;
        }

        var (scriptWidth, scriptHeight) = ExportTextTags.GetScriptResolution(item.Subtitle.Header);

        // Each line drawn with its own ASSA style, as the export window does with "Use ASSA
        // styles" - the same saved setting.
        var assaStyles = Se.Settings.File.ExportImages.UseAssaStyles && IsAssaOrSsa(item.Subtitle)
            ? ExportAssaStyles.FromHeader(item.Subtitle.Header)
            : null;
        if (assaStyles != null)
        {
            (scriptWidth, scriptHeight) = assaStyles.ScriptResolution;
        }

        // Same fallback as the export dialog: an empty or unknown preset name in the profile
        // selects the first list item (soft shadow).
        var textEffectPreset = Enum.TryParse<TextEffectPreset>(profile.TextEffect, out var parsedPreset)
            ? parsedPreset
            : TextEffectPreset.SoftShadow;

        // ASSA renderers never draw a {comment} block: strip them, and skip the lines that held
        // nothing else instead of rendering an empty image for them.
        var paragraphs = IsAssaOrSsa(item.Subtitle)
            ? AdvancedSubStationAlpha.RemoveCommentBlocks(item.Subtitle.Paragraphs)
            : item.Subtitle.Paragraphs;
        var imageParameters = new List<ImageParameter>();
        for (var i = 0; i < paragraphs.Count; i++)
        {
            Paragraph? subtitle = paragraphs[i];
            var imageParameter = new ImageParameter
            {
                // "{\an8}" & co. were stripped from the text but not honored, so top-positioned
                // lines silently ended up at the bottom (issue #13025).
                // Lines without one take the profile's alignment, like the export dialog - a
                // "Top center" profile still rendered every line at the bottom.
                Alignment = ExportTextTags.GetAlignment(subtitle.Text, profile.Alignment),
                // Everything else here follows the export-images profile, so the justification
                // has to as well - it was hardcoded, ignoring what the dialog had saved.
                ContentAlignment = profile.ContentAlignment,
                PaddingLeftRight = profile.PaddingLeftRight,
                PaddingTopBottom = profile.PaddingTopBottom,
                Index = i,
                Text = ExportTextTags.ToRenderableText(subtitle.Text, assaStyles, subtitle.Extra),
                StartTime = subtitle.StartTime.TimeSpan,
                EndTime = subtitle.EndTime.TimeSpan,
                FontColor = profile.FontColor.FromHexToColor().ToSKColor(),
                FontName = profile.FontName,
                FontSize = profile.FontSize,
                IsBold = profile.IsBold,
                LineSpacingPercent = profile.LineSpacingPercent,
                OutlineColor = profile.OutlineColor.FromHexToColor().ToSKColor(),
                OutlineWidth = profile.OutlineWidth,
                ShadowColor = profile.ShadowColor.FromHexToColor().ToSKColor(),
                ShadowWidth = profile.ShadowWidth,
                BackgroundColor = profile.BackgroundColor.FromHexToColor().ToSKColor(),
                BackgroundCornerRadius = profile.BackgroundCornerRadius,
                // The dialog saves the box type and its padding, but batch never read them, so
                // a "box per line"/"one box" profile rendered plain outlined text.
                BoxType = profile.BoxType switch
                {
                    FontBoxType.OneBox => ExportBoxType.OneBox,
                    FontBoxType.BoxPerLine => ExportBoxType.BoxPerLine,
                    _ => ExportBoxType.None,
                },
                BoxPaddingLeft = profile.BoxPaddingLeft,
                BoxPaddingRight = profile.BoxPaddingRight,
                BoxPaddingTop = profile.BoxPaddingTop,
                BoxPaddingBottom = profile.BoxPaddingBottom,
                ScreenWidth = profile.ScreenWidth,
                ScreenHeight = profile.ScreenHeight,
                PixelAspectRatio = ExportPixelAspect.Parse(profile.PixelAspect),
                BottomTopMargin = profile.BottomTopMargin,
                LeftRightMargin = profile.LeftRightMargin,
                // Without it numbers and Latin words in Persian/Arabic/Hebrew lines came out
                // reversed, while the single-file export got them right (#16831).
                IsRightToLeft = profile.IsRightToLeft,
                // The export handlers read these off the parameters: FCP/BDN take their
                // timecode frame rate from here (falling back to a 25/23.976 default), and
                // FCP/Blu-ray render onto a frame-sized canvas when full frame is on.
                FramesPerSecond = profile.FramesPerSecond,
                IsFullFrame = profile.IsFullFrame,
                FullFrameBackgroundColor = profile.FullFrameBackgroundColor.FromHexToColor().ToSKColor(),
                HdrWhiteNits = profile.IsHdrPalette ? profile.HdrWhiteNits : 0,
                // The text effect configured in the shared export-images dialog - without this
                // a batch convert silently rendered classic text while the dialog's preview
                // showed the effect.
                TextEffects = TextEffectPresetFactory.Create(
                    profile.TextEffectEnabled,
                    textEffectPreset,
                    profile.FontSize,
                    profile.FontColor.FromHexToColor().ToSKColor(),
                    profile.OutlineColor.FromHexToColor().ToSKColor(),
                    profile.ShadowColor.FromHexToColor().ToSKColor(),
                    profile.TextEffectStrength,
                    profile.TextEffectLetterSpacing,
                    profile.TextEffectArcBend,
                    profile.TextEffectWave),
            };

            // The style first, so the override tags below win over it.
            assaStyles?.Apply(imageParameter, subtitle.Extra, subtitle.Text, subtitle.MarginL, subtitle.MarginR, subtitle.MarginV);

            // "{\3c..}"/"{\4c..}"/"{\bord..}"/"{\shad..}", "{\fad(..)}" and "{\alpha&H..&}"
            // change what is drawn - read before rendering, overrides before the
            // transparencies that fade them.
            ExportTextTags.ApplyStyleOverrideTags(imageParameter, subtitle.Text, scriptHeight);
            ExportTextTags.ApplyTransparencyTags(imageParameter, subtitle.Text);

            imageParameter.Bitmap = ExportImageBasedViewModel.GenerateBitmap(imageParameter);

            // "{\pos(x,y)}" anchors the rendered text, so it needs the bitmap size - and the
            // coordinates are in the script's own resolution, not the export canvas.
            ExportTextTags.ApplyPositionTag(imageParameter, subtitle.Text, scriptWidth, scriptHeight);

            imageParameters.Add(imageParameter);
        }

        return new OcrSubtitleImageParameter(imageParameters);
    }

    /// <summary>
    /// "en" for a translator code like "en", "pt-BR", "zho_Hans" or "eng", or null when it
    /// cannot be mapped.
    /// </summary>
    internal static string? GetTwoLetterLanguageCode(string? languageCode)
    {
        if (string.IsNullOrEmpty(languageCode))
        {
            return null;
        }

        var primary = languageCode.Split('-', '_')[0].ToLowerInvariant();
        var code = primary.Length switch
        {
            2 => primary,
            3 => Iso639Dash2LanguageCode.GetTwoLetterCodeFromThreeLetterCode(primary),
            _ => Iso639Dash2LanguageCode.GetTwoLetterCodeFromEnglishName(languageCode),
        };

        return code?.Length == 2 ? code.ToLowerInvariant() : null;
    }

    private Subtitle PrepareTextSource(Subtitle s)
    {
        if (_config.FixMarkup != MarkupFixes.None)
        {
            foreach (var fix in SubtitleMarkup.GetCorrections(s, _config.FixMarkup))
            {
                s.Paragraphs[fix.Index].Text = fix.Text;
            }
        }

        s = DeleteLines(s);
        s = ConvertActors(s);
        s = RemoveFormatting(s);
        s = AddFormatting(s);
        s = SplitBreakLongLines(s, Language);
        s = AdjustDisplayDuration(s);
        return s;
    }

    private async Task<Subtitle> RunConvertFunctions(BatchConvertItem item, bool imageToImage, CancellationToken cancellationToken, Subtitle? alignedSource)
    {
        var s = new Subtitle(alignedSource ?? item.Subtitle, false);
        Language = LanguageAutoDetect.AutoDetectGoogleLanguageOrNull(s) ?? "en";

        if (imageToImage)
        {
            s = DeleteLines(s);
            s = OffsetTimeCodes(s);
            s = AdjustDisplayDuration(s);
            s = ChangeFrameRate(s);
            s = ChangeSpeed(s);
            s = BridgeGaps(s);
            s = ApplyMinGap(s);
            s = BeautifyTimeCodes(s, item.FileName);
            s = SnapTimeCodesToFrames(s, item.FileName);
            s = Renumber(s);
        }
        else
        {
            if (alignedSource == null)
            {
                s = PrepareTextSource(s);
            }

            // "Merge translation with original": every function runs on the source first, so the
            // subtitle that is stored is exactly the input of the translation, and the merge with
            // its output is the last step. The plugin runs here too - after the merge it would
            // get both languages in one subtitle.
            var mergeActive = IsMergeTranslationWithOriginalActive;
            if (mergeActive)
            {
                s = await RunTextAndTimeCodeFunctions(s, item);
                s = await ImproveTimeCodes(s, item, cancellationToken);
                s = BeautifyTimeCodes(s, item.FileName);
                s = SnapTimeCodesToFrames(s, item.FileName);
                s = await RunPlugin(s, item, cancellationToken);
            }

            var original = mergeActive ? new Subtitle(s, false) : null;
            s = await AutoTranslate(s, item, cancellationToken);
            if (_config.AutoTranslate.IsActive)
            {
                // The steps below (casing, auto balance, remove text for HI, fix common errors,
                // right-to-left, ...) work on the translated text, so they need the target
                // language's rules, not the source's.
                Language = GetTwoLetterLanguageCode(GetTargetLanguageCode(CurrentTargetLanguage)) ?? Language;
            }

            if (original != null)
            {
                s = CleanUpTranslation(s);
                s = MergeTranslationWithOriginal(original, s);

                // Change style / Change style properties are left out: they would rename, replace
                // or re-align the two styles, so original and translation could end up on top of
                // each other. Resolution only scales the merged script as a whole.
                s = AssaChangeResolution(s);
            }
            else
            {
                s = await RunTextAndTimeCodeFunctions(s, item);
                s = AssaChangeResolution(s);
                s = AssaChangeStyle(s);
                s = AssaChangeStyleProperties(s);
                if (alignedSource == null)
                {
                    s = await ImproveTimeCodes(s, item, cancellationToken);
                }

                s = BeautifyTimeCodes(s, item.FileName);
                s = SnapTimeCodesToFrames(s, item.FileName);
                s = await RunPlugin(s, item, cancellationToken);
            }

            s = SortBy(s);
            s = Renumber(s);
        }

        return s;
    }

    /// <summary>
    /// The text and time code functions - after auto-translate, or before it with "Merge translation with original".
    /// </summary>
    private async Task<Subtitle> RunTextAndTimeCodeFunctions(Subtitle s, BatchConvertItem item)
    {
        s = ChangeCasing(s, Language);
        s = OffsetTimeCodes(s);
        s = ChangeFrameRate(s);
        s = ChangeSpeed(s);
        s = BridgeGaps(s);
        s = ApplyMinGap(s);
        s = await FixCommonErrorsAsync(s);
        s = MergeLinesWithSameText(s);
        s = MergeLinesWithSameTimeCodes(s, Language);
        s = ConvertColorsToDialog(s, Language);
        s = MergeShortLines(s);
        s = MergeContinuationLines(s, Language);
        s = MultipleReplace(s);
        s = RemoveLineBreaks(s);
        if (_config.RemoveLineBreaks.IsActive && !_config.RemoveLineBreaks.OnlyShortLines)
        {
            // Joining lines can create new long lines, so let the selected rules (e.g. "Break long
            // lines") see the joined text too (#17372). "Only short lines" never makes a long line.
            s = await FixCommonErrorsAsync(s);
        }

        s = AutoBalanceLines(s, Language);
        s = ApplyDurationLimits(s);
        s = RemoveTextForHearingImpaired(s, Language);
        s = RemoveUnicodeControlCharacters(s);
        s = FixRightToLeft(s);
        return s;
    }

    /// <summary>
    /// "Merge translation with original": the text functions ran on the source before the
    /// translation, so the engine's output still needs the ones that shape a line in the target
    /// language - otherwise e.g. an Arabic translation never gets its right-to-left fix (the source
    /// has no right-to-left letters, so the fix skipped it) and long translated lines stay unbalanced.
    /// Only text-only steps: anything that changes time codes or the number of lines would make
    /// the translation drift from the original.
    /// </summary>
    private Subtitle CleanUpTranslation(Subtitle s)
    {
        s = ChangeCasing(s, Language);
        s = RemoveLineBreaks(s);
        s = AutoBalanceLines(s, Language);
        s = RemoveUnicodeControlCharacters(s);
        s = FixRightToLeft(s);
        return s;
    }

    /// <summary>
    /// Only together with auto-translate - without a translation there is nothing to merge.
    /// </summary>
    private bool IsMergeTranslationWithOriginalActive =>
        _config.MergeTranslationWithOriginal.IsActive && _config.AutoTranslate.IsActive;

    /// <summary>
    /// "Merge translation with original": one bilingual subtitle, like Tools -> Merge two subtitles.
    /// Advanced Sub Station Alpha gets the original text in one style and the translation in
    /// another; other formats get the translation below the original text in the same line.
    /// </summary>
    private Subtitle MergeTranslationWithOriginal(Subtitle original, Subtitle translation)
    {
        Subtitle merged;
        if (_config.TargetFormatName == AdvancedSubStationAlpha.NameOfFormat)
        {
            // The merged subtitle is ASSA already, so the save will not convert the source
            // format's own formatting (e.g. WebVTT tags) - do it here, for both parts.
            var assa = new AdvancedSubStationAlpha();
            foreach (var part in new[] { original, translation })
            {
                if (part.OriginalFormat != null && part.OriginalFormat.Name != assa.Name)
                {
                    part.OriginalFormat.RemoveNativeFormatting(part, assa);
                }
            }

            var c = _config.MergeTranslationWithOriginal;
            merged = MergeTwoSubtitlesHelper.BuildAssaMerge(original, translation, c.StyleOriginal, c.StyleTranslation);
            merged.OriginalFormat = assa;
        }
        else
        {
            merged = MergeTwoSubtitlesHelper.BuildSubRipMerge(original, translation);
            merged.Header = translation.Header;
            merged.Footer = translation.Footer;
            merged.OriginalFormat = translation.OriginalFormat;
        }

        merged.Renumber();
        return merged;
    }

    /// <summary>
    /// Runs the chosen batch-capable plugin with a "batch" request: no UI, all lines, the plugin's
    /// saved settings. Any failure throws so this file is marked as failed and the batch goes on.
    /// Settings the plugin returns are not persisted - a run must not change its own configuration.
    /// </summary>
    private async Task<Subtitle> RunPlugin(Subtitle subtitle, BatchConvertItem item, CancellationToken cancellationToken)
    {
        if (!_config.RunPlugin.IsActive)
        {
            return subtitle;
        }

        var plugin = _config.RunPlugin.Plugin;
        if (plugin == null)
        {
            throw new InvalidOperationException(string.Format(Se.Language.Plugins.PluginXNotAvailable, _config.RunPlugin.PluginName));
        }

        var format = subtitle.OriginalFormat ?? new SubRip();
        var request = PluginRequestHelper.CreateRequest(plugin, PluginConstants.RequestTypeBatch);
        request.Subtitle = PluginRequestHelper.ToPluginSubtitle(subtitle, format, item.FileName);

        var runResult = await _pluginRunner.RunAsync(plugin, request, cancellationToken);
        if (runResult.WasCancelled)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        if (!runResult.Succeeded || runResult.Response == null)
        {
            throw new InvalidOperationException(runResult.ErrorMessage ?? string.Format(Se.Language.Plugins.PluginXFailed, plugin.DisplayName));
        }

        var response = runResult.Response;
        if (response.Status == PluginConstants.StatusError)
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(response.Message)
                ? string.Format(Se.Language.Plugins.PluginXReportedError, plugin.DisplayName)
                : response.Message);
        }

        if (response.Status != PluginConstants.StatusOk || !PluginRequestHelper.HasSubtitle(response.Subtitle))
        {
            return subtitle;
        }

        var result = PluginRequestHelper.ReadSubtitle(response.Subtitle!);
        if (result.Paragraphs.Count == 0)
        {
            throw new InvalidOperationException(string.Format(Se.Language.Plugins.PluginXReturnedUnparsableSubtitle, plugin.DisplayName));
        }

        subtitle.Paragraphs.Clear();
        subtitle.Paragraphs.AddRange(result.Paragraphs);
        subtitle.Header = response.Subtitle!.Header ?? (response.Subtitle.Paragraphs is { Count: > 0 } ? subtitle.Header : result.Header ?? subtitle.Header);
        return subtitle;
    }

    internal Func<Subtitle, string, CancellationToken, Task> AlignTimeCodesAsync { get; init; } = BatchTimeCodeAlignment.RunAsync;

    private async Task<Subtitle> ImproveTimeCodes(Subtitle subtitle, BatchConvertItem item, CancellationToken cancellationToken)
    {
        if (!_config.ImproveTimeCodes.IsActive || subtitle.Paragraphs.Count == 0)
        {
            return subtitle;
        }

        var l = Se.Language.Tools.BatchConvert;
        // The general video finder strips suffixes, so Show_02.srt could end up aligned to Show.mkv.
        // For an embedded subtitle, prefer its own container over a sibling with another extension.
        var videoFileName = Utilities.VideoFileExtensions.Contains(Path.GetExtension(item.FileName), StringComparer.OrdinalIgnoreCase)
            ? item.FileName
            : Utilities.VideoFileExtensions.Concat(Utilities.AudioFileExtensions)
                .Select(extension => Path.ChangeExtension(item.FileName, extension)).FirstOrDefault(File.Exists);
        if (videoFileName == null)
        {
            // On case-sensitive file systems the fast extension probes miss .MKV or .Wav.
            var folder = Path.GetDirectoryName(Path.GetFullPath(item.FileName))!;
            var stem = Path.GetFileNameWithoutExtension(item.FileName);
            var siblings = Directory.EnumerateFiles(folder)
                .Where(path => Path.GetFileNameWithoutExtension(path) == stem)
                .ToLookup(Path.GetExtension, StringComparer.OrdinalIgnoreCase);
            videoFileName = Utilities.VideoFileExtensions.Concat(Utilities.AudioFileExtensions)
                .SelectMany(extension => siblings[extension]).FirstOrDefault();
        }

        if (videoFileName == null)
        {
            throw new InvalidOperationException(l.ImproveTimeCodesNoVideo);
        }

        var status = item.Status;
        try
        {
            item.Status = l.ImproveTimeCodesTitle;
            await AlignTimeCodesAsync(subtitle, videoFileName, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(l.ImproveTimeCodesTitle + ": " + exception.Message, exception);
        }
        finally
        {
            item.Status = status;
        }

        return subtitle;
    }

    private Subtitle RemoveUnicodeControlCharacters(Subtitle subtitle)
    {
        if (!_config.RemoveUnicodeControlCharacters.IsActive)
        {
            return subtitle;
        }

        foreach (var p in subtitle.Paragraphs)
        {
            p.Text = Utilities.RemoveUnicodeControlChars(p.Text);
        }

        return subtitle;
    }

    private Subtitle Renumber(Subtitle subtitle)
    {
        if (!_config.Renumber.IsActive)
        {
            return subtitle;
        }

        subtitle.Renumber(_config.Renumber.StartNumber);
        return subtitle;
    }

    private Subtitle MergeContinuationLines(Subtitle subtitle, string language)
    {
        if (!_config.MergeContinuationLines.IsActive)
        {
            return subtitle;
        }

        var c = _config.MergeContinuationLines;
        var lines = subtitle.Paragraphs.Select(p => new SubtitleLineViewModel(p, subtitle.OriginalFormat)).ToList();
        var candidates = MergeContinuationLinesHelper.Detect(lines, language, c.MaxMillisecondsBetweenLines, c.MaxCharacters);
        if (candidates.Count == 0)
        {
            return subtitle;
        }

        var merged = MergeContinuationLinesHelper.Apply(lines, candidates, language);
        subtitle.Paragraphs.Clear();
        foreach (var line in merged)
        {
            // Pass the format so Paragraph.Extra (the ASSA style) survives - see SplitBreakLongLines.
            subtitle.Paragraphs.Add(line.ToParagraph(subtitle.OriginalFormat));
        }

        subtitle.Renumber();
        return subtitle;
    }

    private Subtitle ConvertActors(Subtitle subtitle)
    {
        if (!_config.ConvertActors.IsActive)
        {
            return subtitle;
        }

        var c = _config.ConvertActors;
        if (c.ToType == ConvertActorType.Actor && !TargetFormatKeepsActors())
        {
            // Moving the name out of the text into an actor field the target format never writes
            // (e.g. SRT) would silently delete it - leave the text alone instead.
            SeLogger.Error("Batch convert: convert actors to actor field skipped - format " + _config.TargetFormatName + " has no actor field");
            return subtitle;
        }

        int? changeCasing = c.ChangeCasing ? c.CasingIndex : null;
        SKColor? color = c.SetColor ? c.Color.ToSkColor() : null;
        ConvertActorsHelper.ConvertSubtitle(subtitle, subtitle.OriginalFormat ?? new SubRip(), c.FromType, c.ToType, changeCasing, color, c.OnlyNames);
        return subtitle;
    }

    private static readonly HashSet<string> ActorFormatNames = new(StringComparer.Ordinal)
    {
        new AdvancedSubStationAlpha().Name,
        new SubStationAlpha().Name,
        new CsvExcel().Name,
        new CsvNuendo().Name,
        new CsvDaVinci().Name,
        new MsOfficeWorkbook().Name,
        new NVivoTranscript().Name,
        new OtterAi().Name,
        new PodcastIndexer().Name,
        new VocapiaSplit().Name,
    };

    private bool TargetFormatKeepsActors()
    {
        return ActorFormatNames.Contains(_config.TargetFormatName ?? string.Empty);
    }

    private Subtitle MultipleReplace(Subtitle subtitle)
    {
        if (_config.MultipleReplace.IsActive)
        {
            // Only Batch convert deletes cues emptied by the rules. Preserve existing empty cues (#17693).
            var alreadyEmpty = subtitle.Paragraphs.Where(p => string.IsNullOrEmpty(p.Text)).ToHashSet();
            if (_multipleReplaceApplier.Apply(subtitle) > 0 &&
                subtitle.Paragraphs.RemoveAll(p => string.IsNullOrEmpty(p.Text) && !alreadyEmpty.Contains(p)) > 0)
            {
                subtitle.Renumber();
            }
        }

        return subtitle;
    }

    private Subtitle RemoveFormatting(Subtitle subtitle)
    {
        if (!_config.RemoveFormatting.IsActive)
        {
            return subtitle;
        }

        var s = _config.RemoveFormatting;
        var types = RemoveFormattingType.None;
        if (s.RemoveAll) { types |= RemoveFormattingType.All; }
        if (s.RemoveItalic) { types |= RemoveFormattingType.Italic; }
        if (s.RemoveBold) { types |= RemoveFormattingType.Bold; }
        if (s.RemoveUnderline) { types |= RemoveFormattingType.Underline; }
        if (s.RemoveColor) { types |= RemoveFormattingType.Color; }
        if (s.RemoveFontName) { types |= RemoveFormattingType.FontName; }
        if (s.RemoveFontSize) { types |= RemoveFormattingType.FontSize; }
        if (s.RemoveAlignment) { types |= RemoveFormattingType.Alignment; }

        foreach (var p in subtitle.Paragraphs)
        {
            p.Text = RemoveFormattingUtil.Remove(p.Text, types);
        }

        return subtitle;
    }

    private Subtitle AddFormatting(Subtitle subtitle)
    {
        if (!_config.AddFormatting.IsActive)
        {
            return subtitle;
        }

        var isAssa = _config.TargetFormatName == AdvancedSubStationAlpha.NameOfFormat;
        foreach (var p in subtitle.Paragraphs)
        {
            if (_config.AddFormatting.AddItalic)
            {
                p.Text = HtmlUtil.RemoveOpenCloseTags(p.Text, HtmlUtil.TagItalic);
                p.Text = p.Text
                    .Replace("{\\i}", string.Empty)
                    .Replace("{\\i0}", string.Empty)
                    .Replace("{\\i1}", string.Empty)
                    .Replace("\\i0", string.Empty)
                    .Replace("\\i1", string.Empty);
                if (isAssa)
                {
                    p.Text = "{\\i1}" + p.Text + "{\\i0}";
                }
                else
                {
                    p.Text = "<i>" + p.Text + "</i>";
                }
            }

            if (_config.AddFormatting.AddBold)
            {
                p.Text = HtmlUtil.RemoveOpenCloseTags(p.Text, HtmlUtil.TagBold);
                p.Text = p.Text
                    .Replace("{\\b}", string.Empty)
                    .Replace("{\\b0}", string.Empty)
                    .Replace("{\\b1}", string.Empty)
                    .Replace("\\b0", string.Empty)
                    .Replace("\\b1", string.Empty);

                if (isAssa)
                {
                    p.Text = "{\\b1}" + p.Text + "{\\b0}";
                }
                else
                {
                    p.Text = "<b>" + p.Text + "</b>";
                }
            }

            if (_config.AddFormatting.AddUnderline)
            {
                p.Text = HtmlUtil.RemoveOpenCloseTags(p.Text, HtmlUtil.TagUnderline);
                p.Text = p.Text
                    .Replace("{\\u}", string.Empty)
                    .Replace("{\\u0}", string.Empty)
                    .Replace("{\\u1}", string.Empty)
                    .Replace("\\u0", string.Empty)
                    .Replace("\\u1", string.Empty);

                if (isAssa)
                {
                    p.Text = "{\\u1}" + p.Text + "{\\u0}";
                }
                else
                {
                    p.Text = "<u>" + p.Text + "</u>";
                }
            }

            if (_config.AddFormatting.AddColor)
            {
                p.Text = HtmlUtil.RemoveColorTags(p.Text);
                if (p.Text.Contains("\\c") || p.Text.Contains("\\1c"))
                {
                    p.Text = HtmlUtil.RemoveAssaColor(p.Text);
                }

                if (isAssa)
                {
                    var color = AdvancedSubStationAlpha.GetSsaColorString(_config.AddFormatting.AddColorValue.ToSKColor());
                    p.Text = $"{{\\c{color}}}{p.Text}";
                }
                else
                {
                    var color = _config.AddFormatting.AddColorValue.FromColorToHex(false);
                    p.Text = $"<font color=\"{color}\">{p.Text}</font>";
                }
            }

            if (_config.AddFormatting.AddAlignment)
            {
                if (p.Text.Contains('{'))
                {
                    p.Text = HtmlUtil.RemoveAssAlignmentTags(p.Text);
                }

                p.Text = _config.AddFormatting.AddAlignmentValue + p.Text;
            }
        }

        return subtitle;
    }

    private Subtitle SplitBreakLongLines(Subtitle subtitle, string language)
    {
        if (!_config.SplitBreakLongLines.IsActive)
        {
            return subtitle;
        }

        var c = _config.SplitBreakLongLines;
        var subtitles = new List<SubtitleLineViewModel>(subtitle.Paragraphs.Select(p => new SubtitleLineViewModel(p, subtitle.OriginalFormat)));
        var subtitlesFixed = new List<SubtitleLineViewModel>();
        var maxCharactersPerSubtitle = c.MaxNumberOfLines * c.SingleLineMaxLength;

        // Same threshold rule as the split/break dialog: at or above the single line max
        // length means "keep any text that fits on one line", and capping there prevents
        // merging to a single line that would exceed the max length (#12910).
        var unbreakLinesShorterThan = c.UnbreakLinesShorterThan > 0
            ? c.UnbreakLinesShorterThan
            : Se.Settings.General.UnbreakLinesShorterThan;
        var mergeLinesShorterThan = unbreakLinesShorterThan >= c.SingleLineMaxLength
            ? c.SingleLineMaxLength + 1
            : unbreakLinesShorterThan;

        if (c.SplitLongLines)
        {
            var splitOptions = new SplitBreakLongLinesViewModel.SplitOptions
            {
                MinimumGapMs = Se.Settings.General.MinimumBetweenLines.GetMilliseconds(),
                AdjustTeletextRows = _config.TargetFormatName == Ebu.NameOfFormat,
                TeletextDoubleHeight = Configuration.Settings.SubtitleSettings.EbuStlTeletextUseDoubleHeight,
            };

            for (var index = 0; index < subtitles.Count; index++)
            {
                var item = new SubtitleLineViewModel(subtitles[index]);

                // As the dialog: a subtitle is not cut into several events when re-wrapping its
                // lines is enough to make it fit - the rebalance pass below does that.
                if (c.RebalanceLongLines && SplitBreakLongLinesViewModel.CanBeFixedByRebalancing(item.Text, c.SingleLineMaxLength, c.MaxNumberOfLines, mergeLinesShorterThan, language))
                {
                    subtitlesFixed.Add(item);
                    continue;
                }

                // Pass the split options the dialog passes. The 3-argument overload uses a
                // default SplitOptions with MinimumGapMs = 0, so batch produced back-to-back
                // events with a ZERO gap - which then trips the min-gap error rules and is
                // illegal for several broadcast targets - and skipped the teletext row
                // adjustment for EBU STL output.
                var splitLines = SplitBreakLongLinesViewModel.Split(item, maxCharactersPerSubtitle, c.SingleLineMaxLength, splitOptions);
                foreach (var s in splitLines)
                {
                    subtitlesFixed.Add(s);
                }
            }
        }
        else
        {
            // If not splitting, use original subtitles for rebalancing
            foreach (var s in subtitles)
            {
                subtitlesFixed.Add(new SubtitleLineViewModel(s));
            }
        }

        if (c.RebalanceLongLines)
        {
            for (var index = 0; index < subtitlesFixed.Count; index++)
            {
                var item = subtitlesFixed[index];
                if (c.RebalanceOnlyLinesTooLong && !SplitBreakLongLinesViewModel.HasLineTooLong(item.Text, c.SingleLineMaxLength, c.MaxNumberOfLines))
                {
                    continue;
                }

                var rebalancedText = Utilities.AutoBreakLine(item.Text, c.SingleLineMaxLength, mergeLinesShorterThan, language);
                if (rebalancedText != item.Text)
                {
                    item.Text = rebalancedText;
                }
            }
        }

        subtitle.Paragraphs.Clear();
        foreach (var sv in subtitlesFixed)
        {
            // Pass the format: a bare ToParagraph leaves Paragraph.Extra empty, and the ASSA
            // writer reads the Dialogue style column from Extra - every line in a styled file
            // would fall back to the first style in the header.
            subtitle.Paragraphs.Add(sv.ToParagraph(subtitle.OriginalFormat));
        }

        return subtitle;
    }

    private Subtitle OffsetTimeCodes(Subtitle subtitle)
    {
        if (!_config.OffsetTimeCodes.IsActive)
        {
            return subtitle;
        }

        var totalMilliseconds = _config.OffsetTimeCodes.Milliseconds;
        if (!_config.OffsetTimeCodes.Forward)
        {
            totalMilliseconds *= -1;
        }

        subtitle.AddTimeToAllParagraphs(TimeSpan.FromMilliseconds(totalMilliseconds));
        return subtitle;
    }

    private Subtitle BridgeGaps(Subtitle subtitle)
    {
        if (!_config.BridgeGaps.IsActive)
        {
            return subtitle;
        }

        var dic = new Dictionary<string, string>();
        var fixedIndexes = new List<int>(subtitle.Paragraphs.Count);
        // The values are frames only when the panel showed frames (frame mode, which loads them
        // from their own frame keys). Converting the millisecond keys as if they were frames
        // turned the 2000 ms default into 80 000 ms at 25 fps. Frames count at the frame rate this
        // batch produces (the "change frame rate" target, else the project frame rate), matching
        // the dialog, which counts them at the project frame rate.
        var minMsBetweenLines = _config.BridgeGaps.MinGapMsOrFrames;
        var maxMs = _config.BridgeGaps.BridgeGapsSmallerThanMsOrFrames;
        if (_config.BridgeGaps.UseFrames)
        {
            var frameRate = ResolveFrameRate(null, false, 0);
            minMsBetweenLines = SubtitleFormat.FramesToMilliseconds(minMsBetweenLines, frameRate);
            maxMs = SubtitleFormat.FramesToMilliseconds(maxMs, frameRate);
        }

        var subtitles = new ObservableCollection<SubtitleLineViewModel>(subtitle.Paragraphs.Select(p => new SubtitleLineViewModel(p, subtitle.OriginalFormat)));
        var fixedCount = DurationsBridgeGaps2.BridgeGaps(subtitles, minMsBetweenLines, _config.BridgeGaps.PercentForLeft, maxMs, fixedIndexes, dic,
            Configuration.Settings.General.UseTimeFormatHHMMSSFF);

        for (var i = 0; i < subtitles.Count && i < subtitle.Paragraphs.Count; i++)
        {
            subtitle.Paragraphs[i].StartTime.TotalMilliseconds = subtitles[i].StartTime.TotalMilliseconds;
            subtitle.Paragraphs[i].EndTime.TotalMilliseconds = subtitles[i].EndTime.TotalMilliseconds;
        }

        return subtitle;
    }

    private Subtitle ApplyMinGap(Subtitle subtitle)
    {
        if (!_config.ApplyMinGap.IsActive)
        {
            return subtitle;
        }

        var minMsBetweenLines = _config.ApplyMinGap.MinGapMs;
        for (var index = 0; index < subtitle.Paragraphs.Count - 1; index++)
        {
            var current = subtitle.Paragraphs[index];
            var next = subtitle.Paragraphs[index + 1];
            var gapMs = next.StartTime.TotalMilliseconds - current.EndTime.TotalMilliseconds;
            if (gapMs < minMsBetweenLines)
            {
                var newEndMs = next.StartTime.TotalMilliseconds - minMsBetweenLines;
                var newDuration = newEndMs - current.StartTime.TotalMilliseconds;

                // Only a non-positive duration is skipped, like the Apply minimum gap dialog.
                // Guarding on the minimum display duration instead (default 1000 ms) skipped
                // ordinary shortening and left the gap the user asked for unapplied.
                if (newDuration > 0)
                {
                    current.EndTime.TotalMilliseconds = newEndMs;
                    var newGapMs = next.StartTime.TotalMilliseconds - current.EndTime.TotalMilliseconds;
                }
            }
        }

        return subtitle;
    }

    private Subtitle BeautifyTimeCodes(Subtitle subtitle, string subtitleFileName)
    {
        if (!_config.BeautifyTimeCodes.IsActive)
        {
            return subtitle;
        }

        // Shot changes are only available if they were previously generated/imported for the
        // video matching the subtitle file name (they are cached on disk per video file).
        var hasVideoFile = FindVideoFileName.TryFindVideoFileName(subtitleFileName, out var videoFileName);
        var frameRate = ResolveFrameRate(
            hasVideoFile ? videoFileName : null,
            _config.BeautifyTimeCodes.UseFixedFrameRate,
            _config.BeautifyTimeCodes.FixedFrameRate);

        var shotChanges = new List<double>();

        if (hasVideoFile && _config.BeautifyTimeCodes.SnapToShotChanges)
        {
            try
            {
                shotChanges = ShotChangesHelper.FromDisk(videoFileName);
            }
            catch
            {
                // unreadable/corrupt shot-changes cache - beautify without them rather
                // than aborting the rest of the batch
                shotChanges = new List<double>();
            }
        }

        // Exact frame time codes, when a previous extraction cached them for this video. Batch
        // never extracts on its own - that decodes the whole video per file.
        var timeCodes = new List<double>();
        if (hasVideoFile && Se.Settings.BeautifyTimeCodes.ExtractExactTimeCodes)
        {
            try
            {
                timeCodes = TimeCodesHelper.FromDisk(videoFileName);
            }
            catch
            {
                // unreadable/corrupt time-codes cache - beautify without them rather
                // than aborting the rest of the batch
                timeCodes = new List<double>();
            }
        }

        // The video's frames (and its cached shot changes) start at the container start time.
        var timelineOffsetMs = hasVideoFile ? WaveFileExtractor.GetTimelineOffsetMilliseconds(videoFileName) : 0;

        new Core.Forms.TimeCodesBeautifier(subtitle, frameRate, timeCodes, shotChanges, timelineOffsetMs).Beautify();
        return subtitle;
    }

    private Subtitle SnapTimeCodesToFrames(Subtitle subtitle, string subtitleFileName)
    {
        if (!_config.SnapTimeCodesToFrames.IsActive)
        {
            return subtitle;
        }

        string? videoFileName = null;
        if (!_config.SnapTimeCodesToFrames.UseFixedFrameRate)
        {
            FindVideoFileName.TryFindVideoFileName(subtitleFileName, out videoFileName);
        }

        var frameRate = ResolveFrameRate(
            videoFileName,
            _config.SnapTimeCodesToFrames.UseFixedFrameRate,
            _config.SnapTimeCodesToFrames.FixedFrameRate);
        if (frameRate < 1)
        {
            return subtitle;
        }

        // The video's frames start at its container start time on the player's timeline (#17149).
        var offsetMs = string.IsNullOrEmpty(videoFileName) ? 0 : WaveFileExtractor.GetTimelineOffsetMilliseconds(videoFileName);
        var frameDurationMs = TimeCode.BaseUnit / frameRate;
        foreach (var p in subtitle.Paragraphs)
        {
            var newStartMs = FrameGrid.Snap(p.StartTime.TotalMilliseconds, frameDurationMs, offsetMs);
            var newEndMs = FrameGrid.Snap(p.EndTime.TotalMilliseconds, frameDurationMs, offsetMs);

            // Snapping can collapse start and end to the same frame (or invert them) for
            // sub-frame durations; keep the cue at least one frame long.
            if (newEndMs <= newStartMs)
            {
                newEndMs = newStartMs + frameDurationMs;
            }

            p.StartTime.TotalMilliseconds = newStartMs;
            p.EndTime.TotalMilliseconds = newEndMs;
        }

        return subtitle;
    }

    /// <summary>
    /// Frame rate to use for one file: a fixed user-chosen rate when one is set, otherwise the
    /// frame rate of <paramref name="videoFileName"/> (a video file matching the subtitle file
    /// name), when one was found and ffmpeg can read it.
    ///
    /// Without either, fall back to the frame rate this batch is actually producing: the target
    /// of the "change frame rate" step when it runs (it runs before the time code steps),
    /// otherwise the project frame rate. Configuration.Settings.General.DefaultFrameRate is not
    /// usable here - nothing in the UI ever assigns it, so it is always libse's built-in 23.976.
    /// </summary>
    private double ResolveFrameRate(string? videoFileName, bool useFixedFrameRate, double fixedFrameRate)
    {
        if (useFixedFrameRate)
        {
            if (fixedFrameRate > 0)
            {
                return fixedFrameRate;
            }
        }
        else if (!string.IsNullOrEmpty(videoFileName))
        {
            try
            {
                var mediaInfo = FfmpegMediaInfo2.Parse(videoFileName);
                if (mediaInfo.FramesRate > 0)
                {
                    return (double)mediaInfo.FramesRate;
                }
            }
            catch
            {
                // no ffmpeg or unreadable video file - keep the fallback frame rate
            }
        }

        var frameRate = _config.ChangeFrameRate.IsActive && _config.ChangeFrameRate.ToFrameRate > 0
            ? _config.ChangeFrameRate.ToFrameRate
            : Se.Settings.General.CurrentFrameRate;

        return frameRate > 0 ? frameRate : Se.Settings.General.DefaultFrameRate;
    }

    private Subtitle ConvertColorsToDialog(Subtitle subtitle, string language)
    {
        if (!_config.ConvertColorsToDialog.IsActive)
        {
            return subtitle;
        }

        var c = _config.ConvertColorsToDialog;

        // The dash/space style is the one configured for the current profile - same mapping as
        // ConvertColorsToDialogUtils' own convenience overload, but with the language passed in
        // (it is already detected once per file) instead of re-detecting it here.
        var dashFirstLine = true;
        var spaceAfterDash = true;
        switch (Configuration.Settings.General.DialogStyle)
        {
            case DialogType.DashBothLinesWithoutSpace:
                spaceAfterDash = false;
                break;
            case DialogType.DashSecondLineWithSpace:
                dashFirstLine = false;
                break;
            case DialogType.DashSecondLineWithoutSpace:
                dashFirstLine = false;
                spaceAfterDash = false;
                break;
        }

        ConvertColorsToDialogUtils.ConvertColorsToDialogInSubtitle(
            subtitle,
            c.RemoveColorTags,
            dashFirstLine,
            spaceAfterDash,
            c.AddNewLines,
            c.ReBreakLines,
            language);

        return subtitle;
    }

    private Subtitle ChangeFrameRate(Subtitle subtitle)
    {
        if (!_config.ChangeFrameRate.IsActive)
        {
            return subtitle;
        }

        // Not subtitle.ChangeFrameRate: that scales start and end independently and leaves
        // fractional milliseconds, which reach every writer that formats from TotalMilliseconds -
        // and two equal-length source cues can round to different durations (#14056).
        subtitle.ChangeFrameRateWholeMilliseconds(_config.ChangeFrameRate.FromFrameRate, _config.ChangeFrameRate.ToFrameRate);

        return subtitle;
    }

    private Subtitle ChangeSpeed(Subtitle subtitle)
    {
        if (!_config.ChangeSpeed.IsActive)
        {
            return subtitle;
        }

        // 100/0 is infinity and TimeSpan.FromMilliseconds throws on it, so a 0% speed failed the
        // whole item instead of converting it. The dialog's spinner has Minimum = 1 with the same
        // reasoning, but the batch config is deserialized from JSON so the UI cannot be the guard.
        if (_config.ChangeSpeed.SpeedPercent <= 0)
        {
            return subtitle;
        }

        // Whole milliseconds, like Change frame rate above (#14056): the format writers truncate,
        // so the drop-frame preset saved 1500 ms (-> 1498.50015 ms) as ",498". Start and end are
        // rounded on their own, so lines that touched still touch.
        var factor = 100.0 / _config.ChangeSpeed.SpeedPercent;
        foreach (var p in subtitle.Paragraphs)
        {
            p.StartTime.TotalMilliseconds = TimeSpanExtensions.FromMillisecondsWholeMilliseconds(p.StartTime.TotalMilliseconds * factor).TotalMilliseconds;
            p.EndTime.TotalMilliseconds = TimeSpanExtensions.FromMillisecondsWholeMilliseconds(p.EndTime.TotalMilliseconds * factor).TotalMilliseconds;
        }

        return subtitle;
    }


    private Subtitle ChangeCasing(Subtitle subtitle, string language)
    {
        if (!_config.ChangeCasing.IsActive)
        {
            return subtitle;
        }

        // "Only lines with actors or styles" (#17072): run the casing on a subtitle holding just
        // the matching paragraphs. They are the same Paragraph objects, so the changes land in
        // the original subtitle and the other lines are left alone.
        var target = subtitle;
        var onlyNames = ParseActorOrStyleNames(_config.ChangeCasing.OnlyActorsOrStyles);
        if (onlyNames.Count > 0)
        {
            var styleInExtra = IsStyleInExtra(subtitle);
            target = new Subtitle { Header = subtitle.Header, Footer = subtitle.Footer, OriginalFormat = subtitle.OriginalFormat };
            target.Paragraphs.AddRange(subtitle.Paragraphs.Where(p => MatchesActorOrStyle(p, onlyNames, styleInExtra)));
            if (target.Paragraphs.Count == 0)
            {
                return subtitle;
            }
        }

        // "Fix names only" turns every FixCasing flag off, so without the names pass below the
        // whole step was a silent no-op - and with "Normal casing" + "Fix names" the names half
        // was dropped. The batch UI offers both, so both have to do something here.
        if (!_config.ChangeCasing.FixNamesOnly)
        {
            var fixCasing = new FixCasing(language)
            {
                FixNormal = _config.ChangeCasing.NormalCasing,
                FixNormalOnlyAllUppercase = _config.ChangeCasing.NormalCasingOnlyUpper,
                FixMakeUppercase = _config.ChangeCasing.AllUppercase,
                FixMakeLowercase = _config.ChangeCasing.AllLowercase,
                FixMakeProperCase = false,
                FixProperCaseOnlyAllUppercase = false,
                Format = subtitle.OriginalFormat,
            };
            fixCasing.Fix(target);
        }

        if (_config.ChangeCasing.FixNamesOnly ||
            (_config.ChangeCasing.NormalCasing && _config.ChangeCasing.NormalCasingFixNames))
        {
            FixNames(target, language);
        }

        return subtitle;
    }

    private static List<string> ParseActorOrStyleNames(string? names)
    {
        return (names ?? string.Empty).Split([',', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Select(a => a.Trim())
            .Where(a => a.Length > 0)
            .ToList();
    }

    // ASSA/SSA keep a line's style in Paragraph.Extra (Paragraph.Style is the TTML/WebVTT
    // style). Extra means other things in other formats, so only look there for ASSA/SSA.
    private static bool IsStyleInExtra(Subtitle subtitle) =>
        subtitle.OriginalFormat is AdvancedSubStationAlpha or SubStationAlpha;

    // Paragraph.Actor/Style have no initializer, so they are null for SRT and friends.
    private static bool MatchesActorOrStyle(Paragraph p, List<string> names, bool styleInExtra)
    {
        foreach (var name in names)
        {
            if (string.Equals(p.Actor, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.Style, name, StringComparison.OrdinalIgnoreCase) ||
                (styleInExtra && string.Equals(p.Extra?.TrimStart('*'), name, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The unattended half of the Fix names dialog: apply the names it would have pre-checked.
    /// </summary>
    private void FixNames(Subtitle subtitle, string language)
    {
        var nameListLanguage = string.IsNullOrEmpty(language) ? "en_US" : language;
        var nameList = new NameList(Se.DictionariesFolder, nameListLanguage, false, string.Empty);
        var matcher = new FixNamesLogic(nameList.GetAllNames(), Se.Settings.Tools.ChangeCasing.ExtraNames);
        var activeNames = matcher.FindNames(subtitle, nameListLanguage)
            .Where(n => n.IsChecked)
            .Select(n => n.Name)
            .ToHashSet();

        if (activeNames.Count == 0)
        {
            return;
        }

        foreach (var p in subtitle.Paragraphs)
        {
            p.Text = matcher.Apply(p.Text, activeNames);
        }
    }

    private async Task<Subtitle> FixCommonErrorsAsync(Subtitle subtitle)
    {
        if (!_config.FixCommonErrors.IsActive || _config.FixCommonErrors.Profile == null)
        {
            return subtitle;
        }

        var dictionaryFolder = Se.DictionariesFolder;
        if (!string.Equals(_namesListFolder, dictionaryFolder, StringComparison.Ordinal) ||
            !string.Equals(_namesListLanguage, Language, StringComparison.Ordinal))
        {
            await _namesList.LoadAsync(dictionaryFolder, Language);
            _namesListFolder = dictionaryFolder;
            _namesListLanguage = Language;
        }

        Se.ApplyContinuationStyleToLibSe();

        // Same line break normalization as the Fix common errors window - the rules split and
        // join lines on Environment.NewLine.
        foreach (var paragraph in subtitle.Paragraphs)
        {
            paragraph.Text = string.Join(Environment.NewLine, paragraph.Text.SplitToLines());
        }

        OriginalDialogWithoutSpace = Nikse.SubtitleEdit.Core.Forms.FixCommonErrors.DialogDashStyle.UsesNoSpace(subtitle);
        var rules = _config.FixCommonErrors.Profile.FixRules
            .Where(fix => fix.IsSelected && FixCommonErrorsViewModel.IsRuleApplicable(fix, Language))
            .ToList();

        // One fix can make another rule applicable (e.g. a fixed period makes the next letter need
        // uppercase), so run the rules again while they still change something - like SE4, at most
        // three passes, as some rules can undo each other and never settle (#17372).
        for (var pass = 0; pass < FixCommonErrorsMaxPasses; pass++)
        {
            _fixCommonErrorsFixCount = 0;
            foreach (var fix in rules)
            {
                fix.GetFixCommonErrorFunction().Fix(subtitle, this);
            }

            if (_fixCommonErrorsFixCount == 0)
            {
                break;
            }
        }

        return subtitle;
    }

    private const int FixCommonErrorsMaxPasses = 3;
    private int _fixCommonErrorsFixCount;

    private Subtitle RemoveLineBreaks(Subtitle subtitle)
    {
        if (!_config.RemoveLineBreaks.IsActive)
        {
            return subtitle;
        }

        foreach (var paragraph in subtitle.Paragraphs)
        {
            paragraph.Text = _config.RemoveLineBreaks.OnlyShortLines
                ? Nikse.SubtitleEdit.Core.Forms.FixCommonErrors.Helper.FixShortLines(paragraph.Text, Language)
                : Utilities.UnbreakLine(paragraph.Text);
        }

        return subtitle;
    }

    private Subtitle AssaChangeResolution(Subtitle subtitle)
    {
        if (!_config.AssaChangeResolution.IsActive)
        {
            return subtitle;
        }

        if (subtitle.OriginalFormat == null || subtitle.OriginalFormat.Name != AdvancedSubStationAlpha.NameOfFormat)
        {
            return subtitle;
        }

        var c = _config.AssaChangeResolution;
        if (!c.ChangeMargins && !c.ChangeFontSize && !c.ChangePosition && !c.ChangeDrawing)
        {
            return subtitle;
        }

        if (string.IsNullOrEmpty(subtitle.Header))
        {
            subtitle.Header = AdvancedSubStationAlpha.DefaultHeader;
        }

        var sourceWidth = 384;
        var sourceHeight = 288;

        var oldPlayResX = AdvancedSubStationAlpha.GetTagValueFromHeader("PlayResX", "[Script Info]", subtitle.Header);
        if (int.TryParse(oldPlayResX, out var w) && w > 0)
        {
            sourceWidth = w;
        }

        var oldPlayResY = AdvancedSubStationAlpha.GetTagValueFromHeader("PlayResY", "[Script Info]", subtitle.Header);
        if (int.TryParse(oldPlayResY, out var h) && h > 0)
        {
            sourceHeight = h;
        }

        if (c.TargetWidth <= 0 || c.TargetHeight <= 0)
        {
            return subtitle;
        }

        if (sourceWidth == c.TargetWidth && sourceHeight == c.TargetHeight)
        {
            return subtitle;
        }

        AssaResamplerHelper.ApplyResampling(
            subtitle,
            sourceWidth,
            sourceHeight,
            c.TargetWidth,
            c.TargetHeight,
            c.ChangeMargins,
            c.ChangeFontSize,
            c.ChangeDrawing,
            c.ChangePosition);

        return subtitle;
    }

    private Subtitle AssaChangeStyle(Subtitle subtitle)
    {
        if (!_config.AssaChangeStyle.IsActive)
        {
            return subtitle;
        }

        if (subtitle.OriginalFormat == null || subtitle.OriginalFormat.Name != AdvancedSubStationAlpha.NameOfFormat)
        {
            return subtitle;
        }

        var c = _config.AssaChangeStyle;

        if (string.IsNullOrEmpty(subtitle.Header))
        {
            subtitle.Header = AdvancedSubStationAlpha.DefaultHeader;
        }

        if (!string.IsNullOrEmpty(c.ImportedStyleHeader))
        {
            var importedStyles = AdvancedSubStationAlpha.GetSsaStylesFromHeader(c.ImportedStyleHeader);
            foreach (var style in importedStyles)
            {
                subtitle.Header = AdvancedSubStationAlpha.UpdateOrAddStyle(subtitle.Header, style);
            }
        }

        if (!string.IsNullOrEmpty(c.FromStyle) && !string.IsNullOrEmpty(c.ToStyle))
        {
            foreach (var p in subtitle.Paragraphs)
            {
                if (string.Equals(p.Extra?.TrimStart('*'), c.FromStyle, StringComparison.OrdinalIgnoreCase))
                {
                    p.Extra = c.ToStyle;
                }
            }
        }

        if (c.TrimUnusedStyles)
        {
            var usedStyleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in subtitle.Paragraphs)
            {
                if (!string.IsNullOrEmpty(p.Extra))
                {
                    usedStyleNames.Add(p.Extra.TrimStart('*'));
                }
            }

            var allStyles = AdvancedSubStationAlpha.GetSsaStylesFromHeader(subtitle.Header);
            var keptStyles = allStyles.Where(s => usedStyleNames.Contains(s.Name)).ToList();
            if (keptStyles.Count > 0 && keptStyles.Count != allStyles.Count)
            {
                subtitle.Header = AdvancedSubStationAlpha.GetHeaderAndStylesFromAdvancedSubStationAlpha(subtitle.Header, keptStyles);
            }
        }

        return subtitle;
    }

    /// <summary>
    /// Sets fields on the styles a file already has, instead of replacing them like
    /// <see cref="AssaChangeStyle"/> does: a translated Arabic subtitle inherits the source styles,
    /// and there letter spacing hurts readability and the block may need to sit on the right - but
    /// the rest of each style (font, colors, margins) should survive (issue #14150).
    /// </summary>
    private Subtitle AssaChangeStyleProperties(Subtitle subtitle)
    {
        var c = _config.AssaChangeStyleProperties;
        if (!c.IsActive || (!c.SetSpacing && !c.SetAlignment))
        {
            return subtitle;
        }

        if (subtitle.OriginalFormat == null || subtitle.OriginalFormat.Name != AdvancedSubStationAlpha.NameOfFormat)
        {
            return subtitle;
        }

        var alignment = GetAssaStyleAlignment(c.Alignment);
        if (c.SetAlignment && alignment == null)
        {
            return subtitle;
        }

        if (string.IsNullOrEmpty(subtitle.Header))
        {
            subtitle.Header = AdvancedSubStationAlpha.DefaultHeader;
        }

        var styles = AdvancedSubStationAlpha.GetSsaStylesFromHeader(subtitle.Header);
        if (styles.Count == 0)
        {
            return subtitle;
        }

        foreach (var style in styles)
        {
            if (c.SetSpacing)
            {
                style.Spacing = c.Spacing;
            }

            if (c.SetAlignment)
            {
                style.Alignment = alignment;
            }
        }

        subtitle.Header = AdvancedSubStationAlpha.GetHeaderAndStylesFromAdvancedSubStationAlpha(subtitle.Header, styles);

        return subtitle;
    }

    /// <summary>
    /// Turns an "an1".."an9" drop-down code into the numpad digit an ASSA style's Alignment field
    /// holds. Returns null for anything else, so a hand-edited setting cannot write a broken style.
    /// </summary>
    internal static string? GetAssaStyleAlignment(string? alignmentCode)
    {
        if (alignmentCode == null ||
            alignmentCode.Length != 3 ||
            !alignmentCode.StartsWith("an", StringComparison.Ordinal) ||
            alignmentCode[2] < '1' ||
            alignmentCode[2] > '9')
        {
            return null;
        }

        return alignmentCode.Substring(2);
    }

    private Subtitle MergeShortLines(Subtitle subtitle)
    {
        if (!_config.MergeShortLines.IsActive)
        {
            return subtitle;
        }

        var c = _config.MergeShortLines;
        return MergeShortLinesUtils.MergeShortLinesInSubtitle(subtitle, c.MaxMillisecondsBetweenLines, c.MaxCharacters, c.OnlyContinuationLines);
    }

    private Subtitle ApplyDurationLimits(Subtitle subtitle)
    {
        if (!_config.ApplyDurationLimits.IsActive)
        {
            return subtitle;
        }

        var c = _config.ApplyDurationLimits;
        var minMs = c.FixMinDurationMs ? c.MinDurationMs : 0;
        var maxMs = c.FixMaxDurationMs ? c.MaxDurationMs : int.MaxValue;
        if (minMs >= maxMs)
        {
            return subtitle;
        }

        var fixer = new FixDurationLimits(minMs, maxMs, new List<double>());
        return fixer.Fix(subtitle);
    }

    private Subtitle AutoBalanceLines(Subtitle subtitle, string language)
    {
        if (!_config.AutoBalanceLines.IsActive)
        {
            return subtitle;
        }

        foreach (var p in subtitle.Paragraphs)
        {
            p.Text = Utilities.AutoBreakLine(p.Text, language);
        }

        return subtitle;
    }

    private Subtitle SortBy(Subtitle subtitle)
    {
        if (!_config.SortBy.IsActive)
        {
            return subtitle;
        }

        var sortKey = _config.SortBy.SortBy;
        var paragraphs = subtitle.Paragraphs;
        IOrderedEnumerable<Paragraph> ordered = sortKey switch
        {
            "StartTime" => _config.SortBy.Descending
                ? paragraphs.OrderByDescending(p => p.StartTime.TotalMilliseconds)
                : paragraphs.OrderBy(p => p.StartTime.TotalMilliseconds),
            "EndTime" => _config.SortBy.Descending
                ? paragraphs.OrderByDescending(p => p.EndTime.TotalMilliseconds)
                : paragraphs.OrderBy(p => p.EndTime.TotalMilliseconds),
            _ => _config.SortBy.Descending
                ? paragraphs.OrderByDescending(p => p.Number)
                : paragraphs.OrderBy(p => p.Number),
        };

        var sorted = ordered.ToList();
        subtitle.Paragraphs.Clear();
        subtitle.Paragraphs.AddRange(sorted);
        subtitle.Renumber();
        return subtitle;
    }

    private Subtitle DeleteLines(Subtitle subtitle)
    {
        if (!_config.DeleteLines.IsActive)
        {
            return subtitle;
        }

        var c = _config.DeleteLines;
        // DeleteActorsOrStyles is a field of this function too; leaving it out of the early-out
        // meant configuring only an actor or style deleted nothing and still reported success.
        if (c.DeleteXFirst == 0 && c.DeleteXLast == 0 &&
            string.IsNullOrWhiteSpace(c.DeleteContains) &&
            string.IsNullOrWhiteSpace(c.DeleteActorsOrStyles))
        {
            return subtitle;
        }

        var paragraphs = subtitle.Paragraphs.Skip(c.DeleteXFirst).ToList();
        paragraphs = paragraphs.Take(paragraphs.Count - c.DeleteXLast).ToList();

        if (!string.IsNullOrWhiteSpace(c.DeleteContains))
        {
            paragraphs = paragraphs.Where(p => !p.Text.Contains(c.DeleteContains)).ToList();
        }

        // Matching only Style never deleted anything in an .ass file, ASSA keeps it in Extra (#17057).
        var actorsOrSpeakers = ParseActorOrStyleNames(c.DeleteActorsOrStyles);
        if (actorsOrSpeakers.Count > 0)
        {
            var styleInExtra = IsStyleInExtra(subtitle);
            paragraphs = paragraphs.Where(p => !MatchesActorOrStyle(p, actorsOrSpeakers, styleInExtra)).ToList();
        }

        subtitle.Paragraphs.Clear();
        subtitle.Paragraphs.AddRange(paragraphs);
        subtitle.Renumber();

        return subtitle;
    }

    private Subtitle AdjustDisplayDuration(Subtitle subtitle)
    {
        if (!_config.AdjustDuration.IsActive)
        {
            return subtitle;
        }

        var shotChanges = new List<double>();
        var c = _config.AdjustDuration;
        if (c.AdjustmentType == AdjustDurationType.Percent)
        {
            subtitle.AdjustDisplayTimeUsingPercent(c.Percentage, null, shotChanges, true);
        }
        else if (c.AdjustmentType == AdjustDurationType.Recalculate)
        {
            // Honour the user's "extend only" choice - the same setting the Adjust durations
            // dialog persists - instead of hardcoding true. With true, Recalculate could only
            // ever lengthen cues, so batch silently left every over-long cue over-long: exactly
            // what the user ran the step to fix. (The batch panel has no checkbox of its own, so
            // read the shared setting rather than invent one.)
            var extendOnly = Se.Settings.Tools.AdjustDurations.AdjustDurationExtendOnly;
            subtitle.RecalculateDisplayTimes(c.MaxCharsPerSecond, null, c.OptimalCharsPerSecond, extendOnly, shotChanges, true);
        }
        else if (c.AdjustmentType == AdjustDurationType.Fixed)
        {
            subtitle.SetFixedDuration(null, c.FixedMilliseconds);
        }
        else if (c.AdjustmentType == AdjustDurationType.Seconds)
        {
            subtitle.AdjustDisplayTimeUsingSeconds(c.Seconds, null, shotChanges, true);
        }

        return subtitle;
    }

    private async Task<Subtitle> AutoTranslate(Subtitle subtitle, BatchConvertItem item, CancellationToken cancellationToken)
    {
        if (!_config.AutoTranslate.IsActive)
        {
            return subtitle;
        }

        Configuration.Settings.Tools.OllamaPrompt = Se.Settings.AutoTranslate.OllamaPrompt;
        Configuration.Settings.Tools.OllamaApiUrl = Se.Settings.AutoTranslate.OllamaUrl;
        Configuration.Settings.Tools.OllamaApiKey = Se.Settings.AutoTranslate.OllamaApiKey;
        Configuration.Settings.Tools.OllamaModel = Se.Settings.AutoTranslate.OllamaModel;

        // The LM Studio prompt is edited in the translate settings dialog but only lives in
        // Se.Settings across restarts - bridge it like the other prompts so a batch run uses it.
        Configuration.Settings.Tools.LmStudioPrompt = Se.Settings.AutoTranslate.LmStudioPrompt;

        // The user-edited llama.cpp prompt lives in Se.Settings; without this a batch run would
        // fall back to the built-in default (a curated model's own prompt still wins - see
        // LlamaCppServerManager.ApplyTranslatePromptSettings).
        Configuration.Settings.Tools.LlamaCppPrompt = Se.Settings.AutoTranslate.LlamaCppPrompt;

        Configuration.Settings.Tools.AutoTranslateLibreUrl = Se.Settings.AutoTranslate.LibreTranslateUrl;
        Configuration.Settings.Tools.AutoTranslateLibreApiKey = Se.Settings.AutoTranslate.LibreTranslateApiKey;

        // Same bridge for the generic OpenAI-compatible engine - the view model already copied the
        // URL/key/model from its text boxes, but the prompt only lives in Se.Settings.
        Configuration.Settings.Tools.OpenAiCompatibleTranslateUrl = Se.Settings.AutoTranslate.OpenAiCompatibleUrl;
        Configuration.Settings.Tools.OpenAiCompatibleTranslateApiKey = Se.Settings.AutoTranslate.OpenAiCompatibleApiKey;
        Configuration.Settings.Tools.OpenAiCompatibleTranslateModel = Se.Settings.AutoTranslate.OpenAiCompatibleModel;
        Configuration.Settings.Tools.OpenAiCompatibleTranslatePrompt = Se.Settings.AutoTranslate.OpenAiCompatiblePrompt;

        Configuration.Settings.Tools.AutoTranslateNllbApiUrl = Se.Settings.AutoTranslate.NllbApiUrl;

        Configuration.Settings.Tools.AutoTranslateNllbServeUrl = Se.Settings.AutoTranslate.NllbServeUrl;

        Configuration.Settings.Tools.AutoTranslateCrispAsrExe = Se.Settings.AutoTranslate.CrispAsrExe;
        Configuration.Settings.Tools.AutoTranslateCrispAsrModel = Se.Settings.AutoTranslate.CrispAsrModel;

        // Translating one file can take minutes (local LLM engines especially), so report
        // progress in the item's status column like the OCR runners do - otherwise the whole
        // batch looks stalled (#13706). Engines forced into single-line mode raise this once
        // per line, so only push a status update when the whole percent actually changes.
        var lastPercent = -1;
        var statusBeforeTranslate = item.Status;
        var doAutoTranslate = new DoAutoTranslate
        {
            TranslateEachLineSeparately = Se.Settings.AutoTranslate.IsTranslateEachLineSeparately(_config.AutoTranslate.Translator.Name),
            Progress = (done, total) =>
            {
                var percent = total > 0 ? done * 100 / total : 0;
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    var status = string.Format(Se.Language.General.TranslatePercentX, percent);
                    item.Status = _targetLanguageCount > 1
                        ? $"{CurrentTargetLanguage.Code} ({_currentTargetNumber}/{_targetLanguageCount}) {status}"
                        : status;
                }
            },
        };
        // A busy server (429/503...) is retried after a wait instead of failing the file
        // (#17087); show the wait in the row, or a long run looks stalled. The next progress
        // percent replaces it.
        List<TranslateRow> translatedSubtitle;
        var retried = false;
        using (TransientHttpRetry.Listen(args =>
               {
                   retried = true;
                   lastPercent = -1; // the next progress call writes its percent over this
                   var reason = args.StatusCode.HasValue ? ((int)args.StatusCode.Value).ToString(CultureInfo.InvariantCulture) : args.ErrorMessage ?? string.Empty;
                   item.Status = string.Format(Se.Language.Translate.RetryingInXSeconds, reason, (int)Math.Ceiling(args.Delay.TotalSeconds), args.Retry, args.MaxRetries);
               }))
        {
            translatedSubtitle = await doAutoTranslate.DoTranslate(subtitle, _config.AutoTranslate.SourceLanguage, CurrentTargetLanguage,
                _config.AutoTranslate.Translator, cancellationToken);
        }

        // Translating is only one step of the run - the item still goes through the remaining
        // convert functions and the save before it can say "Converted". Leaving the last progress
        // value up would show a finished-looking "Translating: 100%" for that whole stretch, so put
        // the row back in the state a non-translating item is in for the rest of the pipeline.
        if (lastPercent >= 0 || retried)
        {
            item.Status = statusBeforeTranslate;
        }

        for (var i = 0; i < subtitle.Paragraphs.Count && i < translatedSubtitle.Count; i++)
        {
            // A row the engine never returned text for keeps its source text rather than
            // being blanked - an engine failure part way through must not empty the rest.
            if (!string.IsNullOrWhiteSpace(translatedSubtitle[i].TranslatedText))
            {
                subtitle.Paragraphs[i].Text = translatedSubtitle[i].TranslatedText;
            }
        }

        return subtitle;
    }

    private Subtitle RemoveTextForHearingImpaired(Subtitle subtitle, string language)
    {
        if (!_config.RemoveTextForHearingImpaired.IsActive)
        {
            return subtitle;
        }

        var s = Se.Settings.Tools.RemoveTextForHi;
        var settings = new RemoveTextForHISettings(subtitle)
        {
            OnlyIfInSeparateLine = s.IsOnlySeparateLine,
            RemoveIfAllUppercase = s.IsRemoveTextUppercaseLineOn,
            RemoveTextBeforeColon = s.IsRemoveTextBeforeColonOn,
            RemoveTextBeforeColonOnlyUppercase = s.IsRemoveTextBeforeColonUppercaseOn,
            ColonSeparateLine = s.IsRemoveTextBeforeColonSeparateLineOn,
            RemoveWhereContains = s.IsRemoveTextContainsOn,
            RemoveIfTextContains = new List<string>(),
            RemoveTextBetweenCustomTags = s.IsRemoveCustomOn,
            RemoveInterjections = s.IsRemoveInterjectionsOn,
            RemoveInterjectionsOnlySeparateLine = s.IsRemoveInterjectionsOn && s.IsInterjectionsSeparateLineOn,
            RemoveTextBetweenSquares = s.IsRemoveBracketsOn,
            RemoveTextBetweenBrackets = s.IsRemoveCurlyBracketsOn,
            RemoveTextBetweenQuestionMarks = s.IsRemoveQuestionMarksOn,
            RemoveTextBetweenParentheses = s.IsRemoveParenthesesOn,
            RemoveIfOnlyMusicSymbols = s.IsRemoveOnlyMusicSymbolsOn,
            CustomStart = s.CustomStart,
            CustomEnd = s.CustomEnd,
            // The whitelist the dialog edits, not the libse default: without this the batch run
            // kept using "YES, NO, WHY, HI, OK, TV" and ignored whatever the user configured.
            UppercaseWhitelist = (s.UppercaseWhitelist ?? string.Empty)
                .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .Where(p => p.Length > 0)
                .ToList(),
        };

        foreach (var item in s.TextContains.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            settings.RemoveIfTextContains.Add(item.Trim());
        }

        var removeTextForHiLib = new RemoveTextForHI(settings);
        removeTextForHiLib.Warnings = [];

        var interjections = Se.Settings.Tools.RemoveTextForHi.GetInterjections(language ?? "en");
        var list = interjections?.Interjections ?? new List<string>();
        var skipList = interjections?.SkipStartList ?? new List<string>();

        removeTextForHiLib.ReloadInterjection(list, skipList);

        for (var index = 0; index < subtitle.Paragraphs.Count; index++)
        {
            var p = subtitle.Paragraphs[index];
            var newText = removeTextForHiLib.RemoveTextFromHearImpaired(p.Text, subtitle, index, language);
            if (p.Text.RemoveChar(' ') != newText.RemoveChar(' '))
            {
                p.Text = newText;
            }
        }

        subtitle.RemoveEmptyLines();
        return subtitle;
    }

    private Subtitle FixRightToLeft(Subtitle subtitle)
    {
        if (!_config.RightToLeft.IsActive)
        {
            return subtitle;
        }

        // "Reverse RTL start/end" moves the punctuation of every line from the end to the start, and
        // "Fix via Unicode" wraps every line in RTL control characters. Both are right for Hebrew or
        // Arabic text in players without bidi support and wrong for anything else - a user who left
        // the box ticked got ".Hello world" in 26 English files. A subtitle with no right-to-left
        // letters at all has nothing for them to fix, so leave it alone. Removing control characters
        // is harmless either way and still runs.
        if (!_config.RightToLeft.RemoveUnicode && !ContainsRightToLeftLetter(subtitle))
        {
            return subtitle;
        }

        if (_config.RightToLeft.FixViaUnicode)
        {
            foreach (var p in subtitle.Paragraphs)
            {
                p.Text = Utilities.FixRtlViaUnicodeChars(p.Text);
            }
        }
        else if (_config.RightToLeft.RemoveUnicode)
        {
            foreach (var p in subtitle.Paragraphs)
            {
                p.Text = Utilities.RemoveUnicodeControlChars(p.Text);
            }
        }
        else if (_config.RightToLeft.ReverseStartEnd)
        {
            foreach (var p in subtitle.Paragraphs)
            {
                p.Text = Utilities.ReverseStartAndEndingForRightToLeft(p.Text);
            }
        }

        return subtitle;
    }

    private static bool ContainsRightToLeftLetter(Subtitle subtitle)
    {
        // Every line, not just the first few: an RTL subtitle may well open with Latin credits.
        foreach (var p in subtitle.Paragraphs)
        {
            if (LanguageAutoDetect.ContainsRightToLeftLetter(p.Text))
            {
                return true;
            }
        }

        return false;
    }

    private Subtitle MergeLinesWithSameTimeCodes(Subtitle subtitle, string language)
    {
        if (!_config.MergeLinesWithSameTimeCodes.IsActive)
        {
            return subtitle;
        }

        var reBreak = _config.MergeLinesWithSameTimeCodes.AutoBreak;
        var makeDialog = _config.MergeLinesWithSameTimeCodes.MergeDialog;
        var removed = new HashSet<int>();

        // Anchor on the FIRST cue of the current run, like libse's MergeLinesWithSameTimeCodes
        // and the interactive dialog. Re-taking Paragraphs[i - 1] every iteration meant that for
        // a run of three cues, the third merged into the SECOND - which had already been
        // discarded - so its text was silently dropped from the output.
        var lastMerged = false;
        Paragraph? p = null;
        for (var i = 1; i < subtitle.Paragraphs.Count; i++)
        {
            if (!lastMerged)
            {
                p = subtitle.Paragraphs[i - 1];
            }

            var next = subtitle.Paragraphs[i];

            if (!MergeSameTimeCodesViewModel.QualifiesForMerge(
                    new SubtitleLineViewModel(p!, subtitle.OriginalFormat),
                    new SubtitleLineViewModel(next, subtitle.OriginalFormat),
                    _config.MergeLinesWithSameTimeCodes.MaxMillisecondsDifference))
            {
                lastMerged = false;
                continue;
            }

            var nextText = next.Text
                .Replace("{\\an1}", string.Empty)
                .Replace("{\\an2}", string.Empty)
                .Replace("{\\an3}", string.Empty)
                .Replace("{\\an4}", string.Empty)
                .Replace("{\\an5}", string.Empty)
                .Replace("{\\an6}", string.Empty)
                .Replace("{\\an7}", string.Empty)
                .Replace("{\\an8}", string.Empty)
                .Replace("{\\an9}", string.Empty);

            string mergedText;
            if (p!.Text.StartsWith("<i>", StringComparison.Ordinal) && p.Text.EndsWith("</i>", StringComparison.Ordinal) &&
                nextText.StartsWith("<i>", StringComparison.Ordinal) && nextText.EndsWith("</i>", StringComparison.Ordinal))
            {
                mergedText = MergeSameTimeCodesViewModel.GetMergedLines(
                    p.Text.Remove(p.Text.Length - 4),
                    nextText.Remove(0, 3),
                    makeDialog);
            }
            else
            {
                mergedText = MergeSameTimeCodesViewModel.GetMergedLines(p.Text, nextText, makeDialog);
            }

            if (reBreak)
            {
                mergedText = Utilities.AutoBreakLine(mergedText, language);
            }

            p!.Text = mergedText;
            p.EndTime.TotalMilliseconds = next.EndTime.TotalMilliseconds;
            removed.Add(i);
            lastMerged = true;
        }

        // rebuild subtitle without removed paragraphs
        var kept = subtitle.Paragraphs
            .Where((_, idx) => !removed.Contains(idx))
            .ToList();
        subtitle.Paragraphs.Clear();
        subtitle.Paragraphs.AddRange(kept);
        subtitle.Renumber();

        return subtitle;
    }

    private Subtitle MergeLinesWithSameText(Subtitle subtitle)
    {
        if (!_config.MergeLinesWithSameTexts.IsActive)
        {
            return subtitle;
        }

        var removed = new HashSet<int>();
        var maxMsBetween = _config.MergeLinesWithSameTexts.MaxMillisecondsBetweenLines;
        var fixIncrementing = _config.MergeLinesWithSameTexts.IncludeIncrementingLines;
        if (_config.MergeLinesWithSameTexts.IncludeRollUpCaptions)
        {
            subtitle = MergeLinesSameTextUtils.MergeRollUpCaptions(subtitle, maxMsBetween);
        }

        for (var i = 0; i < subtitle.Paragraphs.Count - 1; i++)
        {
            if (removed.Contains(i))
            {
                continue;
            }

            var p = subtitle.Paragraphs[i];

            for (var j = i + 1; j < subtitle.Paragraphs.Count; j++)
            {
                if (removed.Contains(j))
                {
                    continue;
                }

                var next = subtitle.Paragraphs[j];
                var incrementText = string.Empty;

                if (MergeLinesSameTextUtils.QualifiesForMerge(p, next, maxMsBetween) ||
                    (fixIncrementing && MergeLinesSameTextUtils.QualifiesForMergeIncrement(p, next, maxMsBetween, out incrementText)))
                {
                    p.EndTime.TotalMilliseconds = next.EndTime.TotalMilliseconds;
                    if (!string.IsNullOrEmpty(incrementText))
                    {
                        p.Text = incrementText;
                    }
                    else
                    {
                        p.Text = next.Text;
                    }

                    removed.Add(j);
                }
                else
                {
                    break;
                }
            }
        }

        var kept = subtitle.Paragraphs
            .Where((_, idx) => !removed.Contains(idx))
            .ToList();
        subtitle.Paragraphs.Clear();
        subtitle.Paragraphs.AddRange(kept);
        subtitle.Renumber();

        return subtitle;
    }

    private string MakeOutputFileName(BatchConvertItem item, string extension)
    {
        var outputFolder = _config.SaveInSourceFolder || string.IsNullOrEmpty(_config.OutputFolder)
            ? Path.GetDirectoryName(item.FileName)
            : _config.OutputFolder;
        if (string.IsNullOrEmpty(outputFolder))
        {
            throw new InvalidOperationException("Output folder is not set");
        }

        var fileName = Path.GetFileNameWithoutExtension(item.FileName);
        if (!string.IsNullOrEmpty(item.OutputFileName))
        {
            fileName = Path.GetFileNameWithoutExtension(item.OutputFileName);
        }

        var targetExtension = extension;

        // A Transport Stream track named by the file name ending template already carries its
        // language/track token - the regular post fix would double it ("video.eng.en.srt").
        var includesLanguage = item.OutputFileNameIncludesLanguage;
        if (includesLanguage && _config.AutoTranslate.IsActive && !string.IsNullOrEmpty(item.OutputFileNameEndingTemplate))
        {
            // Translated: the template's language token is the target language, not the track's
            // ("video.eng.srt" for German, and "video.eng_2.srt" for the next target language).
            var template = item.OutputFileNameEndingTemplate;
            if (HasTransportStreamLanguagePlaceholder(template))
            {
                fileName = Path.GetFileNameWithoutExtension(item.FileName) +
                           TransportStreamFileNameEnding.Format(template, GetTargetLanguageTokenForTemplate(), item.OutputFileNameTrackId);
            }
            else
            {
                includesLanguage = false;
            }
        }

        var languagePart = includesLanguage ? string.Empty : GetLanguagePostFix(item);
        if (languagePart.Length > 0 && _config.AutoTranslate.IsActive && string.IsNullOrEmpty(item.TrackNumber) &&
            string.IsNullOrEmpty(item.OutputFileName))
        {
            // The configured format wins. Keep the suffix separate for collision counters.
            var name = SubtitleFileNameLanguage.Parse(fileName);
            fileName = name.BaseName;
            languagePart = name.Separator + languagePart.Substring(1) + name.TrailingFlags;
        }
        else if (languagePart.Length > 0 && fileName.EndsWith(languagePart, StringComparison.InvariantCultureIgnoreCase))
        {
            languagePart = string.Empty; // base name already carries the language token
        }

        if (_currentForcedCuesVariant)
        {
            languagePart += ".forced"; // player convention: "movie.en.forced.srt"
        }

        // A template can include non-language metadata such as a transport stream PID.
        // Keep the entire ending on shortening, without changing overwrite or track
        // decisions for names which already contain a language.
        var sourceStem = Path.GetFileNameWithoutExtension(item.FileName);
        var title = item.OutputFileNameIncludesLanguage && fileName.StartsWith(sourceStem, StringComparison.Ordinal)
            ? sourceStem
            : SubtitleFileNameLanguage.Parse(fileName, includeEnglishNames: true).BaseName;
        var tags = fileName[title.Length..];

        string Candidate(string discriminator)
        {
            var suffix = discriminator + languagePart + targetExtension;
            var name = FileNameLengthHelper.Fit(title, tags + suffix);
            if (tags.Length > 0 && name != fileName + suffix)
            {
                name = FileNameLengthHelper.Fit(title, discriminator + tags + languagePart + targetExtension);
            }

            return Path.Combine(outputFolder, name);
        }

        bool HasIndex(string path) => targetExtension == ".sub" && Path.Exists(Path.ChangeExtension(path, ".idx"));

        var outputFileName = Candidate(string.Empty);
        var shortened = Path.GetFileName(outputFileName) != fileName + languagePart + targetExtension;
        // Later tracks still need both source files, even when overwrite is enabled.
        var isVobSubSource = IsVobSub(item) && !string.IsNullOrEmpty(item.TrackNumber) &&
                             Path.GetFullPath(outputFileName).Equals(Path.GetFullPath(item.FileName), StringComparison.OrdinalIgnoreCase);
        // Replacing a language tag can select another input. Keep explicit no-suffix saves in place.
        var isTranslationInput = (languagePart.Length > 0 || HasMultipleConfiguredTargets) &&
                                 _translationInputs.Contains(Path.GetFullPath(outputFileName));
        if (!isVobSubSource && !isTranslationInput && !_handedOutOutputFileNames.Contains(outputFileName) &&
            (!shortened || !HasIndex(outputFileName)))
        {
            if (targetExtension != string.Empty && !File.Exists(outputFileName) && Directory.Exists(outputFolder))
            {
                return TakeOutputFileName(outputFileName);
            }

            if (targetExtension == string.Empty && (!shortened || !Path.Exists(outputFileName)))
            {
                // Directory output (image exports): an existing folder is written into,
                // a missing one is created by the export handler - either way the plain
                // name is fine as long as this run has not used it for another track.
                return TakeOutputFileName(outputFileName);
            }

            if (targetExtension != string.Empty && !shortened && _config.Overwrite && File.Exists(outputFileName))
            {
                File.Delete(outputFileName);
                return TakeOutputFileName(outputFileName);
            }
        }

        // The name is taken - by an older file, or by another track of this very run
        // (e.g. two "en" tracks in one mkv - those must not clobber each other, so this
        // run's own output never falls into the overwrite branch above). Try the track
        // number first, seconv style: "video.#3.en.srt".
        if (!string.IsNullOrEmpty(item.TrackNumber) && languagePart.Length > 0)
        {
            var withTrack = Candidate(".#" + item.TrackNumber);
            if (!Path.Exists(withTrack) && !HasIndex(withTrack) && !_handedOutOutputFileNames.Contains(withTrack))
            {
                return TakeOutputFileName(withTrack);
            }
        }

        // Counter fallback goes on the base name - "video_2.en.srt" - because the language
        // token must stay right before the extension for media players to match it.
        var counter = 2;
        do
        {
            outputFileName = Candidate($"_{counter}");
            counter++;
        } while (Path.Exists(outputFileName) || HasIndex(outputFileName) || _handedOutOutputFileNames.Contains(outputFileName));

        return TakeOutputFileName(outputFileName);
    }

    private string TakeOutputFileName(string outputFileName)
    {
        _handedOutOutputFileNames.Add(outputFileName);
        _currentItemOutputFileNames.Add(outputFileName);
        return outputFileName;
    }

    /// <summary>
    /// The code translators use for the target language. LLM translators fill
    /// <see cref="TranslationPair.TwoLetterIsoLanguageName"/> separately from the English
    /// name in <see cref="TranslationPair.Code"/>; prefer the code and fall back for pairs
    /// that only carry a name.
    /// </summary>
    private static string GetTargetLanguageCode(TranslationPair language) =>
        string.IsNullOrEmpty(language.TwoLetterIsoLanguageName)
            ? language.Code
            : language.TwoLetterIsoLanguageName;

    /// <summary>
    /// The ".en"-style language token to put before the target extension, or an empty
    /// string. Auto-translate rewrites the content's language, so when it is active the
    /// token is the target language - not the source track's - and it also applies to
    /// plain subtitle files that have no container track language at all (#13707).
    /// </summary>
    private string GetLanguagePostFix(BatchConvertItem item)
    {
        var languageCode = _config.AutoTranslate.IsActive
            ? GetTargetLanguageCode(CurrentTargetLanguage)
            : item.LanguageCode;

        if (string.IsNullOrEmpty(languageCode))
        {
            return string.Empty;
        }

        // Two regional variants of one language as targets ("zh-CN" + "zh-TW") would both map
        // to ".zh" and only differ by a counter ("movie_2.zh.srt") - use the full code for them.
        if (_targetLanguageCount > 1 && _config.AutoTranslate.IsActive && SharesLanguageWithOtherTarget(CurrentTargetLanguage))
        {
            return "." + GetRegionalTargetToken(CurrentTargetLanguage);
        }

        // Translator codes can be regional ("zh-CN", "pt-BR") or NLLB-style ("zho_Hans");
        // the primary subtag carries the language for the two/three-letter mappings.
        var primary = languageCode.Split('-', '_')[0];

        // Keep the language suffix even if filtering out the source leaves just one translation.
        var postFixSetting = Se.Settings.Tools.BatchConvert.LanguagePostFix;
        if (HasMultipleConfiguredTargets &&
            postFixSetting != Se.Language.General.TwoLetterLanguageCode &&
            postFixSetting != Se.Language.General.ThreeLetterLanguageCode &&
            postFixSetting != Se.Language.General.ThreeLetterLanguageCodeBibliographic)
        {
            postFixSetting = Se.Language.General.TwoLetterLanguageCode;
        }

        var code = string.Empty;
        if (postFixSetting == Se.Language.General.TwoLetterLanguageCode)
        {
            if (primary.Length == 2)
            {
                code = primary;
            }
            else if (primary.Length == 3)
            {
                code = Iso639Dash2LanguageCode.GetTwoLetterCodeFromThreeLetterCode(primary);
            }
            else
            {
                code = Iso639Dash2LanguageCode.GetTwoLetterCodeFromEnglishName(languageCode);
            }

            if (code.Length != 2)
            {
                code = string.Empty;
            }
        }
        else if (postFixSetting == Se.Language.General.ThreeLetterLanguageCode)
        {
            if (primary.Length == 2)
            {
                code = Iso639Dash2LanguageCode.GetThreeLetterCodeFromTwoLetterCode(primary);
            }
            else if (primary.Length == 3)
            {
                code = primary;
            }
            else
            {
                code = Iso639Dash2LanguageCode.GetTwoLetterCodeFromEnglishName(languageCode);
                code = Iso639Dash2LanguageCode.GetThreeLetterCodeFromTwoLetterCode(code);
            }

            if (code.Length != 3)
            {
                code = string.Empty;
            }
        }
        else if (postFixSetting == Se.Language.General.ThreeLetterLanguageCodeBibliographic)
        {
            var twoLetter = primary;
            if (primary.Length == 3)
            {
                // GetTwoLetterCodeFromThreeLetterCode matches both /T and /B forms.
                twoLetter = Iso639Dash2LanguageCode.GetTwoLetterCodeFromThreeLetterCode(primary);
            }
            else if (primary.Length != 2)
            {
                twoLetter = Iso639Dash2LanguageCode.GetTwoLetterCodeFromEnglishName(languageCode);
            }

            code = Iso639Dash2LanguageCode.GetThreeLetterBibliographicCodeFromTwoLetterCode(twoLetter);
            if (code.Length != 3)
            {
                code = string.Empty;
            }
        }
        else
        {
            return string.Empty; // "No language code"
        }

        if (code.Length == 0 && _config.AutoTranslate.IsActive)
        {
            // A translator code with no ISO 639 mapping (e.g. "fil") still beats no
            // token at all - it is what media players key on.
            code = languageCode;
        }

        return code.Length == 0 ? string.Empty : "." + code;
    }

    private static bool HasTransportStreamLanguagePlaceholder(string template)
    {
        return template.Contains(TransportStreamExportSettings.PlaceholderTwoLetter, StringComparison.Ordinal) ||
               template.Contains(TransportStreamExportSettings.PlaceholderTwoLetterUppercase, StringComparison.Ordinal) ||
               template.Contains(TransportStreamExportSettings.PlaceholderThreeLetter, StringComparison.Ordinal) ||
               template.Contains(TransportStreamExportSettings.PlaceholderThreeLetterUppercase, StringComparison.Ordinal);
    }

    /// <summary>
    /// The target language for the Transport Stream file name template: two-letter so the
    /// template's two/three-letter tokens map, or the full code for regional variants of one
    /// language ("zh-CN" + "zh-TW") so they do not collide.
    /// </summary>
    private string GetTargetLanguageTokenForTemplate()
    {
        var code = GetTargetLanguageCode(CurrentTargetLanguage);
        if (_targetLanguageCount > 1 && SharesLanguageWithOtherTarget(CurrentTargetLanguage))
        {
            return GetRegionalTargetToken(CurrentTargetLanguage);
        }

        return GetTwoLetterLanguageCode(code) ?? code;
    }

    /// <summary>The language of a target pair ("zh-CN" and "zh-Hant" are both "zh").</summary>
    private static string GetBaseLanguage(TranslationPair target)
    {
        var code = GetTargetLanguageCode(target);
        return GetTwoLetterLanguageCode(code) ?? code.Split('-', '_')[0];
    }

    /// <summary>True when another selected target language is the same language ("pt-BR" and "pt-PT").</summary>
    private bool SharesLanguageWithOtherTarget(TranslationPair target)
    {
        // Compare both sides by their ISO code: LLM translators keep an English display name
        // in Code ("Chinese (Simplified)"), which never equals another target's "zh".
        var language = GetBaseLanguage(target);
        return _config.AutoTranslate.GetTargetLanguages().Any(p =>
            !p.Code.Equals(target.Code, StringComparison.OrdinalIgnoreCase) &&
            GetBaseLanguage(p).Equals(language, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The token for one of several regional variants of a language: the translator's ISO code
    /// ("zh-CN", "zh-Hant") when it tells the variants apart, else the pair's Code.
    /// </summary>
    private string GetRegionalTargetToken(TranslationPair target)
    {
        var code = GetTargetLanguageCode(target);
        var isoCodeIsShared = _config.AutoTranslate.GetTargetLanguages().Any(p =>
            !p.Code.Equals(target.Code, StringComparison.OrdinalIgnoreCase) &&
            GetTargetLanguageCode(p).Equals(code, StringComparison.OrdinalIgnoreCase));
        return isoCodeIsShared ? target.Code : code;
    }

    public bool AllowFix(Paragraph p, string action)
    {
        return true;
    }

    public void AddFixToListView(Paragraph p, string action, string before, string after)
    {
        _fixCommonErrorsFixCount++;
    }

    public void AddFixToListView(Paragraph p, string action, string before, string after, bool isChecked)
    {
        _fixCommonErrorsFixCount++;
    }

    public void LogStatus(string sender, string message)
    {
    }

    public void LogStatus(string sender, string message, bool isImportant)
    {
    }

    public void UpdateFixStatus(int fixes, string message)
    {
    }

    public bool IsName(string candidate)
    {
        return _namesList.IsName(candidate);
    }

    public HashSet<string> GetAbbreviations()
    {
        return _namesList.GetAbbreviations();
    }

    public void AddToTotalErrors(int count)
    {
    }

    public void AddToDeleteIndices(int index)
    {
    }
}
