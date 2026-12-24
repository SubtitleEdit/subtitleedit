using Nikse.SubtitleEdit.Features.Main.Layout;
using Xunit;

namespace Nikse.SubtitleEdit.UITests.Features.Main;

public class TextBoxFontButtonTests
{
    [Fact]
    public void ApplyFontSizeTag_PreservesOtherAssOverrides() => Assert.Equal(@"{\fs32}{\b1}One", InitListViewAndEditBox.ApplyFontSizeTag(@"{\b1\fs20}One", 0, 0, 32, true));

    [Fact]
    public void StripFontNameTags_PreservesOtherAssOverrides() => Assert.Equal(@"{\b1}One", InitListViewAndEditBox.StripFontNameTags(@"{\fnArial\b1}One", true));

    [Fact]
    public void StripFontNameTags_RemovesFontFaceTagInSrt() => Assert.Equal("One", InitListViewAndEditBox.StripFontNameTags("<font face=\"Arial\">One</font>", false));
}
