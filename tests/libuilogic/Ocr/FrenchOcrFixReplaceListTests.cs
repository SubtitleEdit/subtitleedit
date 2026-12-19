using Nikse.SubtitleEdit.Core.Common;
using Nikse.SubtitleEdit.UiLogic.Ocr.FixEngine;

namespace LibUiLogicTests.Ocr;

public class FrenchOcrFixReplaceListTests
{
    private static OcrFixReplaceList2 LoadShippedList()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "SubtitleEdit.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return new OcrFixReplaceList2(Path.Combine(dir!.FullName, "Dictionaries", "fra_OCRFixReplaceList.xml"));
    }

    private static string FixLine(string line)
    {
        var subtitle = new Subtitle();
        subtitle.Paragraphs.Add(new Paragraph(line, 0, 1000));
        return LoadShippedList().FixOcrErrorViaLineReplaceList(line, subtitle, 0, null!, new List<string>(), true);
    }

    [Theory]
    [InlineData("ll arrive. lls partent.", "Il arrive. Ils partent.")]
    [InlineData("-ll arrive.", "-Il arrive.")]
    [InlineData("<i>-ll arrive.</i>", "<i>-Il arrive.</i>")]
    [InlineData("qu'il arrive", "qu'il arrive")]
    [InlineData("lmpossible en lnde et en l'ltalie", "Impossible en Inde et en l'Italie")]
    [InlineData("I'université, ce jour-Ià", "l'université, ce jour-là")]
    [InlineData("I'll look at l'Italie", "I'll look at l'Italie")]
    [InlineData("Ou'est-ce que tu fais ?", "Qu'est-ce que tu fais ?")]
    [InlineData("d’oû il vient", "d’où il vient")]
    [InlineData("à 15h3O.", "à 15h30.")]
    [InlineData("Ou alors, le coût à 15h30.", "Ou alors, le coût à 15h30.")]
    public void FixesFrenchLookalikes(string input, string expected)
    {
        Assert.Equal(expected, FixLine(input));
    }
}
