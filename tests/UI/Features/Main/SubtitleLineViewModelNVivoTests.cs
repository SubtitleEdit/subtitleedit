using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;

namespace UITests.Features.Main;

public class SubtitleLineViewModelNVivoTests
{
    [Theory]
    [InlineData("00:04", "00:00:07", 4000, 7000)]
    [InlineData("00:04.007", "00:00:04.008", 4007, 4008)]
    public void GridSnapshotKeepsExplicitEndWhenSavingEditedDialogue(string start, string end, double startMs, double endMs)
    {
        var format = new NVivoTranscript();
        var source = new Subtitle();
        format.LoadSubtitle(source, new List<string> { "00:01\tHOST:\tFirst", $"{start}\tHOST:\tSecond\t{end}" }, "");
        var saved = new Subtitle();
        foreach (var paragraph in source.Paragraphs)
        {
            var row = new SubtitleLineViewModel(paragraph, format);
            var snapshot = new SubtitleLineViewModel(row) { Text = row.Text + "!" };
            saved.Paragraphs.Add(snapshot.ToParagraph(format));
        }

        var lines = format.ToText(saved, "").SplitToLines();
        Assert.Equal(new[] { "00:01\tHOST:\tFirst!", $"00:{start}-{end}\tHOST:\tSecond!" }, lines);
        var reopened = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(reopened);
        Assert.Equal(startMs, reopened.Paragraphs[1].StartTime.TotalMilliseconds);
        Assert.Equal(endMs, reopened.Paragraphs[1].EndTime.TotalMilliseconds);
    }
}
