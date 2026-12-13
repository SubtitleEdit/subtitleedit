using Nikse.SubtitleEdit.Features.Edit.MultipleReplace;

namespace UITests.Features.Edit;

public class MultipleReplaceCsvImporterTests
{
    [Theory]
    [InlineData("Find", "old", "new")]
    [InlineData("Words", "Find", "new")]
    [InlineData("Words", "old", "find")]
    public void HeaderlessFirstRuleCanContainFind(string category, string find, string replacement)
    {
        var csv = $"{category},{find},{replacement},,true,CaseSensitive";
        var group = Assert.Single(CsvImporter.Import(csv).Categories!);
        var rule = Assert.Single(group.Rules!);
        Assert.Equal(category, group.Name);
        Assert.Equal(find, rule.Find);
        Assert.Equal(replacement, rule.ReplaceWith);
    }

    [Theory]
    [InlineData("\r")]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void RecognizesReorderedHeaderAndPreservesQuotedLineBreaks(string newline)
    {
        var csv = string.Join(newline, " Find ,Category,ReplaceWith,Description,Active,Type",
            "first,Words,\"one\rtwo\r\nthree\nfour\",,true,CaseSensitive", "second,Words,end,,true,CaseSensitive");
        var group = Assert.Single(CsvImporter.Import(csv).Categories!);
        Assert.Equal("Words", group.Name);
        Assert.Collection(group.Rules!,
            first => Assert.Equal("one\rtwo\r\nthree\nfour", first.ReplaceWith),
            second => Assert.Equal("second", second.Find));
    }
}
