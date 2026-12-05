using System.Text;
using Nikse.SubtitleEdit.UiLogic.SpellCheck;

namespace LibUiLogicTests.SpellCheck;

/// <summary>
/// mk_MK.aff declares "SET microsoft-cp1251", a name native Hunspell knows but WeCantSpell.Hunspell
/// does not - it fell back to ISO-8859-1 and no Macedonian word ever matched (#17378).
/// </summary>
public class HunspellEncodingNameTests
{
    [Theory]
    [InlineData("SET microsoft-cp1251\r\nTRY abc\r\n", "SET windows-1251\r\nTRY abc\r\n")]
    [InlineData("SET cp1251\nTRY abc\n", "SET windows-1251\nTRY abc\n")]
    [InlineData("# header\nSET Microsoft-CP1250 \nTRY abc", "# header\nSET windows-1250\nTRY abc")]
    [InlineData("SET UTF-8\nTRY abc\n", "SET UTF-8\nTRY abc\n")]
    [InlineData("SET ISO8859-1\r\n", "SET ISO8859-1\r\n")]
    [InlineData("TRY abc\n", "TRY abc\n")]
    public void NormalizeEncodingName_RewritesOnlyWindowsCodePageAliases(string input, string expected)
    {
        var output = SpellChecker.NormalizeEncodingName(Encoding.ASCII.GetBytes(input));

        Assert.Equal(expected, Encoding.ASCII.GetString(output));
    }

    [Fact]
    public void MicrosoftCp1251Dictionary_AcceptsCyrillicWords()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var cp1251 = Encoding.GetEncoding(1251);
        var folder = Path.Combine(Path.GetTempPath(), "se-hunspell-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var dic = Path.Combine(folder, "mk_MK.dic");
            File.WriteAllBytes(dic, cp1251.GetBytes("3\r\nсакам\r\nсладолед\r\nповеќе\r\n"));
            File.WriteAllBytes(Path.Combine(folder, "mk_MK.aff"), cp1251.GetBytes("SET microsoft-cp1251\r\nTRY аеноиср\r\n\r\n"));

            var spellChecker = new SpellChecker();
            Assert.True(spellChecker.Initialize(dic, "mk"));
            Assert.True(spellChecker.DoSpell("сакам"));
            Assert.True(spellChecker.DoSpell("повеќе"));
            Assert.False(spellChecker.DoSpell("сакамм"));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
