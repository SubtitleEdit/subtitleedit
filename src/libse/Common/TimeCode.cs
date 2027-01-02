using Nikse.SubtitleEdit.Core.SubtitleFormats;
using System;
using System.Globalization;

namespace Nikse.SubtitleEdit.Core.Common
{
    public class TimeCode
    {
        public static readonly char[] TimeSplitChars = { ':', ',', '.' };
        public const double BaseUnit = 1000.0; // Base unit of time

        public bool IsMaxTime => Math.Abs(TotalMilliseconds - MaxTimeTotalMilliseconds) < 0.01;
        // 99:59:59,999 - the "no time" marker (e.g. "--:--:--:--" in EBU STL, a new line after
        // the last one). Not a limit: real time codes may go past it, see MaxSupportedTotalMilliseconds.
        public const double MaxTimeTotalMilliseconds = 359999999; // new TimeCode(99, 59, 59, 999).TotalMilliseconds

        // 9999:59:59,999 (~416 days) - the largest time code SE holds (#16937). Players read SubRip,
        // WebVTT, TTML and ASSA hours with 3+ digits, e.g. for videos with huge start timestamps.
        public const double MaxSupportedTotalMilliseconds = 35999999999; // new TimeCode(9999, 59, 59, 999).TotalMilliseconds

        public static TimeCode FromSeconds(double seconds)
        {
            return new TimeCode(seconds * BaseUnit);
        }

        /// <summary>
        /// Parse time string to milliseconds, format: HH[:,.]MM[:,.]SS[:,.]MSec or MM[:,.]SS[:,.]MSec
        /// </summary>
        /// <param name="text">Time code as string.</param>
        /// <returns>Total milliseconds.</returns>
        public static double ParseToMilliseconds(string text)
        {
            return TryParseTimeParts(text, out var hours, out var minutes, out var seconds, out var milliseconds)
                ? new TimeSpan(0, hours, minutes, seconds, milliseconds).TotalMilliseconds
                : 0;
        }

        /// <summary>
        /// True when the text parses as a time code but is too large for TimeSpan/TimeCode.
        /// Text that does not parse at all is not out of range.
        /// </summary>
        internal static bool IsOutOfRangeTimeCode(string text)
        {
            if (!TryParseTimeParts(text, out var hours, out var minutes, out var seconds, out var milliseconds))
            {
                return false;
            }

            var totalMilliseconds = ((hours * 60L + minutes) * 60 + seconds) * 1000 + milliseconds;
            return Math.Abs(totalMilliseconds) > MaxSupportedTotalMilliseconds;
        }

        private static bool TryParseTimeParts(string text, out int hours, out int minutes, out int seconds, out int milliseconds)
        {
            hours = minutes = seconds = milliseconds = 0;
            Span<int> starts = stackalloc int[MaxTimeParts];
            Span<int> lengths = stackalloc int[MaxTimeParts];
            var count = SplitTimeParts(text, starts, lengths);
            var s = text.AsSpan();
            if (count == 4 && !int.TryParse(s.Slice(starts[0], lengths[0]), out hours))
            {
                return false;
            }

            var offset = count - 3;
            return (count == 3 || count == 4) &&
                   int.TryParse(s.Slice(starts[offset], lengths[offset]), out minutes) &&
                   int.TryParse(s.Slice(starts[offset + 1], lengths[offset + 1]), out seconds) &&
                   TryParsePaddedMilliseconds(s.Slice(starts[offset + 2], lengths[offset + 2]), out milliseconds);
        }

        public static double ParseHHMMSSFFToMilliseconds(string text)
        {
            return ParseHHMMSSFFToMilliseconds(text, Configuration.Settings.General.CurrentFrameRate);
        }

        public static double ParseHHMMSSFFToMilliseconds(string text, double frameRate)
        {
            var nominal = DropFrameTimeCode.NominalRate(frameRate);
            if (nominal != 0 && text?.Contains(';') == true)
            {
                try
                {
                    var negative = text.StartsWith("-", StringComparison.Ordinal);
                    var ms = DropFrameTimeCode.ToMilliseconds(negative ? text.Substring(1) : text, nominal);
                    return Math.Round(negative ? -ms : ms, MidpointRounding.AwayFromZero);
                }
                catch (Exception ex) when (ex is FormatException || ex is OverflowException)
                {
                    return 0;
                }
            }

            Span<int> starts = stackalloc int[MaxTimeParts];
            Span<int> lengths = stackalloc int[MaxTimeParts];
            var count = SplitTimeParts(text, starts, lengths);
            var s = text.AsSpan();

            if (count == 4)
            {
                if (int.TryParse(s.Slice(starts[0], lengths[0]), out var hours) &&
                    int.TryParse(s.Slice(starts[1], lengths[1]), out var minutes) &&
                    int.TryParse(s.Slice(starts[2], lengths[2]), out var seconds) &&
                    int.TryParse(s.Slice(starts[3], lengths[3]), out var frames))
                {
                    return new TimeCode(hours, minutes, seconds, SubtitleFormat.FramesToMillisecondsMax999(frames, frameRate)).TotalMilliseconds;
                }
            }
            return 0;
        }

