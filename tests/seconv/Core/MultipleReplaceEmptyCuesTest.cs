using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using SeConv.Core;
using Xunit;

namespace SeConvTests.Core;

// A cue emptied by the rules is deleted, as in the app's Batch convert (#17693).
public class MultipleReplaceEmptyCuesTest : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "MultipleReplaceEmptyCuesTest_" + Guid.NewGuid().ToString("N"));

    private const string AssContent = """
        [Script Info]
        ScriptType: v4.00+

        [V4+ Styles]
        Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding
        Style: Default,Arial,20,&H00FFFFFF,&H0000FFFF,&H00000000,&H00000000,0,0,0,0,100,100,0,0,1,2,2,2,10,10,10,1

        [Events]
        Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
        Dialogue: 0,0:00:01.00,0:00:02.00,Default,,0,0,0,,First.
        Dialogue: 0,0:00:03.00,0:00:04.00,Default,,0,0,0,,Visit example.com
        Dialogue: 0,0:00:05.00,0:00:06.00,Default,,0,0,0,,
        Dialogue: 0,0:00:07.00,0:00:08.00,Default,,0,0,0,,Last.
        """;

    public MultipleReplaceEmptyCuesTest() => Directory.CreateDirectory(_tempRoot);

    public void Dispose() => Directory.Delete(_tempRoot, recursive: true);

    private async Task<List<Paragraph>> ConvertAsync(string find, int? renumber = null)
    {
        var token = TestContext.Current.CancellationToken;
        var input = Path.Combine(_tempRoot, "in.ass");
        await File.WriteAllTextAsync(input, AssContent, token);
        var rules = Path.Combine(_tempRoot, "rules.csv");
        await File.WriteAllTextAsync(rules,
            "Category,Find,ReplaceWith,Description,Active,Type\r\nDemo," + find + ",,,true,CaseInsensitive\r\n", token);

        var result = await new SubtitleConverter().ConvertAsync(new ConversionOptions
        {
            Patterns = [input],
            Format = "SubRip",
            OutputFolder = _tempRoot,
            Overwrite = true,
            MultipleReplaceFile = rules,
            Renumber = renumber,
        });
        Assert.True(result.Success, string.Join("; ", result.Errors));

        var subtitle = new Subtitle();
        var lines = (await File.ReadAllTextAsync(Path.Combine(_tempRoot, "in.srt"), token)).SplitToLines();
        new SubRip().LoadSubtitle(subtitle, lines, string.Empty);
        return subtitle.Paragraphs;
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData(100, 100)]
    public async Task EmptiedCueIsDeleted_AlreadyEmptyCueIsKept(int? renumber, int firstNumber)
    {
        var cues = await ConvertAsync("Visit example.com", renumber);

        Assert.Equal(["First.", "", "Last."], cues.Select(p => p.Text));
        Assert.Equal([firstNumber, firstNumber + 1, firstNumber + 2], cues.Select(p => p.Number));
    }

    [Fact]
    public async Task PartlyReplacedCueIsKept()
    {
        var cues = await ConvertAsync(" example.com");

        Assert.Equal(["First.", "Visit", "", "Last."], cues.Select(p => p.Text));
    }
}
