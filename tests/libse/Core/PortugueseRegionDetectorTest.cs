using Nikse.SubtitleEdit.Core.Common;

namespace LibSETests.Core;

// pt-BR vs pt-PT after the language detection has said "pt" (#16699).
public class PortugueseRegionDetectorTest
{
    private const string Brazilian =
        "Me diga onde você está.\n" +
        "Estou esperando o ônibus faz uma hora.\n" +
        "Meu celular morreu, cadê o carregador?\n" +
        "Ela está falando com o garoto no banheiro.\n" +
        "Te vejo amanhã, tchau!";

    private const string European =
        "Diga-me onde estás.\n" +
        "Estou à espera do autocarro há uma hora.\n" +
        "O meu telemóvel morreu, onde está o carregador?\n" +
        "Ela está a falar com o miúdo na casa de banho.\n" +
        "Vemo-nos amanhã, a equipa é fixe!";

    [Fact]
    public void Detect_Brazilian()
    {
        Assert.Equal(PortugueseRegionDetector.Brazil, PortugueseRegionDetector.Detect(Brazilian));
    }

    [Fact]
    public void Detect_European()
    {
        Assert.Equal(PortugueseRegionDetector.Portugal, PortugueseRegionDetector.Detect(European));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("Olá, tudo bem? Vamos ao cinema hoje à noite.")] // no regional marker
    [InlineData("Estou esperando o ônibus.\nEstou à espera do autocarro.")] // one of each
    public void Detect_Unclear_ReturnsNull(string? text)
    {
        Assert.Null(PortugueseRegionDetector.Detect(text!));
    }

    [Fact]
    public void Detect_SentenceStartingWithSe_IsNotBrazilian()
    {
        // "Se" (if) starts sentences in both variants - only "Me"/"Te"/"Lhe" count.
        Assert.Null(PortugueseRegionDetector.Detect("Se ele vier, vamos.\nSe chover, ficamos.\nSe quiseres, vamos."));
    }

    [Fact]
    public void LanguageDetection_RemembersRegion()
    {
        var subtitle = new Subtitle();
        foreach (var line in Brazilian.Split('\n'))
        {
            subtitle.Paragraphs.Add(new Paragraph(line, subtitle.Paragraphs.Count * 3000, subtitle.Paragraphs.Count * 3000 + 2500));
        }

        Assert.Equal("pt", LanguageAutoDetect.AutoDetectGoogleLanguage(subtitle));
        Assert.Equal(PortugueseRegionDetector.Brazil, LanguageAutoDetect.LastDetectedPortugueseRegion);
    }

    [Fact]
    public void Detect_WordsEndAtNonLetters_IgnoringCase()
    {
        // Digits, punctuation and tags end a word; case does not matter.
        Assert.Equal(PortugueseRegionDetector.Brazil, PortugueseRegionDetector.Detect("ÔNIBUS,trem2<i>celular</i>"));
    }

    [Fact]
    public void Detect_ListedWordInsideLongerWord_DoesNotCount()
    {
        Assert.Null(PortugueseRegionDetector.Detect("ônibusx xtrem celularesx tremor"));
    }
}
