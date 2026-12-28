using Nikse.SubtitleEdit.Core.Cea608;

namespace LibSETests.Cea608;

public class CcRowTest
{
    // A malformed PAC indent could push Position out of the 32-column range and index
    // Chars[-1] / Chars[32]; the setter now clamps.
    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(31, 31)]
    [InlineData(32, 31)]
    [InlineData(100, 31)]
    public void PositionIsClampedToColumnRange(int set, int expected)
    {
        var row = new CcRow { Position = set };
        Assert.Equal(expected, row.Position);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(31)]
    public void ExtendedCharacterReplacesOnlyItsFallback(int column)
    {
        var row = new CcRow { Position = column - 1 };
        row.InsertChar('B');
        row.InsertChar(' ');
        row.InsertChar(0x98); // extended asterisk

        Assert.Equal("B", row.Chars[column - 1].Uchar);
        Assert.Equal("*", row.Chars[column].Uchar);
        Assert.Equal(31, row.Position);
    }

    [Fact]
    public void FirstBackspaceAfterFillingTheRowErasesTheLastColumn()
    {
        var row = new CcRow { Position = 30 };
        row.InsertChar('A');
        row.InsertChar('B');

        row.BackSpace();
        Assert.Equal("A", row.Chars[30].Uchar);
        Assert.Equal(Constants.EmptyChar, row.Chars[31].Uchar);
        row.BackSpace();
        Assert.Equal(Constants.EmptyChar, row.Chars[30].Uchar);
    }

    [Fact]
    public void MovingToTheLastColumnDoesNotCountAsWritingIt()
    {
        var row = new CcRow { Position = 30 };
        row.InsertChar('A');
        row.InsertChar('B');
        row.Position = 31;
        row.BackSpace();

        Assert.Equal(Constants.EmptyChar, row.Chars[30].Uchar);
        Assert.Equal("B", row.Chars[31].Uchar);
    }

    [Fact]
    public void InsertCharAtLastColumnDoesNotThrow()
    {
        var row = new CcRow { Position = 31 };
        row.InsertChar('A');
        Assert.Equal(31, row.Position);
    }

    [Fact]
    public void MoveCursorPastLastColumnClampsAndSetsPenState()
    {
        var row = new CcRow { Position = 30 };
        row.MoveCursor(10);
        Assert.Equal(31, row.Position);
    }

    [Fact]
    public void MoveCursorBeforeFirstColumnClamps()
    {
        var row = new CcRow { Position = 0 };
        row.MoveCursor(-3);
        Assert.Equal(0, row.Position);
    }
}
