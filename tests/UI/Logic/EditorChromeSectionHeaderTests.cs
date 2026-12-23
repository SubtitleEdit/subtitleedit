using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Logic;

public class EditorChromeSectionHeaderTests
{
    [AvaloniaTheory]
    [InlineData("tr-TR", "KULLANICI KELİME LİSTESİ")]
    [InlineData("invalid!", "KULLANıCı KELIME LISTESI")]
    [InlineData("", "KULLANıCı KELIME LISTESI")]
    public void MakeSectionHeader_UsesLanguageCultureOrInvariantFallback(string cultureName, string expected)
    {
        var language = Se.Language;
        var original = language.CultureName;
        try
        {
            language.CultureName = cultureName;
            var header = EditorChrome.MakeSectionHeader("Kullanıcı kelime listesi");
            Assert.Equal(expected, header.Text);
        }
        finally
        {
            language.CultureName = original;
        }
    }
}
