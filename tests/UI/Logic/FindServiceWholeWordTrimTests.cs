using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Features.Edit.Replace;
using Nikse.SubtitleEdit.Features.Main;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

/// <summary>
/// #17499: a word copied with its trailing space ("você ") and searched with Whole word only matched
/// where a space followed, so Replace all skipped "você," "você." and "você" at a line end and
/// reported a single replacement. Whole word (not regex) now ignores white space at the edges.
/// </summary>
public class FindServiceWholeWordTrimTests : TestWithFreshSettings
{
    private static List<string> Lines() =>
    [
        "Onde está você?",
        "<i>você</i> sabe.",
        "-Sim, você.\n-Não, você!",
        "você, você e você",
    ];

    [Theory]
    [InlineData("você")]
    [InlineData("você ")]
    [InlineData(" você")]
    [InlineData(" você\t")]
    public void ReplaceAll_WholeWord_IgnoresEdgeWhiteSpace(string search)
    {
        var lines = Lines();
        var service = new FindService();
        service.Initialize(lines, 0, true, FindService.FindMode.CaseSensitive);

        var count = service.ReplaceAll(search, "tu");

        Assert.Equal(7, count);
        Assert.Equal(
            new List<string> { "Onde está tu?", "<i>tu</i> sabe.", "-Sim, tu.\n-Não, tu!", "tu, tu e tu" },
            lines);
    }

    [Fact]
    public void ReplaceAll_WholeWord_TrimsReplacementEdgeThatSearchHad()
    {
        var lines = Lines();
        var service = new FindService();
        service.Initialize(lines, 0, true, FindService.FindMode.CaseSensitive);

        service.ReplaceAll("você ", "tu ");

        Assert.Equal("tu, tu e tu", lines[3]);
        Assert.Equal("Onde está tu?", lines[0]);
    }

    [Fact]
    public void ReplaceAll_WholeWord_KeepsReplacementSpaceWhenSearchHadNone()
    {
        var lines = new List<string> { "você, sim" };
        var service = new FindService();
        service.Initialize(lines, 0, true, FindService.FindMode.CaseSensitive);

        service.ReplaceAll("você", " tu ");

        Assert.Equal(" tu , sim", lines[0]);
    }

    [Fact]
    public void ReplaceAll_NotWholeWord_KeepsEdgeWhiteSpace()
    {
        var lines = new List<string> { "lt is", "Halt.", "lt" };
        var service = new FindService();
        service.Initialize(lines, 0, false, FindService.FindMode.CaseSensitive);

        Assert.Equal(1, service.ReplaceAll("lt ", "It "));
        Assert.Equal(new List<string> { "It is", "Halt.", "lt" }, lines);
    }

    [Fact]
    public void Count_FindNext_FindAll_WholeWord_IgnoreEdgeWhiteSpace()
    {
        var lines = Lines();
        var service = new FindService();
        service.Initialize(lines, 0, true, FindService.FindMode.CaseSensitive);

        Assert.Equal(7, service.Count("você ", lines, true, FindService.FindMode.CaseSensitive));
        Assert.Equal(7, service.FindAll("você ").Count);

        Assert.Equal(0, service.FindNext("você ", lines, 0, 0));
        Assert.Equal(10, service.CurrentTextIndex);
        Assert.Equal("você", service.CurrentTextFound);
    }

    [Fact]
    public void WholeWord_OnlyWhiteSpace_IsKept()
    {
        Assert.Equal(" ", FindService.TrimWholeWordSearch(" ", true, FindService.FindMode.CaseSensitive));
    }

    [AvaloniaFact]
    public void TryBuildReplacement_WholeWord_UsesTrimmedSearchAndReplace()
    {
        var vm = new ReplaceViewModel
        {
            SearchText = "você ",
            ReplaceText = "tu ",
            WholeWord = true,
            FindMode = FindService.FindMode.CaseSensitive,
        };

        var replaced = MainViewModel.TryBuildReplacement("Sim, você.", 5, "você", vm, out var newLine);

        Assert.Equal(2, replaced);
        Assert.Equal("Sim, tu.", newLine);
    }
}