        public static double ParseHHMMSSToMilliseconds(string text)
        {
            Span<int> starts = stackalloc int[MaxTimeParts];
            Span<int> lengths = stackalloc int[MaxTimeParts];
            var count = SplitTimeParts(text, starts, lengths);
            var s = text.AsSpan();

            if (count == 3)
            {
                if (int.TryParse(s.Slice(starts[0], lengths[0]), out var hours) &&
                    int.TryParse(s.Slice(starts[1], lengths[1]), out var minutes) &&
                    int.TryParse(s.Slice(starts[2], lengths[2]), out var seconds))
                {
                    return new TimeCode(hours, minutes, seconds, 0).TotalMilliseconds;
                }
            }

            return 0;
        }

        // One extra slot beyond the longest accepted shape (4 parts), so a 5th part is
        // representable and makes the count checks above fail like Split's array length did.
        private const int MaxTimeParts = 5;

        // Tokenizes like text.Split(TimeSplitChars, RemoveEmptyEntries) without allocating.
        // Returns the part count; more parts than fit are counted (not stored) so callers
        // still see "not 3/4 parts" for over-long inputs.
        private static int SplitTimeParts(string text, Span<int> starts, Span<int> lengths)
        {
            var count = 0;
            var start = -1;
            for (var i = 0; i <= text.Length; i++)
            {
                var isSeparator = i == text.Length || text[i] == ':' || text[i] == ',' || text[i] == '.';
                if (isSeparator)
                {
                    if (start >= 0)
                    {
                        if (count < starts.Length)
                        {
                            starts[count] = start;
                            lengths[count] = i - start;
                        }

                        count++;
                        start = -1;
                    }
                }
                else if (start < 0)
                {
                    start = i;
                }
            }

            return count;
        }

        // The fraction part parses like PadRight(3, '0') + int.TryParse always did: "5" -> 500,
        // "12" -> 120, three or more digits as-is. Padding into a stack buffer keeps the exact
        // historical semantics for odd inputs too - " " pads to " 00" (leading whitespace, parses
        // as 0) while "5 " pads to "5 0" (embedded whitespace, fails); a hand-rolled whitespace
        // check here previously got the all-whitespace case wrong.
        private static bool TryParsePaddedMilliseconds(ReadOnlySpan<char> part, out int milliseconds)
        {
            if (part.Length >= 3)
            {
                return int.TryParse(part, out milliseconds);
            }

            Span<char> padded = stackalloc char[3];
            part.CopyTo(padded);
            for (var i = part.Length; i < 3; i++)
            {
                padded[i] = '0';
            }

            return int.TryParse(padded, out milliseconds);
        }

        public TimeCode()
        {
        }

        public TimeCode(TimeSpan timeSpan)
        {
            TotalMilliseconds = timeSpan.TotalMilliseconds;
        }

        public TimeCode(double totalMilliseconds)
        {
            TotalMilliseconds = totalMilliseconds;
        }

        public TimeCode(int hours, int minutes, int seconds, int milliseconds)
        {
            TotalMilliseconds = hours * 60 * 60 * BaseUnit + minutes * 60 * BaseUnit + seconds * BaseUnit + milliseconds;
        }

        public int Hours
        {
            get
            {
                var ts = TimeSpan;
                return ts.Hours + ts.Days * 24;
            }
            set
            {
                var ts = TimeSpan;
                TotalMilliseconds = new TimeSpan(ts.Days, value, ts.Minutes, ts.Seconds, ts.Milliseconds).TotalMilliseconds;
            }
        }

        public int Minutes
        {
            get => TimeSpan.Minutes;
            set
            {
                var ts = TimeSpan;
                TotalMilliseconds = new TimeSpan(ts.Days, ts.Hours, value, ts.Seconds, ts.Milliseconds).TotalMilliseconds;
            }
        }

        public int Seconds
        {
            get => TimeSpan.Seconds;
            set
            {
                var ts = TimeSpan;
                TotalMilliseconds = new TimeSpan(ts.Days, ts.Hours, ts.Minutes, value, ts.Milliseconds).TotalMilliseconds;
            }
        }

        public int Milliseconds
        {
            get => TimeSpan.Milliseconds;
            set
            {
                var ts = TimeSpan;
                TotalMilliseconds = new TimeSpan(ts.Days, ts.Hours, ts.Minutes, ts.Seconds, value).TotalMilliseconds;
            }
        }

