using Nikse.SubtitleEdit.UiLogic.Ocr;
using SkiaSharp;

namespace LibUiLogicTests.Ocr;

/// <summary>
/// <see cref="NOcrDbOptimizer"/> drops lines that don't tell an entry apart from its lookalikes.
/// These cover aborting and the backup file name; the optimizing itself was too slow to test here.
/// </summary>
public class NOcrDbOptimizerTests
{
    private const float FontSize = 50f;
    private const string Characters = "HeloWrd123ilj!";

    private static string TestFontName => SKTypeface.Default.FamilyName;

    private static NOcrDb Train()
    {
        var db = new NOcrDb(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".nocr"));
        var settings = new NOcrTrainerSettings
        {
            FontNames = { TestFontName },
            FontSize = FontSize,
            CharactersToTrain = Characters,
            NumberOfLineSegments = 100,
        };
        Assert.True(new NOcrTrainer().Train(settings, db) > 0);
        return db;
    }

    private static NOcrDbOptimizerSettings Settings(int minLines) => new()
    {
        FontNames = { TestFontName },
        FontSizes = { FontSize },
        MinLines = minLines,
    };

    private static int LineCount(NOcrChar oc) => oc.LinesForeground.Count + oc.LinesBackground.Count;

    [Fact]
    public void AbortLeavesDatabaseUnchanged()
    {
        var db = Train();
        var before = db.OcrCharacters.Sum(LineCount);

        var result = NOcrDbOptimizer.Optimize(db, Settings(minLines: 10), abortRequested: () => true);

        Assert.Null(result);
        Assert.Equal(before, db.OcrCharacters.Sum(LineCount));
    }

    [Fact]
    public void GetFreeBackupFileName_NeverReturnsAnExistingBackup()
    {
        var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(folder);
        try
        {
            var fileName = Path.Combine(folder, "Latin.nocr");
            Assert.Equal(fileName + ".bak", NOcrDbOptimizer.GetFreeBackupFileName(fileName));

            File.WriteAllText(fileName + ".bak", "original");
            Assert.Equal(fileName + ".2.bak", NOcrDbOptimizer.GetFreeBackupFileName(fileName));

            File.WriteAllText(fileName + ".2.bak", "second");
            Assert.Equal(fileName + ".3.bak", NOcrDbOptimizer.GetFreeBackupFileName(fileName));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
