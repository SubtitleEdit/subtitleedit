using Nikse.SubtitleEdit.UiLogic.Export;

namespace LibUiLogicTests.Export;

public class ExportContentAlignmentDialogTests
{
    [Theory]
    [InlineData("- Are you ready?\n- Yes.", "en", ExportContentAlignment.Left)]
    [InlineData("Visit https://example.org.\nThen https://example.net.", "en", ExportContentAlignment.Center)]
    [InlineData("Depart at 10:30.\nArrive at 11:30.", "en", ExportContentAlignment.Center)]
    [InlineData("Sam: Ready?\nDepart at 10:30.", "en", ExportContentAlignment.Center)]
    [InlineData("10:30.\n11:30.", "en", ExportContentAlignment.Center)]
    [InlineData("<i>Sam:</i> Meet at 10:30?\nSpeaker 2: Yes.", "en", ExportContentAlignment.Left)]
    [InlineData("Sam: Ready?\nPat: Yes.", "en", ExportContentAlignment.Left)]
    [InlineData("Sam: Still talking\nPat: Yes.", "en", ExportContentAlignment.Center)]
    [InlineData("This is an ordinary\ntwo-line subtitle.", "en", ExportContentAlignment.Center)]
    [InlineData("- Just one speaker.", "en", ExportContentAlignment.Center)]
    [InlineData("こんにちは\n- はい", "ja", ExportContentAlignment.Left)]
    [InlineData("", "en", ExportContentAlignment.Center)]
    public void LeftDialogOnly_JustifiesDialogAndCentersOtherText(string text, string language, ExportContentAlignment expected)
    {
        var parameter = new ImageParameter
        {
            Alignment = ExportAlignment.BottomCenter,
            ContentAlignment = ExportContentAlignment.LeftDialogOnly,
            Text = text.ReplaceLineEndings(),
            TwoLetterLanguageCode = language,
        };

        Assert.Equal(expected, parameter.ResolvedContentAlignment);
    }
}
