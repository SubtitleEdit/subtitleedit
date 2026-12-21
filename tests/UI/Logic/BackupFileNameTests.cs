using Nikse.SubtitleEdit.Logic;
using Nikse.SubtitleEdit.UiLogic.Media;

namespace UITests.Logic;

public class BackupFileNameTests
{
    [Theory]
    [InlineData(".srt")]
    [InlineData("_original.srt")]
    public void SameSecondBackupsKeepTimestampAndDoNotOverwrite(string ending)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            const string prefix = "2026-01-02_03-04-05_";
            var title = new string('a', 250);
            AutoBackupService.WriteBackup(folder.FullName, prefix, title + "a", ending, "first");
            AutoBackupService.WriteBackup(folder.FullName, prefix, title + "b", ending, "second");
            string Read(string suffix) => File.ReadAllText(Path.Combine(folder.FullName,
                prefix + title[..(255 - prefix.Length - suffix.Length)] + suffix));
            Assert.Equal("first", Read(ending));
            Assert.Equal("second", Read("_2" + ending));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public void ImpossibleSuffixIsRejected()
    {
        Assert.Throws<PathTooLongException>(() => FileNameLengthHelper.Fit("a", new string('x', 255)));
    }
}
