using System;

namespace Nikse.SubtitleEdit.Core.Common
{
    /// <summary>
    /// Margins of a <see cref="Paragraph"/>. Kept as text because the unit depends on the format the
    /// paragraph was read from: pixels for ASSA/SSA, a percentage for PAC and a teletext row
    /// (in <see cref="Vertical"/>) for EBU STL, EBU-TT and DVB teletext. Null means not set.
    /// </summary>
    /// <remarks>
    /// Immutable: to change one margin, assign the result of a With method back to
    /// <see cref="Paragraph.Margin"/>.
    /// </remarks>
    public readonly struct Margin : IEquatable<Margin>
    {
        public string Left { get; }

        public string Right { get; }

        public string Vertical { get; }

        public Margin(string left = null, string right = null, string vertical = null)
        {
            Left = left;
            Right = right;
            Vertical = vertical;
        }

        public Margin WithLeft(string left) => new Margin(left, Right, Vertical);

        public Margin WithRight(string right) => new Margin(Left, right, Vertical);

        public Margin WithVertical(string vertical) => new Margin(Left, Right, vertical);

        public bool Equals(Margin other) => Left == other.Left && Right == other.Right && Vertical == other.Vertical;

        public override bool Equals(object obj) => obj is Margin other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Left, Right, Vertical);

        public static bool operator ==(Margin left, Margin right) => left.Equals(right);

        public static bool operator !=(Margin left, Margin right) => !left.Equals(right);
    }
}
