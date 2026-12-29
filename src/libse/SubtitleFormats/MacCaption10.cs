using Nikse.SubtitleEdit.Core.Cea608;
using Nikse.SubtitleEdit.Core.Cea708;
using Nikse.SubtitleEdit.Core.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    public class MacCaption10 : SubtitleFormat
    {
        private static readonly Regex RegexTimeCodes = new Regex(@"^\d\d:\d\d:\d\d:\d\d\t", RegexOptions.Compiled);

        public override string Extension => ".mcc";

        public override string Name => "MacCaption 1.0";

        public override bool IsMine(List<string> lines, string fileName)
        {
            // Captions only come from "hh:mm:ss:ff<tab>data" lines, so a file without one has
            // none - skip the per-line load (Trim, nine StartsWith, a regex) of every other file
            // reaching this format during auto-detect.
            if (lines != null && !lines.Exists(IsTimeCodeLine))
            {
                return false;
            }

            return base.IsMine(lines, fileName);
        }

        /// <summary>True where RegexTimeCodes matches the trimmed line.</summary>
        private static bool IsTimeCodeLine(string line)
        {
            var start = 0;
            while (start < line.Length && char.IsWhiteSpace(line[start]))
            {
                start++;
            }

            if (line.Length - start < 12)
            {
                return false;
            }

            for (var k = 0; k < 11; k++)
            {
                var c = line[start + k];
                if (k % 3 == 2 ? c != ':' : !char.IsDigit(c))
                {
                    return false;
                }
            }

            if (line[start + 11] != '\t')
            {
                return false;
            }

            // the tab is only kept by Trim when something follows it
            for (var k = start + 12; k < line.Length; k++)
            {
                if (!char.IsWhiteSpace(line[k]))
                {
                    return true;
                }
            }

            return false;
        }

        // ANC data bytes may be represented by one ASCII character according to the following schema:
        private static readonly Dictionary<char, string> AncDictionary = new Dictionary<char, string>
        {
            { 'G', "FA0000" },
            { 'H', "FA0000FA0000" },
            { 'I', "FA0000FA0000FA0000" },
            { 'J', "FA0000FA0000FA0000FA0000" },
            { 'K', "FA0000FA0000FA0000FA0000FA0000" },
            { 'L', "FA0000FA0000FA0000FA0000FA0000FA0000" },
            { 'M', "FA0000FA0000FA0000FA0000FA0000FA0000FA0000" },
            { 'N', "FA0000FA0000FA0000FA0000FA0000FA0000FA0000FA0000" },
            { 'O', "FA0000FA0000FA0000FA0000FA0000FA0000FA0000FA0000FA0000" },
            { 'P', "FB8080" },
            { 'Q', "FC8080" },
            { 'R', "FD8080" },
            { 'S', "9669" },
            { 'T', "6101" },
            { 'U', "E1000000" },
            { 'Z', "00" },
        };

        private static readonly string[] AncByChar = CreateAncByChar();

        private static string[] CreateAncByChar()
        {
            var table = new string['Z' + 1];
            foreach (var kvp in AncDictionary)
            {
                table[kvp.Key] = kvp.Value;
            }

            return table;
        }

        public override string ToText(Subtitle subtitle, string title)
        {
            var sb = new StringBuilder();
            sb.AppendLine(@"File Format=MacCaption_MCC V1.0
///////////////////////////////////////////////////////////////////////////////////
// Computer Prompting and Captioning Company
// Ancillary Data Packet Transfer File
//
// Permission to generate this format is granted provided that
// 1. This ANC Transfer file format is used on an as-is basis and no warranty is given, and
// 2. This entire descriptive information text is included in a generated .mcc file.
//
// General file format:
// HH:MM:SS:FF(tab)[Hexadecimal ANC data in groups of 2 characters]
// Hexadecimal data starts with the Ancillary Data Packet DID (Data ID defined in S291M)
// and concludes with the Check Sum following the User Data Words.
// Each time code line must contain at most one complete ancillary data packet.
// To transfer additional ANC Data successive lines may contain identical time code.
// Time Code Rate=[24, 25, 30, 30DF, 50, 60]
//
// ANC data bytes may be represented by one ASCII character according to the following schema:
// G FAh 00h 00h
// H 2 x (FAh 00h 00h)
// I 3 x (FAh 00h 00h)
// J 4 x (FAh 00h 00h)
// K 5 x (FAh 00h 00h)
// L 6 x (FAh 00h 00h)
// M 7 x (FAh 00h 00h)
// N 8 x (FAh 00h 00h)
// O 9 x (FAh 00h 00h)
// P FBh 80h 80h
// Q FCh 80h 80h
// R FDh 80h 80h
// S 96h 69h
// T 61h 01h
// U E1h 00h 00h
// Z 00h
//
///////////////////////////////////////////////////////////////////////////////////");
            sb.AppendLine();
            sb.AppendLine("UUID=" + Guid.NewGuid().ToString().ToUpperInvariant());// UUID=9F6112F4-D9D0-4AAF-AA95-854710D3B57A
            sb.AppendLine("Creation Program=Subtitle Edit");
            sb.AppendLine($"Creation Date={DateTime.Now.ToLongDateString()}");
            sb.AppendLine($"Creation Time={DateTime.Now:HH:mm:ss}");
            sb.AppendLine("Time Code Rate=30DF"); // 30DF = 30 drop frame = 29.97
            sb.AppendLine();

            var savedFrameRate = Configuration.Settings.General.CurrentFrameRate;
            Configuration.Settings.General.CurrentFrameRate = GetFrameForCalculation(29.97);
            try
            {
                var timeCode = new TimeCode();
                if (subtitle.Paragraphs.Count > 0 && subtitle.Paragraphs[0].StartTime.Hours > 0)
                {
                    timeCode = new TimeCode(subtitle.Paragraphs[0].StartTime.Hours, 0, 0, 0);
                }

                var i = 0;
                var counter = 0;
                int frameNo = 0;
                while (i < subtitle.Paragraphs.Count)
                {
                    var p = subtitle.Paragraphs[i];
                    if (timeCode.TotalMilliseconds < p.StartTime.TotalMilliseconds)
                    {
                        // write empty lines (filler)
                        var empty = VancDataWriter.GenerateEmpty(counter++);
                        var s = $"{ToTimeCode(timeCode.TotalMilliseconds)}\t{CompressHex(empty)}";
                        sb.AppendLine(s);
                        frameNo = StepToNextFrame(frameNo, timeCode);
                        continue;
                    }

                    // write text lines
                    var lines = VancDataWriter.GenerateLinesFromText(p.Text, counter);
                    counter += lines.Length;
                    foreach (var line in lines)
                    {
                        sb.AppendLine($"{ToTimeCode(timeCode.TotalMilliseconds)}\t{CompressHex(line)}");
                        frameNo = StepToNextFrame(frameNo, timeCode);
                    }

                    // filler between start/end text
                    while (timeCode.TotalMilliseconds < p.EndTime.TotalMilliseconds)
                    {
                        // write empty lines (filler)
                        var empty = VancDataWriter.GenerateEmpty(counter++);
                        sb.AppendLine($"{ToTimeCode(timeCode.TotalMilliseconds)}\t{CompressHex(empty)}");
                        frameNo = StepToNextFrame(frameNo, timeCode);
                    }

                    // write end text
                    var endTimeText = VancDataWriter.GenerateTextInit(counter++);
                    sb.AppendLine($"{ToTimeCode(timeCode.TotalMilliseconds)}\t{CompressHex(endTimeText)}");
                    frameNo = StepToNextFrame(frameNo, timeCode);
                    i++;
                }

                var lastLine = VancDataWriter.GenerateEmpty(counter);
                sb.AppendLine($"{ToTimeCode(timeCode.TotalMilliseconds)}\t{CompressHex(lastLine)}");

                return sb.ToString();
            }
            finally
            {
                Configuration.Settings.General.CurrentFrameRate = savedFrameRate;
            }
        }

        private static int StepToNextFrame(int frameNo, TimeCode timeCode)
        {
            frameNo++;
            if (frameNo > 29)
            {
                timeCode.TotalMilliseconds = new TimeCode(timeCode.Hours, timeCode.Minutes, timeCode.Seconds + 1, 0).TotalMilliseconds;
                frameNo = 0;
                // Drop-frame (29.97DF): skip frames 0 and 1 at every minute boundary except multiples of 10
                if (timeCode.Seconds == 0 && timeCode.Minutes % 10 != 0)
                {
                    frameNo = 2;
                    timeCode.TotalMilliseconds += FramesToMilliseconds(2);
                }
            }
            else
            {
                timeCode.TotalMilliseconds += FramesToMilliseconds(1);
            }

            return frameNo;
        }

        private static string ToTimeCode(double totalMilliseconds)
        {
            var ts = TimeSpan.FromMilliseconds(totalMilliseconds);
            return $"{ts.Hours:00}:{ts.Minutes:00}:{ts.Seconds:00}:{MillisecondsToFramesMaxFrameRate(ts.Milliseconds):00}";
        }

        public override void LoadSubtitle(Subtitle subtitle, List<string> lines, string fileName)
        {
            _errorCount = 0;
            subtitle.Paragraphs.Clear();
            var timeCodeList = new List<TimeCode>();
            var header = new StringBuilder();
            var state = new CommandState();
            var frames = new List<KeyValuePair<long, Cea608.CcData[]>>();
            char[] splitChars = { ':', ';', ',' };
            // Flush on the last caption packet even when comments or blank lines follow it.
            var lastPacketIndex = lines.FindLastIndex(IsTimeCodeLine);
            for (var index = 0; index < lines.Count; index++)
            {
                var line = lines[index];
                var s = line.Trim();
                if (string.IsNullOrEmpty(s) || s.StartsWith("//", StringComparison.Ordinal) || s.StartsWith("File Format=MacCaption_MCC", StringComparison.Ordinal) || s.StartsWith("UUID=", StringComparison.Ordinal) ||
                    s.StartsWith("Creation Program=", StringComparison.Ordinal) || s.StartsWith("Creation Date=", StringComparison.Ordinal) || s.StartsWith("Creation Time=", StringComparison.Ordinal) ||
                    s.StartsWith("Code Rate=", StringComparison.Ordinal) || s.StartsWith("Time Code Rate=", StringComparison.Ordinal))
                {
                    header.AppendLine(line);
                }
                else
                {
                    var match = RegexTimeCodes.Match(s);
                    if (!match.Success)
                    {
                        continue;
                    }

                    var startTime = DecodeTimeCodeFrames(s.Substring(0, match.Length - 1), splitChars);
                    var ancData = s.Substring(match.Index + match.Length).Trim();
                    var text = GetTextAndCcData(timeCodeList.Count, ancData, index == lastPacketIndex, state, out var ccData);
                    frames.Add(new KeyValuePair<long, Cea608.CcData[]>((long)Math.Round(startTime.TotalMilliseconds), ccData));
                    timeCodeList.Add(startTime);
                    if (string.IsNullOrEmpty(text))
                    {
                        continue;
                    }

                    var p = new Paragraph(new TimeCode(timeCodeList[state.StartLineIndex].TotalMilliseconds), new TimeCode(startTime.TotalMilliseconds), text);
                    subtitle.Paragraphs.Add(p);
                }
            }

            // Most MCC files (e.g. from MacCaption or a CEA-608 upconvert) carry CEA-608 in the
            // caption data packets too, and many only CEA-608 with CEA-708 padding - use CEA-608
            // CC1 (else the first caption track) when the CEA-708 data gave no text.
            if (subtitle.Paragraphs.Count == 0)
            {
                // decoded only when needed - it runs CEA-608 and a second CEA-708 decode per frame
                var closedCaptionDecoder = new ClosedCaptionDecoder();
                foreach (var frame in frames)
                {
                    closedCaptionDecoder.AddFrame(frame.Key, frame.Value);
                }

                var tracks = closedCaptionDecoder.Finish(0);
                if (tracks.Count > 0)
                {
                    subtitle.Paragraphs.AddRange(tracks.TryGetValue(1, out var cc1) ? cc1 : tracks.First().Value);
                }
            }

            subtitle.RemoveEmptyLines();
            subtitle.Renumber();
        }

        /// <summary>
        /// The CEA-708 text of one MCC line (see <see cref="GetText"/>) plus the valid cc_data
        /// triplets (CEA-608 and CEA-708) of its caption distribution packet - parsed once for both.
        /// </summary>
        private static string GetTextAndCcData(int lineIndex, string input, bool flush, CommandState state, out Cea608.CcData[] ccData)
        {
            ccData = Array.Empty<Cea608.CcData>();
            var bytes = HexStringToByteArray(GetHex(input));
            if (bytes.Length < 10)
            {
                return string.Empty;
            }

            Smpte291M cea708;
            try
            {
                cea708 = new Smpte291M(bytes);
                ccData = cea708.CcDataSectionCcData.CcData
                    .Where(cc => cc.Valid)
                    .Select(cc => new Cea608.CcData(cc.Type, cc.Data1, cc.Data2))
                    .ToArray();
            }
            catch
            {
                return string.Empty;
            }

            try
            {
                return cea708.GetText(lineIndex, flush, state);
            }
            catch
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// All cc_data triplets (valid or not) of the caption distribution packet in one MCC
        /// line's ANC data, empty if it has none.
        /// </summary>
        public static List<Nikse.SubtitleEdit.Core.Cea708.CcData> GetAllCcData(string ancData)
        {
            var bytes = HexStringToByteArray(GetHex(ancData));
            if (bytes.Length < 10)
            {
                return new List<Nikse.SubtitleEdit.Core.Cea708.CcData>();
            }

            try
            {
                return new Smpte291M(bytes).CcDataSectionCcData.CcData.ToList();
            }
            catch
            {
                return new List<Nikse.SubtitleEdit.Core.Cea708.CcData>();
            }
        }

        public static string GetText(int lineIndex, string input, bool flush, CommandState state)
        {
            var hexString = GetHex(input);
            var bytes = HexStringToByteArray(hexString);
            if (bytes.Length < 10)
            {
                return string.Empty;
            }

            try
            {
                var cea708 = new Smpte291M(bytes);
                return cea708.GetText(lineIndex, flush, state);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string GetHex(string input)
        {
            var sb = new StringBuilder(input.Length * 2);
            foreach (var ch in input)
            {
                var hexValue = ch < AncByChar.Length ? AncByChar[ch] : null;
                if (hexValue != null)
                {
                    sb.Append(hexValue);
                }
                else
                {
                    sb.Append(ch);
                }
            }

            return sb.ToString();
        }

        private static string CompressHex(string input)
        {
            return input
                .Replace("FA0000FA0000FA0000FA0000FA0000FA0000FA0000FA0000FA0000", "O")
                .Replace("FA0000FA0000FA0000FA0000FA0000FA0000FA0000FA0000", "N")
                .Replace("FA0000FA0000FA0000FA0000FA0000FA0000FA0000", "M")
                .Replace("FA0000FA0000FA0000FA0000FA0000FA0000", "L")
                .Replace("FA0000FA0000FA0000FA0000FA0000", "K")
                .Replace("FA0000FA0000FA0000FA0000", "J")
                .Replace("FA0000FA0000FA0000", "I")
                .Replace("FA0000FA0000", "H")
                .Replace("FA0000", "G")
                .Replace("FB8080", "P")
                .Replace("FC8080", "Q")
                .Replace("FD8080", "R")
                .Replace("9669", "S")
                .Replace("6101", "T")
                .Replace("E1000000", "U")
                .Replace("00", "Z");
        }

        private static byte[] HexStringToByteArray(string hexString)
        {
            if (hexString.Length % 2 != 0)
            {
                return new byte[] { };
            }

            var ret = new byte[hexString.Length / 2];
            for (var i = 0; i < ret.Length; i++)
            {
                int high = hexString[i * 2];
                int low = hexString[i * 2 + 1];
                high = (high & 0xf) + ((high & 0x40) >> 6) * 9;
                low = (low & 0xf) + ((low & 0x40) >> 6) * 9;

                ret[i] = (byte)((high << 4) | low);
            }

            return ret;
        }
    }
}