        public double TotalMilliseconds { get; set; }

        public double TotalSeconds
        {
            get => TotalMilliseconds / BaseUnit;
            set => TotalMilliseconds = value * BaseUnit;
        }

        public TimeSpan TimeSpan
        {
            get
            {
                if (TotalMilliseconds > MaxSupportedTotalMilliseconds || TotalMilliseconds < -MaxSupportedTotalMilliseconds)
                {
                    return new TimeSpan();
                }

                return TimeSpan.FromMilliseconds(TotalMilliseconds);
            }
            set => TotalMilliseconds = value.TotalMilliseconds;
        }

        public override string ToString() => ToString(false);

        public string ToString(bool localize)
        {
            var ts = TimeSpan;
            var decimalSeparator = localize ? CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator : ",";
            var s = FormatTime(ts.Hours + ts.Days * 24, 2, true, ts.Minutes, 2, true, ts.Seconds, 2, decimalSeparator, ts.Milliseconds);

            return PrefixSign(s);
        }

        public string ToShortString(bool localize = false)
        {
            // Runs for the grid's start/end/duration/gap cells on every repaint and for the
            // waveform paragraph labels on every frame. The previous version built the string
            // via interpolation - which on netstandard2.1 compiles to string.Format (boxing +
            // per-call format parsing) - plus a second interpolated "is this zero" sentinel
            // string per call; format into a stack buffer instead.
            var ts = TimeSpan;
            var decimalSeparator = localize ? CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator : ",";
            string s;
            if (ts.Minutes == 0 && ts.Hours == 0 && ts.Days == 0)
            {
                s = FormatTime(0, 0, false, 0, 0, false, ts.Seconds, 1, decimalSeparator, ts.Milliseconds);

                if (ts.Seconds == 0 && ts.Milliseconds == 0)
                {
                    return s; // no sign
                }
            }
            else if (ts.Hours == 0 && ts.Days == 0)
            {
                // never all-zero here: Minutes != 0 in this branch
                s = FormatTime(0, 0, false, ts.Minutes, 1, true, ts.Seconds, 2, decimalSeparator, ts.Milliseconds);
            }
            else
            {
                // never all-zero here: Hours/Days != 0 in this branch
                s = FormatTime(ts.Hours + ts.Days * 24, 1, true, ts.Minutes, 2, true, ts.Seconds, 2, decimalSeparator, ts.Milliseconds);
            }

            return PrefixSign(s);
        }

        // Formats [hours:][minutes:]seconds<separator>milliseconds. Negative components render
        // like "{value:00}" does ("-05"); PrefixSign then normalizes the sign as before.
        private static string FormatTime(int hours, int hoursMinDigits, bool includeHours,
            int minutes, int minutesMinDigits, bool includeMinutes,
            int seconds, int secondsMinDigits, string decimalSeparator, int milliseconds)
        {
            Span<char> buffer = stackalloc char[48 + decimalSeparator.Length];
            var pos = 0;
            if (includeHours)
            {
                pos = WriteInt(buffer, pos, hours, hoursMinDigits);
                buffer[pos++] = ':';
            }

            if (includeMinutes)
            {
                pos = WriteInt(buffer, pos, minutes, minutesMinDigits);
                buffer[pos++] = ':';
            }

            pos = WriteInt(buffer, pos, seconds, secondsMinDigits);
            foreach (var c in decimalSeparator)
            {
                buffer[pos++] = c;
            }

            pos = WriteInt(buffer, pos, milliseconds, 3);
            return new string(buffer.Slice(0, pos));
        }

        private static int WriteInt(Span<char> buffer, int pos, int value, int minDigits)
        {
            if (value < 0)
            {
                buffer[pos++] = '-';
                value = -value;
            }

            var digits = 1;
            for (var v = value; v >= 10; v /= 10)
            {
                digits++;
            }

            if (digits < minDigits)
            {
                digits = minDigits;
            }

            for (var i = pos + digits - 1; i >= pos; i--)
            {
                buffer[i] = (char)('0' + value % 10);
                value /= 10;
            }

            return pos + digits;
        }

        public string ToShortStringHHMMSSFF()
        {
            var s = ToHHMMSSFF();
            var pre = string.Empty;
            if (s.StartsWith('-'))
            {
                pre = "-";
                s = s.TrimStart('-');
            }

            var j = 0;
            var len = s.Length;
            while (j + 6 < len && s[j] == '0' && s[j + 1] == '0' && s[j + 2] == ':')
            {
                j += 3;
            }
            s = j > 0 ? s.Substring(j) : s;
            return pre + s;
        }

        public string ToHHMMSSFF() => ToFrameString(':');

        public string ToHHMMSS() => ToFrameString(':', includeFrames: false);

