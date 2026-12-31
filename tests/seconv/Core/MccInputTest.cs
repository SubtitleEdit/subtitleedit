using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using SeConv.Core;
using System.Text;
using Xunit;

namespace SeConvTests.Core;

/// <summary>
/// MacCaption (.mcc) input goes through ContainerSubtitleLoader, not the text loader.
/// </summary>
public class MccInputTest : IDisposable
{
    private readonly string _tempRoot;

    public MccInputTest()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "Mcc_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData("30DF", 1534)]
    [InlineData("25", 1640)]
    [InlineData("50", 1320)]
    public async Task ConvertAsync_MccUsesDeclaredRateForFrameOffsets(string rate, int expectedStart)
    {
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("Hello there.", 1500, 3500));
        var mcc = new MacCaption10().ToText(source, "captions")
            .Replace("Time Code Rate=30DF", "Time Code Rate=" + rate);
        await WriteMcc("captions.mcc", mcc, false);

        var result = await Convert("captions.mcc");

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var output = Subtitle.Parse(Assert.Single(Directory.GetFiles(_tempRoot, "*.srt")));
        Assert.Equal(expectedStart, Assert.Single(output.Paragraphs).StartTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConvertAsync_Mcc_ProducesSrtOutput(bool byteOrderMark)
    {
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("[door creaks open]", 1000, 3000));
        source.Paragraphs.Add(new Paragraph("- Who's there?" + Environment.NewLine + "- It's me.", 4000, 6000));
        await WriteMcc("captions.mcc", new MacCaption10().ToText(source, "captions"), byteOrderMark);

        var result = await Convert("captions.mcc");

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var output = Subtitle.Parse(Assert.Single(Directory.GetFiles(_tempRoot, "*.srt")));
        Assert.Equal(source.Paragraphs.Select(p => p.Text), output.Paragraphs.Select(p => p.Text));
        for (var i = 0; i < source.Paragraphs.Count; i++)
        {
            Assert.Equal(source.Paragraphs[i].StartTime.TotalMilliseconds, output.Paragraphs[i].StartTime.TotalMilliseconds, 50.0);
            Assert.Equal(source.Paragraphs[i].EndTime.TotalMilliseconds, output.Paragraphs[i].EndTime.TotalMilliseconds, 50.0);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("\n\n")]
    [InlineData("\r\n \t\r\n")]
    [InlineData("\n// End of captions\n")]
    public async Task ConvertAsync_MccEndingWithCaptionOnScreen_KeepsLastCaption(string ending)
    {
        var source = new Subtitle();
        source.Paragraphs.Add(new Paragraph("First caption", 1000, 3000));
        source.Paragraphs.Add(new Paragraph("Last caption", 4000, 6000));
        var lines = new MacCaption10().ToText(source, "captions").SplitToLines();
        var cut = lines.FindIndex(l => l.StartsWith("00:00:05", StringComparison.Ordinal));
        Assert.True(cut > 0);
        await WriteMcc("cut.mcc", string.Join("\n", lines.Take(cut)) + ending, false);

        var result = await Convert("cut.mcc");

        Assert.True(result.Success, string.Join("; ", result.Errors));
        var output = Subtitle.Parse(Assert.Single(Directory.GetFiles(_tempRoot, "*.srt")));
        Assert.Equal(["First caption", "Last caption"], output.Paragraphs.Select(p => p.Text));
        Assert.Equal(4000, output.Paragraphs[1].StartTime.TotalMilliseconds, 50.0);
    }

    [Theory]
    [InlineData("")]
    [InlineData("File Format=MacCaption_MCC V1.0\n\nTime Code Rate=30DF\n")]
    public async Task ConvertAsync_MccWithoutCaptions_ReportsInvalidFile(string content)
    {
        await WriteMcc("empty.mcc", content, false);

        var result = await Convert("empty.mcc");

        Assert.False(result.Success);
        Assert.Contains("not a valid MCC subtitle", Assert.Single(result.Errors));
    }

    private Task WriteMcc(string name, string content, bool byteOrderMark) =>
        File.WriteAllTextAsync(Path.Combine(_tempRoot, name), content, new UTF8Encoding(byteOrderMark), TestContext.Current.CancellationToken);

    private Task<ConversionResult> Convert(string name) =>
        new SubtitleConverter().ConvertAsync(new ConversionOptions
        {
            Patterns = [Path.Combine(_tempRoot, name)],
            Format = "SubRip",
            OutputFolder = _tempRoot,
            Overwrite = true,
        });
}
