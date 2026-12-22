using Nikse.SubtitleEdit.Features.Tools.BatchConvert;
using System.Globalization;

namespace UITests.Features.Tools;

public class BatchConvertElapsedTests
{
    [Theory]
    [InlineData(48213.5127, "48.2 s")]
    [InlineData(59960, "1:00")]
    [InlineData(187000, "3:07")]
    [InlineData(3725000, "1:02:05")]
    public void FormatElapsed_IsReadable(double milliseconds, string expected)
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            Assert.Equal(expected, BatchConvertViewModel.FormatElapsed(TimeSpan.FromMilliseconds(milliseconds)));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }
}
