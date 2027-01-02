using System;

namespace Nikse.SubtitleEdit.Core.Common
{
    /// <summary>
    /// Margins of a <see cref="Paragraph"/>. Kept as text because the unit depends on the format the
    /// paragraph was read from: pixels for ASSA/SSA, a percentage for PAC and a teletext row
    /// (in <see cref="Vertical"/>) for EBU STL, EBU-TT and DVB teletext. Null means not set.
    /// </summary>
    public class Margin
    {
        public string Left { get; set; }

        public string Right { get; set; }

        public string Vertical { get; set; }

        public Margin()
        {
        }

        public Margin(Margin margin)
        {
            if (margin == null)
            {
                throw new ArgumentNullException(nameof(margin));
            }

            Left = margin.Left;
            Right = margin.Right;
            Vertical = margin.Vertical;
        }
    }
}
