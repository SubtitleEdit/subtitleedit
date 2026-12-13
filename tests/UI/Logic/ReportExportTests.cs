using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

public class ReportExportTests
{
    [Fact]
    public void TabSeparated_SanitizesCellsAndKeepsEmptyColumns()
    {
        var report = new ReportExportData
        {
            Title = "Errors", CategoryHeader = "Error", DetailHeader = "Detail", AllLabel = "All", AllColor = "#ffffff",
            Rows =
            [
                new ReportExportRow
                {
                    Number = 42, Category = "A\tB", Show = "00:00:01,000", Detail = "C\rD", Text = "E\r\nF\nG",
                },
                new ReportExportRow { Number = 43 },
            ],
        };

        var lines = ReportExport.ToTabSeparated(report).Split(Environment.NewLine);
        Assert.Equal(4, lines.Length);
        Assert.Equal("42\tA B\t00:00:01,000\t\tC D\tE F G", lines[1]);
        Assert.Equal("43\t\t\t\t\t", lines[2]);
        Assert.Empty(lines[3]);
    }
}
