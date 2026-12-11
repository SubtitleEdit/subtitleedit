using Avalonia.Media;
using Nikse.SubtitleEdit.Logic;

namespace UITests.Logic;

/// <summary>
/// White text on the plain accent fell below 4.5:1 on Nord (4.03), Pastel (3.88) and Sakura
/// (4.15) primary buttons (#17584). Text sits on the accent fill, darkened just enough to read.
/// </summary>
public class AccentFillContrastTests
{
    public static TheoryData<string, bool> Accents() => new()
    {
        { "#0078D7", false }, // Fluent default (Light, Classic, Dark)
        { "#5E81AC", true },  // Nord
        { "#8E6FD8", false }, // Pastel
        { "#D9466F", false }, // Sakura
        { "#E8A33D", true },  // Midnight Cinema amber
        { "#FFD700", false }, // a light OS accent: black text
    };

    [Theory]
    [MemberData(nameof(Accents))]
    public void FillAndHover_AreReadableWithOnAccentText(string accentHex, bool isDark)
    {
        var accent = Color.Parse(accentHex);
        var palette = EditorChrome.EditorPalette.Derive(isDark, isDark ? Color.FromRgb(0x2E, 0x34, 0x40) : Colors.White, accent);

        Assert.True(UiTheme.GetContrastRatio(palette.AccentFill, palette.OnAccent) >= 4.5,
            $"fill {palette.AccentFill}: {UiTheme.GetContrastRatio(palette.AccentFill, palette.OnAccent):F2}:1");
        Assert.True(UiTheme.GetContrastRatio(palette.AccentFillHover, palette.OnAccent) >= 4.5,
            $"hover {palette.AccentFillHover}: {UiTheme.GetContrastRatio(palette.AccentFillHover, palette.OnAccent):F2}:1");
        Assert.NotEqual(palette.AccentFill, palette.AccentFillHover);
    }

    [Fact]
    public void ReadableAccent_IsUsedAsIs()
    {
        var accent = Color.FromRgb(0x00, 0x5A, 0x9E);
        var palette = EditorChrome.EditorPalette.Derive(false, Colors.White, accent);
        Assert.Equal(accent, palette.AccentFill);
        Assert.Equal(accent, palette.Accent);
    }

    [Fact]
    public void DarkenedFill_KeepsTheAccentForStrokes()
    {
        var nord = Color.FromRgb(0x5E, 0x81, 0xAC);
        var palette = EditorChrome.EditorPalette.Derive(true, Color.FromRgb(0x2E, 0x34, 0x40), nord);
        Assert.Equal(nord, palette.Accent);
        Assert.NotEqual(nord, palette.AccentFill);
    }
}
