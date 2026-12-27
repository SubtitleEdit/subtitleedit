using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using SeConv.Core;
using Xunit;

namespace SeConvTests.Core;

public class RenumberTest : IDisposable
{
    private readonly string _tempRoot;

    private const string SrtContent = """
        1
        00:00:01,000 --> 00:00:03,000
        First.

        2
        00:00:04,000 --> 00:00:05,000
        [door slams]

        3
        00:00:06,000 --> 00:00:08,000
        Same text here.

        4
        00:00:08,010 --> 00:00:10,000
        Same text here.

        5
        00:00:15,000 --> 00:00:17,000
        Goodbye then.

        """;

    public RenumberTest()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "RenumberTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    private async Task<List<int>> ConvertAsync(Func<ConversionOptions, ConversionOptions> configure)
    {
        var token = TestContext.Current.CancellationToken;
        var input = Path.Combine(_tempRoot, "in.srt");
        await File.WriteAllTextAsync(input, SrtContent, token);
        var outDir = Path.Combine(_tempRoot, "out");
        Directory.CreateDirectory(outDir);

        var result = await new SubtitleConverter().ConvertAsync(configure(new ConversionOptions
        {
            Patterns = [input],
            Format = "SubRip",
            OutputFolder = outDir,
            Overwrite = true,
            Renumber = 100,
        }));
        Assert.True(result.Success, string.Join("; ", result.Errors));

        var subtitle = new Subtitle();
        var lines = (await File.ReadAllTextAsync(Path.Combine(outDir, "in.srt"), token)).SplitToLines();
        new SubRip().LoadSubtitle(subtitle, lines, string.Empty);
        return subtitle.Paragraphs.Select(p => p.Number).ToList();
    }

    [Fact]
    public async Task Alone_StartsAtTheRequestedNumber()
    {
        Assert.Equal([100, 101, 102, 103, 104], await ConvertAsync(o => o));
    }

    [Theory]
    [InlineData("RemoveTextForHI", 4)]
    [InlineData("MergeSameTexts", 4)]
    public async Task WithOperation_KeepsTheRequestedNumber(string operation, int expectedCount)
    {
        Assert.Equal(Enumerable.Range(100, expectedCount), await ConvertAsync(o => o with { Operations = [operation] }));
    }

    [Fact]
    public async Task WithDelete_KeepsTheRequestedNumber()
    {
        Assert.Equal([100, 101], await ConvertAsync(o => o with { DeleteFirst = 1, DeleteLast = 1, DeleteContains = "door" }));
    }
}
