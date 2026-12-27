using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.RemoveTextForHearingImpaired;
using SeConv.Core;
using Xunit;

namespace SeConvTests.Core;

public class RemoveTextForHiInterjectionsTest : IDisposable
{
    private readonly bool _savedInterjections = Configuration.Settings.RemoveTextForHearingImpaired.RemoveInterjections;
    private readonly bool _savedSeparateLine = Configuration.Settings.RemoveTextForHearingImpaired.RemoveInterjectionsOnlyOnSeparateLine;

    public void Dispose()
    {
        Configuration.Settings.RemoveTextForHearingImpaired.RemoveInterjections = _savedInterjections;
        Configuration.Settings.RemoveTextForHearingImpaired.RemoveInterjectionsOnlyOnSeparateLine = _savedSeparateLine;
    }

    private static List<string> Run(bool interjections, bool onlySeparateLine, params string[] texts)
    {
        Configuration.Settings.RemoveTextForHearingImpaired.RemoveInterjections = interjections;
        Configuration.Settings.RemoveTextForHearingImpaired.RemoveInterjectionsOnlyOnSeparateLine = onlySeparateLine;

        var subtitle = new Subtitle();
        for (var i = 0; i < texts.Length; i++)
        {
            subtitle.Paragraphs.Add(new Paragraph(texts[i], i * 3000, i * 3000 + 2000));
        }

        subtitle.Renumber();
        LibSEIntegration.ApplyOperations(subtitle, new List<string> { "RemoveTextForHI" });
        return subtitle.Paragraphs.Select(p => p.Text).ToList();
    }

    private static readonly string[] English =
    [
        "Oh, I didn't see you there.",
        "Uh...",
        "Where are you going with that?",
        "They have been waiting for you.",
    ];

    [Fact]
    public void InterjectionsOn_RemovesThemAndTheEmptiedCue()
    {
        Assert.Equal(
            ["I didn't see you there.", "Where are you going with that?", "They have been waiting for you."],
            Run(true, false, English));
    }

    [Fact]
    public void InterjectionsOff_KeepsThem()
    {
        Assert.Equal(English, Run(false, false, English));
    }

    [Fact]
    public void OnlyOnSeparateLine_KeepsInlineInterjections()
    {
        Assert.Equal(
            ["Oh, I didn't see you there.", "Where are you going with that?", "They have been waiting for you."],
            Run(true, true, English));
    }

    [Fact]
    public void Norwegian_UsesTheBokmaalList()
    {
        string[] texts =
        [
            "Uffda, jeg vet ikke hva jeg skal gjøre nå.",
            "Hvorfor kan du ikke bare være hjemme?",
            "Det er ikke noe jeg har lyst til å snakke om.",
            "Hva mener du med det? Jeg må gå nå.",
        ];

        Assert.Equal("Jeg vet ikke hva jeg skal gjøre nå.", Run(true, false, texts)[0]);
    }

    [Fact]
    public void Find_UnknownLanguage_ReturnsNull()
    {
        Assert.Null(DefaultInterjections.Find("xx"));
        Assert.Null(DefaultInterjections.Find(null));
        Assert.Same(DefaultInterjections.All["nb"], DefaultInterjections.Find("no"));
    }
}
