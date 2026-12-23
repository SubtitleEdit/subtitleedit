using Nikse.SubtitleEdit.Core.Common.TextLengthCalculator;

namespace Tests.Common;

public class YttSpanCountTest
{
    [Theory]
    [InlineData("<s>Hello</s> world!")]
    [InlineData("Hello <s p=\"2\">world</s>!")]
    [InlineData("<s t=\"500\">Hello </s><s p=\"3\" t=\"900\"><i>world</i></s>!")]
    public void CountCharacters_IgnoresSpanMarkup(string text)
    {
        Assert.Equal("Hello world!", CalcFactory.RemoveTags(text));
        foreach (var calculator in CalcFactory.Calculators)
        {
            foreach (var forCps in new[] { false, true })
            {
                Assert.Equal(calculator.CountCharacters("Hello world!", forCps), calculator.CountCharacters(text, forCps));
            }
        }
    }

    [Theory]
    [InlineData("<sound>")]
    [InlineData("a <s p=\"2\"")]
    public void RemoveTags_PreservesUnrelatedOrIncompleteText(string text)
    {
        Assert.Equal(text, CalcFactory.RemoveTags(text));
    }
}
