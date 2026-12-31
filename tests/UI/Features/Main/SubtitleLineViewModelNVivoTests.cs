using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Main;

namespace UITests.Features.Main;

public class SubtitleLineViewModelNVivoTests
{
    [Fact]
    public void GridSnapshotKeepsExplicitEndWhenSavingEditedDialogue()
    {
        var format = new NVivoTranscript();
        var source = new Subtitle();
        format.LoadSubtitle(source, new List<string> { "00:01\tHOST:\tFirst", "00:04\tHOST:\tSecond\t00:00:07" }, "");
        var saved = new Subtitle();
        foreach (var paragraph in source.Paragraphs)
        {
            var row = new SubtitleLineViewModel(paragraph, format);
            var snapshot = new SubtitleLineViewModel(row) { Text = row.Text + "!" };
            saved.Paragraphs.Add(snapshot.ToParagraph(format));
        }

        var lines = format.ToText(saved, "").SplitToLines();
        Assert.Equal(new[] { "00:01\tHOST:\tFirst!", "00:04\tHOST:\tSecond!\t00:00:07" }, lines);
        var reopened = Subtitle.Parse(lines, ".txt");
        Assert.NotNull(reopened);
        Assert.Equal(7000, reopened.Paragraphs[1].EndTime.TotalMilliseconds);
    }
}
