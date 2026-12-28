using Nikse.SubtitleEdit.Core.Cea608;

namespace LibSETests.Cea608;

public class CcDataC608ParserTest
{
    [Theory]
    [InlineData(0x41, 0x00)]
    [InlineData(0x7f, 0x10)]
    [InlineData(0x6a, 0x14)]
    [InlineData(0x41, 0x1f)]
    public void ParseCharsIgnoresControlByteAfterBasicCharacter(int first, int second)
    {
        var parser = new CcDataC608Parser();

        Assert.Equal(new[] { first }, parser.ParseChars(first, second));
    }

    [Theory]
    [InlineData(0x20)]
    [InlineData(0x7f)]
    public void ParseCharsKeepsSecondBasicCharacter(int second)
    {
        var parser = new CcDataC608Parser();

        Assert.Equal(new[] { 0x41, second }, parser.ParseChars(0x41, second));
    }
}
