using System.Text.Json;
using Nikse.SubtitleEdit.UiLogic.Translate;
using Nikse.SubtitleEdit.UiLogic.Translate.LlamaCppAdvanced;

namespace LibUiLogicTests.Translate;

/// <summary>
/// The look-ahead context of the advanced engines (lines after the batch) and the cap on the
/// total context size.
/// </summary>
public class AdvancedTranslatorContextTests
{
    private static TranslateRow Row(string text, string translation = "") => new() { Text = text, TranslatedText = translation };

    private static LlamaCppAdvancedProtocol.HistoryPair Pair(string source, string target = "") => new(source, target);

    [Fact]
    public void CollectFollowing_TakesTheNextN_NearestFirst_WithTranslationOnlyWhenPresent()
    {
        var rows = new List<TranslateRow>
        {
            Row("In the batch."),
            Row("Next one.", "Næste."),
            Row("After that."),
            Row("And then."),
            Row("Too far."),
        };

        var following = AdvancedTranslatorBase.CollectFollowing(rows, 1, followingLines: 3);

        Assert.Equal(new[] { "Next one.", "After that.", "And then." }, following.Select(p => p.Source));
        Assert.Equal("Næste.", following[0].Target);
        Assert.Equal(string.Empty, following[1].Target);
    }

    [Fact]
    public void CollectFollowing_SkipsRepeatsAndEmptyOverrideLines_AndStopsAtTheEnd()
    {
        var rows = new List<TranslateRow> { Row("Batch.") };
        for (var i = 0; i < 5; i++)
        {
            rows.Add(Row("{\\pos(10," + i + ")}Market"));
        }

        rows.Add(Row("{\\p1}m 0 0 l 10 10{\\p0}"));
        rows.Add(Row("Hello."));

        var following = AdvancedTranslatorBase.CollectFollowing(rows, 1, followingLines: 5);

        Assert.Equal(new[] { "Market", "Hello." }, following.Select(p => p.Source));
    }

    [Fact]
    public void CollectFollowing_Zero_SendsNothing()
    {
        var rows = new List<TranslateRow> { Row("A."), Row("B.") };
        Assert.Empty(AdvancedTranslatorBase.CollectFollowing(rows, 1, followingLines: 0));
    }

    [Fact]
    public void LimitContext_ZeroMeansNoLimit()
    {
        var history = new List<LlamaCppAdvancedProtocol.HistoryPair> { Pair("aaaa", "bbbb") };
        var following = new List<LlamaCppAdvancedProtocol.HistoryPair> { Pair("cccc") };

        var (h, f) = AdvancedTranslatorBase.LimitContext(history, following, 0);

        Assert.Single(h);
        Assert.Single(f);
    }

    [Fact]
    public void LimitContext_KeepsTheNearestLinesOnBothSides_AndKeepsTheirOrder()
    {
        // History is oldest first; following is nearest first. Each pair is 10 characters.
        var history = new List<LlamaCppAdvancedProtocol.HistoryPair> { Pair("h1___", "h1___"), Pair("h2___", "h2___"), Pair("h3___", "h3___") };
        var following = new List<LlamaCppAdvancedProtocol.HistoryPair> { Pair("f1________"), Pair("f2________"), Pair("f3________") };

        var (h, f) = AdvancedTranslatorBase.LimitContext(history, following, 45);

        Assert.Equal(new[] { "h2___", "h3___" }, h.Select(p => p.Source));
        Assert.Equal(new[] { "f1________", "f2________" }, f.Select(p => p.Source));
    }

    [Fact]
    public void LimitContext_ASideStopsAtItsFirstLineThatDoesNotFit_TheOtherSideGoesOn()
    {
        var history = new List<LlamaCppAdvancedProtocol.HistoryPair> { Pair("short", "x"), Pair(new string('a', 100), "b") };
        var following = new List<LlamaCppAdvancedProtocol.HistoryPair> { Pair("f1"), Pair("f2"), Pair("f3") };

        var (h, f) = AdvancedTranslatorBase.LimitContext(history, following, 20);

        Assert.Empty(h); // the nearest history line is too long, and nothing beyond it is taken
        Assert.Equal(3, f.Count);
    }

    [Fact]
    public void UserContent_WritesFollowingOnlyWhenThereIsSome()
    {
        var lines = new List<LlamaCppAdvancedProtocol.BatchLine> { new(1, "Hi.") };

        var without = LlamaCppAdvancedProtocol.BuildUserContent(new(), lines);
        Assert.DoesNotContain("following", without);

        var with = LlamaCppAdvancedProtocol.BuildUserContent(new(), lines, new() { Pair("Next.", "Næste."), Pair("Later.") });
        using var doc = JsonDocument.Parse(with);
        var following = doc.RootElement.GetProperty("following");
        Assert.Equal(2, following.GetArrayLength());
        Assert.Equal("Næste.", following[0].GetProperty("translation").GetString());
        Assert.False(following[1].TryGetProperty("translation", out _));
    }

    [Fact]
    public void SystemPrompt_ExplainsFollowingOnlyWhenItIsOn()
    {
        var off = LlamaCppAdvancedProtocol.BuildSystemPrompt("English", "Danish", new SeLlamaCppAdvanced { FollowingLines = 0 });
        var on = LlamaCppAdvancedProtocol.BuildSystemPrompt("English", "Danish", new SeLlamaCppAdvanced { FollowingLines = 3 });

        Assert.DoesNotContain("\"following\"", off);
        Assert.Contains("\"following\"", on);
    }
}
