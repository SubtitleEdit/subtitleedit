using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.Features.Main;

namespace UITests.Features.Main;

// #15530: "movie.da.ass" converted to SubRip suggested "movie.srt" - the video-name based
// "Save as" suggestion dropped the language tag of the loaded subtitle.
public class SaveAsKeepLanguageSuffixTests
{
    private static string P(params string[] parts) => Path.Combine(parts);

    [Fact]
    public void TwoLetterCode_IsKept()
    {
        Assert.Equal(P("v", "movie.da"), MainViewModel.KeepSubtitleLanguageSuffix(P("v", "movie"), P("v", "movie.da")));
    }

    [Fact]
    public void ThreeLetterCodeAndExtraTag_AreKept()
    {
        Assert.Equal(P("v", "movie.eng.forced"), MainViewModel.KeepSubtitleLanguageSuffix(P("v", "movie"), P("v", "movie.eng.forced")));
    }

    [Fact]
    public void RegionCode_IsKept()
    {
        Assert.Equal(P("v", "movie.pt-BR"), MainViewModel.KeepSubtitleLanguageSuffix(P("v", "movie"), P("v", "movie.pt-BR")));
    }

    [Fact]
    public void SubtitleInOtherFolder_KeepsVideoFolder()
    {
        Assert.Equal(P("v", "movie.da"), MainViewModel.KeepSubtitleLanguageSuffix(P("v", "movie"), P("s", "movie.da")));
    }

    [Fact]
    public void NonLanguageSuffix_IsNotKept()
    {
        Assert.Equal(P("v", "movie"), MainViewModel.KeepSubtitleLanguageSuffix(P("v", "movie"), P("v", "movie.final")));
    }

    [Fact]
    public void DifferentName_IsNotKept()
    {
        Assert.Equal(P("v", "movie"), MainViewModel.KeepSubtitleLanguageSuffix(P("v", "movie"), P("v", "other.da")));
    }

    [Fact]
    public void SameName_IsUnchanged()
    {
        Assert.Equal(P("v", "movie.da"), MainViewModel.KeepSubtitleLanguageSuffix(P("v", "movie.da"), P("v", "movie.da")));
    }

    // With "Append language code" on, the code is appended after the kept tag: "movie.da.forced.da",
    // or "movie.en.da" for an English subtitle translated to Danish. Leave the tag to that setting.
    [Theory]
    [InlineData("TwoLetterLanguageCode")]
    [InlineData("ThreeLEtterLanguageCode")]
    [InlineData("ThreeLetterLanguageCodeBibliographic")]
    public void AppendLanguageCodeOn_TagIsNotKept(string appendSetting)
    {
        Assert.Equal(P("v", "movie"), MainViewModel.KeepSubtitleLanguageSuffix(P("v", "movie"), P("v", "movie.da.forced"), appendSetting));
        Assert.Equal(P("v", "movie"), MainViewModel.KeepSubtitleLanguageSuffix(P("v", "movie"), P("v", "movie.en"), appendSetting));
    }

    [Fact]
    public void AppendLanguageCodeNone_TagIsKept()
    {
        Assert.Equal(P("v", "movie.da.forced"), MainViewModel.KeepSubtitleLanguageSuffix(P("v", "movie"), P("v", "movie.da.forced"), "None"));
    }

    [Theory]
    [InlineData("movie.en-US-HI")]
    [InlineData("movie.en-US-HI.forced")]
    [InlineData("movie-ger.forced")]
    [InlineData("movie_fr-CA.sdh")]
    [InlineData("movie.English")]
    [InlineData("movie.zh_Hant.extra")]
    public void KeepsSeparatorAndLabels(string subtitle)
    {
        Assert.Equal(P("v", subtitle), MainViewModel.KeepSubtitleLanguageSuffix(P("v", "movie"), P("s", subtitle)));
    }

    [Theory]
    [InlineData("This.Is.It", "This.Is.It-EN", "This.Is.It-fr")]
    [InlineData("This.Is.It", "This.Is.It-hi", "This.Is.It-fr")]
    [InlineData("movie", "movie.Fr-ca", "movie.fr")]
    public void VideoTitle_DeterminesWhereLanguageStarts(string video, string source, string expected)
    {
        Assert.Equal(source, MainViewModel.KeepSubtitleLanguageSuffix(video, source));
        var french = Iso639Dash2LanguageCode.List.First(l => l.TwoLetterCode == "fr");
        Assert.Equal(expected, MainViewModel.ApplySaveAsLanguage(video, french, "TwoLetterLanguageCode", source));
    }

    [Theory]
    [InlineData("movie.de.commentary", "movie.fr.commentary")]
    [InlineData("movie_en-US-HI.extra.sdh", "movie_fr-HI.extra.sdh")]
    public void VideoSuggestion_ReplacesOnlyTheLanguageBeforeLabels(string source, string expected)
    {
        var french = Iso639Dash2LanguageCode.List.First(l => l.TwoLetterCode == "fr");
        Assert.Equal(P("v.de", expected), MainViewModel.ApplySaveAsLanguage(
            P("v.de", "movie"), french, "TwoLetterLanguageCode", P("s", source)));
    }

    [Theory]
    [InlineData("movie.de.commentary", "TwoLetterLanguageCode", "movie.fr.commentary")]
    [InlineData("movie.de-HI", "TwoLetterLanguageCode", "movie.fr-HI")]
    [InlineData("movie.en-US-HI", "TwoLetterLanguageCode", "movie.fr-HI")]
    [InlineData("movie-ger.forced", "TwoLetterLanguageCode", "movie-fr.forced")]
    [InlineData("movie_de", "ThreeLEtterLanguageCode", "movie_fra")]
    [InlineData("movie.de.sdh", "ThreeLetterLanguageCodeBibliographic", "movie.fre.sdh")]
    [InlineData("movie.German-HI.forced", "FullLanguageName", "movie.French-HI.forced")]
    [InlineData("movie-Luba-Katanga-HI", "FullLanguageName", "movie-French-HI")]
    [InlineData("movie-German-HI", "FullLanguageName", "movie-French-HI")]
    [InlineData("movie.German", "FullLanguageName", "movie.French")]
    [InlineData("movie.fr-CA", "None", "movie.fr-CA")]
    public void ExplicitFormatReplacesExistingLanguage(string input, string setting, string expected)
    {
        var french = Iso639Dash2LanguageCode.List.First(l => l.TwoLetterCode == "fr");
        Assert.Equal(P("v.de", expected), MainViewModel.ApplySaveAsLanguage(P("v.de", input), french, setting));
    }
}
