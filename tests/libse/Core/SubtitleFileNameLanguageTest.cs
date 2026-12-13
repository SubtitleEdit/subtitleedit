using Nikse.SubtitleEdit.Core.Common;

namespace LibSETests.Core;

public class SubtitleFileNameLanguageTest
{
    [Theory]
    [InlineData("movie.de", "en", "movie.en")]
    [InlineData("movie.deu", "en", "movie.eng")]
    [InlineData("movie-DEU", "fr", "movie-fra")]
    [InlineData("movie_ger", "fr", "movie_fre")]
    [InlineData("movie.ger", "fra", "movie.fre")]
    [InlineData("movie.eng", "fr", "movie.fra")]
    [InlineData("movie-de", "eng", "movie-en")]
    [InlineData("movie_de", "en", "movie_en")]
    [InlineData("This.Is.It-hi", "fr", "This.Is.It-fr")]
    [InlineData("movie.hi", "fr", "movie.fr")]
    [InlineData("movie.en-HI", "fr", "movie.fr-HI")]
    [InlineData("This.Is.It-en", "fr", "This.Is.It-fr")]
    [InlineData("This.Is.It-fr", "en", "This.Is.It-en")]
    [InlineData("movie.fr-ca", "en", "movie.en")]
    [InlineData("movie.fr-CA", "en", "movie.en")]
    [InlineData("movie-zh_Hans_CN", "en", "movie-en")]
    [InlineData("movie.es-419", "en", "movie.en")]
    [InlineData("movie.deu", "fr-CA", "movie.fr-CA")]
    [InlineData("movie.deu", "fil", "movie.fil")]
    [InlineData("movie.deu", "zz", "movie.zz")]
    [InlineData("movie.de.SDH.forced", "en", "movie.en.SDH.forced")]
    [InlineData("movie.forced", "en", "movie.en.forced")]
    [InlineData("movie.en.forced", "en", "movie.en.forced")]
    [InlineData("movie.de.final", "en", "movie.de.final.en")]
    [InlineData("Inside", "en", "Inside.en")]
    [InlineData("movie.999", "en", "movie.999.en")]
    [InlineData("series.S01E02", "en", "series.S01E02.en")]
    [InlineData("movie.xyz", "en", "movie.xyz.en")]
    public void Translate(string stem, string target, string expected)
    {
        Assert.Equal(expected, SubtitleFileNameLanguage.Parse(stem).ForTranslation(target));
    }
}
