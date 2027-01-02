using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    /// <summary>
    /// Converts the editor's non-drop time codes at the point where a destination is known.
    /// Format writers also serialize previews, batch jobs and externally loaded files which
    /// already have media times, so they cannot infer the input clock from the open video.
    /// </summary>
    public static class SmpteTiming
    {
        public const double Factor = 1.001;

        public static bool IsActive => SubtitleFormat.IsSmpteTimeCodeClock(Configuration.Settings.General.CurrentFrameRate);

        public static double ToMediaMilliseconds(double milliseconds) =>
            Math.Round(milliseconds * 1001 / 1000, MidpointRounding.AwayFromZero);

        public static Subtitle ForSave(Subtitle rows, SubtitleFormat destination)
        {
            if (!NeedsMediaTime(destination, rows.Header))
            {
                return rows;
            }

            return CopyForVideo(rows);
        }

        public static Subtitle CopyForVideo(Subtitle rows)
        {
            var copy = new Subtitle(rows, false);
            if (IsActive)
            {
                ApplyMediaTime(copy);
            }

            return copy;
        }

        public static List<Paragraph> ForTextExport(List<Paragraph> rows, string timeFormat)
        {
            if (!IsActive || string.IsNullOrEmpty(timeFormat) || timeFormat.Contains("f"))
            {
                return rows;
            }

            var copy = new Subtitle();
            foreach (var row in rows)
            {
                copy.Paragraphs.Add(new Paragraph(row, false));
            }

            ApplyMediaTime(copy);
            return copy.Paragraphs;
        }

        // Only use on a private copy. Video rendering uses media time even when the
        // working document is a frame or SMPTE format.
        private static void ApplyMediaTime(Subtitle copy)
        {
            foreach (var cue in copy.Paragraphs)
            {
                cue.StartTime.TotalMilliseconds = ToMediaMilliseconds(cue.StartTime.TotalMilliseconds);
                cue.EndTime.TotalMilliseconds = ToMediaMilliseconds(cue.EndTime.TotalMilliseconds);
            }
        }

        public static bool NeedsMediaTime(SubtitleFormat format, string header)
        {
            if (!IsActive || format == null || format.BatchMode || format.StoresFrameNumbers)
            {
                return false;
            }

            // TTML may retain the source clock. An offset like 108000f already counts
            // nominal frames via MillisecondsToFrames. A clock with a frame field on
            // the media time base, however, still counts elapsed hours/minutes/seconds.
            if (format is ItunesTimedText)
            {
                return false;
            }

            if (format is TimedTextImsc11 || format is TimedTextImscRosetta ||
                format is TimedTextNoNs || format.GetType() == typeof(TimedText10))
            {
                var settings = Configuration.Settings.SubtitleSettings;
                var timeFormat = format is TimedTextImsc11 || format is TimedTextImscRosetta
                    ? settings.TimedTextImsc11TimeCodeFormat
                    : settings.TimedText10TimeCodeFormat;
                if (string.Equals(timeFormat, "source", StringComparison.OrdinalIgnoreCase))
                {
                    timeFormat = settings.TimedText10TimeCodeFormatSource;
                }

                return !string.Equals(timeFormat, "frames", StringComparison.OrdinalIgnoreCase) &&
                       (format is TimedTextImscRosetta || !HasNonMediaTimeBase(header));
            }

            return MediaTimeFormats.Contains(format.GetType());
        }

        // IsTimeBased also includes HH:MM:SS:FF writers. Opt in elapsed-time
        // destinations explicitly so frame time codes and new formats stay untouched.
        private static readonly HashSet<Type> MediaTimeFormats = new HashSet<Type>
        {
            typeof(SubRip), typeof(WebVTT), typeof(WebVTTFileWithLineNumber), typeof(AdvancedSubStationAlpha),
            typeof(SubStationAlpha), typeof(YouTubeTimedText), typeof(YouTubeSbv), typeof(YouTubeTranscript),
            typeof(YouTubeTranscriptOneLine), typeof(YouTubeAnnotations), typeof(YouTubeChapters), typeof(OgmChapters),
            typeof(MatroskaChaptersXml), typeof(FfmpegMetadataChapters), typeof(NetflixTimedText),
            typeof(NetflixImsc11Japanese), typeof(DfxpBasic), typeof(EbuTt), typeof(EbuTtD), typeof(SmpteTt2052),
            typeof(TimedText), typeof(TimedText200604), typeof(TimedText200604Ooyala), typeof(Sami),
            typeof(SamiAvDicPlayer), typeof(SubViewer10), typeof(SubViewer20), typeof(DvdSubtitle), typeof(MPlayer2),
            typeof(TMPlayer), typeof(Lrc), typeof(Lrc3DigitsMs), typeof(LrcNoEndTime), typeof(Csv), typeof(CsvExcel),
            typeof(Tsv1), typeof(Tsv2), typeof(AudacityLabels), typeof(Edius4Ms), typeof(EdiusMarkerList2Ms),
            typeof(EdiusMarkerList3Ms), typeof(SonyDVDArchitect), typeof(SonyDVDArchitectExplicitDuration),
            typeof(SonyDVDArchitectTabs), typeof(SonyDVDArchitectWithLineNumbers), typeof(AdobeAfterEffectsFTME),
            typeof(AbcIViewer), typeof(Bilibili), typeof(Captionate), typeof(CaptionateMs), typeof(CaraokeXml),
            typeof(CcExtractorTimedTranscript), typeof(FLVCoreCuePoints), typeof(FinalDraftTemplate2), typeof(FlashXml),
            typeof(GpacTtxt), typeof(Gremots), typeof(Grid608), typeof(KanopyHtml), typeof(MagicVideoTitler),
            typeof(NVivoTranscript), typeof(NkhCuePoints), typeof(OpenDvt), typeof(OtterAi), typeof(PListCaption),
            typeof(PodcastIndexer), typeof(RealTime), typeof(RxMarker), typeof(SmilTimesheetData), typeof(Speechmatics),
            typeof(SubUrbia), typeof(SubtitleEditorProject), typeof(TimeXml), typeof(TimeXml2), typeof(TmpegEncAW5),
            typeof(TmpegEncText), typeof(TmpegEncXml), typeof(Tmx14), typeof(TranscriberXml), typeof(TurboTitler),
            typeof(UTSubtitleXml), typeof(UleadSubtitleFormat), typeof(UniversalSubtitleFormat), typeof(VocapiaSplit),
            typeof(WhisperRaw), typeof(WhisperRaw2), typeof(ZeroG), typeof(AwsTranscribeJson), typeof(GooglePlayJson),
            typeof(HollyStarJson), typeof(Json), typeof(JsonAeneas), typeof(JsonArchtime), typeof(JsonTed),
            typeof(JsonType2), typeof(JsonType3), typeof(JsonType4), typeof(JsonType5), typeof(JsonType6),
            typeof(JsonType7), typeof(JsonType8), typeof(JsonType8b), typeof(JsonType9), typeof(JsonType10),
            typeof(JsonType11), typeof(JsonType12), typeof(JsonType13), typeof(JsonType14), typeof(JsonType15),
            typeof(JsonType17), typeof(JsonType18), typeof(JsonType19), typeof(JsonType20), typeof(JsonType21),
            typeof(JsonType22), typeof(JsonType23), typeof(JsonType24), typeof(TranscriptiveJson),
            typeof(TwentyThreeJson), typeof(TwentyThreeJsonEmbed), typeof(TwentyThreeJsonEmbedWebSrt),
            typeof(VideoIndexerJson), typeof(WistiaJson),
            typeof(F4Text), typeof(F4Rtf), typeof(F4Xml), typeof(SamiModern), typeof(SamiYouTube),
            typeof(TimedText200604CData), typeof(DCinemaInterop), typeof(DvbTeletext), typeof(Idx),
            typeof(UnknownSubtitle1), typeof(UnknownSubtitle2), typeof(UnknownSubtitle3), typeof(UnknownSubtitle4),
            typeof(UnknownSubtitle5), typeof(UnknownSubtitle6), typeof(UnknownSubtitle8), typeof(UnknownSubtitle9),
            typeof(UnknownSubtitle10), typeof(UnknownSubtitle11), typeof(UnknownSubtitle12), typeof(UnknownSubtitle13),
            typeof(UnknownSubtitle14), typeof(UnknownSubtitle15), typeof(UnknownSubtitle19), typeof(UnknownSubtitle25),
            typeof(UnknownSubtitle27), typeof(UnknownSubtitle28), typeof(UnknownSubtitle33), typeof(UnknownSubtitle34),
            typeof(UnknownSubtitle40), typeof(UnknownSubtitle43), typeof(UnknownSubtitle48), typeof(UnknownSubtitle59),
            typeof(UnknownSubtitle61), typeof(UnknownSubtitle65), typeof(UnknownSubtitle67), typeof(UnknownSubtitle72),
            typeof(UnknownSubtitle74), typeof(UnknownSubtitle76), typeof(UnknownSubtitle85), typeof(UnknownSubtitle86),
            typeof(UnknownSubtitle87), typeof(UnknownSubtitle88), typeof(UnknownSubtitle89), typeof(UnknownSubtitle90),
            typeof(UnknownSubtitle91), typeof(UnknownSubtitle92), typeof(UnknownSubtitle93), typeof(UnknownSubtitle94),
            typeof(UnknownSubtitle97), typeof(UnknownSubtitle100), typeof(UnknownSubtitle101), typeof(UnknownSubtitle102),
            typeof(UnknownSubtitle103), typeof(UnknownSubtitle104), typeof(UnknownSubtitle105),
            typeof(UnknownSubtitle106),
        };

        private static bool HasNonMediaTimeBase(string header)
        {
            if (string.IsNullOrEmpty(header) || !header.Contains("timeBase"))
            {
                return false;
            }

            try
            {
                using (var reader = XmlReader.Create(new StringReader(header), new XmlReaderSettings { XmlResolver = null }))
                {
                    reader.MoveToContent();
                    var timeBase = reader.GetAttribute("timeBase", TimedText10.TtmlParameterNamespace);
                    return timeBase == "smpte" || timeBase == "clock";
                }
            }
            catch (XmlException)
            {
                return false;
            }
        }
    }
}
