using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Features.Tools.JoinSubtitles;

namespace UITests.Features.Tools.JoinSubtitles;

public class JoinSubtitlesTests
{
    [AvaloniaTheory]
    [InlineData(true, 250, 21250, 24500)]
    [InlineData(true, 0, 21000, 24000)]
    [InlineData(false, 250, 1000, 2000)]
    public async Task OverlappingCues_AppendAfterLatestEndOnlyInAppendMode(bool append, int gap, int secondStart, int thirdStart)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var vm = new JoinSubtitlesViewModel(null!)
            {
                KeepTimeCodes = !append,
                AppendTimeCodes = append,
                AppendTimeCodesAddMilliseconds = gap,
            };

            void Add(string name, string content)
            {
                var path = Path.Combine(folder.FullName, name);
                File.WriteAllText(path, content);
                vm.JoinItems.Add(new JoinDisplayItem { FileName = name, FullFileName = path });
            }

            Add("first.srt", "1\n00:00:10,000 --> 00:00:20,000\nSign\n\n2\n00:00:12,000 --> 00:00:15,000\nDialogue\n");
            Add("second.srt", "1\n00:00:01,000 --> 00:00:02,000\nSecond\n");
            Add("third.srt", "1\n00:00:02,000 --> 00:00:03,000\nThird\n");
            await vm.SortAndLoad();

            var lines = vm.JoinedSubtitle.Paragraphs;
            Assert.Equal(4, lines.Count);
            Assert.Equal(20000, lines.Single(p => p.Text == "Sign").EndTime.TotalMilliseconds);
            Assert.Equal(secondStart, lines.Single(p => p.Text == "Second").StartTime.TotalMilliseconds);
            Assert.Equal(thirdStart, lines.Single(p => p.Text == "Third").StartTime.TotalMilliseconds);
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
