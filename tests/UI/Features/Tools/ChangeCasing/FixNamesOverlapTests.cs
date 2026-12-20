using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Tools.ChangeCasing;

namespace UITests.Features.Tools.ChangeCasing;

public class FixNamesOverlapTests
{
    [Theory]
    [InlineData("PayPal or Paypal", "PayPal or Paypal")]
    [InlineData("PayPal or Paypal or paypal", "PayPal or Paypal or PayPal")]
    [InlineData("Cape Cod and cod", "Cape Cod and COD")]
    [InlineData("2 < cod > 1", "2 < COD > 1")]
    [InlineData("cape cod and cod", "Cape Cod and COD")]
    [InlineData("Leonardo da Vinci and da vinci", "Leonardo da Vinci and Da Vinci")]
    [InlineData("<i>cape cod</i> or <b>cod</b>", "<i>Cape Cod</i> or <b>COD</b>")]
    [InlineData("Cape <i>Cod</i> and cod", "Cape <i>Cod</i> and COD")]
    [InlineData("cape\r\ncod and cod", "Cape\r\nCod and COD")]
    [InlineData(@"{\an8}cape {\i1}cod{\i0}", @"{\an8}Cape {\i1}Cod{\i0}")]
    [InlineData("<font face=\"cod\">pay<i>pal</i></font>", "<font face=\"cod\">Pay<i>Pal</i></font>")]
    public void PreservesFullNamesAndExactVariantsOnRepeatedRuns(string input, string expected)
    {
        var matcher = new FixNamesLogic(["COD", "Cape Cod", "Da Vinci", "Leonardo da Vinci", "PayPal", "Paypal"]);
        string Fix(string text)
        {
            var subtitle = new Subtitle();
            subtitle.Paragraphs.Add(new Paragraph(text, 0, 1000));
            var selected = matcher.FindNames(subtitle, "en_US").Where(n => n.IsChecked).Select(n => n.Name).ToHashSet();
            return matcher.Apply(text, selected);
        }

        Assert.Equal(expected, Fix(input));
        Assert.Equal(expected, Fix(expected));
    }

    [Fact]
    public void UnselectedFullNameStillProtectsItsParts()
    {
        var matcher = new FixNamesLogic(["COD", "Cape Cod"]);
        Assert.Equal("cape cod and COD", matcher.Apply("cape cod and cod", new HashSet<string> { "COD" }));
    }
}
