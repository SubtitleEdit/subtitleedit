using Avalonia.Media;
using Nikse.SubtitleEdit.Core.SubtitleFormats;
using Nikse.SubtitleEdit.Features.Tools.ChangeFormatting;

namespace UITests.Features.Tools.ChangeFormatting;

public class FormattingReplacerTests
{
    [Theory]
    [InlineData("Plain text", ChangeFormattingType.Italic, ChangeFormattingType.Bold, "Plain text")]
    [InlineData("<I>Hi</i> <i>there</I>", ChangeFormattingType.Italic, ChangeFormattingType.Bold, "<b>Hi</b> <b>there</b>")]
    [InlineData("<U>Hi</u>", ChangeFormattingType.Underline, ChangeFormattingType.Color, "<font color=\"#FF0000\">Hi</font>")]
    [InlineData("<FONT color='#123456'>Hi</Font>", ChangeFormattingType.Color, ChangeFormattingType.Italic, "<i>Hi</i>")]
    public void ReplacesMixedCaseTagsInPlace(string text, ChangeFormattingType from, ChangeFormattingType to, string expected)
    {
        Assert.Equal(expected, FormattingReplacer.Replace(text, from, to, Colors.Red, new SubRip()));
    }
}
