using Nikse.SubtitleEdit.Logic.Config;

namespace UITests.Features.Ocr;

/// <summary>
/// Old OCR windows saved the alphabetically first system font as the text box font on every
/// close (#10668). That auto-saved value is cleared once so the appearance font applies again;
/// a font the user picked stays.
/// </summary>
public class OcrTextBoxFontMigrationTests
{
    [Fact]
    public void New_Settings_Leave_Version_Unset_So_Old_Files_Migrate()
    {
        Assert.Null(new SeOcr().TextBoxFontMigrationVersion);
    }

    [Fact]
    public void Auto_Saved_First_System_Font_Is_Cleared()
    {
        var ocr = new SeOcr { TextBoxFontName = "Aharoni" };

        SeOcr.MigrateTextBoxFont(ocr, "aharoni");

        Assert.Equal(string.Empty, ocr.TextBoxFontName);
        Assert.Equal(SeOcr.CurrentTextBoxFontMigrationVersion, ocr.TextBoxFontMigrationVersion);
    }

    [Fact]
    public void Picked_Font_Is_Kept()
    {
        var ocr = new SeOcr { TextBoxFontName = "Segoe UI" };

        SeOcr.MigrateTextBoxFont(ocr, "Aharoni");

        Assert.Equal("Segoe UI", ocr.TextBoxFontName);
        Assert.Equal(SeOcr.CurrentTextBoxFontMigrationVersion, ocr.TextBoxFontMigrationVersion);
    }

    [Fact]
    public void Runs_Only_Once()
    {
        var ocr = new SeOcr { TextBoxFontName = "Aharoni" };
        SeOcr.MigrateTextBoxFont(ocr, "Verdana");

        // Picked later via "Set font..." - must survive the next window open.
        ocr.TextBoxFontName = "Aharoni";
        SeOcr.MigrateTextBoxFont(ocr, "Aharoni");

        Assert.Equal("Aharoni", ocr.TextBoxFontName);
    }

    [Fact]
    public void No_System_Fonts_Keeps_Name()
    {
        var ocr = new SeOcr { TextBoxFontName = "Arial" };

        SeOcr.MigrateTextBoxFont(ocr, null);

        Assert.Equal("Arial", ocr.TextBoxFontName);
    }
}
