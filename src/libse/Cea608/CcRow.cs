namespace Nikse.SubtitleEdit.Core.Cea608
{
    public class CcRow
    {
        private int _position;
        // Column 32 is both the last place we can write and where the cursor
        // stays after filling the row. Only the latter has a cell to erase there.
        private bool _wroteLastColumn;

        // Clamp to the Chars column range so an out-of-range value (e.g. a malformed PAC indent) cannot index Chars out of bounds
        public int Position
        {
            get => _position;
            set
            {
                _wroteLastColumn = false;
                if (value < 0)
                {
                    _position = 0;
                }
                else if (value >= Constants.ScreenColCount)
                {
                    _position = Constants.ScreenColCount - 1;
                }
                else
                {
                    _position = value;
                }
            }
        }

        public PenState CurrentPenState = new PenState();

        public StyledUnicodeChar[] Chars { get; } =
        {
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
            new StyledUnicodeChar(),
        };

        public bool Equals(CcRow other)
        {
            for (var i = 0; i < Constants.ScreenColCount; i++)
            {
                if (!Chars[i].Equals(other.Chars[i]))
                {
                    if (!Chars[i].Equals(other.Chars[i]))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public void Copy(CcRow other)
        {
            _wroteLastColumn = false;
            for (var i = 0; i < Constants.ScreenColCount; i++)
            {
                Chars[i].Copy(other.Chars[i]);
            }
        }

        public int FirstNonEmpty()
        {
            for (var i = 0; i < Constants.ScreenColCount; i++)
            {
                if (!Chars[i].IsEmpty())
                {
                    return i;
                }
            }

            return -1;
        }

        public bool IsEmpty()
        {
            for (var i = 0; i < Constants.ScreenColCount; i++)
            {
                if (!Chars[i].IsEmpty())
                {
                    return false;
                }
            }

            return true;
        }

        public void MoveCursor(int relPos)
        {
            var newPos = Position + relPos;
            if (newPos < 0)
            {
                newPos = 0;
            }
            else if (newPos >= Constants.ScreenColCount)
            {
                newPos = Constants.ScreenColCount - 1;
            }

            if (relPos > 1)
            {
                // newPos is clamped above and Position is clamped by its setter, so the
                // range [Position + 1, newPos] is always within the Chars array
                for (var i = Position + 1; i < newPos + 1; i++)
                {
                    Chars[i].SetPenState(CurrentPenState);
                }
            }

            Position = newPos;
        }

        public void BackSpace()
        {
            if (!_wroteLastColumn)
            {
                MoveCursor(-1);
            }

            _wroteLastColumn = false;
            Chars[Position].SetChar(Constants.EmptyChar, CurrentPenState);
        }

        public void InsertChar(int b)
        {
            if (b >= 0x90)
            { // Extended char
                BackSpace();
            }

            var ch = GetCharForByte(b);
            WriteCell(ch);
        }

        public void InsertMidRowSpace()
        {
            WriteCell(Constants.MidRowSpace);
        }

        private void WriteCell(string ch)
        {
            Chars[Position].SetChar(ch, CurrentPenState);
            if (Position == Constants.ScreenColCount - 1)
            {
                _wroteLastColumn = true;
            }
            else
            {
                MoveCursor(1);
            }
        }

        /// <summary>
        /// Get Unicode Character from CEA-608 byte code.
        /// </summary>
        public static string GetCharForByte(int byteValue)
        {
            // One string per decoded character; the byte domain is small, so keep the strings.
            if (byteValue >= 0 && byteValue < CharForByteCache.Length)
            {
                return CharForByteCache[byteValue] ?? (CharForByteCache[byteValue] = MakeCharForByte(byteValue));
            }

            return MakeCharForByte(byteValue);
        }

        private static readonly string[] CharForByteCache = new string[256];

        private static string MakeCharForByte(int byteValue)
        {
            if (Constants.ExtendedCharCodes.TryGetValue(byteValue, out var v))
            {
                return char.ConvertFromUtf32(v);
            }

            return char.ConvertFromUtf32(byteValue);
        }

        public void ClearFromPos(int startPos)
        {
            _wroteLastColumn = false;
            for (var i = startPos; i < Constants.ScreenColCount; i++)
            {
                Chars[i].Reset();
            }
        }

        public void Clear()
        {
            ClearFromPos(0);
            Position = 0;
            CurrentPenState.Reset();
        }

        public void ClearToEndOfRow()
        {
            ClearFromPos(Position);
        }

        public void SetPenStyles(SerializedPenState styles)
        {
            CurrentPenState.SetStyles(styles);
            var currentChar = Chars[Position];
            currentChar.SetPenState(CurrentPenState);
        }
    }
}