        public string ToHHMMSSFFDropFrame()
        {
            var nominal = DropFrameTimeCode.NominalRate(Configuration.Settings.General.CurrentFrameRate);
            return nominal == 0 ? ToFrameString(';') : PrefixSign(DropFrameTimeCode.Format(Math.Abs(TotalMilliseconds), nominal, ';'));
        }

        public string ToSSFF() => ToFrameString(':', includeHoursAndMinutes: false);

        public string ToHHMMSSPeriodFF() => ToFrameString('.');

        // The five frame-based formats above were five copies of this method that differed only
        // in the separator and which components they include - including the "rounds up to a whole
        // second" carry, which is easy to get subtly wrong in one copy only.
        private string ToFrameString(char frameSeparator, bool includeHoursAndMinutes = true, bool includeFrames = true)
        {
            var ts = TimeSpan;
            var frameRate = Configuration.Settings.General.CurrentFrameRate;
            var frames = Math.Round(ts.Milliseconds / (BaseUnit / frameRate));

            string s;
            if (frames >= frameRate - 0.001)
            {
                // Carry into the next second. ToSSFF deliberately does not carry into
                // minutes/hours, matching what it did as a separate method.
                if (includeHoursAndMinutes)
                {
                    var newTs = ts.Add(new TimeSpan(0, 0, 1));
                    s = FormatFrameTime(newTs.Days * 24 + newTs.Hours, newTs.Minutes, newTs.Seconds, 0, frameSeparator, true, includeFrames);
                }
                else
                {
                    s = FormatFrameTime(0, 0, ts.Seconds + 1, 0, frameSeparator, false, includeFrames);
                }
            }
            else
            {
                // ToHHMMSS drops the frame component entirely, so it never computed one.
                var frameComponent = includeFrames ? SubtitleFormat.MillisecondsToFramesMaxFrameRate(ts.Milliseconds) : 0;
                s = includeHoursAndMinutes
                    ? FormatFrameTime(ts.Days * 24 + ts.Hours, ts.Minutes, ts.Seconds, frameComponent, frameSeparator, true, includeFrames)
                    : FormatFrameTime(0, 0, ts.Seconds, frameComponent, frameSeparator, false, includeFrames);
            }

            return PrefixSign(s);
        }

        // Formats [hh:mm:]ss[<separator>ff] for the frame-based display family above. Same
        // stack-buffer approach as FormatTime: these run for every start/end/duration/gap cell
        // repaint when the HH:MM:SS:FF time format is active, and the interpolated strings they
        // replace compile to string.Format on netstandard2.1 (boxed ints + format parsing).
        private static string FormatFrameTime(int hours, int minutes, int seconds, int frames,
            char frameSeparator, bool includeHoursAndMinutes = true, bool includeFrames = true)
        {
            Span<char> buffer = stackalloc char[40];
            var pos = 0;
            if (includeHoursAndMinutes)
            {
                pos = WriteInt(buffer, pos, hours, 2);
                buffer[pos++] = ':';
                pos = WriteInt(buffer, pos, minutes, 2);
                buffer[pos++] = ':';
            }

            pos = WriteInt(buffer, pos, seconds, 2);
            if (includeFrames)
            {
                buffer[pos++] = frameSeparator;
                pos = WriteInt(buffer, pos, frames, 2);
            }

            return new string(buffer.Slice(0, pos));
        }

        // The negative path used to be $"-{time.RemoveChar('-')}", which allocated a char[], the
        // stripped string and the interpolated result on top of the string being fixed up - 208
        // bytes where the positive path costs 48. Write the sign and the kept characters straight
        // into one buffer instead. The formatters above never produce a time longer than their
        // stack buffers, so a rented span is not worth it.
        private string PrefixSign(string time)
        {
            if (TotalMilliseconds >= 0)
            {
                return time;
            }

            const int maxStackChars = 64;
            if (time.Length >= maxStackChars)
            {
                return "-" + time.RemoveChar('-'); // not reachable from the formatters; no unbounded stackalloc
            }

            Span<char> buffer = stackalloc char[time.Length + 1];
            buffer[0] = '-';
            var pos = 1;
            foreach (var c in time)
            {
                if (c != '-')
                {
                    buffer[pos++] = c;
                }
            }

            return new string(buffer.Slice(0, pos));
        }

        public string ToDisplayString()
        {
            if (IsMaxTime)
            {
                return "-";
            }

            if (Configuration.Settings?.General.UseTimeFormatHHMMSSFF == true)
            {
                return ToHHMMSSFF();
            }

            return ToString(true);
        }

        public string ToShortDisplayString()
        {
            if (IsMaxTime)
            {
                return "-";
            }

            if (Configuration.Settings?.General.UseTimeFormatHHMMSSFF == true)
            {
                return ToShortStringHHMMSSFF();
            }

            return ToShortString(true);
        }
    }
}
