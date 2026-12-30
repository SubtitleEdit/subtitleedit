using Avalonia.Headless.XUnit;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Files.Statistics;
using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Files;

public class StatisticsTests
{
    private static StatisticsViewModel Calculate(params Paragraph[] paragraphs)
    {
        var vm = new StatisticsViewModel(new StubFileHelper(), null!);
        vm.Initialize(new Subtitle(paragraphs.ToList()), new SubRip(), "test.srt");
        return vm;
    }

    [AvaloniaFact]
    public void OverlapsOnly_ReportTheLeastNegativeGapAndItsCue()
    {
        var vm = Calculate(new Paragraph("One", 0, 2000), new Paragraph("Two", 1500, 3000),
            new Paragraph("Three", 2800, 4000));
        Assert.Contains(string.Format(Se.Language.File.Statistics.GapMaximum, -200) + " (#2)", vm.TextGeneral);
        var gap = Assert.Single(vm.Ranges, range => range.Label == Se.Language.General.Gap);
        Assert.Equal((-200).ToString("#,##0"), gap.MaxText);
    }

    [AvaloniaTheory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\t")]
    public void WordCountsSplitAtWhitespaceAndUseTheSameTieBreakAsTheReport(string separator)
    {
        var text = "Good" + separator + "morning";
        var vm = Calculate(new Paragraph(text, 0, 1000), new Paragraph(text, 1200, 2200));
        Assert.Equal(new[] { "Good", "morning" }, vm.TopWords.Select(item => item.Text));
        Assert.Equal($"2: Good{Environment.NewLine}2: morning", vm.TextMostUsedWords.Trim());
    }

    [AvaloniaFact]
    public void RepeatedLinesUseTheSameOrderingForTheChartAndReport()
    {
        var vm = Calculate(new Paragraph("Hello there. Good morning.", 0, 2000),
            new Paragraph("Good morning. Hello there.", 3000, 5000));
        Assert.Equal(new[] { "Good morning", "Hello there" }, vm.TopLines.Select(item => item.Text));
        Assert.Equal($"2: Good morning{Environment.NewLine}2: Hello there", vm.TextMostUsedLines.Trim());
    }

    [AvaloniaFact]
    public void FrequencyReportSortsFiveDigitCountsNumericallyAndKeepsEntriesBeyondTheChart()
    {
        var vm = new StatisticsViewModel(new StubFileHelper(), null!);
        var counts = Enumerable.Range(1, 8).ToDictionary(i => $"word{i}", i => i + 1);
        counts.Add("alpha", 10000);
        counts.Add("beta", 9999);
        counts.Add("once", 1);

        var report = vm.BuildFrequencyReport(counts, vm.TopWords);

        Assert.StartsWith($"10000: alpha{Environment.NewLine}9999: beta", report);
        Assert.Equal(8, vm.TopWords.Count);
        Assert.Equal("alpha", vm.TopWords[0].Text);
        Assert.Contains("2: word1", report);
        Assert.DoesNotContain("once", report);
    }
}
