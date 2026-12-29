using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.Forms.FixCommonErrors;

namespace LibSETests.Forms.FixCommonErrors;

public class FixMusicNotationTest
{
    private static string Fix(string text)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(text, 0, 2000));
        new FixMusicNotation().Fix(subtitle, new EmptyFixCallback());
        return subtitle.Paragraphs[0].Text;
    }

    [Theory]
    [InlineData("Oh, f*** off.")]
    [InlineData("That's bullsh*t.")]
    [InlineData("What the f**k?")]
    [InlineData("What the ****?")]
    [InlineData("****ing hell!")]
    [InlineData("<i>You a**hole.</i>")]
    [InlineData("M*A*S*H is on.")]
    public void CensoredWord_KeepsItsAsterisks(string text)
    {
        Assert.Equal(text, Fix(text));
    }

    [Theory]
    [InlineData("* La la la *", "♪ La la la ♪")]
    [InlineData("*La la la*", "♪La la la♪")]
    [InlineData("** MUSIC **", "♪♪ MUSIC ♪♪")]
    [InlineData("**La la la.**", "♪♪La la la.♪♪")]
    [InlineData("<i>* La la la</i>", "<i>♪ La la la</i>")]
    [InlineData("* Oh, sh*t *", "♪ Oh, sh*t ♪")]
    public void MusicAsterisk_BecomesTheMusicSymbol(string text, string expected)
    {
        Assert.Equal(expected, Fix(text));
    }
}
