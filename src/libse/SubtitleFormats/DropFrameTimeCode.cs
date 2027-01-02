using System;
using System.Globalization;

namespace Nikse.SubtitleEdit.Core.SubtitleFormats
{
    /// <summary>Drop-frame labels skip numbers, while the underlying frames stay consecutive.</summary>
    public static class DropFrameTimeCode
    {
        public static int NominalRate(double rate) =>
            Math.Abs(rate - 29.97) < 0.001 ? 30 : Math.Abs(rate - 59.94) < 0.001 ? 60 : 0;

        internal static long LabelNumber(long frame, int nominal)
        {
            var skipped = nominal / 15;
            var fullMinute = nominal * 60;
            var shortMinute = fullMinute - skipped;
            var block = fullMinute + 9 * shortMinute;
            var remainder = frame % block;
            var shortMinutes = remainder < fullMinute ? 0 : 1 + (remainder - fullMinute) / shortMinute;
            return frame + skipped * (9 * (frame / block) + shortMinutes);
        }

        internal static long FrameNumber(int hours, int minutes, int seconds, int frames, int nominal)
        {
            var totalMinutes = hours * 60L + minutes;
            var skipped = nominal / 15;
            // Some older files name a skipped label. Advance to the first legal frame.
            if (totalMinutes % 10 != 0 && seconds == 0)
            {
                frames = Math.Max(skipped, frames);
            }

            return (totalMinutes * 60 + seconds) * nominal + frames - skipped * (totalMinutes - totalMinutes / 10);
        }

        // The editor can use a nominal SMPTE clock. Media metadata always uses real time.
        private static int MillisecondsPerNominalSecond(int nominal) =>
            SubtitleFormat.IsSmpteTimeCodeClock(nominal * 1000.0 / 1001) ? 1000 : 1001;

        internal static string Format(double milliseconds, int nominal, char separator)
        {
            var unit = MillisecondsPerNominalSecond(nominal);
            var frame = (long)Math.Round(Math.Max(0, milliseconds) * nominal / unit, MidpointRounding.AwayFromZero);
            var label = LabelNumber(frame, nominal);
            var seconds = label / nominal;
            return FormattableString.Invariant($"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}{separator}{label % nominal:00}");
        }

        public static double ToMilliseconds(string text, int nominal, bool mediaTime = false)
        {
            var parts = text.Split(':', ';', '.');
            if (parts.Length != 4 || (nominal != 30 && nominal != 60))
            {
                throw new FormatException("Invalid drop-frame time code: " + text);
            }

            var hours = int.Parse(parts[0], CultureInfo.InvariantCulture);
            var minutes = int.Parse(parts[1], CultureInfo.InvariantCulture);
            var seconds = int.Parse(parts[2], CultureInfo.InvariantCulture);
            var frames = int.Parse(parts[3], CultureInfo.InvariantCulture);
            if (hours < 0 || minutes < 0 || minutes >= 60 || seconds < 0 || seconds >= 60 || frames < 0 || frames >= nominal)
            {
                throw new FormatException("Invalid drop-frame time code: " + text);
            }

            var frame = FrameNumber(hours, minutes, seconds, frames, nominal);
            var unit = mediaTime ? 1001 : MillisecondsPerNominalSecond(nominal);
            return frame * (double)unit / nominal;
        }
    }
}
