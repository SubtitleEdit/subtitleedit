using System.Reflection;
using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Tools.FixNetflixErrors;
using Nikse.SubtitleEdit.Logic.NetflixQualityCheck;

namespace UITests.Logic.NetflixQualityCheck;

public class NetflixCheckerRegressionTests
{
    [Theory]
    [InlineData(1040, null)]
    [InlineData(1080, null)]
    [InlineData(1120, 1040)]
    public void GapRepairOnlyOffersAnEndAfterTheStart(int nextStart, int? expectedEnd)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("First", 1000, nextStart));
        subtitle.Paragraphs.Add(new Paragraph("Second", nextStart, 2040));
        var controller = new NetflixQualityController { FrameRate = 25 };

        new NetflixCheckTwoFramesGap("test").Check(subtitle, controller);

        var record = Assert.Single(controller.Records);
        Assert.Equal(expectedEnd.HasValue, record.CanBeFixed);
        Assert.Equal((double?)expectedEnd, record.FixedParagraph?.EndTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData("ttp", "http://www.w3.org/ns/ttml#parameter", "27", "", 1)]
    [InlineData("timing", "http://www.w3.org/ns/ttml#parameter", "27", "", 1)]
    [InlineData("timing", "http://www.w3.org/2006/10/ttaf1#parameter", "27", "", 1)]
    [InlineData("ttp", "urn:unrelated", "27", "", 0)]
    [InlineData("timing", "http://www.w3.org/ns/ttml#parameter", "24", "1000  1001", 0)]
    [InlineData("timing", "http://www.w3.org/ns/ttml#parameter", "24", "1  2", 1)]
    public void TtmlFrameRateUsesTheParameterNamespace(string prefix, string parameterNamespace, string rate, string multiplier, int expectedRecords)
    {
        var multiplierAttribute = multiplier.Length == 0 ? "" : $" {prefix}:frameRateMultiplier='{multiplier}'";
        var subtitle = new Subtitle
        {
            Header = $"<tt xmlns='http://www.w3.org/ns/ttml' xmlns:{prefix}='{parameterNamespace}' {prefix}:frameRate = '{rate}'{multiplierAttribute} />",
        };
        var controller = new NetflixQualityController();

        new NetflixCheckTimedTextFrameRate("test").Check(subtitle, controller);

        Assert.Equal(expectedRecords, controller.Records.Count);
    }

    [Fact]
    public void PreviewAndCsvIncludeCueAndDocumentWarnings()
    {
        var subtitle = new Subtitle
        {
            Header = "<tt xmlns='http://www.w3.org/ns/ttml' xmlns:timing='http://www.w3.org/ns/ttml#parameter' timing:frameRate='27' />",
        };
        subtitle.Paragraphs.Add(new Paragraph("Two  spaces.", 0, 2000));

        var rows = Preview(subtitle, new NetflixCheckWhiteSpace("white space"), new NetflixCheckTimedTextFrameRate("rate"));

        Assert.Equal(2, rows.Count);
        Assert.All(rows, item =>
        {
            Assert.False(item.CanBeFixed);
            Assert.False(item.Apply);
        });
        Assert.Contains(rows, row => row.IndexDisplay == null);
        Assert.Contains(rows, row => row.IndexDisplay == 1);
        var csv = FixNetflixErrorsViewModel.BuildCsvReport(rows);
        Assert.All(rows, row => Assert.Contains(row.Record.ToCsvRow(), csv));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void TextAndTimingRepairsOnTheSameCueCanBeSelectedIndependently(bool applyText, bool applyGap)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("Wait...", 0, 1000));
        subtitle.Paragraphs.Add(new Paragraph("Next", 1000, 2000));
        var ellipses = new NetflixCheckEllipsesNotThreeDots("ellipses");
        var gap = new NetflixCheckTwoFramesGap("gap");

        var rows = Preview(subtitle, ellipses, gap);
        Assert.Equal(2, rows.Count);
        rows[0].Apply = applyText;
        rows[1].Apply = applyGap;

        var result = FixNetflixErrorsViewModel.ApplySelectedFixes(subtitle, rows);

        Assert.Equal(applyText ? "Wait…" : "Wait...", result.Paragraphs[0].Text);
        var gapEnd = rows[1].Record.FixedParagraph!.EndTime.TotalMilliseconds;
        Assert.True(gapEnd < 1000);
        Assert.Equal(applyGap ? gapEnd : 1000, result.Paragraphs[0].EndTime.TotalMilliseconds);
        Assert.Equal("Wait...", subtitle.Paragraphs[0].Text);
        Assert.Equal(1000, subtitle.Paragraphs[0].EndTime.TotalMilliseconds);
    }

    [Theory]
    [InlineData(true, true, "I have five apples…")]
    [InlineData(true, false, "I have 5 apples…")]
    [InlineData(false, true, "I have five apples...")]
    public void TwoTextRepairsOnTheSameCueAreBothApplied(bool applyEllipses, bool applyNumbers, string expected)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph("I have 5 apples...", 0, 3000));
        var ellipses = new NetflixCheckEllipsesNotThreeDots("ellipses");
        var numbers = new NetflixCheckNumbersOneToTenSpellOut("numbers");

        var rows = Preview(subtitle, ellipses, numbers);
        Assert.Equal(2, rows.Count);
        rows.Single(r => r.Checker == ellipses).Apply = applyEllipses;
        rows.Single(r => r.Checker == numbers).Apply = applyNumbers;

        var result = FixNetflixErrorsViewModel.ApplySelectedFixes(subtitle, rows, new NetflixQualityController());

        Assert.Equal(expected, result.Paragraphs[0].Text);
        Assert.Equal("I have 5 apples...", subtitle.Paragraphs[0].Text);
    }

    private static List<FixNetflixErrorsItem> Preview(Subtitle subtitle, params INetflixQualityChecker[] checkers)
    {
        var viewModel = new FixNetflixErrorsViewModel(null!, null!);
        try
        {
            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(FixNetflixErrorsViewModel).GetField("_subtitle", privateInstance)!.SetValue(viewModel, subtitle);
            foreach (var checker in checkers)
            {
                viewModel.Checks.Add(new NetflixCheckDisplayItem(checker, checker.Name));
            }

            typeof(FixNetflixErrorsViewModel).GetMethod("GeneratePreview", privateInstance)!.Invoke(viewModel, null);
            return viewModel.Fixes.ToList();
        }
        finally
        {
            viewModel.OnClosingCleanup();
        }
    }
}
