using System;
using Nikse.SubtitleEdit.Core.Common.TextLengthCalculator;

namespace Nikse.SubtitleEdit.Core.Common
{
    public class Paragraph 
    {
        public int Number { get; set; }

        public string Text { get; set; }

        public TimeCode StartTime { get; set; }

        public TimeCode EndTime { get; set; }

        public TimeCode Duration => new TimeCode(EndTime.TotalMilliseconds - StartTime.TotalMilliseconds);
        public double DurationTotalMilliseconds => EndTime.TotalMilliseconds - StartTime.TotalMilliseconds;
        public double DurationTotalSeconds => (EndTime.TotalMilliseconds - StartTime.TotalMilliseconds) / TimeCode.BaseUnit;

        public bool Forced { get; set; }

        /// <summary>
        /// Extra info (style name for ASSA).
        /// </summary>
        public string Extra { get; set; }

        public bool IsComment { get; set; }

        public string Actor { get; set; }
        public string Region { get; set; }
        public string ImscImportedAlignment { get; set; }
        public bool NVivoHasExplicitEndTime { get; set; }

        /// <summary>
        /// Margins of this paragraph. The unit depends on the format it was read from, see <see cref="Common.Margin"/>.
        /// </summary>
        public Margin Margin { get; set; }

        public string Effect { get; set; }

        public int Layer { get; set; }

        /// <summary>
        /// Identity of this paragraph, stable for its lifetime. Nullable so a paragraph can
        /// explicitly carry "no id".
        /// </summary>
        /// <remarks>
        /// A Guid rather than its string form: the value lives inline in the object, so reading a
        /// subtitle no longer allocates a 36-char string per paragraph (~96 bytes each - a
        /// measurable share of the allocation for loading a large file), and the callers that
        /// compared ids no longer round-trip through string.
        /// </remarks>
        public Guid? Id { get; }

        public string Language { get; set; }

        public string Style { get; set; }

        public bool NewSection { get; set; }

        public string Bookmark { get; set; }

        /// <summary>Which of the three bookmark colors (0-2) the bookmark uses.</summary>
        public int BookmarkColor { get; set; }

        public bool IsDefault => Math.Abs(StartTime.TotalMilliseconds) < 0.01 && Math.Abs(EndTime.TotalMilliseconds) < 0.01 && string.IsNullOrEmpty(Text);

        // Ids only have to be unique within this process - they are compared, never persisted - so
        // they do not need Guid.NewGuid's cryptographic randomness, which costs ~200 ns on macOS
        // (about 90 % of building a paragraph from a grid row, paid per line on every
        // GetUpdateSubtitle, preview refresh and file load). An RFC 9562 version 8 ("custom")
        // Guid instead: a counter in the first 60 bits and a per-process random tail. The version
        // nibble can never be 4, so these never equal a random Guid.NewGuid() either - the grid
        // rows, which share the id space (SubtitleLineViewModel), still use those.
        private static readonly ulong IdRandomTail = CreateIdRandomTail();
        private static long _idCounter;

        private static ulong CreateIdRandomTail()
        {
            Span<byte> bytes = stackalloc byte[16];
            Guid.NewGuid().TryWriteBytes(bytes);
            var tail = BitConverter.ToUInt64(bytes.Slice(8));

            // RFC 9562 variant bits (10xx) in the top of byte 8.
            return (tail & 0x3FFF_FFFF_FFFF_FFFFUL) | 0x8000_0000_0000_0000UL;
        }

        private static Guid GenerateId()
        {
            var counter = (ulong)System.Threading.Interlocked.Increment(ref _idCounter);
            var tail = IdRandomTail;
            return new Guid(
                (uint)(counter >> 28),
                (ushort)(counter >> 12),
                (ushort)(0x8000 | (counter & 0x0FFF)), // version 8
                (byte)(tail >> 56), (byte)(tail >> 48), (byte)(tail >> 40), (byte)(tail >> 32),
                (byte)(tail >> 24), (byte)(tail >> 16), (byte)(tail >> 8), (byte)tail);
        }

        public Paragraph() : this(new TimeCode(), new TimeCode(), string.Empty)
        {
        }

        public Paragraph(TimeCode startTime, TimeCode endTime, string text)
        {
            StartTime = startTime;
            EndTime = endTime;
            Text = text;
            Margin = new Margin();
            Id = GenerateId();
        }

        public Paragraph(Paragraph paragraph, bool generateNewId = true)
        {
            Number = paragraph.Number;
            Text = paragraph.Text;
            StartTime = new TimeCode(paragraph.StartTime.TotalMilliseconds);
            EndTime = new TimeCode(paragraph.EndTime.TotalMilliseconds);
            Forced = paragraph.Forced;
            Extra = paragraph.Extra;
            IsComment = paragraph.IsComment;
            Actor = paragraph.Actor;
            Region = paragraph.Region;
            ImscImportedAlignment = paragraph.ImscImportedAlignment;
            NVivoHasExplicitEndTime = paragraph.NVivoHasExplicitEndTime;
            Margin = new Margin(paragraph.Margin);
            Effect = paragraph.Effect;
            Layer = paragraph.Layer;
            Id = generateNewId ? GenerateId() : paragraph.Id;
            Language = paragraph.Language;
            Style = paragraph.Style;
            NewSection = paragraph.NewSection;
            Bookmark = paragraph.Bookmark;
            BookmarkColor = paragraph.BookmarkColor;
        }

        public Paragraph(string text, double startTotalMilliseconds, double endTotalMilliseconds)
            : this(new TimeCode(startTotalMilliseconds), new TimeCode(endTotalMilliseconds), text)
        {
        }

        public void Adjust(double factor, double adjustmentInSeconds)
        {
            if (StartTime.IsMaxTime)
            {
                return;
            }

            StartTime.TotalMilliseconds = StartTime.TotalMilliseconds * factor + adjustmentInSeconds * TimeCode.BaseUnit;
            EndTime.TotalMilliseconds = EndTime.TotalMilliseconds * factor + adjustmentInSeconds * TimeCode.BaseUnit;
        }

        public override string ToString()
        {
            return $"{StartTime} --> {EndTime} {Text}";
        }

        public int NumberOfLines => Utilities.GetNumberOfLines(Text);

        public double WordsPerMinute
        {
            get
            {
                if (string.IsNullOrEmpty(Text))
                {
                    return 0;
                }

                // Same guard as GetCharactersPerSecond: a zero or negative duration would give
                // infinity/a negative rate, which poisons the min/max/average of every statistics
                // report that sums this up.
                if (DurationTotalMilliseconds < 1)
                {
                    return 999;
                }

                return 60.0 / DurationTotalSeconds * Text.CountWords();
            }
        }

        public double GetCharactersPerSecond()
        {
            return GetCharactersPerSecond(CalcFactory.MakeCalculator(Configuration.Settings.General.CpsLineLengthStrategy));
        }

        public double GetCharactersPerSecond(ICalcLength calc)
        {
            if (DurationTotalMilliseconds < 1)
            {
                return 999;
            }

            return (double)calc.CountCharacters(Text, true) / DurationTotalSeconds;
        }
    }
}
